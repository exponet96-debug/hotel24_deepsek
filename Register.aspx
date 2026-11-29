<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Register.aspx.vb" Inherits="RegisterPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Регистрация — Hotel24</title>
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
            <h1 class="auth-title">Регистрация</h1>
            <p class="auth-lead">Учётная запись нужна, чтобы избранное и прошлые поиски оставались с вами на любом устройстве.</p>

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

            <form method="post" action="/register" class="auth-form" autocomplete="on">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />

                <label class="auth-label" for="email">Почта</label>
                <input class="auth-input" type="email" id="email" name="email" inputmode="email"
                       autocomplete="email" required maxlength="256"
                       value="<%= HotelsFormat.H(EmailValue) %>" placeholder="ivan@mail.ru" />

                <label class="auth-label" for="password">Пароль</label>
                <input class="auth-input" type="password" id="password" name="password"
                       autocomplete="new-password" required minlength="8" maxlength="128" />
                <p class="auth-hint">Не короче 8 знаков, с буквами и цифрами.</p>

                <label class="auth-label" for="password2">Пароль ещё раз</label>
                <input class="auth-input" type="password" id="password2" name="password2"
                       autocomplete="new-password" required minlength="8" maxlength="128" />

                <%-- Капча. Виджет тот же, что у заслонки каталога: он отправляет свой разовый
                     ответ на /captchacheck.ashx, тот спрашивает Яндекс и только после его «да»
                     ставит подписанную cookie. Проверять ответ капчи на стороне страницы
                     нельзя — он виден в браузере. Адрес обработчика строчными буквами:
                     правило Lowercase_urls отдаёт на адрес с заглавной 301, а после 301
                     браузер повторяет запрос методом GET, и POST теряется. --%>
                <% If NeedCaptcha Then %>
                <div class="auth-captcha">
                    <div id="captcha-container"></div>
                    <p class="auth-hint" id="captchaHint">Подтвердите, что вы не робот — кнопка включится после проверки.</p>
                </div>
                <% End If %>

                <button type="submit" class="auth-submit" id="authSubmit"<%= If(NeedCaptcha, " disabled=""disabled""", "") %>>Зарегистрироваться</button>
            </form>

            <p class="auth-switch">Уже есть учётная запись? <a href="/login">Войти</a></p>
            <%-- Согласие на обработку данных даётся здесь, и ссылка обязана вести на сам
                 документ, а не около него. Раньше эта строка отправляла «о сервисе» и в
                 «контакты» — к политике отношения они не имеют, а политики на сайте тогда
                 ещё и не было. --%>
            <p class="auth-note">Регистрируясь, вы соглашаетесь на обработку персональных данных на условиях <a href="/privacy">политики обработки персональных данных</a>.</p>

            <% If DiagText.Length > 0 Then %>
            <pre class="auth-diag"><%= HotelsFormat.H(DiagText) %></pre>
            <% End If %>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <%-- Счётчики на страницах учётной записи выключены: ShowCounters="false".
         Это служебные формы, а не содержание сайта; Вебвизор Метрики к тому же
         записывает и то, что человек набирает на странице. --%>
    <uc:Footer runat="server" id="SiteFooterControl" ShowCounters="false" />

    <% If NeedCaptcha Then %>
    <script>
        function hotel24CaptchaDone(token) {
            var x = new XMLHttpRequest();
            x.open("POST", "/captchacheck.ashx", true);
            x.setRequestHeader("Content-Type", "application/x-www-form-urlencoded");
            x.onload = function () {
                if (x.responseText === "ok") {
                    // Страницу НЕ перезагружаем: человек уже набрал почту и пароль, и
                    // перезагрузка стёрла бы их. Отметка о пройденной капче лежит в cookie,
                    // и сервер увидит её при отправке формы.
                    var box = document.querySelector(".auth-captcha");
                    if (box) { box.parentNode.removeChild(box); }
                    var go = document.getElementById("authSubmit");
                    if (go) { go.removeAttribute("disabled"); }
                } else if (window.smartCaptcha) {
                    window.smartCaptcha.reset();
                }
            };
            x.send("token=" + encodeURIComponent(token));
        }
        function smartCaptchaInit() {
            if (!window.smartCaptcha) { return; }
            window.smartCaptcha.render("captcha-container", {
                sitekey: "<%= CaptchaSiteKey %>",
                "data-hl": "ru",
                callback: hotel24CaptchaDone
            });
        }
    </script>
    <script src="https://smartcaptcha.yandexcloud.net/captcha.js?render=onload&amp;onload=smartCaptchaInit" defer></script>
    <% End If %>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
    <script src="/auth-password.js?v=<%= HotelsFormat.AssetVersion("~/auth-password.js") %>"></script>
</body>
</html>
