<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Trip.aspx.vb" Inherits="TripPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Поездка — Hotel24</title>
    <meta name="robots" content="noindex, nofollow" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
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
            <%-- Значок посетителя: вошёл — кружок с буквой почты и ссылкой в кабинет,
                 не вошёл — человечек со ссылкой на вход. Разметку собирает
                 HotelsApp.Accounts.HeaderAvatar: шапка на сайте не общий контрол, а копия
                 в каждой странице, и одно место на всех избавляет от полусотни
                 одинаковых правок. --%>
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <div class="container">
        <div class="auth-page account-page">
            <% If Problem.Length > 0 Then %>
            <h1 class="auth-title">Поездка</h1>
            <p class="auth-problem"><%= HotelsFormat.H(Problem) %></p>
            <p class="auth-switch"><a href="/account?tab=trips">Все поездки</a></p>
            <% Else %>
            <h1 class="auth-title"><%= HotelsFormat.H(Plan.Title) %></h1>

            <%-- Главная оговорка страницы. План — снимок того, что нашлось в день
                 сохранения: цены и наличие с тех пор другие. Поэтому дата снимка стоит
                 прямо под заголовком, а не мелким шрифтом внизу. --%>
            <p class="auth-hint">Сохранено <%= HotelsFormat.H(SavedText()) %>. Цены и наличие с тех пор могли измениться — это снимок, а не живая выдача.</p>

            <% If Routes.Count > 0 Then %>
            <h2 class="auth-subtitle">Как доехать</h2>
            <ul class="auth-viewed">
                <% For Each route As System.Collections.Generic.Dictionary(Of String, Object) In Routes %>
                <li>
                    <span class="auth-viewed-name">
                        <%= HotelsFormat.H(Field(route, "transport")) %>
                        <%= HotelsFormat.H(Field(route, "number")) %>
                        <%= HotelsFormat.H(Field(route, "departure")) %> — <%= HotelsFormat.H(Field(route, "arrival")) %>
                    </span>
                    <span class="auth-viewed-meta">
                        <%= HotelsFormat.H(Field(route, "duration")) %>
                        <%= HotelsFormat.H(Field(route, "carrier")) %>
                        <%= HotelsFormat.H(Field(route, "price")) %>
                    </span>
                </li>
                <% Next %>
            </ul>

            <% If RaspUrl().Length > 0 Then %>
            <p class="auth-switch"><a href="<%= HotelsFormat.H(RaspUrl()) %>">Посмотреть расписание на сегодня</a></p>
            <% End If %>
            <% End If %>

            <% If Hotels.Count > 0 Then %>
            <h2 class="auth-subtitle">Где жить</h2>
            <ul class="auth-viewed">
                <% For Each hotel As System.Collections.Generic.Dictionary(Of String, Object) In Hotels %>
                <li>
                    <%-- Ссылка партнёрская и к этому дню, скорее всего, устарела вместе с
                         датами в ней — поэтому rel как у остальных партнёрских ссылок
                         сайта, и рядом стоит переход к живому поиску. --%>
                    <% If Field(hotel, "url").Length > 0 Then %>
                    <a href="<%= HotelsFormat.H(Field(hotel, "url")) %>" target="_blank" rel="nofollow noindex noopener noreferrer"><%= HotelsFormat.H(Field(hotel, "name")) %></a>
                    <% Else %>
                    <span class="auth-viewed-name"><%= HotelsFormat.H(Field(hotel, "name")) %></span>
                    <% End If %>
                    <span class="auth-viewed-meta"><%= HotelsFormat.H(Field(hotel, "price")) %></span>
                </li>
                <% Next %>
            </ul>
            <% End If %>

            <p class="auth-switch"><a href="<%= HotelsFormat.H(SearchAgainUrl()) %>">Искать жильё заново — с сегодняшними ценами</a></p>

            <% If Plan.Reply.Length > 0 Then %>
            <h2 class="auth-subtitle">Что сказал помощник</h2>
            <p class="auth-trip-reply"><%= HotelsFormat.H(Plan.Reply) %></p>
            <% End If %>

            <p class="auth-switch"><a href="/account?tab=trips">Все поездки</a> · <a href="/chat">Спросить помощника ещё раз</a></p>
            <% End If %>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <%-- Счётчиков на страницах учётной записи нет, см. ShowCounters в Footer.ascx.vb. --%>
    <uc:Footer runat="server" id="SiteFooterControl" ShowCounters="false" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
