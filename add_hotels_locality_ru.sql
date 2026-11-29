-- ============================================================================
-- Город гостиницы отдельной колонкой: bigdata.dbo.Hotels.locality_ru
--
-- Зачем. Счётчик "сколько гостиниц в городе" нужен витрине главной, блоку
-- "Золотое кольцо", каталогам городов и регионов. Города в таблице нет — он лежит
-- внутри addresses_json, среди компонентов адреса с kind = 'locality' у русской
-- локали. Поэтому счётчик считается разбором JSON по всей таблице гостиниц: на
-- холодную это около 400 мс, и раз в час кто-то это оплачивает своим ожиданием.
--
-- После скрипта город лежит готовой строкой, и счётчик становится обычной
-- группировкой по индексу — единицы миллисекунд вместо сотен.
--
-- Правило разбора повторяет запрос в коде (HotelsCommon.vb,
-- GetAllLocalityHotelCounts): из addresses_json берётся адрес с locale = 'ru',
-- из него компонент с kind = 'locality'. Если таких компонентов несколько,
-- берётся первый по алфавиту — чтобы результат не зависел от порядка строк.
--
-- Пустая строка означает "посчитано, города нет". NULL — "ещё не считали".
--
-- ----------------------------------------------------------------------------
-- ЧТОБЫ БАЗА НЕ ВСТАВАЛА, пока скрипт работает:
--
-- * всё идёт порциями, каждая порция — своя короткая транзакция;
-- * между порциями можно включить паузу (@delayBetweenBatches), если сайт в это
--   время заметно тормозит;
-- * LOCK_TIMEOUT: скрипт ждёт чужую блокировку не дольше 5 секунд, после чего
--   пропускает порцию и идёт дальше, а не копит очередь за собой;
-- * DEADLOCK_PRIORITY LOW: при взаимной блокировке сервер снимает скрипт, а не
--   запрос сайта;
-- * ROWLOCK и мелкие порции против эскалации блокировки до уровня таблицы;
-- * скрипт можно в любой момент остановить (Cancel) и запустить заново — он
--   продолжит с места остановки, потому что берёт только строки с NULL.
--
-- Таблица гостиниц большая, а addresses_json тяжёлый, поэтому лучше запускать в
-- тихое время: даже без блокировок это заметная нагрузка на диск.
-- ----------------------------------------------------------------------------
--
-- Код колонку не требует: GetAllLocalityHotelCounts сначала пробует быстрый
-- запрос по колонке, а если её нет или она пуста — считает по-прежнему, разбором
-- JSON. Порядок выкладки скрипта и кода значения не имеет.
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
IF COL_LENGTH('dbo.Hotels', 'locality_ru') IS NULL
BEGIN
    ALTER TABLE dbo.Hotels ADD locality_ru nvarchar(500) NULL;
END
GO

-- ---------------------------------------------------------------------------
-- 2. Заполнение порциями
--
-- @batchSize — сколько гостиниц за одну порцию. 500 — щадящий режим; на
--              свободном сервере можно поднять до 2000-5000.
-- @delayBetweenBatches — пауза между порциями.
--
-- Порции идут по возрастанию hotel_id, каждая — проход по первичному ключу,
-- поэтому скорость не падает по мере продвижения. В сообщениях виден счётчик.
-- ---------------------------------------------------------------------------
SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;

-- @batchSize — сколько гостиниц за одну порцию. 5000 — разумно для разовой
--              заливки; если сайт в это время заметно тормозит, снизьте до 1000.
-- @delayBetweenBatches — пауза между порциями. По умолчанию её нет: порция и так
--              короткая, а на миллионах строк паузы складываются в минуты
--              простоя. На нагруженном сервере поставьте '00:00:00.050'.
DECLARE @batchSize int = 5000;
DECLARE @delayBetweenBatches char(12) = '00:00:00.000';

-- bigint, а не int: hotel_id в этой таблице доходит до значений больше двух
-- миллиардов, и int на них переполняется.
DECLARE @lastId bigint = 0;
DECLARE @done int = 0;
DECLARE @rows int = 0;
DECLARE @failures int = 0;
DECLARE @startedAt datetime2 = SYSUTCDATETIME();
DECLARE @message nvarchar(300);

