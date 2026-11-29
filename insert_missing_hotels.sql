-- Добавление недостающих гостиниц из [hotels_ru].[dbo].[hotels_select]
-- в [bigdata].[dbo].[Hotels].
--
-- ЧИТАТЬ ПЕРЕД ЗАПУСКОМ.
--
-- Порядок работы: сначала всё считается в промежуточную таблицу #stage (шаг 1) —
-- это долго, но идёт в tempdb и таблицу Hotels не блокирует. Потом готовые строки
-- переносятся порциями (шаг 3), каждая порция в своей короткой транзакции.
--
-- Так сделано не для красоты: по Hotels круглосуточно ходят задания агента
-- (update_yandex_bigdata, update_yandex_by_agent). Одна длинная транзакция на всю
-- вставку держит блокировки минутами, и задания встают в очередь; а если вставка
-- упадёт посередине, транзакция останется открытой и таблица будет заблокирована,
-- пока кто-нибудь не сделает ROLLBACK вручную. Порции по 2000 строк заставляют
-- задание ждать доли секунды, а TRY/CATCH гарантирует, что открытой транзакции
-- после ошибки не останется.
--
-- Колонки приёмника и форматы JSON подтверждены кодом сайта (App_Code/HotelsCommon.vb
-- и fix_usp_LandingHotelSearch_*.sql):
--
--   hotel_id (BIGINT, единственная NOT NULL), hotel_url, lat, lon, stars (строкой),
--   rating, names_json, addresses_json, types_json, images_json, price DECIMAL(10,2),
--   currency, total_review_count, check_in, check_out, country_code,
--   boolean_features_json
--
--   names_json            [{"locale":"ru","value":"Белая лошадь"}]
--   addresses_json        [{"locale":"ru","formatted":"…","components":[{"kind":"locality","value":"…"}]}]
--   types_json            ["HOTEL"]                              — массив строк, читается [0]
--   images_json           [{"url_template":"…","sizes":[…]}]     — как есть из images_all
--   boolean_features_json ["wi_fi","pool",…]                     — массив строк
--
-- Три колонки скрипт НЕ трогает:
--   geo_location        — вычисляемая, считается из lat/lon сама;
--   value_features_json — сайт её нигде не читает;
--   price_updated_at    — см. примечание в конце файла.
--
-- Ссылка, звёзды, тип жилья и валюта берутся из своих колонок hotels_select
-- (url_, stars, type_hotel, currency), а не из hotel_info. Город (locality) —
-- ближайший из справочника z217499.dbo.city по координатам гостиницы (шаг 0.8).

SET XACT_ABORT ON;   -- любая ошибка откатывает свою транзакцию, а не оставляет её открытой

/* ===========================================================================
   ШАГ 0. Диагностика
   =========================================================================== */

-- 0.1 Колонки приёмника: что обязательно, какие типы.
SELECT c.name AS column_name, t.name AS type_name,
       c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed,
       OBJECT_DEFINITION(c.default_object_id) AS column_default
FROM [bigdata].sys.columns AS c
JOIN [bigdata].sys.types   AS t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'[bigdata].[dbo].[Hotels]')
ORDER BY c.column_id;

-- 0.2 Образцы уже лежащих строк — эталон форматов JSON.
SELECT TOP (3) hotel_id, hotel_url, country_code, currency, stars,
       names_json, addresses_json, types_json, boolean_features_json,
       LEFT(images_json, 300) AS images_json_nachalo
FROM [bigdata].[dbo].[Hotels]
WHERE images_json IS NOT NULL AND price IS NOT NULL;

-- 0.3 Звёзды: как "без звёзд" записано у существующих строк. Скрипт пишет NULL;
--     если тут исторически нули — уберите NULLIF в шаге 1.
SELECT ISNULL(CAST(stars AS NVARCHAR(40)), N'NULL') AS stars_v_Hotels, COUNT(*) AS skolko
FROM [bigdata].[dbo].[Hotels]
GROUP BY stars
ORDER BY skolko DESC;

