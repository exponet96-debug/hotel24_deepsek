<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Metro.aspx.vb" Inherits="MetroCatalog" %>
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
        .streets-toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: .75rem; margin-bottom: 1rem; }
        .streets-search { display: flex; flex: 1 1 260px; max-width: 360px; }
        .streets-search input[type="text"] {
            flex: 1 1 auto; min-width: 0; border: 1px solid #e2e8f0; border-radius: .5rem 0 0 .5rem;
            padding: .5rem .75rem; font-size: .875rem; color: #334155;
        }
        .streets-search button {
            border: 1px solid #e2e8f0; border-left: none; border-radius: 0 .5rem .5rem 0;
            background: #f8fafc; padding: .5rem .875rem; font-size: .875rem; color: #334155; cursor: pointer;
        }
        .streets-sort { display: flex; align-items: center; gap: .5rem; margin-left: auto; font-size: .8125rem; color: #64748b; }
        .streets-sort a { color: #334155; text-decoration: none; font-weight: 600; }
        .streets-sort a.is-active { color: #2563eb; }
        .streets-count { margin-bottom: .75rem; font-size: .8125rem; color: #64748b; }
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
        .metro-line-dot { width: .625rem; height: .625rem; border-radius: 50%; flex: none; background: #94a3b8; }
        .streets-districts { display: flex; flex-direction: column; gap: .125rem; max-height: 480px; overflow-y: auto; }
        .district-link {
            display: flex; align-items: center; gap: .5rem; padding: .5rem .625rem; border-radius: .5rem;
            font-size: .8125rem; color: #334155; text-decoration: none;
        }
        .district-link:hover { background: #f1f5f9; }
        .district-link.is-active { background: #2563eb; color: #fff; }
        .district-link.is-active .metro-line-dot { outline: 2px solid #fff; outline-offset: 1px; }
        .district-clear { display: inline-block; margin-top: .5rem; font-size: .8125rem; color: #64748b; text-decoration: underline; }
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

    <div class="mobile-topbar">
        <span class="mobile-topbar-title"><%= GetPageTitle() %></span>
        <button type="button" class="btn-open-filters" onclick="openFiltersModal()">☰ Ветки</button>
    </div>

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
        <h1>Метро</h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>

        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <%-- Карта города — та же, что на лендинге города, и кнопка с тем же id: его ищет
             map-fullscreen-claude.js. Карточек выдачи здесь нет, поэтому карта открывается по
             городу из #mapTempData внизу страницы, а метки гостиниц она догружает по видимой
             части — тем же запросом, что при перемещении карты на лендинге. --%>
        <button type="button" class="show-map-btn" id="showmap">🗺 Показать на карте</button>

        <div id="modalBackdrop" class="modal-backdrop" onclick="closeFiltersModal()"></div>

        <div class="page-layout">
            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Ветки</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>

                <% If AvailableLines.Count > 0 Then %>
                <div class="filter-group">
                    <label>Ветка</label>
                    <div class="streets-districts">
                        <% For Each line In AvailableLines %>
                        <a class="district-link<%= If(SelectedLineId = line.LineId, " is-active", "") %>"
                           href="<%= LineOptionUrl(line.LineId) %>">
                            <% If Not String.IsNullOrEmpty(line.LineCss) Then %>
                            <span class="metro-line-dot" style="background: <%= H(line.LineCss) %>;"></span>
                            <% End If %>
                            <%= H(line.LineName) %>
                        </a>
                        <% Next %>
                    </div>
                    <% If SelectedLineId > 0 Then %>
                    <a class="district-clear" href="<%= ClearLineUrl() %>">Сбросить ветку</a>
                    <% End If %>
                </div>
                <% Else %>
                <p class="subtitle">Ветки не определены.</p>
                <% End If %>
            </aside>

            <main class="content">

        <div class="streets-toolbar">
            <form method="get" action="<%= H(CanonicalPath()) %>" class="streets-search">
                <input type="hidden" name="sort" value="<%= QH("sort", "name") %>" />
                <input type="hidden" name="vetka_id" value="<%= QH("vetka_id") %>" />
                <input type="text" name="q" value="<%= QH("q") %>" placeholder="Название станции" autocomplete="off" />
                <button type="submit">Найти</button>
            </form>

            <div class="streets-sort">
                <span>Сортировка:</span>
                <a rel="nofollow" class="<%= If(CurrentSortKey() = "name", "is-active", "") %>" href="<%= SortOptionUrl("name") %>">А-Я</a>
                <a rel="nofollow" class="<%= If(CurrentSortKey() = "name_desc", "is-active", "") %>" href="<%= SortOptionUrl("name_desc") %>">Я-А</a>
            </div>
        </div>

        <% If TotalCount > 0 Then %>
        <p class="streets-count">Найдено станций: <%= TotalCount %></p>
        <% End If %>

        <% If Stations.Count = 0 Then %>
        <div class="empty">
            <% If String.IsNullOrEmpty(Q("q")) Then %>
                Станции метро не найдены.
            <% Else %>
                По запросу «<%= H(Q("q")) %>» ничего не найдено.
            <% End If %>
        </div>
        <% Else %>
        <div class="streets-grid">
            <% For Each station In Stations %>
            <a class="street-chip" href="<%= MetroHref(station) %>">
                <% If Not String.IsNullOrEmpty(station.LineCss) Then %>
                <span class="metro-line-dot" style="background: <%= H(station.LineCss) %>;"></span>
                <% End If %>
                <%= H(station.StationName) %>
            </a>
            <% Next %>
        </div>
        <% End If %>

        <% If TotalPagesCount > 1 Then %>
        <div class="pager">
            <% If HasPrevPage Then %>
                <a class="page-btn page-nav" href="<%= PrevPageUrl %>">‹ Назад</a>
            <% Else %>
                <span class="page-btn page-nav disabled">‹ Назад</span>
            <% End If %>

            <span class="pager-info">Страница <%= CurrentPageNumber %> из <%= TotalPagesCount %></span>

            <% If HasNextPage Then %>
                <a class="page-btn page-nav" href="<%= NextPageUrl %>">Вперёд ›</a>
            <% Else %>
                <span class="page-btn page-nav disabled">Вперёд ›</span>
            <% End If %>
        </div>
        <% End If %>

            </main>
        </div>

        <script type="text/javascript">
            function openFiltersModal() {
                document.getElementById('filtersPanel').classList.add('open');
                document.getElementById('modalBackdrop').classList.add('open');
                document.body.style.overflow = 'hidden';
            }
            function closeFiltersModal() {
                document.getElementById('filtersPanel').classList.remove('open');
                document.getElementById('modalBackdrop').classList.remove('open');
                document.body.style.overflow = '';
            }
</script>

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
