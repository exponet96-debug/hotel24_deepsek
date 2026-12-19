USE [z217499]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
/****** update_hotel_select (19.12.2026).

      Обновление цен гостиниц по районам городов-областных центров России.
      Для каждого района (area) запрашивает hotels/search Яндекс.Путешествий на
      даты @checkin → @checkout (завтра → послезавтра), разбирает ответ и
      обновляет hotels_ru.dbo.hotels_select (цену, дату, фото, название).
      Запрос к API и цикл страниц/диапазонов цены/радиуса — прямо здесь, без
      внешних процедур (было: css_check_output_loop → css_check_output).

      Токен Яндекс.Путешествий — в строке Authorization ниже: в репозитории
      плейсхолдер <YANDEX_OAUTH_TOKEN>, при накатке подставьте значение из
      css_check_output.
   ******/
CREATE OR ALTER PROCEDURE [dbo].[update_hotel_select]
AS
BEGIN
    SET NOCOUNT ON;
    SET TEXTSIZE -1;

    DECLARE @city_id INT;
    DECLARE @id BIGINT;
    DECLARE @yaid BIGINT;
    DECLARE @checkin VARCHAR(100) = CAST(FORMAT(DATEADD(DAY, 1, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100));
    DECLARE @checkout VARCHAR(100) = CAST(FORMAT(DATEADD(DAY, 2, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100));
    DECLARE @latitude VARCHAR(100);
    DECLARE @longitude VARCHAR(100);
    DECLARE @json_request VARCHAR(MAX);
    DECLARE @response VARCHAR(MAX);

    -- Временная таблица для накопления данных по городу
    DECLARE @table_ TABLE (
        hotel_id BIGINT,
        price INT,
        images VARCHAR(500),
        images_all VARCHAR(MAX),
        url_ VARCHAR(500),
        point GEOGRAPHY,
        latitude VARCHAR(200),
        longitude VARCHAR(200),
        hotel_name VARCHAR(500),
        stars VARCHAR(500),
        [address] VARCHAR(500),
        city VARCHAR(500),
        currency VARCHAR(50),
        type_hotel VARCHAR(100),
        meal_type VARCHAR(100),
        cancellation VARCHAR(500),
        date_ DATETIME
    );

    ---------------------------------------------------------------------------
    -- 1. Внешний цикл: города — областные центры России, у которых есть районы
    ---------------------------------------------------------------------------
    DECLARE contact_city CURSOR FOR
        SELECT city_id
        FROM city
        WHERE EXISTS (SELECT 1 FROM parts WHERE obl_center = city.city_id AND country = 162)
          AND EXISTS (SELECT 1 FROM area WHERE area.city_id = city.city_id)
        ORDER BY city_id DESC;

    OPEN contact_city;
    FETCH NEXT FROM contact_city INTO @city_id;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        -----------------------------------------------------------------------
        -- 2. Внутренний цикл: районы города (area)
        -----------------------------------------------------------------------
        DECLARE contact_cursor CURSOR FOR
            SELECT id FROM area WHERE city_id = @city_id;

        OPEN contact_cursor;
        FETCH NEXT FROM contact_cursor INTO @id;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            WAITFOR DELAY '00:00:00:050';

            SELECT @yaid = yaid FROM city WHERE city_id = @city_id;
            SELECT @latitude = lat, @longitude = lng FROM area WHERE id = @id;

            SET @json_request =
                '{"accomm_type":"camping|glamping|hotel|hostel|holiday-home|tourist-resort|sanatorium",' +
                '"checkinDate": "' + @checkin + '","checkoutDate":"' + @checkout + '",' +
                '"adults":"2","childrenAges":"","uid":"","page":"",' +
                '"latitude":"' + @latitude + '","longitude":"' + @longitude + '",' +
                '"location_":"Куйбышева в Екатеринбурге","yaid":"213","sort":"dest_asc",' +
                '"min_price":"100","max_price":"50000"}';

            -------------------------------------------------------------------
            -- Запрос hotels/search по району: страницы (page_token),
            -- диапазоны цены и расширение радиуса — до 15 итераций.
            -------------------------------------------------------------------
            DECLARE @cursor INT = 1;
            DECLARE @next_page_token VARCHAR(500) = '';
            DECLARE @radius INT = 2;

            DECLARE @mygeo GEOGRAPHY = geography::STGeomFromText(
                N'POINT(' + json_value(@json_request, '$.longitude') + ' ' +
                json_value(@json_request, '$.latitude') + ')', 4326);

            DECLARE @tabs TABLE (
                hotel_id BIGINT,
                dist FLOAT,
                price INT,
                hotel_name VARCHAR(500),
                guest_review VARCHAR(500),
                latitude VARCHAR(100),
                longitude VARCHAR(100),
                type_hotel VARCHAR(100),
                city VARCHAR(100),
                stars VARCHAR(100),
                images NVARCHAR(800),
                images_all VARCHAR(MAX),
                [address] VARCHAR(MAX),
                main_info VARCHAR(MAX),
                url_ NVARCHAR(MAX),
                point GEOGRAPHY,
                street_id INT,
                currency VARCHAR(20),
                rating VARCHAR(100),
                meal_type VARCHAR(100),
                total_review_count VARCHAR(100),
                cancellation VARCHAR(500),
                discount VARCHAR(500)
            );

            DELETE FROM @tabs;

            WHILE @cursor < 15
            BEGIN
                DECLARE @bbox VARCHAR(MAX);
                DECLARE @accomm_type VARCHAR(500) = '&accomm_type=' +
                    [dbo].[URLDecode](json_value(@json_request, '$.accomm_type')) + '&';
                -- stars в json_request этого цикла нет — параметр в URL не попадает
                DECLARE @stars NVARCHAR(500) = CASE
                    WHEN json_value(@json_request, '$.stars') IS NULL THEN ''
                    WHEN json_value(@json_request, '$.stars') = '-1' THEN ''
                    ELSE '&stars=' + json_value(@json_request, '$.stars') + '&'
                END;
                DECLARE @adult VARCHAR(20) = json_value(@json_request, '$.adults');
                DECLARE @chidrenages VARCHAR(100) = json_value(@json_request, '$.childrenAges');
                DECLARE @min_price VARCHAR(100) = json_value(@json_request, '$.min_price');
                DECLARE @max_price VARCHAR(100) = json_value(@json_request, '$.max_price');
                DECLARE @LastResultCode INT;
                DECLARE @Object INT;
                DECLARE @tvResponse TABLE (Response NVARCHAR(MAX));
                DECLARE @ResponseText VARCHAR(MAX) = '[]';
                DECLARE @order_by VARCHAR(100) = '&order_by=price-asc&';
                DECLARE @url NVARCHAR(800);

                DELETE FROM @tvResponse;

                SET @checkin = CASE WHEN json_value(@json_request, '$.checkinDate') = '-1'
                    THEN CAST(FORMAT(DATEADD(DAY, 1, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100))
                    ELSE json_value(@json_request, '$.checkinDate') END;
                SET @checkout = CASE WHEN json_value(@json_request, '$.checkoutDate') = '-1'
                    THEN CAST(FORMAT(DATEADD(DAY, 2, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100))
                    ELSE json_value(@json_request, '$.checkoutDate') END;

                SET @latitude = json_value(@json_request, '$.latitude');
                SET @longitude = json_value(@json_request, '$.longitude');

                IF @min_price = '0' SET @min_price = '1';

                SET @bbox = [dbo].[get_bbox_from_coordinate](@latitude, @longitude, @radius);

                -- цена в ответе — за всё проживание: умножаем на число ночей
                SET @max_price = CAST(CAST(@max_price AS INT) *
                    DATEDIFF(DAY, json_value(@json_request, '$.checkinDate'), json_value(@json_request, '$.checkoutDate'))
                    AS VARCHAR(100));
                SET @min_price = CAST(CAST(@min_price AS INT) *
                    DATEDIFF(DAY, json_value(@json_request, '$.checkinDate'), json_value(@json_request, '$.checkoutDate'))
                    AS VARCHAR(100));

                SET @bbox = 'bbox=' + REPLACE(REPLACE(REPLACE(@bbox, '],[', '~'), '[[', ''), ']]', '');

                SET @url =
                    'http://whitelabel-api.travel.yandex-net.ru/hotels/search/?' +
                    @bbox +
                    @accomm_type +
                    @stars +
                    @order_by +
                    '&geo_id=213&checkin_date=' + @checkin + '&children_ages=' + @chidrenages +
                    '&checkout_date=' + @checkout + '&adults=' + @adult +
                    '&page_limit=50&min_price=' + @min_price + '&max_price=' + @max_price +
                    '&images_limit=10&' + @next_page_token;

                EXEC sp_OACreate 'Msxml2.ServerXMLHTTP.6.0', @Object OUT;
                EXEC sp_OAMethod @Object, 'open', NULL, 'get', @url, 'false', NULL, NULL;
                EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'Authorization', 'OAuth <YANDEX_OAUTH_TOKEN>';
                EXEC sp_OAMethod @Object, 'send', NULL, '';
                INSERT INTO @tvResponse (Response)
                EXEC @LastResultCode = sp_OAGetProperty @Object, 'responseText';
                EXEC sp_OADestroy @Object;
                SELECT @ResponseText = Response FROM @tvResponse;

                SET @response = @ResponseText;

                -------------------------------------------------------------------
                -- Разбор ответа: отели → @tabs (без повторов по названию)
                -------------------------------------------------------------------
                IF ISJSON(@response) = 1
                BEGIN
                    IF CAST(json_value(@response, '$.next_page_token') AS INT) > 0
                       AND (SELECT COUNT(*) FROM OPENJSON(json_query(@response, '$.hotel_snippets'))) = 20
                    BEGIN
                        SET @next_page_token = '&page_token=' + json_value(@response, '$.next_page_token');
                    END

                    INSERT INTO @tabs (
                        hotel_id, dist, price, hotel_name, latitude, longitude, type_hotel, city,
                        stars, images, images_all, [address], url_, currency, rating, meal_type,
                        total_review_count, cancellation, discount
                    )
                    SELECT
                        json_value(s.value, '$.hotel_id'),
                        geography::STGeomFromText(
                            N'POINT(' + json_value(json_query(s.value, '$.location'), '$.lon') + ' ' +
                            json_value(json_query(s.value, '$.location'), '$.lat') + ')', 4326
                        ).STDistance(@mygeo),
                        json_value(s.value, '$.top_offers[0].price.value'),
                        REPLACE(json_value(s.value, '$.name'), '"', ''),
                        json_value(json_query(s.value, '$.location'), '$.lat'),
                        json_value(json_query(s.value, '$.location'), '$.lon'),
                        json_value(s.value, '$.accomm_type'),
                        json_value(json_query(json_query(s.value, '$.location'), '$.settlement'), '$.name'),
                        json_value(s.value, '$.stars'),
                        json_value(s.value, '$.images[0].url_template'),
                        json_query(s.value, '$.images'),
                        json_value(json_query(s.value, '$.location'), '$.address'),
                        json_value(s.value, '$.landing_url'),
                        json_value(s.value, '$.top_offers[0].price.currency'),
                        json_value(s.value, '$.rating'),
                        ISNULL(json_value(s.value, '$.top_offers[0].meal_type.name'), ''),
                        json_value(s.value, '$.total_review_count'),
                        CASE WHEN json_query(s.value, '$.top_offers[0].cancellation') IS NOT NULL
                             THEN json_query(s.value, '$.top_offers[0].cancellation') ELSE '' END,
                        CASE WHEN json_value(json_query(json_query(s.value, '$.top_offers[0]'), '$.discount'),
                                             '$.strikethrough_price') IS NOT NULL
                             THEN json_value(json_query(json_query(s.value, '$.top_offers[0]'), '$.discount'),
                                             '$.strikethrough_price')
                             ELSE NULL END
                    FROM OPENJSON(json_query(@response, '$.hotel_snippets')) AS s
                    WHERE json_value(s.value, '$.name') NOT IN (SELECT hotel_name FROM @tabs);
                END

                -------------------------------------------------------------------
                -- Диапазоны цены по номеру итерации
                -------------------------------------------------------------------
                IF @cursor <= 5
                BEGIN
                    SET @json_request = json_modify(@json_request, '$.max_price', '3000');
                    SET @json_request = json_modify(@json_request, '$.min_price', '100');
                END
                ELSE IF @cursor > 5 AND @cursor < 9
                BEGIN
                    SET @json_request = json_modify(@json_request, '$.max_price', '6000');
                    SET @json_request = json_modify(@json_request, '$.min_price', '3000');
                END
                ELSE IF @cursor >= 9
                BEGIN
                    SET @json_request = json_modify(@json_request, '$.max_price', '20000');
                    SET @json_request = json_modify(@json_request, '$.min_price', '6000');
                END

                -------------------------------------------------------------------
                -- Мало отелей — расширяем радиус и начинаем круг заново
                -- (2 → 4 → 5 → 6 → 7 → 50; на 50 круги больше не начинаются)
                IF @cursor = 9 AND (SELECT COUNT(*) FROM @tabs) < 50 AND @radius IN (2, 4, 5, 6, 7)
                BEGIN
                    SET @radius = CASE @radius
                        WHEN 2 THEN 4
                        WHEN 4 THEN 5
                        WHEN 5 THEN 6
                        WHEN 6 THEN 7
                        WHEN 7 THEN 50
                    END;
                    SET @cursor = 0;
                END

                SET @cursor = @cursor + 1;

                -- Достаточно отелей и они близко — выходим из цикла
                IF ((SELECT MIN(dist) FROM @tabs) < 2000 AND (SELECT COUNT(*) FROM @tabs) > 120 AND @radius = 2)
                OR ((SELECT MIN(dist) FROM @tabs) < 3000 AND (SELECT COUNT(*) FROM @tabs) > 120 AND @radius = 4)
                OR ((SELECT MIN(dist) FROM @tabs) < 4000 AND (SELECT COUNT(*) FROM @tabs) > 120 AND @radius = 6)
                OR ((SELECT MIN(dist) FROM @tabs) < 5000 AND (SELECT COUNT(*) FROM @tabs) > 120 AND @radius = 7)
                BEGIN
                    BREAK;
                END
            END

            SET @response = (
                SELECT hotel_id, dist, price, hotel_name, latitude, longitude, type_hotel, city,
                       stars, images, images_all, [address], url_, currency, rating, meal_type,
                       total_review_count, cancellation, discount
                FROM @tabs
                FOR JSON AUTO
            );

            -------------------------------------------------------------------
            -- Результаты района → @table_ (цена, фото, координаты, звёзды …)
            -------------------------------------------------------------------
            IF ISJSON(@response) = 1
            BEGIN
                INSERT INTO @table_ (hotel_id)
                SELECT json_value(s.value, '$.hotel_id')
                FROM OPENJSON(@response) AS s
                WHERE CAST(json_value(s.value, '$.hotel_id') AS BIGINT)
                      NOT IN (SELECT hotel_id FROM @table_);

                UPDATE tb_temp
                SET tb_temp.price = tb.price_new,
                    tb_temp.date_ = GETDATE(),
                    tb_temp.images = REPLACE(tb.images, '%s', 'L'),
                    tb_temp.images_all = tb.images_all,
                    tb_temp.url_ = tb.url_,
                    tb_temp.latitude = tb.latitude,
                    tb_temp.longitude = tb.longitude,
                    tb_temp.hotel_name = tb.hotel_name,
                    tb_temp.stars = tb.stars,
                    tb_temp.[address] = tb.[address],
                    tb_temp.city = tb.city,
                    tb_temp.point = geography::STGeomFromText(
                        N'POINT(' + CAST(tb.longitude AS VARCHAR(100)) + ' ' +
                        CAST(tb.latitude AS VARCHAR(100)) + ')', 4326),
                    tb_temp.currency = tb.currency,
                    tb_temp.type_hotel = tb.type_hotel,
                    tb_temp.meal_type = tb.meal_type,
                    tb_temp.cancellation = tb.cancellation
                FROM @table_ AS tb_temp
                INNER JOIN OPENJSON(@response)
                WITH (
                    hotel_id BIGINT '$.hotel_id',
                    price_new INT '$.price',
                    images VARCHAR(500) '$.images',
                    images_all VARCHAR(MAX) '$.images_all',
                    url_ VARCHAR(500) '$.url_',
                    latitude VARCHAR(200) '$.latitude',
                    longitude VARCHAR(200) '$.longitude',
                    hotel_name VARCHAR(500) '$.hotel_name',
                    stars VARCHAR(500) '$.stars',
                    [address] VARCHAR(500) '$.address',
                    city VARCHAR(500) '$.city',
                    currency VARCHAR(50) '$.currency',
                    type_hotel VARCHAR(100) '$.type_hotel',
                    meal_type VARCHAR(100) '$.meal_type',
                    cancellation VARCHAR(500) '$.cancellation'
                ) AS tb ON tb.hotel_id = tb_temp.hotel_id;
            END

            FETCH NEXT FROM contact_cursor INTO @id;
        END

        CLOSE contact_cursor;
        DEALLOCATE contact_cursor;

        -----------------------------------------------------------------------
        -- 3. Перенос из @table_ в основную таблицу hotels_select
        -----------------------------------------------------------------------
        INSERT INTO hotels_ru.dbo.hotels_select (yaid, hotel_id)
        SELECT @yaid, hotel_id
        FROM @table_
        WHERE hotel_id NOT IN (SELECT hotel_id FROM hotels_ru.dbo.hotels_select);

        UPDATE h
        SET h.price = t.price,
            h.date_ = GETDATE(),
            h.images = t.images,
            h.hotel_name = t.hotel_name
        FROM hotels_ru.dbo.hotels_select AS h
        INNER JOIN @table_ AS t ON h.hotel_id = t.hotel_id;

        DELETE FROM @table_;

        FETCH NEXT FROM contact_city INTO @city_id;
    END

    CLOSE contact_city;
    DEALLOCATE contact_city;
END
GO