-- 0.4 Ссылки: в Hotels они должны быть без параметров (метку партнёра и даты
--     приклеивает сам сайт), поэтому при переносе хвост после "?" отрезается.
SELECT SUM(CASE WHEN hotel_url LIKE '%?%' THEN 1 ELSE 0 END) AS s_parametrami,
       SUM(CASE WHEN hotel_url IS NOT NULL AND hotel_url NOT LIKE '%?%' THEN 1 ELSE 0 END) AS chistyh,
       SUM(CASE WHEN hotel_url IS NULL THEN 1 ELSE 0 END) AS pustyh
FROM [bigdata].[dbo].[Hotels];

-- 0.5 Сколько строк в источнике и сколько среди них разных гостиниц: на один
--     hotel_id в hotels_select приходится несколько строк (разные даты и цены),
--     а в Hotels это первичный ключ.
SELECT COUNT(*) AS strok_vsego,
       COUNT(DISTINCT TRY_CAST(hotel_id AS BIGINT)) AS raznyh_gostinic
FROM [hotels_ru].[dbo].[hotels_select]
WHERE hotel_info IS NOT NULL
  AND hotel_info NOT LIKE '%404%'
  AND ISJSON(hotel_info) = 1;

/* ===========================================================================
   ШАГ 0.6. Словарь типов жилья: русское название -> код API
   ===========================================================================
   В hotels_select тип лежит по-русски (type_hotel: "Гостиница", "Хостел"), а в
   types_json нужен код API. Словарь не выдумываем, а снимаем с уже заполненных
   строк Hotels через ту же функцию перевода, которой пользуется сайт. Если одному
   названию отвечает несколько кодов, берём самый частый.

   ВНИМАНИЕ: одного этого словаря мало. Совпадают только 7 названий из 15, а самое
   массовое "Гостиница" не совпадает ни с чем: функция переводит 'hotel' как
   "Отель". Явные соответствия для остальных собраны в fix_types_json.sql — при
   следующем переносе словарь стоит брать оттуда, а не только отсюда. */

IF OBJECT_ID('tempdb..#type_map') IS NOT NULL DROP TABLE #type_map;

SELECT m.ru_name, m.code
INTO #type_map
FROM (
    SELECT [z217499].[dbo].[fn_GetAccommodationTypeRu](t.code) AS ru_name,
           t.code,
           ROW_NUMBER() OVER (
               PARTITION BY [z217499].[dbo].[fn_GetAccommodationTypeRu](t.code)
               ORDER BY t.cnt DESC, t.code) AS rn
    FROM (
        SELECT JSON_VALUE(types_json, '$[0]') AS code, COUNT(*) AS cnt
        FROM [bigdata].[dbo].[Hotels]
        WHERE types_json IS NOT NULL
        GROUP BY JSON_VALUE(types_json, '$[0]')
    ) AS t
    WHERE t.code IS NOT NULL AND t.code <> ''
) AS m
WHERE m.rn = 1;

SELECT ru_name, code FROM #type_map ORDER BY ru_name;

/* ===========================================================================
   ШАГ 0.7. Справочник городов для locality
   ===========================================================================
   Адрес в hotel_info лежит одной строкой, разобрать её на компоненты надёжно
   нельзя. Зато есть координаты: берём ближайший город в радиусе 25 км — тем же
   способом, каким сайт считает гостиницы вокруг городов (NearbyHotelsRadiusKm).
   Название берём из справочника: в счётчике городов locality сравнивается именно
   со справочным написанием. */

IF OBJECT_ID('tempdb..#city') IS NOT NULL DROP TABLE #city;

SELECT c.city_id, c.city,
       TRY_CAST(c.lat_city AS FLOAT) AS lat,
       TRY_CAST(c.lng_city AS FLOAT) AS lon
INTO #city
FROM [z217499].[dbo].[city] AS c
WHERE c.city IS NOT NULL AND LTRIM(RTRIM(c.city)) <> ''
  AND TRY_CAST(c.lat_city AS FLOAT) BETWEEN -90 AND 90
  AND TRY_CAST(c.lng_city AS FLOAT) BETWEEN -180 AND 180;

