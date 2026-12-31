

var yaSuggestTimer = null;
var yaSuggestHideTimer = null;
var yaSuggestXhr = null;
var yaHotelSuggestXhr = null;
var yaSuggestActiveIndex = -1;
var yaSuggestItems = [];

function yaOnDestInput() {
    var input = document.getElementById('yaDestInput');
    var query = input.value.trim();

    if (query !== '') {
        yaHideDestError();
    }

    document.getElementById('yaQueryInput').value = query;

    var streetIdInput = document.getElementById('yaStreetIdInput');
    if (streetIdInput) {
        streetIdInput.value = '';
    }
    var locInput = document.getElementById('yaLocInput');
    if (locInput) {
        locInput.value = '';
    }

    /* Координаты в форме — от прежнего места (на лендинге это центр его города). Человек
       набрал другой город, значит они больше ни при чём: по ним страница выдачи подбирала
       район/метро чужого города и искала не там. Город найдётся по самому тексту запроса.
       Очищаем только при непустом поле: пустое — это "ищем здесь же", как было. */
    if (query !== '') {
        yaClearSearchCoords();
    }

    if (yaSuggestTimer) {
        clearTimeout(yaSuggestTimer);
    }

    if (query.length < 2) {
        yaHideSuggest();
        return;
    }

    yaSuggestTimer = setTimeout(function () {
        yaFetchSuggest(query);
    }, 250);
}

/* Два источника подсказок сразу: города из CitySuggest.ashx (прокси к API Яндекса) и
   гостиницы по названию из HotelSuggest.ashx (своя база, колонка name_ru). Запросы уходят
   параллельно, список рисуется, когда ответили оба, — иначе он дёргался бы, достраиваясь
   на глазах.

   Каждый запрос держим в своей переменной и на неё же ссылаемся внутри обработчиков: до
   этой правки onload смотрел на глобальную yaSuggestXhr, и после abort() с переназначением
   он читал статус уже другого, нового запроса. */
function yaFetchSuggest(query) {
    if (yaSuggestXhr) {
        yaSuggestXhr.abort();
    }
    if (yaHotelSuggestXhr) {
        yaHotelSuggestXhr.abort();
    }

    var cityItems = [];
    var hotelItems = [];
    var cityDone = false;
    var hotelDone = false;

    function renderWhenReady() {
        if (!cityDone || !hotelDone) {
            return;
        }

        var merged = cityItems.slice();
        hotelItems.forEach(function (hotel, index) {
            merged.push({
                name: hotel.name,
                /* Город под названием — иначе "Азимут" в десяти городах выглядит как десять
                   одинаковых строк. */
                description: hotel.locality || '',
                url: hotel.url,
                /* Заголовок ставится только первой гостинице: он разделяет список на города
                   сверху и гостиницы снизу. */
                heading: index === 0 ? 'Гостиницы' : ''
            });
        });

        yaRenderSuggest(merged);
    }

    function fetchInto(url, onData) {
        var xhr = new XMLHttpRequest();
        xhr.open('GET', url, true);
        xhr.onload = function () {
            var data = [];
            if (xhr.status === 200) {
                try {
                    data = JSON.parse(xhr.responseText);
                } catch (e) {
                    data = [];
                }
            }
            onData(data);
        };
        /* Ошибка одного источника не должна прятать подсказки второго, поэтому здесь не
           yaHideSuggest, а пустой список. */
        xhr.onerror = function () {
            onData([]);
        };
        xhr.send();
        return xhr;
    }

    yaSuggestXhr = fetchInto('/CitySuggest.ashx?q=' + encodeURIComponent(query), function (data) {
        cityItems = data || [];
        cityDone = true;
        renderWhenReady();
    });

    yaHotelSuggestXhr = fetchInto('/HotelSuggest.ashx?q=' + encodeURIComponent(query), function (data) {
        hotelItems = data || [];
        hotelDone = true;
        renderWhenReady();
    });
}

var yaPopularCities = [
    { name: 'Москва', description: '', region_type: 'CITY' },
    { name: 'Санкт-Петербург', description: '', region_type: 'CITY' },
    { name: 'Сочи', description: '', region_type: 'CITY' },
    { name: 'Казань', description: '', region_type: 'CITY' },
    { name: 'Калининград', description: '', region_type: 'CITY' },
    { name: 'Красная Поляна', description: '', region_type: 'CITY' },
    { name: 'Минеральные Воды', description: '', region_type: 'CITY' },
    { name: 'Нижний Новгород', description: '', region_type: 'CITY' }
];

