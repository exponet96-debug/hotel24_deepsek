-- Счётчики гостиниц на каждую опцию фильтра (Тип размещения / Звёздность / Удобства) —
-- заменяет fix_usp_LandingHotelSearch_stepped_radius.sql (включает то же самое + это).
--
-- Было: три result set'а с ГОЛЫМИ значениями (star_value / type_hotel / amenity_key,
-- через SELECT DISTINCT) — сайдбар знал только "этот вариант вообще встречается",
-- но не "у скольких гостиниц". Аналогичная фича на Search_yandex.aspx (там фильтрация
-- на стороне VB, поэтому считалось в памяти) уже сделана — здесь то же самое, но
-- поскольку фильтрация целиком в этой процедуре (и для плотных городов кандидатов могут
-- быть тысячи — тянуть их все в VB ради подсчёта означало бы свести на нет пошаговую
-- оптимизацию по радиусу), считать нужно тоже здесь, через COUNT(*) GROUP BY.
--
-- На чём считаем каждый фасет (важно — иначе тот же баг "выбрал одно значение фильтра,
-- остальные варианты того же фильтра обнулились и пропали", что чинили на серче):
--   - Звёзды/Тип — как и раньше, из @afterAmenities (после фильтра удобств, но ДО
--     фильтра звёзд/типа) — эта база уже была правильной, просто без COUNT(*).
--   - Удобства — раньше считались из @candidates (вообще без единого фильтра, даже без
--     звёзд/типа/цены). Для честного счётчика "сколько подходит с учётом остальных
--     активных фильтров" нужна база "после звёзд/типа/цены/оценки, но ДО самих удобств" —
--     такой базы не было, поэтому добавлена новая @afterOthers.
--
-- Row count каждого из трёх result set'ов не меняется (то же число различных значений,
-- что и раньше через DISTINCT/GROUP BY) — только добавляется колонка hotel_count. VB
-- читает колонки по имени (HotelsDb.SearchLandingHotelsPage), так что старый код,
-- если бы его не обновили, продолжил бы работать и просто не заметил новую колонку.
--
-- (ДОБАВЛЕНО ПОЗЖЕ) Гостиницы без фото теперь вообще не попадают в выборку — фильтр
-- "EXISTS (SELECT 1 FROM OPENJSON(h.images_json))" у самого источника кандидатов (внутри
-- пошагового цикла по радиусу), а не после пагинации/фасетов — иначе total_count/число
-- страниц и сами фасеты (звёзды/тип/удобства) считались бы по гостиницам, часть которых
-- потом всё равно пропала бы с экрана.
--
-- (ДОБАВЛЕНО ПОЗЖЕ) То же самое — гостиницы без цены (h.price IS NULL) тоже вообще не
-- попадают в выборку, тем же способом (условие "h.price IS NOT NULL" у того же источника
-- кандидатов, рядом с фильтром по фото).

