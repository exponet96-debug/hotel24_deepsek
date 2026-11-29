-- ===========================================================================
-- Индексы для bigdata.dbo.PartnerFeed — витрины фида Островка.
--
-- Зачем: и выдача лендингов (usp_OstrovokLandingHotelSearch), и дозагрузка
-- меток на карте (HotelsDb.SearchOstrovokHotelsInBounds) сейчас просматривают
-- таблицу целиком и считают географию на каждой строке. На одной стране это
-- сотни миллисекунд, на второй вырастет линейно.
--
-- Скрипт можно запускать повторно: всё, что уже есть, пропускается. Ничего не
-- удаляется и не перезаписывается.
--
-- ВАЖНО, про импорт: import_csv_gz_to_mssql.ps1 с ключом -Recreate делает
-- DROP TABLE, а это уносит все индексы вместе с таблицей. После полного
-- пересоздания фида скрипт нужно прогнать заново. TRUNCATE индексы сохраняет.
--
-- ВАЖНО, про время: создание кластеризованного ключа перестраивает таблицу
-- целиком, с её json-колонками. На большом фиде это минуты и заметное место в
-- журнале транзакций. Запускать в тихое время.
-- ===========================================================================

USE [bigdata];
GO

SET NOCOUNT ON;
GO

DECLARE @objectId INT = OBJECT_ID(N'[dbo].[PartnerFeed]', N'U');

IF @objectId IS NULL
BEGIN
    PRINT N'Таблицы [bigdata].[dbo].[PartnerFeed] нет — выполнять нечего.';
    RETURN;
END;

-- --------------------------------------------------------------------------
-- 1. Что в таблице сейчас
-- --------------------------------------------------------------------------
DECLARE @rows BIGINT =
    (SELECT SUM(p.[rows]) FROM sys.partitions AS p
     WHERE p.[object_id] = @objectId AND p.[index_id] IN (0, 1));

DECLARE @hidType SYSNAME =
    (SELECT TYPE_NAME(c.[system_type_id]) FROM sys.columns AS c
     WHERE c.[object_id] = @objectId AND c.[name] = N'hid');

DECLARE @hidNullable BIT =
    (SELECT c.[is_nullable] FROM sys.columns AS c
     WHERE c.[object_id] = @objectId AND c.[name] = N'hid');

DECLARE @geoType SYSNAME =
    (SELECT TYPE_NAME(c.[user_type_id]) FROM sys.columns AS c
     WHERE c.[object_id] = @objectId AND c.[name] = N'geo_location');

DECLARE @hasClustered BIT =
    (SELECT CASE WHEN EXISTS (SELECT 1 FROM sys.indexes AS i
                              WHERE i.[object_id] = @objectId AND i.[index_id] = 1)
                 THEN 1 ELSE 0 END);

PRINT N'Строк в таблице: ' + ISNULL(CONVERT(NVARCHAR(32), @rows), N'?');
PRINT N'Тип hid: ' + ISNULL(@hidType, N'колонки нет') +
      N', допускает NULL: ' + ISNULL(CONVERT(NVARCHAR(1), @hidNullable), N'?');
PRINT N'Тип geo_location: ' + ISNULL(@geoType, N'колонки нет');
PRINT N'Кластеризованный индекс уже есть: ' + CONVERT(NVARCHAR(1), @hasClustered);

-- --------------------------------------------------------------------------
-- 2. Кластеризованный ключ по hid
--
-- Он нужен не сам по себе: пространственный индекс в SQL Server можно создать
-- только на таблице с кластеризованным первичным ключом. Заодно он убирает
-- кучу (heap) и делает поиск по hid — а им соединяется живая выдача со
-- статикой фида (FetchPartnerFeedHotelsByHids) — поиском по дереву.
--
-- Создаём только если hid действительно уникален и без NULL: иначе ключ не
-- создастся, и лучше сказать об этом внятно, чем получить ошибку посреди
-- скрипта.
-- --------------------------------------------------------------------------
IF @hasClustered = 1
BEGIN
    PRINT N'Кластеризованный индекс уже есть — пропускаю.';
