<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Landing.aspx.vb" Inherits="Landing" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<%-- landing-scale уменьшает весь лендинг на 10%: см. footer.css. Класс стоит на
     html, потому что меняется размер шрифта КОРНЯ, от которого считаются все rem. --%>
<html lang="ru" class="landing-scale">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= GetPageTitle() %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <%-- Превью ссылки в Facebook, Instagram, Messenger, Telegram и WhatsApp. До 05.12.2026
         тегов не было вовсе, и опубликованная ссылка выглядела серой строкой без картинки.
         Картинка — фото города, если оно лежит в /images/cities (файлы называются по
         city_id), иначе общая картинка сайта: её же получают города без фото и служебные
         страницы. Размеры не указываем: у фото городов 960×640, у общей 1200×630, а
         неверно указанная ширина заставляет Facebook отбросить картинку целиком. --%>
    <meta property="og:type" content="website" />
    <meta property="og:site_name" content="Hotel24" />
    <meta property="og:locale" content="ru_RU" />
    <meta property="og:title" content="<%= H(TextForSocial(GetPageTitle())) %>" />
    <meta property="og:description" content="<%= H(TextForSocial(GetPageDescription())) %>" />
    <meta property="og:url" content="https://www.hotel24.ru<%= H(CanonicalLinkPath()) %>" />
    <meta property="og:image" content="<%= H(SocialImageUrl()) %>" />
    <meta name="twitter:card" content="summary_large_image" />
    <meta name="twitter:title" content="<%= H(TextForSocial(GetPageTitle())) %>" />
    <meta name="twitter:description" content="<%= H(TextForSocial(GetPageDescription())) %>" />
    <meta name="twitter:image" content="<%= H(SocialImageUrl()) %>" />
    <%-- Обычно это адрес самой страницы (CanonicalPath), но у лендинга ресторана, если в
         городе есть одноимённые записи, — адрес той из них, у которой id больше: см.
         Landing.aspx.vb.CanonicalLinkPath. Отдельная функция, а не CanonicalPath, потому
         что по CanonicalPath страница делает 301 и строит собственные ссылки. --%>
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalLinkPath()) %>" />
    <%-- Валюта цен этой страницы — только у лендингов Островка: у остальных цена приходит
         из своего источника в своей валюте, и выбирать там нечего. Видно в исходнике
         страницы, и по нему проверяется главное: та ли валюта подставилась по стране
         (см. SelectedOstrovokCurrency). Служебный счётчик внизу страницы говорит вдобавок,
         по какой валюте отбиралась сама выдача. --%>
    <% If UsesOstrovokFeed() Then %>
    <meta name="price-currency" content="<%= H(SelectedOstrovokCurrency()) %>" />
    <% End If %>
    <%-- Страница без единого отеля (и без выбранных фильтров) в индексе не нужна, см.
         Landing.aspx.vb.IsNoIndex. follow оставляем: ссылки с неё обходятся дальше.

         Больше ни по какому поводу тега robots здесь нет: вторая и дальше страницы выдачи
         (?page=2) раньше тоже отдавали noindex, теперь страницы со строкой запроса от
         индексации не закрываются — решение владельца. --%>
    <%-- Украинские лендинги — noindex, nofollow (решение владельца 20.12.2026). --%>
    <% If IsUkraineLanding() Then %>
    <meta name="robots" content="noindex, nofollow" />
    <% ElseIf IsNoIndex() Then %>
    <meta name="robots" content="noindex, follow" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <link rel="stylesheet" href="/flaticon/flaticon.css" media="print" onload="this.media='all'" />
    <noscript><link rel="stylesheet" href="/flaticon/flaticon.css" /></noscript>
    <%-- Кнопка «На карте» в карточках отелей убрана по решению владельца (08.12.2026).
         Её вставляет скрипт карты в строку с расстоянием (enhanceCard в
         map-fullscreen-yandex.js: .map-pin-row > .map-pin-btn), поэтому гасим её здесь,
         а не в самом скрипте: кнопка «Показать на карте» над выдачей — отдельная
         (.show-map-btn) и остаётся на месте. --%>
    <style>
        .hotel-card .map-pin-row .map-pin-btn { display: none; }
    </style>
