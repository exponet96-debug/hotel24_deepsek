-- ============================================================================
-- Район улицы отдельной колонкой: z217499.dbo.street.district_name
--
-- Зачем. Каталог улиц города (/{city2}/{city_id}/street) показывает слева список
-- районов и подписывает район у каждой улицы. Района в таблице нет — он лежит
-- внутри json_response (ответ геокодера), в поле display_name вида
-- "улица, РАЙОН, город, округ, страна". Чтобы собрать список районов, серверу
-- приходилось читать json_response у всех улиц города: в Москве это тысячи строк
-- по несколько килобайт и 218 мс на каждую холодную загрузку страницы.
--
-- После этого скрипта район считается один раз и лежит готовой строкой: список
-- районов становится обычным SELECT DISTINCT по индексу, а json_response уходит
-- из горячего пути страницы совсем.
--
-- Правило разбора повторяет код (HotelsCommon.vb, ExtractDistrictFromDisplayName):
-- берётся первый кандидат геокодера, в display_name которого есть сегмент через
-- запятую со словом "район", и этот сегмент целиком становится значением.
--
-- Пустая строка означает "посчитано, района нет". NULL — "ещё не считали".
--
-- ----------------------------------------------------------------------------
-- ЧТОБЫ БАЗА НЕ ВСТАВАЛА, пока скрипт работает:
--
-- * ни одна операция не идёт одним большим UPDATE — всё порциями, каждая порция
--   своя короткая транзакция. Сайт видит таблицу свободной между порциями;
-- * между порциями пауза (@delayBetweenBatches), чтобы запросы сайта успевали
--   пройти;
-- * маленькие порции + подсказка ROWLOCK не дают блокировке подняться до
--   уровня всей таблицы (эскалация начинается примерно с 5000 блокировок);
-- * LOCK_TIMEOUT: скрипт ждёт чужую блокировку не дольше 5 секунд, после чего
--   пропускает порцию и идёт дальше, а не копит очередь за собой;
-- * DEADLOCK_PRIORITY LOW: при взаимной блокировке сервер убивает скрипт, а не
--   запрос сайта;
-- * скрипт можно в любой момент остановить (Cancel) и запустить заново — он
--   продолжит с места остановки, потому что берёт только строки с NULL.
--   Пропущенные из-за блокировок порции подберёт следующий запуск.
--
-- Всё равно лучше запускать в тихое время: чтение json_response у всех улиц —
-- заметная нагрузка на диск, даже если блокировок нет.
-- ----------------------------------------------------------------------------
--
-- Код колонку не требует: HotelsDb.HasStreetDistrictColumn проверяет её наличие
-- через COL_LENGTH и без неё работает по-старому. Порядок выкладки скрипта и
-- кода значения не имеет. Можно залить один город, посмотреть на странице и
-- продолжить остальные.
-- ============================================================================

USE [z217499];
GO

SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;
GO

-- ---------------------------------------------------------------------------
-- 1. Колонка (операция над метаданными, мгновенная)
-- ---------------------------------------------------------------------------
IF COL_LENGTH('dbo.street', 'district_name') IS NULL
BEGIN
    ALTER TABLE dbo.street ADD district_name nvarchar(400) NULL;
END
GO

-- ---------------------------------------------------------------------------
-- 2. Сброс отметки — нужен один раз, если запускалась первая версия скрипта
--
-- В первой версии заполняющий UPDATE падал на LEFT с отрицательной длиной, а
-- следующий за ним помечал ВСЕ оставшиеся строки пустой строкой, то есть
-- "посчитано, района нет". Этот блок возвращает такие строки в состояние
-- "ещё не считали" — тоже порциями, чтобы не держать таблицу.
--
-- Если таких строк нет, блок отработает мгновенно.
-- ---------------------------------------------------------------------------
SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;

