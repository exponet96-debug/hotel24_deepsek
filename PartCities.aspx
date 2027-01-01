<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="PartCities.aspx.vb" Inherits="PartCitiesCatalog" %>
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
        .show-map-btn {
            display: inline-flex; align-items: center; gap: .375rem; margin-bottom: 1rem;
            border: 1px solid #e2e8f0; border-radius: .5rem; padding: .5rem .875rem;
            background: #fff; font-size: .875rem; color: #334155; cursor: pointer;
        }
        .show-map-btn:hover { border-color: #94a3b8; background: #f8fafc; }

        .region-map-modal {
            display: none; flex-direction: column; position: fixed; inset: 0; z-index: 1000;
            background: #fff;
        }
        .region-map-modal.open { display: flex; }
        .region-map-header {
            display: flex; align-items: center; justify-content: space-between; flex: none;
            padding: .75rem 1rem; border-bottom: 1px solid #e2e8f0; font-weight: 700; color: #0f172a;
        }
        .region-map-canvas { flex: 1 1 auto; width: 100%; }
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
        .street-chip-count { display: block; margin-top: .125rem; font-size: .75rem; color: #64748b; }
        .street-chip-badge {
            display: inline-block; margin-left: .375rem; padding: .0625rem .375rem; border-radius: 9999px;
            background: #eff6ff; color: #2563eb; font-size: .6875rem; font-weight: 600; vertical-align: middle;
        }

        .regional-capital-row { margin-bottom: 1rem; }
        .regional-capital-link {
            display: inline-flex; align-items: center; gap: .5rem; border: 1px solid #bfdbfe;
            border-radius: .5rem; padding: .75rem 1rem; font-size: 1rem; font-weight: 600;
            color: #1e3a8a; text-decoration: none; background: #eff6ff;
        }
        .regional-capital-link:hover { border-color: #93c5fd; background: #dbeafe; }
        .regional-capital-link .street-chip-count { display: inline; margin-top: 0; color: #3b82f6; }
        .streets-districts { display: flex; flex-direction: column; gap: .125rem; max-height: 480px; overflow-y: auto; }
        .district-link {
            display: block; padding: .5rem .625rem; border-radius: .5rem; font-size: .8125rem;
            color: #334155; text-decoration: none;
        }
        .district-link:hover { background: #f1f5f9; }
        .district-link.is-active { background: #2563eb; color: #fff; }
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
        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <h1><%= GetPageTitle() %></h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>

        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <% If HasPartPolygon() Then %>
        <button type="button" class="show-map-btn" onclick="showRegionMap()">🗺 Показать на карте</button>
        <div id="regionMapBackdrop" class="modal-backdrop" onclick="closeRegionMap()"></div>
        <div id="regionMapModal" class="region-map-modal">
            <div class="region-map-header">
                <span><%= H(ResolvedPartName) %></span>
                <button type="button" class="btn-close-filters" onclick="closeRegionMap()" aria-label="Закрыть">×</button>
            </div>
            <div id="regionMap" class="region-map-canvas"></div>
        </div>
        <% End If %>

        <div id="modalBackdrop" class="modal-backdrop" onclick="closeFiltersModal()"></div>

        <div class="page-layout">
            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Районы</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>

                <% If AvailablePartAreas.Count > 0 Then %>
                <div class="filter-group">
                    <label>Район</label>
                    <div class="streets-districts">
                        <% For Each area In AvailablePartAreas %>
                        <a rel="nofollow" class="district-link<%= If(SelectedPartAreaId = area.PartAreaId, " is-active", "") %>"
                           href="<%= DistrictOptionUrl(area.PartAreaId) %>"><%= H(area.PartAreaName) %></a>
                        <% Next %>
                    </div>
                    <% If SelectedPartAreaId > 0 Then %>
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
                <input type="hidden" name="part_area_id" value="<%= QH("part_area_id") %>" />
                <input type="text" name="q" value="<%= QH("q") %>" placeholder="Название города" autocomplete="off" />
                <button type="submit">Найти</button>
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

        <% If RegionalCapitalCity IsNot Nothing Then %>
        <div class="regional-capital-row">
            <a class="regional-capital-link" href="<%= CityHref(RegionalCapitalCity) %>">
                <%= H(RegionalCapitalCity.CityName) %>
                <span class="street-chip-badge">Областной центр</span>
                <span class="street-chip-count"><%= H(HotelsFormat.PluralHotelsCount(RegionalCapitalCity.HotelCount)) %></span>
            </a>
        </div>
        <% End If %>

        <% If TotalCount > 0 Then %>
        <p class="streets-count">Найдено городов: <%= TotalCount %></p>
        <% End If %>

        <% If Cities.Count = 0 Then %>
        <div class="empty">
            <% If String.IsNullOrEmpty(Q("q")) Then %>
                Города не найдены.
            <% Else %>
                По запросу «<%= H(Q("q")) %>» ничего не найдено.
            <% End If %>
        </div>
        <% Else %>
        <div class="streets-grid">
            <% For Each city In Cities %>
            <a class="street-chip" href="<%= CityHref(city) %>">
                <%= H(city.CityName) %>
                <% If city.HotelCount > 0 Then %><span class="street-chip-count"><%= H(HotelsFormat.PluralHotelsCount(city.HotelCount)) %></span><% End If %>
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

            var REGION_POLYGON_LNGLAT = <%= PolygonJsArray() %>;

            var regionYmapsLoadPromise = null;
            function loadRegionYmaps() {
                if (regionYmapsLoadPromise) return regionYmapsLoadPromise;
                regionYmapsLoadPromise = new Promise(function (resolve, reject) {
                    if (window.ymaps) { ymaps.ready(resolve); return; }
                    var script = document.createElement('script');
                    script.src = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';
                    script.onload = function () { ymaps.ready(resolve); };
                    script.onerror = reject;
                    document.head.appendChild(script);
                });
                return regionYmapsLoadPromise;
            }

            function isCoordPair(node) {
                return Array.isArray(node) && node.length >= 2 &&
                    typeof node[0] === 'number' && typeof node[1] === 'number';
            }
            function toLatLngRings(node) {
                if (!Array.isArray(node) || node.length === 0) { return []; }
                if (isCoordPair(node[0])) {
                    return [node.map(function (pair) { return [pair[1], pair[0]]; })];
                }
                var rings = [];
                node.forEach(function (child) { rings = rings.concat(toLatLngRings(child)); });
                return rings;
            }

            var regionMapInstance = null;
            function showRegionMap() {
                document.getElementById('regionMapModal').classList.add('open');
                document.getElementById('regionMapBackdrop').classList.add('open');
                document.body.style.overflow = 'hidden';

                loadRegionYmaps().then(function () {
                    var rings = toLatLngRings(REGION_POLYGON_LNGLAT);

                    if (!regionMapInstance) {
                        regionMapInstance = new ymaps.Map('regionMap', {
                            center: rings.length ? rings[0][0] : [55.75, 37.61],
                            zoom: 9,
                            controls: ['zoomControl', 'fullscreenControl']
                        });

                        if (rings.length > 0) {
                            var polygon = new ymaps.Polygon(rings, {}, {
                                fillColor: '#2563eb33',
                                strokeColor: '#2563eb',
                                strokeWidth: 2
                            });
                            regionMapInstance.geoObjects.add(polygon);
                            regionMapInstance.setBounds(polygon.geometry.getBounds(), { checkZoomRange: true });
                        }
                    } else {

                        regionMapInstance.container.fitToViewport();
                    }
                });
            }
            function closeRegionMap() {
                document.getElementById('regionMapModal').classList.remove('open');
                document.getElementById('regionMapBackdrop').classList.remove('open');
                document.body.style.overflow = '';
            }
</script>

        <% End If %>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
