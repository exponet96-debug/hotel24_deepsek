-- Заполнение types_json у гостиниц, перенесённых из hotels_ru.dbo.hotels_select.
--
-- Что было не так. Скрипт переноса брал код типа жилья из словаря, снятого с уже
-- заполненных строк Hotels: код -> русское название через
-- [z217499].[dbo].[fn_GetAccommodationTypeRu]. Сопоставление шло по названию, и
-- совпали только 7 из 15: самое массовое "Гостиница" не совпало ни с чем, потому
-- что функция переводит 'hotel' как "Отель". Итог — тип распознан у 3946 гостиниц
-- из 69714.
--
-- Теперь соответствия заданы явно, по тексту самой функции (в ней 24 кода).
-- Точные совпадения названий не трогаем, остальное расписано ниже с основанием.
--
-- Правка идёт порциями по 2000 строк, каждая в своей короткой транзакции: по Hotels
-- круглосуточно ходят задания агента.

SET XACT_ABORT ON;

/* ---------------------------------------------------------------------------
   1. Таблица соответствий
   ---------------------------------------------------------------------------
   Колонка объявлена с явной сортировкой: иначе сравнение временной таблицы
   (сортировка tempdb) с колонкой источника падает на конфликте сортировок.     */

IF OBJECT_ID('tempdb..#type_fix') IS NOT NULL DROP TABLE #type_fix;

CREATE TABLE #type_fix (
    ru_name NVARCHAR(100) COLLATE Cyrillic_General_CI_AS NOT NULL PRIMARY KEY,
    code    NVARCHAR(50)  NOT NULL,
    osnovanie NVARCHAR(200) NOT NULL
);

INSERT INTO #type_fix (ru_name, code, osnovanie) VALUES
    -- Точные совпадения с переводом функции
    (N'Глэмпинг',        'glamping',      N'точное совпадение названия'),
    (N'Гостевой дом',    'guest-house',   N'точное; в функции есть и guesthouse с тем же переводом, берём код, который уже встречается в данных'),
    (N'Дом отдыха',      'holiday-home',  N'точное совпадение названия'),
    (N'Кемпинг',         'camping',       N'точное совпадение названия'),
    (N'Отдых на ферме',  'farm-holiday',  N'точное совпадение названия'),
    (N'Санаторий',       'sanatorium',    N'точное совпадение названия'),
    (N'Хостел',          'hostel',        N'точное совпадение названия'),

    -- Тот же тип, другое слово
    (N'Гостиница',       'hotel',         N'функция переводит hotel как "Отель" — это тот же тип'),
    (N'Апартаменты',     'apartment',     N'функция переводит apartment как "Апартаменты"'),
    (N'Иное жильё',      'other-accomodation', N'функция переводит other-accomodation как "Другое размещение"'),

    -- Ниже — трактовка, точного кода в функции нет
    (N'Квартира',        'apartment',     N'своего кода нет; квартира и апартаменты — одно и то же размещение'),
    (N'Таунхаус',        'cottages_and_houses', N'своего кода нет; ближайшее — "Коттеджи и дома"'),
    (N'Загородный дом',  'cottages_and_houses', N'ближайшее по смыслу — "Коттеджи и дома"'),
    (N'Турбаза',         'tourist-resort', N'ближайшее по смыслу — "Туристический курорт"'),
    (N'Жильё посуточно', 'other-accomodation', N'своего кода нет, тип размытый — в "Другое размещение"');

SELECT ru_name, code, osnovanie FROM #type_fix ORDER BY ru_name;

/* ---------------------------------------------------------------------------
   2. Тип каждой гостиницы из источника (по одной строке на hotel_id)
   --------------------------------------------------------------------------- */

IF OBJECT_ID('tempdb..#hotel_type') IS NOT NULL DROP TABLE #hotel_type;

