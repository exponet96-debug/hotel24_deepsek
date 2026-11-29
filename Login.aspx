<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Login.aspx.vb" Inherits="LoginPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Вход — Hotel24</title>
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
        <div class="auth-page">
            <h1 class="auth-title">Вход</h1>

            <% If Notice.Length > 0 Then %>
            <p class="auth-notice"><%= HotelsFormat.H(Notice) %></p>
            <% End If %>

            <% If Problem.Length > 0 Then %>
            <p class="auth-problem"><%= HotelsFormat.H(Problem) %></p>
            <% End If %>

                <%-- Вход через Яндекс. Кнопки нет вовсе, пока не заданы настройки
                     приложения (YandexOAuthClientId и YandexOAuthClientSecret) — см.
                     App_Code/YandexLogin.vb. Это обычная ссылка, а не форма: переход
                     начинает и заканчивает одна страница /yandex-login. --%>
                <% If YandexEnabled Then %>
                <a class="auth-yandex" href="/yandex-login" rel="nofollow">
                    <span class="auth-yandex-mark" aria-hidden="true">Я</span>
                    Войти через Яндекс
                </a>
                <p class="auth-or"><span>или</span></p>
                <% End If %>

            <form method="post" action="/login" class="auth-form" autocomplete="on">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />

                <label class="auth-label" for="email">Почта</label>
                <input class="auth-input" type="email" id="email" name="email" inputmode="email"
                       autocomplete="email" required maxlength="256"
                       value="<%= HotelsFormat.H(EmailValue) %>" placeholder="ivan@mail.ru" />

                <label class="auth-label" for="password">Пароль</label>
                <input class="auth-input" type="password" id="password" name="password"
                       autocomplete="current-password" required maxlength="128" />

                <button type="submit" class="auth-submit">Войти</button>
            </form>

            <p class="auth-switch">Нет учётной записи? <a href="/register">Зарегистрироваться</a></p>
            <p class="auth-note">Забыли пароль — напишите нам на <a href="mailto:hotel24@yandex.ru">hotel24@yandex.ru</a>: восстановления пароля на сайте пока нет.</p>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <%-- Счётчики на страницах учётной записи выключены: ShowCounters="false".
         Это служебные формы, а не содержание сайта; Вебвизор Метрики к тому же
         записывает и то, что человек набирает на странице. --%>
    <uc:Footer runat="server" id="SiteFooterControl" ShowCounters="false" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
    <script src="/auth-password.js?v=<%= HotelsFormat.AssetVersion("~/auth-password.js") %>"></script>
</body>
</html>
