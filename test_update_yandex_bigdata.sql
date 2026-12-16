USE [z217499]
GO
SET NOCOUNT ON;
GO

/* ============================================================================
   Тест процедуры [dbo].[update_yandex_bigdata] — БЕЗ изменения данных.

   Что делает:
   1) проверяет, включён ли Ole Automation (без него sp_OACreate падает);
   2) берёт ОДНУ страницу отелей (по умолчанию первые 100 по hotel_id, страна RU)
      и строит тот же адрес top_offers, что и процедура;
   3) вызывает API и печатает статус, длину ответа, число предложений и пример;
   4) показывает, какие строки ИЗМЕНИЛИСЬ БЫ (цена/валюта) — сравнение, без UPDATE;
   5) выполняет сам UPDATE в транзакции и откатывает её: проверяется, что запрос
      разбирается и обновляет ровно столько строк, сколько ожидали.

   Токен в скрипте не хранится: он берётся из текста самой процедуры.
   Если OBJECT_DEFINITION вернёт NULL (нет права на просмотр текста), впишите
   токен в @auth вручную.
   ============================================================================ */

DECLARE @take INT = 100;     -- сколько отелей брать за раз (у процедуры 100)
DECLARE @page INT = 1;       -- какую страницу проверять

DECLARE @hotel_ids NVARCHAR(MAX);
DECLARE @url NVARCHAR(2000);
DECLARE @Object INT;
DECLARE @status INT;
DECLARE @auth NVARCHAR(400) = NULL;
DECLARE @def NVARCHAR(MAX);
DECLARE @tail NVARCHAR(400);
DECLARE @start INT;
DECLARE @ResponseText NVARCHAR(MAX);
DECLARE @tvResponse TABLE (Response NVARCHAR(MAX));
DECLARE @started DATETIME2 = SYSUTCDATETIME();

-- 1. Ole Automation
IF EXISTS (SELECT 1 FROM sys.configurations WHERE name = 'Ole Automation Procedures' AND value_in_use = 0)
    PRINT 'ВНИМАНИЕ: Ole Automation Procedures выключен — sp_OACreate не сработает.';

-- 2. Токен из определения процедуры
SET @def = OBJECT_DEFINITION(OBJECT_ID(N'dbo.update_yandex_bigdata'));

IF @def IS NOT NULL
BEGIN
    SET @start = CHARINDEX(N'OAuth ', @def);

    IF @start > 0
    BEGIN
        SET @tail = SUBSTRING(@def, @start + 6, 400) + N'''';
        SET @auth = N'OAuth ' + LEFT(@tail, CHARINDEX(N'''', @tail) - 1);
    END

    IF @auth IS NULL
        PRINT 'В тексте процедуры не найден токен OAuth — впишите его в @auth вручную.';
END
ELSE
BEGIN
    PRINT 'OBJECT_DEFINITION вернул NULL: нет права на просмотр текста процедуры. Впишите токен в @auth вручную.';
END

IF @auth IS NOT NULL
BEGIN
    -- 3. Страница отелей — как в процедуре
    ;WITH PagedHotels AS (
        SELECT hotel_id
        FROM bigdata.dbo.Hotels
        WHERE country_code IN ('RU')
        ORDER BY hotel_id
        OFFSET ((@page - 1) * @take) ROWS
        FETCH NEXT @take ROWS ONLY
    )
    SELECT @hotel_ids = STRING_AGG(CAST(hotel_id AS varchar(max)), ',')
    FROM PagedHotels;

    PRINT 'Отелей на странице ' + CAST(@page AS varchar(10)) + ': ' + ISNULL(CAST(LEN(@hotel_ids) - LEN(REPLACE(@hotel_ids, ',', '')) + 1 AS varchar(10)), '0');

    SET @url = 'https://whitelabel.travel.yandex-net.ru/hotels/top_offers?checkin_date='
             + FORMAT(DATEADD(day, 0, GETDATE()), 'yyyy-MM-dd')
             + '&checkout_date=' + FORMAT(DATEADD(day, 1, GETDATE()), 'yyyy-MM-dd')
             + '&adults=1&children_ages=&hotel_ids=' + @hotel_ids;

    BEGIN TRY
        EXEC sp_OACreate 'Msxml2.ServerXMLHTTP.6.0', @Object OUT;
        EXEC sp_OAMethod @Object, 'open', NULL, 'get', @url, 'false', NULL, NULL;
        EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'Authorization', @auth;
        EXEC sp_OAMethod @Object, 'send', NULL, '';

        EXEC sp_OAGetProperty @Object, 'status', @status OUT;

        DELETE FROM @tvResponse;
        INSERT INTO @tvResponse (Response)
        EXEC sp_OAGetProperty @Object, 'responseText';

        SELECT @ResponseText = Response FROM @tvResponse;

        PRINT 'HTTP ' + CAST(@status AS varchar(10)) + ', ответ ' + CAST(LEN(@ResponseText) AS varchar(20)) + ' символов';

        IF @status <> 200
            PRINT 'ТЕЛО ОТВЕТА: ' + LEFT(@ResponseText, 500);

        IF @status = 200
        BEGIN
            -- сколько предложений пришло и как они разбираются
            SELECT COUNT(*) AS offers_parsed
            FROM OPENJSON(@ResponseText, '$.top_offers')
            WITH (price_value DECIMAL(10,2) '$.price.value');

            -- первые пять: как выглядит разбор
            SELECT TOP (5)
                o.hotel_id,
                o.price_value,
                o.currency
            FROM OPENJSON(@ResponseText, '$.top_offers')
            WITH (
                hotel_id NVARCHAR(50) '$.hotel_id',
                price_value DECIMAL(10,2) '$.price.value',
                currency VARCHAR(3) '$.price.currency'
            ) o;

            -- что изменилось бы: сравнение без обновления
            SELECT
                COUNT(*) AS would_change
            FROM bigdata.dbo.Hotels h
            JOIN OPENJSON(@ResponseText, '$.top_offers')
            WITH (
                hotel_id NVARCHAR(50) '$.hotel_id',
                price_value DECIMAL(10,2) '$.price.value',
                currency VARCHAR(3) '$.price.currency'
            ) o ON h.hotel_id = CAST(o.hotel_id AS BIGINT)
            WHERE h.price IS NULL OR h.price <> o.price_value OR h.currency IS NULL OR h.currency <> o.currency;

            -- сам UPDATE — в транзакции с откатом, данные не меняются
            BEGIN TRANSACTION;

            UPDATE h
            SET h.price = o.price_value,
                h.currency = o.currency,
                h.price_updated_at = GETDATE()
            FROM bigdata.dbo.Hotels h
            JOIN OPENJSON(@ResponseText, '$.top_offers')
            WITH (
                hotel_id NVARCHAR(50) '$.hotel_id',
                price_value DECIMAL(10,2) '$.price.value',
                currency VARCHAR(3) '$.price.currency'
            ) o ON h.hotel_id = CAST(o.hotel_id AS BIGINT);

            SELECT @@ROWCOUNT AS rows_updated_in_transaction;

            ROLLBACK TRANSACTION;
        END

        EXEC sp_OADestroy @Object;
    END TRY
    BEGIN CATCH
        IF @Object IS NOT NULL
            EXEC sp_OADestroy @Object;

        PRINT 'ОШИБКА: ' + ERROR_MESSAGE();
    END CATCH

    PRINT 'Прошло, мс: ' + CAST(DATEDIFF(millisecond, @started, SYSUTCDATETIME()) AS varchar(20));
END
GO