SELECT t.hotel_id, t.type_hotel
INTO #hotel_type
FROM (
    SELECT TRY_CAST(s.hotel_id AS BIGINT) AS hotel_id,
           LTRIM(RTRIM(s.type_hotel)) COLLATE Cyrillic_General_CI_AS AS type_hotel,
           ROW_NUMBER() OVER (
               PARTITION BY TRY_CAST(s.hotel_id AS BIGINT)
               -- строки с пустым типом уводим в конец: у одной гостиницы в источнике
               -- несколько строк, и нужна та, где тип заполнен
               ORDER BY CASE WHEN NULLIF(LTRIM(RTRIM(s.type_hotel)), '') IS NULL
                             THEN 1 ELSE 0 END) AS rn
    FROM [hotels_ru].[dbo].[hotels_select] AS s
    WHERE TRY_CAST(s.hotel_id AS BIGINT) IS NOT NULL
) AS t
WHERE t.rn = 1
  AND NULLIF(t.type_hotel, '') IS NOT NULL;

ALTER TABLE #hotel_type ALTER COLUMN hotel_id BIGINT NOT NULL;
ALTER TABLE #hotel_type ADD PRIMARY KEY (hotel_id);

/* ---------------------------------------------------------------------------
   3. Что будет заполнено, а что останется пустым
   --------------------------------------------------------------------------- */

-- Сколько строк получит код, в разрезе типов.
SELECT t.type_hotel, f.code, COUNT(*) AS gostinic
FROM [bigdata].[dbo].[Hotels] AS h
JOIN #hotel_type AS t ON t.hotel_id = h.hotel_id
JOIN #type_fix   AS f ON f.ru_name  = t.type_hotel
WHERE h.types_json IS NULL
GROUP BY t.type_hotel, f.code
ORDER BY gostinic DESC;

-- Названия, которым соответствия по-прежнему нет: у них types_json останется пустым.
SELECT t.type_hotel, COUNT(*) AS gostinic
FROM [bigdata].[dbo].[Hotels] AS h
JOIN #hotel_type AS t ON t.hotel_id = h.hotel_id
LEFT JOIN #type_fix AS f ON f.ru_name = t.type_hotel
WHERE h.types_json IS NULL AND f.code IS NULL
GROUP BY t.type_hotel
ORDER BY gostinic DESC;

/* ---------------------------------------------------------------------------
   4. Заполнение порциями
   --------------------------------------------------------------------------- */

DECLARE @batch INT = 2000;
DECLARE @rows INT = 1, @vsego INT = 0;

WHILE @rows > 0
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE TOP (@batch) h
        SET h.types_json = JSON_QUERY('["' + STRING_ESCAPE(f.code, 'json') + '"]')
        FROM [bigdata].[dbo].[Hotels] AS h
        JOIN #hotel_type AS t ON t.hotel_id = h.hotel_id
        JOIN #type_fix   AS f ON f.ru_name  = t.type_hotel
        WHERE h.types_json IS NULL;

        SET @rows = @@ROWCOUNT;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @err NVARCHAR(2000) = ERROR_MESSAGE();
        RAISERROR('Порция не обновлена. Ошибка: %s', 16, 1, @err);
        BREAK;
    END CATCH;

    IF @rows = 0 BREAK;

    SET @vsego += @rows;

    DECLARE @progress NVARCHAR(200) = N'Заполнено ' + CAST(@vsego AS NVARCHAR(20));
    RAISERROR(@progress, 0, 1) WITH NOWAIT;

    WAITFOR DELAY '00:00:00.200';
END;

/* ---------------------------------------------------------------------------
   5. Проверка
   --------------------------------------------------------------------------- */

SELECT JSON_VALUE(types_json, '$[0]') AS code,
       [z217499].[dbo].[fn_GetAccommodationTypeRu](JSON_VALUE(types_json, '$[0]')) AS ru_name,
       COUNT(*) AS gostinic
FROM [bigdata].[dbo].[Hotels]
WHERE country_code = 'RU'
GROUP BY JSON_VALUE(types_json, '$[0]')
ORDER BY gostinic DESC;
