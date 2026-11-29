-- Процедура выдачи лендинга по фиду Островка: [bigdata].[dbo].[PartnerFeed].
--
-- ВНИМАНИЕ. Этот файл — полный и единственный актуальный текст процедуры. Правила выдачи,
-- которые в нём собраны (накатывать только его целиком, не отдельные fix_*-файлы):
--   * выдача отдаёт ВСЕ типы размещения, апартаменты в том числе;
--   * гостиницы без цены — в конец выдачи при любой сортировке;
--   * @currencyCode — необязательное ограничение выдачи одной валютой цены;
--   * @liveHidsCsv — необязательное ограничение выдачи гостиницами, у которых партнёр
--     отдал живую цену: объекты со старой ценой из выгрузки в выдачу не попадают;
--   * радиус растёт, пока не наберётся @targetCount гостиниц, попадающих в выдачу.
--
-- Старые fix_usp_OstrovokLandingHotelSearch_*.sql оставлены как история правок и НЕ годятся
-- для накатывания: их текст предшествует части этих правил, и накатывание любого из них
-- откатит всё, что появилось позже. Один раз это уже вышло боком — файл накатили после
-- fix_..._apartments_price_last.sql и потеряли правило о цене.
--
-- Зачем отдельная процедура, а не запрос из кода: у процедуры свой план в кэше, а батч,
-- который собирался строкой в VB, компилировался заново на каждый заход. На странице это
-- было видно прямо в диагностическом счётчике — 1890 мс на прогретом кэше приложения.
--
-- Аналог usp_LandingHotelSearch, тот же набор и порядок result set'ов, чтобы читающий код
-- был общим (см. HotelsDb.SearchOstrovokLandingHotelsPage):
--   1) доступные звёзды + счётчик;
--   2) доступные типы размещения + счётчик;
--   3) total_count с учётом выбранных фильтров;
--   4) страница выдачи;
--   5) доступные удобства + счётчик;
--   6) фактический радиус поиска.
--
-- Чем отличается от usp_LandingHotelSearch:
--   * радиус наращивается шагами так же, как в usp_LandingHotelSearch, но кандидаты
--     отбираются по geo_location через пространственный индекс, а не по bbox;
--   * оценок гостей в фиде нет вовсе (нет ни колонки рейтинга, ни числа отзывов), поэтому
--     параметра @minRating нет, а 'rating_desc' в @sortBy работает как сортировка по
--     расстоянию;
--   * координаты и расстояние берутся из geo_location (geography), а не из latitude/longitude:
--     так не нужно полагаться на тип этих колонок.
--
-- Три вещи, из-за которых запрос был медленным, и как они решены здесь:
--
--   1. images_json НЕ попадает в таблицу кандидатов. Это самый большой блоб в строке, а
--      кандидатов в радиусе бывают тысячи — SELECT INTO тащил их все в tempdb ради восьми
--      ссылок на двадцати строках страницы. Фото достаются в самом конце, джойном к
--      PartnerFeed по hid только для строк текущей страницы. Тот же вывод, что был сделан
--      для usp_LandingHotelSearch, см. fix_usp_LandingHotelSearch_first_image_only.sql.
--
--   2. fn_GetAccommodationTypeRu вызывается один раз на РАЗНЫЙ kind, а не на каждую строку.
--      Скалярная функция в списке выборки выполняется построчно и лишает план
--      параллелизма; разных kind в фиде десятки, строк — тысячи. Отсюда #kinds.
--
--   3. Радиус проверяется прямым вызовом geo_location.STDistance(@center) в WHERE —
--      только такое условие оптимизатор умеет подставить под пространственный индекс
--      (add_partnerfeed_indexes.sql). CROSS APPLY с тем же вызовом остался ради колонки
--      distance_km: метод считается дважды, но второй раз — уже для строк в радиусе.
--
-- Проверка наличия фото — по DATALENGTH, а не разбором OPENJSON и не через LEN: нужно
-- только отличить заполненный массив от NULL и от '[]', а и разбор JSON, и LEN ради этого
-- читали бы блоб целиком на каждой строке-кандидате.
--
-- Слаг города для адреса отеля на Островке процедура не считает: его подбирает сайт по
-- region_name из кэшированного справочника на страну (см.
-- HotelsDb.GetCitySlugsByNameForCountry). Раньше это был OUTER APPLY с TOP 1 по таблице
-- городов на каждую строку-кандидата, причём с COLLATE на самой колонке, то есть
-- несаргабельный поиск, повторённый тысячи раз.

