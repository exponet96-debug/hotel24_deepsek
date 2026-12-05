<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Default.aspx.vb" Inherits="DefaultPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Hotel24 — поиск гостиниц</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Поиск и бронирование гостиниц по всей России и другим странам. Каталог городов по федеральным округам, актуальные цены и наличие номеров.") %>" />
    <%-- Превью ссылки в Facebook, Instagram, Messenger, Telegram и WhatsApp — те же теги, что
         на лендингах (см. Landing.aspx). На главной картинка всегда общая: фото города здесь
         не к чему. --%>
    <meta property="og:type" content="website" />
    <meta property="og:site_name" content="Hotel24" />
    <meta property="og:locale" content="ru_RU" />
    <meta property="og:title" content="Hotel24 — поиск гостиниц" />
    <meta property="og:description" content="<%= HttpUtility.HtmlEncode(HotelsFormat.WithChatSentence("Поиск и бронирование гостиниц по всей России и другим странам. Каталог городов по федеральным округам, актуальные цены и наличие номеров.")) %>" />
    <meta property="og:url" content="https://www.hotel24.ru/" />
    <meta property="og:image" content="https://www.hotel24.ru/images/og-hotel24.png" />
    <meta name="twitter:card" content="summary_large_image" />
    <meta name="twitter:title" content="Hotel24 — поиск гостиниц" />
    <meta name="twitter:image" content="https://www.hotel24.ru/images/og-hotel24.png" />
    <meta name="google-site-verification" content="BKDJ1cw3KVWFHPFu2O7f6Dv5wp_BFfaY-g1MDmMg0mk" />
    <link rel="canonical" href="https://www.hotel24.ru/" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>

    <style>
        .home-hero { padding: 2.5rem 0 1.5rem; text-align: center; }
        .home-hero h1 { font-size: 1.75rem; margin-bottom: .5rem; }
        .home-stats {
            display: inline-flex; align-items: center; gap: .375rem; margin-top: .75rem;
            padding: .375rem .75rem; border-radius: 9999px; background: #f0fdf4; color: #166534;
            font-size: .8125rem; font-weight: 600;
        }
        .home-stats::before { content: "✓"; }
        .home-catalog-link {
            display: inline-block; margin-top: 1.5rem; padding: .625rem 1.25rem; border-radius: .5rem;
            border: 1px solid #e2e8f0; color: #334155; text-decoration: none; font-size: .875rem;
        }
        .home-catalog-link:hover { border-color: #94a3b8; background: #f8fafc; }

        .home-section { margin-top: 3rem; }
        .home-section-title { font-size: 1.375rem; text-align: center; margin-bottom: 1.5rem; color: #0f172a; }

        @media (min-width: 761px) {
            .home-content-below-form { max-width: 75%; margin-left: auto; margin-right: auto; }
        }

        .district-slider-block { margin-bottom: 2rem; }
        .district-slider-title { font-size: 1.0625rem; font-weight: 700; margin-bottom: .75rem; color: #0f172a; }

        .collage-grid {
            display: grid; grid-template-columns: repeat(4, 1fr); grid-auto-rows: 96px;
            grid-auto-flow: dense; gap: .5rem;
        }
        .gallery-card {
            position: relative; border-radius: 1rem; overflow: hidden;
            text-decoration: none; background: linear-gradient(160deg, #cbd5e1, #94a3b8);
            box-shadow: 0 1px 2px rgba(15, 23, 42, .06);
        }
        .gallery-card-hero { grid-column: span 2; grid-row: span 2; }
        .gallery-card-photo {
            position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover;
            transition: transform .25s ease;
        }
        .gallery-card:hover .gallery-card-photo { transform: scale(1.05); }
        .gallery-card::after {
            content: ""; position: absolute; inset: 0;
            background: linear-gradient(180deg, rgba(15, 23, 42, 0) 40%, rgba(15, 23, 42, .78) 100%);
        }
        .gallery-card-name {
            position: absolute; left: .625rem; right: .625rem; bottom: .5rem; z-index: 1;
            color: #fff; font-weight: 700; font-size: .8125rem; line-height: 1.2;
            text-shadow: 0 1px 3px rgba(0, 0, 0, .4);
        }
        .gallery-card-count {
            display: block; margin-top: .125rem; font-weight: 400; font-size: .75rem; color: #e2e8f0;
        }
        .gallery-card-hero .gallery-card-name { left: .875rem; right: .875rem; bottom: .75rem; font-size: 1.0625rem; }
        .gallery-card-hero .gallery-card-count { font-size: .8125rem; }

        .home-section-note {
            max-width: 46rem; margin: -.75rem auto 1.5rem; text-align: center;
            color: #475569; font-size: .9375rem; line-height: 1.55;
        }

        .ring-grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: .5rem; }
        .ring-card {
            display: flex; align-items: center; gap: .75rem; padding: .625rem .75rem;
            border: 1px solid #e2e8f0; border-radius: .75rem; background: #fff;
            text-decoration: none; color: inherit; transition: border-color .15s ease, background .15s ease;
        }
        .ring-card:hover { border-color: #94a3b8; background: #f8fafc; }
        .ring-card-photo {
            flex: 0 0 auto; width: 56px; height: 56px; border-radius: .625rem;
            object-fit: cover; background: linear-gradient(160deg, #cbd5e1, #94a3b8);
        }
        .ring-card-text { min-width: 0; }
        .ring-card-name { display: block; font-weight: 700; font-size: .9375rem; color: #0f172a; }
        .ring-card-note { display: block; margin-top: .125rem; font-size: .8125rem; color: #475569; }
        .ring-card-count { display: block; margin-top: .125rem; font-size: .75rem; color: #64748b; }

        .ya-mobile-filters-btn { display: none !important; }

        @media (max-width: 520px) {

            .container { padding-left: 1.5rem; padding-right: 1.5rem; }
            .home-hero { padding: 1.5rem 0 1rem; }
            .home-hero h1 { font-size: 1.375rem; line-height: 1.3; margin-bottom: .625rem; }
            .home-hero .subtitle { font-size: .875rem; }
            .home-section { margin-top: 2rem; }
            .home-section-title { font-size: 1.125rem; line-height: 1.35; margin-bottom: 1.125rem; }
            .district-slider-title { font-size: .9375rem; }
            .collage-grid { grid-template-columns: repeat(2, 1fr); grid-auto-rows: 100px; }
            .gallery-card-name { font-size: .75rem; }
            .gallery-card-hero .gallery-card-name { font-size: .9375rem; }
            .home-section-note { font-size: .875rem; margin-bottom: 1.125rem; }
            .ring-grid { grid-template-columns: 1fr; }
        }
</style>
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
            <%-- Значок посетителя: вошёл — кружок с буквой почты и ссылкой в кабинет,
                 не вошёл — человечек со ссылкой на вход. Разметку собирает
                 HotelsApp.Accounts.HeaderAvatar: шапка на сайте не общий контрол, а копия
                 в каждой странице, и одно место на всех избавляет от полусотни
                 одинаковых правок. --%>
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <div class="container">
        <div class="home-hero">
            <h1>Найдите гостиницу по всей России</h1>
            <p class="subtitle">Город, даты, число гостей — и мы подберём подходящие варианты.</p>
            <% Dim homeStatsLine As String = StatsLine() %>
            <% If Not String.IsNullOrEmpty(homeStatsLine) Then %>
            <p class="home-stats"><%= H(homeStatsLine) %> с актуальными ценами</p>
            <% End If %>
        </div>

        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="home-content-below-form">
            <% If ShowcaseGroups.Count > 0 Then %>
            <div class="home-section">
                <h2 class="home-section-title">Популярные направления</h2>
                <% For Each showcaseGroup In ShowcaseGroups %>
                <div class="district-slider-block">
                    <h3 class="district-slider-title"><%= H(showcaseGroup.GroupName) %></h3>
                    <div class="collage-grid">
                        <% Dim cityIndex As Integer = 0 %>
                        <% For Each city In showcaseGroup.Cities %>
                        <% cityIndex += 1 %>
                        <% Dim photoUrl As String = CityPhotoUrl(city) %>
                        <% Dim isHeroTile As Boolean = (cityIndex Mod 5 = 1) %>
                        <a class="gallery-card<%= If(isHeroTile, " gallery-card-hero", "") %>" href="<%= CityHref(city) %>">
                            <% If Not String.IsNullOrEmpty(photoUrl) Then %>
                            <img class="gallery-card-photo" src="<%= H(photoUrl) %>" alt="<%= H(city.CityName) %>" loading="lazy"
                                 onerror="this.remove();" />
                            <% End If %>
                            <span class="gallery-card-name">
                                <%= H(city.CityName) %>
                                <% If city.HotelCount > 0 Then %>
                                <span class="gallery-card-count"><%= H(HotelsFormat.PluralHotelsCount(city.HotelCount)) %></span>
                                <% End If %>
                            </span>
                        </a>
                        <% Next %>
                    </div>
                </div>
                <% Next %>
            </div>
            <% End If %>

            <%-- Золотое кольцо — маршрут, а не просто список городов, поэтому блок свой:
                 с пояснением, зачем туда ехать, и карточками городов по порядку кольца
                 (см. HotelsDb.GetGoldenRingCities). Города, которых не нашлось в
                 справочнике, в списке просто отсутствуют, а если не нашлось ни одного —
                 блока не будет совсем. --%>
            <% If GoldenRingCities.Count > 0 Then %>
            <div class="home-section">
                <h2 class="home-section-title">Золотое кольцо России</h2>
                <p class="home-section-note">
                    Маршрут по древним городам к северо-востоку от Москвы: кремли и монастыри,
                    белокаменные соборы Владимира и Суздаля, набережные Волги в Ярославле и Костроме.
                    Классическое кольцо — восемь городов, их проходят и за длинные выходные,
                    и за неделю с ночёвкой в каждом. Выберите город, чтобы посмотреть гостиницы и цены.
                </p>
                <div class="ring-grid">
                    <% For Each ringCity In GoldenRingCities %>
                    <% Dim ringPhotoUrl As String = CityPhotoUrl(ringCity) %>
                    <% Dim ringNote As String = GoldenRingNote(ringCity.CityName) %>
                    <a class="ring-card" href="<%= CityHref(ringCity) %>">
                        <% If Not String.IsNullOrEmpty(ringPhotoUrl) Then %>
                        <img class="ring-card-photo" src="<%= H(ringPhotoUrl) %>" alt="<%= H(ringCity.CityName) %>"
                             loading="lazy" onerror="this.remove();" />
                        <% End If %>
                        <span class="ring-card-text">
                            <span class="ring-card-name"><%= H(ringCity.CityName) %></span>
                            <% If Not String.IsNullOrEmpty(ringNote) Then %>
                            <span class="ring-card-note"><%= H(ringNote) %></span>
                            <% End If %>
                            <% If ringCity.HotelCount > 0 Then %>
                            <span class="ring-card-count"><%= H(HotelsFormat.PluralHotelsCount(ringCity.HotelCount)) %></span>
                            <% End If %>
                        </span>
                    </a>
                    <% Next %>
                </div>
            </div>
            <% End If %>

            <div class="home-hero">
                <a class="home-catalog-link" href="/catalog">Каталог по странам, регионам и городам ›</a>
            </div>
        </div>
    </div>

    <script type="text/javascript">

        function openFiltersModal() { }
        function closeFiltersModal() { }
</script>

    <%-- Временная диагностика скорости: сколько занял каждый шаг и сколько — вся
         страница на сервере (см. замеры в Default.aspx.vb). Холодный замер, без кэша
         приложения: добавьте к адресу ?nocache=1. Убрать после диагностики. --%>
    <!-- кэш: <%= If(HotelsDb.IsCacheBypassed(), "ОБОЙДЁН, холодный замер", "используется, прогретый замер") %>; витрина: <%= ShowcaseMs %> ms; золотое кольцо: <%= GoldenRingMs %> ms; фото городов: <%= PhotosMs %> ms; статистика: <%= StatsMs %> ms; страница целиком: <%= PageElapsedMs %> ms -->

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