END
ELSE IF @hidType IS NULL
BEGIN
    PRINT N'Колонки hid нет — кластеризованный ключ создать не по чему.';
END
ELSE IF @hidType IN (N'nvarchar', N'varchar', N'nchar', N'char')
BEGIN
    -- Строковый hid — ключ по нему возможен, но ширина строкового столбца в
    -- ключе ограничена, да и сравнение чисел строками медленнее. Правильнее
    -- привести колонку к целочисленному типу в том шаге импорта, где задаются
    -- типы, а не чинить это индексом.
    PRINT N'hid строкового типа (' + @hidType + N') — кластеризованный ключ не создаю.';
    PRINT N'Приведите hid к BIGINT/INT там же, где задаются типы остальных колонок, и повторите.';
END
ELSE IF @hidType NOT IN (N'int', N'bigint', N'smallint')
BEGIN
    -- Менять тип колонки вслепую нельзя: у numeric/decimal есть точность и масштаб,
    -- и ALTER COLUMN без них молча округлил бы данные.
    PRINT N'hid типа ' + @hidType + N' — не целочисленный, ключ не создаю. Скажите, какой это тип, и я допишу шаг.';
END
ELSE
BEGIN
    DECLARE @nullHid BIGINT;
    DECLARE @dupHid BIGINT;

    SELECT @nullHid = COUNT_BIG(*) FROM [dbo].[PartnerFeed] WHERE [hid] IS NULL;

    SELECT @dupHid = COUNT_BIG(*)
    FROM (SELECT [hid] FROM [dbo].[PartnerFeed]
          WHERE [hid] IS NOT NULL
          GROUP BY [hid] HAVING COUNT_BIG(*) > 1) AS d;

    PRINT N'hid: NULL-значений ' + CONVERT(NVARCHAR(32), @nullHid) +
          N', повторяющихся значений ' + CONVERT(NVARCHAR(32), @dupHid);

    IF @nullHid > 0 OR @dupHid > 0
    BEGIN
        PRINT N'hid не годится в первичный ключ как есть — сначала разберитесь с дублями и NULL.';
    END
    ELSE
    BEGIN
        IF @hidNullable = 1
        BEGIN
            PRINT N'Делаю hid NOT NULL (первичный ключ этого требует)...';
            DECLARE @alterSql NVARCHAR(MAX) =
                N'ALTER TABLE [dbo].[PartnerFeed] ALTER COLUMN [hid] ' + @hidType + N' NOT NULL;';
            EXEC sys.sp_executesql @alterSql;
        END;

        PRINT N'Создаю кластеризованный первичный ключ по hid (таблица перестраивается)...';
        ALTER TABLE [dbo].[PartnerFeed]
            ADD CONSTRAINT [PK_PartnerFeed] PRIMARY KEY CLUSTERED ([hid]);
        PRINT N'Готово.';
    END;
END;
GO

-- --------------------------------------------------------------------------
-- 3. Пространственный индекс по geo_location
--
-- Помогает выдаче лендингов: условие вида geo.STDistance(@point) <= @meters
-- в usp_OstrovokLandingHotelSearch пространственный индекс умеет использовать.
--
-- Запросу карты он пока не поможет: тот отбирает по широте и долготе
-- (geo_location.Lat/Long BETWEEN), а такое условие в пространственный индекс
-- не превращается. Если после замеров окажется, что карта всё ещё медленная,
-- менять надо запрос — на STIntersects с прямоугольником, — и это отдельная
-- правка кода, а не индекса.
-- --------------------------------------------------------------------------
DECLARE @objectId2 INT = OBJECT_ID(N'[dbo].[PartnerFeed]', N'U');

IF @objectId2 IS NULL
BEGIN
    PRINT N'Таблицы нет — пропускаю пространственный индекс.';
    RETURN;
END;