-- Без индекса подбор ближайшего города превращается в полный перебор справочника
-- на каждую гостиницу.
CREATE CLUSTERED INDEX IX_city_lat ON #city (lat, lon);

SELECT COUNT(*) AS gorodov_v_spravochnike FROM #city;

/* ===========================================================================
   ШАГ 1. Подготовка строк в #stage
   ===========================================================================
   Самая долгая часть: разбор JSON и подбор ближайшего города для каждой гостиницы.
   Идёт БЕЗ транзакции и пишет только в tempdb — Hotels при этом не блокируется.

   Здесь же схлопываются дубли источника: из нескольких строк одной гостиницы
   берётся самая полная (сперва с фотографиями, потом с ценой, потом с самым
   длинным hotel_info).

   NOLOCK в проверке "уже есть в Hotels" — сознательно: это предварительный отсев,
   чтобы не считать города для тех, кто и так на месте. Настоящая проверка стоит
   в шаге 3, в той же транзакции, что и вставка. */

IF OBJECT_ID('tempdb..#stage') IS NOT NULL DROP TABLE #stage;

;WITH src AS (
    SELECT s.hotel_id, s.hotel_info, s.images_all, s.price, s.currency,
           s.stars, s.type_hotel, s.url_,
           ROW_NUMBER() OVER (
               PARTITION BY TRY_CAST(s.hotel_id AS BIGINT)
               ORDER BY CASE WHEN ISJSON(s.images_all) = 1
                              AND JSON_QUERY(s.images_all, '$[0]') IS NOT NULL
                             THEN 0 ELSE 1 END,
                        CASE WHEN s.price IS NOT NULL THEN 0 ELSE 1 END,
                        LEN(s.hotel_info) DESC) AS rn
    FROM [hotels_ru].[dbo].[hotels_select] AS s
    WHERE s.hotel_info IS NOT NULL
      AND s.hotel_info NOT LIKE '%404%'
      AND ISJSON(s.hotel_info) = 1
      AND TRY_CAST(s.hotel_id AS BIGINT) IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM [bigdata].[dbo].[Hotels] AS h WITH (NOLOCK)
                      WHERE h.hotel_id = TRY_CAST(s.hotel_id AS BIGINT))
)
SELECT
    CAST(TRY_CAST(s.hotel_id AS BIGINT) AS BIGINT)                          AS hotel_id,
    CAST(NULLIF(LEFT(s.url_, CHARINDEX('?', s.url_ + '?') - 1), '') AS NVARCHAR(2000)) AS hotel_url,
    geo.lat                                                                 AS lat,
    geo.lon                                                                 AS lon,
    CAST(NULLIF(TRY_CAST(s.stars AS INT), 0) AS NVARCHAR(40))               AS stars,
    TRY_CAST(JSON_VALUE(s.hotel_info, '$.ratings.rating') AS FLOAT)         AS rating,

    CAST((SELECT 'ru' AS locale, JSON_VALUE(s.hotel_info, '$.name') AS [value]
          FOR JSON PATH) AS NVARCHAR(MAX))                                  AS names_json,

    -- JSON_QUERY тут обязан быть самым внешним выражением колонки: FOR JSON вставляет
    -- его результат вложенным JSON только в этом случае. Обёрнутый, например, в CASE,
    -- он теряет пометку "это JSON", и массив уезжает в документ экранированной строкой
    -- ("components":"[{\"kind\":...}]") — проверено на живых данных. Поэтому выбор
    -- города спрятан внутрь аргумента, а не снаружи.
    CAST((SELECT 'ru' AS locale,
                 JSON_VALUE(s.hotel_info, '$.location.address') AS formatted,
                 JSON_QUERY(COALESCE('[{"kind":"locality","value":"' +
                                      STRING_ESCAPE(near_city.city, 'json') + '"}]',
                                     '[]')) AS components
          FOR JSON PATH) AS NVARCHAR(MAX))                                  AS addresses_json,

    CAST(CASE WHEN tm.code IS NOT NULL
              THEN JSON_QUERY('["' + STRING_ESCAPE(tm.code, 'json') + '"]') END
         AS NVARCHAR(MAX))                                                  AS types_json,

    CAST(CASE WHEN ISJSON(s.images_all) = 1 THEN s.images_all END AS NVARCHAR(MAX)) AS images_json,

    TRY_CAST(s.price AS DECIMAL(10, 2))                                     AS price,
    CAST(NULLIF(LTRIM(RTRIM(s.currency)), '') AS VARCHAR(3))                AS currency,
    TRY_CAST(JSON_VALUE(s.hotel_info, '$.total_review_count') AS INT)       AS total_review_count,
    CAST(JSON_VALUE(s.hotel_info, '$.check_in.from') AS NVARCHAR(100))      AS check_in,
    CAST(JSON_VALUE(s.hotel_info, '$.check_out.until') AS NVARCHAR(100))    AS check_out,
    CAST(N'RU' AS NVARCHAR(20))                                             AS country_code,
    CAST(feat.boolean_features_json AS NVARCHAR(MAX))                       AS boolean_features_json,
    CAST(near_city.city AS NVARCHAR(500))                                   AS locality
