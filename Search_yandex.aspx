<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Search_yandex.aspx.vb" Inherits="SearchPage" %>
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
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>
    <%-- Выдача поиска в индекс не идёт ни при каких параметрах: содержимое зависит от
         дат и координат, живёт часы и у каждого посетителя своё. nofollow — чтобы обход
         не расходовался на ссылки отсюда: те же гостиницы есть в каталоге и на лендингах
         городов, куда робот приходит по нормальным постоянным адресам.
         Канонический адрес — страница поиска /search: она одна на все запросы. --%>
    <meta name="robots" content="noindex, nofollow" />
    <link rel="canonical" href="https://www.hotel24.ru/search" />

    <%-- Валюта цен этой выдачи — когда её наполнил Островок (см. OstrovokSearched). У
         Яндекса валюта своя и не выбирается, поэтому тега там нет. Нужен для проверки по
         исходнику страницы: та ли валюта ушла в запрос к партнёру и в ней ли пришли цены.
         Живые цены Островка приходят уже в запрошенной валюте и не пересчитываются. --%>
    <% If OstrovokSearched Then %>
    <meta name="price-currency" content="<%= H(SelectedOstrovokCurrency()) %>" />
    <% End If %>

    <style>
        .hotel-stay-info { display: block; width: 100%; font-size: .75rem; color: #94a3b8; }
        /* Пометка на гостинице, с чьей страницы пришёл поиск, когда партнёр на эти сутки
           её не отдал. Янтарная, а не красная: это не ошибка и не отказ, а положение дел
           на выбранные даты. Стоит перед ценой и занимает всю ширину, чтобы читалась раньше
           «цены по запросу», которая сама по себе ничего не объясняет. */
        .hotel-top-note {
            display: block; width: 100%;
            margin-bottom: .125rem;
            padding: .0625rem .375rem;
            border-radius: .375rem;
            background: #fffbeb; color: #92400e;
            font-size: .8125rem; font-weight: 600;
        }
</style>
    <%-- Галереи в карточках выдачи убраны по решению владельца 11.12.2026: показываем
         только первый кадр. Лента с точками и стрелками на каждой карточке — это десятки
         лишних изображений (они грузятся лениво, но грузятся) и лишний вес страницы.
         Прячем и точки, и стрелки, и все кадры кроме первого; сам счётчик «1 / 8» в
         разметке остаётся пустым, потому что считает прокрутку ленты. --%>
    <style>
        .hotel-gallery-dot,
        .hotel-gallery-arrow,
        .hotel-gallery-counter { display: none !important; }

        .hotel-gallery-track > *:not(:first-child) { display: none !important; }
    </style>
</head>
<body>
    <%-- Устаревший поиск не показываем даже по кнопке «назад».

         Серверная проверка (IsSearchExpired) ловит только то, что дошло до сервера. По
         «назад» запрос до него не доходит: браузер показывает страницу из своей памяти,
         не спрашивая нас, — ради быстрого возврата с ответа и снят no-store. Значит
         вернуться ко вчерашней выдаче можно, минуя проверку, и отсечь это должна сама
         страница.

         Проверка на pageshow, а не один раз при загрузке: именно pageshow срабатывает и
         при показе страницы из памяти браузера, когда остальной код уже не выполняется.

         location.replace, а не обычный переход: устаревшая выдача должна исчезнуть из
         истории, иначе следующее «назад» вернуло бы на неё же — и так по кругу.

         Срок один и тот же с серверным и приходит оттуда же (SearchLifetimeSeconds). Нет
         метки ts, она нечисловая или из будущего (часы посетителя спешат) — не трогаем
         ничего, ровно как на сервере. --%>
    <script>
        (function () {
            var LIFETIME = <%= SearchLifetimeSeconds %>;

            function expired() {
                var match = (location.search || '').match(/[?&]ts=(\d+)/);
                if (!match) { return false; }

                var ts = parseInt(match[1], 10);
                if (!ts) { return false; }

                var age = Math.floor(Date.now() / 1000) - ts;
                return age > LIFETIME;
            }

            window.addEventListener('pageshow', function () {
                if (expired()) { location.replace('/'); }
            });
        })();
    </script>

    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
            <%-- Валюта цен — только там, где выдачу ведёт Островок: валюта у него параметр
                 запроса, и цены приходят уже посчитанными. У выдачи Яндекса они всегда
                 рублёвые, выбирать нечего, поэтому кнопки там нет вовсе.

                 Сам выбор — в модале ниже (openCurrencyModal), а не в выпадающем списке у
                 кнопки: на телефоне этой шапки не видно совсем (.site-header скрыта в
                 site.css при ширине до 760px), и кнопка там своя — в мобильной панели, см.
                 Footer.ascx. Модал один на обе кнопки. --%>
            <% If OstrovokSearched Then %>
            <div class="header-currency">
                <button type="button" class="header-currency-btn" onclick="openCurrencyModal()"
                        aria-haspopup="dialog"
                        aria-label="Валюта цен: <%= H(SelectedOstrovokCurrency()) %>">
                    <span class="header-currency-sign"><%= H(CurrencyButtonLabel()) %></span>
                    <span class="header-currency-chevron" aria-hidden="true">⌄</span>
                </button>
            </div>
            <% End If %>

            <%-- ИИ-помощник. Значок тот же, что у кнопки на лендингах: облачко разговора с
                 крышей дома внутри — чтобы человек узнавал одно и то же место. --%>
            <%-- Просто /chat, без готового вопроса: человек пишет сам, см. ChatHref. --%>
            <a href="<%= H(ChatHref()) %>" class="site-header-ai" aria-label="ИИ-помощник по подбору жилья">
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

    <div id="modalBackdrop" class="modal-backdrop" onclick="closeAllPanels()"></div>

    <%-- Варианты валюты — ссылки на ту же выдачу с другим cur: подпись адреса от этого не
         ломается (cur не входит в SearchUrlSignature.SignedParamNames, см.
         OstrovokCurrencyUrl). Модал стоит здесь, а не внутри шапки: кнопок у него две
         (шапка и мобильная панель), и обе лежат в разных местах страницы. --%>
    <% If OstrovokSearched Then %>
    <div id="currencyModalBackdrop" class="modal-backdrop" onclick="closeCurrencyModal()"></div>
    <div class="location-modal" id="currencyModal" role="dialog" aria-modal="true" aria-label="Валюта цен">
        <div class="location-modal-header">
            <span>Валюта цен</span>
            <button type="button" class="btn-close-filters" onclick="closeCurrencyModal()" aria-label="Закрыть">×</button>
        </div>
        <div class="location-modal-hint">Цены спрашиваются у партнёра сразу в выбранной валюте.</div>
        <div class="location-modal-panel">
            <div class="location-modal-list">
                <% For Each currencyOption As KeyValuePair(Of String, String) In OstrovokCurrencyOptions %>
                <a class="location-modal-option<%= If(IsOstrovokCurrencyActive(currencyOption.Key), " active", "") %>"
                   href="<%= OstrovokCurrencyUrl(currencyOption.Key) %>"><%= H(currencyOption.Value) %></a>
                <% Next %>
            </div>
        </div>
    </div>
    <% End If %>

    <div class="container">
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <%-- Крошки сразу под формой, а не у подвала: здесь они читаются как ответ на
             "где я нахожусь", пока выдача ещё перед глазами. --%>
        <%= RenderBreadcrumbs() %>

        <% If Not String.IsNullOrEmpty(LocationReminderMessage) Then %>
        <div class="ya-error"><%= H(LocationReminderMessage) %></div>
        <% End If %>

        <div class="mobile-toolbar">
            <button type="button" class="mobile-toolbar-btn" onclick="openSortModal()">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">↓↑</span>
                Сортировать
            </button>
            <button type="button" class="mobile-toolbar-btn" onclick="openFiltersModal()">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">☰</span>
                Фильтры
            </button>

            <button type="button" class="mobile-toolbar-btn" id="showmap_static">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">🗺</span>
                Карта
            </button>
        </div>

        <div id="activeFiltersBarMobile" class="active-filters-bar active-filters-bar-mobile"></div>

        <div class="page-layout" id="ajaxRegion">
            <aside class="sidebar" id="sortPanel">
                <div class="sidebar-mobile-header">
                    <span>Сортировка</span>
                    <button type="button" class="btn-close-filters" onclick="closeSortModal()" aria-label="Закрыть">×</button>
                </div>
                <div class="sort-panel-list">
                    <% If YandexSearched Then %>
                    <a class="<%= YandexSortActiveClass("stars_desc") %>" href="<%= YandexSortUrl("stars_desc") %>">Звёзды</a>
                    <a class="<%= YandexSortActiveClass("rating_desc") %>" href="<%= YandexSortUrl("rating_desc") %>">Оценка</a>
                    <a class="<%= YandexSortActiveClass("distance") %>" href="<%= YandexSortUrl("distance") %>">Расстояние</a>
                    <a class="<%= YandexSortActiveClass("price_asc") %>" href="<%= YandexSortUrl("price_asc") %>">Сначала дешевле</a>
                    <a class="<%= YandexSortActiveClass("price_desc") %>" href="<%= YandexSortUrl("price_desc") %>">Сначала дороже</a>
                    <% Else %>
                    <a class="<%= SortActiveClass("stars_desc") %>" href="<%= SortUrl("stars_desc") %>">Звёзды</a>
                    <a class="<%= SortActiveClass("rating_desc") %>" href="<%= SortUrl("rating_desc") %>">Оценка</a>
                    <a class="<%= SortActiveClass("distance") %>" href="<%= SortUrl("distance") %>">Расстояние</a>
                    <a class="<%= SortActiveClass("price_asc") %>" href="<%= SortUrl("price_asc") %>">Сначала дешевле</a>
                    <a class="<%= SortActiveClass("price_desc") %>" href="<%= SortUrl("price_desc") %>">Сначала дороже</a>
                    <% End If %>
                </div>
            </aside>

            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Фильтры</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>

                <form method="get" action="/online">

                    <input type="hidden" name="lat" value="<%= QH("lat") %>" />
                    <input type="hidden" name="lng" value="<%= QH("lng") %>" />

                    <input type="hidden" name="radius" value="<%= QH("radius") %>" />

                    <input type="hidden" name="street_id" value="<%= QH("street_id") %>" />

                    <input type="hidden" name="yq" value="<%= QH("yq") %>" />
                    <input type="hidden" name="checkin" value="<%= QH("checkin") %>" />
                    <input type="hidden" name="checkout" value="<%= QH("checkout") %>" />
                    <input type="hidden" name="adults" value="<%= QH("adults", "2") %>" />
                    <input type="hidden" name="children_ages" value="<%= QH("children_ages") %>" />
                    <input type="hidden" name="ya" value="<%= QH("ya", "1") %>" />
                    <%-- "loc" — описание места из формы поиска ("Москва", "центр Москвы"). Оно
                         тоже входит в подпись адреса (SearchUrlSignature.SignedParamNames),
                         поэтому обязано ехать вместе с фильтрами: без него смена любого
                         фильтра давала адрес с другим набором подписанных параметров —
                         подпись не сходилась, и страница уводила на главную. --%>
                    <input type="hidden" name="loc" value="<%= QH("loc") %>" />

                    <%-- Выбранные район/метро/пляж едут вместе с остальными фильтрами: на
                         мобильном выбор в модалке только отмечается, а применяется по кнопке
                         "Показать" — как у чекбоксов (см. selectLocationValue). --%>
                    <input type="hidden" name="district" id="districtSelect" value="<%= QH("district") %>" />
                    <input type="hidden" name="metro" id="metroSelect" value="<%= QH("metro") %>" />
                    <input type="hidden" name="beach" id="beachSelect" value="<%= QH("beach") %>" />
                    <%-- Город, к чьему справочнику относится id выбранного места. Приезжает с
                         городской страницы вместе с самим выбором и должен пережить смену
                         любого фильтра: без него город определяется по координатам, а станция
                         на краю агломерации стоит в соседнем городе (метро Аникеевка —
                         московское, но в Красногорске), и выбор бы слетал. См.
                         TryResolveLocationFromCarriedCity. --%>
                    <input type="hidden" name="city_id" value="<%= QH("city_id") %>" />
                    <%-- Выбранная валюта. Сам переключатель стоит в шапке, то есть вне этой
                         формы, а форма отправляется методом GET — и без этого поля смена
                         любого фильтра уводила бы на адрес без cur, то есть сбрасывала
                         валюту обратно на ту, что в настройках. --%>
                    <input type="hidden" name="cur" value="<%= QH("cur") %>" />
                    <input type="hidden" name="debug" value="<%= QH("debug") %>" />

                    <%-- Метка времени поиска и его подпись: фильтры сами параметры поиска не
                         меняют, поэтому подпись остаётся верной. Без этих двух полей первая же
                         смена фильтра отправила бы форму без подписи — и страница увела бы
                         посетителя на главную. --%>
                    <input type="hidden" name="ts" value="<%= QH("ts") %>" />
                    <input type="hidden" name="sig" value="<%= QH("sig") %>" />

                    <button type="button" class="filter-map-icon-btn" id="showmap" title="Показать на карте" aria-label="Показать на карте">
                        📍
                        <span>Показать на карте</span>
                    </button>

                    <%-- Выбранное место для строки активных фильтров над выдачей: на
                         мобильном сайдбар закрыт, и выбор района или метро иначе никак не
                         виден (см. buildActiveFilterChips). --%>
                    <span id="selectedLocationChip" hidden
                          data-label="<%= H(SelectedLocationLabel()) %>"
                          data-clear-url="<%= ClearLocationUrl() %>"></span>

                    <h3>Фильтры</h3>

                    <%-- Район, метро, пляж — выбор места внутри города. Это не постфильтр
                         выдачи, а перенос точки поиска: координаты берутся из справочника по
                         выбранному id (см. ResolveLocationFilters), поэтому значения
                         взаимоисключающие и выбираются по одному.

                         Кнопка + модал, как на лендинге: станций метро в крупном городе под
                         сотню, и списком они выдавливали остальные фильтры далеко вниз.
                         Варианты внутри модала — обычные ссылки: выбор уводит на адрес с
                         новым местом, и подписанный адрес поиска остаётся подписанным. --%>
                    <% If HasLocationFilters() Then %>
                    <% If Not String.IsNullOrEmpty(SelectedLocationLabel()) Then %>
                    <div class="filter-group">
                        <label>Ищем рядом с</label>
                        <div class="location-selected">
                            <span class="location-selected-name"><%= H(SelectedLocationLabel()) %></span>
                            <a class="location-clear" href="<%= ClearLocationUrl() %>">Сбросить</a>
                        </div>
                    </div>
                    <% End If %>

                    <% If AvailableDistricts.Count > 0 Then %>
                    <div class="filter-group">
                        <label>Район</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn"
                                data-location-kind="district" onclick="openLocationModal('district')">
                            <%= If(SelectedDistrict Is Nothing, "Выбрать район", H(SelectedDistrict.AreaName)) %>
                        </button>
                    </div>
                    <% End If %>

                    <% If AvailableMetroStations.Count > 0 Then %>
                    <div class="filter-group">
                        <label>Метро</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn"
                                data-location-kind="metro" onclick="openLocationModal('metro')">
                            <%= If(SelectedMetroStation Is Nothing, "Выбрать станцию", H(SelectedMetroStation.StationName)) %>
                        </button>
                    </div>
                    <% End If %>

                    <% If AvailableBeaches.Count > 0 Then %>
                    <div class="filter-group">
                        <label>Пляж</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn"
                                data-location-kind="beach" onclick="openLocationModal('beach')">
                            <%= If(SelectedBeach Is Nothing, "Выбрать пляж", H(SelectedBeach.BeachName)) %>
                        </button>
                    </div>
                    <% End If %>
                    <% End If %>

                    <% If AnyTypeOptionVisible() Then %>
                    <div class="filter-group">
                        <label>Тип размещения</label>
                        <div class="amenity-list">
                            <%-- TypeFilterOptions, а не AvailableYandexTypes: в список входят и
                                 выбранные типы, которых в этой выдаче не встретилось (фильтр мог
                                 приехать вместе с поиском с городской страницы) — иначе снять
                                 такой фильтр было бы нечем, см. TypeFilterOptions. --%>
                            <% For Each accommTypeKey As String In TypeFilterOptions() %>
                            <% Dim typeCount As Integer = TypeHotelCount(accommTypeKey) %>
                            <% If typeCount > 0 OrElse IsYandexTypeCheckedBool(accommTypeKey) Then %>
                            <% Dim typeIconClass As String = AccommTypeIconClass(accommTypeKey) %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="ytype" value="<%= H(accommTypeKey) %>"<%= IsYandexTypeChecked(accommTypeKey) %> />
                                <% If Not String.IsNullOrEmpty(typeIconClass) Then %><i class="amenity-icon <%= typeIconClass %>"></i><% End If %>
                                <span class="amenity-checkbox-text"><%= H(GetAccommTypeLabel(accommTypeKey)) %> <span class="amenity-count">(<%= typeCount %>)</span></span>
                            </label>
                            <% End If %>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <% If AnyMealOptionVisible() Then %>
                    <div class="filter-group">
                        <label>Питание</label>
                        <div class="amenity-list">
                            <% For Each meal As KeyValuePair(Of String, String) In MealTypeOptions %>
                            <% Dim mealCount As Integer = MealHotelCount(meal.Key) %>
                            <% If mealCount > 0 OrElse IsMealCheckedBool(meal.Key) Then %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="meal" value="<%= H(meal.Key) %>"<%= IsMealChecked(meal.Key) %> />
                                <span class="amenity-checkbox-text"><%= H(meal.Value) %> <span class="amenity-count">(<%= mealCount %>)</span></span>
                            </label>
                            <% End If %>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <div class="filter-group price-range-group">
                        <label>Цена за ночь, <%= H(PriceFilterCurrencySymbol()) %></label>
                        <%-- Поля ввода, а не просто индикаторы ползунка: цену можно и набрать
                             руками. Без name — значения уходят в форму через pricemin/pricemax
                             ниже, а эти поля только отображают и принимают ввод (см.
                             handlePriceBoxInput ниже). Тот же фильтр, что и на лендинге. --%>
                        <div class="price-range-display">
                            <div class="price-box-wrap">
                                <input type="text" inputmode="numeric" autocomplete="off" class="price-box" id="priceFromDisplay" aria-label="Цена от" placeholder="от" value="<%= QH("pricemin") %>" />
                                <button type="button" class="price-box-clear" data-price-clear="min" aria-label="Сбросить цену от" hidden>×</button>
                            </div>
                            <div class="price-box-wrap">
                                <input type="text" inputmode="numeric" autocomplete="off" class="price-box" id="priceToDisplay" aria-label="Цена до" placeholder="до" value="<%= QH("pricemax") %>" />
                                <button type="button" class="price-box-clear" data-price-clear="max" aria-label="Сбросить цену до" hidden>×</button>
                            </div>
                        </div>
                        <div class="price-slider-track">
                            <div class="price-slider-fill" id="priceSliderFill"></div>
                            <%-- Потолок и шаг ползунка — по валюте выдачи (см. PriceSliderMax):
                                 рублёвые 30000 в евро сделали бы ползунок бесполезным. --%>
                            <input type="range" id="priceRangeMin" class="price-range-input" min="0" max="<%= PriceSliderMax() %>" step="<%= PriceSliderStep() %>" value="<%= QH("pricemin", "0") %>" />
                            <input type="range" id="priceRangeMax" class="price-range-input" min="0" max="<%= PriceSliderMax() %>" step="<%= PriceSliderStep() %>" value="<%= QH("pricemax", PriceSliderMax().ToString()) %>" />
                        </div>
                        <input type="hidden" name="pricemin" id="priceMinHidden" value="<%= QH("pricemin") %>" />
                        <input type="hidden" name="pricemax" id="priceMaxHidden" value="<%= QH("pricemax") %>" />
                    </div>

                    <% If StarFilterOptions().Count > 0 Then %>
                    <div class="filter-group">
                        <label>Звёздность</label>
                        <div class="amenity-list">
                            <%-- StarFilterOptions, а не AvailableYandexStars — см. комментарий
                                 у типа размещения выше и сам метод. --%>
                            <% For Each starValue As Integer In StarFilterOptions() %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="stars" value="<%= starValue %>"<%= IsStarChecked(starValue) %> />
                                <span class="amenity-checkbox-text"><%= If(starValue = 0, "Без звёзд", New String("★"c, starValue)) %></span>
                            </label>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <% If AnyAmenityFlagVisible() Then %>
                    <div class="filter-group">
                        <label>Удобства</label>
                        <div class="amenity-list">
                            <% For Each flag As KeyValuePair(Of String, String) In YandexFlagOptions %>
                            <% Dim flagCount As Integer = AmenityHotelCount(flag.Key) %>

                            <% If flagCount > 0 OrElse IsYandexFlagCheckedBool(flag.Key) Then %>
                            <% Dim flagIconClass As String = AmenityIconClass(flag.Key) %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="yflags" value="<%= H(flag.Key) %>"<%= IsYandexFlagChecked(flag.Key) %> />
                                <% If Not String.IsNullOrEmpty(flagIconClass) Then %><i class="amenity-icon <%= flagIconClass %>"></i><% End If %>

                                <span class="amenity-checkbox-text"><%= H(flag.Value) %> <span class="amenity-count">(<%= flagCount %>)</span></span>
                            </label>
                            <% End If %>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <% If AnyLocationOptionVisible() Then %>
                    <div class="filter-group">
                        <label>Расположение</label>
                        <div class="amenity-list">

                            <% Dim centerCount As Integer = CenterHotelCount() %>
                            <% If centerCount > 0 OrElse IsCenterCheckedBool() Then %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="center" value="1"<%= IsCenterChecked() %> />
                                <span class="amenity-checkbox-text">Центр города <span class="amenity-count">(<%= centerCount %>)</span></span>
                            </label>
                            <% End If %>
                            <% For Each flag As KeyValuePair(Of String, String) In LocationFlagOptions %>
                            <% Dim locationFlagCount As Integer = AmenityHotelCount(flag.Key) %>
                            <% If locationFlagCount > 0 OrElse IsYandexFlagCheckedBool(flag.Key) Then %>
                            <% Dim locationFlagIconClass As String = AmenityIconClass(flag.Key) %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="yflags" value="<%= H(flag.Key) %>"<%= IsYandexFlagChecked(flag.Key) %> />
                                <% If Not String.IsNullOrEmpty(locationFlagIconClass) Then %><i class="amenity-icon <%= locationFlagIconClass %>"></i><% End If %>
                                <span class="amenity-checkbox-text"><%= H(flag.Value) %> <span class="amenity-count">(<%= locationFlagCount %>)</span></span>
                            </label>
                            <% End If %>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <hr class="filter-divider" />

                    <div class="filter-actions">

                        <button type="button" class="btn-show-filters" onclick="applyMobileFilters()">Показать</button>
                        <a class="btn btn-secondary" href="<%= ResetFiltersUrl() %>">Сбросить фильтры</a>
                    </div>
                </form>
            </aside>

            <%-- Модал выбора места. Списки отрисованы сразу: они уже загружены для этой
                 страницы (ResolveLocationFilters), и догружать их запросом, как на
                 лендинге, незачем. --%>
            <% If HasLocationFilters() Then %>
            <div id="locationModalBackdrop" class="modal-backdrop" onclick="closeLocationModal()"></div>
            <div class="location-modal" id="locationModal">
                <div class="location-modal-header">
                    <span id="locationModalTitle">Место в городе</span>
                    <button type="button" class="btn-close-filters" onclick="closeLocationModal()" aria-label="Закрыть">×</button>
                </div>

                <div class="location-modal-tabs">
                    <% If AvailableDistricts.Count > 0 Then %>
                    <button type="button" class="location-modal-tab" data-tab="district" onclick="switchLocationTab('district')">Районы</button>
                    <% End If %>
                    <% If AvailableMetroStations.Count > 0 Then %>
                    <button type="button" class="location-modal-tab" data-tab="metro" onclick="switchLocationTab('metro')">Метро</button>
                    <% End If %>
                    <% If AvailableBeaches.Count > 0 Then %>
                    <button type="button" class="location-modal-tab" data-tab="beach" onclick="switchLocationTab('beach')">Пляжи</button>
                    <% End If %>
                </div>

                <input type="text" class="location-modal-search" id="locationModalSearch" placeholder="Название"
                       oninput="filterLocationModalList(this.value)" autocomplete="off" />

                <% If AvailableDistricts.Count > 0 Then %>
                <div class="location-modal-panel" id="districtModalPanel" data-tab-panel="district" hidden>
                    <div class="location-modal-list">
                        <button type="button" class="location-modal-option<%= If(SelectedDistrict Is Nothing, " active", "") %>"
                                onclick="selectLocationValue('district', '', '', this)">
                            <span class="location-modal-option-text">Любой район</span>
                        </button>
                        <% For Each district In AvailableDistricts %>
                        <button type="button" class="location-modal-option<%= If(SelectedDistrict IsNot Nothing AndAlso SelectedDistrict.AreaId = district.AreaId, " active", "") %>"
                                onclick="selectLocationValue('district', '<%= district.AreaId %>', this.textContent.trim(), this)">
                            <span class="location-modal-option-text" title="<%= H(district.AreaName) %>"><%= H(district.AreaName) %></span>
                        </button>
                        <% Next %>
                    </div>
                </div>
                <% End If %>

                <% If AvailableMetroStations.Count > 0 Then %>
                <div class="location-modal-panel" id="metroModalPanel" data-tab-panel="metro" hidden>
                    <div class="location-modal-list">
                        <button type="button" class="location-modal-option<%= If(SelectedMetroStation Is Nothing, " active", "") %>"
                                onclick="selectLocationValue('metro', '', '', this)">
                            <span class="location-modal-option-text">Любая станция</span>
                        </button>
                        <% For Each station In AvailableMetroStations %>
                        <button type="button" class="location-modal-option<%= If(SelectedMetroStation IsNot Nothing AndAlso SelectedMetroStation.StationId = station.StationId, " active", "") %>"
                                onclick="selectLocationValue('metro', '<%= station.StationId %>', this.textContent.trim(), this)">
                            <span class="location-modal-option-text" title="<%= H(station.StationName) %>"><%= H(station.StationName) %></span>
                        </button>
                        <% Next %>
                    </div>
                </div>
                <% End If %>

                <% If AvailableBeaches.Count > 0 Then %>
                <div class="location-modal-panel" id="beachModalPanel" data-tab-panel="beach" hidden>
                    <div class="location-modal-list">
                        <button type="button" class="location-modal-option<%= If(SelectedBeach Is Nothing, " active", "") %>"
                                onclick="selectLocationValue('beach', '', '', this)">
                            <span class="location-modal-option-text">Любой пляж</span>
                        </button>
                        <% For Each beach In AvailableBeaches %>
                        <button type="button" class="location-modal-option<%= If(SelectedBeach IsNot Nothing AndAlso SelectedBeach.BeachId = beach.BeachId, " active", "") %>"
                                onclick="selectLocationValue('beach', '<%= beach.BeachId %>', this.textContent.trim(), this)">
                            <span class="location-modal-option-text" title="<%= H(beach.BeachName) %>"><%= H(beach.BeachName) %></span>
                        </button>
                        <% Next %>
                    </div>
                </div>
                <% End If %>
            </div>
            <% End If %>

            <main class="content">

                <h1><%= GetResultsHeading() %></h1>

                <%-- Следить за ценой. Кнопка видна только вошедшему: запрос сохраняется в
                     его учётную запись, и в кабинете рядом с ним будет стоять цена — та,
                     что была сейчас, и сегодняшняя. Параметры берутся те же, которыми
                     ищет сама страница (город, даты, сколько людей). --%>
                <% If CanWatchPrice Then %>
                <div class="watch-price">
                    <button type="button" id="watchPrice" class="watch-price-btn"
                            data-city="<%= H(WatchCity) %>"
                            data-checkin="<%= H(Q("checkin")) %>"
                            data-checkout="<%= H(Q("checkout")) %>"
                            data-adults="<%= H(Q("adults")) %>"
                            data-fk="<%= H(WatchFormKey) %>">Следить за ценой</button>
                    <span class="watch-price-note" id="watchPriceNote"></span>
                </div>
                <% End If %>

                <asp:label id="lblError" runat="server" cssclass="error" visible="false"></asp:label>

                

                <% If YandexSearched Then %>
                <div class="ya-results">
                    <% If Not String.IsNullOrEmpty(YandexErrorMessage) Then %>
                    <div class="ya-error">
                        <%= H(YandexErrorMessage) %>
                        <%-- Выдачу обнулили фильтры — ссылка на сброс прямо здесь. Такая же
                             есть внизу сайдбара, но на пустой странице человек смотрит сюда, а
                             не в конец длинной колонки фильтров (см. YandexFiltersCutToZero). --%>
                        <% If YandexFiltersCutToZero Then %>
                        <a class="ya-error-reset" href="<%= ResetFiltersUrl() %>">Сбросить фильтры</a>
                        <% End If %>
                    </div>
                    <% End If %>

                    <%-- Партнёр не принял возраст детей — поиск повторён без них, см.
                         TryHandleOstrovokSearch. Молчать нельзя: цены на экране взрослые. --%>
                    <% If OstrovokChildrenIgnored Then %>
                    <div class="ya-error">Цены показаны без учёта детей: партнёр не принял их возраст в этом запросе. Детей добавят при бронировании.</div>
                    <% End If %>

                    <%-- Выдача Островка приходит вторым запросом (см. OstrovokDeferred): этот
                         пустой .hotel-list — тот самый контейнер, в который ajaxNavigate
                         кладёт карточки-скелетоны, и подменяет его целиком, когда партнёр
                         ответит. Без скрипта список не наполнится ничем — об этом noscript. --%>
                    <% If OstrovokDeferred Then %>
                    <div class="<%= HotelListClass() %>"></div>
                    <noscript>
                        <div class="ya-error">Цены и наличие мест приходят отдельным запросом — включите JavaScript, чтобы увидеть выдачу.</div>
                    </noscript>
                    <% End If %>

                    <% If YandexResults.Count > 0 Then %>
                    <div class="hotel-list-header">
                        <div class="sort-dropdown" id="yaSortDropdown">
                            <button type="button" class="sort-dropdown-btn" onclick="toggleSortDropdown(event, 'yaSortDropdown')">
                                <span class="sort-dropdown-icon" aria-hidden="true">↓↑</span>
                                Сортировать: <%= H(YandexCurrentSortLabel()) %>
                                <span class="sort-dropdown-chevron" aria-hidden="true">⌃⌄</span>
                            </button>
                            <div class="sort-dropdown-list">
                                <a class="<%= YandexSortActiveClass("stars_desc") %>" href="<%= YandexSortUrl("stars_desc") %>">Звёзды</a>
                                <%-- Оценок гостей у фида Островка нет вовсе, сортировать по ним
                                     нечем — для белорусской выдачи пункт не показываем, чтобы он
                                     не выглядел сломанным. --%>
                                <% If Not OstrovokSearched Then %>
                                <a class="<%= YandexSortActiveClass("rating_desc") %>" href="<%= YandexSortUrl("rating_desc") %>">Оценка</a>
                                <% End If %>
                                <a class="<%= YandexSortActiveClass("distance") %>" href="<%= YandexSortUrl("distance") %>">Расстояние</a>
                                <a class="<%= YandexSortActiveClass("price_asc") %>" href="<%= YandexSortUrl("price_asc") %>">Сначала дешевле</a>
                                <a class="<%= YandexSortActiveClass("price_desc") %>" href="<%= YandexSortUrl("price_desc") %>">Сначала дороже</a>
                            </div>
                        </div>

                        <div id="activeFiltersBar" class="active-filters-bar"></div>
                    </div>
                    <div class="<%= HotelListClass() %>">
                        <asp:repeater id="rptYandexHotels" runat="server">
                            <itemtemplate>
                                <div class="hotel-card h-card" data-hotel-id='<%# Eval("HotelId") %>' data-map-url='<%# MapCardUrl(Eval("LandingUrl"), Eval("HotelId"), Eval("LocalMatch")) %>'>
                                    <%-- Прозрачная ссылка на всю карточку. Настоящий <a> вместо
                                         window.open из обработчика ниже: тот режет блокировщик
                                         всплывающих окон во встроенных браузерах, переход уходил в
                                         текущую вкладку и после редиректа Яндекса в приложение
                                         "назад" приводил на пустую страницу. См.
                                         HotelsFormat.HotelCardLinkHtml. --%>
                                    <%# HotelCardLink(Eval("LandingUrl"), Eval("Name"), Eval("HotelId"), Eval("LocalMatch")) %>

                                    <span class="price_deal" style="display:none"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                                    <span class="title" style="display:none"><%# H(Eval("Name")) %></span>
                                    <span class="badge" style="display:none"><%# GetAccommTypeLabel(Eval("AccommType").ToString()) %></span>
                                    <div class="myimg" style='display:none;background-image:url("<%# H(Eval("ImageUrl")) %>")'></div>
                                    <%# RenderImageGallery(Eval("ImageUrls"), Eval("Name"), Container.ItemIndex = 0) %>

                                    <button type="button" class="wishlist-heart" aria-label="В избранное" aria-pressed="false">
                                        ♥
                                    </button>
                                    <div class="hotel-card-body">
                                        <div class="hotel-main">
                                            <div class="hotel-name-row">
                                                <span class="hotel-name"><%# H(Eval("Name")) %></span>
                                                <span class='<%# "rating-pill" & If(Eval("Rating") Is Nothing, " na", "") %>'><%# FormatRating(Eval("Rating")) %></span>
                                            </div>
                                            <%-- Порядок строк карточки — тот же, что на лендинге
                                                 (см. Landing.aspx): название → тип и звёзды →
                                                 город → расстояние с кнопкой карты → цена. --%>
                                            <div class="hotel-type-row">
                                                <asp:panel id="pnlYaAddress" runat="server" cssclass="hotel-type" visible='<%# not String.IsNullOrEmpty(Eval("AccommType").ToString()) %>'>
                                                    <%# GetAccommTypeLabel(Eval("AccommType").ToString()) %>
                                                </asp:panel>
                                                <asp:panel id="pnlYaStars" runat="server" cssclass="stars">
                                                    <%# StarsCell(Eval("Stars")) %>
                                                </asp:panel>
                                            </div>
                                            <asp:panel id="pnlYaCity" runat="server" cssclass="hotel-city" visible='<%# not String.IsNullOrEmpty(Eval("CityName").ToString()) %>'>
                                                📍 <%# H(Eval("CityName")) %>
                                            </asp:panel>
                                            <%-- Расстояние и кнопка "На карте" — одной строкой: обе про
                                                 то, где отель находится. Кнопку вставляет сюда скрипт
                                                 карты (enhanceCard в map-fullscreen-*.js), .badge-way —
                                                 скрытый носитель координат для него. Класс
                                                 center-distance даёт плашку, hotel-distance-line —
                                                 прежний размер шрифта. --%>
                                            <div class="hotel-distance-row">
                                                <asp:panel id="pnlYaDistanceNear" runat="server" cssclass="hotel-distance-line center-distance" visible='<%# ShowDistanceLine(Eval("DistanceKm")) %>'>
                                                    <%# H(FormatDistanceLine(Eval("DistanceKm"))) %>
                                                </asp:panel>
                                                <span class="badge-way" style="display:none">
                                                    <span data-lat="<%# Coord(Eval("Latitude")) %>" data-lng="<%# Coord(Eval("Longitude")) %>"></span>
                                                </span>
                                            </div>
                                            <div class="hotel-offer-info"><%# FormatOfferInfo(Eval("RoomTypeName"), Eval("MealTypeName"), Eval("RoomCount")) %></div>
                                            <asp:panel id="pnlYaLocalAmenities" runat="server" cssclass="hotel-offer-info" visible='<%# not String.IsNullOrEmpty(FormatLocalAmenities(Eval("LocalMatch"))) %>'>
                                                <%# FormatLocalAmenities(Eval("LocalMatch")) %>
                                            </asp:panel>
                                        </div>
                                        <div class="hotel-stats">
                                            <div class="hotel-stat">
                                                <%-- Пометка на гостинице, с чьей страницы пришёл поиск, если партнёр на
                                                     эти сутки её не отдал (см. AddUnavailableTopHotel). У остальных карточек
                                                     здесь пусто. --%>
                                                <%# TopHotelNoteHtml(Eval("HotelId")) %>
                                                <span class="price"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>

                                                <span class="hotel-stay-info"><%# FormatStayInfo() %></span>
                                            </div>
                                            <%-- Кнопка «Наличие мест» — в правом нижнем углу карточки,
                                                 на десктопе (на телефоне её прячет footer.css). Ведёт
                                                 туда же, куда и сама карточка. Почему настоящая ссылка,
                                                 а не рисунок, — см. HotelCardCta в
                                                 Search_yandex.aspx.vb. --%>
                                            <%# HotelCardCta(Eval("LandingUrl"), Eval("HotelId")) %>
                                        </div>
                                    </div>
                                </div>
                            </itemtemplate>
                        </asp:repeater>
                    </div>

                    <% If YandexTotalPages > 1 Then %>
                    <% If YandexHasNextPage Then %>
                    <div class="hotel-more">
                        <a class="hotel-more-btn" data-page-next="1" href="<%= YandexNextPageUrl %>">Показать ещё</a>
                    </div>
                    <% End If %>
                    <div class="pager">
                        <% If YandexHasPrevPage Then %>
                            <a class="page-btn page-nav" href="<%= YandexPrevPageUrl %>">‹ Назад</a>
                        <% Else %>
                            <span class="page-btn page-nav disabled">‹ Назад</span>
                        <% End If %>

                        <asp:repeater id="rptYandexPageNumbers" runat="server">
                            <itemtemplate><%# RenderPageLink(Eval("PageNumber"), Eval("IsActive"), Eval("Url")) %></itemtemplate>
                        </asp:repeater>

                        <% If YandexHasNextPage Then %>
                            <a class="page-btn page-nav" href="<%= YandexNextPageUrl %>">Вперёд ›</a>
                        <% Else %>
                            <span class="page-btn page-nav disabled">Вперёд ›</span>
                        <% End If %>
                    </div>
                    <div class="pager-info">Страница <%= YandexPageNumber %> из <%= YandexTotalPages %> · всего найдено: <%= YandexTotalCount %></div>
                    <% End If %>
                    <% End If %>

                    <% If ShowYandexDebug Then %>
                    <div class="ya-debug">
                        <div class="ya-debug-title">Debug: сырой ответ API (виден благодаря &amp;debug=1 в адресе)</div>
                        <pre><%= H(YandexDebugJson) %></pre>
                    </div>
                    <% End If %>
                </div>
                <% Else %>

                <div class="hotel-list-header">
                    <div class="sort-dropdown" id="localSortDropdown">
                        <button type="button" class="sort-dropdown-btn" onclick="toggleSortDropdown(event, 'localSortDropdown')">
                            <span class="sort-dropdown-icon" aria-hidden="true">↓↑</span>
                            Сортировать: <%= H(CurrentSortLabel()) %>
                            <span class="sort-dropdown-chevron" aria-hidden="true">⌃⌄</span>
                        </button>
                        <div class="sort-dropdown-list">
                            <a class="<%= SortActiveClass("stars_desc") %>" href="<%= SortUrl("stars_desc") %>">Звёзды</a>
                            <a class="<%= SortActiveClass("rating_desc") %>" href="<%= SortUrl("rating_desc") %>">Оценка</a>
                            <a class="<%= SortActiveClass("distance") %>" href="<%= SortUrl("distance") %>">Расстояние</a>
                            <a class="<%= SortActiveClass("price_asc") %>" href="<%= SortUrl("price_asc") %>">Сначала дешевле</a>
                            <a class="<%= SortActiveClass("price_desc") %>" href="<%= SortUrl("price_desc") %>">Сначала дороже</a>
                        </div>
                    </div>
                    <div id="activeFiltersBar" class="active-filters-bar"></div>
                </div>

                <asp:repeater id="rptHotels" runat="server">
                    <headertemplate>
                        <div class="<%= HotelListClass() %>"></headertemplate>
                    <itemtemplate>

                        <div class="hotel-card h-card" data-map-url='#local-<%# Coord(Eval("Latitude")) %>-<%# Coord(Eval("Longitude")) %>'>

                            <span class="price_deal" style="display:none"><%# Eval("PricePerNight", "{0:C0}") %></span>
                            <span class="title" style="display:none"><%# H(Eval("Name")) %></span>
                            <span class="badge" style="display:none"><%# H(Eval("TypeHotel")) %></span>
                            <div class="myimg" style='display:none;background-image:url("<%# H(Eval("ImageUrl")) %>")'></div>
                            <asp:panel id="pnlPhoto" runat="server" cssclass="hotel-photo" visible='<%# not String.IsNullOrEmpty(Eval("ImageUrl").ToString()) %>'>
                                <img src='<%# H(Eval("ImageUrl")) %>' alt='<%# H(Eval("Name")) %>' <%# ImagePriorityAttrs(Container.ItemIndex = 0) %> onerror="this.parentElement.classList.add('broken')" />
                            </asp:panel>
                            <asp:panel id="pnlNoPhoto" runat="server" cssclass="hotel-photo hotel-photo-placeholder" visible='<%# String.IsNullOrEmpty(Eval("ImageUrl").ToString()) %>'>
                                <span>Нет фото</span>
                            </asp:panel>

                            <button type="button" class="wishlist-heart" aria-label="В избранное" aria-pressed="false">
                                ♥
                            </button>
                            <div class="hotel-card-body">
                                <div class="hotel-main">
                                    <div class="hotel-name-row">
                                        <span class="hotel-name"><%# H(Eval("Name")) %></span>
                                        <span class='<%# "rating-pill" & If(Eval("GuestRating") Is Nothing, " na", "") %>'><%# FormatRating(Eval("GuestRating")) %></span>
                                    </div>
                                    <%-- Тот же порядок, что в карточке выше: название → тип и
                                         звёзды → город → расстояние с кнопкой карты → цена. --%>
                                    <div class="hotel-type-row">
                                        <asp:panel id="pnlType" runat="server" cssclass="hotel-type" visible='<%# not String.IsNullOrEmpty(Eval("TypeHotel").ToString()) %>'>
                                            <%# H(Eval("TypeHotel")) %>
                                        </asp:panel>
                                        <asp:panel id="pnlStars" runat="server" cssclass="stars">
                                            <%# StarsCell(Eval("Stars")) %>
                                        </asp:panel>
                                    </div>
                                    <asp:panel id="pnlCity" runat="server" cssclass="hotel-city" visible='<%# not String.IsNullOrEmpty(Eval("City").ToString()) %>'>
                                        📍 <%# H(Eval("City")) %>
                                    </asp:panel>
                                    <div class="hotel-distance-row">
                                        <asp:panel id="pnlDistanceNear" runat="server" cssclass="hotel-distance-line center-distance" visible='<%# ShowDistanceLine(Eval("DistanceKm")) %>'>
                                            <%# H(FormatDistanceLine(Eval("DistanceKm"))) %>
                                        </asp:panel>
                                        <span class="badge-way" style="display:none">
                                            <span data-lat="<%# Coord(Eval("Latitude")) %>" data-lng="<%# Coord(Eval("Longitude")) %>"></span>
                                        </span>
                                    </div>
                                </div>
                                <div class="hotel-stats">
                                    <div class="hotel-stat">
                                        <span class="price"><%# Eval("PricePerNight", "{0:C0}") %></span>
                                        <span class="hotel-stay-info"><%# FormatStayInfo() %></span>
                                    </div>
                                </div>
                            </div>
                        </div>
                    </itemtemplate>
                    <footertemplate></div></footertemplate>
                </asp:repeater>

                <asp:panel id="pnlEmpty" runat="server" cssclass="empty" visible="false">
                    Отели не найдены. Измените координаты, радиус или фильтры.
                </asp:panel>

                <% If HasNextPage Then %>
                <div class="hotel-more">
                    <a class="hotel-more-btn" data-page-next="1" href="<%= NextPageUrl %>">Показать ещё</a>
                </div>
                <% End If %>

                <asp:panel id="pnlPager" runat="server" cssclass="pager" visible="false">
                    <% If HasPrevPage Then %>
                        <a class="page-btn page-nav" href="<%= PrevPageUrl %>">‹ Назад</a>
                    <% Else %>
                        <span class="page-btn page-nav disabled">‹ Назад</span>
                    <% End If %>

                    <asp:repeater id="rptPageNumbers" runat="server">
                        <itemtemplate><%# RenderPageLink(Eval("PageNumber"), Eval("IsActive"), Eval("Url")) %></itemtemplate>
                    </asp:repeater>

                    <% If HasNextPage Then %>
                        <a class="page-btn page-nav" href="<%= NextPageUrl %>">Вперёд ›</a>
                    <% Else %>
                        <span class="page-btn page-nav disabled">Вперёд ›</span>
                    <% End If %>
                </asp:panel>
                <asp:label id="lblPageInfo" runat="server" cssclass="pager-info"></asp:label>
                <% End If %>

                <%-- Отправка показанной подборки на почту — то же, что внизу лендинга.
                     Стили общие, в footer.css.

                     Адрес формы — текущий адрес выдачи целиком (BuildUrl): в StateKeys
                     этой страницы есть и подпись sig, и метка времени ts, так что страница
                     перерисует ровно ту же выдачу. Без подписи она уводит на главную, а
                     без ts считает поиск протухшим. --%>
                <section class="mailto">
                    <form method="post" action="<%= H(BuildUrl(Nothing)) %>" class="mailto-form">
                        <div class="mailto-title">Отправить подборку на почту</div>
                        <div class="mailto-row">
                            <input type="email" name="mail_to" class="mailto-input"
                                   placeholder="pochta@example.com" required
                                   autocomplete="email" inputmode="email" maxlength="254" />
                            <button type="submit" class="btn btn-primary mailto-btn">Отправить</button>
                        </div>
                        <div class="mailto-hint">Пришлём то, что показано на этой странице, — с ценами и ссылками.</div>
                        <% If MailNotice.Length > 0 Then %>
                        <div class="mailto-notice<%= If(MailSent, " ok", "") %>"><%= H(MailNotice) %></div>
                        <% End If %>
                    </form>
                </section>

                <%-- Промокод партнёра — последним блоком страницы, под формой отправки на
                     почту. Разметку собирает HotelsFormat.PromoCodeBlockHtml, она же стоит
                     на странице гостиницы; стили общие, в footer.css.

                     Только когда выдачу даёт Яндекс: поиск по странам Островка уходит к
                     другому партнёру, и его промокод там не примут. --%>
                <% If ShowYandexPromo() Then %>
                <%= HotelsFormat.PromoCodeBlockHtml() %>
                <% End If %>

            </main>
        </div>
    </div>

    <script type="text/javascript">
        /* Пока открыта панель фильтров, сортировки или модал выбора места, плавающая
           кнопка помощника прячется: она стоит поверх всего и ложилась прямо на кнопку
           «Показать» в фильтрах. Прячет её footer.css по пометке body.overlay-open —
           здесь только пометка, как и в landing.js на лендингах.

           Что открыто, считывается со страницы, а не передаётся признаком: модал выбора
           места открывают поверх панели фильтров, и его закрытие не означает, что не
           открыто ничего — под ним осталась панель. Зовётся после того, как класс open
           снят или поставлен. */
        function syncOverlayState() {
            var open = !!document.querySelector('#filtersPanel.open, #sortPanel.open, .location-modal.open');
            document.body.style.overflow = open ? 'hidden' : '';
            document.body.classList.toggle('overlay-open', open);
        }

        function openFiltersModal() {
            document.getElementById('filtersPanel').classList.add('open');
            document.getElementById('modalBackdrop').classList.add('open');
            syncOverlayState();
        }

        var mobileFiltersDirty = false;
        function closeFiltersModal() {
            document.getElementById('filtersPanel').classList.remove('open');
            document.getElementById('modalBackdrop').classList.remove('open');
            syncOverlayState();

            if (mobileFiltersDirty) {
                mobileFiltersDirty = false;
                var form = document.querySelector('#filtersPanel form');
                if (form) {
                    submitFilterForm(form);
                }
            }
        }
        function isMobileFiltersOpen() {
            var panel = document.getElementById('filtersPanel');
            return !!(panel && panel.classList.contains('open'));
        }

        function applyMobileFilters() {
            mobileFiltersDirty = true;
            closeFiltersModal();
        }
        function openSortModal() {
            document.getElementById('sortPanel').classList.add('open');
            document.getElementById('modalBackdrop').classList.add('open');
            syncOverlayState();
        }
        function closeSortModal() {
            document.getElementById('sortPanel').classList.remove('open');
            document.getElementById('modalBackdrop').classList.remove('open');
            syncOverlayState();
        }

        /* Выбор места в городе: кнопка открывает модал, вкладки переключают списки.
           Варианты — ссылки, отрисованные сервером, поэтому ни загрузки, ни отправки
           формы здесь нет: клик просто уводит на адрес с выбранным местом. */
        var LOCATION_TAB_LABELS = { district: 'Районы', metro: 'Метро', beach: 'Пляжи' };
        var LOCATION_TAB_PLACEHOLDERS = {
            district: 'Название района', metro: 'Название станции', beach: 'Название пляжа'
        };

        function locationTabPanel(tab) {
            return document.querySelector('.location-modal-panel[data-tab-panel="' + tab + '"]');
        }

        function openLocationModal(tab) {
            var modal = document.getElementById('locationModal');
            if (!modal) return;
            modal.classList.add('open');
            document.getElementById('locationModalBackdrop').classList.add('open');
            syncOverlayState();
            switchLocationTab(tab);
        }

        function closeLocationModal() {
            var modal = document.getElementById('locationModal');
            if (!modal) return;
            modal.classList.remove('open');
            document.getElementById('locationModalBackdrop').classList.remove('open');
            syncOverlayState();
        }

        /* ---- Модал выбора валюты ----------------------------------------------------------
           Открывается двумя кнопками: в шапке (её видно на десктопе) и в мобильной панели
           (Footer.ascx — на телефоне шапки нет совсем, .site-header скрыта в site.css). Поэтому
           выбор и вынесен в модал, а не в выпадающий список у кнопки: у мобильной панели список
           упирался бы в край экрана, да и кнопок две, а список был бы один на обе. */
        function openCurrencyModal() {
            var modal = document.getElementById('currencyModal');
            if (!modal) return;
            modal.classList.add('open');
            document.getElementById('currencyModalBackdrop').classList.add('open');
            syncOverlayState();
        }

        function closeCurrencyModal() {
            var modal = document.getElementById('currencyModal');
            if (!modal) return;
            modal.classList.remove('open');
            document.getElementById('currencyModalBackdrop').classList.remove('open');
            syncOverlayState();
        }

        function switchLocationTab(tab) {
            // Вкладки нужной может не быть: в городе без метро её и не рисуем.
            if (!locationTabPanel(tab)) {
                var first = document.querySelector('.location-modal-panel');
                if (!first) return;
                tab = first.getAttribute('data-tab-panel');
            }

            document.querySelectorAll('.location-modal-tab').forEach(function (btn) {
                btn.classList.toggle('active', btn.getAttribute('data-tab') === tab);
            });
            document.querySelectorAll('.location-modal-panel').forEach(function (panel) {
                panel.hidden = panel.getAttribute('data-tab-panel') !== tab;
            });

            var title = document.getElementById('locationModalTitle');
            if (title) { title.textContent = LOCATION_TAB_LABELS[tab] || 'Место в городе'; }

            var search = document.getElementById('locationModalSearch');
            if (search) {
                search.placeholder = LOCATION_TAB_PLACEHOLDERS[tab] || 'Название';
                search.value = '';
                filterLocationModalList('');
                search.focus();
            }
        }

        function filterLocationModalList(query) {
            var q = (query || '').trim().toLowerCase();
            var panel = document.querySelector('.location-modal-panel:not([hidden])');
            if (!panel) return;

            var options = panel.querySelectorAll('.location-modal-option');
            for (var i = 0; i < options.length; i++) {
                // Первый вариант — "любой", его прячем только при непустом запросе.
                var text = (options[i].textContent || '').trim().toLowerCase();
                options[i].hidden = !!q && (i === 0 || text.indexOf(q) === -1);
            }
        }

        /* Выбор района/метро/пляжа. На мобильном модалка фильтров остаётся открытой, выбор
           только отмечается (mobileFiltersDirty), а применяется по кнопке "Показать" — как у
           чекбоксов. На десктопе, где модалки нет, форма отправляется сразу.
           Значения едут скрытыми полями формы (districtSelect/metroSelect/beachSelect), а не
           ссылкой: ссылка уводила бы на новую выдачу мгновенно. */
        var LOCATION_KINDS = ['district', 'metro', 'beach'];
        var LOCATION_EMPTY_LABELS = {
            district: 'Выбрать район', metro: 'Выбрать станцию', beach: 'Выбрать пляж'
        };
        var LOCATION_CHIP_PREFIX = { district: '', metro: 'метро ', beach: 'пляж ' };

        function updateLocationButton(kind, label) {
            var btn = document.querySelector('.location-filter-open-btn[data-location-kind="' + kind + '"]');
            if (btn) {
                btn.textContent = label || LOCATION_EMPTY_LABELS[kind] || 'Выбрать';
            }
        }

        function markLocationOption(kind, optionBtn) {
            var panel = document.querySelector('.location-modal-panel[data-tab-panel="' + kind + '"]');
            if (!panel) return;
            var options = panel.querySelectorAll('.location-modal-option');
            for (var i = 0; i < options.length; i++) {
                // Без выбранного варианта активен первый — "любой".
                options[i].classList.toggle('active', optionBtn ? options[i] === optionBtn : i === 0);
            }
        }

        function selectLocationValue(kind, value, label, optionBtn) {
            var hidden = document.getElementById(kind + 'Select');
            if (!hidden) return;

            hidden.value = value || '';
            updateLocationButton(kind, value ? label : '');
            markLocationOption(kind, value ? optionBtn : null);

            // Район, метро и пляж — взаимоисключающие способы указать точку (см.
            // LocationOptionUrl на сервере), поэтому остальные сбрасываем.
            LOCATION_KINDS.forEach(function (other) {
                if (other === kind) return;
                var otherHidden = document.getElementById(other + 'Select');
                if (otherHidden) { otherHidden.value = ''; }
                updateLocationButton(other, '');
                markLocationOption(other, null);
            });

            var chipHolder = document.getElementById('selectedLocationChip');
            if (chipHolder) {
                chipHolder.setAttribute('data-label', value ? ((LOCATION_CHIP_PREFIX[kind] || '') + label) : '');
            }

            closeLocationModal();
            buildActiveFilterChips();

            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }

            var form = document.querySelector('#filtersPanel form');
            if (form) { submitFilterForm(form); }
        }

        function closeAllPanels() {
            closeFiltersModal();
            closeSortModal();
            closeLocationModal();
        }

        function toggleSortDropdown(e, id) {
            e.stopPropagation();
            var dropdown = document.getElementById(id);
            var isOpen = dropdown.classList.contains('open');
            closeSortDropdowns();
            if (!isOpen) dropdown.classList.add('open');
        }
        function closeSortDropdowns() {
            document.querySelectorAll('.sort-dropdown.open').forEach(function (d) { d.classList.remove('open'); });
        }

        document.addEventListener('click', closeSortDropdowns);

        function hotelGallerySetIndex(gallery, index) {
            var track = gallery.querySelector('.hotel-gallery-track');
            var dots = gallery.querySelectorAll('.hotel-gallery-dot');
            var count = parseInt(gallery.getAttribute('data-count'), 10) || 1;

            var clamped = ((index % count) + count) % count;
            var stepPercent = 100 / count;

            if (track) {
                track.style.transform = 'translateX(-' + (clamped * stepPercent) + '%)';
            }

            var current = parseInt(gallery.getAttribute('data-index'), 10) || 0;
            if (dots[current]) { dots[current].classList.remove('is-active'); }
            if (dots[clamped]) { dots[clamped].classList.add('is-active'); }

            gallery.setAttribute('data-index', clamped);
        }

        function hotelGalleryStep(el, direction) {
            var gallery = el.closest('.hotel-gallery');
            if (!gallery) {
                return;
            }
            var current = parseInt(gallery.getAttribute('data-index'), 10) || 0;
            hotelGallerySetIndex(gallery, current + direction);
        }

        document.addEventListener('click', function (e) {
            var dot = e.target.closest('.hotel-gallery-dot');
            if (!dot) {
                return;
            }
            var gallery = dot.closest('.hotel-gallery');
            if (!gallery) {
                return;
            }
            var dots = Array.prototype.slice.call(gallery.querySelectorAll('.hotel-gallery-dot'));
            var targetIndex = dots.indexOf(dot);
            if (targetIndex === -1) {
                return;
            }
            hotelGallerySetIndex(gallery, targetIndex);
            e.stopPropagation();
        });

        var gallerySwipeJustHappened = false;

        (function () {
            var dragState = null;

            function onPointerDown(e) {
                var gallery = e.target.closest && e.target.closest('.hotel-gallery');
                if (!gallery) {
                    return;
                }
                var track = gallery.querySelector('.hotel-gallery-track');
                if (!track) {
                    return;
                }
                var point = e.touches ? e.touches[0] : e;
                var count = parseInt(gallery.getAttribute('data-count'), 10) || 1;
                dragState = {
                    gallery: gallery,
                    track: track,
                    startX: point.clientX,
                    startIndex: parseInt(gallery.getAttribute('data-index'), 10) || 0,
                    stepPercent: 100 / count,
                    width: gallery.getBoundingClientRect().width,
                    moved: false
                };
                track.style.transition = 'none';
            }

            function onPointerMove(e) {
                if (!dragState) {
                    return;
                }
                var point = e.touches ? e.touches[0] : e;
                var deltaX = point.clientX - dragState.startX;

                if (Math.abs(deltaX) > 5) {
                    dragState.moved = true;
                    if (e.cancelable) {
                        e.preventDefault();
                    }
                }

                var deltaPercent = (deltaX / dragState.width) * 100;
                dragState.track.style.transform = 'translateX(calc(-' + (dragState.startIndex * dragState.stepPercent) + '% + ' + deltaX + 'px))';
                dragState.lastDeltaPercent = deltaPercent;
            }

            function onPointerUp() {
                if (!dragState) {
                    return;
                }
                dragState.track.style.transition = '';

                var threshold = 18;
                var deltaPercent = dragState.lastDeltaPercent || 0;
                var nextIndex = dragState.startIndex;

                if (deltaPercent <= -threshold) {
                    nextIndex = dragState.startIndex + 1;
                } else if (deltaPercent >= threshold) {
                    nextIndex = dragState.startIndex - 1;
                }

                hotelGallerySetIndex(dragState.gallery, nextIndex);
                if (dragState.moved) {

                    gallerySwipeJustHappened = true;
                    setTimeout(function () { gallerySwipeJustHappened = false; }, 0);
                }
                dragState = null;
            }

            document.addEventListener('touchstart', onPointerDown, { passive: true });
            document.addEventListener('touchmove', onPointerMove, { passive: false });
            document.addEventListener('touchend', onPointerUp);
            document.addEventListener('mousedown', onPointerDown);
            document.addEventListener('mousemove', onPointerMove);
            document.addEventListener('mouseup', onPointerUp);
        })();

        document.addEventListener('click', function (e) {
            var card = e.target.closest && e.target.closest('.hotel-card');
            if (!card) return;

            // Переход делает настоящая ссылка поверх карточки (.hotel-card-link) — здесь
            // остаётся только цель Метрики, открывает браузер сам, ничего не отменяем.
            // Цель зависит от партнёра выдачи: у Островка своя (см. partnerOutboundGoal
            // в footer.js).
            //
            // Кнопка «Наличие мест» (.btn-availability) — такая же настоящая ссылка и ведёт
            // туда же. Раньше её тут не было, и клик по ней уходил ниже, в список «это не
            // переход» (там есть "a"), — цель не отправлялась вовсе. Подложка лежит под
            // кнопкой (z-index 2 в footer.css), поймать клик ей тоже нечем.
            var cardLink = e.target.closest('.hotel-card-link, .btn-availability');
            if (cardLink) {
                // В городах из HotelsDb.UsesOwnHotelPage карточка ведёт на НАШУ страницу
                // гостиницы (data-no-ajax, см. HotelCardLink в Search_yandex.aspx.vb). Это
                // не уход к партнёру, и цель «ушёл к партнёру» на нём считаться не должна:
                // иначе переход внутри сайта попадал бы в ту же статистику, что и продажа.
                if (!cardLink.hasAttribute('data-no-ajax')) {
                    reachPartnerOutboundGoal({ place: 'card', link: cardLink, card: card });
                }
                return;
            }

            // Проверка свайпа — ПОСЛЕ ссылок, а не перед всем обработчиком. Свайп отменяет
            // наш собственный переход (window.open ниже), но переход по настоящей ссылке
            // делает браузер, и он состоится в любом случае: цель про него молчать не должна.
            if (gallerySwipeJustHappened) return;

            if (e.target.closest('.wishlist-heart, .hotel-gallery-arrow, .hotel-gallery-dot, .map-pin-btn, a, button')) return;

            // Карточки локального поиска: у них вместо адреса якорь "#local-..." и подложки
            // нет — клик по ним никуда не ведёт, только подсвечивает точку на карте.
            var url = card.getAttribute('data-map-url');
            if (!url || url.charAt(0) === '#') return;

            reachPartnerOutboundGoal({ place: 'card', url: url, card: card });
            window.open(url, '_blank', 'noopener');
        });

        var ajaxNavInProgress = false;

        var ajaxPendingUrl = null;
        var ajaxPendingPushState = true;
        var ajaxPendingSkipScroll = false;

        function ajaxFetchUrl(url) {
            /* Поиск Островка на первом ответе страницы отложен (см. OstrovokDeferred в
               Search_yandex.aspx.vb) — этот признак говорит серверу, что запрос уже второй и
               выдачу нужно собрать. Добавляем его ко всякому ajax-переходу, а не только к
               первой дозагрузке: по ссылкам фильтров, сортировки и страниц адрес приходит без
               него, и ответ снова оказался бы пустым — скелетон, который уже ничем не
               сменится (скрипт из innerHTML браузер не выполняет). В историю уходит исходный
               адрес, без этого признака: ссылкой на выдачу делятся. Для Яндекса параметр
               ничего не значит и просто игнорируется. */
            if (url.indexOf('ostrovok=1') !== -1) {
                return url;
            }
            return url + (url.indexOf('?') === -1 ? '?' : '&') + 'ostrovok=1';
        }

        function buildSkeletonCards(count) {
            // Разметка повторяет настоящую карточку: .hotel-photo и .hotel-card-body — те же
            // классы, поэтому скелетон сам получает нужную раскладку (фото слева на
            // десктопе, сверху на мобильном) и ту же высоту. Раньше тут был плоский список
            // блоков, и после перехода карточек на горизонтальную раскладку строки
            // скелетона вставали в ряд с картинкой, а не под ней.
            var card = '<div class="hotel-card skeleton-card">' +
                '<div class="hotel-photo skeleton-block"></div>' +
                '<div class="hotel-card-body">' +
                '<div class="skeleton-block skeleton-line skeleton-title"></div>' +
                '<div class="skeleton-block skeleton-line skeleton-sub"></div>' +
                '<div class="skeleton-block skeleton-line skeleton-price"></div>' +
                '</div>' +
                '</div>';
            return new Array(count).fill(card).join('');
        }

        function showListSkeleton(region) {
            var list = region.querySelector('.hotel-list');
            if (list) {
                list.innerHTML = buildSkeletonCards(6);
            }
        }

        // Следующая серверная страница дописывается к списку при приближении к его концу.
        // «Показать ещё» остаётся ручным способом загрузить порцию, а номера страниц
        // заменяют выдачу через ajaxNavigate. Без fetch кнопка остаётся обычной ссылкой.
        // ENDLESS_BATCH соответствует размеру порции и нужен для скелетонов.
        var ENDLESS_BATCH = 20;

        var endlessBusy = false;
        var endlessStopped = false;
        var endlessObserver = null;
        var endlessSeen = {};

        function endlessMoreBox() {
            var region = document.getElementById('ajaxRegion');

            return region ? region.querySelector('.hotel-more') : null;
        }

        function endlessNextLink() {
            var box = endlessMoreBox();

            return box ? box.querySelector('a[data-page-next][href]') : null;
        }

        function endlessAppend(url) {
            var region = document.getElementById('ajaxRegion');

            if (!region || endlessBusy || endlessStopped || !url || endlessSeen[url]) {
                return;
            }

            var list = region.querySelector('.hotel-list');

            if (!list) {
                return;
            }

            endlessSeen[url] = true;
            endlessBusy = true;

            var box = endlessMoreBox();

            if (box) {
                box.classList.add('is-loading');
            }

            list.insertAdjacentHTML('beforeend', buildSkeletonCards(ENDLESS_BATCH));

            fetch(endlessFetchUrl(url), { credentials: 'same-origin' })
                .then(function (resp) {
                    if (!resp.ok) { throw new Error('http ' + resp.status); }
                    return resp.text();
                })
                .then(function (html) {
                    var doc = new DOMParser().parseFromString(html, 'text/html');
                    var freshList = doc.querySelector('#ajaxRegion .hotel-list');

                    if (!freshList) {
                        throw new Error('hotel list missing');
                    }

                    endlessClearSkeletons(list);

                    while (freshList.firstChild) {
                        list.appendChild(freshList.firstChild);
                    }

                    var freshBox = doc.querySelector('#ajaxRegion .hotel-more');

                    if (box && box.parentNode) {
                        if (freshBox) {
                            box.innerHTML = freshBox.innerHTML;
                        } else {
                            box.parentNode.removeChild(box);
                            endlessStopped = true;
                        }
                    }

                    var pager = region.querySelector('.pager');
                    var freshPager = doc.querySelector('#ajaxRegion .pager');

                    if (pager) {
                        if (freshPager) {
                            pager.innerHTML = freshPager.innerHTML;
                        } else if (pager.parentNode) {
                            pager.parentNode.removeChild(pager);
                            endlessStopped = true;
                        }
                    }

                    var info = region.querySelector('.pager-info');
                    var freshInfo = doc.querySelector('#ajaxRegion .pager-info');

                    if (info && freshInfo) {
                        info.innerHTML = freshInfo.innerHTML;
                    }

                    endlessAfterAppend();
                })
                .catch(function () {
                    delete endlessSeen[url];
                    window.location.href = url;
                })
                .finally(function () {
                    endlessClearSkeletons(list);

                    var stillThere = endlessMoreBox();

                    if (stillThere) {
                        stillThere.classList.remove('is-loading');
                    }

                    endlessBusy = false;
                    initEndlessList();
                });
        }

        function endlessClearSkeletons(list) {
            var ghosts = list.querySelectorAll('.skeleton-card');

            for (var i = 0; i < ghosts.length; i++) {
                if (ghosts[i].parentNode) {
                    ghosts[i].parentNode.removeChild(ghosts[i]);
                }
            }
        }

        function initEndlessList() {
            if (endlessObserver) {
                endlessObserver.disconnect();
                endlessObserver = null;
            }

            if (!window.IntersectionObserver || !window.fetch || endlessStopped) {
                return;
            }

            var box = endlessMoreBox();

            if (!box || !endlessNextLink()) {
                return;
            }

            endlessObserver = new IntersectionObserver(function (entries) {
                for (var i = 0; i < entries.length; i++) {
                    if (!entries[i].isIntersecting) {
                        continue;
                    }

                    var next = endlessNextLink();

                    if (next) {
                        endlessAppend(next.getAttribute('href'));
                    }

                    return;
                }
            }, { rootMargin: '0px 0px 700px 0px' });

            endlessObserver.observe(box);
        }

        // Дописанным карточкам отдельной подготовки не нужно: сердечки избранного и
        // кнопку «На карте» им ставят wishlist.js и map-fullscreen-claude.js сами —
        // они следят за разметкой (MutationObserver). Ползунок цены и форма поиска лежат
        // вне списка и от дописанных карточек не зависят.
        //
        // Функция всё равно есть и зовётся: на лендинге в ней два вызова (вид списка и
        // ленивые фотографии), и пусть у одинакового кода будет одинаковая форма.
        function endlessAfterAppend() {
        }

        // Адрес следующей страницы для запроса. Здесь обязателен ostrovok=1 (ajaxFetchUrl
        // выше): без этого признака отложенный поиск Островка ответил бы пустым
        // скелетоном, который уже ничем не сменится. На лендинге такая же функция отдаёт
        // адрес как есть — отличие двух копий ровно в этой строке.
        function endlessFetchUrl(url) {
            return ajaxFetchUrl(url);
        }

        // Выдачу подменили целиком (фильтры, сортировка, страница нажатием) — счёт
        // дозагрузки начинается заново.
        function resetEndlessList() {
            endlessSeen = {};
            endlessStopped = false;
            endlessBusy = false;
            initEndlessList();
        }

        function ajaxNavigate(url, pushState, skipScroll) {
            var region = document.getElementById('ajaxRegion');
            if (!region) {
                return;
            }
            if (ajaxNavInProgress) {
                ajaxPendingUrl = url;
                ajaxPendingPushState = pushState;
                ajaxPendingSkipScroll = skipScroll;
                return;
            }
            ajaxNavInProgress = true;
            region.classList.add('ajax-loading');
            showListSkeleton(region);

            fetch(ajaxFetchUrl(url), { credentials: 'same-origin' })
                .then(function (resp) {
                    if (!resp.ok) { throw new Error('http ' + resp.status); }
                    return resp.text();
                })
                .then(function (html) {
                    var parser = new DOMParser();
                    var doc = parser.parseFromString(html, 'text/html');
                    var newRegion = doc.getElementById('ajaxRegion');

                    if (!newRegion) {

                        window.location.href = url;
                        return;
                    }

                    region.innerHTML = newRegion.innerHTML;

                    // Форма поиска — вне #ajaxRegion, сама она не обновляется. Без этого
                    // её скрытые поля остаются от первой загрузки страницы: сменили
                    // фильтр или выбрали метро, а "Найти" отправляет прежний набор
                    // (см. yaSyncSearchForm в search-form.js).
                    if (typeof yaSyncSearchForm === 'function') {
                        yaSyncSearchForm(doc);
                    }

                    var newTitle = doc.querySelector('title');
                    if (newTitle) {
                        document.title = newTitle.textContent;
                    }

                    initPriceSliderDisplay();
                    resetEndlessList();

                    if (pushState !== false) {
                        history.pushState({ ajaxUrl: url }, '', url);
                    }

                    /* Первая дозагрузка выдачи — не переход: человек открыл страницу и
                       смотрит на неё сверху, прокрутка к списку выглядела бы как самовольный
                       скачок. См. вызов с skipScroll в бутстрапе Островка. */
                    if (!skipScroll) {
                        region.scrollIntoView({ behavior: 'smooth', block: 'start' });
                    }
                })
                .catch(function () {

                    window.location.href = url;
                })
                .finally(function () {
                    region.classList.remove('ajax-loading');
                    ajaxNavInProgress = false;

                    if (ajaxPendingUrl) {
                        var nextUrl = ajaxPendingUrl;
                        var nextPushState = ajaxPendingPushState;
                        var nextSkipScroll = ajaxPendingSkipScroll;
                        ajaxPendingUrl = null;
                        ajaxNavigate(nextUrl, nextPushState, nextSkipScroll);
                    }
                });
        }

        document.addEventListener('DOMContentLoaded', initEndlessList);

        document.addEventListener('click', function (e) {
            var link = e.target.closest('#ajaxRegion a[href]');
            if (!link) {
                return;
            }

            if (link.target === '_blank' || link.hasAttribute('target')) {
                return;
            }

            // data-no-ajax — ссылка на другую страницу сайта, подменять ею выдачу нельзя.
            // Так помечены карточки городов из HotelsDb.UsesOwnHotelPage: они ведут на
            // /hotel/{id}, а там никакого #ajaxRegion нет, и подмена кончилась бы пустым
            // местом вместо выдачи. Тот же признак и по той же причине понимает landing.js.
            if (link.hasAttribute('data-no-ajax')) {
                return;
            }
            if (link.closest('.hotel-more') && link.hasAttribute('data-page-next') && window.fetch) {
                e.preventDefault();
                endlessAppend(link.getAttribute('href'));
                return;
            }
            var href = link.getAttribute('href');
            if (href && href.charAt(0) !== '#') {
                e.preventDefault();
                ajaxNavigate(href, true);

                /* Панели закрываем все разом. Сами они живут внутри #ajaxRegion и после
                   подмены приходят закрытыми, но затемнение (#modalBackdrop) лежит выше
                   региона и оставалось висеть: экран после выбора станции выглядел
                   замершим — серая страница, по которой ничего не нажимается. Заодно
                   возвращается прокрутка body. */
            /* Отложенный выбор фильтров на мобильном (mobileFiltersDirty) снимаем: человек
               вместо "Показать" пошёл по другой ссылке, и закрытие панели иначе отправило бы
               форму вдогонку — два перехода подряд. */
            mobileFiltersDirty = false;
                closeAllPanels();
                closeSortDropdowns();
            }
        });

        document.addEventListener('submit', function (e) {
            var form = e.target;
            if (form.closest && form.closest('#ajaxRegion') && form.method && form.method.toLowerCase() === 'get') {
                e.preventDefault();
                var params = new URLSearchParams(new FormData(form)).toString();
                var action = form.getAttribute('action') || window.location.pathname;
                var url = action + (params ? '?' + params : '');
                ajaxNavigate(url, true);
                closeFiltersModal();
            }
        });

        var filterDebounceTimer = null;

        function submitFilterForm(form) {
            if (typeof form.requestSubmit === 'function') {
                form.requestSubmit();
            } else {

                var evt = document.createEvent('Event');
                evt.initEvent('submit', true, true);
                form.dispatchEvent(evt);
            }
        }

        document.addEventListener('change', function (e) {
            var el = e.target;
            var form = el.closest && el.closest('#ajaxRegion form');
            if (!form) {
                return;
            }

            if (el.tagName === 'SELECT' || el.type === 'checkbox' || el.type === 'radio') {
                if (el.type === 'checkbox') {
                    buildActiveFilterChips();
                }
                if (isMobileFiltersOpen()) {
                    mobileFiltersDirty = true;
                    return;
                }
                submitFilterForm(form);
            }
        });

        document.addEventListener('input', function (e) {
            var el = e.target;
            if (el.tagName !== 'INPUT' || el.type !== 'text') {
                return;
            }
            var form = el.closest && el.closest('#ajaxRegion form');
            if (!form) {
                return;
            }
            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }
            if (filterDebounceTimer) {
                clearTimeout(filterDebounceTimer);
            }
            filterDebounceTimer = setTimeout(function () {
                submitFilterForm(form);
            }, 700);
        });

        function updatePriceSliderVisuals(triggeredBy) {
            var minInput = document.getElementById('priceRangeMin');
            var maxInput = document.getElementById('priceRangeMax');
            var fill = document.getElementById('priceSliderFill');
            var fromDisplay = document.getElementById('priceFromDisplay');
            var toDisplay = document.getElementById('priceToDisplay');
            var minHidden = document.getElementById('priceMinHidden');
            var maxHidden = document.getElementById('priceMaxHidden');
            if (!minInput || !maxInput) {
                return null;
            }

            var min = parseInt(minInput.min, 10);
            var max = parseInt(minInput.max, 10);
            var minVal = parseInt(minInput.value, 10);
            var maxVal = parseInt(maxInput.value, 10);

            if (minVal > maxVal) {
                if (triggeredBy === minInput) {
                    minVal = maxVal;
                    minInput.value = minVal;
                } else {
                    maxVal = minVal;
                    maxInput.value = maxVal;
                }
            }

            var minPercent = ((minVal - min) / (max - min)) * 100;
            var maxPercent = ((maxVal - min) / (max - min)) * 100;
            fill.style.left = minPercent + '%';
            fill.style.right = (100 - maxPercent) + '%';

            // Только число: валюта вынесена в подпись группы ("Цена за ночь, ₽"). На краю
            // диапазона поле пустое — граница не задана, ровно как в скрытых
            // pricemin/pricemax ниже. Поле, в котором сейчас набирают, не трогаем — иначе
            // форматирование перебивало бы ввод на каждом нажатии клавиши; значение
            // вернётся ему по blur.
            if (fromDisplay !== document.activeElement) {
                fromDisplay.value = minVal > min ? minVal.toLocaleString('ru-RU') : '';
            }
            if (toDisplay !== document.activeElement) {
                toDisplay.value = maxVal < max ? maxVal.toLocaleString('ru-RU') : '';
            }

            // Крестик показываем только там, где значение реально задано: на краю
            // диапазона сбрасывать нечего.
            var clearMin = document.querySelector('.price-box-clear[data-price-clear="min"]');
            var clearMax = document.querySelector('.price-box-clear[data-price-clear="max"]');
            if (clearMin) { clearMin.hidden = minVal <= min; }
            if (clearMax) { clearMax.hidden = maxVal >= max; }

            minHidden.value = minVal > min ? minVal : '';
            maxHidden.value = maxVal < max ? maxVal : '';

            return minInput;
        }

        function handlePriceSliderInput(e) {
            var el = e.target;
            if (el.id !== 'priceRangeMin' && el.id !== 'priceRangeMax') {
                return;
            }

            updatePriceSliderVisuals(el);
            buildActiveFilterChips();

            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }

            var form = el.closest && el.closest('#ajaxRegion form');
            if (form) {
                if (filterDebounceTimer) {
                    clearTimeout(filterDebounceTimer);
                }
                filterDebounceTimer = setTimeout(function () {
                    submitFilterForm(form);
                }, 400);
            }
        }

        document.addEventListener('input', handlePriceSliderInput);

        // ---- Ввод цены руками в поля над ползунком (как на лендинге, см. landing.js) ----

        function priceBoxTargets(el) {
            if (el.id === 'priceFromDisplay') {
                return { range: document.getElementById('priceRangeMin'), isMin: true };
            }
            if (el.id === 'priceToDisplay') {
                return { range: document.getElementById('priceRangeMax'), isMin: false };
            }
            return null;
        }

        function handlePriceBoxInput(e) {
            var el = e.target;
            var target = priceBoxTargets(el);
            if (!target || !target.range) {
                return;
            }

            var min = parseInt(target.range.min, 10);
            var max = parseInt(target.range.max, 10);

            // Из набранного берём только цифры: в поле остаются пробелы-разделители,
            // пока идёт правка.
            var digits = el.value.replace(/\D+/g, '');
            // Пустое поле — это край диапазона: слева 0, справа "без верхней границы".
            var value = digits === '' ? (target.isMin ? min : max) : parseInt(digits, 10);
            if (value < min) { value = min; }
            if (value > max) { value = max; }

            target.range.value = value;
            updatePriceSliderVisuals(target.range);
            buildActiveFilterChips();

            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }

            var form = el.closest && el.closest('#ajaxRegion form');
            if (form) {
                if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
                // Пауза больше, чем у ползунка: набор числа с клавиатуры идёт медленнее,
                // чем перетаскивание, и на каждой цифре перезапрашивать выдачу незачем.
                filterDebounceTimer = setTimeout(function () { submitFilterForm(form); }, 700);
            }
        }

        document.addEventListener('input', handlePriceBoxInput);

        // Крестик в поле — сброс этой границы к краю диапазона. Применяем сразу, без
        // паузы: это разовое действие, а не набор текста.
        document.addEventListener('click', function (e) {
            var btn = e.target.closest && e.target.closest('.price-box-clear');
            if (!btn) {
                return;
            }

            var isMin = btn.getAttribute('data-price-clear') === 'min';
            var range = document.getElementById(isMin ? 'priceRangeMin' : 'priceRangeMax');
            if (!range) {
                return;
            }

            range.value = isMin ? range.min : range.max;
            updatePriceSliderVisuals(null);
            buildActiveFilterChips();

            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }

            var form = btn.closest && btn.closest('#ajaxRegion form');
            if (form) {
                if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
                submitFilterForm(form);
            }
        });

        // По уходу из поля возвращаем ему форматированный вид (во время набора не трогали).
        document.addEventListener('blur', function (e) {
            if (priceBoxTargets(e.target)) { updatePriceSliderVisuals(null); }
        }, true);

        // Enter в поле цены — применить сразу, не дожидаясь паузы.
        document.addEventListener('keydown', function (e) {
            if (e.key !== 'Enter' || !priceBoxTargets(e.target)) {
                return;
            }
            e.preventDefault();
            e.target.blur();

            if (isMobileFiltersOpen()) {
                mobileFiltersDirty = true;
                return;
            }

            var form = e.target.closest && e.target.closest('#ajaxRegion form');
            if (form) {
                if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
                submitFilterForm(form);
            }
        });

        function initPriceSliderDisplay() {
            updatePriceSliderVisuals(null);
            buildActiveFilterChips();
        }

        function buildActiveFilterChips() {
            var containers = document.querySelectorAll('.active-filters-bar');
            if (!containers.length) {
                return;
            }
            var form = document.querySelector('#filtersPanel form');
            containers.forEach(function (c) { c.innerHTML = ''; });
            if (!form) {
                containers.forEach(function (c) { c.classList.remove('has-chips'); });
                return;
            }

            var chips = [];

            var locationChip = document.getElementById('selectedLocationChip');
            var locationLabel = locationChip ? (locationChip.getAttribute('data-label') || '') : '';
            if (locationLabel) {
                chips.push({
                    text: locationLabel,
                    onRemove: function () {
                        ajaxNavigate(locationChip.getAttribute('data-clear-url'), true);
                    }
                });
            }

            form.querySelectorAll('input[type="checkbox"]:checked').forEach(function (input) {
                var label = input.closest('label');
                var textEl = label && label.querySelector('.amenity-checkbox-text');
                var text = textEl ? textEl.textContent.trim() : input.value;
                chips.push({
                    text: text,
                    onRemove: function () {
                        input.checked = false;
                        buildActiveFilterChips();
                        submitFilterForm(form);
                    }
                });
            });

            var minHidden = document.getElementById('priceMinHidden');
            var maxHidden = document.getElementById('priceMaxHidden');
            if (minHidden && maxHidden && (minHidden.value || maxHidden.value)) {
                var minInput = document.getElementById('priceRangeMin');
                var maxInput = document.getElementById('priceRangeMax');
                /* Знак валюты — тот же, что в подписи фильтра: у выдачи Островка она
                   выбирается в сайдбаре (см. PriceFilterCurrencySymbol). */
                var curSign = '<%= H(PriceFilterCurrencySymbol()) %>';
                var fromText = minHidden.value ? (parseInt(minHidden.value, 10).toLocaleString('ru-RU') + ' ' + curSign) : ('0 ' + curSign);
                var toText = maxHidden.value ? (parseInt(maxHidden.value, 10).toLocaleString('ru-RU') + ' ' + curSign) : 'без лимита';
                chips.push({
                    text: 'Цена: ' + fromText + ' – ' + toText,
                    onRemove: function () {
                        if (minInput) { minInput.value = minInput.min; }
                        if (maxInput) { maxInput.value = maxInput.max; }
                        updatePriceSliderVisuals(null);
                        buildActiveFilterChips();
                        submitFilterForm(form);
                    }
                });
            }

            if (chips.length === 0) {
                containers.forEach(function (c) { c.classList.remove('has-chips'); });
                return;
            }
            containers.forEach(function (c) { c.classList.add('has-chips'); });

            containers.forEach(function (container) {
                chips.forEach(function (chip) {
                    var el = document.createElement('button');
                    el.type = 'button';
                    el.className = 'active-filter-chip';
                    el.setAttribute('aria-label', 'Убрать фильтр: ' + chip.text);

                    var label = document.createElement('span');
                    label.textContent = chip.text;
                    el.appendChild(label);

                    var x = document.createElement('span');
                    x.className = 'active-filter-chip-x';
                    x.setAttribute('aria-hidden', 'true');
                    x.textContent = '×';
                    el.appendChild(x);

                    el.addEventListener('click', function () { chip.onRemove(); });
                    container.appendChild(el);
                });
            });
        }

        window.addEventListener('popstate', function (e) {
            if (window.__hotelMapOverlayOpen || window.__hotelDrawerOpen || (e.state && e.state.hotelMapOpen)) return;
            ajaxNavigate(window.location.href, false);
        });

        document.addEventListener('DOMContentLoaded', initPriceSliderDisplay);

        /* Выдача Островка: сервер отдал страницу без списка, живой запрос к партнёру делает
           этот второй заход (ajaxFetchUrl добавляет ему ostrovok=1). Запускается сразу, на
           разборе скрипта, а не по DOMContentLoaded: ajaxNavigate первым делом рисует
           скелетоны, и чем раньше это случится, тем меньше пустого места видно. Адрес в
           истории не меняем (pushState=false) и к списку не прокручиваем (skipScroll=true) —
           человек никуда не переходил, страница только дозагружается. */
        var ostrovokDeferred = <%= If(OstrovokDeferred, "true", "false") %>;
        if (ostrovokDeferred) {
            ajaxNavigate(window.location.href, false, true);
        }
