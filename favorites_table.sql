-- Избранное посетителя: одна сохранённая карточка = одна строка.
--
-- КУДА НАКАТЫВАТЬ: в базу z217499, она же указана в USE ниже — там же лежат
-- PartnerClicks, MailRequests, PlaceGuides и AspNetUsers.
--
-- ЗАЧЕМ. До учётных записей избранное жило только в localStorage браузера (ключ
-- hotel24_wishlist, см. wishlist.js) и пропадало вместе с браузером, а на телефоне
-- человека его не было вовсе. Страница регистрации обещает обратное: "чтобы избранное
-- и прошлые поиски оставались с вами на любом устройстве". Эта таблица и есть то
-- обещание.
--
-- КАК ЭТО РАБОТАЕТ. Браузер остаётся главным для скорости: сердечко закрашивается
-- мгновенно, из localStorage, не дожидаясь сети. Сервер — зеркало: вошедшему
-- посетителю wishlist.js один раз за сеанс сливает оба списка (/favorites.ashx,
-- action=merge) и дальше шлёт каждое изменение. Не вошёл — всё как раньше, ни одного
-- запроса к серверу.
--
-- ПРО КЛЮЧ КАРТОЧКИ. id карточки на сайте — это партнёрская ссылка (data-map-url),
-- и она бывает длиннее, чем влезает в ключ указателя (900 байт). Поэтому уникальность
-- держится не на самой ссылке, а на её отпечатке SHA-256 (item_hash, 32 байта): так
-- ключ указателя остаётся коротким при любой длине ссылки. Сама ссылка лежит рядом,
-- в item_key, и нужна только чтобы вернуть её браузеру.
--
-- ПРАВА. Приложению нужны SELECT, INSERT и DELETE на эту таблицу:
--   USE [z217499];
--   GRANT SELECT, INSERT, DELETE ON dbo.Favorites TO [имя_учётной_записи];
--
-- ПОСМОТРЕТЬ, ЧТО НАКОПИЛОСЬ:
--   SELECT TOP 100 * FROM dbo.Favorites ORDER BY added_at DESC;
--
--   -- сколько у кого сохранено
--   SELECT u.Email, COUNT(*) AS saved
--   FROM dbo.Favorites f JOIN dbo.AspNetUsers u ON u.Id = f.account_id
--   GROUP BY u.Email ORDER BY saved DESC;

USE [z217499];
GO

IF OBJECT_ID('dbo.Favorites', 'U') IS NOT NULL
BEGIN
    PRINT 'dbo.Favorites уже есть, создание пропущено';
END
ELSE
BEGIN

    CREATE TABLE dbo.Favorites
    (
        favorite_id bigint          IDENTITY(1,1) NOT NULL,

        -- Чей это список. Тип тот же, что у Id в dbo.AspNetUsers (nvarchar(450) в
        -- стандартной схеме Identity), но длина взята с запасом поменьше: там лежит
        -- Guid строкой, 36 знаков. Внешнего ключа на AspNetUsers намеренно нет:
        -- таблицу учётных записей создавали не мы, и навешивать на неё свои связи
        -- значило бы мешать удалять записи тому, кто её сделал.
        account_id  nvarchar(128)   NOT NULL,

        -- Отпечаток ключа карточки — по нему и только по нему ищется повтор.
        item_hash   binary(32)      NOT NULL,

        -- Сам ключ карточки: партнёрская ссылка, как её видит wishlist.js.
        item_key    nvarchar(1000)  NOT NULL,

        added_at    datetime2(0)    NOT NULL
                    CONSTRAINT DF_Favorites_added_at DEFAULT (SYSUTCDATETIME()),

        -- Что показывать в списке. Всё это уже собрано браузером из карточки, своего
        -- запроса к гостиницам не требуется: цена хранится СТРОКОЙ ("от 3 500 ₽"),
        -- ровно в том виде, в каком её видел человек, когда нажимал сердечко.
        hotel_name  nvarchar(200)   NULL,
        price_text  nvarchar(64)    NULL,
        image_url   nvarchar(500)   NULL,
        link_url    nvarchar(1000)  NULL,

        CONSTRAINT PK_Favorites PRIMARY KEY CLUSTERED (favorite_id)
    );

    -- Один и тот же отель у одного человека — одна строка. Ключ 128*2 + 32 = 288 байт,
    -- значит в лимит указателя (900) он влезает при любой длине самой ссылки.
    CREATE UNIQUE NONCLUSTERED INDEX UX_Favorites_item
        ON dbo.Favorites (account_id, item_hash);

    -- Список кабинета: свежие сверху.
    CREATE NONCLUSTERED INDEX IX_Favorites_account_added
        ON dbo.Favorites (account_id, added_at DESC);

    PRINT 'dbo.Favorites создана';

END
