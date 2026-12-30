<%@ Control Language="VB" AutoEventWireup="true" CodeFile="SearchForm.ascx.vb" Inherits="SearchForm" %>
<%@ Import Namespace="HotelsApp" %>

<div class="ya-search-wrap">

    <div class="ya-mobile-search-row">

        <%-- Лупа вынесена из первой строки и стоит слева от ОБЕИХ: когда под названием
             есть вторая строка с датами и гостями, значок равнялся по верхней строке и
             висел выше середины кнопки (просил владелец выровнять). Теперь обе строки
             лежат в своей колонке, а лупа — сосед этой колонки, и флекс равняет её по
             общей середине. Размер значка задан в search-form.css. --%>
        <button type="button" class="ya-search-compact" id="yaSearchCompact" onclick="yaToggleSearchForm()">
            <span class="ya-search-compact-icon" aria-hidden="true">🔍</span>
            <span class="ya-search-compact-text">
                <span class="ya-search-compact-row">
                    <% If String.IsNullOrEmpty(GetCompactSummaryMain()) Then %>
                    <span class="ya-search-compact-main">Куда, когда, сколько гостей</span>
                    <% Else %>
                    <span class="ya-search-compact-main"><%= HttpUtility.HtmlEncode(GetCompactSummaryMain()) %></span>
                    <% End If %>
                </span>
                <% If Not String.IsNullOrEmpty(GetCompactSummaryMain()) Then %>
                <span class="ya-search-compact-sub"><%= GetCompactSummarySub() %></span>
                <% End If %>
            </span>
        </button>
    </div>

    <div id="yaSearchBackdrop" class="modal-backdrop" onclick="yaToggleSearchForm()" role="button" tabindex="0" aria-label="Закрыть" onkeydown="if(event.key==='Enter'||event.key===' '){event.preventDefault();yaToggleSearchForm();}"></div>

    <%-- POST, а не GET: страница выдачи принимает параметры поиска только со своей
         подписью, а выдаёт её сервер в ответ на эту отправку — и тут же уводит редиректом
         на подписанный адрес (см. BuildSignedSearchUrl в Search_yandex.aspx.vb). При GET
         браузер собрал бы адрес сам, и подписывать было бы нечего: любой набранный руками
         адрес получал бы подпись наравне с настоящим поиском. Ссылкой на выдачу
         по-прежнему можно поделиться — подпись едет в адресе вместе с параметрами. --%>
    <form method="post" action="<%= TargetPage %>" class="ya-search-bar" id="yaSearchBar" onsubmit="return yaHandleSubmit(event);">
        <div class="ya-search-modal-header">
            <span>Поиск отелей</span>
            <button type="button" class="btn-close-filters" onclick="yaToggleSearchForm()" aria-label="Закрыть">×</button>
        </div>

        <input type="hidden" name="ya" value="1" />

        <%-- Момент поиска. Проставляется скриптом при отправке формы (см. yaHandleSubmit в
             search-form.js), а не здесь: страница могла провисеть открытой несколько часов
             до нажатия "Найти", и отрисованное сервером время было бы уже неверным. Пустое
             значение (скрипт не отработал) сервер просто игнорирует — см. Search_yandex.aspx.vb. --%>
        <input type="hidden" name="ts" id="yaTsInput" value="" />

        <%-- Гостиница, со страницы которой ищут: выдача поставит её первой
             (PinTopHotel в Search_yandex.aspx.vb). На остальных страницах этого поля нет
             вовсе. --%>
        <% If Not String.IsNullOrEmpty(TopHotelId) Then %>
        <input type="hidden" name="top_hotel" value="<%= HttpUtility.HtmlEncode(TopHotelId) %>" />
        <% End If %>

        <%-- Фильтры и сортировка, уже выбранные на странице выдачи: без них новый поиск
             (сменили даты или город) сбрасывал бы весь выбор слева. Список задаёт страница,
             см. CarriedFields. --%>
        <% For Each carried In CarriedFields %>
        <input type="hidden" name="<%= HttpUtility.HtmlEncode(carried.Key) %>" value="<%= HttpUtility.HtmlEncode(carried.Value) %>" data-ya-carried-filter="1" />
        <% Next %>

        <%-- Выбранное метро/район/пляж. Едет вместе с формой, чтобы выдача осталась в
             контексте выбранного места (искали у метро на городской странице — в поиске
             видим отели у того же метро). Отдельный список, а не CarriedFields: id
             привязан к городу, и при смене места поиска эти поля чистит скрипт формы
             по data-ya-location-filter (см. yaClearSearchCoords в search-form.js). --%>
        <% For Each carriedLocation In CarriedLocationFields %>
        <input type="hidden" name="<%= HttpUtility.HtmlEncode(carriedLocation.Key) %>" value="<%= HttpUtility.HtmlEncode(carriedLocation.Value) %>" data-ya-location-filter="1" />
        <% Next %>

        <input type="hidden" name="lat" id="yaLatInput" value="<%= QH("lat", DefaultLat) %>" />
        <input type="hidden" name="lng" id="yaLngInput" value="<%= QH("lng", DefaultLng) %>" />
        <input type="hidden" name="radius" id="yaRadiusInput" value="<%= QH("radius", If(String.IsNullOrEmpty(DefaultRadius), "10", DefaultRadius)) %>" />

        <input type="hidden" name="street_id" id="yaStreetIdInput" value="<%= QH("street_id") %>" />

        <input type="hidden" name="loc" id="yaLocInput" value="<%= QH("loc", GetDestinationWithLocation()) %>" />
        <div class="ya-field ya-field-dest">
            <span class="ya-field-icon flaticon-hotel"></span>
            <div class="ya-field-text">
                <label>Куда поедете?</label>

                <input type="text" id="yaDestInput" value="<%= If(String.IsNullOrEmpty(QH("yq")), HttpUtility.HtmlEncode(GetDestinationWithLocation()), QH("yq")) %>" placeholder="Город или регион" autocomplete="off" oninput="yaOnDestInput()" onfocus="yaOnDestFocus()" onblur="yaScheduleHideSuggest()" />

                <input type="hidden" id="yaQueryInput" name="yq" value="<%= QH("yq") %>" />

                <span class="ya-field-error-text" id="yaDestError" style="display: none;">Укажите город или регион</span>
            </div>
            <button type="button" class="ya-clear-btn" onclick="yaClearDest();" aria-label="Очистить">×</button>
            <div class="ya-suggest-popup" id="yaSuggestPopup"></div>
        </div>
        <div class="ya-field ya-field-dates" id="yaDateField" onclick="yaToggleCalendar(event)">
            <span class="ya-field-icon">
                📅
            </span>
            <div class="ya-field-text">
                <label>Выбрать даты</label>
                <span id="yaDateDisplay"><%= HttpUtility.HtmlEncode(GetInitialDateDisplay()) %></span>
            </div>
            <input type="hidden" name="checkin" id="yaCheckinInput" value="<%= StayValue("checkin", DateTime.Today.ToString("yyyy-MM-dd"), DefaultCheckIn) %>" />
            <input type="hidden" name="checkout" id="yaCheckoutInput" value="<%= StayValue("checkout", DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), DefaultCheckOut) %>" />

            <div class="ya-cal-popup" id="yaCalPopup" onclick="event.stopPropagation();">
                <div class="ya-cal-header">
                    <button type="button" class="ya-cal-nav" id="yaCalPrev" onclick="yaCalShift(event, -1)">‹</button>
                    <span class="ya-cal-month-labels">
                        <span id="yaCalMonthLabel"></span>

                        <span id="yaCalMonthLabel2" class="ya-cal-month-label-2"></span>
                    </span>
                    <button type="button" class="ya-cal-nav" onclick="yaCalShift(event, 1)">›</button>
                </div>
                <div class="ya-cal-months">
                    <div class="ya-cal-month">
                        <div class="ya-cal-weekdays">
                            <span>Пн</span><span>Вт</span><span>Ср</span><span>Чт</span><span>Пт</span><span>Сб</span><span>Вс</span>
                        </div>
                        <div class="ya-cal-grid" id="yaCalGrid"></div>
                    </div>
                    <div class="ya-cal-month ya-cal-month-2">
                        <div class="ya-cal-weekdays">
                            <span>Пн</span><span>Вт</span><span>Ср</span><span>Чт</span><span>Пт</span><span>Сб</span><span>Вс</span>
                        </div>
                        <div class="ya-cal-grid" id="yaCalGrid2"></div>
                    </div>
                </div>
                <div class="ya-cal-footer">
                    <span id="yaCalHint">Выберите дату заезда</span>
                    <button type="button" class="ya-cal-apply" onclick="yaApplyCalendar(event)">Готово</button>
                </div>
            </div>
        </div>
        <div class="ya-field ya-field-guests" id="yaGuestsField" onclick="yaToggleGuests(event)">
            <span class="ya-field-icon flaticon-users"></span>
            <div class="ya-field-text">
                <label>Гости</label>
                <span id="yaGuestsDisplay"><%= FormatGuestsDisplay(GetInitialAdultsCount().ToString(), QH("children_ages")) %></span>
            </div>
            <input type="hidden" name="adults" id="yaAdultsInput" value="<%= GetInitialAdultsCount().ToString() %>" />
            <input type="hidden" name="children_ages" id="yaChildrenAgesInput" value="<%= QH("children_ages") %>" />

            <div class="ya-guests-popup" id="yaGuestsPopup" onclick="event.stopPropagation();">
                <div class="ya-guests-row">
                    <div class="ya-guests-row-text">
                        <span class="ya-guests-row-title">Взрослые</span>
                        <span class="ya-guests-row-sub">От 18 лет</span>
                    </div>
                    <div class="ya-stepper">
                        <button type="button" class="ya-stepper-btn" onclick="yaAdjustAdults(-1)" aria-label="Меньше">−</button>
                        <span class="ya-stepper-value" id="yaAdultsValue"><%= GetInitialAdultsCount().ToString() %></span>
                        <button type="button" class="ya-stepper-btn" onclick="yaAdjustAdults(1)" aria-label="Больше">+</button>
                    </div>
                </div>
                <div class="ya-guests-row">
                    <div class="ya-guests-row-text">
                        <span class="ya-guests-row-title">Дети</span>
                        <span class="ya-guests-row-sub">До 17 лет</span>
                    </div>
                    <div class="ya-stepper">
                        <button type="button" class="ya-stepper-btn" onclick="yaAdjustChildren(-1)" aria-label="Меньше">−</button>
                        <span class="ya-stepper-value" id="yaChildrenValue">0</span>
                        <button type="button" class="ya-stepper-btn" onclick="yaAdjustChildren(1)" aria-label="Больше">+</button>
                    </div>
                </div>
                <div class="ya-guests-ages" id="yaChildrenAges"></div>
                <div class="ya-guests-footer">
                    <button type="button" class="ya-cal-apply" onclick="yaApplyGuests(event)">Готово</button>
                </div>
            </div>
        </div>
        <%-- Кнопка поиска: на компьютере — круглая красная с лупой (так просил владелец,
             как у Яндекс Путешествий), на телефоне — широкая кнопка с лупой и словом
             «Найти».

             Подпись лежит в своём span и НЕ убирается из разметки на компьютере, а
             прячется стилем «только для читалки»: display: none выкинул бы её и из
             доступного имени кнопки, и читалка объявляла бы просто «кнопка». Заодно
             подпись меняется на «Ищём…» во время поиска (search-form.js), и это слышно
             тоже.

             Значок — svg, а не смайлик 🔍: смайлик рисуется шрифтом системы и на части
             телефонов приезжает жёлто-синей картинкой, которая с красной кнопкой не
             сочетается никак. --%>
        <button type="submit" class="ya-search-btn" id="yaSearchBtn">
            <svg class="ya-search-btn-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                 stroke-width="2" stroke-linecap="round" aria-hidden="true" focusable="false">
                <circle cx="11" cy="11" r="7" />
                <path d="M20 20l-3.8-3.8" />
            </svg>
            <span class="ya-search-btn-text" id="yaSearchBtnText">Найти</span>
        </button>
    </form>
</div>

<%-- Ожидание выдачи. Значок меняется вместе с подписью (список шагов —
     yaPreloaderMessages в search-form.js), поэтому он в своей обёртке: на нём самом висит
     покачивание, а обёртка отыгрывает появление нового значка. Полоска под текстом —
     без процентов: сколько осталось, мы не знаем, а рисовать выдуманные проценты нельзя.
     Она просто показывает, что работа идёт. --%>
<div id="yaPreloader" class="ya-preloader">
    <div class="ya-preloader-icon">
        <span class="ya-preloader-emoji-box"><span class="ya-preloader-emoji" id="yaPreloaderEmoji">🔍</span></span>
    </div>
    <div class="ya-preloader-text">
        <span id="yaPreloaderMessage">Ищём отели…</span>
        <span class="ya-preloader-hint">Цены и свободные номера проверяем прямо сейчас — иногда это пара секунд</span>
    </div>
    <div class="ya-preloader-bar" aria-hidden="true"><span></span></div>
</div>

    <script defer src="/search-form.js?v=<%= HotelsFormat.AssetVersion("~/search-form.js") %>"></script>
