<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Charts.aspx.vb" Inherits="ChartsPage" %>
<%@ Import Namespace="HotelsApp" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>Графики</title>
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
        h2 { font-size: 1rem; margin: 0; color: #334155; }
        .wrap { max-width: 1200px; margin: 0 auto; }
        .quick { display: flex; gap: .5rem; flex-wrap: wrap; margin-bottom: 1.25rem; }
        .quick a {
            padding: .3125rem .625rem; border: 1px solid #e2e8f0; border-radius: 999px;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .quick a:hover { border-color: #94a3b8; }
        table { width: 100%; border-collapse: collapse; background: #fff; font-size: .875rem; }
        th, td { padding: .5rem .625rem; border-bottom: 1px solid #e2e8f0; text-align: left; }
        th { background: #f1f5f9; font-size: .8125rem; color: #475569; font-weight: 600; white-space: nowrap; }
        td.num, th.num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        td.nowrap { white-space: nowrap; }
        .scroll { overflow-x: auto; border: 1px solid #e2e8f0; border-radius: .75rem; }
        .empty { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: 1.5rem; color: #64748b; }
        .error { background: #fef2f2; border: 1px solid #fecaca; border-radius: .625rem; padding: .75rem 1rem; color: #b91c1c; }
        .muted { color: #64748b; font-size: .8125rem; }

        /* График: столбики на чистом CSS, без библиотек.
           Высота — процент от самого высокого столбика, ширина — доля от двадцати четырёх.
           Зазор между соседними столбиками берём цветом фона, а не прозрачностью: так два
           соседних столбика не сливаются в один. */
        .chart { background: #fff; border: 1px solid #e2e8f0; border-radius: .75rem; padding: 1rem 1rem .5rem; }
        .chart-plot { display: flex; align-items: flex-end; gap: 2px; height: 220px; border-bottom: 1px solid #cbd5e1; }
        .chart-col { flex: 1 1 0; display: flex; flex-direction: column; justify-content: flex-end; height: 100%; }
        .chart-fill { background: #2563eb; border-radius: 4px 4px 0 0; }
        .chart-col:hover .chart-fill { background: #1d4ed8; }

        /* Наложение двух суток в одной картинке.

           Столбик становится слоёным: сзади во всю ширину — день сравнения, спереди
           поуже — основной. Именно так, а не рядом: пара столбиков на час при двадцати
           четырёх часах даёт сорок восемь полосок, и читать их уже нельзя.

           Столбик сравнения не закрашен сплошняком, а дан бледной заливкой с рамкой:
           сплошной спорил бы с основным за внимание, а разница между ними — это как раз
           то, ради чего всё и затевалось. */
        .chart-col.dual { position: relative; }
        .chart-col.dual .chart-fill { position: relative; z-index: 2; width: 52%; margin: 0 auto; }
        .chart-fill-cmp {
            position: absolute; left: 0; right: 0; bottom: 0; z-index: 1;
            background: #dbeafe; border: 1px solid #93c5fd; border-bottom: 0;
            border-radius: 4px 4px 0 0;
        }
        .chart-col.dual:hover .chart-fill-cmp { background: #bfdbfe; }
        /* Десятиминутный шаг: столбиков сто сорок четыре, и на телефоне каждый уже
           полутора пикселей. Срезать такой вдвое ради наложения нельзя — от основного
           дня осталась бы невидимая ниточка. Поэтому здесь день сравнения виден только
           там, где он ВЫШЕ: бледная шапка над сплошным столбиком. Числа обоих дней всё
           равно есть в подсказке и в таблице. */
        .chart-plot.narrow .chart-col.dual .chart-fill { width: 100%; }

        /* Пояснение к цветам — рядом с картинкой, а не в сноске: без него слоёный
           столбик читается как один с подложкой непонятно чего. */
        .chart-legend { display: flex; flex-wrap: wrap; gap: .875rem; margin: 0 0 .625rem; font-size: .8125rem; color: #475569; }
        .chart-legend span { display: flex; align-items: center; gap: .375rem; }
        .chart-legend i { width: .75rem; height: .75rem; border-radius: 3px; display: block; }
        .chart-legend i.now { background: #2563eb; }
        .chart-legend i.cmp { background: #dbeafe; border: 1px solid #93c5fd; }
        /* Второй график — другой цвет. Не для красоты: две картинки на одной странице
           про разные вещи, и одинаковый цвет подталкивал бы читать их как один ряд. */
        .chart-clicks .chart-fill { background: #0d9488; }
        .chart-clicks .chart-col:hover .chart-fill { background: #0f766e; }
        /* Подложка дня сравнения и квадратики легенды — в цвете самого графика: синяя
           подложка под зелёными столбиками читалась бы как третий ряд чисел. */
        .chart-clicks .chart-fill-cmp { background: #ccfbf1; border-color: #5eead4; }
        .chart-clicks .chart-col.dual:hover .chart-fill-cmp { background: #99f6e4; }
        .chart-clicks .chart-legend i.now { background: #0d9488; }
        .chart-clicks .chart-legend i.cmp { background: #ccfbf1; border-color: #5eead4; }
        .chart + .chart { margin-top: 1.25rem; }
        .chart-axis { display: flex; gap: 2px; margin-top: .375rem; }
        .chart-axis span { flex: 1 1 0; text-align: center; font-size: .6875rem; color: #94a3b8; font-variant-numeric: tabular-nums; }
        .chart-top { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; margin-bottom: .875rem; }
        .chart-top h2 { margin-right: .5rem; }
        .chart-btns { display: flex; gap: .375rem; flex-wrap: wrap; }
        .chart-btns.right { margin-left: auto; }
        .chart-btns a, .chart-btns span {
            padding: .25rem .625rem; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; color: #334155; text-decoration: none; font-size: .8125rem;
        }
        .chart-btns span { color: #94a3b8; }

        /* Выбор суток у сравнительного графика: поле с календарём и кнопка. Вид тот же,
           что у кнопок рядом, — иначе в одной строке стояли бы три разные рамки. */
        .chart-day-form { display: flex; gap: .375rem; align-items: center; }
        .chart-day-form input, .chart-day-form button {
            padding: .25rem .625rem; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; color: #334155; font-size: .8125rem; font-family: inherit;
        }
        .chart-day-form button { cursor: pointer; border-color: #cbd5e1; }
        details.chart-table { margin-top: .75rem; font-size: .8125rem; }
        details.chart-table summary { cursor: pointer; color: #64748b; }
        details.chart-table table { margin-top: .5rem; }
    </style>
</head>
<body>
<div class="wrap">

    <div class="quick">
        <a href="/stat">Заказы</a>
        <a href="/stat?view=logs">Логи сервера</a>
        <a href="/clicks">Клики по карточкам</a>
        <a href="/charts" style="background:#2563eb;color:#fff;border-color:#2563eb">Графики</a>
    </div>

    <h1>Графики</h1>

    <%-- Считаются АДРЕСА, а не запросы: число запросов легко накрутить с одного адреса,
         число адресов — нет. Поэтому видно не громкость одного назойливого клиента, а то,
         сколько разных клиентов приходило.

         Отбор тот же, что у таблицы "Кто ходит прямо сейчас" на /stat: только страницы
         (в адресе нет точки, то есть ни картинок, ни .aspx), без /online, без своего
         адреса. Одинаковый отбор не для красоты: иначе две сводки на соседних страницах
         спорили бы друг с другом. --%>
    <div class="chart">
        <div class="chart-top">
            <h2>Посетители по часам<% If ChartStatus <> "200" Then %>, <%= H(ChartStatusCaption()) %><% End If %></h2>

            <%-- Фильтр по коду ответа кнопками, а не списком: вариантов пять, и
                 переключаться между ними приходится часто — после каждой правки
                 блокировок смотришь то на 200, то на 403. --%>
            <span class="chart-btns">
                <% For Each choice As String In ChartStatusList() %>
                <a href="<%= StatusLink(ChoiceValue(choice)) %>"
                   style="<%= If(ChoiceValue(choice) = ChartStatus, "background:#2563eb;color:#fff;border-color:#2563eb", "") %>"><%= H(ChoiceLabel(choice)) %></a>
                <% Next %>
            </span>

            <span class="chart-btns right">
                <a href="<%= DayLink(-1) %>">&larr; день назад</a>
                <% If HasNextDay() Then %>
                <a href="<%= DayLink(1) %>">день вперёд &rarr;</a>
                <% Else %>
                <span>сегодня</span>
                <% End If %>
            </span>
        </div>

        <% If HostsStats Is Nothing OrElse HostsStats.ErrorText <> "" Then %>
        <div class="error"><%= H(If(HostsStats Is Nothing, "Свод по часам не построен.", HostsStats.ErrorText)) %></div>
        <% ElseIf HostsStats.MaxHosts = 0 Then %>
        <div class="empty">
            За <%= H(ChartDay.ToString("dd.MM.yyyy")) %> в журнале нет ни одной строки,
            прошедшей отбор. Возможно, выбран код ответа, которого в эти сутки не было.
        </div>
        <% Else %>
        <p class="muted" style="margin:0 0 .75rem">
            <%= H(ChartDay.ToString("dd.MM.yyyy")) %> МСК ·
            разных адресов за сутки: <%= N(HostsStats.TotalHosts) %> ·
            страниц: <%= N(HostsStats.TotalHits) %> ·
            самый высокий час: <%= N(HostsStats.MaxHosts) %>
        </p>

        <%-- Легенда нужна только когда сутки наложены: у одной картинки объяснять нечего. --%>
        <% If ShowCompare() Then %>
        <p class="chart-legend">
            <span><i class="now"></i><%= H(ChartDay.ToString("dd.MM")) %> — этот день</span>
            <span><i class="cmp"></i><%= H(ChartDay2.ToString("dd.MM")) %> — с чем сравниваем</span>
        </p>
        <% End If %>

        <%-- Подпись к каждому столбику — в title: это и есть всплывающая подсказка,
             одинаково работающая без единой строки скрипта. При наложении в ней оба дня:
             иначе пришлось бы наводить на два графика по очереди и держать числа в уме. --%>
        <div class="chart-plot">
            <% For Each bucket As IisHourBucket In HostsStats.Hours %>
            <div class="chart-col<%= If(ShowCompare(), " dual", "") %>" title="<%= HourLabel(bucket.Hour) %>:00 МСК — адресов: <%= N(bucket.Hosts) %>, страниц: <%= N(bucket.Hits) %><% If ShowCompare() Then %> · <%= H(ChartDay2.ToString("dd.MM")) %>: <%= N(CompareHosts(bucket.Hour)) %><% End If %>">
                <% If ShowCompare() Then %>
                <div class="chart-fill-cmp" style="height:<%= BarHeight(CompareHosts(bucket.Hour)) %>%"></div>
                <% End If %>
                <div class="chart-fill" style="height:<%= BarHeight(bucket.Hosts) %>%"></div>
            </div>
            <% Next %>
        </div>
        <div class="chart-axis">
            <% For Each bucket As IisHourBucket In HostsStats.Hours %>
            <span><%= If(ShowHourLabel(bucket.Hour), HourLabel(bucket.Hour), "") %></span>
            <% Next %>
        </div>

        <p class="muted" style="margin:.5rem 0 0">
            Высота столбика — разные адреса за час. Наведите на столбик, чтобы увидеть числа.
            Время московское. В журнале сервера оно записано в UTC и переводится при чтении.
            <%-- Про роботов надо сказать прямо: при 200 их не видно, при остальных кодах
                 видно, и это разные числа. Молчание тут путало бы сильнее лишней строки. --%>
            <% If HostsStats.CrawlersExcluded Then %>
            Боты не учитываются — и поисковые, и скриптовые: всё, что называет себя ботом,
            обходчиком или пауком, плюс curl, python-requests, headless-браузеры, Ahrefs,
            Semrush и запросы вовсе без User-Agent. Вопрос здесь — сколько пришло людей.
            Обходчик, назвавшийся обычным Chrome, по заголовку неотличим от Chrome и в это
            число всё же попадёт: против таких работают другие средства.
            <% Else %>
            Роботы учитываются наравне со всеми: при этом коде ответа важно видеть всех, в
            том числе поисковых — если мы начнём отказывать Яндексу или Google, это должно
            быть заметно сразу.
            <% End If %>
        </p>

        <%-- Таблица теми же числами: график читают глазами, а сверяют по числам. --%>
        <details class="chart-table">
            <summary>Показать числа таблицей</summary>
            <div class="scroll">
                <table>
                    <tr><th>Час (МСК)</th><th class="num">Адресов</th><th class="num">Страниц</th></tr>
                    <% For Each bucket As IisHourBucket In HostsStats.Hours %>
                    <tr>
                        <td class="nowrap"><%= HourLabel(bucket.Hour) %>:00</td>
                        <td class="num"><%= N(bucket.Hosts) %></td>
                        <td class="num"><%= N(bucket.Hits) %></td>
                    </tr>
                    <% Next %>
                </table>
            </div>
        </details>
        <% End If %>
    </div>


    <%-- Те же сутки, но другие: вторая картинка для сравнения.

         Одни сутки показывают форму дня, но не отвечают на главный вопрос — много это или
         мало. Ответ даёт только соседний день рядом, на одном экране.

         Код ответа и отбор у обеих картинок общие (ChartStatus): сравнивать можно только
         одинаково посчитанное. А вот высота столбиков считается от ОБЩЕГО максимума
         (ChartScaleMax) — иначе день с тремя посетителями нарисовался бы так же, как день
         с тремя тысячами, и сравнение врало бы. --%>
    <div class="chart">
        <div class="chart-top">
            <h2>Сутки для сравнения: <%= H(ChartDay2.ToString("dd.MM.yyyy")) %></h2>

            <%-- Выбор суток: поле с календарём для далёкой даты и стрелки для соседней.
                 Форма обычная, методом GET, без скриптов — остальные настройки едут в
                 скрытых полях, иначе выбор даты сбрасывал бы код ответа и партнёра. --%>
            <form method="get" action="/charts" class="chart-day-form">
                <input type="hidden" name="day" value="<%= DayValue(ChartDay) %>" />
                <input type="hidden" name="status" value="<%= H(ChartStatus) %>" />
                <% If ClickPartner <> "" Then %>
                <input type="hidden" name="partner" value="<%= H(ClickPartner) %>" />
                <% End If %>
                <% If ClickStepMinutes = 10 Then %>
                <input type="hidden" name="step" value="10" />
                <% End If %>
                <input type="date" name="day2" value="<%= DayValue(ChartDay2) %>"
                       max="<%= TodayValue() %>" />
                <button type="submit">Показать</button>
            </form>

            <span class="chart-btns right">
                <a href="<%= Day2Link(-1) %>">&larr; день назад</a>
                <% If HasNextDay2() Then %>
                <a href="<%= Day2Link(1) %>">день вперёд &rarr;</a>
                <% Else %>
                <span>сегодня</span>
                <% End If %>
            </span>
        </div>

        <% If HostsStats2 Is Nothing OrElse HostsStats2.ErrorText <> "" Then %>
        <div class="error"><%= H(If(HostsStats2 Is Nothing, "Свод по часам не построен.", HostsStats2.ErrorText)) %></div>
        <% ElseIf HostsStats2.MaxHosts = 0 Then %>
        <div class="empty">
            За <%= H(ChartDay2.ToString("dd.MM.yyyy")) %> в журнале нет ни одной строки,
            прошедшей отбор. Возможно, журнал за эти сутки уже удалён.
        </div>
        <% Else %>
        <p class="muted" style="margin:0 0 .75rem">
            <%= H(ChartDay2.ToString("dd.MM.yyyy")) %> МСК ·
            разных адресов за сутки: <%= N(HostsStats2.TotalHosts) %> ·
            страниц: <%= N(HostsStats2.TotalHits) %> ·
            самый высокий час: <%= N(HostsStats2.MaxHosts) %>
        </p>

        <%-- Своей картинки у этих суток нет: они нарисованы подложкой в графике выше,
             наложением. Две одинаковые картинки друг под другом сравнивать было
             неудобно — глаз не удерживает форму первой, пока смотрит на вторую. Здесь
             остались выбор дня, итоги и числа таблицей. --%>
        <p class="muted" style="margin:.5rem 0 0">
            Эти сутки показаны бледной подложкой в графике выше. Столбики обоих дней
            меряются одной меркой — самым высоким часом из двух
            (<%= N(ChartScaleMax) %>), поэтому их высоту можно сравнивать напрямую:
            вдвое выше значит вдвое больше людей.
        </p>

        <details class="chart-table">
            <summary>Показать числа таблицей</summary>
            <div class="scroll">
                <table>
                    <tr><th>Час (МСК)</th><th class="num">Адресов</th><th class="num">Страниц</th></tr>
                    <% For Each bucket As IisHourBucket In HostsStats2.Hours %>
                    <tr>
                        <td class="nowrap"><%= HourLabel(bucket.Hour) %>:00</td>
                        <td class="num"><%= N(bucket.Hosts) %></td>
                        <td class="num"><%= N(bucket.Hits) %></td>
                    </tr>
                    <% Next %>
                </table>
            </div>
        </details>
        <% End If %>
    </div>

    <%-- Второй график: клики по карточкам за те же сутки. Источник другой — таблица
         PartnerClicks в базе, а не журналы сервера, — и это как раз смысл соседства:
         сверху видно, сколько пришло людей, снизу — сколько из них ушло к партнёру.

         Сутки общие с верхним графиком и тоже по московскому времени. Два графика на
         одной странице с разными шкалами времени сравнивать было бы нельзя, а сравнение
         здесь и есть главное. clicked_at хранится в UTC (его ставит SYSUTCDATETIME), час
         сдвигает сам запрос — тем же смещением, что и верхний график. --%>
    <div class="chart chart-clicks">
        <div class="chart-top">
            <h2>Кликавшие<% If ClickStepMinutes = 10 Then %> по 10 минут<% Else %> по часам<% End If %><% If ClickPartner <> "" Then %>, <%= H(ClickPartner) %><% End If %></h2>

            <%-- Шаг. Клики — событие редкое: за час их бывает пять-десять, и часовой
                 столбик показывает только "были". А пришли они ровной струйкой или все
                 шесть в одну минуту — вопрос по существу: второе означает не интерес, а
                 чей-то перебор. На часовом шаге эта разница не видна вовсе. --%>
            <span class="chart-btns">
                <a href="<%= StepLink(60) %>"
                   style="<%= If(ClickStepMinutes = 60, "background:#0d9488;color:#fff;border-color:#0d9488", "") %>">по часам</a>
                <a href="<%= StepLink(10) %>"
                   style="<%= If(ClickStepMinutes = 10, "background:#0d9488;color:#fff;border-color:#0d9488", "") %>">по 10 минут</a>
            </span>

            <span class="chart-btns">
                <a href="<%= PartnerLink("") %>"
                   style="<%= If(ClickPartner = "", "background:#0d9488;color:#fff;border-color:#0d9488", "") %>">все партнёры</a>
                <% For Each item As ChartPartnerOption In ClickPartners %>
                <a href="<%= PartnerLink(item.Value) %>"
                   style="<%= If(item.Value = ClickPartner, "background:#0d9488;color:#fff;border-color:#0d9488", "") %>"><%= H(item.Label) %> (<%= N(item.Count) %>)</a>
                <% Next %>
            </span>
        </div>

        <% If ClickError <> "" Then %>
        <div class="error"><%= H(ClickError) %></div>
        <% ElseIf ClickMax = 0 AndAlso Not ShowClickCompare() Then %>
        <div class="empty">
            За <%= H(ChartDay.ToString("dd.MM.yyyy")) %> кликов нет.
            <% If ClickPartner <> "" Then %>
            Возможно, у этого партнёра в эти сутки не кликали — посмотрите «все партнёры».
            <% End If %>
        </div>
        <% Else %>
        <p class="muted" style="margin:0 0 .75rem">
            <%= H(ChartDay.ToString("dd.MM.yyyy")) %> МСК ·
            разных адресов за сутки: <%= N(ClickTotalHosts) %> ·
            кликов: <%= N(ClickTotal) %> ·
            самый высокий промежуток: <%= N(ClickMax) %> адресов
        </p>

        <%-- Сутки для сравнения те же, что у верхнего графика (?day2=), и выбираются
             там же: отдельный выбор дня у каждой картинки заставлял бы держать в голове
             две разные даты сравнения. --%>
        <% If ShowClickCompare() Then %>
        <p class="muted" style="margin:0 0 .75rem">
            <%= H(ChartDay2.ToString("dd.MM.yyyy")) %> МСК (подложка) ·
            разных адресов за сутки: <%= N(ClickTotalHosts2) %> ·
            кликов: <%= N(ClickTotal2) %> ·
            самый высокий промежуток: <%= N(ClickMax2) %> адресов
        </p>

        <p class="chart-legend">
            <span><i class="now"></i><%= H(ChartDay.ToString("dd.MM")) %> — этот день</span>
            <span><i class="cmp"></i><%= H(ChartDay2.ToString("dd.MM")) %> — с чем сравниваем</span>
        </p>
        <% End If %>

        <%-- При десятиминутном шаге столбиков 144, и зазор между ними убираем: на такой
             ширине он съедал бы сам столбик. --%>
        <div class="chart-plot<% If ClickStepMinutes = 10 Then %> narrow<% End If %>"<% If ClickStepMinutes = 10 Then %> style="gap:1px"<% End If %>>
            <% For index As Integer = 0 To ClickBuckets.Length - 1 %>
            <div class="chart-col<%= If(ShowClickCompare(), " dual", "") %>" title="<%= BucketRange(index) %> МСК — адресов: <%= N(ClickHostBuckets(index)) %>, кликов: <%= N(ClickBuckets(index)) %><% If ShowClickCompare() Then %> · <%= H(ChartDay2.ToString("dd.MM")) %>: <%= N(CompareClickHosts(index)) %><% End If %>">
                <% If ShowClickCompare() Then %>
                <div class="chart-fill-cmp" style="height:<%= ClickBarHeight(CompareClickHosts(index)) %>%"></div>
                <% End If %>
                <div class="chart-fill" style="height:<%= ClickBarHeight(ClickHostBuckets(index)) %>%"></div>
            </div>
            <% Next %>
        </div>
        <div class="chart-axis"<% If ClickStepMinutes = 10 Then %> style="gap:1px"<% End If %>>
            <% For index As Integer = 0 To ClickBuckets.Length - 1 %>
            <span><%= If(ShowBucketLabel(index), BucketLabel(index), "") %></span>
            <% Next %>
        </div>

        <p class="muted" style="margin:.5rem 0 0">
            Высота столбика — РАЗНЫЕ АДРЕСА, кликавшие в этом промежутке, а не число кликов.
            Так же, как на верхнем графике: только при одной мерке две картинки можно
            сравнивать. К тому же десять кликов одного человека — это один
            заинтересованный, а не десять. Само число кликов видно в подсказке и в таблице.
            Время московское, как и у верхнего графика, чтобы часы совпадали.
            <% If ShowClickCompare() Then %>
            Столбики обоих дней меряются одной меркой — самым высоким промежутком из двух
            (<%= N(ClickScaleMax) %> адресов), поэтому их высоту можно сравнивать напрямую.
            <% End If %>
            Подробности по каждому клику — на странице <a href="/clicks">Клики по карточкам</a>.
        </p>

        <details class="chart-table">
            <summary>Показать числа таблицей</summary>
            <div class="scroll">
                <table>
                    <tr>
                        <th>Промежуток (МСК)</th>
                        <th class="num">Адресов</th>
                        <th class="num">Кликов</th>
                        <% If ShowClickCompare() Then %>
                        <th class="num"><%= H(ChartDay2.ToString("dd.MM")) %>: адресов</th>
                        <th class="num"><%= H(ChartDay2.ToString("dd.MM")) %>: кликов</th>
                        <% End If %>
                    </tr>
                    <%-- В таблице показываем только непустые промежутки: при шаге в десять
                         минут сто сорок четыре строки, из которых сто сорок нулевых, читать
                         невозможно. На графике нули нужны — там это форма дня. --%>
                    <% For index As Integer = 0 To ClickBuckets.Length - 1 %>
                    <% If ShowBucketRow(index) Then %>
                    <tr>
                        <td class="nowrap"><%= BucketRange(index) %></td>
                        <td class="num"><%= N(ClickHostBuckets(index)) %></td>
                        <td class="num"><%= N(ClickBuckets(index)) %></td>
                        <% If ShowClickCompare() Then %>
                        <td class="num"><%= N(CompareClickHosts(index)) %></td>
                        <td class="num"><%= N(CompareClickCount(index)) %></td>
                        <% End If %>
                    </tr>
                    <% End If %>
                    <% Next %>
                </table>
            </div>
        </details>
        <% End If %>
    </div>

</div>
</body>
</html>
