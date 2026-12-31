-- 31.12.2026: usp_LandingHotelSearch — additional diagnostic aggregate min_price_3km:
-- minimum price only among the 3 km base zone (same filter as before).
-- NOT used for public title/description/FAQ text: after review the whole selection has one
-- authoritative price (min_price), e.g. 900 ₽ incl. the 3.9 km hostel, consistent with cards.
-- The rest of the procedure is the already deployed live-summary version.-- 31.12.2026: usp_LandingHotelSearch result set 3 — глобальные агрегаты для живой
-- SEO-сводки под H1: средний рейтинг, самый дешёвый тип/название, ближайший отель
-- (название, расстояние, цена, координаты для Haversine-расчёта как в карточке).
-- Файл также содержит уже применённый ранее min_price (по всей выборке).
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

    SELECT
        COUNT(*) AS total_count,
        MIN(price) AS min_price,
        MIN(CASE WHEN distance_km <= 3.0 THEN price END) AS min_price_3km,
        AVG(CASE WHEN rating IS NOT NULL AND rating > 0 THEN CAST(rating AS FLOAT) END) AS avg_rating,
        (SELECT TOP (1) type_hotel FROM #final WHERE price IS NOT NULL ORDER BY price ASC, distance_km ASC) AS cheapest_type,
        (SELECT TOP (1) h.names_json
           FROM #final f INNER JOIN [bigdata].[dbo].[Hotels] h ON h.hotel_id = f.hotel_id
          WHERE f.price IS NOT NULL ORDER BY f.price ASC, f.distance_km ASC) AS cheapest_names_json,
        (SELECT TOP (1) type_hotel FROM #final WHERE price IS NOT NULL ORDER BY distance_km ASC, price ASC) AS nearest_type_hotel,
        (SELECT TOP (1) distance_km FROM #final WHERE price IS NOT NULL ORDER BY distance_km ASC, price ASC) AS nearest_distance_km,
        (SELECT TOP (1) price FROM #final WHERE price IS NOT NULL ORDER BY distance_km ASC, price ASC) AS nearest_price,
        (SELECT TOP (1) lat FROM #final WHERE price IS NOT NULL ORDER BY distance_km ASC, price ASC) AS nearest_lat,
        (SELECT TOP (1) lon FROM #final WHERE price IS NOT NULL ORDER BY distance_km ASC, price ASC) AS nearest_lon,
        (SELECT TOP (1) h.names_json
           FROM #final f INNER JOIN [bigdata].[dbo].[Hotels] h ON h.hotel_id = f.hotel_id
          WHERE f.price IS NOT NULL ORDER BY f.distance_km ASC, f.price ASC) AS nearest_names_json
    FROM #final;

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
