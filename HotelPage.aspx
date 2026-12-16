<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="HotelPage.aspx.vb" Inherits="HotelPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%-- Срок жизни страницы на сервере: 30 минут.

     Зачем. Собрать эту страницу недёшево: запрос в bigdata, следом до двух обращений к
     API Яндекса (hotels/hotel и hotels/search — см. LoadYandexDetails и SearchCard), и
     ещё запрос за городом для крошек. Свои кэши у партнёрских вызовов есть, но разбор
     ответов, сборка галереи, удобств и крошек повторяются на каждом заходе. Адрес с
     датами — именно тот, по которому ходят чаще всего: с ним ведут карточки живого
     поиска, и один и тот же адрес открывают и повторно, и из нескольких вкладок.

     Location="Server" — кэш только серверный. Браузеру уходит Cache-Control: no-cache:
     цены и наличие мест меняются, и показывать их из кэша браузера неделями нельзя.

     VaryByParam перечисляет ВСЕ параметры, которые страница читает: гостиница, выбранные
     сутки с гостями и подпись адреса. Прочие метки адреса (utm и товарищи) в ключ не
     входят намеренно — страница от них не зависит, а в ключе они размножили бы один и тот
     же вывод.

     Подпись (sig) в ключе обязательна, и это не формальность: без неё заход с подобранными
     руками сутками и неверной подписью попал бы в ключ уже готовой копии и получил бы
     страницу из кэша вместо редиректа — проверку подписи можно было бы обойти кэшем.
     Теперь такой заход в кэше не находит ничего (редиректы в кэш не кладутся, см.
     GoToOwnPathWithoutStay) и каждый раз доходит до проверки.

     VaryByCustom="stay" — привязка копии к сессии посетителя, и без неё кэшировать эту
     страницу было бы нельзя вовсе. Сутки живут в cookie сессии и перебиваются датами в
     адресе: раздели кэш только по адресу — и человек, пришедший без дат, получил бы
     страницу, собранную на чужие сутки. Строку ключа отдаёт Global.asax/
     GetVaryByCustomString, а собирает HotelRoomsBlock.RequestStayKey — та же функция,
     которой страница разбирает сутки для себя: ключ обязан говорить ровно то, что
     страница покажет. Заходы с одинаковыми сутками делят одну копию, чьи бы они ни были.

     Cookie с сутками кэш переносит вместе с ответом, и это верно: пишется она только
     когда сутки пришли В АДРЕСЕ, а адрес в ключе есть целиком — следующий посетитель того
     же адреса получит ту же cookie, какую собрал бы ему сервер.

     Не кэшируется только не-GET (см. ApplyOutputCaching в HotelPage.aspx.vb) и редиректы:
     на главную с несуществующей гостиницы и на себя же — с адреса, чьи сутки не подписаны.

     Что страница кэшем теряет. Метка времени в адресе пикселя /px.gif (см. Footer.ascx.vb)
     застывает на полчаса: первый заход каждого браузера в лог попадёт, повторный в те же
     полчаса — нет. Счёт заходов без JS на этих страницах станет приблизительным. --%>
