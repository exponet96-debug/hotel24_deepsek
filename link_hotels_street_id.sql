-- ============================================================================
-- Привязка гостиниц bigdata.dbo.Hotels к улицам z217499.dbo.street.
--
-- 30.12.2026: владелец попросил добавить bigdata.dbo.Hotels.street_id и
-- хранимую процедуру, которая заполняет его по адресу гостиницы.
--
-- Что делает процедура:
--   1. Достаёт из addresses_json[locale='ru'] компонент kind='street' (улицу)
--      и город: locality_ru, а если он пуст — компонент kind='locality'.
--   2. Ищет в z217499.dbo.street улицу с тем же городом и названием. Сравнение
--      регистронезависимое и без учёта акцентов (Cyrillic_General_100_CI_AI),
--      пробелы по краям не важны. У названий улиц z217499 отрезается хвост в
--      скобках: «улица Просвещения (Адлер)» — это та же улица Просвещения
--      (из-за таких хвостов в Сочи прямым сравнением не находилось ~1500 улиц).
--   3. Если у города/улицы несколько записей (одинаковые названия в разных
--      районах/городах), берётся ближайшая к координатам гостиницы запись
--      (street.point -> Hotels.geo_location). Без координат — первая по street_id.
--   4. Пересобирает street_id целиком: сначала обнуляет старые ссылки, затем
--      ставит найденные. Не нашедшие адреса остаются NULL. Повторный запуск
--      безопасен и обновляет связи после изменения адресов/справочника.
--
-- Запуск: EXEC bigdata.dbo.usp_Hotels_UpdateStreetId;
-- ============================================================================

SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF COL_LENGTH(N'bigdata.dbo.Hotels', N'street_id') IS NULL
BEGIN
    ALTER TABLE bigdata.dbo.Hotels ADD street_id int NULL;
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM bigdata.sys.indexes i
    JOIN bigdata.sys.tables t ON t.object_id = i.object_id
    WHERE t.name = N'Hotels' AND i.name = N'IX_Hotels_street_id'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Hotels_street_id
        ON bigdata.dbo.Hotels(street_id)
        WHERE street_id IS NOT NULL;
END;
GO

USE bigdata;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Hotels_UpdateStreetId
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF OBJECT_ID('tempdb..#HotelStreet') IS NOT NULL DROP TABLE #HotelStreet;

    SELECT
        h.hotel_id,
        CAST(LTRIM(RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(h.locality_ru)), N''), c.locality))) AS nvarchar(100))
            COLLATE Cyrillic_General_100_CI_AI AS city,
        CAST(LTRIM(RTRIM(c.street)) AS nvarchar(400))
            COLLATE Cyrillic_General_100_CI_AI AS street,
        h.geo_location AS geo
    INTO #HotelStreet
    FROM bigdata.dbo.Hotels h
    CROSS APPLY OPENJSON(h.addresses_json)
        WITH (locale nvarchar(20) '$.locale', comps nvarchar(max) '$.components' AS JSON) a
    CROSS APPLY (
        SELECT
            MAX(CASE WHEN j.kind = 'street' THEN j.value END) AS street,
            MAX(CASE WHEN j.kind = 'locality' THEN j.value END) AS locality
        FROM OPENJSON(a.comps)
            WITH (kind nvarchar(50) '$.kind', value nvarchar(1000) '$.value') j
    ) c
    WHERE LOWER(a.locale) = 'ru'
      AND ISJSON(h.addresses_json) = 1;

    IF OBJECT_ID('tempdb..#StreetLookup') IS NOT NULL DROP TABLE #StreetLookup;

    SELECT
        s.street_id,
        s.city_id,
        s.point AS geo,
        CAST(ci.city AS nvarchar(100)) COLLATE Cyrillic_General_100_CI_AI AS city_norm,
        CAST(LTRIM(RTRIM(CASE
                WHEN CHARINDEX('(', s.street) > 0
                    THEN LEFT(s.street, CHARINDEX('(', s.street) - 1)
                ELSE s.street
            END)) AS nvarchar(400)) COLLATE Cyrillic_General_100_CI_AI AS street_norm
    INTO #StreetLookup
    FROM z217499.dbo.street s
    LEFT JOIN z217499.dbo.city ci ON ci.city_id = s.city_id;

    CREATE INDEX IX_StreetLookup ON #StreetLookup(city_norm, street_norm) INCLUDE (geo);
    CREATE INDEX IX_HotelStreet ON #HotelStreet(city, street) INCLUDE (geo);

    IF OBJECT_ID('tempdb..#HotelStreetMatch') IS NOT NULL DROP TABLE #HotelStreetMatch;

    SELECT a.hotel_id, best.street_id
    INTO #HotelStreetMatch
    FROM #HotelStreet a
    CROSS APPLY (
        SELECT TOP (1) s.street_id
        FROM #StreetLookup s
        WHERE s.city_norm = a.city
          AND s.street_norm = a.street
        ORDER BY
            CASE
                WHEN a.geo IS NOT NULL AND s.geo IS NOT NULL THEN s.geo.STDistance(a.geo)
                ELSE 1e30
            END,
            s.street_id
    ) best
    WHERE best.street_id IS NOT NULL;

    -- Ближайшая улица среди дублей: если у одной гостиницы несколько подходящих
    -- street_id, TOP (1) выше уже выбрал один. #HotelStreet — одна строка на
    -- hotel_id (рассчитано на один ru-адрес), поэтому #HotelStreetMatch без дублей.

    BEGIN TRANSACTION;

    UPDATE h
    SET h.street_id = NULL
    FROM bigdata.dbo.Hotels h
    WHERE h.street_id IS NOT NULL;

    UPDATE h
    SET h.street_id = m.street_id
    FROM bigdata.dbo.Hotels h
    INNER JOIN #HotelStreetMatch m ON m.hotel_id = h.hotel_id;

    COMMIT TRANSACTION;

    SELECT
        (SELECT COUNT(*) FROM bigdata.dbo.Hotels) AS hotels_total,
        (SELECT COUNT(*) FROM bigdata.dbo.Hotels WHERE street_id IS NOT NULL) AS hotels_linked;
END;
GO

EXEC bigdata.dbo.usp_Hotels_UpdateStreetId;
GO
