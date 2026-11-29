<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Contacts.aspx.vb" Inherits="ContactsPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Контакты и реквизиты — Hotel24</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Контакты и юридические реквизиты сервиса Hotel24 — как с нами связаться.") %>" />
    <link rel="canonical" href="https://www.hotel24.ru/contacts" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        .content-page { max-width: 720px; margin: 0 auto; padding: 1rem 0 2rem; }
        .content-page p { margin-bottom: 1rem; line-height: 1.6; color: #334155; }
        .content-page h2 { font-size: 1.125rem; margin: 2rem 0 .75rem; color: #0f172a; }
        .contacts-list { list-style: none; padding: 0; margin: 0 0 1.5rem; }
        .contacts-list li { margin-bottom: .75rem; font-size: .9375rem; color: #334155; }
        .contacts-list a { color: #2563eb; text-decoration: none; }
        .contacts-list a:hover { text-decoration: underline; }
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
            <h1>Контакты и реквизиты</h1>
            <p>Сервис поиска и бронирования гостиниц. Если у вас есть вопросы по работе сайта, размещению информации или сотрудничеству — свяжитесь с нами.</p>

            <h2>Контактная информация</h2>
            <ul class="contacts-list">
                <li>Компания: ИП Болдаев АН</li>
                <li>Email: <a href="mailto:hotel24@yandex.ru">hotel24@yandex.ru</a></li>
                <li>Телефон: <a href="tel:+74955024640">+7 (495) 502-46-40</a></li>
                <li>Время работы: ежедневно с 9:00 до 21:00 (МСК)</li>
            </ul>

            <h2>Юридические реквизиты</h2>
            <ul class="contacts-list">
                <li>ИНН: 332760550012</li>
                <li>ОГРНИП: 322774600167566</li>
                <li>Юридический адрес: 121069, г. Москва, Мерзляковский пер 5/1</li>
                <li>Фактический адрес: 121069, Россия, г. Москва, Скатертный переулок, 17, стр. 1</li>
            </ul>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
