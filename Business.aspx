<%@ Page Title="" Language="VB" AutoEventWireup="false" EnableViewState="false" EnableEventValidation="false" CodeFile="Business.aspx.vb" Inherits="BusinessPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= H(GetPageTitle()) %><%= H(TitleTail()) %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <%-- Пока статьи нет — noindex. Заглушку индексировать нечего, а сама она от прихода
         робота и не заполнится: текст просит скрипт, а робот скриптов не выполняет.
         Статья пишется по заходу человека, и тогда же о странице узнают IndexNow и карта
         сайта — робот придёт уже на готовое, и здесь будет index, follow. --%>
    <% If GuideReady Then %>
    <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1" />
    <% Else %>
    <meta name="robots" content="noindex, follow" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <%-- Разметка для машин — поисковикам и ИИ-помощникам. Собирается из справочника, а не
         из текста статьи: см. JsonLd в Business.aspx.vb. Экранировать её нельзя — это
         готовый JSON, и сериализатор уже позаботился о кавычках. --%>
    <script type="application/ld+json"><%= JsonLd() %></script>
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        /* Стили только этой страницы — как у остальных текстовых страниц (About.aspx). */
        .guide { max-width: 44rem; margin: 0 auto; padding: .5rem 0 2rem; color: #334155; }
        .guide h1 { margin-bottom: .5rem; }
        .guide-lead { font-size: 1.0625rem; color: #1e293b; line-height: 1.6; }

        /* Разметку статьи собирает BusinessGuide.Render, и теги в ней ровно эти:
           h2, h3, p, ul, li, b. Маркеры списков задаём явно: site.css собран Tailwind,
           его preflight сносит list-style, и пункты читались бы сплошными абзацами. */
        .guide-body h2 {
            margin: 2rem 0 .75rem; padding-top: 1.25rem; border-top: 1px solid #e2e8f0;
            font-size: 1.375rem; line-height: 1.3; color: #0f172a;
        }
        .guide-body h3 { margin: 1.25rem 0 .5rem; font-size: 1.0625rem; color: #0f172a; }
        .guide-body p { margin-bottom: .875rem; line-height: 1.65; }
        .guide-body ul { margin: 0 0 1rem; padding-left: 1.25rem; line-height: 1.65; list-style: disc outside; }
        .guide-body li { margin-bottom: .4375rem; }
        .guide-body b { color: #0f172a; }

        /* Заглушка на время, пока статью пишет модель: серые полосы вместо строк.
           Кости разной длины — ровные одинаковые полосы читаются как сломанная вёрстка,
           а не как текст, который вот-вот появится. */
        .guide-skeleton { margin: 1.5rem 0; }
        .guide-skeleton-line {
            height: .75rem; margin-bottom: .625rem; border-radius: .25rem;
            background: linear-gradient(90deg, #eef2f7 25%, #e2e8f0 37%, #eef2f7 63%);
            background-size: 400% 100%;
            animation: guide-shimmer 1.4s ease infinite;
        }
        .guide-skeleton-line.is-head { height: 1.125rem; width: 55%; margin: 1.5rem 0 1rem; }
        .guide-skeleton-line.is-short { width: 72%; }
        @keyframes guide-shimmer {
            0% { background-position: 100% 50%; }
            100% { background-position: 0 50%; }
        }
        @media (prefers-reduced-motion: reduce) {
            .guide-skeleton-line { animation: none; }
        }
        .guide-wait { font-size: .875rem; color: #64748b; }

        /* Площадки города из справочника: список со ссылками и кнопка карты. Стиль
           кнопки .show-map-btn общий, он в footer.css — здесь его повторять не нужно.
           list-style задан явно: preflight у Tailwind в site.css снимает маркеры у всех
           списков, и без этой строки перечень читался бы сплошняком. */
        .guide-venues { margin: 1.5rem 0; }
        .guide-venues h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .guide-venues p { margin-bottom: .75rem; line-height: 1.6; }
        .guide-venue-list { margin: 0 0 1rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .guide-venue-list a { color: #2563eb; }

        /* Ссылка на соседний гид этого же города. Выводится, только когда у того есть
           текст, — см. BusinessGuideReady/WeekendGuideReady в code-behind. */
        .guide-cross {
            margin: 1.5rem 0 0; border-left: 3px solid #cbd5e1; padding: .125rem 0 .125rem .75rem;
            font-size: .9375rem; line-height: 1.6;
        }
        .guide-cross a { color: #2563eb; }

        .guide-cta {
            margin: 2rem 0 0; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc; padding: 1rem;
        }
        .guide-cta h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .guide-cta p { margin-bottom: .75rem; line-height: 1.6; }
        .guide-cta ul { margin: 0 0 .75rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .guide-cta a { color: #2563eb; }
    </style>
    <link rel="stylesheet" href="/search-form.css?v=<%= HotelsFormat.AssetVersion("~/search-form.css") %>" />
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
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <div class="container">
        <%-- Форма поиска стоит выше текста, как и на каталогах: человек приходит сюда за
             списком площадок, но жильё ему нужно на даты мероприятия. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="guide">
            <h1><%= H(GetPageTitle()) %></h1>
            <p class="guide-lead">
                Экспоцентры, конгресс-холлы, технопарки и арены, где проходят промышленные
                и отраслевые выставки, технологические форумы и крупные B2B-конференции:
                что за площадка, какие мероприятия на ней бывают и где рядом остановиться —
                всё про <%= H(ResolvedCityName) %>.
            </p>

            <%-- Текст статьи.

                 Первый заход: в базе ещё ничего нет, и сервер отдаёт заглушку — статью
                 просит скрипт у ручки /businessguide.ashx, она идёт к модели несколько
                 секунд (см. BusinessGuide).

                 Все следующие заходы: статья уже написана и лежит в базе, сервер кладёт
                 её прямо в разметку, и ни скрипт, ни ручка не нужны вовсе. Этим же
                 вариантом страницу видят поисковые обходчики. --%>
            <% If GuideReady Then %>
            <div class="guide-body"><%= GuideHtml %></div>
            <% Else %>
            <div class="guide-body" id="guideBody">
                <div class="guide-skeleton" id="guideSkeleton" aria-hidden="true">
                    <div class="guide-skeleton-line is-head"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line is-short"></div>
                    <div class="guide-skeleton-line is-head"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line is-short"></div>
                </div>
                <p class="guide-wait" id="guideWait" role="status">
                    Собираем список площадок — это занимает несколько секунд…
                </p>
            </div>
            <script>
                (function () {
                    var box = document.getElementById('guideBody');
                    var wait = document.getElementById('guideWait');
                    var skeleton = document.getElementById('guideSkeleton');

                    if (!box) { return; }

                    function fail() {
                        if (skeleton) { skeleton.remove(); }
                        if (wait) {
                            wait.textContent = 'Список пока не готов — загляните чуть позже.';
                        }
                    }

                    // Адрес строчными буквами: правило Lowercase_urls в web.config отдаёт
                    // на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
                    fetch('/businessguide.ashx?c=<%= ResolvedCityId %>', { credentials: 'same-origin' })
                        .then(function (r) {
                            // 204 — «пока показывать нечего»: модель не ответила или
                            // упёрлись в суточный потолок статей.
                            if (r.status !== 200) { return ''; }
                            return r.text();
                        })
                        .then(function (html) {
                            if (!html) { fail(); return; }
                            box.innerHTML = html;
                        })
                        .catch(fail);
                })();
            </script>
            <% End If %>

            <%-- Соседний гид этого же города. Ставится, только когда текст у него уже
                 есть: вести на пустую заглушку незачем, она и сама отдаёт noindex. --%>
            <% If WeekendGuideReady Then %>
            <p class="guide-cross">
                Останется свободный день? <a href="<%= H(WeekendPath()) %>">Чем заняться
                в выходные <%= H(CityInPrepositional()) %></a> — план на три дня: кофе,
                смотровые и места с характером.
            </p>
            <% End If %>
            <% If HostelsGuideReady Then %>
            <p class="guide-cross">
                Ищете подешевле? <a href="<%= H(HostelsPath()) %>">Хостелы
                <%= H(CityInPrepositional()) %></a> — цены на койко-место, районы, форматы
                и что входит в стоимость.
            </p>
            <% End If %>

            <%-- Площадки, названные в статье, — списком со ссылками и кнопкой карты.
                 Пересечение двух источников: статья говорит, какие площадки деловые, а
                 справочник экспоцентров даёт на них настоящие координаты и свою страницу.
                 Один справочник брать нельзя — в нём вместе с «Крокус Экспо» лежат
                 художественные галереи, которых на этой странице быть не должно (см.
                 MentionedVenues в Business.aspx.vb). --%>
            <% If CityVenues.Count > 0 Then %>
            <div class="guide-venues">
                <h2>Эти площадки на карте</h2>
                <p>
                    Площадки из статьи, о которых у нас есть своя страница: там карта,
                    адрес и гостиницы вокруг.
                </p>
                <ul class="guide-venue-list">
                    <% For Each venue As HotelsDb.ExpoCenterListItem In CityVenues %>
                    <%-- Имя локальной переменной НЕ должно повторять имя функции VenueHref:
                         регистр для VB значения не имеет, локальная затенила бы функцию, и
                         «VenueHref(venue)» читалось бы как символ строки по номеру. Так и
                         случилось: BC30311, «невозможно преобразовать ExpoCenterListItem в
                         Integer». --%>
                    <% Dim venuePath As String = VenueHref(venue) %>
                    <li>
                        <% If venuePath.Length > 0 Then %>
                        <a href="<%= H(venuePath) %>"><%= H(venue.ExpoCenterName) %></a>
                        <% Else %>
                        <%= H(venue.ExpoCenterName) %>
                        <% End If %>
                    </li>
                    <% Next %>
                </ul>
                <%-- Кнопка и её id — те же, что на каталогах: их ищет
                     map-fullscreen-claude.js. Карточек выдачи здесь нет, поэтому карта
                     открывается по городу из #mapTempData внизу страницы и догружает метки
                     гостиниц по видимой части. --%>
                <button type="button" class="show-map-btn" id="showmap">🗺 Показать на карте</button>
            </div>
            <% End If %>

            <div class="guide-cta">
                <h2>Где остановиться</h2>
                <p>
                    В деловой поездке дорога до площадки важнее вида из окна: на выставку
                    приходят к открытию, а вечером возвращаются уставшими. Смотрите жильё
                    рядом с самой площадкой или у ближайшей к ней станции.
                </p>
                <%-- Ссылки на разделы каталога выводятся только для тех, что у города есть:
                     метро есть далеко не везде, и ссылка на пустой каталог хуже, чем её
                     отсутствие (список разделов — HotelsDb.GetAvailableCatalogsForCity). --%>
                <% Dim metroPath As String = CatalogPath("metro") %>
                <% Dim areaPath As String = CatalogPath("area") %>
                <% Dim streetPath As String = CatalogPath("street") %>
                <ul>
                    <li><a href="<%= H(CityPath()) %>">Гостиницы города <%= H(ResolvedCityName) %></a> — вся подборка с ценами и отзывами.</li>
                    <% If metroPath.Length > 0 Then %>
                    <li><a href="<%= H(metroPath) %>">Поиск по станциям метро</a> — когда до площадки удобнее добираться подземкой.</li>
                    <% End If %>
                    <% If areaPath.Length > 0 Then %>
                    <li><a href="<%= H(areaPath) %>">Поиск по районам</a> — если выставочный комплекс стоит за пределами центра.</li>
                    <% End If %>
                    <% If streetPath.Length > 0 Then %>
                    <li><a href="<%= H(streetPath) %>">Поиск по улицам</a> — если адрес площадки уже известен.</li>
                    <% End If %>
                </ul>
                <p>
                    Или просто укажите даты в форме поиска вверху страницы — она уже настроена
                    на центр города.
                </p>
            </div>
        </div>

        <%-- Виджет Яндекс.Путешествий: топ гостиниц города по дешёвым ценам, партнёрская
         метка наша (affiliateClid 2767478). geoId у каждого города свой — его даёт
         CityGeoId (см. Business.aspx.vb); номера нет — блока нет вовсе.
         Скрипт грузится асинхронно и сам сообщает о готовности событием
         YaTravelAffiliateLoaded, поэтому порядок вставки не важен. --%>
    <% If CityGeoId() <> "" Then %>
    <section class="trip-widget-section" style="margin: 2rem 0 0;">
        <h2 style="font-size: 1.25rem; margin-bottom: .75rem;">Гостиницы <%= H(ResolvedCityNamePred) %> по дешёвым ценам</h2>
        <div id="travelWidget"></div>
    </section>
    <script async src="https://aflt.travel.yandex.ru/widgets/api.js" type="text/javascript"></script>
    <script type="text/javascript">
        (function (w) {
            function start() {
                w.removeEventListener('YaTravelAffiliateLoaded', start);
                w.YaTravelAffiliate.createWidget({
                    "type": "topHotels",
                    "containerId": "travelWidget",
                    "widgetParams": {
                        "geoId": <%= CityGeoId() %>,
                        "sorting": "cheap",
                        "affiliateClid": "2767478",
                        "erid": "MvGzQC9JbZnS6fV7E3QFcH6P"
                    },
                    "urlParams": {
                        "origin": "https://travel.yandex.ru/",
                        "partner": "distribution",
                        "params": {
                            "affiliate_clid": "2767478",
                            "affiliate_vid": "top",
                            "service": "topHotels",
                            "utm_source": "distribution",
                            "utm_medium": "cpa"
                        }
                    },
                    "theme": "light"
                });
            }

            w.YaTravelAffiliate
                ? start()
                : w.addEventListener('YaTravelAffiliateLoaded', start);
        })(window);
    </script>
    <% End If %>

    <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <% If ResolvedCityId > 0 Then %>
    <%-- Настройки полноэкранной карты (window.temp) — тем же способом и под тем же
         идентификатором, что на лендинге города и на каталогах: скрипт карты читает этот
         атрибут сам. --%>
    <div id="mapTempData" data-temp="<%= H(HotelsFormat.CityMapTempJson(ResolvedCityId, ResolvedCountryId, ResolvedCityName, ResolvedCityLat, ResolvedCityLng)) %>" style="display: none" aria-hidden="true"></div>
    <%-- Сам скрипт карты — самый большой на сайте, и странице на загрузке он не нужен
         вовсе: грузим его в простое после load, а если человек нажал раньше — немедленно,
         перехватив pointerdown на фазе погружения (обработчик самого скрипта к этому
         моменту ещё не навешен, и первый клик иначе пропал бы). Тот же приём, что на
         лендинге города и каталогах. --%>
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