<%@ OutputCache Duration="1800" Location="Server" VaryByParam="hotel_id;checkin;checkout;adults;sig;debug" VaryByCustom="stay" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= GetPageTitle() %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <%-- Страницы гостиниц открыты поиску по решению владельца.

         Как сюда пришли. Сначала их закрывал Disallow: /hotel/* в robots.txt, но он
         запрещает только обход: адреса всё равно попадали в выдачу пустыми строчками
         "Проиндексировано, несмотря на блокировку в robots.txt". Тогда запрет сняли, а
         страницу перевели на noindex мета-тегом. Теперь снят и он.

         Что стоит помнить, если страниц в выдаче так и не появится. Ссылок на них на
         сайте почти нет: карточки выдачи и лендингов ведут к партнёру (см.
         OwnHotelPageLinksOn в HotelsCommon.vb). Обход теперь создаёт своя карта сайта —
         /sitemap_hotel_pages, см. sitemap_hotel_pages.aspx; в неё идут гостиницы с ценой
         из bigdata.dbo.Hotels. Снятый noindex разрешает индексировать, но обхода сам по
         себе не создаёт — его и создаёт карта. --%>
    <%-- max-image-preview и max-snippet — про ПЕРЕСКАЗ страницы, а не про обход.
         Без них поисковик вправе показать в ответе только короткую строчку и крошечную
         картинку, а ответы с пересказом (и чужие ИИ-помощники, которые читают то же
         самое) именно из сниппета и собираются. Разрешаем большую картинку и снятие
         ограничения на длину — страница про гостиницу, и пересказ ей на пользу. --%>
    <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1" />
    <% If String.IsNullOrEmpty(ErrorMessage) Then %>
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <% End If %>

    <%-- Сведения о гостинице машинным языком: schema.org/Hotel в JSON-LD. Поисковики, их
         ответы с пересказом и ИИ-помощники берут со страницы то, что сказано для машины;
         у нас же цена, оценка, координаты и удобства лежали только в разметке для глаза, а
         свободные номера и вовсе догружаются скриптом, которого обходчик не выполняет.

         Собирает блок HotelJsonLd в HotelPage.aspx.vb — сериализатором, не склейкой строк,
         и без пустых полей. Экранировать тут нечего: на выходе уже JSON, и H() сломал бы
         его, превратив кавычки в &amp;quot;. --%>
    <%-- Имя переменной НЕ повторяет имя функции даже регистром: для VB hotelJsonLd и
         HotelJsonLd — одно и то же имя, и «Dim hotelJsonLd = HotelJsonLd()» он читает как
         индексацию той же строки (BC30455). На этом страница и не собралась. --%>
    <% Dim ldJsonBlock As String = HotelJsonLd() %>
    <% If ldJsonBlock.Length > 0 Then %>
    <script type="application/ld+json"><%= ldJsonBlock %></script>
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <%-- Календарь и выбор гостей берутся готовыми из формы поиска: та же разметка,
         те же стили, тот же скрипт. Второй календарь на сайте заводить незачем. --%>
    <link rel="stylesheet" href="/search-form.css?v=<%= HotelsFormat.AssetVersion("~/search-form.css") %>" />

    <%-- Иконки удобств. Подключаются отложенно (media="print" + onload), как на
         лендинге: на первую отрисовку страницы они не влияют. --%>
    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>

    <style>
        .hp-head { margin-bottom: 1rem; }
        /* h1 во всю ширину — просил владелец; кнопок рядом больше нет («Поделиться» и
           сердечко избранного убраны), поэтому строка — это просто блок. */
        .hp-head-name { margin: 0; font-size: 1.75rem; line-height: 1.2; }
        .hp-head-stars { margin-left: .5rem; color: #f59e0b; font-size: 1rem; letter-spacing: .05em; vertical-align: middle; }

        .hp-head-meta { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem 1rem; margin-top: .75rem; }
        .hp-head-meta-left { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; flex: 1 1 20rem; min-width: 0; }
        .hp-rating {
            display: inline-flex; align-items: center; justify-content: center;
            min-width: 2.25rem; padding: .1875rem .375rem; border-radius: .5rem;
            background: #16a34a; color: #fff; font-size: .9375rem; font-weight: 700;
        }
        .hp-head-reviews, .hp-head-address { color: #334155; font-size: .9375rem; }
        /* Адрес-кнопка открывает карту. Сбрасываем всё кнопочное оформление: в строке с
           оценкой и отзывами это по-прежнему текст, а не кнопка. Подчёркивание бледное и
           только оно говорит, что по адресу можно нажать; на наведении темнеет. */
        button.hp-head-address {
            padding: 0; border: none; background: none; font: inherit; text-align: left;
            cursor: pointer; text-decoration: underline; text-decoration-color: #cbd5e1;
            text-underline-offset: .1875rem;
        }
        button.hp-head-address:hover { color: #0f172a; text-decoration-color: #64748b; }
        /* Адрес-ссылка на лендинг улицы выглядит так же, как адрес-кнопка: в строке с
           оценкой и отзывами это по-прежнему текст, а бледное подчёркивание говорит, что
           по нему можно нажать. Синевы ссылки здесь не нужно — она разбила бы строку. */
        a.hp-head-address {
            text-decoration: underline; text-decoration-color: #cbd5e1;
            text-underline-offset: .1875rem;
        }
        a.hp-head-address:hover { color: #0f172a; text-decoration-color: #64748b; }
        .hp-head-dot { color: #94a3b8; }
        .hp-head-cta {
            flex: 0 0 auto; display: inline-block; text-decoration: none;
            background: #fddb3a; color: #0f172a; border-radius: .625rem;
            padding: .6875rem 1.25rem; font-size: 1rem; font-weight: 600;
        }
        .hp-head-cta:hover { background: #fbcf12; }

        .hp-head-amenities { display: flex; flex-wrap: wrap; gap: .5rem 1.25rem; margin-top: .75rem; }
        .hp-head-amenity { display: inline-flex; align-items: center; gap: .375rem; font-size: .9375rem; color: #334155; }

        @media (max-width: 760px) {
            .hp-head-name { font-size: 1.375rem; }
            .hp-head-cta { width: 100%; text-align: center; }
        }
        /* Правила галереи отсюда убраны. Они были написаны под прежнюю галерею — слайдер
           карточки выдачи в коробке 720x380 с абсолютным позиционированием внутри. Теперь
           здесь мозаика (.hp-gallery, см. footer.css), и она задаёт свой размер сама, а
           max-width: 720px из этого блока не давал ей растянуться по колонке: стили страницы
           объявлены ниже ссылки на footer.css и перебивают его. */
        /* Блок под галереей: слева даты и гости, справа карта на 30% ширины. На узком
           экране — друг под другом. */
        .hotel-page-booking { display: grid; grid-template-columns: minmax(0, 1fr) 30%; gap: 1.5rem; margin-bottom: 1.5rem; }
        /* Форма поиска на странице гостиницы убрана — просил владелец: даты и гости
           правятся в форме «Даты и гости» ниже, а повторный поиск отсюда только
           уводил со страницы. Мобильная строка скрыта целиком: оставшаяся в ней
           круглая кнопка ИИ-помощника висела одна на пустой полосе и дублировала
           такую же иконку в шапке. Календарю и попапу гостей скрытие не мешает:
           на время выбора hotel-booking.js физически переносит их в форму
           «Даты и гости», которая видна. */
        .ya-tabs, .ya-search-bar, .ya-mobile-search-row { display: none !important; }
        /* min-width: 0 у самих колонок — вторая страховка от того же: содержимое с большой
           собственной шириной (ряд карточек, длинное название) не должно раздвигать сетку,
           оно должно прокручиваться внутри себя. */
        .hotel-page-dates, .hotel-page-where { min-width: 0; }
        /* Поля .ya-field, календарь и попап гостей — готовые, из формы поиска
           (search-form.css). Здесь только раскладка строки: сам по себе .ya-field ширины не
           имеет, в форме её задаёт контейнер. */
        /* Жёлтая рамка вокруг формы — просил владелец: на странице гостиницы это
           единственное, что человек правит руками, и теряться среди фотографий, цен и
           удобств она не должна. Цвет тот же, что у звёзд оценки в отзывах (#f59e0b):
           заводить на сайте второй жёлтый незачем.

           Отступ внутри — чтобы поля не упирались в рамку. На всплывающие календарь и
           выбор гостей рамка не влияет: они лежат абсолютно и из коробки выходят как
           выходили (overflow здесь не задан). */
        .hp-booking-form {
            display: flex; flex-wrap: wrap; align-items: center; gap: .5rem;
            padding: .5rem; border: 2px solid #f59e0b; border-radius: .875rem;
        }
        /* Компактные поля, просил владелец. Готовые .ya-field из формы поиска — в две
           строки: мелкая подпись заглавными («ВЫБРАТЬ ДАТЫ») и под ней значение. На
           главной это уместно, там поле одно из четырёх и подсказка нужна. Здесь полей
           два, и что в них лежит, видно по самим значениям: «4 – 5 нояб» и «2 взрослых»
           подписи не требуют. Поэтому подпись убрана, а поле стало строкой.

           Высота формы от этого вдвое меньше, и на телефоне она больше не занимает экран:
           человек пришёл смотреть номера, а не форму. */
        .hp-booking-form .ya-field {
            position: relative; flex: 1 1 8rem; min-width: 0; margin: 0;
            gap: .5rem; padding: .375rem .75rem; min-height: 2.375rem;
            border: 1px solid #e2e8f0; border-radius: .625rem; background: #fff;
        }
        .hp-booking-form .ya-field-text label { display: none; }
        /* Значение в одну строку: длинный диапазон («28 дек – 11 янв») упёрся бы в иконку
           и перенёсся, а поле от этого стало бы вдвое выше — ровно то, от чего уходим. */
        .hp-booking-form .ya-field-text {
            font-size: .9375rem; color: #0f172a;
            white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
        }
        /* Иконка справа и приглушённая: слева она отбирала место у значения и читалась
           как главное в поле, хотя главное — дата. */
        .hp-booking-form .ya-field-icon { order: 2; flex: none; display: flex; color: #94a3b8; }
        .hp-booking-form .ya-field-icon svg { width: 1.0625rem; height: 1.0625rem; fill: currentColor; }
        /* min-width: 0 — в site.css у кнопки поиска на узких экранах стоит min-width: 55%,
           и она не давала поставить себя рядом с полем гостей: 55% ширины формы плюс поле
           не помещались, и кнопка уезжала на третью строку. Здесь форма своя и узкая, эта
           подпорка ей не нужна. */
        .hp-booking-form .ya-search-btn {
            flex: 0 0 auto; width: auto; min-width: 0; margin: 0;
            padding: .375rem 1.25rem; min-height: 2.375rem; border-radius: .625rem;
        }
        /* Ожидание новой страницы: закрыли календарь — форма уходит на сервер сама, и
           пока он идёт к партнёру за ценами, экран стоит прежний. Поэтому форма
           приглушается, а на месте иконки календаря крутится спиннер — иначе кажется,
           что клик не приняли, и человек жмёт ещё раз.

           Крутилка общая, @keyframes btn-spin из footer.css: там же её заводит спиннер в
           нажатой кнопке, и вторых таких же правил заводить незачем.

           pointer-events: none — второй клик по полю уже ничего не даст, а календарь
           поверх уходящей страницы выглядел бы как приглашение выбрать ещё раз. */
        .hp-booking-form.is-loading { pointer-events: none; opacity: .6; }
        .hp-booking-form.is-loading #hpDateField .ya-field-icon svg { display: none; }
        .hp-booking-form.is-loading #hpDateField .ya-field-icon::after {
            content: "";
            width: 1.0625rem; height: 1.0625rem;
            border: 2px solid currentColor; border-right-color: transparent;
            border-radius: 50%;
            animation: btn-spin .6s linear infinite;
        }
        /* Кому анимации мешают — крутим медленно, но показываем: это не украшение, а
           единственный признак, что выбор принят. Так же сделано у кнопок в footer.css. */
        @media (prefers-reduced-motion: reduce) {
            .hp-booking-form.is-loading #hpDateField .ya-field-icon::after { animation-duration: 2s; }
        }
        /* Цены в клетках календаря (их дорисовывает hotel-booking.js). Клетка из строки
           становится столбиком: число сверху, цена под ним мелким и зелёным — цена это
           хорошая новость, а «мест нет» в календаре выражается её отсутствием.

           Высота чуть больше прежней: в 2.25rem число и цена слипались. Правило местное,
           под формой этой страницы, — календарь общий с формой поиска на других
           страницах, и там клетки остаются прежними. */
        .hp-booking-form .ya-cal-day {
            flex-direction: column; gap: .0625rem; height: 2.75rem; line-height: 1.1;
        }
        .hp-cal-price { font-size: .625rem; font-weight: 600; color: #15803d; }
        /* Цвет клетки: зелёная — места есть (и в ней цена), красная — партнёр ответил, что
           мест нет. День, по которому партнёр промолчал, остаётся без цвета: соврать
           «мест нет» там, где мы просто не дозвонились, нельзя.

           :not(.selected):not(.in-range) — выбранные сутки и всё между ними уже покрашены
           своим цветом, и он важнее: это ответ на «что я выбрал», а не на «что свободно». */
        .hp-booking-form .ya-cal-day.is-free:not(.selected):not(.in-range) {
            background: #ecfdf5;
        }
        .hp-booking-form .ya-cal-day.is-busy:not(.selected):not(.in-range) {
            background: #fef2f2; color: #b91c1c;
        }
        /* В выбранной клетке и внутри интервала фон тёмный: зелёное на нём не читается. */
        .ya-cal-day.selected .hp-cal-price,
        .ya-cal-day.in-range .hp-cal-price { color: inherit; }
        /* Подпись над сеткой: без неё число в клетке не говорит, за что оно. */
        .hp-cal-note { margin: 0 0 .5rem; font-size: .75rem; color: #64748b; }

        /* На телефоне: даты во всю ширину, под ними гости и «Найти» в одну строку. Три
           поля подряд там не помещаются, а стопка из трёх — это снова высокая форма. */
        @media (max-width: 560px) {
            .hp-booking-form .ya-field-dates { flex: 1 1 100%; }
            .hp-booking-form .ya-field-guests { flex: 1 1 8rem; }
            .hp-booking-form .ya-search-btn { flex: 1 1 6rem; }
        }
        .hp-booking-empty { color: #64748b; font-size: .9375rem; }

        /* Свободные номера на сегодня — блок приезжает отдельным запросом
           (HotelRooms.ashx), разметку собирает HotelsApp.HotelRoomsBlock. Карточка номера
           повторяет то, что показывает партнёр: фотография, название, кровати, площадь с
           удобствами, условия тарифа и справа цена с кнопкой. */
        /* Пояснение гида про метро. Рамка и бледный фон: это не наш текст, а ответ
           модели по нашим данным, и выделять его как цитату честнее, чем выдавать за
           справку сайта. Пустой слот места не занимает. */
        .hp-guide { margin-top: .75rem; }
        .hp-guide:empty { margin: 0; }
        .hp-guide-title { margin: 0 0 .5rem; font-size: 1.0625rem; font-weight: 700; color: #0f172a; }
        .hp-guide-body {
            padding: .75rem .875rem; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc; color: #334155; font-size: .9375rem; line-height: 1.5;
        }
        .hp-guide-body p { margin: 0; }
        .hp-guide-body p + p { margin-top: .5rem; }
        .hp-guide-note { margin: .375rem 0 0; font-size: .75rem; color: #94a3b8; }
        /* Скелетон на время ожидания: текст пишет модель, и на холодную это секунды.
           Ставит его скрипт и только когда знает, что спрашивать есть о чём (см.
           loadGuide в hotel-booking.js) — иначе переливание на миг увидел бы каждый, кто
           пришёл на гостиницу не со станции.

           Коробка та же, что у готового пояснения: когда текст приедет, ничего не
           дёрнется. Переливание — общее, .skeleton-block из footer.css. */
        .hp-guide-skeleton {
            display: flex; flex-direction: column; gap: .5rem;
            padding: .75rem .875rem; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc;
        }
        .hp-guide-skeleton-title { height: 1.0625rem; width: 55%; }
        .hp-guide-skeleton-line { height: .875rem; width: 100%; }
        .hp-guide-skeleton-line.is-short { width: 70%; }

        /* Жильё рядом: список строк «снимок — название, оценка, расстояние — цена».
           Пустой слот места не занимает, как у номеров и полосы цен. */
        .hp-nearby { margin-top: 1.5rem; }
        .hp-nearby:empty { margin: 0; }
        /* Кегль, вес и цвет — в общем правиле заголовков ниже, здесь только отступ. */
        .hp-nearby-title { margin: 0 0 .625rem; }
        .hp-nearby-list { margin: 0; padding: 0; list-style: none; display: flex; flex-direction: column; gap: .5rem; }
        .hp-nearby-link {
            display: flex; align-items: center; gap: .75rem;
            padding: .5rem; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #fff; color: inherit; text-decoration: none;
        }
        .hp-nearby-link:hover { background: #f8fafc; }
        /* Снимок фоном, а не <img>: в ответе выдачи он приходит одним адресом, а коробка
           тут всегда одного размера — обрезка по центру делается фоном сама. */
        .hp-nearby-photo {
            flex: none; width: 3.5rem; height: 3.5rem; border-radius: .5rem;
            background: #f1f5f9 center/cover no-repeat;
        }
        /* min-width: 0 — иначе длинное название не даст строке ужаться и выдавит цену. */
        .hp-nearby-text { display: flex; flex-wrap: wrap; align-items: baseline; gap: .125rem .5rem; min-width: 0; flex: 1 1 auto; }
        .hp-nearby-name { flex: 1 1 100%; font-size: .9375rem; font-weight: 600; color: #0f172a; }
        .hp-nearby-meta { display: flex; align-items: baseline; gap: .5rem; font-size: .8125rem; color: #64748b; }
        .hp-nearby-rating { font-weight: 600; color: #0f172a; }
        .hp-nearby-price { margin-left: auto; font-size: .9375rem; font-weight: 700; color: #0f172a; white-space: nowrap; }
        .hp-nearby-price.is-empty { font-weight: 600; color: #dc2626; }

        /* Полоса «Цены на соседние даты». Пустой слот места не занимает, как у номеров. */
        .hp-dates { margin-top: 1.25rem; }
        .hp-dates:empty { margin: 0; }
        /* Отступа снизу нет: его держит padding-top у ряда карточек (под пометку
           «Ваши даты»). Кегль и вес — в общем правиле заголовков ниже. */
        .hp-dates-title { margin: 0; }
        /* Карточки едут в ряд с горизонтальной прокруткой: их семь, в колонку они не
           влезают ни на телефоне, ни на десктопе. Стрелки показывает скрипт и только
           когда есть куда ехать. */
        .hp-dates-strip { position: relative; min-width: 0; }
        .hp-dates-track {
            display: flex; gap: .5rem; overflow-x: auto; scroll-behavior: smooth;
            scroll-snap-type: x proximity; padding-bottom: .25rem;
            /* Отступ сверху — под пометку «Ваши даты»: она висит выше края карточки, а
               горизонтальная прокрутка обрезает и то, что вылезает вверх. */
            padding-top: .75rem;
            /* Полоса прокрутки под карточками не нужна: ряд и так читается как ряд. */
            scrollbar-width: none;
        }
        .hp-dates-track::-webkit-scrollbar { display: none; }
        .hp-dates-card {
            position: relative; flex: none; width: 8.5rem; scroll-snap-align: start;
            display: flex; flex-direction: column; gap: .125rem;
            padding: .625rem .75rem; border-radius: .75rem; border: 1px solid transparent;
            background: #f1f5f9; color: inherit; text-decoration: none;
        }
        a.hp-dates-card:hover { background: #e2e8f0; }
        /* Свои сутки — белая карточка в рамке, как у партнёра: ряд одинаково серых
           прямоугольников не показывал бы, где человек сейчас. */
        .hp-dates-card.is-current { background: #fff; border-color: #0f172a; }
        .hp-dates-badge {
            position: absolute; top: -.625rem; left: .5rem;
            padding: .0625rem .375rem; border-radius: 999px;
            background: #0f172a; color: #fff; font-size: .6875rem; white-space: nowrap;
        }
        .hp-dates-range { font-size: .8125rem; color: #334155; white-space: nowrap; }
        .hp-dates-price { font-size: 1.0625rem; font-weight: 700; color: #0f172a; white-space: nowrap; }
        /* «Нет мест» в карточке — на месте цены и так же заметно: это ответ про эти
           сутки, и бледнеть рядом с ценами соседних дат ему незачем. Тот же красный, что
           у строки вместо списка номеров. */
        .hp-dates-price.is-empty { font-size: .9375rem; font-weight: 700; color: #dc2626; }
        .hp-dates-week { font-size: .75rem; color: #94a3b8; white-space: nowrap; }
        /* Скелетон полосы: те же карточки, но вместо строк — переливающиеся полоски
           (.skeleton-block живёт в footer.css и используется на выдаче). Размеры подогнаны
           под настоящие строки, чтобы при подмене разметки ничего не дёрнулось. */
        .hp-dates-card.is-skeleton { pointer-events: none; }
        /* Высоты полосок — не размер шрифта, а высота СТРОКИ, которую они заменяют
           (примерно 1,4 кегля): иначе карточка-скелетон ниже настоящей, и в момент
           подмены страница подпрыгивает. Отступы между полосками те же, что у строк. */
        .hp-dates-skeleton-range { height: 1.125rem; width: 85%; }
        .hp-dates-skeleton-price { height: 1.5rem; width: 60%; }
        .hp-dates-skeleton-week { height: 1rem; width: 45%; }
        /* Стрелки поверх ряда — как у галереи номера, и по той же причине: на телефоне
           наведения нет, и спрятанные стрелки означали бы ряд, о котором никто не узнает. */
        .hp-dates-nav {
            position: absolute; top: 50%; transform: translateY(-50%);
            width: 1.75rem; height: 1.75rem; padding: 0; border: 1px solid #e2e8f0;
            border-radius: 50%; background: #fff; color: #0f172a;
            font: inherit; font-size: 1.125rem; line-height: 1; cursor: pointer;
            box-shadow: 0 1px 4px rgba(15, 23, 42, .15);
        }
        .hp-dates-nav:hover { background: #f8fafc; }
        .hp-dates-prev { left: -.5rem; }
        .hp-dates-next { right: -.5rem; }

        /* Пустой слот места не занимает: пока номера не приехали, отступа под ними быть
           не должно (:empty снимает и margin). Когда разметка встанет, правило перестанет
           действовать само. */
        .hp-rooms { margin-top: 1.25rem; }
        .hp-rooms:empty { margin: 0; }
        /* Заголовки блоков страницы — одного роста и одного веса: номера, цены на
           соседние даты и жильё рядом стоят друг под другом, и прыгающий кегль читался бы
           как разные по важности вещи. Перед «Свободными номерами» зелёная точка с
           ореолом: это блок про наличие, и точка говорит о нём раньше текста. */
        .hp-rooms-title, .hp-dates-title, .hp-nearby-title {
            font-size: 1.1875rem; font-weight: 700; color: #0f172a;
        }
        .hp-rooms-title { display: flex; align-items: center; gap: .5rem; margin: 0 0 .375rem; }
        .hp-rooms-title::before {
            content: ''; flex: none; width: .5625rem; height: .5625rem; border-radius: 50%;
            background: #22c55e; box-shadow: 0 0 0 .25rem rgba(34, 197, 94, .18);
        }
        /* Условия, по которым посчитаны все цены ниже, — плашками, а не серой строкой.
           Сутки голубые, гости нейтральные, «за всё проживание» зелёная: это та плашка,
           ради которой подпись и существует, и теряться ей нельзя. */
        .hp-rooms-terms { display: flex; flex-wrap: wrap; gap: .375rem; margin: 0 0 .75rem; }
        .hp-rooms-term {
            padding: .1875rem .5rem; border-radius: 999px;
            background: #f1f5f9; color: #334155; font-size: .8125rem; font-weight: 500;
        }
        .hp-rooms-term.is-dates { background: #eff6ff; color: #1d4ed8; }
        .hp-rooms-term.is-note { background: #f0fdf4; color: #15803d; }
        /* Часы заезда и выезда — тем же рядом, но без заливки: это справка, а не условие
           цены, и спорить за внимание с датами и «за всё проживание» ей незачем. */
        .hp-rooms-term.is-time { background: none; border: 1px solid #e2e8f0; color: #475569; }
        /* «На эти даты мест нет» — вместо списка номеров. Рамкой, а не голой строкой:
           пустое место под заголовком читается как недогрузившийся блок.

           Цветом и покрупнее, просил владелец: серая строчка под серым подзаголовком
           терялась, а это главный ответ страницы на выбранные даты. Красный здесь по
           делу — он о состоянии («мест нет»), а не об ошибке сайта. */
        .hp-rooms-empty {
            margin: 0; padding: .875rem 1rem;
            border: 1px solid #fecaca; border-radius: .75rem; background: #fef2f2;
            font-size: 1.0625rem; font-weight: 600; color: #b91c1c;
        }
        /* Партнёр не ответил — это другое: не состояние гостиницы, а наша заминка.
           Поэтому янтарный, как предупреждение, а не красный, как отказ. */
        .hp-rooms-empty.is-unknown { border-color: #fde68a; background: #fffbeb; color: #92400e; }
        .hp-rooms-list { margin: 0; padding: 0; list-style: none; display: flex; flex-direction: column; gap: .75rem; }
        /* Номер — отдельная карточка: сверху шапка (фото, название, кровати, удобства),
           под ней строки тарифов. Так же устроена карточка у партнёра, и так видно главное:
           тарифы относятся к одному и тому же номеру, а не к разным. */
        .hp-room {
            display: flex; flex-direction: column;
            border: 1px solid #e2e8f0; border-radius: .75rem; background: #fff; overflow: hidden;
        }
        .hp-room-head { display: flex; align-items: flex-start; gap: .875rem; padding: .875rem; }
        /* Галерея номера: один снимок в коробке, стрелки и счётчик. Листает
           hotel-booking.js, подменяя src. flex: none — иначе длинное название сожмёт
           коробку в полоску. */
        .hp-room-gallery { flex: none; position: relative; width: 10rem; }
        /* object-fit: cover — пропорции у партнёрских снимков разные, а коробка одна.
           display: block убирает зазор под картинкой от строчного бокса. */
        .hp-room-photo {
            display: block; width: 100%; height: 7.5rem;
            object-fit: cover; border-radius: .5rem; background: #f1f5f9;
        }
        /* Стрелки поверх снимка. Видны всегда, а не по наведению: на телефоне наведения
           нет вовсе, и спрятанные стрелки означали бы галерею, о которой никто не узнает. */
        .hp-room-nav {
            position: absolute; top: 50%; transform: translateY(-50%);
            width: 1.5rem; height: 1.5rem; padding: 0; border: none;
            border-radius: 50%; background: rgba(15, 23, 42, .55); color: #fff;
            font: inherit; font-size: 1rem; line-height: 1; cursor: pointer;
        }
        .hp-room-nav:hover { background: rgba(15, 23, 42, .8); }
        .hp-room-prev { left: .25rem; }
        .hp-room-next { right: .25rem; }
        .hp-room-count {
            position: absolute; right: .25rem; bottom: .25rem;
            padding: 0 .3125rem; border-radius: .25rem;
            background: rgba(15, 23, 42, .55); color: #fff; font-size: .6875rem;
        }
        /* min-width: 0 — иначе длинное название номера не даст строке ужаться. */
        .hp-room-text { display: flex; flex-direction: column; gap: .5rem; min-width: 0; flex: 1 1 auto; }
        .hp-room-name { margin: 0; font-size: 1.0625rem; font-weight: 700; color: #0f172a; line-height: 1.3; }
        /* Что в номере — одной строкой плашек: кровати, площадь, удобства. Плашками, а
           не списком с галочками, просил владелец: список занимал четыре строки там, где
           хватает одной, и отодвигал цены вниз.

           Кровати своим цветом и первыми: в номере это главное, остальное —
           подробности. */
        .hp-room-facts { margin: 0; padding: 0; list-style: none; display: flex; flex-wrap: wrap; gap: .25rem; }
        .hp-room-chip {
            padding: .125rem .4375rem; border-radius: .375rem;
            background: #f1f5f9; color: #475569; font-size: .8125rem;
        }
        .hp-room-chip.is-bed { background: #eff6ff; color: #1d4ed8; font-weight: 500; }

        /* Тарифы номера. Каждый — своя строка: слева питание и условия, справа цена,
           дальше кнопка. Разделитель сверху, а не рамка вокруг: строки принадлежат одному
           номеру и обводка у каждой разрывала бы карточку на куски. */
        .hp-room-offers { margin: 0; padding: 0; list-style: none; }
        .hp-room-offer {
            display: flex; align-items: center; gap: .875rem;
            padding: .75rem .875rem; border-top: 1px solid #f1f5f9; background: #fff;
        }
        .hp-room-offer-text { display: flex; flex-direction: column; align-items: flex-start; gap: .1875rem; min-width: 0; flex: 1 1 auto; }
        .hp-room-note { font-size: .8125rem; color: #64748b; }
        /* Питание цветной пометкой: зелёным — с питанием, жёлтым — без. Класс ставит
           HotelRoomsBlock.MealClass; нераспознанную формулировку он оставляет без класса,
           и она остаётся серой — красить наугад то, что про еду, нельзя. */
        .hp-room-meal {
            padding: .0625rem .375rem;
            border-radius: .375rem;
            font-size: .8125rem;
            color: #64748b;
        }
        .hp-room-meal.is-meal { background: #ecfdf5; color: #047857; }
        .hp-room-meal.is-nomeal { background: #fef3c7; color: #92400e; }
        /* Условия отмены — такой же пометкой, что и питание: оба про тариф. Зелёным, когда
           деньги вернут, янтарным, когда нет. Янтарный, а не красный: «без возврата» это
           условие тарифа, часто самого дешёвого, а не ошибка; красным на этой странице
           помечается только «мест нет». Незнакомый признак остаётся серым. */
        .hp-room-refund {
            display: inline-flex; align-items: center; gap: .25rem;
            padding: .0625rem .375rem;
            border-radius: .375rem;
            font-size: .8125rem;
            color: #64748b;
        }
        .hp-room-refund.is-free { background: #ecfdf5; color: #047857; }
        .hp-room-refund.is-strict { background: #fffbeb; color: #92400e; }
        /* Знак вопроса рядом с пометкой — как у партнёра: под ним правила отмены по шагам.
           Кнопка, а не значок: её можно нажать пальцем и достать с клавиатуры. */
        .hp-room-refund-q {
            flex: none; width: 1.0625rem; height: 1.0625rem; padding: 0;
            border: 1px solid currentColor; border-radius: 50%;
            background: none; color: inherit;
            font: inherit; font-size: .6875rem; line-height: 1;
            cursor: pointer; opacity: .75;
        }
        .hp-room-refund-q:hover, .hp-room-refund-q:focus { opacity: 1; }
        /* Правила раскрываются на месте, под строкой тарифа, пока кнопка в фокусе. Не
           всплывающим окном: карточка номера обрезает всё, что из неё торчит (overflow:
           hidden ради скруглённых углов), и в нижних строках окно было бы срезано. */
        .hp-room-refund-rules {
            display: none; max-width: 100%;
            margin: .125rem 0;
            padding: .5rem .625rem;
            border-radius: .5rem; background: #f8fafc;
            font-size: .8125rem; color: #0f172a;
        }
        .hp-room-refund:focus-within + .hp-room-refund-rules { display: block; }
        .hp-room-refund-head { display: block; margin: 0 0 .375rem; font-weight: 600; }
        /* Полоска слева — зелёная у бесплатной отмены, розовая у невозвратного шага: то же
           разделение цветом, что и в самой пометке, и так же, как показывает партнёр. */
        .hp-room-refund-rule { display: block; padding-left: .5rem; border-left: 3px solid #cbd5e1; }
        .hp-room-refund-rule + .hp-room-refund-rule { margin-top: .375rem; }
        .hp-room-refund-rule.is-free { border-left-color: #22c55e; }
        .hp-room-refund-rule.is-strict { border-left-color: #f43f5e; }
        .hp-room-refund-what { display: block; }
        .hp-room-refund-when { display: block; color: #475569; }
        /* Цена, старая цена и «за N ночей» — столбцом по правому краю, кнопка отдельно
           справа от них: так же, как в карточке партнёра. */
        .hp-room-buy {
            flex: none; display: flex; flex-direction: column; align-items: flex-end; gap: .0625rem;
            text-align: right;
        }
        /* white-space: nowrap — цена не должна переноситься между числом и знаком валюты. */
        .hp-room-price { font-size: 1.125rem; font-weight: 700; color: #0f172a; white-space: nowrap; }
        .hp-room-old { font-size: .8125rem; color: #94a3b8; white-space: nowrap; }
        .hp-room-sale {
            display: inline-block; padding: 0 .25rem; border-radius: .25rem;
            background: #fee2e2; color: #b91c1c; font-weight: 600;
        }
        .hp-room-per { font-size: .75rem; color: #94a3b8; }
        .hp-room-book {
            flex: none; display: inline-block; padding: .5rem 1rem;
            background: #4f46e5; color: #fff; font-weight: 600; font-size: .875rem;
            border-radius: .625rem; text-decoration: none; white-space: nowrap;
        }
        .hp-room-book:hover { background: #4338ca; text-decoration: none; }
        /* «Ещё N тарифов» — последней строкой, когда показали не все. */
        .hp-room-offer.is-more { padding: .5rem .875rem; }
        .hp-room-more { font-size: .8125rem; font-weight: 600; color: #4f46e5; text-decoration: none; }
        .hp-room-more:hover { text-decoration: underline; }

        /* На телефоне фотография уже, а цена с кнопкой уезжают под условия тарифа: в одну
           строку всё это не помещается. */
        @media (max-width: 560px) {
            .hp-room-gallery { width: 5.5rem; }
            .hp-room-photo { height: 4.5rem; }
            /* В коробке 88 пикселей стрелки закрыли бы собой снимок: на телефоне листают
               счётчиком не глядя, поэтому остаётся он один, а листание — по самому снимку
               (см. hotel-booking.js). */
            .hp-room-nav { display: none; }
            /* flex-basis: 0 вместо auto — иначе длинное название номера раздувает колонку
               по max-content, она не влезает рядом с фотографией и переносится под неё,
               оставляя справа от снимка пустое место. */
            .hp-room-text { flex-basis: 0; }
            .hp-room-offer { flex-wrap: wrap; gap: .5rem; }
            .hp-room-offer-text { flex-basis: 100%; }
            .hp-room-buy { flex-direction: row; align-items: baseline; gap: .5rem; }
            .hp-room-book { margin-left: auto; }
        }

        .hp-map-wrap { border: 1px solid #e2e8f0; border-radius: .75rem; overflow: hidden; background: #fff; }
        /* Карта — кнопка: по клику открывается большая в модалке. Поэтому сбрасываем всё
           кнопочное оформление и возвращаем блочную раскладку. */
        /* Высота вдвое меньше прежней: было 260px. Это превью — рассматривать карту идут
           в модалку по клику. */
        .hp-map {
            display: block; position: relative; width: 100%; height: 130px; padding: 0; border: none;
            background: #eef2f7; cursor: pointer; font: inherit; color: inherit;
        }
        /* Прозрачный слой поверх превью: по нему приходит касание. Без него на телефоне
           карта по нажатию не открывалась — касание забирали себе Яндекс.Карты (ради
           перетаскивания), и до кнопки оно не доходило. Слой кладёт hotel-booking.js
           (addMapTapLayer) после того, как карта нарисована.

           z-index большой намеренно: свои слои Яндекс.Карты рисуют внутри этой же кнопки,
           и слой должен быть выше них всех. position: relative у кнопки держит их в одной
           стопке, поэтому за пределы блока это число не выходит. */
        .hp-map-tap { position: absolute; inset: 0; z-index: 2000; cursor: pointer; }
        /* Карта не загрузилась — коробку убираем, адрес под ней остаётся на месте. */
        .hp-map.is-failed { display: none; }
        .hp-map-address { padding: .625rem .875rem; font-size: .9375rem; color: #334155; }

        /* Модалка с большой картой. Своя, а не галерейная .hp-modal: та живёт в footer.css и
           заточена под фото на тёмном фоне, здесь нужен светлый лист во весь экран. */
        .hp-map-modal {
            position: fixed; inset: 0; z-index: 1000; display: none;
            background: rgba(15, 23, 42, .55);
        }
        .hp-map-modal.is-open { display: block; }
        .hp-map-modal-inner {
            position: absolute; inset: 2rem; border-radius: 1rem; overflow: hidden;
            background: #fff; display: flex; flex-direction: column;
        }
        .hp-map-modal-head {
            display: flex; align-items: center; gap: 1rem;
            padding: .875rem 1.125rem; border-bottom: 1px solid #e2e8f0;
        }
        .hp-map-modal-title { font-size: 1rem; color: #334155; }
        .hp-map-modal-close {
            margin-left: auto; width: 2.25rem; height: 2.25rem; flex: 0 0 auto;
            border: none; border-radius: 999px; background: #f1f5f9; color: #0f172a;
            font-size: 1.375rem; line-height: 1; cursor: pointer;
        }
        .hp-map-modal-close:hover { background: #e2e8f0; }
        .hp-map-big { flex: 1 1 auto; min-height: 0; }

        @media (max-width: 760px) {
            /* minmax(0, 1fr), а НЕ 1fr. Разница не косметическая: 1fr это minmax(auto, 1fr),
               и колонка не ужимается ниже min-content своего содержимого. Внутри лежит
               полоса цен на соседние даты — ряд из семи карточек с горизонтальной
               прокруткой, его min-content около тысячи пикселей. На телефоне колонка
               растягивалась до него, и вся страница ехала вбок: форма, цены и список
               номеров обрезались по правому краю. На десктопе этого не было — там в
               grid-template-columns minmax(0, 1fr) стоял с самого начала. */
            .hotel-page-booking { grid-template-columns: minmax(0, 1fr); gap: 1rem; }
            .hp-map { height: 100px; }
            .hp-map-modal-inner { inset: .75rem; }
        }
        .hotel-page-facts { display: flex; flex-wrap: wrap; gap: .5rem; margin-bottom: 1.25rem; }
        .hotel-page-fact {
            border: 1px solid #e2e8f0; border-radius: .5rem; padding: .5rem .75rem;
            font-size: .875rem; color: #334155; background: #fff;
        }
        .hotel-page-fact b { font-weight: 600; }
        .hotel-page-amenities { display: flex; flex-wrap: wrap; gap: .375rem; margin-bottom: 1.5rem; }
        .hotel-page-amenity {
            border: 1px solid #e2e8f0; border-radius: 999px; padding: .375rem .75rem;
            font-size: .8125rem; color: #334155; background: #fff;
        }
        .hotel-page-amenity.is-important { border-color: #bfdbfe; background: #eff6ff; color: #1d4ed8; }
        .hotel-page-amenity-group { margin-bottom: 1rem; }
        .hotel-page-amenity-group-name { font-size: .875rem; font-weight: 600; color: #0f172a; margin-bottom: .375rem; }
        /* Рядом: метро и остановки из location_features. */
        .hotel-page-nearby { list-style: none; padding: 0; margin: 0 0 1.5rem; }
        .hotel-page-nearby li {
            display: flex; flex-wrap: wrap; align-items: baseline; gap: .5rem;
            padding: .5rem 0; border-bottom: 1px solid #f1f5f9; font-size: .9375rem; color: #334155;
        }
        .hotel-page-nearby li:last-child { border-bottom: 0; }
        .hotel-page-metro-dot {
            width: .625rem; height: .625rem; border-radius: 50%;
            display: inline-block; flex: 0 0 auto; background: #94a3b8;
        }
        .hotel-page-nearby-line { color: #64748b; font-size: .8125rem; }
        .hotel-page-nearby-distance { margin-left: auto; color: #0f172a; font-weight: 600; white-space: nowrap; }
        /* Кафе и рестораны рядом: тот же список, что и выше, только названия — ссылки на
           лендинги заведений. Своих отступов и рамок блоку не нужно, он берёт их у
           .hotel-page-nearby; здесь только вид самой ссылки. */
        .hotel-page-food a { color: #1d4ed8; text-decoration: none; }
        .hotel-page-food a:hover { text-decoration: underline; }
        /* Оценки по сторонам: заполненная полоска на positive_percent процентов. */
        .hotel-page-teaser {
            background: #f0fdf4; border: 1px solid #bbf7d0; border-radius: .625rem;
            padding: .625rem .875rem; color: #166534; font-size: .9375rem; margin-bottom: 1rem;
        }
        .hotel-page-features { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: .625rem 1.25rem; margin-bottom: 1.5rem; }
        .hotel-page-feature-name { display: flex; justify-content: space-between; gap: .5rem; font-size: .875rem; color: #334155; margin-bottom: .25rem; }
        .hotel-page-feature-name b { font-weight: 600; color: #0f172a; }
        .hotel-page-feature-bar { height: .375rem; border-radius: 999px; background: #e2e8f0; overflow: hidden; }
        .hotel-page-feature-bar span { display: block; height: 100%; border-radius: 999px; background: #22c55e; }
        .hotel-page-book {
            display: inline-block; background: #2563eb; color: #fff; text-decoration: none;
            border-radius: .625rem; padding: .75rem 1.5rem; font-size: 1rem; font-weight: 600;
        }
        .hotel-page-book:hover { background: #1d4ed8; }
        .hotel-page-section-title { font-size: 1.125rem; margin: 0 0 .5rem; }

        /* ---- Меню разделов (hp-nav) ---- */

        /* Липнет к верху: страница длинная, и меню нужно там, где человек читает, а не
           там, где оно нарисовано. Шапка сайта не липкая, перекрыть её нечем.

           Фон непрозрачный и своя тень снизу: под меню проезжает содержимое страницы, и
           без фона строчки просвечивали бы сквозь ссылки. */
        .hp-nav {
            position: sticky; top: 0; z-index: 30;
            display: flex; gap: .25rem; margin: 1rem 0 0;
            padding: .5rem 0;
            background: #fff;
            box-shadow: 0 1px 0 #e2e8f0;
            /* На телефоне пунктов больше, чем влезает: ряд прокручивается пальцем, а не
               ломается на две строки — ломаная шапка прыгала бы при прокрутке страницы. */
            overflow-x: auto;
            -webkit-overflow-scrolling: touch;
            scrollbar-width: none;
        }
        .hp-nav::-webkit-scrollbar { display: none; }
        .hp-nav-link {
            flex: 0 0 auto;
            padding: .375rem .75rem; border-radius: 999px;
            font-size: .875rem; line-height: 1.25rem; color: #334155; text-decoration: none;
            white-space: nowrap;
        }
        .hp-nav-link:hover { background: #f1f5f9; text-decoration: none; }
        /* Где человек сейчас. Ставит класс hotel-booking.js по тому, какой раздел на
           экране; без скрипта подсветки просто нет, а ссылки работают. */
        .hp-nav-link.is-current { background: #eef2ff; color: #4338ca; font-weight: 600; }

        /* Чтобы липкое меню не накрывало заголовок, к которому только что перешли.
           Запас больше высоты меню: ещё немного воздуха сверху читается как «раздел
           начинается здесь». */
        .hp-nav + * , #hpWhere, #hpFeatures, #hpAround, #hpAmenities, #hpRooms, #hpReviews {
            scroll-margin-top: 4rem;
        }

        /* Плавная прокрутка — делом CSS, а не скрипта. Тем, кто просил не анимировать
           (prefers-reduced-motion), переход остаётся мгновенным: это их настройка системы,
           а не наша забота о красоте. */
        @media (prefers-reduced-motion: no-preference) {
            html { scroll-behavior: smooth; }
        }

        /* Отзывы. Слот пустой, пока они не приехали (ручка /hotelreviews.ashx), и места
           тогда не занимает — то же правило, что у номеров. */
        .hp-reviews { margin-top: 1.5rem; }
        /* Служебный блок по ?debug=1 — нарочно невзрачный, его видит только тот, кто сам
           дописал параметр в адрес. */
        .hp-debug { margin-top: 1.5rem; padding: .75rem; border: 1px dashed #cbd5e1; border-radius: .5rem; font-size: .8125rem; color: #64748b; }
        .hp-debug a { color: #2563eb; }
        .hp-reviews:empty { margin: 0; }
        .hp-reviews-total { margin: -.25rem 0 .75rem; font-size: .875rem; color: #64748b; }
        .hp-reviews-list { margin: 0 0 .75rem; padding: 0; list-style: none; display: flex; flex-direction: column; gap: .75rem; }
        .hp-review {
            padding: .875rem; background: #fff;
            border: 1px solid #e2e8f0; border-radius: .75rem;
        }
        .hp-review-head { display: flex; align-items: baseline; gap: .625rem; margin-bottom: .375rem; }
        /* Звёзды — текстом (★☆), а не иконками: набора звёзд в flaticon нет, а символы есть
           в любом шрифте. Оранжевый — тот же, что у звёзд категории в карточках. */
        .hp-review-stars { color: #f59e0b; font-size: .9375rem; letter-spacing: .0625rem; }
        .hp-review-date { font-size: .8125rem; color: #94a3b8; }
        /* Коробка под текст: длинный отзыв сворачивается, а разворачивает его кнопка
           «Читать дальше» (hotel-booking.js снимает класс). Не line-clamp: тот требует
           -webkit-box, а внутри абзацы, и в этом режиме они схлопываются. */
        .hp-review-text { position: relative; font-size: .9375rem; color: #334155; max-height: 11rem; overflow: hidden; }
        .hp-review-text.is-open { max-height: none; }
        /* Низ обрезанного текста уходит в размывку: иначе обрез приходится на середину
           строки и читается как сломанная вёрстка. Класс ставит скрипт — и только там, где
           текст правда не влез (см. initReviewTexts в hotel-booking.js). */
        .hp-review-text.is-clamped::after {
            content: ''; position: absolute; left: 0; right: 0; bottom: 0; height: 2.5rem;
            background: linear-gradient(to bottom, rgba(255, 255, 255, 0), #fff);
            pointer-events: none;
        }
        .hp-review-text p { margin: 0 0 .5rem; }
        .hp-review-text p:last-child { margin-bottom: 0; }
        .hp-review-expand {
            margin-top: .25rem; padding: 0; border: none; background: none;
            color: #2563eb; font: inherit; font-size: .875rem; cursor: pointer;
        }
        .hp-review-expand:hover { text-decoration: underline; }
        .hp-review-photos { display: flex; flex-wrap: wrap; gap: .375rem; margin-top: .5rem; }
        .hp-review-photos img {
            width: 4.5rem; height: 4.5rem; object-fit: cover;
            border-radius: .5rem; background: #f1f5f9; cursor: zoom-in;
        }
        .hp-review-votes { display: flex; gap: .75rem; margin-top: .5rem; font-size: .8125rem; color: #94a3b8; }
        /* Кнопка следующей порции — во всю ширину, как «Показать ещё» на лендингах. */
        .hp-reviews-more { margin: 0 0 .5rem; }
        .hp-reviews-more-btn {
            display: block; width: 100%; padding: .625rem;
            border: 1px solid #cbd5e1; border-radius: .625rem; background: #fff;
            font: inherit; font-size: .9375rem; color: #334155; cursor: pointer;
        }
        .hp-reviews-more-btn:hover { background: #f8fafc; }
        .hp-reviews-more-btn[disabled] { color: #94a3b8; cursor: default; }
        /* Крошки стоят внизу страницы, как на лендингах. В site.css у .breadcrumbs только
           нижний отступ, а здесь над ними идёт блок брони — без верхнего отступа цепочка
           прилипала бы к нему. */
        .hotel-page-breadcrumbs { margin-top: 1.5rem; }
    </style>

    <%-- Без JavaScript блоки, которые приезжают отдельными запросами, не приедут никогда —
         и скелетон полосы цен переливался бы вечно, обещая то, чего не будет. Прячем его
         ровно в этом случае; с включённым скриптом правило не действует. --%>
    <noscript><style>.hp-dates { display: none; }</style></noscript>

    <%-- Загрузчик РСЯ: ставится один раз на страницу, дальше им вызываются блоки.
         Рекламный блок R-A-123905-18 стоит в теле страницы под номерами. --%>
    <!-- Yandex.RTB -->
    <script>window.yaContextCb=window.yaContextCb||[]</script>
    <script src="https://yandex.ru/ads/system/context.js" async></script>
</head>
<body>
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
            <%-- ИИ-помощник. Значок тот же, что у кнопки на лендингах: облачко разговора с
                 крышей дома внутри — чтобы человек узнавал одно и то же место. --%>
            <a href="/chat" class="site-header-ai" aria-label="ИИ-помощник по подбору жилья">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"
                     stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                    <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
                    <path d="M8.4 12.2 12 9.3l3.6 2.9" />
                    <path d="M9.6 11.8v3.1h4.8v-3.1" />
                </svg>
                <span class="site-header-ai-text">ИИ-помощник</span>
            </a>

            <a href="/promocodes" class="site-header-promo">Промокоды</a>

            <a href="/wishlist" class="site-header-wishlist" aria-label="Избранное">
                ♥
                <span class="wishlist-count"></span>
            </a>
            <%-- Значок посетителя: вошёл — кружок с буквой почты и ссылкой в кабинет, не
                 вошёл — человечек со ссылкой на вход. На других страницах он выводится
                 прямо (HotelsApp.Accounts.HeaderAvatar), а здесь — подстановкой после
                 кэша: страница кэшируется целиком, и готовая разметка значка застряла бы
                 в кэше вместе с чужой почтой. См. WriteHeaderUser. --%>
            <% WriteHeaderUser() %>
        </div>
    </header>

    <div class="container hotel-page-container">
        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <h1>Гостиница</h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>
        <%-- Шапка: название со звёздами и кнопками, под ним оценка с отзывами и адресом,
             справа кнопка брони с ценой, ниже несколько удобств с иконками.

             data-map-url и скрытые .title/.price_deal/.myimg — не декорация: по ним работает
             сердечко "в избранное" (wishlist.js читает карточку именно так, см. cardData).
             Ровно та же пара атрибутов стоит на карточках выдачи, поэтому своего кода для
             избранного на этой странице не понадобилось. --%>
        <%-- Форма поиска на странице СКРЫТА (см. правило .ya-mobile-search-row и др. в
             стилях выше) — решение владельца: повторный поиск отсюда уводил со страницы,
             а даты и гости правятся в форме «Даты и гости». Сам контрол убрать нельзя:
             календарь и выбор гостей внутри неё — единственные на странице, форма
             «Даты и гости» одалживает их на время выбора (hotel-booking.js). --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="hp-head" data-map-url="<%= H(BookingUrl()) %>">
            <span class="title" style="display:none"><%= H(ResolvedHotel.Name) %></span>
            <span class="price_deal" style="display:none"><%= H(FormattedPrice()) %></span>
            <div class="myimg" style='display:none;background-image:url("<%= H(ResolvedHotel.ImageUrl) %>")'></div>

            <%-- Кнопок в шапке больше нет: «Поделиться» и сердечко избранного убрал
                 владелец — h1 должен быть во всю ширину. --%>
            <h1 class="hp-head-name">
                <%= GetPageH1() %><% Dim starsCount = EffectiveStars() %><% If starsCount > 0 Then %><span class="hp-head-stars" aria-label="Звёзд: <%= starsCount %>"><%= New String("★"c, starsCount) %></span><% End If %>
            </h1>

            <div class="hp-head-meta">
                <div class="hp-head-meta-left">
                    <% If Not String.IsNullOrEmpty(FormattedRating()) Then %>
                    <span class="hp-rating"><%= H(FormattedRating()) %></span>
                    <% End If %>
                    <% If Not String.IsNullOrEmpty(ReviewCountText()) Then %>
                    <span class="hp-head-reviews"><%= H(ReviewCountText()) %></span>
                    <% End If %>
                    <% If Not String.IsNullOrEmpty(FormattedAddress()) Then %>
                    <%-- Точка-разделитель — только когда слева от неё что-то есть. У
                         гостиницы без оценки и отзывов строка начиналась с висящей точки:
                         «· Россия, Барнаул, …». --%>
                    <% If Not String.IsNullOrEmpty(FormattedRating()) OrElse Not String.IsNullOrEmpty(ReviewCountText()) Then %>
                    <span class="hp-head-dot">·</span>
                    <% End If %>
                    <%-- Адрес в шапке ведёт на лендинг своей улицы — просил владелец.
                         Улица определяется по самому адресу и справочнику города, см.
                         HotelPage.aspx.vb.HotelStreetLink; не определилась — остаётся
                         прежнее поведение.

                         Прежнее — это кнопка, открывающая карту (обработчик вешает
                         hotel-booking.js, тот же, что на саму карту: openBigMap). Кнопкой,
                         а не ссылкой, потому что она никуда не ведёт, а открывает
                         наложение поверх страницы. Без координат остаётся обычной строкой —
                         открывать нечего.

                         Карта никуда не делась и когда адрес стал ссылкой: её открывает
                         сама карта в блоке «Где находится» ниже. Обработчик ищет кнопку по
                         id и, не найдя, просто ничего не вешает. --%>
                    <% Dim headStreetHref As String = HotelStreetHref() %>
                    <% If headStreetHref.Length > 0 Then %>
                    <a class="hp-head-address is-street" href="<%= H(headStreetHref) %>" title="<%= H(HotelStreetLinkText()) %>"><%= H(FormattedAddress()) %></a>
                    <% ElseIf Not String.IsNullOrEmpty(MapLat()) AndAlso Not String.IsNullOrEmpty(MapLng()) Then %>
                    <button type="button" class="hp-head-address is-map" id="hpHeadAddress"><%= H(FormattedAddress()) %></button>
                    <% Else %>
                    <span class="hp-head-address"><%= H(FormattedAddress()) %></span>
                    <% End If %>
                    <% End If %>
                </div>
                <% If Not String.IsNullOrEmpty(BookingUrl()) Then %>
                <a class="hp-head-cta" href="<%= H(BookingUrl()) %>" rel="nofollow noindex"><%= H(HeadBookingLabel()) %></a>
                <% End If %>
            </div>

            <%-- Пояснение гида: чем эта гостиница удобна относительно станции метро, с
                 которой на неё пришли. Место под адресом, просил владелец: адрес отвечает
                 «где это», пояснение — «удобно ли отсюда до метро», и второй вопрос идёт
                 сразу за первым.

                 Блок появляется ТОЛЬКО при переходе с лендинга метро: номер станции стоит
                 в адресе страницы, и берёт его оттуда сам скрипт (hotel-booking.js) — в
                 разметку он не попадает, иначе застрял бы в серверном кэше страницы вместе
                 с чужой станцией.

                 Пусто (204) — станции нет, она далеко или модель промолчала: тогда скрипт
                 убирает слот целиком. --%>
            <% If Not String.IsNullOrEmpty(GuideUrl()) Then %>
            <div class="hp-guide" id="hpGuide" data-guide-url="<%= H(GuideUrl()) %>"></div>
            <% End If %>

            <%-- Имя переменной намеренно отличается от имени функции. В VB регистр не
                 различается, и переменная, названная так же, как вызываемая функция,
                 оказывается инициализированной сама собой — BC30980. --%>
            <% Dim headAmenityList = HeadAmenities(4) %>
            <% If headAmenityList.Count > 0 Then %>
            <div class="hp-head-amenities">
                <% For Each headAmenity In headAmenityList %>
                <span class="hp-head-amenity"><i class="amenity-icon <%= HotelsFormat.AmenityIconClass(headAmenity.Key) %>"></i><%= H(headAmenity.Value) %></span>
                <% Next %>
            </div>
            <% End If %>
        </div>

        <%-- data-photos-url — адрес, по которому hotel-gallery.js догрузит живые фотографии
             из Яндекса и подменит ими эту мозаику. Сервер рисует её по bigdata и не ждёт
             ответа API: два HTTPS-вызова в Page_Load удлиняли отдачу документа. --%>
        <div class="hotel-page-gallery"<% If Not String.IsNullOrEmpty(GalleryPhotosUrl()) Then %> data-photos-url="<%= H(GalleryPhotosUrl()) %>"<% End If %>><%= RenderGallery() %></div>

        <%-- Меню разделов. Липнет к верху при прокрутке: страница длинная, и до отзывов с
             удобствами долистывают не все.

             Пункты собирает сервер (PageNavItems в HotelPage.aspx.vb) — ровно по тем же
             условиям, по которым ниже выводятся сами разделы, иначе пункт вёл бы в пустоту.
             Два раздела приезжают скриптом и могут не приехать (номера, отзывы) — такие
             пункты убирает hotel-booking.js, когда у ссылки не стало цели.

             Настоящие ссылки с якорями, а не кнопки со скриптом: работают без JavaScript,
             открываются в новой вкладке средним щелчком и видны поисковику как оглавление
             страницы. Плавность даёт CSS (scroll-behavior), а не код.

             Имя переменной отличается от имени функции не случайно: в VB регистр не
             различается, и одноимённая переменная заслонила бы функцию (см. выше, BC30455).
             --%>
        <% Dim navSections = PageNavItems() %>
        <% If navSections.Count > 0 Then %>
        <nav class="hp-nav" id="hpNav" aria-label="Разделы страницы">
            <% For Each navSection In navSections %>
            <a class="hp-nav-link" href="#<%= H(navSection.Key) %>" data-target="<%= H(navSection.Key) %>"><%= H(navSection.Value) %></a>
            <% Next %>
        </nav>
        <% End If %>

        <%-- Под галереей: слева даты и гости, справа карта. «Найти» перезагружает ЭТУ
             страницу на выбранные сутки: на ней теперь есть и свободные номера с ценами, и
             полоса соседних дат, и цена в кнопке — всё на выбранные даты. Раньше кнопка
             уводила к партнёру, потому что показывать у себя было нечего.

             Настоящая форма методом POST, а не переход из скрипта: сутки в адресе страница
             принимает только со своей подписью, а подписать их может лишь сервер. Он же и
             подписывает — проверяет присланное и отвечает редиректом на подписанный адрес
             (см. RedirectToSignedStay в HotelPage.aspx.vb). Тот же приём, что у формы поиска
             на /online. Заодно кнопка работает и без JavaScript.

             Карта грузится лениво, когда блок подходит к экрану. --%>
        <div class="hotel-page-booking">
            <div class="hotel-page-dates">
                <h2 class="hotel-page-section-title">Даты и гости</h2>
                <% If Not String.IsNullOrEmpty(BookingUrl()) Then %>
                <%-- data-calendar-urls — подписанные адреса ручки цен по месяцам. Цены
                     в клетках календаря рисует hotel-booking.js: он берёт отсюда адрес
                     нужного месяца и дорисовывает число под датой. Подпись считает только
                     сервер, поэтому месяцы подписаны заранее (см. CalendarUrlsJson). --%>
                <form id="hpBookingForm" class="hp-booking-form" method="post" action="<%= H(CanonicalPath()) %>" data-booking-url="<%= H(BookingUrl()) %>" data-calendar-urls="<%= H(CalendarUrlsJson()) %>">
        <div class="ya-field ya-field-dates" id="hpDateField" onclick="hpToggleCalendar(event)">
            <%-- Иконки в форме свои, рисованные: эмодзи 📅 в каждом браузере своя и цветная,
                 а рядом с ней серая иконка гостей выглядела чужой. Обе одного размера,
                 одного цвета и стоят справа — см. стили .hp-booking-form выше. --%>
            <span class="ya-field-icon">
                <svg viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="M5 1v1.5h6V1h1.5v1.5H14v12H2v-12h1.5V1H5zM3.5 6v7h9V6h-9z"/></svg>
            </span>
            <div class="ya-field-text">
                <label>Выбрать даты</label>
                <span id="hpDateDisplay">Когда едем?</span>
            </div>
            <input type="hidden" name="checkin" id="hpCheckinInput" value="<%= H(DefaultCheckInIso()) %>" />
            <input type="hidden" name="checkout" id="hpCheckoutInput" value="<%= H(DefaultCheckOutIso()) %>" />

            <%-- Своего календаря у этого поля нет: он один на страницу и живёт в форме
                 поиска сверху. По нажатию сюда его переносит hotel-booking.js
                 (hpToggleCalendar) и возвращает на место. Два календаря в одном документе
                 означали бы два одинаковых набора идентификаторов — и две сломанные формы. --%>
        </div>
        <div class="ya-field ya-field-guests" id="hpGuestsField" onclick="hpToggleGuests(event)">
            <span class="ya-field-icon">
                <svg viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="M8 1.5a3 3 0 110 6 3 3 0 010-6zm0 1.5a1.5 1.5 0 100 3 1.5 1.5 0 000-3zM2.5 14.5c0-2.9 2.46-5 5.5-5s5.5 2.1 5.5 5H12c0-2-1.74-3.5-4-3.5S4 12.5 4 14.5H2.5z"/></svg>
            </span>
            <div class="ya-field-text">
                <label>Гости</label>
                <%-- Гости — те, с которыми пришли с живого поиска (см. DefaultAdults).
                     Подпись и значения полей собирает сервер: скрипт правит их только при
                     изменении, и приехать форма должна уже правильной. --%>
                <span id="hpGuestsDisplay"><%= H(GuestsLabel()) %></span>
            </div>
            <input type="hidden" name="adults" id="hpAdultsInput" value="<%= DefaultAdults() %>" />
            <input type="hidden" name="children_ages" id="hpChildrenAgesInput" value="" />

            <%-- Выбор гостей тоже один на страницу и одалживается у формы поиска
                 (hpToggleGuests в hotel-booking.js) — по той же причине, что и календарь. --%>
        </div>
                    <%-- type="submit": форма уходит на сервер сама, и кнопка работает даже
                         если скрипт не загрузился. Кнопки внутри календаря и выбора гостей
                         объявлены type="button" и форму не отправляют. --%>
                    <button type="submit" class="ya-search-btn" id="hpBookingSubmit">Найти</button>
                </form>
                <% Else %>
                <div class="hp-booking-empty">Ссылки на бронирование у этой гостиницы нет.</div>
                <% End If %>

                <%-- Номера и цены на соседние даты стоят ВНЕ проверки на ссылку брони.
                     Раньше они лежали внутри неё вместе с формой, и у гостиницы без ссылки
                     страница молчала: ни «мест нет», ни полосы дат — только строка о том,
                     что ссылки нет. А спрашивают у партнёра они по hotel_id, ссылка брони
                     им не нужна вовсе, и ответ «мест нет» — такой же честный ответ, как
                     список номеров. --%>
                <%-- Свободные номера с ценами на сегодня. Блок приезжает отдельным
                     запросом (HotelRooms.ashx, см. data-rooms-url), а не рисуется здесь:
                     ответ партнёра — это HTTPS-вызов, и в Page_Load он задерживал бы весь
                     документ. Тот же приём, что с живыми фотографиями.

                     Разметку собирает HotelsApp.HotelRoomsBlock — одна и та же и для ручки,
                     и для любого будущего места, где она понадобится. Пустой ответ (204)
                     значит «показывать нечего», и hotel-booking.js убирает пустое место
                     целиком: заголовок «свободные номера» над пустотой читался бы как
                     «мест нет», а это другое утверждение. --%>
                <%-- Цены на соседние даты. Приезжают отдельным запросом (/hotelprices.ashx):
                     на каждые сутки свой вызов к партнёру, их до семи, и в отрисовке
                     страницы это были бы секунды ожидания документа. Пусто (204) — скрипт
                     убирает полосу целиком. Над списком номеров намеренно: сначала «когда
                     дешевле», потом «что есть на выбранные сутки».

                     Внутри слота — скелетон, и он не украшение: полоса собирается до семи
                     запросов к партнёру, на холодном кэше это секунды. Пустое место всё это
                     время читалось бы как «ничего и не будет», а когда карточки наконец
                     приезжали — страница под ними прыгала. Переливание (.skeleton-block из
                     footer.css, тот же, что у карточек выдачи) занимает место заранее и
                     говорит, что ждать есть чего.

                     Четыре карточки, а не семь: ряд прокручивается вбок, и высоту блока
                     число карточек не меняет — четырёх хватает, чтобы заполнить видимую
                     ширину, а лишние только утяжеляли бы разметку каждой страницы.

                     Заголовок в скелетоне настоящий: он же стоит и в приехавшей разметке,
                     так что при подмене ничего не дёргается. Не приехало ничего — скрипт
                     убирает слот вместе с заголовком. --%>
                <% If Not String.IsNullOrEmpty(DatesStripUrl()) Then %>
                <div class="hp-dates" id="hpDates" data-dates-url="<%= H(DatesStripUrl()) %>">
                    <h3 class="hp-dates-title">Цены на соседние даты</h3>
                    <div class="hp-dates-strip" aria-hidden="true">
                        <div class="hp-dates-track">
                            <% For skeletonCard As Integer = 1 To 4 %>
                            <span class="hp-dates-card is-skeleton">
                                <span class="skeleton-block hp-dates-skeleton-range"></span>
                                <span class="skeleton-block hp-dates-skeleton-price"></span>
                                <span class="skeleton-block hp-dates-skeleton-week"></span>
                            </span>
                            <% Next %>
                        </div>
                    </div>
                </div>
                <% End If %>

                <% If Not String.IsNullOrEmpty(RoomsUrl()) Then %>
                <div class="hp-rooms" id="hpRooms" data-rooms-url="<%= H(RoomsUrl()) %>"></div>
                <% End If %>

                <%-- Рекламный блок РСЯ R-A-123905-18. Место — под номерами и ценами: выше
                     человек ищет саму гостиницу и её цены, и реклама там мешала бы; ниже —
                     уже прочитал главное. Загрузчик (context.js) стоит в <head>. --%>
                <div class="hp-ad" style="margin:1.25rem 0">
                    <!-- Yandex.RTB R-A-123905-18 -->
                    <div id="yandex_rtb_R-A-123905-18"></div>
                    <script>
                        window.yaContextCb.push(() => {
                            Ya.Context.AdvManager.render({
                                "blockId": "R-A-123905-18",
                                "renderTo": "yandex_rtb_R-A-123905-18"
                            })
                        })
                    </script>
                </div>

                <%-- Жильё рядом. Приезжает отдельным запросом (/hotelnearby.ashx): соседей
                     ищет ещё один вызов к партнёру. Под списком номеров намеренно: это
                     ответ на «а если тут мест нет» — и ровно там, где человек об этом
                     спросит. Пусто (204) — скрипт убирает блок целиком.

                     Стоит ВНЕ проверки на ссылку брони, и это главное: именно у гостиницы,
                     которую забронировать нельзя, соседи и нужны больше всего. Раньше блок
                     лежал внутри неё, и такая страница оставалась с одной строкой «Ссылки
                     на бронирование у этой гостиницы нет» и пустой колонкой под ней. --%>
                <% If Not String.IsNullOrEmpty(NearbyUrl()) Then %>
                <div class="hp-nearby" id="hpNearby" data-nearby-url="<%= H(NearbyUrl()) %>"></div>
                <% End If %>
            </div>

            <% If Not String.IsNullOrEmpty(MapLat()) AndAlso Not String.IsNullOrEmpty(MapLng()) Then %>
            <div class="hotel-page-where" id="hpWhere">
                <h2 class="hotel-page-section-title">Где находится</h2>
                <%-- data-map-script и data-hotel — для полноэкранной карты сайта: по клику
                     открывается она, та же, что на /online и на лендингах городов (со
                     списком сбоку, фильтрами, ценами на метках и догрузкой соседей при
                     перемещении). Скрипт у неё самый большой на сайте (~104 КБ), поэтому
                     грузится только по клику — hotel-booking.js подставит его сам и, если
                     не дождётся, откроет прежнюю модалку с одной меткой.

                     data-hotel — сама гостиница в том виде, в каком скрипт обычно собирает
                     её с карточки выдачи (getAllHotels): карточки тут нет, и поля отдаёт
                     сервер (MapHotelJson). --%>
                <div class="hp-map-wrap">
                    <button type="button" id="hpMap" class="hp-map" data-lat="<%= H(MapLat()) %>" data-lng="<%= H(MapLng()) %>"
                            data-map-script="/map-fullscreen-claude.js?v=<%= HotelsFormat.AssetVersion("~/map-fullscreen-claude.js") %>"
                            data-hotel="<%= H(MapHotelJson()) %>"
                            aria-label="Открыть карту во весь экран"></button>
                    <% If Not String.IsNullOrEmpty(FormattedAddress()) Then %>
                    <div class="hp-map-address"><%= H(FormattedAddress()) %></div>
                    <% End If %>
                </div>
            </div>
            <% End If %>
        </div>

        <div class="hotel-page-facts">
            <% If Not String.IsNullOrEmpty(FormattedPrice()) Then %>
            <span class="hotel-page-fact">Цена за ночь: <b><%= H(FormattedPrice()) %></b></span>
            <% End If %>
            <% If Not String.IsNullOrEmpty(FormattedRating()) Then %>
            <span class="hotel-page-fact">Оценка гостей: <b><%= H(FormattedRating()) %></b></span>
            <% End If %>
            <% If Not String.IsNullOrEmpty(ReviewCountText()) Then %>
            <span class="hotel-page-fact">Отзывов: <b><%= H(ReviewCountText()) %></b></span>
            <% End If %>
            <% If Not String.IsNullOrEmpty(ResolvedHotel.TypeHotel) Then %>
            <%-- Подпись, а не сырое значение: у гостиниц из bigdata в type_hotel лежит
                 английский ключ ("apartment"), см. AccommTypeLabel. --%>
            <span class="hotel-page-fact">Тип: <b><%= H(AccommTypeLabel(ResolvedHotel.TypeHotel)) %></b></span>
            <% End If %>
            <% If Not String.IsNullOrEmpty(CheckInText()) Then %>
            <span class="hotel-page-fact">Заезд: <b><%= H(CheckInText()) %></b></span>
            <% End If %>
            <% If Not String.IsNullOrEmpty(CheckOutText()) Then %>
            <span class="hotel-page-fact">Выезд: <b><%= H(CheckOutText()) %></b></span>
            <% End If %>
        </div>

        <%-- Оценки по отдельным сторонам и готовая фраза Яндекса — только из hotels/hotel,
             в bigdata этого нет. Блока не будет, если API не ответил. --%>
        <% If Not String.IsNullOrEmpty(RatingTeaser()) Then %>
        <div class="hotel-page-teaser"><%= H(RatingTeaser()) %></div>
        <% End If %>

        <% Dim featureRatings = FeatureRatingsList() %>
        <% If featureRatings.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpFeatures">Что понравилось гостям</h2>
        <div class="hotel-page-features">
            <% For Each feature In featureRatings %>
            <%-- Процент в ширину полоски подставляем зажатым в 0..100: значение приходит
                 из ответа API, а уезжает в атрибут style. --%>
            <% Dim percent = Math.Max(0, Math.Min(100, feature.PositivePercent)) %>
            <div>
                <div class="hotel-page-feature-name"><span><%= H(feature.Name) %></span><b><%= percent %>%</b></div>
                <div class="hotel-page-feature-bar"><span style="width: <%= percent %>%"></span></div>
            </div>
            <% Next %>
        </div>
        <% End If %>

        <%-- Что рядом: метро, остановки и фразы без координат ("1,8 км до центра").
             Расстояния считает сам Яндекс — своих у нас для этой страницы нет. --%>
        <% Dim nearby = LocationFeaturesList() %>
        <% If nearby.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpAround">Рядом с гостиницей</h2>
        <ul class="hotel-page-nearby">
            <% For Each nearbyItem In nearby %>
            <li>
                <% If String.Equals(nearbyItem.FeatureType, "METRO", StringComparison.OrdinalIgnoreCase) Then %>
                <% Dim lineColor = MetroLineColor(nearbyItem) %>
                <span class="hotel-page-metro-dot"<% If Not String.IsNullOrEmpty(lineColor) Then %> style="background: <%= H(lineColor) %>"<% End If %>></span>
                <% End If %>
                <span><%= H(nearbyItem.Name) %></span>
                <% If Not String.IsNullOrEmpty(nearbyItem.MetroLineName) Then %>
                <span class="hotel-page-nearby-line"><%= H(nearbyItem.MetroLineName) %></span>
                <% End If %>
                <% If Not String.IsNullOrEmpty(FormatDistance(nearbyItem.DistanceMeters)) Then %>
                <span class="hotel-page-nearby-distance"><%= H(FormatDistance(nearbyItem.DistanceMeters)) %></span>
                <% End If %>
            </li>
            <% Next %>
        </ul>
        <% End If %>

        <%-- Удобства из двух источников сразу. Группы из ответа hotels/hotel идут первыми:
             там подписи человеческие и разложены по темам. Следом — то из bigdata
             (boolean_features_json, словарь HotelsDb.AmenityLabels), чего в этих группах не
             оказалось, см. ExtraAmenityKeyLabelList. Раньше источники были
             взаимоисключающими, и при живом ответе API набор из bigdata терялся целиком.

             Иконка — HotelsFormat.AmenityIconClass, тот же набор и те же цвета, что у фильтра
             "Удобства" на лендинге (footer.css). Соответствия есть не у всех ключей: нет —
             возвращается "", и остаётся просто текст. У пунктов API ключом служит
             YandexAmenity.Id, он с ключами bigdata совпадает не всегда, и это нормально. --%>
        <% Dim amenityGroups = AmenityGroupsList() %>
        <% Dim extraAmenities = ExtraAmenityKeyLabelList() %>
        <% If amenityGroups.Count > 0 OrElse extraAmenities.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpAmenities">Удобства</h2>
        <% For Each amenityGroup In amenityGroups %>
        <div class="hotel-page-amenity-group">
            <% If Not String.IsNullOrEmpty(amenityGroup.Name) Then %>
            <div class="hotel-page-amenity-group-name"><%= H(amenityGroup.Name) %></div>
            <% End If %>
            <div class="hotel-page-amenities">
                <% For Each amenity In amenityGroup.Amenities %>
                <% Dim amenityIcon As String = HotelsFormat.AmenityIconClass(amenity.Id) %>
                <span class="hotel-page-amenity<%= If(amenity.IsImportant, " is-important", "") %>"><% If Not String.IsNullOrEmpty(amenityIcon) Then %><i class="amenity-icon <%= amenityIcon %>"></i><% End If %><%= H(amenity.Name) %></span>
                <% Next %>
            </div>
        </div>
        <% Next %>
        <% If extraAmenities.Count > 0 Then %>
        <div class="hotel-page-amenity-group">
            <%-- Заголовка у блока нет, когда группы API не пришли вовсе: тогда это и есть весь
                 список удобств, и подпись "Ещё" над ним была бы бессмысленной. --%>
            <% If amenityGroups.Count > 0 Then %>
            <div class="hotel-page-amenity-group-name">Ещё</div>
            <% End If %>
            <div class="hotel-page-amenities">
                <% For Each extraAmenity In extraAmenities %>
                <% Dim extraIcon As String = HotelsFormat.AmenityIconClass(extraAmenity.Key) %>
                <span class="hotel-page-amenity"><% If Not String.IsNullOrEmpty(extraIcon) Then %><i class="amenity-icon <%= extraIcon %>"></i><% End If %><%= H(extraAmenity.Value) %></span>
                <% Next %>
            </div>
        </div>
        <% End If %>
        <% End If %>

        <%-- Кафе и рестораны, а следом заводы и предприятия — в пяти километрах вокруг, из
             тех же справочников, по которым работают каталоги /{город}/{id}/restaurants и
             /{город}/{id}/factories (HotelsDb.GetNearbyPlaces). Человеку это ответ на «где
             тут поесть» и «что за предприятие по соседству», а разделам — входящие ссылки:
             до сих пор на лендинг места вела только его карточка в каталоге города.

             Адрес и расстояние посчитаны заранее (NearbyPlaceLink), записи, от которых
             некуда вести, уже выброшены — разметке остаётся только вывести.

             Имена переменных не совпадают с именами функций намеренно: в VB регистр не
             различается, и одноимённая переменная заслонила бы функцию (см. BC30311 выше). --%>
        <% Dim foodPlaces = NearbyRestaurantsList() %>
        <% If foodPlaces.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpFood">Кафе и рестораны рядом</h2>
        <ul class="hotel-page-nearby hotel-page-food">
            <% For Each foodPlace In foodPlaces %>
            <li>
                <a href="<%= H(foodPlace.Href) %>"><%= H(foodPlace.Name) %></a>
                <% If foodPlace.Distance.Length > 0 Then %>
                <span class="hotel-page-nearby-distance"><%= H(foodPlace.Distance) %></span>
                <% End If %>
            </li>
            <% Next %>
        </ul>
        <% End If %>

        <% Dim plantPlaces = NearbyFactoriesList() %>
        <% If plantPlaces.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpFactories">Заводы и предприятия рядом</h2>
        <ul class="hotel-page-nearby hotel-page-food">
            <% For Each plantPlace In plantPlaces %>
            <li>
                <a href="<%= H(plantPlace.Href) %>"><%= H(plantPlace.Name) %></a>
                <% If plantPlace.Distance.Length > 0 Then %>
                <span class="hotel-page-nearby-distance"><%= H(plantPlace.Distance) %></span>
                <% End If %>
            </li>
            <% Next %>
        </ul>
        <% End If %>

        <%-- Станции метро — из нашей таблицы metro по координатам, поэтому у каждой есть
             своя страница. Список «Рядом с гостиницей» выше показывает метро от Яндекса и
             ссылками не является: сопоставить его названия с нашим справочником нечем. --%>
        <% Dim metroPlaces = NearbyMetroList() %>
        <% If metroPlaces.Count > 0 Then %>
        <h2 class="hotel-page-section-title" id="hpMetro">Метро рядом</h2>
        <ul class="hotel-page-nearby hotel-page-food">
            <% For Each metroPlace In metroPlaces %>
            <li>
                <a href="<%= H(metroPlace.Href) %>"><%= H(metroPlace.Name) %></a>
                <% If metroPlace.Distance.Length > 0 Then %>
                <span class="hotel-page-nearby-distance"><%= H(metroPlace.Distance) %></span>
                <% End If %>
            </li>
            <% Next %>
        </ul>
        <% End If %>

        <%-- Промокод — прямо над кнопкой брони: это последнее место, где его ещё можно
             прочитать и запомнить, прежде чем уйти к партнёру.

             Разметку собирает HotelsFormat.PromoCodeBlockHtml — та же, что в живом поиске,
             со стилями из footer.css; по сроку блок исчезнет сам.

             Проверки «не Островок», как в живом поиске, здесь нет и не нужно: страница
             гостиницы строится по hotel_id Яндекса, и кнопка ведёт к нему же. --%>
        <%= HotelsFormat.PromoCodeBlockHtml() %>

        <%-- Своей брони у сайта нет: кнопка ведёт на Яндекс.Путешествия с партнёрской меткой.
             Открываем её в текущей вкладке: после ухода в приложение не остаётся пустой
             вкладки, а кнопка «Назад» возвращает на эту страницу. --%>
        <% If Not String.IsNullOrEmpty(BookingUrl()) Then %>
        <a class="hotel-page-book" href="<%= H(BookingUrl()) %>" rel="nofollow noindex">Посмотреть цены и забронировать</a>
        <% End If %>

        <%-- Отзывы гостей. Приезжают отдельным запросом (/hotelreviews.ashx), как номера и
             живые фотографии: ответ партнёра — это HTTPS-вызов, а у страницы их и без него
             два. Разметку собирает HotelsApp.HotelReviewsBlock, он же ставит подпись адресу
             следующей порции. Пусто (204) — скрипт убирает слот целиком.

             Ниже кнопки брони намеренно: отзывы читают, долистав страницу, а кнопка должна
             попадаться раньше них. --%>
        <% If Not String.IsNullOrEmpty(ReviewsUrl()) Then %>
        <div class="hp-reviews" id="hpReviews" data-reviews-url="<%= H(ReviewsUrl()) %>"></div>
        <% End If %>

        <%-- Служебные ссылки, по ?debug=1. Адреса ручек подписаны, и набрать их руками
             нельзя — а щёлкнуть можно. Выкладывать их всем незачем, поэтому только по
             явной просьбе в адресе. --%>
        <% If ShowDebugLinks() Then %>
        <div class="hp-debug">
            <div>Служебное (виден благодаря ?debug=1 в адресе):</div>
            <% If Not String.IsNullOrEmpty(ReviewsUrl()) Then %>
            <div><a href="<%= H(ReviewsUrl()) %>&amp;debug=1" rel="nofollow">Отчёт по отзывам</a></div>
            <div><a href="<%= H(ReviewsUrl()) %>" rel="nofollow">Ответ ручки отзывов как есть</a></div>
            <% End If %>
            <% If Not String.IsNullOrEmpty(RoomsUrl()) Then %>
            <div><a href="<%= H(RoomsUrl()) %>" rel="nofollow">Ответ ручки номеров</a></div>
            <%-- Отчёт по номерам: что ушло к партнёру и что пришло целиком. Нужен из-за
                 условий отмены — в ответе есть cancellation, и только по нему видно, какие
                 у него бывают значения. --%>
            <div><a href="<%= H(RoomsUrl()) %>&amp;debug=1" rel="nofollow">Отчёт по номерам (ответ партнёра как есть)</a></div>
            <% End If %>
            <% If Not String.IsNullOrEmpty(DatesStripUrl()) Then %>
            <div><a href="<%= H(DatesStripUrl()) %>" rel="nofollow">Ответ ручки цен на соседние даты</a></div>
            <% End If %>
            <% If Not String.IsNullOrEmpty(NearbyUrl()) Then %>
            <div><a href="<%= H(NearbyUrl()) %>" rel="nofollow">Ответ ручки «Жильё рядом»</a></div>
            <% End If %>
            <%-- Почему блоки «что рядом» пусты: сколько записей справочника отсеял каждый
                 шаг поиска, по обоим разделам. Запрос идёт в базу только в этом режиме. --%>
            <% Dim foodDebug As String = NearbyPlacesDebugLine() %>
            <% If foodDebug.Length > 0 Then %>
            <div><%= H(foodDebug) %></div>
            <% End If %>
        </div>
        <% End If %>
        <% End If %>
    </div>

    <div class="container hotel-page-container hotel-page-breadcrumbs">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <%-- Настройки полноэкранной карты (window.temp) — тем же способом и под тем же
         идентификатором, что на лендинге города: скрипт карты читает #mapTempData сам, если
         window.temp ещё нет. Отсюда она знает выбранные сутки, город и то, что метки ведут
         на наши страницы гостиниц. --%>
    <div id="mapTempData" data-temp="<%= H(MapTempJson()) %>" style="display: none" aria-hidden="true"></div>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
    <script src="/hotel-gallery.js?v=<%= HotelsFormat.AssetVersion("~/hotel-gallery.js") %>"></script>
    <script src="/search-form.js?v=<%= HotelsFormat.AssetVersion("~/search-form.js") %>"></script>
    <script src="/hotel-booking.js?v=<%= HotelsFormat.AssetVersion("~/hotel-booking.js") %>"></script>
    <script>
        // Листалка галереи. Разметку отдаёт HotelsFormat.RenderImageGallery, и стрелки в ней
        // зовут hotelGalleryStep — функция живёт в landing.js, но его сюда не подключаем:
        // там код лендинга (фильтры, AJAX-навигация, модалки), которому на этой странице
        // нечего делать. Поэтому здесь свой минимальный вариант с тем же именем.
        function hotelGalleryStep(el, direction) {
            var gallery = el.closest('.hotel-gallery');
            if (!gallery) { return; }

            var count = parseInt(gallery.getAttribute('data-count'), 10) || 1;
            var current = parseInt(gallery.getAttribute('data-index'), 10) || 0;
            var next = current + direction;
            if (next < 0) { next = count - 1; }
            if (next >= count) { next = 0; }

            var track = gallery.querySelector('.hotel-gallery-track');
            if (track) {
                // Шаг — доля одного слайда от ширины трека (он шириной count×100%),
                // то есть 100/count процента, а не 100.
                track.style.transform = 'translateX(-' + (next * (100 / count)) + '%)';
            }

            var dots = gallery.querySelectorAll('.hotel-gallery-dot');
            if (dots[current]) { dots[current].classList.remove('is-active'); }
            if (dots[next]) { dots[next].classList.add('is-active'); }

            gallery.setAttribute('data-index', next);
        }
    </script>
</body>
</html>
