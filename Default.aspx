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
    <meta property="og:image" content="https://www.hotel24.ru/og-hotel24.png" />
    <meta name="twitter:card" content="summary_large_image" />
    <meta name="twitter:title" content="Hotel24 — поиск гостиниц" />
    <meta name="twitter:image" content="https://www.hotel24.ru/og-hotel24.png" />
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
            <div class="home-hero">
                <a class="home-catalog-link" href="/catalog">Каталог по странам, регионам и городам ›</a>
            </div>
        </div>
    </main>

    <script type="text/javascript">

        function openFiltersModal() { }
        function closeFiltersModal() { }
</script>

    <%-- Временная диагностика скорости: сколько занял каждый шаг и сколько — вся
         страница на сервере (см. замеры в Default.aspx.vb). Холодный замер, без кэша
         приложения: добавьте к адресу ?nocache=1. Убрать после диагностики. --%>
    <!-- кэш: <%= If(HotelsDb.IsCacheBypassed(), "ОБОЙДЁН, холодный замер", "используется, прогретый замер") %>; статистика: <%= StatsMs %> ms; страница целиком: <%= PageElapsedMs %> ms -->

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
