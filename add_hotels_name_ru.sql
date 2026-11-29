-- ============================================================================
-- Название гостиницы отдельной колонкой: bigdata.dbo.Hotels.name_ru
--
-- Зачем. Подсказка по названию в форме поиска (HotelSuggest.ashx) должна
-- отвечать на каждую набранную букву. Названия в таблице нет — оно лежит внутри
-- names_json, среди локализаций. Искать LIKE по JSON нельзя: это полный проход
-- по таблице на каждое нажатие клавиши, и никакой индекс к блобу не применить.
--
-- После скрипта название лежит готовой строкой с индексом, и подсказка
-- становится поиском по началу строки — единицы миллисекунд.
--
-- Правило разбора повторяет ExtractLocalizedValue в коде (HotelsCommon.vb):
-- из names_json берётся элемент с locale = 'ru', а если такого нет — первый
-- элемент массива. Порядок элементов сохраняется через [key] из OPENJSON,
-- поэтому "первый" здесь тот же самый, что видит код.
--
-- Пустая строка означает "разобрано, названия нет". NULL — "ещё не разбирали".
--
-- ----------------------------------------------------------------------------
-- ЧТОБЫ БАЗА НЕ ВСТАВАЛА, пока скрипт работает, — всё как в
-- add_hotels_locality_ru.sql:
--
-- * всё идёт порциями по тысяче строк, каждая — своя короткая транзакция;
-- * после каждой порции скрипт спит столько же, сколько она работала
--   (@throttlePercent): половина мощности, и чем сервер занятее, тем сильнее
--   скрипт отступает — сам, без настройки;
-- * OPTION (MAXDOP 1): скрипт работает на одном ядре и не отнимает у сайта
--   весь процессор на параллельном проходе по большой таблице;
-- * LOCK_TIMEOUT: чужую блокировку ждём не дольше 5 секунд;
-- * DEADLOCK_PRIORITY LOW: при взаимной блокировке сервер снимает скрипт, а не
--   запрос сайта;
-- * ROWLOCK и мелкие порции против эскалации блокировки до уровня таблицы;
-- * скрипт можно в любой момент остановить и запустить заново — он продолжит с
--   места остановки, потому что берёт только строки с NULL.
-- ----------------------------------------------------------------------------
--
-- Код колонку не требует: HotelsDb.SuggestHotelsByName сначала проверяет её
-- наличие через COL_LENGTH и, если колонки нет, просто ничего не подсказывает —
-- форма поиска работает как раньше. Порядок выкладки скрипта и кода значения
-- не имеет.
-- ============================================================================

USE [bigdata];
GO

SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;
GO

-- ---------------------------------------------------------------------------
-- 1. Колонка (операция над метаданными, мгновенная)
-- ---------------------------------------------------------------------------
IF COL_LENGTH('dbo.Hotels', 'name_ru') IS NULL
BEGIN
    ALTER TABLE dbo.Hotels ADD name_ru nvarchar(400) NULL;
END
GO

-- ---------------------------------------------------------------------------
-- 2. Заполнение порциями
-- ---------------------------------------------------------------------------
SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;

-- @batchSize — сколько гостиниц за одну порцию. 1000, а не 5000: порция держит
--              блокировки и грузит диск ровно столько, сколько идёт, поэтому
--              короткая порция даёт сайту вклиниться между ними. Если база
--              свободна и хочется быстрее — поднимайте, скрипт от этого не
--              сломается.
DECLARE @batchSize int = 1000;

-- @throttlePercent — главный тормоз: после каждой порции скрипт спит столько же
--              времени, сколько эта порция работала, умноженное на этот процент.
--              100 — половина мощности: секунду работаем, секунду отдыхаем.
--              Приём самонастраивающийся: когда сервер занят и порции идут
--              медленнее, скрипт сам отступает сильнее. 0 — без тормоза,
--              200 — треть мощности.
DECLARE @throttlePercent int = 100;

-- Потолок паузы, миллисекунды: чтобы одна застрявшая порция не усыпила скрипт
-- на полчаса.
DECLARE @maxPauseMs int = 5000;

-- @delayBetweenBatches — дополнительная пауза поверх тормоза, фиксированная.
--              Обычно не нужна, но пусть будет под рукой.
DECLARE @delayBetweenBatches char(12) = '00:00:00.000';

-- bigint, а не int: hotel_id в этой таблице доходит до значений больше двух
-- миллиардов, и int на них переполняется.
DECLARE @lastId bigint = 0;
DECLARE @rows int = 0;
DECLARE @failures int = 0;
DECLARE @startedAt datetime2 = SYSUTCDATETIME();
DECLARE @batchStartedAt datetime2;
DECLARE @batchMs int = 0;
DECLARE @pauseMs int = 0;
DECLARE @pause char(12);
DECLARE @message nvarchar(300);

