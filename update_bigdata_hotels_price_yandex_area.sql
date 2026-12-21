USE [bigdata]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
/****** update_hotels_price_yandex_area (21.12.2026).

      Обновляет цены в bigdata.dbo.Hotels по данным Яндекс.Путешествий (hotels/search).

      Как работает. Перебирает районы (z217499.dbo.area) городов России (city.country = 162):
      для каждого района берёт его lat/lng, строит bbox функцией
      z217499.dbo.get_bbox_from_coordinate(lat, lng, @radius) и запрашивает
      hotels/search по этому bbox. Из ответа (hotel_snippets) берутся hotel_id и
      цена top_offers[0].price.value — ею обновляются bigdata.dbo.Hotels:
      price, currency и price_updated_at = GETDATE().

      Даты — завтра → послезавтра (одна ночь), поэтому цена в ответе — за эту ночь
      и кладётся в Hotels.price как есть.

      Страницы: next_page_token, до @maxPages страниц на один район (page_limit=50).
      Районы без координат и с нулевыми координатами пропускаются.

      Параметры:
        @cityId   — NULL: все города России; иначе только этот город (для проверки).
        @radius   — радиус bbox в милях (get_bbox_from_coordinate умножает на 1609.344 м).
                    По умолчанию 2.
        @maxPages — максимум страниц на один район. По умолчанию 5.

      Токен Яндекс.Путешествий — в строке Authorization ниже: в репозитории
      плейсхолдер <YANDEX_OAUTH_TOKEN>, при накатке подставьте значение из
      css_check_output. Нужны включённые Ole Automation Procedures (sp_OACreate).

      Пример запуска:
        EXEC [bigdata].[dbo].[update_hotels_price_yandex_area];             -- все города России
        EXEC [bigdata].[dbo].[update_hotels_price_yandex_area] @cityId = 1; -- только Москва
   ******/
CREATE OR ALTER PROCEDURE [dbo].[update_hotels_price_yandex_area]
    @cityId INT = NULL,
    @radius DECIMAL(7, 2) = 2,
    @maxPages INT = 5
AS
BEGIN
    SET NOCOUNT ON;
    SET TEXTSIZE -1;

    DECLARE @checkin VARCHAR(10) = CONVERT(VARCHAR(10), DATEADD(DAY, 1, CAST(GETDATE() AS DATE)), 23);
    DECLARE @checkout VARCHAR(10) = CONVERT(VARCHAR(10), DATEADD(DAY, 2, CAST(GETDATE() AS DATE)), 23);

    DECLARE @areaId INT;
    DECLARE @city_id INT;
    DECLARE @lat DECIMAL(20, 13);
    DECLARE @lng DECIMAL(20, 13);

    DECLARE cur_area CURSOR LOCAL FAST_FORWARD FOR
        SELECT a.id, a.city_id, a.lat, a.lng
        FROM z217499.dbo.area AS a
        INNER JOIN z217499.dbo.city AS c ON c.city_id = a.city_id
        WHERE a.lat IS NOT NULL AND a.lng IS NOT NULL
          AND a.lat <> 0 AND a.lng <> 0
          AND c.country = 162
          AND (@cityId IS NULL OR a.city_id = @cityId)
        ORDER BY a.city_id, a.id;

    OPEN cur_area;
    FETCH NEXT FROM cur_area INTO @areaId, @city_id, @lat, @lng;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        BEGIN TRY
            DECLARE @bbox VARCHAR(MAX) = z217499.dbo.get_bbox_from_coordinate(@lat, @lng, @radius);
            SET @bbox = 'bbox=' + REPLACE(REPLACE(REPLACE(@bbox, '],[', '~'), '[[', ''), ']]', '');

            DECLARE @pageToken VARCHAR(500) = '';
            DECLARE @page INT = 1;

            WHILE @page <= @maxPages
            BEGIN
                DECLARE @url NVARCHAR(1000) =
                    'http://whitelabel-api.travel.yandex-net.ru/hotels/search/?' +
                    @bbox +
                    '&checkin_date=' + @checkin +
                    '&checkout_date=' + @checkout +
                    '&adults=2&children_ages=' +
                    '&geo_id=213' +
                    '&order_by=price-asc' +
                    '&page_limit=50&images_limit=1' +
                    @pageToken;

                DECLARE @Object INT;
                DECLARE @response NVARCHAR(MAX);
                DECLARE @tvResponse TABLE (Response NVARCHAR(MAX));

                DELETE FROM @tvResponse;

                EXEC sp_OACreate 'Msxml2.ServerXMLHTTP.6.0', @Object OUT;
                EXEC sp_OAMethod @Object, 'open', NULL, 'get', @url, 'false', NULL, NULL;
                EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'Authorization', 'OAuth <YANDEX_OAUTH_TOKEN>';
                EXEC sp_OAMethod @Object, 'send', NULL, '';
                INSERT INTO @tvResponse (Response)
                EXEC sp_OAGetProperty @Object, 'responseText';
                EXEC sp_OADestroy @Object;

                SELECT @response = Response FROM @tvResponse;

                IF ISJSON(@response) <> 1 BREAK;

                UPDATE h
                SET h.price = j.price,
                    h.currency = LEFT(j.currency, 3),
                    h.price_updated_at = GETDATE()
                FROM [bigdata].[dbo].[Hotels] AS h
                INNER JOIN (
                    SELECT TRY_CAST(json_value(s.value, '$.hotel_id') AS BIGINT) AS hotel_id,
                           TRY_CAST(json_value(s.value, '$.top_offers[0].price.value') AS DECIMAL(10, 2)) AS price,
                           json_value(s.value, '$.top_offers[0].price.currency') AS currency
                    FROM OPENJSON(json_query(@response, '$.hotel_snippets')) AS s
                ) AS j ON j.hotel_id = h.hotel_id
                WHERE j.price IS NOT NULL;

                SET @pageToken = ISNULL(json_value(@response, '$.next_page_token'), '');
                IF @pageToken = '' BREAK;
                SET @pageToken = '&page_token=' + @pageToken;
                SET @page += 1;
            END
        END TRY
        BEGIN CATCH
            PRINT 'area_id=' + CAST(@areaId AS VARCHAR(12)) + ', city_id=' + CAST(@city_id AS VARCHAR(12)) +
                  ': ' + ERROR_MESSAGE();
        END CATCH

        WAITFOR DELAY '00:00:00:050';
        FETCH NEXT FROM cur_area INTO @areaId, @city_id, @lat, @lng;
    END

    CLOSE cur_area;
    DEALLOCATE cur_area;
END
GO