WHILE 1 = 1
BEGIN
    IF OBJECT_ID('tempdb..#batch') IS NOT NULL DROP TABLE #batch;

    SET @rows = 0;

    BEGIN TRY
        -- В порцию берём ТОЛЬКО идентификаторы. Раньше сюда копировался и
        -- addresses_json — тяжёлое поле уезжало во временную таблицу целиком, и
        -- база читала с диска и писала в tempdb одно и то же дважды. Чтение тоже
        -- внутри TRY: с LOCK_TIMEOUT оно может не дождаться чужой блокировки, и
        -- это не повод ронять весь скрипт.
        SELECT TOP (@batchSize) [hotel_id]
        INTO #batch
        FROM dbo.Hotels
        WHERE [hotel_id] > @lastId
          AND [locality_ru] IS NULL
        ORDER BY [hotel_id];

        SET @rows = @@ROWCOUNT;

        IF @rows > 0
        BEGIN
            CREATE UNIQUE CLUSTERED INDEX [PK_batch] ON #batch ([hotel_id]);

            SET @lastId = (SELECT MAX([hotel_id]) FROM #batch);

            BEGIN TRANSACTION;

            -- Разбор идёт прямо по Hotels, без проверки ISJSON: ровно так же
            -- устроен рабочий запрос счётчика в коде (GetAllLocalityHotelCounts),
            -- и на этих данных он работает. Если в addresses_json всё-таки
            -- попадётся не JSON, порция упадёт с ошибкой разбора и скрипт
            -- остановится с сообщением — молча пропущенных строк не будет.
            ;WITH parsed AS (
                SELECT b.[hotel_id], [comp].[value] AS locality
                FROM #batch AS b
                INNER JOIN dbo.Hotels AS h ON h.[hotel_id] = b.[hotel_id]
                CROSS APPLY OPENJSON(h.[addresses_json])
                    WITH ([locale] nvarchar(10) '$.locale', [components] nvarchar(max) AS JSON) AS [addr]
                CROSS APPLY OPENJSON([addr].[components])
                    WITH ([kind] nvarchar(30) '$.kind', [value] nvarchar(500) '$.value') AS [comp]
                WHERE [addr].[locale] = N'ru'
                  AND [comp].[kind] = N'locality'
            ),
            chosen AS (
                -- У гостиницы может оказаться несколько подходящих компонентов:
                -- берём первый по алфавиту, чтобы результат не зависел от порядка.
                SELECT [hotel_id], MIN(locality) AS locality
                FROM parsed
                WHERE locality IS NOT NULL AND locality <> N''
                GROUP BY [hotel_id]
            )
            UPDATE h
            SET h.[locality_ru] = LEFT(c.locality, 500)
            FROM dbo.Hotels AS h WITH (ROWLOCK)
            INNER JOIN chosen AS c ON c.[hotel_id] = h.[hotel_id]
            WHERE h.[locality_ru] IS NULL;

            -- Остальные гостиницы порции помечаем как посчитанные: "города нет".
            -- Без этого следующий проход снова пошёл бы разбирать их JSON.
            UPDATE h
            SET h.[locality_ru] = N''
            FROM dbo.Hotels AS h WITH (ROWLOCK)
            INNER JOIN #batch AS b ON b.[hotel_id] = h.[hotel_id]
            WHERE h.[locality_ru] IS NULL;

            COMMIT TRANSACTION;

            SET @failures = 0;
        END
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;

        -- 1222 — не дождались чужой блокировки, 1205 — взаимная блокировка.
        -- Порцию пропускаем: её строки остаются NULL, их подберёт следующий
        -- запуск. Всё остальное — настоящая ошибка.
        IF ERROR_NUMBER() NOT IN (1205, 1222) BEGIN; THROW; END

        SET @failures = @failures + 1;
        SET @rows = 1;

        RAISERROR(N'Порция пропущена из-за блокировки, продолжаю', 0, 1) WITH NOWAIT;
        WAITFOR DELAY '00:00:03';
    END CATCH

    -- Подряд не пробиваемся — значит база занята всерьёз. Останавливаемся:
    -- посчитанное сохранено, следующий запуск продолжит с этого места.
    IF @failures >= 10
    BEGIN
        RAISERROR(N'База занята, заполнение остановлено. Запустите скрипт позже — он продолжит с этого места.', 0, 1) WITH NOWAIT;
        BREAK;
    END

    IF @rows = 0 BREAK;

    SET @done = @done + @rows;
    SET @message = N'Посчитано гостиниц: ' + CAST(@done AS nvarchar(20)) +
                   N'; последний hotel_id: ' + CAST(@lastId AS nvarchar(20)) +
                   N'; прошло секунд: ' + CAST(DATEDIFF(second, @startedAt, SYSUTCDATETIME()) AS nvarchar(20));
    RAISERROR(@message, 0, 1) WITH NOWAIT;

    IF @delayBetweenBatches <> '00:00:00.000' WAITFOR DELAY @delayBetweenBatches;
END

IF OBJECT_ID('tempdb..#batch') IS NOT NULL DROP TABLE #batch;
GO

-- ---------------------------------------------------------------------------
-- 3. Индекс под счётчик гостиниц по городам
--
-- Отфильтрованный (WHERE price IS NOT NULL) — счётчик считает только гостиницы
-- с ценой, поэтому индекс получается меньше и точно под этот запрос.
--
-- Создавать после заполнения: на готовой колонке индекс строится один раз,
-- а не перестраивается на каждой порции.
--
-- ВНИМАНИЕ: обычное создание индекса держит таблицу на запись всё время
-- построения. На Enterprise можно раскомментировать вариант с ONLINE = ON;
-- на Standard такой возможности нет — либо короткая пауза в записи, либо
-- тихое время.
-- ---------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Hotels_locality_ru'
                 AND object_id = OBJECT_ID('dbo.Hotels'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Hotels_locality_ru
        ON dbo.Hotels ([locality_ru])
        WHERE [price] IS NOT NULL;

    -- Вариант для Enterprise (таблица остаётся доступной на запись):
    -- CREATE NONCLUSTERED INDEX IX_Hotels_locality_ru
    --     ON dbo.Hotels ([locality_ru]) WHERE [price] IS NOT NULL
    --     WITH (ONLINE = ON);
END
GO

-- ---------------------------------------------------------------------------
-- 4. Проверка
-- ---------------------------------------------------------------------------
-- Посчитано с городом / посчитано без города / ещё не посчитано.
SELECT
    SUM(CASE WHEN [locality_ru] IS NOT NULL AND [locality_ru] <> N'' THEN 1 ELSE 0 END) AS with_locality,
    SUM(CASE WHEN [locality_ru] = N'' THEN 1 ELSE 0 END) AS without_locality,
    SUM(CASE WHEN [locality_ru] IS NULL THEN 1 ELSE 0 END) AS not_processed_yet
FROM dbo.Hotels;

-- Тот самый счётчик, ради которого всё делалось: должен отработать мгновенно.
SELECT TOP (20) [locality_ru], COUNT(*) AS hotel_count
FROM dbo.Hotels
WHERE [price] IS NOT NULL
  AND [locality_ru] IS NOT NULL
  AND [locality_ru] <> N''
GROUP BY [locality_ru]
ORDER BY COUNT(*) DESC;
GO

-- ---------------------------------------------------------------------------
-- Новые гостиницы приходят с locality_ru = NULL, и счётчик их не увидит, пока
-- блок 2 не пройдёт по ним снова. Запускайте его после каждой заливки гостиниц —
-- он берёт только непосчитанные строки, поэтому идёт быстро.
--
-- Если пересобрали addresses_json у существующих строк — сбросьте отметку:
-- UPDATE dbo.Hotels SET [locality_ru] = NULL WHERE <условие>;
-- ---------------------------------------------------------------------------
