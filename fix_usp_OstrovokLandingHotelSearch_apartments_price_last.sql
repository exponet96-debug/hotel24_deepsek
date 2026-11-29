-- ============================================================================
-- Выдача Островка: без апартаментов, гостиницы без цены — в конец
-- (usp_OstrovokLandingHotelSearch)
--
-- То же правило, что уже стоит у выдачи по фиду Яндекса (см.
-- fix_usp_LandingHotelSearch_no_apartments.sql, её текст в шапке
-- fix_usp_LandingHotelSearch_fresh_price.sql): в обычной выдаче лендинга и
-- страницы города апартаменты не показываются. Страница про гостиницы, а
-- апартаменты — отдельный тип жилья. По фиду Островка идут города стран СНГ и
-- Закавказья, и там этого правила до сих пор не было — апартаменты попадали в
-- выдачу наравне с гостиницами.
--
-- Правило действует, только пока тип не выбран. Отметил человек "Апартаменты"
-- в фильтре "Тип размещения" — показываем, как и любой другой выбранный тип.
-- Сам пункт из сайдбара никуда не девается и счётчик у него прежний: списки
-- фильтров (result set 1, 2 и 5) считаются по #cand, до этого условия.
--
-- Условие стоит в двух местах — в total_count (result set 3) и в отборе
-- страницы (result set 4). Это ровно те два запроса, которые видит посетитель:
-- "всего найдено", число страниц и сами карточки. Если поставить его в одном,
-- счётчик разойдётся с выдачей.
--
-- Проверяются ДВА значения, и это не перестраховка. Тип приходит из
-- fn_GetAccommodationTypeRu(kind): обычно это "Апартаменты", но в #kinds у
-- функции есть запасной выход — вернула пустую строку, подставляется исходный
-- kind как есть, то есть английское "apartment". Проверка одного русского
-- названия пропустила бы такие строки.
--
-- "Апарт-отель" (kind = apart-hotel) под правило НЕ попадает — сравнение
-- строгое, на равенство, а не по вхождению. Это гостиница, а не квартира, и в
-- выдаче она остаётся.
--
-- Пошаговый радиус считает ТОЛЬКО то, что попадёт в выдачу, — апартаменты в
-- счёт не идут. Иначе правило ломает страницу там, где апартаментов много: на
-- Минске в радиусе набиралось 168 строк, цикл на них останавливался, правило
-- снимало 155, и посетитель видел 13 карточек вместо восьмидесяти. Разбор — у
-- самого счётчика в цикле.
--
-- У выдачи Яндекса (usp_LandingHotelSearch) тот же изъян остаётся: там цикл
-- по-прежнему считает апартаменты подходящими. Правится так же, отдельным
-- файлом — здесь не трогаем.
--
-- Карту (MapMove.ashx) не трогает — там своё условие источника, и у Яндекса
-- апартаменты на карте тоже остались.
--
-- ВТОРАЯ ПРАВКА В ЭТОМ ЖЕ ФАЙЛЕ: гостиница без цены уходит в конец выдачи, при
-- любой сортировке. Разбор — у самого ORDER BY ниже. Из выдачи она не
-- пропадает и из "всего найдено" не выпадает: меняется только порядок.
--
-- Файл содержит ПОЛНЫЙ текст процедуры и заменяет
-- usp_OstrovokLandingHotelSearch.sql. Разворачивать в базе bigdata, как и
-- прежнюю. Параметры не менялись — со стороны сайта ничего делать не нужно,
-- деплой для этой правки не требуется.
-- ============================================================================

