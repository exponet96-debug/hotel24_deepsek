<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" ValidateRequest="false" CodeFile="Stat.aspx.vb" Inherits="StatPage" %>
<%-- ValidateRequest="false" нужен полю «Запросы» раздела «Позиция»: поисковый запрос может
     содержать символы вроде «<». Всё, что приходит из формы, выводится только через H()
     (HTML-кодирование), а в SQL уходит параметрами, а не склейкой строки. --%>
<%@ Import Namespace="HotelsApp" %>
<%@ Import Namespace="System.Globalization" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>Статистика заказов</title>
    <%-- Служебная страница: в индексе ей делать нечего, да и открывается она с одного
         адреса. Счётчиков на странице нет намеренно — ни Метрики, ни GA. --%>
    <meta name="robots" content="noindex, nofollow" />
    <style>
        :root { color-scheme: light; }
        * { box-sizing: border-box; }
        body {
            margin: 0;
            padding: 1.5rem;
            background: #f8fafc;
            color: #0f172a;
            font: 15px/1.5 -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Arial, sans-serif;
        }
        h1 { font-size: 1.375rem; margin: 0 0 1rem; }
        h2 { font-size: 1rem; margin: 2rem 0 .625rem; color: #334155; }
        h3 { font-size: .9375rem; margin: 1.5rem 0 .5rem; color: #334155; }
        .wrap { max-width: 1200px; margin: 0 auto; }
        .bar { display: flex; flex-wrap: wrap; align-items: flex-end; gap: .75rem; margin-bottom: 1rem; }
        .bar label { display: flex; flex-direction: column; gap: .25rem; font-size: .8125rem; color: #64748b; }
        .bar input, .bar select {
            padding: .4375rem .625rem; border: 1px solid #cbd5e1; border-radius: .5rem;
            font-size: .9375rem; background: #fff;
        }
        .bar button {
            padding: .5rem 1rem; border: 0; border-radius: .5rem;
            background: #2563eb; color: #fff; font-size: .9375rem; font-weight: 600; cursor: pointer;
        }
        .quick { display: flex; gap: .5rem; flex-wrap: wrap; margin-bottom: 1.25rem; }
        .quick a {
            padding: .3125rem .625rem; border: 1px solid #e2e8f0; border-radius: 999px;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .quick a:hover { border-color: #94a3b8; }
        .quick a.cur { background: #2563eb; color: #fff; border-color: #2563eb; font-weight: 600; }
        .tabs { display: flex; gap: .375rem; flex-wrap: wrap; margin: 0 0 1.25rem; }
        .tabs a {
            padding: .375rem .6875rem; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .tabs a:hover { border-color: #94a3b8; }
        .tabs a.cur { background: #0f172a; color: #fff; border-color: #0f172a; font-weight: 600; }
        .pager { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; margin: 1rem 0; }
        .pager a, .pager span.cur {
            padding: .3125rem .625rem; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .pager a:hover { border-color: #94a3b8; }
        .pager span.cur { background: #2563eb; border-color: #2563eb; color: #fff; font-weight: 600; }
        .pager form { display: flex; align-items: center; gap: .375rem; margin-left: auto; }
        .pager input {
            padding: .3125rem .5rem; border: 1px solid #cbd5e1; border-radius: .375rem;
            font-size: .8125rem; width: 5rem;
        }
        .pager button {
            padding: .3125rem .75rem; border: 0; border-radius: .375rem;
            background: #2563eb; color: #fff; font-size: .8125rem; cursor: pointer;
        }
        .tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); gap: .75rem; }
        .tile { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: .875rem 1rem; }
        .tile-label { font-size: .8125rem; color: #64748b; }
        .tile-value { font-size: 1.5rem; font-weight: 700; margin-top: .25rem; }
        table { width: 100%; border-collapse: collapse; background: #fff; font-size: .875rem; }
        th, td { padding: .5rem .625rem; border-bottom: 1px solid #e2e8f0; text-align: left; vertical-align: top; }
        th { background: #f1f5f9; font-size: .8125rem; color: #475569; font-weight: 600; white-space: nowrap; }
        td.num, th.num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .scroll { overflow-x: auto; border: 1px solid #e2e8f0; border-radius: .75rem; }
        .note { background: #fffbeb; border: 1px solid #fde68a; border-radius: .625rem; padding: .75rem 1rem; margin-bottom: 1rem; font-size: .875rem; }
        .error { background: #fef2f2; border: 1px solid #fecaca; border-radius: .625rem; padding: .75rem 1rem; color: #b91c1c; }
        .empty { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: 1.5rem; color: #64748b; }
        .muted { color: #64748b; font-size: .8125rem; }
        .debug {
            background: #0f172a; color: #e2e8f0; border-radius: .625rem;
            padding: .875rem 1rem; margin-bottom: 1rem; font-size: .8125rem;
            font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
            overflow-x: auto;
        }
        .debug pre { white-space: pre-wrap; word-break: break-all; margin: .5rem 0 0; }
        .conversion-chart { margin: 1rem 0 .5rem; background: #fff; }
        .conversion-chart svg { display: block; }
        .conversion-details { margin-top: 1rem; }
        .conversion-details summary { margin-bottom: .625rem; color: #2563eb; cursor: pointer; font-size: .875rem; }
    </style>
</head>
<body>
<div class="wrap">

    <%-- Два раздела на одной странице: заказы партнёрской программы и логи самого
         сервера. Источники разные и вопросы разные, поэтому переключателем, а не вперемешку:
         заказы отвечают "сколько заработали", логи — "кто и как ходил по сайту". --%>
    <div class="quick" style="margin-bottom:1rem">
        <a href="/stat" style="<%= If(IsLogsView() OrElse IsMembersView() OrElse IsWebmasterView() OrElse IsPositionView() OrElse IsYandexBotView(), "", "background:#2563eb;color:#fff;border-color:#2563eb") %>">Заказы</a>
        <a href="/stat?view=logs" style="<%= If(IsLogsView(), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">Логи сервера</a>
        <%-- Третий раздел этой же страницы: учётные записи посетителей. Отдельной
             страницей не делал — список короткий, свой доступ ему не нужен, а права на
             эту страницу уже проверены выше. --%>
        <a href="/stat?view=members" style="<%= If(IsMembersView(), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">Посетители</a>
        <%-- Четвёртый раздел этой же страницы: карты сайта глазами Яндекса. Тоже служебный,
             и доступ у него тот же, что у всей страницы. --%>
        <a href="/stat?view=webmaster" style="<%= If(IsWebmasterView(), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">Вебмастер</a>
        <%-- Пятый раздел этой же страницы: позиция сайта по запросу. Спрашивает Yandex
             Cloud Search API через процедуру usp_GetYandexPosition; запрос платный,
             поэтому проверка идёт только по кнопке. --%>
        <a href="/stat?view=position" style="<%= If(IsPositionView(), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">Позиция</a>
        <%-- Шестой раздел: заходы роботов Яндекса по дням, часам и минутам. --%>
        <a href="/stat?view=yandexbot" style="<%= If(IsYandexBotView(), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">Яндекс-бот</a>
        <%-- Третий раздел живёт отдельной страницей, а не вкладкой здесь: у него своя
             таблица в базе, своя листалка и свой список допущенных адресов. --%>
        <a href="/clicks">Клики по карточкам</a>
        <a href="/charts">Графики</a>
        <%-- Чат с моделью. Тоже отдельная страница и тоже только для владельца; ссылка
             здесь затем, чтобы адрес не приходилось помнить. --%>
        <a href="/chat">Чат</a>
    </div>

    <% If IsWebmasterView() Then %>

    <h1>Карты сайта в Яндекс Вебмастере</h1>

    <%-- Три ручки API v4, и все три нужны: в адресе карт сайта стоят два номера, а взять
         их больше негде — только у самого Вебмастера.

           GET /v4/user/                                  — кто мы с этим токеном
           GET /v4/user/{user-id}/hosts/                   — какие сайты за нами
           GET /v4/user/{user-id}/hosts/{host-id}/sitemaps — карты сайта (parent_id, limit, from)

         Рядом, в тот же раздел, легла и четвёртая ручка — сколько наших страниц держит
         поиск и как это число менялось:

           GET /v4/user/{user-id}/hosts/{host-id}/search-urls/in-search/history
               ? [date_from] & [date_to]

         Запрос уходит только по кнопке: это поход на чужой сервер, и делать его при каждом
         открытии служебной страницы незачем. Разбор ответа — без выдуманных имён полей:
         таблица показывает ровно те поля, которые в ответе есть, а ниже лежит ответ
         целиком (см. YandexWebmaster). --%>
    <div class="quick">
        <a href="<%= H(WebmasterLink("user")) %>" class="<%= If(WebmasterStep = "user", "cur", "") %>">Кто я</a>
        <a href="<%= H(WebmasterLink("hosts")) %>" class="<%= If(WebmasterStep = "hosts", "cur", "") %>">Сайты</a>
        <a href="<%= H(WebmasterLink("sitemaps")) %>" class="<%= If(WebmasterStep = "sitemaps", "cur", "") %>">Карты сайта</a>
        <a href="<%= H(WebmasterLink("insearch")) %>" class="<%= If(WebmasterStep = "insearch", "cur", "") %>">Страницы в поиске</a>
    </div>

    <%-- Номера и необязательные параметры — полями, а не только ссылками: номер из ответа
         иногда приходится перенести руками (имя поля в ответе мы не угадываем). --%>
    <form class="bar" method="get" action="/stat">
        <input type="hidden" name="view" value="webmaster" />
        <input type="hidden" name="wm" value="sitemaps" />
        <label>user-id
            <input type="text" name="uid" value="<%= H(WebmasterUserId) %>" style="width:12rem" />
        </label>
        <label>host-id
            <input type="text" name="hid" value="<%= H(WebmasterHostId) %>" style="width:16rem" />
        </label>
        <label>parent_id
            <input type="text" name="parent" value="<%= H(WebmasterParentId) %>" style="width:12rem" />
        </label>
        <label>limit
            <input type="number" name="wmlimit" min="1" max="1000" value="<%= If(WebmasterLimit > 0, PlainNumber(WebmasterLimit), "") %>" />
        </label>
        <label>from
            <input type="text" name="wmfrom" value="<%= H(WebmasterFrom) %>" style="width:12rem" />
        </label>
        <button type="submit">Спросить карты сайта</button>
    </form>

    <%-- Период для ручки «сколько страниц в поиске»:
         GET /v4/user/{user-id}/hosts/{host-id}/search-urls/in-search/history
             ? [date_from] & [date_to]

         Поля текстовые, а не type="date", и это нарочно: в описании ручки сказано
         «datetime» без образца, и подсовывать ей свой вид записи мы не станем. Что
         написано, то и уедет; не тот вид — Яндекс скажет это сам, и его ответ виден
         ниже целиком. Номера user-id и host-id берутся из формы выше, поэтому они тут
         скрытыми полями. --%>
    <form class="bar" method="get" action="/stat">
        <input type="hidden" name="view" value="webmaster" />
        <input type="hidden" name="wm" value="insearch" />
        <input type="hidden" name="uid" value="<%= H(WebmasterUserId) %>" />
        <input type="hidden" name="hid" value="<%= H(WebmasterHostId) %>" />
        <label>date_from
            <input type="text" name="df" value="<%= H(WebmasterDateFrom) %>" style="width:14rem" />
        </label>
        <label>date_to
            <input type="text" name="dt" value="<%= H(WebmasterDateTo) %>" style="width:14rem" />
        </label>
        <button type="submit">Спросить страницы в поиске</button>
    </form>

    <% If Not WebmasterConfigured() Then %>
    <div class="note">
        Токена Вебмастера в web.config нет, поэтому спрашивать нечем. Ключ называется
        <b><%= H(WebmasterTokenName()) %></b> и он ОТДЕЛЬНЫЙ: партнёрский
        YandexTravelOAuthToken выдан приложению Travel и к Вебмастеру отношения не имеет.
        Токен с правом webmaster:hostinfo получается на oauth.yandex.ru, а в web.config его
        впишете вы сами — appSettings там зашифрованы, и в переписку ключи не носим.
    </div>
    <% End If %>

    <% If WebmasterError <> "" Then %>
    <div class="error"><%= H(WebmasterError) %></div>
    <% End If %>

    <% If WebmasterRequestUrl <> "" Then %>
    <div class="muted" style="margin-bottom:.75rem">
        Запрос: <%= H(WebmasterRequestUrl) %><br />
        Ответ: <%= If(WebmasterStatus > 0, PlainNumber(WebmasterStatus), "до сервера не дошло") %>
    </div>
    <% End If %>

    <%-- Таблица ответа. Столбцы названы так, как их назвал сам API: имён полей мы не
         придумываем, пока не увидели настоящий ответ. --%>
    <% If WebmasterRows IsNot Nothing Then %>
    <div class="scroll">
        <table>
            <tr>
                <th class="num">№</th>
                <% For Each column As String In WebmasterRows.Columns %>
                <th><%= H(column) %></th>
                <% Next %>
            </tr>
            <% Dim wmIndex As Integer = 0 %>
            <% For Each wmRow As Dictionary(Of String, String) In WebmasterRows.Rows %>
            <% wmIndex += 1 %>
            <tr>
                <td class="num"><%= N(wmIndex) %></td>
                <% For Each column As String In WebmasterRows.Columns %>
                <td><%= H(WebmasterCell(wmRow, column)) %></td>
                <% Next %>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <%-- Ответ целиком. Он здесь главный, а не для красоты: пока имена полей не подтверждены
         настоящим ответом, правда — вот она. --%>
    <% If WebmasterRaw <> "" Then %>
    <div class="debug" style="margin-top:1rem">
        Ответ Вебмастера целиком
        <pre><%= H(WebmasterPretty()) %></pre>
    </div>
    <% End If %>

    <% ElseIf IsMembersView() Then %>

    <h1>Посетители</h1>

    <%-- Учётные записи сайта: та же таблица, с которой работают регистрация и вход
         (App_Code/Accounts.vb). Колонки здесь ровно те, которые читает она, — ни одной
         придуманной: схему этой таблицы делали не мы, и проверить догадку о ней можно
         только на /register?diag=1.

         Порядок строк — по почте. Даты регистрации в этой таблице нет вовсе, а ключ в ней
         Guid строкой, и «новые сверху» получились бы случайным порядком с видом
         осмысленного. Когда человек последний раз что-то делал, видно в столбце
         «последний след»: он считается по нашим таблицам, где время есть. --%>
    <% If ErrorMessage <> "" Then %>
    <div class="error"><%= H(ErrorMessage) %></div>
    <% Else %>

    <div class="tiles" style="margin-bottom:1rem">
        <div class="tile">
            <div class="tile-label">Всего записей</div>
            <div class="tile-value"><%= N(TotalRows) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Почта подтверждена</div>
            <div class="tile-value"><%= N(MembersConfirmed) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Вход через Яндекс</div>
            <div class="tile-value"><%= N(MembersWithExternal) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">С избранным</div>
            <div class="tile-value"><%= N(MembersWithFavorites) %></div>
        </div>
    </div>

    <% If TotalRows = 0 Then %>
    <div class="empty">Учётных записей пока нет.</div>
    <% Else %>
    <div class="scroll">
        <table>
            <tr>
                <th class="num">№</th>
                <th>Почта</th>
                <th>Логин</th>
                <th>Почта подтверждена</th>
                <th>Вход извне</th>
                <th class="num">Избранное</th>
                <th class="num">Вопросы помощнику</th>
                <th>Последний след, МСК</th>
                <th>Запрет входа</th>
            </tr>
            <% Dim memberIndex As Integer = 0 %>
            <% For Each person As MemberRow In Members %>
            <% memberIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + memberIndex) %></td>
                <td><%= H(person.Email) %></td>
                <%-- Логин показывается только когда он не повторяет почту: в стандартной
                     схеме Identity туда кладут ту же почту, и столбец был бы из одних
                     повторов. --%>
                <td><%= H(If(String.Equals(person.UserName, person.Email, StringComparison.OrdinalIgnoreCase), "", person.UserName)) %></td>
                <td><%= If(person.EmailConfirmed, "да", "нет") %></td>
                <td><%= H(person.ExternalProvider) %></td>
                <td class="num"><%= N(person.FavoritesCount) %></td>
                <td class="num"><%= N(person.ChatCount) %></td>
                <td><%= H(MemberMoment(person.LastSeenUtc)) %></td>
                <td><%= H(person.LockedUntil) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <%-- Чего недосчитали. Таблицы избранного, вопросов помощнику и внешних входов
         накатываются отдельно и могут не существовать; тогда свои столбцы пусты, и
         показывать нули как правду нельзя. --%>
    <% If MembersMissing.Count > 0 Then %>
    <div class="note" style="margin-top:1rem">
        Часть столбцов не посчитана — не прочиталась таблица:
        <% For Each missing As String In MembersMissing %>
        <div class="muted"><%= H(missing) %></div>
        <% Next %>
    </div>
    <% End If %>

    <%-- Листалка раздела. Своя, а не общая с логами и заказами: там в скрытых полях сутки,
         код ответа и период, а здесь только номер страницы. --%>
    <% If TotalRows > RowsPerPage Then %>
    <div class="pager">
        <% If PageNumber > 1 Then %>
        <a href="<%= PageLink(1) %>">&laquo; В начало</a>
        <a href="<%= PageLink(PageNumber - 1) %>">&larr; Назад</a>
        <% End If %>

        <span class="cur"><%= N(PageNumber) %></span>
        <span class="muted">из <%= N(TotalPages) %>, записей <%= N(TotalRows) %></span>

        <% If PageNumber < TotalPages Then %>
        <a href="<%= PageLink(PageNumber + 1) %>">Вперёд &rarr;</a>
        <a href="<%= PageLink(TotalPages) %>">В конец &raquo;</a>
        <% End If %>

        <form method="get" action="/stat">
            <input type="hidden" name="view" value="members" />
            <label class="muted" for="pm">Страница</label>
            <input type="number" id="pm" name="p" min="1" max="<%= PlainNumber(TotalPages) %>" value="<%= PlainNumber(PageNumber) %>" />
            <button type="submit">Открыть</button>
        </form>
    </div>
    <% End If %>

    <% End If %>

    <% ElseIf IsLogsView() Then %>

    <h1>Логи IIS</h1>

    <%-- Навигация по таблицам. Показывается ОДНА выбранная, а не все подряд: таблиц
         шестнадцать, вместе они занимали несколько экранов, и до нижних просто не
         доходили. Список вкладок и проверка ?t= берутся из одного места (TableTabs). --%>
    <div class="tabs">
        <% For Each tab As StatTab In TableTabs() %>
        <a href="<%= TabLink(tab.Key) %>" class="<%= If(IsTable(tab.Key), "cur", "") %>"><%= H(tab.Title) %></a>
        <% Next %>
    </div>

    <%-- Форма суток и отбор по коду не показываются только на таблице "кто ходит сейчас":
         у неё своё окно — последний час, — и сутки с кодом к ней не относятся. --%>
    <% If Not IsTable("now") Then %>
    <form class="bar" method="get" action="/stat">
        <input type="hidden" name="view" value="logs" />
        <input type="hidden" name="t" value="<%= H(TableKey) %>" />
        <% If StatusFilter <> "" Then %><input type="hidden" name="st" value="<%= H(StatusFilter) %>" /><% End If %>
        <label>Сутки (UTC)
            <input type="date" name="day" value="<%= H(LogDayUtc.ToString("yyyy-MM-dd")) %>" />
        </label>
        <label>Дней подряд
            <input type="number" name="days" min="1" max="31" value="<%= N(LogDaysBack) %>" />
        </label>
        <label style="flex-direction:row;align-items:center;gap:.375rem">
            <input type="checkbox" name="static" value="1" <%= If(LogWithStatic, "checked", "") %> />
            со статикой
        </label>
        <button type="submit">Показать</button>
    </form>

    <div class="quick">
        <a href="<%= H(LogDayUrl(1, 1)) %>">Вчера</a>
        <a href="<%= H(LogDayUrl(0, 1)) %>">Сегодня</a>
        <a href="<%= H(LogDayUrl(1, 7)) %>">7 дней</a>
        <a href="<%= H(LogDayUrl(1, 30)) %>">30 дней</a>
    </div>

    <%-- Отбор по коду ответа. Действует на ВЕСЬ свод, а не только на показанную таблицу:
         строки лога отбираются при разборе, поэтому и плитки считают их же. --%>
    <div class="quick">
        <span class="muted" style="align-self:center;margin-right:.25rem">Код ответа:</span>
        <a href="<%= StatusLink("") %>" class="<%= If(StatusFilter = "", "cur", "") %>">все</a>
        <% For Each code As String In StatusChoices %>
        <a href="<%= StatusLink(code) %>" class="<%= If(StatusFilter = code, "cur", "") %>"><%= H(code) %></a>
        <% Next %>
    </div>

    <% If StatusFilter <> "" Then %>
    <div class="note">
        Отбор по коду <b><%= H(StatusFilter) %></b>: в своде учтены только строки лога с
        этим кодом. Плитки и все таблицы ниже посчитаны по ним же, поэтому числа здесь
        меньше, чем без отбора, — это не потеря данных, а именно отбор.
    </div>
    <% End If %>
    <% End If %>

    <%-- Кто ходит прямо сейчас. Таблица стоит первой намеренно: всё остальное на этой
         странице — про прошедшие сутки, а этот вопрос задают, когда что-то происходит
         сейчас, и ответ нужен сразу, без выбора дат.

         Отбор узкий, по просьбе владельца: только страницы (адрес без точки, то есть ни
         картинок, ни .aspx, ни .ashx), без /online, только успешные ответы 200, без своего
         адреса и без известных поисковых роботов. Остаются живые посетители вперемешку с
         чужими обходчиками — и сразу видно, кто берёт десятки страниц за час.

         Свой срок кэша, две минуты: общий свод логов живёт полчаса, и к концу этого
         получаса таблица "за час" показывала бы позапрошлый час. --%>
    <% If IsTable("now") Then %>
    <h2 style="margin-top:0">Кто ходит прямо сейчас</h2>
    <% If HourStats Is Nothing OrElse HourStats.ErrorText <> "" Then %>
    <div class="error"><%= H(If(HourStats Is Nothing, "Свод за час не построен.", HourStats.ErrorText)) %></div>
    <% Else %>
    <p class="muted">
        Окно: <%= H(HourMoment(HourStats.FromUtc)) %>–<%= H(HourMoment(HourStats.ToUtc)) %> UTC.
        Страниц за час: <%= N(HourStats.Hits) %>, адресов: <%= N(HourStats.Clients.Count) %>.
        Считаются только страницы без расширения и с ответом 200; свой адрес, раздел /online
        и роботы Яндекса, Google, Bing и Apple не учитываются. Пересчитывается раз в две
        минуты.
    </p>
    <div class="scroll">
        <table>
            <tr>
                <th>Адрес</th>
                <th class="num">Страниц за час</th>
                <th>Последний раз (UTC)</th>
                <th>Последняя страница</th>
                <th>Агент</th>
            </tr>
            <% For Each row As IisHourClient In Slice(Of IisHourClient)(HourStats.Clients) %>
            <tr>
                <td><%= H(row.Ip) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td><%= H(row.SeenAt) %></td>
                <td><%= H(row.LastPage) %></td>
                <td><%= H(row.LastAgent) %></td>
            </tr>
            <% Next %>
            <% If HourStats.Clients.Count = 0 Then %>
            <tr><td colspan="5" class="muted">За последний час страниц не брали.</td></tr>
            <% End If %>
        </table>
    </div>
    <% End If %>
    <% End If %>

    <% If LogStats Is Nothing OrElse Not String.IsNullOrEmpty(LogStats.ErrorText) Then %>
    <div class="error"><%= H(If(LogStats Is Nothing, "Логи не прочитаны.", LogStats.ErrorText)) %></div>
    <% Else %>

    <% If IsTable("summary") Then %>
    <h2 style="margin-top:0">Свод за сутки</h2>
    <div class="tiles">
        <div class="tile">
            <div class="tile-label">Запросов учтено</div>
            <div class="tile-value"><%= N(LogStats.Counted) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Люди</div>
            <div class="tile-value"><%= N(LogStats.HumanHits) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Боты</div>
            <div class="tile-value"><%= N(LogStats.BotHits) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Агент пустой</div>
            <div class="tile-value"><%= N(LogStats.EmptyAgentHits) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Ошибок сервера (5xx)</div>
            <div class="tile-value" style="<%= If(LogStats.ServerErrorHits > 0, "color:#b91c1c", "") %>"><%= N(LogStats.ServerErrorHits) %></div>
        </div>
    </div>

    <p class="muted">
        Читали из <%= H(LogStats.UsedRoot) %>.
        Файлов: <%= N(LogStats.Files.Count) %>, <%= H(Megabytes(LogStats.TotalBytes)) %>;
        строк прочитано <%= N(LogStats.LinesRead) %><% If LogStats.LinesSkipped > 0 Then %>,
        пропущено нечитаемых <%= N(LogStats.LinesSkipped) %><% End If %>;
        разбор занял <%= N(CInt(LogStats.ElapsedMs)) %> мс.
        <%= If(LogWithStatic, "Статика учтена.", "Статика отброшена.") %>
        Время в логах по UTC. Свод держится в кэше четверть часа.
    </p>
    <% If LogStats.SkippedFolders.Count > 0 Then %>
    <p class="muted">
        Пропущены папки без прав на чтение: <%= H(String.Join(", ", LogStats.SkippedFolders)) %>.
        Обычно это логи FTP рядом с логами сайта — к делу они не относятся. Но если логи
        сайта лежат именно там, укажите путь настройкой IisLogRoot.
    </p>
    <% End If %>
    <p class="muted">
        Ухода к партнёру в логе нет и быть не может: клик по карточке уводит человека на
        travel.yandex.ru или ostrovok.ru напрямую, мимо нашего сервера. Это считают цели
        Метрики и событие partner_click в GA4.
    </p>
    <% End If %>

    <% If IsTable("days") Then %>
    <h2 style="margin-top:0">Запросы по дням</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Дата</th><th class="num">Запросов</th><th class="num">Доля</th></tr>
            <% Dim dayIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.ByDay) %>
            <% dayIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + dayIndex) %></td>
                <td><%= H(row.Key) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= H(Share(row.Count, LogStats.Counted)) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("status") Then %>
    <h2 style="margin-top:0">Коды ответа</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Код</th><th class="num">Запросов</th><th class="num">Доля</th></tr>
            <% Dim statusIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.ByStatus) %>
            <% statusIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + statusIndex) %></td>
                <td><%= H(row.Key) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= H(Share(row.Count, LogStats.Counted)) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("errors") Then %>
    <h2 style="margin-top:0">Ошибки сервера (5xx)</h2>
    <% If LogStats.ServerErrors.Count = 0 Then %>
    <div class="empty">За выбранные сутки ошибок сервера не было.</div>
    <% Else %>
    <div class="scroll">
        <table>
            <tr>
                <th>Код</th><th>Адрес</th><th class="num">Раз</th><th class="num">Разных IP</th>
                <th>Последний случай (UTC)</th><th>IP</th><th>Агент</th>
            </tr>
            <% For Each row As IisErrorPage In Slice(Of IisErrorPage)(LogStats.ServerErrors) %>
            <tr>
                <td><%= H(row.Code) %></td>
                <td><%= H(row.Url) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= N(row.DistinctIpCount) %></td>
                <td><%= H(row.LastSeenUtc) %></td>
                <td><%= H(row.LastIp) %></td>
                <td><%= H(row.LastAgent) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <p class="muted">
        Это единственные ошибки на странице, которые всегда наши: 404 бывают от чужих
        сканеров, а 500 выдаёт сам сайт. Адрес показан со строкой запроса — у 500 она часто
        и есть причина, а без неё случай не повторить. Время последнего случая помогает
        связать ошибку с выкладкой или накатыванием процедуры.
    </p>
    <p class="muted">
        IP и агент — от ПОСЛЕДНЕГО случая, того самого, время которого рядом. Колонка
        «Разных IP» отличает две разные истории: ошибки с одного адреса — это обходчик
        долбится в одно место, с нескольких — ломается у живых людей.
    </p>
    <% End If %>
    <% End If %>

    <% If IsTable("slow") Then %>
    <h2 style="margin-top:0">Самые медленные адреса</h2>
    <div class="scroll">
        <table>
            <tr>
                <th>Адрес</th><th class="num">Медиана, мс</th><th class="num">95%, мс</th>
                <th class="num">Максимум, мс</th><th class="num">Запросов</th>
            </tr>
            <% For Each row As IisSlowPage In Slice(Of IisSlowPage)(LogStats.SlowPages) %>
            <tr>
                <td><%= H(row.Url) %></td>
                <td class="num"><%= N(row.MedianMs) %></td>
                <td class="num"><%= N(row.P95Ms) %></td>
                <td class="num"><%= N(row.MaxMs) %></td>
                <td class="num"><%= N(row.Count) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <p class="muted">
        Сортировка по медиане, а не по максимуму: один случайный выброс не должен выносить
        страницу наверх. Адреса реже пяти запросов не показываются — медиана по двум
        значениям не говорит ни о чём.
    </p>
    <% End If %>

    <% If IsTable("pages") Then %>
    <h2 style="margin-top:0">Самые частые адреса</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Адрес</th><th class="num">Запросов</th><th class="num">Доля</th></tr>
            <% Dim pageIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.TopPages) %>
            <% pageIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + pageIndex) %></td>
                <td><%= H(row.Key) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= H(Share(row.Count, LogStats.Counted)) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("bots") Then %>
    <h2 style="margin-top:0">Боты</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Бот</th><th class="num">Запросов</th><th class="num">Доля ботов</th></tr>
            <% Dim botIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.Bots) %>
            <% botIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + botIndex) %></td>
                <td><%= H(row.Key) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= H(Share(row.Count, LogStats.BotHits)) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("blocked-ips") Then %>
    <h2 style="margin-top:0">Кого отбили кодом 403</h2>
    <p class="muted">
        Разных адресов среди отбитых: <b><%= N(LogStats.BlockedDistinctIps) %></b>.
        Это и есть главный вопрос по этому своду. Десяток адресов — пара назойливых
        обходчиков. Тысячи — блокировка по странам из Global.asax, то есть живые люди.
    </p>
    <div class="scroll">
        <table>
            <tr>
                <th>Адрес</th>
                <th class="num">Запросов</th>
                <th class="num">Разных агентов</th>
                <th>Последняя страница</th>
                <th>Последний агент</th>
            </tr>
            <% For Each row As IisBlockedIp In Slice(Of IisBlockedIp)(LogStats.BlockedIps) %>
            <tr>
                <td><%= H(row.Ip) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= N(row.DistinctAgentCount) %></td>
                <td><%= H(row.LastUrl) %></td>
                <td><%= H(row.LastAgent) %></td>
            </tr>
            <% Next %>
            <% If LogStats.BlockedIps.Count = 0 Then %>
            <tr><td colspan="5" class="muted">Ни одного отказа 403 за выбранные сутки.</td></tr>
            <% End If %>
        </table>
    </div>
    <p class="muted">
        Столбец «разных агентов» отвечает на вопрос, кого именно отбили. <b>1</b> — живой
        человек из закрытой страны: браузер у него один. <b>4 и больше</b> — перебор через
        пул прокси, он меняет User-Agent от запроса к запросу; на этом признаке построено
        правило в Global.asax, которое такие адреса и закрывает.
    </p>
    <% End If %>

    <% If IsTable("blocked-agents") Then %>
    <h2 style="margin-top:0">Отбитые кодом 403: агенты</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Агент</th><th class="num">Запросов</th></tr>
            <% Dim agentIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.BlockedAgents) %>
            <% agentIndex += 1 %>
            <tr><td class="num"><%= N(RowOffset() + agentIndex) %></td><td><%= H(row.Key) %></td><td class="num"><%= N(row.Count) %></td></tr>
            <% Next %>
            <% If LogStats.BlockedAgents.Count = 0 Then %>
            <tr><td colspan="3" class="muted">Ни одного отказа 403 за выбранные сутки.</td></tr>
            <% End If %>
        </table>
    </div>
    <p class="muted">
        Сюда попадают и Amazonbot из web.config, и блокировка по странам из Global.asax.
        До этой страницы узнать, сколько они режут, было негде.
    </p>
    <% End If %>

    <% If IsTable("blocked-requests") Then %>
    <h2 style="margin-top:0">Отбитые кодом 403: сами запросы</h2>
    <p class="muted">
        Сами запросы, самые свежие сверху. В таблицах выше — сводка: кто и сколько.
        Здесь — что именно просили, вместе со строкой параметров, которой в сводке нет.
        А в ней весь смысл: перебор каталога узнаётся ровно по ним —
        <code>letter</code>, <code>part_area_id</code> и <code>sort</code> во всех
        сочетаниях. Сохранено последних <%= N(LogStats.BlockedRequests.Count) %>, листаются
        по <%= N(RowsPerPage) %>.
    </p>
    <div class="scroll">
        <table>
            <tr><th>Время</th><th>Адрес</th><th>Запрос</th><th>Агент</th></tr>
            <% For Each row As IisBlockedRequest In Slice(Of IisBlockedRequest)(LogStats.BlockedRequests) %>
            <tr>
                <td><%= H(row.SeenAt) %></td>
                <td><%= H(row.Ip) %></td>
                <td><%= H(row.Url) %></td>
                <td><%= H(row.Agent) %></td>
            </tr>
            <% Next %>
            <% If LogStats.BlockedRequests.Count = 0 Then %>
            <tr><td colspan="4" class="muted">Ни одного отказа 403 за выбранные сутки.</td></tr>
            <% End If %>
        </table>
    </div>
    <% End If %>

    <%-- Берут страницы, не берут статику. Главный раздел против парсеров.

         Смысл в одном числе: у живого человека на каждую страницу приходится три-четыре
         десятка обращений к статике — браузер тянет стили, скрипты, шрифты, картинки
         гостиниц. У парсера на curl или requests статики НОЛЬ: ему нужен только HTML.

         В отбор попадают адреса, у которых статики меньше, чем страниц, и страниц хотя бы
         три. Порог грубый намеренно: разница между человеком и парсером тут не в процентах,
         а на два порядка, и тонкая настройка создала бы ложное ощущение точности.

         Поисковые боты здесь тоже будут, и это нормально: Googlebot и YandexBot статику
         почти не грузят. Узнать их можно по агенту в последней колонке — трогать их не
         надо. --%>
    <% If IsTable("nostatic") Then %>
    <h2 style="margin-top:0">Берут страницы, не берут статику</h2>
    <p class="muted">
        Таких адресов: <%= N(LogStats.NoStaticCount) %><% If LogStats.NoStaticCount > LogStats.NoStaticClients.Count Then %>,
        показаны первые <%= N(LogStats.NoStaticClients.Count) %><% End If %>.
        У живого браузера на одну страницу приходится три-четыре десятка обращений к статике;
        ноль в колонке «на страницу» означает клиента, которому нужен только HTML, — обычно
        это парсер. Поисковые боты сюда попадают тоже, их видно по агенту.
        Парсер на настоящем браузере (Puppeteer, Selenium) сюда НЕ попадёт: он грузит всё
        как человек. И наоборот, вернувшийся посетитель держит стили и шрифты в кэше браузера
        и заново их не запрашивает — он может оказаться в списке с отношением вроде 0,5.
        Доверять стоит не самому попаданию, а нулю при десятках страниц; строки отсортированы
        так, что эти случаи сверху.
    </p>
    <div class="scroll">
        <table>
            <tr>
                <th>Адрес</th>
                <th class="num">Страниц</th>
                <th class="num">Статики</th>
                <th class="num">На страницу</th>
                <th>Последний раз (UTC)</th>
                <th>Последняя страница</th>
                <th>Агент</th>
            </tr>
            <% For Each row As IisClientProfile In Slice(Of IisClientProfile)(LogStats.NoStaticClients) %>
            <tr>
                <td><%= H(row.Ip) %></td>
                <td class="num"><%= N(row.PageHits) %></td>
                <td class="num"><%= N(row.StaticHits) %></td>
                <td class="num"><%= H(Ratio(row.StaticPerPage)) %></td>
                <td><%= H(row.SeenAt) %></td>
                <td><%= H(row.LastPage) %></td>
                <td><%= H(row.LastAgent) %></td>
            </tr>
            <% Next %>
            <% If LogStats.NoStaticClients.Count = 0 Then %>
            <tr><td colspan="7" class="muted">Таких адресов за выбранные сутки нет.</td></tr>
            <% End If %>
        </table>
    </div>
    <% End If %>

    <%-- Клиенты без JavaScript. Считаются по обращениям к px.gif — невидимой картинке,
         которая стоит в блоке noscript общего футера (см. Footer.ascx). Содержимое noscript
         браузер грузит только при выключенном JS, поэтому каждое обращение сюда — клиент,
         который скрипты не исполняет.

         Чего таблица НЕ показывает, и это важнее того, что показывает: простого скрипта на
         curl здесь не будет. Он заберёт страницу и за картинкой не пойдёт — ему незачем.
         Так что пустая таблица не значит "обходчиков нет", она значит "нет обходчиков,
         грузящих картинки". Зато попавший сюда клиент точно не человек с обычным браузером.

         Раздел виден даже при выключенной галочке "со статикой": картинка — статика, но
         ради неё всё и затевалось. --%>
    <% If IsTable("nojs") Then %>
    <h2 style="margin-top:0">Клиенты без JavaScript</h2>
    <p class="muted">
        Обращений к пикселю: <%= N(LogStats.PixelHits) %>.
        Невидимая картинка <code>/px.gif</code> стоит в блоке <code>noscript</code> футера,
        поэтому её грузят только те, у кого JavaScript выключен или не исполняется.
        Клиента, который картинки не грузит вовсе (простой скрипт на curl), здесь не будет —
        его видно наоборот, по запросу страницы без запроса пикселя.
    </p>
    <div class="scroll">
        <table>
            <tr>
                <th>Адрес</th>
                <th class="num">Обращений</th>
                <th>Последний раз (UTC)</th>
                <th>Страница</th>
                <th>Агент</th>
            </tr>
            <% For Each row As IisPixelClient In Slice(Of IisPixelClient)(LogStats.PixelClients) %>
            <tr>
                <td><%= H(row.Ip) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td><%= H(row.SeenAt) %></td>
                <td><%= H(row.LastPage) %></td>
                <td><%= H(row.LastAgent) %></td>
            </tr>
            <% Next %>
            <% If LogStats.PixelClients.Count = 0 Then %>
            <tr><td colspan="5" class="muted">Пиксель за выбранные сутки не загружал никто.</td></tr>
            <% End If %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("notfound") Then %>
    <h2 style="margin-top:0">Адреса, которых нет (404)</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Адрес</th><th class="num">Запросов</th></tr>
            <% Dim missIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.NotFound) %>
            <% missIndex += 1 %>
            <tr><td class="num"><%= N(RowOffset() + missIndex) %></td><td><%= H(row.Key) %></td><td class="num"><%= N(row.Count) %></td></tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("referers") Then %>
    <h2 style="margin-top:0">Внешние источники переходов</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Откуда</th><th class="num">Запросов</th></tr>
            <% Dim refIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.Referers) %>
            <% refIndex += 1 %>
            <tr><td class="num"><%= N(RowOffset() + refIndex) %></td><td><%= H(row.Key) %></td><td class="num"><%= N(row.Count) %></td></tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("clients") Then %>
    <h2 style="margin-top:0">Самые частые адреса клиентов</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>IP</th><th class="num">Запросов</th></tr>
            <% Dim ipIndex As Integer = 0 %>
            <% For Each row As IisCountRow In Slice(Of IisCountRow)(LogStats.ClientIps) %>
            <% ipIndex += 1 %>
            <tr><td class="num"><%= N(RowOffset() + ipIndex) %></td><td><%= H(row.Key) %></td><td class="num"><%= N(row.Count) %></td></tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% End If %>

    <%-- Листалка одна на все таблицы раздела: показывается всегда ровно одна таблица,
         и счёт страниц ей ставит Slice. На своде листать нечего — там плитки.

         Условие про строки нужно для случая, когда таблица пуста или свод не построился:
         тогда Slice не вызывался вовсе, TotalPages остался единицей, а PageNumber — тем,
         что стояло в адресе, и листалка показала бы "страница 5 из 1". --%>
    <% If Not IsTable("summary") AndAlso TotalRows > 0 Then %>
    <div class="pager">
        <% If PageNumber > 1 Then %>
        <a href="<%= PageLink(1) %>">&laquo; В начало</a>
        <a href="<%= PageLink(PageNumber - 1) %>">&larr; Назад</a>
        <% End If %>

        <span class="cur"><%= N(PageNumber) %></span>
        <span class="muted">из <%= N(TotalPages) %>, строк <%= N(TotalRows) %></span>

        <% If PageNumber < TotalPages Then %>
        <a href="<%= PageLink(PageNumber + 1) %>">Вперёд &rarr;</a>
        <a href="<%= PageLink(TotalPages) %>">В конец &raquo;</a>
        <% End If %>

        <%-- Таблица, сутки и код ответа переносятся скрытыми полями: иначе переход к
             номеру страницы возвращал бы на первую вкладку и сбрасывал отбор. --%>
        <form method="get" action="/stat">
            <input type="hidden" name="view" value="logs" />
            <input type="hidden" name="t" value="<%= H(TableKey) %>" />
            <input type="hidden" name="day" value="<%= H(LogDayUtc.ToString("yyyy-MM-dd")) %>" />
            <input type="hidden" name="days" value="<%= PlainNumber(LogDaysBack) %>" />
            <% If LogWithStatic Then %><input type="hidden" name="static" value="1" /><% End If %>
            <% If StatusFilter <> "" Then %><input type="hidden" name="st" value="<%= H(StatusFilter) %>" /><% End If %>
            <label class="muted" for="p">Страница</label>
            <input type="number" id="p" name="p" min="1" max="<%= PlainNumber(TotalPages) %>" value="<%= PlainNumber(PageNumber) %>" />
            <button type="submit">Открыть</button>
        </form>
    </div>
    <% End If %>

    <% ElseIf IsPositionView() Then %>

    <h1>Позиция сайта в Яндексе</h1>

    <%-- Две вкладки одного раздела: проверка списка и история для графиков. История живёт
         в отдельной базе (z217499), поэтому читается отдельно и не мешает проверке. --%>
    <div class="tabs">
        <a href="/stat?view=position" class="<%= If(IsPositionHistory(), "", "cur") %>">Проверка</a>
        <a href="/stat?view=position&amp;tab=history" class="<%= If(IsPositionHistory(), "cur", "") %>">История</a>
    </div>

    <% If IsPositionHistory() Then %>

    <p class="muted">
        История проверок из базы <b>z217499</b>: точка на графике — лучшая позиция за
        московские сутки, первое место сверху. Разрыв линии — день без проверок или день,
        когда сайт не нашёлся среди просмотренных страниц.
    </p>

    <% If HistoryError <> "" Then %>
    <div class="error"><%= H(HistoryError) %></div>
    <% ElseIf HistoryQueries.Count = 0 Then %>
    <div class="empty">
        История пока пуста. Сделайте проверку на вкладке «Проверка» — строки появятся здесь,
        и по ним построится график.
    </div>
    <% Else %>

    <form class="bar" method="get" action="/stat">
        <input type="hidden" name="view" value="position" />
        <input type="hidden" name="tab" value="history" />
        <label>Запрос
            <select name="hq">
                <% For Each historyItem As PositionHistory.QueryStat In HistoryQueries %>
                <option value="<%= H(historyItem.Query) %>" <%= If(String.Equals(historyItem.Query, HistoryQuery, StringComparison.OrdinalIgnoreCase), "selected=""selected""", "") %>><%= H(historyItem.Query) %></option>
                <% Next %>
            </select>
        </label>
        <label>Период
            <select name="days">
                <% For Each periodOption As Integer In HistoryPeriodChoices %>
                <option value="<%= PlainNumber(periodOption) %>" <%= If(periodOption = HistoryDays, "selected=""selected""", "") %>><%= N(periodOption) %> дней</option>
                <% Next %>
            </select>
        </label>
        <button type="submit">Показать</button>
    </form>

    <% If HistoryPoints.Count = 0 Then %>
    <div class="empty">
        За период с <%= H(HistoryFromText) %> по <%= H(HistoryToText) %> по запросу
        «<%= H(HistoryQuery) %>» нет проверок, в которых сайт был найден. Выберите другой
        запрос или период пошире.
    </div>
    <% Else %>
    <div class="scroll conversion-chart"><%= PositionChartSvg() %></div>
    <p class="muted">
        Период: <%= H(HistoryFromText) %> — <%= H(HistoryToText) %>, точек:
        <%= N(HistoryPoints.Count) %>.
    </p>
    <% End If %>

    <h2>Последние проверки запроса</h2>
    <div class="scroll">
        <table>
            <tr>
                <th>Проверка, МСК</th>
                <th class="num">Позиция</th>
                <th>Найденный адрес</th>
                <th class="num">Страниц</th>
                <th class="num">Документов</th>
                <th class="num">Время, мс</th>
                <th>Примечание</th>
            </tr>
            <% For Each historyRow As PositionHistory.CheckRow In HistoryRows %>
            <tr>
                <td><%= H(HistoryMoment(historyRow.CheckedAtUtc)) %></td>
                <td class="num"><%= If(historyRow.Position.HasValue AndAlso historyRow.Position.Value > 0, N(historyRow.Position.Value), "—") %></td>
                <td><%= H(historyRow.FoundUrl) %></td>
                <td class="num"><%= N(historyRow.PagesChecked) %></td>
                <td class="num"><%= N(historyRow.DocsChecked) %></td>
                <td class="num"><%= If(historyRow.ElapsedMs.HasValue, N(historyRow.ElapsedMs.Value), "—") %></td>
                <td><%= H(historyRow.ErrorText) %></td>
            </tr>
            <% Next %>
            <% If HistoryRows.Count = 0 Then %>
            <tr><td colspan="7" class="muted">Проверок по этому запросу ещё не было.</td></tr>
            <% End If %>
        </table>
    </div>
    <p class="muted">
        Показаны последние <%= N(HistoryRows.Count) %> проверок выбранного запроса — по всем
        регионам и с любым числом просмотренных страниц.
    </p>

    <% End If %>

    <% Else %>

    <%-- Проверка позиции: страница только передаёт параметры и показывает ответ. Поход в
         Яндекс, base64 и разбор XML живут в процедуре dbo.usp_GetYandexPosition (файл
         usp_GetYandexPosition.sql) — так ключ, формат ответа и ошибки API описаны в одном
         месте, а не в двух. --%>
    <p class="muted">
        Позиция сайта в органической выдаче Яндекса по списку запросов. Список — по одному
        запросу в строке, URL и регион общие для всех строк. Запросы проверяются параллельно
        (четыре одновременно), но каждая просмотренная страница выдачи — это отдельный
        платный запрос к Search API, поэтому десять строк по три страницы всё равно стоят
        тридцати запросов.
    </p>

    <%-- Группы запросов: свой список у каждого набора (город, район, сеть). Проверка
         группы запускает обычную проверку по её запросам — кнопка «Проверить группу»
         отправляет group_id, а запросы подставляются из базы (см. LoadPositionGroups в
         Stat.aspx.vb). Группы и их запросы лежат в z217499, рядом с историей позиций. --%>
    <% If PositionGroupError <> "" Then %>
    <div class="error">Группы запросов: <%= H(PositionGroupError) %></div>
    <% End If %>
    <% If PositionGroupNotice <> "" Then %>
    <div class="note"><%= H(PositionGroupNotice) %></div>
    <% End If %>

    <h2 style="margin:1.5rem 0 .5rem">Группы запросов</h2>

    <% If PositionGroupList.Count = 0 Then %>
    <p class="muted">Групп пока нет. Заведите первую: имя и список запросов, по одному в строке.</p>
    <% Else %>
    <table class="table" style="margin-bottom:1rem">
        <thead>
            <tr>
                <th>Группа</th>
                <th class="num">Запросов</th>
                <th>Действия</th>
            </tr>
        </thead>
        <tbody>
            <% For Each group As PositionGroups.GroupInfo In PositionGroupList %>
            <tr>
                <td><%= H(group.Name) %><% If group.Id = PositionGroupId Then %> <span class="muted">(проверяется)</span><% End If %></td>
                <td class="num"><%= N(group.QueryCount) %></td>
                <td>
                    <form method="post" action="/stat?view=position" class="position-group-check" data-group-id="<%= PlainNumber(group.Id) %>" style="display:inline">
                        <input type="hidden" name="group_id" value="<%= PlainNumber(group.Id) %>" />
                        <input type="hidden" name="url" value="<%= H(PositionUrl) %>" />
                        <input type="hidden" name="region" value="<%= PlainNumber(PositionRegion) %>" />
                        <input type="hidden" name="pages" value="<%= PlainNumber(PositionPages) %>" />
                        <button type="submit">Проверить группу</button>
                    </form>
                    <form method="post" action="/stat?view=position" style="display:inline" onsubmit="return confirm('Удалить группу?')">
                        <input type="hidden" name="action" value="group_delete" />
                        <input type="hidden" name="group_id" value="<%= PlainNumber(group.Id) %>" />
                        <button type="submit">Удалить</button>
                    </form>
                </td>
            </tr>
            <% Next %>
        </tbody>
    </table>
    <% End If %>

    <form method="post" action="/stat?view=position" style="margin-bottom:1.5rem">
        <div class="bar">
            <input type="hidden" name="action" value="group_create" />
            <label>Новая группа
                <input type="text" name="group_name" style="width:16rem" maxlength="200" placeholder="Гостиницы Казани" />
            </label>
            <button type="submit">Создать группу</button>
        </div>
        <label style="display:block;margin-bottom:1rem">
            Запросы новой группы — по одному в строке
            <textarea name="group_queries" rows="5" maxlength="20000" style="display:block;width:100%;max-width:52rem;margin-top:.25rem;padding:.5rem .625rem;border:1px solid #cbd5e1;border-radius:.5rem;font:inherit;background:#fff"></textarea>
        </label>
    </form>

    <% If PositionConfigMissing.Count > 0 Then %>
    <div class="note">
        В <b>web.config</b> нет ключей <b><%= H(String.Join(", ", PositionConfigMissing.ToArray())) %></b> —
        проверять нечем. Оба добавляются в зашифрованную секцию appSettings на сервере:
        <b>YandexSearchFolderId</b> — идентификатор каталога Yandex Cloud,
        <b>YandexSearchApiKey</b> — API-ключ сервисного аккаунта с ролью на Search API.
    </div>
    <% End If %>

    <%-- Форма POST-ом: список запросов в строке адреса не помещается. view остаётся в
         query string, поэтому IsPositionView() срабатывает и на POST. --%>
    <form method="post" action="/stat?view=position" id="positionForm">
        <div class="bar">
            <label>URL или домен
                <input type="text" name="url" value="<%= H(PositionUrl) %>" style="width:18rem" maxlength="500" placeholder="hotel24.ru" />
            </label>
            <label>Регион
                <input type="number" name="region" min="1" value="<%= PlainNumber(PositionRegion) %>" style="width:7rem" title="213 — Москва, 2 — Санкт-Петербург" />
            </label>
            <label>Страниц
                <input type="number" name="pages" min="1" max="10" value="<%= PlainNumber(PositionPages) %>" style="width:5rem" />
            </label>
            <button type="submit">Проверить список</button>
        </div>
        <label style="display:block;margin-bottom:1rem">
            Запросы — по одному в строке
            <textarea name="queries" rows="10" maxlength="20000" style="display:block;width:100%;max-width:52rem;margin-top:.25rem;padding:.5rem .625rem;border:1px solid #cbd5e1;border-radius:.5rem;font:inherit;background:#fff"><%= H(PositionRawQueries) %></textarea>
        </label>
    </form>

    <%-- Результаты AJAX-проверки: строки доезжают по одной, как только ответил API.
         Сюда же попадает и проверка группы со списком групп выше. Если JavaScript
         выключен, формы отправляются обычным POST-ом и страница срабатывает как раньше. --%>
    <div id="positionLive" style="display:none">
        <p class="muted" id="positionLiveStatus"></p>
        <div class="tiles" style="margin-bottom:1rem">
            <div class="tile"><div class="tile-label">Запросов</div><div class="tile-value" id="positionLiveTotal">0</div></div>
            <div class="tile"><div class="tile-label">Найдено</div><div class="tile-value" id="positionLiveFound">0</div></div>
            <div class="tile"><div class="tile-label">Не найдено</div><div class="tile-value" id="positionLiveNotFound">0</div></div>
            <div class="tile"><div class="tile-label">Ошибок</div><div class="tile-value" id="positionLiveErrors">0</div></div>
        </div>
        <div class="scroll">
            <table>
                <thead>
                    <tr>
                        <th class="num">№</th>
                        <th>Запрос</th>
                        <th class="num">Позиция</th>
                        <th>Найденный адрес</th>
                        <th class="num">Страниц</th>
                        <th class="num">Документов</th>
                        <th>Примечание</th>
                    </tr>
                </thead>
                <tbody id="positionLiveRows"></tbody>
            </table>
        </div>
    </div>

    <%-- AJAX-проверка позиций: по одному запросу за раз, строка появляется сразу по ответу
         (PositionCheck.ashx). Очередь важна: квота Search API — 1 запрос в секунду, и
         сервер сам выдерживает интервал; параллельные вызовы из браузера только удлиняли
         бы ожидание. Формы без JS работают по-старому, обычным POST-ом. --%>
    <script>
        (function () {
            var live = document.getElementById('positionLive');
            var form = document.getElementById('positionForm');

            if (!live || !form) { return; }

            var endpoint = '/positioncheck.ashx';
            var rows = document.getElementById('positionLiveRows');
            var status = document.getElementById('positionLiveStatus');
            var totalNode = document.getElementById('positionLiveTotal');
            var foundNode = document.getElementById('positionLiveFound');
            var missingNode = document.getElementById('positionLiveNotFound');
            var errorNode = document.getElementById('positionLiveErrors');
            var running = false;

            function cell(text, className) {
                var node = document.createElement('td');
                if (className) { node.className = className; }
                node.textContent = text;
                return node;
            }

            function parseQueries(text) {
                var seen = {};
                var out = [];

                String(text || '').split(/\r\n|\r|\n/).forEach(function (line) {
                    var value = line.trim();
                    if (!value || value.length > 400) { return; }

                    var key = value.toLowerCase();
                    if (seen[key]) { return; }

                    seen[key] = true;
                    out.push(value);
                });

                return out;
            }

            function newBatch() {
                return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
                    var r = Math.random() * 16 | 0;
                    var v = c === 'x' ? r : (r & 0x3 | 0x8);
                    return v.toString(16);
                });
            }

            function addRow(number, query) {
                var tr = document.createElement('tr');
                tr.appendChild(cell(String(number), 'num'));
                tr.appendChild(cell(query));
                tr.appendChild(cell('…', 'num'));
                var link = cell('');
                tr.appendChild(link);
                tr.appendChild(cell('…', 'num'));
                tr.appendChild(cell('…', 'num'));
                tr.appendChild(cell(''));

                rows.appendChild(tr);
                return { tr: tr, link: link };
            }

            function fillRow(handle, data) {
                var tr = handle.tr;
                var error = data.error || '';
                var position = (data.position || 0);

                tr.children[2].textContent = error ? '—' : (position > 0 ? String(position) : '—');
                handle.link.textContent = data.foundUrl || '';
                tr.children[4].textContent = error ? '—' : String(data.pagesChecked || 0);
                tr.children[5].textContent = error ? '—' : String(data.docsChecked || 0);
                tr.children[6].textContent = error || '';

                if (error) {
                    errorNode.textContent = String(Number(errorNode.textContent) + 1);
                } else if (position > 0) {
                    foundNode.textContent = String(Number(foundNode.textContent) + 1);
                } else {
                    missingNode.textContent = String(Number(missingNode.textContent) + 1);
                }
            }

            function run(queries, url, region, pages) {
                if (running) {
                    status.textContent = 'Проверка уже идёт, дождитесь конца.';
                    return;
                }

                if (!url) {
                    status.textContent = 'Укажите URL (или домен) сайта.';
                    return;
                }

                if (!queries.length) {
                    status.textContent = 'Нет запросов для проверки.';
                    return;
                }

                running = true;
                live.style.display = '';
                rows.innerHTML = '';
                foundNode.textContent = '0';
                missingNode.textContent = '0';
                errorNode.textContent = '0';
                totalNode.textContent = String(queries.length);

                var batch = newBatch();
                var historyError = '';
                var index = 0;

                function next() {
                    if (index >= queries.length) {
                        running = false;
                        status.textContent = 'Готово: проверено ' + queries.length + ' запросов.' +
                            (historyError ? ' История не записалась: ' + historyError : '');
                        return;
                    }

                    var query = queries[index];
                    index += 1;
                    status.textContent = 'Проверяется ' + index + ' из ' + queries.length + ': ' + query;

                    var handle = addRow(index, query);
                    var body = 'q=' + encodeURIComponent(query) +
                        '&url=' + encodeURIComponent(url) +
                        '&region=' + encodeURIComponent(region) +
                        '&pages=' + encodeURIComponent(pages) +
                        '&batch=' + encodeURIComponent(batch);

                    fetch(endpoint, {
                        method: 'POST',
                        credentials: 'same-origin',
                        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
                        body: body
                    })
                        .then(function (response) { return response.json(); })
                        .then(function (data) {
                            if (data && data.ok === false) {
                                fillRow(handle, { error: data.error || 'ошибка' });
                            } else {
                                fillRow(handle, data || {});
                                if (data && data.historyError) { historyError = data.historyError; }
                            }
                        })
                        .catch(function (error) {
                            fillRow(handle, { error: String(error) });
                        })
                        .then(next);
                }

                next();
            }

            form.addEventListener('submit', function (event) {
                event.preventDefault();

                var url = form.querySelector('[name=url]').value.trim();
                var region = form.querySelector('[name=region]').value.trim() || '213';
                var pages = form.querySelector('[name=pages]').value.trim() || '1';
                var queries = parseQueries(form.querySelector('[name=queries]').value);

                run(queries, url, region, pages);
            });

            Array.prototype.forEach.call(document.querySelectorAll('.position-group-check'), function (groupForm) {
                groupForm.addEventListener('submit', function (event) {
                    event.preventDefault();

                    var groupId = groupForm.getAttribute('data-group-id');
                    var url = form.querySelector('[name=url]').value.trim();
                    var region = form.querySelector('[name=region]').value.trim() || '213';
                    var pages = form.querySelector('[name=pages]').value.trim() || '1';

                    status.textContent = 'Загружаю запросы группы…';
                    live.style.display = '';

                    fetch(endpoint + '?group=' + encodeURIComponent(groupId), { credentials: 'same-origin' })
                        .then(function (response) { return response.json(); })
                        .then(function (data) {
                            if (!data || !data.ok) {
                                status.textContent = (data && data.error) || 'Не удалось прочитать группу.';
                                return;
                            }

                            run(data.queries || [], url, region, pages);
                        })
                        .catch(function (error) {
                            status.textContent = 'Не удалось прочитать группу: ' + error;
                        });
                });
            });
        })();
    </script>

    <% If PositionSkippedQueries > 0 Then %>
    <div class="note">
        Пропущено строк: <%= N(PositionSkippedQueries) %> — длиннее 400 символов или сверх
        лимита в 50 запросов за раз.
    </div>
    <% End If %>

    <% If PositionQueries.Count > 0 AndAlso PositionUrl = "" Then %>
    <div class="note">Укажите URL (или домен) сайта, позицию которого проверяем.</div>
    <% End If %>

    <% If PositionQueries.Count > 0 AndAlso PositionUrl <> "" AndAlso PositionError = "" Then %>
    <p class="muted">
        Запросов к API: <b><%= N(PositionQueries.Count * PositionPages) %></b>
        (<%= N(PositionQueries.Count) %> запросов × <%= N(PositionPages) %> страниц).
        Не закрывайте страницу до конца проверки.
    </p>
    <% End If %>

    <% If PositionError <> "" Then %>
    <div class="error"><%= H(PositionError) %></div>
    <% ElseIf PositionChecked Then %>

    <div class="tiles" style="margin-bottom:1rem">
        <div class="tile">
            <div class="tile-label">Запросов</div>
            <div class="tile-value"><%= N(PositionRows.Count) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Найдено</div>
            <div class="tile-value"><%= N(PositionFoundCount) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Не найдено</div>
            <div class="tile-value"><%= N(PositionNotFoundCount) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Ошибок</div>
            <div class="tile-value"><%= N(PositionErrorCount) %></div>
        </div>
    </div>

    <div class="scroll">
        <table>
            <tr>
                <th class="num">№</th>
                <th>Запрос</th>
                <th class="num">Позиция</th>
                <th>Найденный адрес</th>
                <th class="num">Страниц</th>
                <th class="num">Документов</th>
                <th>Примечание</th>
            </tr>
            <% Dim positionIndex As Integer = 0 %>
            <% For Each positionRow As YandexSearchApi.PositionResult In PositionRows %>
            <% positionIndex += 1 %>
            <tr>
                <td class="num"><%= N(positionIndex) %></td>
                <td><%= H(positionRow.Query) %></td>
                <td class="num"><%= If(positionRow.ErrorText <> "", "—", If(positionRow.Position > 0, N(positionRow.Position), "—")) %></td>
                <td><%= H(positionRow.FoundUrl) %></td>
                <td class="num"><%= If(positionRow.ErrorText = "", N(positionRow.PagesChecked), "—") %></td>
                <td class="num"><%= If(positionRow.ErrorText = "", N(positionRow.DocsChecked), "—") %></td>
                <td><%= H(positionRow.ErrorText) %></td>
            </tr>
            <% Next %>
            <% If PositionRows.Count = 0 Then %>
            <tr><td colspan="7" class="muted">Ни один запрос не проверен.</td></tr>
            <% End If %>
        </table>
    </div>

    <p class="muted">
        Прочерк в позиции означает «не найдено среди проверенных страниц»: увеличьте число
        страниц или смените регион. «Документов» — сколько результатов просмотрено по этому
        запросу всего.
    </p>

    <%-- История для графиков. Пишется в отдельную базу, поэтому неудача записи не должна
         выглядеть как неудача проверки: позиции уже на экране, а причина — в плашке. --%>
    <% If PositionHistoryError <> "" Then %>
    <div class="note">
        Позиции получены, но в историю не записались: <%= H(PositionHistoryError) %>.
        Проверьте, что у логина сайта есть доступ к базе <b><%= H(PositionHistory.DatabaseName) %></b>
        и право на создание таблицы (скрипт <code>position_history.sql</code>).
    </div>
    <% ElseIf PositionHistorySaved > 0 Then %>
    <p class="muted">
        В историю записано строк: <%= N(PositionHistorySaved) %>. База
        <b><%= H(PositionHistory.DatabaseName) %></b>, таблица
        <code><%= H(PositionHistory.TableName) %></code>, проверка
        <%= H(PositionHistoryBatch.ToString()) %>.
    </p>
    <% End If %>

    <% End If %>

    <p class="muted">
        Позиция считается по документам выдачи: при настройках Яндекса по умолчанию это
        десять групп на страницу и один документ в группе. Если нужно увидеть сырой ответ
        API (длину base64, начало XML, число групп), вызовите процедуру в SSMS с
        <code>@Debug = 1</code> — странице для этого ничего не нужно.
    </p>

    <% End If %>

    <% ElseIf IsYandexBotView() Then %>

    <h1>Заходы Яндекс-бота</h1>
    <p class="muted">
        Роботы Яндекса (User-Agent с yandex.com/bots или YandexBot) в журнале IIS:
        по дням, по часам выбранных суток и по минутам выбранного часа.
        Время московское; считаются все запросы с таким агентом.
    </p>

    <% If YandexBotError <> "" Then %>
    <div class="error"><%= H(YandexBotError) %></div>
    <% End If %>

    <% If YandexBotStats IsNot Nothing Then %>

    <div class="quick">
        <span class="muted">Дней:</span>
        <% For Each d As Integer In New Integer() {7, 14, 30, 60} %>
        <a href="<%= H(YandexBotLink(YandexBotDay, YandexBotHour, d)) %>"<%= If(YandexBotDays = d, " style=""background:#2563eb;color:#fff;border-color:#2563eb""", "") %>><%= N(d) %></a>
        <% Next %>
    </div>

    <div class="quick">
        <a href="<%= H(YandexBotLink(YandexBotDay.AddDays(-1), YandexBotHour, YandexBotDays)) %>">← день назад</a>
        <a href="<%= H(YandexBotLink(DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours).Date, DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours).Hour, YandexBotDays)) %>">Сегодня</a>
        <% If YandexBotDay < DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours).Date Then %>
        <a href="<%= H(YandexBotLink(YandexBotDay.AddDays(1), YandexBotHour, YandexBotDays)) %>">день вперёд →</a>
        <% End If %>
        <span><b><%= YandexBotDay.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) %></b></span>
    </div>

    <h2>По дням</h2>
    <div class="scroll conversion-chart"><%= YandexBotDaysSvg() %></div>
    <p class="muted">
        Заходов за период: <b><%= N(YandexBotStats.RangeTotal) %></b>,
        из них за выбранные сутки: <b><%= N(YandexBotStats.DayTotal) %></b>.
    </p>

    <h2>По часам — <%= YandexBotDay.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) %></h2>
    <div class="scroll conversion-chart"><%= YandexBotHoursSvg() %></div>

    <% Dim ybNowMsk As DateTime = DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours) %>
    <% If YandexBotDay = ybNowMsk.Date Then %>
    <p class="muted">
        Сейчас <b><%= ybNowMsk.ToString("HH:mm", CultureInfo.InvariantCulture) %></b> по Москве.
        За текущий час (<%= ybNowMsk.Hour.ToString("00", CultureInfo.InvariantCulture) %>:00–<%= ybNowMsk.Hour.ToString("00", CultureInfo.InvariantCulture) %>:59):
        <b><%= N(YandexBotStats.HourCounts(ybNowMsk.Hour)) %></b> запросов.
        Данные на <b><%= YandexBotStats.BuiltAt.AddHours(IisLogReader.MoscowOffsetHours).ToString("HH:mm:ss", CultureInfo.InvariantCulture) %></b>;
        страница обновляется раз в минуту.
    </p>
    <% End If %>
    <div class="quick">
        <span class="muted">Час:</span>
        <% For hh As Integer = 0 To 23 %>
        <a href="<%= H(YandexBotLink(YandexBotDay, hh, YandexBotDays)) %>"<%= If(YandexBotHour = hh, " style=""background:#2563eb;color:#fff;border-color:#2563eb""", "") %>><%= hh.ToString("00", CultureInfo.InvariantCulture) %></a>
        <% Next %>
    </div>

    <h2>По минутам — <%= YandexBotDay.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) %> <%= YandexBotHour.ToString("00", CultureInfo.InvariantCulture) %>:00–<%= YandexBotHour.ToString("00", CultureInfo.InvariantCulture) %>:59</h2>
    <div class="scroll conversion-chart"><%= YandexBotMinutesSvg() %></div>

    <% If YandexBotDay = ybNowMsk.Date Then %>
    <script>window.setTimeout(function () { window.location.reload(); }, 60000);</script>
    <% End If %>

    <% End If %>

    <% Else %>

    <h1>Статистика заказов</h1>

    <%-- Навигация по таблицам — та же, что в разделе логов, и из того же списка
         (TableTabs). Отбора по коду ответа здесь нет и быть не может: у заказа кода
         ответа не бывает, это понятие из логов сервера. --%>
    <div class="tabs">
        <% For Each tab As StatTab In TableTabs() %>
        <a href="<%= TabLink(tab.Key) %>" class="<%= If(IsTable(tab.Key), "cur", "") %>"><%= H(tab.Title) %></a>
        <% Next %>
    </div>

    <form class="bar" method="get" action="/stat">
        <input type="hidden" name="t" value="<%= H(TableKey) %>" />
        <label>С
            <input type="date" name="from" value="<%= H(DateFromIso) %>" />
        </label>
        <label>По
            <input type="date" name="to" value="<%= H(DateToIso) %>" />
        </label>
        <label>Платформа
            <select name="platform">
                <option value="">Все платформы</option>
                <% For Each platform As String In PlatformChoices %>
                <option value="<%= H(platform) %>" <%= If(PlatformFilter = platform, "selected=""selected""", "") %>><%= H(PlatformTitle(platform)) %></option>
                <% Next %>
            </select>
        </label>
        <label>Метка
            <input type="search" name="label" value="<%= H(LabelFilter) %>" list="order-label-list" placeholder="поиск по метке" />
        </label>
        <datalist id="order-label-list">
            <% For Each labelItem As String In LabelChoices %>
            <option value="<%= H(labelItem) %>"></option>
            <% Next %>
        </datalist>
        <button type="submit">Показать</button>
    </form>

    <div class="quick">
        <a href="<%= H(DayUrl(0)) %>">Сегодня</a>
        <a href="<%= H(DayUrl(1)) %>">Вчера</a>
        <a href="<%= H(PeriodUrl(7)) %>">7 дней</a>
        <a href="<%= H(PeriodUrl(30)) %>">30 дней</a>
        <a href="<%= H(PeriodUrl(90)) %>">90 дней</a>
        <a href="<%= H(PeriodUrl(365)) %>">Год</a>
    </div>
    <% If LabelChoices.Count > 0 Then %>
    <div class="quick">
        <span class="muted">Метка за период:</span>
        <a href="<%= H(LabelLink("")) %>"<%= If(LabelFilter = "", " style=""background:#2563eb;color:#fff;border-color:#2563eb""", "") %>>Все</a>
        <% For Each labelItem As String In LabelChoices %>
        <a href="<%= H(LabelLink(labelItem)) %>"<%= If(String.Equals(LabelFilter, labelItem, StringComparison.OrdinalIgnoreCase), " style=""background:#2563eb;color:#fff;border-color:#2563eb""", "") %>><%= H(labelItem) %></a>
        <% Next %>
    </div>
    <% End If %>

    <% If DateToShifted Then %>
    <div class="note">
        Отчёт за один день: <b><%= H(SingleDayIso) %></b>.
        Яндекс не принимает одинаковые даты — конец периода должен быть строго позже начала,
        поэтому запрошены два дня (по <%= H(DateToIso) %>), а заказы следующего дня отброшены
        уже на странице.
        <% If WidenedForSingleDay Then %>
        За этот промежуток Яндекс ничего не вернул, поэтому период взят с запасом в день с
        каждой стороны, а лишнее отброшено здесь.
        <% End If %>
        <% If FetchedBeforeDayFilter > 0 Then %>
        От API пришло <%= N(FetchedBeforeDayFilter) %>, на выбранный день приходится
        <%= N(OrdersBeforePlatformFilter) %><% If PlatformFilter <> "" Then %>, после фильтра платформы осталось <%= N(OrdersBeforeLabelFilter) %><% End If %><% If LabelFilter <> "" Then %>, по метке «<%= H(LabelFilter) %>» осталось <%= N(TotalOrders()) %><% End If %>.
        <% End If %>
    </div>
    <% End If %>

    <%-- Режим отладки (?debug=1): что ушло в Яндекс и что он ответил. Нужен, когда отчёт
         приходит пустым и непонятно, чья это пустота — периода, запроса или ответа. --%>
    <% If IsDebug() Then %>
    <div class="debug">
        <div><b>Запрос:</b> <%= H(DebugRequestUrl) %></div>
        <div><b>Даты первых заказов:</b> <%= H(DebugCreatedSample) %></div>
        <div><b>Ответ API:</b></div>
        <pre><%= H(DebugRawResponse) %></pre>
    </div>
    <% End If %>

    <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
    <div class="error"><%= H(ErrorMessage) %></div>
    <% ElseIf TotalOrders() = 0 AndAlso Not IsTable("summary") Then %>
    <div class="empty">За период с <%= H(DateFromIso) %> по <%= H(DateToIso) %> заказов нет<% If LabelFilter <> "" Then %> по метке «<%= H(LabelFilter) %>»<% End If %>.</div>
    <% Else %>

    <% If HitPageLimit Then %>
    <div class="note">
        Показаны не все заказы: за период их больше, чем страница забирает за раз.
        Сузьте период, иначе заказы, суммы, конверсия и график ниже будут неполными.
    </div>
    <% End If %>

    <% If IsTable("summary") Then %>
    <div class="tiles">
        <div class="tile">
            <div class="tile-label">Заказов</div>
            <div class="tile-value"><%= N(TotalOrders()) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Уникальных переходов к Яндексу (по IP)</div>
            <div class="tile-value"><%= If(PartnerTransitionsError = "", N(UniquePartnerTransitions), "—") %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Конверсия в заказ</div>
            <div class="tile-value"><%= OrderConversion() %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Сумма заказов</div>
            <div class="tile-value"><%= M(TotalOrderAmount()) %> <%= H(SingleCurrency()) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Вознаграждение</div>
            <div class="tile-value"><%= M(TotalFee()) %> <%= H(SingleCurrency()) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Вознаграждение без НДС</div>
            <div class="tile-value"><%= M(TotalFeeWithoutNds()) %> <%= H(SingleCurrency()) %></div>
        </div>
    </div>
    <% If PartnerTransitionsError <> "" Then %>
    <div class="note" style="margin-top:1rem">
        Не удалось прочитать переходы к партнёру: <%= H(PartnerTransitionsError) %>.
        Заказы и суммы выше при этом посчитаны.
    </div>
    <% End If %>
    <p class="muted">
        Конверсия = заказы / уникальные IP с переходом к Яндексу × 100%. Повторные переходы
        с того же адреса за выбранный период считаются один раз. Заказы и переходы относятся
        к Яндекс Путешествиям; Островок сюда не входит. Это сопоставление итогов за период,
        а не привязка конкретного заказа к конкретному клику. При нуле уникальных переходов
        конверсия не рассчитывается.
        <% If PlatformFilter <> "" Then %>
        Выбрана платформа <b><%= H(PlatformTitle(PlatformFilter)) %></b>: заказы и числитель
        конверсии отфильтрованы. Знаменатель остаётся общим для всех платформ, потому что
        платформу будущего заказа по переходу к партнёру определить нельзя.
        <% End If %>        <% If LabelFilter <> "" Then %>
        Выбрана метка <b><%= H(LabelFilter) %></b> (поиск по вхождению, без учёта регистра):
        заказы и числитель конверсии отфильтрованы.
        <% End If %>
    </p>
    <p class="muted">
        Суммы — как в ответе API, в валюте заказа. Код валюты рядом с итогами появляется
        только когда она у всех заказов периода одна; иначе смотрите свод по валютам.
    </p>
    <% End If %>

    <% If IsTable("summary") AndAlso PartnerTransitionsError = "" AndAlso ConversionDays.Count > 0 Then %>
    <h2>Конверсия по дням</h2>
    <% If HasConversionSeries() Then %>
    <div class="scroll conversion-chart"><%= ConversionChartSvg() %></div>
    <% Else %>
    <div class="empty">За выбранный период нет переходов к Яндексу, поэтому суточную конверсию рассчитать нельзя.</div>
    <% End If %>
    <p class="muted">
        Период: с <%= H(DateFromIso) %> по <%= H(DateToIso) %>, правая граница не входит.
        Сутки — по UTC, как в отчёте заказов. День без переходов обозначен пропуском, а не нулём.
        Один IP, перешедший в разные дни, входит в каждый из них, поэтому суточные уникальные
        переходы нельзя складывать для сверки с общей плиткой за период.
    </p>
    <% If HasConversionSeries() Then %>
    <details class="conversion-details">
        <summary>Таблица значений по дням</summary>
        <div class="scroll">
            <table>
                <tr><th>Дата (UTC)</th><th class="num">Заказов</th><th class="num">Уникальных переходов</th><th class="num">Конверсия</th></tr>
                <% For Each row As ConversionDayRow In ConversionDays %>
                <tr>
                    <td><%= row.DayUtc.ToString("dd.MM.yyyy") %></td>
                    <td class="num"><%= N(row.Orders) %></td>
                    <td class="num"><%= N(row.UniqueTransitions) %></td>
                    <td class="num"><%= ConversionDayPercent(row) %></td>
                </tr>
                <% Next %>
            </table>
        </div>
    </details>
    <% End If %>
    <% End If %>

    <%-- Открытия карточки гостиницы по часам: цель Метрики open_card_hotel. Считается по
         своей таблице (dbo.PartnerClicks, place = 'card_open'), куда пишет Hit.ashx — из
         Метрики эти цифры не забрать, её API требует отдельный токен.

         Блок стоит ОТДЕЛЬНО от конверсии, а не внутри её условия: открытия карточки не
         зависят ни от заказов, ни от переходов, и прятать их вместе с конверсией значило
         бы показывать график только тем дням, где были переходы к партнёру. --%>
    <% If IsTable("summary") Then %>
    <h2>Кликавшие по часам — открытие карточки отеля</h2>
    <% If CardOpensError <> "" Then %>
    <div class="note">Не удалось прочитать открытия карточки: <%= H(CardOpensError) %>. Заказы и конверсия выше посчитаны.</div>
    <% ElseIf CardOpensTotal = 0 Then %>
    <div class="empty">
        За выбранный период открытий карточки нет. Цифры появляются с того дня, когда
        начал работать вызов /hit.ashx?pl=card_open из выезжающей карточки.
    </div>
    <% Else %>
    <div class="scroll conversion-chart"><%= CardOpenHoursSvg() %></div>
    <p class="muted">
        Период: с <%= H(DateFromIso) %> по <%= H(DateToIso) %>, правая граница не входит.
        Часы — московские. Считаются все открытия карточки: и по клику по карточке в выдаче,
        и по кнопке «Наличие мест», и по прямой ссылке с якорем #hotel-….
    </p>
    <% End If %>
    <% End If %>

    <% If IsTable("type") Then %>
    <h2 style="margin-top:0">Вид заказа</h2>
    <div class="scroll">
        <table>
            <tr><th>Вид</th><th class="num">Заказов</th><th class="num">Сумма</th><th class="num">Вознаграждение</th><th class="num">Без НДС</th></tr>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(ByOrderType()) %>
            <tr>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.OrderAmount) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
                <td class="num"><%= M(row.FeeWithoutNds) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("state") Then %>
    <h2 style="margin-top:0">По статусу</h2>
    <div class="scroll">
        <table>
            <tr><th>Статус</th><th class="num">Заказов</th><th class="num">Сумма</th><th class="num">Вознаграждение</th><th class="num">Без НДС</th></tr>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(ByState()) %>
            <tr>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.OrderAmount) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
                <td class="num"><%= M(row.FeeWithoutNds) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("month") Then %>
    <h2 style="margin-top:0">По месяцам</h2>
    <div class="scroll">
        <table>
            <tr><th>Месяц</th><th class="num">Заказов</th><th class="num">Сумма</th><th class="num">Вознаграждение</th><th class="num">Без НДС</th></tr>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(ByMonth()) %>
            <tr>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.OrderAmount) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
                <td class="num"><%= M(row.FeeWithoutNds) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("currency") Then %>
    <h2 style="margin-top:0">По валюте</h2>
    <div class="scroll">
        <table>
            <tr><th>Валюта</th><th class="num">Заказов</th><th class="num">Сумма</th><th class="num">Вознаграждение</th><th class="num">Без НДС</th></tr>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(ByCurrency()) %>
            <tr>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.OrderAmount) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
                <td class="num"><%= M(row.FeeWithoutNds) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("traffic") Then %>
    <h2 style="margin-top:0">По типу трафика</h2>
    <div class="scroll">
        <table>
            <tr><th>Тип</th><th class="num">Заказов</th><th class="num">Вознаграждение</th></tr>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(ByTraffic()) %>
            <tr>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
            </tr>
            <% Next %>
        </table>
    </div>

    <% End If %>

    <% If IsTable("cities") Then %>
    <h2 style="margin-top:0">Города</h2>
    <div class="scroll">
        <table>
            <tr><th class="num">№</th><th>Город</th><th class="num">Заказов</th><th class="num">Сумма</th><th class="num">Вознаграждение</th></tr>
            <% Dim cityIndex As Integer = 0 %>
            <% For Each row As SummaryRow In Slice(Of SummaryRow)(AllCities()) %>
            <% cityIndex += 1 %>
            <tr>
                <td class="num"><%= N(RowOffset() + cityIndex) %></td>
                <td><%= H(row.Title) %></td>
                <td class="num"><%= N(row.Count) %></td>
                <td class="num"><%= M(row.OrderAmount) %></td>
                <td class="num"><%= M(row.FeeAmount) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <% If IsTable("orders") Then %>
    <h2 style="margin-top:0">Заказы</h2>
    <div class="scroll">
        <table>
            <tr>
                <th>Создан, МСК</th>
                <th>Вид</th>
                <th>Статус</th>
                <th>Гостиница</th>
                <th>Город</th>
                <th>Заезд</th>
                <th>Выезд</th>
                <th class="num">Сумма</th>
                <th class="num">Вознагр.</th>
                <th>Валюта</th>
                <%-- Промокод заказа. В описании метода reports/orders/by_created_date поля
                     promo_code нет, но в живом ответе оно приходит (см. YandexOrder в
                     HotelsCommon.vb) — пустая ячейка означает заказ без промокода, а не
                     потерянное значение. --%>
                <th>Промокод</th>
                <th>Метка</th>
                <th>Платформа</th>
                <th>Номер заказа</th>
            </tr>
            <% For Each item As YandexOrder In Slice(Of YandexOrder)(OrdersNewestFirst()) %>
            <tr>
                <%-- Время московское, а не UTC из ответа API: отчёт читает владелец, и
                     «2026-11-03T05:06:22Z» он каждый раз пересчитывал в уме. Перевод —
                     OrderMoment в Stat.aspx.vb. --%>
                <td><%= H(OrderMoment(item.CreatedAt)) %></td>
                <td><%= H(item.OrderType) %></td>
                <td><%= H(item.State) %></td>
                <td><%= H(item.HotelName) %></td>
                <td><%= H(item.City) %></td>
                <td><%= H(item.CheckInDate) %></td>
                <td><%= H(item.CheckOutDate) %></td>
                <td class="num"><%= M(item.OrderAmount) %></td>
                <td class="num"><%= M(item.FeeAmount) %></td>
                <td><%= H(item.Currency) %></td>
                <td><%= H(item.PromoCode) %></td>
                <td><%= H(item.AffiliateVid) %></td>
                <td><%= H(item.SourcePlatform) %></td>
                <td><%= H(item.PartnerOrderId) %></td>
            </tr>
            <% Next %>
        </table>
    </div>
    <% End If %>

    <%-- Листалка раздела заказов. Своя, а не общая с логами: там в скрытых полях сутки и
         код ответа, здесь — период и платформа. --%>
    <% If Not IsTable("summary") AndAlso TotalRows > 0 Then %>
    <div class="pager">
        <% If PageNumber > 1 Then %>
        <a href="<%= PageLink(1) %>">&laquo; В начало</a>
        <a href="<%= PageLink(PageNumber - 1) %>">&larr; Назад</a>
        <% End If %>

        <span class="cur"><%= N(PageNumber) %></span>
        <span class="muted">из <%= N(TotalPages) %>, строк <%= N(TotalRows) %></span>

        <% If PageNumber < TotalPages Then %>
        <a href="<%= PageLink(PageNumber + 1) %>">Вперёд &rarr;</a>
        <a href="<%= PageLink(TotalPages) %>">В конец &raquo;</a>
        <% End If %>

        <form method="get" action="/stat">
            <input type="hidden" name="t" value="<%= H(TableKey) %>" />
            <input type="hidden" name="from" value="<%= H(DateFromIso) %>" />
            <input type="hidden" name="to" value="<%= H(DateToIso) %>" />
            <% If PlatformFilter <> "" Then %><input type="hidden" name="platform" value="<%= H(PlatformFilter) %>" /><% End If %>
            <% If LabelFilter <> "" Then %><input type="hidden" name="label" value="<%= H(LabelFilter) %>" /><% End If %>
            <label class="muted" for="po">Страница</label>
            <input type="number" id="po" name="p" min="1" max="<%= PlainNumber(TotalPages) %>" value="<%= PlainNumber(PageNumber) %>" />
            <button type="submit">Открыть</button>
        </form>
    </div>
    <% End If %>

    <%-- Закрывается проверка "ошибка или заказов нет", и за ней — выбор раздела
         (заказы или логи) из самого начала страницы. --%>
    <% End If %>
    <% End If %>
</div>
</body>
</html>