function yaOnDestFocus() {

    yaRenderSuggest(yaPopularCities, 'Популярные города');
}

function yaRenderSuggest(items, heading) {

    if (yaSuggestHideTimer) {
        clearTimeout(yaSuggestHideTimer);
        yaSuggestHideTimer = null;
    }

    yaSuggestItems = items || [];
    yaSuggestActiveIndex = -1;

    var popup = document.getElementById('yaSuggestPopup');
    popup.innerHTML = '';

    if (heading) {
        var headingEl = document.createElement('div');
        headingEl.className = 'ya-suggest-heading';
        headingEl.textContent = heading;
        popup.appendChild(headingEl);
    }

    if (yaSuggestItems.length === 0) {
        var empty = document.createElement('div');
        empty.className = 'ya-suggest-empty';
        empty.textContent = 'Ничего не найдено';
        popup.appendChild(empty);
        popup.classList.add('open');
        return;
    }

    yaSuggestItems.forEach(function (item, index) {
        /* Заголовок посреди списка — им помечена первая гостиница, он отделяет их от
           городов выше. */
        if (item.heading) {
            var groupHeading = document.createElement('div');
            groupHeading.className = 'ya-suggest-heading';
            groupHeading.textContent = item.heading;
            popup.appendChild(groupHeading);
        }

        /* Гостиница — настоящая ссылка, а не div с обработчиком: window.open из обработчика
           режет блокировщик всплывающих окон во встроенных браузерах, и переход уходил бы в
           текущую вкладку, теряя набранный поиск. Города остаются div-ами: они ничего не
           открывают, а подставляют текст в поле. */
        var isHotel = !!item.url;
        var row = document.createElement(isHotel ? 'a' : 'div');
        row.className = 'ya-suggest-item';

        if (isHotel) {
            row.href = item.url;
            row.target = '_blank';
            row.rel = 'nofollow noindex noopener';
        }

        var iconByType = {
            'CITY': '🏙️', 'REGION': '🌍', 'VILLAGE': '🏘️', 'DISTRICT': '🏙️'
        };
        var icon = isHotel ? '🏨' : (iconByType[item.region_type] || '📍');

        row.innerHTML = '<span class="ya-suggest-icon">' + icon + '</span>' +
            '<span class="ya-suggest-text">' +
            '<span class="ya-suggest-name">' + yaEscapeHtml(item.name) + '</span>' +
            (item.description ? '<span class="ya-suggest-sub">' + yaEscapeHtml(item.description) + '</span>' : '') +
            '</span>';

        if (!isHotel) {
            row.onmousedown = function (e) {
                e.preventDefault();
                yaPickSuggest(index);
            };
        }
        popup.appendChild(row);
    });

    popup.classList.add('open');
}

function yaEscapeHtml(text) {
    var div = document.createElement('div');
    div.textContent = text || '';
    return div.innerHTML;
}

function yaPickSuggest(index) {
    var item = yaSuggestItems[index];
    if (!item) {
        return;
    }

    /* Гостиница — не место назначения, а конкретная страница: подставлять её название в
       поле "Куда поедете?" бессмысленно, поиск по нему ничего не найдёт. Мышью такую строку
       открывает сама ссылка (см. yaRenderSuggest), и сюда клик по ней не приходит вовсе —
       обработчик на гостиницы не вешается. Ветка на случай, если функцию позовут иначе. */
    if (item.url) {
        window.open(item.url, '_blank', 'noopener');
        yaHideSuggest();
        return;
    }

    document.getElementById('yaDestInput').value = item.name;
    document.getElementById('yaQueryInput').value = item.name;
    yaHideDestError();

    var streetIdInput = document.getElementById('yaStreetIdInput');
    if (streetIdInput) {
        streetIdInput.value = '';
    }
    var locInput = document.getElementById('yaLocInput');
    if (locInput) {
        locInput.value = '';
    }

    /* Подсказка не несёт координат — город определяется по названию, а прежние координаты
       увели бы поиск и фильтры места в старый город (см. yaOnDestInput). */
    yaClearSearchCoords();

    yaHideSuggest();
}