</head>
<body class="landing-page<%= If(IsOnlineActionRequest(), " action-online", "") %>">
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
            <%-- Кнопка валюты. Сам выбор — в модале ниже (openCurrencyModal), а не в
                 выпадающем списке у кнопки: на телефоне этой шапки не видно совсем
                 (.site-header скрыта в site.css при ширине до 760px), и кнопка там своя — в
                 мобильной панели, см. Footer.ascx. Модал один на обе кнопки. --%>
            <% If UsesOstrovokFeed() Then %>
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

    <%-- Выбор валюты на лендинге — не переключатель, а переход в поиск. Самой странице
         менять валюту не из чего: цены в карточках наполовину живые, наполовину из выгрузки
         фида, а у фидовой валюта своя и пересчитать её нечем. Поиск же спрашивает цены у
         партнёра на конкретные даты и сразу в нужной валюте — там выбор настоящий.

         Поэтому варианты — кнопки формы, а не ссылки: страница поиска принимает параметры
         только со своей подписью, а подпись выдаётся в ответ на отправку формы (см.
         BuildSignedSearchUrl в Search_yandex.aspx.vb). Подписанный адрес нельзя собрать
         здесь, и собирать его руками не нужно. Даты — те же сутки "завтра-послезавтра", на
         которые считаются живые цены этой страницы.

         Модал стоит здесь, а не внутри шапки: кнопок у него две (шапка и мобильная панель),
         и обе лежат в разных местах страницы. --%>
    <% If UsesOstrovokFeed() Then %>
    <div id="currencyModalBackdrop" class="modal-backdrop" onclick="closeCurrencyModal()"></div>
    <div class="location-modal" id="currencyModal" role="dialog" aria-modal="true" aria-label="Валюта цен">
        <div class="location-modal-header">
            <span>Валюта цен</span>
            <button type="button" class="btn-close-filters" onclick="closeCurrencyModal()" aria-label="Закрыть">×</button>
        </div>
        <div class="location-modal-hint">Цены пересчитает поиск: выбор валюты открывает выдачу по этому городу на те же даты.</div>
        <div class="location-modal-panel">
            <div class="location-modal-list">
                <form method="post" action="/online">
                    <input type="hidden" name="lat" value="<%= H(Coord(ResolvedLat)) %>" />
                    <input type="hidden" name="lng" value="<%= H(Coord(ResolvedLng)) %>" />
                    <input type="hidden" name="loc" value="<%= H(CurrencySearchLocationText()) %>" />
                    <input type="hidden" name="checkin" value="<%= H(CurrencySearchCheckIn()) %>" />
                    <input type="hidden" name="checkout" value="<%= H(CurrencySearchCheckOut()) %>" />
                    <input type="hidden" name="adults" value="2" />
                    <input type="hidden" name="ya" value="1" />
                    <% For Each currencyOption As KeyValuePair(Of String, String) In OstrovokCurrencyOptions %>
                    <button type="submit" name="cur" value="<%= H(currencyOption.Key) %>"
                            class="location-modal-option<%= If(currencyOption.Key = SelectedOstrovokCurrency(), " active", "") %>"><%= H(currencyOption.Value) %></button>
                    <% Next %>
                </form>
            </div>
        </div>
    </div>
    <% End If %>

    <div class="container" id="landingLayout">
        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <h1><%= GetPageTitle() %></h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% Else %>

        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="mobile-toolbar">
            <%-- Те же две кнопки убираются вместе с панелями, которые они открывают. --%>
            <% If Not IsEmptyUnfilteredResult() Then %>
            <button type="button" class="mobile-toolbar-btn" onclick="openSortModal()">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">↓↑</span>
                Сортировать
            </button>
            <button type="button" class="mobile-toolbar-btn" onclick="openFiltersModal()">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">☰</span>
                Фильтры
            </button>
            <% End If %>

            <button type="button" class="mobile-toolbar-btn" id="showmap_static">
                <span class="mobile-toolbar-btn-icon" aria-hidden="true">🗺</span>
                Карта
            </button>
        </div>

        <div id="activeFiltersBarMobile" class="active-filters-bar active-filters-bar-mobile"></div>

        <%-- data-landing-region — признак, что это выдача лендинга, а не поиска. На
             /online регион называется так же, но адрес там подписан (см.
             SearchUrlSignature), и дописывать к нему параметры нельзя: подпись
             перестанет сходиться и страница уедет на главную. См. applySavedStay
             в landing.js. --%>
        <div class="page-layout" id="ajaxRegion" data-landing-region="1">
            <%-- Пустая выдача без выбранных фильтров — ни сортировки, ни фильтров на странице
                 нет вовсе (см. IsEmptyUnfilteredResult): сортировать и фильтровать нечего.
                 Панели именно не выводятся, а не прячутся стилем: иначе мобильные кнопки
                 открывали бы пустые модалки. Обработчики в landing.js к их отсутствию
                 готовы — там проверка на null. --%>
            <% If Not IsEmptyUnfilteredResult() Then %>
            <aside class="sidebar" id="sortPanel">
                <div class="sidebar-mobile-header">
                    <span>Сортировка</span>
                    <button type="button" class="btn-close-filters" onclick="closeSortModal()" aria-label="Закрыть">×</button>
                </div>
                <div class="sort-panel-list">
                    <a rel="nofollow" class="<%= If(CurrentSortKey() = "distance", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("distance") %>">Ближе</a>
                    <a rel="nofollow" class="<%= If(CurrentSortKey() = "distance_desc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("distance_desc") %>">Дальше</a>
                    <a rel="nofollow" class="<%= If(CurrentSortKey() = "price_asc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("price_asc") %>">Дешевле</a>
                    <a rel="nofollow" class="<%= If(CurrentSortKey() = "price_desc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("price_desc") %>">Дороже</a>
                </div>
            </aside>

            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Фильтры</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>
                <form method="get" action="<%= H(CanonicalPath()) %>">

                    <%-- Выбранная валюта. Переключатель стоит в шапке, то есть вне формы, а
                         форма отправляется методом GET и уносит только свои поля — без этого
                         смена любого фильтра сбрасывала бы валюту к настроечной. --%>
                    <% If UsesOstrovokFeed() Then %>
                    <input type="hidden" name="cur" value="<%= QH("cur") %>" />
                    <% End If %>

                    <button type="button" class="filter-map-icon-btn" id="showmap" title="Показать на карте" aria-label="Показать на карте">
                        📍
                        <span>Показать на карте</span>
                    </button>

                    <%-- Поиск гостиницы по названию. Кнопка и модал устроены как у метро, но
                         это не фильтр выдачи: выбор ведёт прямо на страницу гостиницы. Сузить
                         выдачу до одной гостиницы было бы нечем — поиск по радиусу делает
                         usp_LandingHotelSearch, и параметра с названием у неё нет. --%>
                    <div class="filter-group">
                        <label>Отель</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn" onclick="openHotelModal()">
                            Найти по названию
                        </button>
                    </div>

                    <% If AvailableMetroStations.Count > 0 Then %>
                    <input type="hidden" name="metro" id="metroSelect" value="<%= QH("metro") %>" data-label="<%= H(SelectedMetroLabel()) %>" />
                    <div class="filter-group">
                        <label>Метро</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn" onclick="openLocationModal('metro')">
                            <%= If(String.IsNullOrEmpty(SelectedMetroLabel()), "Выбрать станцию", H(SelectedMetroLabel())) %>
                        </button>
                    </div>
                    <% End If %>

                    <% If AvailableDistricts.Count > 0 Then %>
                    <input type="hidden" name="district" id="districtSelect" value="<%= QH("district") %>" data-label="<%= H(SelectedDistrictLabel()) %>" />
                    <div class="filter-group">
                        <label>Район</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn" onclick="openLocationModal('district')">
                            <%= If(String.IsNullOrEmpty(SelectedDistrictLabel()), "Выбрать район", H(SelectedDistrictLabel())) %>
                        </button>
                    </div>
                    <% End If %>

                    <% If AvailableBeaches.Count > 0 Then %>
                    <input type="hidden" name="beach" id="beachSelect" value="<%= QH("beach") %>" data-label="<%= H(SelectedBeachLabel()) %>" />
                    <div class="filter-group">
                        <label>Пляж</label>
                        <button type="button" class="btn btn-secondary location-filter-open-btn" onclick="openLocationModal('beach')">
                            <%= If(String.IsNullOrEmpty(SelectedBeachLabel()), "Выбрать пляж", H(SelectedBeachLabel())) %>
                        </button>
                    </div>
                    <% End If %>

                    <% If AvailableTypes.Count > 0 Then %>
                    <div class="filter-group">
                        <label>Тип размещения</label>
                        <div class="amenity-list">
                            <% For Each typeKey As String In AvailableTypes %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="ytype" value="<%= H(typeKey) %>"<%= IsTypeChecked(typeKey) %> />
                                <span class="amenity-checkbox-text"><%= H(typeKey) %> <span class="amenity-count">(<%= TypeHotelCount(typeKey) %>)</span></span>
                            </label>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <%-- data-currency-sign — для чипа активного фильтра: его собирает
                         landing.js, а знак валюты знает только страница (см.
                         PriceFilterCurrencySymbol). Без этого чип у Минска писал "0 ₽ – 940 ₽"
                         при ценах в BYN. --%>
                    <div class="filter-group price-range-group" data-currency-sign="<%= H(PriceFilterCurrencySymbol()) %>">
                        <label>Цена за ночь, <%= H(PriceFilterCurrencySymbol()) %></label>
                        <%-- Поля ввода, а не просто индикаторы ползунка: цену можно и набрать
                             руками. Без name — значения уходят в форму через pricemin/pricemax
                             ниже, а эти поля только отображают и принимают ввод (см.
                             handlePriceBoxInput в landing.js). --%>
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
                            <%-- Потолок и шаг — по валюте страницы (см. PriceSliderMax):
                                 рублёвые 30000 в евро сделали бы ползунок бесполезным. --%>
                            <input type="range" id="priceRangeMin" class="price-range-input" min="0" max="<%= PriceSliderMax() %>" step="<%= PriceSliderStep() %>" value="<%= QH("pricemin", "0") %>" />
                            <input type="range" id="priceRangeMax" class="price-range-input" min="0" max="<%= PriceSliderMax() %>" step="<%= PriceSliderStep() %>" value="<%= QH("pricemax", PriceSliderMax().ToString()) %>" />
                        </div>
                        <input type="hidden" name="pricemin" id="priceMinHidden" value="<%= QH("pricemin") %>" />
                        <input type="hidden" name="pricemax" id="priceMaxHidden" value="<%= QH("pricemax") %>" />
                    </div>

                    <% If AvailableStars.Count > 0 Then %>
                    <div class="filter-group">
                        <label>Звёздность</label>
                        <div class="amenity-list">
                            <% For Each starValue As Integer In AvailableStars %>
                            <label class="amenity-checkbox">
                                <input type="checkbox" name="stars" value="<%= starValue %>"<%= IsStarChecked(starValue) %> />
                                <span class="amenity-checkbox-text"><%= If(starValue = 0, "Без звёзд", New String("★"c, starValue)) %> <span class="amenity-count">(<%= StarHotelCount(starValue) %>)</span></span>
                            </label>
                            <% Next %>
                        </div>
                    </div>
                    <% End If %>

                    <div class="filter-group">
                        <label>Удобства</label>
                        <% For Each amenityGroup In AmenityGroups %>
                        <% If IsAmenityGroupVisible(amenityGroup) Then %>
                        <div class="amenity-group">
                            <div class="amenity-group-title"><%= H(amenityGroup.Name) %></div>
                            <div class="amenity-list">
                                <% For Each amenityKey As String In amenityGroup.Keys %>
                                <% If IsAmenityAvailable(amenityKey) Then %>
                                <% Dim iconCssClass As String = AmenityIconClass(amenityKey) %>
                                <label class="amenity-checkbox">
                                    <input type="checkbox" name="amenities" value="<%= H(amenityKey) %>"<%= IsAmenityChecked(amenityKey) %> />
                                    <% If Not String.IsNullOrEmpty(iconCssClass) Then %><i class="amenity-icon <%= iconCssClass %>"></i><% End If %>
                                    <span class="amenity-checkbox-text"><%= H(AmenityOptions(amenityKey)) %> <span class="amenity-count">(<%= AmenityHotelCount(amenityKey) %>)</span></span>
                                </label>
                                <% End If %>
                                <% Next %>
                            </div>
                        </div>
                        <% End If %>
                        <% Next %>
                    </div>

                    <hr class="filter-divider" />

                    <div class="filter-actions">

                        <button type="button" class="btn-show-filters" onclick="applyMobileFilters()">Показать</button>
                        <a class="btn btn-secondary" href="<%= ResetFiltersUrl() %>">Сбросить фильтры</a>
                    </div>
                </form>
            </aside>
            <% End If %>

            <main class="content">
                <div class="landing-hero">
                    <h1><%= GetPageH1() %></h1>
                    <% If LandingSeoParagraphs().Count > 0 Then %>
                    <div class="landing-seo-text">
                        <% For Each seoParagraph As String In LandingSeoParagraphs() %>
                        <p><%= seoParagraph %></p>
                        <% Next %>
                    </div>
                    <% Else %>
                    <%-- Сниппет и приглашение на страницу выходных склеивает
                         HeroSnippetHtml: у них разный порядок экранирования, и склейка
                         живёт там, где рядом стоит пояснение почему. --%>
                    <p class="hero-snippet"><%= HeroSnippetHtml() %></p>
                    <% End If %>
                    <asp:label id="lblPageInfo" runat="server" cssclass="pager-info landing-results-count"></asp:label>
                </div>

                <% If Not IsEmptyUnfilteredResult() Then %>
                <div class="hotel-list-header">
                    <div class="sort-dropdown" id="landingSortDropdown">
                        <button type="button" class="sort-dropdown-btn" onclick="toggleSortDropdown(event, 'landingSortDropdown')">
                            <span class="sort-dropdown-icon" aria-hidden="true">↓↑</span>
                            Сортировать: <%= H(CurrentSortLabel()) %>
                            <span class="sort-dropdown-chevron" aria-hidden="true">⌃⌄</span>
                        </button>
                        <div class="sort-dropdown-list">
                            <%-- «Вперемешку» — то, с чего страница города начинается
                                 (см. CurrentSortKey). В списке она есть затем, что
                                 выбранный вариант подписан на кнопке: без неё человек
                                 читал бы «Сортировать: Вперемешку» и не находил этого
                                 варианта в списке. На лендингах точки сортировка по
                                 умолчанию прежняя, но вариант доступен и там. --%>
                            <a rel="nofollow" class="<%= If(CurrentSortKey() = "random", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("random") %>">Вперемешку</a>
                            <a rel="nofollow" class="<%= If(CurrentSortKey() = "distance", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("distance") %>">Ближе</a>
                            <a rel="nofollow" class="<%= If(CurrentSortKey() = "distance_desc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("distance_desc") %>">Дальше</a>
                            <a rel="nofollow" class="<%= If(CurrentSortKey() = "price_asc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("price_asc") %>">Дешевле</a>
                            <a rel="nofollow" class="<%= If(CurrentSortKey() = "price_desc", "sort-link active", "sort-link") %>" href="<%= SortOptionUrl("price_desc") %>">Дороже</a>
                        </div>
                    </div>

                    <% If AvailableMetroStations.Count > 0 Then %>
                    <button type="button" class="location-picker-btn" onclick="openLocationModal('metro')">
                        <span aria-hidden="true">🚇</span>
                        <%= If(String.IsNullOrEmpty(SelectedMetroLabel()), "Метро", H(SelectedMetroLabel())) %>
                    </button>
                    <% End If %>
                    <% If AvailableDistricts.Count > 0 Then %>
                    <button type="button" class="location-picker-btn" onclick="openLocationModal('district')">
                        <span aria-hidden="true">📍</span>
                        <%= If(String.IsNullOrEmpty(SelectedDistrictLabel()), "Районы", H(SelectedDistrictLabel())) %>
                    </button>
                    <% End If %>
                    <% If AvailableBeaches.Count > 0 Then %>
                    <button type="button" class="location-picker-btn" onclick="openLocationModal('beach')">
                        <span aria-hidden="true">🏖</span>
                        <%= If(String.IsNullOrEmpty(SelectedBeachLabel()), "Пляжи", H(SelectedBeachLabel())) %>
                    </button>
                    <% End If %>

                    <div class="card-view-toggle" role="group" aria-label="Вид карточек">
                        <button type="button" class="card-view-btn<%= If(IsListCardView, "", " active") %>" data-view="grid" onclick="setCardView('grid')" title="Плитка" aria-label="Плитка">
                            <span aria-hidden="true">▦</span>
                        </button>
                        <button type="button" class="card-view-btn<%= If(IsListCardView, " active", "") %>" data-view="list" onclick="setCardView('list')" title="Список" aria-label="Список">
                            <span aria-hidden="true">☰</span>
                        </button>
                    </div>

                    <div id="activeFiltersBar" class="active-filters-bar"></div>
                </div>
                <% End If %>

                <% If StreetMatchedHotels.Count > 0 AndAlso Not LandingLiveDeferred Then %>
                <section class="street-matched" aria-labelledby="streetMatchedTitle">
                    <h2 class="street-matched-title" id="streetMatchedTitle">Гостиницы на этой улице</h2>
