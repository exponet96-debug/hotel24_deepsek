-- Отчёт по всем городам России (z217499.city.country = 162): сколько объектов
-- из bigdata.dbo.Hotels находится в радиусе 3,5 км от центра города.
--
-- Расстояние считается по geography::Point(..., 4326).STDistance() — по сфере,
-- а не по разности координат. lat/lon в city хранятся строками, поэтому читаются
-- через TRY_CONVERT(float, ...). У двух записей справочника центр битый (lng=301):
-- они остаются в выдаче, но с center_valid=0 и NULL в счётчиках — это не «ноль
-- гостиниц», а отсутствие пригодного центра для расчёта.
--
-- Сначала отсекаем квадрат размером с радиус (с запасом: 110 км на градус широты),
-- затем оставляем только точное расстояние <= 3500 м. Индекс по (lat, lon) с
-- INCLUDE (country_code) в bigdata.Hotels нужен именно для этого отсечения и
-- подсчёта российских отелей без key lookup: без него полный перебор занимает
-- ~37 секунд, с ним — около 2–3 секунд.
--
-- Счётчики сначала материализуются в #Counts (только city_id и два числа).
-- Широкий SELECT поверх CTE с geography заставлял план медленнее в разы; с
-- временной таблицей отчёт по всем 29 612 городам укладывается в ~2–3 секунды.
--
-- hotels_count — все объекты размещения bigdata.dbo.Hotels в радиусе (любой
-- country_code: у границы в него могут попасть зарубежные гостиницы);
-- russian_hotels_count — из них только с country_code = 'RU'.
--
-- Пример:
--   EXEC z217499.dbo.usp_RussiaCityHotelCountsWithin3_5km;
--   EXEC z217499.dbo.usp_RussiaCityHotelCountsWithin3_5km @RadiusKm = 5;
USE [z217499];
GO

-- Индекс должен покрывать country_code: иначе SUM(CASE WHEN country_code='RU'...)
-- заставляет делать key lookup на каждого кандидата и запрос идёт ~30 секунд.
IF EXISTS (
    SELECT 1
    FROM [bigdata].sys.indexes
    WHERE object_id = OBJECT_ID(N'[bigdata].[dbo].[Hotels]')
      AND name = N'IX_Hotels_GeoCount_LatLon'
)
AND NOT EXISTS (
    SELECT 1
    FROM [bigdata].sys.indexes AS i
    INNER JOIN [bigdata].sys.index_columns AS ic
        ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    INNER JOIN [bigdata].sys.columns AS c
        ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'[bigdata].[dbo].[Hotels]')
      AND i.name = N'IX_Hotels_GeoCount_LatLon'
      AND c.name = N'country_code'
)
BEGIN
    DROP INDEX [IX_Hotels_GeoCount_LatLon] ON [bigdata].[dbo].[Hotels];
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM [bigdata].sys.indexes
    WHERE object_id = OBJECT_ID(N'[bigdata].[dbo].[Hotels]')
      AND name = N'IX_Hotels_GeoCount_LatLon'
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_Hotels_GeoCount_LatLon]
        ON [bigdata].[dbo].[Hotels] ([lat], [lon]) INCLUDE ([country_code]);
END
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_RussiaCityHotelCountsWithin3_5km]
    @RadiusKm FLOAT = 3.5