INTO #stage
FROM src AS s
LEFT JOIN #type_map AS tm
       -- COLLATE с обеих сторон: временная таблица живёт в tempdb со своей
       -- сортировкой, и сравнение с колонкой источника иначе падает
       -- ("Cannot resolve the collation conflict"). Именно CI_AS: у источника
       -- сортировка регистрозависимая, и "Гостиница" не совпала бы с "гостиница".
       ON tm.ru_name COLLATE Cyrillic_General_CI_AS =
          LTRIM(RTRIM(s.type_hotel)) COLLATE Cyrillic_General_CI_AS
CROSS APPLY (
    SELECT TRY_CAST(JSON_VALUE(s.hotel_info, '$.location.lat') AS FLOAT) AS lat,
           TRY_CAST(JSON_VALUE(s.hotel_info, '$.location.lon') AS FLOAT) AS lon
) AS geo
CROSS APPLY (
    -- 25 км — это 0.225 градуса широты; по долготе градус тем короче, чем дальше
    -- на север, отсюда косинус (та же формула, что в запросах сайта).
    --
    -- CASE вокруг Point не лишний: на координатах вне допустимых пределов он падает
    -- с ошибкой, а порядок вычисления CROSS APPLY и WHERE не гарантирован.
    SELECT 25.0 / 111.0 AS d_lat,
           25.0 / (111.0 * CASE WHEN COS(RADIANS(geo.lat)) > 0.1
                                THEN COS(RADIANS(geo.lat)) ELSE 0.1 END) AS d_lon,
           CASE WHEN geo.lat BETWEEN -90 AND 90 AND geo.lon BETWEEN -180 AND 180
                THEN geography::Point(geo.lat, geo.lon, 4326) END AS point
) AS box
OUTER APPLY (
    -- Ближайший город в радиусе 25 км: сначала прямоугольник по координатам
    -- (по нему работает индекс), потом честное расстояние по геосфере.
    SELECT TOP (1) c.city
    FROM #city AS c
    WHERE c.lat BETWEEN geo.lat - box.d_lat AND geo.lat + box.d_lat
      AND c.lon BETWEEN geo.lon - box.d_lon AND geo.lon + box.d_lon
      AND geography::Point(c.lat, c.lon, 4326).STDistance(box.point) <= 25000
    ORDER BY geography::Point(c.lat, c.lon, 4326).STDistance(box.point)
) AS near_city
OUTER APPLY (
    -- Массив строк, как в существующих строках: ["wi_fi","pool",…]. Берём главные
    -- удобства (is_important) — их идентификаторы совпадают со словарём, по которому
    -- на сайте считаются фасеты. Колонка названа amenity_id, а не id: короткое "id"
    -- в схеме OPENJSON ... WITH разбор не принимает.
    SELECT JSON_QUERY('[' + STRING_AGG('"' + STRING_ESCAPE(amen.amenity_id, 'json') + '"', ',') + ']') AS boolean_features_json
    FROM (
        SELECT DISTINCT a.amenity_id
        FROM OPENJSON(s.hotel_info, '$.amenities.groups') AS g
        CROSS APPLY OPENJSON(g.[value], '$.amenities')
            WITH (amenity_id NVARCHAR(200) '$.id', is_important BIT '$.is_important') AS a
        WHERE a.is_important = 1 AND a.amenity_id IS NOT NULL AND a.amenity_id <> ''
    ) AS amen
) AS feat
WHERE s.rn = 1
  -- Без координат гостиница на сайте не ищется вовсе: и выдача, и карта, и счётчики
  -- городов работают через lat/lon.
  AND geo.lat BETWEEN -90 AND 90
  AND geo.lon BETWEEN -180 AND 180;

