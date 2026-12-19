USE [bigdata]
GO
/****** Тест SQL-запросов страницы-лендинга (19.12.2026).

      Зачем. У страницы лендинга (см. Landing.aspx.vb) два слоя SQL: выдача и
      «статика» — справочники z217499 (city, street, area, metro, beaches, каталоги,
      PlaceGuides) и статика bigdata.dbo.Hotels. Процедура повторяет ровно те запросы,
      которые делает страница, и по каждому возвращает время и число строк, — чтобы
      одним запуском увидеть, какая выборка тормозит, и сравнить до/после правок
      (индексов, кэша, запроса).

      Время — в микросекундах, по разнице sys.dm_exec_query_stats.total_elapsed_time
      вокруг каждого запроса (SYSDATETIME имеет разрешение около миллисекунды и на
      быстрых запросах даёт 0, поэтому по нему не меряем). Нужно право VIEW SERVER
      STATE — у логина сайта оно есть (этим же правом пользовалась и трассировка
      страницы). В первых цифрах у каждого шага есть время компиляции плана, при
      повторном запуске оно уходит.

      Что НЕ повторяет:
        * usp_LandingHotelSearch вызывается в конце настоящим вызовом (его result
          set'ы придут отдельными вкладками, время — строкой в отчёте). Это самая
          тяжёлая часть страницы; @runSearch = 0 отключает её.
        * запросы Островка (OstrovokHotelInfo) — их список hid приходит из API, в SQL
          его взять неоткуда, поэтому в тест не входят.
        * GeoIP (по IP посетителя) — в тест не входит.
        * GetNearbyPlaces (координаты ближайших объектов по справочникам) — тяжёлый
          и зависит от того, какие объекты строит страница; в тест не входит.

      Запуск:
        EXEC [bigdata].[dbo].[usp_LandingPageSqlTest] @cityId = 2, @streetId = 4012;

      Для города без улицы достаточно @cityId (например, @cityId = 1 — Москва).
      @lat/@lng можно задать явно (центр города берётся из city, если не заданы).
      @runSearch = 0 — не звать usp_LandingHotelSearch (только статика).
   ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_LandingPageSqlTest]
    @cityId INT,
    @streetId INT = NULL,
    @lat FLOAT = NULL,
    @lng FLOAT = NULL,
    @radiusKm FLOAT = NULL,
    @pageSize INT = 10,
    @runSearch BIT = 1
AS
BEGIN
    SET NOCOUNT ON;

    IF @radiusKm IS NULL SET @radiusKm = 10;

    DECLARE @steps TABLE (
        n INT IDENTITY(1, 1) NOT NULL,
        step NVARCHAR(200) NOT NULL,
        us INT NOT NULL,
        rows_cnt INT NULL,
        note NVARCHAR(400) NULL
    );

    DECLARE @q BIGINT, @us INT, @rows INT;
    DECLARE @t DATETIME2(7);
    DECLARE @centerLat FLOAT, @centerLng FLOAT, @cityName NVARCHAR(200);
    DECLARE @iso NVARCHAR(10), @title NVARCHAR(400), @descr NVARCHAR(MAX), @partArea NVARCHAR(200);
    DECLARE @streetJson NVARCHAR(2000), @hasGuide BIT;

    ---------------------------------------------------------------------------
    -- 1. Центр города (GetCityCenter): city + parts + countries + city_type
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT TOP (1)
        @centerLat = [city].[lat_city],
        @centerLng = [city].[lng_city],
        @cityName = [city].[city]
    FROM [z217499].[dbo].[city] AS [city]
    LEFT JOIN [z217499].[dbo].[parts] AS [pt] ON [pt].[id] = [city].[part]
    LEFT JOIN [z217499].[dbo].[countries] AS [co] ON [co].[id] = [pt].[country]
    LEFT JOIN [z217499].[dbo].[city_type] AS [ct] ON [ct].[id] = [city].[city_type]
    WHERE [city].[city_id] = @cityId;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'город: центр (city + parts + countries + city_type)', @us, @rows, @cityName);

    IF @lat IS NULL SET @lat = @centerLat;
    IF @lng IS NULL SET @lng = @centerLng;

    ---------------------------------------------------------------------------
    -- 2. ISO страны (GetCountryIsoCode; то же внутри usp_LandingHotelSearch)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT TOP (1) @iso = ci.#ISO
    FROM [z217499].[dbo].[city] c
    INNER JOIN [z217499].[dbo].[countries] co ON c.country = co.id
    INNER JOIN [z217499].[dbo].[country_en] ce ON ce.country = co.id
    INNER JOIN [z217499].[dbo].[country_iso] ci ON ci.Country = co.country_en
    WHERE c.city_id = @cityId;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'страна: ISO (country_iso)', @us, @rows, @iso);

    ---------------------------------------------------------------------------
    -- 3-4. Заголовок и описание города (GetLandingPageTitle / GetCityPageMeta)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT @title = [title] FROM [z217499].[dbo].[city] WHERE [city_id] = @cityId;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'город: title (city.title)', @us, @rows, NULL);

    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT @descr = [description] FROM [z217499].[dbo].[city] WHERE [city_id] = @cityId;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'город: description (city.description)', @us, @rows, NULL);

    ---------------------------------------------------------------------------
    -- 5. Район области (GetPartAreaNameForCity)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT @partArea = pa.[part_area]
    FROM [z217499].[dbo].[part_area] AS pa
    INNER JOIN [z217499].[dbo].[city] AS c ON c.[part_area_id] = pa.[id]
    WHERE c.[city_id] = @cityId;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'город: район области (part_area)', @us, @rows, @partArea);

    ---------------------------------------------------------------------------
    -- 6-7. Улица (только при @streetId): json_response и координаты
    ---------------------------------------------------------------------------
    IF @streetId IS NOT NULL
    BEGIN
        SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                  FROM sys.dm_exec_query_stats qs
                  CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                  WHERE st.objectid = @@PROCID
                    AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                          ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                        NOT LIKE N'%dm_exec_query_stats%');

        SELECT TOP (1) @streetJson = [json_response] FROM [z217499].[dbo].[street] WHERE [street_id] = @streetId;
        SET @rows = @@ROWCOUNT;

        SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                   FROM sys.dm_exec_query_stats qs
                   CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                   WHERE st.objectid = @@PROCID
                     AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                           ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                         NOT LIKE N'%dm_exec_query_stats%') - @q;
        IF @us < 0 SET @us = 0;

        INSERT @steps(step, us, rows_cnt, note)
        VALUES (N'улица: json_response (street)', @us, @rows, NULL);

        SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                  FROM sys.dm_exec_query_stats qs
                  CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                  WHERE st.objectid = @@PROCID
                    AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                          ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                        NOT LIKE N'%dm_exec_query_stats%');

        SELECT TOP (1)
            [street].[lat], [street].[lng], [street].[street], [street].[street_pred], [street].[street_url],
            [street].[city_id], [city].[city] AS city_name, [city].[city_pred], [city].[city2],
            [city].[part] AS part_id, [pt].[part] AS part_name,
            [pt].[country] AS country_id, [co].[country] AS country_name, [co].[country2] AS country_url
        FROM [z217499].[dbo].[street] AS [street]
        LEFT JOIN [z217499].[dbo].[city] AS [city] ON [street].[city_id] = [city].[city_id]
        LEFT JOIN [z217499].[dbo].[parts] AS [pt] ON [pt].[id] = [city].[part]
        LEFT JOIN [z217499].[dbo].[countries] AS [co] ON [co].[id] = [pt].[country]
        WHERE [street].[street_id] = @streetId;
        SET @rows = @@ROWCOUNT;

        SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                   FROM sys.dm_exec_query_stats qs
                   CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                   WHERE st.objectid = @@PROCID
                     AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                           ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                         NOT LIKE N'%dm_exec_query_stats%') - @q;
        IF @us < 0 SET @us = 0;

        INSERT @steps(step, us, rows_cnt, note)
        VALUES (N'улица: координаты и город (street + city)', @us, @rows, NULL);
    END

    ---------------------------------------------------------------------------
    -- 8. Районы города (GetDistrictsForCity / GetAreasForCity)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT [id], [area], [area2], [lat], [lng]
    INTO #t_area
    FROM [z217499].[dbo].[area] WHERE [city_id] = @cityId ORDER BY [area];
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'районы города (area)', @us, @rows, NULL);
    DROP TABLE #t_area;

    ---------------------------------------------------------------------------
    -- 9. Метро (GetMetroStationsForCity)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT [m].[metro_id] AS station_id, [m].[metro] AS station_name, [m].[lat], [m].[lng], [m].[metro2] AS slug,
           [v].[vetka_id] AS line_id, [v].[vetka] AS line_name, [v].[vetka_css] AS line_css
    INTO #t_metro
    FROM [z217499].[dbo].[metro] AS [m]
    LEFT JOIN [z217499].[dbo].[vetka] AS [v] ON [v].[vetka_id] = [m].[vetka_id]
    WHERE [m].[city] = @cityId
    ORDER BY [m].[metro];
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'метро и линии (metro + vetka)', @us, @rows, NULL);
    DROP TABLE #t_metro;

    ---------------------------------------------------------------------------
    -- 10. Пляжи (GetBeachesForCity)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT [id], [beach], [lat], [lng]
    INTO #t_beach
    FROM [z217499].[dbo].[beaches] WHERE [city_id] = @cityId ORDER BY [beach];
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'пляжи (beaches)', @us, @rows, NULL);
    DROP TABLE #t_beach;

    ---------------------------------------------------------------------------
    -- 11. Какие разделы каталога есть в городе (GetAvailableCatalogsForCity)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT
        'malls' AS type_key,
        CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[torg_center] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END AS has_data
    UNION ALL SELECT 'science', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[science] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'aqua-parks', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[aquapark] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'edu', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[edu_export] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'zoo', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[zoo] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'city-clinical-hospitals', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[clinical_hospitals] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'concert-halls', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[concerthalls] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'area', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[area] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'expo', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[expocenter] WHERE [city] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'night-clubs', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[nightclubs] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'embassy', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[embassy] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'stadiums', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[stadiums] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'law-court', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[law_court] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'museums', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[museums] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'residential-complex', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[residential_complex] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'bathhouses', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[bathhouse] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'zags', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[zags] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'mfc', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[mfc] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'fsin', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[fsin] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'beaches', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[beaches] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'government-agencies', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[government] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'bus-stations', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[busvokzal] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'restaurants', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[restaurant] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'factories', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[factories] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'churches', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[churches] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'mosques', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[mosque] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'mil', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[voenkomats] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'vetki', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[vetka] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'metro', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[metro] WHERE [city] = @cityId) THEN 1 ELSE 0 END
    UNION ALL SELECT 'street', CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[street] WHERE [city_id] = @cityId) THEN 1 ELSE 0 END;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'разделы каталога города (torg_center, science, …)', @us, @rows, NULL);

    ---------------------------------------------------------------------------
    -- 12. Вокзалы/аэропорты города (GetAvailableCatalogsForCity, вторая часть)
    ---------------------------------------------------------------------------
    SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
              FROM sys.dm_exec_query_stats qs
              CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
              WHERE st.objectid = @@PROCID
                AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                      ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                    NOT LIKE N'%dm_exec_query_stats%');

    SELECT 'vokzal' AS type_key,
           CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[vok] WHERE [city_id] = @cityId AND [vok_type] = 1 AND [vok_id] NOT IN (30, 61)) THEN 1 ELSE 0 END AS has_data
    UNION ALL
    SELECT 'aeroport',
           CASE WHEN EXISTS(SELECT 1 FROM [z217499].[dbo].[vok] WHERE [city_id] = @cityId AND [vok_type] = 2 AND [vok_id] NOT IN (30, 61)) THEN 1 ELSE 0 END;
    SET @rows = @@ROWCOUNT;

    SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
               FROM sys.dm_exec_query_stats qs
               CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
               WHERE st.objectid = @@PROCID
                 AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                       ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                     NOT LIKE N'%dm_exec_query_stats%') - @q;
    IF @us < 0 SET @us = 0;

    INSERT @steps(step, us, rows_cnt, note)
    VALUES (N'вокзалы/аэропорты (vok)', @us, @rows, NULL);

    ---------------------------------------------------------------------------
    -- 13-14. Рассказ об улице (PlaceGuides): наличие и текст (90 дней)
    ---------------------------------------------------------------------------
    IF @streetId IS NOT NULL
    BEGIN
        SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                  FROM sys.dm_exec_query_stats qs
                  CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                  WHERE st.objectid = @@PROCID
                    AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                          ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                        NOT LIKE N'%dm_exec_query_stats%');

        SELECT @hasGuide = CASE WHEN EXISTS(
            SELECT 1 FROM [z217499].[dbo].[PlaceGuides]
            WHERE kind = N'street' AND place_id = @streetId
              AND created_at >= DATEADD(DAY, -90, SYSUTCDATETIME())
        ) THEN 1 ELSE 0 END;
        SET @rows = 1;

        SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                   FROM sys.dm_exec_query_stats qs
                   CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                   WHERE st.objectid = @@PROCID
                     AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                           ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                         NOT LIKE N'%dm_exec_query_stats%') - @q;
        IF @us < 0 SET @us = 0;

        INSERT @steps(step, us, rows_cnt, note)
        VALUES (N'PlaceGuides: есть свежий рассказ (street)', @us, @rows, CAST(@hasGuide AS NVARCHAR(10)));

        SET @q = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                  FROM sys.dm_exec_query_stats qs
                  CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                  WHERE st.objectid = @@PROCID
                    AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                          ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                        NOT LIKE N'%dm_exec_query_stats%');

        SELECT TOP (1) @descr = [guide_html] FROM [z217499].[dbo].[PlaceGuides]
        WHERE kind = N'street' AND place_id = @streetId
          AND created_at >= DATEADD(DAY, -90, SYSUTCDATETIME());
        SET @rows = @@ROWCOUNT;

        SET @us = (SELECT ISNULL(SUM(qs.total_elapsed_time), 0)
                   FROM sys.dm_exec_query_stats qs
                   CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
                   WHERE st.objectid = @@PROCID
                     AND SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
                           ((CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END - qs.statement_start_offset) / 2) + 1)
                         NOT LIKE N'%dm_exec_query_stats%') - @q;
        IF @us < 0 SET @us = 0;

        INSERT @steps(step, us, rows_cnt, note)
        VALUES (N'PlaceGuides: guide_html (street)', @us, @rows, NULL);
    END

    ---------------------------------------------------------------------------
    -- 15. Выдача (usp_LandingHotelSearch) — настоящий вызов; его result set'ы
    --     придут отдельными вкладками, время — в отчёте.
    -- ---------------------------------------------------------------------------
    IF @runSearch = 1 AND @centerLat IS NOT NULL AND @centerLng IS NOT NULL
    BEGIN
        -- Операторы usp_LandingHotelSearch принадлежат ей, а не нам (@@PROCID), поэтому
        -- её время берётся по часам — она заметно длиннее миллисекунды.
        SET @t = SYSDATETIME();
        EXEC [bigdata].[dbo].[usp_LandingHotelSearch]
            @centerLat = @lat,
            @centerLng = @lng,
            @maxRadiusKm = @radiusKm,
            @cityId = @cityId,
            @freshPriceDays = 1,
            @freshPriceRequireStamp = 0,
            @sortBy = 'distance',
            @pageNumber = 1,
            @pageSize = @pageSize;
        SET @us = DATEDIFF(MICROSECOND, @t, SYSDATETIME());
        IF @us < 0 SET @us = 0;

        INSERT @steps(step, us, rows_cnt, note)
        VALUES (N'выдача: usp_LandingHotelSearch', @us, NULL, N'результат — отдельные вкладки');
    END

    ---------------------------------------------------------------------------
    -- Отчёт по шагам
    ---------------------------------------------------------------------------
    SELECT n, step, us, rows_cnt, note FROM @steps ORDER BY n;
    SELECT COUNT(*) AS steps, SUM(us) AS total_us FROM @steps;
END
GO

/* Пример:
   EXEC [bigdata].[dbo].[usp_LandingPageSqlTest] @cityId = 2, @streetId = 4012;

   Москва, город (без улицы):
   EXEC [bigdata].[dbo].[usp_LandingPageSqlTest] @cityId = 1;

   Только статика, без выдачи:
   EXEC [bigdata].[dbo].[usp_LandingPageSqlTest] @cityId = 2, @streetId = 4012, @runSearch = 0;
*/
