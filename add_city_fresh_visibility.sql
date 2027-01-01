-- Видимость города на сайте: есть ли в радиусе 2,5 км от его центра НЕ МЕНЕЕ 5
-- объектов размещения (ЛЮБОГО типа, включая апартаменты/квартиры) с ценой и свежей
-- отметкой цены не старше 14 суток (2 недели).
--
-- z217499.dbo.city.has_fresh_hotels_2_5km:
--   1 — подходящих объектов не менее 5, город можно показывать в списках/подборках;
--   0 — в радиусе 2,5 км подходящих объектов меньше 5, город скрываем;
--   NULL — значение ещё не пересчитано (после применения скрипт сразу заполняет все).
--
-- Это отдельный признак, НЕ count_hotels: count_hotels по-прежнему считает по
-- locality из адреса (все категории). Здесь — пространственный радиус и только
-- свежесть цены; тип и locality не фильтруются.
USE [z217499];
GO

IF COL_LENGTH(N'z217499.dbo.city', N'has_fresh_hotels_2_5km') IS NULL
BEGIN
    ALTER TABLE [z217499].[dbo].[city] ADD [has_fresh_hotels_2_5km] BIT NULL;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_RecalcCityFreshHotelsNearby]
    @FreshPriceDays INT = 14,
    @RadiusKm FLOAT = 2.5,
    @CountryId INT = NULL,
    @MinObjects INT = 5
AS
BEGIN
    SET NOCOUNT ON;

    IF @FreshPriceDays IS NULL OR @FreshPriceDays <= 0 OR @FreshPriceDays > 3650
    BEGIN
        THROW 50004, N'@FreshPriceDays должен быть больше 0 и не больше 3650.', 1;
        RETURN;
    END
    IF @RadiusKm IS NULL OR @RadiusKm <= 0 OR @RadiusKm > 100
    BEGIN
        THROW 50005, N'@RadiusKm должен быть больше 0 и не больше 100.', 1;
        RETURN;
    END
    IF @MinObjects IS NULL OR @MinObjects < 1 OR @MinObjects > 100000
    BEGIN
        THROW 50006, N'@MinObjects должен быть от 1 до 100000.', 1;
        RETURN;
    END

    DECLARE @RadiusMeters FLOAT = @RadiusKm * 1000.0;

    CREATE TABLE #Visible
    (
        city_id INT NOT NULL PRIMARY KEY CLUSTERED
    );

    -- Все города выбранной области с пригодным центром; квадрат-префильтр шире
    -- радиуса (110 км на градус), точную границу даёт geography.STDistance.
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
    INSERT INTO #Visible (city_id)
    SELECT c.city_id
    FROM Centers AS c
    INNER JOIN [bigdata].[dbo].[Hotels] AS h WITH (INDEX(IX_Hotels_GeoCount_LatLon))
        ON h.lat BETWEEN c.latitude - c.lat_delta AND c.latitude + c.lat_delta
       AND h.lon BETWEEN c.longitude - c.lon_delta AND c.longitude + c.lon_delta
       AND h.price IS NOT NULL
       AND h.price_updated_at IS NOT NULL
       AND h.price_updated_at >= DATEADD(DAY, -@FreshPriceDays, SYSUTCDATETIME())
       AND h.geo_location.STDistance(c.center_geog) <= @RadiusMeters
    GROUP BY c.city_id
    HAVING COUNT(*) >= @MinObjects;

    UPDATE c
       SET c.has_fresh_hotels_2_5km = CASE WHEN v.city_id IS NULL THEN 0 ELSE 1 END
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN #Visible AS v ON v.city_id = c.city_id
    WHERE @CountryId IS NULL OR c.country = @CountryId;

    SELECT
        COUNT(*) AS checked_cities,
        SUM(CASE WHEN c.has_fresh_hotels_2_5km = 1 THEN 1 ELSE 0 END) AS visible_cities,
        SUM(CASE WHEN c.has_fresh_hotels_2_5km = 0 THEN 1 ELSE 0 END) AS hidden_cities
    FROM [z217499].[dbo].[city] AS c
    WHERE @CountryId IS NULL OR c.country = @CountryId;
END
GO

-- Первичное заполнение для всех городов.
EXEC [dbo].[usp_RecalcCityFreshHotelsNearby] @FreshPriceDays = 14, @RadiusKm = 2.5, @CountryId = NULL, @MinObjects = 5;
GO
