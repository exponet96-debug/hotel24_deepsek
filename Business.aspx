<%@ Page Title="" Language="VB" AutoEventWireup="false" EnableViewState="false" EnableEventValidation="false" CodeFile="Business.aspx.vb" Inherits="BusinessPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Import Namespace="System.Globalization" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= H(GetPageTitle()) %><%= H(TitleTail()) %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <%-- 01.01.2027: хаб собирается сервером из справочника и цен — не из ответа модели,
         поэтому готов сразу и индексируется всегда. Старый noindex-заглушки больше нет. --%>
    <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <%-- Разметка для машин — поисковикам и ИИ-помощникам. Собирается из справочника, а не
         из текста статьи: см. JsonLd в Business.aspx.vb. Экранировать её нельзя — это
         готовый JSON, и сериализатор уже позаботился о кавычках. --%>
    <script type="application/ld+json"><%= JsonLd() %></script>
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        /* Стили только этой страницы — как у остальных текстовых страниц (About.aspx). */
        .guide { max-width: 44rem; margin: 0 auto; padding: .5rem 0 2rem; color: #334155; }
        .guide h1 { margin-bottom: .5rem; }
        .guide-lead { font-size: 1.0625rem; color: #1e293b; line-height: 1.6; }

        /* Разметку статьи собирает BusinessGuide.Render, и теги в ней ровно эти:
           h2, h3, p, ul, li, b. Маркеры списков задаём явно: site.css собран Tailwind,
           его preflight сносит list-style, и пункты читались бы сплошными абзацами. */
        .guide-body h2 {
            margin: 2rem 0 .75rem; padding-top: 1.25rem; border-top: 1px solid #e2e8f0;
            font-size: 1.375rem; line-height: 1.3; color: #0f172a;
        }
        .guide-body h3 { margin: 1.25rem 0 .5rem; font-size: 1.0625rem; color: #0f172a; }
        .guide-body p { margin-bottom: .875rem; line-height: 1.65; }
        .guide-body ul { margin: 0 0 1rem; padding-left: 1.25rem; line-height: 1.65; list-style: disc outside; }
        .guide-body li { margin-bottom: .4375rem; }
        .guide-body b { color: #0f172a; }

        /* Заглушка на время, пока статью пишет модель: серые полосы вместо строк.
           Кости разной длины — ровные одинаковые полосы читаются как сломанная вёрстка,
           а не как текст, который вот-вот появится. */
        .guide-skeleton { margin: 1.5rem 0; }
        .guide-skeleton-line {
            height: .75rem; margin-bottom: .625rem; border-radius: .25rem;
            background: linear-gradient(90deg, #eef2f7 25%, #e2e8f0 37%, #eef2f7 63%);
            background-size: 400% 100%;
            animation: guide-shimmer 1.4s ease infinite;
        }
        .guide-skeleton-line.is-head { height: 1.125rem; width: 55%; margin: 1.5rem 0 1rem; }
        .guide-skeleton-line.is-short { width: 72%; }
        @keyframes guide-shimmer {
            0% { background-position: 100% 50%; }
            100% { background-position: 0 50%; }
        }
        @media (prefers-reduced-motion: reduce) {
            .guide-skeleton-line { animation: none; }
        }
        .guide-wait { font-size: .875rem; color: #64748b; }

        /* Площадки города из справочника: список со ссылками и кнопка карты. Стиль
           кнопки .show-map-btn общий, он в footer.css — здесь его повторять не нужно.
           list-style задан явно: preflight у Tailwind в site.css снимает маркеры у всех
           списков, и без этой строки перечень читался бы сплошняком. */
        .guide-venues { margin: 1.5rem 0; }
        .guide-venues h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .guide-venues p { margin-bottom: .75rem; line-height: 1.6; }
        .guide-venue-list { margin: 0 0 1rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .guide-venue-list a { color: #2563eb; }

        /* Ссылка на соседний гид этого же города. Выводится, только когда у того есть
           текст, — см. BusinessGuideReady/WeekendGuideReady в code-behind. */
        .guide-cross {
            margin: 1.5rem 0 0; border-left: 3px solid #cbd5e1; padding: .125rem 0 .125rem .75rem;
            font-size: .9375rem; line-height: 1.6;
        }
        .guide-cross a { color: #2563eb; }

        .guide-cta {
            margin: 2rem 0 0; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc; padding: 1rem;
        }
        .guide-cta h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .guide-cta p { margin-bottom: .75rem; line-height: 1.6; }
        .guide-cta ul { margin: 0 0 .75rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .guide-cta a { color: #2563eb; }

        /* 01.01.2027: хаб деловых площадок. Каждая площадка — своя карточка со ссылкой
           на POI-страницу и собственным мини-блоком ближайших отелей (радиус 2 км). */
        .venue-hub { max-width: 60rem; }
        .venue-hub .guide-lead { margin-bottom: .5rem; }
        .venue-hub-note { margin: 0 0 1.25rem; color: #64748b; font-size: .875rem; line-height: 1.55; }
        .venue-list { display: grid; gap: 1rem; margin: 1.25rem 0 1.5rem; }
        .venue-card {
            border: 1px solid #dbe3ee; border-radius: .875rem; background: #fff;
            padding: 1.125rem 1.25rem 1rem; box-shadow: 0 1px 2px rgba(15, 23, 42, .04);
            scroll-margin-top: 1rem;
        }
        .venue-card-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 1rem; flex-wrap: wrap; }
        .venue-card h2 { margin: 0; font-size: 1.25rem; line-height: 1.3; color: #0f172a; }
        .venue-card h2 a { color: #0f172a; text-decoration: none; }
        .venue-card h2 a:hover, .venue-card h2 a:focus { color: #1d4ed8; text-decoration: underline; }
        .venue-card-count { white-space: nowrap; color: #64748b; font-size: .8125rem; line-height: 1.6; }
        .venue-card-location { margin: .5rem 0 0; color: #475569; font-size: .875rem; line-height: 1.55; }
        .venue-hotels-title { margin: .9rem 0 .35rem; color: #0f172a; font-size: .9375rem; font-weight: 700; }
        .venue-hotels { list-style: none none; margin: 0; padding: 0; }
        .venue-hotel {
            display: flex; align-items: baseline; justify-content: space-between; gap: .875rem;
            border-top: 1px solid #eef2f7; padding: .55rem 0;
        }
        .venue-hotel-main { min-width: 0; }
        .venue-hotel-name { color: #0f172a; font-weight: 600; line-height: 1.4; }
        .venue-hotel-meta { margin-left: .4rem; white-space: nowrap; color: #64748b; font-size: .8125rem; }
        .venue-hotel-distance { display: block; margin-top: .125rem; color: #64748b; font-size: .8125rem; }
        .venue-hotel-price { flex: 0 0 auto; white-space: nowrap; color: #0f172a; font-weight: 700; }
        .venue-card-cta { display: inline-block; margin-top: .55rem; color: #2563eb; font-weight: 600; text-decoration: none; }
        .venue-card-cta:hover, .venue-card-cta:focus { text-decoration: underline; }
        .venue-separate {
            margin: 1.5rem 0 0; border: 1px solid #dbe3ee; border-radius: .875rem;
            background: #f8fafc; padding: 1rem 1.125rem;
        }
        .venue-separate h2 { margin: 0 0 .4rem; font-size: 1.125rem; color: #0f172a; }
        .venue-separate p { margin: 0; line-height: 1.6; }
        .venue-separate a { color: #2563eb; }
        @media (max-width: 640px) {
            .venue-card { padding: 1rem; }
            .venue-hotel { align-items: flex-start; }
            .venue-hotel-meta { display: block; margin-left: 0; white-space: normal; }
        }
    </style>
    <link rel="stylesheet" href="/search-form.css?v=<%= HotelsFormat.AssetVersion("~/search-form.css") %>" />
</head>
<body>
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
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
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <div class="container">
        <%-- Форма поиска стоит выше текста, как и на каталогах: человек приходит сюда за
             списком площадок, но жильё ему нужно на даты мероприятия. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="guide venue-hub">
            <h1><%= H(GetPageH1()) %></h1>
            <p class="guide-lead">
                Экспоцентры, конгресс-центры и технопарки <%= H(ResolvedCityName) %>: для каждой
                площадки — её координаты и ближайшие отели с актуальными ценами в радиусе 2 км.
                Жильё считается от самой площадки, а не от центра города.
            </p>
            <p class="venue-hub-note">
                Цены обновляются ежедневно. В карточке — до пяти ближайших отелей; полный список
                с адресом и картой открывается по ссылке на страницу площадки.
            </p>


            <%-- Соседний гид этого же города. Ставится, только когда текст у него уже
                 есть: вести на пустую заглушку незачем, она и сама отдаёт noindex. --%>
            <% If WeekendGuideReady Then %>
            <p class="guide-cross">
                Останется свободный день? <a href="<%= H(WeekendPath()) %>">Чем заняться
                в выходные <%= H(CityInPrepositional()) %></a> — план на три дня: кофе,
                смотровые и места с характером.
            </p>
            <% End If %>
            <% If HostelsGuideReady Then %>
            <p class="guide-cross">
                Ищете подешевле? <a href="<%= H(HostelsPath()) %>">Хостелы
                <%= H(CityInPrepositional()) %></a> — цены на койко-место, районы, форматы
                и что входит в стоимость.
            </p>
            <% End If %>

            <%-- 01.01.2027: настоящий хаб. Никакого общего списка отелей «рядом со всем
                 городом»: у каждой площадки собственная карточка, собственные ближайшие
                 отели с ценой в радиусе 2 км от ЕЁ координат и ссылка на её POI-страницу. --%>
            <% If CityVenues.Count > 0 Then %>
            <div class="venue-list">
                <% For Each venue As HotelsDb.ExpoCenterListItem In CityVenues %>
                <% Dim venuePath As String = VenueHref(venue) %>
                <article class="venue-card" id="venue-<%= venue.ExpoCenterId %>">
                    <div class="venue-card-head">
                        <h2><a href="<%= H(venuePath) %>"><%= H(VenueDisplayName(venue)) %></a></h2>
                        <span class="venue-card-count">Вариантов с ценой в радиусе 2 км: <%= venue.PricedHotelsCount.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) %></span>
                    </div>
                    <% Dim locationNote As String = VenueLocationNote(venue) %>
                    <% If locationNote.Length > 0 Then %>
                    <p class="venue-card-location"><%= H(locationNote) %></p>
                    <% End If %>
                    <% If venue.Hotels.Count > 0 Then %>
                    <p class="venue-hotels-title"><% If String.Equals(venue.ExpoCenterSlug, "skolkovo", StringComparison.OrdinalIgnoreCase) Then %>Ближайшие варианты размещения с ценами<% Else %>Ближайшие отели с ценами<% End If %></p>
                    <ul class="venue-hotels">
                        <% For Each hotel As HotelsDb.BusinessVenueHotel In venue.Hotels %>
                        <% Dim kindLabel As String = HotelKindLabel(hotel.Kind) %>
                        <li class="venue-hotel">
                            <div class="venue-hotel-main">
                                <span class="venue-hotel-name"><%= H(hotel.Name) %></span>
                                <% If hotel.Stars.Length > 0 OrElse kindLabel.Length > 0 Then %>
                                <span class="venue-hotel-meta"><% If hotel.Stars.Length > 0 Then %><%= H(hotel.Stars) %>★<% End If %><% If hotel.Stars.Length > 0 AndAlso kindLabel.Length > 0 Then %> · <% End If %><%= H(kindLabel) %></span>
                                <% End If %>
                                <span class="venue-hotel-distance"><%= H(FormatHotelDistance(hotel.DistanceMeters)) %> от площадки</span>
                            </div>
                            <div class="venue-hotel-price">от <%= H(FormatWholePrice(hotel.Price)) %> ₽</div>
                        </li>
                        <% Next %>
                    </ul>
                    <% Else %>
                    <p class="venue-card-location">В радиусе 2 км пока нет вариантов с актуальной ценой.</p>
                    <% End If %>
                    <a class="venue-card-cta" href="<%= H(venuePath) %>">Отели рядом с площадкой: адрес, карта и все варианты →</a>
                </article>
                <% Next %>
            </div>
            <% Else %>
            <p>В справочнике пока нет деловых площадок этого города. <a href="<%= H(CityPath()) %>">Гостиницы города <%= H(ResolvedCityName) %></a>.</p>
            <% End If %>

            <% If ResolvedCityId = 1 Then %>
            <section class="venue-separate">
                <h2>Концерты в Крокус Сити Холле</h2>
                <p>
                    Крокус — не только выставочный центр. Для поездки на концерт в Крокус Сити Холл
                    у нас отдельная подборка: <a href="/krasnogorsk/1395/concert-halls/hotels-near-concert-hall/1777">отели рядом с концертной площадкой</a>
                    с ценами и расстоянием от неё, а не от центра Москвы.
                </p>
            </section>
            <% End If %>

            <div class="guide-cta">
                <h2>Где остановиться</h2>
                <p>
                    В деловой поездке дорога до площадки важнее вида из окна: на выставку
                    приходят к открытию, а вечером возвращаются уставшими. Смотрите жильё
                    рядом с самой площадкой или у ближайшей к ней станции.
                </p>
                <%-- Ссылки на разделы каталога выводятся только для тех, что у города есть:
                     метро есть далеко не везде, и ссылка на пустой каталог хуже, чем её
                     отсутствие (список разделов — HotelsDb.GetAvailableCatalogsForCity). --%>
                <% Dim metroPath As String = CatalogPath("metro") %>
                <% Dim areaPath As String = CatalogPath("area") %>
                <% Dim streetPath As String = CatalogPath("street") %>
                <ul>
                    <li><a href="<%= H(CityPath()) %>">Гостиницы города <%= H(ResolvedCityName) %></a> — вся подборка с ценами и отзывами.</li>
                    <% If metroPath.Length > 0 Then %>
                    <li><a href="<%= H(metroPath) %>">Поиск по станциям метро</a> — когда до площадки удобнее добираться подземкой.</li>
                    <% End If %>
                    <% If areaPath.Length > 0 Then %>
                    <li><a href="<%= H(areaPath) %>">Поиск по районам</a> — если выставочный комплекс стоит за пределами центра.</li>
                    <% End If %>
                    <% If streetPath.Length > 0 Then %>
                    <li><a href="<%= H(streetPath) %>">Поиск по улицам</a> — если адрес площадки уже известен.</li>
                    <% End If %>
                </ul>
                <p>
                    Или просто укажите даты в форме поиска вверху страницы — она уже настроена
                    на центр города.
                </p>
            </div>
        </div>

        <%-- Виджет Яндекс.Путешествий: топ гостиниц города по дешёвым ценам, партнёрская
         метка наша (affiliateClid 2767478). geoId у каждого города свой — его даёт
         CityGeoId (см. Business.aspx.vb); номера нет — блока нет вовсе.
         Скрипт грузится асинхронно и сам сообщает о готовности событием
         YaTravelAffiliateLoaded, поэтому порядок вставки не важен. --%>
    <% If CityGeoId() <> "" Then %>
    <section class="trip-widget-section" style="margin: 2rem 0 0;">
        <h2 style="font-size: 1.25rem; margin-bottom: .75rem;">Гостиницы <%= H(ResolvedCityNamePred) %> по дешёвым ценам</h2>
        <div id="travelWidget"></div>
    </section>
    <script async src="https://aflt.travel.yandex.ru/widgets/api.js" type="text/javascript"></script>
    <script type="text/javascript">
        (function (w) {
            function start() {
                w.removeEventListener('YaTravelAffiliateLoaded', start);
                w.YaTravelAffiliate.createWidget({
                    "type": "topHotels",
                    "containerId": "travelWidget",
                    "widgetParams": {
                        "geoId": <%= CityGeoId() %>,
                        "sorting": "cheap",
                        "affiliateClid": "2767478",
                        "erid": "MvGzQC9JbZnS6fV7E3QFcH6P"
                    },
                    "urlParams": {
                        "origin": "https://travel.yandex.ru/",
                        "partner": "distribution",
                        "params": {
                            "affiliate_clid": "2767478",
                            "affiliate_vid": "top",
                            "service": "topHotels",
                            "utm_source": "distribution",
                            "utm_medium": "cpa"
                        }
                    },
                    "theme": "light"
                });
            }

            w.YaTravelAffiliate
                ? start()
                : w.addEventListener('YaTravelAffiliateLoaded', start);
        })(window);
    </script>
    <% End If %>

    <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>

</body>
</html>