USE [bigdata];
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_LandingHotelSearch]
    @centerLat FLOAT,
    @centerLng FLOAT,
    @maxRadiusKm FLOAT,
    @cityId INT = NULL,
    @targetCount INT = 50,
    @starsCsv NVARCHAR(50) = NULL,
    @typesCsv NVARCHAR(MAX) = NULL,
    @amenitiesCsv NVARCHAR(MAX) = NULL,
    @priceMin DECIMAL(18,2) = NULL,
    @priceMax DECIMAL(18,2) = NULL,
    @minRating FLOAT = NULL,
    @sortBy NVARCHAR(20) = 'distance',
    @pageNumber INT = 1,
    @pageSize INT = 10
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @centerPoint GEOGRAPHY = geography::Point(@centerLat, @centerLng, 4326);

    DECLARE @countryCode NVARCHAR(10) = N'RU';
    IF @cityId IS NOT NULL
    BEGIN
        SELECT TOP (1) @countryCode = ci.#ISO
        FROM [z217499].[dbo].[city] c
        INNER JOIN [z217499].[dbo].[countries] co ON c.country = co.id
        INNER JOIN [z217499].[dbo].[country_en] ce ON ce.country = co.id
        INNER JOIN [z217499].[dbo].[country_iso] ci ON ci.Country = co.country_en
        WHERE c.city_id = @cityId;

        SET @countryCode = ISNULL(@countryCode, N'RU');
    END

    DECLARE @candidates TABLE (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        boolean_features_json NVARCHAR(MAX) NULL,
        distance_km FLOAT
    );

    -- ---- Пошаговый поиск кандидатов: неравномерные шаги радиуса — 0.5, 1, 3, 6 км, дальше
    -- продолжаем в том же духе (кратно) — 12, 24, 48 км — пока не наберётся @targetCount
    -- отелей или радиус не упрётся в потолок (меньшее из @maxRadiusKm и 100 км). Потолок
    -- всегда проверяется последним шагом, даже если ни одно из фиксированных значений выше
    -- не совпадает с ним точно (иначе для города с маленьким @maxRadiusKm, например 10 км,
    -- цикл проверил бы только 0.5/1/3/6, дальше 6 бы уже не пошёл). ----
    DECLARE @stepRadiusCapKm FLOAT = 100;
    DECLARE @effectiveMaxRadiusKm FLOAT = IIF(@maxRadiusKm < @stepRadiusCapKm, @maxRadiusKm, @stepRadiusCapKm);

    -- Считаются здесь же (а не после цикла, как раньше) — цикл должен останавливаться, когда
    -- наберётся @targetCount отелей, УЖЕ подходящих под эти фильтры, а не просто @targetCount
    -- каких угодно отелей в радиусе. Иначе с фильтром по цене/звёздам/типу/удобствам можно было
    -- получить пустую или почти пустую выдачу: цикл останавливался, едва найдя 50 отелей ЛЮБОЙ
    -- цены в маленьком радиусе, даже если ни один из них не попадал в выбранный диапазон, хотя
    -- подходящие отели были — просто чуть дальше, куда радиус так и не успел дорасти.
    DECLARE @amenitiesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@amenitiesCsv)), '');
    DECLARE @starsCsvClean NVARCHAR(50) = NULLIF(LTRIM(RTRIM(@starsCsv)), '');
    DECLARE @typesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@typesCsv)), '');

    -- (НОВОЕ) При активном фильтре (цена/звёзды/тип/удобства/оценка) шаговое наращивание
    -- радиуса с ранней остановкой на @targetCount ломает пагинацию: цикл останавливается,
    -- как только наберёт 50 подходящих отелей на МАЛЕНЬКОМ радиусе (в плотном городе это
    -- может случиться уже на 0.5-1 км), и total_count/пагинация строятся только по этой
    -- узкой выборке — хотя реально подходящих отелей в пределах города/радиуса может быть
    -- в разы больше, просто чуть дальше от центра. Поэтому при любом активном фильтре сразу
    -- берём один шаг на весь эффективный радиус (без пошагового наращивания и без ранней
    -- остановки) — как было до этой оптимизации. Пошаговая ранняя остановка остаётся только
    -- для дефолтного просмотра без фильтров, где она и решает исходную проблему скорости.
    DECLARE @hasActiveFilter BIT = CASE
        WHEN @starsCsvClean IS NOT NULL OR @typesCsvClean IS NOT NULL OR @amenitiesCsvClean IS NOT NULL
          OR @priceMin IS NOT NULL OR @priceMax IS NOT NULL OR @minRating IS NOT NULL
        THEN 1 ELSE 0 END;

    DECLARE @remainingSteps TABLE (radius_km FLOAT PRIMARY KEY);
    IF @hasActiveFilter = 1
    BEGIN
        INSERT INTO @remainingSteps (radius_km) VALUES (@effectiveMaxRadiusKm);
    END
    ELSE
    BEGIN
        INSERT INTO @remainingSteps (radius_km)
        SELECT DISTINCT v.radius_km
        FROM (VALUES (0.5), (1.0), (3.0), (6.0), (12.0), (24.0), (48.0), (@effectiveMaxRadiusKm)) AS v(radius_km)
        WHERE v.radius_km <= @effectiveMaxRadiusKm;
    END

    DECLARE @candidateCount INT = 0;
    DECLARE @latDelta FLOAT, @lngDelta FLOAT, @minLat FLOAT, @maxLat FLOAT, @minLng FLOAT, @maxLng FLOAT, @radiusM FLOAT, @radiusKm FLOAT;

    WHILE EXISTS (SELECT 1 FROM @remainingSteps)
    BEGIN
        SELECT TOP (1) @radiusKm = radius_km FROM @remainingSteps ORDER BY radius_km ASC;
        DELETE FROM @remainingSteps WHERE radius_km = @radiusKm;

        DELETE FROM @candidates;

        -- Тот же запас ×1.3 к прямоугольнику, что и раньше — bbox чуть шире окружности
        -- радиуса, реальная отсечка по расстоянию — ниже, в WHERE t.distance_km.
        SET @latDelta = (@radiusKm / 111.0) * 1.3;
        SET @lngDelta = (@radiusKm / (111.0 * IIF(COS(RADIANS(@centerLat)) > 0.1, COS(RADIANS(@centerLat)), 0.1))) * 1.3;
        SET @minLat = @centerLat - @latDelta;
        SET @maxLat = @centerLat + @latDelta;
        SET @minLng = @centerLng - @lngDelta;
        SET @maxLng = @centerLng + @lngDelta;
        SET @radiusM = @radiusKm * 1000.0;

        INSERT INTO @candidates (hotel_id, hotel_url, lat, lon, stars, rating, type_hotel, price, currency,
                                  total_review_count, check_in, check_out, boolean_features_json, distance_km)
        SELECT t.hotel_id, t.hotel_url, t.lat, t.lon, t.stars, t.rating, t.type_hotel, t.price, t.currency,
               t.total_review_count, t.check_in, t.check_out, t.boolean_features_json, t.distance_km
        FROM (
            SELECT h.hotel_id, h.hotel_url, h.lat, h.lon, h.stars, h.rating,
                   [z217499].[dbo].[fn_GetAccommodationTypeRu](JSON_VALUE(h.types_json, '$[0]')) AS type_hotel,
                   h.price, h.currency, h.total_review_count, h.check_in, h.check_out,
                   h.boolean_features_json,
                   geography::Point(h.lat, h.lon, 4326).STDistance(@centerPoint) / 1000.0 AS distance_km
            FROM [bigdata].[dbo].[Hotels] h
            WHERE h.lat IS NOT NULL AND h.lon IS NOT NULL
              AND h.country_code = @countryCode
              AND h.lat BETWEEN @minLat AND @maxLat
              AND h.lon BETWEEN @minLng AND @maxLng
              -- Без фото гостиницу вообще не показываем на лендинге — фильтруем здесь, у
              -- самого источника кандидатов, а не после пагинации: иначе total_count/число
              -- страниц/фасеты (звёзды/тип/удобства) считались бы по гостиницам, часть которых
              -- потом всё равно пропала бы с экрана — страница могла бы показать меньше
              -- ожидаемого или пустой конец списка при ненулевом "всего найдено". EXISTS +
              -- OPENJSON — не зависит от того, чем именно отмечено отсутствие фото в этой
              -- колонке (NULL, пустая строка или "[]") — OPENJSON от них от всех просто не
              -- вернёт ни одной строки.
              AND EXISTS (SELECT 1 FROM OPENJSON(h.images_json))
              -- (ДОБАВЛЕНО ПОЗЖЕ) Без цены гостиницу тоже вообще не показываем — та же причина,
              -- что и с фото: фильтр у самого источника кандидатов, а не после пагинации/фасетов.
              -- Раньше цена NULL считалась "проходит любой ценовой фильтр" (см. ниже
              -- "c.price IS NULL OR c.price >= @priceMin" и т.п. — это условие сохранено для
              -- гостиниц, у которых цена появится позже, но раз её вообще нет — не показываем).
              AND h.price IS NOT NULL
        ) t
        WHERE t.distance_km * 1000.0 <= @radiusM;

        -- Считаем только строки, УЖЕ проходящие текущие фильтры (цена/звёзды/тип/удобства/
        -- оценка) — см. комментарий выше про @amenitiesCsvClean/@starsCsvClean/@typesCsvClean.
        -- @candidates при этом хранит ВСЕ найденные на этом шаге отели (не только подходящие
        -- под фильтр) — они пригодятся ниже для фасетов (доступные звёзды/типы/удобства).
        SELECT @candidateCount = COUNT(*)
        FROM @candidates c
        WHERE (@starsCsvClean IS NULL OR EXISTS (
                  SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = c.stars))
          AND (@typesCsvClean IS NULL OR EXISTS (
                  SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(c.type_hotel)))
          AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
          AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
          AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating))
          AND (@amenitiesCsvClean IS NULL OR NOT EXISTS (
                  SELECT 1 FROM STRING_SPLIT(@amenitiesCsvClean, ',') req
                  WHERE NOT EXISTS (
                      SELECT 1 FROM OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
                      WHERE LOWER(a.val) = LOWER(req.value)
                  )
              ));

        IF @candidateCount >= @targetCount
            BREAK;
    END
    -- ---- конец пошагового поиска — @candidates теперь содержит итоговую выборку ----

    DECLARE @afterAmenities TABLE (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        distance_km FLOAT
    );