AS
BEGIN
    SET NOCOUNT ON;

    IF @RadiusKm IS NULL OR @RadiusKm <= 0 OR @RadiusKm > 100
    BEGIN
        THROW 50001, N'@RadiusKm должен быть больше 0 и не больше 100.', 1;
        RETURN;
    END

    DECLARE @RadiusMeters FLOAT = @RadiusKm * 1000.0;

    CREATE TABLE #Counts
    (
        city_id INT NOT NULL PRIMARY KEY CLUSTERED,
        hotels_count INT NOT NULL,
        russian_hotels_count INT NOT NULL
    );

    -- Только пригодные центры: geography::Point здесь всегда не NULL, поэтому
    -- пространственное условие STDistance работает без NULL-обёрток и план
    -- использует IX_Hotels_GeoCount_LatLon. 110 км на градус — запас к реальным
    -- ~111.3 км/градус: квадрат намеренно шире круга, точную границу режет STDistance.
    ;WITH Centers AS
    (
        SELECT
            c.city_id,
            TRY_CONVERT(FLOAT, c.lat_city) AS latitude,
            TRY_CONVERT(FLOAT, c.lng_city) AS longitude,
            @RadiusMeters / 110000.0 AS lat_delta,
            @RadiusMeters / (110000.0 * COS(RADIANS(TRY_CONVERT(FLOAT, c.lat_city)))) AS lon_delta,
            geography::Point(
                TRY_CONVERT(FLOAT, c.lat_city),
                TRY_CONVERT(FLOAT, c.lng_city),
                4326) AS center_geog
        FROM [z217499].[dbo].[city] AS c
        WHERE c.country = 162
          AND TRY_CONVERT(FLOAT, c.lat_city) BETWEEN -89 AND 89
          AND TRY_CONVERT(FLOAT, c.lng_city) BETWEEN -180 AND 180
    )
    INSERT INTO #Counts (city_id, hotels_count, russian_hotels_count)
    SELECT
        c.city_id,
        COUNT(h.hotel_id) AS hotels_count,
        SUM(CASE WHEN h.country_code = N'RU' THEN 1 ELSE 0 END) AS russian_hotels_count
    FROM Centers AS c
    INNER JOIN [bigdata].[dbo].[Hotels] AS h WITH (INDEX(IX_Hotels_GeoCount_LatLon))
        ON h.lat BETWEEN c.latitude - c.lat_delta AND c.latitude + c.lat_delta
       AND h.lon BETWEEN c.longitude - c.lon_delta AND c.longitude + c.lon_delta
       AND h.geo_location.STDistance(c.center_geog) <= @RadiusMeters
    GROUP BY c.city_id;

    SELECT
        c.city_id,
        c.city,
        p.part AS region_name,
        c.city_status,
        TRY_CONVERT(FLOAT, c.lat_city) AS latitude,
        TRY_CONVERT(FLOAT, c.lng_city) AS longitude,
        CAST(1 AS BIT) AS center_valid,
        ISNULL(k.hotels_count, 0) AS hotels_count,
        ISNULL(k.russian_hotels_count, 0) AS russian_hotels_count
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN [z217499].[dbo].[parts] AS p ON p.id = c.part
    LEFT JOIN #Counts AS k ON k.city_id = c.city_id
    WHERE c.country = 162
      AND TRY_CONVERT(FLOAT, c.lat_city) BETWEEN -89 AND 89
      AND TRY_CONVERT(FLOAT, c.lng_city) BETWEEN -180 AND 180
    UNION ALL
    SELECT
        c.city_id,
        c.city,
        p.part AS region_name,
        c.city_status,
        TRY_CONVERT(FLOAT, c.lat_city) AS latitude,
        TRY_CONVERT(FLOAT, c.lng_city) AS longitude,
        CAST(0 AS BIT) AS center_valid,
        CAST(NULL AS INT) AS hotels_count,
        CAST(NULL AS INT) AS russian_hotels_count
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN [z217499].[dbo].[parts] AS p ON p.id = c.part
    WHERE c.country = 162
      AND (
          TRY_CONVERT(FLOAT, c.lat_city) IS NULL
          OR TRY_CONVERT(FLOAT, c.lng_city) IS NULL
          OR TRY_CONVERT(FLOAT, c.lat_city) NOT BETWEEN -89 AND 89
          OR TRY_CONVERT(FLOAT, c.lng_city) NOT BETWEEN -180 AND 180
      )
    ORDER BY hotels_count DESC, city, city_id;
END
GO
