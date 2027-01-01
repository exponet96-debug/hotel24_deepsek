-- Пересчёт z217499.dbo.city.count_hotels.
--
-- 01.01.2027: по уточнению владельца count_hotels — это количество гостиниц
-- (объектов размещения ЛЮБОГО типа, включая апартаменты и квартиры) в радиусе
-- 2,5 км от центра города, у которых ЕСТЬ ЦЕНА (bigdata.dbo.Hotels.price IS NOT NULL).
--
-- Прежний подсчёт по locality из адреса и окно свежести цены здесь больше НЕ используются:
--   * километраж считается geography.STDistance по координатам города и отеля;
--   * фильтр только price IS NOT NULL; price_updated_at не проверяется;
--   * types_json/type_hotel не фильтруются — все категории;
--   * locality/addresses_json не фильтруются.
--
-- Радиус по умолчанию 2,5 км; @CountryId = NULL обновляет все города.
-- Города с непригодным центром/без объектов получают 0.
--
-- Это отдельная процедура от usp_RecalcCityFreshHotelsNearby: та считает признак
-- видимости has_fresh_hotels_2_5km по СОБЫТИЯМ со свежей ценой (>=5 за 14 суток),
-- а эта пишет только count_hotels по наличию цены в радиусе 2,5 км.
--
-- Примеры:
--   EXEC z217499.dbo.usp_RecalcCityCountHotels;
--   EXEC z217499.dbo.usp_RecalcCityCountHotels @CountryId = 162;
USE [z217499];
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_RecalcCityCountHotels]
    @RadiusKm FLOAT = 2.5,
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

    -- Квадрат-префильтр шире круга: 110 км на градус широты (с запасом к ~111.3),
    -- по долготе — ещё и деление на cos(lat). Точную границу режет STDistance.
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
       AND h.price IS NOT NULL
       AND h.geo_location.STDistance(c.center_geog) <= @RadiusMeters
    GROUP BY c.city_id;

    -- Всё выбранное поле пересчитывается заново: 0, если в радиусе нет объектов с ценой.
    UPDATE c
       SET c.count_hotels = ISNULL(k.hotels_count, 0)
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN #Counts AS k ON k.city_id = c.city_id
    WHERE @CountryId IS NULL OR c.country = @CountryId;

    SELECT
        COUNT(*) AS recalculated_cities,
        SUM(CASE WHEN c.count_hotels > 5 THEN 1 ELSE 0 END) AS cities_with_more_than_5,
        SUM(CASE WHEN c.count_hotels > 0 THEN 1 ELSE 0 END) AS cities_with_hotels,
        SUM(c.count_hotels) AS hotel_mentions_total
    FROM [z217499].[dbo].[city] AS c
    WHERE @CountryId IS NULL OR c.country = @CountryId;
END
GO