</script>

    <script type="text/javascript"><%= MapTempScript() %></script>
    <%-- Карта во весь экран (map-fullscreen-claude.js) — самый большой скрипт сайта, около
         104 КБ, и на загрузке он не нужен вовсе: всё, что он делает сразу, — дорисовывает
         кнопку "На карте" в карточках и вешает обработчик на "Показать на карте". Пока он
         стоял обычным тегом, его разбор и выполнение попадали в Total Blocking Time (в
         Lighthouse это же было видно как "Reduce unused JavaScript — 108 КиБ").

         Теперь он грузится после события load, в простое главного потока. Если человек
         успел нажать на карту раньше — грузим немедленно, перехватив pointerdown на фазе
         погружения: обработчик самого скрипта к этому моменту ещё не навешен, поэтому
         первый клик иначе пропал бы. --%>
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
                if (t && t.closest && t.closest('#showmap, #showmap_static, .map-pin-btn')) {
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
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>


<% If ChatButtonVisible() Then %>
    <%-- Та же кнопка, что на лендинге; стили общие, в footer.css. Модификатора
         --stacked здесь нет: кнопки помощника по подбору (.as-button), над которой на
         лендинге приходится вставать, на этой странице не бывает.

         rel="nofollow" не ставим: страница /chat открыта поиску (index, follow), и ссылка
         на неё должна считаться наравне с остальными. --%>
    <a href="<%= H(ChatHref()) %>" class="chat-fab"
       aria-label="Открыть ИИ-помощника по подбору жилья">
        <span class="chat-fab-bubble" aria-hidden="true">Я ИИ-помощник Hotel24. Подскажу, где остановиться — спросите про город, район и даты.</span>
        <span class="chat-fab-circle">
            <%-- Значок свой, а не чужой талисман: это облачко разговора с крышей дома
                 внутри — ровно то, чем занят помощник. --%>
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"
                 stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
                <path d="M8.4 12.2 12 9.3l3.6 2.9" />
                <path d="M9.6 11.8v3.1h4.8v-3.1" />
            </svg>
            <span class="chat-fab-label">ИИ</span>
        </span>
    </a>
    <% End If %>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <%-- Отправка запроса в кабинет. Ответ — JSON ручки /searches.ashx; адрес строчными
         буквами, иначе правило Lowercase_urls отдаст 301 и POST потеряется. --%>
    <% If CanWatchPrice Then %>
    <script>
        (function () {
            var btn = document.getElementById("watchPrice");
            var note = document.getElementById("watchPriceNote");
            if (!btn) { return; }

            btn.addEventListener("click", function () {
                btn.disabled = true;

                var body = "action=save" +
                    "&fk=" + encodeURIComponent(btn.getAttribute("data-fk") || "") +
                    "&city=" + encodeURIComponent(btn.getAttribute("data-city") || "") +
                    "&checkin=" + encodeURIComponent(btn.getAttribute("data-checkin") || "") +
                    "&checkout=" + encodeURIComponent(btn.getAttribute("data-checkout") || "") +
                    "&adults=" + encodeURIComponent(btn.getAttribute("data-adults") || "") +
                    "&url=" + encodeURIComponent(location.pathname + location.search);

                var x = new XMLHttpRequest();
                x.open("POST", "/searches.ashx", true);
                x.setRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                x.onload = function () {
                    var answer = null;
                    try { answer = JSON.parse(x.responseText); } catch (e) { }

                    if (answer && answer.ok) {
                        btn.textContent = "Следим за ценой";
                        if (note) { note.textContent = "Запрос сохранён — цена будет видна в кабинете."; }
                    } else {
                        btn.disabled = false;
                        if (note) { note.textContent = (answer && answer.message) ? answer.message : "Сохранить не получилось."; }
                    }
                };
                x.onerror = function () {
                    btn.disabled = false;
                    if (note) { note.textContent = "Сохранить не получилось."; }
                };
                x.send(body);
            });
        })();
    </script>
    <% End If %>
</body>
</html>
