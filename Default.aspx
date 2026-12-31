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
    <meta name="description" content="<%= H(HomeDescription()) %>" />
    <%-- Превью ссылки в Facebook, Instagram, Messenger, Telegram и WhatsApp — те же теги, что
         на лендингах (см. Landing.aspx). На главной картинка всегда общая: фото города здесь
         не к чему. --%>
    <meta property="og:type" content="website" />
    <meta property="og:site_name" content="Hotel24" />
    <meta property="og:locale" content="ru_RU" />
    <meta property="og:title" content="Hotel24 — поиск гостиниц" />
    <meta property="og:description" content="<%= H(HomeDescription()) %>" />
    <meta property="og:url" content="https://www.hotel24.ru/" />
    <meta property="og:image" content="https://www.hotel24.ru/og-hotel24.png" />
    <meta name="twitter:card" content="summary_large_image" />
    <meta name="twitter:title" content="Hotel24 — поиск гостиниц" />
    <meta name="twitter:description" content="<%= H(HomeDescription()) %>" />
    <meta name="twitter:image" content="https://www.hotel24.ru/og-hotel24.png" />
    <meta name="google-site-verification" content="BKDJ1cw3KVWFHPFu2O7f6Dv5wp_BFfaY-g1MDmMg0mk" />
    <link rel="canonical" href="https://www.hotel24.ru/" />
    <script type="application/ld+json">
    {
      "@context": "https://schema.org",
      "@graph": [
        {
          "@type": "WebSite",
          "@id": "https://www.hotel24.ru/#website",
          "url": "https://www.hotel24.ru/",
          "name": "Hotel24",
          "inLanguage": "ru-RU",
          "potentialAction": {
            "@type": "SearchAction",
            "target": {
              "@type": "EntryPoint",
              "urlTemplate": "https://www.hotel24.ru/search?yq={search_term_string}"
            },
            "query-input": "required name=search_term_string"
          }
        },
        {
          "@type": "Organization",
          "@id": "https://www.hotel24.ru/#organization",
          "name": "Hotel24",
          "url": "https://www.hotel24.ru/",
          "logo": {
            "@type": "ImageObject",
            "url": "https://www.hotel24.ru/logo-mid.png"
          }
        }
      ]
    }
    </script>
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

        @media (min-width: 761px) {
            .home-content-below-form { max-width: 75%; margin-left: auto; margin-right: auto; }
        }

        .ya-mobile-filters-btn { display: none !important; }

        @media (max-width: 520px) {
            .container { padding-left: 1.5rem; padding-right: 1.5rem; }
            .home-hero { padding: 1.5rem 0 1rem; }
            .home-hero h1 { font-size: 1.375rem; line-height: 1.3; margin-bottom: .625rem; }
            .home-hero .subtitle { font-size: .875rem; }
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

    <main class="container">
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
            <section class="nearby-cities city-hub home-popular-directions" aria-labelledby="homePopularTitle">
                <h2 class="nearby-cities-title" id="homePopularTitle">Популярные направления</h2>

                <div class="city-hub-group">
                    <h3 class="city-hub-group-title">Города</h3>
                    <div class="nearby-cities-list">
                        <a class="nearby-city" href="/moskva/1"><span class="nearby-city-name">Москва</span><span class="nearby-city-meta">отели и гостиницы</span></a>
                        <a class="nearby-city" href="/sankt-peterburg/2"><span class="nearby-city-name">Санкт-Петербург</span><span class="nearby-city-meta">отели и гостиницы</span></a>
                        <a class="nearby-city" href="/sochi/19"><span class="nearby-city-name">Сочи</span><span class="nearby-city-meta">отели и гостиницы</span></a>
                        <a class="nearby-city" href="/kazan/3"><span class="nearby-city-name">Казань</span><span class="nearby-city-meta">отели и гостиницы</span></a>
                        <a class="nearby-city" href="/nizhnij_novgorod/10"><span class="nearby-city-name">Нижний Новгород</span><span class="nearby-city-meta">отели и гостиницы</span></a>
                    </div>
                </div>

                <div class="city-hub-group">
                    <h3 class="city-hub-group-title">Типы локаций</h3>
                    <div class="nearby-cities-list">
                        <a class="nearby-city" href="/moskva/1/vokzal"><span class="nearby-city-name">Отели у вокзалов</span><span class="nearby-city-meta">ЖД вокзалы Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/metro"><span class="nearby-city-name">Отели у метро</span><span class="nearby-city-meta">станции метро Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/aeroport"><span class="nearby-city-name">Отели у аэропортов</span><span class="nearby-city-meta">аэропорты Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/area/tverskoj/101"><span class="nearby-city-name">Отели в центре — Тверской</span><span class="nearby-city-meta">район Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/area/arbat/3"><span class="nearby-city-name">Отели в центре — Арбат</span><span class="nearby-city-meta">район Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/street"><span class="nearby-city-name">Отели на улицах</span><span class="nearby-city-meta">улицы Москвы</span></a>
                        <a class="nearby-city" href="/moskva/1/malls"><span class="nearby-city-name">Отели рядом с ТЦ</span><span class="nearby-city-meta">торговые центры Москвы</span></a>
                    </div>
                </div>

                <div class="city-hub-group">
                    <h3 class="city-hub-group-title">Популярные объекты</h3>
                    <div class="nearby-cities-list">
                        <a class="nearby-city" href="/moskva/1/vokzal/kievskij/6"><span class="nearby-city-name">Отели у Киевского вокзала</span><span class="nearby-city-meta">вокзал</span></a>
                        <a class="nearby-city" href="/moskva/1/street/novyj_arbat_ulitsa/2059"><span class="nearby-city-name">Отели на Новом Арбате</span><span class="nearby-city-meta">улица</span></a>
                        <a class="nearby-city" href="/moskva/1/malls/hotels-near-mall/107813"><span class="nearby-city-name">Отели рядом с ТРЦ «Колумбус»</span><span class="nearby-city-meta">торговый центр</span></a>
                        <a class="nearby-city" href="/moskva/1/metro/prazhskaya/60"><span class="nearby-city-name">Отели у метро Пражская</span><span class="nearby-city-meta">метро</span></a>
                    </div>
                </div>
            </section>

            <div class="home-hero">
                <a class="home-catalog-link" href="/catalog">Каталог по странам, регионам и городам ›</a>
            </div>
        </div>
    </main>

    <script type="text/javascript">

        function openFiltersModal() { }
        function closeFiltersModal() { }
</script>


    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
