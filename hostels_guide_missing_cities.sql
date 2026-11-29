-- Областные центры России без готового гида «Хостелы в городе».
--
-- ЗАЧЕМ. Страница /{city2}/{city_id}/hostels пишется по первому заходу человека и
-- живёт в таблице готовых текстов. Пока текста нет, страница отдаёт заглушку и
-- noindex, в карту сайта /sitemap_hostels не попадает и ссылок на себя с лендинга
-- не получает. Этот запрос показывает, какие центры ещё не написаны.
--
-- ОТКУДА ЧТО ВЗЯТО (всё подтверждено кодом, ничего не выдумано):
--   * страна России — country_id 162, он задан явно в App_Code/HotelsCommon.vb
--     (RussiaCountryId), а не резолвится по имени или ISO;
--   * областной центр — parts.obl_center хранит city_id центра своего региона;
--     ровно так их выбирает главная страница (GetOblCenters);
--   * разряд текста — 'hostels', см. HostelsGuide.Kind;
--   * свежесть — 90 суток, см. RefreshDays в App_Code/HostelsGuide.vb. Строка
--     старше этого срока страницей НЕ считается годной: она перепишет текст на
--     следующем заходе, поэтому здесь такой город тоже считается «без текста».
--
-- КАК ПОЛЬЗОВАТЬСЯ. Открыть любой адрес из колонки page_url ДВА раза: первый заход
-- заказывает текст у модели (несколько секунд), второй показывает его уже от
-- сервера. После этого город уходит из этого списка, появляется в /sitemap_hostels
-- и получает ссылки с соседних гидов.

USE [z217499];
GO

DECLARE @kind      varchar(16) = 'hostels';
DECLARE @countryId int         = 162;  -- Россия, см. RussiaCountryId
DECLARE @freshDays int         = 90;   -- RefreshDays у гида по хостелам

-- Сами города. Отбор через IN, а не JOIN: если у двух регионов вдруг записан один
-- и тот же obl_center, join вернул бы город дважды, а список должен быть списком.
SELECT
    c.[city_id],
    c.[city]                AS city_name,
    r.[part]                AS region_name,
    'https://www.hotel24.ru/' + ISNULL(NULLIF(LTRIM(RTRIM(c.[city2])), N''), N'-')
        + '/' + CAST(c.[city_id] AS varchar(12)) + '/hostels' AS page_url
FROM [z217499].[dbo].[city] AS c
OUTER APPLY (
    -- Название региона — для глаза. TOP 1 по той же причине, по которой отбор
    -- идёт через IN: на один центр теоретически может найтись несколько записей.
    SELECT TOP (1) p.[part]
    FROM [z217499].[dbo].[parts] AS p
    WHERE p.[obl_center] = c.[city_id]
      AND p.[country] = @countryId
    ORDER BY p.[id]
) AS r
WHERE c.[city_id] IN (
        SELECT p.[obl_center]
        FROM [z217499].[dbo].[parts] AS p
        WHERE p.[country] = @countryId
          AND p.[obl_center] IS NOT NULL
      )
  AND NOT EXISTS (
        SELECT 1
        FROM [z217499].[dbo].[PlaceGuides] AS g
        WHERE g.[kind] = @kind
          AND g.[place_id] = c.[city_id]
          AND g.[created_at] >= DATEADD(DAY, -@freshDays, SYSUTCDATETIME())
      )
ORDER BY c.[city];
GO

-- Сводка одной строкой: сколько центров всего, у скольких текст есть, скольких не
-- хватает. Удобно, чтобы видеть движение, не считая строки глазами.
DECLARE @kind      varchar(16) = 'hostels';
DECLARE @countryId int         = 162;
DECLARE @freshDays int         = 90;

SELECT
    COUNT(*) AS centers_total,
    SUM(CASE WHEN EXISTS (
            SELECT 1
            FROM [z217499].[dbo].[PlaceGuides] AS g
            WHERE g.[kind] = @kind
              AND g.[place_id] = c.[city_id]
              AND g.[created_at] >= DATEADD(DAY, -@freshDays, SYSUTCDATETIME())
        ) THEN 1 ELSE 0 END) AS with_guide,
    SUM(CASE WHEN EXISTS (
            SELECT 1
            FROM [z217499].[dbo].[PlaceGuides] AS g
            WHERE g.[kind] = @kind
              AND g.[place_id] = c.[city_id]
              AND g.[created_at] >= DATEADD(DAY, -@freshDays, SYSUTCDATETIME())
        ) THEN 0 ELSE 1 END) AS without_guide
FROM [z217499].[dbo].[city] AS c
WHERE c.[city_id] IN (
        SELECT p.[obl_center]
        FROM [z217499].[dbo].[parts] AS p
        WHERE p.[country] = @countryId
          AND p.[obl_center] IS NOT NULL
      );
GO

-- Для других гидов — тот же запрос, достаточно поменять разряд в @kind:
--   'weekend'  — «Чем заняться в выходные», свежесть 180 суток;
--   'business' — деловые площадки, свежесть 90 суток.
