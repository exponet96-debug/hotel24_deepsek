<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Account.aspx.vb" Inherits="AccountPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Личный кабинет — Hotel24</title>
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
            <h1 class="auth-title">Личный кабинет</h1>

            <% If Notice.Length > 0 Then %>
            <p class="auth-notice"><%= HotelsFormat.H(Notice) %></p>
            <% End If %>

            <% If Problem.Length > 0 Then %>
            <p class="auth-problem"><%= HotelsFormat.H(Problem) %></p>
            <% End If %>

            <% If ShowCard Then %>
            <%-- Разделов семь, и показывается ровно ОДИН: сплошная лента из всех сразу
                 была длинной настолько, что до смены пароля приходилось листать мимо
                 чужих гостиниц и писем.

                 Какой показан — решает адрес (/account?tab=searches), а не состояние
                 скрипта. Отсюда и всё остальное: кабинет работает без JavaScript, адрес
                 раздела можно сохранить в закладках, «назад» возвращает к предыдущему
                 разделу, а форма после отправки показывает свой же раздел (TabAction).

                 Пункты, за которыми нет раздела (ничего не сохранено), не показываются:
                 меню не должно обещать пустую страницу. --%>
            <div class="account-layout">
                <nav class="account-nav" aria-label="Разделы кабинета">
                    <a href="/account?tab=profile"<%= TabClass("profile") %>><%= TabIcon("profile") %>Учётная запись</a>
                    <% If Trips.Count > 0 Then %><a href="/account?tab=trips"<%= TabClass("trips") %>><%= TabIcon("trips") %>Поездки</a><% End If %>
                    <% If Viewed.Count > 0 Then %><a href="/account?tab=viewed"<%= TabClass("viewed") %>><%= TabIcon("viewed") %>Недавно смотрели</a><% End If %>
                    <% If Searches.Count > 0 Then %><a href="/account?tab=searches"<%= TabClass("searches") %>><%= TabIcon("searches") %>Слежу за ценой</a><% End If %>
                    <% If Asked.Count > 0 Then %><a href="/account?tab=asked"<%= TabClass("asked") %>><%= TabIcon("asked") %>Запросы к помощнику</a><% End If %>
                    <% If Mailed.Count > 0 Then %><a href="/account?tab=mailed"<%= TabClass("mailed") %>><%= TabIcon("mailed") %>Письма с подборками</a><% End If %>
                    <a href="/account?tab=access"<%= TabClass("access") %>><%= TabIcon("access") %>Вход и пароль</a>
                    <a href="/account?tab=data"<%= TabClass("data") %>><%= TabIcon("data") %>Ваши данные</a>
                    <%-- Выход — последним пунктом меню и отдельно от разделов: это не
                         раздел, а действие, и после него кабинета не будет вовсе. Раньше
                         он лежал одной строкой в самом низу «Ваших данных», рядом с
                         удалением записи: чтобы просто выйти, приходилось открывать
                         раздел, где удаляют учётную запись. --%>
                    <a href="/account?logout=1" class="account-nav-out"><%= TabIcon("logout") %>Выйти</a>
                </nav>

                <div class="account-main">

            <% If ShowTab("profile") Then %>
            <section id="profile" class="account-section">
            <ul class="auth-facts">
                <li><span>Почта</span><b><%= HotelsFormat.H(AccountEmail) %></b></li>
                <li><span>Адрес подтверждён</span><b><%= If(EmailConfirmed, "да", "нет") %></b></li>
                <li><span>Вход по паролю</span><b><%= If(HasPassword, "настроен", "нет, только через Яндекс") %></b></li>
                <li><span>В избранном</span><b><a href="/wishlist"><%= FavoritesCount %></a></b></li>
            </ul>

            <% If Not EmailConfirmed AndAlso MailWorks Then %>
            <form method="post" action="<%= TabAction() %>" class="auth-form auth-form-inline">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />
                <input type="hidden" name="action" value="resend" />
                <button type="submit" class="auth-submit auth-submit-quiet">Отправить письмо ещё раз</button>
            </form>
            <% End If %>

            <% If Not EmailConfirmed AndAlso Not MailWorks Then %>
            <p class="auth-hint">Подтверждение почты пока не отправляется: на сайте не настроена отправка писем. Учётная запись работает и без подтверждения.</p>
            <% End If %>

            </section>
            <% End If %>

            <%-- Поездки, собранные ИИ-помощником и сохранённые кнопкой под его ответом.
                 В списке только подпись и дата: сам план со всеми рейсами и гостиницами
                 открывается своей страницей (/trip?id=...). --%>
            <% If Trips.Count > 0 AndAlso ShowTab("trips") Then %>
            <section id="trips" class="account-section">
            <h2 class="auth-subtitle">Поездки</h2>
            <ul class="auth-searches">
                <% For Each trip As TripPlan In Trips %>
                <li data-id="<%= trip.Id %>">
                    <a href="/trip?id=<%= trip.Id %>"><%= HotelsFormat.H(trip.Title) %></a>
                    <span class="auth-viewed-meta"><%= HotelsFormat.H(TripText(trip)) %></span>

                    <span class="auth-search-actions">
                        <button type="button" class="auth-trip-drop" data-id="<%= trip.Id %>">Убрать</button>
                    </span>
                </li>
                <% Next %>
            </ul>
            </section>
            <% End If %>

            <%-- Что человек недавно смотрел. Берётся из уходов к партнёру (своей таблицы
                 разделу не понадобилось, см. RecentViews): ссылка ведёт на НАШУ страницу,
                 с которой человек уходил, а не к партнёру — партнёрская ссылка к этому
                 времени уже устарела бы вместе с датами и ценой. --%>
            <% If Viewed.Count > 0 AndAlso ShowTab("viewed") Then %>
            <section id="viewed" class="account-section">
            <h2 class="auth-subtitle">Вы недавно смотрели</h2>
            <ul class="auth-viewed">
                <% For Each seen As ViewedItem In Viewed %>
                <li>
                    <a href="<%= HotelsFormat.H(seen.PageUrl) %>"><%= HotelsFormat.H(seen.HotelName) %></a>
                    <span class="auth-viewed-meta">
                        <%= HotelsFormat.H(seen.PriceText) %>
                        <i><%= HotelsFormat.H(SeenText(seen)) %></i>
                    </span>
                </li>
                <% Next %>
            </ul>
            </section>
            <% End If %>

            <%-- Сохранённые поиски со слежением за ценой. «Проверить» — платное
                 действие (обращение к партнёрскому API), поэтому делается по нажатию и
                 с потолком в SavedSearches; когда на сайте заработает почта, тот же
                 пересчёт сможет делать планировщик и слать «подешевело». --%>
            <% If Searches.Count > 0 AndAlso ShowTab("searches") Then %>
            <section id="searches" class="account-section">
            <h2 class="auth-subtitle">Слежу за ценой</h2>
            <ul class="auth-searches">
                <% For Each watch As SavedSearch In Searches %>
                <li data-id="<%= watch.Id %>">
                    <% If watch.PageUrl.Length > 0 Then %>
                    <a href="<%= HotelsFormat.H(watch.PageUrl) %>"><%= HotelsFormat.H(SearchText(watch)) %></a>
                    <% Else %>
                    <span class="auth-viewed-name"><%= HotelsFormat.H(SearchText(watch)) %></span>
                    <% End If %>

                    <span class="auth-viewed-meta auth-search-price"><%= HotelsFormat.H(SearchPriceText(watch)) %></span>
                    <span class="auth-viewed-meta"><%= HotelsFormat.H(CheckedText(watch)) %></span>

                    <span class="auth-search-actions">
                        <button type="button" class="auth-search-check" data-id="<%= watch.Id %>">Проверить цену</button>
                        <button type="button" class="auth-search-drop" data-id="<%= watch.Id %>">Убрать</button>
                    </span>
                </li>
                <% Next %>
            </ul>
            </section>
            <% End If %>

            <%-- Запросы к ИИ-помощнику. Переписка живёт в браузере и пропадает с
                 вкладкой; здесь остаётся то, что человек спрашивал, и короткий ответ.
                 Ссылка открывает помощника с тем же вопросом готовым в поле — отправляет
                 его человек сам: обращение к модели платное. --%>
            <% If Asked.Count > 0 AndAlso ShowTab("asked") Then %>
            <section id="asked" class="account-section">
            <h2 class="auth-subtitle">Запросы к помощнику</h2>
            <ul class="auth-asked">
                <% For Each ask As ChatItem In Asked %>
                <li>
                    <a href="<%= HotelsFormat.H(AskedLink(ask)) %>"><%= HotelsFormat.H(ask.Question) %></a>
                    <% If AskedReply(ask).Length > 0 Then %>
                    <span class="auth-asked-reply"><%= HotelsFormat.H(AskedReply(ask)) %></span>
                    <% End If %>
                    <span class="auth-viewed-meta"><%= HotelsFormat.H(AskedText(ask)) %></span>
                </li>
                <% Next %>
            </ul>
            </section>
            <% End If %>

            <%-- Письма с подборками, которые человек просил в чате. Берутся из той же
                 таблицы заявок, что и отчёт владельца (MailHistory): ни адреса, ни
                 текста письма тут нет — только что искали и чем кончилось. --%>
            <% If Mailed.Count > 0 AndAlso ShowTab("mailed") Then %>
            <section id="mailed" class="account-section">
            <h2 class="auth-subtitle">Письма с подборками</h2>
            <ul class="auth-viewed">
                <% For Each letter As MailedItem In Mailed %>
                <li>
                    <span class="auth-viewed-name"><%= HotelsFormat.H(MailedText(letter)) %></span>
                    <span class="auth-viewed-meta"><%= HotelsFormat.H(MailedResult(letter)) %></span>
                </li>
                <% Next %>
            </ul>
            </section>
            <% End If %>

            <%-- Вход и пароль — один раздел, потому что это один вопрос: чем человек
                 входит. Привязка Яндекса стоит первой, пароль под ней; у записи,
                 заведённой через Яндекс, пароля нет вовсе, и форма предлагает задать
                 первый, а не сменить нынешний.

                 Самой привязки нет вовсе, если вход через Яндекс не настроен или таблица
                 связей недоступна: ни привязать, ни отвязать мы тогда не сможем, а
                 кнопка, которая не работает, хуже отсутствующей. --%>
            <% If ShowTab("access") Then %>
            <section id="access" class="account-section">

            <% If YandexReady Then %>
            <h2 class="auth-subtitle">Вход через Яндекс</h2>

            <% If YandexLinked Then %>
            <p class="auth-hint">Привязан — можно входить одной кнопкой, не вспоминая пароль.</p>

            <% If HasPassword Then %>
            <form method="post" action="<%= TabAction() %>" class="auth-form auth-form-inline">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />
                <input type="hidden" name="action" value="unlink" />
                <button type="submit" class="auth-submit auth-submit-quiet">Отвязать Яндекс</button>
            </form>
            <% Else %>
            <p class="auth-hint">Отвязать можно будет, когда зададите пароль: иначе входить станет нечем.</p>
            <% End If %>

            <% Else %>
            <p class="auth-hint">Не привязан. Если привязать, входить можно будет и кнопкой, и паролем — это одна и та же учётная запись.</p>
            <a class="auth-yandex" href="/yandex-login?link=1" rel="nofollow">
                <span class="auth-yandex-mark" aria-hidden="true">Я</span>
                Привязать Яндекс
            </a>
            <% End If %>
            <% End If %>

            <%-- Пароль. У того, кто завёл запись через Яндекс, его нет вовсе — тогда это
                 «задать», а не «сменить», и нынешний пароль спрашивать не у чего. --%>
            <h2 class="auth-subtitle"><%= If(HasPassword, "Сменить пароль", "Задать пароль") %></h2>
            <form method="post" action="<%= TabAction() %>" class="auth-form" autocomplete="off">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />
                <input type="hidden" name="action" value="password" />

                <% If HasPassword Then %>
                <label class="auth-label" for="current">Нынешний пароль</label>
                <input class="auth-input" type="password" id="current" name="current"
                       autocomplete="current-password" required maxlength="128" />
                <% End If %>

                <label class="auth-label" for="password">Новый пароль</label>
                <input class="auth-input" type="password" id="password" name="password"
                       autocomplete="new-password" required minlength="8" maxlength="128" />
                <p class="auth-hint">Не короче 8 знаков, с буквами и цифрами.</p>

                <label class="auth-label" for="password2">Новый пароль ещё раз</label>
                <input class="auth-input" type="password" id="password2" name="password2"
                       autocomplete="new-password" required minlength="8" maxlength="128" />

                <button type="submit" class="auth-submit auth-submit-quiet">Сохранить пароль</button>
            </form>
            </section>
            <% End If %>

            <%-- Свои данные и удаление записи. Два действия стоят рядом намеренно: это
                 ответ на один и тот же вопрос — «что вы обо мне храните и как это
                 убрать». Удаление необратимо, поэтому требует написанного слова, а не
                 одного нажатия. --%>
            <% If ShowTab("data") Then %>
            <section id="data" class="account-section">
            <h2 class="auth-subtitle">Ваши данные</h2>

            <form method="post" action="<%= TabAction() %>" class="auth-form auth-form-inline">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />
                <input type="hidden" name="action" value="export" />
                <button type="submit" class="auth-submit auth-submit-quiet">Скачать мои данные</button>
            </form>

            <form method="post" action="<%= TabAction() %>" class="auth-form" autocomplete="off">
                <input type="hidden" name="fk" value="<%= HotelsFormat.H(FormKey) %>" />
                <input type="hidden" name="action" value="erase" />

                <label class="auth-label" for="confirm">Удалить учётную запись</label>
                <input class="auth-input" type="text" id="confirm" name="confirm"
                       maxlength="32" placeholder="<%= EraseWord %>" />
                <p class="auth-hint">Напишите <b><%= EraseWord %></b> — и запись, избранное и связь с Яндексом исчезнут. Отменить это нельзя.</p>

                <button type="submit" class="auth-submit auth-submit-danger">Удалить учётную запись</button>
            </form>

            <p class="auth-note">Избранное хранится в учётной записи — оно останется с вами на любом устройстве, где вы войдёте. История поисков пока живёт только в браузере.</p>

            <%-- «Выйти» отсюда убрано: оно теперь последним пунктом меню кабинета, где
                 его видно из любого раздела. --%>
            </section>
            <% End If %>

                </div>
            </div>
            <% Else %>
            <p class="auth-switch"><a href="/login">Войти</a> · <a href="/register">Зарегистрироваться</a></p>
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
    <%-- Проверка цены и удаление сохранённого запроса. Обе ручки — /searches.ashx,
         адрес строчными: правило Lowercase_urls отдаёт на адрес с заглавной 301, а после
         301 браузер повторяет запрос методом GET, и POST теряется. --%>
    <% If Searches.Count > 0 AndAlso ShowTab("searches") Then %>
    <script>
        (function () {
            var key = "<%= HotelsFormat.H(FormKey) %>";

            function send(action, id, onDone) {
                var x = new XMLHttpRequest();
                x.open("POST", "/searches.ashx", true);
                x.setRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                x.onload = function () {
                    var answer = null;
                    try { answer = JSON.parse(x.responseText); } catch (e) { }
                    onDone(answer);
                };
                x.onerror = function () { onDone(null); };
                x.send("action=" + action + "&id=" + encodeURIComponent(id) + "&fk=" + encodeURIComponent(key));
            }

            document.querySelectorAll(".auth-search-check").forEach(function (btn) {
                btn.addEventListener("click", function () {
                    var row = btn.closest("li");
                    var note = row ? row.querySelector(".auth-search-price") : null;

                    btn.disabled = true;
                    if (note) { note.textContent = "проверяем…"; }

                    send("check", btn.getAttribute("data-id"), function (answer) {
                        btn.disabled = false;

                        if (answer && answer.ok) {
                            // Цену считает сервер, и показать её должен он же: перезагружаем
                            // страницу, чтобы не собирать ту же надпись второй раз в скрипте.
                            location.reload();
                            return;
                        }

                        if (note) { note.textContent = (answer && answer.message) ? answer.message : "проверить не получилось"; }
                    });
                });
            });

            document.querySelectorAll(".auth-search-drop").forEach(function (btn) {
                btn.addEventListener("click", function () {
                    btn.disabled = true;

                    send("remove", btn.getAttribute("data-id"), function () {
                        var row = btn.closest("li");
                        if (row && row.parentNode) { row.parentNode.removeChild(row); }
                    });
                });
            });
        })();
    </script>
    <% End If %>
    <%-- Убрать поездку. Та же ручка, что сохраняет, и тот же разовый ключ формы. --%>
    <% If Trips.Count > 0 AndAlso ShowTab("trips") Then %>
    <script>
        (function () {
            var key = "<%= HotelsFormat.H(FormKey) %>";

            document.querySelectorAll(".auth-trip-drop").forEach(function (btn) {
                btn.addEventListener("click", function () {
                    btn.disabled = true;

                    var x = new XMLHttpRequest();
                    x.open("POST", "/trips.ashx", true);
                    x.setRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                    x.onload = function () {
                        var row = btn.closest("li");
                        if (row && row.parentNode) { row.parentNode.removeChild(row); }
                    };
                    x.onerror = function () { btn.disabled = false; };
                    x.send("action=remove&id=" + encodeURIComponent(btn.getAttribute("data-id")) +
                           "&fk=" + encodeURIComponent(key));
                });
            });
        })();
    </script>
    <% End If %>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
    <script src="/auth-password.js?v=<%= HotelsFormat.AssetVersion("~/auth-password.js") %>"></script>
</body>
</html>
