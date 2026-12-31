<%@ Control Language="VB" AutoEventWireup="true" CodeFile="Footer.ascx.vb" Inherits="SiteFooter" %>
<%@ Import Namespace="HotelsApp" %>

<%-- Общий значок ИИ-помощника: одна <symbol>, её переиспользуют шапка, плавающая
     кнопка и мобильная панель через <use href="#ai-assistant-icon">. --%>
<svg xmlns="http://www.w3.org/2000/svg" class="ai-icon-sprite" aria-hidden="true" focusable="false">
    <symbol id="ai-assistant-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
        <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
        <path d="M8.4 12.2 12 9.3l3.6 2.9" />
        <path d="M9.6 11.8v3.1h4.8v-3.1" />
    </symbol>
</svg>

<div class="mobile-nav-bar" id="mobileNavBar">
    <a href="/" class="mobile-nav-logo">
        <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" />
    </a>
    <div class="mobile-nav-actions">
        <%-- Выбор валюты: кнопку включает страница (ShowCurrencyButton), сам список — в её
             модале. См. Footer.ascx.vb. --%>
        <% If ShowCurrencyButton Then %>
        <button type="button" class="header-currency-btn" onclick="openCurrencyModal()"
                aria-haspopup="dialog" aria-label="Валюта цен">
            <span class="header-currency-sign"><%= HotelsFormat.H(CurrencyButtonLabel) %></span>
            <span class="header-currency-chevron" aria-hidden="true">⌄</span>
        </button>
        <% End If %>

        <%-- ИИ-помощник. На телефоне шапки сайта не видно совсем (.site-header скрыта в
             site.css), и эта панель — единственное место, откуда к нему можно попасть
             с любой страницы. Только значок: рядом сердечко и бургер, подпись не влезет. --%>
        <a href="/chat" class="site-header-ai" aria-label="ИИ-помощник по подбору жилья">
            <svg aria-hidden="true" focusable="false"><use href="#ai-assistant-icon"></use></svg>
        </a>

        <a href="/wishlist" class="site-header-wishlist" aria-label="Избранное">
            ♥
            <span class="wishlist-count"></span>
        </a>
        <%= ThemeToggle.MobileButtonHtml() %>
        <button type="button" class="mobile-nav-burger" onclick="toggleMobileNav()" aria-label="Меню" aria-expanded="false">
            ☰
        </button>
    </div>
</div>

<div id="mobileNavBackdrop" class="modal-backdrop" onclick="closeMobileNav()"></div>
<nav id="mobileNavDrawer" class="mobile-nav-drawer">
    <div class="mobile-nav-drawer-header">
        <span>Меню</span>
        <button type="button" class="btn-close-filters" onclick="closeMobileNav()" aria-label="Закрыть">×</button>
    </div>
    <div class="mobile-nav-drawer-links">
        <a href="/">Главная</a>
        <a href="/hotels-near-me">Отели рядом со мной</a>
        <a href="/catalog">Каталог</a>
        <a href="/chat">ИИ-помощник</a>
        <a href="/wishlist">Избранное<span class="wishlist-count"></span></a>
        <a href="/help">Как искать гостиницу</a>
        <a href="/promocodes">Промокоды</a>
        <a href="/partners">Партнёры</a>
        <a href="/about">О нас</a>
        <a href="/contacts">Контакты</a>
        <a href="/privacy">Обработка персональных данных</a>
        <% If ShowAccountLink Then %>
        <a href="<%= AccountLinkUrl %>"><%= AccountLinkText %></a>
        <%-- Выход рядом с кабинетом — вошедшему. На телефоне это меню и есть всё меню
             сайта: настоящая шапка там скрыта, и другого места для выхода нет. --%>
        <% If AccountSignedIn Then %>
        <a href="/account?logout=1">Выйти</a>
        <% End If %>
        <% End If %>
    </div>
</nav>

