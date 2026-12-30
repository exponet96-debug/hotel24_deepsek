// Блок "Даты и гости" и карта "Где находится" на странице гостиницы /hotel/{id}.
//
// Даты и гости. Поля, календарь и попап гостей — готовые, из формы поиска: та же разметка,
// те же стили (search-form.css), тот же скрипт (search-form.js). Второй календарь на сайте
// заводить незачем, а разойтись они разошлись бы при первой же правке.
//
// С тех пор как над названием гостиницы появилась настоящая форма поиска (она ведёт на
// /online и ставит эту гостиницу первой), календарь и попап гостей живут в НЕЙ, а форма
// «Даты и гости» берёт их к себе на время выбора и возвращает обратно — см. hpToggleCalendar
// ниже. Поэтому поля этой формы зовутся hpCheckinInput, hpCheckoutInput, hpAdultsInput, а
// yaCheckinInput и соседние — это поля формы поиска, и выбор попадает и туда тоже: сутки у
// человека одни, и обе формы на странице должны показывать их одинаково.
//
// Форма ничего не отправляет на наш сервер: своей брони у сайта нет. Кнопка "Найти" берёт
// готовую партнёрскую ссылку (её собрал сервер вместе с affiliate_clid, см.
// HotelsFormat.EnrichBigDataHotelUrl) и подменяет в ней checkinDate, checkoutDate и adults.
// Имена параметров не выдуманы — подтверждены настоящей ссылкой из живого поиска, об этом
// написано там же, в EnrichBigDataHotelUrl.
//
// Карта. Скрипт Яндекс Карт тяжёлый, подключается только когда блок подходит к экрану. Ключ
// тот же открытый, что уже используется в map-fullscreen-*.js и PartCities.aspx.
//
// По клику открывается полноэкранная карта сайта — та же, что на /online и на лендингах
// городов (map-fullscreen-claude.js): список гостиниц сбоку, фильтры, цены на метках и
// догрузка соседей при перемещении. Её скрипт грузится только по этому клику, а если не
// загрузится — открывается прежняя модалка с одной меткой, она тут и осталась.
(function () {
    'use strict';

    var YMAPS_SRC = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU' +
        '&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';
    var ymapsLoading = false;
    var ymapsReadyQueue = [];

    var mapBox = null;
    var modal = null;
    var bigMap = null;

    function value(id) {
        var el = document.getElementById(id);
        return el ? el.value : '';
    }

    // ---- даты и гости ----------------------------------------------------------------

    // Сборка партнёрской ссылки с выбранными датами здесь больше не нужна: даты в неё
    // подставляет сервер (HotelsFormat.WithYandexStay), а кнопка «Найти» перезагружает
    // нашу же страницу формой.

    // ---- запоминание выбранных дат -----------------------------------------------------
    //
    // Выбор переживает переход на другие страницы: вернувшись на лендинг города, человек
    // увидит цены на те же даты, а не снова на сегодня-завтра (дочитывает это landing.js).
    //
    // localStorage, а не cookie: на сервер при каждом запросе это таскать незачем, нужно оно
    // только скриптам. Любое обращение в try: в приватном окне и при запрете на данные сайта
    // localStorage бросает исключение, и страница из-за этого падать не должна.
    var STAY_KEY = 'hotel24:stay';

    function saveStay() {
        var checkIn = value('yaCheckinInput');
        var checkOut = value('yaCheckoutInput');
        if (!checkIn || !checkOut) { return; }
        try {
            window.localStorage.setItem(STAY_KEY, JSON.stringify({
                checkin: checkIn,
                checkout: checkOut,
                adults: value('yaAdultsInput') || '1',
                savedAt: new Date().toISOString().slice(0, 10)
            }));
        } catch (e) {
            // Хранилище недоступно — выбор просто не переживёт переход. Не повод падать.
        }
    }

    // Календарь и попап гостей — чужие, из search-form.js, и события "применили" у них нет:
    // значения просто пишутся в скрытые поля, а скрытое поле change не бросает. Поэтому
    // оборачиваем сами функции применения. search-form.js подключён выше по странице, к этому
    // моменту функции уже объявлены, и вызовы по имени (из разметки через onclick и изнутри
    // самого search-form.js) разрешаются в момент вызова — обёртка подхватится.
    //
    // У календаря оборачивается yaCommitCalendar, а не yaApplyCalendar: запись в поля идёт
    // через неё обоими путями — и по кнопке "Готово", и по клику на дату выезда, который
    // закрывает календарь сам.
    function wrapAfter(name, after) {
        var original = window[name];
        if (typeof original !== 'function') { return; }
        window[name] = function () {
            var result = original.apply(this, arguments);
            after();
            return result;
        };
    }

    function wrapApply(name) {
        wrapAfter(name, saveStay);
    }

    // Выбранные сутки одной строкой — чтобы отличить «человек поменял даты» от «открыл
    // календарь и закрыл его на тех же самых».
    // Поля ИМЕННО этой формы, а не формы поиска сверху: по ним видно, менялись ли сутки
    // у страницы гостиницы. В форме поиска человек может выбрать что угодно — она уводит
    // на выдачу, а страницу перезагружать при этом незачем.
    function stayValue() {
        return value('hpCheckinInput') + '|' + value('hpCheckoutInput');
    }

    // ---- ожидание новой страницы -------------------------------------------------------
    //
    // Между закрытием календаря и новой страницей проходит время (сервер идёт к партнёру за
    // ценами), и всё это время экран стоит прежний: даты в поле уже новые, а номера и цены
    // под ними — ещё старые. Без признака ожидания это читается как «клик не приняли», и
    // человек жмёт ещё раз. Поэтому форма приглушается, а на месте иконки календаря
    // крутится спиннер (стили .hp-booking-form.is-loading в HotelPage.aspx).
    //
    // Страховка временем: перехода могло и не случиться — браузер его отменил, человек
    // вернулся «назад» из кэша. Вечная крутилка хуже её отсутствия.
    var FORM_LOADING_CLASS = 'is-loading';
    var FORM_LOADING_RESET_MS = 12000;

    function showFormLoading(form) {
        if (!form || form.classList.contains(FORM_LOADING_CLASS)) { return; }

        form.classList.add(FORM_LOADING_CLASS);
        window.setTimeout(function () { hideFormLoading(form); }, FORM_LOADING_RESET_MS);
    }

    function hideFormLoading(form) {
        if (form) { form.classList.remove(FORM_LOADING_CLASS); }
    }

    // ---- цены в клетках календаря ------------------------------------------------------
    //
    // Под числом в клетке стоит цена: сколько стоит заехать ИМЕННО в этот день на ту же
    // длительность, что человек уже выбрал. Нет цены — значит на эти сутки мест нет (или
    // партнёр не ответил), и в клетке остаётся одно число. Так просил владелец.
    //
    // Откуда цены: /hotelcalendar.ashx, по месяцу за запрос. Адреса подписаны сервером
    // заранее на три месяца вперёд и лежат в data-calendar-urls у формы — подпись в
    // браузере не подделать, поэтому месяцы и перечислены списком.
    //
    // Когда спрашиваем: только когда календарь открыт и только за те месяцы, что видны.
    // Каждый месяц спрашивается один раз за заход, ответ держим в памяти страницы.
    //
    // Сетку календаря рисует чужой скрипт (search-form.js, yaRenderCalendar) — он общий с
    // формой поиска на других страницах, и трогать его ради одной страницы незачем.
    // Поэтому оборачиваем его, как уже обёрнуты yaCommitCalendar и yaApplyGuests: после
    // каждой отрисовки дописываем цены в готовые клетки.
    var calendarUrls = null;
    var calendarMonths = {};
    var calendarNights = 0;
    var calendarCurrency = '';

    function monthKey(year, month) {
        return year + '-' + (month < 9 ? '0' : '') + (month + 1);
    }

    function dayKey(year, month, day) {
        return monthKey(year, month) + '-' + (day < 10 ? '0' : '') + day;
    }

    // «5 848» — тонкие пробелы по три разряда. Валюту в клетку не пишем: места нет, и она у
    // всех клеток одна (её показывает подпись над сеткой).
    function calendarPriceText(value) {
        var text = String(Math.round(value));
        var out = '';

        for (var i = 0; i < text.length; i++) {
            if (i > 0 && (text.length - i) % 3 === 0) { out += ' '; }
            out += text.charAt(i);
        }

        return out;
    }

    function loadCalendarMonth(year, month) {
        var key = monthKey(year, month);
        if (calendarMonths[key] || !calendarUrls || !calendarUrls[key] || !window.fetch) { return; }

        // Пометка «уже спрашиваем» ставится сразу: пока ответ едет, перерисовок сетки
        // бывает несколько, и второй запрос за тем же месяцем не нужен.
        calendarMonths[key] = { days: {} };

        fetch(calendarUrls[key], { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.json() : null; })
            .then(function (data) {
                if (!data || !data.days) { return; }

                calendarMonths[key] = { days: data.days };
                calendarNights = data.nights || calendarNights;
                calendarCurrency = data.currency || calendarCurrency;

                paintCalendarPrices();
            })
            .catch(function () {
                // Не ответило — клетки останутся без цен. Второй раз не ходим.
            });
    }

    // Подпись над сеткой: без неё число в клетке не говорит, за что оно.
    function calendarNote() {
        var popup = document.getElementById('yaCalPopup');
        if (!popup || !calendarNights) { return; }

        var note = popup.querySelector('.hp-cal-note');
        if (!note) {
            note = document.createElement('div');
            note.className = 'hp-cal-note';

            var months = popup.querySelector('.ya-cal-months');
            if (!months) { return; }
            months.parentNode.insertBefore(note, months);
        }

        var nights = calendarNights;
        var word = 'ночей';
        var lastTwo = nights % 100;
        var last = nights % 10;

        if (lastTwo < 11 || lastTwo > 14) {
            if (last === 1) { word = 'ночь'; }
            else if (last >= 2 && last <= 4) { word = 'ночи'; }
        }

        note.textContent = 'Цена за ' + nights + ' ' + word + ' с этой даты' +
            (calendarCurrency ? ', ' + calendarCurrency : '');
    }

    function paintGridPrices(gridId, year, month) {
        var grid = document.getElementById(gridId);
        if (!grid) { return; }

        var monthData = calendarMonths[monthKey(year, month)];
        var days = monthData ? monthData.days : null;
        var cells = grid.querySelectorAll('.ya-cal-day');
        var day = 0;

        for (var i = 0; i < cells.length; i++) {
            var cell = cells[i];
            if (cell.classList.contains('empty')) { continue; }

            day += 1;

            // Старую цену и цвет снимаем всегда: сетка перерисовывается при каждом
            // выборе, и прошлая цена иначе осталась бы висеть на чужом числе.
            var old = cell.querySelector('.hp-cal-price');
            if (old) { cell.removeChild(old); }
            cell.classList.remove('is-free', 'is-busy');

            var price = days ? days[dayKey(year, month, day)] : null;

            // Дня нет в ответе — партнёр промолчал или до него не дошли по времени. Мы о
            // нём ничего не знаем, и красить клетку не во что.
            if (price === null || price === undefined) { continue; }

            // Ноль — партнёр ответил, мест нет: клетка красная и без числа. Иначе
            // зелёная, и в ней цена. Так просил владелец.
            if (!price) {
                cell.classList.add('is-busy');
                continue;
            }

            cell.classList.add('is-free');

            var tag = document.createElement('span');
            tag.className = 'hp-cal-price';
            tag.textContent = calendarPriceText(price);
            cell.appendChild(tag);
        }
    }

    function paintCalendarPrices() {
        var view = window.yaCalViewDate;
        if (!view || !calendarUrls) { return; }

        var year = view.getFullYear();
        var month = view.getMonth();
        var next = new Date(year, month + 1, 1);

        loadCalendarMonth(year, month);
        loadCalendarMonth(next.getFullYear(), next.getMonth());

        paintGridPrices('yaCalGrid', year, month);
        paintGridPrices('yaCalGrid2', next.getFullYear(), next.getMonth());

        calendarNote();
    }

    function initCalendarPrices() {
        var form = document.getElementById('hpBookingForm');
        if (!form || typeof window.yaRenderCalendar !== 'function') { return; }

        try {
            calendarUrls = JSON.parse(form.getAttribute('data-calendar-urls') || 'null');
        } catch (e) {
            calendarUrls = null;
        }

        if (!calendarUrls) { return; }

        var original = window.yaRenderCalendar;
        window.yaRenderCalendar = function () {
            var result = original.apply(this, arguments);

            // Цены в клетках — цены ЭТОЙ гостиницы, и показывать их уместно только когда
            // календарь открыт у формы «Даты и гости». В форме поиска сверху выбирают
            // сутки для поиска по городу, и цена одной гостиницы там ввела бы в
            // заблуждение.
            if (calendarBorrowed) { paintCalendarPrices(); }

            return result;
        };
    }

    // ---- общий календарь и общий выбор гостей -----------------------------------------
    //
    // Календарь на странице один, и живёт он в форме поиска над названием гостиницы
    // (SearchForm.ascx). Форма «Даты и гости» ниже берёт его к себе на время выбора и
    // возвращает обратно.
    //
    // Почему не свой второй. Два одинаковых набора идентификаторов в одном документе
    // сломали бы обе формы сразу: search-form.js ищет поля по именам вроде yaCalPopup и
    // yaCheckinInput и нашёл бы первое попавшееся. А вторая реализация выбора дат — с
    // диапазоном, достройкой выезда, прошедшими днями и запретом листать в прошлое —
    // разошлась бы с первой при первой же правке. Тот же приём уже работает на лендинге
    // (окно «Когда поедете?» в landing.js).
    //
    // Выбор, сделанный здесь, попадает и в поля формы поиска: обе формы на странице
    // показывают одни и те же сутки, и это правильно — сутки у человека одни.
    var calendarHome = null;
    var guestsHome = null;
    var calendarBorrowed = false;
    var guestsBorrowed = false;

    function popupHome(popup) {
        return { parent: popup.parentNode, next: popup.nextSibling };
    }

    function closeAllPopups() {
        var list = document.querySelectorAll('.ya-cal-popup.open, .ya-guests-popup.open');
        for (var i = 0; i < list.length; i++) { list[i].classList.remove('open'); }
    }

    function returnCalendar() {
        var popup = document.getElementById('yaCalPopup');
        calendarBorrowed = false;
        if (!popup || !calendarHome) { return; }

        popup.classList.remove('open');
        calendarHome.parent.insertBefore(popup, calendarHome.next);
    }

    function returnGuests() {
        var popup = document.getElementById('yaGuestsPopup');
        guestsBorrowed = false;
        if (!popup || !guestsHome) { return; }

        popup.classList.remove('open');
        guestsHome.parent.insertBefore(popup, guestsHome.next);
    }

    function setValue(id, text) {
        var el = document.getElementById(id);
        if (el) { el.value = text; }
    }

    // Имя НЕ copyText: так уже зовётся копирование ссылки в буфер ниже (initShare), и
    // объявление там перебивает здешнее целиком: подпись дат вместо переноса уходила в
    // буфер обмена и оставалась старой.
    function copyLabel(fromId, toId) {
        var from = document.getElementById(fromId);
        var to = document.getElementById(toId);
        if (from && to) { to.textContent = from.textContent; }
    }

    // Нажали на поле дат формы «Даты и гости».
    function hpToggleCalendar(e) {
        if (e && e.stopPropagation) { e.stopPropagation(); }

        var popup = document.getElementById('yaCalPopup');
        var field = document.getElementById('hpDateField');
        if (!popup || !field) { return; }

        if (calendarBorrowed && popup.classList.contains('open')) {
            returnCalendar();
            return;
        }

        closeAllPopups();
        returnGuests();

        if (!calendarHome) { calendarHome = popupHome(popup); }
        field.appendChild(popup);
        calendarBorrowed = true;

        // Календарь показывает сутки ЭТОЙ формы, а не те, что стоят в форме поиска.
        if (typeof window.yaParseDate === 'function') {
            window.yaSelStart = window.yaParseDate(value('hpCheckinInput'));
            window.yaSelEnd = window.yaParseDate(value('hpCheckoutInput'));
        }

        if (typeof window.yaRenderCalendar === 'function') { window.yaRenderCalendar(); }
        popup.classList.add('open');
    }

    // То же самое для выбора гостей.
    function hpToggleGuests(e) {
        if (e && e.stopPropagation) { e.stopPropagation(); }

        var popup = document.getElementById('yaGuestsPopup');
        var field = document.getElementById('hpGuestsField');
        if (!popup || !field) { return; }

        if (guestsBorrowed && popup.classList.contains('open')) {
            returnGuests();
            return;
        }

        closeAllPopups();
        returnCalendar();

        if (!guestsHome) { guestsHome = popupHome(popup); }
        field.appendChild(popup);
        guestsBorrowed = true;

        setValue('yaAdultsInput', value('hpAdultsInput') || '2');
        setValue('yaChildrenAgesInput', value('hpChildrenAgesInput'));

        if (typeof window.yaInitGuestsFromInputs === 'function') { window.yaInitGuestsFromInputs(); }
        if (typeof window.yaRenderGuestsPopup === 'function') { window.yaRenderGuestsPopup(); }
        popup.classList.add('open');
    }

    // Выбор записан в поля формы поиска — переносим его и в поля этой формы.
    function syncCalendarToBookingForm() {
        setValue('hpCheckinInput', value('yaCheckinInput'));
        setValue('hpCheckoutInput', value('yaCheckoutInput'));
        copyLabel('yaDateDisplay', 'hpDateDisplay');
    }

    function syncGuestsToBookingForm() {
        setValue('hpAdultsInput', value('yaAdultsInput'));
        setValue('hpChildrenAgesInput', value('yaChildrenAgesInput'));
        copyLabel('yaGuestsDisplay', 'hpGuestsDisplay');
    }

    // Клик мимо закрывает всплывающие окна (этим занимается search-form.js) — вернуть их
    // на место должны мы: иначе они остались бы висеть внутри чужой формы.
    document.addEventListener('click', function () {
        if (calendarBorrowed) { returnCalendar(); }
        if (guestsBorrowed) { returnGuests(); }
    });

    // Подпись в поле дат. Сервер её не пишет: он отдаёт «Когда едем?», а настоящие сутки
    // лежат в скрытых полях. Раньше подпись ставил search-form.js — но он знает только про
    // поля формы поиска, и теперь это её подпись, а не наша.
    //
    // Формат берём у него же (yaFormatShort), чтобы обе формы на странице подписывались
    // одинаково.
    function initBookingDisplays() {
        if (typeof window.yaParseDate !== 'function' || typeof window.yaFormatShort !== 'function') {
            return;
        }

        var el = document.getElementById('hpDateDisplay');
        var from = window.yaParseDate(value('hpCheckinInput'));
        var to = window.yaParseDate(value('hpCheckoutInput'));
        if (!el || !from || !to) { return; }

        // Тот же вид, что у формы поиска (yaUpdateDisplay): в одном месяце месяц пишется раз.
        // Две формы на одной странице должны подписывать одни и те же сутки одинаково.
        if (from.getFullYear() === to.getFullYear() && from.getMonth() === to.getMonth()) {
            el.textContent = from.getDate() + ' – ' + window.yaFormatShort(to);
        } else {
            el.textContent = window.yaFormatShort(from) + ' – ' + window.yaFormatShort(to);
        }
    }

    window.hpToggleCalendar = hpToggleCalendar;
    window.hpToggleGuests = hpToggleGuests;

    function initDatesForm() {
        var form = document.getElementById('hpBookingForm');
        var button = document.getElementById('hpBookingSubmit');
        if (!form || !button) { return; }

        wrapApply('yaCommitCalendar');
        wrapApply('yaApplyGuests');

        initBookingDisplays();

        // Перенос выбора в поля этой формы — первым делом после применения, до всего
        // остального: ниже по нему решают, менялись ли сутки.
        wrapAfter('yaCommitCalendar', function () {
            if (calendarBorrowed) { syncCalendarToBookingForm(); }
        });

        wrapAfter('yaApplyGuests', function () {
            if (guestsBorrowed) { syncGuestsToBookingForm(); }
            returnGuests();
        });

        // Календарь закрылся — страница сама перезагружается на выбранные сутки, не
        // дожидаясь кнопки «Найти». Просил владелец, и это честнее: человек, закрывший
        // календарь, уже выбрал, а цены вокруг (номера, полоса соседних дат, цена в кнопке)
        // до перезагрузки остаются от прежних суток.
        //
        // Оборачивается yaCommitCalendar, а не yaApplyCalendar: через неё даты попадают в
        // поля обоими путями — кликом по дате выезда, который закрывает календарь сам, и
        // кнопкой «Готово». Обёртка ложится поверх той, что запоминает выбор (wrapApply
        // выше), поэтому выбор успевает сохраниться до ухода страницы.
        //
        // Закрытие мимо (клик вне календаря) сюда не попадает: там даты в поля не
        // записываются вовсе, и перезагружать нечего.
        var appliedStay = stayValue();

        wrapAfter('yaCommitCalendar', function () {
            // Календарь одалживала форма поиска сверху, а не эта: она уводит на выдачу
            // сама, и перезагружать страницу гостиницы на выбранные там сутки нельзя —
            // человек собирался искать, а не менять даты у этой гостиницы.
            var wasBorrowed = calendarBorrowed;
            returnCalendar();

            if (!wasBorrowed) { return; }

            // Сутки те же — перезагружать страницу незачем.
            if (stayValue() === appliedStay) { return; }
            appliedStay = stayValue();

            showFormLoading(form);

            // Тот же POST, что и по кнопке «Найти»: сервер отвечает редиректом на
            // подписанный адрес этой же страницы (RedirectToSignedStay).
            //
            // requestSubmit, а не submit: он шлёт событие submit, а по нему общий
            // footer.js заводит спиннер в самой кнопке «Найти» — так же, как на всех
            // остальных формах сайта. Метод submit() событий не шлёт вовсе, и кнопка
            // осталась бы спокойной. Старые браузеры requestSubmit не знают — там
            // остаётся submit(), и ожидание показывает приглушённая форма.
            if (typeof form.requestSubmit === 'function') {
                form.requestSubmit(button);
            } else {
                form.submit();
            }
        });

        initCalendarPrices();

        // Форма уходит на сервер сама (method="post"), а он отвечает редиректом на
        // подписанный адрес этой же страницы с выбранными сутками — см. RedirectToSignedStay
        // в HotelPage.aspx.vb. Здесь остаётся только запомнить выбор: страница
        // перезагрузится, и на следующей гостинице даты должны быть те же.
        //
        // Раньше кнопка уводила к партнёру: показывать выбранные сутки у себя было нечем.
        // Теперь на странице и номера с ценами, и полоса соседних дат, и цена в кнопке —
        // всё на выбранные даты, и уходить за этим к партнёру незачем. К нему ведут
        // кнопки «Выбрать» и «Посмотреть цены и забронировать», и сутки в них те же.
        button.addEventListener('click', function () {
            // На случай, если человек нажал "Найти", не закрывая попап кнопкой "Готово".
            saveStay();
            showFormLoading(form);
        });
    }

    // ---- карты -----------------------------------------------------------------------

    function loadYmaps(onReady) {
        if (window.ymaps && window.ymaps.ready) {
            window.ymaps.ready(onReady);
            return;
        }

        ymapsReadyQueue.push(onReady);
        if (ymapsLoading) { return; }
        ymapsLoading = true;

        var script = document.createElement('script');
        script.src = YMAPS_SRC;
        script.async = true;
        script.onload = function () {
            if (!window.ymaps || !window.ymaps.ready) { return; }
            window.ymaps.ready(function () {
                while (ymapsReadyQueue.length) {
                    ymapsReadyQueue.shift()();
                }
            });
        };
        script.onerror = function () {
            // Карта не пришла — показываем вместо неё адрес, он и так рядом.
            ymapsLoading = false;
            ymapsReadyQueue.length = 0;
            if (mapBox) { mapBox.classList.add('is-failed'); }
        };
        document.head.appendChild(script);
    }

    function coords(box) {
        var lat = parseFloat(box.getAttribute('data-lat'));
        var lng = parseFloat(box.getAttribute('data-lng'));
        return (isNaN(lat) || isNaN(lng)) ? null : [lat, lng];
    }

    function placeMap(container, point, zoom, withControls) {
        var map = new window.ymaps.Map(container, {
            center: point,
            zoom: zoom,
            controls: withControls ? ['zoomControl', 'typeSelector', 'fullscreenControl'] : ['zoomControl']
        }, { suppressMapOpenBlock: true });

        if (!withControls) {
            // Превью не двигают и не масштабируют: по клику открывается большая карта, и
            // всё, что человек подвинул здесь, там всё равно пропадёт.
            //
            // Дело не только в порядке. На телефоне перетаскивание гасило само касание:
            // Яндекс.Карты забирают touch себе (иначе страница уезжала бы вместе с картой),
            // браузер после этого клик не делает, и до кнопки касание не доходило — карта
            // по нажатию просто не открывалась. Сверху лежит ещё и прозрачный слой
            // (addMapTapLayer), но правильнее, чтобы забирать касание было некому.
            //
            // Колесо мыши по той же причине оставляем странице: иначе прокрутка до блока
            // застревает в карте. В модалке наоборот — там и колесо, и перетаскивание
            // естественны, поэтому ничего не выключаем.
            map.behaviors.disable(['scrollZoom', 'drag', 'multiTouch', 'dblClickZoom',
                                   'rightMouseButtonMagnifier', 'leftMouseButtonMagnifier']);
        }

        map.geoObjects.add(new window.ymaps.Placemark(point, {}, {
            preset: 'islands#violetDotIcon'
        }));
        return map;
    }

    // ---- модалка с большой картой ----------------------------------------------------

    function buildModal() {
        var root = document.createElement('div');
        root.className = 'hp-map-modal';
        root.setAttribute('role', 'dialog');
        root.setAttribute('aria-modal', 'true');
        root.setAttribute('aria-label', 'Карта');

        var inner = document.createElement('div');
        inner.className = 'hp-map-modal-inner';

        var head = document.createElement('div');
        head.className = 'hp-map-modal-head';

        var title = document.createElement('div');
        title.className = 'hp-map-modal-title';
        var addressNode = document.querySelector('.hp-map-address');
        title.textContent = addressNode ? (addressNode.textContent || '').trim() : 'Где находится';
        head.appendChild(title);

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'hp-map-modal-close';
        close.setAttribute('aria-label', 'Закрыть');
        close.innerHTML = '&times;';
        close.addEventListener('click', closeModal);
        head.appendChild(close);

        inner.appendChild(head);

        var canvas = document.createElement('div');
        canvas.className = 'hp-map-big';
        inner.appendChild(canvas);

        root.appendChild(inner);
        root.addEventListener('click', function (e) {
            if (e.target === root) { closeModal(); }
        });

        document.body.appendChild(root);
        return { root: root, canvas: canvas };
    }

    function openModal() {
        var point = coords(mapBox);
        if (!point) { return; }

        loadYmaps(function () {
            if (!modal) { modal = buildModal(); }
            modal.root.classList.add('is-open');
            document.body.style.overflow = 'hidden';

            if (!bigMap) {
                bigMap = placeMap(modal.canvas, point, 16, true);
            } else {
                // Карта строилась под прежний размер окна — после показа пересчитываем.
                bigMap.container.fitToViewport();
                bigMap.setCenter(point, 16);
            }
        });
    }

    function closeModal() {
        if (modal) { modal.root.classList.remove('is-open'); }
        document.body.style.overflow = '';
    }

    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && modal && modal.root.classList.contains('is-open')) {
            closeModal();
        }
    });

    // ---- маленькая карта в блоке -----------------------------------------------------

    // ---- полноэкранная карта сайта ----------------------------------------------------
    //
    // По клику на карту открывается та же карта, что на /online и на лендингах городов:
    // список гостиниц сбоку, фильтры, цены на метках и догрузка соседей при перемещении.
    // Так просил владелец — «такую же карту, как в online».
    //
    // Рисует её map-fullscreen-claude.js, самый большой скрипт сайта (~104 КБ). На странице
    // гостиницы он не нужен до клика, поэтому грузим его здесь и только по клику. Адрес (с
    // версией) лежит в data-map-script у самой карты: собирать его в скрипте значило бы
    // повторять AssetVersion, а он серверный.
    //
    // Сама гостиница приходит готовым объектом в data-hotel (MapHotelJson на сервере):
    // карточек выдачи .h-card, с которых скрипт обычно собирает гостиницы, на этой странице
    // нет. Соседей карта добирает сама, перемещением (MapMove.ashx) — сутки, город и
    // «метки ведут на наши страницы» она берёт из window.temp (#mapTempData).
    //
    // Не загрузилось или скрипт не отдал точку входа — открываем прежнюю модалку с одной
    // меткой. Карта по клику должна открыться в любом случае.
    var bigMapScriptState = '';
    var bigMapQueue = [];

    function loadBigMapScript(onDone) {
        if (bigMapScriptState === 'ready') { onDone(true); return; }
        if (bigMapScriptState === 'failed') { onDone(false); return; }

        bigMapQueue.push(onDone);
        if (bigMapScriptState === 'loading') { return; }

        var src = mapBox ? mapBox.getAttribute('data-map-script') : '';
        if (!src) { bigMapScriptState = 'failed'; flushBigMapQueue(false); return; }

        bigMapScriptState = 'loading';

        var script = document.createElement('script');
        script.src = src;
        script.onload = function () {
            var ok = typeof window.openHotelsMap === 'function';
            bigMapScriptState = ok ? 'ready' : 'failed';
            flushBigMapQueue(ok);
        };
        script.onerror = function () {
            bigMapScriptState = 'failed';
            flushBigMapQueue(false);
        };
        document.body.appendChild(script);
    }

    function flushBigMapQueue(ok) {
        while (bigMapQueue.length) { bigMapQueue.shift()(ok); }
    }

    function hotelForBigMap(point) {
        var hotel = null;

        try {
            hotel = JSON.parse(mapBox.getAttribute('data-hotel') || 'null');
        } catch (e) {
            hotel = null;
        }

        // Координаты важнее всего: без них карте нечего показывать. Сервер кладёт их в тот
        // же объект, но если data-hotel не разобрался — собираем минимум из data-lat/lng,
        // по которым и так строится маленькая карта.
        if (!hotel || !hotel.coords) {
            hotel = { coords: point, name: hotelName(), price: '', url: location.pathname + location.search };
        }

        // Цена на метке — та же, что в кнопке «Выбрать»: самое дешёвое предложение на
        // ВЫБРАННЫЕ сутки, его принёс блок номеров (data-cheapest). Серверная цена из
        // bigdata к этим суткам не привязана, поэтому она тут запасная.
        //
        // Это не придирка: без цены карта метку вообще не ставит (addHotelPlacemark), и
        // гостиница, ради которой карту открыли, на ней бы не появилась.
        var list = document.querySelector('.hp-rooms-list[data-cheapest]');
        var cheapest = list ? (list.getAttribute('data-cheapest') || '') : '';
        if (cheapest) { hotel.price = cheapest; }

        return hotel;
    }

    // Прозрачный слой поверх превью — чтобы касание приходило нам, а не карте.
    //
    // Кладётся внутрь самой кнопки, последним: клик по нему всплывает до кнопки, и
    // отдельного обработчика не нужно. Высокий z-index — чтобы оказаться над слоями
    // Яндекс.Карт, они свои рисуют внутри этой же кнопки.
    //
    // Нужен ровно на телефоне: там касание по карте до кнопки не доходило вовсе
    // (см. placeMap). На мыши ничего не меняется — клик и так приходил.
    function addMapTapLayer(container) {
        if (!container || container.querySelector('.hp-map-tap')) { return; }

        var layer = document.createElement('span');
        layer.className = 'hp-map-tap';
        layer.setAttribute('aria-hidden', 'true');
        container.appendChild(layer);
    }

    function openBigMap() {
        var point = coords(mapBox);
        if (!point) { return; }

        loadBigMapScript(function (ok) {
            if (!ok) { openModal(); return; }

            var hotel = hotelForBigMap(point);
            window.openHotelsMap([hotel], hotel, true);
        });
    }

    function initMap() {
        mapBox = document.getElementById('hpMap');
        if (!mapBox) { return; }

        var point = coords(mapBox);
        if (!point) { return; }

        mapBox.addEventListener('click', openBigMap);

        // Адрес в шапке страницы открывает ту же карту. Обработчик здесь, а не своим
        // куском: карта одна, и точка входа у неё должна быть одна. Кнопки нет (нет
        // координат) — ничего и не вешаем.
        var address = document.getElementById('hpHeadAddress');
        if (address) { address.addEventListener('click', openBigMap); }

        var start = function () {
            loadYmaps(function () {
                placeMap(mapBox, point, 15, false);
                addMapTapLayer(mapBox);
            });
        };

        if (typeof IntersectionObserver === 'undefined') {
            start();
            return;
        }

        var observer = new IntersectionObserver(function (entries, obs) {
            for (var i = 0; i < entries.length; i++) {
                if (entries[i].isIntersecting) {
                    obs.disconnect();
                    start();
                    return;
                }
            }
        }, { rootMargin: '200px 0px' });

        observer.observe(mapBox);
    }

    // ---- уход к партнёру ---------------------------------------------------------------
    //
    // Со страницы гостиницы к партнёру ведут ДВА места, и оба до этой правки не считались
    // ни Метрикой, ни GA4: ссылка "Посмотреть цены и забронировать" и кнопка "Найти" в
    // блоке дат (она открывает тот же адрес, но с выбранными датами).
    //
    // Отправку делает общий reachPartnerOutboundGoal из footer.js — тот же, что считает
    // переходы с карточек выдачи. Партнёра он здесь определяет по самому адресу: выдачи на
    // этой странице нет, и window.temp с партнёром тоже (см. partnerFromUrl там же).
    //
    // Название гостиницы — из скрытого span'а в шапке: там лежит ровно оно, без лишнего.
    //
    // Раньше его брали из h1, и это работало, пока в h1 стояло одно название. Теперь там
    // фраза целиком — «Бронирование гостиницы — Космос в Москве», да ещё и звёзды следом
    // (их textContent тоже прихватывал), и в отчёте вместо названия оказалась бы она.
    //
    // h1 оставлен запасным вариантом: если span когда-нибудь уберут из разметки, в отчёте
    // будет хоть что-то, а не пустое поле.
    function hotelName() {
        var head = document.querySelector('.hp-head');
        var name = head && head.getAttribute ? (head.getAttribute('data-hotel-name') || '').trim() : '';
        if (name) { return name; }

        var hidden = document.querySelector('.hp-head .title');
        name = hidden ? (hidden.textContent || '').trim() : '';
        if (name) { return name; }

        var el = document.querySelector('.hp-head-name');
        return el ? (el.textContent || '').trim() : '';
    }

    function reachBookingOutbound(place, url) {
        if (typeof reachPartnerOutboundGoal !== 'function') { return; }
        reachPartnerOutboundGoal({ place: place, url: url, name: hotelName() });
    }

    // ---- поделиться --------------------------------------------------------------------
    //
    // На телефоне открывается родное окно «Поделиться» (navigator.share) — оттуда ссылка
    // уходит в мессенджер одним касанием. На десктопе такого окна чаще всего нет, поэтому
    // адрес копируется в буфер, и кнопка об этом говорит: молчаливое копирование —
    // половина кнопки, человек не знает, сработало ли.
    //
    // Какой адрес. Канонический из <link rel="canonical"> плюс выбранные сутки из адреса
    // страницы: получатель должен увидеть те же даты и те же цены, что и отправитель.
    // Служебные параметры (debug) не несём.
    //
    // Подпись sig оставляем намеренно: без неё страница откроет сутки по умолчанию, а не
    // те, которыми делились (см. StayQueryAccepted в HotelPage.aspx.vb). Секрета в ней
    // нет — это подпись самих параметров, не человека.
    var SHARE_PARAMS = ['checkin', 'checkout', 'adults', 'sig'];

    function shareUrl() {
        var canonical = document.querySelector('link[rel="canonical"]');
        var base = canonical ? canonical.getAttribute('href') : '';
        if (!base) { base = location.origin + location.pathname; }

        var from = new URLSearchParams(location.search);
        var keep = [];

        for (var i = 0; i < SHARE_PARAMS.length; i++) {
            var name = SHARE_PARAMS[i];
            var value = from.get(name);
            if (value) { keep.push(encodeURIComponent(name) + '=' + encodeURIComponent(value)); }
        }

        return keep.length ? base + '?' + keep.join('&') : base;
    }

    function shareDone(btn, text) {
        if (btn.getAttribute('data-done') === '1') { return; }
        btn.setAttribute('data-done', '1');

        var was = btn.innerHTML;
        btn.classList.add('is-done');
        btn.textContent = text;

        window.setTimeout(function () {
            btn.classList.remove('is-done');
            btn.innerHTML = was;
            btn.removeAttribute('data-done');
        }, 2000);
    }

    function copyText(text) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            return navigator.clipboard.writeText(text);
        }

        // Старые браузеры и страницы без защищённого соединения: clipboard там нет вовсе.
        return new Promise(function (resolve, reject) {
            try {
                var field = document.createElement('textarea');
                field.value = text;
                field.setAttribute('readonly', 'readonly');
                field.style.position = 'fixed';
                field.style.top = '-1000px';
                document.body.appendChild(field);
                field.select();

                var ok = document.execCommand('copy');
                document.body.removeChild(field);

                if (ok) { resolve(); } else { reject(); }
            } catch (e) {
                reject();
            }
        });
    }

    function initShare() {
        var btn = document.getElementById('hpShare');
        if (!btn) { return; }

        btn.addEventListener('click', function () {
            var url = shareUrl();
            var title = hotelName() || 'Гостиница';

            if (navigator.share) {
                // Отказ — это и «передумал, закрыл окно», и настоящая ошибка. Различить их
                // нельзя, и ругаться в ответ на закрытое окно не стоит: молчим.
                navigator.share({ title: title, url: url }).catch(function () { });
                return;
            }

            copyText(url).then(function () {
                shareDone(btn, 'Ссылка скопирована');
            }, function () {
                // Не дали скопировать — показываем адрес, его можно взять руками.
                window.prompt('Ссылка на эту страницу:', url);
            });
        });
    }

    function initOutbound() {
        var link = document.querySelector('.hotel-page-book');
        if (!link) { return; }

        // Переход делает сама ссылка в текущей вкладке, ничего не отменяем и не ждём.
        // Учёт клика использует sendBeacon и не задерживает переход (см. footer.js).
        link.addEventListener('click', function () {
            reachBookingOutbound('hotel_page_button', link.getAttribute('href'));
        });
    }

    // Цель «booking» — нажатие «Забронировать» в карточке номера.
    //
    // Это другое событие, чем уход по кнопке страницы: там посетитель идёт смотреть цены,
    // здесь он уже выбрал конкретный номер с конкретной ценой. Владелец попросил считать
    // именно его, поэтому цель отдельная и с собственным именем.
    //
    // Слушаем документ, а не кнопки: список номеров приезжает отдельным запросом
    // (HotelRooms.ashx) и переписывается заново при смене дат — навешенные на кнопки
    // обработчики после этого пропали бы вместе с прежней разметкой.
    //
    // Ссылка открывается в текущей вкладке: при уходе в приложение не остаётся отдельной
    // пустой вкладки, а кнопка «Назад» возвращает на страницу гостиницы. Метрику не блокируем.
    //
    // Вместе с ней уходит и обычный учёт перехода к партнёру (reachPartnerOutboundGoal):
    // цель travel_yandex, событие GA4 partner_click и запись в свою таблицу кликов. До
    // этого кнопка номера не считалась уходом вовсе, хотя ведёт ровно туда же, куда и
    // кнопка страницы, — только сразу на выбранный номер.
    //
    // Цену берём из строки ТОГО тарифа, по которому нажали (.hp-room-offer), а не из
    // карточки номера: тарифов у номера несколько, и цены у них разные — «без питания» и
    // «с завтраком» отличаются вдвое. Брать первую попавшуюся значило бы писать в отчёт
    // цену другого тарифа. Заголовок страницы знает только «от», название гостиницы общее.
    function initRoomsGoal() {
        document.addEventListener('click', function (e) {
            var btn = e.target && e.target.closest ? e.target.closest('.hp-room-book') : null;
            if (!btn) { return; }

            if (typeof ym === 'function') { ym(9288445, 'reachGoal', 'booking'); }

            var row = btn.closest ? (btn.closest('.hp-room-offer') || btn.closest('.hp-room')) : null;
            var priceEl = row ? row.querySelector('.hp-room-price') : null;

            if (typeof reachPartnerOutboundGoal === 'function') {
                reachPartnerOutboundGoal({
                    place: 'hotel_room_button',
                    url: btn.getAttribute('href'),
                    name: hotelName(),
                    price: priceEl ? (priceEl.textContent || '') : ''
                });
            }
        });
    }

    // Свободные номера на сегодня — отдельным запросом (HotelRooms.ashx, адрес в
    // data-rooms-url). В отрисовке страницы этого запроса нет намеренно: ответ партнёра —
    // HTTPS-вызов, и документ отдавался бы заметно дольше. Тот же приём, что у живых
    // фотографий в hotel-gallery.js.
    //
    // Пустой ответ (204) значит "показывать нечего": номеров на эти сутки нет, партнёр не
    // ответил или ключей нет. Тогда убираем пустое место целиком — заголовок над пустотой
    // читался бы как "мест нет", а это другое утверждение.
    //
    // Адрес снимаем сразу: второй попытки не делаем, в том числе при возврате кнопкой
    // "назад".
    function loadRooms() {
        var slot = document.querySelector('.hp-rooms[data-rooms-url]');
        if (!slot || !window.fetch) { return; }

        var url = slot.getAttribute('data-rooms-url');
        slot.removeAttribute('data-rooms-url');
        if (!url) { return; }

        fetch(url, { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
            .then(function (html) {
                // Пусто — показывать нечего (204 или ошибка), слот убираем. По самой
                // разметке больше не судим: теперь сервер присылает и «мест нет», а в ней
                // списка номеров нет вовсе.
                if (!html) {
                    if (slot.parentNode) { slot.parentNode.removeChild(slot); }
                    return;
                }
                slot.innerHTML = html;
                initRoomGalleries(slot);
                applyCheapestPrice(slot);
            })
            .catch(function () {
                if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            });
    }

    // Цена в верхней кнопке «Выбрать». Сервер её не знает: у него цена только из bigdata,
    // а она не привязана к выбранным суткам (см. HeadBookingLabel в HotelPage.aspx.vb).
    // Зато её знает блок номеров — он только что посчитан на ТЕ ЖЕ сутки и принёс самое
    // дешёвое предложение в data-cheapest.
    //
    // Нечего поставить — кнопка остаётся «Выбрать»: это честнее цены не про те даты.
    function applyCheapestPrice(slot) {
        var list = slot.querySelector('.hp-rooms-list[data-cheapest]');
        if (!list) { return; }

        var price = list.getAttribute('data-cheapest');
        if (!price) { return; }

        var cta = document.querySelector('.hp-head-cta');
        if (cta) { cta.textContent = 'Выбрать от ' + price; }
    }

    // Маленькие галереи в карточках номеров. Разметку рисует HotelsApp.HotelRoomsBlock:
    // один img, адреса остальных снимков строкой в data-photos через вертикальную черту.
    // Подменяем src, а не показываем спрятанные картинки: скрытые браузер всё равно качает.
    //
    // Обработчик один на весь блок, а не по кнопке на галерею: карточки приезжают аяксом,
    // и вешать слушателей на каждую пришлось бы после каждой загрузки.
    //
    // По самому снимку открывается полноэкранный просмотрщик. На телефоне стрелки
    // спрятаны (узкая коробка), и это там единственный способ посмотреть остальные кадры —
    // зато в просмотрщике они все сразу, полоской.
    function initRoomGalleries(root) {
        root.addEventListener('click', function (e) {
            var target = e.target;
            if (!target || !target.closest) { return; }

            var nav = target.closest('.hp-room-nav');
            var gallery = target.closest('.hp-room-gallery');
            if (!gallery) { return; }

            var index = parseInt(gallery.getAttribute('data-index'), 10);
            if (isNaN(index)) { index = 0; }

            // В data-photos лежат КРУПНЫЕ адреса — для полноэкранного просмотра; в самой
            // карточке показан маленький кадр (см. HotelRoomsBlock.GalleryHtml). Поэтому
            // список всегда берём отсюда, а не из src показанной картинки.
            var photos = (gallery.getAttribute('data-photos') || '').split('|').filter(Boolean);
            if (!photos.length) { return; }
            if (index >= photos.length) { index = 0; }

            // Клик по самому снимку — полноэкранный просмотрщик: тот же, что у фотографий
            // гостиницы (hotel-gallery.js), со стрелками, полоской миниатюр и Esc. Второй
            // такой же писать незачем.
            //
            // Нет его на странице — листаем в карточке, как листали бы и без него.
            if (!nav) {
                if (!target.classList.contains('hp-room-photo')) { return; }

                if (typeof window.hotelRoomPhotos === 'function') {
                    window.hotelRoomPhotos(photos, index);
                    return;
                }
            }

            if (photos.length < 2) { return; }

            var step = nav && nav.classList.contains('hp-room-prev') ? -1 : 1;

            index = (index + step + photos.length) % photos.length;
            gallery.setAttribute('data-index', index);

            var img = gallery.querySelector('.hp-room-photo');
            if (img) { img.src = photos[index]; }

            var count = gallery.querySelector('.hp-room-count');
            if (count) { count.textContent = (index + 1) + '/' + photos.length; }
        });
    }

    // Жильё рядом — тем же приёмом: сервер отдаёт готовую разметку (/hotelnearby.ashx),
    // 204 означает «показывать нечего», и тогда слот убирается целиком.
    // Пояснение гида про метро — приезжает отдельным запросом (/hotelguide.ashx) и
    // только тогда, когда человек пришёл со страницы станции: номер станции стоит в
    // адресе ЭТОЙ страницы (?metro=123, его ставит лендинг метро).
    //
    // Номер берём здесь, а не из разметки, и это не прихоть: страница лежит в серверном
    // кэше и одна на всех, а станция у каждого своя. Попади номер в разметку — следующий
    // посетитель увидел бы пояснение про чужую станцию.
    //
    // Пусто (204) — станции нет, она далеко или модель промолчала: слот убираем целиком.
    function loadGuide() {
        var slot = document.querySelector('.hp-guide[data-guide-url]');
        if (!slot || !window.fetch) { return; }

        var url = slot.getAttribute('data-guide-url');
        slot.removeAttribute('data-guide-url');
        if (!url) { return; }

        var metro = '';

        try {
            metro = new URLSearchParams(location.search).get('metro') || '';
        } catch (e) {
            metro = '';
        }

        // Пришли не со станции — спрашивать нечего, и слот тут лишний.
        if (!/^[0-9]{1,9}$/.test(metro)) {
            if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            return;
        }

        // Скелетон рисуем здесь, а не на сервере, и только теперь, когда уже известно,
        // что спрашивать есть о чём. Поставь его сервер в разметку — его на миг увидели
        // бы ВСЕ, кто пришёл на гостиницу не со станции: пустая рамка с переливанием,
        // которая тут же исчезает, хуже, чем её отсутствие.
        //
        // Ждать есть чего: текст пишет модель, на холодную это секунды. Пустое место всё
        // это время читалось бы как «ничего и не будет», а когда пояснение приезжает —
        // страница под ним прыгает.
        slot.innerHTML =
            '<div class="hp-guide-skeleton" aria-hidden="true">' +
            '<span class="skeleton-block hp-guide-skeleton-title"></span>' +
            '<span class="skeleton-block hp-guide-skeleton-line"></span>' +
            '<span class="skeleton-block hp-guide-skeleton-line is-short"></span>' +
            '</div>';

        fetch(url + '&metro=' + encodeURIComponent(metro), { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
            .then(function (html) {
                if (!html) {
                    if (slot.parentNode) { slot.parentNode.removeChild(slot); }
                    return;
                }
                slot.innerHTML = html;
            })
            .catch(function () {
                if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            });
    }

    function loadNearby() {
        var slot = document.querySelector('.hp-nearby[data-nearby-url]');
        if (!slot || !window.fetch) { return; }

        var url = slot.getAttribute('data-nearby-url');
        slot.removeAttribute('data-nearby-url');
        if (!url) { return; }

        fetch(url, { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
            .then(function (html) {
                if (!html) {
                    if (slot.parentNode) { slot.parentNode.removeChild(slot); }
                    return;
                }
                slot.innerHTML = html;
            })
            .catch(function () {
                if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            });
    }

    // Полоса «Цены на соседние даты» — тем же приёмом, что номера и отзывы: сервер отдаёт
    // готовую разметку (/hotelprices.ashx), 204 означает «показывать нечего», и тогда слот
    // убирается целиком.
    //
    // Грузится последней из трёх: за ней до семи запросов к партнёру, и занимать ими
    // соединения раньше, чем приедут номера, незачем.
    function loadDates() {
        var slot = document.querySelector('.hp-dates[data-dates-url]');
        if (!slot) { return; }

        // Без fetch полосу не загрузить — убираем слот вместе со скелетоном: переливание,
        // за которым ничего не придёт, хуже пустого места.
        if (!window.fetch) {
            if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            return;
        }

        var url = slot.getAttribute('data-dates-url');
        slot.removeAttribute('data-dates-url');
        if (!url) { return; }

        fetch(url, { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
            .then(function (html) {
                if (!html || html.indexOf('hp-dates-track') < 0) {
                    if (slot.parentNode) { slot.parentNode.removeChild(slot); }
                    return;
                }
                slot.innerHTML = html;
                initDatesStrip(slot);
            })
            .catch(function () {
                if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            });
    }

    // Стрелки ряда. Показываются только когда ехать есть куда, и гаснут на краях: стрелка,
    // которая ничего не делает, хуже её отсутствия.
    function initDatesStrip(slot) {
        var track = slot.querySelector('.hp-dates-track');
        var prev = slot.querySelector('.hp-dates-prev');
        var next = slot.querySelector('.hp-dates-next');
        if (!track || !prev || !next) { return; }

        function sync() {
            // Запас в 4 пикселя — против округления ширин: без него стрелка мигала бы на
            // самом краю.
            var max = track.scrollWidth - track.clientWidth;
            prev.hidden = track.scrollLeft <= 4;
            next.hidden = track.scrollLeft >= max - 4;
        }

        function step(direction) {
            // Шаг — видимая ширина без одной карточки: так на краю ряда остаётся
            // подсказка, что он продолжается.
            var card = track.querySelector('.hp-dates-card');
            var width = card ? card.offsetWidth + 8 : 140;
            track.scrollLeft += direction * Math.max(track.clientWidth - width, width);
        }

        prev.addEventListener('click', function () { step(-1); });
        next.addEventListener('click', function () { step(1); });
        track.addEventListener('scroll', sync);
        window.addEventListener('resize', sync);

        sync();
    }

    // Отзывы гостей — тем же приёмом, что номера: сервер отдаёт готовую разметку порции
    // (/hotelreviews.ashx), 204 означает «показывать нечего», и тогда слот убирается
    // целиком. Заголовок «Отзывы гостей» приходит вместе с первой порцией — пустого
    // заголовка над пустым местом не бывает.
    function loadReviews() {
        var slot = document.querySelector('.hp-reviews[data-reviews-url]');
        if (!slot || !window.fetch) { return; }

        var url = slot.getAttribute('data-reviews-url');
        slot.removeAttribute('data-reviews-url');
        if (!url) { return; }

        fetch(url, { credentials: 'same-origin' })
            .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
            .then(function (html) {
                if (!html || html.indexOf('hp-reviews-list') < 0) {
                    if (slot.parentNode) { slot.parentNode.removeChild(slot); }
                    return;
                }
                slot.innerHTML = html;
                initReviews(slot);
            })
            .catch(function () {
                if (slot.parentNode) { slot.parentNode.removeChild(slot); }
            });
    }

    // «Читать дальше» — только там, где текст и правда не влез: высоту знает один браузер
    // (на сервере мерить нечем), поэтому кнопка приходит скрытой, а показывается здесь.
    // Запас в 8 пикселей — чтобы кнопка не появлялась из-за округления, когда текст влез
    // ровно вплотную.
    //
    // Класс is-clamped ставится тем же решением: по нему низ обрезанного текста уходит в
    // размывку (см. стили страницы). Без класса размывка легла бы и на короткий отзыв,
    // которому обрезать нечего.
    //
    // Считается в обе стороны и зовётся заново при смене размера окна: повернули телефон —
    // строки стали шире, и текст, который не влезал, может влезть целиком.
    function initReviewTexts(root) {
        var texts = root.querySelectorAll('.hp-review-text');

        for (var i = 0; i < texts.length; i++) {
            var text = texts[i];
            var button = text.nextElementSibling;
            if (!button || !button.classList.contains('hp-review-expand')) { continue; }

            // Развёрнутый обратно не сворачиваем: человек нажал «Читать дальше», и отнимать
            // у него текст при повороте экрана нельзя.
            if (text.classList.contains('is-open')) { continue; }

            var clamped = text.scrollHeight > text.clientHeight + 8;

            if (clamped) {
                text.classList.add('is-clamped');
            } else {
                text.classList.remove('is-clamped');
            }

            button.hidden = !clamped;
        }
    }

    // Обработчики на весь слот, а не на каждую кнопку: порции отзывов приезжают по одной,
    // и вешать слушателей заново после каждой пришлось бы на всё содержимое.
    function initReviews(slot) {
        initReviewTexts(slot);

        // Перемерить при смене размера окна — но не на каждый пиксель перетаскивания:
        // замер трогает вёрстку, и делать его сотнями раз подряд незачем.
        var resizeTimer = null;
        window.addEventListener('resize', function () {
            if (resizeTimer) { clearTimeout(resizeTimer); }
            resizeTimer = setTimeout(function () { initReviewTexts(slot); }, 150);
        });

        slot.addEventListener('click', function (e) {
            var target = e.target;
            if (!target || !target.closest) { return; }

            // Развернуть текст отзыва.
            var expand = target.closest('.hp-review-expand');
            if (expand) {
                var text = expand.previousElementSibling;
                if (text) {
                    text.classList.add('is-open');
                    text.classList.remove('is-clamped');
                }
                expand.hidden = true;
                return;
            }

            // Снимок из отзыва — в тот же полноэкранный просмотрщик, что фотографии
            // номеров (hotel-gallery.js). Адреса крупных снимков лежат в data-photos
            // через вертикальную черту, порядок тот же, что у миниатюр.
            var photo = target.closest('.hp-review-photos img');
            if (photo) {
                var box = photo.closest('.hp-review-photos');
                var list = (box.getAttribute('data-photos') || '').split('|').filter(Boolean);
                var index = parseInt(photo.getAttribute('data-index'), 10) || 0;

                if (list.length && typeof window.hotelRoomPhotos === 'function') {
                    window.hotelRoomPhotos(list, index);
                }
                return;
            }

            // Следующая порция. Адрес у кнопки уже подписан сервером — здесь он только
            // запрашивается. Пришло пусто (204 или ответ без списка) — кнопка исчезает:
            // отзывы кончились.
            var more = target.closest('.hp-reviews-more-btn');
            if (!more) { return; }

            var moreUrl = more.getAttribute('data-url');
            var moreBox = more.closest('.hp-reviews-more');
            if (!moreUrl || !moreBox) { return; }

            more.disabled = true;
            more.textContent = 'Загружаем…';

            fetch(moreUrl, { credentials: 'same-origin' })
                .then(function (r) { return r.ok && r.status !== 204 ? r.text() : ''; })
                .then(function (html) {
                    if (!html || html.indexOf('hp-reviews-list') < 0) {
                        moreBox.parentNode.removeChild(moreBox);
                        return;
                    }

                    // Порция встаёт НА МЕСТО кнопки: в ней свой список и своя кнопка со
                    // следующей меткой, если партнёр её прислал.
                    moreBox.insertAdjacentHTML('beforebegin', html);
                    moreBox.parentNode.removeChild(moreBox);

                    // Мерим заново весь слот, а не только приехавшее: дешевле, чем искать
                    // границу порции, и на уже развёрнутых отзывах ничего не меняет.
                    initReviewTexts(slot);
                })
                .catch(function () {
                    more.disabled = false;
                    more.textContent = 'Показать ещё';
                });
        });
    }

    // Память дат на время сессии — та же cookie, которую читает сервер (StayCookieName в
    // App_Code/HotelRoomsBlock.vb; по ней же разделён серверный кэш страницы, см.
    // GetVaryByCustomString в Global.asax). Пишем из браузера, потому что выбор в форме «Даты и гости» до
    // сервера не доходит вовсе: кнопка «Найти» уводит к партнёру, страница не
    // перезагружается. Без этого человек, выбравший даты здесь, на следующей гостинице
    // снова получил бы сегодня-завтра.
    //
    // Формат и разделитель — как на сервере: "заезд.выезд.взрослые". Точка выбрана затем,
    // что System.Web кодирует значение cookie при записи и раскодирует при чтении, а мы
    // пишем как есть; точка, дефис и цифры не кодируются никем, и стороны не разойдутся.
    //
    // Без max-age: это cookie сессии, живёт до закрытия браузера.
    function rememberStay() {
        var checkIn = document.getElementById('yaCheckinInput');
        var checkOut = document.getElementById('yaCheckoutInput');
        var adults = document.getElementById('yaAdultsInput');
        if (!checkIn || !checkOut || !adults) { return; }

        var value = checkIn.value + '.' + checkOut.value + '.' + adults.value;
        if (!/^\d{4}-\d{2}-\d{2}\.\d{4}-\d{2}-\d{2}\.\d{1,2}$/.test(value)) { return; }

        document.cookie = 'stay=' + value + ';path=/;samesite=lax';
    }

    // Скрытые поля формы меняет чужой скрипт (search-form.js), события об этом он не шлёт.
    // Поэтому следим за подписями, которые он переписывает рядом: сменилась подпись —
    // значит сменился и выбор. Нет MutationObserver — просто не запоминаем, страница от
    // этого не ломается.
    function watchStay() {
        var nodes = [document.getElementById('yaDateDisplay'), document.getElementById('yaGuestsDisplay')];
        if (!window.MutationObserver) { return; }

        var observer = new MutationObserver(rememberStay);

        nodes.forEach(function (node) {
            if (node) { observer.observe(node, { childList: true, characterData: true, subtree: true }); }
        });
    }

    // Возврат «назад» из кэша браузера: форма не должна остаться приглушённой с
    // крутилкой. Тем же занимается footer.js для спиннеров в кнопках.
    window.addEventListener('pageshow', function () {
        hideFormLoading(document.getElementById('hpBookingForm'));
    });

    // ---- Меню разделов страницы (hp-nav) ----
    //
    // Само меню рисует сервер (PageNavItems в HotelPage.aspx.vb), ссылки работают и без
    // скрипта. Скрипт делает две вещи, которые серверу недоступны.
    //
    // Первая: убирает пункт, у которого не стало цели. Номера и отзывы приезжают
    // отдельными запросами, и на ответ 204 загрузчики убирают слот целиком — пункт меню
    // вёл бы в пустоту. Сервер в момент отрисовки этого не знает: ответа ещё нет.
    //
    // Вторая: подсвечивает раздел, который сейчас на экране.
    function initPageNav() {
        var nav = document.getElementById('hpNav');
        if (!nav) { return; }

        var links = [].slice.call(nav.querySelectorAll('.hp-nav-link'));
        if (!links.length) { return; }

        // Пункты без цели убираем совсем, а не прячем: пустое место в ряду читалось бы
        // как пропуск, да и нажать на него нельзя.
        function dropOrphans() {
            var alive = 0;

            for (var i = 0; i < links.length; i++) {
                var link = links[i];
                if (!link.parentNode) { continue; }

                if (document.getElementById(link.getAttribute('data-target'))) {
                    alive++;
                    continue;
                }

                link.parentNode.removeChild(link);
            }

            // Остался один пункт или ни одного — меню не меню. Прячем ряд целиком, как и
            // сервер не вывел бы его (см. PageNavItems).
            if (alive < 2) {
                nav.style.display = 'none';
            }
        }

        dropOrphans();

        // Разделы исчезают не сразу: номера и отзывы приезжают через секунду-две. Ждём
        // изменений разметки вместо опроса по таймеру, но недолго — к этому времени все
        // запросы страницы давно закончились, а наблюдатель на всю жизнь страницы не нужен.
        if (window.MutationObserver) {
            var pending = 0;
            var observer = new MutationObserver(function () {
                if (pending) { return; }
                pending = window.setTimeout(function () { pending = 0; dropOrphans(); }, 200);
            });

            observer.observe(document.body, { childList: true, subtree: true });
            window.setTimeout(function () { observer.disconnect(); }, 15000);
        }

        if (!window.IntersectionObserver) { return; }

        // Подсветка. rootMargin сверху — минус высота липкого меню: активным должен
        // считаться раздел, который человек читает, а не тот, что спрятан под меню.
        // Снизу -60%, чтобы активным был верхний видимый раздел, а не последний из трёх,
        // попавших в экран разом.
        var watcher = new IntersectionObserver(function (entries) {
            for (var i = 0; i < entries.length; i++) {
                if (!entries[i].isIntersecting) { continue; }

                var id = entries[i].target.id;

                for (var j = 0; j < links.length; j++) {
                    if (!links[j].parentNode) { continue; }
                    links[j].classList.toggle('is-current', links[j].getAttribute('data-target') === id);
                }

                return;
            }
            // Только px и проценты: на rem IntersectionObserver падает с ошибкой
            // ("rootMargin must be specified in pixels or percent") — проверено в Chromium.
            // 64px — это те же 4rem при обычном размере шрифта, что и в scroll-margin-top.
        }, { rootMargin: '-64px 0px -60% 0px' });

        for (var k = 0; k < links.length; k++) {
            var target = document.getElementById(links[k].getAttribute('data-target'));
            if (target) { watcher.observe(target); }
        }
    }

    function init() {
        // Меню разделов — первым: это навигация, и она не должна зависеть от того, собрался
        // ли календарь, нашлась ли карта и ответил ли партнёр.
        initPageNav();
        initDatesForm();
        initMap();
        initOutbound();
        initShare();
        initRoomsGoal();
        loadRooms();
        loadReviews();
        loadDates();
        loadNearby();
        loadGuide();
        watchStay();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