-- Идём диапазонами street_id: так каждая порция — короткий проход по первичному
-- ключу. Искать строки условием district_name = N'' без диапазона нельзя:
-- индекса на эту колонку ещё нет, и каждая порция перечитывала бы всю таблицу.
DECLARE @resetRange int = 5000;
DECLARE @resetDelay char(12) = '00:00:00.100';
DECLARE @resetFromId int = 0;
DECLARE @resetMaxId int = (SELECT ISNULL(MAX([street_id]), 0) FROM dbo.street);
DECLARE @resetDone int = 0;
DECLARE @resetFailures int = 0;
DECLARE @resetMessage nvarchar(200);

WHILE @resetFromId <= @resetMaxId
BEGIN
    BEGIN TRY
        UPDATE dbo.street WITH (ROWLOCK)
        SET [district_name] = NULL
        WHERE [street_id] > @resetFromId
          AND [street_id] <= @resetFromId + @resetRange
          AND [district_name] = N'';

        SET @resetDone = @resetDone + @@ROWCOUNT;
        SET @resetFromId = @resetFromId + @resetRange;
        SET @resetFailures = 0;
    END TRY
    BEGIN CATCH
        -- 1222 — не дождались чужой блокировки, 1205 — взаимная блокировка.
        -- Диапазон не сдвигаем: повторим его же. Всё остальное — настоящая
        -- ошибка, её прятать не надо.
        IF ERROR_NUMBER() NOT IN (1205, 1222) BEGIN; THROW; END

        SET @resetFailures = @resetFailures + 1;

        RAISERROR(N'Порция сброса не прошла из-за блокировки, жду и пробую снова', 0, 1) WITH NOWAIT;
        WAITFOR DELAY '00:00:03';
    END CATCH

    -- Подряд не пробиваемся — значит база занята всерьёз. Останавливаемся:
    -- сброшенное сохранено, следующий запуск продолжит с начала (уже сброшенные
    -- строки просто не попадут под условие).
    IF @resetFailures >= 10
    BEGIN
        RAISERROR(N'База занята, сброс остановлен. Запустите скрипт позже.', 0, 1) WITH NOWAIT;
        BREAK;
    END

    IF @resetDone > 0
    BEGIN
        SET @resetMessage = N'Сброшено строк: ' + CAST(@resetDone AS nvarchar(20)) +
                            N'; дошли до street_id: ' + CAST(@resetFromId AS nvarchar(20));
        RAISERROR(@resetMessage, 0, 1) WITH NOWAIT;
    END

    WAITFOR DELAY @resetDelay;
END
GO

-- ---------------------------------------------------------------------------
-- 3. Заполнение порциями
--
-- @cityId    — считать только один город (1 — Москва). NULL — всю таблицу.
--              Начните с Москвы: она и нужна, и она самая тяжёлая.
-- @batchSize — сколько улиц за одну порцию. 500 — самый щадящий режим;
--              на свободном сервере можно поднять до 2000-5000.
-- @delayBetweenBatches — пауза между порциями. Чем больше, тем незаметнее
--              скрипт для сайта и тем дольше он идёт.
--
-- Порции идут по возрастанию street_id, каждая — проход по первичному ключу,
-- поэтому скорость не падает по мере продвижения. В сообщениях видно, сколько
-- улиц уже посчитано.
--
-- Длины внутри LEFT/SUBSTRING защищены CASE: SQL Server не гарантирует, что
-- выражения вычисляются после фильтра WHERE, поэтому отрицательная длина должна
-- быть невозможна сама по себе, а не отсечена условием. Именно на этом падала
-- первая версия скрипта. Оба UPDATE порции идут одной транзакцией: если разбор
-- всё же упадёт, строки не будут помечены как посчитанные.
-- ---------------------------------------------------------------------------
SET NOCOUNT ON;
SET DEADLOCK_PRIORITY LOW;
SET LOCK_TIMEOUT 5000;