/* Координаты выбранного ранее места. Держим в одном месте: их чистят и ввод текста, и
   выбор подсказки.

   Вместе с ними обнуляем выбранное метро/район/пляж (скрытые поля с
   data-ya-location-filter, см. CarriedLocationFields в SearchForm.ascx): это id из
   справочника прежнего города, и для нового места он либо не значит ничего, либо — хуже —
   значит там что-то своё. Звёзды, цену и сортировку не трогаем: они от города не зависят. */
function yaClearSearchCoords() {
    var latInput = document.getElementById('yaLatInput');
    if (latInput) {
        latInput.value = '';
    }
    var lngInput = document.getElementById('yaLngInput');
    if (lngInput) {
        lngInput.value = '';
    }

    var form = document.getElementById('yaSearchBar');
    if (!form) {
        return;
    }
    var locationFields = form.querySelectorAll('[data-ya-location-filter]');
    for (var i = 0; i < locationFields.length; i++) {
        locationFields[i].value = '';
    }
}

/* Форма поиска живёт ВНЕ области, которую обновляет ajax-переход (#ajaxRegion): при смене
   фильтра страница перерисовывает выдачу с сайдбаром, а форма остаётся той, что пришла с
   первой загрузкой. Её скрытые поля после этого врут — координаты, подпись места, выбранное
   метро/район/пляж и перенесённые фильтры (см. CarriedFields/CarriedLocationFields в
   SearchForm.ascx), — а именно их форма и отправляет в поиск. Из-за этого выбор метро на
   городской странице до выдачи не доезжал совсем: страница обновлялась ajax-ом, поля с
   метро в форме так и не появлялись, и поиск уходил с одними координатами.

   Поэтому после каждого ajax-перехода переносим состояние из свежей версии страницы.
   Вызывают: landing.js (syncSearchFormLocation) и ajaxNavigate на странице выдачи. */
function yaSyncSearchForm(doc) {
    if (!doc) {
        return;
    }
    var form = document.getElementById('yaSearchBar');
    var newForm = doc.getElementById('yaSearchBar');
    if (!form || !newForm) {
        return;
    }

    ['yaLatInput', 'yaLngInput', 'yaRadiusInput', 'yaLocInput', 'yaStreetIdInput'].forEach(function (id) {
        var newEl = doc.getElementById(id);
        var curEl = document.getElementById(id);
        if (newEl && curEl) { curEl.value = newEl.value; }
    });

    /* Наборы скрытых полей: их количество меняется от выбора к выбору (три звезды — три
       поля), поэтому не переносим значения по id, а заменяем набор целиком. */
    yaReplaceHiddenSet(form, newForm, 'data-ya-location-filter');
    yaReplaceHiddenSet(form, newForm, 'data-ya-carried-filter');

    /* Видимая подпись места — только если человек не набрал свой запрос: иначе затёрли бы
       набранное. */
    var queryInput = document.getElementById('yaQueryInput');
    var destInput = document.getElementById('yaDestInput');
    var newDestInput = doc.getElementById('yaDestInput');
    if (destInput && newDestInput && (!queryInput || queryInput.value === '')) {
        destInput.value = newDestInput.value;
    }
}

function yaReplaceHiddenSet(form, newForm, attr) {
    var current = form.querySelectorAll('[' + attr + ']');
    for (var i = 0; i < current.length; i++) {
        current[i].parentNode.removeChild(current[i]);
    }

    var fresh = newForm.querySelectorAll('[' + attr + ']');
    for (var j = 0; j < fresh.length; j++) {
        var input = document.createElement('input');
        input.type = 'hidden';
        input.name = fresh[j].getAttribute('name') || '';
        input.value = fresh[j].value;
        input.setAttribute(attr, '1');
        /* Порядок полей в форме значения не имеет — просто дописываем в конец. */
        form.appendChild(input);
    }
}

function yaHideSuggest() {
    var popup = document.getElementById('yaSuggestPopup');
    popup.classList.remove('open');
    popup.innerHTML = '';
    yaSuggestItems = [];
    yaSuggestActiveIndex = -1;
}

function yaScheduleHideSuggest() {

    yaSuggestHideTimer = setTimeout(yaHideSuggest, 150);
}

function yaClearDest() {
    document.getElementById('yaDestInput').value = '';
    document.getElementById('yaQueryInput').value = '';

    yaHideSuggest();
    document.getElementById('yaDestInput').focus();
}

