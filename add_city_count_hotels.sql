-- Материализованный счётчик гостиниц у города: z217499.dbo.city.count_hotels.
-- Процедура пересчитывает его из bigdata.dbo.Hotels в радиусе @RadiusKm (по
-- умолчанию 2 км) от центра города. Расстояние — geography.STDistance (метры),
-- координаты центров city.lat_city/lng_city читаются из строк через TRY_CONVERT.
--
-- @CountryId = NULL обновляет все города z217499.city (74 270 строк).
-- Для России: EXEC dbo.usp_UpdateCityCountHotels @CountryId = 162;
--
-- count_hotels = NULL только у городов с непригодным центром (нет числовых
-- координат либо они вне допустимого диапазона): для них расстояние не определено.
-- У городов с пригодным центром, рядом с которыми нет гостиниц, count_hotels = 0.
USE [z217499];
GO

IF COL_LENGTH(N'z217499.dbo.city', N'count_hotels') IS NULL
BEGIN
    ALTER TABLE [z217499].[dbo].[city] ADD [count_hotels] INT NULL;
END
GO

-- Покрывающий индекс для быстрого отсечения по широте/долготе гостиниц.
-- Повторяет условие предыдущей миграции, чтобы этот файл можно было применить
-- и на чистой базе.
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

CREATE OR ALTER PROCEDURE [dbo].[usp_UpdateCityCountHotels]
    @RadiusKm FLOAT = 2.0,
    @CountryId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @RadiusKm IS NULL OR @RadiusKm <= 0 OR @RadiusKm > 100
    BEGIN
        THROW 50002, N'@RadiusKm должен быть больше 0 и не больше 100.', 1;
        RETURN;
    END

    DECLARE @RadiusMeters FLOAT = @RadiusKm * 1000.0;

    CREATE TABLE #Counts
    (
        city_id INT NOT NULL PRIMARY KEY CLUSTERED,
        hotels_count INT NOT NULL
    );

    -- Квадрат-префильтр шире круга, затем точная проверка STDistance <= радиуса.
    -- Для 2 км и максимальной широты России запас 110 км/градус даёт достаточный
    -- зазор; cos(lat) используется только для ширины квадрата по долготе.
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
        WHERE (@CountryId IS NULL OR c.country = @CountryId)
          AND TRY_CONVERT(FLOAT, c.lat_city) BETWEEN -89 AND 89
          AND TRY_CONVERT(FLOAT, c.lng_city) BETWEEN -180 AND 180
    )
    INSERT INTO #Counts (city_id, hotels_count)
    SELECT
        c.city_id,
        COUNT(h.hotel_id) AS hotels_count
    FROM Centers AS c
    INNER JOIN [bigdata].[dbo].[Hotels] AS h WITH (INDEX(IX_Hotels_GeoCount_LatLon))
        ON h.lat BETWEEN c.latitude - c.lat_delta AND c.latitude + c.lat_delta
       AND h.lon BETWEEN c.longitude - c.lon_delta AND c.longitude + c.lon_delta
       AND h.geo_location.STDistance(c.center_geog) <= @RadiusMeters
    GROUP BY c.city_id;

    UPDATE c
       SET c.count_hotels =
           CASE
               WHEN TRY_CONVERT(FLOAT, c.lat_city) BETWEEN -89 AND 89
                AND TRY_CONVERT(FLOAT, c.lng_city) BETWEEN -180 AND 180
               THEN ISNULL(k.hotels_count, 0)
               ELSE NULL
           END
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN #Counts AS k ON k.city_id = c.city_id
    WHERE (@CountryId IS NULL OR c.country = @CountryId);
END
GO

-- Сразу заполняем поле для всех городов (и России в том числе).
EXEC [dbo].[usp_UpdateCityCountHotels] @RadiusKm = 2.0;
GO