<asp:repeater id="rptStreetMatched" runat="server">
                        <headertemplate>
                            <div class="hotel-list street-matched-list<%= If(IsListCardView, " view-list", "") %><%= If(UseVerticalMobileCards, " mobile-gallery", "") %>" data-source="street-matched"
                                 itemscope itemtype="https://schema.org/ItemList"></headertemplate>
                        <itemtemplate>
                            <div class="hotel-card street-matched-card" data-hotel-id='<%# Eval("HotelId") %>' data-map-url='<%# MapCardUrl(Eval("LandingUrl"), Eval("HotelId"), Eval("Latitude"), Eval("Longitude")) %>'
                                 itemprop="itemListElement" itemscope itemtype="https://schema.org/ListItem">
                                <meta itemprop="position" content='<%# Container.ItemIndex + 1 %>' />
                                <%-- Прозрачная ссылка на всю карточку. Настоящий <a> вместо
                                     window.open из обработчика: тот режет блокировщик всплывающих
                                     окон во встроенных браузерах, переход уходил в текущую вкладку
                                     и после редиректа Яндекса в приложение "назад" приводил на
                                     пустую страницу. См. Landing.aspx.vb.HotelCardLink. --%>
                                <%# HotelCardLink(Eval("LandingUrl"), Eval("Name"), Eval("HotelId")) %>

                                <span class="price_deal" style="display:none"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                                <span class="title" style="display:none"><%# H(Eval("Name")) %></span>
                                <span class="badge" style="display:none"><%# GetAccommTypeLabel(Eval("AccommType").ToString()) %></span>
                                <div class="myimg" style='display:none;background-image:url("<%# H(Eval("ImageUrl")) %>")'></div>
                                <%# RenderImageGallery(Eval("ImageUrls"), Eval("Name"), Container.ItemIndex = 0, Eval("HotelId")) %>

                                <button type="button" class="wishlist-heart" aria-label="В избранное" aria-pressed="false">
                                    ♥
                                </button>

                                <%-- Тело карточки — сама гостиница в разметке: ItemList → ListItem →
                                     item=Hotel, тот же приём, что на страницах объектов
                                     (csstest4.aspx). Свойства, которых нет в видимом тексте
                                     (фото, адрес, координаты, цена, звёзды, оценка), добавляет
                                     HotelMicrodata. --%>
                                <div class="hotel-card-body" itemprop="item" itemscope itemtype="https://schema.org/Hotel">
                                    <%# HotelMicrodata(Container.DataItem) %>
                                    <div class="hotel-main">
                                        <div class="hotel-name-row">
                                            <span class="hotel-name" itemprop="name"><%# If(String.IsNullOrEmpty(Eval("Name").ToString()), "Без названия", H(Eval("Name"))) %></span>
                                                                            <div class="hotel-distance-row">
                                            <span class="center-distance"><%# H(FormatCenterDistance(Eval("Latitude"), Eval("Longitude"))) %></span>
                                            <asp:panel id="pnlYaDistance" runat="server" cssclass="hotel-distance-line center-distance" visible='<%# ShowDistanceLine(Eval("DistanceKm")) %>'>
                                                <%# H(FormatDistanceLine(Eval("DistanceKm"))) %>
                                            </asp:panel>

                                            <span class="badge-way" style="display:none">
                                                <span data-lat="<%# Coord(Eval("Latitude")) %>" data-lng="<%# Coord(Eval("Longitude")) %>"></span>
                                            </span>
                                        </div>
                                                                        </div>
                                        <%-- Порядок строк карточки: название (справа от него — расстояние/время)
                                             → тип и звёзды → город → цена (в .hotel-stats ниже).
                                             Тип сразу под названием: это то, что человек читает
                                             вторым, решая, его это вариант или нет. --%>
                                        <div class="hotel-type-row">
                                            <asp:panel id="pnlYaType" runat="server" cssclass='<%# "hotel-type " & HotelsFormat.AccommTypeCssClass(Eval("AccommType")) %>' visible='<%# not String.IsNullOrEmpty(Eval("AccommType").ToString()) %>'>
                                                <%# GetAccommTypeLabel(Eval("AccommType").ToString()) %>
                                            </asp:panel>
                                            <asp:panel id="pnlYaStars" runat="server" cssclass="stars">
                                                <%# StarsCell(Eval("Stars")) %>
                                            </asp:panel>
                                        </div>
                                        <div class="hotel-rating-row">
                                            <span class='<%# "rating-pill" & If(Eval("Rating") Is Nothing, " na", "") %>'><%# FormatRating(Eval("Rating")) %></span>
                                            <span class='<%# "hotel-rating-caption " & RatingCaptionClass(Eval("Rating")) %>'><%# H(RatingCaption(Eval("Rating"), Nothing)) %></span>
                                        </div>
                                        <asp:panel id="pnlYaAddress" runat="server" cssclass="hotel-city" visible='<%# not String.IsNullOrEmpty(Eval("Address").ToString()) %>'>
                                            📍 <%# H(FormatAddress(Eval("Address"))) %>
                                        </asp:panel>
                                        <%-- Расстояние и кнопка "На карте" — одной строкой: обе про то,
                                             где отель находится. Кнопку в эту строку вставляет скрипт
                                             карты (enhanceCard в map-fullscreen-*.js), .badge-way —
                                             скрытый носитель координат для него. Пустое расстояние
                                             (у отеля нет координат) прячется через :empty.

                                             Классы у расстояния те же, что на странице поиска
                                             (hotel-distance-line + center-distance, см.
                                             Search_yandex.aspx): жёлтая плашка одна и та же, чтобы
                                             карточки на обеих страницах выглядели одинаково. Двух
                                             плашек сразу не бывает: до улицы расстояние показывается
                                             только на её лендинге, а там расстояние до центра не
                                             выводится вовсе (см. TryGetReferencePoint). --%>
                                        <asp:panel id="pnlYaOffer" runat="server" cssclass="hotel-offer-info" visible='<%# not String.IsNullOrEmpty(FormatOfferInfo(Eval("RoomTypeName"), Eval("MealTypeName"), Eval("RoomCount"))) %>'>
                                            <%# FormatOfferInfo(Eval("RoomTypeName"), Eval("MealTypeName"), Eval("RoomCount")) %>
                                        </asp:panel>
                                    </div>
                                    <div class="hotel-stats">
                                        <asp:panel id="pnlYaPrice" runat="server" cssclass="hotel-stat" visible='<%# Eval("Price") IsNot Nothing %>'>
                                            <span class="stat-label">Цена</span>
                                            <span class="price"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                                        </asp:panel>
                                        <%-- Справа от цены, в той же строке: на что эта цена — ночи и
                                             взрослые (те же числа, что уходят в поиск, см.
                                             StayNights/StayAdults). --%>
                                        <span class="stay-terms"><%# H(StayTermsLine()) %></span>
                                        <%-- Кнопка ведёт туда же, куда и карточка; на телефоне
                                             её скрывает footer.css. Разметка и адрес —
                                             HotelCardCta в Landing.aspx.vb. --%>
                                        <%# HotelCardCta(Eval("LandingUrl"), Eval("HotelId")) %>
                                    </div>
                                </div>
                            </div>
                        </itemtemplate>
                        <footertemplate></div></footertemplate>
                    </asp:repeater>
                </section>
                <% End If %>
                <% If LandingYandexActive Then %>


                <% If LandingLiveDeferred Then %>

                <% If IsSearchCrawlerUserAgent() Then %>
                <%-- Роботу список не показываем вовсе: живой поиск идёт по AJAX, а робот
                     JavaScript не выполняет. В его HTML остаются h1, title, meta
                     description и сниппет — ни карточек, ни скелетона, ни блока загрузки. --%>
                <% Else %>
                <%-- Лендинг: страница уже пришла, живой поиск идёт следом по AJAX.
                     Пока он идёт — блок с подписью и анимацией (та же разметка и стили
                     .ya-preloader-*, что у полноэкранного прелоадера поиска, только в
                     области выдачи) и скелетон карточек. Запрос делает landing.js
                     (ajaxNavigate с X-Requested-With). --%>
                <div class="landing-live-wrap">
                <div class="landing-loading" id="landingLiveLoading" aria-live="polite">
                    <div class="ya-preloader-icon">
                        <span class="ya-preloader-emoji-box" id="landingLiveLoadingEmojiBox"><span class="ya-preloader-emoji" id="landingLiveLoadingEmoji">🔍</span></span>
                    </div>
                    <div class="ya-preloader-text">
                        <span id="landingLiveLoadingMessage">Ищем отели…</span>
                        <span class="ya-preloader-hint">Цены и свободные номера проверяем прямо сейчас — иногда это пара секунд</span>
                    </div>
                    <div class="ya-preloader-bar" aria-hidden="true"><span></span></div>
                </div>
                <div class="hotel-list" id="landingLiveList" aria-busy="true">
                    <% For skeletonIndex As Integer = 1 To 6 %>
                    <div class="hotel-card skeleton-card">
                        <div class="hotel-photo skeleton-block"></div>
                        <div class="hotel-card-body">
                            <div class="skeleton-block skeleton-line skeleton-title"></div>
                            <div class="skeleton-block skeleton-line skeleton-sub"></div>
                            <div class="skeleton-block skeleton-line skeleton-price"></div>
                        </div>
                    </div>
                    <% Next %>
                </div>
                </div>
                <script>
                    (function () {
                        var url = location.pathname + location.search;
                        url += (url.indexOf('?') >= 0 ? '&' : '?') + 'ajax=1';

                        function go() {
                            if (typeof window.ajaxNavigate !== 'function') {
                                window.setTimeout(go, 60);
                                return;
                            }

                            window.ajaxNavigate(url, false);
                        }

                        go();
                    })();
                </script>
                <% End If %>

                <% Else %>

                <% If Not String.IsNullOrEmpty(YandexErrorMessage) Then %>
                <div class="error"><%= H(YandexErrorMessage) %></div>
                <% End If %>

                <% If YandexResults.Count > 0 Then %>
                <asp:repeater id="rptYandexHotels" runat="server">
                    <headertemplate>
                        <div class="hotel-list<%= If(IsListCardView, " view-list", "") %><%= If(UseVerticalMobileCards, " mobile-gallery", "") %>" data-source="yandex"
                             itemscope itemtype="https://schema.org/ItemList"></headertemplate>
                    <itemtemplate>
                        <div class="hotel-card h-card" data-hotel-id='<%# Eval("HotelId") %>' data-map-url='<%# MapCardUrl(Eval("LandingUrl"), Eval("HotelId"), Eval("Latitude"), Eval("Longitude")) %>'
                             itemprop="itemListElement" itemscope itemtype="https://schema.org/ListItem">
                            <meta itemprop="position" content='<%# Container.ItemIndex + 1 %>' />
                            <%-- Прозрачная ссылка на всю карточку. Настоящий <a> вместо
                                 window.open из обработчика: тот режет блокировщик всплывающих
                                 окон во встроенных браузерах, переход уходил в текущую вкладку
                                 и после редиректа Яндекса в приложение "назад" приводил на
                                 пустую страницу. См. Landing.aspx.vb.HotelCardLink. --%>
                            <%# HotelCardLink(Eval("LandingUrl"), Eval("Name"), Eval("HotelId")) %>

                            <span class="price_deal" style="display:none"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                            <span class="title" style="display:none"><%# H(Eval("Name")) %></span>
                            <span class="badge" style="display:none"><%# GetAccommTypeLabel(Eval("AccommType").ToString()) %></span>
                            <div class="myimg" style='display:none;background-image:url("<%# H(Eval("ImageUrl")) %>")'></div>
                            <%# RenderImageGallery(Eval("ImageUrls"), Eval("Name"), Container.ItemIndex = 0, Eval("HotelId")) %>

                            <button type="button" class="wishlist-heart" aria-label="В избранное" aria-pressed="false">
                                ♥
                            </button>

                            <%-- Тело карточки — сама гостиница в разметке: ItemList → ListItem →
                                 item=Hotel, тот же приём, что на страницах объектов
                                 (csstest4.aspx). Свойства, которых нет в видимом тексте
                                 (фото, адрес, координаты, цена, звёзды, оценка), добавляет
                                 HotelMicrodata. --%>
                            <div class="hotel-card-body" itemprop="item" itemscope itemtype="https://schema.org/Hotel">
                                <%# HotelMicrodata(Container.DataItem) %>
                                <div class="hotel-main">
                                    <div class="hotel-name-row">
                                        <span class="hotel-name" itemprop="name"><%# If(String.IsNullOrEmpty(Eval("Name").ToString()), "Без названия", H(Eval("Name"))) %></span>
                                                                        <div class="hotel-distance-row">
                                        <span class="center-distance"><%# H(FormatCenterDistance(Eval("Latitude"), Eval("Longitude"))) %></span>
                                        <asp:panel id="pnlYaDistance" runat="server" cssclass="hotel-distance-line center-distance" visible='<%# ShowDistanceLine(Eval("DistanceKm")) %>'>
                                            <%# H(FormatDistanceLine(Eval("DistanceKm"))) %>
                                        </asp:panel>

                                        <span class="badge-way" style="display:none">
                                            <span data-lat="<%# Coord(Eval("Latitude")) %>" data-lng="<%# Coord(Eval("Longitude")) %>"></span>
                                        </span>
                                    </div>
                                                                    </div>
                                    <%-- Порядок строк карточки: название (справа от него — расстояние/время)
                                         → тип и звёзды → город → цена (в .hotel-stats ниже).
                                         Тип сразу под названием: это то, что человек читает
                                         вторым, решая, его это вариант или нет. --%>
                                    <div class="hotel-type-row">
                                        <asp:panel id="pnlYaType" runat="server" cssclass='<%# "hotel-type " & HotelsFormat.AccommTypeCssClass(Eval("AccommType")) %>' visible='<%# not String.IsNullOrEmpty(Eval("AccommType").ToString()) %>'>
                                            <%# GetAccommTypeLabel(Eval("AccommType").ToString()) %>
                                        </asp:panel>
                                        <asp:panel id="pnlYaStars" runat="server" cssclass="stars">
                                            <%# StarsCell(Eval("Stars")) %>
                                        </asp:panel>
                                    </div>
                                    <div class="hotel-rating-row">
                                        <span class='<%# "rating-pill" & If(Eval("Rating") Is Nothing, " na", "") %>'><%# FormatRating(Eval("Rating")) %></span>
                                        <span class='<%# "hotel-rating-caption " & RatingCaptionClass(Eval("Rating")) %>'><%# H(RatingCaption(Eval("Rating"), Nothing)) %></span>
                                    </div>
                                    <asp:panel id="pnlYaAddress" runat="server" cssclass="hotel-city" visible='<%# not String.IsNullOrEmpty(Eval("Address").ToString()) %>'>
                                        📍 <%# H(FormatAddress(Eval("Address"))) %>
                                    </asp:panel>
                                    <%-- Расстояние и кнопка "На карте" — одной строкой: обе про то,
                                         где отель находится. Кнопку в эту строку вставляет скрипт
                                         карты (enhanceCard в map-fullscreen-*.js), .badge-way —
                                         скрытый носитель координат для него. Пустое расстояние
                                         (у отеля нет координат) прячется через :empty.

                                         Классы у расстояния те же, что на странице поиска
                                         (hotel-distance-line + center-distance, см.
                                         Search_yandex.aspx): жёлтая плашка одна и та же, чтобы
                                         карточки на обеих страницах выглядели одинаково. Двух
                                         плашек сразу не бывает: до улицы расстояние показывается
                                         только на её лендинге, а там расстояние до центра не
                                         выводится вовсе (см. TryGetReferencePoint). --%>
                                    <asp:panel id="pnlYaOffer" runat="server" cssclass="hotel-offer-info" visible='<%# not String.IsNullOrEmpty(FormatOfferInfo(Eval("RoomTypeName"), Eval("MealTypeName"), Eval("RoomCount"))) %>'>
                                        <%# FormatOfferInfo(Eval("RoomTypeName"), Eval("MealTypeName"), Eval("RoomCount")) %>
                                    </asp:panel>
                                </div>
                                <div class="hotel-stats">
                                    <asp:panel id="pnlYaPrice" runat="server" cssclass="hotel-stat" visible='<%# Eval("Price") IsNot Nothing %>'>
                                        <span class="stat-label">Цена</span>
                                        <span class="price"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                                    </asp:panel>
                                    <%-- Справа от цены, в той же строке: на что эта цена — ночи и
                                         взрослые (те же числа, что уходят в поиск, см.
                                         StayNights/StayAdults). --%>
                                    <span class="stay-terms"><%# H(StayTermsLine()) %></span>
                                    <%-- Кнопка ведёт туда же, куда и карточка; на телефоне
                                         её скрывает footer.css. Разметка и адрес —
                                         HotelCardCta в Landing.aspx.vb. --%>
                                    <%# HotelCardCta(Eval("LandingUrl"), Eval("HotelId")) %>
                                </div>
                            </div>
                        </div>
                    </itemtemplate>
                    <footertemplate></div></footertemplate>
                </asp:repeater>
                <% Else %>
                <div class="empty">Отели не найдены. Измените звёзды или цену.</div>
                <% End If %>
                <% End If %>
                <% Else %>

                <asp:repeater id="rptHotels" runat="server">
                    <headertemplate>
                        <div class="hotel-list<%= If(IsListCardView, " view-list", "") %><%= If(UseVerticalMobileCards, " mobile-gallery", "") %>" data-source="feed"
                             itemscope itemtype="https://schema.org/ItemList"></headertemplate>
                    <itemtemplate>
                        <div class="hotel-card h-card" data-hotel-id='<%# Eval("HotelId") %>' data-map-url='<%# MapCardUrl(Eval("HotelUrl"), Eval("HotelId"), Eval("Latitude"), Eval("Longitude")) %>'
                             itemprop="itemListElement" itemscope itemtype="https://schema.org/ListItem">
                            <meta itemprop="position" content='<%# Container.ItemIndex + 1 %>' />
                            <%-- Прозрачная ссылка на всю карточку. Настоящий <a> вместо
                                 window.open из обработчика: тот режет блокировщик всплывающих
                                 окон во встроенных браузерах, переход уходил в текущую вкладку
                                 и после редиректа Яндекса в приложение "назад" приводил на
                                 пустую страницу. См. Landing.aspx.vb.HotelCardLink. --%>
                            <%# HotelCardLink(Eval("HotelUrl"), Eval("Name"), Eval("HotelId")) %>

                            <span class="price_deal" style="display:none"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                            <span class="title" style="display:none"><%# H(Eval("Name")) %></span>
                            <span class="badge" style="display:none"><%# H(Eval("TypeHotel")) %></span>
                            <div class="myimg" style='display:none;background-image:url("<%# H(Eval("ImageUrl")) %>")'></div>
                            <%# RenderImageGallery(Eval("ImageUrls"), Eval("Name"), Container.ItemIndex = 0, Eval("HotelId")) %>

                            <button type="button" class="wishlist-heart" aria-label="В избранное" aria-pressed="false">
                                ♥
                            </button>
                            <%-- Тело карточки — сама гостиница в разметке: ItemList → ListItem →
                                 item=Hotel, тот же приём, что на страницах объектов
                                 (csstest4.aspx). Свойства, которых нет в видимом тексте
                                 (фото, адрес, координаты, цена, звёзды, оценка), добавляет
                                 HotelMicrodata. --%>
                            <div class="hotel-card-body" itemprop="item" itemscope itemtype="https://schema.org/Hotel">
                                <%# HotelMicrodata(Container.DataItem) %>
                                <div class="hotel-main">
                                    <div class="hotel-name-row">
                                        <span class="hotel-name" itemprop="name"><%# If(String.IsNullOrEmpty(Eval("Name").ToString()), "Без названия", H(Eval("Name"))) %></span>
                                                                        <div class="hotel-distance-row">
                                        <span class="center-distance"><%# H(FormatCenterDistance(Eval("Latitude"), Eval("Longitude"))) %></span>
                                        <asp:panel id="pnlDistance" runat="server" cssclass="hotel-distance-line center-distance" visible='<%# ShowDistanceLine(Eval("DistanceKm")) %>'>
                                            <%# H(FormatDistanceLine(Eval("DistanceKm"))) %>
                                        </asp:panel>

                                        <span class="badge-way" style="display:none">
                                            <span data-lat="<%# Coord(Eval("Latitude")) %>" data-lng="<%# Coord(Eval("Longitude")) %>"></span>
                                        </span>
                                    </div>
                                                                    </div>
                                    <%-- Порядок строк — как в карточке живого поиска выше:
                                         название (справа — расстояние/время) → тип и звёзды →
                                         город → цена. --%>
                                    <div class="hotel-type-row">
                                        <asp:panel id="pnlType" runat="server" cssclass='<%# "hotel-type " & HotelsFormat.AccommTypeCssClass(Eval("TypeHotel")) %>' visible='<%# not String.IsNullOrEmpty(Eval("TypeHotel").ToString()) %>'>
                                            <%# H(Eval("TypeHotel")) %>
                                        </asp:panel>
                                        <asp:panel id="pnlStars" runat="server" cssclass="stars">
                                            <%# StarsCell(Eval("Stars")) %>
                                        </asp:panel>
                                    </div>
                                    <div class="hotel-rating-row">
                                        <span class='<%# "rating-pill" & If(Eval("Rating") Is Nothing, " na", "") %>'><%# FormatRating(Eval("Rating")) %></span>
                                        <span class='<%# "hotel-rating-caption " & RatingCaptionClass(Eval("Rating")) %>'><%# H(RatingCaption(Eval("Rating"), Eval("TotalReviewCount"))) %></span>
                                    </div>
                                    <%-- Адрес отеля, а не только город (решение владельца 22.12.2026):
                                         полная строка «улица, дом» — как в карточке живого поиска
                                         выше. Адреса нет — остаётся город. См. CardAddress в
                                         Landing.aspx.vb. --%>
                                    <asp:panel id="pnlAddress" runat="server" cssclass="hotel-city" visible='<%# not String.IsNullOrEmpty(CardAddress(Eval("City"), Eval("Address"))) %>'>
                                        📍 <%# H(CardAddress(Eval("City"), Eval("Address"))) %>
                                    </asp:panel>
                                    <asp:panel id="pnlAmenities" runat="server" cssclass="hotel-offer-info hotel-card-amenities" visible='<%# not String.IsNullOrEmpty(FormatAmenitiesLine(Eval("Amenities"))) %>'>
                                        <%# FormatAmenitiesLine(Eval("Amenities")) %>
                                    </asp:panel>
                                </div>
                                <div class="hotel-stats">
                                    <asp:panel id="pnlPrice" runat="server" cssclass="hotel-stat" visible='<%# Eval("Price") IsNot Nothing %>'>
                                        <span class="stat-label">Цена</span>
                                        <span class="price"><%# FormatYandexPrice(Eval("Price"), Eval("Currency")) %></span>
                                    </asp:panel>
                                    <%-- Справа от цены, в той же строке: на что эта цена — ночи и
                                         взрослые (те же числа, что уходят в поиск, см.
                                         StayNights/StayAdults). --%>
                                    <span class="stay-terms"><%# H(StayTermsLine()) %></span>
                                    <%-- Кнопка ведёт туда же, куда и карточка; на телефоне
                                         её скрывает footer.css. Разметка и адрес —
                                         HotelCardCta в Landing.aspx.vb. --%>
                                    <%# HotelCardCta(Eval("HotelUrl"), Eval("HotelId")) %>
                                </div>
                            </div>
                        </div>
                    </itemtemplate>
                    <footertemplate></div></footertemplate>
                </asp:repeater>

                <asp:panel id="pnlEmpty" runat="server" cssclass="empty" visible="false">
                    Отели не найдены. Измените радиус или фильтры.
                </asp:panel>

                <%-- Выдача пуста, но рядом есть города, где гостиницы есть — показываем их
                     списком со ссылками (HotelsDb.GetNearestCitiesWithHotels, заполняется в
                     BindResults только при пустой выдаче). Пустой список — блока нет вовсе,
                     и страница выглядит как раньше. --%>
                <%-- Поиск по своему местоположению: координаты берёт браузер, дальше
                     открывается полноценный поиск /online, который умеет искать по lat/lng
                     (см. Search_yandex.aspx.vb). Кнопка нужна именно здесь: человек на пустой
                     странице обычно ищет не этот населённый пункт, а "где я могу переночевать
                     сегодня". --%>
                <% If IsEmptyUnfilteredResult() Then %>
                <div class="near-me-row">
                    <button type="button" class="near-me-btn" onclick="searchNearMe(this)">
                        <span aria-hidden="true">📍</span>
                        Искать рядом со мной
                    </button>
                </div>
                <% End If %>

                <% If NearbyCitiesWithHotels.Count > 0 Then %>
                <div class="nearby-cities">
                    <div class="nearby-cities-title">Ближайшие города, где есть гостиницы</div>
                    <div class="nearby-cities-list">
                        <% For Each nearbyCity In NearbyCitiesWithHotels %>
                        <a class="nearby-city" href="/<%= H(HotelsFormat.UrlSlug(nearbyCity.CityUrlSlug)) %>/<%= nearbyCity.CityId %>">
                            <span class="nearby-city-name"><%= H(nearbyCity.CityName) %></span>
                            <span class="nearby-city-meta"><%= H(HotelsFormat.FormatDistance(nearbyCity.DistanceKm)) %> · <%= H(HotelsFormat.PluralHotelsCount(nearbyCity.HotelCount)) %></span>
                        </a>
                        <% Next %>
                    </div>
                </div>
                <% End If %>
                <% End If %>

                <% If TotalPagesCount > 1 Then %>
                <nav class="pager" aria-label="Страницы выдачи">
                    <% If HasPrevPage Then %>
                    <a class="page-btn page-nav" href="<%= PrevPageUrl %>">‹ Назад</a>
                    <% Else %>
                    <span class="page-btn page-nav disabled">‹ Назад</span>
                    <% End If %>
                    <%= RenderPageNumbers() %>
                    <% If HasNextPage Then %>
                    <a class="page-btn page-nav" href="<%= NextPageUrl %>">Вперёд ›</a>
                    <% Else %>
                    <span class="page-btn page-nav disabled">Вперёд ›</span>
                    <% End If %>
                </nav>
                <div class="pager-info landing-page-status">Страница <%= CurrentPageNumber %> из <%= TotalPagesCount %></div>
                <% End If %>

                <%-- Debug живого поиска (?debug=1): сырой ответ hotels/search и параметры запроса. --%>
                <% If ShowYandexDebug Then %>
                <div class="ya-debug" id="yandexDebug">
                    <div class="ya-debug-title">Debug: сырой ответ API (виден благодаря &amp;debug=1 в адресе)</div>
                    <pre><%= H(YandexDebugText) %></pre>
                </div>
                <% End If %>

                <%-- Отправка показанной подборки на почту. Внизу страницы: человек сначала
                     смотрит выдачу и только потом решает, забрать ли её с собой.

                     Обычная форма, без скриптов. Отправляется на ТОТ ЖЕ адрес (RawUrl) со
                     всеми фильтрами и номером страницы — страница перерисуется с той же
                     выдачей, и в письмо уйдёт ровно она. Ограничитель частоты и проверка
                     адреса уже внутри ChatMail, своих здесь не заводим. --%>
                <section class="mailto">
                    <%-- Адрес формы строим сами (BuildUrl), а не берём Request.RawUrl: после
                         переписывания адреса модулем IIS там лежит внутренний
                         Landing.aspx?... с заглавными буквами, а правило Lowercase_urls
                         отдаёт на такой адрес 301 — и POST превратился бы в GET, потеряв
                         введённую почту. BuildUrl даёт короткий адрес страницы со всеми
                         фильтрами и номером страницы. --%>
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

                <%-- Рассказ о месте (улица, станция метро) — последним блоком страницы и
                     отдельным запросом.
                     Пишет его модель (см. App_Code/StreetGuide.vb), ответ идёт секунды, а
                     страница должна открываться сразу — поэтому подгрузка.

                     Грузится не при открытии, а когда человек долистал до блока
                     (IntersectionObserver): запрос к модели платный, а до низа страницы
                     доходят единицы. Обходчик скрипт не выполняет вовсе, и на него денег
                     не тратится — это и задумано.

                     Ответ 204 ("рассказывать нечего": модель не ответила, кончился
                     дневной потолок) убирает блок целиком, чтобы не висела пустая рамка с
                     обещанием.

                     Сам скрипт — в landing.js (streetGuideInit), а не здесь: этот блок
                     лежит внутри #ajaxRegion, а inline-скрипты, пришедшие через
                     innerHTML, браузер не выполняет — после первой же пагинации блок
                     оставался бы на заглушке. Там же кэш на время жизни страницы: при
                     пагинации и фильтрах рассказ ставится из него, без запроса. --%>
                <% If ShowStreetGuide() Then %>
                <%-- Рассказ уже написан и лежит в базе — ставим его прямо сюда, без
                     второго запроса. Человек видит текст сразу, а поисковик видит его
                     вообще: обходчик скрипты не выполняет и до низа страницы не
                     долистывает, и весь этот блок до сих пор проходил мимо выдачи.

                     data-ready говорит скрипту не трогать блок: ни запроса, ни
                     наблюдателя, ни удаления за отсутствием data-url (см. landing.js).

                     Экранировать разметку нельзя: её собрал StreetGuide.Render, и текст
                     внутри уже прогнан через HotelsFormat.H — второе экранирование
                     показало бы человеку теги как текст. --%>
                <% If StreetGuideReadyHtml().Length > 0 Then %>
                <section class="street-guide" id="streetGuide" data-ready="1">
                    <h2><%= H(StreetGuideHeading()) %></h2>
                    <div class="street-guide-body"><%= StreetGuideReadyHtml() %></div>
                </section>
                <% Else %>
                <section class="street-guide" id="streetGuide" data-url="<%= H(StreetGuideUrl()) %>">
                    <h2><%= H(StreetGuideHeading()) %></h2>
                    <div class="street-guide-body">
                        <p class="street-guide-wait">Готовим рассказ об этом месте…</p>
                        <%-- Мерцающие полоски вместо пустоты: ответ модели идёт секунды, и
                             человеку надо видеть, что страница не сломалась, а работает.
                             Полоски разной длины — чтобы заготовка была похожа на текст,
                             который сюда встанет. aria-hidden: читалке озвучивать нечего,
                             для неё есть строка выше. --%>
                        <div class="street-guide-skeleton" aria-hidden="true">
                            <span></span>
                            <span class="w90"></span>
                            <span class="w75"></span>
                            <span class="w95"></span>
                            <span class="w60"></span>
                        </div>
                    </div>
                </section>
                <% End If %>
                <% End If %>

            </main>
        </div>
        <% End If %>

        <%= RenderBreadcrumbs() %>

    </div>

    <%-- Временная диагностика скорости: сколько заняла процедура поиска и сколько — вся
         страница на сервере (см. SqlElapsedMs/PageElapsedMs в Landing.aspx.vb). Холодный
         замер, без кэша приложения: добавьте к адресу nocache=1. Убрать после диагностики. --%>
    <!-- кэш: <%= If(HotelsDb.IsCacheBypassed(), "ОБОЙДЁН, холодный замер", "используется, прогретый замер") %>; <%= SqlSourceName() %>: <%= SqlElapsedMs %> ms; цены: <%= If(OstrovokLivePricesApplied, "Островок — живых " & OstrovokLivePricesCount & " из " & OstrovokLivePageCount & ", " & OstrovokLiveMs & " ms" & If(OstrovokLiveFromCache, " (из кэша)", ""), If(OstrovokLiveWarmQueued, "из фида, живые обновляются в фоне", "из фида")) %><%= If(UsesOstrovokFeed(), "; валюта страницы: " & H(SelectedOstrovokCurrency()), "") %><%= If(UsesOstrovokFeed() AndAlso Not String.IsNullOrEmpty(FeedCurrencyFilter()), "; отбор по валюте фида: " & H(FeedCurrencyFilter()) & If(FeedCurrencyFilterDropped, " (снят, с ним выдача пуста)", ""), "") %><%= If(OstrovokLiveHidsCount > 0, "; выдача ограничена живыми ценами: " & OstrovokLiveHidsCount & " гостиниц", "") %><%= If(UsesOstrovokFeed(), "; фильтр цены: " & If(OstrovokLivePriceFilterApplied, "по живым ценам", "по фидовым"), "") %>; страница целиком: <%= PageElapsedMs %> ms -->

    <div id="mapTempData" data-temp="<%= H(MapTempJson()) %>" style="display: none" aria-hidden="true"></div>

    <%-- Модалки выбора места и поиска отеля — в самом конце документа, а не рядом с
         фильтрами, где они стояли раньше. Обе position: fixed и display: none до открытия
         (footer.css), поэтому место в разметке на вид страницы не влияет вовсе. А на выдачу
         влияло: стоя выше <main>, они были первым текстом страницы, и Яндекс собирал сниппет
         из них — «Метро. Районы. Любая станция. Загрузка... Любой район» вместо описания.
         Теперь первый текст страницы — h1 и сниппет под ним.

         Пустые .location-modal-loading — по той же причине: текст «Загрузка…» ставит
         landing.js в момент открытия модала, серверу писать его незачем, а в индекс он
         попадал. --%>
    <% If String.IsNullOrEmpty(ErrorMessage) Then %>
        <%-- Модал поиска гостиницы по названию. Отдельный, а не четвёртая вкладка в
             locationModal: те три вкладки взаимоисключающие фильтры места (выбор одной
             сбрасывает остальные), а гостиница ничего не фильтрует — она уводит на свою
             страницу. Оформление общее, классы location-modal* те же. --%>
        <div id="hotelModalBackdrop" class="modal-backdrop" onclick="closeHotelModal()"></div>
        <div class="location-modal" id="hotelModal" data-city-name="<%= H(ResolvedCityName) %>">
            <div class="location-modal-header">
                <span>Отель по названию</span>
                <button type="button" class="btn-close-filters" onclick="closeHotelModal()" aria-label="Закрыть">×</button>
            </div>
            <input type="text" class="location-modal-search" id="hotelModalSearch"
                   placeholder="Название отеля" oninput="onHotelModalInput(this.value)" autocomplete="off" />
            <div class="location-modal-panel">
                <div class="location-modal-list" id="hotelModalList">
                    <div class="location-modal-loading" id="hotelModalHint">Начните вводить название — от двух букв.</div>
                </div>
            </div>
        </div>

        <% If AvailableMetroStations.Count > 0 OrElse AvailableDistricts.Count > 0 OrElse AvailableBeaches.Count > 0 Then %>
        <div id="locationModalBackdrop" class="modal-backdrop" onclick="closeLocationModal()"></div>
        <div class="location-modal" id="locationModal"
             data-city-id="<%= ResolvedCityId %>"
             data-selected-metro="<%= H(Q("metro")) %>"
             data-selected-district="<%= H(Q("district")) %>"
             data-selected-beach="<%= H(Q("beach")) %>">
            <div class="location-modal-header">
                <span id="locationModalTitle"><%= DefaultLocationTabLabel() %></span>
                <button type="button" class="btn-close-filters" onclick="closeLocationModal()" aria-label="Закрыть">×</button>
            </div>
            <% If ShowLocationTabsBar() Then %>
            <div class="location-modal-tabs">
                <% If AvailableMetroStations.Count > 0 Then %>
                <button type="button" class="location-modal-tab<%= If(DefaultLocationTab() = "metro", " active", "") %>" data-tab="metro" onclick="switchLocationTab('metro')">Метро</button>
                <% End If %>
                <% If AvailableDistricts.Count > 0 Then %>
                <button type="button" class="location-modal-tab<%= If(DefaultLocationTab() = "district", " active", "") %>" data-tab="district" onclick="switchLocationTab('district')">Районы</button>
                <% End If %>
                <% If AvailableBeaches.Count > 0 Then %>
                <button type="button" class="location-modal-tab<%= If(DefaultLocationTab() = "beach", " active", "") %>" data-tab="beach" onclick="switchLocationTab('beach')">Пляжи</button>
                <% End If %>
            </div>
            <% End If %>
            <input type="text" class="location-modal-search" id="locationModalSearch" placeholder="Название станции" oninput="filterLocationModalList(this.value)" autocomplete="off" />

            <% If AvailableMetroStations.Count > 0 Then %>
            <div class="location-modal-panel" id="metroModalPanel" data-tab-panel="metro"<%= If(DefaultLocationTab() = "metro", "", " hidden") %>>
                <div class="location-modal-list" id="metroModalList">
                    <button type="button" class="location-modal-option<%= If(String.IsNullOrEmpty(Q("metro")), " active", "") %>" data-value="">Любая станция</button>
                    <div class="location-modal-loading" id="metroModalLoading"></div>
                </div>
            </div>
            <% End If %>

            <% If AvailableDistricts.Count > 0 Then %>
            <div class="location-modal-panel" id="districtModalPanel" data-tab-panel="district"<%= If(DefaultLocationTab() = "district", "", " hidden") %>>
                <div class="location-modal-list" id="districtModalList">
                    <button type="button" class="location-modal-option<%= If(String.IsNullOrEmpty(Q("district")), " active", "") %>" data-value="">Любой район</button>
                    <div class="location-modal-loading" id="districtModalLoading"></div>
                </div>
            </div>
            <% End If %>

            <% If AvailableBeaches.Count > 0 Then %>
            <div class="location-modal-panel" id="beachModalPanel" data-tab-panel="beach"<%= If(DefaultLocationTab() = "beach", "", " hidden") %>>
                <div class="location-modal-list" id="beachModalList">
                    <button type="button" class="location-modal-option<%= If(String.IsNullOrEmpty(Q("beach")), " active", "") %>" data-value="">Любой пляж</button>
                    <div class="location-modal-loading" id="beachModalLoading"></div>
                </div>
            </div>
            <% End If %>
        </div>
        <% End If %>
    <% End If %>
    <script src="/landing.js?v=<%= HotelsFormat.AssetVersion("~/landing.js") %>"></script>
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

    <%-- Помощник по подбору жилья. Кнопка выводится, только если в web.config есть ключ
         (AssistantAgent.IsEnabled), и до прихода своих стилей она спрятана атрибутом hidden:
         без этого на миг показывалась бы обычная кнопка посреди страницы.

         Стили подключаются скриптом, а не тегом в <head>: панель открывают единицы, а
         блокировать первую отрисовку ради неё на каждой странице незачем. Сам скрипт едет
         в простое главного потока; нажали раньше — грузим немедленно и открываем. --%>
    <% If AssistantEnabled() Then %>
    <button type="button" id="assistantButton" class="as-button" hidden>Подобрать жильё</button>
    <script>
        (function () {
            var btn = document.getElementById('assistantButton');
            if (!btn) { return; }

            var css = document.createElement('link');
            css.rel = 'stylesheet';
            css.href = '/assistant.css?v=<%= HotelsFormat.AssetVersion("~/assistant.css") %>';
            css.onload = function () { btn.hidden = false; };
            document.head.appendChild(css);

            var loaded = false;
            var loading = false;

            function loadAssistant(after) {
                if (loaded) { if (after) { after(); } return; }
                if (loading) { return; }
                loading = true;

                var s = document.createElement('script');
                s.src = '/assistant.js?v=<%= HotelsFormat.AssetVersion("~/assistant.js") %>';
                s.onload = function () {
                    loaded = true;
                    loading = false;
                    if (after) { after(); }
                };
                document.body.appendChild(s);
            }

            btn.addEventListener('click', function () {
                // Скрипт уже свой обработчик повесил — этот молчит, иначе получилась бы
                // бесконечная рекурсия на синтетическом клике ниже.
                if (loaded) { return; }
                loadAssistant(function () { btn.click(); });
            });

            if (window.requestIdleCallback) {
                requestIdleCallback(function () { loadAssistant(null); }, { timeout: 4000 });
            } else {
                setTimeout(function () { loadAssistant(null); }, 1500);
            }
        })();
    </script>
    <% End If %>

    <%-- Кнопка перехода в чат-помощник. Выводится только тем, кому чат действительно
         открыт (ChatButtonVisible -> ChatAccess). Сейчас он открыт всем; если его
         закроют обратно, кнопка исчезнет вместе с доступом, а не останется звать в
         никуда.

         Стили инлайном, а не в site.css: site.css — собранный Tailwind, исходника от него
         в репозитории нет, и править его руками нельзя. Отдельный файл ради одной кнопки
         — лишний запрос на каждую страницу. Блок стилей стоит ПЕРЕД разметкой, поэтому
         правила у браузера есть раньше, чем он дойдёт до самой кнопки, и вспышки
         неоформленного блока не будет.

         Высота отсчитывается от нижнего края: если на странице есть кнопка помощника по
         подбору (.as-button, right/bottom 1rem), встаём над ней, иначе — на её место. --%>
    <% If ChatButtonVisible() Then %>
        <%-- rel="nofollow" снят: страница /chat теперь открыта поиску (index, follow), и
         ссылка на неё должна считаться наравне с остальными. --%>
    <a href="<%= H(ChatHref()) %>" class="chat-fab<%= If(AssistantEnabled(), " chat-fab--stacked", "") %>"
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
</body>
</html>
