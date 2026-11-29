-- Кэш статики гостиниц Островка: hotel/info по одной гостинице = одна строка.
--
-- КУДА НАКАТЫВАТЬ: база z217499, она же в USE ниже. Та же база, что у PlaceGuides и
-- PartnerClicks, и по той же причине: другой у сайта всё равно нет.
--
-- Имя таблицы задано один раз — HotelsDb.OstrovokInfoTable в App_Code/HotelsCommon.vb.
-- Сменить базу — два места: USE ниже и та константа.
--
-- ЗАЧЕМ. Живой поиск Островка (search/serp) отдаёт по гостинице только hid, слаг, цену и
-- тариф — ни названия, ни адреса, ни фотографий, ни координат в ответе нет. Карточку
-- собирать нечем, и до сих пор описание бралось из выгрузки их же дампа
-- (bigdata.dbo.PartnerFeed). В выгрузке десять стран СНГ, России среди них нет, поэтому
-- по России выдача Островка показывалась никак.
--
-- Теперь недостающее описание запрашивается у них поштучно (hotel/info) и ложится сюда.
-- Второй раз за той же гостиницей никто не пойдёт: сначала смотрим фид, потом эту
-- таблицу, и только чего нет в обоих — спрашиваем у API.
--
-- ПОЧЕМУ ЭТО НЕ ЗАМЕНЯЕТ ФИД. У Островка жёсткий лимит частоты — порядка десяти запросов
-- в минуту на ключ (видно в их же ответе, поле debug.api_endpoint.remaining). Тридцать
-- гостиниц одного поиска так не описать: это три минуты и весь лимит. Поэтому сайт
-- добирает за раз лишь несколько штук (ChatHotelSearch.OstrovokInfoPerSearch), а таблица
-- наполняется постепенно, от поиска к поиску. Хотите сразу — остаётся прежний путь:
-- разовая выгрузка их дампа статики, как сделан PartnerFeed.
--
-- ПРАВА. Нужны SELECT, INSERT и UPDATE:
--   USE [z217499];
--   GRANT SELECT, INSERT, UPDATE ON dbo.OstrovokHotelInfo TO [имя_учётной_записи];
-- Без них сайт работает как раньше — через фид: ошибки чтения и записи он молча
-- проглатывает, выдача от этого не пропадает.
--
-- ПОСМОТРЕТЬ, ЧТО НАКОПИЛОСЬ:
--   SELECT TOP 50 created_at, hid, name, city_name, stars, LEN(images_json) AS img_len
--   FROM dbo.OstrovokHotelInfo ORDER BY created_at DESC;
--
--   SELECT COUNT(*) AS hotels, MIN(created_at) AS first_one, MAX(created_at) AS last_one
--   FROM dbo.OstrovokHotelInfo;
--
--   -- перезапросить одну гостиницу (сайт сходит за ней заново)
--   DELETE FROM dbo.OstrovokHotelInfo WHERE hid = '12345';

USE [z217499];
GO

IF OBJECT_ID('dbo.OstrovokHotelInfo', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.OstrovokHotelInfo уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.OstrovokHotelInfo
    (
        info_id      bigint         IDENTITY(1,1) NOT NULL,

        -- hid — числовой идентификатор гостиницы у Островка, он же в PartnerFeed.hid и в
        -- ответе search/serp. Строкой, а не числом: ровно так он приходит в JSON и так же
        -- хранится в фиде, и приведение типов на стыке — лишний повод для ошибки.
        hid          varchar(32)    NOT NULL,

        -- Слаг из поля "id" ответа ("royal_central_hotel_the_palm"). Им же и спрашивается
        -- hotel/info, поэтому хранится: по нему перезапрашиваем, если понадобится.
        id_slug      nvarchar(200)  NULL,

        created_at   datetime2(0)   NOT NULL
                     CONSTRAINT DF_OstrovokHotelInfo_created_at DEFAULT (SYSUTCDATETIME()),

        -- Описание гостиницы. Имена колонок повторяют смысл полей ответа: name,
        -- location.address, location.lat, location.lon, star_rating, kind.
        name         nvarchar(300)  NULL,
        address      nvarchar(400)  NULL,
        city_name    nvarchar(200)  NULL,
        latitude     float          NULL,
        longitude    float          NULL,
        stars        int            NULL,
        kind         nvarchar(64)   NULL,
        rating       float          NULL,

        -- Фотографии массивом адресов, как они пришли. nvarchar(max): у части гостиниц
        -- фотографий десятки, и подрезать список по длине значило бы оборвать JSON.
        images_json  nvarchar(max)  NULL,

        CONSTRAINT PK_OstrovokHotelInfo PRIMARY KEY CLUSTERED (info_id)
    );

    -- Одна гостиница — одна строка. Уникальность не для порядка, а для работы: сайт
    -- пишет через UPDATE, а если он никого не задел — INSERT, и без этого индекса два
    -- одновременных поиска положили бы две строки на одну гостиницу.
    CREATE UNIQUE NONCLUSTERED INDEX UX_OstrovokHotelInfo_hid
        ON dbo.OstrovokHotelInfo (hid);

    PRINT 'dbo.OstrovokHotelInfo создана';

END