IF EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = @objectId2 AND [name] = N'SIX_PartnerFeed_geo_location')
BEGIN
    PRINT N'Пространственный индекс уже есть — пропускаю.';
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.columns AS c
                    WHERE c.[object_id] = @objectId2 AND c.[name] = N'geo_location'
                      AND TYPE_NAME(c.[user_type_id]) = N'geography')
BEGIN
    PRINT N'geo_location не типа geography — пространственный индекс не создаю.';
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.indexes
                    WHERE [object_id] = @objectId2 AND [index_id] = 1 AND [is_primary_key] = 1)
BEGIN
    PRINT N'Нет кластеризованного первичного ключа — пространственный индекс создать нельзя (см. шаг 2).';
END
ELSE
BEGIN
    PRINT N'Создаю пространственный индекс по geo_location...';
    CREATE SPATIAL INDEX [SIX_PartnerFeed_geo_location]
        ON [dbo].[PartnerFeed] ([geo_location])
        USING GEOGRAPHY_AUTO_GRID
        WITH (CELLS_PER_OBJECT = 16);
    PRINT N'Готово.';
END;
GO

-- --------------------------------------------------------------------------
-- 4. Обычные индексы под остальные запросы к фиду
--
-- region_country_code — им запрос карты сужает фид до страны лендинга
-- (см. SearchOstrovokHotelsInBounds), и это самая дешёвая часть отбора.
-- region_name + region_country_code — по ним ищется region_id города для
-- живого поиска (HotelsDb.FindOstrovokRegionId).
-- --------------------------------------------------------------------------
DECLARE @objectId3 INT = OBJECT_ID(N'[dbo].[PartnerFeed]', N'U');

IF @objectId3 IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE [object_id] = @objectId3 AND [name] = N'region_country_code')
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = @objectId3 AND [name] = N'IX_PartnerFeed_region_country_code')
BEGIN
    PRINT N'Создаю индекс по region_country_code...';
    CREATE NONCLUSTERED INDEX [IX_PartnerFeed_region_country_code]
        ON [dbo].[PartnerFeed] ([region_country_code]);
    PRINT N'Готово.';
END
ELSE
BEGIN
    PRINT N'Индекс по region_country_code уже есть или колонки нет — пропускаю.';
END;

IF @objectId3 IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE [object_id] = @objectId3 AND [name] = N'region_name')
   AND EXISTS (SELECT 1 FROM sys.columns WHERE [object_id] = @objectId3 AND [name] = N'region_id')
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = @objectId3 AND [name] = N'IX_PartnerFeed_region_name')
BEGIN
    PRINT N'Создаю индекс по region_name + region_country_code...';
    CREATE NONCLUSTERED INDEX [IX_PartnerFeed_region_name]
        ON [dbo].[PartnerFeed] ([region_name], [region_country_code])
        INCLUDE ([region_id]);
    PRINT N'Готово.';
END
ELSE
BEGIN
    PRINT N'Индекс по region_name уже есть или колонок нет — пропускаю.';
END;
GO

-- ---------------------------------------------------------------------------
-- Что в итоге есть на таблице. Одной строкой на индекс: имя, тип, колонки и
-- условие отбора у отфильтрованных. Нужно, чтобы после прогона не гадать, что
-- создалось, а что пропущено.
-- ---------------------------------------------------------------------------
SELECT
    i.[name]                AS index_name,
    i.[type_desc]           AS index_type,
    STUFF((
        SELECT N', ' + c.[name]
        FROM sys.index_columns AS ic
        INNER JOIN sys.columns AS c
            ON c.[object_id] = ic.[object_id] AND c.[column_id] = ic.[column_id]
        WHERE ic.[object_id] = i.[object_id]
          AND ic.[index_id] = i.[index_id]
          AND ic.[is_included_column] = 0
        ORDER BY ic.[key_ordinal]
        FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') AS key_columns,
    i.[has_filter],
    i.[filter_definition]
FROM sys.indexes AS i
WHERE i.[object_id] = OBJECT_ID(N'[dbo].[PartnerFeed]', N'U')
  AND i.[index_id] > 0
ORDER BY i.[index_id];
GO
