-- Таблица заявок на письмо: одна отправка подборки на почту = одна строка.
--
-- КУДА НАКАТЫВАТЬ: в базу z217499, она же указана в USE ниже. Та же база, что и у
-- таблицы уходов к партнёру (partner_clicks_table.sql), и по той же причине: другой у
-- сайта всё равно нет.
--
-- Почему имя базы написано здесь явно. Строка подключения сайта ("SqlServer" в
-- web.config) к базе НЕ привязана: весь код обращается к таблицам полным именем —
-- [z217499].[dbo].[city], [street], [hotels_ru].[dbo].[hotels_select]. Поэтому таблица
-- всюду называется полностью, и имя задано один раз — HotelsDb.MailRequestsTable в
-- App_Code/HotelsCommon.vb. Оттуда его берёт ChatMail.
--
-- Сменить базу — два места и больше нигде:
--   1) USE ниже в этом файле;
--   2) константа MailRequestsTable в App_Code/HotelsCommon.vb.
-- Если они разойдутся, вставка будет падать, но письма от этого не пропадут: запись
-- идёт после отправки и в своём Try (см. ChatMail.SaveRequest).
--
-- ПРАВА. Нужен INSERT, как и у PartnerClicks, и у учётной записи его может не быть:
--   USE [z217499];
--   GRANT INSERT ON dbo.MailRequests TO [имя_учётной_записи];
-- Проверить разом и отправку, и запись: /chat?debug=1&mailto=адрес — в разборе
-- печатается строка "запись в базу".
--
-- ЧТО ЗДЕСЬ ЛЕЖИТ. Человек, который оставил адрес почты, — это уже не случайный
-- посетитель: он назвал город, даты и забрал подборку с собой. Поэтому рядом с адресом
-- хранится и сам запрос (город, место, даты, сколько вариантов ушло), и откуда
-- пришёл (чат, лендинг, /online), и чем кончилась отправка. Без этого адрес — просто
-- строка, по которой ни написать по делу, ни посчитать, что именно ищут.
--
-- ПОСМОТРЕТЬ, ЧТО НАКОПИЛОСЬ:
--   USE [z217499];
--   SELECT TOP 100 * FROM dbo.MailRequests ORDER BY created_at DESC;
--
--   -- кому ушло и что искали
--   SELECT created_at, email, city, place, check_in, check_out, hotels_count, status
--   FROM dbo.MailRequests ORDER BY created_at DESC;
--
--   -- откуда просят письма чаще
--   SELECT source, COUNT(*) AS letters FROM dbo.MailRequests
--   GROUP BY source ORDER BY letters DESC;
--
--   -- повторные адреса: один человек просил подборку не раз
--   SELECT email, COUNT(*) AS letters, MAX(created_at) AS last_letter
--   FROM dbo.MailRequests GROUP BY email HAVING COUNT(*) > 1 ORDER BY letters DESC;
--
--   -- неудачные отправки с причиной
--   SELECT created_at, email, failure FROM dbo.MailRequests
--   WHERE status <> 'sent' ORDER BY created_at DESC;

USE [z217499];
GO

IF OBJECT_ID('dbo.MailRequests', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.MailRequests уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.MailRequests
    (
        -- Ключ: строк немного и только на вставку, поэтому обычный identity.
        mail_id      bigint         IDENTITY(1,1) NOT NULL,

        -- Время в UTC, как и всё остальное время на сайте. SYSUTCDATETIME по умолчанию:
        -- так строка получит время, даже если вызывающий его не передал.
        created_at   datetime2(0)   NOT NULL
                     CONSTRAINT DF_MailRequests_created_at DEFAULT (SYSUTCDATETIME()),

        -- Адрес, который назвал человек. Единственное обязательное поле: строка без него
        -- бессмысленна. 200 символов — предел длины адреса почты с запасом.
        email        nvarchar(200)  NOT NULL,

        -- Откуда пришла заявка: chat, landing, online, diag (проверка владельцем).
        source       varchar(16)    NULL,

        -- Чем кончилась отправка: sent или failed. Неудачи храним наравне с удачами —
        -- иначе "писем нет" и "письма не доходят" выглядели бы одинаково.
        status       varchar(16)    NOT NULL,

        -- Причина отказа, как её вернул SMTP-сервер, коротко. У удачной отправки пусто.
        failure      nvarchar(200)  NULL,

        -- Сам запрос: что и на какие даты искали. Это и есть ценность строки —
        -- по адресу без запроса писать человеку не о чем.
        city         nvarchar(200)  NULL,
        place        nvarchar(200)  NULL,
        check_in     date           NULL,
        check_out    date           NULL,

        -- Сколько вариантов ушло в письме и чья это была выдача (Яндекс Путешествия
        -- или Островок).
        hotels_count int            NULL,
        provider     nvarchar(64)   NULL,

        -- Страница, с которой просили письмо, и откуда на неё пришли. 300 символов —
        -- как у page_url в PartnerClicks, самый длинный адрес каталога с параметрами
        -- в логах около 90.
        page_url     nvarchar(300)  NULL,
        referer      nvarchar(300)  NULL,

        -- Адрес и агент — чтобы отделить обходчиков и перебор. Мусор из таблицы можно
        -- будет удалить по адресу.
        client_ip    varchar(64)    NULL,
        user_agent   nvarchar(400)  NULL,

        CONSTRAINT PK_MailRequests PRIMARY KEY CLUSTERED (mail_id)
    );

    -- По времени, от свежих к старым: так читается список заявок.
    CREATE NONCLUSTERED INDEX IX_MailRequests_created_at
        ON dbo.MailRequests (created_at DESC)
        INCLUDE (email, source, status);

    -- По адресу: "писал ли нам этот человек раньше". Ключ 400 + 8 байт, под лимитом 900.
    CREATE NONCLUSTERED INDEX IX_MailRequests_email
        ON dbo.MailRequests (email, created_at);

    PRINT 'dbo.MailRequests создана';

END
