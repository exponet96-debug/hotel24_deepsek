<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Clicks.aspx.vb" Inherits="ClicksPage" %>
<%@ Import Namespace="HotelsApp" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>Клики по карточкам</title>
    <%-- Служебная страница: в индексе ей делать нечего, открывается она с одного адреса.
         Счётчиков нет намеренно — ни Метрики, ни GA. --%>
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
        .wrap { max-width: 1400px; margin: 0 auto; }
        .quick { display: flex; gap: .5rem; flex-wrap: wrap; margin-bottom: 1.25rem; }
        .quick a {
            padding: .3125rem .625rem; border: 1px solid #e2e8f0; border-radius: 999px;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .quick a:hover { border-color: #94a3b8; }
        .tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); gap: .75rem; margin-bottom: 1.25rem; }
        .tile { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: .875rem 1rem; }
        .tile-label { font-size: .8125rem; color: #64748b; }
        .tile-value { font-size: 1.5rem; font-weight: 700; margin-top: .25rem; }
        table { width: 100%; border-collapse: collapse; background: #fff; font-size: .875rem; }
        th, td { padding: .5rem .625rem; border-bottom: 1px solid #e2e8f0; text-align: left; vertical-align: top; }
        th { background: #f1f5f9; font-size: .8125rem; color: #475569; font-weight: 600; white-space: nowrap; }
        td.num, th.num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        td.nowrap { white-space: nowrap; }
        td.url { max-width: 28rem; word-break: break-all; }
        td a { color: #2563eb; }
        .scroll { overflow-x: auto; border: 1px solid #e2e8f0; border-radius: .75rem; }
        .empty { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: 1.5rem; color: #64748b; }
        .error { background: #fef2f2; border: 1px solid #fecaca; border-radius: .625rem; padding: .75rem 1rem; color: #b91c1c; margin-bottom: 1rem; }
        .note { background: #fffbeb; border: 1px solid #fde68a; border-radius: .625rem; padding: .75rem 1rem; margin-bottom: 1rem; font-size: .875rem; }
        .muted { color: #64748b; font-size: .8125rem; }
        .bar { display: flex; flex-wrap: wrap; align-items: flex-end; gap: .75rem; margin-bottom: 1.25rem; }
        .bar label { display: flex; flex-direction: column; gap: .25rem; font-size: .8125rem; color: #64748b; }
        .bar input, .bar select {
            padding: .4375rem .625rem; border: 1px solid #cbd5e1; border-radius: .5rem;
            font-size: .9375rem; background: #fff;
        }
        .bar button {
            padding: .5rem 1rem; border: 0; border-radius: .5rem;
            background: #2563eb; color: #fff; font-size: .9375rem; font-weight: 600; cursor: pointer;
        }
        .bar .reset { align-self: center; font-size: .875rem; color: #64748b; }
        .pager { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; margin: 1rem 0; }
        .pager a, .pager span.cur {
            padding: .375rem .75rem; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; color: #334155; text-decoration: none; font-size: .875rem;
        }
        .pager a:hover { border-color: #94a3b8; }
        .pager span.cur { background: #2563eb; border-color: #2563eb; color: #fff; font-weight: 600; }
        .pager form { display: flex; align-items: center; gap: .375rem; margin-left: auto; }
        .pager input {
            width: 5rem; padding: .375rem .5rem; border: 1px solid #cbd5e1;
            border-radius: .5rem; font-size: .875rem; background: #fff;
        }
        .pager button {
            padding: .375rem .75rem; border: 0; border-radius: .5rem;
            background: #2563eb; color: #fff; font-size: .875rem; font-weight: 600; cursor: pointer;
        }
    </style>
</head>
<body>
<div class="wrap">

    <div class="quick">
        <a href="/stat">Заказы</a>
        <a href="/stat?view=logs">Логи сервера</a>
        <a href="/clicks" style="background:#2563eb;color:#fff;border-color:#2563eb">Клики по карточкам</a>
        <a href="/charts">Графики</a>
    </div>

    <h1>Клики по карточкам</h1>

    <%-- Быстрые выборки. Отвечают на другой вопрос, чем календарь ниже: не "что было
         такого-то числа", а "что происходит прямо сейчас". За час границы суток не
         переставишь, поэтому это отдельный параметр ?hours=N, а не даты. --%>
    <div class="quick">
        <a href="<%= QuickLink(1) %>" style="<%= If(IsQuick(1), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">за час</a>
        <a href="<%= QuickLink(3) %>" style="<%= If(IsQuick(3), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">за 3 часа</a>
        <a href="<%= QuickLink(24) %>" style="<%= If(IsQuick(24), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">за сутки</a>
        <a href="<%= QuickLink(168) %>" style="<%= If(IsQuick(168), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">за неделю</a>
        <a href="<%= QuickLink(0) %>" style="<%= If(IsQuick(0), "background:#2563eb;color:#fff;border-color:#2563eb", "") %>">за всё время</a>
    </div>

    <%-- Фильтр. Пустые поля значат "за всё время" и "все партнёры": страница служебная,
         и прятать от владельца часть строк по умолчанию незачем.

         Поля page в форме нет намеренно: смена фильтра должна открывать первую страницу
         новой выборки, а не ту же по счёту в старой. --%>
    <form class="bar" method="get" action="/clicks">
        <label>С даты (МСК)
            <input type="date" name="from" value="<%= H(FromIso) %>" />
        </label>
        <label>По дату (МСК)
            <input type="date" name="to" value="<%= H(ToIso) %>" />
        </label>
        <label>Партнёр
            <select name="partner">
                <option value="">все</option>
                <% For Each item As PartnerOption In Partners %>
                <option value="<%= H(item.Value) %>" <%= If(item.Value = PartnerFilter, "selected", "") %>><%= H(item.Label) %> (<%= N(item.Count) %>)</option>
                <% Next %>
            </select>
        </label>
        <button type="submit">Показать</button>
        <%-- Если выбраны часы, календарь пуст, и без подписи это выглядит как "фильтра нет". --%>
        <% If HoursFilter > 0 Then %>
        <span class="reset">сейчас показаны клики за последние <%= N(HoursFilter) %> ч</span>
        <% End If %>
        <% If HasFilter() Then %>
        <a class="reset" href="/clicks">сбросить</a>
        <% End If %>
    </form>

    <div class="tiles">
        <div class="tile">
            <div class="tile-label"><%= If(HoursFilter > 0, "Кликов за последние часы", If(HasFilter(), "Кликов по фильтру", "Всего кликов")) %></div>
            <div class="tile-value"><%= N(TotalRows) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Уникальных IP</div>
            <div class="tile-value"><%= N(UniqueIps) %></div>
            <div class="tile-label"><%= ClicksPerIp() %> клика на адрес</div>
        </div>
        <div class="tile">
            <div class="tile-label">Страница</div>
            <div class="tile-value"><%= N(PageNumber) %> из <%= N(TotalPages) %></div>
        </div>
        <div class="tile">
            <div class="tile-label">Строки на этой странице</div>
            <div class="tile-value"><%= N(FirstRowNumber()) %>-<%= N(LastRowNumber()) %></div>
        </div>
    </div>

    <%-- Предупреждение по делу, а не для вида: обработчик Hit.ashx открыт всему свету,
         прислать в него произвольные значения может кто угодно. Для сверки с заказами это
         неважно (там сверяются страницы и время настоящих переходов), а вот принимать
         каждую строку за правду не надо. --%>
    <div class="note">
        Строки пишет открытый обработчик <code>/hit.ashx</code>: прислать в него произвольные
        значения может кто угодно. Для сверки с заказами это не мешает, но считать каждую
        строку доказательством не стоит. Время здесь московское; в базе оно хранится в UTC, и
        логи сервера на <a href="/stat?view=logs">/stat</a> показаны тоже в UTC — при сверке
        это три часа разницы.
    </div>

    <% If Rows.Count = 0 Then %>

    <div class="empty">
        <% If TotalRows = 0 AndAlso HasFilter() Then %>
        По выбранному фильтру кликов нет. <a href="/clicks">Показать все</a>.
        <% ElseIf TotalRows = 0 Then %>
        Ни одного клика ещё не записано. Если переходы по карточкам идут, а строк нет —
        смотрите <code>/hit.ashx?debug=1</code>: он покажет, доходит ли запись до базы.
        <% Else %>
        На этой странице строк нет.
        <% End If %>
    </div>

    <% Else %>

    <div class="scroll">
        <table>
            <thead>
                <tr>
                    <th class="num">№</th>
                    <th>Время (МСК)</th>
                    <th>Страница</th>
                    <th>Партнёр</th>
                    <th>Место</th>
                    <th>Гостиница</th>
                    <th>IP</th>
                    <th>Агент</th>
                </tr>
            </thead>
            <tbody>
                <% For Each row As PartnerClickRow In Rows %>
                <tr>
                    <td class="num"><%= H(row.ClickId) %></td>
                    <td class="nowrap"><%= H(Moment(row.ClickedAt)) %></td>
                    <td class="url">
                        <% If IsLinkable(row.PageUrl) Then %>
                        <a href="<%= H(row.PageUrl) %>" target="_blank" rel="nofollow noopener noreferrer" title="<%= H(row.PageUrl) %>"><%= H(PagePath(row.PageUrl)) %></a>
                        <% Else %>
                        <span title="<%= H(row.PageUrl) %>"><%= H(PagePath(row.PageUrl)) %></span>
                        <% End If %>
                    </td>
                    <td class="nowrap"><%= H(row.Partner) %></td>
                    <td class="nowrap"><%= H(row.Place) %></td>
                    <td><%= H(row.HotelName) %></td>
                    <td class="nowrap"><%= H(row.ClientIp) %></td>
                    <td class="muted" title="<%= H(row.UserAgent) %>"><%= H(Shorten(row.UserAgent, 60)) %></td>
                </tr>
                <% Next %>
            </tbody>
        </table>
    </div>

    <% End If %>

    <%-- Листалка: края и соседи. Номеров всех страниц нет намеренно — на тысяче страниц
         такая лента занимает больше места, чем сама таблица, а переход к нужной решается
         полем ввода справа. --%>
    <div class="pager">
        <% If PageNumber > 1 Then %>
        <a href="<%= PageLink(1) %>">&laquo; В начало</a>
        <a href="<%= PageLink(PageNumber - 1) %>">&larr; Новее</a>
        <% End If %>

        <span class="cur"><%= N(PageNumber) %></span>

        <% If PageNumber < TotalPages Then %>
        <a href="<%= PageLink(PageNumber + 1) %>">Старее &rarr;</a>
        <a href="<%= PageLink(TotalPages) %>">В конец &raquo;</a>
        <% End If %>

        <%-- Фильтр переносим скрытыми полями: иначе переход к номеру страницы сбрасывал бы
             выбранный период и партнёра. --%>
        <form method="get" action="/clicks">
            <% If FromIso <> "" Then %><input type="hidden" name="from" value="<%= H(FromIso) %>" /><% End If %>
            <% If ToIso <> "" Then %><input type="hidden" name="to" value="<%= H(ToIso) %>" /><% End If %>
            <% If PartnerFilter <> "" Then %><input type="hidden" name="partner" value="<%= H(PartnerFilter) %>" /><% End If %>
            <% If HoursFilter > 0 Then %><input type="hidden" name="hours" value="<%= PlainNumber(HoursFilter) %>" /><% End If %>
            <label class="muted" for="page">Страница</label>
            <input type="number" id="page" name="page" min="1" max="<%= PlainNumber(TotalPages) %>" value="<%= PlainNumber(PageNumber) %>" />
            <button type="submit">Открыть</button>
        </form>
    </div>

    <p class="muted">
        Клики пишет Hit.ashx по сигналу из footer.js, таблица — PartnerClicks
        (см. partner_clicks_table.sql). Самые свежие сверху.
    </p>

</div>
</body>
</html>
