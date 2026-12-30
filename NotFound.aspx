<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="NotFound.aspx.vb" Inherits="NotFoundPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Страница не найдена — Hotel24</title>
    <meta name="description" content="Такой страницы не существует или она была перемещена. Найдите гостиницу через поиск или каталог Hotel24." />
    <meta name="robots" content="noindex, follow" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>
    <style>
        .notfound-hero { padding: 3rem 0 1rem; text-align: center; }

        .notfound-badge {
            position: relative; width: 6.5rem; height: 6.5rem; margin: 0 auto 1.5rem;
            display: flex; align-items: center; justify-content: center;
        }
        .notfound-badge::before {
            content: ""; position: absolute; inset: 0; border-radius: 9999px;
            background: linear-gradient(135deg, #4f46e5, #818cf8, #22c55e, #4f46e5);
            background-size: 300% 300%; opacity: .16; animation: notfoundGradient 4s ease infinite;
        }
        .notfound-badge-emoji { font-size: 3rem; line-height: 1; }
        @keyframes notfoundGradient {
            0%, 100% { background-position: 0% 50%; }
            50% { background-position: 100% 50%; }
        }
        .notfound-code {
            font-size: 4.5rem; font-weight: 800; line-height: 1; margin-bottom: .5rem;
            background: linear-gradient(135deg, #4f46e5, #22c55e);
            -webkit-background-clip: text; background-clip: text; color: transparent;
        }
        .notfound-hero h1 { font-size: 1.5rem; margin-bottom: .5rem; color: #0f172a; }
        .notfound-hero .subtitle { max-width: 34rem; margin: 0 auto 2rem; }

        .notfound-links {
            display: flex; flex-wrap: wrap; justify-content: center; gap: .75rem; margin: 2rem 0 1rem;
        }
        .notfound-link {
            display: inline-flex; align-items: center; gap: .375rem; padding: .625rem 1.125rem;
            border-radius: 9999px; border: 1px solid #e2e8f0; color: #334155; text-decoration: none;
            font-size: .875rem; font-weight: 600; background: #fff;
            transition: border-color .15s ease, background-color .15s ease;
        }
        .notfound-link:hover { border-color: #4f46e5; background: #eef2ff; color: #4338ca; }

        .ya-mobile-filters-btn { display: none !important; }

        @media (max-width: 520px) {
            .notfound-hero { padding: 2rem 0 .5rem; }
            .notfound-code { font-size: 3.25rem; }
            .notfound-hero h1 { font-size: 1.25rem; }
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

    <div class="container">
        <div class="notfound-hero">
            <div class="notfound-badge">
                <span class="notfound-badge-emoji" aria-hidden="true">🧭</span>
            </div>
            <div class="notfound-code">404</div>
            <h1>Такой страницы не существует</h1>
            <p class="subtitle">
                Возможно, ссылка устарела, была введена с опечаткой, или страница уже переехала.
                Зато поиск гостиниц работает как обычно — попробуйте прямо здесь.
            </p>
        </div>

        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="notfound-links">
            <a class="notfound-link" href="/">🏠 Главная</a>
            <a class="notfound-link" href="/catalog">🗂 Каталог городов</a>
            <a class="notfound-link" href="/help">❓ Как искать гостиницу</a>
            <a class="notfound-link" href="/wishlist">♥ Избранное</a>
        </div>
    </div>

    <script type="text/javascript">

        function openFiltersModal() { }
        function closeFiltersModal() { }
</script>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