function yaToggleSearchForm() {
    var compact = document.getElementById('yaSearchCompact');
    var form = document.getElementById('yaSearchBar');
    var backdrop = document.getElementById('yaSearchBackdrop');
    var isOpen = form.classList.contains('open');

    if (isOpen) {
        form.classList.remove('open');
        compact.classList.remove('open');
        backdrop.classList.remove('open');
        // Пометка на body: по ней прячется липкая панель "Сортировать / Фильтры / Карта",
        // которая иначе рисуется поверх открытой формы (см. footer.css).
        document.body.classList.remove('ya-search-open');
        document.body.style.overflow = '';
    } else {

        form.classList.add('open');
        compact.classList.add('open');
        backdrop.classList.add('open');
        document.body.classList.add('ya-search-open');
        document.body.style.overflow = 'hidden';
    }
}

function yaShowDestError() {
    var field = document.querySelector('.ya-field-dest');
    var errorEl = document.getElementById('yaDestError');
    var destInput = document.getElementById('yaDestInput');
    if (field) { field.classList.add('ya-field-invalid'); }
    if (errorEl) { errorEl.style.display = 'block'; }
    if (destInput) { destInput.focus(); }
}

function yaHideDestError() {
    var field = document.querySelector('.ya-field-dest');
    var errorEl = document.getElementById('yaDestError');
    if (field) { field.classList.remove('ya-field-invalid'); }
    if (errorEl) { errorEl.style.display = 'none'; }
}

function yaHandleSubmit(e) {
    var destInput = document.getElementById('yaDestInput');
    var latInput = document.getElementById('yaLatInput');
    var lngInput = document.getElementById('yaLngInput');

    var hasDest = !!(destInput && destInput.value.trim() !== '');
    var hasCoords = !!(latInput && lngInput && latInput.value !== '' && lngInput.value !== '');

    if (!hasDest && !hasCoords) {
        if (e && e.preventDefault) { e.preventDefault(); }
        yaShowDestError();
        return false;
    }

    yaHideDestError();

    // Момент поиска — в секундах, чтобы адрес не распухал. По нему страница выдачи
    // решает, не устарел ли поиск (см. Search_yandex.aspx.vb): цены и наличие живут
    // недолго, и открытая вчера вкладка не должна показывать вчерашнюю выдачу.
    var tsInput = document.getElementById('yaTsInput');
    if (tsInput) {
        tsInput.value = Math.floor(Date.now() / 1000);
    }

    return yaShowPreloader();
}

/* Шаги ожидания: подпись и значок к ней. Значок меняется вместе с текстом — так видно,
   что идёт работа, а не висит одна и та же картинка.

   Каждый шаг — про то, что сервер в это время и правда делает: спрашивает партнёров,
   дожидается их ответа (поиск у них асинхронный, см. CallApiWithPolling), складывает
   цены. Выдумывать бодрые фразы ни о чём нельзя: человек по ним судит, не завис ли сайт. */
var yaPreloaderMessages = [
    { emoji: '🔍', text: 'Ищем отели…' },
    { emoji: '📡', text: 'Спрашиваем партнёров…' },
    { emoji: '💸', text: 'Сравниваем цены…' },
    { emoji: '🛏️', text: 'Проверяем свободные номера…' },
    { emoji: '✨', text: 'Почти готово…' }
];
var yaPreloaderMessageTimer = null;

/* messages — необязательный свой список фраз. Нужен поиску по своему местоположению
   (searchNearMe в landing.js): там прелоадер показывается ещё до отправки формы, пока
   браузер определяет координаты, и первой фразой должна быть именно "Определяем, где вы…",
   а не "Ищем отели…". Без аргумента — прежний общий список, то есть обычный поиск работает
   как работал. */
/* Шаг может быть и просто строкой: так его задавали раньше, и ничего не мешает задавать
   дальше — значок тогда остаётся прежним. */
function yaPreloaderStep(item) {
    if (!item) {
        return null;
    }
    if (typeof item === 'string') {
        return { text: item, emoji: '' };
    }
    return { text: item.text || '', emoji: item.emoji || '' };
}

/* Перезапуск анимации: класс снимается, браузеру навязывается пересчёт раскладки, класс
   возвращается. Без этой строчки посередине браузер не замечает, что класс вообще
   пропадал, и анимация второй раз не проигрывается. */
