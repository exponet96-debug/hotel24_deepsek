<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Partners.aspx.vb" Inherits="PartnersPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Партнёры — Hotel24</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Предложения от партнёров Hotel24 для путешествий и бронирования.") %>" />
    <link rel="canonical" href="https://www.hotel24.ru/partners" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        .content-page { max-width: 720px; margin: 0 auto; padding: 1rem 0 2rem; }
        .content-page > p { margin-bottom: 1.5rem; line-height: 1.6; color: #334155; }
        .partner-card {
            padding: 1.5rem;
            border: 1px solid #e2e8f0;
            border-radius: 1rem;
            background: #fff;
            box-shadow: 0 .5rem 2rem rgba(15, 23, 42, .08);
            text-align: center;
        }
        .partner-card + .partner-card { margin-top: 1.5rem; }
        .partner-card h2 { margin: 0 0 .5rem; font-size: 1.375rem; color: #0f172a; }
        .partner-card p { margin: 0; line-height: 1.6; color: #475569; }
        #travelWidget { margin-top: 1.25rem; min-height: 240px; }
        .partner-frame { display: block; max-width: 100%; margin: 1.25rem auto 0; }
    </style>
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

    <main class="container">
        <div class="content-page">
            <h1>Партнёры</h1>
            <p>Предложения от партнёров Hotel24 для путешествий и бронирования.</p>
            <section class="partner-card" aria-labelledby="yatravel-title">
                <h2 id="yatravel-title">Яндекс Путешествия</h2>
                <p>Поиск отелей в Москве и других городах.</p>
                <div id="travelWidget"></div>
                <script async src="https://aflt.travel.yandex.ru/widgets/api.js" type="text/javascript"></script>
                <script type="text/javascript">
                    (function (w) {
                        function start() {
                            w.removeEventListener('YaTravelAffiliateLoaded', start);
                            w.YaTravelAffiliate.createWidget({
                                "type": "hotelsSearchForm",
                                "containerId": "travelWidget",
                                "widgetParams": {
                                    "pointTo": {
                                        "geoId": 213
                                    }
                                },
                                "urlParams": {
                                    "origin": "https://travel.yandex.ru/",
                                    "partner": "distribution",
                                    "params": {
                                        "affiliate_clid": "2767478",
                                        "affiliate_vid": "ya_search_form",
                                        "service": "hotelsSearchForm",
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
            </section>
            <section class="partner-card" aria-labelledby="ostrovok-title">
                <h2 id="ostrovok-title">Островок</h2>
                <p>Поиск и бронирование отелей для путешествий и командировок.</p>
                <script src="https://cpa.ostrovok.ru/static/widget/scripts/197063c5d93d441af59eefd42980bd6c.js" type="text/javascript" charset="utf-8" async></script>
            </section>
            <section class="partner-card" aria-labelledby="tripcom-title">
                <h2 id="tripcom-title">Trip.com</h2>
                <p>Отели, билеты и другие предложения для путешествий.</p>
                <iframe class="partner-frame" border="0" src="https://ru.trip.com/partners/ad/S21478907?Allianceid=11051461&amp;SID=333747422&amp;trip_sub1=" style="width:320px;height:320px;border:none" frameborder="0" scrolling="no" id="S21478907" title="Партнёрские предложения Trip.com" loading="lazy"></iframe>
            </section>
        </div>
    </main>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
