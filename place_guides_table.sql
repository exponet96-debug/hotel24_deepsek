-- Таблица рассказов о местах: один рассказ про улицу или станцию метро = одна строка.
--
-- КУДА НАКАТЫВАТЬ: в базу z217499, она же указана в USE ниже. Та же база, что у таблиц
-- PartnerClicks и MailRequests, и по той же причине: другой у сайта всё равно нет.
--
-- Имя таблицы задано один раз — HotelsDb.PlaceGuidesTable в App_Code/HotelsCommon.vb.
-- Сменить базу — два места: USE ниже и та константа.
--
-- ЗАЧЕМ. Рассказ пишет модель, и это стоит денег и нескольких секунд ожидания. До сих
-- пор готовый текст лежал только в памяти приложения: перезапуск сайта (а он бывает при
-- каждой выкладке) — и всё написанное пропадало, следующий посетитель заказывал рассказ
-- заново. Теперь текст ложится и в базу: память остаётся первым ярусом, база — вторым.
--
-- ЧТО ХРАНИМ. Готовую РАЗМЕТКУ, а не ответ модели: она уже экранирована, уже разобрана
-- на заголовки и списки и уже со ссылками на гостиницы. Хранить сырой ответ значило бы
-- собирать разметку заново на каждый показ.
--
-- Ссылки внутри разметки — партнёрские, с датами на момент написания. Поэтому рассказ не
-- вечен: сайт берёт из базы только строки моложе 90 дней (см. GuideRefreshDays в
-- StreetGuide.vb), остальные пишутся заново поверх.
--
-- ПРАВА. Нужны INSERT, UPDATE и SELECT:
--   USE [z217499];
--   GRANT SELECT, INSERT, UPDATE ON dbo.PlaceGuides TO [имя_учётной_записи];
-- Без них сайт работает как раньше, только через память: ошибки записи и чтения он
-- молча проглатывает, рассказ от этого не пропадает.
--
-- ПОСМОТРЕТЬ, ЧТО НАПИСАНО:
--   USE [z217499];
--   SELECT TOP 50 created_at, kind, place_id, place_name, city_name, hotels_count,
--          LEN(guide_html) AS html_len
--   FROM dbo.PlaceGuides ORDER BY created_at DESC;
--
--   -- переписать рассказ про одно место (сайт напишет новый при следующем заходе)
--   DELETE FROM dbo.PlaceGuides WHERE kind = 'street' AND place_id = 12345;
--
--   -- сколько рассказов и на какую сумму примерно (одна генерация — один запрос к модели)
--   SELECT kind, COUNT(*) AS guides, MIN(created_at) AS first_one, MAX(created_at) AS last_one
--   FROM dbo.PlaceGuides GROUP BY kind;

USE [z217499];
GO

IF OBJECT_ID('dbo.PlaceGuides', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.PlaceGuides уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.PlaceGuides
    (
        guide_id     bigint         IDENTITY(1,1) NOT NULL,

        -- Разряд места: street или metro. Номера у них свои, из разных справочников, и
        -- спокойно совпадают — поэтому ключ составной, см. уникальный индекс ниже.
        kind         varchar(16)    NOT NULL,
        place_id     int            NOT NULL,

        -- Время в UTC, как и всё остальное время на сайте. По нему же считается, не пора
        -- ли переписать рассказ.
        created_at   datetime2(0)   NOT NULL
                     CONSTRAINT DF_PlaceGuides_created_at DEFAULT (SYSUTCDATETIME()),

        -- Готовая разметка. nvarchar(max): рассказ по пяти пунктам со ссылками — это
        -- несколько тысяч символов, и подрезать его по длине значило бы оборвать текст
        -- на полуслове.
        guide_html   nvarchar(max)  NOT NULL,

        -- Для человека, который смотрит таблицу глазами: что это за место и сколько
        -- гостиниц было в списке, когда рассказ писался.
        place_name   nvarchar(200)  NULL,
        city_name    nvarchar(200)  NULL,
        hotels_count int            NULL,

        -- Какая модель написала. Сменится модель — по этой колонке будет видно, какие
        -- рассказы писала прежняя.
        model_name   nvarchar(64)   NULL,

        CONSTRAINT PK_PlaceGuides PRIMARY KEY CLUSTERED (guide_id)
    );

    -- Одно место — один рассказ. Уникальность не для порядка, а для работы: сайт пишет
    -- рассказ через UPDATE, а если он никого не задел — INSERT, и без этого индекса два
    -- одновременных запроса положили бы две строки на одно место.
    CREATE UNIQUE NONCLUSTERED INDEX UX_PlaceGuides_place
        ON dbo.PlaceGuides (kind, place_id);

    PRINT 'dbo.PlaceGuides создана';

END