function yaPreloaderAnimate(el) {
    if (!el) {
        return;
    }
    el.classList.remove('is-new');
    void el.offsetWidth;
    el.classList.add('is-new');
}

function yaShowPreloaderStep(item, animate) {
    var step = yaPreloaderStep(item);
    if (!step) {
        return;
    }

    var textEl = document.getElementById('yaPreloaderMessage');
    var emojiEl = document.getElementById('yaPreloaderEmoji');

    if (textEl) {
        textEl.textContent = step.text;
        if (animate) { yaPreloaderAnimate(textEl); }
    }

    if (emojiEl && step.emoji) {
        emojiEl.textContent = step.emoji;
        if (animate) { yaPreloaderAnimate(emojiEl.parentNode); }
    }
}

function yaStartPreloaderMessages(messages) {
    var el = document.getElementById('yaPreloaderMessage');
    if (!el) {
        return;
    }
    var list = (messages && messages.length) ? messages : yaPreloaderMessages;
    var index = 0;

    /* Первый шаг без анимации появления: прелоадер и так только что возник целиком. */
    yaShowPreloaderStep(list[0], false);

    yaPreloaderMessageTimer = setInterval(function () {
        index = (index + 1) % list.length;
        yaShowPreloaderStep(list[index], true);
    }, 1600);
}

function yaStopPreloaderMessages() {
    if (yaPreloaderMessageTimer) {
        clearInterval(yaPreloaderMessageTimer);
        yaPreloaderMessageTimer = null;
    }
}

/* Подпись кнопки поиска. Отдельной функцией, потому что меняют её из трёх мест, а
   трогать textContent самой кнопки больше нельзя: внутри неё лежит значок лупы, и
   присваивание текста стёрло бы его вместе с разметкой. */
function yaSetSearchBtnLabel(text) {
    var label = document.getElementById('yaSearchBtnText');

    if (label) {
        label.textContent = text;
        return;
    }

    var btn = document.getElementById('yaSearchBtn');

    if (btn) {
        btn.textContent = text;
    }
}

function yaShowPreloader(messages) {
    var preloader = document.getElementById('yaPreloader');
    if (!preloader) {
        return true;
    }
    preloader.classList.add('show');
    yaStartPreloaderMessages(messages);
    var btn = document.getElementById('yaSearchBtn');
    if (btn) {
        btn.disabled = true;
    }
    yaSetSearchBtnLabel('Ищем…');

    return true;
}

/* Спрятать прелоадер, не уходя со страницы. Обычному поиску это не нужно — он всегда
   заканчивается переходом, и прелоадер снимает обработчик pageshow ниже. А поиску по своему
   местоположению нужно: там человек может не дать разрешение, и тогда мы остаёмся на той же
   странице, где прелоадер уже висит. */
function yaHidePreloader() {
    var preloader = document.getElementById('yaPreloader');
    if (preloader) {
        preloader.classList.remove('show');
    }
    yaStopPreloaderMessages();
    var btn = document.getElementById('yaSearchBtn');
    if (btn) {
        btn.disabled = false;
    }
    yaSetSearchBtnLabel('Найти');
}

window.addEventListener('pageshow', function () {
    var preloader = document.getElementById('yaPreloader');
    if (preloader) {
        preloader.classList.remove('show');
    }
    yaStopPreloaderMessages();
    var btn = document.getElementById('yaSearchBtn');
    if (btn) {
        btn.disabled = false;
    }
    yaSetSearchBtnLabel('Найти');
});

var yaMonthNames = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
var yaMonthNamesShort = ['янв.', 'февр.', 'марта', 'апр.', 'мая', 'июня', 'июля', 'авг.', 'сент.', 'окт.', 'нояб.', 'дек.'];

// Показываемый месяц — всегда первое число. Не для красоты: setMonth на 31-м числе
// перепрыгивает через месяц (31 января плюс месяц это 3 марта), и листание сбивалось бы
// у всех, кто открыл форму в конце месяца.
var yaCalViewDate = yaMonthStart(new Date());
var yaSelStart = null;
var yaSelEnd = null;

function yaMonthStart(d) {
    return new Date(d.getFullYear(), d.getMonth(), 1);
}

