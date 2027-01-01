-- Новый пересчёт z217499.dbo.city.count_hotels — по адресу, а не по радиусу.
--
-- Что считается:
--   1) только гостиницы, у которых в адресе (components kind='locality', locale='ru',
--      заранее разложен в bigdata.dbo.Hotels.locality_ru) есть этот город/посёлок.
--      Название сравнивается без учёта регистра и разницы ё/е; стандартная приставка
--      типа населённого пункта отбрасывается: «Андреевка», «рабочий посёлок Андреевка»,
--      «посёлок городского типа Андреевка», «село Андреевка» — одна и та же Андреевка.
--      Это именно locality из адреса, а не номер дома/улица/название отеля и не
--      координатный радиус: соседние деревни в счёт уже не попадают.
--   2) цена свежая: price IS NOT NULL, price_updated_at заполнена и не старше
--      14 суток (SYSUTCDATETIME), т.е. окно «2 недели». NULL-отметка НЕ считается
--      свежей; это осознанно строже, чем в старом лендинговом фильтре.
--   3) не квартира/апартаменты. В фиде это один тип apartment: функция
--      fn_GetAccommodationTypeRu переводит его в «Апартаменты», а старый скрипт
--      fix_types_json.sql сопоставляет «Квартира» с тем же кодом apartment.
--      «Апарт-отель» — отдельный код apart-hotel, это гостиница, его НЕ исключаем.
--
-- Для каждого города России (и любого другого при @CountryId = NULL) поле
-- пересчитывается заново: 0, если подходящих гостиниц в адресе с таким locality нет.
-- Города-однофамильцы получают одинаковый счётчик: в задаче сверка идёт по названию
-- населённого пункта в адресе, без разбора region/area из адреса.
--
-- Примеры:
--   EXEC z217499.dbo.usp_RecalcCityCountHotels;
--   EXEC z217499.dbo.usp_RecalcCityCountHotels @CountryId = 162;
--   EXEC z217499.dbo.usp_RecalcCityCountHotels @FreshPriceDays = 14, @CountryId = 162;
--
-- Старая usp_UpdateCityCountHotels (радиус 2 км) остаётся отдельной процедурой;
-- этот пересчёт её не вызывает и наоборот. Обе пишут в одно поле count_hotels.
USE [z217499];
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_RecalcCityCountHotels]
    @FreshPriceDays INT = 14,
    @CountryId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @FreshPriceDays IS NULL OR @FreshPriceDays <= 0 OR @FreshPriceDays > 3650
    BEGIN
        THROW 50003, N'@FreshPriceDays должен быть больше 0 и не больше 3650.', 1;
        RETURN;
    END

    -- Уже отфильтрованные по свежести цены и типу гостиницы, сгруппированные по
    -- locality из адреса. Пустой locality означает «город в адресе не указан» —
    -- такой объект не может подтвердить принадлежность ни одному городу.
    CREATE TABLE #Localities
    (
        locality_ru NVARCHAR(1000) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL PRIMARY KEY,
        hotel_count INT NOT NULL
    );

    INSERT INTO #Localities (locality_ru, hotel_count)
    SELECT
        LTRIM(RTRIM(h.locality_ru)) AS locality_ru,
        COUNT(*) AS hotel_count
    FROM [bigdata].[dbo].[Hotels] AS h
    WHERE ISNULL(LTRIM(RTRIM(h.locality_ru)), N'') <> N''
      AND h.price IS NOT NULL
      AND h.price_updated_at IS NOT NULL
      AND h.price_updated_at >= DATEADD(DAY, -@FreshPriceDays, SYSUTCDATETIME())
      AND LOWER(ISNULL(
              [z217499].[dbo].[fn_GetAccommodationTypeRu](JSON_VALUE(h.types_json, '$[0]')),
              N'')) <> N'апартаменты'
    GROUP BY LTRIM(RTRIM(h.locality_ru));

    -- Нормализованное имя населённого пункта: убрать только стандартную приставку
    -- типа (самую длинную из подходящих), затем привести регистр и ё/е к одному виду.
    -- Важно: не отрезаем произвольный «префикс до последнего слова» — иначе
    -- «Нижний Новгород» превратился бы в «Новгород», а «Красная Поляна» в «Поляна».
    CREATE TABLE #Names
    (
        normalized_name NVARCHAR(1000) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL PRIMARY KEY,
        hotel_count INT NOT NULL
    );

    ;WITH Normalized AS
    (
        SELECT
            LTRIM(RTRIM(CASE
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'город субпровинциального значения %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'город субпровинциального значения '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'город республиканского значения %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'город республиканского значения '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'поселок городского типа %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'поселок городского типа '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'поселок городского подчинения %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'поселок городского подчинения '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'рабочий поселок %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'рабочий поселок '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'курортный поселок %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'курортный поселок '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'дачный поселок %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'дачный поселок '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'город областного подчинения %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'город областного подчинения '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'город краевого подчинения %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'город краевого подчинения '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'поселок %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'поселок '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'село %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'село '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'деревня %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'деревня '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'станица %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'станица '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'хутор %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'хутор '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'аул %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'аул '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'слобода %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'слобода '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'пгт.%'
                    THEN STUFF(l.locality_ru, 1, LEN(N'пгт.'), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'пгт %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'пгт '), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'пос.%'
                    THEN STUFF(l.locality_ru, 1, LEN(N'пос.'), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'дер.%'
                    THEN STUFF(l.locality_ru, 1, LEN(N'дер.'), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'г.%'
                    THEN STUFF(l.locality_ru, 1, LEN(N'г.'), N'')
                WHEN REPLACE(LOWER(l.locality_ru), N'ё', N'е') LIKE N'город %'
                    THEN STUFF(l.locality_ru, 1, LEN(N'город '), N'')
                ELSE l.locality_ru
            END)) AS normalized_name,
            l.hotel_count
        FROM #Localities AS l
    )
    INSERT INTO #Names (normalized_name, hotel_count)
    SELECT
        UPPER(REPLACE(LOWER(normalized_name), N'ё', N'е')) AS normalized_name,
        SUM(hotel_count) AS hotel_count
    FROM Normalized
    WHERE ISNULL(normalized_name, N'') <> N''
    GROUP BY UPPER(REPLACE(LOWER(normalized_name), N'ё', N'е'));

    -- Пересчитываем всё выбранное поле заново (старые радиусные значения исчезают).
    UPDATE c
       SET c.count_hotels = ISNULL(n.hotel_count, 0)
    FROM [z217499].[dbo].[city] AS c
    LEFT JOIN #Names AS n
        ON n.normalized_name = UPPER(REPLACE(LOWER(LTRIM(RTRIM(c.city))), N'ё', N'е'))
    WHERE @CountryId IS NULL OR c.country = @CountryId;

    -- Короткая сводка для вызывающего: сколько городов пересчитано и сколько из них
    -- имеют больше 5 гостиниц (тот же порог, что в каталоге регионов).
    SELECT
        COUNT(*) AS recalculated_cities,
        SUM(CASE WHEN c.count_hotels > 5 THEN 1 ELSE 0 END) AS cities_with_more_than_5,
        SUM(CASE WHEN c.count_hotels > 0 THEN 1 ELSE 0 END) AS cities_with_hotels,
        SUM(c.count_hotels) AS hotel_mentions_total
    FROM [z217499].[dbo].[city] AS c
    WHERE @CountryId IS NULL OR c.country = @CountryId;
END
GO
