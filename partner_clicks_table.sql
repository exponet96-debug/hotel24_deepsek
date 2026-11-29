-- Таблица уходов к партнёру: один клик по карточке = одна строка.
--
-- КУДА НАКАТЫВАТЬ: в базу z217499, она же указана в USE ниже. Базу выбрал владелец.
--
-- Почему имя базы вообще написано здесь явно. Строка подключения сайта ("SqlServer" в
-- web.config) к базе НЕ привязана: весь код обращается к таблицам полным именем —
-- [z217499].[dbo].[city], [street], [vok] и там же dbo.get_ip_NEW для стран,
-- [hotels_ru].[dbo].[hotels_select] для гостиниц. То есть одному логину доступны обе
-- базы, а база по умолчанию у него из кода не видна (и из зашифрованной строки
-- подключения тоже). Поэтому таблица всюду называется полностью, и имя задано один
-- раз — HotelsDb.PartnerClicksTable в App_Code/HotelsCommon.vb. Оттуда его берут и
-- Hit.ashx (пишет клики), и Clicks.aspx (показывает их на /clicks).
--
-- Сменить базу — два места и больше нигде:
--   1) USE ниже в этом файле;
--   2) константа PartnerClicksTable в App_Code/HotelsCommon.vb.
-- Главное, чтобы оба места совпадали: иначе вставка будет падать и клики просто не
-- появятся (сайт при этом работает, ошибка вставки переход не ломает, см. Hit.ashx).
--
-- СМОТРЕТЬ КЛИКИ УДОБНЕЕ НА САЙТЕ: /clicks — та же таблица, страницами по 10 строк,
-- открывается только с адресов из AllowedIps (там же, где и /stat).
--
-- ПРАВА. Приложение до этого НИКОГДА не писало в базу: во всём коде нет ни одного
-- INSERT и ни одного ExecuteNonQuery, всё только на чтение. Значит учётной записи из
-- строки подключения право INSERT может быть просто не выдано. Если клики не
-- появляются, проверьте это первым делом — ответ даст Hit.ashx?debug=1, он выполняет
-- вставку синхронно и возвращает текст ошибки.
--
-- Выдать право только на эту таблицу (имя учётной записи подставьте своё):
--   USE [z217499];
--   GRANT INSERT ON dbo.PartnerClicks TO [имя_учётной_записи];
--
-- ОТЛАДОЧНЫЕ СТРОКИ. Hit.ashx?debug=1 без параметров пишет строку с page_url
-- '/hit-debug' — это и есть проверка. Убрать их потом:
--   USE [z217499];
--   DELETE FROM dbo.PartnerClicks WHERE page_url = '/hit-debug';
--
-- ПОСМОТРЕТЬ, ЧТО НАКОПИЛОСЬ:
--   USE [z217499];
--   SELECT TOP 100 * FROM dbo.PartnerClicks ORDER BY clicked_at DESC;
--
--   -- клики по дням
--   SELECT CAST(clicked_at AS date) AS day, partner, COUNT(*) AS clicks
--   FROM dbo.PartnerClicks GROUP BY CAST(clicked_at AS date), partner
--   ORDER BY day DESC, clicks DESC;
--
--   -- страницы, которые приносят уходы
--   SELECT page_url, COUNT(*) AS clicks, MAX(clicked_at) AS last_click
--   FROM dbo.PartnerClicks GROUP BY page_url ORDER BY clicks DESC;
--
--   -- где на странице нажимают
--   SELECT place, partner, COUNT(*) AS clicks
--   FROM dbo.PartnerClicks GROUP BY place, partner ORDER BY clicks DESC;
--
-- ЗАЧЕМ ЭТО, если есть GA4 и Метрика. Те считают только тех, у кого выполнился
-- JavaScript и не сработал блокировщик, и главное — в них нет наших заказов. Эту
-- таблицу можно соединить с отчётом о заказах, который /stat уже забирает из API
-- Яндекс Путешествий, и получить конверсию "клик -> заказ" по страницам. Ни GA4, ни
-- Метрика этого не дадут.

USE [z217499];
GO

IF OBJECT_ID('dbo.PartnerClicks', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.PartnerClicks уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.PartnerClicks
    (
        -- Ключ: кликов будет много и только на вставку, поэтому обычный identity.
        click_id    bigint         IDENTITY(1,1) NOT NULL,

        -- Время в UTC, как и всё остальное время на сайте. SYSUTCDATETIME по умолчанию:
        -- так строка получит время, даже если обработчик его не передал.
        clicked_at  datetime2(0)   NOT NULL
                    CONSTRAINT DF_PartnerClicks_clicked_at DEFAULT (SYSUTCDATETIME()),

        -- Полный адрес страницы, с которой ушли, как его видел браузер. С именем узла:
        -- у сайта есть поддомены (kz.hotel24.ru), и без него строки не различить.
        -- 300 символов хватает с запасом: самый длинный адрес каталога с параметрами
        -- в логах около 90 символов. Обработчик обрезает по той же длине.
        page_url    nvarchar(300)  NOT NULL,

        -- Партнёр: ostrovok или travel_yandex. Вычисляется в footer.js
        -- (partnerOutboundGoal), там же, где цель Метрики и событие GA4.
        partner     varchar(32)    NULL,

        -- Место на странице: card, map_balloon, hotel_page, rasp_search.
        -- Отвечает на вопрос, какой блок реально приносит уходы.
        place       varchar(32)    NULL,

        -- Гостиница и её цена в том виде, в каком они были показаны. Нужны, чтобы
        -- понимать, по какой цене уходят, и чтобы сверяться с заказами.
        hotel_name  nvarchar(200)  NULL,
        hotel_price decimal(18, 2) NULL,
        currency    varchar(8)     NULL,

        -- Адрес и агент — чтобы потом отделить клики обходчиков. Храним именно для
        -- этого: мусор из таблицы можно будет удалить по адресу.
        client_ip   varchar(64)    NULL,
        user_agent  nvarchar(400)  NULL,

        CONSTRAINT PK_PartnerClicks PRIMARY KEY CLUSTERED (click_id)
    );

    -- По времени, от свежих к старым: так читаются все отчёты по периодам.
    CREATE NONCLUSTERED INDEX IX_PartnerClicks_clicked_at
        ON dbo.PartnerClicks (clicked_at DESC)
        INCLUDE (partner, place);

    -- По странице: "какие лендинги приносят уходы". Ключ 600 + 8 байт, под лимитом 900.
    CREATE NONCLUSTERED INDEX IX_PartnerClicks_page
        ON dbo.PartnerClicks (page_url, clicked_at);

    PRINT 'dbo.PartnerClicks создана';

END