// Дальше назад календарь не листается: вчера не заселиться, а пустые прошлые месяцы в
// форме бронирования только сбивают. Заезд раньше сегодняшнего дня и так не выбрать —
// такие клетки отключены (см. yaRenderMonthGrid).
function yaCalMinMonth() {
    return yaMonthStart(new Date());
}

function yaParseDate(s) {
    if (!s) { return null; }
    var parts = s.split('-');
    if (parts.length !== 3) { return null; }
    return new Date(parseInt(parts[0], 10), parseInt(parts[1], 10) - 1, parseInt(parts[2], 10));
}
function yaFormatIso(d) {
    var mm = (d.getMonth() + 1).toString().padStart(2, '0');
    var dd = d.getDate().toString().padStart(2, '0');
    return d.getFullYear() + '-' + mm + '-' + dd;
}

function yaFormatShort(d) {
    return d.getDate() + ' ' + yaMonthNamesShort[d.getMonth()];
}
function yaSameDay(a, b) {
    return a && b && a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate();
}

function yaInitDatesFromInputs() {
    var checkin = document.getElementById('yaCheckinInput');
    var checkout = document.getElementById('yaCheckoutInput');

    // Полей на странице может не быть вовсе. Скрипт подключён на всех страницах с формой
    // поиска, но на странице гостиницы форма рисуется только при наличии ссылки брони —
    // у гостиницы без неё формы нет, а обработчик DOMContentLoaded отрабатывает всё равно
    // и падал на .value у null. Падал он молча для глаза, но шумно в консоли, и уносил с
    // собой остаток обработчика.
    if (!checkin || !checkout) { return; }

    yaSelStart = yaParseDate(checkin.value);
    yaSelEnd = yaParseDate(checkout.value);
    yaCalViewDate = yaSelStart ? yaMonthStart(yaSelStart) : yaMonthStart(new Date());

    // Заезд в полях может оказаться вчерашним: вкладка провисела ночь, адрес принесли из
    // закладки. Открываться на прошлом месяце календарю всё равно незачем.
    if (yaCalViewDate < yaCalMinMonth()) { yaCalViewDate = yaCalMinMonth(); }

    yaUpdateDisplay();
}

function yaUpdateDisplay() {
    var display = document.getElementById('yaDateDisplay');
    // Подписи нет — писать некуда (страница без формы, см. yaInitDatesFromInputs).
    if (!display) { return; }

    if (yaSelStart && yaSelEnd) {
        if (yaSelStart.getFullYear() === yaSelEnd.getFullYear() && yaSelStart.getMonth() === yaSelEnd.getMonth()) {

            display.textContent = yaSelStart.getDate() + ' – ' + yaSelEnd.getDate() + ' ' + yaMonthNamesShort[yaSelStart.getMonth()];
        } else {
            display.textContent = yaFormatShort(yaSelStart) + ' – ' + yaFormatShort(yaSelEnd);
        }
    } else if (yaSelStart) {
        display.textContent = yaFormatShort(yaSelStart) + ' – …';
    } else {
        display.textContent = 'Когда едем?';
    }
}

function yaToggleCalendar(e) {
    e.stopPropagation();
    var popup = document.getElementById('yaCalPopup');
    var isOpen = popup.classList.contains('open');
    document.querySelectorAll('.ya-cal-popup.open').forEach(function (p) { p.classList.remove('open'); });
    if (!isOpen) {
        popup.classList.add('open');
        yaRenderCalendar();
    }
}

function yaCalShift(e, delta) {
    e.stopPropagation();

    var next = new Date(yaCalViewDate.getFullYear(), yaCalViewDate.getMonth() + delta, 1);

    // Назад раньше текущего месяца не уходим. Стрелка в этот момент и так погашена
    // (yaUpdateCalNav), но проверка здесь — на случай вызова мимо неё.
    if (next < yaCalMinMonth()) { return; }

    yaCalViewDate = next;
    yaRenderCalendar();
}

// Стрелка «назад» гаснет на текущем месяце: листать в прошлое некуда, и живая стрелка,
// которая ничего не делает, читается как поломка.
function yaUpdateCalNav() {
    var prev = document.getElementById('yaCalPrev');
    if (!prev) { return; }

    var atMin = yaCalViewDate <= yaCalMinMonth();
    prev.disabled = atMin;
    prev.setAttribute('aria-disabled', atMin ? 'true' : 'false');
}

