<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Streets.aspx.vb" Inherits="StreetsCatalog" %>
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
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        .streets-toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: .75rem; margin-bottom: 1rem; }
        .streets-search { position: relative; display: flex; flex: 1 1 260px; max-width: 360px; }
        .streets-search input[type="text"] {
            flex: 1 1 auto; min-width: 0; border: 1px solid #e2e8f0; border-radius: .5rem 0 0 .5rem;
            padding: .5rem .75rem; font-size: .875rem; color: #334155;
        }
        .streets-search button {
            border: 1px solid #e2e8f0; border-left: none; border-radius: 0 .5rem .5rem 0;
            background: #f8fafc; padding: .5rem .875rem; font-size: .875rem; color: #334155; cursor: pointer;
        }
        .streets-suggest-popup {
            display: none; position: absolute; top: calc(100% + .25rem); left: 0; right: 0; z-index: 20;
            max-height: 320px; overflow-y: auto; border: 1px solid #e2e8f0; border-radius: .5rem;
            background: #fff; box-shadow: 0 8px 24px rgba(15, 23, 42, .12);
        }
        .streets-suggest-popup.open { display: block; }
        .streets-suggest-item { padding: .5rem .75rem; font-size: .875rem; color: #334155; cursor: pointer; }
        .streets-suggest-item:hover, .streets-suggest-item.is-active { background: #f1f5f9; }
        .streets-suggest-empty { padding: .5rem .75rem; font-size: .8125rem; color: #94a3b8; }
        .streets-sort { display: flex; align-items: center; gap: .5rem; margin-left: auto; font-size: .8125rem; color: #64748b; }
        .streets-sort a { color: #334155; text-decoration: none; font-weight: 600; }
        .streets-sort a.is-active { color: #2563eb; }
        .streets-alphabet { display: flex; flex-wrap: wrap; gap: .25rem; margin-bottom: 1rem; }
        .streets-alphabet a, .streets-alphabet span {
            display: inline-flex; align-items: center; justify-content: center; min-width: 1.75rem; height: 1.75rem;
            border-radius: .375rem; font-size: .8125rem; text-decoration: none;
        }
        .streets-alphabet a { color: #334155; background: #f8fafc; border: 1px solid #e2e8f0; }
        .streets-alphabet a:hover { border-color: #94a3b8; }
        .streets-alphabet a.is-active { background: #2563eb; border-color: #2563eb; color: #fff; }
        .streets-alphabet span.is-disabled { color: #cbd5e1; }
        .streets-alphabet .letter-clear { color: #64748b; text-decoration: underline; margin-left: .25rem; }
        .streets-count { margin-bottom: .75rem; font-size: .8125rem; color: #64748b; }
        .streets-grid {
            display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: .5rem;
            margin-bottom: 1.5rem;
        }
        .street-chip {
            display: block; border: 1px solid #e2e8f0; border-radius: .5rem; padding: .625rem .875rem;
            font-size: .875rem; color: #334155; text-decoration: none; background: #fff;
        }
        .street-chip:hover { border-color: #94a3b8; background: #f8fafc; }
        .street-chip-district { display: block; margin-top: .125rem; font-size: .75rem; color: #94a3b8; }
        .streets-districts { display: flex; flex-direction: column; gap: .125rem; max-height: 480px; overflow-y: auto; }
        .district-link {
            display: block; padding: .5rem .625rem; border-radius: .5rem; font-size: .8125rem;
            color: #334155; text-decoration: none;
        }
        .district-link:hover { background: #f1f5f9; }
        .district-link.is-active { background: #2563eb; color: #fff; }
        .district-clear { display: inline-block; margin-top: .5rem; font-size: .8125rem; color: #64748b; text-decoration: underline; }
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

    <div class="mobile-topbar">
        <span class="mobile-topbar-title"><%= GetPageTitle() %></span>
        <button type="button" class="btn-open-filters" onclick="openFiltersModal()">☰ Районы</button>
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
        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <%-- Карта города — та же, что на лендинге города, и кнопка с тем же id: его ищет
             map-fullscreen-claude.js. Карточек выдачи здесь нет, поэтому карта открывается по
             городу из #mapTempData внизу страницы, а метки гостиниц она догружает по видимой
             части — тем же запросом, что при перемещении карты на лендинге. --%>
        <button type="button" class="show-map-btn" id="showmap">🗺 Показать на карте</button>

        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>

        <div id="modalBackdrop" class="modal-backdrop" onclick="closeFiltersModal()"></div>

        <div class="page-layout">
            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Районы</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>

                <% If AvailableDistricts.Count > 0 Then %>
                <div class="filter-group">
                    <label>Район</label>
                    <div class="streets-districts">
                        <% For Each districtName As String In AvailableDistricts %>
                        <a rel="nofollow" class="district-link<%= If(String.Equals(CurrentDistrict(), districtName, StringComparison.OrdinalIgnoreCase), " is-active", "") %>"
                           href="<%= DistrictOptionUrl(districtName) %>"><%= H(districtName) %></a>
                        <% Next %>
                    </div>
                    <% If Not String.IsNullOrEmpty(CurrentDistrict()) Then %>
                    <a class="district-clear" href="<%= ClearDistrictUrl() %>">Сбросить район</a>
                    <% End If %>
                </div>
                <% Else %>
                <p class="subtitle">Районы не определены.</p>
                <% End If %>
            </aside>

            <main class="content">

        <div class="streets-toolbar">
            <form method="get" action="<%= H(CanonicalPath()) %>" class="streets-search">
                <input type="hidden" name="sort" value="<%= QH("sort", "name") %>" />
                <input type="hidden" name="letter" id="streetLetterInput" value="<%= QH("letter") %>" />
                <input type="text" name="q" id="streetSearchInput" value="<%= QH("q") %>" placeholder="Название улицы" autocomplete="off" />
                <button type="submit">Найти</button>
                <div class="streets-suggest-popup" id="streetSuggestPopup"></div>
            </form>

            <div class="streets-sort">
                <span>Сортировка:</span>
                <a rel="nofollow" class="<%= If(CurrentSortKey() = "name", "is-active", "") %>" href="<%= SortOptionUrl("name") %>">А-Я</a>
                <a rel="nofollow" class="<%= If(CurrentSortKey() = "name_desc", "is-active", "") %>" href="<%= SortOptionUrl("name_desc") %>">Я-А</a>
            </div>
        </div>

        <div class="streets-alphabet">
            <% For Each letter As String In RussianAlphabet %>
                <% If IsLetterAvailable(letter) Then %>
                <a rel="nofollow" class="<%= If(CurrentLetter() = letter, "is-active", "") %>" href="<%= LetterOptionUrl(letter) %>"><%= letter %></a>
                <% Else %>
                <span class="is-disabled"><%= letter %></span>
                <% End If %>
            <% Next %>
            <% If Not String.IsNullOrEmpty(CurrentLetter()) Then %>
            <a class="letter-clear" href="<%= ClearLetterUrl() %>">Сбросить</a>
            <% End If %>
        </div>

        <% If TotalCount > 0 Then %>
        <p class="streets-count">Найдено улиц: <%= TotalCount %></p>
        <% End If %>

        <% If Streets.Count = 0 Then %>
        <div class="empty">
            <% If String.IsNullOrEmpty(Q("q")) Then %>
                Улицы не найдены.
            <% Else %>
                По запросу «<%= H(Q("q")) %>» ничего не найдено.
            <% End If %>
        </div>
        <% Else %>
        <div class="streets-grid">
            <% For Each street In Streets %>
            <a class="street-chip" href="<%= StreetHref(street) %>">
                <%= H(street.StreetName) %>
                <% If Not String.IsNullOrEmpty(street.District) Then %>
                <span class="street-chip-district"><%= H(street.District) %></span>
                <% End If %>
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

            (function () {
                var cityBasePath = <%= HttpUtility.JavaScriptStringEncode(CanonicalPath(), true) %>;
                var cityId = <%= ResolvedCityId %>;

                var input = document.getElementById('streetSearchInput');
                var popup = document.getElementById('streetSuggestPopup');
                var letterInput = document.getElementById('streetLetterInput');
                var timer = null;
                var xhr = null;
                var items = [];
                var activeIndex = -1;

                function escapeHtml(text) {
                    var div = document.createElement('div');
                    div.textContent = text || '';
                    return div.innerHTML;
                }

                function hideSuggest() {
                    popup.classList.remove('open');
                    popup.innerHTML = '';
                    items = [];
                    activeIndex = -1;
                }

                function renderSuggest(data) {
                    items = data || [];
                    activeIndex = -1;
                    popup.innerHTML = '';

                    if (items.length === 0) {
                        var empty = document.createElement('div');
                        empty.className = 'streets-suggest-empty';
                        empty.textContent = 'Ничего не найдено';
                        popup.appendChild(empty);
                        popup.classList.add('open');
                        return;
                    }

                    items.forEach(function (item, index) {
                        var row = document.createElement('div');
                        row.className = 'streets-suggest-item';
                        row.textContent = item.name;
                        row.onmousedown = function (e) {
                            e.preventDefault();
                            pick(index);
                        };
                        popup.appendChild(row);
                    });

                    popup.classList.add('open');
                }

                function pick(index) {
                    var item = items[index];
                    if (!item) { return; }

                    window.location.href = cityBasePath + '/' + encodeURIComponent(item.street_url) + '/' + item.street_id;
                }

                function fetchSuggest(query) {
                    if (xhr) { xhr.abort(); }
                    xhr = new XMLHttpRequest();
                    xhr.open('GET', '/StreetSuggest.ashx?s_city=' + cityId + '&q=' + encodeURIComponent(query), true);
                    xhr.onload = function () {
                        if (xhr.status !== 200) { hideSuggest(); return; }
                        var data = [];
                        try { data = JSON.parse(xhr.responseText); } catch (e) { data = []; }
                        renderSuggest(data);
                    };
                    xhr.onerror = function () { hideSuggest(); };
                    xhr.send();
                }

                input.addEventListener('input', function () {

                    letterInput.value = '';

                    var query = input.value.trim();
                    if (timer) { clearTimeout(timer); }
                    if (query.length < 2) { hideSuggest(); return; }
                    timer = setTimeout(function () { fetchSuggest(query); }, 250);
                });

                input.addEventListener('keydown', function (e) {
                    if (!popup.classList.contains('open')) { return; }
                    var rows = popup.querySelectorAll('.streets-suggest-item');
                    if (e.key === 'ArrowDown') {
                        e.preventDefault();
                        activeIndex = Math.min(activeIndex + 1, rows.length - 1);
                    } else if (e.key === 'ArrowUp') {
                        e.preventDefault();
                        activeIndex = Math.max(activeIndex - 1, 0);
                    } else if (e.key === 'Enter' && activeIndex >= 0) {
                        e.preventDefault();
                        pick(activeIndex);
                        return;
                    } else if (e.key === 'Escape') {
                        hideSuggest();
                        return;
                    } else {
                        return;
                    }
                    rows.forEach(function (row, index) {
                        row.classList.toggle('is-active', index === activeIndex);
                    });
                });

                input.addEventListener('blur', function () {
                    setTimeout(hideSuggest, 150);
                });
            })();
</script>

        <% End If %>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <%-- Временная диагностика скорости: сколько заняло каждое обращение к базе и сколько —
         вся страница на сервере (см. замеры в Streets.aspx.vb). Холодный замер, без кэша
         приложения: добавьте к адресу nocache=1. Убрать после диагностики. --%>
    <!-- кэш: <%= If(HotelsDb.IsCacheBypassed(), "ОБОЙДЁН, холодный замер", "используется, прогретый замер") %>; город: <%= CityMs %> ms; буквы: <%= LettersMs %> ms; районы: <%= DistrictsMs %> ms (<%= If(HotelsDb.UsesStreetDistrictColumn(ResolvedCityId), "колонка district_name", "разбор json_response") %>); список улиц: <%= ListMs %> ms; страница целиком: <%= PageElapsedMs %> ms -->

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
