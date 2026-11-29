-- Исправление usp_LandingHotelSearch: на странице города — только цены с отметкой
-- времени (@freshPriceRequireStamp).
--
-- Что было. Фильтр свежести пропускал гостиницы, у которых price_updated_at пуст:
-- NULL считался "источник не отдал отметку", а не "цена старая". Таких 38 % всех
-- гостиниц с ценой (разбор цифр — ниже, в шапке fresh_price). То есть на странице
-- города рядом со свежими ценами стояли цены неизвестной давности, и отличить их
-- посетитель не мог.
--
-- Что теперь. Со страницы ГОРОДА приходит @freshPriceRequireStamp = 1, и тогда
-- гостиница без отметки времени в выдачу не попадает: "только свежие цены" значит
-- именно это. На лендингах точки (улица, метро, вокзал, объект) параметр не
-- передаётся вовсе — там выдача и так небольшая, и терять на ней треть ассортимента
-- из-за незаполненных метаданных незачем.
--
-- Страховка от пустой страницы осталась прежней и теперь важнее вдвое: если после
-- фильтра кандидатов не нашлось ВООБЩЕ, последний проход повторяется без условия
-- свежести (и, значит, без требования отметки). Три гостиницы со свежей ценой лучше
-- восьмидесяти с неизвестной, но пустая страница хуже и того, и другого.
--
-- Накатывать можно в любой момент: сайт до накатывания работает. На лишний параметр
-- SQL Server отвечает ошибкой 8145, и сайт повторяет запрос сначала без
-- @freshPriceRequireStamp (то есть как сейчас), а потом и без @freshPriceDays —
-- см. HotelsDb.SearchLandingHotelsPage.
--
-- Ниже — полный текст предыдущей версии (fix_usp_LandingHotelSearch_fallback_truncate.sql)
-- с новым параметром и одной изменённой строкой условия.

-- Исправление usp_LandingHotelSearch: страховка от пустой выдачи больше не падает
-- на первичном ключе #candidates.
--
-- Симптом на боевом сервере: лендинг отдаёт 500 с текстом "Violation of PRIMARY KEY
-- constraint 'PK__#candida__...'. Cannot insert duplicate key in object 'dbo.#candidates'".
--
-- Причина: страховка "фильтр свежести не оставил ни одной гостиницы" срабатывает по
-- @candidateCount = 0, а он считается без апартаментов. Там, где в радиусе одни
-- апартаменты, он ноль, но #candidates не пуста — и повторная вставка тех же hotel_id
-- падает. Раньше это почти не встречалось: @freshPriceDays передавался только на обычной
-- странице города. Когда фильтр свежести включили на всех лендингах, стало вылезать на
-- лендингах точки, где радиус маленький.
--
-- Исправление: TRUNCATE TABLE #candidates перед повторным проходом. Всё остальное в
-- процедуре без изменений — ниже идёт полный текст предыдущей версии
-- (fix_usp_LandingHotelSearch_apartments_in_radius.sql) с этой одной правкой.
--
-- Накатывать можно в любой момент: сайт до накатывания работает (при этой ошибке он
-- повторяет запрос без @freshPriceDays, см. HotelsDb.SearchLandingHotelsPage), просто
-- фильтр свежести на таких страницах не действует.

-- ============================================================================
-- Пошаговый радиус считает гостиницы, а не строки фида (usp_LandingHotelSearch)
--
-- Что было видно. Лендинг метро Горки в Казани показывал ДВЕ гостиницы, хотя в
-- сайдбаре у него "Апартаменты (78)" и "Другое размещение (2)". Ровно то же
-- самое до этого случилось с Минском на фиде Островка.
--
-- Почему. Апартаменты не показываются в обычной выдаче, пока тип не выбран, —
-- условие стоит на #final (см. ниже). А цикл расширения радиуса считал
-- @candidateCount простым COUNT(*) по #candidates, то есть ВМЕСТЕ с
-- апартаментами. В радиусе набиралось 80 строк, цикл решал "достаточно" и
-- останавливался, а дальше правило снимало апартаменты — и на экране
-- оставалось то, что уцелело. Там, где апартаментов много (а у метро их много
-- почти везде), выдача схлопывалась до единиц.
--
-- Что стало. И @candidateCount, и @matchingCount считают только то, что реально
-- попадёт в выдачу: без апартаментов, пока тип не выбран. Радиус растёт, пока
-- не наберётся @targetCount именно гостиниц.
--
-- Признак апартаментов тот же, что в условии #final ниже, и берётся из готовой
-- колонки c.type_hotel: функция fn_GetAccommodationTypeRu уже вызвана один раз
-- при наборе кандидатов, второй раз её звать не нужно.
--
-- Плата: там, где гостиниц мало, цикл дойдёт до большего радиуса, и в заголовке
-- будет "в радиусе N км" с большим N. Это честнее страницы на две карточки.
--
-- Та же правка, что уже сделана для фида Островка
-- (fix_usp_OstrovokLandingHotelSearch_apartments_price_last.sql). Там она
-- чинила Минск, здесь — Горки и все прочие лендинги, где апартаментов больше,
-- чем гостиниц.
--
-- Файл содержит ПОЛНЫЙ текст процедуры и заменяет
-- fix_usp_LandingHotelSearch_fresh_price.sql. Всё остальное в нём без
-- изменений — ниже идёт его исходная шапка.
--
-- ============================================================================