function yaRenderCalendar() {
    yaUpdateCalNav();

    var year = yaCalViewDate.getFullYear();
    var month = yaCalViewDate.getMonth();
    document.getElementById('yaCalMonthLabel').textContent = yaMonthNames[month] + ' ' + year;
    yaRenderMonthGrid('yaCalGrid', year, month);

    var nextViewDate = new Date(year, month + 1, 1);
    document.getElementById('yaCalMonthLabel2').textContent =
        yaMonthNames[nextViewDate.getMonth()] + ' ' + nextViewDate.getFullYear();
    yaRenderMonthGrid('yaCalGrid2', nextViewDate.getFullYear(), nextViewDate.getMonth());
}

function yaRenderMonthGrid(gridId, year, month) {
    var grid = document.getElementById(gridId);
    grid.innerHTML = '';

    var firstDay = new Date(year, month, 1);
    var daysInMonth = new Date(year, month + 1, 0).getDate();
    var startOffset = (firstDay.getDay() + 6) % 7;

    var today = new Date();
    today.setHours(0, 0, 0, 0);

    for (var i = 0; i < startOffset; i++) {
        var empty = document.createElement('span');
        empty.className = 'ya-cal-day empty';
        grid.appendChild(empty);
    }

    for (var day = 1; day <= daysInMonth; day++) {
        var cellDate = new Date(year, month, day);
        var cell = document.createElement('span');
        cell.className = 'ya-cal-day';
        cell.textContent = day;

        if (cellDate < today) {
            cell.className += ' disabled';
        } else {
            if (yaSameDay(cellDate, yaSelStart) || yaSameDay(cellDate, yaSelEnd)) {
                cell.className += ' selected';
            } else if (yaSelStart && yaSelEnd && cellDate > yaSelStart && cellDate < yaSelEnd) {
                cell.className += ' in-range';
            }
            cell.onclick = (function (d) {
                return function () { yaPickDate(d); };
            })(cellDate);
        }

        grid.appendChild(cell);
    }
}

function yaPickDate(d) {
    if (!yaSelStart || (yaSelStart && yaSelEnd)) {

        yaSelStart = d;
        yaSelEnd = null;
        document.getElementById('yaCalHint').textContent = 'Выберите дату выезда';
    } else if (d < yaSelStart) {
        yaSelStart = d;
        document.getElementById('yaCalHint').textContent = 'Выберите дату выезда';
    } else {
        yaSelEnd = d;
        document.getElementById('yaCalHint').textContent = 'Готово! Можно применить';
        yaRenderCalendar();
        // Выбрана дата выезда — интервал готов, спрашивать нечего: записываем и закрываем.
        // Кнопка "Готово" остаётся для случая, когда выбрали только заезд и передумали
        // выбирать выезд: там выезд достраивается следующим днём, см. yaCommitCalendar.
        yaCommitCalendar();
        return;
    }
    yaRenderCalendar();
    yaUpdateDisplay();
}

// Записать выбранное в скрытые поля и закрыть календарь. Единственное место, где интервал
// попадает в форму: сюда приходят оба пути — клик по дате выезда и кнопка "Готово".
// На это рассчитывает страница гостиницы: hotel-booking.js оборачивает именно эту функцию,
// чтобы запомнить выбор (см. там же про localStorage).
function yaCommitCalendar() {
    if (yaSelStart && !yaSelEnd) {

        yaSelEnd = new Date(yaSelStart.getFullYear(), yaSelStart.getMonth(), yaSelStart.getDate() + 1);
    }
    if (yaSelStart) {
        document.getElementById('yaCheckinInput').value = yaFormatIso(yaSelStart);
    }
    if (yaSelEnd) {
        document.getElementById('yaCheckoutInput').value = yaFormatIso(yaSelEnd);
    }
    yaUpdateDisplay();
    document.getElementById('yaCalPopup').classList.remove('open');
}

function yaApplyCalendar(e) {
    e.stopPropagation();
    yaCommitCalendar();
}

document.addEventListener('click', function () {
    document.querySelectorAll('.ya-cal-popup.open').forEach(function (p) { p.classList.remove('open'); });
});

document.addEventListener('DOMContentLoaded', function () { yaInitDatesFromInputs(); yaInitGuestsFromInputs(); });