-- Процедура выдачи лендинга по фиду Островка: [bigdata].[dbo].[PartnerFeed].
--
-- Зачем отдельная процедура, а не запрос из кода: у процедуры свой план в кэше, а батч,
-- который собирался строкой в VB, компилировался заново на каждый заход. На странице это
-- было видно прямо в диагностическом счётчике — 1890 мс на прогретом кэше приложения.
--
-- Аналог usp_LandingHotelSearch, тот же набор и порядок result set'ов, чтобы читающий код
-- был общим (см. HotelsDb.SearchOstrovokLandingHotelsPage):
--   1) доступные звёзды + счётчик;
--   2) доступные типы размещения + счётчик;
--   3) total_count с учётом выбранных фильтров;
--   4) страница выдачи;
--   5) доступные удобства + счётчик;
--   6) фактический радиус поиска.
--
-- Чем отличается от usp_LandingHotelSearch:
--   * радиус наращивается шагами так же, как в usp_LandingHotelSearch, но кандидаты
--     отбираются по geo_location через пространственный индекс, а не по bbox;
--   * оценок гостей в фиде нет вовсе (нет ни колонки рейтинга, ни числа отзывов), поэтому
--     параметра @minRating нет, а 'rating_desc' в @sortBy работает как сортировка по
--     расстоянию;
--   * координаты и расстояние берутся из geo_location (geography), а не из latitude/longitude:
--     так не нужно полагаться на тип этих колонок.
--
-- Три вещи, из-за которых запрос был медленным, и как они решены здесь:
--
--   1. images_json НЕ попадает в таблицу кандидатов. Это самый большой блоб в строке, а
--      кандидатов в радиусе бывают тысячи — SELECT INTO тащил их все в tempdb ради восьми
--      ссылок на двадцати строках страницы. Фото достаются в самом конце, джойном к
--      PartnerFeed по hid только для строк текущей страницы. Тот же вывод, что был сделан
--      для usp_LandingHotelSearch, см. fix_usp_LandingHotelSearch_first_image_only.sql.
--
--   2. fn_GetAccommodationTypeRu вызывается один раз на РАЗНЫЙ kind, а не на каждую строку.
--      Скалярная функция в списке выборки выполняется построчно и лишает план
--      параллелизма; разных kind в фиде десятки, строк — тысячи. Отсюда #kinds.
--
--   3. Радиус проверяется прямым вызовом geo_location.STDistance(@center) в WHERE —
--      только такое условие оптимизатор умеет подставить под пространственный индекс
--      (add_partnerfeed_indexes.sql). CROSS APPLY с тем же вызовом остался ради колонки
--      distance_km: метод считается дважды, но второй раз — уже для строк в радиусе.
--
-- Проверка наличия фото — по DATALENGTH, а не разбором OPENJSON и не через LEN: нужно
-- только отличить заполненный массив от NULL и от '[]', а и разбор JSON, и LEN ради этого
-- читали бы блоб целиком на каждой строке-кандидате.
--
-- Слаг города для адреса отеля на Островке процедура не считает: его подбирает сайт по
-- region_name из кэшированного справочника на страну (см.
-- HotelsDb.GetCitySlugsByNameForCountry). Раньше это был OUTER APPLY с TOP 1 по таблице
-- городов на каждую строку-кандидата, причём с COLLATE на самой колонке, то есть
-- несаргабельный поиск, повторённый тысячи раз.

USE [bigdata]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_OstrovokLandingHotelSearch]
    @centerLat     FLOAT,
    @centerLng     FLOAT,
    @maxRadiusKm   FLOAT,
    @countryCode   NVARCHAR(10),
    /* Сколько гостиниц достаточно, чтобы перестать расширять радиус. Как у
       usp_LandingHotelSearch, и значение то же — 80. */
    @targetCount   INT            = 80,
    @starsCsv      NVARCHAR(50)   = NULL,
    @typesCsv      NVARCHAR(MAX)  = NULL,
    @amenitiesCsv  NVARCHAR(MAX)  = NULL,
    @priceMin      DECIMAL(18, 2) = NULL,
    @priceMax      DECIMAL(18, 2) = NULL,
    @sortBy        NVARCHAR(20)   = 'distance',
    @pageNumber    INT            = 1,
    @pageSize      INT            = 20
