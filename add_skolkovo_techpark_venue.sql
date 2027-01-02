-- 01.01.2027: Технопарк «Сколково» — полноценная деловая площадка Москвы.
--
-- В справочнике экспоцентров его не было: старый гид упоминал Сколково только
-- текстом, без координат и без своей POI-страницы. Добавляем запись в expocenter,
-- чтобы у технопарка появился обычный лендинг /moskva/1/expo/skolkovo/{id}
-- (Landing.aspx, geo=expo) и он попал в новый хаб /moskva/1/business.
--
-- Координаты — Технопарк Сколково, Большой бульвар, 42, стр. 1:
-- 55.692318, 37.347485 (адрес и координаты здания, Яндекс.Карты).
-- Город в справочнике — Москва (city=1): это московский деловой хаб; сама площадка
-- находится в Инновационном центре «Сколково» южнее МКАД, что честно считает
-- географический радиус отелей от её координат, а не от центра Москвы.
--
-- Скрипт идемпотентный: повторный запуск ничего не дублирует.
USE [z217499];
GO

IF NOT EXISTS
(
    SELECT 1
    FROM [z217499].[dbo].[expocenter]
    WHERE [city] = 1
      AND ([expocenter_translit] = 'skolkovo' OR [expocenter_translit3] = N'skolkovo')
)
BEGIN
    INSERT INTO [z217499].[dbo].[expocenter]
    (
        [expocenter_name],
        [expocenter_name3],
        [expocenter_translit],
        [expocenter_translit3],
        [city],
        [lat],
        [lng],
        [expocenter_adres],
        [expo_pred],
        [expocenter_des]
    )
    VALUES
    (
        'Технопарк Сколково',
        N'Технопарк Сколково',
        'skolkovo',
        N'skolkovo',
        1,
        '55.692318',
        '37.347485',
        N'Москва, территория инновационного центра «Сколково», Большой бульвар, 42, стр. 1',
        'Технопарком Сколково',
        N'Технопарк Сколково — конгресс-центр и деловые площадки инновационного центра.'
    );
END
GO

SELECT [expocenter_id], [expocenter_name], [expocenter_translit], [city], [lat], [lng]
FROM [z217499].[dbo].[expocenter]
WHERE [city] = 1 AND ([expocenter_translit] = 'skolkovo' OR [expocenter_translit3] = N'skolkovo');
GO