<footer class="site-footer">
    <div class="site-footer-inner">
        <nav class="site-footer-nav">
            <a href="/">Главная</a>
            <a href="/catalog">Каталог</a>

            <a href="/chat">ИИ-помощник</a>
            <a href="/wishlist">Избранное<span class="wishlist-count"></span></a>
            <a href="/hotels-near-me">Отели рядом со мной</a>
            <a href="/help">Как искать гостиницу</a>
            <a href="/promocodes">Промокоды</a>
            <a href="/partners">Партнёры</a>
            <a href="/about">О нас</a>
            <a href="/contacts">Контакты</a>
            <%-- Политика обработки персональных данных. Ссылка на неё обязана быть видна с
                 любой страницы: страница /privacy была, а попасть на неё можно было только
                 набрав адрес руками. --%>
            <a href="/privacy">Обработка персональных данных</a>
            <%-- Учётная запись. Подпись и адрес зависят от того, вошёл человек или нет —
                 см. AccountLinkText в Footer.ascx.vb. Показывать ли ссылку вообще, решает
                 ShowAccountLink там же. --%>
            <% If ShowAccountLink Then %>
            <a href="<%= AccountLinkUrl %>"><%= AccountLinkText %></a>
            <% If AccountSignedIn Then %>
            <a href="/account?logout=1">Выйти</a>
            <% End If %>
            <% End If %>
        </nav>
        <p class="site-footer-cities">
            <span>Популярные города:</span>
            <a href="/moskva/1">Москва</a> ·
            <a href="/sankt-peterburg/2">Санкт-Петербург</a> ·
            <a href="/sochi/19">Сочи</a> ·
            <a href="/kazan/3">Казань</a> ·
            <a href="/nizhnij_novgorod/10">Нижний Новгород</a>
        </p>
        <p class="site-footer-copy">© <%= CurrentYear %> hotel24.ru. Все права защищены.</p>
        <%-- Строки с промокодом здесь больше нет — убрал владелец. Она стояла на всех
             страницах сайта и повторяла то, что теперь лежит на /promocodes, а ссылка на
             ту страницу стоит рядом, в этом же подвале и в меню.

             Сборщик условий HotelsFormat.PromoCodeTermsText после этого не зовёт никто, и
             стиль .site-footer-promo в footer.css тоже остался без разметки. Оба оставлены
             нарочно: строку могут вернуть, а удалять рабочий код ради чистоты — значит
             писать его заново, когда передумают. --%>
    </div>
</footer>

<%-- h24-drawer-ready-snippet:start --%>
<%-- Выезжающая панель гостиницы. Скрипт — во внешнем файле drawer.js в корне сайта
     (его пишет установщик из _tools/h24-theme/drawer.snippet.html).
     22.12.2026: вынесено из разметки файлом: инлайн занимал ~290 КБ в каждой
     странице и не кэшировался браузером. --%>
<script defer src="/drawer.js?v=<%= HotelsFormat.AssetVersion("~/drawer.js") %>"></script>
<%-- h24-drawer-ready-snippet:end --%>


<%-- Билетной панели «Ж/д билеты / Авиабилеты» внизу экрана телефона больше нет —
     убрал владелец. Переменная --ticket-bar-h в footer.css оставлена и равна нулю:
     от неё считают отступы плавающие кнопки помощника. --%>

    <%-- Избранное вошедшего посетителя живёт не только в браузере, но и в базе, и
         скрипту (wishlist.js) нужно знать две вещи: что человек вошёл и каким разовым
         ключом подписывать запросы к /favorites.ashx. Саму cookie входа скрипт
         прочитать не может — она HttpOnly. Не вошёл — этой строки нет вовсе, и скрипт
         работает как раньше, целиком в браузере. --%>
    <% If AccountSignedIn Then %>
    <script>window.hotel24Account = { fk: "<%= AccountFormKey %>" };</script>
    <% End If %>

    <%-- Счётчики — Метрика, своя картинка для клиентов без JavaScript и Google Analytics.
         Страница может их выключить (ShowCounters="false" у тега uc:Footer): так сделано на
         /register, /login и /account — это не страницы сайта в смысле посещаемости, и
         поведение человека на форме входа ни Метрике, ни Google знать незачем. --%>
    <% If ShowCounters Then %>
    <script type="text/javascript">(function(m,e,t,r,i,k,a){m[i] = m[i] || function () { (m[i].a = m[i].a || []).push(arguments) };
m[i].l=1*new Date();for (var j = 0; j < document.scripts.length; j++) {if (document.scripts[j].src === r) { return; }}
k=e.createElement(t),a=e.getElementsByTagName(t)[0],k.async=1,k.src=r,a.parentNode.insertBefore(k,a)})(window, document, "script", "https://mc.yandex.ru/metrika/tag.js", "ym");
ym(9288445, "init", {
clickmap:true,trackLinks:true,accurateTrackBounce:true,
webvisor:true,trackHash:true});</script>
    <noscript><div><img src="https://mc.yandex.ru/watch/9288445" style="position:absolute; left:-9999px;" alt="" /></div></noscript>
    <%-- Своя невидимая картинка рядом с яндексовой и ровно по тому же принципу: содержимое
         noscript браузер грузит только при выключенном JavaScript. Значит каждое обращение к
         px.gif в логе IIS — клиент без JS, то есть почти наверняка обходчик, а не человек.
         Кто это был, видно на /stat?view=logs в разделе "Клиенты без JavaScript".

         Ни обработчика, ни записи в базу: это обычный файл в 43 байта, считает его разбор
         логов. Путь страницы и метка времени в адресе — см. PixelUrl в Footer.ascx.vb. --%>
    <noscript><div><img src="<%= PixelUrl %>" style="position:absolute; left:-9999px;" width="1" height="1" alt="" /></div></noscript>
    <script async src="https://www.googletagmanager.com/gtag/js?id=G-SKK0LCWDQ7"></script>
    <script>window.dataLayer = window.dataLayer || [];
function gtag() {dataLayer.push(arguments); }
gtag("js", new Date());gtag("config", "G-SKK0LCWDQ7");</script>
    <% End If %>

    <script defer src="/footer.js?v=<%= HotelsFormat.AssetVersion("~/footer.js") %>"></script>
