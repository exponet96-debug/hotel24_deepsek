-- Колонка "кто просил" у таблицы заявок на письмо.
--
-- КУДА НАКАТЫВАТЬ: база z217499, таблица dbo.MailRequests (см. mail_requests_table.sql).
--
-- ЗАЧЕМ. В личном кабинете есть раздел "письма, которые вы просили": когда и на какой
-- запрос человеку отправляли подборку. Всё это в таблице уже лежит — и город, и даты, и
-- чем кончилась отправка. Не хватало одного: чья это заявка.
--
-- У вошедшего посетителя сюда ложится ключ его записи из dbo.AspNetUsers, у остальных
-- остаётся NULL. На отчёты владельца это не влияет: колонка добавляется пустой.
--
-- НАКАТЫВАТЬ НЕ СРОЧНО. ChatMail спрашивает у базы, есть ли колонка, и собирает вставку
-- по ответу: пока скрипт не накатили, заявки пишутся как раньше, без неё. Ответ
-- запоминается на десять минут.
--
-- ПОСМОТРЕТЬ, ЧТО ПОЛУЧИЛОСЬ:
--   SELECT TOP 50 m.created_at, u.Email, m.city, m.check_in, m.status
--   FROM dbo.MailRequests m JOIN dbo.AspNetUsers u ON u.Id = m.account_id
--   ORDER BY m.created_at DESC;

USE [z217499];
GO

IF OBJECT_ID('dbo.MailRequests', 'U') IS NULL
BEGIN
    PRINT 'dbo.MailRequests нет — сначала mail_requests_table.sql';
END
ELSE IF EXISTS (SELECT 1 FROM sys.columns
                WHERE object_id = OBJECT_ID('dbo.MailRequests') AND name = 'account_id')
BEGIN
    PRINT 'колонка account_id уже есть, изменение пропущено';
END
ELSE
BEGIN

    -- Длина та же, что у account_id в Favorites и PartnerClicks: там Guid строкой.
    ALTER TABLE dbo.MailRequests ADD account_id nvarchar(128) NULL;

    PRINT 'колонка account_id добавлена';

END
GO

-- Указатель для кабинета — отдельным запуском после ALTER: в одном пакете SQL Server
-- колонку ещё не видит.
IF OBJECT_ID('dbo.MailRequests', 'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns
               WHERE object_id = OBJECT_ID('dbo.MailRequests') AND name = 'account_id')
   AND NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE object_id = OBJECT_ID('dbo.MailRequests') AND name = 'IX_MailRequests_account')
BEGIN
    -- Отфильтрованный: заявок без учётной записи большинство, и в указателе им делать
    -- нечего.
    CREATE NONCLUSTERED INDEX IX_MailRequests_account
        ON dbo.MailRequests (account_id, created_at DESC)
        INCLUDE (city, place, check_in, check_out, status, hotels_count)
        WHERE account_id IS NOT NULL;

    PRINT 'указатель IX_MailRequests_account создан';
END
