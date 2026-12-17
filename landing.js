/* ?ajax=1 — служебный параметр отложенной загрузки живого списка (Владикавказ): если
   страница всё же открылась с ним в адресе (полная перезагрузка, ссылка из истории),
   убираем его — адрес должен остаться чистым. Список при этом уже отрисован. */
(function () {
    try {
        var search = window.location.search;
        if (!/[?&]ajax=1(&|$)/.test(search)) {
            return;
        }

        var cleaned = search.replace(/([?&])ajax=1(&|$)/, function (match, lead, tail) {
            return tail ? lead : '';
        });

        if (cleaned === '?') {
            cleaned = '';
        }

        window.history.replaceState(window.history.state, '', window.location.pathname + cleaned + window.location.hash);
    } catch (e) {
    }
})();


/* Панелей фильтров и сортировки на странице может не быть вовсе: при пустой выдаче без
   выбранных фильтров разметка их не выводит (см. IsEmptyUnfilteredResult в Landing.aspx.vb).
   Поэтому все четыре функции сначала проверяют элемент — иначе closeAllPanels(), который
   зовётся при ajax-переходе, падал бы на такой странице и ломал переход целиком. */
/* Пока открыта любая панель или модал, плавающие кнопки помощника прячутся: они стоят
   поверх всего (position: fixed, z-index 60) и ложились прямо на кнопку «Показать» в
   фильтрах — владелец прислал снимок. Прячет их footer.css по пометке body.overlay-open,
   здесь только пометка. Заодно это одно место для запрета прокрутки под модалом.

   Состояние НЕ передаётся сюда признаком «открыли/закрыли», а каждый раз считывается со
   страницы. Причина: модалы открываются друг поверх друга. Выбор метро открывают из
   панели фильтров, и закрытие метро — это не «ничего не открыто»: под ним осталась сама
   панель. С признаком помощник выскакивал обратно прямо поверх кнопки «Показать»
   (владелец прислал второй снимок), а прокрутка страницы разблокировалась под открытой
   панелью.

   Зовётся ПОСЛЕ того, как класс open снят или поставлен, — тогда в разметке уже всё как
   надо, и считать нечего. */
var OVERLAY_SELECTOR = '#filtersPanel.open, #sortPanel.open, .location-modal.open';

function syncOverlayState() {
    var open = !!document.querySelector(OVERLAY_SELECTOR);
    document.body.style.overflow = open ? 'hidden' : '';
    document.body.classList.toggle('overlay-open', open);
}

function openFiltersModal() {
    var panel = document.getElementById('filtersPanel');
    if (!panel) return;
    panel.classList.add('open');
    document.getElementById('modalBackdrop').classList.add('open');
    syncOverlayState();
}

var mobileFiltersDirty = false;
function closeFiltersModal() {
    var panel = document.getElementById('filtersPanel');
    if (!panel) return;
    panel.classList.remove('open');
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
    var panel = document.getElementById('sortPanel');
    if (!panel) return;
    panel.classList.add('open');
    document.getElementById('modalBackdrop').classList.add('open');
    syncOverlayState();
}
function closeSortModal() {
    var panel = document.getElementById('sortPanel');
    if (!panel) return;
    panel.classList.remove('open');
    document.getElementById('modalBackdrop').classList.remove('open');
    syncOverlayState();
}

/* Кнопка "Искать рядом со мной" на странице с пустой выдачей. Координаты даёт браузер,
   дальше отправляется ТА ЖЕ форма поиска, что и по кнопке "Найти" (#yaSearchBar в
   SearchForm.ascx), только с подставленными координатами.

   Почему не переход по адресу /online?lat=..&lng=..: страница выдачи принимает параметры
   поиска лишь со своей подписью и адрес, собранный руками, уводит на главную (см.
   Search_yandex.aspx.vb — "Подобранный руками — на главную"). Подпись выдаётся только в
   ответ на отправку формы методом POST, и подделать её на стороне браузера нельзя, в этом
   весь её смысл. Так что единственный правильный путь — отправить форму.

   Что подчищаем перед отправкой, иначе поиск уйдёт не туда:
     * yq (текст запроса) — при непустом тексте он побеждает координаты;
     * street_id — на лендинге улицы он подставлен и перебил бы координаты;
     * скрытые поля выбранного метро/района/пляжа (data-ya-location-filter) — они тянут
       точку поиска обратно на этот город.

   Радиус 25 км, а не привычные 10: кнопку нажимают там, где вокруг пусто, и ближайшее
   жильё вполне может оказаться в соседнем райцентре.

   ts проставляем сами: form.submit() не вызывает onsubmit, то есть yaHandleSubmit со своей
   отметкой времени не отработает, а по ней страница выдачи решает, не устарел ли поиск.

   Ответа можно не дождаться вовсе — человек закрыл окно разрешения, браузер запретил
   геолокацию на HTTP, у устройства нет геоданных, — поэтому кнопка возвращается в исходное
   состояние и в обработчике ошибки, и по таймауту самого API (10 секунд). */
/* Фразы прелоадера для поиска по своему местоположению. Отличаются от общих
   (yaPreloaderMessages в search-form.js) первой: до самого поиска здесь есть ещё шаг —
   браузер спрашивает разрешение и определяет координаты. */
var nearMePreloaderMessages = [
    { emoji: '📍', text: 'Определяем, где вы…' },
    { emoji: '🔍', text: 'Ищём отели рядом…' },
    { emoji: '💸', text: 'Сравниваем цены…' },
    { emoji: '🛏️', text: 'Проверяем свободные номера…' },
    { emoji: '✨', text: 'Почти нашли…' }
];

function searchNearMe(btn) {
    var form = document.getElementById('yaSearchBar');

    if (!navigator.geolocation || !form) {
        alert('Браузер не умеет определять местоположение.');
        return;
    }

    var originalHtml = btn.innerHTML;
    btn.disabled = true;
    btn.innerHTML = 'Определяем, где вы…';

    /* Тот же полноэкранный прелоадер, что и у обычного поиска (yaShowPreloader в
       search-form.js), только со своим списком фраз: здесь перед поиском есть ещё один шаг —
       браузер определяет координаты, и первой фразой должна быть именно про него.

       Показываем его сразу по нажатию, а не перед отправкой формы: разрешение на геоданные
       человек может давать несколько секунд, и всё это время страница иначе выглядела бы
       застывшей. */
    if (typeof yaShowPreloader === 'function') {
        yaShowPreloader(nearMePreloaderMessages);
    }

    function setFieldValue(id, value) {
        var field = document.getElementById(id);
        if (field) { field.value = value; }
    }

    navigator.geolocation.getCurrentPosition(
        function (pos) {
            setFieldValue('yaLatInput', pos.coords.latitude.toFixed(6));
            setFieldValue('yaLngInput', pos.coords.longitude.toFixed(6));
            setFieldValue('yaRadiusInput', '25');
            setFieldValue('yaQueryInput', '');
            setFieldValue('yaStreetIdInput', '');
            setFieldValue('yaLocInput', 'Рядом со мной');
            setFieldValue('yaDestInput', 'Рядом со мной');
            setFieldValue('yaTsInput', Math.floor(Date.now() / 1000));

            /* Фильтры и сортировку текущей страницы форма тянет за собой скрытыми полями
               (data-ya-carried-filter — звёзды, цена, сортировка; data-ya-location-filter —
               выбранное метро/район/пляж). Для поиска рядом с собой они все лишние: человек
               ушёл с этой страницы именно потому, что на ней ничего нет, и тащить её
               сортировку по цене и выбранное метро в новый поиск незачем. Чистим оба набора.

               Сортировку после этого не задаём отдельным полем: у выдачи значение по
               умолчанию и так "distance" — ближайшие сверху (см. Search_yandex.aspx.vb,
               If(String.IsNullOrEmpty(Q("ysort")), "distance", ...)), а это ровно то, что
               нужно человеку, который ищет, где переночевать там, где он сейчас. */
            var carriedFields = form.querySelectorAll('[data-ya-carried-filter], [data-ya-location-filter]');
            for (var i = 0; i < carriedFields.length; i++) {
                carriedFields[i].value = '';
            }

            form.submit();
        },
        function () {
            /* Разрешение не дали или координат нет — остаёмся на той же странице, поэтому
               прелоадер снимаем сами: обработчик pageshow сюда не придёт, перехода не было. */
            if (typeof yaHidePreloader === 'function') {
                yaHidePreloader();
            }
            btn.disabled = false;
            btn.innerHTML = originalHtml;
            alert('Не удалось определить местоположение. Разрешите доступ к геоданным в настройках браузера.');
        },
        { enableHighAccuracy: false, timeout: 10000, maximumAge: 300000 }
    );
}

