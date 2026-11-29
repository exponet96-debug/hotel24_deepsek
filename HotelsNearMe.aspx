<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="HotelsNearMe.aspx.vb" Inherits="HotelsNearMePage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Отели рядом со мной — Hotel24</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Разрешите доступ к геолокации — покажем отели рядом с вами.") %>" />
    <link rel="canonical" href="https://www.hotel24.ru/hotels-near-me" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        .content-page { max-width: 640px; margin: 0 auto; padding: 1rem 0 2rem; text-align: center; }
        .content-page p { margin-bottom: 1rem; line-height: 1.6; color: #334155; }

        .near-me-block { display: flex; flex-direction: column; align-items: center; gap: 1rem; padding: 2rem 0; }
        .near-me-block .ya-spinner { display: block; }
        .near-me-block.error p { margin-bottom: .5rem; color: #dc2626; }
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
            <h1>Отели рядом со мной</h1>
            <p>Разрешите доступ к геолокации — найдём отели поблизости.</p>

            <div id="nearMeIdle" class="near-me-block">
                <button type="button" class="btn" id="nearMeStartBtn" onclick="startNearMeSearch()">📍 Показать отели рядом</button>
            </div>

            <div id="nearMeLoading" class="near-me-block" style="display: none">
                <div class="ya-spinner"></div>
                <p>Определяем ваше местоположение…</p>
            </div>

            <div id="nearMeError" class="near-me-block error" style="display: none">
                <p id="nearMeErrorText"></p>
                <a class="btn btn-secondary" href="/online">Искать вручную</a>
            </div>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
    <script type="text/javascript">

        function startNearMeSearch() {
            document.getElementById('nearMeIdle').style.display = 'none';
            document.getElementById('nearMeError').style.display = 'none';
            document.getElementById('nearMeLoading').style.display = '';

            if (!('geolocation' in navigator)) {
                showNearMeError('Ваш браузер не поддерживает определение местоположения.');
                return;
            }

            navigator.geolocation.getCurrentPosition(
                function (position) {
                    var lat = position.coords.latitude;
                    var lng = position.coords.longitude;
                    // Отправляем форму POST, а не переходим по собранному адресу: страница
                    // выдачи принимает параметры поиска только со своей подписью, а выдаёт её
                    // в ответ на POST (см. Search_yandex.aspx.vb). Переход по адресу,
                    // собранному здесь, увёл бы человека на главную.
                    submitSearch({
                        ya: '1',
                        lat: String(lat),
                        lng: String(lng),
                        radius: '10',
                        ts: String(Math.floor(Date.now() / 1000))
                    });
                },
                function (error) {
                    var message = 'Не удалось определить местоположение.';
                    if (error.code === error.PERMISSION_DENIED) {
                        message = 'Доступ к геолокации запрещён. Разрешите её в настройках браузера или найдите отели вручную.';
                    } else if (error.code === error.TIMEOUT) {
                        message = 'Не удалось определить местоположение — истекло время ожидания.';
                    }
                    showNearMeError(message);
                },
                { enableHighAccuracy: true, timeout: 10000, maximumAge: 0 }
            );
        }

        // Скрытая форма вместо перехода по ссылке: параметры поиска уходят на /online
        // методом POST, сервер их проверяет, подписывает и сам уводит на подписанный адрес.
        function submitSearch(fields) {
            var form = document.createElement('form');
            form.method = 'post';
            form.action = '/online';

            Object.keys(fields).forEach(function (name) {
                var input = document.createElement('input');
                input.type = 'hidden';
                input.name = name;
                input.value = fields[name];
                form.appendChild(input);
            });

            document.body.appendChild(form);
            form.submit();
        }

        function showNearMeError(message) {
            document.getElementById('nearMeLoading').style.display = 'none';
            document.getElementById('nearMeErrorText').textContent = message;
            document.getElementById('nearMeError').style.display = '';
        }
</script>
</body>
</html>