-- hotel_id после SELECT ... INTO считается допускающим NULL (из-за TRY_CAST),
-- а первичный ключ этого не терпит — объявляем колонку NOT NULL явно.
ALTER TABLE #stage ALTER COLUMN hotel_id BIGINT NOT NULL;
ALTER TABLE #stage ADD PRIMARY KEY (hotel_id);

SELECT COUNT(*) AS podgotovleno,
       SUM(CASE WHEN locality IS NULL THEN 1 ELSE 0 END)    AS bez_goroda,
       SUM(CASE WHEN images_json IS NULL THEN 1 ELSE 0 END) AS bez_foto,
       SUM(CASE WHEN types_json IS NULL THEN 1 ELSE 0 END)  AS bez_tipa,
       SUM(CASE WHEN hotel_url IS NULL THEN 1 ELSE 0 END)   AS bez_ssylki
FROM #stage;

/* ===========================================================================
   ШАГ 2. Предпросмотр: ровно то, что будет вставлено
   =========================================================================== */

SELECT TOP (20) * FROM #stage ORDER BY hotel_id;

/* ===========================================================================
   ШАГ 3. Перенос порциями
   ===========================================================================
   Каждая порция — своя короткая транзакция: задания агента ждут доли секунды,
   а не всю вставку целиком. Порция сперва изымается из #stage (DELETE ... OUTPUT),
   поэтому цикл не может зациклиться, даже если что-то пойдёт не так.

   TRY/CATCH — ради того самого случая, с которого всё началось: при ошибке
   транзакция откатывается здесь же, а не остаётся висеть с блокировками. */

IF OBJECT_ID('tempdb..#inserted_hotels') IS NOT NULL DROP TABLE #inserted_hotels;
CREATE TABLE #inserted_hotels (hotel_id BIGINT NOT NULL PRIMARY KEY);

IF OBJECT_ID('tempdb..#portion') IS NOT NULL DROP TABLE #portion;
SELECT TOP (0) * INTO #portion FROM #stage;

DECLARE @batch INT = 2000;      -- строк в порции
DECLARE @pause CHAR(12) = '00:00:00.200';  -- пауза между порциями, чтобы пропустить агента
DECLARE @taken INT, @inserted INT, @vsego INT = 0;

