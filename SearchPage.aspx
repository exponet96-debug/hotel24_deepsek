<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="SearchPage.aspx.vb" Inherits="SearchPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Поиск гостиниц — Hotel24</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Поиск гостиниц, отелей и апартаментов по городу и датам: цены, карта, отзывы. Подберите жильё на Hotel24.") %>" />
    <meta name="robots" content="index, follow" />
    <link rel="canonical" href="https://www.hotel24.ru/search" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>

    <style>
        .search-hero { padding: 2.5rem 0 .5rem; text-align: center; }
        .search-hero h1 { font-size: 1.75rem; margin-bottom: .5rem; color: #0f172a; }
        .search-hero .subtitle { max-width: 36rem; margin: 0 auto 2rem; }

        .search-links {
            display: flex; flex-wrap: wrap; justify-content: center; gap: .75rem; margin: 2rem 0 1rem;
        }
        .search-link {
            display: inline-flex; align-items: center; gap: .375rem; padding: .625rem 1.125rem;
            border-radius: 9999px; border: 1px solid #e2e8f0; color: #334155; text-decoration: none;
            font-size: .875rem; font-weight: 600; background: #fff;
            transition: border-color .15s ease, background-color .15s ease;
        }
        .search-link:hover { border-color: #4f46e5; background: #eef2ff; color: #4338ca; }

        .search-about {
            max-width: 44rem; margin: 2rem auto 0; color: #475569;
            font-size: .9375rem; line-height: 1.6;
        }
        .search-about h2 { margin: 0 0 .5rem; font-size: 1.0625rem; font-weight: 600; color: #0f172a; }

        /* Кнопка мобильных фильтров — от страницы результатов; здесь фильтровать нечего. */
        .ya-mobile-filters-btn { display: none !important; }

        @media (max-width: 520px) {
            .search-hero { padding: 1.75rem 0 .5rem; }
            .search-hero h1 { font-size: 1.375rem; }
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
        <div class="search-hero">
            <h1>Поиск гостиниц</h1>
            <p class="subtitle">
                Укажите город или адрес, даты и число гостей — покажем свободные варианты
                с ценами, на карте и с отзывами.
            </p>
        </div>

        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="search-links">
            <a class="search-link" href="/catalog">🗂 Каталог городов</a>
            <%-- Ведёт к партнёру: своего поиска рейсов у нас больше нет, /rasp отдаёт
                 редирект на главную. Метка партнёрской программы в адресе обязательна,
                 без неё переход не засчитывается. --%>
            <a class="search-link" href="https://travel.yandex.ru/trains/?affiliate_clid=2767477&erid=5jtCeReNx12oajjGdv7hBCK&utm_source=distribution&utm_medium=cpa" target="_blank" rel="nofollow noindex noopener">🚆 Расписание и билеты</a>
            <a class="search-link" href="/help">❓ Как искать гостиницу</a>
            <a class="search-link" href="/wishlist">♥ Избранное</a>
        </div>

        <div class="search-about">
            <h2>Как это работает</h2>
            <p>
                Поиск идёт по датам заезда и выезда: показываются те варианты, которые свободны
                именно на ваши дни, с ценой за весь срок. Можно искать по городу целиком, а можно
                по конкретному адресу — тогда список отсортируется по расстоянию от него.
            </p>
            <p>
                Если город известен, а даты ещё нет, начните с
                <a href="/catalog">каталога</a>: там гостиницы собраны по странам, областям и
                курортам, с ценами и картой.
            </p>
        </div>

        <%= RenderBreadcrumbs() %>
    </div>

    <script type="text/javascript">
        // Заглушки: разметка формы зовёт их на странице результатов, где есть фильтры.
        function openFiltersModal() { }
        function closeFiltersModal() { }
    </script>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