INSERT INTO @afterAmenities
    SELECT c.hotel_id, c.hotel_url, c.lat, c.lon, c.stars, c.rating, c.type_hotel, c.price, c.currency,
           c.total_review_count, c.check_in, c.check_out, c.distance_km
    FROM @candidates c
    WHERE @amenitiesCsvClean IS NULL
       OR NOT EXISTS (
            SELECT 1 FROM STRING_SPLIT(@amenitiesCsvClean, ',') req
            WHERE NOT EXISTS (
                SELECT 1 FROM OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
                WHERE LOWER(a.val) = LOWER(req.value)
            )
          );

    -- (НОВОЕ) База для счётчика "Удобства" — после звёзд/типа/цены/оценки, но БЕЗ фильтра
    -- по самим удобствам (иначе выбор одного удобства обнулил бы счётчики всех остальных —
    -- та же ошибка, которую чинили у Типа/Питания на Search_yandex.aspx). boolean_features_json
    -- нужен здесь же, чтобы посчитать amenity_key по каждому отелю этого набора.
    DECLARE @afterOthers TABLE (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        boolean_features_json NVARCHAR(MAX) NULL
    );

    INSERT INTO @afterOthers (hotel_id, boolean_features_json)
    SELECT c.hotel_id, c.boolean_features_json
    FROM @candidates c
    WHERE (@starsCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = c.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(c.type_hotel)))
      AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
      AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
      AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating));

    -- Result set 1: доступные звёзды + сколько гостиниц на каждую (из @afterAmenities — после
    -- удобств, до своего же фильтра звёзд, чтобы выбор одной звёздности не обнулял остальные).
    SELECT stars AS star_value, COUNT(*) AS hotel_count
    FROM @afterAmenities
    GROUP BY stars
    ORDER BY star_value DESC;

    -- Result set 2: доступные типы + счётчик (та же база, что и звёзды).
    SELECT type_hotel, COUNT(*) AS hotel_count
    FROM @afterAmenities
    WHERE type_hotel IS NOT NULL AND LTRIM(RTRIM(type_hotel)) <> ''
    GROUP BY type_hotel;

    DECLARE @final TABLE (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        distance_km FLOAT
    );

    INSERT INTO @final
    SELECT a.*
    FROM @afterAmenities a
    WHERE (@starsCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = a.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(a.type_hotel)))
      AND (@priceMin IS NULL OR a.price IS NULL OR a.price >= @priceMin)
      AND (@priceMax IS NULL OR a.price IS NULL OR a.price <= @priceMax)
      AND (@minRating IS NULL OR (a.rating IS NOT NULL AND a.rating >= @minRating));

    -- Result set 3: total_count.
    SELECT COUNT(*) AS total_count FROM @final;

    -- Result set 4: сама страница.
    ;WITH sorted AS (
        SELECT *,
               ROW_NUMBER() OVER (
                   ORDER BY
                       CASE WHEN @sortBy = 'price_asc'    THEN ISNULL(price, 999999999) END ASC,
                       CASE WHEN @sortBy = 'price_desc'   THEN ISNULL(price, -999999999) END DESC,
                       CASE WHEN @sortBy = 'distance_desc' THEN distance_km END DESC,
                       CASE WHEN @sortBy NOT IN ('price_asc','price_desc','distance_desc')
                            THEN distance_km END ASC
               ) AS rn
        FROM @final
    )
    SELECT
        s.hotel_id, s.hotel_url, s.lat, s.lon, s.stars, s.rating, s.type_hotel,
        s.price, s.currency, s.total_review_count, s.check_in, s.check_out, s.distance_km,
        h.names_json, h.addresses_json, h.boolean_features_json,
        imgs.image_urls_top8
    FROM sorted s
    INNER JOIN [bigdata].[dbo].[Hotels] h ON h.hotel_id = s.hotel_id
    -- Только первые 8 url_template из images_json — вместо всего блоба (см. v9).
    -- OUTER APPLY, а не CROSS — чтобы отель без фото/со сломанным JSON всё равно
    -- попал в выдачу (image_urls_top8 будет NULL, ExtractImageUrlsTop8 в VB уже
    -- терпима к пустой строке).
    OUTER APPLY (
        SELECT STRING_AGG(top8.url_template, '||') AS image_urls_top8
        FROM (
            SELECT TOP (8) JSON_VALUE(img.value, '$.url_template') AS url_template
            FROM OPENJSON(h.images_json) AS img
            ORDER BY TRY_CAST(img.[key] AS INT)
        ) AS top8
    ) AS imgs
    WHERE s.rn > (@pageNumber - 1) * @pageSize
      AND s.rn <= @pageNumber * @pageSize
    ORDER BY s.rn;

    -- Result set 5: доступные удобства + счётчик — из @afterOthers (после звёзд/типа/цены/
    -- оценки, БЕЗ фильтра по удобствам — см. комментарий у @afterOthers выше), а не из
    -- @candidates (было раньше, вообще без единого фильтра).
    SELECT a.val AS amenity_key, COUNT(*) AS hotel_count
    FROM @afterOthers c
    CROSS APPLY OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
    WHERE a.val IS NOT NULL AND LTRIM(RTRIM(a.val)) <> ''
    GROUP BY a.val;

    -- Result set 6: радиус, на котором фактически остановился пошаговый поиск (@radiusKm —
    -- последнее значение шага из цикла WHILE выше: либо остановка по @targetCount, либо
    -- последний доступный шаг, равный @effectiveMaxRadiusKm) — для UI (h1 лендинга города
    -- пишет "в радиусе N км" именно это значение, не запрошенный @maxRadiusKm).
    SELECT @radiusKm AS effective_radius_km;
END
