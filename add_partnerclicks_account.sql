-- Колонка "кто ушёл" у таблицы уходов к партнёру.
--
-- КУДА НАКАТЫВАТЬ: база z217499, таблица dbo.PartnerClicks (см. partner_clicks_table.sql).
--
-- ЗАЧЕМ. В личном кабинете есть раздел "вы недавно смотрели". Отдельной таблицы для
-- него заводить не нужно: уходы к партнёру уже пишутся на каждое нажатие по карточке
-- (Hit.ashx), и там есть и название гостиницы, и цена, и страница, с которой ушли.
-- Не хватало только одного — чьё это нажатие.
--
-- У вошедшего посетителя сюда ложится ключ его записи из dbo.AspNetUsers, у всех
-- остальных остаётся NULL. На отчёты по кликам (/clicks) это не влияет никак: колонка
-- добавляется пустой и в тех запросах не участвует.
--
-- НАКАТЫВАТЬ НЕ СРОЧНО. Hit.ashx спрашивает у базы, есть ли эта колонка, и собирает
-- вставку по ответу: пока скрипт не накатили, клики пишутся как раньше, без неё, и
-- ничего не ломается. Ответ запоминается на десять минут, поэтому после накатывания
-- раздел в кабинете начнёт наполняться в течение этого времени.
--
-- ПРАВА на саму колонку выдавать не нужно: они те же, что на таблицу.
--
-- ПОСМОТРЕТЬ, ЧТО ПОЛУЧИЛОСЬ:
--   SELECT TOP 50 c.clicked_at, u.Email, c.hotel_name, c.hotel_price, c.page_url
--   FROM dbo.PartnerClicks c JOIN dbo.AspNetUsers u ON u.Id = c.account_id
--   ORDER BY c.clicked_at DESC;

USE [z217499];
GO

IF OBJECT_ID('dbo.PartnerClicks', 'U') IS NULL
BEGIN
    PRINT 'dbo.PartnerClicks нет — сначала partner_clicks_table.sql';
END
ELSE IF EXISTS (SELECT 1 FROM sys.columns
                WHERE object_id = OBJECT_ID('dbo.PartnerClicks') AND name = 'account_id')
BEGIN
    PRINT 'колонка account_id уже есть, изменение пропущено';
END
ELSE
BEGIN

    -- Длина та же, что у account_id в dbo.Favorites: там лежит Guid строкой.
    ALTER TABLE dbo.PartnerClicks ADD account_id nvarchar(128) NULL;

    PRINT 'колонка account_id добавлена';

END
GO

-- Указатель для кабинета: последние нажатия одного человека. Отдельным запуском после
-- ALTER — в одном пакете SQL Server колонку ещё не видит.
IF OBJECT_ID('dbo.PartnerClicks', 'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns
               WHERE object_id = OBJECT_ID('dbo.PartnerClicks') AND name = 'account_id')
   AND NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE object_id = OBJECT_ID('dbo.PartnerClicks') AND name = 'IX_PartnerClicks_account')
BEGIN
    -- Отфильтрованный: строк без учётной записи большинство, и в указателе им делать
    -- нечего — он остаётся маленьким, а вставка обычного клика не дорожает.
    CREATE NONCLUSTERED INDEX IX_PartnerClicks_account
        ON dbo.PartnerClicks (account_id, clicked_at DESC)
        INCLUDE (hotel_name, hotel_price, currency, page_url)
        WHERE account_id IS NOT NULL;

    PRINT 'указатель IX_PartnerClicks_account создан';
END
