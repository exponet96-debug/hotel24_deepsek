-- Починка addresses_json у гостиниц, перенесённых скриптом insert_missing_hotels.sql
-- до исправления от 22.09.2026.
--
-- Что было не так. Адрес собирался через FOR JSON PATH, а массив components
-- подставлялся выражением вида CASE WHEN ... THEN JSON_QUERY(...) ELSE JSON_QUERY('[]') END.
-- FOR JSON вставляет результат JSON_QUERY вложенным JSON только когда JSON_QUERY —
-- самое внешнее выражение колонки; обёрнутый в CASE, он теряет эту пометку, и массив
-- попадает в документ экранированной строкой:
--
--   "components":"[{\"kind\":\"locality\",\"value\":\"Ситная\"}]"
--
-- вместо
--
--   "components":[{"kind":"locality","value":"Ситная"}]
--
-- Из-за этого счётчики "гостиниц в городе" (они читают
-- addresses_json -> components[kind='locality']) этих гостиниц не видят.
--
-- Город при этом никуда не делся — он внутри той самой строки. Поэтому пересчитывать
-- ничего не нужно: строку достаточно развернуть обратно в массив.
--
-- Правка идёт порциями по 2000 строк, каждая в своей короткой транзакции: по Hotels
-- круглосуточно ходят задания агента, и одна длинная транзакция заставила бы их ждать.

SET XACT_ABORT ON;

/* ---------------------------------------------------------------------------
   1. Сколько строк требует починки
   --------------------------------------------------------------------------- */

SELECT COUNT(*) AS k_pochinke
FROM [bigdata].[dbo].[Hotels] AS h
WHERE h.addresses_json IS NOT NULL
  AND JSON_QUERY(h.addresses_json, '$[0].components') IS NULL          -- не массив
  AND ISJSON(JSON_VALUE(h.addresses_json, '$[0].components')) = 1;     -- но строка с JSON

-- Как это выглядит сейчас и каким станет.
SELECT TOP (5)
       h.hotel_id,
       LEFT(h.addresses_json, 300) AS bylo,
       LEFT(JSON_MODIFY(h.addresses_json, '$[0].components',
                        JSON_QUERY(JSON_VALUE(h.addresses_json, '$[0].components'))), 300) AS stanet
FROM [bigdata].[dbo].[Hotels] AS h
WHERE h.addresses_json IS NOT NULL
  AND JSON_QUERY(h.addresses_json, '$[0].components') IS NULL
  AND ISJSON(JSON_VALUE(h.addresses_json, '$[0].components')) = 1;

/* ---------------------------------------------------------------------------
   2. Починка порциями
   --------------------------------------------------------------------------- */

DECLARE @batch INT = 2000;
DECLARE @rows INT = 1, @vsego INT = 0;

WHILE @rows > 0
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE TOP (@batch) h
        SET h.addresses_json =
                JSON_MODIFY(h.addresses_json, '$[0].components',
                            JSON_QUERY(JSON_VALUE(h.addresses_json, '$[0].components')))
        FROM [bigdata].[dbo].[Hotels] AS h
        WHERE h.addresses_json IS NOT NULL
          AND JSON_QUERY(h.addresses_json, '$[0].components') IS NULL
          AND ISJSON(JSON_VALUE(h.addresses_json, '$[0].components')) = 1;

        SET @rows = @@ROWCOUNT;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @err NVARCHAR(2000) = ERROR_MESSAGE();
        RAISERROR('Порция не починена. Ошибка: %s', 16, 1, @err);
        BREAK;
    END CATCH;

    IF @rows = 0 BREAK;

    SET @vsego += @rows;

    DECLARE @progress NVARCHAR(200) = N'Починено ' + CAST(@vsego AS NVARCHAR(20));
    RAISERROR(@progress, 0, 1) WITH NOWAIT;

    WAITFOR DELAY '00:00:00.200';
END;

/* ---------------------------------------------------------------------------
   3. Проверка
   --------------------------------------------------------------------------- */

-- Должно остаться 0.
SELECT COUNT(*) AS ostalos_slomannyh
FROM [bigdata].[dbo].[Hotels] AS h
WHERE h.addresses_json IS NOT NULL
  AND JSON_QUERY(h.addresses_json, '$[0].components') IS NULL
  AND ISJSON(JSON_VALUE(h.addresses_json, '$[0].components')) = 1;

-- Сколько российских гостиниц теперь с городом.
SELECT COUNT(*) AS vsego,
       SUM(CASE WHEN JSON_VALUE(addresses_json, '$[0].components[0].value') IS NULL
                THEN 1 ELSE 0 END) AS bez_goroda
FROM [bigdata].[dbo].[Hotels]
WHERE country_code = 'RU';
