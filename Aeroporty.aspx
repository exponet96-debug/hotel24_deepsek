<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Aeroporty.aspx.vb" Inherits="AeroportyCatalog" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= GetPageTitle() %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <% If String.IsNullOrEmpty(ErrorMessage) Then %>
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        .streets-grid {
            display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: .5rem;
            margin-bottom: 1.5rem;
        }
        .street-chip {
            display: flex; align-items: center; gap: .5rem;
            border: 1px solid #e2e8f0; border-radius: .5rem; padding: .625rem .875rem;
            font-size: .875rem; color: #334155; text-decoration: none; background: #fff;
        }
        .street-chip:hover { border-color: #94a3b8; background: #f8fafc; }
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
        <%-- Поиск гостиниц прямо из каталога — та же форма, что на главной и
             на лендингах (SearchForm.ascx), и уходит туда же: POST на /online. Каталог
             отвечает на вопрос "что есть в городе", а отсюда человек сразу идёт
             искать жильё, не возвращаясь на главную.

             Выше h1 и вне веток с ошибкой: контрол с runat="server" может быть на
             странице только один — одно место для всех веток разметки и сразу
             под шапкой, где его и ищут. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />
        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <h1>Аэропорты</h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>
        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <%-- Карта города — та же, что на лендинге города, и кнопка с тем же id: его ищет
             map-fullscreen-claude.js. Карточек выдачи здесь нет, поэтому карта открывается по
             городу из #mapTempData внизу страницы, а метки гостиниц она догружает по видимой
             части — тем же запросом, что при перемещении карты на лендинге. --%>
        <button type="button" class="show-map-btn" id="showmap">🗺 Показать на карте</button>

        <% If Aeroporty.Count = 0 Then %>
        <div class="empty">Аэропорты не найдены.</div>
        <% Else %>
        <div class="streets-grid">
            <% For Each aeroport In Aeroporty %>
            <a class="street-chip" href="<%= AeroportHref(aeroport) %>">
                <%= H(aeroport.VokName) %>
            </a>
            <% Next %>
        </div>
        <% End If %>
        <% End If %>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <% If ResolvedCityId > 0 Then %>
    <%-- Настройки полноэкранной карты (window.temp) — тем же способом и под тем же
         идентификатором, что на лендинге города: скрипт карты читает этот атрибут сам. --%>
    <div id="mapTempData" data-temp="<%= H(HotelsFormat.CityMapTempJson(ResolvedCityId, ResolvedCountryId, ResolvedCityName, ResolvedCityLat, ResolvedCityLng)) %>" style="display: none" aria-hidden="true"></div>
    <%-- Сам скрипт карты — самый большой на сайте, и каталогу на загрузке он не нужен
         вовсе: грузим его в простое после load, а если человек нажал раньше — немедленно,
         перехватив pointerdown на фазе погружения (обработчик самого скрипта к этому
         моменту ещё не навешен, и первый клик иначе пропал бы). Тот же приём, что на
         лендинге города. --%>
    <script>
        (function () {
            var src = '/map-fullscreen-claude.js?v=<%= HotelsFormat.AssetVersion("~/map-fullscreen-claude.js") %>';
            var started = false;

            function loadMapScript() {
                if (started) { return; }
                started = true;
                var s = document.createElement('script');
                s.src = src;
                document.body.appendChild(s);
            }

            document.addEventListener('pointerdown', function (e) {
                var t = e.target;
                if (t && t.closest && t.closest('#showmap')) {
                    loadMapScript();
                }
            }, true);

            function scheduleMapScript() {
                if (window.requestIdleCallback) {
                    requestIdleCallback(loadMapScript, { timeout: 2500 });
                } else {
                    setTimeout(loadMapScript, 800);
                }
            }

            if (document.readyState === 'complete') {
                scheduleMapScript();
            } else {
                window.addEventListener('load', scheduleMapScript);
            }
        })();
    </script>
    <% End If %>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
