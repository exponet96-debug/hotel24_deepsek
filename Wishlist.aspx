<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Wishlist.aspx.vb" Inherits="WishlistPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Избранное — Hotel24</title>
    <meta name="description" content="Сохранённые отели — ваш список избранного на Hotel24." />

    <meta name="robots" content="noindex, follow" />
    <link rel="canonical" href="https://www.hotel24.ru/wishlist" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        .content-page { max-width: 960px; margin: 0 auto; padding: 1rem 0 2rem; }

        .wishlist-empty { padding: 3rem 1rem; text-align: center; color: #64748b; }
        .wishlist-empty a { color: #4f46e5; font-weight: 600; text-decoration: none; }
        .wishlist-empty a:hover { text-decoration: underline; }

        .wishlist-remove {
            display: inline-flex; align-items: center; gap: .25rem;
            margin-top: .75rem; margin-left: .75rem;
            background: none; border: none; padding: 0;
            font-size: .8125rem; color: #94a3b8; cursor: pointer;
        }
        .wishlist-remove:hover { color: #ef4444; }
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
        <div class="content-page">
            <h1>Избранное</h1>
            <%-- Подпись зависит от того, вошёл человек или нет: у вошедшего список
                 лежит в учётной записи и переезжает на любое устройство, у остального
                 — по-прежнему только в этом браузере (см. SignedIn в Wishlist.aspx.vb). --%>
            <% If SignedIn Then %>
            <p class="subtitle">Отели, которые вы отметили сердечком на карточке. Список хранится в вашей учётной записи — он будет и на телефоне, если войти там же.</p>
            <% Else %>
            <p class="subtitle">Отели, которые вы отметили сердечком на карточке — хранятся в этом браузере. <a href="/login">Войдите</a>, и список останется с вами на любом устройстве.</p>
            <% End If %>

            <div id="wishlistEmpty" class="wishlist-empty" style="display:none">
                Список пуст. Отмечайте отели сердечком на <a href="/online">странице поиска</a>, чтобы сохранить их сюда.
            </div>
            <div id="wishlistList" class="hotel-list"></div>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
