/* ============================================================================
   usp_GetYandexPosition — позиция сайта в Яндексе по поисковому запросу
   ----------------------------------------------------------------------------
   Источник: Yandex Cloud Search API v2
       POST https://searchapi.api.cloud.yandex.net/v2/web/search
       Authorization: Api-Key <ключ сервисного аккаунта>
       body: { "query": {...}, "region": "...", "folderId": "...",
               "responseFormat": "FORMAT_XML" }
   Ответ: JSON { "rawData": "<base64 от XML>" }, XML — обычная выдача Яндекса
   (grouping / group / doc / url).

   ЧТО ИСПРАВЛЕНО ОТНОСИТЕЛЬНО ПЕРВОЙ ВЕРСИИ
   1. rawData читается через OPENJSON ... WITH (NVARCHAR(MAX)).
      JSON_VALUE возвращает nvarchar(4000) и в lax-режиме при длине > 4000
      молча отдаёт NULL — из-за этого позиция всегда получалась 0.
   2. Байты XML пишутся в ADODB.Stream кусками по 8000 байт: sp_OAMethod
      не передаёт varbinary(max) (практический лимит ~8000 байт).
   3. Позиция = сквозной RowNum таблицы результатов. DELETE из табличной
      переменной НЕ сбрасывает IDENTITY, поэтому старая формула
      @Page*10 + RowNum завышала позиции на всех страницах, кроме первой.
   4. Вся работа в TRY/CATCH: COM-объекты уничтожаются при любой ошибке,
      ошибки не проглатываются. Раньше «XML не разобрался» выглядело как
      «не найдено», а объект HTTP оставался в памяти сервера.
   5. Переменные ответа обнуляются перед INSERT ... EXEC, иначе при пустом
      ответе разбирался ответ предыдущей страницы.
   6. Сравнение URL — по хосту (www, поддомены, регистр) + необязательный
      путь; LIKE-шаблон экранируется, «левые» домены вида notexample.ru
      больше не считаются совпадением.

   ТРЕБОВАНИЯ
   * SQL Server 2016 SP1+ (OPENJSON, STRING_ESCAPE, TRY_CAST, THROW,
     CREATE OR ALTER).
   * Включённые Ole Automation Procedures и права на sp_OA* — см. блок
     «ПОСЛЕ УСТАНОВКИ» в конце файла.
   * Служба SQL Server имеет выход в интернет (ServerXMLHTTP работает через
     WinHTTP), TLS 1.2; при прокси нужны настройки прокси, иначе send упадёт.
   * API-ключ сервисного аккаунта Yandex Cloud с доступом к Search API
     и folderId каталога.

   ПАРАМЕТРЫ
     @FolderId   id каталога Yandex Cloud
     @ApiKey     API-ключ сервисного аккаунта (латиница/цифры)
     @Query      поисковый запрос
     @TargetUrl  проверяемый сайт или страница: 'hotel24.ru',
                 'https://hotel24.ru', 'hotel24.ru/konferencii'
     @RegionId   регион Яндекса: 213 — Москва, 2 — Санкт-Петербург и т.д.
     @MaxPages   сколько страниц выдачи смотреть (1..100; 1 страница = 1 запрос)
     @Debug      1 — по каждой странице вернуть диагностический набор

   РЕЗУЛЬТАТ (набор данных)
     Query, RegionId, Position (0 = не найдено), FoundUrl, IsFound,
     PagesChecked, DocsChecked
   Код возврата: 0 — найдено, 2 — не найдено на проверенных страницах.
   Ошибки API, сети и разбора выбрасываются через THROW (номера 500xx).

   ПРИМЕЧАНИЯ
   * По умолчанию API отдаёт 10 групп на страницу и 1 документ в группе,
     поэтому документы нумеруются подряд и RowNum = позиция в выдаче.
     Если когда-нибудь включите docs-in-group > 1, позиция будет считаться
     по документам, а не по группам.
   * searchType зашит как SEARCH_TYPE_RU. Для других стран/языков
     поменяйте константу в теле запроса и убедитесь, что регион с ней совместим.
   * Проверяются только первые @MaxPages страниц; 0 означает «не найдено
     в проверенном диапазоне», а не «сайта нет в Яндексе».
   ============================================================================ */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetYandexPosition
    @FolderId  NVARCHAR(100),
    @ApiKey    NVARCHAR(200),
    @Query     NVARCHAR(400),
    @TargetUrl NVARCHAR(500),
    @RegionId  INT = 213,
    @MaxPages  INT = 3,
    @Debug     BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    /* ===================================================================== */
    /* 0. Переменные                                                          */
    /* ===================================================================== */
    DECLARE @Page          INT = 0,
            @FoundPosition INT = NULL,
            @FoundUrl      NVARCHAR(4000) = NULL,
            @DocsSeen      INT = 0,
            @DocsOnPage    INT = 0,
            @PagesChecked  INT = 0,
            @RetryCount    INT = 0;

    DECLARE @HttpObj   INT = NULL,
            @StreamObj INT = NULL,
            @Hr        INT = 0,
            @Status    INT = NULL;

    DECLARE @ResponseText NVARCHAR(MAX),
            @RequestBody  NVARCHAR(4000),
            @Base64Xml    NVARCHAR(MAX),
            @RawXml       VARBINARY(MAX),
            @XmlText      NVARCHAR(MAX),
            @XmlData      XML;

    DECLARE @BytePos INT = 1,
            @ByteLen INT = 0,
            @Chunk   VARBINARY(8000);

    DECLARE @CleanTarget NVARCHAR(500),
            @TargetHost  NVARCHAR(300),
            @TargetPath  NVARCHAR(500),
            @LikePath    NVARCHAR(600);

    DECLARE @SafeQuery    NVARCHAR(MAX),
            @SafeFolderId NVARCHAR(MAX),
            @SafeApiKey   VARCHAR(250),
            @Endpoint     VARCHAR(200) = 'https://searchapi.api.cloud.yandex.net/v2/web/search',
            @AuthHeader   VARCHAR(300);

    DECLARE @ErrMsg   NVARCHAR(2000),
            @XmlErrMsg NVARCHAR(2000),
            @NoRawMsg  NVARCHAR(2000);

    DECLARE @PageResults TABLE
    (
        RowNum INT IDENTITY(1,1) PRIMARY KEY,
        DocUrl NVARCHAR(4000) NOT NULL
    );

    DECLARE @RespTable TABLE (Val NVARCHAR(MAX));

    /* ===================================================================== */
    /* 1. Валидация                                                           */
    /* ===================================================================== */
    IF @Query IS NULL OR LTRIM(RTRIM(@Query)) = N''
        THROW 50000, N'usp_GetYandexPosition: не задан @Query.', 1;
    IF @FolderId IS NULL OR LTRIM(RTRIM(@FolderId)) = N''
        THROW 50000, N'usp_GetYandexPosition: не задан @FolderId.', 1;
    IF @ApiKey IS NULL OR LTRIM(RTRIM(@ApiKey)) = N''
        THROW 50000, N'usp_GetYandexPosition: не задан @ApiKey.', 1;
    IF @TargetUrl IS NULL OR LTRIM(RTRIM(@TargetUrl)) = N''
        THROW 50000, N'usp_GetYandexPosition: не задан @TargetUrl.', 1;
    IF @MaxPages < 1 OR @MaxPages > 100
        THROW 50000, N'usp_GetYandexPosition: @MaxPages должен быть от 1 до 100.', 1;
    IF @RegionId <= 0
        THROW 50000, N'usp_GetYandexPosition: @RegionId должен быть больше 0.', 1;

    /* ===================================================================== */
    /* 2. Нормализация проверяемого адреса                                     */
    /* ===================================================================== */
    SET @CleanTarget = LOWER(LTRIM(RTRIM(@TargetUrl)));
    SET @CleanTarget = REPLACE(REPLACE(@CleanTarget, N'https://', N''), N'http://', N'');

    /* отрезаем query string / якорь, иначе они попадут в «хост» */
    SET @CleanTarget = LEFT(@CleanTarget,
                            ISNULL(NULLIF(CHARINDEX(N'?', @CleanTarget), 0) - 1,
                                   LEN(@CleanTarget)));

    SET @TargetHost = LEFT(@CleanTarget,
                           ISNULL(NULLIF(CHARINDEX(N'/', @CleanTarget), 0) - 1,
                                  LEN(@CleanTarget)));
    SET @TargetPath = SUBSTRING(@CleanTarget, LEN(@TargetHost) + 1, 500);

    IF LEFT(@TargetHost, 4) = N'www.'
        SET @TargetHost = SUBSTRING(@TargetHost, 5, 300);

    IF @TargetHost = N''
        THROW 50000, N'usp_GetYandexPosition: из @TargetUrl не удалось выделить домен.', 1;

    SET @TargetPath = LEFT(@TargetPath,
                           ISNULL(NULLIF(CHARINDEX(N'?', @TargetPath), 0) - 1,
                                  LEN(@TargetPath)));
    SET @TargetPath = LEFT(@TargetPath,
                           ISNULL(NULLIF(CHARINDEX(N'#', @TargetPath), 0) - 1,
                                  LEN(@TargetPath)));

    /* 'hotel24.ru/' и 'hotel24.ru' должны давать одинаковый результат */
    IF RIGHT(@TargetPath, 1) = N'/'
        SET @TargetPath = LEFT(@TargetPath, LEN(@TargetPath) - 1);

    /* экранируем спецсимволы LIKE, чтобы путь искался буквально */
    SET @LikePath = REPLACE(REPLACE(REPLACE(@TargetPath, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]');

    /* ===================================================================== */
    /* 3. Подготовка запроса к API                                            */
    /* ===================================================================== */
    SET @SafeQuery    = STRING_ESCAPE(LTRIM(RTRIM(@Query)), 'json');
    SET @SafeFolderId = STRING_ESCAPE(LTRIM(RTRIM(@FolderId)), 'json');
    SET @SafeApiKey   = CAST(LTRIM(RTRIM(@ApiKey)) AS VARCHAR(250));
    SET @AuthHeader   = 'Api-Key ' + @SafeApiKey;

    /* ===================================================================== */
    /* 4. Работа                                                              */
    /* ===================================================================== */
    BEGIN TRY
        WHILE @Page < @MaxPages AND @FoundPosition IS NULL
        BEGIN
            /* пауза: 1 c между страницами, 2 c перед повтором */
            IF @RetryCount > 0
                WAITFOR DELAY '00:00:02';
            ELSE IF @Page > 0
                WAITFOR DELAY '00:00:01';

            /* ------------------------- тело запроса ---------------------- */
            SET @RequestBody =
                N'{"query":{"searchType":"SEARCH_TYPE_RU","queryText":"' + @SafeQuery + N'",' +
                N'"page":"' + CAST(@Page AS NVARCHAR(10)) + N'"},"region":"' +
                CAST(@RegionId AS NVARCHAR(20)) + N'","folderId":"' + @SafeFolderId +
                N'","responseFormat":"FORMAT_XML"}';

            /* ---------------- тело в UTF-8 поток (с BOM) ----------------- */
            EXEC @Hr = sp_OACreate 'ADODB.Stream', @StreamObj OUT;
            IF @Hr <> 0
                THROW 50001, N'usp_GetYandexPosition: не удалось создать ADODB.Stream (включены ли Ole Automation Procedures?).', 1;

            EXEC @Hr = sp_OASetProperty @StreamObj, 'Type', 2;
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось установить Type = text.', 1;
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Charset', 'utf-8';
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось установить Charset = utf-8.', 1;
            EXEC @Hr = sp_OAMethod @StreamObj, 'Open';
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось открыть поток.', 1;
            EXEC @Hr = sp_OAMethod @StreamObj, 'WriteText', NULL, @RequestBody;
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось записать тело запроса.', 1;
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Position', 0;
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось перейти в начало потока.', 1;
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Type', 1;
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось переключить поток в binary.', 1;
            /* пропускаем UTF-8 BOM (EF BB BF), записанный WriteText */
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Position', 3;
            IF @Hr <> 0
                THROW 50002, N'ADODB.Stream: не удалось пропустить BOM.', 1;

            /* --------------------------- HTTP ---------------------------- */
            EXEC @Hr = sp_OACreate 'MSXML2.ServerXMLHTTP.6.0', @HttpObj OUT;
            IF @Hr <> 0
                THROW 50003, N'usp_GetYandexPosition: не удалось создать MSXML2.ServerXMLHTTP.6.0 (проверьте MSXML6).', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'setTimeouts', NULL, 5000, 5000, 15000, 30000;
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось задать таймауты.', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'open', NULL, 'POST', @Endpoint, 0;
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось открыть запрос (POST).', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'setRequestHeader', NULL, 'Authorization', @AuthHeader;
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось задать заголовок Authorization.', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'setRequestHeader', NULL, 'Content-Type', 'application/json';
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось задать заголовок Content-Type.', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'setRequestHeader', NULL, 'Accept', 'application/json';
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось задать заголовок Accept.', 1;

            /* отключаем gzip: MSXML не распаковывает тело сам */
            EXEC @Hr = sp_OAMethod @HttpObj, 'setRequestHeader', NULL, 'Accept-Encoding', 'identity';
            IF @Hr <> 0
                THROW 50003, N'HTTP: не удалось задать заголовок Accept-Encoding.', 1;

            EXEC @Hr = sp_OAMethod @HttpObj, 'send', NULL, @StreamObj;
            IF @Hr <> 0
                THROW 50004, N'HTTP: ошибка send (нет сети, таймаут, прокси или TLS).', 1;

            EXEC sp_OAMethod @StreamObj, 'Close';
            EXEC sp_OADestroy @StreamObj;
            SET @StreamObj = NULL;

            /* -------------------------- статус --------------------------- */
            EXEC @Hr = sp_OAGetProperty @HttpObj, 'status', @Status OUT;
            IF @Hr <> 0
                THROW 50005, N'HTTP: не удалось прочитать status.', 1;

            IF @Status IS NULL
                THROW 50005, N'HTTP: сервер не вернул status.', 1;

            SET @ResponseText = NULL;
            DELETE FROM @RespTable;
            INSERT INTO @RespTable (Val)
            EXEC sp_OAGetProperty @HttpObj, 'responseText';
            SELECT TOP (1) @ResponseText = Val FROM @RespTable;

            /* --------------------- повторы 429 / 5xx --------------------- */
            IF @Status IN (429, 500, 502, 503, 504) AND @RetryCount < 3
            BEGIN
                EXEC sp_OADestroy @HttpObj;
                SET @HttpObj = NULL;
                SET @RetryCount += 1;
                CONTINUE;
            END

            IF @Status <> 200
            BEGIN
                SET @ErrMsg = LEFT(
                    N'Yandex API HTTP ' + CAST(@Status AS NVARCHAR(10)) +
                    N'. Ответ: ' + ISNULL(@ResponseText, N'<пусто>'), 2000);

                EXEC sp_OADestroy @HttpObj;
                SET @HttpObj = NULL;

                THROW 50010, @ErrMsg, 1;
            END

            SET @RetryCount = 0;
            SET @PagesChecked += 1;

            IF @ResponseText IS NULL OR @ResponseText = N''
                THROW 50010, N'Yandex API вернул 200 с пустым телом ответа.', 1;

            /* ---------------- base64 из JSON (без обрезки) --------------- */
            SET @Base64Xml = NULL;
            SELECT @Base64Xml = rawData
            FROM OPENJSON(@ResponseText)
                 WITH (rawData NVARCHAR(MAX) '$.rawData');

            IF @Base64Xml IS NULL OR DATALENGTH(@Base64Xml) = 0
            BEGIN
                SET @NoRawMsg = LEFT(
                    N'Yandex API: в ответе нет rawData. Тело: ' +
                    ISNULL(@ResponseText, N'<пусто>'), 2000);
                THROW 50011, @NoRawMsg, 1;
            END

            BEGIN TRY
                SET @RawXml = CAST('' AS XML).value(
                    'xs:base64Binary(sql:variable("@Base64Xml"))', 'VARBINARY(MAX)');
            END TRY
            BEGIN CATCH
                THROW 50011, N'Yandex API: rawData не декодируется из base64.', 1;
            END CATCH

            IF @RawXml IS NULL OR DATALENGTH(@RawXml) = 0
                THROW 50011, N'Yandex API: rawData декодировался в пустой набор байт.', 1;

            /* -------- байты UTF-8 -> NVARCHAR(MAX), кусками по 8000 ------ */
            SET @XmlText = NULL;
            SET @ByteLen = DATALENGTH(@RawXml);
            SET @BytePos = 1;

            EXEC @Hr = sp_OACreate 'ADODB.Stream', @StreamObj OUT;
            IF @Hr <> 0
                THROW 50012, N'usp_GetYandexPosition: не удалось создать ADODB.Stream для декодирования XML.', 1;

            EXEC @Hr = sp_OASetProperty @StreamObj, 'Type', 1;
            IF @Hr <> 0
                THROW 50012, N'ADODB.Stream: не удалось переключить поток в binary.', 1;
            EXEC @Hr = sp_OAMethod @StreamObj, 'Open';
            IF @Hr <> 0
                THROW 50012, N'ADODB.Stream: не удалось открыть поток для XML.', 1;

            WHILE @BytePos <= @ByteLen
            BEGIN
                SET @Chunk = SUBSTRING(@RawXml, @BytePos, 8000);
                EXEC @Hr = sp_OAMethod @StreamObj, 'Write', NULL, @Chunk;
                IF @Hr <> 0
                    THROW 50012, N'ADODB.Stream: ошибка записи байтов XML (sp_OAMethod не принимает varbinary(max), пишем кусками).', 1;
                SET @BytePos += 8000;
            END

            EXEC @Hr = sp_OASetProperty @StreamObj, 'Position', 0;
            IF @Hr <> 0
                THROW 50012, N'ADODB.Stream: не удалось перейти в начало потока XML.', 1;
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Type', 2;
            IF @Hr <> 0
                THROW 50012, N'ADODB.Stream: не удалось переключить поток XML в text.', 1;
            EXEC @Hr = sp_OASetProperty @StreamObj, 'Charset', 'utf-8';
            IF @Hr <> 0
                THROW 50012, N'ADODB.Stream: не удалось установить Charset = utf-8 для XML.', 1;

            DELETE FROM @RespTable;
            INSERT INTO @RespTable (Val)
            EXEC sp_OAMethod @StreamObj, 'ReadText';
            SELECT TOP (1) @XmlText = Val FROM @RespTable;

            EXEC sp_OAMethod @StreamObj, 'Close';
            EXEC sp_OADestroy @StreamObj;
            SET @StreamObj = NULL;

            /* ------------------- BOM и <?xml ...?> ----------------------- */
            IF UNICODE(LEFT(@XmlText, 1)) = 65279
                SET @XmlText = SUBSTRING(@XmlText, 2, LEN(@XmlText));

            /* SQL Server не принимает declaration с encoding над NVARCHAR */
            IF LEFT(LTRIM(@XmlText), 5) = N'<?xml' AND CHARINDEX(N'?>', @XmlText) > 0
                SET @XmlText = SUBSTRING(@XmlText, CHARINDEX(N'?>', @XmlText) + 2, LEN(@XmlText));

            SET @XmlData = TRY_CAST(@XmlText AS XML);

            IF @XmlData IS NULL
            BEGIN
                SET @XmlErrMsg = LEFT(
                    N'Не удалось разобрать XML из rawData. Начало текста: ' +
                    ISNULL(@XmlText, N'<null>'), 2000);
                THROW 50013, @XmlErrMsg, 1;
            END

            IF @Debug = 1
            BEGIN
                SELECT  @Page                        AS DebugPage,
                        @Status                      AS HttpStatus,
                        LEN(@ResponseText)           AS ResponseChars,
                        DATALENGTH(@Base64Xml) / 2   AS Base64Chars,
                        DATALENGTH(@RawXml)          AS RawBytes,
                        LEN(@XmlText)                AS XmlChars,
                        LEFT(@XmlText, 500)          AS XmlHead,
                        @XmlData.value('count(//grouping/group)', 'int')     AS GroupsInXml,
                        @XmlData.value('count(//grouping/group/doc)', 'int') AS DocsInXml,
                        (SELECT COUNT(*) FROM @PageResults)                  AS DocsBefore;
            END

            /* --------------------- документы страницы -------------------- */
            INSERT INTO @PageResults (DocUrl)
            SELECT ISNULL(T.c.value('(url/text())[1]', 'NVARCHAR(4000)'), N'')
            FROM @XmlData.nodes('//grouping/group/doc') AS T(c);

            SET @DocsOnPage = @@ROWCOUNT;
            SET @DocsSeen += @DocsOnPage;

            IF @DocsOnPage = 0
            BEGIN
                EXEC sp_OADestroy @HttpObj;
                SET @HttpObj = NULL;
                BREAK;   -- выдача закончилась, дальше страниц нет
            END

            /* ----------------------- поиск позиции ----------------------- */
            SELECT TOP (1)
                   @FoundPosition = p.RowNum,
                   @FoundUrl      = p.DocUrl
            FROM @PageResults p
            CROSS APPLY (SELECT rest = CASE
                                WHEN CHARINDEX(N'://', p.DocUrl) > 0
                                    THEN SUBSTRING(p.DocUrl, CHARINDEX(N'://', p.DocUrl) + 3, 4000)
                                ELSE p.DocUrl
                            END) s
            CROSS APPLY (SELECT Host = LOWER(LEFT(s.rest,
                                ISNULL(NULLIF(CHARINDEX(N'/', s.rest), 0) - 1, LEN(s.rest))))) h
            WHERE p.DocUrl <> N''
              AND (h.Host = @TargetHost OR h.Host LIKE N'%.' + @TargetHost)
              AND (@TargetPath = N'' OR LOWER(p.DocUrl) LIKE N'%' + @LikePath + N'%')
            ORDER BY p.RowNum;

            EXEC sp_OADestroy @HttpObj;
            SET @HttpObj = NULL;

            SET @Page += 1;
        END

        SELECT  @Query                                         AS [Query],
                @RegionId                                      AS [RegionId],
                ISNULL(@FoundPosition, 0)                      AS [Position],
                @FoundUrl                                      AS [FoundUrl],
                CAST(CASE WHEN @FoundPosition IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFound],
                @PagesChecked                                  AS [PagesChecked],
                @DocsSeen                                      AS [DocsChecked];

        RETURN CASE WHEN @FoundPosition IS NULL THEN 2 ELSE 0 END;
    END TRY
    BEGIN CATCH
        /* убираем COM-объекты при любом выходе */
        IF ISNULL(@StreamObj, 0) <> 0
        BEGIN
            EXEC sp_OADestroy @StreamObj;
            SET @StreamObj = NULL;
        END;

        IF ISNULL(@HttpObj, 0) <> 0
        BEGIN
            EXEC sp_OADestroy @HttpObj;
            SET @HttpObj = NULL;
        END;

        THROW;
    END CATCH;
END;
GO

/* ============================================================================
   ПОСЛЕ УСТАНОВКИ
   ----------------------------------------------------------------------------
   1) Включить Ole Automation (один раз, под sysadmin):

        EXEC sp_configure 'show advanced options', 1; RECONFIGURE;
        EXEC sp_configure 'Ole Automation Procedures', 1; RECONFIGURE;

   2) Если процедуру вызывает логин НЕ из sysadmin (например, логин сайта):

        GRANT EXECUTE ON sys.sp_OACreate      TO [<login>];
        GRANT EXECUTE ON sys.sp_OAMethod      TO [<login>];
        GRANT EXECUTE ON sys.sp_OASetProperty TO [<login>];
        GRANT EXECUTE ON sys.sp_OAGetProperty TO [<login>];
        GRANT EXECUTE ON sys.sp_OADestroy     TO [<login>];
        GRANT EXECUTE ON dbo.usp_GetYandexPosition TO [<login>];

      sp_OA* требуют либо sysadmin, либо прямого GRANT EXECUTE на них;
      включённой опции Ole Automation Procedures для этого недостаточно.

   3) Проверка:

        EXEC dbo.usp_GetYandexPosition
             @FolderId  = N'<folder-id>',
             @ApiKey    = N'<api-key>',
             @Query     = N'гостиница Москва',
             @TargetUrl = N'hotel24.ru',
             @RegionId  = 213,
             @MaxPages  = 1,
             @Debug     = 1;

      Ожидаемо: ResponseChars ~ 60-120 тыс., Base64Chars ~ 80-160 тыс.,
      RawBytes ~ 45-90 тыс., GroupsInXml = 10, XmlHead начинается с '<'.
      Если GroupsInXml = 0 при непустом XmlChars — изменился формат XML
      (namespace), парсер нужно править.

   4) Если send падает с ошибкой типа: MSXML не умеет отправлять IStream
      из ADODB.Stream — замените тело на массив байт (sp_OAMethod send
      с SAFEARRAY), но на MSXML6 вариант с потоком работает.
   ============================================================================ */