function closeAllPanels() {
    closeFiltersModal();
    closeSortModal();
    closeLocationModal();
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
/* ---- Модал "Отель по названию" ----------------------------------------------------
   Устроен как модал метро, но ничего не фильтрует: строка результата — настоящая ссылка
   на страницу гостиницы. Сузить выдачу до одной гостиницы нечем, поиск по радиусу делает
   usp_LandingHotelSearch, и параметра с названием у неё нет. */
var hotelModalTimer = null;
var hotelModalXhr = null;

function openHotelModal() {
    var modal = document.getElementById('hotelModal');
    if (!modal) return;
    modal.classList.add('open');
    document.getElementById('hotelModalBackdrop').classList.add('open');
    syncOverlayState();

    var input = document.getElementById('hotelModalSearch');
    if (input) {
        /* focus() сразу после снятия hidden на части телефонов не срабатывает: элемент ещё
           не отрисован. Отложенный вызов надёжнее. */
        setTimeout(function () { input.focus(); }, 50);
    }
}

function closeHotelModal() {
    var modal = document.getElementById('hotelModal');
    if (!modal) return;
    modal.classList.remove('open');
    document.getElementById('hotelModalBackdrop').classList.remove('open');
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

function onHotelModalInput(value) {
    var query = (value || '').trim();

    if (hotelModalTimer) {
        clearTimeout(hotelModalTimer);
    }

    if (query.length < 2) {
        renderHotelModalMessage('Начните вводить название — от двух букв.');
        return;
    }

    /* Пауза перед запросом: без неё на каждое нажатие уходил бы свой запрос к базе. */
    hotelModalTimer = setTimeout(function () {
        fetchHotelModalResults(query);
    }, 250);
}

function renderHotelModalMessage(text) {
    var list = document.getElementById('hotelModalList');
    if (!list) return;
    list.innerHTML = '';

    var message = document.createElement('div');
    message.className = 'location-modal-loading';
    message.textContent = text;
    list.appendChild(message);
}

function fetchHotelModalResults(query) {
    var modal = document.getElementById('hotelModal');
    var list = document.getElementById('hotelModalList');
    if (!modal || !list) return;

    renderHotelModalMessage('Загрузка…');

    if (hotelModalXhr) {
        hotelModalXhr.abort();
    }

    /* Город текущей страницы — чтобы "Азимут" не приводил гостиницы с другого конца
       страны. Если в этом городе ничего нет, обработчик сам повторит поиск по всей базе
       (см. HotelSuggest.ashx), и город будет виден второй строкой. */
    var city = modal.getAttribute('data-city-name') || '';
    var url = '/HotelSuggest.ashx?q=' + encodeURIComponent(query) +
        (city ? '&city=' + encodeURIComponent(city) : '');

    var xhr = new XMLHttpRequest();
    hotelModalXhr = xhr;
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
        renderHotelModalResults(data);
    };
    xhr.onerror = function () {
        renderHotelModalMessage('Не удалось загрузить. Попробуйте ещё раз.');
    };
    xhr.send();
}

function renderHotelModalResults(items) {
    var list = document.getElementById('hotelModalList');
    if (!list) return;

    if (!items || items.length === 0) {
        renderHotelModalMessage('Ничего не найдено.');
        return;
    }

    list.innerHTML = '';

    items.forEach(function (item) {
        /* Настоящая ссылка, а не кнопка с window.open: тот режет блокировщик всплывающих
           окон во встроенных браузерах, и переход уходил бы в текущую вкладку, теряя
           выдачу под модалом. */
        var row = document.createElement('a');
        row.className = 'location-modal-option';
        row.href = item.url;
        row.target = '_blank';
        row.rel = 'nofollow noindex noopener';

        var name = document.createElement('span');
        name.className = 'hotel-modal-name';
        name.textContent = item.name;
        row.appendChild(name);

        if (item.locality) {
            var locality = document.createElement('span');
            locality.className = 'hotel-modal-city';
            locality.textContent = item.locality;
            row.appendChild(locality);
        }

        /* Цель яндексовая и здесь, на островковой странице тоже: HotelSuggest.ashx ищет
           в bigdata.dbo.Hotels и отдаёт адреса Яндекса, а не Островка. Поэтому общий
           reachPartnerOutboundGoal тут не подходит — он назвал бы переход по партнёру
           страницы, а не по тому, куда ссылка на самом деле ведёт. */
        row.onclick = function () {
            if (typeof ym === 'function') ym(9288445, 'reachGoal', 'travel_yandex');
        };

        list.appendChild(row);
    });
}

var LOCATION_TAB_LABELS = { metro: 'Метро', district: 'Районы', beach: 'Пляжи' };
var LOCATION_TAB_PLACEHOLDERS = { metro: 'Название станции', district: 'Название района', beach: 'Название пляжа' };
var LOCATION_TABS_ORDER = ['metro', 'district', 'beach'];
function locationTabPanelId(tab) {
    if (tab === 'district') return 'districtModalPanel';
    if (tab === 'beach') return 'beachModalPanel';
    return 'metroModalPanel';
}

function switchLocationTab(tab) {
    if (LOCATION_TABS_ORDER.indexOf(tab) === -1 || !document.getElementById(locationTabPanelId(tab))) {
        tab = LOCATION_TABS_ORDER.filter(function (t) {
            return document.getElementById(locationTabPanelId(t));
        })[0];
    }
    if (!tab) return;
    document.querySelectorAll('.location-modal-tab').forEach(function (btn) {
        btn.classList.toggle('active', btn.getAttribute('data-tab') === tab);
    });
    document.querySelectorAll('.location-modal-panel').forEach(function (panel) {
        panel.hidden = panel.getAttribute('data-tab-panel') !== tab;
    });
    var title = document.getElementById('locationModalTitle');
    if (title) title.textContent = LOCATION_TAB_LABELS[tab] || '';
    var search = document.getElementById('locationModalSearch');
    if (search) {
        search.placeholder = LOCATION_TAB_PLACEHOLDERS[tab] || '';
        search.value = '';
        filterLocationModalList('');
        search.focus();
    }
    if (tab === 'district') {
        loadDistricts();
    } else if (tab === 'beach') {
        loadBeaches();
    } else {
        loadMetroStations();
    }
}

function loadMetroStations() {
    var modal = document.getElementById('locationModal');
    var list = document.getElementById('metroModalList');
    var loading = document.getElementById('metroModalLoading');
    if (!modal || !list) return;

    var cityId = modal.getAttribute('data-city-id');
    var selected = modal.getAttribute('data-selected-metro') || '';
    if (!cityId) return;

    list.querySelectorAll('.location-modal-option').forEach(function (btn) {
        if (btn.getAttribute('data-value') !== '') { btn.remove(); }
    });
    if (loading) { loading.hidden = false; loading.textContent = 'Загрузка…'; }

    fetch('/MetroStations.ashx?s_city=' + encodeURIComponent(cityId), { credentials: 'same-origin' })
        .then(function (r) { return r.json(); })
        .then(function (stations) {
            if (loading) { loading.hidden = true; }
            stations.forEach(function (station) {
                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'location-modal-option' + (String(station.id) === selected ? ' active' : '');
                btn.setAttribute('data-value', station.id);
                if (station.line_css) {
                    var dot = document.createElement('span');
                    dot.className = 'metro-line-dot';
                    dot.style.backgroundColor = station.line_css;
                    if (station.line) { dot.title = station.line; }
                    btn.appendChild(dot);
                }
                // Адрес лендинга станции (MetroStations.ashx отдаёт его готовым): по
                // клику уходим на него, а не применяем фильтр. Пустой — станция
                // остаётся обычным фильтром, как было.
                if (station.url) { btn.setAttribute('data-url', station.url); }
                btn.appendChild(makeLocationOptionText(station.name));
                list.appendChild(btn);
            });
            var search = document.getElementById('locationModalSearch');
            filterLocationModalList(search ? search.value : '');
        })
        .catch(function (err) {

            console.error('loadMetroStations: ', err);
            if (loading) { loading.hidden = false; loading.textContent = 'Не удалось загрузить список станций.'; }
        });
}
function loadDistricts() {
    var modal = document.getElementById('locationModal');
    var list = document.getElementById('districtModalList');
    var loading = document.getElementById('districtModalLoading');
    if (!modal || !list) return;

    var cityId = modal.getAttribute('data-city-id');
    var selected = modal.getAttribute('data-selected-district') || '';
    if (!cityId) return;

    list.querySelectorAll('.location-modal-option').forEach(function (btn) {
        if (btn.getAttribute('data-value') !== '') { btn.remove(); }
    });
    if (loading) { loading.hidden = false; loading.textContent = 'Загрузка…'; }

    fetch('/Districts.ashx?s_city=' + encodeURIComponent(cityId), { credentials: 'same-origin' })
        .then(function (r) { return r.json(); })
        .then(function (districts) {
            if (loading) { loading.hidden = true; }
            districts.forEach(function (district) {
                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'location-modal-option' + (String(district.id) === selected ? ' active' : '');
                btn.setAttribute('data-value', district.id);
                // Адрес лендинга района (Districts.ashx отдаёт его готовым) — по клику
                // уходим на него, как и у станций метро. Пустой — район остаётся
                // обычным фильтром.
                if (district.url) { btn.setAttribute('data-url', district.url); }
                btn.appendChild(makeLocationOptionText(district.name));
                list.appendChild(btn);
            });
            var search = document.getElementById('locationModalSearch');
            filterLocationModalList(search ? search.value : '');
        })
        .catch(function (err) {
            console.error('loadDistricts: ', err);
            if (loading) { loading.hidden = false; loading.textContent = 'Не удалось загрузить список районов.'; }
        });
}
function loadBeaches() {
    var modal = document.getElementById('locationModal');
    var list = document.getElementById('beachModalList');
    var loading = document.getElementById('beachModalLoading');
    if (!modal || !list) return;

    var cityId = modal.getAttribute('data-city-id');
    var selected = modal.getAttribute('data-selected-beach') || '';
    if (!cityId) return;

    list.querySelectorAll('.location-modal-option').forEach(function (btn) {
        if (btn.getAttribute('data-value') !== '') { btn.remove(); }
    });
    if (loading) { loading.hidden = false; loading.textContent = 'Загрузка…'; }

    fetch('/Beaches.ashx?s_city=' + encodeURIComponent(cityId), { credentials: 'same-origin' })
        .then(function (r) { return r.json(); })
        .then(function (beaches) {
            if (loading) { loading.hidden = true; }
            beaches.forEach(function (beach) {
                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'location-modal-option' + (String(beach.id) === selected ? ' active' : '');
                btn.setAttribute('data-value', beach.id);
                btn.appendChild(makeLocationOptionText(beach.name));
                list.appendChild(btn);
            });
            var search = document.getElementById('locationModalSearch');
            filterLocationModalList(search ? search.value : '');
        })
        .catch(function (err) {
            console.error('loadBeaches: ', err);
            if (loading) { loading.hidden = false; loading.textContent = 'Не удалось загрузить список пляжей.'; }
        });
}
function makeLocationOptionText(name) {
    var text = document.createElement('span');
    text.className = 'location-modal-option-text';
    text.textContent = name;
    text.title = name;
    return text;
}

/* Поиск по списку мест. Сверяем с НАЗВАНИЕМ варианта, а не с data-value: там лежит номер
   станции или района (его ставит loadMetroStations), и поиск по названию не находил
   ничего — список пустел на первой же букве. Владелец: «поиск по названию не работает».

   Название берём из .location-modal-option-text, а не из всей кнопки: внутри неё ещё
   кружок цвета линии метро, и у него свой текст (подсказка с названием линии) — по нему
   находились бы все станции линии разом. Нет такого элемента (вариант нарисован иначе) —
   берём текст кнопки целиком.

   Вариант «Любая станция» (data-value пустой) виден всегда: им снимают фильтр, и прятать
   его за поиском незачем. */
function filterLocationModalList(query) {
    var q = (query || '').trim().toLowerCase();
    var panel = document.querySelector('.location-modal-panel:not([hidden])');
    if (!panel) return;
    panel.querySelectorAll('.location-modal-option').forEach(function (btn) {
        var value = btn.getAttribute('data-value') || '';
        var textEl = btn.querySelector('.location-modal-option-text');
        var name = ((textEl ? textEl.textContent : btn.textContent) || '').trim().toLowerCase();
        var matches = !q || value === '' || name.indexOf(q) !== -1;
        btn.hidden = !matches;
    });
}

document.addEventListener('click', function (e) {
    var btn = e.target.closest && e.target.closest('.location-modal-option');
    if (!btn) return;
    var value = btn.getAttribute('data-value') || '';
    // Подпись берём из самой кнопки варианта: у метро внутри ещё кружок линии,
    // но он пустой, поэтому textContent — это ровно название.
    var label = value ? btn.textContent.trim() : '';

    // Станция метро и район со своим лендингом — уходим на него. Решение владельца:
    // человек, выбравший место, хочет его страницу (со своим заголовком, рассказом о
    // месте и ссылками), а не ту же городскую выдачу с фильтром. Варианты "Любая
    // станция" и "Любой район" (data-value пустой) по-прежнему просто снимают фильтр, а
    // пляжи остаются фильтром целиком — своих лендингов у них нет.
    var placeUrl = value ? btn.getAttribute('data-url') : '';

    if (placeUrl && (btn.closest('#metroModalPanel') || btn.closest('#districtModalPanel'))) {
        closeLocationModal();
        window.location.href = placeUrl;
        return;
    }

    if (btn.closest('#metroModalPanel')) {
        selectLocationValue('metro', ['district', 'beach'], value, label, btn);
    } else if (btn.closest('#districtModalPanel')) {
        selectLocationValue('district', ['metro', 'beach'], value, label, btn);
    } else if (btn.closest('#beachModalPanel')) {
        selectLocationValue('beach', ['metro', 'district'], value, label, btn);
    }
});

/* Подписи кнопок выбора места. Сервер ставит их при отрисовке страницы, но на мобильном
   выбор не отправляет форму сразу (см. applyLocationSelection: пока открыта панель
   фильтров, отправка откладывается до её закрытия) — страница не перезагружается, и без
   этих подписей кнопка так и осталась бы с надписью "Выбрать район". */
var LOCATION_EMPTY_FILTER_LABEL = {
    metro: 'Выбрать станцию', district: 'Выбрать район', beach: 'Выбрать пляж'
};
var LOCATION_EMPTY_PICKER_LABEL = { metro: 'Метро', district: 'Районы', beach: 'Пляжи' };

function updateLocationButtons(kind, label) {
    var hidden = document.getElementById(kind + 'Select');
    if (hidden) {
        // data-label читают чипы активных фильтров, когда список вариантов ещё не загружен.
        hidden.setAttribute('data-label', label || '');

        var group = hidden.nextElementSibling;
        var filterBtn = group ? group.querySelector('.location-filter-open-btn') : null;
        if (filterBtn) {
            filterBtn.textContent = label || LOCATION_EMPTY_FILTER_LABEL[kind];
        }
    }

    // Кнопка над выдачей: у неё первым идёт значок, его сохраняем.
    var picker = document.querySelector('.location-picker-btn[onclick*="' + kind + '"]');
    if (picker) {
        var icon = picker.querySelector('span');
        picker.textContent = '';
        if (icon) { picker.appendChild(icon); }
        picker.appendChild(document.createTextNode(' ' + (label || LOCATION_EMPTY_PICKER_LABEL[kind])));
    }
}

function selectLocationValue(kind, clearKinds, value, label, optionBtn) {
    var hidden = document.getElementById(kind + 'Select');
    if (!hidden) return;

    hidden.value = value;
    updateLocationButtons(kind, label);

    (clearKinds || []).forEach(function (otherKind) {
        var el = document.getElementById(otherKind + 'Select');
        if (el) { el.value = ''; }
        updateLocationButtons(otherKind, '');
    });

    // Отметка выбранного варианта в самом модале — он закрывается, но при повторном
    // открытии список не перерисовывается, и без этого подсветка осталась бы на прежнем.
    if (optionBtn) {
        var panel = optionBtn.closest('.location-modal-panel');
        if (panel) {
            panel.querySelectorAll('.location-modal-option').forEach(function (opt) {
                opt.classList.toggle('active', opt === optionBtn);
            });
        }
    }

    applyLocationSelection();
}

function applyLocationSelection() {
    closeLocationModal();
    buildActiveFilterChips();
    if (isMobileFiltersOpen()) {
        mobileFiltersDirty = true;
        return;
    }
    var form = document.querySelector('#filtersPanel form');
    if (form) submitFilterForm(form);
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

    hotelGalleryEnsureLoaded(gallery, clamped);

    // У длинных галерей точек нет (их были бы десятки) — вместо них бейдж показывает позицию.
    var badge = gallery.querySelector('.hotel-gallery-count[data-position]');
    if (badge) { badge.textContent = (clamped + 1) + ' / ' + count; }
}

// Первое фото карточки грузится, только когда карточка подходит к экрану. В разметке у него
// вместо src стоит data-src (см. deferFirstImage в HotelsCommon.RenderImageGallery).
//
// Нативного loading="lazy" для этого мало: порог у браузеров щедрый — Chrome тянет картинки
// примерно за 1250 px до вьюпорта, а на быстром соединении и дальше, — и выдача из двух
// десятков карточек укладывается в него целиком. Отсюда и жалоба, что фото вываливаются все
// разом. Здесь запас 300 px: фото успевает прийти к моменту, когда карточка видна, но
// открытие страницы больше не тянет всю выдачу.
//
// Берём только первый слайд каждой галереи: у слайдов 2..N data-src тоже бывает, но их
// подставляет hotelGalleryEnsureLoaded по мере листания, и трогать их отсюда нельзя —
// иначе карточка с 45 фото снова загрузит всё сразу.
var HOTEL_PHOTO_LAZY_MARGIN = '300px 0px';
var hotelPhotoObserver = null;

function hotelPhotoLoadNow(img) {
    var src = img.getAttribute('data-src');
    if (!src) {
        return;
    }

    // Переливание под фото (.hotel-photo, см. footer.css) гасим, как только картинка
    // пришла. Раньше оно крутилось положенные восемь проходов — около одиннадцати секунд —
    // независимо от того, загрузилось фото или нет, и это двадцать с лишним элементов,
    // которые всё это время перерисовывает главный поток (в Lighthouse — "Avoid
    // non-composited animations, 20 animated elements"). Смысл у анимации один: показать,
    // что фото едет; приехало — показывать больше нечего.
    img.addEventListener('load', function () {
        var box = img.closest ? img.closest('.hotel-photo') : null;
        if (box) { box.classList.add('photo-ready'); }
    }, { once: true });

    img.src = src;
    img.removeAttribute('data-src');
}

// Вызывается и на загрузке страницы, и после каждой подмены выдачи через ajaxNavigate
// (фильтры, сортировка, пагинация): там region.innerHTML заменяется целиком, и новым
// карточкам src подставить некому — без этого вызова фото не появились бы вовсе, потому что
// картинка с data-src скрыта через visibility (см. footer.css).
function hotelPhotoLazyInit() {
    mobileGalleryLazyInit();

    // Старый наблюдатель держал ссылки на выброшенные из DOM карточки — отключаем его,
    // прежде чем заводить новый на текущие.
    if (hotelPhotoObserver) {
        hotelPhotoObserver.disconnect();
        hotelPhotoObserver = null;
    }

    var imgs = document.querySelectorAll('.hotel-gallery-track > .hotel-gallery-img:first-child[data-src]');
    if (!imgs.length) {
        return;
    }

    // Старый браузер без IntersectionObserver — грузим сразу, как было до этой правки:
    // остаться совсем без фото хуже, чем загрузить их разом.
    if (typeof IntersectionObserver === 'undefined') {
        for (var i = 0; i < imgs.length; i++) {
            hotelPhotoLoadNow(imgs[i]);
        }
        return;
    }

    hotelPhotoObserver = new IntersectionObserver(function (entries, obs) {
        for (var j = 0; j < entries.length; j++) {
            if (entries[j].isIntersecting) {
                hotelPhotoLoadNow(entries[j].target);
                obs.unobserve(entries[j].target);
            }
        }
    }, { rootMargin: HOTEL_PHOTO_LAZY_MARGIN });

    for (var k = 0; k < imgs.length; k++) {
        hotelPhotoObserver.observe(imgs[k]);
    }
}

document.addEventListener('DOMContentLoaded', hotelPhotoLazyInit);

// Рассказ о месте внизу лендинга (см. App_Code/StreetGuide.vb) — подгрузка и кэш на всё
// время жизни страницы.
//
// Рассказ зависит только от места, а не от выдачи: номер страницы и фильтры его не
// меняют. Поэтому разметка, пришедшая один раз, остаётся здесь, и после подмены выдачи
// блок заполняется из памяти, без запроса. Если же в памяти её ещё нет (человек до блока
// не долистал), просим ручку отдать только готовое — cached=1, см. StreetGuide.ashx: к
// модели она в этом случае не обращается, и пагинация не стоит ни копейки.
//
// Раньше этот скрипт лежал прямо в Landing.aspx, внутри #ajaxRegion. Браузер не выполняет
// inline-скрипты, пришедшие через innerHTML, и после первой же пагинации блок оставался
// на заглушке "Готовим рассказ…" до перезагрузки страницы. Здесь, вне региона, он
// переинициализируется сам — см. вызов в ajaxNavigate.
var streetGuideCache = {};        // адрес ручки -> разметка; null — рассказывать нечего
var streetGuideObserver = null;

function streetGuideFill(box, markup) {
    var body = box.querySelector('.street-guide-body');
    if (body) {
        body.innerHTML = markup;
    }
}

function streetGuideDrop(box) {
    if (box.parentNode) {
        box.parentNode.removeChild(box);
    }
}

function streetGuideInit(cacheOnly) {
    // Старый наблюдатель держит ссылку на блок, выброшенный подменой выдачи, — снимаем
    // его, прежде чем заводить новый на текущий.
    if (streetGuideObserver) {
        streetGuideObserver.disconnect();
        streetGuideObserver = null;
    }

    var box = document.getElementById('streetGuide');
    if (!box) {
        return;
    }

    // Рассказ уже в разметке: страница получила его готовым из базы и поставила сама
    // (см. StreetGuideReadyHtml в Landing.aspx.vb). Трогать нечего — ни запроса, ни
    // наблюдателя. Проверка стоит ПЕРЕД data-url: у такого блока его нет вовсе, и без
    // этой строки следующая же проверка снесла бы готовый текст со страницы.
    if (box.getAttribute('data-ready') === '1') {
        return;
    }

    var url = box.getAttribute('data-url');
    if (!url) {
        streetGuideDrop(box);
        return;
    }

    var known = streetGuideCache[url];
    if (known !== undefined) {
        if (known === null) {
            streetGuideDrop(box);
        } else {
            streetGuideFill(box, known);
        }
        return;
    }

    var asked = false;

    function load() {
        if (asked) {
            return;
        }
        asked = true;

        var req = new XMLHttpRequest();
        // Адрес строчными буквами: правило Lowercase_urls отдаёт на адрес с заглавной
        // 301, и запрос пошёл бы по второму кругу.
        req.open('GET', cacheOnly ? url + '&cached=1' : url, true);
        req.onload = function () {
            if (req.status === 200 && req.responseText) {
                streetGuideCache[url] = req.responseText;
                streetGuideFill(box, req.responseText);
                return;
            }
            // Пусто. Запоминаем это только на обычной загрузке: при cacheOnly пустой
            // ответ значит всего лишь "ещё не написан", и запрещать его насовсем нельзя —
            // следующая обычная загрузка страницы должна попробовать снова.
            if (!cacheOnly) {
                streetGuideCache[url] = null;
            }
            streetGuideDrop(box);
        };
        req.onerror = function () { streetGuideDrop(box); };
        req.send();
    }

    // Грузим не при открытии, а когда человек долистал до блока: запрос к модели платный,
    // а до низа страницы доходят единицы. Нет IntersectionObserver (старый браузер) —
    // грузим сразу: лучше лишний запрос, чем блок, который никогда не заполнится.
    if (typeof IntersectionObserver === 'undefined') {
        load();
        return;
    }

    streetGuideObserver = new IntersectionObserver(function (entries) {
        for (var i = 0; i < entries.length; i++) {
            if (entries[i].isIntersecting) {
                streetGuideObserver.disconnect();
                streetGuideObserver = null;
                load();
                return;
            }
        }
    }, { rootMargin: '200px' });

    streetGuideObserver.observe(box);
}

// Уходы к партнёру из рассказа считаем так же, как уходы с карточек: той же целью Метрики
// и той же записью в таблицу кликов (см. reachPartnerOutboundGoal в footer.js). Место —
// street_guide, чтобы на /clicks было видно, что привело именно отсюда.
//
// Слушатель на document, а не на самом блоке: блок приходит заново с каждой подменой
// выдачи, и слушателя пришлось бы вешать по новой при каждой пагинации.
document.addEventListener('click', function (e) {
    var link = e.target.closest ? e.target.closest('.street-guide a.street-guide-link') : null;
    if (!link) {
        return;
    }
    if (typeof reachPartnerOutboundGoal !== 'function') {
        return;
    }

    reachPartnerOutboundGoal({
        place: 'street_guide',
        url: link.getAttribute('href'),
        name: link.textContent
    });
});

document.addEventListener('DOMContentLoaded', function () { streetGuideInit(false); });

// Возврат "назад" со страницы гостиницы. Карточки Сочи ведут на /hotel/{id} в той же вкладке
// (см. OwnHotelPageCityIds в Landing.aspx.vb), и обратно человек приходит кнопкой браузера —
// раньше карточка открывалась в новой вкладке, и этот путь просто не встречался.
//
// Страница поднимается из bfcache: DOMContentLoaded НЕ срабатывает, DOM восстанавливается
// как был. Отсюда две беды, и обе лечатся здесь.
//
// Первая: уходя со страницы, браузер обрывает незавершённые запросы картинок. У такого фото
// src уже стоит, data-src снят, но данных нет — повторять загрузку некому, и на его месте
// остаётся пустое место навсегда. Признак: complete = true при naturalWidth = 0 (запрос
// оборван или не удался) либо complete = false (не докачалось). Снимаем и ставим src заново —
// это и есть повтор запроса.
//
// Вторая: IntersectionObserver переживает восстановление вместе с DOM, но заново по уже
// видимым карточкам не проходит. Если ничего не прокручивать, оставшиеся data-src так и не
// получат src. hotelPhotoLazyInit заводит наблюдатель заново — он сразу проверит текущие.
function hotelPhotoRetryBroken() {
    var imgs = document.querySelectorAll('.hotel-card .hotel-gallery-img[src]');
    for (var i = 0; i < imgs.length; i++) {
        var img = imgs[i];
        // Этим фото ещё не подставляли src — им займётся наблюдатель, трогать нельзя:
        // иначе карточка с полусотней фото загрузит всё разом.
        if (img.getAttribute('data-src')) {
            continue;
        }
        if (img.complete && img.naturalWidth > 0) {
            continue;
        }
        var src = img.getAttribute('src');
        if (!src) {
            continue;
        }
        img.removeAttribute('src');
        img.setAttribute('src', src);
    }
}

// Список, застрявший на скелетонах. Так бывает, если переход со страницы оборвал запрос
// ajaxNavigate на половине: разметка осталась заглушками, и bfcache возвращает её как есть.
// Прямую причину (карточка гостиницы уходила через ajaxNavigate) закрыли выше пометкой
// data-no-ajax, но оборваться запрос может и иначе — по закрытию вкладки, по внешней ссылке.
// Проверка дешёвая, а застрявшая выдача выглядит как сломанный сайт.
function recoverStuckAjaxList() {
    var region = document.getElementById('ajaxRegion');
    if (!region) {
        return false;
    }
    var stuck = ajaxNavInProgress ||
        region.classList.contains('ajax-loading') ||
        region.querySelector('.skeleton-card');
    if (!stuck) {
        return false;
    }

    // Флаг мог остаться поднятым с оборванного перехода — иначе новый запрос просто встал
    // бы в очередь и не выполнился никогда.
    ajaxNavInProgress = false;
    ajaxPendingUrl = null;
    region.classList.remove('ajax-loading');
    ajaxNavigate(location.href, false);
    return true;
}

// Даты, выбранные на странице гостиницы (hotel-booking.js кладёт их в localStorage). Если
// человек их выбирал, выдачу города показываем на эти же даты, а не снова на сегодня-завтра:
// иначе он возвращается кнопкой "назад" и видит другие цены, чем только что смотрел.
//
// Технически это переход на тот же адрес с параметрами checkin/checkout/adults — их понимает
// Landing.aspx.vb (SelectedCheckInDate и рядом) и уводит выдачу в живой поиск партнёра: цену
// именно на эти дни знает только он, в фиде цена к датам не привязана.
var STAY_KEY = 'hotel24:stay';
var stayApplied = false;

function readSavedStay() {
    var raw = null;
    try {
        raw = window.localStorage.getItem(STAY_KEY);
    } catch (e) {
        return null;      // приватное окно или запрет на данные сайта
    }
    if (!raw) { return null; }

    var stay = null;
    try {
        stay = JSON.parse(raw);
    } catch (e) {
        return null;
    }
    if (!stay || !stay.checkin || !stay.checkout) { return null; }

    // Заезд в прошлом — выбор протух. Сервер такие даты всё равно отбросит, но лучше не
    // гонять лишний запрос и заодно подчистить хранилище.
    var today = new Date().toISOString().slice(0, 10);
    if (stay.checkin < today) {
        try { window.localStorage.removeItem(STAY_KEY); } catch (e) { /* не страшно */ }
        return null;
    }

    // И по сроку самой записи: это память об одном сеансе подбора, а не настройка на месяцы.
    // Человек, выбравший даты в понедельник, во вторник открывает город заново и ждёт
    // обычную выдачу, а не ту же, что неделю назад. Живёт запись сегодняшний и вчерашний
    // день: иначе выбор, сделанный вечером, умирал бы в полночь.
    var yesterday = new Date(Date.now() - 86400000).toISOString().slice(0, 10);
    if (stay.savedAt && stay.savedAt < yesterday) {
        try { window.localStorage.removeItem(STAY_KEY); } catch (e) { /* не страшно */ }
        return null;
    }

    return stay;
}

function applySavedStay() {
    if (stayApplied) {
        return;
    }
    var region = document.getElementById('ajaxRegion');
    if (!region) {
        return;
    }
    // Только выдача лендинга. На /online регион называется так же, но адрес там подписан
    // (SearchUrlSignature): дописанные параметры собьют подпись, и страница уедет на главную.
    if (!region.hasAttribute('data-landing-region')) {
        return;
    }
    // Даты уже в адресе — страница и так посчитана на них.
    if (location.search.indexOf('checkin=') >= 0) {
        stayApplied = true;
        return;
    }

    var stay = readSavedStay();
    if (!stay) {
        return;
    }

    // Один раз на загрузку страницы: ajaxNavigate адрес не меняет (pushState: false), и без
    // флага повторный pageshow запускал бы запрос заново по кругу.
    stayApplied = true;

    var separator = location.search ? '&' : '?';
    var url = location.pathname + location.search + separator +
        'checkin=' + encodeURIComponent(stay.checkin) +
        '&checkout=' + encodeURIComponent(stay.checkout) +
        '&adults=' + encodeURIComponent(stay.adults || '1');
    ajaxNavigate(url, false);
}

// Сохранённые даты применяются ТОЛЬКО при возврате назад со страницы гостиницы, а не на
// каждом заходе на лендинг. Раньше это висело на DOMContentLoaded, и выходило так: стоило
// один раз выбрать даты у гостиницы — и дальше любой лендинг отрисовывался, тут же уходил в
// скелетоны и перезапрашивал себя целиком, да ещё и в живой поиск партнёра (самый долгий
// путь). Для возврата назад это и писалось, на обычный заход — нет.
//
// Возврат ловим двумя способами, потому что одного мало: обычно страница приходит из
// bfcache (pageshow, e.persisted — обработчик ниже), но bfcache доступен не всегда, и тогда
// назад — это обычная загрузка. Её и отличаем по типу навигации "back_forward".
function isBackForwardNavigation() {
    try {
        var entries = performance.getEntriesByType('navigation');
        if (entries && entries.length) {
            return entries[0].type === 'back_forward';
        }
    } catch (e) {
        // Navigation Timing 2 нет — считаем, что это обычный заход.
    }
    return false;
}

document.addEventListener('DOMContentLoaded', function () {
    if (isBackForwardNavigation()) {
        applySavedStay();
    }
});

window.addEventListener('pageshow', function (e) {
    // Обычная загрузка — всё уже сделал DOMContentLoaded, второй раз незачем.
    if (!e || !e.persisted) {
        return;
    }
    // Выдачу перезапросили целиком — фото в ней свежие, чинить нечего.
    if (recoverStuckAjaxList()) {
        return;
    }
    // Вернулись со страницы гостиницы, где могли выбрать даты, — проверяем и их тоже.
    applySavedStay();
    hotelPhotoRetryBroken();
    hotelPhotoLazyInit();
});

// Подставляет src тем слайдам, до которых добралась навигация (сам слайд и следующий) —
// в разметке у них только data-src. Иначе наведение на карточку с 45 фото означало бы
// 45 загрузок сразу: loading="lazy" внутри горизонтального трека не спасает, браузер
// считает такие картинки видимыми.
function hotelGalleryEnsureLoaded(gallery, index) {
    var imgs = gallery.querySelectorAll('.hotel-gallery-img[data-src]');
    if (!imgs.length) {
        return;
    }
    var all = gallery.querySelectorAll('.hotel-gallery-img');
    for (var i = index; i <= index + 1 && i < all.length; i++) {
        var img = all[i];
        var src = img.getAttribute('data-src');
        if (src) {
            img.src = src;
            img.removeAttribute('data-src');
        }
    }
}

function hotelGalleryStep(el, direction) {
    var gallery = el.closest('.hotel-gallery');
    if (!gallery) {
        return;
    }
    var current = parseInt(gallery.getAttribute('data-index'), 10) || 0;
    hotelGallerySetIndex(gallery, current + direction);
}

var HOTEL_GALLERY_MAX_DOTS = 8;

function hotelGalleryBuild(gallery, urls) {
    var track = gallery.querySelector('.hotel-gallery-track');
    if (!track || urls.length < 2) {
        return;
    }

    var first = track.querySelector('.hotel-gallery-img');
    var altText = first ? first.getAttribute('alt') : '';
    var count = urls.length;
    var slideWidth = (100 / count) + '%';

    track.style.width = (count * 100) + '%';
    if (first) { first.style.width = slideWidth; }

    for (var i = 1; i < count; i++) {
        var img = document.createElement('img');
        // Сразу грузим только второй слайд (на него уйдут по первому же клику стрелки),
        // остальным src подставит hotelGalleryEnsureLoaded, когда до них долистают.
        if (i === 1) {
            img.src = urls[i];
        } else {
            img.setAttribute('data-src', urls[i]);
        }
        img.alt = altText;
        img.loading = 'lazy';
        img.className = 'hotel-gallery-img';
        img.style.width = slideWidth;
        img.addEventListener('error', function () {
            var g = this.closest('.hotel-gallery');
            if (g) { g.classList.add('broken'); }
        });
        track.appendChild(img);
    }

    var prev = document.createElement('button');
    prev.type = 'button';
    prev.className = 'hotel-gallery-arrow hotel-gallery-prev';
    prev.setAttribute('aria-label', 'Предыдущее фото');
    prev.textContent = '‹';
    prev.addEventListener('click', function (e) { hotelGalleryStep(this, -1); e.stopPropagation(); });

    var next = document.createElement('button');
    next.type = 'button';
    next.className = 'hotel-gallery-arrow hotel-gallery-next';
    next.setAttribute('aria-label', 'Следующее фото');
    next.textContent = '›';
    next.addEventListener('click', function (e) { hotelGalleryStep(this, 1); e.stopPropagation(); });

    var badge = document.createElement('div');
    badge.className = 'hotel-gallery-count';

    gallery.appendChild(prev);
    gallery.appendChild(next);

    // Точки рисуем только когда их немного: у гостиницы может быть и 45 фото, и тогда
    // ряд точек растягивается на всю ширину карточки и лезет под бейдж. Для длинных
    // галерей вместо точек бейдж показывает позицию ("3 / 45"), а не общее количество.
    if (count <= HOTEL_GALLERY_MAX_DOTS) {
        var dots = document.createElement('div');
        dots.className = 'hotel-gallery-dots';
        for (var d = 0; d < count; d++) {
            var dot = document.createElement('span');
            dot.className = 'hotel-gallery-dot' + (d === 0 ? ' is-active' : '');
            dots.appendChild(dot);
        }
        gallery.appendChild(dots);
        badge.textContent = count + ' фото';
    } else {
        badge.setAttribute('data-position', '1');
        badge.textContent = '1 / ' + count;
    }

    gallery.appendChild(badge);
    gallery.setAttribute('data-count', count);
}

function hotelGalleryLoad(gallery) {
    if (!gallery || gallery.getAttribute('data-lazy') !== '1') {
        return;
    }
    var hotelId = gallery.getAttribute('data-gallery-id');
    if (!hotelId) {
        return;
    }

    // Снимаем метку сразу, а не в .then — иначе пока запрос летит, повторное срабатывание
    // отправляло бы ещё один такой же.
    gallery.removeAttribute('data-lazy');

    fetch('/HotelGallery.ashx?id=' + encodeURIComponent(hotelId), { credentials: 'same-origin' })
        .then(function (r) { return r.json(); })
        .then(function (urls) {
            if (Array.isArray(urls)) { hotelGalleryBuild(gallery, urls); }
        })
        .catch(function () { });
}

var mobileGalleryObserver = null;

function mobileGalleryLazyInit() {
    if (mobileGalleryObserver) {
        mobileGalleryObserver.disconnect();
        mobileGalleryObserver = null;
    }

    var galleries = document.querySelectorAll('#ajaxRegion .hotel-list.mobile-gallery .hotel-gallery[data-lazy]');
    if (!galleries.length || !window.fetch || !window.IntersectionObserver) {
        return;
    }

    mobileGalleryObserver = new IntersectionObserver(function (entries, obs) {
        for (var i = 0; i < entries.length; i++) {
            if (!entries[i].isIntersecting) {
                continue;
            }
            obs.unobserve(entries[i].target);
            hotelGalleryLoad(entries[i].target);
        }
    }, { rootMargin: '250px 0px' });

    for (var i = 0; i < galleries.length; i++) {
        mobileGalleryObserver.observe(galleries[i]);
    }
}

document.addEventListener('mouseover', function (e) {
    var gallery = e.target.closest && e.target.closest('.hotel-gallery[data-lazy]');
    if (gallery) { hotelGalleryLoad(gallery); }
});

document.addEventListener('touchstart', function (e) {
    var point = e.touches ? e.touches[0] : e;
    var gallery = hotelGalleryAtPoint(e.target, point);
    if (gallery && gallery.closest('.hotel-list.mobile-gallery') && window.fetch) {
        hotelGalleryLoad(gallery);
    }
}, { passive: true });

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
var gallerySwipeResetTimer = null;

function hotelGalleryAtPoint(target, point) {
    var gallery = target.closest && target.closest('.hotel-gallery');
    if (gallery) {
        return gallery;
    }

    var card = target.closest && target.closest('#ajaxRegion .hotel-list.mobile-gallery .hotel-card');
    if (!card) {
        return null;
    }

    gallery = card.querySelector('.hotel-gallery');
    if (!gallery) {
        return null;
    }

    var rect = gallery.getBoundingClientRect();
    return point.clientX >= rect.left && point.clientX <= rect.right &&
        point.clientY >= rect.top && point.clientY <= rect.bottom ? gallery : null;
}

(function () {
    var dragState = null;

    function onPointerDown(e) {
        var point = e.touches ? e.touches[0] : e;
        var gallery = hotelGalleryAtPoint(e.target, point);
        if (!gallery) {
            return;
        }
        var track = gallery.querySelector('.hotel-gallery-track');
        if (!track) {
            return;
        }
        var count = parseInt(gallery.getAttribute('data-count'), 10) || 1;
        var verticalMobile = gallery.closest('.hotel-list.mobile-gallery') !== null;
        dragState = {
            gallery: gallery,
            track: track,
            startX: point.clientX,
            startY: point.clientY,
            startIndex: parseInt(gallery.getAttribute('data-index'), 10) || 0,
            stepPercent: 100 / count,
            width: gallery.getBoundingClientRect().width,
            axis: verticalMobile ? 'pending' : 'horizontal',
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
        var deltaY = point.clientY - dragState.startY;

        if (dragState.axis === 'pending' && (Math.abs(deltaX) > 5 || Math.abs(deltaY) > 5)) {
            dragState.axis = Math.abs(deltaX) > Math.abs(deltaY) ? 'horizontal' : 'vertical';
            if (dragState.axis === 'vertical') {
                dragState.track.style.transition = '';
            }
        }
        if (dragState.axis === 'vertical') {
            return;
        }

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
            if (gallerySwipeResetTimer) { clearTimeout(gallerySwipeResetTimer); }
            gallerySwipeResetTimer = setTimeout(function () {
                gallerySwipeJustHappened = false;
                gallerySwipeResetTimer = null;
            }, 400);
        }
        dragState = null;
    }

    function onPointerCancel() {
        if (!dragState) {
            return;
        }
        dragState.track.style.transition = '';
        hotelGallerySetIndex(dragState.gallery, dragState.startIndex);
        dragState = null;
    }

    document.addEventListener('touchstart', onPointerDown, { passive: true });
    document.addEventListener('touchmove', onPointerMove, { passive: false });
    document.addEventListener('touchend', onPointerUp);
    document.addEventListener('touchcancel', onPointerCancel);
    document.addEventListener('mousedown', onPointerDown);
    document.addEventListener('mousemove', onPointerMove);
    document.addEventListener('mouseup', onPointerUp);
})();

document.addEventListener('click', function (e) {
    if (!gallerySwipeJustHappened) {
        return;
    }
    var list = e.target.closest && e.target.closest('#ajaxRegion .hotel-list.mobile-gallery');
    if (!list) {
        return;
    }
    e.preventDefault();
    e.stopPropagation();
}, true);

document.addEventListener('click', function (e) {
    var card = e.target.closest && e.target.closest('.hotel-card');
    if (!card) return;

    // Переход теперь делает настоящая ссылка поверх карточки (.hotel-card-link, см.
    // Landing.aspx.vb.HotelCardLink): window.open отсюда резал блокировщик всплывающих
    // окон во встроенных браузерах, переход уходил в текущую вкладку, и после редиректа
    // Яндекса в приложение "назад" приводил на пустую страницу Яндекса вместо выдачи.
    // Здесь остаётся только цель Метрики — открывает браузер сам, ничего не отменяем.
    // Цель зависит от партнёра выдачи: у Островка своя (см. partnerOutboundGoal
    // в footer.js).
    //
    // Кнопка «Наличие мест» (.btn-availability) — такая же настоящая ссылка, и ведёт туда
    // же. Раньше её тут не было, и клик по ней уходил ниже, в список «это не переход»
    // (там есть "a"), — цель не отправлялась вовсе. Подложка лежит под кнопкой
    // (z-index 2 в footer.css), поймать клик ей тоже нечем.
    var cardLink = e.target.closest('.hotel-card-link, .btn-availability');
    if (cardLink) {
        /* Ссылка-подложка ведёт либо к партнёру, либо на нашу страницу гостиницы — какую
           из двух поставил сервер, видно только по адресу. Различает их сам
           reachPartnerOutboundGoal: внутренние переходы он не считает (см. footer.js). */
        reachPartnerOutboundGoal({ place: 'card', link: cardLink, card: card });
        return;
    }

    // Мобильная галерея уже отменила переход по ссылке capture-обработчиком выше.
    // Для остальных карточек цель Метрики отправляем даже после свайпа: их настоящая
    // ссылка всё равно выполнит переход.
    if (gallerySwipeJustHappened) return;

    if (e.target.closest('.wishlist-heart, .hotel-gallery-arrow, .hotel-gallery-dot, .map-pin-btn, a, button')) return;

    // Карточки без ссылки-подложки — из карты и избранного (map-fullscreen-claude.js,
    // wishlist.js): там разметку строит скрипт, и клик по-прежнему обрабатывается здесь.
    var url = card.getAttribute('data-map-url');
    if (!url || url.charAt(0) === '#') return;

    reachPartnerOutboundGoal({ place: 'card', url: url, card: card });
    window.open(url, '_blank', 'noopener');
});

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

    var metroHidden = document.getElementById('metroSelect');
    if (metroHidden && metroHidden.value) {
        var metroBtn = document.querySelector('#metroModalList .location-modal-option[data-value="' + CSS.escape(metroHidden.value) + '"]');
        chips.push({
            text: 'Метро: ' + (metroBtn ? metroBtn.textContent.trim() : (metroHidden.getAttribute('data-label') || metroHidden.value)),
            onRemove: function () {
                metroHidden.value = '';
                buildActiveFilterChips();
                submitFilterForm(form);
            }
        });
    }

    var districtHidden = document.getElementById('districtSelect');
    if (districtHidden && districtHidden.value) {
        var districtBtn = document.querySelector('#districtModalList .location-modal-option[data-value="' + CSS.escape(districtHidden.value) + '"]');
        chips.push({
            text: 'Район: ' + (districtBtn ? districtBtn.textContent.trim() : (districtHidden.getAttribute('data-label') || districtHidden.value)),
            onRemove: function () {
                districtHidden.value = '';
                buildActiveFilterChips();
                submitFilterForm(form);
            }
        });
    }

    var beachHidden = document.getElementById('beachSelect');
    if (beachHidden && beachHidden.value) {
        var beachBtn = document.querySelector('#beachModalList .location-modal-option[data-value="' + CSS.escape(beachHidden.value) + '"]');
        chips.push({
            text: 'Пляж: ' + (beachBtn ? beachBtn.textContent.trim() : (beachHidden.getAttribute('data-label') || beachHidden.value)),
            onRemove: function () {
                beachHidden.value = '';
                buildActiveFilterChips();
                submitFilterForm(form);
            }
        });
    }

    var minHidden = document.getElementById('priceMinHidden');
    var maxHidden = document.getElementById('priceMaxHidden');
    if (minHidden && maxHidden && (minHidden.value || maxHidden.value)) {
        var minInput = document.getElementById('priceRangeMin');
        var maxInput = document.getElementById('priceRangeMax');
        // Знак валюты — тот же, которым подписан сам фильтр: страница кладёт его в
        // data-currency-sign (см. PriceFilterCurrencySymbol). Рубль остаётся запасным
        // вариантом: у страниц вне фида Островка валюта всегда рублёвая, а до этой правки
        // он стоял здесь жёстко — и чип у минской страницы писал "0 ₽ – 940 ₽" при ценах
        // в BYN.
        var priceGroup = document.querySelector('.price-range-group');
        var curSign = (priceGroup && priceGroup.getAttribute('data-currency-sign')) || '₽';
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

var CARD_VIEW_COOKIE_NAME = 'hotelCardView';
// Вид по умолчанию — список, в один столбец (решение владельца). Поэтому сравнение с
// 'grid', а не с 'list': нет cookie — значит вид не выбирали, и это список. То же самое
// написано вторым концом на сервере (IsListCardView в Landing.aspx.vb), и расходиться им
// нельзя: страница приехала бы одним видом, а эта функция тут же переключила бы её на
// другой — вёрстка прыгала бы у каждого, кто вида не выбирал.
function getSavedCardView() {
    var match = document.cookie.match(/(?:^|; )hotelCardView=([^;]*)/);
    return match && match[1] === 'grid' ? 'grid' : 'list';
}
function applyCardView(view) {
    var list = document.querySelector('#ajaxRegion .hotel-list');
    if (list) { list.classList.toggle('view-list', view === 'list'); }
    document.querySelectorAll('.card-view-btn').forEach(function (btn) {
        btn.classList.toggle('active', btn.getAttribute('data-view') === view);
    });
}
function setCardView(view) {
    document.cookie = CARD_VIEW_COOKIE_NAME + '=' + view + ';path=/;max-age=31536000;samesite=lax';
    applyCardView(view);
}
document.addEventListener('DOMContentLoaded', function () { applyCardView(getSavedCardView()); });

function updatePriceSliderVisuals(triggeredBy) {
    var minInput = document.getElementById('priceRangeMin');
    var maxInput = document.getElementById('priceRangeMax');
    var fill = document.getElementById('priceSliderFill');
    var fromDisplay = document.getElementById('priceFromDisplay');
    var toDisplay = document.getElementById('priceToDisplay');
    var minHidden = document.getElementById('priceMinHidden');
    var maxHidden = document.getElementById('priceMaxHidden');
    if (!minInput || !maxInput) { return null; }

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
    // диапазона поле пустое — граница не задана, ровно как в скрытых pricemin/pricemax
    // ниже. Поэтому же крестик её просто очищает: писать в поле "0" было бы враньём,
    // фильтр по цене при этом не применяется.
    // Поле, в котором сейчас набирают, не трогаем — иначе форматирование перебивало бы
    // ввод на каждом нажатии клавиши. Значение вернётся ему по blur.
    if (fromDisplay !== document.activeElement) {
        fromDisplay.value = minVal > min ? minVal.toLocaleString('ru-RU') : '';
    }
    if (toDisplay !== document.activeElement) {
        toDisplay.value = maxVal < max ? maxVal.toLocaleString('ru-RU') : '';
    }

    // Крестик показываем только там, где значение реально задано: на краю диапазона
    // сбрасывать нечего.
    var clearMin = document.querySelector('.price-box-clear[data-price-clear="min"]');
    var clearMax = document.querySelector('.price-box-clear[data-price-clear="max"]');
    if (clearMin) { clearMin.hidden = minVal <= min; }
    if (clearMax) { clearMax.hidden = maxVal >= max; }

    minHidden.value = minVal > min ? minVal : '';
    maxHidden.value = maxVal < max ? maxVal : '';

    return minInput;
}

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

function handlePriceSliderInput(e) {
    var el = e.target;
    if (el.id !== 'priceRangeMin' && el.id !== 'priceRangeMax') { return; }
    updatePriceSliderVisuals(el);
    buildActiveFilterChips();
    if (isMobileFiltersOpen()) {
        mobileFiltersDirty = true;
        return;
    }
    var form = el.closest && el.closest('form');
    if (form) {
        if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
        filterDebounceTimer = setTimeout(function () { submitFilterForm(form); }, 400);
    }
}

document.addEventListener('input', handlePriceSliderInput);

// ---- Ввод цены руками в поля над ползунком ----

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
    if (!target || !target.range) { return; }

    var min = parseInt(target.range.min, 10);
    var max = parseInt(target.range.max, 10);

    // Из набранного берём только цифры: поле показывает "30 000+ ₽", и пробелы с символом
    // валюты в нём остаются, пока идёт правка.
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
    var form = el.closest && el.closest('form');
    if (form) {
        if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
        // Пауза больше, чем у ползунка: набор числа с клавиатуры идёт медленнее, чем
        // перетаскивание, и на каждой цифре перезапрашивать выдачу незачем.
        filterDebounceTimer = setTimeout(function () { submitFilterForm(form); }, 700);
    }
}

document.addEventListener('input', handlePriceBoxInput);

// Крестик в поле — сброс этой границы к краю диапазона. Применяем сразу, без паузы:
// это разовое действие, а не набор текста.
document.addEventListener('click', function (e) {
    var btn = e.target.closest && e.target.closest('.price-box-clear');
    if (!btn) { return; }

    var isMin = btn.getAttribute('data-price-clear') === 'min';
    var range = document.getElementById(isMin ? 'priceRangeMin' : 'priceRangeMax');
    if (!range) { return; }

    range.value = isMin ? range.min : range.max;
    updatePriceSliderVisuals(null);
    buildActiveFilterChips();

    if (isMobileFiltersOpen()) {
        mobileFiltersDirty = true;
        return;
    }
    var form = btn.closest && btn.closest('form');
    if (form) {
        if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
        submitFilterForm(form);
    }
});

// По уходу из поля возвращаем ему форматированный вид (во время набора его не трогали).
document.addEventListener('blur', function (e) {
    if (priceBoxTargets(e.target)) { updatePriceSliderVisuals(null); }
}, true);

// Enter в поле цены — применить сразу, не дожидаясь паузы.
document.addEventListener('keydown', function (e) {
    if (e.key !== 'Enter' || !priceBoxTargets(e.target)) { return; }
    e.preventDefault();
    e.target.blur();
    if (isMobileFiltersOpen()) {
        mobileFiltersDirty = true;
        return;
    }
    var form = e.target.closest && e.target.closest('form');
    if (form) {
        if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
        submitFilterForm(form);
    }
});

document.addEventListener('DOMContentLoaded', function () { updatePriceSliderVisuals(null); buildActiveFilterChips(); });

document.addEventListener('change', function (e) {
    var el = e.target;
    var form = el.closest && el.closest('#ajaxRegion form');
    if (!form) { return; }
    if (el.tagName === 'SELECT' || el.type === 'checkbox' || el.type === 'radio') {
        if (el.type === 'checkbox' || el.tagName === 'SELECT') {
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
    if (el.tagName !== 'INPUT' || el.type !== 'text') { return; }
    var form = el.closest && el.closest('#ajaxRegion form');
    if (!form) { return; }
    if (isMobileFiltersOpen()) {
        mobileFiltersDirty = true;
        return;
    }
    if (filterDebounceTimer) { clearTimeout(filterDebounceTimer); }
    filterDebounceTimer = setTimeout(function () { submitFilterForm(form); }, 700);
});

/* Переносит состояние формы поиска из свежей версии страницы — форма живёт вне #ajaxRegion
   и сама не обновляется. Раньше здесь копировались только координаты, радиус и подпись
   места, и выбранное метро (скрытые поля с data-ya-location-filter) в форму не попадало
   вовсе: до выдачи выбор так и не доезжал. Вся работа — в yaSyncSearchForm (search-form.js),
   рядом с самой формой; там же переносятся и фильтры. */
function syncSearchFormLocation(doc) {
    if (typeof yaSyncSearchForm === 'function') {
        yaSyncSearchForm(doc);
    }
}

/* Модалки выбора места и поиска отеля лежат в конце документа, вне #ajaxRegion (так они не
   оказываются первым текстом страницы, см. комментарий в Landing.aspx). Значит, подмена
   региона их не трогает — а состояние в них серверное: data-selected-metro/district/beach,
   активная вкладка и подпись в шапке. Без переноса модал после ajax-перехода показывал бы
   прошлый выбор: loadMetroStations читает data-selected-metro заново на каждое открытие.

   Берём блок целиком, а не атрибут за атрибутом: так же он и обновлялся раньше, когда
   приходил вместе с регионом. Заодно модал приезжает закрытым — на это рассчитывает
   обработчик перехода по ссылке (closeAllPanels там для затемнения, а не для самих модалок).

   Блок может появиться или исчезнуть между страницами: у locationModal в разметке стоит
   условие по наличию станций/районов/пляжей. Поэтому три случая, а не один. */
function syncOutOfRegionBlocks(doc) {
    ['hotelModalBackdrop', 'hotelModal', 'locationModalBackdrop', 'locationModal'].forEach(function (id) {
        var fresh = doc.getElementById(id);
        var current = document.getElementById(id);

        if (fresh && current) {
            current.outerHTML = fresh.outerHTML;
        } else if (fresh && !current) {
            document.body.appendChild(document.importNode(fresh, true));
        } else if (!fresh && current) {
            current.remove();
        }
    });
}
var ajaxNavInProgress = false;

var ajaxPendingUrl = null;
var ajaxPendingPushState = true;

function buildSkeletonCards(count) {
    // Разметка повторяет настоящую карточку: .hotel-photo и .hotel-card-body — те же
    // классы, поэтому скелетон сам получает нужную раскладку (фото слева на десктопе,
    // сверху на мобильном) и ту же высоту. Раньше тут был плоский список блоков, и после
    // перехода карточек на горизонтальную раскладку строки скелетона вставали в ряд с
    // картинкой, а не под ней.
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
    startLandingLoading(region);
}

/* Блок ожидания в области выдачи: подпись, значок и полоска — те же, что у
   полноэкранного прелоадера поиска (yaPreloaderMessages и .ya-preloader-* в
   search-form.css), но над скелетоном списка, а не поверх всей страницы.
   Владелец попросил 17.12.2026: прелоадер — только в области загрузки гостиниц. */
var landingLoadingTimer = null;
var landingLoadingIndex = 0;

function landingLoadingMessages() {
    if (window.yaPreloaderMessages && window.yaPreloaderMessages.length) {
        return window.yaPreloaderMessages;
    }
    return [{ emoji: '🔍', text: 'Ищем отели…' }];
}

function landingLoadingAnimate(el) {
    if (!el) return;
    el.classList.remove('is-new');
    void el.offsetWidth;
    el.classList.add('is-new');
}

function landingLoadingShow(messages, index, animate) {
    var item = messages[index % messages.length] || {};
    var text = typeof item === 'string' ? item : (item.text || '');
    var emoji = typeof item === 'string' ? '' : (item.emoji || '');

    var textEl = document.getElementById('landingLiveLoadingMessage');
    var emojiEl = document.getElementById('landingLiveLoadingEmoji');
    var emojiBox = document.getElementById('landingLiveLoadingEmojiBox');

    if (textEl) {
        textEl.textContent = text;
        if (animate) landingLoadingAnimate(textEl);
    }

    if (emojiEl && emoji) {
        emojiEl.textContent = emoji;
        if (animate) landingLoadingAnimate(emojiBox);
    }
}

function ensureLandingLoading(region) {
    var list = region.querySelector('.hotel-list');
    if (!list) return null;

    var block = region.querySelector('.landing-loading');
    if (block) return block;

    block = document.createElement('div');
    block.className = 'landing-loading';
    block.id = 'landingLiveLoading';
    block.setAttribute('aria-live', 'polite');
    block.innerHTML =
        '<div class="ya-preloader-icon">' +
            '<span class="ya-preloader-emoji-box" id="landingLiveLoadingEmojiBox">' +
                '<span class="ya-preloader-emoji" id="landingLiveLoadingEmoji">🔍</span>' +
            '</span>' +
        '</div>' +
        '<div class="ya-preloader-text">' +
            '<span id="landingLiveLoadingMessage">Ищем отели…</span>' +
            '<span class="ya-preloader-hint">Цены и свободные номера проверяем прямо сейчас — иногда это пара секунд</span>' +
        '</div>' +
        '<div class="ya-preloader-bar" aria-hidden="true"><span></span></div>';

    list.parentNode.insertBefore(block, list);
    return block;
}

function startLandingLoading(region) {
    var block = ensureLandingLoading(region);
    if (!block) return;

    block.hidden = false;

    var messages = landingLoadingMessages();
    landingLoadingIndex = 0;
    landingLoadingShow(messages, 0, false);

    if (landingLoadingTimer) {
        window.clearInterval(landingLoadingTimer);
    }

    landingLoadingTimer = window.setInterval(function () {
        landingLoadingIndex = (landingLoadingIndex + 1) % messages.length;
        landingLoadingShow(messages, landingLoadingIndex, true);
    }, 1600);
}

function stopLandingLoading() {
    if (landingLoadingTimer) {
        window.clearInterval(landingLoadingTimer);
        landingLoadingTimer = null;
    }
}

// Следующая серверная страница дописывается к списку при приближении к его концу.
// «Показать ещё» остаётся ручным способом загрузить порцию, а номера страниц заменяют
// выдачу через ajaxNavigate. Без fetch кнопка остаётся обычной ссылкой.
// ENDLESS_BATCH соответствует PageSize в Landing.aspx.vb и нужен только для скелетонов.
var ENDLESS_BATCH = 10;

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

    // Ссылку убираем на время запроса: нажатие по ней во время дозагрузки увело бы
    // человека на вторую страницу, которую мы в этот же миг дописываем на эту.
    if (box) {
        box.classList.add('is-loading');
    }

    // Скелетоны — столько же, сколько приедет карточек: список не прыгнет, когда они
    // сменятся настоящими.
    list.insertAdjacentHTML('beforeend', buildSkeletonCards(ENDLESS_BATCH));

    // Заголовок обязателен: на странице с отложенным живым списком (Владикавказ)
    // сервер по этому заголовку отличает ajax-запрос и отдаёт список, а без него
    // отдал бы страницу-скелетон — дозагрузка ломалась и уводила на полную перезагрузку.
    fetch(endlessFetchUrl(url), { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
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

            // Ссылка «ещё» берётся из приехавшей страницы: в ней уже адрес следующей
            // порции. Нет её там — порция была последней.
            var freshBox = doc.querySelector('#ajaxRegion .hotel-more');

            if (box && box.parentNode) {
                if (freshBox) {
                    box.innerHTML = freshBox.innerHTML;
                } else {
                    box.parentNode.removeChild(box);
                    endlessStopped = true;
                }
            }

            var info = region.querySelector('.pager-info:not(.landing-page-status)');
            var freshInfo = doc.querySelector('#ajaxRegion .pager-info:not(.landing-page-status)');

            if (info && freshInfo) {
                info.innerHTML = freshInfo.innerHTML;
            }

            var pager = region.querySelector('.pager');
            var freshPager = doc.querySelector('#ajaxRegion .pager');

            if (pager && freshPager) {
                pager.innerHTML = freshPager.innerHTML;
            }

            var status = region.querySelector('.landing-page-status');
            var freshStatus = doc.querySelector('#ajaxRegion .landing-page-status');

            if (status && freshStatus) {
                status.innerHTML = freshStatus.innerHTML;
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

// Что сделать с дописанными карточками. Набор тот же, что ajaxNavigate делает после
// подмены выдачи, но только карточное: вид списка/плитки и ленивые фотографии. Сердечки
// избранного и кнопку «На карте» дописанным карточкам ставят сами wishlist.js и
// map-fullscreen-claude.js — они следят за разметкой (MutationObserver), и звать их
// отсюда не нужно.
function endlessAfterAppend() {
    applyCardView(getSavedCardView());
    hotelPhotoLazyInit();
}

// Адрес, по которому спрашивается следующая порция. На лендинге — тот же, что в ссылке
// «Показать ещё»: дописывать нечего. На выдаче /online этот же код дописывает ostrovok=1
// (см. ajaxFetchUrl там) — без признака ответ пришёл бы пустым скелетоном. Поэтому вызов
// есть в обоих местах, а отличие — ровно в одной строке.
function endlessFetchUrl(url) {
    return url;
}

// Выдачу подменили целиком (фильтры, сортировка, другое место) — счёт дозагрузки
// начинается заново: список другой, и прежние адреса к нему не относятся.
function resetEndlessList() {
    endlessSeen = {};
    endlessStopped = false;
    endlessBusy = false;
    initEndlessList();
}

function ajaxNavigate(url, pushState) {
    var region = document.getElementById('ajaxRegion');
    if (!region) {
        return;
    }
    if (ajaxNavInProgress) {
        ajaxPendingUrl = url;
        ajaxPendingPushState = pushState;
        return;
    }
    ajaxNavInProgress = true;
    region.classList.add('ajax-loading');
    showListSkeleton(region);

    fetch(url, { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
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

            var replaced = false;

            try {
                region.innerHTML = newRegion.innerHTML;
                replaced = true;

                syncSearchFormLocation(doc);
                syncOutOfRegionBlocks(doc);

                var newTitle = doc.querySelector('title');
                if (newTitle) {
                    document.title = newTitle.textContent;
                }

                // Описание в <meta> тоже берётся из новой страницы: в нём те же цифры выдачи
                // («найдено 50 гостиниц, цены от …»), а в отложенной загрузке на первом
                // ответе их ещё нет — они считаются по живому списку при ajax-запросе.
                var newDescription = doc.querySelector('meta[name="description"]');
                var currentDescription = document.querySelector('meta[name="description"]');
                if (newDescription && currentDescription) {
                    currentDescription.setAttribute('content', newDescription.getAttribute('content') || '');
                }

                updatePriceSliderVisuals(null);
                buildActiveFilterChips();
                applyCardView(getSavedCardView());
                hotelPhotoLazyInit();
                // true — за новым рассказом не ходим: это пагинация или смена фильтров, а
                // рассказ о месте от них не зависит.
                streetGuideInit(true);
                resetEndlessList();
            } catch (e) {
                // Разметка уже подменена — уходить на полную перезагрузку из-за сбоя
                // одной из функций инициализации нельзя: раньше это и происходило, и
                // адрес получал ?ajax=1 (см. catch ниже). Ошибку писал в консоль.
                if (window.console && console.error) {
                    console.error('ajaxNavigate: инициализация после подмены', e);
                }

                if (!replaced) {
                    throw e;
                }
            }

            if (pushState !== false) {
                history.pushState({ ajaxUrl: url }, '', url);
            }

            region.scrollIntoView({ behavior: 'smooth', block: 'start' });
        })
        .catch(function () {

            window.location.href = url;
        })
        .finally(function () {
            region.classList.remove('ajax-loading');
            ajaxNavInProgress = false;
            stopLandingLoading();

            if (ajaxPendingUrl) {
                var nextUrl = ajaxPendingUrl;
                var nextPushState = ajaxPendingPushState;
                ajaxPendingUrl = null;
                ajaxNavigate(nextUrl, nextPushState);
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
    // Ссылка помечена как обычный переход — например, карточка, ведущая на нашу страницу
    // гостиницы (HotelsFormat.OwnHotelCardLinkHtml). Подменять ею выдачу нельзя: на той
    // странице нет #ajaxRegion, и всё закончилось бы лишним запросом и списком, застрявшим
    // на скелетонах.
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

        /* Закрываем все панели: сортировка и фильтры внутри #ajaxRegion и после подмены
           приходят закрытыми, модалки места — через syncOutOfRegionBlocks, а затемнение
           (#modalBackdrop) лежит выше региона и осталось бы висеть — страница выглядела бы
           замершей. Заодно возвращается прокрутка body. */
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

window.addEventListener('popstate', function (e) {
    if (window.__hotelMapOverlayOpen || window.__hotelDrawerOpen || (e.state && e.state.hotelMapOpen)) return;
    ajaxNavigate(window.location.href, false);
});