USE [bigdata]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_OstrovokLandingHotelSearch]
    @centerLat     FLOAT,
    @centerLng     FLOAT,
    @maxRadiusKm   FLOAT,
    @countryCode   NVARCHAR(10),
    /* Сколько гостиниц достаточно, чтобы перестать расширять радиус. Как у
       usp_LandingHotelSearch, и значение то же — 80. */
    @targetCount   INT            = 80,
    @starsCsv      NVARCHAR(50)   = NULL,
    @typesCsv      NVARCHAR(MAX)  = NULL,
    @amenitiesCsv  NVARCHAR(MAX)  = NULL,
    @priceMin      DECIMAL(18, 2) = NULL,
    @priceMax      DECIMAL(18, 2) = NULL,
    /* Оставить в выдаче только гостиницы, у которых есть цена И она в этой валюте. NULL
       (по умолчанию) — не фильтровать вовсе, как было. Нужен Белоруссии: в выгрузке фида
       у части строк валюта не BYN, а показывать на белорусской странице цену в чужой
       валюте владелец не хочет; строки совсем без цены он там тоже видеть не хочет.

       Правило одно для всех стран Островка: BY — BYN, KZ — KZT, UZ — UZS и так далее
       (список в OstrovokApiClient.CountryCurrency, валюту подставляет
       Landing.aspx.vb/FeedCurrencyFilter).

       От пустой страницы защищает вызывающая сторона, а не процедура: есть страны, где
       цен в выгрузке нет вовсе (по Украине 8415 строк и ровно ноль с ценой — см.
       комментарий к ценам ниже), и фильтр оставил бы там пустой лендинг. Если с
       @currencyCode ничего не нашлось, Landing.aspx.vb повторяет запрос без него. */
    @currencyCode  NVARCHAR(10)   = NULL,
    /* Список hid через запятую — те гостиницы, на которые партнёр на нужные даты отдал
       живой тариф. Когда он задан, в выдаче остаются ТОЛЬКО они.

       Зачем. В выгрузке фида цена одна на гостиницу и без дат, а сама выгрузка разовая:
       все цены в ней одного возраста — возраста загрузки. Живая цена есть только у тех
       гостиниц, что партнёр продаёт на запрошенные сутки; у остальных на странице
       оставалась фидовая, то есть месяцами не менявшаяся. Владелец попросил таких
       объектов в выдаче не показывать вовсе.

       Фильтр стоит в наборе кандидатов, как и @currencyCode, а не при выводе страницы:
       только тогда счётчик "всего найдено", фасеты и пагинация считают то же, что видит
       человек. Фильтрация после пагинации дала бы короткую страницу и лживый счётчик.

       NULL (по умолчанию) — не фильтровать, выдача как была. Так уходит запрос, когда
       живого ответа в кэше ещё нет (первый посетитель), когда страницу собирает робот
       (живые цены роботам не запрашиваем — у API лимит частоты) и когда ключей
       партнёра нет вовсе. Пустую страницу это не даёт: в этих случаях выдача прежняя,
       на фидовых ценах. Список собирает Landing.aspx.vb/OstrovokLiveHidsCsv. */
    @liveHidsCsv   NVARCHAR(MAX)  = NULL,
    @sortBy        NVARCHAR(20)   = 'distance',
    @pageNumber    INT            = 1,
    @pageSize      INT            = 20