WHILE 1 = 1
BEGIN
    IF OBJECT_ID('tempdb..#batch') IS NOT NULL DROP TABLE #batch;

    SET @rows = 0;
    SET @batchStartedAt = SYSUTCDATETIME();

    BEGIN TRY
        -- В порцию берём ТОЛЬКО идентификаторы: names_json тяжёлый, и копировать
        -- его в tempdb значит прочитать и записать одно и то же дважды.
        SELECT TOP (@batchSize) [hotel_id]
        INTO #batch
        FROM dbo.Hotels
        WHERE [hotel_id] > @lastId
          AND [name_ru] IS NULL
        ORDER BY [hotel_id]
        -- Одно ядро вместо всех: без этого сервер может распараллелить проход по
        -- большой таблице и выбрать весь процессор, а сайту в это время остаётся
        -- ждать. Скрипту скорость не критична, сайту отзывчивость — да.
        OPTION (MAXDOP 1);

        SET @rows = @@ROWCOUNT;

        IF @rows > 0
        BEGIN
            CREATE UNIQUE CLUSTERED INDEX [PK_batch] ON #batch ([hotel_id]);

            SET @lastId = (SELECT MAX([hotel_id]) FROM #batch);

            BEGIN TRANSACTION;

            -- OPENJSON без WITH — чтобы получить [key], то есть порядковый номер
            -- элемента в массиве. Он нужен для правила "нет русской локали —
            -- берём первый элемент": иначе "первый" зависел бы от того, в каком
            -- порядке сервер вернёт строки, и мог бы разойтись с тем, что
            -- показывает код.
            ;WITH parsed AS (
                SELECT b.[hotel_id],
                       TRY_CAST(JSON_VALUE([item].[value], '$.locale') AS nvarchar(10)) AS locale,
                       TRY_CAST(JSON_VALUE([item].[value], '$.value')  AS nvarchar(400)) AS hotel_name,
                       TRY_CAST([item].[key] AS int) AS item_index
                FROM #batch AS b
                INNER JOIN dbo.Hotels AS h ON h.[hotel_id] = b.[hotel_id]
                CROSS APPLY OPENJSON(h.[names_json]) AS [item]
            ),
            ranked AS (
                SELECT [hotel_id], hotel_name,
                       ROW_NUMBER() OVER (
                           PARTITION BY [hotel_id]
                           -- Сначала русская локаль, потом порядок в массиве.
                           ORDER BY CASE WHEN locale = N'ru' THEN 0 ELSE 1 END, item_index
                       ) AS rn
                FROM parsed
                WHERE hotel_name IS NOT NULL AND hotel_name <> N''
            )
            UPDATE h
            SET h.[name_ru] = LEFT(r.hotel_name, 400)
            FROM dbo.Hotels AS h WITH (ROWLOCK)
            INNER JOIN ranked AS r ON r.[hotel_id] = h.[hotel_id] AND r.rn = 1
            WHERE h.[name_ru] IS NULL
            OPTION (MAXDOP 1);

            -- Остальные гостиницы порции помечаем разобранными: "названия нет".
            -- Без этого следующий проход снова полез бы в их JSON.
            UPDATE h
            SET h.[name_ru] = N''
            FROM dbo.Hotels AS h WITH (ROWLOCK)
            INNER JOIN #batch AS b ON b.[hotel_id] = h.[hotel_id]
            WHERE h.[name_ru] IS NULL
            OPTION (MAXDOP 1);

            COMMIT TRANSACTION;

            SET @failures = 0;
        END
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;

        -- 1205 — взаимная блокировка, 1222 — не дождались чужой блокировки.
        -- И то и другое лечится повтором: порцию просто пробуем ещё раз.
        IF ERROR_NUMBER() IN (1205, 1222)
        BEGIN
            SET @failures = @failures + 1;
            IF @failures >= 10
            BEGIN
                RAISERROR(N'Десять порций подряд не прошли из-за блокировок. Остановлено.', 16, 1);
                BREAK;
            END
            WAITFOR DELAY '00:00:02';
            CONTINUE;
        END

        -- Точка с запятой перед THROW обязательна: без неё T-SQL принимает THROW за имя
        -- объекта и падает с "Incorrect syntax near 'THROW'". Тот же приём, что в
        -- add_hotels_locality_ru.sql.
        BEGIN; THROW; END
    END CATCH

    IF @rows = 0 BREAK;

    SET @batchMs = DATEDIFF(MILLISECOND, @batchStartedAt, SYSUTCDATETIME());

    -- Префикс N у каждого литерала обязателен. Без него это строки varchar, и кириллица в
    -- них превращается в вопросительные знаки при любой некириллической сортировке базы —
    -- сообщения о ходе работы выходили нечитаемыми.
    SET @message = N'Разобрано названий: ' + CAST(@lastId AS nvarchar(20)) +
                   N'; порция: ' + CAST(@rows AS nvarchar(20)) +
                   N' за ' + CAST(@batchMs AS nvarchar(20)) + N' мс' +
                   N'; прошло секунд: ' + CAST(DATEDIFF(SECOND, @startedAt, SYSUTCDATETIME()) AS nvarchar(20));
    RAISERROR(@message, 0, 1) WITH NOWAIT;

    -- Тормоз: спим пропорционально тому, сколько порция работала. Сервер занят и
    -- порции идут медленнее — скрипт сам отступает сильнее, без всякой настройки.
    SET @pauseMs = (@batchMs * @throttlePercent) / 100;
    IF @pauseMs > @maxPauseMs SET @pauseMs = @maxPauseMs;

    IF @pauseMs > 0
    BEGIN
        -- Стиль 114 даёт "чч:мм:сс:ммм" — формат, который WAITFOR понимает.
        SET @pause = CONVERT(char(12), DATEADD(MILLISECOND, @pauseMs, CAST('00:00:00.000' AS time(3))), 114);
        WAITFOR DELAY @pause;
    END

    IF @delayBetweenBatches <> '00:00:00.000' WAITFOR DELAY @delayBetweenBatches;
END
GO

-- ---------------------------------------------------------------------------
-- 3. Индекс
--
-- Подсказка ищет по началу названия (LIKE N'текст%'), и такой поиск индекс
-- использует. LIKE N'%текст%' его НЕ использует — ведущий процент заставляет
-- читать таблицу целиком; если понадобится искать слово в середине названия,
-- нужен полнотекстовый индекс, а это отдельный компонент SQL Server.
--
-- В INCLUDE — всё, что подсказка показывает и чем сортирует, чтобы запрос
-- обошёлся одним индексом и не ходил за каждой строкой в таблицу.
--
-- ВНИМАНИЕ: обычное создание индекса держит таблицу на запись всё время
-- построения. На Enterprise можно раскомментировать вариант с ONLINE = ON.
-- ---------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Hotels_name_ru'
                 AND object_id = OBJECT_ID('dbo.Hotels'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Hotels_name_ru
        ON dbo.Hotels ([name_ru])
        INCLUDE ([hotel_url], [locality_ru], [price], [rating], [stars])
        WHERE [name_ru] IS NOT NULL AND [name_ru] <> N'';

    -- Вариант для Enterprise (таблица остаётся доступной на запись):
    -- CREATE NONCLUSTERED INDEX IX_Hotels_name_ru
    --     ON dbo.Hotels ([name_ru])
    --     INCLUDE ([hotel_url], [locality_ru], [price], [rating], [stars])
    --     WHERE [name_ru] IS NOT NULL AND [name_ru] <> N''
    --     WITH (ONLINE = ON);
END
GO

-- ---------------------------------------------------------------------------
-- 4. Проверка
-- ---------------------------------------------------------------------------
SELECT
    SUM(CASE WHEN [name_ru] IS NOT NULL AND [name_ru] <> N'' THEN 1 ELSE 0 END) AS with_name,
    SUM(CASE WHEN [name_ru] = N'' THEN 1 ELSE 0 END) AS without_name,
    SUM(CASE WHEN [name_ru] IS NULL THEN 1 ELSE 0 END) AS not_processed_yet
FROM dbo.Hotels;

-- Тот самый запрос, ради которого всё делалось: должен отработать мгновенно.
-- Порядок тот же, что в HotelsDb.SuggestHotelsByName.
SELECT TOP (10) [name_ru], [locality_ru], [price], [rating]
FROM dbo.Hotels
WHERE [name_ru] LIKE N'Азимут%'
ORDER BY CASE WHEN [price] IS NULL THEN 1 ELSE 0 END, ISNULL([rating], 0) DESC,
         LEN([name_ru]), [name_ru];
GO

-- Чем заполнены признаки, по которым подсказка ранжирует. Проверено на этой базе:
-- total_review_count равен нулю у ВСЕХ строк, поэтому сортировка по отзывам
-- убрана — она не решала ничего. Порядок держится на цене и оценке.
SELECT
    SUM(CASE WHEN [price] IS NOT NULL THEN 1 ELSE 0 END) AS with_price,
    SUM(CASE WHEN ISNULL([rating], 0) > 0 THEN 1 ELSE 0 END) AS with_rating,
    SUM(CASE WHEN ISNULL([total_review_count], 0) > 0 THEN 1 ELSE 0 END) AS with_reviews
FROM dbo.Hotels;
GO

-- ---------------------------------------------------------------------------
-- ЕСЛИ ИНДЕКС УЖЕ СОЗДАН ПО СТАРОМУ ОБРАЗЦУ (с total_review_count в INCLUDE),
-- пересоздайте его — иначе запрос подсказки будет ходить за ценой в саму
-- таблицу вместо того, чтобы взять её из индекса:
--
-- DROP INDEX IX_Hotels_name_ru ON dbo.Hotels;
-- затем заново выполнить блок 3.
-- ---------------------------------------------------------------------------

-- ---------------------------------------------------------------------------
-- Новые гостиницы приходят с name_ru = NULL, и подсказка их не найдёт, пока
-- блок 2 не пройдёт по ним снова. Запускайте его после каждой заливки гостиниц —
-- он берёт только неразобранные строки, поэтому идёт быстро.
--
-- Если пересобрали names_json у существующих строк — сбросьте отметку:
-- UPDATE dbo.Hotels SET [name_ru] = NULL WHERE <условие>;
-- ---------------------------------------------------------------------------
