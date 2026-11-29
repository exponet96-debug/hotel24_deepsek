-- Сохранённые планы поездок.
--
-- КУДА НАКАТЫВАТЬ: база z217499, рядом с Favorites, SavedSearches и ChatRequests.
--
-- ЗАЧЕМ. ИИ-помощник умеет собрать поездку целиком: как доехать (search_transport) и где
-- жить (search_hotels). Но живёт этот ответ ровно до закрытия вкладки. Таблица даёт ему
-- адрес: план открывается страницей /trip?id=..., лежит в кабинете и переживает браузер.
--
-- ЧТО ТАКОЕ snapshot. Это СНИМОК того, что нашлось в момент сохранения: рейсы и
-- гостиницы с ценами, как их видел человек. Снимок, а не живые данные, потому что цены и
-- наличие меняются каждый день; страница плана прямо пишет, на какое число он сделан, и
-- предлагает искать заново. Выдавать вчерашнюю цену за сегодняшнюю мы не будем.
--
-- Снимок приходит из браузера, и это осознанно: сервер не помнит прошлый ответ помощника
-- (переписку хранит страница). Риск от этого маленький — человек может подделать только
-- СВОЙ план, который больше никто не увидит, — но размер ограничен в коде, а при показе
-- всё экранируется (см. TripPlans в App_Code/AccountData.vb и страницу Trip.aspx).
--
-- ПРАВА: приложению нужны SELECT, INSERT и DELETE:
--   USE [z217499];
--   GRANT SELECT, INSERT, DELETE ON dbo.TripPlans TO [имя_учётной_записи];

USE [z217499];
GO

IF OBJECT_ID('dbo.TripPlans', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.TripPlans уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.TripPlans
    (
        plan_id     bigint         IDENTITY(1,1) NOT NULL,

        account_id  nvarchar(128)  NOT NULL,

        created_at  datetime2(0)   NOT NULL
                    CONSTRAINT DF_TripPlans_created_at DEFAULT (SYSUTCDATETIME()),

        -- Подпись плана: "Москва — Сочи, 14.11 — 17.11". Собирается при сохранении, чтобы
        -- список в кабинете читался без разбора снимка.
        title       nvarchar(300)  NOT NULL,

        -- Сам запрос: откуда, куда, когда и на сколько человек.
        from_city   nvarchar(200)  NULL,
        to_city     nvarchar(200)  NULL,
        travel_date date           NULL,
        check_in    date           NULL,
        check_out   date           NULL,
        adults      int            NULL,

        -- Что сказал помощник словами. Нужно затем, что в его ответе есть то, чего нет в
        -- снимке: почему именно эти варианты и на что смотреть.
        reply       nvarchar(max)  NULL,

        -- Снимок находки: рейсы и гостиницы в JSON, см. пояснение выше.
        snapshot    nvarchar(max)  NULL,

        CONSTRAINT PK_TripPlans PRIMARY KEY CLUSTERED (plan_id)
    );

    -- Список кабинета: свежие сверху.
    CREATE NONCLUSTERED INDEX IX_TripPlans_account
        ON dbo.TripPlans (account_id, created_at DESC);

    PRINT 'dbo.TripPlans создана';

END
