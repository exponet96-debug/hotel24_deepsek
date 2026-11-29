-- Сохранённые поиски и цена, которая у них была.
--
-- КУДА НАКАТЫВАТЬ: база z217499, рядом с Favorites и ChatRequests.
--
-- ЗАЧЕМ. Человек ищет «Сочи, 14-16 ноября, двое» и уходит думать. Через неделю он
-- набирает тот же запрос заново и не помнит, сколько это стоило в прошлый раз. Теперь
-- запрос сохраняется одной кнопкой, а в кабинете рядом с ним стоит цена: какая была при
-- сохранении и какая сейчас.
--
-- ПРО ЦЕНЫ. Хранятся две: first_price — минимальная цена выдачи в момент сохранения, и
-- last_price — то же при последней проверке. Разница между ними и есть ответ на вопрос
-- «подешевело или нет». Валюта хранится рядом с каждой: выдача бывает и в рублях, и в
-- тенге, и сравнивать числа из разных валют нельзя.
--
-- ПРОВЕРКА ЦЕНЫ стоит денег: это обращение к партнёрскому API, такое же, как обычный
-- поиск. Поэтому она делается ТОЛЬКО по нажатию человека в кабинете и не чаще, чем
-- разрешает потолок в коде (см. SavedSearches в App_Code/AccountData.vb).
--
-- ПИСЕМ «ЦЕНА УПАЛА» ПОКА НЕТ: отправка почты на сайте не настроена (см. ChatMail). Когда
-- она заработает, обход сохранённых поисков по расписанию — это тот же вызов Refresh,
-- что делает кнопка, только из планировщика.
--
-- ПРАВА: приложению нужны SELECT, INSERT, UPDATE и DELETE:
--   USE [z217499];
--   GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.SavedSearches TO [имя_учётной_записи];

USE [z217499];
GO

IF OBJECT_ID('dbo.SavedSearches', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.SavedSearches уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.SavedSearches
    (
        search_id       bigint         IDENTITY(1,1) NOT NULL,

        account_id      nvarchar(128)  NOT NULL,

        created_at      datetime2(0)   NOT NULL
                        CONSTRAINT DF_SavedSearches_created_at DEFAULT (SYSUTCDATETIME()),

        -- Сам запрос: ровно то, что нужно, чтобы повторить поиск (ChatHotelSearch.Find).
        city_name       nvarchar(200)  NOT NULL,
        place_name      nvarchar(200)  NULL,
        adults          int            NOT NULL
                        CONSTRAINT DF_SavedSearches_adults DEFAULT (2),
        check_in        date           NULL,
        check_out       date           NULL,

        -- Куда вести человека из кабинета: адрес страницы поиска с его параметрами.
        page_url        nvarchar(500)  NULL,

        -- Цена при сохранении и при последней проверке, каждая со своей валютой.
        first_price     decimal(18, 2) NULL,
        first_currency  varchar(8)     NULL,
        last_price      decimal(18, 2) NULL,
        last_currency   varchar(8)     NULL,
        last_checked_at datetime2(0)   NULL,

        CONSTRAINT PK_SavedSearches PRIMARY KEY CLUSTERED (search_id)
    );

    -- Список кабинета: свежие сверху.
    CREATE NONCLUSTERED INDEX IX_SavedSearches_account
        ON dbo.SavedSearches (account_id, created_at DESC);

    PRINT 'dbo.SavedSearches создана';

END