AS
BEGIN
    -- Без NOCOUNT каждый SELECT INTO и DROP TABLE отдаёт клиенту сообщение о числе строк,
    -- и читающий код, идущий по result set'ам через NextResult, может на них сбиться.
    SET NOCOUNT ON;

    IF @pageSize IS NULL OR @pageSize < 1 SET @pageSize = 20;
    IF @pageNumber IS NULL OR @pageNumber < 1 SET @pageNumber = 1;
    IF @sortBy IS NULL OR @sortBy = N'' SET @sortBy = N'distance';

    IF @targetCount IS NULL OR @targetCount < 1 SET @targetCount = 80;

    DECLARE @center          GEOGRAPHY = geography::Point(@centerLat, @centerLng, 4326);
    DECLARE @offset          INT       = (@pageNumber - 1) * @pageSize;

    /* ------------------------------------------------------------------
       Шаги радиуса — тот же приём и те же значения, что в
       usp_LandingHotelSearch (fix_usp_LandingHotelSearch_target_count_80.sql):
       0.5, 1, 3, 6, 12, 24, 48 км и сам потолок последним шагом. Потолок —
       меньшее из запрошенного радиуса и 100 км.

       Зачем: в плотном городе гостиниц в пределах километра уже больше, чем
       нужно странице, а поиск сразу по полному радиусу поднимает тысячи строк
       фида — и дальше по ним считаются фасеты и страница. Замер показывал
       25 тысяч обращений к таблице на один заход по Минску.

       При ЛЮБОМ выбранном фильтре шагов нет: сразу весь радиус одним запросом.
       Иначе цикл остановился бы, набрав @targetCount гостиниц в маленьком
       радиусе, и число страниц считалось бы по этой узкой выборке, хотя
       подходящих гостиниц дальше от центра больше. Та же причина и та же
       развилка, что в usp_LandingHotelSearch.
       ------------------------------------------------------------------ */
    DECLARE @stepRadiusCapKm     FLOAT = 100.0;
    DECLARE @effectiveMaxRadiusKm FLOAT =
        IIF(@maxRadiusKm < @stepRadiusCapKm, @maxRadiusKm, @stepRadiusCapKm);

    DECLARE @hasActiveFilter BIT = CASE
        WHEN NULLIF(LTRIM(RTRIM(@starsCsv)), N'') IS NOT NULL
          OR NULLIF(LTRIM(RTRIM(@typesCsv)), N'') IS NOT NULL
          OR NULLIF(LTRIM(RTRIM(@amenitiesCsv)), N'') IS NOT NULL
          OR @priceMin IS NOT NULL
          OR @priceMax IS NOT NULL
        THEN 1 ELSE 0 END;

    DECLARE @steps TABLE (radius_km FLOAT PRIMARY KEY);

    IF @hasActiveFilter = 1
    BEGIN
        INSERT INTO @steps (radius_km) VALUES (@effectiveMaxRadiusKm);
    END
    ELSE
    BEGIN
        INSERT INTO @steps (radius_km)
        SELECT DISTINCT v.radius_km
        FROM (VALUES (0.5), (1.0), (3.0), (6.0), (12.0), (24.0), (48.0), (@effectiveMaxRadiusKm)) AS v(radius_km)
        WHERE v.radius_km <= @effectiveMaxRadiusKm;
    END

    DECLARE @radiusKm       FLOAT = @effectiveMaxRadiusKm;
    DECLARE @radiusMeters   FLOAT;
    DECLARE @candidateCount INT   = 0;

    /* ------------------------------------------------------------------
       1. Кандидаты радиуса, шагами. Только скаляры: images_json сюда не берём.
       Типы колонок наследуются от источника (SELECT INTO с заведомо ложным
       условием создаёт пустую таблицу нужной формы) — объявлять их своими
       руками значило бы угадывать схему фида.

       Про DATALENGTH вместо LEN: images_json — блоб, и LEN обязана прочитать
       его целиком (ей нужно отбросить концевые пробелы), тогда как длину блоба
       сервер знает и без чтения значения. Смысл условия тот же: отличить
       заполненный массив от пустого '[]'. Четыре байта — это и есть '[]' в
       nvarchar; массив хотя бы с одной ссылкой длиннее в любой кодировке.

       Про расстояние: в условии стоит прямой вызов метода, а не d.[dist] из
       CROSS APPLY. Разница не косметическая — пространственный индекс
       (add_partnerfeed_indexes.sql) оптимизатор подставляет только под условие
       вида geo.STDistance(@point) <= @value. Метод из-за этого считается
       дважды, второй раз ради колонки distance_km, но уже только для строк,
       попавших в радиус.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#cand') IS NOT NULL DROP TABLE #cand;

    SELECT
        pf.[hid],
        pf.[id_slug],
        pf.[region_name],
        pf.[region_country_code],
        pf.[name],
        pf.[address],
        pf.[star_rating],
        pf.[kind],
        pf.[price],
        pf.[currency],
        pf.[check_in_time],
        pf.[check_out_time],
        pf.[serp_filters_json],
        pf.[geo_location].Lat        AS lat,
        pf.[geo_location].Long       AS lon,
        d.[dist] / 1000.0            AS distance_km
    INTO #cand
    FROM [bigdata].[dbo].[PartnerFeed] AS pf
    CROSS APPLY (SELECT pf.[geo_location].STDistance(@center) AS [dist]) AS d
    WHERE 1 = 0;

    WHILE EXISTS (SELECT 1 FROM @steps)
    BEGIN
        SELECT TOP (1) @radiusKm = [radius_km] FROM @steps ORDER BY [radius_km] ASC;
        DELETE FROM @steps WHERE [radius_km] = @radiusKm;

        SET @radiusMeters = @radiusKm * 1000.0;

        TRUNCATE TABLE #cand;

        INSERT INTO #cand
        SELECT
            pf.[hid],
            pf.[id_slug],
            pf.[region_name],
            pf.[region_country_code],
            pf.[name],
            pf.[address],
            pf.[star_rating],
            pf.[kind],
            pf.[price],
            pf.[currency],
            pf.[check_in_time],
            pf.[check_out_time],
            pf.[serp_filters_json],
            pf.[geo_location].Lat        AS lat,
            pf.[geo_location].Long       AS lon,
            d.[dist] / 1000.0            AS distance_km
        FROM [bigdata].[dbo].[PartnerFeed] AS pf
        CROSS APPLY (SELECT pf.[geo_location].STDistance(@center) AS [dist]) AS d
        WHERE pf.[region_country_code] = @countryCode
          AND pf.[geo_location] IS NOT NULL
          AND ISNULL(pf.[deleted], 0) = 0
          AND ISNULL(pf.[is_closed], 0) = 0
          /* Цены в кандидатах НЕ требуем. У целых стран её в выгрузке нет вовсе:
             по Украине 8415 строк и ровно ноль с ценой, и безусловное
             "pf.[price] IS NOT NULL" делало любой украинский лендинг пустым при
             полном фиде. Это то же правило, что уже действует у выдачи Яндекса
             (fix_usp_LandingHotelSearch_price_optional_abroad.sql): цена
             обязательна только в России, а эта процедура Россию не обслуживает
             вовсе — она работает лишь по странам из
             HotelsDb.OstrovokCountryIsoCodes.

             Карточка без цены ничего не ломает: строка цены выводится только
             когда цена есть, а на странице поиска цена и так приходит живой из
             API партнёра, а не из выгрузки. */
          /* Гостиница без цены проходит любой выбранный диапазон, а не
             отсекается им — так же, как в usp_LandingHotelSearch. Иначе фильтр
             цены выкашивал бы всю страну, у которой цен нет. */
          AND (@priceMin IS NULL OR pf.[price] IS NULL OR pf.[price] >= @priceMin)
          AND (@priceMax IS NULL OR pf.[price] IS NULL OR pf.[price] <= @priceMax)
          AND pf.[images_json] IS NOT NULL
          AND DATALENGTH(pf.[images_json]) > 4
          AND pf.[geo_location].STDistance(@center) <= @radiusMeters;

        /* (ИСПРАВЛЕНО) Считаем только то, что реально попадёт в выдачу, — то есть БЕЗ
           апартаментов, пока тип не выбран. Раньше здесь стоял COUNT(*) по всему #cand, и
           на Минске это ломало страницу: в радиусе набиралось 168 строк, цикл на них
           останавливался, а дальше правило апартаментов снимало 155 из них, и посетитель
           видел 13 карточек вместо восьмидесяти. Радиус теперь растёт, пока не наберётся
           @targetCount именно гостиниц.

           Признак апартаментов тот же, что в условии выдачи ниже, и считается так же, как
           в #kinds: функция зовётся по одному разу на разный kind, а не на строку.
           Проверяются и русское название, и исходный kind — у #kinds есть запасной выход
           на сам kind, когда функция вернула пустую строку.

           Платой может стать более дальний радиус там, где гостиниц мало: цикл дойдёт до
           потолка. Это честнее пустой страницы, и ровно то же самое уже происходит при
           любом выбранном фильтре (см. @hasActiveFilter — там шаг сразу один, на весь
           радиус). */
        SELECT @candidateCount = COUNT(*)
        FROM #cand AS c
        LEFT JOIN (
            SELECT k.[kind],
                   ISNULL(
                       NULLIF([z217499].[dbo].[fn_GetAccommodationTypeRu](LOWER(k.[kind]))
                                  COLLATE SQL_Latin1_General_CP1_CI_AS, N''),
                       k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS) AS type_hotel
            FROM (SELECT DISTINCT c2.[kind] FROM #cand AS c2) AS k
        ) AS kk
            ON kk.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
             = c.[kind]  COLLATE SQL_Latin1_General_CP1_CI_AS
        WHERE NULLIF(LTRIM(RTRIM(@typesCsv)), N'') IS NOT NULL
           OR (LOWER(ISNULL(kk.[type_hotel], N'')) <> N'апартаменты'
               AND LOWER(ISNULL(c.[kind], N'')) <> N'apartment');

        IF @candidateCount >= @targetCount
            BREAK;
    END

    CREATE CLUSTERED INDEX [IX_cand_distance] ON #cand ([distance_km]);

    /* ------------------------------------------------------------------
       2. Русское название типа — по одному вызову функции на разный kind.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#kinds') IS NOT NULL DROP TABLE #kinds;

    SELECT
        k.[kind],
        ISNULL(
            NULLIF([z217499].[dbo].[fn_GetAccommodationTypeRu](LOWER(k.[kind]))
                       COLLATE SQL_Latin1_General_CP1_CI_AS, N''),
            k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS) AS type_hotel
    INTO #kinds
    FROM (SELECT DISTINCT c.[kind] FROM #cand AS c) AS k;

    /* ------------------------------------------------------------------
       Result set 1: доступные звёзды + счётчик.
       Фасеты считаются по кандидатам радиуса с учётом цены, но без учёта
       самих звёзд/типов/удобств — иначе счётчики скакали бы при каждом
       щелчке по чекбоксу (тот же замысел, что в
       fix_usp_LandingHotelSearch_stable_facets.sql).
       ------------------------------------------------------------------ */
    SELECT c.[star_rating] AS star_value, COUNT(*) AS hotel_count
    FROM #cand AS c
    WHERE c.[star_rating] IS NOT NULL AND c.[star_rating] > 0
    GROUP BY c.[star_rating]
    ORDER BY c.[star_rating];

    /* Result set 2: доступные типы + счётчик. */
    SELECT k.[type_hotel], COUNT(*) AS hotel_count
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE k.[type_hotel] IS NOT NULL AND LTRIM(RTRIM(k.[type_hotel])) <> N''
    GROUP BY k.[type_hotel]
    ORDER BY COUNT(*) DESC;

    /* Result set 3: total_count — уже с учётом выбранных фильтров.

       COLLATE с обеих сторон сравнения типа обязателен: type_hotel приходит из функции базы
       z217499, STRING_SPLIT — из bigdata, и без явной сортировки запрос падает конфликтом
       сортировок при ЛЮБОМ вызове, даже когда @typesCsv на самом деле NULL (сортировка
       проверяется при компиляции). */
    SELECT COUNT(*) AS total_count
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE (@starsCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsv, ',') s
              WHERE TRY_CAST(s.[value] AS INT) = c.[star_rating]))
      AND (@typesCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsv, ',') tp
              WHERE LOWER(tp.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS
                  = LOWER(k.[type_hotel]) COLLATE SQL_Latin1_General_CP1_CI_AS))
      /* (НОВОЕ) Апартаменты в обычной выдаче не показываем — только когда тип выбран
         явно в фильтре. Пустая строка в @typesCsv считается "не выбрано" (тот же
         NULLIF, что у @hasActiveFilter выше), иначе пробел в параметре снял бы правило.
         Проверяются и русское название, и исходный kind: у #kinds есть запасной выход на
         сам kind, когда функция вернула пустую строку. "Апарт-отель" не исключается —
         сравнение строгое, это гостиница, а не квартира. */
      AND (NULLIF(LTRIM(RTRIM(@typesCsv)), N'') IS NOT NULL
           OR (LOWER(ISNULL(k.[type_hotel], N'')) <> N'апартаменты'
               AND LOWER(ISNULL(c.[kind], N'')) <> N'apartment'))
      AND (@amenitiesCsv IS NULL OR NOT EXISTS (
              SELECT 1 FROM STRING_SPLIT(@amenitiesCsv, ',') req
              WHERE NOT EXISTS (
                  SELECT 1 FROM OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') a
                  WHERE LOWER(a.val) COLLATE SQL_Latin1_General_CP1_CI_AS
                      = LOWER(req.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS)));

    /* ------------------------------------------------------------------
       Result set 4: страница выдачи.
       Сначала отбирается сама страница (≤ @pageSize строк), и только потом
       к ней достаются фото: иначе разбор images_json пошёл бы по всем
       отфильтрованным строкам, а не по двадцати.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#page') IS NOT NULL DROP TABLE #page;

    SELECT
        ROW_NUMBER() OVER (ORDER BY
            /* (НОВОЕ) Гостиница без цены — в конец, при ЛЮБОЙ сортировке. Условие первое в
               ORDER BY, поэтому оно и решает, а выбранная сортировка работает уже внутри
               двух групп: сначала все с ценой в нужном порядке, потом все без цены.

               Зачем: карточка без цены ничего не обещает, и держать её выше тех, где цена
               есть, незачем. Хуже всего это было видно при сортировке "дешевле": там
               стояло просто CASE ... THEN c.[price] END ASC, а NULL в ASC идёт ПЕРВЫМ —
               человек нажимал "дешевле" и первым экраном получал карточки вообще без цен.

               Гостиница при этом никуда не девается и из счётчика "всего найдено" не
               выпадает: это только порядок. У целых стран фида цен нет вовсе (по Украине
               8415 строк и ноль с ценой) — там все строки в одной группе и правило просто
               ничего не меняет. */
            CASE WHEN c.[price] IS NULL THEN 1 ELSE 0 END ASC,
            CASE WHEN @sortBy = 'price_asc'   THEN c.[price]       END ASC,
            CASE WHEN @sortBy = 'price_desc'  THEN c.[price]       END DESC,
            CASE WHEN @sortBy = 'stars_desc'  THEN c.[star_rating] END DESC,
            c.[distance_km] ASC)                AS rn,
        c.[hid],
        c.[id_slug],
        c.[region_name],
        c.[region_country_code],
        c.[name],
        c.[address],
        c.[star_rating],
        k.[type_hotel],
        c.[price],
        c.[currency],
        c.[check_in_time],
        c.[check_out_time],
        c.[serp_filters_json],
        c.[lat],
        c.[lon],
        c.[distance_km]
    INTO #page
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE (@starsCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsv, ',') s
              WHERE TRY_CAST(s.[value] AS INT) = c.[star_rating]))
      AND (@typesCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsv, ',') tp
              WHERE LOWER(tp.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS
                  = LOWER(k.[type_hotel]) COLLATE SQL_Latin1_General_CP1_CI_AS))
      /* (НОВОЕ) Апартаменты в обычной выдаче не показываем — только когда тип выбран
         явно в фильтре. Пустая строка в @typesCsv считается "не выбрано" (тот же
         NULLIF, что у @hasActiveFilter выше), иначе пробел в параметре снял бы правило.
         Проверяются и русское название, и исходный kind: у #kinds есть запасной выход на
         сам kind, когда функция вернула пустую строку. "Апарт-отель" не исключается —
         сравнение строгое, это гостиница, а не квартира. */
      AND (NULLIF(LTRIM(RTRIM(@typesCsv)), N'') IS NOT NULL
           OR (LOWER(ISNULL(k.[type_hotel], N'')) <> N'апартаменты'
               AND LOWER(ISNULL(c.[kind], N'')) <> N'apartment'))
      AND (@amenitiesCsv IS NULL OR NOT EXISTS (
              SELECT 1 FROM STRING_SPLIT(@amenitiesCsv, ',') req
              WHERE NOT EXISTS (
                  SELECT 1 FROM OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') a
                  WHERE LOWER(a.val) COLLATE SQL_Latin1_General_CP1_CI_AS
                      = LOWER(req.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS)))
    ORDER BY rn
    OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;

    SELECT
        p.[hid],
        p.[id_slug],
        p.[region_name],
        p.[region_country_code],
        p.[name],
        p.[address],
        p.[star_rating],
        p.[type_hotel],
        p.[price],
        p.[currency],
        p.[check_in_time],
        p.[check_out_time],
        p.[serp_filters_json],
        p.[lat],
        p.[lon],
        p.[distance_km],
        imgs.[image_urls_top8]
    FROM #page AS p
    INNER JOIN [bigdata].[dbo].[PartnerFeed] AS pf ON pf.[hid] = p.[hid]
    OUTER APPLY (
        SELECT STRING_AGG(top8.[url], '||') AS image_urls_top8
        FROM (
            SELECT TOP (8) img.[value] AS [url]
            FROM OPENJSON(pf.[images_json]) AS img
            ORDER BY TRY_CAST(img.[key] AS INT)
        ) AS top8
    ) AS imgs
    ORDER BY p.[rn];

    /* Result set 5: доступные удобства + счётчик. */
    SELECT a.[val] AS amenity_key, COUNT(*) AS hotel_count
    FROM #cand AS c
    CROSS APPLY OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') AS a
    WHERE a.[val] IS NOT NULL AND a.[val] <> N''
    GROUP BY a.[val]
    ORDER BY COUNT(*) DESC;

    /* Result set 6: фактический радиус — тот шаг, на котором остановился цикл
       (или весь радиус, если шагов не было). Страница показывает его в тексте
       "найдено N гостиниц в радиусе X км". */
    SELECT CAST(@radiusKm AS FLOAT) AS effective_radius_km;

    DROP TABLE #page;
    DROP TABLE #kinds;
    DROP TABLE #cand;
END
GO
