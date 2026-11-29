-- Заполнение city.point по city.lat_city/lng_city (база z217499).
--
-- Зачем: у мальдивских атоллов (city_id 77121..77140) координаты заполнены, а point = NULL.
--
-- ВАЖНО про типы. lat_city и lng_city — строки (nvarchar), а не числа. Из-за этого
-- сравнение вида "lat_city BETWEEN -90 AND 90" не работает: SQL Server приводит строку к
-- int (тип литерала) и падает с "Conversion failed when converting the nvarchar value
-- '6.890000' to data type int". Поэтому везде ниже координаты приводятся через
-- TRY_CAST(... AS FLOAT): на пустой строке или мусоре он вернёт NULL, а не оборвёт запрос.
--
-- Порядок аргументов проверен по уже заполненной строке Мале (city_id 1603):
-- её point = 0xE6100000010C0E547C32B5B310405E53D62599605240 — SRID 4326, первым числом
-- широта 4.1754959, вторым долгота 73.5093474. То есть geography::Point(lat, lng, 4326),
-- а НЕ наоборот: при обратном порядке долгота 73 ушла бы в широту и точки уехали бы
-- за пределы допустимого.
--
-- Скрипт ничего не удаляет и не трогает строки, где point уже заполнен.

USE [z217499];
GO

-- ---------------------------------------------------------------------------
-- 1. Посмотреть, что будет затронуто (ничего не меняет)
-- ---------------------------------------------------------------------------
SELECT [city_id], [city], [lat_city], [lng_city],
       TRY_CAST([lat_city] AS FLOAT) AS lat_chislom,
       TRY_CAST([lng_city] AS FLOAT) AS lng_chislom
FROM [dbo].[city]
WHERE [point] IS NULL
  AND TRY_CAST([lat_city] AS FLOAT) IS NOT NULL
  AND TRY_CAST([lng_city] AS FLOAT) IS NOT NULL
  AND TRY_CAST([lat_city] AS FLOAT) BETWEEN -90 AND 90
  AND TRY_CAST([lng_city] AS FLOAT) BETWEEN -180 AND 180
  AND [city_id] BETWEEN 77121 AND 77140      -- мальдивские атоллы
ORDER BY [city_id];
GO

-- ---------------------------------------------------------------------------
-- 2. Заполнить point у мальдивских атоллов
-- ---------------------------------------------------------------------------
-- Проверки диапазона не формальность: geography::Point падает с ошибкой на широте вне
-- -90..90 и долготе вне -180..180, и одна такая строка оборвала бы весь UPDATE.
BEGIN TRANSACTION;

UPDATE [dbo].[city]
SET [point] = geography::Point(TRY_CAST([lat_city] AS FLOAT), TRY_CAST([lng_city] AS FLOAT), 4326)
WHERE [point] IS NULL
  AND TRY_CAST([lat_city] AS FLOAT) IS NOT NULL
  AND TRY_CAST([lng_city] AS FLOAT) IS NOT NULL
  AND TRY_CAST([lat_city] AS FLOAT) BETWEEN -90 AND 90
  AND TRY_CAST([lng_city] AS FLOAT) BETWEEN -180 AND 180
  AND [city_id] BETWEEN 77121 AND 77140;

PRINT 'Обновлено строк: ' + CAST(@@ROWCOUNT AS VARCHAR(20));

-- Посмотрите проверку ниже (шаг 3) и затем:
--   COMMIT TRANSACTION;   -- если всё верно
--   ROLLBACK TRANSACTION; -- если нет
GO

-- ---------------------------------------------------------------------------
-- 3. Проверка: обратное чтение point должно совпасть с lat_city/lng_city
-- ---------------------------------------------------------------------------
SELECT [city_id], [city], [lat_city], [lng_city],
       [point].Lat  AS point_lat,
       [point].Long AS point_lng,
       CASE WHEN [point] IS NULL THEN 'пусто'
            WHEN ABS([point].Lat  - TRY_CAST([lat_city] AS FLOAT)) < 0.0000001
             AND ABS([point].Long - TRY_CAST([lng_city] AS FLOAT)) < 0.0000001
            THEN 'ок' ELSE 'РАСХОЖДЕНИЕ' END AS sverka
FROM [dbo].[city]
WHERE [city_id] BETWEEN 77121 AND 77140
ORDER BY [city_id];
GO

-- ---------------------------------------------------------------------------
-- 4. То же самое для ВСЕХ городов с пустым point (по желанию)
-- ---------------------------------------------------------------------------
-- Сначала узнать масштаб и заодно увидеть, у скольких строк координаты нечисловые
-- (их UPDATE не тронет — TRY_CAST вернёт для них NULL):
--
-- SELECT
--     SUM(CASE WHEN [point] IS NULL AND TRY_CAST([lat_city] AS FLOAT) IS NOT NULL
--                                    AND TRY_CAST([lng_city] AS FLOAT) IS NOT NULL
--              THEN 1 ELSE 0 END) AS k_zapolneniyu,
--     SUM(CASE WHEN [point] IS NULL AND ([lat_city] IS NOT NULL AND TRY_CAST([lat_city] AS FLOAT) IS NULL)
--              THEN 1 ELSE 0 END) AS nechislovaya_shirota
-- FROM [dbo].[city];
--
-- И только потом, порциями по 5000 строк, чтобы не держать таблицу под длинной
-- блокировкой (строк в city сотни тысяч):
--
-- WHILE 1 = 1
-- BEGIN
--     UPDATE TOP (5000) [dbo].[city]
--     SET [point] = geography::Point(TRY_CAST([lat_city] AS FLOAT), TRY_CAST([lng_city] AS FLOAT), 4326)
--     WHERE [point] IS NULL
--       AND TRY_CAST([lat_city] AS FLOAT) IS NOT NULL
--       AND TRY_CAST([lng_city] AS FLOAT) IS NOT NULL
--       AND TRY_CAST([lat_city] AS FLOAT) BETWEEN -90 AND 90
--       AND TRY_CAST([lng_city] AS FLOAT) BETWEEN -180 AND 180;
--
--     IF @@ROWCOUNT = 0 BREAK;
-- END;