AS
BEGIN
    -- Без NOCOUNT каждый SELECT INTO и DROP TABLE отдаёт клиенту сообщение о числе строк,
    -- и читающий код, идущий по result set'ам через NextResult, может на них сбиться.
    SET NOCOUNT ON;

    IF @pageSize IS NULL OR @pageSize < 1 SET @pageSize = 20;
    IF @pageNumber IS NULL OR @pageNumber < 1 SET @pageNumber = 1;
    IF @sortBy IS NULL OR @sortBy = N'' SET @sortBy = N'distance';

    IF @targetCount IS NULL OR @targetCount < 1 SET @targetCount = 80;

    DECLARE @center          GEOGRAPHY = geography::Point(@centerLat, @centerLng, 4326);
    DECLARE @offset          INT       = (@pageNumber - 1) * @pageSize;

    /* ------------------------------------------------------------------
       Шаги радиуса — тот же приём и те же значения, что в
       usp_LandingHotelSearch (fix_usp_LandingHotelSearch_target_count_80.sql):
       0.5, 1, 3, 6, 12, 24, 48 км и сам потолок последним шагом. Потолок —
       меньшее из запрошенного радиуса и 100 км.

       Зачем: в плотном городе гостиниц в пределах километра уже больше, чем
       нужно странице, а поиск сразу по полному радиусу поднимает тысячи строк
       фида — и дальше по ним считаются фасеты и страница. Замер показывал
       25 тысяч обращений к таблице на один заход по Минску.

       При ЛЮБОМ выбранном фильтре шагов нет: сразу весь радиус одним запросом.
       Иначе цикл остановился бы, набрав @targetCount гостиниц в маленьком
       радиусе, и число страниц считалось бы по этой узкой выборке, хотя
       подходящих гостиниц дальше от центра больше. Та же причина и та же
       развилка, что в usp_LandingHotelSearch.
       ------------------------------------------------------------------ */
    DECLARE @stepRadiusCapKm     FLOAT = 100.0;
    DECLARE @effectiveMaxRadiusKm FLOAT =
        IIF(@maxRadiusKm < @stepRadiusCapKm, @maxRadiusKm, @stepRadiusCapKm);

    DECLARE @hasActiveFilter BIT = CASE
        WHEN NULLIF(LTRIM(RTRIM(@starsCsv)), N'') IS NOT NULL
          OR NULLIF(LTRIM(RTRIM(@typesCsv)), N'') IS NOT NULL
          OR NULLIF(LTRIM(RTRIM(@amenitiesCsv)), N'') IS NOT NULL
          OR @priceMin IS NOT NULL
          OR @priceMax IS NOT NULL
        THEN 1 ELSE 0 END;

    DECLARE @steps TABLE (radius_km FLOAT PRIMARY KEY);

    IF @hasActiveFilter = 1
    BEGIN
        INSERT INTO @steps (radius_km) VALUES (@effectiveMaxRadiusKm);
    END
    ELSE
    BEGIN
        INSERT INTO @steps (radius_km)
        SELECT DISTINCT v.radius_km
        FROM (VALUES (0.5), (1.0), (3.0), (6.0), (12.0), (24.0), (48.0), (@effectiveMaxRadiusKm)) AS v(radius_km)
        WHERE v.radius_km <= @effectiveMaxRadiusKm;
    END

    DECLARE @radiusKm       FLOAT = @effectiveMaxRadiusKm;
    DECLARE @radiusMeters   FLOAT;
    DECLARE @candidateCount INT   = 0;

    /* ------------------------------------------------------------------
       1. Кандидаты радиуса, шагами. Только скаляры: images_json сюда не берём.
       Типы колонок наследуются от источника (SELECT INTO с заведомо ложным
       условием создаёт пустую таблицу нужной формы) — объявлять их своими
       руками значило бы угадывать схему фида.

       Про DATALENGTH вместо LEN: images_json — блоб, и LEN обязана прочитать
       его целиком (ей нужно отбросить концевые пробелы), тогда как длину блоба
       сервер знает и без чтения значения. Смысл условия тот же: отличить
       заполненный массив от пустого '[]'. Четыре байта — это и есть '[]' в
       nvarchar; массив хотя бы с одной ссылкой длиннее в любой кодировке.

       Про расстояние: в условии стоит прямой вызов метода, а не d.[dist] из
       CROSS APPLY. Разница не косметическая — пространственный индекс
       (add_partnerfeed_indexes.sql) оптимизатор подставляет только под условие
       вида geo.STDistance(@point) <= @value. Метод из-за этого считается
       дважды, второй раз ради колонки distance_km, но уже только для строк,
       попавших в радиус.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#cand') IS NOT NULL DROP TABLE #cand;

    SELECT
        pf.[hid],
        pf.[id_slug],
        pf.[region_name],
        pf.[region_country_code],
        pf.[name],
        pf.[address],
        pf.[star_rating],
        pf.[kind],
        pf.[price],
        pf.[currency],
        pf.[check_in_time],
        pf.[check_out_time],
        pf.[serp_filters_json],
        pf.[geo_location].Lat        AS lat,
        pf.[geo_location].Long       AS lon,
        d.[dist] / 1000.0            AS distance_km
    INTO #cand
    FROM [bigdata].[dbo].[PartnerFeed] AS pf
    CROSS APPLY (SELECT pf.[geo_location].STDistance(@center) AS [dist]) AS d
    WHERE 1 = 0;

    /* Список hid с живой ценой — в таблицу с первичным ключом, один раз до цикла.
       Разбирать строку через STRING_SPLIT прямо в условии нельзя: условие проверяется
       на каждой строке фида и на каждом шаге радиуса, то есть разбор шёл бы заново
       миллионы раз.

       COLLATE DATABASE_DEFAULT — чтобы сравнение с pf.[hid] шло без явного COLLATE в
       условии: временная таблица иначе получила бы коллейшн tempdb, а он не обязан
       совпадать с коллейшном bigdata. NVARCHAR(100) с запасом: hid у партнёра —
       короткое число строкой ("10440902").

       Таблица создаётся всегда, даже когда фильтра нет: так в цикле не нужно ветвление,
       а условие с @liveHidsCsv IS NULL до неё и не доходит. */
    IF OBJECT_ID('tempdb..#liveHids') IS NOT NULL DROP TABLE #liveHids;

    CREATE TABLE #liveHids (
        [hid] NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY
    );

    IF @liveHidsCsv IS NOT NULL
    BEGIN
        INSERT INTO #liveHids ([hid])
        SELECT DISTINCT LTRIM(RTRIM(s.[value]))
        FROM STRING_SPLIT(@liveHidsCsv, ',') AS s
        WHERE LTRIM(RTRIM(s.[value])) <> N'';
    END

    WHILE EXISTS (SELECT 1 FROM @steps)
    BEGIN
        SELECT TOP (1) @radiusKm = [radius_km] FROM @steps ORDER BY [radius_km] ASC;
        DELETE FROM @steps WHERE [radius_km] = @radiusKm;

        SET @radiusMeters = @radiusKm * 1000.0;

        TRUNCATE TABLE #cand;

        INSERT INTO #cand
        SELECT
            pf.[hid],
            pf.[id_slug],
            pf.[region_name],
            pf.[region_country_code],
            pf.[name],
            pf.[address],
            pf.[star_rating],
            pf.[kind],
            pf.[price],
            pf.[currency],
            pf.[check_in_time],
            pf.[check_out_time],
            pf.[serp_filters_json],
            pf.[geo_location].Lat        AS lat,
            pf.[geo_location].Long       AS lon,
            d.[dist] / 1000.0            AS distance_km
        FROM [bigdata].[dbo].[PartnerFeed] AS pf
        CROSS APPLY (SELECT pf.[geo_location].STDistance(@center) AS [dist]) AS d
        WHERE pf.[region_country_code] = @countryCode
          AND pf.[geo_location] IS NOT NULL
          AND ISNULL(pf.[deleted], 0) = 0
          AND ISNULL(pf.[is_closed], 0) = 0
          /* Цены в кандидатах НЕ требуем. У целых стран её в выгрузке нет вовсе:
             по Украине 8415 строк и ровно ноль с ценой, и безусловное
             "pf.[price] IS NOT NULL" делало любой украинский лендинг пустым при
             полном фиде. Это то же правило, что уже действует у выдачи Яндекса
             (fix_usp_LandingHotelSearch_price_optional_abroad.sql): цена
             обязательна только в России, а эта процедура Россию не обслуживает
             вовсе — она работает лишь по странам из
             HotelsDb.OstrovokCountryIsoCodes.

             Карточка без цены ничего не ломает: строка цены выводится только
             когда цена есть, а на странице поиска цена и так приходит живой из
             API партнёра, а не из выгрузки. */
          /* Гостиница без цены проходит любой выбранный диапазон, а не
             отсекается им — так же, как в usp_LandingHotelSearch. Иначе фильтр
             цены выкашивал бы всю страну, у которой цен нет. */
          AND (@priceMin IS NULL OR pf.[price] IS NULL OR pf.[price] >= @priceMin)
          AND (@priceMax IS NULL OR pf.[price] IS NULL OR pf.[price] <= @priceMax)
          /* Валюта: см. @currencyCode. Когда он задан, в выдаче остаются только
             гостиницы с ценой в этой валюте — и строка с ценой в чужой валюте, и строка
             без цены вовсе уходят. Условие стоит здесь, в наборе кандидатов, а не при
             выводе страницы: тогда и счётчики, и фасеты, и пагинация считают то же, что
             человек видит. */
          AND (@currencyCode IS NULL
               OR (pf.[price] IS NOT NULL AND pf.[currency] = @currencyCode))
          /* Только гостиницы с живой ценой — см. @liveHidsCsv. Когда параметр не
             задан, условие снимается целиком и плана не меняет. */
          AND (@liveHidsCsv IS NULL
               OR EXISTS (SELECT 1 FROM #liveHids AS lh WHERE lh.[hid] = pf.[hid]))
          AND pf.[images_json] IS NOT NULL
          AND DATALENGTH(pf.[images_json]) > 4
          AND pf.[geo_location].STDistance(@center) <= @radiusMeters;

        /* Простой COUNT(*) по всем кандидатам: выдача больше не снимает с них ничего,
           поэтому "сколько нашли" и "сколько покажем" — это одно и то же число.

           Раньше здесь стоял подсчёт БЕЗ апартаментов, с подзапросом по разным kind. Он
           был нужен, пока выдача апартаменты прятала: на Минске в радиусе набиралось 168
           строк, цикл на них останавливался, дальше правило снимало 155, и посетитель
           видел 13 карточек вместо восьмидесяти. С отменой правила отпал и подсчёт —
           вместе с лишним обращением к fn_GetAccommodationTypeRu на каждом шаге цикла.

           Фильтров нет — иначе шаг был бы ровно один, — поэтому считать "сколько из
           найденных подходят под фильтр", как это делает usp_LandingHotelSearch, здесь не
           нужно: подходят все. */
        SELECT @candidateCount = COUNT(*) FROM #cand;

        IF @candidateCount >= @targetCount
            BREAK;
    END

    CREATE CLUSTERED INDEX [IX_cand_distance] ON #cand ([distance_km]);

    /* ------------------------------------------------------------------
       2. Русское название типа — по одному вызову функции на разный kind.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#kinds') IS NOT NULL DROP TABLE #kinds;

    SELECT
        k.[kind],
        ISNULL(
            NULLIF([z217499].[dbo].[fn_GetAccommodationTypeRu](LOWER(k.[kind]))
                       COLLATE SQL_Latin1_General_CP1_CI_AS, N''),
            k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS) AS type_hotel
    INTO #kinds
    FROM (SELECT DISTINCT c.[kind] FROM #cand AS c) AS k;

    /* ------------------------------------------------------------------
       Result set 1: доступные звёзды + счётчик.
       Фасеты считаются по кандидатам радиуса с учётом цены, но без учёта
       самих звёзд/типов/удобств — иначе счётчики скакали бы при каждом
       щелчке по чекбоксу (тот же замысел, что в
       fix_usp_LandingHotelSearch_stable_facets.sql).
       ------------------------------------------------------------------ */
    SELECT c.[star_rating] AS star_value, COUNT(*) AS hotel_count
    FROM #cand AS c
    WHERE c.[star_rating] IS NOT NULL AND c.[star_rating] > 0
    GROUP BY c.[star_rating]
    ORDER BY c.[star_rating];

    /* Result set 2: доступные типы + счётчик. */
    SELECT k.[type_hotel], COUNT(*) AS hotel_count
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE k.[type_hotel] IS NOT NULL AND LTRIM(RTRIM(k.[type_hotel])) <> N''
    GROUP BY k.[type_hotel]
    ORDER BY COUNT(*) DESC;

    /* Result set 3: total_count — уже с учётом выбранных фильтров.

       COLLATE с обеих сторон сравнения типа обязателен: type_hotel приходит из функции базы
       z217499, STRING_SPLIT — из bigdata, и без явной сортировки запрос падает конфликтом
       сортировок при ЛЮБОМ вызове, даже когда @typesCsv на самом деле NULL (сортировка
       проверяется при компиляции). */
    SELECT COUNT(*) AS total_count
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE (@starsCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsv, ',') s
              WHERE TRY_CAST(s.[value] AS INT) = c.[star_rating]))
      AND (@typesCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsv, ',') tp
              WHERE LOWER(tp.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS
                  = LOWER(k.[type_hotel]) COLLATE SQL_Latin1_General_CP1_CI_AS))
      /* Условия на тип размещения здесь больше нет: выдача отдаёт ВСЕ типы, апартаменты
         в том числе. Решение владельца.

         Что здесь стояло и почему убрано. Апартаменты не показывались, пока тип не выбран
         явно в фильтре, — страница считалась "про гостиницы". Теперь лендинги по фиду
         Островка показывают всё жильё, какое есть в радиусе, как это и делает страница
         живого поиска по тому же фиду.

         Фильтр "Тип размещения" от этого не изменился: выбранные типы по-прежнему
         отбираются условием @typesCsv выше, и выбрать одни апартаменты можно как раньше.
         Изменилось только умолчание — когда не выбрано ничего, не снимается ничего. */
      AND (@amenitiesCsv IS NULL OR NOT EXISTS (
              SELECT 1 FROM STRING_SPLIT(@amenitiesCsv, ',') req
              WHERE NOT EXISTS (
                  SELECT 1 FROM OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') a
                  WHERE LOWER(a.val) COLLATE SQL_Latin1_General_CP1_CI_AS
                      = LOWER(req.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS)));

    /* ------------------------------------------------------------------
       Result set 4: страница выдачи.
       Сначала отбирается сама страница (≤ @pageSize строк), и только потом
       к ней достаются фото: иначе разбор images_json пошёл бы по всем
       отфильтрованным строкам, а не по двадцати.
       ------------------------------------------------------------------ */
    IF OBJECT_ID('tempdb..#page') IS NOT NULL DROP TABLE #page;

    SELECT
        /* Гостиницы без цены — всегда в конце выдачи, какой бы ни была сортировка.
           Цена в карточке есть не у всех строк выгрузки, и вперемешку они съедали
           первый экран: человек листает страницу, а половина карточек без главного.

           Ключ стоит первым, поэтому действует и на сортировку по расстоянию (там
           такие строки раньше шли вперемешку), и на сортировку по цене — у неё была
           своя беда: SQL Server по умолчанию ставит NULL В НАЧАЛО, и "сначала
           дешёвые" показывало сперва те, у которых цены нет вовсе. */
        ROW_NUMBER() OVER (ORDER BY
            CASE WHEN c.[price] IS NULL THEN 1 ELSE 0 END ASC,
            CASE WHEN @sortBy = 'price_asc'   THEN c.[price]       END ASC,
            CASE WHEN @sortBy = 'price_desc'  THEN c.[price]       END DESC,
            CASE WHEN @sortBy = 'stars_desc'  THEN c.[star_rating] END DESC,
            c.[distance_km] ASC)                AS rn,
        c.[hid],
        c.[id_slug],
        c.[region_name],
        c.[region_country_code],
        c.[name],
        c.[address],
        c.[star_rating],
        k.[type_hotel],
        c.[price],
        c.[currency],
        c.[check_in_time],
        c.[check_out_time],
        c.[serp_filters_json],
        c.[lat],
        c.[lon],
        c.[distance_km]
    INTO #page
    FROM #cand AS c
    LEFT JOIN #kinds AS k
        ON k.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
         = c.[kind] COLLATE SQL_Latin1_General_CP1_CI_AS
    WHERE (@starsCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsv, ',') s
              WHERE TRY_CAST(s.[value] AS INT) = c.[star_rating]))
      AND (@typesCsv IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsv, ',') tp
              WHERE LOWER(tp.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS
                  = LOWER(k.[type_hotel]) COLLATE SQL_Latin1_General_CP1_CI_AS))
      /* Условия на тип размещения здесь больше нет: выдача отдаёт ВСЕ типы, апартаменты
         в том числе. Решение владельца.

         Что здесь стояло и почему убрано. Апартаменты не показывались, пока тип не выбран
         явно в фильтре, — страница считалась "про гостиницы". Теперь лендинги по фиду
         Островка показывают всё жильё, какое есть в радиусе, как это и делает страница
         живого поиска по тому же фиду.

         Фильтр "Тип размещения" от этого не изменился: выбранные типы по-прежнему
         отбираются условием @typesCsv выше, и выбрать одни апартаменты можно как раньше.
         Изменилось только умолчание — когда не выбрано ничего, не снимается ничего. */
      AND (@amenitiesCsv IS NULL OR NOT EXISTS (
              SELECT 1 FROM STRING_SPLIT(@amenitiesCsv, ',') req
              WHERE NOT EXISTS (
                  SELECT 1 FROM OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') a
                  WHERE LOWER(a.val) COLLATE SQL_Latin1_General_CP1_CI_AS
                      = LOWER(req.[value]) COLLATE SQL_Latin1_General_CP1_CI_AS)))
    ORDER BY rn
    OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;

    SELECT
        p.[hid],
        p.[id_slug],
        p.[region_name],
        p.[region_country_code],
        p.[name],
        p.[address],
        p.[star_rating],
        p.[type_hotel],
        p.[price],
        p.[currency],
        p.[check_in_time],
        p.[check_out_time],
        p.[serp_filters_json],
        p.[lat],
        p.[lon],
        p.[distance_km],
        imgs.[image_urls_top8]
    FROM #page AS p
    INNER JOIN [bigdata].[dbo].[PartnerFeed] AS pf ON pf.[hid] = p.[hid]
    OUTER APPLY (
        SELECT STRING_AGG(top8.[url], '||') AS image_urls_top8
        FROM (
            SELECT TOP (8) img.[value] AS [url]
            FROM OPENJSON(pf.[images_json]) AS img
            ORDER BY TRY_CAST(img.[key] AS INT)
        ) AS top8
    ) AS imgs
    ORDER BY p.[rn];

    /* Result set 5: доступные удобства + счётчик. */
    SELECT a.[val] AS amenity_key, COUNT(*) AS hotel_count
    FROM #cand AS c
    CROSS APPLY OPENJSON(c.[serp_filters_json]) WITH (val NVARCHAR(200) '$') AS a
    WHERE a.[val] IS NOT NULL AND a.[val] <> N''
    GROUP BY a.[val]
    ORDER BY COUNT(*) DESC;

    /* Result set 6: фактический радиус — тот шаг, на котором остановился цикл
       (или весь радиус, если шагов не было). Страница показывает его в тексте
       "найдено N гостиниц в радиусе X км". */
    SELECT CAST(@radiusKm AS FLOAT) AS effective_radius_km;

    DROP TABLE #page;
    DROP TABLE #kinds;
    DROP TABLE #cand;
    DROP TABLE #liveHids;
END
GO
