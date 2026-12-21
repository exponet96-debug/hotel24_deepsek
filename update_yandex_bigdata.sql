USE [z217499]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
/****** update_yandex_bigdata (21.12.2026).

      Обновляет цены в bigdata.dbo.Hotels через Яндекс.Путешествия
      (whitelabel.travel.yandex-net.ru/hotels/top_offers): берёт российские гостиницы
      по 100 id (страницами по @page), запрашивает top_offers на даты сегодня →
      завтра, 1 взрослый, и пишет price / currency / price_updated_at.

      ИЗМЕНЕНИЕ 21.12.2026: процедура больше НЕ трогает города — областные центры
      России (z217499.dbo.parts.obl_center, country = 162; всего 84 города: Москва,
      Санкт-Петербург, Казань, …). Их обновляет процедура
      [bigdata].[dbo].[update_hotels_price_deepseek] (обход по районам area).

      Как отбираются «не областные центры»: по h.locality_ru — названию города
      гостиницы (колонка bigdata.dbo.Hotels, заполнена из addresses_json, см.
      add_hotels_locality_ru.sql). Гостиница остаётся в обходе, если для её
      locality_ru НЕТ города-областного центра:

          NOT EXISTS (SELECT 1
                      FROM z217499.dbo.city c
                      INNER JOIN z217499.dbo.parts p ON p.obl_center = c.city_id
                      WHERE p.country = 162 AND c.city = h.locality_ru)

      Тот же фильтр — и в подсчёте @total_pages, и в выборке страницы.
      Было: 83 422 российские гостиницы → 835 страниц; стало 53 528 → 536 страниц.

      Побочно исправлено: @url был NVARCHAR(800) — 100 id (в среднем по 10 цифр)
      + параметры это ~1200 символов, строка обрезалась и часть hotel_ids терялась.
      Теперь @url NVARCHAR(MAX).

      Токен Яндекс.Путешествий — в строке Authorization: в репозитории плейсхолдер
      <YANDEX_OAUTH_TOKEN>, при накатке подставьте значение из css_check_output.

      Пример запуска: EXEC [z217499].[dbo].[update_yandex_bigdata];
   ******/
ALTER PROCEDURE [dbo].[update_yandex_bigdata]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @page INT = 1;
    DECLARE @total_pages INT;
    DECLARE @hotel_ids VARCHAR(MAX);
    DECLARE @url NVARCHAR(MAX);
    DECLARE @Object INT;
    DECLARE @LastResultCode INT;
    DECLARE @ResponseText VARCHAR(MAX);
    DECLARE @tvResponse TABLE (Response NVARCHAR(MAX));

    -- Страниц — только по гостиницам, которые НЕ в городах-областных центрах.
    SELECT @total_pages = CEILING(COUNT(*) / 100.0)
    FROM bigdata.dbo.Hotels AS h
    WHERE h.country_code IN ('RU')
      AND NOT EXISTS (
          SELECT 1
          FROM z217499.dbo.city AS c
          INNER JOIN z217499.dbo.parts AS p ON p.obl_center = c.city_id
          WHERE p.country = 162
            AND c.city = h.locality_ru
      );

    WHILE @page <= @total_pages
    BEGIN
        ;WITH PagedHotels AS (
            SELECT h.hotel_id
            FROM bigdata.dbo.Hotels AS h
            WHERE h.country_code IN ('RU')
              AND NOT EXISTS (
                  SELECT 1
                  FROM z217499.dbo.city AS c
                  INNER JOIN z217499.dbo.parts AS p ON p.obl_center = c.city_id
                  WHERE p.country = 162
                    AND c.city = h.locality_ru
              )
            ORDER BY h.hotel_id
            OFFSET ((@page - 1) * 100) ROWS
            FETCH NEXT 100 ROWS ONLY
        )
        SELECT @hotel_ids = STRING_AGG(CAST(hotel_id AS varchar(max)), ',')
        FROM PagedHotels;

        IF @hotel_ids IS NULL
        BEGIN
            SET @page = @page + 1;
            CONTINUE;
        END

        SET @url =
            'https://whitelabel.travel.yandex-net.ru/hotels/top_offers?checkin_date=' +
            CAST(FORMAT(DATEADD(DAY, 0, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100)) +
            '&checkout_date=' +
            CAST(FORMAT(DATEADD(DAY, 1, GETDATE()), 'yyyy-MM-dd') AS VARCHAR(100)) +
            '&adults=1&children_ages=&hotel_ids=' + @hotel_ids;

        BEGIN TRY
            EXEC sp_OACreate 'Msxml2.ServerXMLHTTP.6.0', @Object OUT;
            EXEC sp_OAMethod @Object, 'open', NULL, 'get', @url, 'false', NULL, NULL;
            EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'Authorization', 'OAuth <YANDEX_OAUTH_TOKEN>';
            EXEC sp_OAMethod @Object, 'send', NULL, '';

            DELETE FROM @tvResponse;
            INSERT INTO @tvResponse (Response)
            EXEC @LastResultCode = sp_OAGetProperty @Object, 'responseText';

            SELECT @ResponseText = Response FROM @tvResponse;

            -- обновляем цены отелей этой страницы
            UPDATE h
            SET h.price = o.price_value,
                h.currency = o.currency,
                h.price_updated_at = GETDATE()
            FROM bigdata.dbo.Hotels AS h
            JOIN OPENJSON(@ResponseText, '$.top_offers')
                WITH (
                    hotel_id NVARCHAR(50) '$.hotel_id',
                    price_value DECIMAL(10, 2) '$.price.value',
                    currency VARCHAR(3) '$.price.currency'
                ) AS o ON h.hotel_id = CAST(o.hotel_id AS BIGINT);

            PRINT 'Страница ' + CAST(@page AS varchar(10)) + ' из ' + CAST(@total_pages AS varchar(10)) +
                  ' — обновлено строк: ' + CAST(@@ROWCOUNT AS varchar(10));

            EXEC sp_OADestroy @Object;
        END TRY
        BEGIN CATCH
            IF @Object IS NOT NULL EXEC sp_OADestroy @Object;
            PRINT 'Ошибка на странице ' + CAST(@page AS varchar(10)) + ': ' + ERROR_MESSAGE();
        END CATCH

        WAITFOR DELAY '00:00:00.100';

        SET @page = @page + 1;
    END;
END
GO