-- ============================================================================
-- На странице города — только гостиницы со свежей ценой (@freshPriceDays)
--
-- Зачем. На городском лендинге цена в карточке — главное, на что смотрят, и
-- она же то, из-за чего уходят: цена, обновлённая месяц назад, скорее всего
-- уже не та, что на бронировании. Владелец попросил показывать на странице
-- города только гостиницы со свежим обновлением цены.
--
-- Откуда свежесть. bigdata.dbo.Hotels.price_updated_at — отметка времени
-- обновления цены. Своей колонки "сейчас" у нас нет, так что сравниваем с
-- SYSUTCDATETIME(). В какой зоне пишет отметку источник, мы не знаем; взят UTC,
-- потому что при недельном окне ошибка в пару часов — это 1-2 % окна, и
-- SYSUTCDATETIME() ошибается в сторону "считать свежее", а не наоборот
-- (SYSDATETIME() на московском сервере обрезал бы окно на три часа).
--
-- Что показали живые данные (гостиницы, у которых цена есть, всего 95 459):
--
--     отметки нет (NULL)   36 340   38 %
--     не старше суток      18 052   19 %
--     не старше 3 дней      6 609    7 %
--     не старше недели      5 235    5 %
--     не старше месяца     24 585   26 %
--     старше месяца         4 638    5 %
--
-- Отсюда два решения, и оба из этих цифр, а не из общих соображений:
--
-- 1. NULL СЧИТАЕТСЯ "НЕИЗВЕСТНО" И ПРОХОДИТ ФИЛЬТР. Таких 38 % — больше
--    трети всего ассортимента. Отметка не заполнена не потому, что цена
--    старая, а потому, что источник её не отдал (см. insert_missing_hotels.sql:
--    скрипт сознательно оставляет price_updated_at пустым, потому что ставить
--    туда время вставки значило бы соврать про свежесть). Выкинуть эти 38 %
--    значило бы обрушить выдачу из-за отсутствующих метаданных, а не из-за
--    устаревших цен.
--
-- 2. ОКНО — 7 ДНЕЙ (значение передаёт сайт, здесь параметр без значения по
--    умолчанию). С NULL остаётся примерно 69 % гостиниц с ценой, отсекается
--    31 % — это "до месяца" и "старше месяца". Сутки оставили бы ~57 %;
--    разница в 12 процентных пунктов не стоит того, чтобы выкидывать цену
--    трёхдневной давности, которая почти наверняка ещё верна.
--
-- Где стоит условие. У самого источника кандидатов, рядом с требованиями фото
-- и цены — то есть ДО фасетов и пагинации. Иначе total_count, число страниц и
-- счётчики в сайдбаре считались бы по гостиницам, часть которых потом всё
-- равно пропала бы с экрана (ровно тот разбор, что уже написан в комментарии
-- к условию про фото).
--
-- Страховка от пустой страницы. Если после фильтра по свежести кандидатов не
-- нашлось ВООБЩЕ (а это возможно: 31 % распределены по городам неравномерно, и
-- в маленьком городе все цены могут оказаться месячной давности), фильтр
-- снимается и последний проход делается заново, по тому же максимальному
-- радиусу, без условия свежести. Три свежих гостиницы вместо восьмидесяти —
-- это то, о чём просил владелец; пустая страница — это поломка. Порог
-- страховки именно нулевой, а не "меньше N": любое другое число означало бы
-- тихо подмешивать старые цены к свежим, и посетитель не отличил бы одни от
-- других.
--
-- (ОБНОВЛЕНО) Все лендинги. Сначала сайт передавал @freshPriceDays только на
-- обычном городском лендинге, а на лендингах точки (улица, метро, вокзал, ЗАГС
-- и прочие) не передавал вовсе. Теперь передаёт везде, и окно уменьшено с семи
-- дней до пяти — так просил владелец (Landing.aspx.vb,
-- FreshPriceDaysForSearch/FreshPriceWindowDays). Процедуру это не меняет:
-- различить разряд страницы внутри неё и нельзя — @cityId приходит и там и там,
-- а от пустой выдачи на малых радиусах защищает та же нулевая страховка выше.
--
-- ПОРЯДОК НАКАТЫВАНИЯ: СНАЧАЛА ЭТОТ СКРИПТ, ПОТОМ ДЕПЛОЙ САЙТА. Параметр
-- необязательный (= NULL), поэтому текущая версия сайта после скрипта работает
-- как раньше, без всякой свежести. В обратном порядке городские лендинги на
-- время остаются без выдачи: процедура без @freshPriceDays отвечает на лишний
-- параметр ошибкой 8145 ("@freshPriceDays is not a parameter for procedure
-- usp_LandingHotelSearch") — так и случилось на боевом сервере, когда деплой
-- ушёл раньше скрипта. На этот номер (и на 8144, его позиционный вариант) в
-- HotelsDb.SearchLandingHotelsPage стоит подстраховка — один повторный вызов
-- без параметра, — но это аварийный режим, а не замена порядку.
--
-- Файл содержит ПОЛНЫЙ текст процедуры и заменяет
-- fix_usp_LandingHotelSearch_rating_sort.sql. Всё остальное в нём без
-- изменений — ниже идёт его исходная шапка.
--
-- ============================================================================

-- ============================================================================
-- Сортировка по рейтингу: @sortBy = 'rating_desc'
--
-- Что было. Процедура отдаёт h.rating и h.total_review_count, но упорядочить по
-- ним было нельзя: в ORDER BY стояли только цена и расстояние, а любое
-- незнакомое значение @sortBy молча попадало в ветку "не price и не
-- distance_desc" и давало сортировку по расстоянию. То есть 'rating_desc'
-- принимался и тихо игнорировался.
--
-- Что стало. Добавлена ветка для 'rating_desc'. Гостиница без оценки уходит в
-- конец списка, а не в начало — ISNULL(rating, -1) при сортировке по убыванию.
--
-- Порог по числу отзывов здесь НЕ ставится, и поставить его негде: колонка
-- total_review_count не заполнена ни у одной гостиницы из 402 375 — проверено
-- на живых данных, см. комментарий у HotelsDb.SearchHotelsByName. Оценка — всё,
-- чем мы располагаем.
--
-- СТАТУС. Делалось под блок подборок на странице города; блок убран по просьбе
-- владельца, и 'rating_desc' сейчас из кода никто не передаёт. Файл оставлен
-- ради второй правки — общего тай-брейка по расстоянию (см. ниже): она чинит
-- реальную поломку пагинации и от блока не зависит. Сама ветка 'rating_desc'
-- пригодится, если в выдаче появится кнопка сортировки по оценке.
--
-- Заодно добавлен общий тай-брейк по расстоянию последним условием ORDER BY.
-- Без него строки с одинаковой ценой или одинаковой оценкой (а одинаковых
-- оценок много, шкала грубая) шли в произвольном порядке, и он мог меняться
-- между запросами — пагинация на стыке страниц теряла и дублировала гостиницы.
-- Это исправление касается всех сортировок, не только новой.
--
-- Файл содержит ПОЛНЫЙ текст процедуры и заменяет
-- fix_usp_LandingHotelSearch_price_optional_abroad.sql. Всё остальное в нём без
-- изменений — ниже идёт его исходная шапка.
--
-- ============================================================================

-- ============================================================================
-- Цена обязательна только в России: за границей показываем и гостиницы без цены
--
-- Что было. У источника кандидатов стояло безусловное "AND h.price IS NOT
-- NULL" — гостиница без цены не попадала в выдачу вообще. Для России это
-- верно: цены там есть почти у всех, а карточка без цены выглядит сломанной.
--
-- За границей всё иначе: у многих стран в выгрузке цен нет вовсе. Лендинг
-- Милана (/milan/1671) при полном радиусе 100 км показывал "Отели не найдены",
-- хотя гостиницы в фиде есть — просто все без цены. То же самое было у любого
-- города такой страны.
--
-- Что стало. Цена требуется только когда страна города — Россия (@countryCode
-- = 'RU'). В остальных странах гостиница попадает в выдачу и без цены; на
-- карточке тогда просто нет строки цены — разметка это уже умеет, цена
-- выводится только при Price IS NOT NULL (см. pnlPrice в Landing.aspx).
--
-- Что НЕ менялось. Требование фотографии (JSON_QUERY(h.images_json, '$[0]') IS
-- NOT NULL) осталось как было, для всех стран: карточка без фото выглядит
-- пустой. Если окажется, что у какой-то страны нет и фотографий, это отдельный
-- разговор — здесь речь только про цену.
--
-- Условия ценового фильтра сайдбара ("c.price IS NULL OR c.price >= @priceMin")
-- тоже не трогали: гостиница без цены по-прежнему проходит любой выбранный
-- диапазон, а не отсеивается им.
--
-- Файл целиком заменяет fix_usp_LandingHotelSearch_no_apartments.sql — это она
-- же, с одним изменённым условием. Запускать на боевой базе как обычно.
-- ============================================================================

-- Выдача лендинга без апартаментов (usp_LandingHotelSearch).
--
-- Что меняется по сравнению с fix_usp_LandingHotelSearch_stable_facets.sql (предыдущая
-- версия этой же процедуры, её текст целиком ниже): в обычной выдаче лендинга больше не
-- показываются апартаменты. Страница про гостиницы, а апартаменты — отдельный тип жилья.
--
-- Фильтр "Тип размещения" в сайдбаре при этом не меняется: "Апартаменты" там остаются со
-- своим счётчиком, и по прямому выбору выдача их показывает — правило действует только
-- пока тип не выбран. Списки фильтров строятся до этого условия, см. комментарий у #final.
--
-- Живая выдача Яндекса на лендинге (та, что включается при выборе звёзд или цены)
-- фильтруется на стороне сайта — см. BindYandexFilteredResults в Landing.aspx.vb, там то
-- же правило и тот же повод.
--
-- Параметры процедуры прежние, со стороны VB ничего не меняется: до накатывания скрипта
-- сайт работает как раньше, после — апартаменты пропадают из выдачи лендинга.
--
-- Известное ограничение: пошаговый расширяющийся радиус (@matchingCount в цикле) считает
-- апартаменты подходящими, поэтому там, где их много, поиск может остановиться на меньшем
-- радиусе, чем мог бы. Страховка "@matchingCount = 0 — идём дальше" при этом работает:
-- совсем пустой выдачи это не даст.
--
-- Разворачивать в базе bigdata (та же, где таблица Hotels).

-- ---- ниже — комментарий и текст предыдущей версии процедуры, без изменений ----

-- Списки и счётчики фильтров больше не скачут при первом клике по фильтру.
-- Заменяет fix_usp_LandingHotelSearch_first_image_only.sql (включает то же самое + это).
--
-- Что было: при активном фильтре лесенка радиусов отключалась и делался один проход сразу
-- на весь эффективный радиус. Фасеты (звёзды/типы/удобства со счётчиками) считаются из
-- набора кандидатов, а он при этом менялся скачком: до клика лесенка обрывалась примерно
-- на километре и сайдбар показывал 4 типа с "Отель (252)", после клика шёл скан на 100 км
-- и появлялся десяток типов с "Отель (1288)". Заголовок "в радиусе N км" прыгал так же.
--
-- Что стало: шаги радиуса одни и те же с фильтрами и без. Цикл останавливается по общему
-- числу гостиниц в радиусе (@candidateCount, БЕЗ учёта фильтров) — поэтому радиус зависит
-- только от точки и плотности вокруг неё, а фасеты до и после фильтрации совпадают.
-- Страховка: если под выбранный фильтр в этом радиусе не подошла ни одна гостиница
-- (@matchingCount = 0), цикл идёт дальше — иначе узкий фильтр вроде "Кемпинг" в центре
-- города давал бы пустую выдачу, хотя подходящие есть чуть дальше.
--
-- Побочно это заметно ускоряет фильтрацию: клик по фильтру больше не означает скан на
-- 100 км, теперь он идёт по тому же радиусу, что и обычный просмотр.
--
-- Осознанная плата: под фильтр попадает то, что есть в найденном радиусе, а не по всей
-- области — отфильтровав "Хостел" в Москве, посетитель увидит хостелы в пределах
-- примерно 1-3 км. Это выбрано сознательно вместо второго варианта (всегда полный радиус
-- и в обычном просмотре тоже), который дал бы полную картину ценой скана на 100 км при
-- каждой загрузке лендинга.
--
-- Ниже — то же, что и в предыдущей правке:
-- В основной выдаче доставать из images_json ТОЛЬКО первое фото — остальные фото галереи
-- догружаются лениво, при наведении на карточку (HotelGallery.ashx + hotelGalleryLoad в
-- landing.js). Заменяет fix_usp_LandingHotelSearch_images_json.sql, который брал восемь
-- через JSON_VALUE $[0]..$[7]: выигрыша там было мало, потому что '$[7]' всё равно парсит
-- блоб с начала до восьмого элемента, то есть почти целиком. '$[0]' останавливается на
-- первом — вот это и есть настоящая экономия. Плюс для гостиниц, на которые посетитель
-- вообще не навёл мышь, блоб images_json теперь не читается ни разу.
--
-- Побочно: лендинг и так показывал не больше 5 фото (MaxGalleryPhotos в Landing.aspx.vb),
-- то есть три из восьми, за которые платили разбором блоба, просто выбрасывались.
--
-- ВАЖНО про порядок накатывания: имя колонки image_urls_top8 намеренно не менялось, и VB
-- читает её по имени — поэтому SQL и деплой сайта можно применять в любом порядке.
-- Старый сайт + новая процедура = одно фото в карточке без галереи. Новый сайт + старая
-- процедура = восемь фото сразу, ленивая подгрузка просто не понадобится. Ничего не падает.
--
-- Замер SET STATISTICS TIME/IO на /moskva/1 (радиус 100 км, страница 1):
--   общий CPU процедуры              = 250 мс
--   из них финальный SELECT страницы = 125 мс  ← половина всего CPU
--   у него же Hotels lob logical reads = 11852 — на 20 гостиниц страницы
-- Большие elapsed в цикле (884/460/499 мс при CPU 0-31 мс) — это ожидание на холодном
-- старте после DBCC FREEPROCCACHE, не вычисления; в проде план тёплый, и остаётся
-- примерно этот CPU (боевой замер стабильно держится на 160-163 мс).
--
-- Что именно жрёт: OPENJSON(h.images_json) обязан прочитать и разобрать ВЕСЬ блоб с
-- картинками целиком, хотя нужны только первые 8 url_template. Отсюда 11852 LOB-чтения
-- на 20 строк (~590 страниц блоба на одну гостиницу).
--
-- Две замены:
--   1. Финальный SELECT: OUTER APPLY (OPENJSON + TOP 8 + STRING_AGG) → CONCAT_WS из
--      восьми JSON_VALUE с фиксированными путями $[0]..$[7].url_template. JSON_VALUE
--      с конкретным индексом не шреддит весь массив, а останавливается, дойдя до него.
--      Результат идентичен: OPENJSON по массиву даёт key = "0","1","2"..., то есть
--      ORDER BY TRY_CAST(key AS INT) + TOP 8 — это ровно элементы $[0]..$[7] по порядку;
--      STRING_AGG и CONCAT_WS оба пропускают NULL, разделитель тот же '||'. Единственная
--      разница: если url_template нет вообще ни у одной из первых 8 картинок, STRING_AGG
--      вернул бы NULL, а CONCAT_WS вернёт пустую строку — VB (ExtractImageUrlsTop8) к
--      пустой строке терпим (см. комментарий в старой версии про OUTER APPLY). Имя
--      колонки image_urls_top8 сохранено — VB читает её по имени, менять его не нужно.
--   2. В цикле кандидатов: EXISTS (SELECT 1 FROM OPENJSON(h.images_json)) →
--      JSON_QUERY(h.images_json, '$[0]') IS NOT NULL. Смысл тот же ("в массиве есть хотя
--      бы один элемент"), но без шреддинга всего блоба на КАЖДУЮ строку в bbox — а это
--      самый горячий участок (в цикле таких строк сотни-тысячи). JSON_QUERY в lax-режиме
--      (по умолчанию) на NULL/пустой строке/'[]'/битом JSON возвращает NULL, то есть
--      ведёт себя так же терпимо, как раньше OPENJSON, и без ошибки.
--
-- Включает также предыдущие правки:
--   - @targetCount = 80 (порог остановки цикла по радиусу; приложение его не передаёт).
--     На Москве он ни на что не влияет — на том шаге радиуса, где цикл останавливается,
--     кандидатов сильно больше и 50, и 80, оба порога срабатывают на одном шаге.
--   - Табличные переменные (@candidates/@afterAmenities/@afterOthers/@final) заменены на
--     временные таблицы (#candidates/...) — у табличных переменных нет статистики.
--     DELETE FROM @candidates → TRUNCATE TABLE #candidates.
--
-- Остальная логика не менялась. Row count каждого result set'а не меняется.

USE [bigdata]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

ALTER   PROCEDURE [dbo].[usp_LandingHotelSearch]
    @centerLat FLOAT,
    @centerLng FLOAT,
    @maxRadiusKm FLOAT,
    @cityId INT = NULL,
    @targetCount INT = 80,
    @starsCsv NVARCHAR(50) = NULL,
    @typesCsv NVARCHAR(MAX) = NULL,
    @amenitiesCsv NVARCHAR(MAX) = NULL,
    @priceMin DECIMAL(18,2) = NULL,
    @priceMax DECIMAL(18,2) = NULL,
    @minRating FLOAT = NULL,
    -- Сколько дней цена считается свежей. NULL (значение по умолчанию) — фильтр
    -- выключен, выдача как раньше; так приходит с лендингов точки. Со страницы
    -- города приходит число — см. шапку файла.
    @freshPriceDays INT = NULL,
    -- Требовать ли у цены отметку времени. 0 (по умолчанию) — гостиница без отметки
    -- проходит фильтр свежести, как было раньше; так приходит с лендингов точки.
    -- 1 — не проходит; так приходит со страницы города, см. шапку файла.
    @freshPriceRequireStamp BIT = 0,
    @sortBy NVARCHAR(20) = 'distance',
    @pageNumber INT = 1,
    @pageSize INT = 10
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @centerPoint GEOGRAPHY = geography::Point(@centerLat, @centerLng, 4326);

    DECLARE @countryCode NVARCHAR(10) = N'RU';
    IF @cityId IS NOT NULL
    BEGIN
        SELECT TOP (1) @countryCode = ci.#ISO
        FROM [z217499].[dbo].[city] c
        INNER JOIN [z217499].[dbo].[countries] co ON c.country = co.id
        INNER JOIN [z217499].[dbo].[country_en] ce ON ce.country = co.id
        INNER JOIN [z217499].[dbo].[country_iso] ci ON ci.Country = co.country_en
        WHERE c.city_id = @cityId;

        SET @countryCode = ISNULL(@countryCode, N'RU');
    END

    CREATE TABLE #candidates (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        boolean_features_json NVARCHAR(MAX) NULL,
        distance_km FLOAT
    );

    -- ---- Пошаговый поиск кандидатов: неравномерные шаги радиуса — 0.5, 1, 3, 6 км, дальше
    -- продолжаем в том же духе (кратно) — 12, 24, 48 км — пока не наберётся @targetCount
    -- отелей или радиус не упрётся в потолок (меньшее из @maxRadiusKm и 100 км). Потолок
    -- всегда проверяется последним шагом, даже если ни одно из фиксированных значений выше
    -- не совпадает с ним точно (иначе для города с маленьким @maxRadiusKm, например 10 км,
    -- цикл проверил бы только 0.5/1/3/6, дальше 6 бы уже не пошёл). ----
    DECLARE @stepRadiusCapKm FLOAT = 100;
    DECLARE @effectiveMaxRadiusKm FLOAT = IIF(@maxRadiusKm < @stepRadiusCapKm, @maxRadiusKm, @stepRadiusCapKm);

    -- Считаются до цикла, потому что нужны и внутри него (страховка @matchingCount: не
    -- останавливаться, пока под фильтр не подошла ни одна гостиница), и после — для
    -- #afterAmenities/#afterOthers/#final. Само число, по которому цикл решает
    -- остановиться, фильтров не учитывает — см. комментарий у @remainingSteps ниже.
    DECLARE @amenitiesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@amenitiesCsv)), '');
    DECLARE @starsCsvClean NVARCHAR(50) = NULLIF(LTRIM(RTRIM(@starsCsv)), '');
    DECLARE @typesCsvClean NVARCHAR(MAX) = NULLIF(LTRIM(RTRIM(@typesCsv)), '');

    -- Активен ли хоть один фильтр — нужно только для условия выхода из цикла ниже.
    DECLARE @hasActiveFilter BIT = CASE
        WHEN @starsCsvClean IS NOT NULL OR @typesCsvClean IS NOT NULL OR @amenitiesCsvClean IS NOT NULL
          OR @priceMin IS NOT NULL OR @priceMax IS NOT NULL OR @minRating IS NOT NULL
        THEN 1 ELSE 0 END;

    -- Шаги радиуса одни и те же независимо от фильтров. Раньше при активном фильтре
    -- лесенка отключалась и делался один проход сразу на весь эффективный радиус — из-за
    -- этого набор кандидатов (а с ним списки и счётчики в сайдбаре) менялся скачком в
    -- момент первого клика по фильтру: до клика лесенка обрывалась примерно на километре
    -- и показывала 4 типа с "Отель (252)", после клика шёл скан на 100 км и появлялся
    -- десяток типов с "Отель (1288)". Заголовок "в радиусе N км" прыгал так же.
    -- Теперь радиус зависит только от точки и плотности застройки вокруг неё, поэтому
    -- фасеты до и после фильтрации совпадают, а фильтрация перестала стоить скан на 100 км.
    -- Обратная сторона: под фильтр попадает то, что есть в этом радиусе, а не по всей
    -- области — это осознанный выбор, см. условие выхода ниже.
    DECLARE @remainingSteps TABLE (radius_km FLOAT PRIMARY KEY);
    INSERT INTO @remainingSteps (radius_km)
    SELECT DISTINCT v.radius_km
    FROM (VALUES (0.5), (1.0), (3.0), (6.0), (12.0), (24.0), (48.0), (@effectiveMaxRadiusKm)) AS v(radius_km)
    WHERE v.radius_km <= @effectiveMaxRadiusKm;

    DECLARE @candidateCount INT = 0;
    DECLARE @matchingCount INT = 0;
    DECLARE @latDelta FLOAT, @lngDelta FLOAT, @minLat FLOAT, @maxLat FLOAT, @minLng FLOAT, @maxLng FLOAT, @radiusM FLOAT, @radiusKm FLOAT;

    WHILE EXISTS (SELECT 1 FROM @remainingSteps)
    BEGIN
        SELECT TOP (1) @radiusKm = radius_km FROM @remainingSteps ORDER BY radius_km ASC;
        DELETE FROM @remainingSteps WHERE radius_km = @radiusKm;

        TRUNCATE TABLE #candidates;

        -- Тот же запас ×1.3 к прямоугольнику, что и раньше — bbox чуть шире окружности
        -- радиуса, реальная отсечка по расстоянию — ниже, в WHERE t.distance_km.
        SET @latDelta = (@radiusKm / 111.0) * 1.3;
        SET @lngDelta = (@radiusKm / (111.0 * IIF(COS(RADIANS(@centerLat)) > 0.1, COS(RADIANS(@centerLat)), 0.1))) * 1.3;
        SET @minLat = @centerLat - @latDelta;
        SET @maxLat = @centerLat + @latDelta;
        SET @minLng = @centerLng - @lngDelta;
        SET @maxLng = @centerLng + @lngDelta;
        SET @radiusM = @radiusKm * 1000.0;

        INSERT INTO #candidates (hotel_id, hotel_url, lat, lon, stars, rating, type_hotel, price, currency,
                                  total_review_count, check_in, check_out, boolean_features_json, distance_km)
        SELECT t.hotel_id, t.hotel_url, t.lat, t.lon, t.stars, t.rating, t.type_hotel, t.price, t.currency,
               t.total_review_count, t.check_in, t.check_out, t.boolean_features_json, t.distance_km
        FROM (
            SELECT h.hotel_id, h.hotel_url, h.lat, h.lon, h.stars, h.rating,
                   [z217499].[dbo].[fn_GetAccommodationTypeRu](JSON_VALUE(h.types_json, '$[0]')) AS type_hotel,
                   h.price, h.currency, h.total_review_count, h.check_in, h.check_out,
                   h.boolean_features_json,
                   geography::Point(h.lat, h.lon, 4326).STDistance(@centerPoint) / 1000.0 AS distance_km
            FROM [bigdata].[dbo].[Hotels] h
            WHERE h.lat IS NOT NULL AND h.lon IS NOT NULL
              AND h.country_code = @countryCode
              AND h.lat BETWEEN @minLat AND @maxLat
              AND h.lon BETWEEN @minLng AND @maxLng
              -- Без фото гостиницу вообще не показываем на лендинге — фильтруем здесь, у
              -- самого источника кандидатов, а не после пагинации: иначе total_count/число
              -- страниц/фасеты (звёзды/тип/удобства) считались бы по гостиницам, часть которых
              -- потом всё равно пропала бы с экрана — страница могла бы показать меньше
              -- ожидаемого или пустой конец списка при ненулевом "всего найдено".
              -- Было EXISTS (SELECT 1 FROM OPENJSON(h.images_json)) — тот же смысл, но
              -- OPENJSON разбирал ВЕСЬ блоб картинок на каждую строку в bbox (а их тут
              -- сотни-тысячи). JSON_QUERY с фиксированным путём $[0] столько не читает.
              -- К мусору в колонке так же терпим: в lax-режиме (по умолчанию) на NULL,
              -- пустой строке, "[]" и битом JSON вернёт NULL, без ошибки.
              AND JSON_QUERY(h.images_json, '$[0]') IS NOT NULL
              -- (ДОБАВЛЕНО ПОЗЖЕ) Без цены гостиницу тоже вообще не показываем — та же причина,
              -- что и с фото: фильтр у самого источника кандидатов, а не после пагинации/фасетов.
              -- Раньше цена NULL считалась "проходит любой ценовой фильтр" (см. ниже
              -- "c.price IS NULL OR c.price >= @priceMin" и т.п. — это условие сохранено для
              -- гостиниц, у которых цена появится позже, но раз её вообще нет — не показываем).
              -- (ИЗМЕНЕНО) Цена обязательна только для России. За границей у многих стран
              -- цен в выгрузке нет вовсе, и безусловное условие делало лендинг пустым при
              -- наличии гостиниц — см. заголовок файла.
              AND (h.price IS NOT NULL OR @countryCode <> N'RU')
              -- (ДОБАВЛЕНО ПОЗЖЕ) Свежесть цены — там, где @freshPriceDays не NULL.
              --
              -- price_updated_at IS NULL значит "источник не отдал отметку", а не "цена
              -- старая", и раньше такие гостиницы проходили всегда: их 38 % от всех с
              -- ценой. (ИЗМЕНЕНО) Теперь это решает @freshPriceRequireStamp: на странице
              -- города он 1, и цена без отметки времени свежей не считается — там
              -- "только свежие цены" значит именно это. На лендингах точки он 0, и
              -- поведение прежнее.
              AND (@freshPriceDays IS NULL
                   OR (h.price_updated_at IS NULL AND @freshPriceRequireStamp = 0)
                   OR h.price_updated_at >= DATEADD(DAY, -@freshPriceDays, SYSUTCDATETIME()))
        ) t
        WHERE t.distance_km * 1000.0 <= @radiusM;

        -- Сколько всего гостиниц в этом радиусе — БЕЗ учёта фильтров сайдбара. Именно это
        -- число решает, останавливаться ли, поэтому радиус и не зависит от того, что
        -- отмечено в сайдбаре, и фасеты не скачут при первом клике по фильтру.
        --
        -- (ИСПРАВЛЕНО) Апартаменты из счёта исключены, пока тип не выбран, — потому что из
        -- выдачи они тоже исключены (условие на #final ниже). Раньше здесь стоял простой
        -- COUNT(*), и на лендинге метро Горки в Казани это давало ДВЕ карточки: в радиусе
        -- набиралось 80 строк, цикл на них останавливался, а правило апартаментов потом
        -- снимало 78 из них. Правило апартаментов — не фильтр сайдбара, оно действует
        -- всегда, поэтому ему место именно здесь, а не в @matchingCount.
        SELECT @candidateCount = COUNT(*)
        FROM #candidates c
        WHERE @typesCsvClean IS NOT NULL
           OR LOWER(ISNULL(c.type_hotel, N'')) <> N'апартаменты';

        -- Сколько из них проходит текущие фильтры. Нужно только для страховки ниже:
        -- набрать 80 гостиниц мало, если под выбранный фильтр из них не подходит ни одна —
        -- иначе узкий фильтр (например "Кемпинг" в центре города) давал бы пустую выдачу,
        -- хотя подходящие есть чуть дальше. Без фильтров это то же самое число.
        IF @hasActiveFilter = 0
        BEGIN
            SET @matchingCount = @candidateCount;
        END
        ELSE
        BEGIN
            SELECT @matchingCount = COUNT(*)
            FROM #candidates c
            WHERE (@starsCsvClean IS NULL OR EXISTS (
                      SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = c.stars))
              AND (@typesCsvClean IS NULL OR EXISTS (
                      SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(c.type_hotel)))
              AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
              AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
              AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating))
              AND (@amenitiesCsvClean IS NULL OR NOT EXISTS (
                      SELECT 1 FROM STRING_SPLIT(@amenitiesCsvClean, ',') req
                      WHERE NOT EXISTS (
                          SELECT 1 FROM OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
                          WHERE LOWER(a.val) = LOWER(req.value)
                      )
                  ))
              -- (ИСПРАВЛЕНО) И здесь то же правило апартаментов: иначе страховка
              -- "@matchingCount > 0" считала бы выдачу непустой за счёт строк, которые
              -- до экрана всё равно не дойдут.
              AND (@typesCsvClean IS NOT NULL
                   OR LOWER(ISNULL(c.type_hotel, N'')) <> N'апартаменты');
        END

        IF @candidateCount >= @targetCount AND @matchingCount > 0
            BREAK;
    END
    -- ---- конец пошагового поиска — #candidates теперь содержит итоговую выборку ----

    -- Страховка от пустой страницы города: фильтр по свежести цены не оставил ни
    -- одной гостиницы. Так бывает в городе, где все цены в фиде месячной давности.
    -- Повторяем последний проход без условия свежести. Переменные прямоугольника
    -- (@minLat/@maxLat/@minLng/@maxLng/@radiusM) здесь заведомо держат МАКСИМАЛЬНЫЙ
    -- радиус: выйти из цикла раньше можно только при @candidateCount >= @targetCount,
    -- а здесь кандидатов ноль — значит цикл прошёл все шаги до конца.
    --
    -- (ИСПРАВЛЕНО) TRUNCATE здесь ОБЯЗАТЕЛЕН. Прежняя версия его не делала с пометкой
    -- "таблица пуста, иначе мы бы сюда не попали" — и это неверно: @candidateCount
    -- считается БЕЗ апартаментов (см. его расчёт в цикле), поэтому в радиусе, где нашлись
    -- только апартаменты, он равен нулю, а таблица полна. Повторная вставка тех же
    -- hotel_id упиралась в первичный ключ, и лендинг отдавал 500:
    -- "Violation of PRIMARY KEY constraint, cannot insert duplicate key in object
    -- dbo.#candidates". На боевом это вылезло, когда фильтр свежести включили на всех
    -- лендингах: на лендингах точки радиус маленький, и "только апартаменты" там обычное
    -- дело.
    --
    -- Очистка не теряет данных: следующий INSERT идёт по тому же прямоугольнику и тем же
    -- условиям, только без требования свежей цены, то есть его результат — надмножество
    -- того, что уже лежало.
    IF @freshPriceDays IS NOT NULL AND @candidateCount = 0
    BEGIN
        TRUNCATE TABLE #candidates;

        INSERT INTO #candidates (hotel_id, hotel_url, lat, lon, stars, rating, type_hotel, price, currency,
                                  total_review_count, check_in, check_out, boolean_features_json, distance_km)
        SELECT t.hotel_id, t.hotel_url, t.lat, t.lon, t.stars, t.rating, t.type_hotel, t.price, t.currency,
               t.total_review_count, t.check_in, t.check_out, t.boolean_features_json, t.distance_km
        FROM (
            SELECT h.hotel_id, h.hotel_url, h.lat, h.lon, h.stars, h.rating,
                   [z217499].[dbo].[fn_GetAccommodationTypeRu](JSON_VALUE(h.types_json, '$[0]')) AS type_hotel,
                   h.price, h.currency, h.total_review_count, h.check_in, h.check_out,
                   h.boolean_features_json,
                   geography::Point(h.lat, h.lon, 4326).STDistance(@centerPoint) / 1000.0 AS distance_km
            FROM [bigdata].[dbo].[Hotels] h
            WHERE h.lat IS NOT NULL AND h.lon IS NOT NULL
              AND h.country_code = @countryCode
              AND h.lat BETWEEN @minLat AND @maxLat
              AND h.lon BETWEEN @minLng AND @maxLng
              AND JSON_QUERY(h.images_json, '$[0]') IS NOT NULL
              AND (h.price IS NOT NULL OR @countryCode <> N'RU')
        ) t
        WHERE t.distance_km * 1000.0 <= @radiusM;

        SELECT @candidateCount = COUNT(*) FROM #candidates;
    END

    CREATE TABLE #afterAmenities (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        distance_km FLOAT
    );

