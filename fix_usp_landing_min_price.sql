-- 30.12.2026: usp_LandingHotelSearch и usp_OstrovokLandingHotelSearch теперь отдают
-- min_price в result set 3 (вместе с total_count). Минимум считается по всей
-- отфильтрованной выборке, а не по текущей странице — для «цены от» в title/meta.
USE [bigdata];
GO
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO
ALTER PROCEDURE [dbo].[usp_LandingHotelSearch]
    @centerLat FLOAT,
    @centerLng FLOAT,
    @maxRadiusKm FLOAT,
    @cityId INT = NULL,
    @targetCount INT = 80,
    @starsCsv NVARCHAR(50) = NULL,
    @typesCsv NVARCHAR(MAX) = NULL,
    @amenitiesCsv NVARCHAR(MAX) = NULL,
    @priceMin DECIMAL(18,2) = NULL,
    @priceMax DECIMAL(18,2) = NULL,
    @minRating FLOAT = NULL,
    @freshPriceDays INT = NULL,
    @freshPriceRequireStamp BIT = 0,
    @sortBy NVARCHAR(20) = 'distance',
    @randomSeed INT = NULL,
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

    -- ---- Фильтры сайдбара разбираются один раз -------------------------------------------
    DECLARE @amenitiesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@amenitiesCsv)), '');
    DECLARE @starsCsvClean NVARCHAR(50) = NULLIF(LTRIM(RTRIM(@starsCsv)), '');
    DECLARE @typesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@typesCsv)), '');

    DECLARE @stars TABLE (value INT PRIMARY KEY);
    IF @starsCsvClean IS NOT NULL
        INSERT INTO @stars (value)
        SELECT DISTINCT TRY_CAST(s.value AS INT)
        FROM STRING_SPLIT(@starsCsvClean, ',') s
        WHERE TRY_CAST(s.value AS INT) IS NOT NULL;

    DECLARE @types TABLE (value NVARCHAR(200) PRIMARY KEY);
    IF @typesCsvClean IS NOT NULL
        INSERT INTO @types (value)
        SELECT DISTINCT LOWER(tp.value)
        FROM STRING_SPLIT(@typesCsvClean, ',') tp;

    DECLARE @amenities TABLE (value NVARCHAR(200) PRIMARY KEY);
    IF @amenitiesCsvClean IS NOT NULL
        INSERT INTO @amenities (value)
        SELECT DISTINCT LOWER(req.value)
        FROM STRING_SPLIT(@amenitiesCsvClean, ',') req;

    DECLARE @hasActiveFilter BIT = CASE
        WHEN @starsCsvClean IS NOT NULL OR @typesCsvClean IS NOT NULL OR @amenitiesCsvClean IS NOT NULL
          OR @priceMin IS NOT NULL OR @priceMax IS NOT NULL OR @minRating IS NOT NULL
        THEN 1 ELSE 0 END;

    CREATE TABLE #candidates (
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

    -- Удобства кандидатов текущего шага радиуса: разбираются один раз, а не в каждом EXISTS.
    CREATE TABLE #candAmenities (
        hotel_id NVARCHAR(200) NOT NULL,
        val NVARCHAR(200) NOT NULL
    );

    DECLARE @stepRadiusCapKm FLOAT = 100;
    DECLARE @effectiveMaxRadiusKm FLOAT = IIF(@maxRadiusKm < @stepRadiusCapKm, @maxRadiusKm, @stepRadiusCapKm);

    DECLARE @remainingSteps TABLE (radius_km FLOAT PRIMARY KEY);
    INSERT INTO @remainingSteps (radius_km)
    SELECT DISTINCT v.radius_km
    FROM (VALUES (0.5), (1.0), (3.0), (6.0), (12.0), (24.0), (48.0), (@effectiveMaxRadiusKm)) AS v(radius_km)
    WHERE v.radius_km <= @effectiveMaxRadiusKm;

    DECLARE @candidateCount INT = 0;
    DECLARE @matchingCount INT = 0;
    DECLARE @latDelta FLOAT, @lngDelta FLOAT, @minLat FLOAT, @maxLat FLOAT, @minLng FLOAT, @maxLng FLOAT,
            @radiusM FLOAT, @radiusKm FLOAT, @radiusKmApprox FLOAT;

    -- Косинус широты — один раз на запрос, а не IIF(COS(RADIANS(...))) в каждой строке.
    DECLARE @cosLat FLOAT = IIF(COS(RADIANS(@centerLat)) > 0.1, COS(RADIANS(@centerLat)), 0.1);

    WHILE EXISTS (SELECT 1 FROM @remainingSteps)
    BEGIN
        SELECT TOP (1) @radiusKm = radius_km FROM @remainingSteps ORDER BY radius_km ASC;
        DELETE FROM @remainingSteps WHERE radius_km = @radiusKm;

        TRUNCATE TABLE #candidates;

        SET @latDelta = (@radiusKm / 111.0) * 1.3;
        SET @lngDelta = (@radiusKm / (111.0 * @cosLat)) * 1.3;
        SET @minLat = @centerLat - @latDelta;
        SET @maxLat = @centerLat + @latDelta;
        SET @minLng = @centerLng - @lngDelta;
        SET @maxLng = @centerLng + @lngDelta;
        SET @radiusM = @radiusKm * 1000.0;
        -- Запас ×1.05 к приблизительной отсечке: равноугольная формула врёт на доли процента,
        -- а точную проверку STDistance делаем ниже.
        SET @radiusKmApprox = @radiusKm * 1.05;

        INSERT INTO #candidates (hotel_id, hotel_url, lat, lon, stars, rating, type_hotel, price, currency,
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
              -- Дешёвая приблизительная отсечка по расстоянию: STDistance ниже считается
              -- только для строк, которые прошли эту проверку. Формула равноугольная,
              -- поэтому запас ×1.05 — точность всё равно обеспечивает STDistance.
              AND POWER((h.lat - @centerLat) * 111.0, 2) +
                  POWER((h.lon - @centerLng) * 111.0 * @cosLat, 2) <= POWER(@radiusKmApprox, 2)
              AND h.has_photo = 1
              AND (h.price IS NOT NULL OR @countryCode <> N'RU')
              -- Свежесть цены. @freshPriceDays IS NULL — фильтр выключен (ИСПРАВЛЕНО:
              -- раньше этого условия не было, и при NULL отсекались все гостиницы С отметкой).
              AND (@freshPriceDays IS NULL
                   OR (h.price_updated_at IS NULL AND @freshPriceRequireStamp = 0)
                   OR h.price_updated_at >= DATEADD(DAY, -@freshPriceDays, SYSUTCDATETIME()))
        ) t
        WHERE t.distance_km * 1000.0 <= @radiusM;

        -- ---- Удобства кандидатов текущего шага ------------------------------------------
        TRUNCATE TABLE #candAmenities;
        IF @amenitiesCsvClean IS NOT NULL
        BEGIN
            INSERT INTO #candAmenities (hotel_id, val)
            SELECT c.hotel_id, LOWER(a.val)
            FROM #candidates c
            CROSS APPLY OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
            WHERE a.val IS NOT NULL AND LTRIM(RTRIM(a.val)) <> '';
        END

        SELECT @candidateCount = COUNT(*)
        FROM #candidates c
        WHERE @typesCsvClean IS NOT NULL
           OR LOWER(ISNULL(c.type_hotel, N'')) <> N'апартаменты';

        IF @hasActiveFilter = 0
        BEGIN
            SET @matchingCount = @candidateCount;
        END
        ELSE
        BEGIN
            SELECT @matchingCount = COUNT(*)
            FROM #candidates c
            WHERE (@starsCsvClean IS NULL OR EXISTS (SELECT 1 FROM @stars s WHERE s.value = c.stars))
              AND (@typesCsvClean IS NULL OR EXISTS (SELECT 1 FROM @types tp WHERE tp.value = LOWER(c.type_hotel)))
              AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
              AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
              AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating))
              AND (@amenitiesCsvClean IS NULL OR NOT EXISTS (
                      SELECT 1 FROM @amenities req
                      WHERE NOT EXISTS (
                          SELECT 1 FROM #candAmenities a
                          WHERE a.hotel_id = c.hotel_id AND a.val = req.value
                      )
                  ))
              AND (@typesCsvClean IS NOT NULL
                   OR LOWER(ISNULL(c.type_hotel, N'')) <> N'апартаменты');
        END

        IF @candidateCount >= @targetCount AND @matchingCount > 0
            BREAK;
    END

    -- ---- Страховка от пустой страницы города после фильтра свежести ----------------------
    IF @freshPriceDays IS NOT NULL AND @candidateCount = 0
    BEGIN
        TRUNCATE TABLE #candidates;

        INSERT INTO #candidates (hotel_id, hotel_url, lat, lon, stars, rating, type_hotel, price, currency,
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
              AND POWER((h.lat - @centerLat) * 111.0, 2) +
                  POWER((h.lon - @centerLng) * 111.0 * @cosLat, 2) <= POWER(@radiusKmApprox, 2)
              AND h.has_photo = 1
              AND (h.price IS NOT NULL OR @countryCode <> N'RU')
        ) t
        WHERE t.distance_km * 1000.0 <= @radiusM;

        SELECT @candidateCount = COUNT(*) FROM #candidates;

        -- Удобства нового набора тоже нужны фильтру удобств ниже.
        TRUNCATE TABLE #candAmenities;
        IF @amenitiesCsvClean IS NOT NULL
        BEGIN
            INSERT INTO #candAmenities (hotel_id, val)
            SELECT c.hotel_id, LOWER(a.val)
            FROM #candidates c
            CROSS APPLY OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
            WHERE a.val IS NOT NULL AND LTRIM(RTRIM(a.val)) <> '';
        END
    END

    CREATE TABLE #afterAmenities (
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

    INSERT INTO #afterAmenities
    SELECT c.hotel_id, c.hotel_url, c.lat, c.lon, c.stars, c.rating, c.type_hotel, c.price, c.currency,
           c.total_review_count, c.check_in, c.check_out, c.distance_km
    FROM #candidates c
    WHERE @amenitiesCsvClean IS NULL
       OR NOT EXISTS (
            SELECT 1 FROM @amenities req
            WHERE NOT EXISTS (
                SELECT 1 FROM #candAmenities a
                WHERE a.hotel_id = c.hotel_id AND a.val = req.value
            )
          );

    CREATE TABLE #afterOthers (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        boolean_features_json NVARCHAR(MAX) NULL
    );

    INSERT INTO #afterOthers (hotel_id, boolean_features_json)
    SELECT c.hotel_id, c.boolean_features_json
    FROM #candidates c
    WHERE (@starsCsvClean IS NULL OR EXISTS (SELECT 1 FROM @stars s WHERE s.value = c.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (SELECT 1 FROM @types tp WHERE tp.value = LOWER(c.type_hotel)))
      AND (@typesCsvClean IS NOT NULL OR LOWER(ISNULL(c.type_hotel, N'')) <> N'апартаменты')
      AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
      AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
      AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating));

    -- Result set 1: доступные звёзды.
    -- 30.12.2026: если фильтр типа не выбран, апартаменты скрыты и в #final —
    -- исключаем их и здесь, иначе счётчики звёзд включают скрытые апартаменты.
    SELECT stars AS star_value, COUNT(*) AS hotel_count
    FROM #afterAmenities
    WHERE (@typesCsvClean IS NOT NULL OR LOWER(ISNULL(type_hotel, N'')) <> N'апартаменты')
    GROUP BY stars
    ORDER BY star_value DESC;

    -- Result set 2: доступные типы.
    SELECT type_hotel, COUNT(*) AS hotel_count
    FROM #afterAmenities
    WHERE type_hotel IS NOT NULL AND LTRIM(RTRIM(type_hotel)) <> ''
      AND (@typesCsvClean IS NOT NULL OR LOWER(ISNULL(type_hotel, N'')) <> N'апартаменты')
    GROUP BY type_hotel;

    CREATE TABLE #final (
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

    INSERT INTO #final
    SELECT a.*
    FROM #afterAmenities a
    WHERE (@starsCsvClean IS NULL OR EXISTS (SELECT 1 FROM @stars s WHERE s.value = a.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (SELECT 1 FROM @types tp WHERE tp.value = LOWER(a.type_hotel)))
      AND (@typesCsvClean IS NOT NULL OR LOWER(ISNULL(a.type_hotel, N'')) <> N'апартаменты')
      AND (@priceMin IS NULL OR a.price IS NULL OR a.price >= @priceMin)
      AND (@priceMax IS NULL OR a.price IS NULL OR a.price <= @priceMax)
      AND (@minRating IS NULL OR (a.rating IS NOT NULL AND a.rating >= @minRating));

    SELECT COUNT(*) AS total_count, MIN(price) AS min_price FROM #final;

    ;WITH sorted AS (
        SELECT *,
               ROW_NUMBER() OVER (
                   ORDER BY
                       CASE WHEN @sortBy = 'price_asc'    THEN ISNULL(price, 999999999) END ASC,
                       CASE WHEN @sortBy = 'price_desc'   THEN ISNULL(price, -999999999) END DESC,
                       CASE WHEN @sortBy = 'rating_desc'  THEN ISNULL(rating, -1) END DESC,
                       CASE WHEN @sortBy = 'distance_desc' THEN distance_km END DESC,
                       CASE WHEN @sortBy = 'random'
                            THEN ABS(CHECKSUM(CAST(hotel_id AS NVARCHAR(50)) + N'|' +
                                              CAST(ISNULL(@randomSeed, 0) AS NVARCHAR(20)))) END ASC,
                       CASE WHEN @sortBy NOT IN ('price_asc','price_desc','rating_desc','distance_desc','random')
                            THEN distance_km END ASC,
                       distance_km ASC
               ) AS rn
        FROM #final
    )
    SELECT
        s.hotel_id, s.hotel_url, s.lat, s.lon, s.stars, s.rating, s.type_hotel,
        s.price, s.currency, s.total_review_count, s.check_in, s.check_out, s.distance_km,
        h.names_json, h.addresses_json, h.boolean_features_json,
        JSON_VALUE(h.images_json, '$[0].url_template') AS image_urls_top8
    FROM sorted s
    INNER JOIN [bigdata].[dbo].[Hotels] h ON h.hotel_id = s.hotel_id
    WHERE s.rn > (@pageNumber - 1) * @pageSize
      AND s.rn <= @pageNumber * @pageSize
    ORDER BY s.rn;

    -- Result set 5: доступные удобства.
    SELECT a.val AS amenity_key, COUNT(*) AS hotel_count
    FROM #afterOthers c
    CROSS APPLY OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
    WHERE a.val IS NOT NULL AND LTRIM(RTRIM(a.val)) <> ''
    GROUP BY a.val;

    -- Result set 6: радиус остановки.
    SELECT @radiusKm AS effective_radius_km;
END
GO
ALTER PROCEDURE [dbo].[usp_OstrovokLandingHotelSearch]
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
    /* Оставить в выдаче только гостиницы, у которых есть цена И она в этой валюте. NULL
       (по умолчанию) — не фильтровать вовсе, как было. Нужен Белоруссии: в выгрузке фида
       у части строк валюта не BYN, а показывать на белорусской странице цену в чужой
       валюте владелец не хочет; строки совсем без цены он там тоже видеть не хочет.

       Правило одно для всех стран Островка: BY — BYN, KZ — KZT, UZ — UZS и так далее
       (список в OstrovokApiClient.CountryCurrency, валюту подставляет
       Landing.aspx.vb/FeedCurrencyFilter).

       От пустой страницы защищает вызывающая сторона, а не процедура: есть страны, где
       цен в выгрузке нет вовсе (по Украине 8415 строк и ровно ноль с ценой — см.
       комментарий к ценам ниже), и фильтр оставил бы там пустой лендинг. Если с
       @currencyCode ничего не нашлось, Landing.aspx.vb повторяет запрос без него. */
    @currencyCode  NVARCHAR(10)   = NULL,
    /* Список hid через запятую — те гостиницы, на которые партнёр на нужные даты отдал
       живой тариф. Когда он задан, в выдаче остаются ТОЛЬКО они.

       Зачем. В выгрузке фида цена одна на гостиницу и без дат, а сама выгрузка разовая:
       все цены в ней одного возраста — возраста загрузки. Живая цена есть только у тех
       гостиниц, что партнёр продаёт на запрошенные сутки; у остальных на странице
       оставалась фидовая, то есть месяцами не менявшаяся. Владелец попросил таких
       объектов в выдаче не показывать вовсе.

       Фильтр стоит в наборе кандидатов, как и @currencyCode, а не при выводе страницы:
       только тогда счётчик "всего найдено", фасеты и пагинация считают то же, что видит
       человек. Фильтрация после пагинации дала бы короткую страницу и лживый счётчик.

       NULL (по умолчанию) — не фильтровать, выдача как была. Так уходит запрос, когда
       живого ответа в кэше ещё нет (первый посетитель), когда страницу собирает робот
       (живые цены роботам не запрашиваем — у API лимит частоты) и когда ключей
       партнёра нет вовсе. Пустую страницу это не даёт: в этих случаях выдача прежняя,
       на фидовых ценах. Список собирает Landing.aspx.vb/OstrovokLiveHidsCsv. */
    @liveHidsCsv   NVARCHAR(MAX)  = NULL,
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
    DECLARE @stepRadiusCapKm     FLOAT = 200.0;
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

    /* Список hid с живой ценой — в таблицу с первичным ключом, один раз до цикла.
       Разбирать строку через STRING_SPLIT прямо в условии нельзя: условие проверяется
       на каждой строке фида и на каждом шаге радиуса, то есть разбор шёл бы заново
       миллионы раз.

       COLLATE DATABASE_DEFAULT — чтобы сравнение с pf.[hid] шло без явного COLLATE в
       условии: временная таблица иначе получила бы коллейшн tempdb, а он не обязан
       совпадать с коллейшном bigdata. NVARCHAR(100) с запасом: hid у партнёра —
       короткое число строкой ("10440902").

       Таблица создаётся всегда, даже когда фильтра нет: так в цикле не нужно ветвление,
       а условие с @liveHidsCsv IS NULL до неё и не доходит. */
    IF OBJECT_ID('tempdb..#liveHids') IS NOT NULL DROP TABLE #liveHids;

    CREATE TABLE #liveHids (
        [hid] NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY
    );

    IF @liveHidsCsv IS NOT NULL
    BEGIN
        INSERT INTO #liveHids ([hid])
        SELECT DISTINCT LTRIM(RTRIM(s.[value]))
        FROM STRING_SPLIT(@liveHidsCsv, ',') AS s
        WHERE LTRIM(RTRIM(s.[value])) <> N'';
    END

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
          /* Валюта: см. @currencyCode. Когда он задан, в выдаче остаются только
             гостиницы с ценой в этой валюте — и строка с ценой в чужой валюте, и строка
             без цены вовсе уходят. Условие стоит здесь, в наборе кандидатов, а не при
             выводе страницы: тогда и счётчики, и фасеты, и пагинация считают то же, что
             человек видит. */
          AND (@currencyCode IS NULL
               OR (pf.[price] IS NOT NULL AND pf.[currency] = @currencyCode))
          /* Только гостиницы с живой ценой — см. @liveHidsCsv. Когда параметр не
             задан, условие снимается целиком и плана не меняет. */
          AND (@liveHidsCsv IS NULL
               OR EXISTS (SELECT 1 FROM #liveHids AS lh WHERE lh.[hid] = pf.[hid]))
          AND pf.[images_json] IS NOT NULL
          AND DATALENGTH(pf.[images_json]) > 4
          AND pf.[geo_location].STDistance(@center) <= @radiusMeters;

        /* Простой COUNT(*) по всем кандидатам: выдача больше не снимает с них ничего,
           поэтому "сколько нашли" и "сколько покажем" — это одно и то же число.

           Раньше здесь стоял подсчёт БЕЗ апартаментов, с подзапросом по разным kind. Он
           был нужен, пока выдача апартаменты прятала: на Минске в радиусе набиралось 168
           строк, цикл на них останавливался, дальше правило снимало 155, и посетитель
           видел 13 карточек вместо восьмидесяти. С отменой правила отпал и подсчёт —
           вместе с лишним обращением к fn_GetAccommodationTypeRu на каждом шаге цикла.

           Фильтров нет — иначе шаг был бы ровно один, — поэтому считать "сколько из
           найденных подходят под фильтр", как это делает usp_LandingHotelSearch, здесь не
           нужно: подходят все. */
        SELECT @candidateCount = COUNT(*) FROM #cand;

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
    SELECT COUNT(*) AS total_count, MIN(c.[price]) AS min_price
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
      /* Условия на тип размещения здесь больше нет: выдача отдаёт ВСЕ типы, апартаменты
         в том числе. Решение владельца.

         Что здесь стояло и почему убрано. Апартаменты не показывались, пока тип не выбран
         явно в фильтре, — страница считалась "про гостиницы". Теперь лендинги по фиду
         Островка показывают всё жильё, какое есть в радиусе, как это и делает страница
         живого поиска по тому же фиду.

         Фильтр "Тип размещения" от этого не изменился: выбранные типы по-прежнему
         отбираются условием @typesCsv выше, и выбрать одни апартаменты можно как раньше.
         Изменилось только умолчание — когда не выбрано ничего, не снимается ничего. */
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
        /* Гостиницы без цены — всегда в конце выдачи, какой бы ни была сортировка.
           Цена в карточке есть не у всех строк выгрузки, и вперемешку они съедали
           первый экран: человек листает страницу, а половина карточек без главного.

           Ключ стоит первым, поэтому действует и на сортировку по расстоянию (там
           такие строки раньше шли вперемешку), и на сортировку по цене — у неё была
           своя беда: SQL Server по умолчанию ставит NULL В НАЧАЛО, и "сначала
           дешёвые" показывало сперва те, у которых цены нет вовсе. */
        ROW_NUMBER() OVER (ORDER BY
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
      /* Условия на тип размещения здесь больше нет: выдача отдаёт ВСЕ типы, апартаменты
         в том числе. Решение владельца.

         Что здесь стояло и почему убрано. Апартаменты не показывались, пока тип не выбран
         явно в фильтре, — страница считалась "про гостиницы". Теперь лендинги по фиду
         Островка показывают всё жильё, какое есть в радиусе, как это и делает страница
         живого поиска по тому же фиду.

         Фильтр "Тип размещения" от этого не изменился: выбранные типы по-прежнему
         отбираются условием @typesCsv выше, и выбрать одни апартаменты можно как раньше.
         Изменилось только умолчание — когда не выбрано ничего, не снимается ничего. */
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
    DROP TABLE #liveHids;
END

GO