WHILE 1 = 1
BEGIN
    TRUNCATE TABLE #portion;

    DELETE TOP (@batch) FROM #stage
    OUTPUT deleted.* INTO #portion;

    SET @taken = @@ROWCOUNT;
    IF @taken = 0 BREAK;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [bigdata].[dbo].[Hotels]
            (hotel_id, hotel_url, lat, lon, stars, rating,
             names_json, addresses_json, types_json, images_json,
             price, currency, total_review_count,
             check_in, check_out, country_code, boolean_features_json)
        OUTPUT inserted.hotel_id INTO #inserted_hotels (hotel_id)
        SELECT p.hotel_id, p.hotel_url, p.lat, p.lon, p.stars, p.rating,
               p.names_json, p.addresses_json, p.types_json, p.images_json,
               p.price, p.currency, p.total_review_count,
               p.check_in, p.check_out, p.country_code, p.boolean_features_json
        FROM #portion AS p
        -- Проверка здесь, а не в #stage: между подготовкой и вставкой гостиницу мог
        -- добавить кто-то ещё (те же задания агента).
        WHERE NOT EXISTS (SELECT 1 FROM [bigdata].[dbo].[Hotels] AS h
                          WHERE h.hotel_id = p.hotel_id);

        SET @inserted = @@ROWCOUNT;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;

        -- Порция уже изъята из #stage, поэтому возвращаем её обратно: иначе строки
        -- потерялись бы молча.
        INSERT INTO #stage SELECT * FROM #portion;

        DECLARE @err NVARCHAR(2000) = ERROR_MESSAGE();
        RAISERROR('Порция не перенесена, строки возвращены в #stage. Ошибка: %s', 16, 1, @err);
        BREAK;
    END CATCH;

    SET @vsego += @inserted;

    DECLARE @progress NVARCHAR(200) =
        N'Перенесено ' + CAST(@vsego AS NVARCHAR(20)) +
        N', в очереди ' + CAST((SELECT COUNT(*) FROM #stage) AS NVARCHAR(20));
    RAISERROR(@progress, 0, 1) WITH NOWAIT;   -- показывает прогресс сразу, а не в конце

    WAITFOR DELAY @pause;
END;

/* ===========================================================================
   ШАГ 4. Проверка перенесённого
   =========================================================================== */

SELECT COUNT(*) AS perenesli FROM #inserted_hotels;
SELECT COUNT(*) AS ostalos_v_ocheredi FROM #stage;   -- не 0 -> перенос прервался

SELECT TOP (20)
       h.hotel_id, h.hotel_url, h.lat, h.lon, h.stars, h.price, h.currency, h.country_code,
       JSON_VALUE(h.types_json, '$[0]')                    AS type_code,
       JSON_VALUE(h.names_json, '$[0].value')              AS name_ru,
       JSON_VALUE(h.addresses_json, '$[0].formatted')      AS address_ru,
       JSON_VALUE(h.addresses_json, '$[0].components[0].value') AS locality,
       JSON_VALUE(h.images_json, '$[0].url_template')      AS pervoe_foto,
       h.boolean_features_json
FROM [bigdata].[dbo].[Hotels] AS h
JOIN #inserted_hotels AS ins ON ins.hotel_id = h.hotel_id
ORDER BY h.hotel_id DESC;

-- Планы запросов выдачи строятся по статистике, а она после массовой вставки
-- устарела. Перестраивать индексы не нужно, а статистику стоит обновить.
-- UPDATE STATISTICS [bigdata].[dbo].[Hotels] WITH FULLSCAN;

/* ===========================================================================
   Что у новых строк будет неполным

   hotel_url  — из hotels_select.url_ без параметров: метку партнёра и даты
                приклеивает сам сайт. Пусто там, где url_ пуст: у таких гостиниц
                не будет кнопки "Подробнее".

   stars      — из hotels_select.stars; 0 превращается в NULL ("звёзд нет").

   types_json — из type_hotel по словарю шага 0.6. Чего в словаре нет — остаётся
                NULL, и фильтр по типу жилья такие гостиницы не покажет.

   locality   — ближайший город из справочника. Буквально ближайший: у гостиницы
                в селе под городом это будет село, а не город. Адрес такой и есть,
                но в счётчике большого города она не появится; поиск по радиусу и
                карта видят её в любом случае — они работают по lat/lon.

   value_features_json — пусто. Сайт эту колонку нигде не читает.

   price_updated_at    — пусто. Ставить туда текущее время значило бы "цена
                свежая", а она ровно такая, какой лежит в hotels_select. Есть в
                источнике своя отметка времени — добавьте её в #stage и в список
                колонок шага 3.
   =========================================================================== */
