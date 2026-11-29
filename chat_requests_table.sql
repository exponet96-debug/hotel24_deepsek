-- Запросы к ИИ-помощнику, сохранённые в учётную запись.
--
-- КУДА НАКАТЫВАТЬ: база z217499, рядом с Favorites, PartnerClicks и MailRequests.
--
-- ЗАЧЕМ. Переписка с помощником живёт только в браузере: закрыл вкладку — и подборки,
-- которую он собрал, больше нет. В кабинете человек видит свои прошлые запросы: что
-- спрашивал, что ответил помощник и сколько вариантов нашлось, и может спросить то же
-- самое заново одной ссылкой.
--
-- ПИШЕТСЯ ТОЛЬКО ДЛЯ ВОШЕДШИХ. У остальных ничего не сохраняется вовсе: показать им эту
-- запись всё равно негде, а хранить чужие вопросы без причины незачем. Поэтому account_id
-- здесь NOT NULL — в отличие от таблиц уходов и заявок, где колонку добавляли к уже
-- работающему учёту.
--
-- ЧЕГО ЗДЕСЬ НЕТ. Ни списка гостиниц, ни ссылок на партнёра: к следующему заходу цены и
-- наличие всё равно другие, и показывать старую карточку как живую — обман. Хранится
-- сам запрос, ответ словами и то, что помощник искал.
--
-- ПРАВА: приложению нужны SELECT, INSERT и DELETE (последний — чтобы удаление учётной
-- записи уносило и переписку):
--   USE [z217499];
--   GRANT SELECT, INSERT, DELETE ON dbo.ChatRequests TO [имя_учётной_записи];

USE [z217499];
GO

IF OBJECT_ID('dbo.ChatRequests', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.ChatRequests уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.ChatRequests
    (
        chat_id      bigint         IDENTITY(1,1) NOT NULL,

        -- Чей запрос. Та же длина, что у account_id в остальных наших таблицах.
        account_id   nvarchar(128)  NOT NULL,

        created_at   datetime2(0)   NOT NULL
                     CONSTRAINT DF_ChatRequests_created_at DEFAULT (SYSUTCDATETIME()),

        -- Что человек написал. Длиннее тысячи знаков вопросы не бывают, а обрезка на
        -- стороне кода не даст вставке упасть.
        question     nvarchar(1000) NOT NULL,

        -- Что ответил помощник — словами, без карточек.
        reply        nvarchar(max)  NULL,

        -- Что он при этом искал: по этим полям человек узнаёт свой запрос в списке.
        city         nvarchar(200)  NULL,
        place        nvarchar(200)  NULL,
        check_in     date           NULL,
        check_out    date           NULL,
        hotels_count int            NULL,

        CONSTRAINT PK_ChatRequests PRIMARY KEY CLUSTERED (chat_id)
    );

    -- Список кабинета: свежие сверху.
    CREATE NONCLUSTERED INDEX IX_ChatRequests_account
        ON dbo.ChatRequests (account_id, created_at DESC);

    PRINT 'dbo.ChatRequests создана';

END