DECLARE @cityId int = 1;
DECLARE @batchSize int = 500;
DECLARE @delayBetweenBatches char(12) = '00:00:00.100';

DECLARE @lastId int = 0;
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
        -- Очередная порция непосчитанных улиц. Чтение короткое и идёт по ключу.
        -- Оно тоже внутри TRY: с LOCK_TIMEOUT чтение может не дождаться чужой
        -- блокировки, и это не повод ронять весь скрипт.
        SELECT TOP (@batchSize) [street_id], [json_response]
        INTO #batch
        FROM dbo.street
        WHERE [street_id] > @lastId
          AND [district_name] IS NULL
          AND (@cityId IS NULL OR [city_id] = @cityId)
        ORDER BY [street_id];

        SET @rows = @@ROWCOUNT;

        IF @rows > 0
        BEGIN
            SET @lastId = (SELECT MAX([street_id]) FROM #batch);

            BEGIN TRANSACTION;

            ;WITH candidates AS (
                -- TOP + ORDER BY во вложенном запросе не дают вынести CROSS APPLY
                -- OPENJSON вперёд фильтра ISJSON — иначе OPENJSON споткнётся о
                -- строку, которая не JSON.
                SELECT b.[street_id],
                       TRY_CAST(j.[key] AS int) AS candidate_index,
                       JSON_VALUE(j.[value], '$.display_name') AS display_name
                FROM (SELECT TOP (2147483647) [street_id], [json_response]
                      FROM #batch
                      WHERE [json_response] IS NOT NULL
                        AND ISJSON([json_response]) = 1
                      ORDER BY [street_id]) AS b
                CROSS APPLY OPENJSON(b.[json_response]) AS j
            ),
            found AS (
                -- Первое вхождение слова "район" в строке адреса: сегмент, в который
                -- оно попало, и есть нужный — перебирать сегменты отдельно не нужно.
                -- head — часть строки до этого слова; для строк без "район" пустая.
                SELECT [street_id], candidate_index, display_name,
                       CHARINDEX(N'район', LOWER(display_name)) AS word_pos,
                       LEFT(display_name,
                            CASE WHEN CHARINDEX(N'район', LOWER(display_name)) > 1
                                 THEN CHARINDEX(N'район', LOWER(display_name)) - 1
                                 ELSE 0 END) AS head
                FROM candidates
                WHERE display_name IS NOT NULL
            ),
            bounds AS (
                -- Начало сегмента — сразу после ближайшей запятой слева от слова
                -- (или начало строки). LEN отбрасывает хвостовые пробелы, поэтому
                -- длина считается через LEN(... + N'.') - 1.
                SELECT f.[street_id], f.candidate_index, f.display_name, f.word_pos,
                       CASE WHEN CHARINDEX(N',', REVERSE(f.head)) = 0
                            THEN 1
                            ELSE LEN(f.head + N'.') - 1 - CHARINDEX(N',', REVERSE(f.head)) + 2
                       END AS segment_start
                FROM found AS f
                WHERE f.word_pos > 0
            ),
            parsed AS (
                -- Конец сегмента — ближайшая запятая справа (или конец строки).
                SELECT b.[street_id], b.candidate_index,
                       LTRIM(RTRIM(SUBSTRING(b.display_name, b.segment_start,
                           CASE
                               WHEN CHARINDEX(N',', b.display_name, b.segment_start) > b.segment_start
                                    THEN CHARINDEX(N',', b.display_name, b.segment_start) - b.segment_start
                               WHEN CHARINDEX(N',', b.display_name, b.segment_start) = 0
                                    AND LEN(b.display_name + N'.') - 1 >= b.segment_start
                                    THEN LEN(b.display_name + N'.') - b.segment_start
                               ELSE 0
                           END))) AS district
                FROM bounds AS b
            ),
            ranked AS (
                -- У улицы берётся первый кандидат, у которого район нашёлся.
                -- Проверка на слово "район" ещё раз — страховка на случай, если
                -- выражение выше всё же посчиталось для отсекаемой фильтром строки.
                SELECT [street_id], district,
                       ROW_NUMBER() OVER (PARTITION BY [street_id] ORDER BY candidate_index) AS rn
                FROM parsed
                WHERE district IS NOT NULL
                  AND district <> N''
                  AND CHARINDEX(N'район', LOWER(district)) > 0
            )
            UPDATE s
            SET s.[district_name] = LEFT(r.district, 400)
            FROM dbo.street AS s WITH (ROWLOCK)
            INNER JOIN ranked AS r ON r.[street_id] = s.[street_id] AND r.rn = 1
            WHERE s.[district_name] IS NULL;

            -- Остальные улицы порции помечаем как посчитанные: "района нет". Без
            -- этого следующий проход снова пошёл бы разбирать их json_response.
            UPDATE s
            SET s.[district_name] = N''
            FROM dbo.street AS s WITH (ROWLOCK)
            INNER JOIN #batch AS b ON b.[street_id] = s.[street_id]
            WHERE s.[district_name] IS NULL;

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
    SET @message = N'Посчитано улиц: ' + CAST(@done AS nvarchar(20)) +
                   N'; последний street_id: ' + CAST(@lastId AS nvarchar(20)) +
                   N'; прошло секунд: ' + CAST(DATEDIFF(second, @startedAt, SYSUTCDATETIME()) AS nvarchar(20));
    RAISERROR(@message, 0, 1) WITH NOWAIT;

    WAITFOR DELAY @delayBetweenBatches;
END

IF OBJECT_ID('tempdb..#batch') IS NOT NULL DROP TABLE #batch;
GO

-- ---------------------------------------------------------------------------
-- 4. Индекс под список районов города
--
-- Создавать после заполнения: на готовой колонке индекс строится один раз,
-- а не перестраивается на каждой порции.
--
-- ВНИМАНИЕ: обычное создание индекса держит таблицу на запись всё время
-- построения. Если база должна оставаться доступной — и у вас Enterprise —
-- раскомментируйте вариант с ONLINE = ON. На Standard такой возможности нет,
-- поэтому либо короткая пауза в записи, либо тихое время.
-- ---------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_street_city_district'
                 AND object_id = OBJECT_ID('dbo.street'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_street_city_district
        ON dbo.street ([city_id], [district_name]);

    -- Вариант для Enterprise (таблица остаётся доступной на запись):
    -- CREATE NONCLUSTERED INDEX IX_street_city_district
    --     ON dbo.street ([city_id], [district_name]) WITH (ONLINE = ON);
END
GO

-- ---------------------------------------------------------------------------
-- 5. Проверка (Москва, city_id = 1)
-- ---------------------------------------------------------------------------
SELECT TOP (50) [district_name], COUNT(*) AS streets
FROM dbo.street
WHERE [city_id] = 1
  AND [district_name] IS NOT NULL
  AND [district_name] <> N''
GROUP BY [district_name]
ORDER BY [district_name];

-- Посчитано с районом / посчитано без района (это нормально: не у всех адресов
-- геокодер даёт район) / ещё не посчитано.
SELECT
    SUM(CASE WHEN [district_name] IS NOT NULL AND [district_name] <> N'' THEN 1 ELSE 0 END) AS with_district,
    SUM(CASE WHEN [district_name] = N'' THEN 1 ELSE 0 END) AS without_district,
    SUM(CASE WHEN [district_name] IS NULL THEN 1 ELSE 0 END) AS not_processed_yet
FROM dbo.street
WHERE [city_id] = 1;
GO

-- ---------------------------------------------------------------------------
-- Если залили новые улицы или перезаписали json_response — сбросьте отметку у
-- этих строк и запустите блок 3 заново:
--
-- UPDATE dbo.street SET [district_name] = NULL WHERE [city_id] = <city_id>;
-- ---------------------------------------------------------------------------