INSERT INTO #afterAmenities
    SELECT c.hotel_id, c.hotel_url, c.lat, c.lon, c.stars, c.rating, c.type_hotel, c.price, c.currency,
           c.total_review_count, c.check_in, c.check_out, c.distance_km
    FROM #candidates c
    WHERE @amenitiesCsvClean IS NULL
       OR NOT EXISTS (
            SELECT 1 FROM STRING_SPLIT(@amenitiesCsvClean, ',') req
            WHERE NOT EXISTS (
                SELECT 1 FROM OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
                WHERE LOWER(a.val) = LOWER(req.value)
            )
          );

    -- (НОВОЕ) База для счётчика "Удобства" — после звёзд/типа/цены/оценки, но БЕЗ фильтра
    -- по самим удобствам (иначе выбор одного удобства обнулил бы счётчики всех остальных —
    -- та же ошибка, которую чинили у Типа/Питания на Search_yandex.aspx). boolean_features_json
    -- нужен здесь же, чтобы посчитать amenity_key по каждому отелю этого набора.
    CREATE TABLE #afterOthers (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        boolean_features_json NVARCHAR(MAX) NULL
    );

    INSERT INTO #afterOthers (hotel_id, boolean_features_json)
    SELECT c.hotel_id, c.boolean_features_json
    FROM #candidates c
    WHERE (@starsCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = c.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(c.type_hotel)))
      AND (@priceMin IS NULL OR c.price IS NULL OR c.price >= @priceMin)
      AND (@priceMax IS NULL OR c.price IS NULL OR c.price <= @priceMax)
      AND (@minRating IS NULL OR (c.rating IS NOT NULL AND c.rating >= @minRating));

    -- Result set 1: доступные звёзды + сколько гостиниц на каждую (из #afterAmenities — после
    -- удобств, до своего же фильтра звёзд, чтобы выбор одной звёздности не обнулял остальные).
    SELECT stars AS star_value, COUNT(*) AS hotel_count
    FROM #afterAmenities
    GROUP BY stars
    ORDER BY star_value DESC;

    -- Result set 2: доступные типы + счётчик (та же база, что и звёзды).
    SELECT type_hotel, COUNT(*) AS hotel_count
    FROM #afterAmenities
    WHERE type_hotel IS NOT NULL AND LTRIM(RTRIM(type_hotel)) <> ''
    GROUP BY type_hotel;

    CREATE TABLE #final (
        hotel_id NVARCHAR(200) PRIMARY KEY,
        hotel_url NVARCHAR(MAX) NULL,
        lat FLOAT,
        lon FLOAT,
        stars INT,
        rating FLOAT NULL,
        type_hotel NVARCHAR(200) NULL,
        price DECIMAL(18,2) NULL,
        currency NVARCHAR(10) NULL,
        total_review_count INT NULL,
        check_in NVARCHAR(20) NULL,
        check_out NVARCHAR(20) NULL,
        distance_km FLOAT
    );

    INSERT INTO #final
    SELECT a.*
    FROM #afterAmenities a
    WHERE (@starsCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@starsCsvClean, ',') s WHERE TRY_CAST(s.value AS INT) = a.stars))
      AND (@typesCsvClean IS NULL OR EXISTS (
              SELECT 1 FROM STRING_SPLIT(@typesCsvClean, ',') tp WHERE LOWER(tp.value) = LOWER(a.type_hotel)))
      -- (НОВОЕ) Апартаменты в обычной выдаче лендинга не показываем: страница про гостиницы,
      -- а апартаменты — отдельный тип жилья. Правило действует только пока тип не выбран:
      -- отметил человек "Апартаменты" в фильтре (@typesCsvClean не NULL) — показываем, как
      -- и любой другой выбранный тип.
      --
      -- Условие стоит именно здесь, на #final: отсюда же считается total_count и берётся
      -- страница, поэтому пагинация и счётчик сходятся с тем, что видно. Списки фильтров
      -- (result set 2 — типы, и остальные счётчики) строятся из #afterAmenities/#afterOthers
      -- выше и этого условия не видят — "Апартаменты" остаются в сайдбаре со своим числом.
      --
      -- "Апарт-отель" не исключается намеренно: это гостиница, а не квартира.
      AND (@typesCsvClean IS NOT NULL OR LOWER(ISNULL(a.type_hotel, N'')) <> N'апартаменты')
      AND (@priceMin IS NULL OR a.price IS NULL OR a.price >= @priceMin)
      AND (@priceMax IS NULL OR a.price IS NULL OR a.price <= @priceMax)
      AND (@minRating IS NULL OR (a.rating IS NOT NULL AND a.rating >= @minRating));

    -- Result set 3: total_count.
    SELECT COUNT(*) AS total_count FROM #final;

    -- Result set 4: сама страница.
    ;WITH sorted AS (
        SELECT *,
               ROW_NUMBER() OVER (
                   ORDER BY
                       CASE WHEN @sortBy = 'price_asc'    THEN ISNULL(price, 999999999) END ASC,
                       CASE WHEN @sortBy = 'price_desc'   THEN ISNULL(price, -999999999) END DESC,
                       -- Гостиница без оценки уходит в конец, а не вперёд: ISNULL(rating, -1)
                       -- при сортировке по убыванию ставит её ниже любой оценённой.
                       CASE WHEN @sortBy = 'rating_desc'  THEN ISNULL(rating, -1) END DESC,
                       CASE WHEN @sortBy = 'distance_desc' THEN distance_km END DESC,
                       CASE WHEN @sortBy NOT IN ('price_asc','price_desc','rating_desc','distance_desc')
                            THEN distance_km END ASC,
                       -- Общий тай-брейк, см. шапку файла.
                       distance_km ASC
               ) AS rn
        FROM #final
    )
    SELECT
        s.hotel_id, s.hotel_url, s.lat, s.lon, s.stars, s.rating, s.type_hotel,
        s.price, s.currency, s.total_review_count, s.check_in, s.check_out, s.distance_km,
        h.names_json, h.addresses_json, h.boolean_features_json,
        -- ТОЛЬКО первое фото. Раньше здесь был OUTER APPLY (OPENJSON + TOP 8 + STRING_AGG),
        -- который разбирал весь блоб картинок целиком — по замеру 11852 LOB-чтения и 125 мс
        -- CPU на 20 строк страницы, половина всего CPU процедуры. Восемь JSON_VALUE вместо
        -- него помогли бы мало: '$[7]' всё равно парсит блоб с начала до восьмого элемента,
        -- то есть почти весь. '$[0]' — останавливается на первом, это и даёт выигрыш.
        -- Остальные фото галереи догружаются отдельно и только при наведении/касании
        -- (HotelGallery.ashx → HotelsDb.GetHotelGalleryUrls, вызов из hotelGalleryLoad в
        -- landing.js) — то есть для гостиниц, которые посетитель вообще не трогал, блоб
        -- images_json больше не читается никогда.
        -- Имя колонки image_urls_top8 оставлено прежним намеренно: VB читает её по имени,
        -- и старый код (до деплоя) с новой процедурой просто покажет одно фото вместо
        -- восьми, а новый код со старой процедурой — восемь сразу, без ленивой подгрузки.
        -- То есть SQL и деплой сайта можно накатывать в любом порядке, ничего не сломается.
        JSON_VALUE(h.images_json, '$[0].url_template') AS image_urls_top8
    FROM sorted s
    INNER JOIN [bigdata].[dbo].[Hotels] h ON h.hotel_id = s.hotel_id
    WHERE s.rn > (@pageNumber - 1) * @pageSize
      AND s.rn <= @pageNumber * @pageSize
    ORDER BY s.rn;

    -- Result set 5: доступные удобства + счётчик — из #afterOthers (после звёзд/типа/цены/
    -- оценки, БЕЗ фильтра по удобствам — см. комментарий у #afterOthers выше), а не из
    -- #candidates (было раньше, вообще без единого фильтра).
    SELECT a.val AS amenity_key, COUNT(*) AS hotel_count
    FROM #afterOthers c
    CROSS APPLY OPENJSON(c.boolean_features_json) WITH (val NVARCHAR(200) '$') a
    WHERE a.val IS NOT NULL AND LTRIM(RTRIM(a.val)) <> ''
    GROUP BY a.val;

    -- Result set 6: радиус, на котором фактически остановился пошаговый поиск (@radiusKm —
    -- последнее значение шага из цикла WHILE выше: либо остановка по @targetCount, либо
    -- последний доступный шаг, равный @effectiveMaxRadiusKm) — для UI (h1 лендинга города
    -- пишет "в радиусе N км" именно это значение, не запрошенный @maxRadiusKm).
    SELECT @radiusKm AS effective_radius_km;
END