var yaAdultsCount = 2;
var yaChildrenAges = [];

function yaInitGuestsFromInputs() {
    var adultsInput = document.getElementById('yaAdultsInput');
    var agesInput = document.getElementById('yaChildrenAgesInput');

    // По той же причине, что и у дат: формы на странице может не быть.
    if (!adultsInput || !agesInput) { return; }

    yaAdultsCount = parseInt(adultsInput.value, 10) || 1;

    yaChildrenAges = [];
    if (agesInput.value) {
        agesInput.value.split(',').forEach(function (a) {
            var age = parseInt(a, 10);
            if (!isNaN(age)) { yaChildrenAges.push(age); }
        });
    }
}

function yaToggleGuests(e) {
    e.stopPropagation();
    var popup = document.getElementById('yaGuestsPopup');
    var isOpen = popup.classList.contains('open');
    document.querySelectorAll('.ya-guests-popup.open, .ya-cal-popup.open').forEach(function (p) { p.classList.remove('open'); });
    if (!isOpen) {
        yaInitGuestsFromInputs();
        yaRenderGuestsPopup();
        popup.classList.add('open');
    }
}

function yaRenderGuestsPopup() {
    document.getElementById('yaAdultsValue').textContent = yaAdultsCount;
    document.getElementById('yaChildrenValue').textContent = yaChildrenAges.length;

    var agesContainer = document.getElementById('yaChildrenAges');
    agesContainer.innerHTML = '';

    yaChildrenAges.forEach(function (age, index) {
        var row = document.createElement('div');
        row.className = 'ya-guests-age-row';

        var label = document.createElement('span');
        label.className = 'ya-guests-age-label';
        label.textContent = 'Возраст ребёнка ' + (index + 1);
        row.appendChild(label);

        var select = document.createElement('select');
        select.className = 'ya-guests-age-select';
        for (var i = 0; i <= 17; i++) {
            var opt = document.createElement('option');
            opt.value = i;
            opt.textContent = i === 0 ? '<1 года' : i + ' лет';
            if (i === age) { opt.selected = true; }
            select.appendChild(opt);
        }
        select.addEventListener('change', function () {
            yaChildrenAges[index] = parseInt(select.value, 10);
        });
        row.appendChild(select);

        agesContainer.appendChild(row);
    });
}

function yaAdjustAdults(delta) {
    var next = yaAdultsCount + delta;
    if (next < 1 || next > 10) { return; }
    yaAdultsCount = next;
    yaRenderGuestsPopup();
}

function yaAdjustChildren(delta) {
    if (delta > 0) {
        if (yaChildrenAges.length >= 10) { return; }
        yaChildrenAges.push(0);
    } else {
        if (yaChildrenAges.length === 0) { return; }
        yaChildrenAges.pop();
    }
    yaRenderGuestsPopup();
}

function yaApplyGuests(e) {
    e.stopPropagation();
    document.getElementById('yaAdultsInput').value = yaAdultsCount;
    document.getElementById('yaChildrenAgesInput').value = yaChildrenAges.join(',');

    var display = yaAdultsCount + ' ' + yaPluralWord(yaAdultsCount, ['взрослый', 'взрослых', 'взрослых']);
    if (yaChildrenAges.length > 0) {
        display += ', ' + yaChildrenAges.length + ' ' + yaPluralWord(yaChildrenAges.length, ['ребёнок', 'ребёнка', 'детей']);
    }
    document.getElementById('yaGuestsDisplay').textContent = display;

    document.getElementById('yaGuestsPopup').classList.remove('open');
}

function yaPluralWord(count, forms) {
    var mod100 = count % 100;
    var mod10 = count % 10;
    if (mod100 >= 11 && mod100 <= 14) { return forms[2]; }
    if (mod10 === 1) { return forms[0]; }
    if (mod10 >= 2 && mod10 <= 4) { return forms[1]; }
    return forms[2];
}

document.addEventListener('click', function () {
    document.querySelectorAll('.ya-guests-popup.open').forEach(function (p) { p.classList.remove('open'); });
});

// 30.12.2026: закрытие формы поиска с клавиатуры (Esc).
document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape' && e.key !== 'Esc') { return; }
    var form = document.getElementById('yaSearchBar');
    if (form && form.classList.contains('open')) { yaToggleSearchForm(); }
});
