<%@ Control Language="VB" AutoEventWireup="true" CodeFile="Footer.ascx.vb" Inherits="SiteFooter" %>
<%@ Import Namespace="HotelsApp" %>

<div class="mobile-nav-bar" id="mobileNavBar">
    <a href="/" class="mobile-nav-logo">
        <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" />
    </a>
    <div class="mobile-nav-actions">
        <%-- Выбор валюты: кнопку включает страница (ShowCurrencyButton), сам список — в её
             модале. См. Footer.ascx.vb. --%>
        <% If ShowCurrencyButton Then %>
        <button type="button" class="header-currency-btn" onclick="openCurrencyModal()"
                aria-haspopup="dialog" aria-label="Валюта цен">
            <span class="header-currency-sign"><%= HotelsFormat.H(CurrencyButtonLabel) %></span>
            <span class="header-currency-chevron" aria-hidden="true">⌄</span>
        </button>
        <% End If %>

        <%-- ИИ-помощник. На телефоне шапки сайта не видно совсем (.site-header скрыта в
             site.css), и эта панель — единственное место, откуда к нему можно попасть
             с любой страницы. Только значок: рядом сердечко и бургер, подпись не влезет. --%>
        <a href="/chat" class="site-header-ai" aria-label="ИИ-помощник по подбору жилья">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"
                 stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
                <path d="M8.4 12.2 12 9.3l3.6 2.9" />
                <path d="M9.6 11.8v3.1h4.8v-3.1" />
            </svg>
        </a>

        <a href="/wishlist" class="site-header-wishlist" aria-label="Избранное">
            ♥
            <span class="wishlist-count"></span>
        </a>
        <%= ThemeToggle.MobileButtonHtml() %>
        <button type="button" class="mobile-nav-burger" onclick="toggleMobileNav()" aria-label="Меню" aria-expanded="false">
            ☰
        </button>
    </div>
</div>

<div id="mobileNavBackdrop" class="modal-backdrop" onclick="closeMobileNav()"></div>
<nav id="mobileNavDrawer" class="mobile-nav-drawer">
    <div class="mobile-nav-drawer-header">
        <span>Меню</span>
        <button type="button" class="btn-close-filters" onclick="closeMobileNav()" aria-label="Закрыть">×</button>
    </div>
    <div class="mobile-nav-drawer-links">
        <a href="/">Главная</a>
        <a href="/catalog">Каталог</a>
        <a href="/chat">ИИ-помощник</a>
        <a href="/wishlist">Избранное<span class="wishlist-count"></span></a>
        <a href="/help">Как искать гостиницу</a>
        <a href="/promocodes">Промокоды</a>
        <a href="/partners">Партнёры</a>
        <a href="/about">О нас</a>
        <a href="/contacts">Контакты</a>
        <a href="/privacy">Обработка персональных данных</a>
        <% If ShowAccountLink Then %>
        <a href="<%= AccountLinkUrl %>"><%= AccountLinkText %></a>
        <%-- Выход рядом с кабинетом — вошедшему. На телефоне это меню и есть всё меню
             сайта: настоящая шапка там скрыта, и другого места для выхода нет. --%>
        <% If AccountSignedIn Then %>
        <a href="/account?logout=1">Выйти</a>
        <% End If %>
        <% End If %>
    </div>
</nav>

<footer class="site-footer">
    <div class="site-footer-inner">
        <nav class="site-footer-nav">
            <a href="/">Главная</a>
            <a href="/catalog">Каталог</a>

            <a href="/chat">ИИ-помощник</a>
            <a href="/wishlist">Избранное<span class="wishlist-count"></span></a>
            <a href="/hotels-near-me">Отели рядом со мной</a>
            <a href="/help">Как искать гостиницу</a>
            <a href="/promocodes">Промокоды</a>
            <a href="/partners">Партнёры</a>
            <a href="/about">О нас</a>
            <a href="/contacts">Контакты</a>
            <%-- Политика обработки персональных данных. Ссылка на неё обязана быть видна с
                 любой страницы: страница /privacy была, а попасть на неё можно было только
                 набрав адрес руками. --%>
            <a href="/privacy">Обработка персональных данных</a>
            <%-- Учётная запись. Подпись и адрес зависят от того, вошёл человек или нет —
                 см. AccountLinkText в Footer.ascx.vb. Показывать ли ссылку вообще, решает
                 ShowAccountLink там же. --%>
            <% If ShowAccountLink Then %>
            <a href="<%= AccountLinkUrl %>"><%= AccountLinkText %></a>
            <% If AccountSignedIn Then %>
            <a href="/account?logout=1">Выйти</a>
            <% End If %>
            <% End If %>
        </nav>
        <p class="site-footer-copy">© <%= CurrentYear %> hotel24.ru. Все права защищены.</p>
        <%-- Строки с промокодом здесь больше нет — убрал владелец. Она стояла на всех
             страницах сайта и повторяла то, что теперь лежит на /promocodes, а ссылка на
             ту страницу стоит рядом, в этом же подвале и в меню.

             Сборщик условий HotelsFormat.PromoCodeTermsText после этого не зовёт никто, и
             стиль .site-footer-promo в footer.css тоже остался без разметки. Оба оставлены
             нарочно: строку могут вернуть, а удалять рабочий код ради чистоты — значит
             писать его заново, когда передумают. --%>
    </div>
</footer>

<!-- h24-drawer-ready-snippet:start -->
<%-- Выезжающая панель гостиницы. Ставится установщиком в Footer.ascx перед </footer>
     и правится только в файле drawer.snippet.html комплекта.

     Устройство панели — по образцу карточек объявлений: тёмная шапка с ценой,
     полоса фактов, свёрнутые подробности, полноширинная галерея с точками, текст
     и закреплённая нижняя полоса с действиями.

     Зачем панель. Карточка в выдаче и на лендинге — это одна ссылка на страницу
     гостиницы; человек, который ещё выбирает, уходил с выдачи целиком и терял
     найденное. Панель показывает то же самое, не покидая список.

     Чего она НЕ делает: не подменяет страницу гостиницы. Внизу есть кнопка
     «Открыть страницу отеля», ведущая по той же ссылке, что и раньше. Ссылка в
     карточке остаётся настоящей (<a>), поэтому роботы и переходы с зажатым
     Ctrl/средней кнопкой работают как прежде.

     Данные берутся из самой карточки в момент клика: сервер уже отрисовал название,
     звёзды, адрес, расстояние, удобства и цену. --%>
<script>
(function () {
    'use strict';

    if (window.h24DrawerReady) { return; }
    window.h24DrawerReady = true;

    var panel = null;
    var backdrop = null;
    var lastFocus = null;
    var currentCard = null;

    // Кнопки внутри карточки, которые НЕ должны открывать панель.
    //
    // .btn-availability («Наличие мест») здесь больше нет: владелец попросил, чтобы на
    // лендингах гостиниц Яндекса она открывала панель, а не уводила к партнёру. Кнопка
    // лежит внутри .hotel-card, поэтому её ловит тот же обработчик, что и клик по карточке;
    // у карточек без data-hotel-id он выходит раньше и не отменяет переход — там кнопка
    // по-прежнему обычная ссылка.
    var skipSelector = '.wishlist-heart, .map-pin-btn, .hotel-gallery-arrow, .hotel-gallery-dot, .hotel-gallery-dots, .h24-drawer, .h24-drawer-backdrop';

    var icons = {
        bed: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 11h18"/><path d="M4 11V7.5A1.5 1.5 0 0 1 5.5 6H10v5"/><path d="M4 11v7"/><path d="M20 11v7"/></svg>',
        star: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m12 3.5 2.6 5.3 5.9.9-4.3 4.1 1 5.8-5.2-2.7-5.2 2.7 1-5.8L3.5 9.7l5.9-.9z"/></svg>',
        pin: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 21s6.5-5.9 6.5-10.5a6.5 6.5 0 1 0-13 0C5.5 15.1 12 21 12 21z"/><circle cx="12" cy="10.3" r="2.4"/></svg>',
        map: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9 4.5-6 2.2v13l6-2.2 6 2.2 6-2.2v-13l-6 2.2z"/><path d="M9 4.5v13M15 6.7v13"/></svg>'
    };

    function make(tag, className) {
        var node = document.createElement(tag);
        if (className) { node.className = className; }
        return node;
    }

    function plainText(node) {
        if (!node) { return ''; }
        return String(node.textContent || '').replace(/\s+/g, ' ').trim();
    }

    // Кэш полных наборов фотографий по hotel_id: повторный клик по той же карточке не
    // должен снова ходить в партнёрский API.
    var imageCache = {};

    // Карточки гостиниц из того же ответа: адрес, звёзды, рейтинг с числом отзывов, время
    // заезда и выезда, удобства по группам, что рядом. Отдельно от адресов фото: приходят
    // одним ответом, но нужны в разных местах панели.
    var hotelCache = {};

    // Номера с тарифами из /hotels/hotel/offers: rooms[] → offers[]. Кэш на страницу:
    // повторный клик по той же карточке не ходит к партнёру второй раз.
    var roomsCache = {};
    // Окна и сутки, по которым пустой ответ уже переспросили: второй раз не повторяем,
    // иначе на действительно пустой гостинице панель будет спрашивать бесконечно.
    var roomsRetried = {};

    // Выбранное окно дат для гостиницы (0 = сегодня→завтра) и минимальные цены по окнам —
    // для полосы «Цены на соседние даты».
    var windowIndex = {};
    var priceCache = {};
    var priceNights = {};
    // Просили ещё окон, пока очередь была занята — доберём после текущей партии.
    var ratesMore = {};

    // Очередь цен: одна на гостиницу. Без этого каждое переоткрытие панели запускало
    // вторую очередь по тем же окнам, и запросы копились.
    var priceQueue = {};

    // Даты, которые выбрал пользователь (для плашки «Ваши даты»), и признак того, что
    // номера показаны на другие даты, потому что на выбранные мест нет.
    // Якорь полосы «Цены на соседние даты»: дата, которая стоит в её первой карточке.
    // Нужен, чтобы номер окна всегда означал ОДНИ И ТЕ ЖЕ сутки. Раньше окно считалось
    // от даты заезда, и тап по карточке сдвигал всю нумерацию — цены уезжали на соседние
    // даты и появлялось «Нет номеров» там, где цена только что была.
    var stripAnchor = {};

    // Флаг «после выбора в календаре выбранный диапазон стоит первой карточкой»:
    // владелец просил, чтобы после закрытия календаря шкала начиналась с его дат, а не
    // с трёх соседних окон слева.
    var stripFirst = {};

    // Горизонтальная прокрутка полосы: панель пересобирается на каждый тап, и без
    // запоминания полоса отматывалась в начало — карточки «сдвигались».
    var stripScroll = {};

    function anchorOf(hotelId) {
        var anchor = stripAnchor[hotelId];
        if (anchor) { return anchor; }

        anchor = searchOf(hotelId).start;
        stripAnchor[hotelId] = anchor;
        return anchor;
    }

    var userWindow = {};
    var fallbackNote = {};
    var fallbackDone = {};

    function userWindowOf(hotelId) {
        var stored = userWindow[hotelId];
        return typeof stored === 'number' ? stored : 0;
    }

    // Идентификатор гостиницы у партнёра. Отдельного атрибута в разметке нет, зато он есть
    // в адресе карты (MapCardUrl строит /hotel/{id}?…) и в ссылке на страницу отеля.
    // Не нашли — значит ссылки ведут к партнёру, и панель обойдётся фотографиями карточки.
    function hotelIdOf(card) {
        // 1. Явный атрибут карточки. Он есть в разметке (data-hotel-id) и не зависит от
        //    того, куда ведёт ссылка: в части городов сайт строит свою страницу отеля
        //    (/hotel/{id}), в остальных — ведёт к партнёру (UsesOwnHotelPageLinks), и из
        //    такой ссылки идентификатор не достаётся вовсе.
        var explicit = card.getAttribute('data-hotel-id') || '';
        if (explicit) { return explicit.replace(/\s+/g, ''); }

        // 2. Резерв: адрес карты и ссылка на карточку — MapCardUrl строит «/hotel/{id}?...».
        var sources = [card.getAttribute('data-map-url') || ''];
        var link = card.querySelector('.hotel-card-link');
        if (link) { sources.push(link.getAttribute('href') || ''); }

        for (var i = 0; i < sources.length; i++) {
            var byPath = sources[i].match(/\/hotel\/([A-Za-z0-9_\-]+)/);
            if (byPath) { return byPath[1]; }

            // 3. У партнёрских ссылок идентификатор иногда идёт параметром.
            var byQuery = sources[i].match(/[?&](?:hotel_id|hotelId)=([A-Za-z0-9_\-]+)/);
            if (byQuery) { return byQuery[1]; }
        }

        return '';
    }

    // На компьютере лента в панели занимает полэкрана, но не 4K-монитор целиком:
    // полноразмерные кадры (XXL/orig) — это лишние мегабайты и память декодирования.
    // Подменяем сегмент размера на /L. Адреса без сегмента размера не трогаем.
    function isDesktopWidth() {
        try { return window.matchMedia('(min-width: 900px)').matches; } catch (e) { return true; }
    }

    // Телефон — всё, что уже 900 px: там панель занимает экран целиком, и до вкладки
    // «Карта» человеку приходится идти вниз через всю карточку (см. карту в «Расположении»).
    function isMobileView() {
        try { return window.matchMedia('(max-width: 899px)').matches; } catch (e) { return false; }
    }

    function gallerySizeUrl(url) {
        if (!isDesktopWidth()) { return url; }

        var clean = String(url || '');
        var cut = clean.lastIndexOf('/');
        if (cut <= 0) { return url; }

        var lastSegment = clean.substring(cut + 1);
        if (!/^(xxxs|xxs|xs|s|m|l|xl|xxl|xxxl|orig)$/i.test(lastSegment)) { return url; }

        return clean.substring(0, cut) + '/L';
    }

    // Полный набор фотографий — отдельным запросом к своей ручке. Она ходит в партнёрский
    // API сама, поэтому OAuth-токен остаётся на сервере и в браузер не попадает.
    function loadImages(card) {
        var id = hotelIdOf(card);
        if (!id || imageCache[id] !== undefined) { return; }

        // null — «запрос уже идёт»: иначе повторный клик по карточке отправил бы второй.
        imageCache[id] = null;

        try {
            fetch('/hotelimages.ashx?hotel_id=' + encodeURIComponent(id), { credentials: 'same-origin' })
                .then(function (response) { return response.ok ? response.json() : null; })
                .then(function (data) {
                    if (!data) { return; }

                    var gotSomething = false;
                    if (data.hotel) { hotelCache[id] = data.hotel; gotSomething = true; }
                    if (data.urls && data.urls.length) {
                        // Первый кадр списка партнёра — тот же снимок, что уже показан из
                        // карточки, только под другим адресом (другой размер и даже другой
                        // путь у avatars.mds.yandex.net). Склеивали — и в ленте появлялись
                        // два одинаковых кадра подряд. Поэтому список берём со второго.
                        var fromCard = cardPhotoUrls(card);
                        var fromApi = data.urls;
                        if (fromCard.length && fromApi.length > 1) { fromApi = fromApi.slice(1); }

                        imageCache[id] = mergePhotos(fromCard, fromApi);
                        gotSomething = true;
                    }
                    if (!gotSomething) { return; }

                    // Панель открыта на этой же карточке — перерисовываем: фотографий стало
                    // больше, а адрес и удобства теперь из API. Если ответ пришёл во время
                    // выезда панели, откладываем перерисовку до конца анимации: иначе
                    // раскладка пересчитывается в каждом кадре и карточка «разъезжается».
                    if (currentCard === card && panel && panel.classList.contains('is-open')) {
                        afterDrawerSlide(function () {
                            if (currentCard === card) { open(card); }
                        });
                    }
                })
                .catch(function () { });
        } catch (e) { }
    }

    // Деньги из партнёрского JSON: { value: "45000.00", currency: "RUB" }.
    function formatMoney(node) {
        if (!node || !node.value) { return ''; }
        var amount = Number(node.value);
        if (isNaN(amount)) { return ''; }
        var text = amount.toLocaleString('ru-RU', { maximumFractionDigits: 0 });
        if (node.currency === 'RUB') { return text + ' ₽'; }
        return text + ' ' + (node.currency || '');
    }

    function isoDay(offsetDays) {
        var day = new Date();
        day.setDate(day.getDate() + offsetDays);
        var month = String(day.getMonth() + 1);
        if (month.length < 2) { month = '0' + month; }
        var date = String(day.getDate());
        if (date.length < 2) { date = '0' + date; }
        return day.getFullYear() + '-' + month + '-' + date;
    }

    // Запрос с таймаутом. Без него подвисший ответ партнёра держит соединения браузера,
    // и страница выглядит заклинившей: очередь цен идёт по одному запросу и ждала бы
    // каждый сколько угодно. Таймаут обрывает ожидание, и очередь идёт дальше.
    // Статус из ошибки getJson: 429 — «слишком часто», всё прочее — сбой.
    function errorStatus(error) {
        return (error && typeof error.status === 'number') ? error.status : 0;
    }

    function getJson(url, timeoutMs) {
        var limit = timeoutMs || 12000;

        var controller = (typeof AbortController === 'function') ? new AbortController() : null;
        var timer = setTimeout(function () {
            if (controller) { controller.abort(); }
        }, limit);

        var options = { credentials: 'same-origin' };
        if (controller) { options.signal = controller.signal; }

        return fetch(url, options)
            .then(function (response) {
                clearTimeout(timer);

                if (response.ok) { return response.json(); }

                // Не-2xx — это ошибка, а не «данных нет». Статус несём в самой ошибке: по
                // нему вызывающий отличает отказ по частоте (429) от пустого ответа —
                // 429 значит «спроси позже», а не «мест нет».
                var failure = new Error('http_' + response.status);
                failure.status = response.status;
                throw failure;
            })
            .catch(function (error) {
                clearTimeout(timer);
                throw error;
            });
    }

    // POST формой с JSON-ответом. Нужен там, где данные не влезают в адрес: IIS режет
    // строку запроса длиннее 2048 символов и отвечает 404 на всю ручку (так и вышло с
    // /hotelabout.ashx — факты о гостинице в %-кодировке давали 2–5 КБ).
    function postJson(url, body, timeoutMs) {
        var limit = timeoutMs || 12000;

        var controller = (typeof AbortController === 'function') ? new AbortController() : null;
        var timer = setTimeout(function () {
            if (controller) { controller.abort(); }
        }, limit);

        var options = {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8' },
            body: body
        };
        if (controller) { options.signal = controller.signal; }

        return fetch(url, options)
            .then(function (response) {
                clearTimeout(timer);

                if (response.ok) { return response.json(); }

                var failure = new Error('http_' + response.status);
                failure.status = response.status;
                throw failure;
            })
            .catch(function (error) {
                clearTimeout(timer);
                throw error;
            });
    }

    // Идентификатор первого предложения в ответе. Структура ответа партнёра в документации
    // не зафиксирована, поэтому ищем терпимо: объект со строковым id и признаками предложения.
    // Фото номера. Партнёр отдаёт их так же, как фото отеля: шаблон с подстановкой размера
    // (…/%s) и рядом список размеров. Для превью берём L (около 300 px), иначе M, иначе
    // самый крупный — тянуть XXL в полоску 100 px незачем.
    function pickTemplateSize(image) {
        var sizes = (image && image.sizes) || [];
        var best = '';
        var bestWidth = -1;

        for (var i = 0; i < sizes.length; i++) {
            var size = sizes[i] || {};
            var name = size.size || '';
            if (name === 'L') { return 'L'; }
            if (name === 'M' && best !== 'M') { best = 'M'; }

            var width = Number(size.width) || 0;
            if (width > bestWidth) { bestWidth = width; best = best ? best : name; }
        }

        return best || 'L';
    }

    // Удобства номера из ответа партнёра: amenities.groups[].amenities[] = { id, name,
    // is_important }. Одинаковые удобства встречаются в двух группах («Главное» и
    // «Электроника»), поэтому склеиваем по id. Важные — вперёд: с них начинают читать.
    //
    // Площадь приходит тем же списком строкой «Площадь номера кв.м.: 37», но она уже
    // стоит строкой под названием — второй раз не показываем.
    function roomFeatureNames(room) {
        var groups = (room && room.amenities && room.amenities.groups) || [];
        var seen = {};
        var important = [];
        var rest = [];

        for (var g = 0; g < groups.length; g++) {
            var list = (groups[g] && groups[g].amenities) || [];

            for (var a = 0; a < list.length; a++) {
                var item = list[a] || {};
                if (!item.name) { continue; }

                var key = String(item.id || item.name).toLowerCase();
                if (key.indexOf('room-size-square-meters') === 0) { continue; }
                if (seen[key]) { continue; }

                seen[key] = true;
                if (item.is_important) { important.push(item.name); } else { rest.push(item.name); }
            }
        }

        return important.concat(rest);
    }

    // Плашки удобств номера. Видимых — шесть, остальные за кнопкой «Ещё N»: иначе блок
    // удобств в каждом номере растягивал панель на пол-экрана.
    function buildRoomFeatures(names) {
        var VISIBLE = 6;
        var box = make('div', 'h24d-room-feats');

        var chips = make('div', 'h24d-room-chips');
        box.appendChild(chips);

        for (var i = 0; i < names.length; i++) {
            // Плашки за пределами шести скрываются КЛАССОМ, а не атрибутом hidden:
            // у .h24d-room-chip задан display, и он перебивал встроенное правило
            // [hidden] { display: none } — атрибут ничего не скрывал, кнопка «Ещё»
            // визуально ничего не меняла.
            var chip = make('span', 'h24d-room-chip' + (i >= VISIBLE ? ' is-extra' : ''));
            chip.textContent = names[i];
            chips.appendChild(chip);
        }

        if (names.length <= VISIBLE) { return box; }

        var extra = names.length - VISIBLE;

        var more = make('button', 'h24d-room-chip is-more');
        more.type = 'button';
        more.textContent = 'Ещё ' + extra;

        more.addEventListener('click', function () {
            var open = box.className.indexOf('is-open') < 0;
            box.className = open ? 'h24d-room-feats is-open' : 'h24d-room-feats';
            more.textContent = open ? 'Свернуть' : 'Ещё ' + extra;
        });

        chips.appendChild(more);
        return box;
    }

    // Размер кровати для подписи в скобках: партнёр присылает код (bed_type), а человеку
    // нужны привычные слова. Нет в таблице — скобок не будет, название и так понятное.
    var BED_SIZE_HINTS = {
        'king_size_bed': 'king-size',
        'king_bed': 'king-size',
        'queen_size_bed': 'queen-size',
        'queen_bed': 'queen-size',
        'double_bed': 'double',
        'twin_bed': 'twin'
    };

    // Сколько спальных мест даёт одна кровать такого типа.
    function bedPlaces(bedItem) {
        var type = String((bedItem && bedItem.bed_type) || '').toLowerCase();

        if (type.indexOf('king') >= 0 || type.indexOf('queen') >= 0 ||
            type.indexOf('double') >= 0) {
            return 2;
        }

        return 1;
    }

    // «1 двуспальная кровать (king-size)» — как на карточке у партнёра. Пары одного типа
    // складываем: две односпальные — «2 односпальные кровати», а не «1 ×» дважды.
    function roomBedsText(room) {
        var groups = (room && room.bed_groups) || [];
        var parts = [];
        var places = 0;

        for (var g = 0; g < groups.length; g++) {
            var config = (groups[g] && groups[g].configuration) || [];

            for (var i = 0; i < config.length; i++) {
                var bed = config[i] || {};
                var name = bed.name_initial_form || bed.name_inflected_form || bed.bed_type;
                if (!name) { continue; }

                var quantity = Number(bed.quantity) || 1;
                if (quantity < 1) { continue; }

                places += quantity * bedPlaces(bed);

                // Для нескольких кроватей берём форму во множественном числе, если она есть.
                var word = quantity > 1
                    ? (bed.name_inflected_form || name)
                    : name;

                var hint = BED_SIZE_HINTS[String(bed.bed_type || '').toLowerCase()];
                parts.push(quantity + ' ' + word + (hint ? ' (' + hint + ')' : ''));
            }
        }

        room.__places = places;
        return parts.join(' · ');
    }

    // «для 2 гостей» — сколько человек принимает номер этого тарифа. Падеж считается:
    // «для 1 гостя», но «для 2 гостей» и «для 21 гостя» (11–14 — исключение, там гостей).
    function guestsForText(count) {
        var number = Number(count) || 0;
        if (number < 1) { return ''; }

        var tail = number % 100;
        var one = (number % 10 === 1) && (tail < 11 || tail > 14);

        return 'для ' + number + ' ' + (one ? 'гостя' : 'гостей');
    }

    // «Всего в номере: 2 основных места» — считаем по кроватям, отдельного поля нет.
    function roomCapacityText(room) {
        var places = Number(room && room.__places) || 0;
        if (places < 1) { return ''; }

        var tail = places === 1
            ? 'основное место'
            : (places < 5 ? 'основных места' : 'основных мест');

        return 'Всего в номере: ' + places + ' ' + tail;
    }

    // Описание номера: три строки, дальше — «Показать полностью». Длинный текст в каждом
    // номере отодвигал тарифы вниз, а они и есть главное в карточке.
    function buildRoomDescription(text) {
        var LIMIT = 180;

        var box = make('div', 'h24d-room-desc');

        var body = make('span', 'h24d-room-desc-text');
        body.textContent = text;
        box.appendChild(body);

        if (text.length <= LIMIT) { return box; }

        var toggle = make('button', 'h24d-room-desc-more');
        toggle.type = 'button';
        toggle.textContent = 'Показать полностью';

        var open = false;
        toggle.addEventListener('click', function () {
            open = !open;
            box.className = open ? 'h24d-room-desc is-open' : 'h24d-room-desc';
            toggle.textContent = open ? 'Свернуть' : 'Показать полностью';
        });

        box.appendChild(toggle);
        return box;
    }

    function roomPhotoUrls(room) {
        var out = [];
        var images = (room && room.images) || [];

        for (var i = 0; i < images.length && out.length < 8; i++) {
            var template = images[i] && images[i].url_template;
            if (!template || template.indexOf('%s') < 0) { continue; }
            out.push(template.replace('%s', pickTemplateSize(images[i])));
        }

        return out;
    }

    // Как начать фразу про отсутствие мест. Формулировка одна на все случаи: панель
    // всегда показывает конкретные сутки, и «на сегодня» было неверно, как только
    // человек выбирал свои даты.
    function noRoomsLead(hotelId) {
        return 'На указанные даты мест нет';
    }

    // Пояснение над номерами, когда они показаны не на выбранные даты. Живёт отдельной
    // функцией, потому что блок номеров собирается в двух местах: при открытии панели
    // и при точечном обновлении, когда ответ пришёл.
    function withFallbackNote(block, card) {
        if (!block) { return block; }

        var id = hotelIdOf(card);
        if (!fallbackNote[id]) { return block; }

        var line = make('p', 'h24d-rooms-note');
        line.textContent = noRoomsLead(id) + ' — показываем номера на ' +
            windowRangeLabel(activeWindow(id), searchOf(id).start, nightCountOf(id)) +
            '. Возможно, подойдёт соседняя дата.';
        block.insertBefore(line, block.firstChild);

        return block;
    }

    // Мест нет ни на выбранные даты, ни на соседние: вместо пустого места — спокойное
    // пояснение, что делать дальше. Пустой блок выглядел как поломка.
    function buildRoomsEmpty(card) {
        var id = hotelIdOf(card);

        var block = make('section', 'h24d-rooms h24d-rooms--empty');

        var title = make('h3', 'h24d-rooms-title');
        title.textContent = 'Номера и цены';
        block.appendChild(title);

        var line = make('p', 'h24d-rooms-empty-note');
        line.textContent = noRoomsLead(id) +
            '. Загляните на соседние даты — иногда свободные номера появляются ближе к заезду.';
        block.appendChild(line);

        return block;
    }

    // Точечное обновление блока номеров: заменяем только его, не трогая остальную панель.
    // Полная перерисовка на телефоне сбрасывала прокрутку и пересоздавала все <img> ленты.
    function refreshRooms(card) {
        if (!panel || currentCard !== card) { return; }

        var id = hotelIdOf(card);
        var fresh = withFallbackNote(
            buildRooms(roomsCache[id], card.querySelector('.hotel-card-link'), card), card);

        // Номеров нет вовсе — показываем спокойное пояснение вместо пустоты.
        if (!fresh && Array.isArray(roomsCache[id]) && !roomsCache[id].length) {
            fresh = buildRoomsEmpty(card);
        }

        var existing = panel.querySelector('.h24d-rooms');

        if (existing) {
            if (fresh) {
                existing.parentNode.replaceChild(fresh, existing);
            } else {
                existing.parentNode.removeChild(existing);
            }
            return;
        }

        if (!fresh) { return; }

        var foot = panel.querySelector('.h24d-foot');
        if (foot && foot.parentNode === panel) {
            panel.insertBefore(fresh, foot);
        } else {
            panel.appendChild(fresh);
        }

        // Номера только что появились — если цены соседних дат уже загружены, динамика
        // добавляется сразу, а не ждёт следующего ответа партнёра.
        updateRoomTrends(hotelIdOf(card));
    }

    // ---- Перерисовки только после выезда ------------------------------------
    // Панель выезжает 260 мс. Если в это время пересобрать её содержимое (а фото, номера,
    // цены и удобства приходят как раз в первые двести миллисекунд), каждый кадр анимации
    // сопровождается пересчётом раскладки — снаружи это выглядит, будто карточка разъезжается.
    // Поэтому тяжёлые обновления откладываем до конца выезда.
    var drawerOpenedAt = 0;
    var DRAWER_SLIDE_MS = 300;

    function afterDrawerSlide(callback) {
        var elapsed = Date.now() - drawerOpenedAt;
        if (elapsed >= DRAWER_SLIDE_MS) { callback(); return; }

        window.setTimeout(callback, DRAWER_SLIDE_MS - elapsed);
    }

    // ---- Просмотр в Метрике при выезде карточки ----------------------------
    // Карточка — не новая страница: адрес по решению владельца не меняется, и без
    // отдельного просмотра Метрика не видела бы её вовсе. Глубина просмотра при этом не
    // растёт, а поведенческий фактор по лендингам стоит на месте.
    //
    // Поэтому на каждое открытие отправляем hit: адрес тот же, название берём из
    // document.title. Один hit на открытие — open() вызывается ещё и на каждую догрузку
    // данных (фото, номера, цены), и без этой проверки за один клик набегали бы десятки
    // просмотров. Сбрасывается при закрытии: следующее открытие снова даёт просмотр.
    var drawerHitSent = false;

    function trackDrawerHit() {
        if (drawerHitSent) { return; }
        drawerHitSent = true;

        // Своя запись открытия карточки — в dbo.PartnerClicks (place = card_open) через
        // Hit.ashx. Нужна потому, что из Метрики эти цифры наружу не забрать: её API
        // требует отдельный токен, которого у сайта нет, — а /stat строит по этой таблице
        // график «Кликавшие по часам». Отправка не должна задерживать открытие: sendBeacon
        // уходит фоном, ошибка сети ничего не ломает.
        try {
            var hotelName = currentCard ? plainText(currentCard.querySelector('.hotel-name')) : '';
            var body = 'u=' + encodeURIComponent(location.href) + '&pl=card_open';

            if (hotelName) { body += '&h=' + encodeURIComponent(hotelName); }

            if (navigator.sendBeacon) {
                navigator.sendBeacon('/hit.ashx',
                    new Blob([body], { type: 'application/x-www-form-urlencoded' }));
            } else {
                var request = new XMLHttpRequest();
                request.open('POST', '/hit.ashx', true);
                request.setRequestHeader('Content-Type', 'application/x-www-form-urlencoded');
                request.send(body);
            }
        } catch (e) { }

        if (typeof ym !== 'function') { return; }

        try {
            ym(9288445, 'hit', location.href, { title: document.title });
        } catch (e) { }
    }

    // ---- Просмотрщик фото на весь экран ------------------------------------
    // Клик по «развернуть» (и по превью номера) открывает кадр поверх страницы: название
    // сверху, две кнопки справа, стрелки по бокам, точки внизу. Esc или клик по подложке —
    // закрыть. Создаётся один раз и переиспользуется.
    var viewer = null;
    var viewerUrls = [];
    var viewerIndex = 0;
    var viewerTitle = '';

    function buildViewer() {
        if (viewer) { return viewer; }

        viewer = document.createElement('div');
        viewer.className = 'h24d-viewer';
        viewer.setAttribute('role', 'dialog');
        viewer.setAttribute('aria-modal', 'true');
        viewer.setAttribute('aria-label', 'Просмотр фотографий');
        viewer.innerHTML =
            '<div class="h24d-viewer-bar">' +
                '<span class="h24d-viewer-count"></span>' +
                '<span class="h24d-viewer-title"></span>' +
                // Вместо масштаба и полноэкранного режима — просто закрыть: это единственное,
                // что нужно от шапки просмотрщика.
                '<button type="button" class="h24d-viewer-close" aria-label="Закрыть">' +
                    '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18"/></svg>' +
                '</button>' +
            '</div>' +
            '<button type="button" class="h24d-viewer-arrow is-prev" aria-label="Предыдущее фото">' +
                '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m14.5 5.5-7 6.5 7 6.5"/></svg>' +
            '</button>' +
            '<div class="h24d-viewer-stage">' +
                // Два слоя: текущий кадр и соседний. Пока тянем, оба едут вместе — соседний
                // подтягивается с той стороны, откуда идёт жест, как в настоящей карусели.
                '<img class="h24d-viewer-photo" alt="">' +
                '<img class="h24d-viewer-photo is-peek" alt="" aria-hidden="true">' +
            '</div>' +
            '<button type="button" class="h24d-viewer-arrow is-next" aria-label="Следующее фото">' +
                '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9.5 5.5 7 6.5-7 6.5"/></svg>' +
            '</button>' +
            // Полоса миниатюр внизу, как у партнёра: по ней видно, сколько кадров и где ты.
            '<div class="h24d-viewer-thumbs"></div>' +
            '<div class="h24d-viewer-dots" hidden></div>';

        // Свайп по кадру: влево — следующий, вправо — предыдущий.
        //
        // На Pointer Events, а не на touch-событиях: они приходят и от пальца, и от мыши,
        // то есть жест проверяется обычным перетаскиванием без телефона. Одна ветка кода
        // вместо двух, и она же работает в эмуляции мобильного в DevTools.
        //
        // Жест засчитывается, если движение явно горизонтальное и длиннее 30 px: иначе
        // попытка прокрутить кадр вверх-вниз листала бы фотографии.
        var swipeFromX = 0;
        var swipeFromY = 0;
        var swipeId = null;
        var swipeAt = 0;

        var isSwipeBlocker = function (node) {
            if (!node || !node.closest) { return false; }

            // Кнопки и полоса миниатюр живут своей жизнью: по ним свайпать не надо.
            return !!(node.closest('.h24d-viewer-thumbs') ||
                      node.closest('.h24d-viewer-close') ||
                      node.closest('.h24d-viewer-arrow') ||
                      node.closest('.h24d-viewer-bar'));
        };

        // Карусель на двух слоях: текущий кадр и соседний. Пока тянем, оба едут вместе —
        // соседний подтягивается с той стороны, откуда идёт жест. Раньше слой был один,
        // за кадром оставался чёрный фон, и «другая фотография» не подтягивалась.
        var photoOf = function () { return viewer.querySelector('.h24d-viewer-photo:not(.is-peek)'); };
        var nextPhotoOf = function () { return viewer.querySelector('.h24d-viewer-photo.is-peek'); };

        var stageWidth = function () {
            var stage = viewer.querySelector('.h24d-viewer-stage');
            return stage ? stage.clientWidth : 360;
        };

        // Сосед по кругу: листаем так же, как стрелками.
        var neighbourUrl = function (dir) {
            if (viewerUrls.length < 2) { return ''; }
            var index = (viewerIndex + dir + viewerUrls.length) % viewerUrls.length;
            return viewerUrls[index] || '';
        };

        // Кладём соседний кадр за краем сцены, чтобы он въехал при жесте.
        var placeNeighbour = function (dir) {
            var next = nextPhotoOf();
            if (!next) { return; }

            var url = neighbourUrl(dir);
            var width = stageWidth();

            if (url) {
                if (next.getAttribute('src') !== url) { next.src = url; }
                next.style.visibility = 'visible';
            } else {
                next.removeAttribute('src');
                next.style.visibility = 'hidden';
            }

            next.style.transition = 'none';
            next.style.transform = 'translateX(' + (dir > 0 ? width : -width) + 'px)';
        };

        var shiftLayers = function (shift, dir, animate) {
            var photo = photoOf();
            var next = nextPhotoOf();
            var easing = animate ? 'transform .2s ease' : 'none';

            if (photo) {
                photo.style.transition = easing;
                photo.style.transform = 'translateX(' + shift + 'px)';
            }

            if (next) {
                next.style.transition = easing;
                next.style.transform = 'translateX(' + ((dir > 0 ? stageWidth() : -stageWidth()) + shift) + 'px)';
            }
        };

        var swipeDir = 0;

        viewer.addEventListener('pointerdown', function (event) {
            if (event.pointerType === 'mouse' && event.button !== 0) { return; }
            if (isSwipeBlocker(event.target)) { return; }

            swipeFromX = event.clientX;
            swipeFromY = event.clientY;
            swipeId = event.pointerId;
            swipeDir = 0;
        });

        viewer.addEventListener('pointermove', function (event) {
            if (swipeId === null || event.pointerId !== swipeId) { return; }

            var dx = event.clientX - swipeFromX;
            var dy = event.clientY - swipeFromY;

            // Вертикальное движение — не наше: пусть страница решает сама.
            if (Math.abs(dx) < Math.abs(dy)) { return; }

            var dir = dx < 0 ? 1 : -1;

            // Направление сменилось — соседний слой переставляем на другую сторону.
            if (dir !== swipeDir) {
                swipeDir = dir;
                placeNeighbour(dir);
            }

            shiftLayers(dx, dir, false);
        });

        viewer.addEventListener('pointerup', function (event) {
            if (swipeId === null || event.pointerId !== swipeId) { return; }

            swipeId = null;

            var dx = event.clientX - swipeFromX;
            var dy = event.clientY - swipeFromY;

            var dir = dx < 0 ? 1 : -1;
            var width = stageWidth();

            // Мах не случился — оба слоя плавно возвращаются на место.
            if (Math.abs(dx) < 40 || Math.abs(dx) < Math.abs(dy)) {
                shiftLayers(0, dir, true);

                // Соседний слой после возврата гасим: он снова за краем и не нужен.
                var peek = nextPhotoOf();
                if (peek) {
                    window.setTimeout(function () { peek.style.visibility = 'hidden'; }, 210);
                }

                return;
            }

            // Отметка времени: клик, который браузер пришлёт после свайпа, не должен
            // закрыть просмотрщик — клик по сцене у нас означает «закрыть».
            swipeAt = Date.now();

            // Доводим жест: текущий кадр уезжает за край, соседний встаёт на его место.
            shiftLayers(dir > 0 ? -width : width, dir, true);

            window.setTimeout(function () {
                viewerStep(dir);

                // Сброс без анимации: новый кадр уже стоит на месте, «соседний» слой
                // уходит за край до следующего жеста.
                var photo = photoOf();
                var next = nextPhotoOf();

                if (photo) {
                    photo.style.transition = 'none';
                    photo.style.transform = 'translateX(0)';
                }

                if (next) {
                    next.style.transition = 'none';
                    next.style.transform = 'translateX(' + (dir > 0 ? width : -width) + 'px)';
                    // Слой гасим: он уже за краем, но в разметке остался бы и добавлял
                    // сцене лишнюю ширину.
                    next.style.visibility = 'hidden';
                }

                swipeDir = 0;
            }, 210);
        });

        // Указатель пропал (палец выскользнул за экран) — слои возвращаем на место.
        viewer.addEventListener('pointercancel', function () {
            swipeId = null;
            shiftLayers(0, swipeDir || 1, true);
            swipeDir = 0;
        });

        viewer.addEventListener('click', function (event) {
            var target = event.target;
            if (target === viewer || (target.classList && target.classList.contains('h24d-viewer-stage'))) {
                if (Date.now() - swipeAt < 400) { return; }
                closeViewer();
            }
        });

        viewer.querySelector('.is-prev').addEventListener('click', function () { viewerStep(-1); });
        viewer.querySelector('.is-next').addEventListener('click', function () { viewerStep(1); });

        viewer.querySelector('.h24d-viewer-close').addEventListener('click', function () {
            closeViewer();
        });

        // Один обработчик на всю полосу миниатюр. Раньше слушатель висел на каждой кнопке,
        // а renderViewer пересоздаёт их на каждый показ — клик по «свежей» кнопке не срабатывал.
        viewer.querySelector('.h24d-viewer-thumbs').addEventListener('click', function (event) {
            var thumb = event.target && event.target.closest
                ? event.target.closest('.h24d-viewer-thumb') : null;
            if (!thumb) { return; }

            event.stopPropagation();

            var index = Number(thumb.getAttribute('data-index'));
            if (isNaN(index) || index < 0 || index >= viewerUrls.length) { return; }

            viewerIndex = index;
            renderViewer();
        });

        document.addEventListener('keydown', function (event) {
            if (!viewer || !viewer.classList.contains('is-open')) { return; }

            if (event.key === 'Escape' || event.keyCode === 27) {
                closeViewer();
            } else if (event.key === 'ArrowLeft') {
                viewerStep(-1);
            } else if (event.key === 'ArrowRight') {
                viewerStep(1);
            }
        });

        document.body.appendChild(viewer);
        return viewer;
    }

    function renderViewer() {
        if (!viewer) { return; }

        var photo = viewer.querySelector('.h24d-viewer-photo:not(.is-peek)');
        photo.src = viewerUrls[viewerIndex] || '';
        photo.alt = 'Фото ' + (viewerIndex + 1) + ' из ' + viewerUrls.length;

        viewer.querySelector('.h24d-viewer-title').textContent = viewerTitle;
        viewer.querySelector('.h24d-viewer-count').textContent =
            (viewerIndex + 1) + ' / ' + viewerUrls.length;

        // Счётчик в шапке нужен только когда миниатюр нет.
        viewer.querySelector('.h24d-viewer-count').hidden = (viewerUrls.length > 1);

        // Полоса миниатюр внизу: видно, сколько кадров и какой открыт.
        var thumbs = viewer.querySelector('.h24d-viewer-thumbs');
        thumbs.innerHTML = '';

        if (viewerUrls.length > 1) {
            for (var i = 0; i < viewerUrls.length; i++) {
                var thumb = document.createElement('button');
                thumb.type = 'button';
                thumb.className = 'h24d-viewer-thumb' + (i === viewerIndex ? ' is-active' : '');
                thumb.setAttribute('aria-label', 'Фото ' + (i + 1));
                // Индекс в атрибуте: обработчик один, на полосе, и берёт номер отсюда.
                thumb.setAttribute('data-index', String(i));

                var thumbImg = document.createElement('img');
                thumbImg.src = viewerUrls[i];
                thumbImg.alt = '';
                thumbImg.loading = 'lazy';
                thumb.appendChild(thumbImg);

                thumbs.appendChild(thumb);
            }
        }

        var many = viewerUrls.length > 1;
        viewer.querySelector('.is-prev').hidden = !many;
        viewer.querySelector('.is-next').hidden = !many;

        // Новый кадр — подложка под кадром (клик по ней закрывает просмотрщик).
        viewer.querySelector('.h24d-viewer-stage').scrollTop = 0;
        viewer.querySelector('.h24d-viewer-stage').scrollLeft = 0;
    }

    function openViewer(urls, index, title) {
        if (!urls || !urls.length) { return; }

        buildViewer();

        viewerUrls = urls.slice();
        viewerIndex = (typeof index === 'number' && index >= 0 && index < urls.length) ? index : 0;
        viewerTitle = title || 'Фотографии';

        renderViewer();

        viewer.classList.add('is-open');
        document.documentElement.classList.add('h24d-viewer-lock');

        try { viewer.focus(); } catch (e) { }
    }

    function closeViewer() {
        if (!viewer) { return; }

        viewer.classList.remove('is-open');
        document.documentElement.classList.remove('h24d-viewer-lock');

        if (document.fullscreenElement) { document.exitFullscreen(); }
    }

    function viewerStep(delta) {
        if (!viewerUrls.length) { return; }

        viewerIndex = (viewerIndex + delta + viewerUrls.length) % viewerUrls.length;
        renderViewer();
    }

    // ---- Цены на соседние даты ---------------------------------------------
    // Шесть окон по одной ночи: сегодня→завтра и пять следующих. Цены зависят от дат,
    // поэтому на каждое окно нужен свой запрос; карточки сначала показывают «…», а цена
    // вписывается в свою карточку по мере ответа, без перерисовки всей панели.
    // Четыре окна, а не шесть: каждое окно — отдельный запрос к партнёру. Четырёх хватает,
    // чтобы увидеть, куда движется цена, и это на треть меньше обращений (квота партнёра
    // не бесконечная).
    // Две недели вперёд, по окну на день. Цены грузятся партиями: сначала ближайшие
    // (RATE_BATCH), остальные — когда человек долистал полосу. Иначе открытие карточки
    // стоило бы четырнадцати запросов к партнёру сразу.
    var RATE_WINDOWS = 14;
    // Сколько окон ДО даты поиска показывает полоса: по просьбе владельца слева видны
    // соседние даты (в том числе прошедшие для выбора), чтобы «Ваши даты» стояли не у края.
    var MIN_WINDOW = 0;
    var RATE_BATCH = 6;

    // Пауза между запросами цен. Партнёр на частые обращения по разным датам отвечает
    // пустым списком номеров, а пустой список мы честно показываем как «нет мест» —
    // отсюда и брались «нет мест» там, где места есть. 900 мс хватает, чтобы очередь из
    // четырёх окон шла спокойно и человек этого не замечал.
    var PRICE_GAP_MS = 100;

    // Пауза между днями в календаре. Месяц — до тридцати запросов подряд; без передышки
    // партнёр отвечает пустыми списками, и дни выглядят распроданными.
    var DAY_PRICE_GAP_MS = 0;

    var MONTHS_SHORT = ['янв', 'фев', 'мар', 'апр', 'мая', 'июн',
                        'июл', 'авг', 'сен', 'окт', 'ноя', 'дек'];

    var WEEKDAYS_SHORT = ['вс', 'пн', 'вт', 'ср', 'чт', 'пт', 'сб'];

    function activeWindow(hotelId) {
        var stored = windowIndex[hotelId];
        return typeof stored === 'number' ? stored : 0;
    }

    // ---- Состояние поиска: даты и гости -------------------------------------
    // Даты и гости ОДНИ на всю сессию: выбрал в одной карточке — следующая открывается
    // на те же даты. Раньше состояние было привязано к гостинице, и каждая новая карточка
    // начинала с «сегодня → завтра», хотя человек уже выбрал диапазон.
    var globalSearch = { start: todayDate(), nights: 1, adults: 1 };

    // Даты страницы важнее умолчаний. На /online сутки приходят в адресе (checkin,
    // checkout, adults), на лендингах — скрытыми полями формы поиска и хранилищем
    // hotel24:stay. Панель обязана открываться на те же сутки, что человек видит в
    // выдаче: иначе цены в карточке посчитаны за «сегодня → завтра», а список — за
    // выбранные дни, и цифры не сходятся.
    function pageStayValue(name) {
        // 1. Строка запроса: /online отдаёт checkin, checkout, adults.
        try {
            var params = new window.URLSearchParams(location.search);
            var fromUrl = params.get(name);

            if (fromUrl) { return fromUrl; }
        } catch (e) {
            // Старый браузер без URLSearchParams — смотрим поля формы.
        }

        // 2. Поля формы поиска: на лендингах даты лежат скрытыми input'ами.
        var field = document.querySelector('input[name="' + name + '"]');

        if (field && field.value) { return field.value; }

        return '';
    }

    // Ночей между датами; 0 — если даты не годятся (перевёрнуты, равны, дальше месяца).
    function nightsBetween(start, end) {
        if (!start || !end) { return 0; }

        var nights = Math.round((end.getTime() - start.getTime()) / 86400000);

        return (nights >= 1 && nights <= 30) ? nights : 0;
    }

    function adoptPageStay() {
        var start = parseIsoDay(pageStayValue('checkin'));
        var end = parseIsoDay(pageStayValue('checkout'));

        if (start) {
            globalSearch.start = start;

            var nights = nightsBetween(start, end);
            if (nights) { globalSearch.nights = nights; }
        } else {
            // Адреса нет — берём то, что запомнил сайт (лендинги пишут сюда выбор дат).
            // Только сегодняшнее: вчерашний выбор к сегодняшней выдаче не относится.
            try {
                var saved = JSON.parse(window.localStorage.getItem('hotel24:stay') || 'null');

                if (saved && saved.savedAt === isoFromDate(todayDate())) {
                    var savedStart = parseIsoDay(saved.checkin);
                    var savedEnd = parseIsoDay(saved.checkout);

                    if (savedStart) {
                        globalSearch.start = savedStart;

                        var savedNights = nightsBetween(savedStart, savedEnd);
                        if (savedNights) { globalSearch.nights = savedNights; }
                    }
                }
            } catch (e) {
                // Приватное окно или испорченное значение — остаются умолчания.
            }
        }

        var adults = Number(pageStayValue('adults'));

        if (adults >= 1 && adults <= 10) { globalSearch.adults = adults; }
    }

    adoptPageStay();

    // Выбранные даты — наружу, для карты на странице: балуны и ссылки должны быть на те
    // же сутки, что человек выбрал в панели, иначе на карте висят цены за старые даты.
    function publishStay() {
        var stay = {
            checkin: isoFromDate(globalSearch.start),
            checkout: isoFromDate(addDays(globalSearch.start, globalSearch.nights)),
            adults: globalSearch.adults || 1
        };

        window.h24Stay = stay;

        try {
            document.dispatchEvent(new CustomEvent('h24:stay', { detail: stay }));
        } catch (e) {
            // Старый браузер без CustomEvent — карта просто останется с прежними датами.
        }
    }

    function todayDate() {
        var now = new Date();
        return new Date(now.getFullYear(), now.getMonth(), now.getDate());
    }

    function addDays(date, days) {
        var copy = new Date(date.getFullYear(), date.getMonth(), date.getDate());
        copy.setDate(copy.getDate() + days);
        return copy;
    }

    function isoFromDate(date) {
        var month = String(date.getMonth() + 1);
        if (month.length < 2) { month = '0' + month; }
        var day = String(date.getDate());
        if (day.length < 2) { day = '0' + day; }
        return date.getFullYear() + '-' + month + '-' + day;
    }

    function parseIsoDay(text) {
        var parts = String(text || '').split('-');
        if (parts.length !== 3) { return null; }

        var year = Number(parts[0]);
        var month = Number(parts[1]);
        var day = Number(parts[2]);
        if (!year || !month || !day) { return null; }

        return new Date(year, month - 1, day);
    }

    // Параметр hotelId оставлен в подписи намеренно: вызовы по всему коду идут с ним,
    // а состояние теперь общее. Так правка не расползлась на десяток мест.
    function searchOf(hotelId) {
        return globalSearch;
    }

    // Окно полосы — это выбранная ДЛИТЕЛЬНОСТЬ проживания, сдвинутая на index дней.
    // Раньше окно всегда было в одну ночь, и при выборе 16→18 в поле «Даты и гости»
    // карточка «Ваши даты» показывала 16—17: цифры не сходились с полем.
    // Первое окно полосы. Заглядываем на три окна назад, но НЕ раньше сегодняшнего дня:
    // прошедшие сутки партнёр не отдаёт, и запрос по ним уходил бы впустую, занимая место
    // в очереди цен. Если заезд сегодня — отрицательных окон нет вовсе.
    function firstWindowIndex(id) {
        if (stripFirst[id]) { return 0; }
        var state = searchOf(id);
        var today = todayDate();
        var daysAhead = Math.round((anchorOf(id).getTime() - today.getTime()) / 86400000);

        return Math.max(MIN_WINDOW, -daysAhead);
    }

    function windowDates(index, hotelId) {
        var state = searchOf(hotelId);
        var start = addDays(anchorOf(hotelId), index);

        return {
            checkin: isoFromDate(start),
            checkout: isoFromDate(addDays(start, state.nights))
        };
    }

    function nightCountOf(hotelId) {
        var nights = searchOf(hotelId).nights;
        return nights && nights > 0 ? nights : 1;
    }

    function windowRangeLabel(index, startDate, nights) {
        var span = nights && nights > 0 ? nights : 1;
        var from = addDays(startDate || todayDate(), index);
        var to = addDays(startDate || todayDate(), index + span);

        var head = String(from.getDate());
        if (from.getMonth() !== to.getMonth() || from.getDate() > 25) {
            head += ' ' + MONTHS_SHORT[from.getMonth()];
        }

        return head + ' — ' + to.getDate() + ' ' + MONTHS_SHORT[to.getMonth()];
    }

    function windowWeekdays(index, startDate, nights) {
        var span = nights && nights > 0 ? nights : 1;
        var from = addDays(startDate || todayDate(), index);
        var to = addDays(startDate || todayDate(), index + span);
        return WEEKDAYS_SHORT[from.getDay()] + ' — ' + WEEKDAYS_SHORT[to.getDay()];
    }

    function offerUrl(hotelId, index) {
        var dates = windowDates(index, hotelId);
        var query = 'hotel_id=' + encodeURIComponent(hotelId) +
                    '&checkin_date=' + dates.checkin +
                    '&checkout_date=' + dates.checkout +
                    '&adults=' + searchOf(hotelId).adults;

        return '/yandexapi.ashx?path=' + encodeURIComponent('hotels/hotel/offers') +
               '&query=' + encodeURIComponent(query);
    }

    // Номера запрашиваем на выбранный диапазон целиком, а не на одно окно: человек мог
    // выбрать и три ночи, и неделю.
    function roomsOfferUrl(hotelId) {
        var state = searchOf(hotelId);
        var query = 'hotel_id=' + encodeURIComponent(hotelId) +
                    '&checkin_date=' + isoFromDate(state.start) +
                    '&checkout_date=' + isoFromDate(addDays(state.start, state.nights)) +
                    '&adults=' + state.adults;

        return '/yandexapi.ashx?path=' + encodeURIComponent('hotels/hotel/offers') +
               '&query=' + encodeURIComponent(query);
    }

    // Самая низкая цена среди всех номеров и тарифов — «от N ₽» на карточке дат.
    function minOfferPrice(rooms) {
        var best = null;
        if (!rooms) { return best; }

        for (var i = 0; i < rooms.length; i++) {
            var offers = (rooms[i] && rooms[i].offers) || [];
            for (var j = 0; j < offers.length; j++) {
                var price = offers[j] && offers[j].price;
                if (!price) { continue; }

                var value = Number(price.value);
                if (!value) { continue; }
                if (best === null || value < best.value) {
                    best = { value: value, currency: price.currency };
                }
            }
        }

        return best;
    }

    // Цена в карточке даты. Пока грузим — прелоадер-кольцо вместо многоточия: точки
    // читались как «цена такая и есть», а кольцо сразу говорит «идёт загрузка».
    function applyPriceNode(node, hotelId, index) {
        if (!node) { return; }

        var cache = priceCache[hotelId];
        var state = cache ? cache[index] : undefined;
        var loading = state === undefined || state === 'loading';

        if (loading) {
            node.innerHTML = '<span class="h24d-rate-spin" aria-label="Загружаем цену"></span>';
            return;
        }

        node.textContent = priceTextFor(hotelId, index);
    }

    function priceTextFor(hotelId, index) {
        var cache = priceCache[hotelId];
        if (!cache || cache[index] === undefined || cache[index] === 'loading') { return '…'; }

        // Не смогли спросить (таймаут, отказ по частоте) — многоточие вместо числа:
        // «нет мест» здесь было бы неправдой. Окно с 'error' переспрашивается при
        // следующей загрузке полосы.
        if (cache[index] === 'error') { return '…'; }

        // В полосе — словами: «от —» выглядело как сломанная подпись. Прочерк остаётся
        // только в клетках календаря, где места нет вовсе.
        if (cache[index] === null) { return 'Нет номеров'; }

        return 'от ' + formatMoney(cache[index]);
    }

    // ---- Динамика цены номера -----------------------------------------------
    // Партнёр не отдаёт ни старой цены, ни процента скидки: в предложении только
    // price.value. Поэтому динамику считаем сами — сравниваем минимальную цену КАЖДОГО
    // номера на выбранные даты с его же ценой на следующее окно (следующий заезд).
    // Смысл для человека: «подождать день — дешевле/дороже».
    var roomPriceCache = {};

    // Минимальная цена по каждому номеру, { roomId: value }.
    function roomMinPrices(rooms) {
        var out = {};

        if (!rooms) { return out; }

        for (var i = 0; i < rooms.length; i++) {
            var room = rooms[i];
            if (!room || !room.id) { continue; }

            var offers = room.offers || [];
            var best = 0;

            for (var j = 0; j < offers.length; j++) {
                var price = offers[j] && offers[j].price;
                if (!price) { continue; }

                var value = Number(price.value);
                if (!value) { continue; }
                if (!best || value < best) { best = value; }
            }

            if (best) { out[room.id] = best; }
        }

        return out;
    }

    // Ближайшее окно, по которому уже есть цены номеров (обычно следующее).
    function nextRoomWindow(hotelId) {
        var cache = roomPriceCache[hotelId];
        if (!cache) { return 0; }

        for (var i = 1; i < RATE_WINDOWS; i++) {
            if (cache[i] && cache[i] !== 'loading') { return i; }
        }

        return 0;
    }

    function updateRoomTrends(hotelId) {
        // Плашки «▲ 1%» у номеров убраны по просьбе владельца: рядом с ценой они читались
        // как наценка к тарифу, а не как сравнение с соседними датами. Функция оставлена
        // пустой, потому что её вызовы разбросаны по загрузке цен — удалять их значит
        // трогать логику кэша, которая работает.
        return;
    }

    function updatePriceNode(hotelId, index) {
        var strip = panel && panel.querySelector('.h24d-rates-strip');
        if (!strip || !strip.children[index]) { return; }

        var target = strip.children[index].querySelector('.h24d-rate-min');
        if (target) { applyPriceNode(target, hotelId, index); }

        markCheaperDates(hotelId);
    }

    // Плашки «Дешевле» на датах дешевле выбранных суток. Сравниваем с ценой окна «ваши
    // даты»: это та цена, которую человек видит в номерах, и разница с ней осмысленна.
    // Отличие меньше 3 % — шум округления, плашку не ставим.
    function markCheaperDates(hotelId) {
        var strip = panel && panel.querySelector('.h24d-rates-strip');
        if (!strip) { return; }

        var cache = priceCache[hotelId];
        if (!cache) { return; }

        var own = userWindowOf(hotelId);
        var base = cache[own];

        // База неизвестна (своё окно ещё грузится) — берём самое дешёвое из известных.
        if (!base || typeof base !== 'object' || !base.value) {
            for (var key in cache) {
                if (!Object.prototype.hasOwnProperty.call(cache, key)) { continue; }
                var probe = cache[key];
                if (probe && typeof probe === 'object' && probe.value &&
                    (!base || probe.value < base.value)) {
                    base = probe;
                }
            }
        }

        if (!base || !base.value) { return; }

        for (var i = 0; i < strip.children.length; i++) {
            var cardNode = strip.children[i];
            if (!cardNode || !cardNode.classList || !cardNode.classList.contains('h24d-rate-card')) { continue; }

            var price = cache[i];
            var cheaper = !!(price && typeof price === 'object' && price.value &&
                             price.value < base.value * 0.97);

            // Своё окно дешевле самого себя не бывает — на нём плашки не ставим.
            if (i === own) { cheaper = false; }

            var badge = cardNode.querySelector('.h24d-rate-cheap');

            if (!cheaper) {
                if (badge && badge.parentNode) { badge.parentNode.removeChild(badge); }
                continue;
            }

            if (badge) { continue; }

            badge = make('span', 'h24d-rate-cheap');
            badge.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" ' +
                'stroke-width="3" stroke-linecap="round" stroke-linejoin="round" ' +
                'aria-hidden="true"><path d="M12 5v14"/><path d="m5.5 13 6.5 6 6.5-6"/></svg>' +
                '<span>Дешевле</span>';
            cardNode.appendChild(badge);
        }
    }

    // ---- Дата-пикер с календарём -------------------------------------------
    // Свой календарь вместо нативного: слева список месяцев, справа сетка с ценой под
    // каждым днём, выбранный диапазон подсвечен, выходные красным. Цены по дням тянем
    // лениво — не больше 12 запросов на открытие месяца (прокси кэширует ответы 30 минут,
    // а лимит ручки 60 запросов в минуту на адрес).
    var MONTHS_NOM = ['Январь', 'Февраль', 'Март', 'Апрель', 'Май', 'Июнь',
                      'Июль', 'Август', 'Сентябрь', 'Октябрь', 'Ноябрь', 'Декабрь'];

    var MONTHS_GENITIVE = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня',
                           'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];

    var WEEKDAYS_MON = ['пн', 'вт', 'ср', 'чт', 'пт', 'сб', 'вс'];

    var picker = null;
    var pickerMonth = null;
    var pickerStart = null;
    var pickerEnd = null;
    var pickerHover = null;
    var pickerPicking = false;
    var pickerCard = null;
    var pickerOnApply = null;
    var dayPriceCache = {};

    function formatDayMonth(date) {
        return date.getDate() + ' ' + MONTHS_GENITIVE[date.getMonth()];
    }

    // Короткая запись для полей формы — как в главном поиске сайта: «вт, 1 дек.».
    function shortWeekday(date) {
        return WEEKDAYS_SHORT[date.getDay()];
    }

    function shortDayMonth(date) {
        return date.getDate() + ' ' + MONTHS_SHORT[date.getMonth()] + '.';
    }

    function sameDay(a, b) {
        return a && b &&
            a.getFullYear() === b.getFullYear() &&
            a.getMonth() === b.getMonth() &&
            a.getDate() === b.getDate();
    }

    function dayKey(date) {
        return isoFromDate(date);
    }

    function dayPriceMap(hotelId) {
        return dayPriceCache[hotelId] || (dayPriceCache[hotelId] = {});
    }

    function dayOfferUrl(hotelId, date) {
        var query = 'hotel_id=' + encodeURIComponent(hotelId) +
                    '&checkin_date=' + isoFromDate(date) +
                    '&checkout_date=' + isoFromDate(addDays(date, 1)) +
                    '&adults=' + searchOf(hotelId).adults;

        return '/yandexapi.ashx?path=' + encodeURIComponent('hotels/hotel/offers') +
               '&query=' + encodeURIComponent(query);
    }

    // Цены за день. Качаем ВЕСЬ показываемый месяц: раньше за одно открытие уходило не
    // больше двенадцати запросов, и во второй половине сетки цены появлялись только после
    // повторного открытия. Держим не больше трёх запросов одновременно — у прокси лимит
    // 60 обращений в минуту на адрес, а месяц это до 31 запроса.
    // Предзагрузка цен по дням: тот же загрузчик, что и у календаря, но за месяц вперёд
    // от сегодняшнего дня и без обратной отрисовки. Ходит один раз на гостиницу за
    // открытие карточки: повторные открытия берут готовое из кэша.
    var dayPricesPrefetched = {};

    function prefetchDayPrices(card) {
        var id = hotelIdOf(card);
        if (!id || dayPricesPrefetched[id]) { return; }
        dayPricesPrefetched[id] = true;

        var today = todayDate();
        loadDayPrices(id, new Date(today.getFullYear(), today.getMonth(), 1), null);
    }

    function loadDayPrices(hotelId, month, done, maxDays) {
        var cache = dayPriceMap(hotelId);
        var today = todayDate();
        var pending = [];
        var daysInMonth = new Date(month.getFullYear(), month.getMonth() + 1, 0).getDate();

        for (var d = 1; d <= daysInMonth; d++) {
            var date = new Date(month.getFullYear(), month.getMonth(), d);
            if (date < today) { continue; }
            if (cache[dayKey(date)] !== undefined) { continue; }
            pending.push(date);
        }
        if (!pending.length) { return; }

        // Сперва только ближайшие дни: весь месяц — это до тридцати запросов к партнёру,
        // а видно в сетке полторы-две недели. Остальные спрашиваются при прокрутке.
        if (maxDays && pending.length > maxDays) { pending = pending.slice(0, maxDays); }

        var workers = Math.min(3, pending.length);
        var dayAttempts = {};
        var running = 0;
        var lastPaint = 0;

        // Перерисовку сетки на каждый ответ не делаем: тридцать перерисовок подряд
        // заметны. Обновляем не чаще чем раз в 120 мс, последний ответ рисуем всегда.
        var paint = function () {
            var now = Date.now();
            if (done && (now - lastPaint > 120 || (!pending.length && running === 0))) {
                lastPaint = now;
                done();
            }
        };

        var pump = function () {
            while (pending.length && running < workers) {
                (function (date) {
                    var key = dayKey(date);
                    cache[key] = 'loading';
                    running++;

                    getJson(dayOfferUrl(hotelId, date), 9000)
                        .then(function (data) {
                            cache[key] = minOfferPrice(data && data.rooms);
                        })
                        .catch(function (error) {
                            // Отказ по частоте — не «нет мест»: день возвращаем в очередь и
                            // ждём. Иначе календарь рисовал бы прочерки на весь месяц,
                            // хотя цены просто не успели спросить.
                            if (errorStatus(error) === 429) {
                                dayAttempts[key] = (dayAttempts[key] || 0) + 1;

                                // Три попытки на день — предел: дальше оставляем клетку
                                // пустой, а «—» не рисуем, это была бы неправда.
                                if (dayAttempts[key] >= 3) {
                                    cache[key] = 'error';
                                    return;
                                }

                                delete cache[key];
                                pending.push(date);
                                window.setTimeout(pump, 1500);
                                return;
                            }

                            // Прочие ошибки — «нет данных»: клетка не должна висеть на «…».
                            cache[key] = null;
                        })
                        .then(function () {
                            running--;
                            paint();

                            // Пауза между днями: месяц — это до тридцати запросов подряд,
                            // и без передышки партнёр начинает отвечать пустыми списками.
                            window.setTimeout(pump, DAY_PRICE_GAP_MS);
                        });
                })(pending.shift());
            }
        };

        pump();
    }

    function buildPicker() {
        if (picker) { return picker; }

        picker = document.createElement('div');
        picker.className = 'h24d-dp';
        picker.innerHTML =
            '<div class="h24d-dp-panel" role="dialog" aria-modal="false" aria-label="Выбор дат">' +
                '<div class="h24d-dp-months"></div>' +
                '<div class="h24d-dp-main">' +
                    '<div class="h24d-dp-head">' +
                        '<button type="button" class="h24d-dp-nav is-prev" aria-label="Предыдущий месяц">‹</button>' +
                        '<span class="h24d-dp-title"></span>' +
                        '<button type="button" class="h24d-dp-nav is-next" aria-label="Следующий месяц">›</button>' +
                    '</div>' +
                    '<div class="h24d-dp-week">' +
                        WEEKDAYS_MON.map(function (name) {
                            return '<span>' + name + '</span>';
                        }).join('') +
                    '</div>' +
                    '<div class="h24d-dp-grid"></div>' +
                    '<div class="h24d-dp-foot">' +
                        '<span class="h24d-dp-summary"></span>' +
                        '<button type="button" class="h24d-dp-close">Закрыть</button>' +
                    '</div>' +
                '</div>' +
            '</div>';

        document.body.appendChild(picker);

        picker.addEventListener('click', function (event) {
            if (event.target === picker) { closePicker(); }
        });

        picker.querySelector('.h24d-dp-nav.is-prev').addEventListener('click', function () {
            shiftPickerMonth(-1);
        });
        picker.querySelector('.h24d-dp-nav.is-next').addEventListener('click', function () {
            shiftPickerMonth(1);
        });
        picker.querySelector('.h24d-dp-close').addEventListener('click', function () {
            closePicker();
        });

        document.addEventListener('keydown', function (event) {
            if (!picker || !picker.classList.contains('is-open')) { return; }
            if (event.key === 'Escape') { closePicker(); }
        });

        return picker;
    }

    function shiftPickerMonth(delta) {
        pickerMonth = new Date(pickerMonth.getFullYear(), pickerMonth.getMonth() + delta, 1);
        renderPicker();
        loadPickerMonthPrices();
    }

    // Цены для показанного месяца. Вызывается при каждом открытии календаря и при смене
    // месяца: раньше цены грузились только для того месяца, с которого календарь открыли,
    // Обновление цен в УЖЕ нарисованной сетке: меняются только подписи цен, календарь не
    // пересобирается. Раньше каждая порция ответов звала renderPicker целиком — до
    // тридцати перерисовок за одно открытие. На телефоне сетка мигала, выбранная дата
    // теряла подсветку, а палец попадал в клетку, которую в этот миг пересоздали.
    function paintPickerPrices() {
        if (!picker || !pickerMonth || !pickerCard) { return; }

        var cache = dayPriceMap(hotelIdOf(pickerCard));
        var cells = picker.querySelectorAll('.h24d-dp-day');

        for (var i = 0; i < cells.length; i++) {
            var cell = cells[i];
            var date = cell.__date;
            if (!date) { continue; }

            var isPast = cell.classList.contains('is-past');
            var node = cell.querySelector('.h24d-dp-price');
            if (!node) { continue; }

            var price = cache[dayKey(date)];
            var text = '';
            var soldOut = false;

            if (isPast) {
                text = '';
            } else if (price === 'loading') {
                text = '…';
            } else if (price && price.value) {
                text = Math.round(price.value) + ' ₽';
            } else if (price === null) {
                text = '—';
                soldOut = true;
            }

            node.textContent = text;
            node.className = 'h24d-dp-price' + (soldOut ? ' is-empty' : '');

            // День без мест помечаем, но не блокируем: выехать в такой день можно.
            if (!isPast) { cell.classList.toggle('is-sold', soldOut); }
        }
    }

    // и после листания сетка оставалась пустой.
    function loadPickerMonthPrices() {
        // Прокрутили сетку вниз — спрашиваем следующую порцию дней.
        var grid = picker && picker.querySelector('.h24d-dp-grid');
        if (grid && !grid.__h24ScrollPrices) {
            grid.__h24ScrollPrices = true;
            grid.addEventListener('scroll', function () {
                if (grid.scrollTop + grid.clientHeight >= grid.scrollHeight - 120) { loadPickerMonthPrices(); }
            }, { passive: true });
        }

        if (!pickerCard || !pickerMonth) { return; }

        var month = pickerMonth;

        loadDayPrices(hotelIdOf(pickerCard), month, function () {
            if (!picker || !picker.classList.contains('is-open')) { return; }
            if (!pickerMonth || pickerMonth.getMonth() !== month.getMonth() ||
                pickerMonth.getFullYear() !== month.getFullYear()) { return; }

            paintPickerPrices();
        }, 14);
    }

    function renderPicker() {
        if (!picker || !pickerMonth) { return; }

        var hotelId = hotelIdOf(pickerCard);
        var cache = dayPriceMap(hotelId);
        var today = todayDate();

        // Список месяцев: от прошлого до +17, текущий выделен.
        var monthsBox = picker.querySelector('.h24d-dp-months');
        monthsBox.innerHTML = '';

        var base = new Date(today.getFullYear(), today.getMonth(), 1);
        for (var m = -1; m <= 17; m++) {
            var monthDate = new Date(base.getFullYear(), base.getMonth() + m, 1);
            var monthBtn = document.createElement('button');
            monthBtn.type = 'button';
            monthBtn.className = 'h24d-dp-month' +
                (monthDate.getMonth() === pickerMonth.getMonth() && monthDate.getFullYear() === pickerMonth.getFullYear()
                    ? ' is-active' : '');
            monthBtn.textContent = MONTHS_NOM[monthDate.getMonth()] +
                (monthDate.getFullYear() !== today.getFullYear() ? ' ' + monthDate.getFullYear() : '');

            (function (target) {
                monthBtn.addEventListener('click', function () {
                    pickerMonth = target;
                    renderPicker();
                    loadPickerMonthPrices();
                });
            })(monthDate);

            monthsBox.appendChild(monthBtn);
        }

        picker.querySelector('.h24d-dp-title').textContent =
            MONTHS_NOM[pickerMonth.getMonth()] + ' ' + pickerMonth.getFullYear();

        // Сетка: первая ячейка — понедельник недели, в которую попало 1-е число.
        var grid = picker.querySelector('.h24d-dp-grid');
        grid.innerHTML = '';

        var first = new Date(pickerMonth.getFullYear(), pickerMonth.getMonth(), 1);
        var shift = (first.getDay() + 6) % 7;   // 0 = понедельник

        for (var i = 0; i < shift; i++) {
            grid.appendChild(document.createElement('span'));
        }

        var daysInMonth = new Date(pickerMonth.getFullYear(), pickerMonth.getMonth() + 1, 0).getDate();

        for (var d = 1; d <= daysInMonth; d++) {
            var date = new Date(pickerMonth.getFullYear(), pickerMonth.getMonth(), d);
            var isPast = date < today;
            var isWeekend = date.getDay() === 0 || date.getDay() === 6;
            var price = cache[dayKey(date)];

            var cell = document.createElement('button');
            cell.type = 'button';
            cell.className = 'h24d-dp-day' +
                (isPast ? ' is-past' : '') +
                (isWeekend ? ' is-weekend' : '') +
                // День без свободных номеров помечаем, но НЕ блокируем: его можно выбрать
                // выездом — ночевать в нём не нужно. Блокировать значило бы запретить
                // человеку уехать в единственный доступный день.
                (price === null && !isPast ? ' is-sold' : '') +
                (sameDay(date, pickerStart) || sameDay(date, pickerEnd) ? ' is-edge' : '') +
                (pickerStart && pickerEnd && date > pickerStart && date < pickerEnd ? ' is-range' : '');
            cell.disabled = isPast;

            var number = document.createElement('span');
            number.className = 'h24d-dp-number';
            number.textContent = String(d);
            cell.appendChild(number);

            var priceNode = document.createElement('span');
            priceNode.className = 'h24d-dp-price';
            if (isPast) {
                priceNode.textContent = '';
            } else if (price === 'loading') {
                priceNode.textContent = '…';
            } else if (price && price.value) {
                priceNode.textContent = Math.round(price.value) + ' ₽';
            } else if (price === 'error') {
                // Спросить не удалось — клетка остаётся пустой: прочерк означал бы
                // «мест нет», а это неправда.
                priceNode.textContent = '';
            } else if (price === null) {
                // Ответ пришёл, мест нет: прочерк красным. Слово «нет мест» занимало всю
                // ширину клетки и ломало сетку календаря; тире читается там лучше.
                priceNode.textContent = '—';
                priceNode.className = 'h24d-dp-price is-empty';
            } else {
                priceNode.textContent = '';
            }
            cell.appendChild(priceNode);

            // Запоминаем дату на самом элементе: подсветка диапазона переключает классы
            // без перерисовки всей сетки.
            cell.__date = date;

            (function (node) {
                node.addEventListener('click', function () { pickDay(node.__date); });
                node.addEventListener('mouseenter', function () { setPickerHover(node.__date); });
            })(cell);

            grid.appendChild(cell);
        }

        paintRange();
    }

    // Подсветка диапазона: концы — жёлтым кругом, дни между — светлой заливкой.
    // Пока выезд не выбран, второй конец подсказывается наведением, как в рендж-пикерах.
    function paintRange() {
        if (!picker || !pickerStart) { return; }

        var hoverEnd = null;
        if (!pickerEnd && pickerHover && pickerHover > pickerStart) { hoverEnd = pickerHover; }
        var rangeEnd = pickerEnd || hoverEnd;

        var cells = picker.querySelectorAll('.h24d-dp-day');
        for (var i = 0; i < cells.length; i++) {
            var date = cells[i].__date;
            if (!date) { continue; }

            cells[i].classList.toggle('is-edge', sameDay(date, pickerStart) || sameDay(date, rangeEnd));
            cells[i].classList.toggle('is-range',
                !!(pickerStart && rangeEnd && date > pickerStart && date < rangeEnd));
        }

        var summary = picker.querySelector('.h24d-dp-summary');
        summary.classList.remove('is-warn');

        if (!pickerStart) {
            summary.textContent = 'Выберите дату заезда';
            return;
        }

        if (!rangeEnd) {
            summary.textContent = formatDayMonth(pickerStart) + ' — выберите выезд';
            return;
        }

        var nights = Math.round((rangeEnd.getTime() - pickerStart.getTime()) / 86400000);
        summary.textContent = formatDayMonth(pickerStart) + ' — ' + formatDayMonth(rangeEnd) +
            ' · ' + nights + ' ' + (nights === 1 ? 'ночь' : (nights < 5 ? 'ночи' : 'ночей'));

        // Ночи внутри диапазона без мест. Выезд в такой день выбрать можно, а вот ночевать
        // в нём нельзя — говорим об этом прямо, иначе выбор выглядит удачным, а номеров нет.
        var sold = soldOutNights(pickerStart, rangeEnd);
        if (!sold.length) { return; }

        summary.classList.add('is-warn');
        summary.textContent += ' · ' + (sold.length === 1 ? 'ночь без мест: ' : 'ночи без мест: ') +
            (sold.length > 3
                ? formatDayMonth(sold[0]) + ' и ещё ' + (sold.length - 1)
                : sold.map(formatDayMonth).join(', '));
    }

    // Какие НОЧИ внутри диапазона без мест. Выездной день не считается: в нём не ночуют,
    // поэтому диапазон может заканчиваться днём без свободных номеров.
    function soldOutNights(from, to) {
        var out = [];
        if (!from || !to) { return out; }

        var hotelId = pickerCard ? hotelIdOf(pickerCard) : '';
        if (!hotelId) { return out; }

        var cache = dayPriceMap(hotelId);

        for (var date = new Date(from.getTime()); date < to; date = addDays(date, 1)) {
            if (cache[dayKey(date)] === null) { out.push(new Date(date.getTime())); }
        }

        return out;
    }

    function setPickerHover(date) {
        // Подсказка нужна только пока не выбран выезд.
        if (!pickerStart || pickerEnd) { return; }
        if (sameDay(pickerHover, date)) { return; }

        pickerHover = date;
        paintRange();
    }

    function pickDay(date) {
        if (!date) { return; }

        // ПЕРВЫЙ клик после открытия всегда начинает новый выбор. Календарь открывается
        // с подсвеченным текущим диапазоном, и раньше этот клик сразу считался выездом:
        // диапазон применялся и календарь закрывался — выбрать новые даты было нельзя.
        if (!pickerPicking) {
            pickerPicking = true;
            pickerStart = date;
            pickerEnd = null;
            pickerHover = null;
            paintRange();
            return;
        }

        if (!pickerStart) {
            pickerStart = date;
            pickerEnd = null;
            paintRange();
            return;
        }

        // Клик раньше заезда — это новый заезд, а не отрицательный диапазон.
        if (date.getTime() <= pickerStart.getTime()) {
            pickerStart = date;
            pickerEnd = null;
            pickerHover = null;
            paintRange();
            return;
        }

        pickerEnd = date;
        renderPicker();

        // Оба конца выбраны — применяем и закрываем.
        if (pickerOnApply) {
            var apply = pickerOnApply;
            var from = pickerStart;
            var to = pickerEnd;
            window.setTimeout(function () {
                apply(from, to);
                closePicker();
            }, 120);
        }
    }

    function openPicker(card, which, onApply) {
        buildPicker();

        pickerCard = card;
        pickerOnApply = onApply;

        var state = searchOf(hotelIdOf(card));

        // Всегда открываем как рендж-пикер: выбран текущий заезд, выезд выбирается вторым
        // кликом. Раньше при открытии из поля «выезд» оба конца уже стояли, и любой клик
        // начинал выбор заново — диапазон было не продлить.
        pickerStart = state.start;
        pickerEnd = addDays(state.start, state.nights);
        pickerHover = null;
        pickerPicking = false;
        pickerMonth = new Date(state.start.getFullYear(), state.start.getMonth(), 1);

        renderPicker();

        picker.classList.add('is-open');
        document.documentElement.classList.add('h24d-dp-lock');

        // Цены — после показа: сначала человек видит календарь, потом подставляются числа.
        loadPickerMonthPrices();
    }

    function closePicker() {
        if (!picker) { return; }

        picker.classList.remove('is-open');
        document.documentElement.classList.remove('h24d-dp-lock');
    }


    // Поля дат и числа гостей плюс кнопка «Найти». По нажатию пересчитываются и цены
    // на соседние даты, и номера: оба кэша сбрасываются, панель перерисовывается.
    // ---- Блок «Даты и гости» ------------------------------------------------
    // Поля-кнопки с датами открывают свой календарь (buildPicker), число гостей — список.
    // «Найти» пересчитывает и цены, и номера.
    function buildSearchForm(card) {
        var id = hotelIdOf(card);
        if (!id) { return null; }

        var state = searchOf(id);

        var block = make('section', 'h24d-search');

        // Заголовка «Даты и гости» нет: по просьбе владельца подписи внутри полей
        // («Выбрать даты», «Количество гостей») достаточно, а лишняя строка отнимала
        // высоту у панели.

        var row = make('div', 'h24d-search-row');

        // Одно поле на весь диапазон: «вт, 1 дек. — ср, 2 дек.». Так это и есть рендж-пикер:
        // один контрол, внутри которого выбираются оба конца. Вид — как у главного поиска
        // сайта: подпись сверху, значение снизу, иконка слева, янтарная рамка.
        var rangeField = make('button', 'h24d-field is-range');
        rangeField.type = 'button';
        rangeField.setAttribute('aria-label', 'Даты проживания');

        var rangeStart = state.start;
        var rangeEnd = addDays(state.start, state.nights);

        rangeField.innerHTML =
            '<span class="h24d-field-icon" aria-hidden="true">' +
                '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' +
                '<rect x="3.5" y="5" width="17" height="15.5" rx="3"/><path d="M8 3v4M16 3v4M3.5 10h17"/>' +
                '<path d="M8 14h.01M12 14h.01M16 14h.01M8 17.5h.01M12 17.5h.01"/></svg>' +
            '</span>' +
            '<span class="h24d-field-text">' +
                '<span class="h24d-field-caption">Выбрать даты</span>' +
                '<span class="h24d-field-value">' +
                    // День недели — отдельным куском: на узкой панели он скрывается
                    // стилями, и дата «1 дек. — 2 дек.» помещается целиком.
                    '<span class="h24d-date-wd">' + shortWeekday(rangeStart) + ', </span>' +
                    shortDayMonth(rangeStart) + ' — ' +
                    '<span class="h24d-date-wd">' + shortWeekday(rangeEnd) + ', </span>' +
                    shortDayMonth(rangeEnd) +
                '</span>' +
            '</span>';
        row.appendChild(rangeField);

        // Гости: кнопка с подписью и значением плюс выпадающий список. Нативный select
        // двухстрочным не сделать, а вид должен совпадать с полем дат.
        var guestsValue = state.adults || 1;

        var guestBox = make('div', 'h24d-guests');
        var guests = make('button', 'h24d-field is-guests');
        guests.type = 'button';
        guests.setAttribute('aria-haspopup', 'listbox');
        guests.setAttribute('aria-expanded', 'false');
        guests.setAttribute('aria-label', 'Гости');

        // В поле — короткое «2 взр.»: полное слово отнимало ширину у даты и не влезало
        // на узкой панели. В самом списке слова полные: там место есть и так понятнее.
        var guestsLabel = function (count) {
            return count + ' взр.';
        };

        var guestsMenuLabel = function (count) {
            return count + ' ' + (count === 1 ? 'взрослый' : 'взрослых');
        };

        var paintGuests = function () {
            guests.innerHTML =
                '<span class="h24d-field-icon" aria-hidden="true">' +
                    '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' +
                    '<path d="M12 12.5a4 4 0 1 0 0-8 4 4 0 0 0 0 8Z"/><path d="M4.5 20c0-3.6 3.4-6 7.5-6s7.5 2.4 7.5 6"/></svg>' +
                '</span>' +
                '<span class="h24d-field-text">' +
                    '<span class="h24d-field-caption">Количество гостей</span>' +
                    '<span class="h24d-field-value">' + guestsLabel(guestsValue) +
                        // «· 1 номер» — отдельным куском: на узкой панели он скрывается
                        // стилями, иначе значение не влезало и обрезалось посреди слова.
                        '<span class="h24d-guests-rooms"> · 1 номер</span>' +
                    '</span>' +
                '</span>' +
                '<span class="h24d-field-caret" aria-hidden="true">' +
                    '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' +
                    '<path d="m6 9.5 6 6 6-6"/></svg>' +
                '</span>';
        };
        paintGuests();

        var guestsMenu = make('div', 'h24d-guests-menu');
        guestsMenu.hidden = true;
        guestsMenu.setAttribute('role', 'listbox');

        for (var g = 1; g <= 4; g++) {
            (function (count) {
                var item = make('button', 'h24d-guests-item');
                item.type = 'button';
                item.setAttribute('role', 'option');
                item.textContent = guestsMenuLabel(count);

                item.addEventListener('click', function () {
                    guestsValue = count;
                    guestsMenu.hidden = true;
                    guests.setAttribute('aria-expanded', 'false');
                    paintGuests();

                    var current = searchOf(id);
                    applyRange(current.start, addDays(current.start, current.nights));
                });

                guestsMenu.appendChild(item);
            })(g);
        }

        guests.addEventListener('click', function (event) {
            event.stopPropagation();
            var willOpen = guestsMenu.hidden;
            guestsMenu.hidden = !willOpen;
            guests.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
        });

        guestBox.appendChild(guests);
        guestBox.appendChild(guestsMenu);
        row.appendChild(guestBox);

        var go = make('button', 'h24d-search-go');
        go.type = 'button';
        go.textContent = 'Найти';
        row.appendChild(go);

        block.appendChild(row);

        // Общая точка применения: и календарь, и кнопка «Найти» идут через неё.
        var applyRange = function (from, to) {
            var nights = 1;
            if (to && to > from) { nights = Math.round((to.getTime() - from.getTime()) / 86400000); }

            // Меняем общее состояние: следующие карточки откроются на эти же даты.
            globalSearch.start = from;
            globalSearch.nights = nights;
            // Диапазон выбран заново — якорь полосы переезжает на новый заезд.
            stripAnchor[id] = null;
            stripFirst[id] = true;
            // И прокрутку полосы — в начало: после выбора диапазона человек должен
            // увидеть его первым, а не то место, где полоса стояла до календаря.
            stripScroll[id] = 0;
            globalSearch.adults = Number(guestsValue) || 1;

            userWindow[id] = 0;
            windowIndex[id] = 0;
            fallbackNote[id] = false;
            fallbackDone[id] = false;
            roomsCache[id] = undefined;
        roomsRetried[id] = false;
            priceCache[id] = undefined;
            roomPriceCache[id] = undefined;

            // Старая очередь цен могла ещё идти: без сброса флага новая не запустилась бы,
            // и полоса соседних дат осталась бы с прежними числами.
            priceQueue[id] = false;

            // Пока грузили партию, человек мог долистать: добираем сразу.
            if (ratesMore[id]) { ratesMore[id] = false; window.setTimeout(function () { loadPrices(card); }, 0); }

            if (currentCard === card) { open(card); }

            // Даты — в хранилище и в поля формы: по ним фильтры строят адрес выдачи.
            persistStay();
            publishStay();

            // Список пересчитываем фоном — панель при этом не закрываем: человек продолжает
            // смотреть выбранную гостиницу, а под ним уже новые даты.
            refreshResultsList();
        };

        // Календарь открывается из единого поля диапазона и возвращает готовые даты.
        rangeField.addEventListener('click', function () {
            openPicker(card, 'range', applyRange);
        });

        go.addEventListener('click', function () {
            var current = searchOf(id);
            applyRange(current.start, addDays(current.start, current.nights));
        });

        return block;
    }

    function buildRateStrip(card) {
        var id = hotelIdOf(card);
        if (!id) { return null; }

        var block = make('section', 'h24d-rates');

        // Заголовок и кнопка «назад по датам» в одной строке. Кнопка появляется, когда даты
        // уже сдвинуты: человек выбрал другую дату в полосе, а вернуться к прежним суткам
        // без календаря было нечем.
        var header = make('div', 'h24d-rates-head');

        var title = make('h3', 'h24d-rates-title');
        title.textContent = 'Цены на соседние даты';
        header.appendChild(title);

        var backToDates = prevStay[id];

        if (backToDates) {
            var backBtn = make('button', 'h24d-rates-back');
            backBtn.type = 'button';
            backBtn.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" ' +
                'stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
                '<path d="m14.5 5.5-7 6.5 7 6.5"/></svg><span>Прежние даты</span>';
            backBtn.setAttribute('aria-label',
                'Вернуться к датам ' + formatDayMonth(backToDates.start) + ' — ' +
                formatDayMonth(addDays(backToDates.start, backToDates.nights)));

            backBtn.addEventListener('click', function () {
                globalSearch.start = backToDates.start;
                globalSearch.nights = backToDates.nights;
                globalSearch.adults = backToDates.adults;

                prevStay[id] = null;

                userWindow[id] = 0;
                windowIndex[id] = 0;
                fallbackNote[id] = false;
                fallbackDone[id] = false;
                roomsCache[id] = undefined;
        roomsRetried[id] = false;
                    // Цены окон не сбрасываем: с якорем номер окна означает те же сутки,
                    // и уже показанные цены должны остаться на месте.
                roomPriceCache[id] = undefined;
                priceQueue[id] = false;

                publishStay();
                persistStay();

                if (currentCard === card) { open(card); }
            });

            header.appendChild(backBtn);
        }

        block.appendChild(header);

        var scroller = make('div', 'h24d-rates-scroller');

        var strip = make('div', 'h24d-rates-strip');
        scroller.appendChild(strip);

        var active = activeWindow(id);
        var chosen = userWindowOf(id);
        var stripStart = anchorOf(id);
        var nights = nightCountOf(id);

        for (var i = firstWindowIndex(id); i < RATE_WINDOWS; i++) {
            var isCurrent = (i === active);
            var isUser = (i === chosen);
            // is-user — отдельный класс для оформления: выбранные даты должны читаться
            // с одного взгляда, а не по одной рамке вокруг карточки.
            var cardNode = make('button', 'h24d-rate-card' +
                (isCurrent ? ' is-current' : '') + (isUser ? ' is-user' : ''));
            cardNode.type = 'button';
            cardNode.setAttribute('aria-label',
                'Даты ' + windowRangeLabel(i, stripStart, nights) + ', ' + priceTextFor(id, i));

            if (isUser) {
                var badge = make('span', 'h24d-rate-badge');
                badge.textContent = 'Ваши даты';
                cardNode.appendChild(badge);
            }

            var dates = make('span', 'h24d-rate-dates');
            dates.textContent = windowRangeLabel(i, stripStart, nights);
            cardNode.appendChild(dates);

            var priceNode = make('span', 'h24d-rate-min');
            applyPriceNode(priceNode, id, i);
            cardNode.appendChild(priceNode);

            var days = make('span', 'h24d-rate-days');
            days.textContent = windowWeekdays(i, stripStart, nights);
            cardNode.appendChild(days);

            (function (index) {
                cardNode.addEventListener('click', function () {
                    if (index === activeWindow(id) && !fallbackNote[id]) { return; }
                    // Тап по карточке меняет только выбранное ОКНО: даты поиска остаются
                    // прежними, шкала не сдвигается — предыдущие даты никуда не деваются.
                    // Окно — это смещение от даты поиска (см. windowDates), поэтому номера
                    // и цены ниже считаются уже на эти сутки.
                    // Тап по карточке ПЕРЕНОСИТ заезд на эту дату: она становится «Вашими
                    // датами», номера считаются на неё, поле дат показывает её же.
                    // Шкала при этом не «съезжает» в пустоту: полоса начинается на три окна
                    // раньше заезда (см. firstWindowIndex), поэтому предыдущие даты остаются
                    // слева — ровно так, как на макете владельца.
                    var current = searchOf(id);

                    // Запоминаем, откуда ушли: кнопка «Прежние даты» вернёт обратно.
                    prevStay[id] = {
                        start: current.start,
                        nights: current.nights,
                        adults: current.adults
                    };

                    globalSearch.start = addDays(anchorOf(id), index);
                    // Длину заезда сохраняем: карточка и есть окно такой длины, начинающееся
                    // с этой даты. Раньше здесь стояла единица, и выбор 3–4 ночей сбрасывался
                    // на одну ночь — вместе с ним менялись и цены.
                    globalSearch.nights = current.nights;
                    publishStay();

                    userWindow[id] = index;
                    windowIndex[id] = index;
                    fallbackNote[id] = false;
                    fallbackDone[id] = false;

                    // Цены и номера зависят от дат — кэши сбрасываем.
                    roomsCache[id] = undefined;
                    roomsRetried[id] = false;
                    // Цены окон НЕ сбрасываем: окно теперь привязано к якорю полосы,
                    // и номер окна означает те же сутки. Сброс заставлял ленту грузить всё заново.
                    roomPriceCache[id] = undefined;
                    priceQueue[id] = false;

                    if (currentCard === card) { open(card); }
                });
            })(i);

            strip.appendChild(cardNode);
        }


        // После тапа панель пересобирается, и полоса отматывалась в начало: выбранная
        // Полоса возвращается на то место, где её оставил человек: панель пересобирается
        // на каждый тап и на каждую порцию цен, и без этого прокрутка сбрасывалась в
        // начало — карточки «сдвигались» именно из-за этого.
        strip.addEventListener('scroll', function () {
            stripScroll[id] = strip.scrollLeft;
            // Долистал вправо — просим ещё партию окон (loadPrices увеличит лимит).
            if (strip.scrollLeft + strip.clientWidth >= strip.scrollWidth - 240) {
                // Долистали до края — просим ещё столько же, сколько видно.
                ratesAsked[id] = Math.min(RATE_WINDOWS, (ratesAsked[id] || 0) + visibleWindowCount(card));
                loadPrices(card);
            }
        }, { passive: true });

        window.requestAnimationFrame(function () {
            if (!strip.isConnected) { return; }
            strip.scrollLeft = stripScroll[id] || 0;
        });

        // Затемнение по краям и стрелки: полоса прокручивается, и без них непонятно,
        // что за краем есть ещё даты. Крайние тени и стрелки гаснут у краёв списка.
        var fadeLeft = make('span', 'h24d-rates-fade is-left');
        var fadeRight = make('span', 'h24d-rates-fade is-right');
        scroller.appendChild(fadeLeft);
        scroller.appendChild(fadeRight);

        var prevBtn = make('button', 'h24d-rates-arrow is-prev');
        prevBtn.type = 'button';
        prevBtn.setAttribute('aria-label', 'Предыдущие даты');
        prevBtn.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" ' +
            'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m14.5 5.5-7 6.5 7 6.5"/></svg>';

        var nextBtn = make('button', 'h24d-rates-arrow is-next');
        nextBtn.type = 'button';
        nextBtn.setAttribute('aria-label', 'Следующие даты');
        nextBtn.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" ' +
            'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9.5 5.5 7 6.5-7 6.5"/></svg>';

        scroller.appendChild(prevBtn);
        scroller.appendChild(nextBtn);

        // Шаг — 80% видимой ширины: листать по одной карточке на широком экране долго.
        var shiftStrip = function (direction) {
            var stepPx = Math.max(8.25 * 16, Math.round(strip.clientWidth * 0.8));
            if (strip.scrollBy) {
                strip.scrollBy({ left: direction * stepPx, behavior: 'smooth' });
            } else {
                strip.scrollLeft += direction * stepPx;
            }
        };

        prevBtn.addEventListener('click', function () { shiftStrip(-1); });
        nextBtn.addEventListener('click', function () { shiftStrip(1); });

        var syncStrip = function () {
            var max = strip.scrollWidth - strip.clientWidth;
            var left = strip.scrollLeft;

            prevBtn.hidden = left <= 2;
            nextBtn.hidden = (max <= 2) || (left >= max - 2);

            scroller.classList.toggle('is-at-start', left <= 2);
            scroller.classList.toggle('is-at-end', max <= 2 || left >= max - 2);
        };

        strip.addEventListener('scroll', syncStrip, { passive: true });
        // Первый пересчёт — после вставки в документ, иначе ширина нулевая.
        window.setTimeout(syncStrip, 0);

        // Панель собирается «вслепую» (display: none), а полоса пересобирается и позже —
        // когда приедут цены. В такие моменты ширина ленты ещё нулевая, и стрелка «дальше»
        // оставалась спрятанной навсегда: syncStrip срабатывал один раз и ошибался.
        // Пересчитываем ещё дважды после того, как раскладка устоялась, и следим за шириной.
        window.setTimeout(syncStrip, 150);
        window.setTimeout(syncStrip, 500);

        if (typeof ResizeObserver === 'function') {
            try { new ResizeObserver(syncStrip).observe(strip); } catch (e) { }
        }

        window.addEventListener('resize', syncStrip);

        // Долистали до конца — просим следующую партию дат. Так две недели не стоят
        // четырнадцати запросов при открытии карточки.
        strip.addEventListener('scroll', function () {
            var max = strip.scrollWidth - strip.clientWidth;

            if (max > 0 && strip.scrollLeft >= max - 240) { loadPrices(card); }
        }, { passive: true });

        block.appendChild(scroller);

        return block;
    }

    // ---- Если на выбранные даты мест нет -----------------------------------
    // Тогда показываем номера на ближайшее окно, где места есть, и пишем об этом над
    // списком. Иначе блок номеров пропадал целиком, хотя рядом те же номера продаются.
    function switchWindow(card, id, index, isFallback) {
        windowIndex[id] = index;
        fallbackNote[id] = !!isFallback;
        roomsCache[id] = undefined;
        roomsRetried[id] = false;

        if (currentCard === card) { open(card); }
    }

    function tryFallback(card, id) {
        if (!id || fallbackDone[id]) { return; }

        // Ждём, пока номера именно загрузились и оказались пустыми: null — ещё грузятся.
        if (!roomsCache[id] || !roomsCache[id].length) {
            if (!Array.isArray(roomsCache[id])) { return; }
        } else {
            return;
        }

        var cache = priceCache[id];
        if (!cache) { return; }

        // Ближайшее окно с местами: сначала вперёд, потом назад.
        var base = userWindowOf(id);
        var candidates = [];
        for (var step = 1; step < RATE_WINDOWS; step++) {
            candidates.push(base + step);
            candidates.push(base - step);
        }

        var found = -1;
        for (var i = 0; i < candidates.length; i++) {
            var index = candidates[i];
            if (index < firstWindowIndex(id) || index >= RATE_WINDOWS) { continue; }

            var price = cache[index];
            if (price && price !== 'loading' && price.value) { found = index; break; }
        }

        if (found < 0) { return; }

        fallbackDone[id] = true;
        switchWindow(card, id, found, true);
    }

    // Цены по окнам. Строго по одному запросу за раз, начиная с выбранного окна: шесть
    // параллельных обращений к партнёру подвешивали прокрутку на телефоне. Цены не зависят
    // от выбранного окна, поэтому кэш по индексу окна, а не по гостинице целиком.
    // Сколько окон цен уже запрашивали по этой гостинице: полоса спрашивает партиями.
    // Даты до последнего сдвига: кнопка «Прежние даты» возвращает к ним. Хранится на
    // гостиницу, живёт до перезагрузки страницы.
    var prevStay = {};
    var ratesAsked = {};
    var ratesAutoExtended = {};

    // Полоса «Цены на соседние даты» и календарь спрашивают ОДНО И ТО ЖЕ, когда человек
    // едет на одну ночь: окно полосы — это ровно «день → следующий день». Календарь к
    // этому моменту уже принёс эти цены, поэтому подставляем их в кэш полосы сразу:
    // закрыл календарь — и видишь цены, а не скелетоны с загрузкой.
    //
    // При проживании в две и больше ночей окна полосы другие (3 ночи — это не одна), и
    // такой подстановки быть не может: там цена считается за весь заезд.
    // Цены окон полосы по фактическим датам: ключ — «ночей|дата заезда». Нужен, чтобы при
    // смене дат не спрашивать заново те окна, которые уже известны (они часто совпадают).
    var windowPricesByDates = {};

    // Цены окон хранятся по ДАТЕ заезда, а не по номеру окна. Номер окна — вещь
    // производная: он считается от якоря полосы и меняется, как только заезд переехал.
    // Дата же не меняется никогда, поэтому «Нет номеров» больше не может появиться на
    // сутках, по которым цена уже известна.
    function windowKeyOf(id, index) {
        return isoFromDate(addDays(anchorOf(id), index));
    }

    function priceAt(id, index) {
        var cache = priceCache[id];
        return cache ? cache[windowKeyOf(id, index)] : undefined;
    }

    function setPriceAt(id, index, value) {
        var cache = priceCache[id] || (priceCache[id] = {});
        cache[windowKeyOf(id, index)] = value;
    }
    function windowPriceKey(id, index) {
        var state = searchOf(id);
        var start = addDays(anchorOf(id), index);
        // В ключ входят и гости: цена на двоих и на одного — разные числа, и без этого
        // лента показывала цену за одного, когда человек искал на двоих.
        return state.adults + "|" + state.nights + "|" + isoFromDate(start);
    }

    function rememberWindowPrice(id, index, price) {
        if (price === undefined || price === "loading" || price === "error") { return; }
        var map = windowPricesByDates[id] || (windowPricesByDates[id] = {});
        map[windowPriceKey(id, index)] = price;
    }

    function recallWindowPrice(id, index) {
        var map = windowPricesByDates[id];
        if (!map) { return undefined; }
        return map[windowPriceKey(id, index)];
    }

    function seedPricesFromCalendar(card) {
        var id = hotelIdOf(card);
        var state = searchOf(id);
        var cache = priceCache[id] || (priceCache[id] = {});
        var days = dayPriceMap(id);

        for (var i = firstWindowIndex(id); i < RATE_WINDOWS; i++) {
            if (cache[i] !== undefined && cache[i] !== 'error') { continue; }

            // 1. Цена ЭТОГО окна уже спрашивалась раньше (те же даты и то же число ночей):
            //    после сдвига дат окна часто совпадают, и грузить их заново незачем.
            var known = recallWindowPrice(id, i);
            if (known !== undefined) {
                cache[i] = known;
                updatePriceNode(id, i);
                continue;
            }

            // 2. Календарь спрашивает цены по дням — это ровно окна полосы на одну ночь.
            //    При проживании в две и больше ночей окна другие: там цена за весь заезд,
            //    и дневные цены для неё не годятся.
            if (state.nights !== 1) { continue; }

            var dayPrice = days[dayKey(addDays(state.start, i))];
            if (dayPrice === undefined || dayPrice === 'loading' || dayPrice === 'error') { continue; }

            cache[i] = dayPrice;
            updatePriceNode(id, i);
        }
    }

    // Сколько карточек полосы видно прямо сейчас. По их числу и спрашиваем цены: нет
    // смысла тянуть шесть окон, если на экране помещается два с половиной.
    function visibleWindowCount(card) {
        var strip = panel && panel.querySelector('.h24d-rates-strip');
        if (!strip || !strip.clientWidth) { return RATE_BATCH; }

        var sample = strip.querySelector('.h24d-rate-card');
        var cardWidth = sample ? (sample.offsetWidth + 8) : 150;
        var fit = Math.ceil(strip.clientWidth / cardWidth) + 1;

        return Math.max(2, Math.min(RATE_BATCH, fit));
    }

    function loadPrices(card) {
        var id = hotelIdOf(card);
        if (!id) { return; }
        // Очередь занята — запомним, что просили ещё: иначе прокрутка вправо
        // оставалась без новых цен (вызов просто отбрасывался).
        if (priceQueue[id]) { ratesMore[id] = true; return; }


        // Цена зависит от длины заезда: если ночей стало больше или меньше, старые
        // числа кэша относятся к другому проживанию и показывать их нельзя.
        var currentNights = searchOf(id).nights;
        if (priceNights[id] !== currentNights) {
            priceCache[id] = {};
            priceNights[id] = currentNights;
        }
        var cache = priceCache[id] || (priceCache[id] = {});

        // Календарь мог уже принести цены по этим же суткам (когда едут на одну ночь):
        // подставляем их в кэш полосы до того, как считать очередь запросов.
        seedPricesFromCalendar(card);
        var pending = [];

        // За один заход просим не больше партии: шесть окон сразу, дальше по четыре —
        // когда человек долистал полосу. Все четырнадцать сразу означали бы четырнадцать
        // запросов к партнёру на каждое открытие карточки.
        // Сколько окон спрашивать: ровно столько, сколько видно в полосе, плюс одно
        // в запас. На телефоне это две-три карточки, на компьютере — шесть-семь.
        var limit = Math.min(RATE_WINDOWS, Math.max(visibleWindowCount(card), ratesAsked[id] || 0));
        ratesAsked[id] = limit;

        for (var i = firstWindowIndex(id); i < limit; i++) {
            // error — тоже «ещё не знаем»: окно, у которого запрос не удался, должно быть
            // переспрошено, иначе один таймаут навсегда писал «нет мест» на эти даты.
            if (cache[i] === undefined || cache[i] === 'error') { pending.push(i); }
        }
        if (!pending.length) { return; }

        priceQueue[id] = true;

        var active = activeWindow(id);
        pending.sort(function (a, b) {
            if (a === active) { return -1; }
            if (b === active) { return 1; }
            return a - b;
        });

        var failures = 0;
        var attempts = {};

        var finish = function () {
            priceQueue[id] = false;

            // Остальные окна НЕ добираем автоматически: их спрашивает полоса по прокрутке
            // (см. обработчик scroll в buildRateStrip). Иначе открытие карточки тянуло все
            // четырнадцать окон, включая те, что человек никогда не увидит.

            // Последняя попытка подбора: цены по окнам уже известны, и если раньше
            // решение принять было нельзя (номера ещё грузились), сейчас самое время.
            tryFallback(card, id);
        };

        var step = function () {
            if (!pending.length) { finish(); return; }
            if (!panel || currentCard !== card) { finish(); return; }

            var index = pending.shift();
            cache[index] = 'loading';

            getJson(offerUrl(id, index), 15000)
                .then(function (data) {
                    var rooms = data && data.rooms;
                    var complete = !data || data.complete !== false;

                    // complete: false значит «партнёр отдал не всё». Пустой список при этом
                    // ещё не «нет мест» — окно переспросим, а не напишем неправду.
                    if ((!rooms || !rooms.length) && !complete) {
                        attempts[index] = (attempts[index] || 0) + 1;

                        if (attempts[index] < 3) {
                            delete cache[index];
                            pending.push(index);
                            window.setTimeout(step, 1200);
                            return;
                        }
                    }

                    var windowPrice = minOfferPrice(rooms);

                    // Пустое окно при полном ответе — тоже переспрашиваем один раз:
                    // партнёр отвечает пустым списком на серии запросов по разным датам,
                    // а «нет мест» на карточке после этого просто неправда. Сервер
                    // повторяет сам (см. FetchPartnerJson), но под серией окон сдаётся и он.
                    if (windowPrice === null && complete && !attempts[index]) {
                        attempts[index] = 1;
                        delete cache[index];
                        updatePriceNode(id, index);
                        pending.push(index);
                        window.setTimeout(step, 2500);
                        return;
                    }

                    cache[index] = windowPrice;

                        // Цену окна помним по ФАКТИЧЕСКИМ датам, а не по номеру окна:
                        // после смены дат окно с тем же номером — уже другие сутки. С датами
                        // же совпадающие окна находятся сразу, и полоса не грузит их заново.
                        rememberWindowPrice(id, index, windowPrice);

                    // Цены по номерам запоминаем отдельно: по ним считается динамика
                    // в блоке «Номера и цены» (см. updateRoomTrends).
                    var roomsMap = roomPriceCache[id] || (roomPriceCache[id] = {});
                    roomsMap[index] = roomMinPrices(data && data.rooms);

                    updatePriceNode(id, index);
                    updateRoomTrends(id);

                    // Как только стало видно окно с местами — проверяем, не пора ли
                    // показать номера на него вместо пустых «ваших дат».
                    tryFallback(card, id);

                    // Пауза перед следующим окном: подряд идущие запросы по разным датам
                    // партнёр встречает пустым ответом, а он у нас означает «нет мест».
                    window.setTimeout(step, PRICE_GAP_MS);
                })
                .catch(function (error) {
                    updatePriceNode(id, index);
                    failures++;

                    // Отказ по частоте (429) — это НЕ «нет мест». Возвращаем окно в очередь
                    // и ждём: иначе полоса честно сообщала бы «нет мест» там, где цены
                    // просто не успели спросить.
                    if (errorStatus(error) === 429) {
                        attempts[index] = (attempts[index] || 0) + 1;

                        // Три вежливые попытки — дальше молчим: писать «нет мест» нельзя,
                        // это неправда, а держать очередь вечно тоже нельзя.
                        if (attempts[index] >= 3) {
                            cache[index] = 'error';
                            updatePriceNode(id, index);
                            window.setTimeout(step, PRICE_GAP_MS);
                            return;
                        }

                        delete cache[index];
                        pending.push(index);
                        window.setTimeout(step, 1500);
                        return;
                    }

                    // Прочие сбои (таймаут, 5xx, сеть) — это НЕ «нет мест». Пробуем ещё раз,
                    // а если и он не удался, ставим 'error': полоса покажет «…» и окно
                    // переспросится при следующей загрузке, но неправды на карточке не будет.
                    attempts[index] = (attempts[index] || 0) + 1;

                    if (attempts[index] < 2) {
                        delete cache[index];
                        pending.push(index);
                        window.setTimeout(step, 1200);
                        return;
                    }

                    cache[index] = 'error';
                    updatePriceNode(id, index);

                    // Два провала подряд — партнёр или сеть лежат. Не держим страницу
                    // оставшимися запросами: помечаем их «не спросили» и выходим.
                    if (failures >= 2) {
                        while (pending.length) {
                            var rest = pending.shift();
                            cache[rest] = 'error';
                            updatePriceNode(id, rest);
                        }
                        finish();
                        return;
                    }

                    step();
                });
        };

        step();
    }

    // Скелетон блока номеров: пока ответ партнёра не пришёл, показываем форму будущего
    // блока вместо пустоты. Иначе панель прыгала: сначала ничего, потом сразу готовый список.
    function buildRoomsSkeleton() {
        var block = make('section', 'h24d-rooms h24d-rooms--loading');
        block.setAttribute('aria-hidden', 'true');

        // Настоящий заголовок: без него скелетон читался как случайные серые полосы.
        var skeletonTitle = make('h3', 'h24d-rooms-title');
        skeletonTitle.textContent = 'Номера и цены';
        block.appendChild(skeletonTitle);

        block.appendChild(make('div', 'h24d-skel h24d-skel-line is-note'));

        for (var i = 0; i < 2; i++) {
            var roomCard = make('div', 'h24d-room');
            roomCard.appendChild(make('div', 'h24d-skel h24d-skel-line is-room'));
            roomCard.appendChild(make('div', 'h24d-skel h24d-skel-line is-meta'));

            var strip = make('div', 'h24d-room-photos');
            for (var p = 0; p < 3; p++) {
                strip.appendChild(make('div', 'h24d-skel h24d-skel-photo'));
            }
            roomCard.appendChild(strip);

            roomCard.appendChild(make('div', 'h24d-skel h24d-skel-line is-price'));
            block.appendChild(roomCard);
        }

        return block;
    }

    // Блок «Номера и цены»: все номера, у которых есть тарифы. У каждого — площадь,
    // кровати и до трёх тарифов (цена, питание, условия отмены). Схема hotels/hotel/offers.
    // Клик по фотографии (гостиницы или номера) ведёт к партнёру. Ссылка — та же, что у
    // кнопки «Открыть страницу отеля», а цель Метрики отправляем прямую — travel_yandex,
    // ровно как в landing.js при уходе к партнёру.
    // ---- Карта Яндекса по требованию ---------------------------------------
    // Тот же ключ, что на остальных страницах сайта (Chata.aspx, hotel-booking.js,
    // PartCities.aspx и карты-фуллскрин). Скрипт подключается один раз и только когда
    // вкладку «Карта» действительно открыли.
    var YMAPS_KEY = 'f4c1980d-6b6d-4195-adb1-cadd74595273';
    var ymapsLoading = false;
    var ymapsWaiters = [];
    var mapInstance = null;

    function withYmaps(callback) {
        if (window.ymaps && window.ymaps.Map) { callback(); return; }

        ymapsWaiters.push(callback);
        if (ymapsLoading) { return; }
        ymapsLoading = true;

        var script = document.createElement('script');
        script.src = 'https://api-maps.yandex.ru/2.1/?coordorder=latlong&lang=ru-RU&csp=true&apikey=' + YMAPS_KEY;

        script.onload = function () {
            if (!window.ymaps || !window.ymaps.ready) { ymapsLoading = false; return; }

            window.ymaps.ready(function () {
                var waiters = ymapsWaiters.slice();
                ymapsWaiters.length = 0;

                for (var i = 0; i < waiters.length; i++) {
                    try { waiters[i](); } catch (e) { }
                }
            });
        };

        script.onerror = function () {
            // Сеть подвела — снимаем ожидание, вкладка останется пустой, но панель жива.
            ymapsLoading = false;
            ymapsWaiters.length = 0;
        };

        document.head.appendChild(script);
    }

    // Подставить выбранные даты и гостей в адрес партнёра. Повторяет серверный
    // HotelsCommon.WithYandexStay: у Яндекса это checkinDate/checkoutDate/adults, у
    // Островка свои имена и формат — чужие параметры туда не подмешиваем.
    // Наша страница гостиницы понимает checkin/checkout/adults.
    function withStayDates(href, state) {
        if (!href || !state) { return href; }

        var checkin = isoFromDate(state.start);
        var checkout = isoFromDate(addDays(state.start, state.nights));
        var adults = String(state.adults || 1);

        var hotelAt = href.indexOf('/hotel/');
        if (hotelAt >= 0 && href.indexOf('travel.yandex.ru') < 0) {
            var ownBase = href.split('#')[0].split('?')[0];
            return ownBase + '?checkin=' + checkin + '&checkout=' + checkout + '&adults=' + adults;
        }

        if (href.indexOf('travel.yandex.ru') < 0) { return href; }

        var fragment = '';
        var head = href;

        var hashAt = head.indexOf('#');
        if (hashAt >= 0) {
            fragment = head.substring(hashAt);
            head = head.substring(0, hashAt);
        }

        var query = '';
        var askAt = head.indexOf('?');
        if (askAt >= 0) {
            query = head.substring(askAt + 1);
            head = head.substring(0, askAt);
        }

        // Старые значения этих трёх параметров убираем, остальное (партнёрская метка,
        // erid) сохраняем как есть.
        var kept = [];
        if (query) {
            var pairs = query.split('&');
            for (var i = 0; i < pairs.length; i++) {
                if (!pairs[i]) { continue; }

                var name = pairs[i].split('=')[0].toLowerCase();
                if (name === 'checkindate' || name === 'checkoutdate' || name === 'adults') { continue; }

                kept.push(pairs[i]);
            }
        }

        if (head.charAt(head.length - 1) !== '/') { head += '/'; }

        kept.push('checkinDate=' + checkin);
        kept.push('checkoutDate=' + checkout);
        kept.push('adults=' + adults);

        return head + '?' + kept.join('&') + fragment;
    }

    // ---- Обновление списка гостиниц под новые даты --------------------------
    // Страницы выдачи и лендинги принимают даты параметрами checkin/checkout/adults.
    // После смены дат в карточке список надо пересчитать, иначе он остаётся на старых
    // сутках и человек видит цены, которых уже нет.

    function hasResultCards() {
        return !!document.querySelector('.hotel-card');
    }

    // Подставляет выбранные даты в адрес текущей страницы, сохраняя прочие параметры.
    function withSearchDates(base) {
        var state = searchOf();

        var checkin = isoFromDate(state.start);
        var checkout = isoFromDate(addDays(state.start, state.nights));
        var adults = String(state.adults || 1);

        var hash = '';
        var hashAt = base.indexOf('#');
        if (hashAt >= 0) {
            hash = base.substring(hashAt);
            base = base.substring(0, hashAt);
        }

        var askAt = base.indexOf('?');
        var path = askAt >= 0 ? base.substring(0, askAt) : base;
        var query = askAt >= 0 ? base.substring(askAt + 1) : '';

        var kept = [];
        if (query) {
            var pairs = query.split('&');
            for (var i = 0; i < pairs.length; i++) {
                if (!pairs[i]) { continue; }

                var name = pairs[i].split('=')[0].toLowerCase();
                if (name === 'checkin' || name === 'checkout' || name === 'adults') { continue; }

                kept.push(pairs[i]);
            }
        }

        kept.push('checkin=' + checkin);
        kept.push('checkout=' + checkout);
        kept.push('adults=' + adults);

        return path + '?' + kept.join('&') + hash;
    }

    // Пересчитать список ФОНОМ: панель остаётся открытой, адрес и прокрутка не меняются.
    // Полный переход не годится — он закрыл бы карточку, из которой человек только что
    // выбрал даты. Если у страницы нет ajaxNavigate, просто ничего не делаем.
    // Адрес выдачи подписан (SearchUrlSignature): на /online в строке запроса есть sig, и
    // подпись покрывает даты с числом гостей. Подменить их в адресе нельзя — сервер увидит
    // несовпадение и уведёт на главную. Это и был «редирект при смене гостей».
    function hasSignedSearch() {
        return /(?:^|[?&])sig=/.test(location.search || '');
    }

    // Новая подпись для изменённых суток: ручка проверяет подпись присланного адреса и
    // возвращает готовую строку запроса. Пустой ответ — подпись не выдали; тогда список не
    // трогаем вовсе, потому что запрос с неверной подписью увёл бы на главную.
    function requestSignedListQuery(done) {
        var body = 'q=' + encodeURIComponent(location.search || '') +
            '&checkin=' + encodeURIComponent(isoFromDate(globalSearch.start)) +
            '&checkout=' + encodeURIComponent(isoFromDate(addDays(globalSearch.start, globalSearch.nights))) +
            '&adults=' + encodeURIComponent(String(globalSearch.adults || 1));

        postJson('/searchsign.ashx', body, 8000).then(function (data) {
            done((data && data.ok && data.query) ? String(data.query) : '');
        }, function () {
            done('');
        });
    }

    function navigateList(url) {
        try {
            // false — не менять адрес, true — не прыгать к списку.
            window.ajaxNavigate(url, false, true);
        } catch (e) {
            return;
        }

        // #ajaxRegion перерисовывается, и карточка, на которой открыта панель, отсоединяется
        // от документа. Привязываем панель к новой карточке с тем же id: иначе следующие
        // запросы (номера, фото) искали бы ссылку в мёртвом узле.
        window.setTimeout(rebindCurrentCard, 900);
    }

    function refreshResultsList() {
        if (!hasResultCards()) { return; }
        if (typeof window.ajaxNavigate !== 'function') { return; }

        if (hasSignedSearch()) {
            requestSignedListQuery(function (query) {
                if (query) { navigateList(location.pathname + '?' + query); }
            });

            return;
        }

        navigateList(withSearchDates(location.pathname + location.search));
    }

    function rebindCurrentCard() {
        // Список перерисовался — в его полях и кнопках могли остаться прежние даты.
        persistStay();

        if (!panel || !panel.classList.contains('is-open') || !currentCard) { return; }

        var id = hotelIdOf(currentCard);
        if (!id) { return; }

        var fresh = document.querySelector('.hotel-card[data-hotel-id="' + id + '"]');
        if (fresh) { currentCard = fresh; }
    }

    // Даты для страницы: сайт хранит выбранные сутки в localStorage (hotel24:stay) и читает
    // их на лендинге, а фильтры и сортировка строят адрес из скрытых полей формы поиска.
    // Обновляем и хранилище, и поля — иначе фильтры уводили бы выдачу на прежние даты.
    function persistStay() {
        var state = searchOf();

        var stay = {
            checkin: isoFromDate(state.start),
            checkout: isoFromDate(addDays(state.start, state.nights)),
            adults: String(state.adults || 1)
        };

        try {
            window.localStorage.setItem('hotel24:stay', JSON.stringify({
                checkin: stay.checkin,
                checkout: stay.checkout,
                adults: stay.adults,
                savedAt: new Date().toISOString().slice(0, 10)
            }));
        } catch (e) {
            // Приватное окно или запрет на данные сайта — выбор просто не переживёт переход.
        }

        var names = ['checkin', 'checkout', 'adults'];
        for (var i = 0; i < names.length; i++) {
            var name = names[i];

            var fields = document.querySelectorAll('input[name="' + name + '"], select[name="' + name + '"]');
            for (var f = 0; f < fields.length; f++) { fields[f].value = stay[name]; }

            // Кнопки вроде «Следим за ценой» держат даты в data-атрибутах.
            var holders = document.querySelectorAll('[data-' + name + ']');
            for (var h = 0; h < holders.length; h++) {
                holders[h].setAttribute('data-' + name, stay[name]);
            }
        }
    }

    // Знак «Яндекс Путешествия» для кнопки брони: красный кружок с «Я» и глобус.
    // Рисуем сами, а не берём картинку со стороны: не зависим от чужих адресов, а масштаб
    // задаётся кнопкой. Внешний вид — узнаваемый знак, не копия логотипа.
    function travelLogoMark() {
        // Кружки раздвинуты: они касаются, но не наезжают друг на друга — в кнопке
        // наложение читалось как одна мутная клякса.
        return '<svg class="h24d-cta-logo" viewBox="0 0 46 24" fill="none" aria-hidden="true">' +
            '<circle cx="11" cy="12" r="11" fill="#fc3f1d"/>' +
            '<text x="11" y="17.5" text-anchor="middle" font-family="Arial, Helvetica, sans-serif" ' +
                'font-size="15" font-weight="700" fill="#ffffff">Я</text>' +
            '<circle cx="34" cy="12" r="11" fill="#7b61ff"/>' +
            '<path d="M26.2 6.6c2.2-1.7 5.1-.7 6.3 1.4.9 1.5-.2 3.3-2 3.5-2.7.3-4.3-1-5.1-2.7-.4-.8-.1-1.7.8-2.2Z" fill="#ffd400"/>' +
            '<path d="M33 15.2c1.9-1 4.3-.2 5.1 1.7.5 1.2-.4 2.7-1.9 2.8-1.7.2-3.5-.9-4-2.5-.2-.7 0-1.5.8-2Z" fill="#ffd400"/>' +
            '</svg>';
    }

    // ---- Цена тарифа со скидкой --------------------------------------------
    // Скидка приходит в самом предложении, отдельным полем:
    //   offer.price    = { value, currency }
    //   offer.discount = { strikethrough_price, percent }
    // Ручка брони для этого не нужна: всё уже в ответе hotels/hotel/offers.
    function ratePriceHtml(offer) {
        var html = formatMoney(offer && offer.price) || '—';

        var price = offer && offer.price ? Number(offer.price.value) : 0;
        var before = offer && offer.discount ? Number(offer.discount.strikethrough_price) : 0;

        if (!price || !before || before <= price) { return html; }

        var percent = offer.discount.percent ? Number(offer.discount.percent) : 0;
        if (!percent) { percent = (before - price) / before * 100; }

        html += ' <s class="h24d-rate-old">' +
                formatMoney({ value: before, currency: offer.price.currency }) + '</s>';

        // Процент показываем как у партнёра (14,5), но без хвоста из нулей.
        if (percent >= 1) {
            var shown = Math.round(percent * 10) / 10;
            html += '<span class="h24d-rate-discount">−' +
                    String(shown).replace('.', ',') + '%</span>';
        }

        return html;
    }

    function goToPartner(link, card) {
        if (!link) { return; }

        var href = link.getAttribute('href');
        if (!href) { return; }

        // Города с собственной страницей гостиницы: это переход внутри сайта, цель «ушёл
        // к партнёру» на нём считаться не должна. Навигацию делает обычный клик по ссылке.
        if (link.hasAttribute('data-no-ajax')) {
            link.click();
            return;
        }

        // Цель Метрики — ровно как в landing.js при уходе к партнёру.
        if (typeof ym === 'function') {
            ym(9288445, 'reachGoal', 'travel_yandex');
        }

        if (link.getAttribute('target') === '_blank') {
            window.open(href, '_blank', 'noopener');
        } else {
            window.location.href = href;
        }
    }

    // Питание включено: «завтрак», «полупансион», «всё включено», «полный пансион».
    // Негативные формулировки («без питания», «завтрак не включён») не подсвечиваем —
    // иначе зелёным горело бы как раз то, чего в тарифе нет.
    function isMealIncluded(mealName) {
        var text = String(mealName || '').toLowerCase();
        if (!text) { return false; }
        if (text.indexOf('без ') >= 0) { return false; }
        if (text.indexOf('не включ') >= 0) { return false; }

        return text.indexOf('завтрак') >= 0 ||
               text.indexOf('питание') >= 0 ||
               text.indexOf('полупансион') >= 0 ||
               text.indexOf('пансион') >= 0 ||
               text.indexOf('всё включено') >= 0 ||
               text.indexOf('все включено') >= 0;
    }

    // Прогрев соединения с партнёром: dns-prefetch + preconnect на хосты Travel и
    // редиректора. Делается один раз за сессию и НИЧЕГО не открывает — сам переход
    // по-прежнему происходит только по клику. Так первый клик не ждёт DNS и TLS.
    var partnerWarmed = false;

    function warmPartnerHosts() {
        if (partnerWarmed) { return; }
        partnerWarmed = true;

        var hosts = ['https://travel.yandex.ru', 'https://xredirect.yandex.ru'];

        for (var i = 0; i < hosts.length; i++) {
            addHeadLink('dns-prefetch', hosts[i]);
            addHeadLink('preconnect', hosts[i]);
        }
    }

    function addHeadLink(rel, href) {
        var link = document.createElement('link');
        link.rel = rel;
        link.href = href;
        document.head.appendChild(link);
    }

    // ---- Удобства ----------------------------------------------------------
    // Сетка «иконка + подпись», как в образце владельца. Отдельного набора иконок от
    // партнёра нет, поэтому вид значка выбираем по ключевому слову в названии удобства,
    // а всё неопознанное получает нейтральную галочку.
    var AMENITY_VISIBLE = 9;

    var AMENITY_ICON_PATHS = {
        wifi: '<path d="M3 8.5a15 15 0 0 1 18 0"/><path d="M6 12a10.5 10.5 0 0 1 12 0"/><path d="M8.5 15.2a6 6 0 0 1 7 0"/><circle cx="12" cy="18.5" r="1"/>',
        parking: '<rect x="3.5" y="3.5" width="17" height="17" rx="3.5"/><path d="M9.5 16.5v-9h3.2a2.9 2.9 0 0 1 0 5.8H9.5"/>',
        food: '<path d="M6 3v7a2 2 0 0 0 4 0V3"/><path d="M8 10v11"/><path d="M16 3c1.6 1.8 2.4 3.7 2.4 5.8 0 1.9-1 3.2-2.4 3.4V21"/>',
        pool: '<path d="M3 17c1.6 1.2 2.7 1.2 4.2 0s2.7-1.2 4.2 0 2.7 1.2 4.2 0 2.7-1.2 4.2 0"/><path d="M3 21c1.6 1.2 2.7 1.2 4.2 0s2.7-1.2 4.2 0 2.7 1.2 4.2 0 2.7-1.2 4.2 0"/><path d="M8 3v8M8 7h8V3"/>',
        transfer: '<rect x="3" y="8" width="18" height="8" rx="2"/><path d="M6 16v2M18 16v2"/><circle cx="7" cy="12" r="1"/><circle cx="17" cy="12" r="1"/>',
        fitness: '<path d="M4 9v6M7 7v10M17 7v10M20 9v6M7 12h10"/>',
        lift: '<rect x="6" y="3" width="12" height="18" rx="2"/><path d="M12 3v18M9.5 7.5 11 9M14.5 16.5 13 15"/>',
        luggage: '<rect x="5" y="7" width="14" height="13" rx="2"/><path d="M9 7V5a2 2 0 0 1 2-2h2a2 2 0 0 1 2 2v2"/><path d="M10 11v5M14 11v5"/>',
        laundry: '<rect x="4" y="3" width="16" height="18" rx="3"/><circle cx="12" cy="14" r="4"/><path d="M8 7h.01M11 7h.01"/>',
        climate: '<path d="M12 3v18M4.5 7.5l15 9M19.5 7.5l-15 9"/>',
        desk: '<circle cx="12" cy="7" r="2.5"/><path d="M5 21v-3a7 7 0 0 1 14 0v3"/>',
        pet: '<circle cx="7" cy="9" r="1.6"/><circle cx="12" cy="7" r="1.6"/><circle cx="17" cy="9" r="1.6"/><path d="M8 17c0-2.2 1.8-4 4-4s4 1.8 4 4c0 1.6-1.4 2.2-4 2.2S8 18.6 8 17Z"/>',
        general: '<circle cx="12" cy="12" r="8"/><path d="m8.5 12 2.5 2.5 4.5-5"/>'
    };

    function amenityIconKey(name) {
        var text = String(name || '').toLowerCase();

        if (text.indexOf('wi-fi') >= 0 || text.indexOf('wifi') >= 0 || text.indexOf('интернет') >= 0) { return 'wifi'; }
        if (text.indexOf('парков') >= 0) { return 'parking'; }
        if (text.indexOf('бассейн') >= 0) { return 'pool'; }
        if (text.indexOf('трансфер') >= 0 || text.indexOf('аэропорт') >= 0) { return 'transfer'; }
        if (text.indexOf('фитнес') >= 0 || text.indexOf('тренаж') >= 0 || text.indexOf('спортзал') >= 0) { return 'fitness'; }
        if (text.indexOf('лифт') >= 0) { return 'lift'; }
        if (text.indexOf('багаж') >= 0) { return 'luggage'; }
        if (text.indexOf('прачечн') >= 0 || text.indexOf('стирк') >= 0 || text.indexOf('химчистк') >= 0) { return 'laundry'; }
        if (text.indexOf('кондиционер') >= 0 || text.indexOf('климат') >= 0 || text.indexOf('отоплен') >= 0) { return 'climate'; }
        if (text.indexOf('завтр') >= 0 || text.indexOf('ресторан') >= 0 || text.indexOf('кафе') >= 0 ||
            text.indexOf('питание') >= 0 || text.indexOf('бар') >= 0 || text.indexOf('кухн') >= 0) { return 'food'; }
        if (text.indexOf('животн') >= 0 || text.indexOf('питомц') >= 0) { return 'pet'; }
        if (text.indexOf('регистрац') >= 0 || text.indexOf('ресепшн') >= 0 || text.indexOf('круглосуточ') >= 0) { return 'desk'; }

        return 'general';
    }

    function amenityItem(name) {
        var item = make('div', 'h24d-amen-item');

        var icon = make('span', 'h24d-amen-icon');
        icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" ' +
            'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
            (AMENITY_ICON_PATHS[amenityIconKey(name)] || AMENITY_ICON_PATHS.general) + '</svg>';
        item.appendChild(icon);

        var label = make('span', 'h24d-amen-text');
        label.textContent = name;
        item.appendChild(label);

        return item;
    }

    // Сырой ответ GET /hotels/hotel/ — берём удобства прямо из него: там
    // amenities.groups[].amenities[] с флагом is_important, и он нужен, чтобы показать
    // главное первым. У серверной карточки удобства разложены по своим полям, но флаг
    // важности теряется.
    var detailsCache = {};

    function loadHotelDetails(card) {
        var id = hotelIdOf(card);
        if (!id || detailsCache[id] !== undefined) { return; }

        detailsCache[id] = null;

        getJson('/yandexapi.ashx?path=' + encodeURIComponent('hotels/hotel') +
                '&query=' + encodeURIComponent('hotel_id=' + id), 9000)
            .then(function (data) {
                detailsCache[id] = (data && data.amenities) ? data : null;
                if (currentCard === card && panel && panel.classList.contains('is-open')) {
                    refreshFeatureRatings(card);
                    refreshAmenities(card);
                    refreshLocation(card);
                    refreshWalk(card);
                }
            })
            .catch(function () { detailsCache[id] = null; });
    }

    // Удобства: сначала важные (is_important), затем остальные; дубли отброшены.
    // Если сырой ответ не пришёл, берём серверную карточку — там ключи в PascalCase.
    function amenityNames(card) {
        var id = hotelIdOf(card);
        var raw = detailsCache[id];
        var api = hotelCache[id];
        var important = [];
        var rest = [];

        if (raw && raw.amenities && raw.amenities.groups) {
            var groups = raw.amenities.groups;
            for (var g = 0; g < groups.length; g++) {
                var list = (groups[g] && groups[g].amenities) || [];
                for (var a = 0; a < list.length; a++) {
                    var item = list[a] || {};
                    if (!item.name) { continue; }
                    if (String(item.id || '').toUpperCase() === 'UNKNOWN') { continue; }
                    (item.is_important ? important : rest).push(item.name);
                }
            }
        }

        if (!important.length && !rest.length && api && api.AmenityGroups) {
            for (var g2 = 0; g2 < api.AmenityGroups.length; g2++) {
                var list2 = (api.AmenityGroups[g2] && api.AmenityGroups[g2].Amenities) || [];
                for (var a2 = 0; a2 < list2.length; a2++) {
                    var item2 = list2[a2] || {};
                    if (!item2.Name || item2.Id === 'UNKNOWN') { continue; }
                    rest.push(item2.Name);
                }
            }
        }

        var names = [];
        var pushAll = function (list) {
            for (var i = 0; i < list.length; i++) {
                if (names.indexOf(list[i]) < 0) { names.push(list[i]); }
            }
        };

        pushAll(important);
        pushAll(rest);

        return names;
    }

    // ---- Описание гостиницы от модели ---------------------------------------
    // Текст пишет серверная ручка /hotelabout.ashx (модель Gemini через Cloud.ru; ключ
    // живёт на сервере, в браузер не попадает). Здесь только показ: блок скрыт, пока
    // ответ не пришёл, и не появляется вовсе, если текста нет.
    //
    // Кэш в памяти страницы обязателен: панель перерисовывается при смене дат, и без
    // него каждый выбор даты тянул бы описание заново.
    var aboutCache = {};

    // Факты для описания: только то, что панель знает сама. Ничего не выдумываем —
    // если данных мало, функция вернёт пустую строку и описания не будет.
    function hotelAboutFacts(card) {
        var id = hotelIdOf(card);
        var api = hotelCache[id] || null;
        var details = detailsCache[id] || null;

        var parts = [];
        var name = plainText(card.querySelector('.hotel-name')) || (api && api.Name) || '';
        if (name) { parts.push('Название: ' + name); }

        var stars = plainText(card.querySelector('.stars')) || (api && api.Stars) || '';
        if (stars) { parts.push('Звёзд: ' + stars); }

        var type = plainText(card.querySelector('.hotel-type')) || '';
        if (type) { parts.push('Тип: ' + type); }

        var city = plainText(card.querySelector('.hotel-city')) || '';
        if (city) { parts.push('Город: ' + city); }

        var address = '';
        if (details && details.location && details.location.address) {
            address = String(details.location.address);
        } else if (api && api.Address) {
            address = String(api.Address);
        }
        if (address) { parts.push('Адрес: ' + address); }

        var rating = plainText(card.querySelector('.rating-pill')) || (api && api.Rating) || '';
        if (rating) { parts.push('Оценка гостей: ' + rating); }

        var reviews = (api && api.ReviewCount) || (details && details.total_review_count) || '';
        if (reviews) { parts.push('Отзывов: ' + reviews); }

        var amen = amenityNames(card) || [];
        if (amen.length) { parts.push('Удобства: ' + amen.slice(0, 12).join(', ')); }

        // Названия и города достаточно, чтобы рассказывать: без них не начинаем.
        if (!name && !address) { return ''; }

        return parts.join('; ');
    }

    function loadHotelAbout(card, block) {
        var id = hotelIdOf(card);
        if (!id || !block) { return; }

        var render = function (text, note) {
            if (!text) {
                if (block.parentNode) { block.parentNode.removeChild(block); }
                return;
            }

            block.innerHTML = '';

            var title = make('h3', 'h24d-about-title');
            title.textContent = 'Об гостинице';
            block.appendChild(title);

            var body = make('p', 'h24d-about-text');
            body.textContent = text;
            block.appendChild(body);

            if (note) {
                var noteNode = make('p', 'h24d-about-note');
                noteNode.textContent = note;
                block.appendChild(noteNode);
            }

            block.hidden = false;
        };

        if (aboutCache[id] !== undefined) {
            render(aboutCache[id].text, aboutCache[id].note);
            return;
        }

        // Факты собираем здесь, а не на сервере: панель их уже знает и показывает, а
        // серверный поход за теми же данными к партнёру был вторым запросом на каждое
        // описание. Если фактов мало — модель не спрашиваем вовсе.
        var facts = hotelAboutFacts(card);
        if (!facts) {
            aboutCache[id] = { text: '', note: '' };
            if (block.parentNode) { block.parentNode.removeChild(block); }
            return;
        }

        // Факты уходят в теле POST, а не в адресе: в %-кодировке они занимают 2–5 КБ, а
        // IIS отдаёт 404 на строку запроса длиннее 2048 символов — описания не было вовсе,
        // и в консоли висело «404 /hotelabout.ashx».
        postJson('/hotelabout.ashx',
                 'hotel_id=' + encodeURIComponent(id) +
                 '&facts=' + encodeURIComponent(facts), 15000)
            .then(function (data) {
                var payload = (data && data.ok && data.text)
                    ? { text: String(data.text), note: String(data.note || '') }
                    : { text: '', note: '' };

                aboutCache[id] = payload;
                render(payload.text, payload.note);
            })
            .catch(function () {
                // Сбой — не повод показывать пустую рамку: блока просто не будет.
                aboutCache[id] = { text: '', note: '' };
                if (block.parentNode) { block.parentNode.removeChild(block); }
            });
    }

    // ---- Пилюля «пешком до метро» ------------------------------------------
    // Ближайшая станция метро из location_features[], цвет точки — цвет линии.
    // Время считаем по шагу 80 м/мин (обычный пешеходный), меньше минуты не показываем.
    function buildWalkPill(card, existingDistance) {
        var raw = detailsCache[hotelIdOf(card)];
        if (!raw || !raw.location_features) { return null; }

        var best = null;
        for (var i = 0; i < raw.location_features.length; i++) {
            var feature = raw.location_features[i] || {};
            if (String(feature.type || '').toUpperCase() !== 'METRO') { continue; }
            if (!feature.name) { continue; }

            var distance = Number(feature.distance_meters) || 0;
            if (!distance) { continue; }
            if (best && distance >= best.distance) { continue; }

            best = {
                name: feature.name,
                distance: distance,
                color: (feature.metro_line && feature.metro_line.color) || ''
            };
        }

        if (!best) { return null; }

        // На лендинге уже есть расстояние до той же станции («6 мин. пешк. до 1-й
        // Амбулаторный проезд») — второй раз о том же не пишем.
        if (existingDistance &&
            existingDistance.toLowerCase().indexOf(best.name.toLowerCase()) >= 0) {
            return null;
        }

        var pill = make('p', 'h24d-walk');

        var dot = make('span', 'h24d-walk-dot');
        if (best.color) { dot.style.background = best.color; }
        pill.appendChild(dot);

        var minutes = Math.max(1, Math.round(best.distance / 80));

        var text = make('span', 'h24d-walk-text');
        text.textContent = minutes + ' мин. пешк. до ' + best.name;
        pill.appendChild(text);

        return pill;
    }

    function refreshWalk(card) {
        if (!panel || currentCard !== card) { return; }

        var box = panel.querySelector('.h24d-text');
        if (!box) { return; }

        var existing = box.querySelector('.h24d-walk');
        var fresh = buildWalkPill(card);

        if (existing) {
            if (fresh) { box.replaceChild(fresh, existing); }
            else { box.removeChild(existing); }
            return;
        }

        if (fresh) { box.appendChild(fresh); }
    }

    // Общая подмена блока на месте: приходит ответ — меняем только свой раздел, не
    // перерисовывая панель (иначе сбрасывалась бы прокрутка и перезагружались фото).
    function refreshBlock(card, selector, build) {
        if (!panel || currentCard !== card) { return; }

        var fresh = build();
        var existing = panel.querySelector(selector);

        if (existing) {
            if (fresh) { existing.parentNode.replaceChild(fresh, existing); }
            else { existing.parentNode.removeChild(existing); }
            return;
        }

        if (!fresh) { return; }

        var foot = panel.querySelector('.h24d-foot');
        if (foot && foot.parentNode === panel) { panel.insertBefore(fresh, foot); }
        else { panel.appendChild(fresh); }
    }

    function refreshAmenities(card) {
        refreshBlock(card, '.h24d-amen', function () { return buildAmenities(card); });
    }

    function refreshFeatureRatings(card) {
        refreshBlock(card, '.h24d-feel', function () { return buildFeatureRatings(card); });
    }

    // ---- «Что понравилось гостям» -------------------------------------------
    // Источник — ratings.feature_ratings в ответе /hotels/hotel:
    //   { name: "Питание", positive_percent: 100 }
    // и teaser — готовая фраза Яндекса вида «100% гостей понравилось питание».
    // Пока ответ не приехал, блок не показывается: пустые полоски хуже их отсутствия.
    function featureRatingRows(card) {
        var id = hotelIdOf(card);
        var raw = detailsCache[id];
        var api = hotelCache[id];
        var rows = [];

        if (raw && raw.ratings && raw.ratings.feature_ratings) {
            var list = raw.ratings.feature_ratings;
            for (var i = 0; i < list.length; i++) {
                var item = list[i] || {};
                var value = Number(item.positive_percent);
                if (!item.name || !value) { continue; }
                rows.push({ name: item.name, percent: Math.max(0, Math.min(100, Math.round(value))) });
            }
        } else if (api && api.FeatureRatings) {
            var pascal = api.FeatureRatings;
            for (var p = 0; p < pascal.length; p++) {
                var row = pascal[p] || {};
                var percent = Number(row.PositivePercent);
                if (!row.Name || !percent) { continue; }
                rows.push({ name: row.Name, percent: Math.max(0, Math.min(100, Math.round(percent))) });
            }
        }

        return rows;
    }

    function featureRatingTeaser(card) {
        var id = hotelIdOf(card);
        var raw = detailsCache[id];

        if (raw && raw.ratings && raw.ratings.teaser) { return String(raw.ratings.teaser); }
        return '';
    }

    function buildFeatureRatings(card) {
        var rows = featureRatingRows(card);
        var teaser = featureRatingTeaser(card);

        if (!rows.length && !teaser) { return null; }

        var block = make('section', 'h24d-feel');

        // Фраза Яндекса — отдельной зелёной плашкой: это оценка гостей, а не наша.
        if (teaser) {
            var pill = make('p', 'h24d-feel-teaser');
            pill.textContent = teaser;
            block.appendChild(pill);
        }

        if (rows.length) {
            var title = make('h3', 'h24d-feel-title');
            title.textContent = 'Что понравилось гостям';
            block.appendChild(title);

            var grid = make('div', 'h24d-feel-grid');

            // Сначала самые высокие оценки: так блок читается сверху вниз без усилий.
            rows.sort(function (a, b) { return b.percent - a.percent; });

            for (var i = 0; i < rows.length; i++) {
                var row = make('div', 'h24d-feel-row');

                var head = make('div', 'h24d-feel-head');
                var name = make('span', 'h24d-feel-name');
                name.textContent = rows[i].name;
                head.appendChild(name);

                var value = make('span', 'h24d-feel-value');
                value.textContent = rows[i].percent + '%';
                head.appendChild(value);

                row.appendChild(head);

                var track = make('div', 'h24d-feel-track');
                var fill = make('span', 'h24d-feel-fill');
                fill.style.width = rows[i].percent + '%';
                track.appendChild(fill);
                row.appendChild(track);

                grid.appendChild(row);
            }

            block.appendChild(grid);
        }

        return block;
    }

    function refreshLocation(card) {
        refreshBlock(card, '.h24d-loc-block', function () { return buildLocation(card); });
    }

    // «400 м» и «1,2 км» — как читают люди, а не как отдаёт API.
    function formatDistance(metres) {
        var value = Number(metres);
        if (!value || value < 0) { return ''; }
        if (value < 1000) { return Math.round(value) + ' м'; }

        var km = Math.round(value / 100) / 10;
        return String(km).replace('.', ',') + ' км';
    }

    // ---- Расположение ------------------------------------------------------
    // Адрес и что рядом — из того же ответа /hotels/hotel/: location и location_features[]
    // (метро с цветом линии, достопримечательности, расстояния в метрах).
    // ---- Карта с маршрутом в «Расположении» (телефон) ----------------------
    // Показываем гостиницу и точку отсчёта лендинга (улица, метро, музей — смотря по
    // странице) и пеший маршрут между ними. Просил владелец: на телефоне до вкладки
    // «Карта» в панели далеко, а вопрос «далеко ли от метро» решается здесь же.
    //
    // Адрес загрузчика тот же, что у полноэкранной карты (map-fullscreen-claude.js):
    // тот же ключ, тот же coordorder=latlong. Один и тот же <script> второй раз не
    // добавляется — проверяем window.ymaps, а обещание держим на window: панель
    // пересобирается на каждое открытие, и своя копия на каждую сборку грузила бы карту
    // заново.
    var YMAPS_SRC = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU' +
        '&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';

    function ensureDrawerMap() {
        if (window.__h24DrawerMapPromise) { return window.__h24DrawerMapPromise; }

        window.__h24DrawerMapPromise = new Promise(function (resolve, reject) {
            if (window.ymaps) { window.ymaps.ready(resolve); return; }

            var script = document.createElement('script');
            script.src = YMAPS_SRC;
            script.onload = function () { window.ymaps.ready(resolve); };
            script.onerror = reject;
            document.head.appendChild(script);
        });

        return window.__h24DrawerMapPromise;
    }

    // Координаты гостиницы: сначала ответ партнёра, потом разметка карточки (там координаты
    // лежат в .badge-way), потом серверная карточка. Любой источник может отсутствовать —
    // без координат карту не рисуем.
    function hotelCoords(card, raw, api) {
        if (raw && raw.location) {
            var lat = Number(raw.location.lat);
            var lon = Number(raw.location.lon);

            if (lat && lon) { return { lat: lat, lon: lon }; }
        }

        if (card) {
            var node = card.querySelector('.badge-way [data-lat][data-lng]');

            if (node) {
                var cardLat = Number(node.getAttribute('data-lat'));
                var cardLon = Number(node.getAttribute('data-lng'));

                if (cardLat && cardLon) { return { lat: cardLat, lon: cardLon }; }
            }
        }

        if (api && api.Latitude && api.Longitude) {
            return { lat: Number(api.Latitude), lon: Number(api.Longitude) };
        }

        return null;
    }

    // Точка отсчёта лендинга — из window.temp (см. MapTempJson в Landing.aspx.vb). Там же
    // её название: «м. Авиамоторная», улица или город.
    //
    // Читаем ДВА источника, и это не перестраховка: скрипт карты подключается лениво —
    // по простою или по нажатию на кнопку карты (см. загрузчик в разметке страницы), —
    // поэтому в момент открытия панели window.temp может быть ещё не объявлен. Тогда
    // вторая метка просто не рисовалась, и на карте оставалась одна гостиница. Сам JSON
    // лежит в #mapTempData и доступен сразу.
    function landingPoint() {
        var temp = window.temp;

        if (!temp) {
            var node = document.getElementById('mapTempData');

            if (node) {
                try {
                    temp = JSON.parse(node.getAttribute('data-temp') || 'null');
                } catch (e) {
                    temp = null;
                }
            }
        }

        if (!temp) { return null; }

        var lat = Number(temp.latitude);
        var lon = Number(temp.longitude);

        if (!lat || !lon) { return null; }

        return { lat: lat, lon: lon, name: String(temp.location || '') };
    }

    // Короткая подпись для метки на карте: не длиннее max символов, обрезка по границе
    // слова (обрывок посреди слова в подписи читается как опечатка) и многоточие.
    function shortLabel(text, max) {
        var value = String(text || '').replace(/\s+/g, ' ').trim();

        if (!value) { return ''; }

        var limit = max || 16;

        if (value.length <= limit) { return value; }

        var cut = value.slice(0, limit);
        var space = cut.lastIndexOf(' ');

        if (space > limit / 2) { cut = cut.slice(0, space); }

        return cut.replace(/[\s,.;:—–-]+$/, '') + '…';
    }

    // Подпись гостиницы для метки на карте. Служебное слово в начале («Бутик-отель»,
    // «Гостиница», «Мини-отель») выбрасываем: человек и так знает, что смотрит на
    // гостиницу, а без этого от «Бутик-отель Петровка 26» в метке оставалось
    // неразличимое «Бутик-отель…» — ровно то, что видно на карте у всех подряд.
    function shortHotelLabel(text) {
        var value = String(text || '').replace(/\s+/g, ' ').trim();

        if (!value) { return 'Отель'; }

        var stripped = value.replace(
            /^(бутик[-\s]?отель|мини[-\s]?отель|апарт[-\s]?отель|гостевой дом|гостиница|отель|хостел|hotel|hostel)\s+/i,
            ''
        );

        if (stripped.length >= 3) { value = stripped; }

        return shortLabel(value, 16);
    }

    // Подпись точки лендинга: длинные «улица», «проспект», «переулок», «метро» переводим в
    // привычные сокращения — так в метку влезает само название, а не служебное слово.
    function shortPlaceLabel(text) {
        var value = String(text || '').replace(/\s+/g, ' ').trim();

        if (!value) { return 'Объект'; }

        value = value
            .replace(/^метро\s+/i, 'м. ')
            .replace(/^улица\s+/i, 'ул. ')
            .replace(/^проспект\s+/i, 'пр-т ')
            .replace(/^переулок\s+/i, 'пер. ')
            .replace(/^набережная\s+/i, 'наб. ')
            .replace(/^площадь\s+/i, 'пл. ')
            .replace(/^город\s+/i, 'г. ');

        // Служебное слово в конце («… проезд», «… улица») отбрасываем: в метке оно места не
        // занимает, а именно из-за него название обрезалось посреди слова —
        // «1-й Автозаводски…» вместо «1-й Автозаводский».
        value = value.replace(
            /\s+(проезд|проспект|переулок|улица|площадь|набережная|бульвар|шоссе|тупик|микрорайон|магистраль)$/i,
            ''
        );

        return shortLabel(value, 18);
    }

    // Карта в «Расположении»: две метки — гостиница и объект лендинга. Маршрут между ними
    // убран по просьбе владельца: маршрутизатор Яндекса с нашим ключом отвечает 401, и
    // вместо дорог рисовался пунктир по прямой, который только отвлекал. Масштаб
    // подгоняется так, чтобы обе метки были видны.
    function buildLocationMap(card, raw, api) {
        var hotel = hotelCoords(card, raw, api);

        if (!hotel) { return null; }

        var box = make('div', 'h24d-loc-mapbox');
        box.setAttribute('role', 'img');
        box.setAttribute('aria-label', 'Расположение гостиницы на карте');

        var target = landingPoint();
        var name = plainText(card.querySelector('.hotel-name')) || 'Гостиница';

        ensureDrawerMap().then(function () {
            // Панель успели закрыть, пока карта грузилась — рисовать некуда.
            if (!box.isConnected) { return; }

            var map = new window.ymaps.Map(box, {
                center: [hotel.lat, hotel.lon],
                zoom: 15,
                controls: ['zoomControl']
            }, { suppressMapOpenBlock: true });

            // Ссылка на карту — на самом узле, а не глобальной переменной: панель
            // пересобирается на каждое открытие, и глобальная ссылка держала бы в памяти
            // карту от прошлой гостиницы. Через неё удобно проверить, что именно попало на
            // карту (geoObjects), когда приходит жалоба «карта пустая».
            box.__h24Map = map;

            map.geoObjects.add(new window.ymaps.Placemark([hotel.lat, hotel.lon], {
                // Внутри метки — короткое название: растянутая метка с полным названием
                // («Бутик-отель … на Чистопрудном») закрыла бы собой половину карты.
                // Полное имя осталось в подсказке и в балуне.
                iconContent: shortHotelLabel(name),
                hintContent: name,
                balloonContent: name
            }, { preset: 'islands#violetStretchyIcon' }));

            if (target) {
                map.geoObjects.add(new window.ymaps.Placemark([target.lat, target.lon], {
                    iconContent: shortPlaceLabel(target.name),
                    hintContent: target.name || 'Точка отсчёта',
                    balloonContent: target.name || 'Точка отсчёта'
                }, { preset: 'islands#darkBlueStretchyIcon' }));
            }

            // Масштаб под обе метки. Отступ побольше: подписи у меток растянутые, и при
            // плотной подгонке они уезжают за край карты.
            var bounds = map.geoObjects.getBounds();

            if (bounds) { map.setBounds(bounds, { checkZoomRange: true, zoomMargin: 40 }); }
        }, function () {
            // API карт не загрузился — пустой рамки на месте карты быть не должно.
            if (box.parentNode) { box.parentNode.removeChild(box); }
        });

        return box;
    }
    function buildLocation(card) {
        var id = hotelIdOf(card);
        var raw = detailsCache[id];
        var api = hotelCache[id];

        var address = '';
        var features = [];

        if (raw && raw.location) {
            var loc = raw.location;
            var city = (loc.settlement && loc.settlement.name) ? loc.settlement.name : '';
            var street = loc.address || '';

            // Партнёр обычно уже включает город в address («Москва, Тверская улица, 26/1»),
            // поэтому второй раз его не добавляем.
            if (city && street) {
                address = (street.toLowerCase().indexOf(city.toLowerCase()) === 0)
                    ? street
                    : city + ', ' + street;
            } else {
                address = street || city || loc.country_name || '';
            }
        }

        if (raw && raw.location_features && raw.location_features.length) {
            for (var f = 0; f < raw.location_features.length; f++) {
                var feature = raw.location_features[f] || {};
                if (!feature.name) { continue; }

                var featureType = String(feature.type || '').toUpperCase();

                // OTHER — это «1,8 км до центра» и подобное: в списке «что рядом» оно
                // рядом с метро смотрится странно.
                if (featureType === 'OTHER') { continue; }

                features.push({
                    name: feature.name,
                    type: featureType,
                    distance: Number(feature.distance_meters) || 0,
                    color: (feature.metro_line && feature.metro_line.color) || ''
                });
            }
        } else if (api && api.LocationFeatures) {
            // Запасной путь: серверная карточка (ключи в PascalCase).
            for (var p = 0; p < api.LocationFeatures.length; p++) {
                var item = api.LocationFeatures[p] || {};
                if (!item.Name) { continue; }

                features.push({
                    name: item.Name,
                    type: String(item.FeatureType || '').toUpperCase(),
                    distance: Number(item.DistanceMeters) || 0,
                    color: (item.MetroLine && item.MetroLine.Color) || ''
                });
            }
        }

        if (!address && !features.length) { return null; }

        var block = make('section', 'h24d-loc-block');

        var title = make('h3', 'h24d-loc-title');
        title.textContent = 'Расположение';
        block.appendChild(title);

        if (address) {
            var addressNode = make('p', 'h24d-loc-address');
            addressNode.textContent = address;
            block.appendChild(addressNode);
        }

        // Метро — первым, дальше остальное по удалённости: до метро идут пешком, а
        // автобусная остановка в 89 метрах нужна реже (проверено на живом ответе API,
        // где «ост. Глазная больница» оказывалась выше «м. Маяковская»).
        features.sort(function (a, b) {
            var aMetro = a.type === 'METRO' ? 0 : 1;
            var bMetro = b.type === 'METRO' ? 0 : 1;
            if (aMetro !== bMetro) { return aMetro - bMetro; }
            return a.distance - b.distance;
        });

        var shown = Math.min(features.length, 6);
        if (shown) {
            var list = make('div', 'h24d-loc-list');

            for (var i = 0; i < shown; i++) {
                var near = features[i];
                var row = make('div', 'h24d-loc-row');

                var marker = make('span', 'h24d-loc-marker');
                if (near.type === 'METRO' && near.color) {
                    marker.style.background = near.color;
                    marker.classList.add('is-metro');
                }
                row.appendChild(marker);

                var nearName = make('span', 'h24d-loc-name');
                nearName.textContent = near.type === 'METRO' ? 'м. ' + near.name : near.name;
                row.appendChild(nearName);

                var distanceText = formatDistance(near.distance);
                if (distanceText) {
                    var distanceNode = make('span', 'h24d-loc-distance');
                    distanceNode.textContent = distanceText;
                    row.appendChild(distanceNode);
                }

                list.appendChild(row);
            }

            block.appendChild(list);
        }

        // Карта с маршрутом — только на телефоне (просил владелец): на компьютере в панели
        // есть отдельная вкладка «Карта» с тем же, а на узком экране до неё далеко.
        if (isMobileView()) {
            var mapBox = buildLocationMap(card, raw, api);
            if (mapBox) { block.appendChild(mapBox); }
        }

        // Кнопка на карту: жмём по существующей вкладке, чтобы не дублировать логику.
        var mapTab = panel.querySelector('.h24d-tab');
        if (mapTab) {
            var tabs = panel.querySelectorAll('.h24d-tab');
            var target = null;
            for (var t = 0; t < tabs.length; t++) {
                if (tabs[t].textContent === 'Карта') { target = tabs[t]; }
            }

            if (target) {
                var mapLink = make('button', 'h24d-loc-map');
                mapLink.type = 'button';
                mapLink.innerHTML = '<span>Показать на карте</span>';
                mapLink.addEventListener('click', function () { target.click(); });
                block.appendChild(mapLink);
            }
        }

        return block;
    }

    // Блок удобств под номерами. Данные те же, что у «Показать подробности», но здесь
    // они не текстом, а сеткой — так видно с одного взгляда, что в гостинице есть.
    function buildAmenities(card) {
        var names = amenityNames(card);
        if (!names.length) { return null; }

        var block = make('section', 'h24d-amen');

        var title = make('h3', 'h24d-amen-title');
        title.textContent = 'Удобства';
        block.appendChild(title);

        var shown = Math.min(names.length, AMENITY_VISIBLE);
        var grid = make('div', 'h24d-amen-grid');
        for (var s = 0; s < shown; s++) { grid.appendChild(amenityItem(names[s])); }
        block.appendChild(grid);

        // Остальное — по кнопке: панель читают, а не изучают, и длинный список
        // отодвигал бы кнопки внизу.
        if (names.length > shown) {
            var rest = make('div', 'h24d-amen-grid');
            rest.hidden = true;
            for (var r = shown; r < names.length; r++) { rest.appendChild(amenityItem(names[r])); }
            block.appendChild(rest);

            var moreBtn = make('button', 'h24d-amen-more');
            moreBtn.type = 'button';
            moreBtn.textContent = 'Все удобства';
            moreBtn.setAttribute('aria-expanded', 'false');

            moreBtn.addEventListener('click', function () {
                var willOpen = rest.hidden;
                rest.hidden = !willOpen;
                moreBtn.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
                moreBtn.textContent = willOpen ? 'Свернуть' : 'Все удобства';
            });

            block.appendChild(moreBtn);
        }

        return block;
    }

    // Ссылка на бронирование номера: партнёр кладёт её в каждое предложение (booking_url),
    // и там уже вписаны офер и даты — цена и условия совпадут с карточкой.
    function firstBookingUrl(room) {
        var offers = (room && room.offers) || [];
        for (var i = 0; i < offers.length; i++) {
            if (offers[i] && offers[i].booking_url) { return offers[i].booking_url; }
        }
        return '';
    }

    // Переход на бронирование номера. Цель Метрики — booking: это осознанный выбор тарифа,
    // а не просто уход к партнёру (для того есть travel_yandex на фото и кнопке внизу).
    function goBooking(url) {
        if (!url) { return; }

        if (typeof ym === 'function') {
            ym(9288445, 'reachGoal', 'booking');
        }

        window.location.href = url;
    }

    // ---- Промокод -----------------------------------------------------------
    // Разметка и классы — те же, что у HotelsFormat.PromoCodeBlockHtml: .promo,
    // .promo-box, .promo-label, .promo-code, .promo-copy, .promo-text. Стили оттуда же
    // (footer.css), а обработчик копирования в footer.js повешен на документ, поэтому
    // работает и для блока, нарисованного панелью.
    //
    // Значения повторяют константы HotelsApp.HotelsCommon (PromoCodeValue и рядом).
    // Дублирование вынужденное: панель считает в браузере и VB-констант не видит.
    // Менять промокод — менять оба места.
    var PROMO = {
        code: 'DI-HOTEL24-2027',
        amount: 'Минус 1000 ₽',
        threshold: 'при заказе от 10 000 ₽',
        joke: 'Как найти тысячу в кармане старой куртки — только искать не надо',
        where: 'Вводится при оплате на Яндекс.Путешествиях',
        stay: 'Проживание с 01.01.2027 по 31.12.2027.',
        // Последний день проживания: после него блок не показывается — просроченный
        // промокод хуже, чем никакого.
        until: new Date(2027, 11, 31)
    };

    function buildPromoBlock() {
        if (todayDate() > PROMO.until) { return null; }

        var block = make('div', 'promo h24d-promo');

        var box = make('div', 'promo-box');
        var label = make('div', 'promo-label');
        label.textContent = '🎁 Промокод';
        box.appendChild(label);

        var code = make('div', 'promo-code');
        code.textContent = PROMO.code;
        box.appendChild(code);

        var copy = make('button', 'promo-copy');
        copy.type = 'button';
        copy.textContent = 'Скопировать';
        copy.setAttribute('data-promo-code', PROMO.code);
        box.appendChild(copy);

        block.appendChild(box);

        var text = make('div', 'promo-text');

        var offer = make('span', 'h24d-promo-offer');
        var strong = document.createElement('b');
        strong.textContent = PROMO.amount;
        offer.appendChild(strong);
        offer.appendChild(document.createTextNode(' ' + PROMO.threshold + '. ' + PROMO.joke + '.'));
        text.appendChild(offer);

        var em = document.createElement('em');
        em.textContent = PROMO.where + '.';
        text.appendChild(em);

        var stay = document.createElement('span');
        stay.textContent = PROMO.stay;
        text.appendChild(stay);

        block.appendChild(text);

        return block;
    }

    function buildRooms(rooms, link, card) {
        if (!rooms || !rooms.length) { return null; }

        var available = [];
        for (var i = 0; i < rooms.length; i++) {
            if (rooms[i] && rooms[i].offers && rooms[i].offers.length) { available.push(rooms[i]); }
        }
        if (!available.length) { return null; }

        var block = make('section', 'h24d-rooms');

        var heading = make('h3', 'h24d-rooms-title');
        heading.textContent = 'Номера и цены';
        block.appendChild(heading);

        // Подпись считаем от ВЫБРАННЫХ гостей, но от тех суток, на которые номера реально
        // показаны: после подбора соседней даты (tryFallback) блок открывался заново, а
        // подпись оставалась на прежних сутках — рядом стояло «показываем номера на
        // 7 — 8 дек» и тут же «6 декабря — 7 декабря». Теперь обе строки говорят одно и
        // то же: окно берётся активное, гости — из поиска.
        var roomsHotelId = hotelIdOf(card);
        var state = searchOf(roomsHotelId);
        var roomsDates = windowDates(activeWindow(roomsHotelId), roomsHotelId);
        var roomsStart = parseIsoDay(roomsDates.checkin) || state.start;
        var guestsText = state.adults + ' ' + (state.adults === 1 ? 'взрослого' : 'взрослых');
        var nightsText = state.nights + ' ' +
            (state.nights === 1 ? 'ночь' : (state.nights < 5 ? 'ночи' : 'ночей'));

        var note = make('p', 'h24d-rooms-note');
        note.textContent = available.length + ' ' +
            (available.length === 1 ? 'номер' : (available.length < 5 ? 'номера' : 'номеров')) +
            ' на ' + guestsText + ', ' + nightsText +
            ' · ' + formatDayMonth(roomsStart) + ' — ' + formatDayMonth(addDays(roomsStart, state.nights));
        block.appendChild(note);

        for (var r = 0; r < available.length; r++) {
            var room = available[r];

            // Клик по самому блоку номера убран: переход к партнёру теперь только у кнопки
            // «Выбрать» на конкретном тарифе — там выбраны и цена, и условия.
            var roomCard = make('div', 'h24d-room');
            // id номера нужен динамике цены: по нему находится тот же номер в соседнем окне.
            if (room.id) { roomCard.setAttribute('data-room-id', room.id); }
            var roomName = make('div', 'h24d-room-name');
            roomName.textContent = room.name || 'Номер';
            roomCard.appendChild(roomName);

            // Кровати — отдельной строкой, как у партнёра: «1 двуспальная кровать (king-size)».
            // В общей строке с площадью это читалось как справка, а кровать — главный
            // параметр выбора номера.
            var bedsText = roomBedsText(room);
            if (bedsText) {
                var bedsNode = make('div', 'h24d-room-beds');
                bedsNode.textContent = bedsText;
                roomCard.appendChild(bedsNode);
            }

            // Сколько человек номер принимает. Отдельным полем партнёр этого не отдаёт —
            // считаем по кроватям: двуспальная и king/queen — два места, остальные по одному.
            var capacityText = roomCapacityText(room);
            if (capacityText) {
                var capacityNode = make('div', 'h24d-room-capacity');
                capacityNode.textContent = capacityText;
                roomCard.appendChild(capacityNode);
            }

            // Описание номера. Партнёр заполняет его редко — строку выводим только когда
            // текст есть, чтобы у остальных номеров не оставалось пустого места.
            var roomDescription = String(room.description || '').replace(/\s+/g, ' ').trim();
            if (roomDescription) {
                roomCard.appendChild(buildRoomDescription(roomDescription));
            }

            // Площадь и остаток номеров — мелкой строкой: это справка, а не главное.
            var metaBits = [];
            if (room.area && room.area.value) {
                // unit приходит кодом схемы (SQUARE_METERS), а не подписью.
                var areaUnit = room.area.unit === 'SQUARE_METERS'
                    ? 'кв. м' : (room.area.unit || 'кв. м');
                metaBits.push(room.area.value + ' ' + areaUnit);
            }

            var availableCount = Number(room.available_count);
            if (availableCount > 0 && availableCount <= 3) {
                metaBits.push('осталось ' + availableCount + ' ' +
                    (availableCount === 1 ? 'номер' : 'номера'));
            }

            if (metaBits.length) {
                var meta = make('div', 'h24d-room-meta');
                meta.textContent = metaBits.join(' · ');
                roomCard.appendChild(meta);
            }

            // Удобства номера — плашками, как у партнёра: по названию номера не видно,
            // есть ли в нём фен, кондиционер или чайник, а это половина выбора.
            var features = roomFeatureNames(room);
            if (features.length) {
                roomCard.appendChild(buildRoomFeatures(features));
            }

            // Фотолента номера. Клик ведёт туда же, куда и весь блок — на бронирование
            // этого номера, а не на общую страницу отеля.
            var roomPhotos = roomPhotoUrls(room);
            if (roomPhotos.length) {
                var photoStrip = make('div', 'h24d-room-photos');

                for (var rp = 0; rp < roomPhotos.length; rp++) {
                    // Превью — кнопка без лупы: по клику открывается просмотрщик с фото
                    // номера, как у партнёра. Курсор обычный «палец», не увеличительное стекло.
                    var photoBox = make('button', 'h24d-room-photo-link');
                    photoBox.type = 'button';
                    photoBox.setAttribute('aria-label',
                        (room.name || 'Номер') + ' — открыть фото ' + (rp + 1));

                    (function (index) {
                        photoBox.addEventListener('click', function () {
                            openViewer(roomPhotos, index, room.name || 'Номер');
                        });
                    })(rp);

                    var photoThumb = make('img', 'h24d-room-photo is-loading');
                    photoThumb.alt = (room.name || 'Номер') + ' — фото ' + (rp + 1);
                    photoThumb.loading = 'lazy';

                    // Обработчики до src (закэшированный кадр отдаёт load сразу) и через this:
                    // иначе все они смотрели бы на последнюю картинку цикла.
                    photoThumb.addEventListener('load', function () {
                        this.classList.remove('is-loading');
                    });
                    photoThumb.addEventListener('error', function () {
                        this.classList.remove('is-loading');
                        this.classList.add('is-broken');
                    });

                    photoThumb.src = roomPhotos[rp];
                    if (photoThumb.complete) { photoThumb.classList.remove('is-loading'); }

                    photoBox.appendChild(photoThumb);
                    photoStrip.appendChild(photoBox);
                }

                roomCard.appendChild(photoStrip);
            }

            var shown = room.offers.slice(0, 3);
            for (var o = 0; o < shown.length; o++) {
                var offer = shown[o] || {};
                var rate = make('div', 'h24d-rate');
                // id предложения — для отладки и будущих переходов на конкретный тариф.
                if (offer.id) { rate.setAttribute('data-offer-id', offer.id); }

                // Клик по всему тарифу убран: переход к партнёру делает кнопка «Выбрать»,
                // чтобы не уводить человека случайным нажатием на строку.
                var priceNode = make('div', 'h24d-rate-price');
                priceNode.innerHTML = ratePriceHtml(offer);
                rate.appendChild(priceNode);

                var mealName = (offer.meal_type && offer.meal_type.name) || '';
                var refund = firstRefundText(offer.cancellation);

                // «Для скольких гостей» — это число гостей поиска, а не вместимость номера:
                // цена у партнёра посчитана ровно на них. Вместимость в этой же карточке
                // уже стоит отдельной строкой («Всего в номере: 2 основных места»), и если
                // подписать тариф вместимостью, цифры начнут спорить: номер двухместный,
                // а цена — за одного.
                //
                // Число гостей берём из состояния поиска; если его там нет (карточка открыта
                // из ссылки без дат), падаем на вместимость номера из кроватей.
                var guestsCount = Number(searchOf(hotelIdOf(card)).adults) || Number(room.__places) || 0;

                if (mealName || refund || guestsCount > 0) {
                    var conditionsNode = make('div', 'h24d-rate-note');

                    if (mealName) {
                        var mealNode = make('span', 'h24d-rate-meal' +
                            (isMealIncluded(mealName) ? ' is-included' : ''));
                        mealNode.textContent = mealName;
                        conditionsNode.appendChild(mealNode);
                    }

                    if (guestsCount > 0) {
                        var guestsNode = make('span', 'h24d-rate-guests');
                        guestsNode.textContent = guestsForText(guestsCount);
                        conditionsNode.appendChild(guestsNode);
                    }

                    if (refund) {
                        var refundNode = make('span', 'h24d-rate-refund');
                        refundNode.textContent = refund;
                        conditionsNode.appendChild(refundNode);
                    }

                    rate.appendChild(conditionsNode);
                }

                // Кнопка «Выбрать»: ведёт на бронирование именно этого тарифа.
                if (offer.booking_url) {
                    var bookBtn = make('button', 'h24d-rate-book');
                    bookBtn.type = 'button';
                    bookBtn.textContent = 'Выбрать';
                    bookBtn.setAttribute('aria-label',
                        'Выбрать тариф ' + (formatMoney(offer.price) || '') +
                        (mealName ? ', ' + mealName : '') +
                        (guestsCount > 0 ? ', ' + guestsForText(guestsCount) : ''));

                    (function (bookingUrl) {
                        bookBtn.addEventListener('click', function () {
                            goBooking(bookingUrl);
                        });
                    })(offer.booking_url);

                    rate.appendChild(bookBtn);
                }

                roomCard.appendChild(rate);
            }

            if (room.offers.length > shown.length) {
                var rest = make('div', 'h24d-room-more');
                rest.textContent = 'ещё ' + (room.offers.length - shown.length) + ' тариф(а) — на странице отеля';
                roomCard.appendChild(rest);
            }

            block.appendChild(roomCard);
        }

        return block;
    }

    // Запасной поиск — на случай, если партнёр поменяет обёртку. Ищет объект со строковым
    // id и признаками предложения (цена, питание, условия).
    function findOfferId(node) {
        var found = '';

        (function walk(current) {
            if (found || !current) { return; }

            if (Object.prototype.toString.call(current) === '[object Array]') {
                for (var i = 0; i < current.length && !found; i++) { walk(current[i]); }
                return;
            }
            if (typeof current !== 'object') { return; }

            var candidate = current.offer_id || current.offerId || current.id;
            if (typeof candidate === 'string' && candidate.length >= 6 &&
                (current.price !== undefined || current.rate !== undefined ||
                 current.meal_type !== undefined || current.room !== undefined)) {
                found = candidate;
                return;
            }

            for (var key in current) {
                if (Object.prototype.hasOwnProperty.call(current, key)) { walk(current[key]); }
            }
        })(node);

        return found;
    }

    // Первое правило отмены в человеческом виде: дата, до которой отмена бесплатна.
    // Принимает объект cancellation тарифа (offers[].cancellation), а не всё предложение.
    function firstRefundText(cancellation) {
        if (!cancellation || !cancellation.refund_rules) { return ''; }

        var rules = cancellation.refund_rules;
        for (var i = 0; i < rules.length; i++) {
            var rule = rules[i] || {};
            if (rule.type !== 'FULLY_REFUNDABLE') { continue; }
            if (!rule.ends_at) { return 'Бесплатная отмена'; }

            var until = new Date(rule.ends_at);
            if (isNaN(until.getTime())) { return 'Бесплатная отмена'; }
            return 'Бесплатная отмена до ' + until.toLocaleString('ru-RU', {
                day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit'
            });
        }

        return '';
    }

    // Предложение на «сегодня → завтра, 1 взрослый»: сначала список предложений по гостинице,
    // затем карточка конкретного предложения — в ней цена за проживание, питание, условия
    // отмены и номер. Два запроса только в первый раз, дальше работает кэш страницы.
    function loadOffer(card) {
        var id = hotelIdOf(card);
        if (!id || roomsCache[id] !== undefined) { return; }
        roomsCache[id] = null;

        // Даты и число гостей — из блока «Даты и гости»: по умолчанию сегодня→завтра и
        // один взрослый, но человек мог выбрать свои.
        // affiliate_clid добавляет серверный прокси, здесь он не нужен.
        getJson(roomsOfferUrl(id), 9000)
            .then(function (data) {
                // Пустой ответ тоже считается «загружено»: иначе скелетон висел бы вечно,
                // ожидая данных, которых не будет.

                // Пустой список номеров на выбранные сутки — чаще всего ответ на серию
                // запросов, а не «мест нет»: партнёр придерживает серии (см.
                // FetchPartnerJson на сервере). Один раз переспрашиваем, и только
                // потом показываем «нет мест» — иначе карточка уверенно сообщает
                // неправду, хотя в календаре и в полосе цен места есть.
                var gotRooms = (data && data.rooms) ? data.rooms : [];
                if (!gotRooms.length && !roomsRetried[id]) {
                    roomsRetried[id] = true;
                    roomsCache[id] = undefined;
                    window.setTimeout(function () { loadOffer(card); }, 2500);
                    return;
                }

                roomsCache[id] = gotRooms;

                // Этот же ответ — ровно то, что нужно первой карточке полосы «Цены на
                // соседние даты» (выбранные сутки, окно 0). Кладём цену в её кэш, чтобы
                // полоса не спрашивала партнёра второй раз за те же данные.
                var prices = priceCache[id] || (priceCache[id] = {});
                if (prices[0] === undefined) {
                    prices[0] = minOfferPrice(roomsCache[id]);
                    updatePriceNode(id, 0);
                }

                if (currentCard === card && panel && panel.classList.contains('is-open')) {
                    // Не перерисовываем панель целиком: подменяем только блок номеров.
                    // Полная перерисовка на телефоне сбрасывала прокрутку и дёргала ленту
                    // на каждой порции данных.
                    refreshRooms(card);

                    // На выбранные даты мест нет — попробуем ближайшие, где есть.
                    tryFallback(card, id);
                }
            })
            .catch(function () {
                // Ошибка — тоже «загружено, пусто»: скелетон убираем, блок просто не появится.
                roomsCache[id] = [];
                tryFallback(card, id);
            });
    }

    // Фото, которые уже нарисованы в карточке списка. Они лежат в кэше браузера, поэтому
    // панель показывает их первыми: главное фото не приходится тянуть заново.
    function cardPhotoUrls(card) {
        var out = [];
        var seen = {};
        var nodes = card.querySelectorAll('.hotel-photo img, .hotel-gallery-img');
        for (var i = 0; i < nodes.length; i++) {
            var src = nodes[i].getAttribute('src') || nodes[i].getAttribute('data-src') || '';
            if (!src || seen[src]) { continue; }
            seen[src] = 1;
            out.push(src);
            if (out.length >= 12) { break; }
        }
        return out;
    }

    function photoUrls(card) {
        var known = imageCache[hotelIdOf(card)];
        if (known && known.length) { return known; }
        return cardPhotoUrls(card);
    }

    // Ключ сравнения снимков. У картинок Яндекса размер стоит последним сегментом адреса
    // (…/2a0000…/S, /L, /XXL), поэтому один и тот же кадр в разных размерах — это РАЗНЫЕ
    // адреса, и браузер считает их разными файлами. Сравниваем без сегмента размера; у
    // адресов, которые размером не заканчиваются, ключ остаётся полным.
    function photoKey(url) {
        var clean = String(url || '').split('?')[0].replace(/\/+$/, '');
        var cut = clean.lastIndexOf('/');
        if (cut <= 0) { return clean; }

        var lastSegment = clean.substring(cut + 1);
        if (/^(xxxs|xxs|xs|s|m|l|xl|xxl|xxxl|orig)$/i.test(lastSegment)) {
            return clean.substring(0, cut);
        }
        return clean;
    }

    // Склейка: сначала кадры из карточки (уже загружены), затем новые из API, без повторов.
    function mergePhotos(fromCard, fromApi) {
        var result = [];
        var seen = {};

        function append(list) {
            if (!list) { return; }
            for (var i = 0; i < list.length; i++) {
                var url = list[i];
                if (!url) { continue; }

                var key = photoKey(url);
                if (seen[key]) { continue; }

                seen[key] = 1;
                result.push(url);
            }
        }

        append(fromCard);
        append(fromApi);

        return result;
    }

    function build() {
        backdrop = make('div', 'h24-drawer-backdrop');

        panel = make('aside', 'h24-drawer');
        panel.setAttribute('role', 'dialog');
        panel.setAttribute('aria-modal', 'true');
        panel.setAttribute('aria-label', 'Информация о гостинице');

        document.body.appendChild(backdrop);
        document.body.appendChild(panel);
        watchPanelScroll();

        backdrop.addEventListener('click', function () { close(); });
    }

    // Полоса фактов: три ячейки с иконкой, подписью и значением.
    function fact(icon, label, value) {
        var cell = make('div', 'h24d-fact');
        var mark = make('span', 'h24d-fact-icon');
        mark.innerHTML = icon || '';
        cell.appendChild(mark);
        var text = make('div', 'h24d-fact-text');
        var caption = make('span', 'h24d-fact-label');
        caption.textContent = label;
        var strong = make('b', 'h24d-fact-value');
        strong.textContent = value;
        text.appendChild(caption);
        text.appendChild(strong);
        cell.appendChild(text);
        return cell;
    }

    // Панель не должна ездить вбок: scrollIntoView и перевод фокуса умеют прокрутить её
    // даже при overflow-x: hidden, и содержимое уезжало влево — заголовок и текст
    // обрезались. Возвращаем на место сразу, как только кто-то сдвинул.
    function watchPanelScroll() {
        if (!panel || panel.__h24ScrollGuard) { return; }
        panel.__h24ScrollGuard = true;

        panel.addEventListener('scroll', function () {
            if (panel.scrollLeft !== 0) { panel.scrollLeft = 0; }
        }, { passive: true });
    }

    function open(card) {
        if (!panel) { build(); }

        currentCard = card;
        lastFocus = document.activeElement;

        // Позицию прокрутки запоминаем: панель перерисовывается по мере прихода фото,
        // номеров и цен, и без этого прокрутка каждый раз отскакивала наверх.
        var keepScroll = panel.scrollTop;

        // Содержимое собираем, пока панель не участвует в раскладке. На компьютере панель
        // — grid из двух колонок, и добавленные подряд блоки сначала попадают в ячейки
        // этой сетки, а уже потом их раскладывают по сцене и карточке. Из-за этого лента
        // фотографий на миг получала ширину всей панели и потом сужалась до половины.
        // display: none на время сборки убирает промежуточную раскладку совсем.
        panel.style.display = 'none';
        panel.innerHTML = '';

        var name = plainText(card.querySelector('.hotel-name'));
        var rating = plainText(card.querySelector('.rating-pill'));
        var type = plainText(card.querySelector('.hotel-type'));
        var stars = plainText(card.querySelector('.stars'));
        var city = plainText(card.querySelector('.hotel-city'));
        // Расстояние до объекта лендинга ищем среди ВСЕХ .center-distance и берём первое
        // непустое: в карточке их два — «до центра» (на лендинге с объектом он пустой)
        // и «до улицы/метро». Раньше брали первый, то есть пустой, и плашка не появлялась.
        var distance = '';
        var distanceNodes = card.querySelectorAll('.center-distance');
        for (var dn = 0; dn < distanceNodes.length; dn++) {
            var distanceText = plainText(distanceNodes[dn]);
            if (!distanceText) { continue; }
            if (distanceNodes[dn].offsetParent === null) { continue; }
            distance = distanceText;
            break;
        }
        var price = plainText(card.querySelector('.price'));
        var stay = plainText(card.querySelector('.hotel-stay-info'));
        var link = card.querySelector('.hotel-card-link');
        var mapButton = card.querySelector('.map-pin-btn');
        var heart = card.querySelector('.wishlist-heart');

        // Данные партнёрского API, если они уже приехали: адрес точнее, есть звёзды числом,
        // рейтинг с числом отзывов, время заезда и выезда, удобства. Пока не приехали —
        // работает всё то, что дала разметка карточки.
        var api = hotelCache[hotelIdOf(card)] || null;
        var stayNote = '';

        if (api) {
            if (api.Name) { name = api.Name; }
            if (api.Address) { city = api.Address; }

            if (api.Stars > 0) {
                var drawn = '';
                for (var s = 0; s < api.Stars; s++) { drawn += '★'; }
                stars = drawn;
            }

            if (api.TotalReviewsCount > 0) {
                var ratingText = api.Rating ? String(api.Rating) : rating;
                rating = ratingText ? ratingText + ' · ' + api.TotalReviewsCount : api.TotalReviewsCount + ' отзывов';
            }

            if (api.CheckInFrom || api.CheckOutUntil) {
                stayNote = 'Заезд';
                if (api.CheckInFrom) { stayNote += ' с ' + api.CheckInFrom; }
                if (api.CheckOutUntil) { stayNote += ', выезд до ' + api.CheckOutUntil; }
            }
        }

        // Номера и тарифы выводятся отдельным блоком ниже (buildRooms), а не строками в
        // подробностях: тарифов у гостиницы бывает много, и в списке подробностей они бы
        // утонули между адресом и удобствами.

        // ---- Шапка: назад, цена, избранное ----
        var head = make('div', 'h24d-head');

        var back = make('button', 'h24d-back');
        back.type = 'button';
        back.setAttribute('aria-label', 'Закрыть');
        back.innerHTML =
            '<svg class="h24d-i-back" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m14.5 5.5-7 6.5 7 6.5"/></svg>' +
            '<svg class="h24d-i-close" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 6l12 12M18 6 6 18"/></svg>';
        // Закрытие кнопкой отматывает историю назад — иначе каждый открытый раз оставлял бы
        // в ней лишнюю запись, и «назад» пришлось бы нажимать дважды.
        back.addEventListener('click', function () { close(); });
        head.appendChild(back);

        var priceBox = make('div', 'h24d-price');
        var priceValue = make('span', 'h24d-price-value');
        priceValue.textContent = price || 'Цена уточняется';
        priceBox.appendChild(priceValue);
        if (stay) {
            var priceNote = make('span', 'h24d-price-note');
            priceNote.textContent = stay;
            priceBox.appendChild(priceNote);
        }

        // Город в шапке показывается только на компьютере (см. media-query): в мобильной
        // полосе он не помещается рядом с ценой.
        var locationText = (api && (api.SettlementName || api.CountryName)) || '';
        if (locationText) {
            var locationNode = make('span', 'h24d-loc');
            locationNode.textContent = locationText;
            priceBox.appendChild(locationNode);
        }

        head.appendChild(priceBox);

        var fav = make('button', 'h24d-fav');
        fav.type = 'button';
        fav.setAttribute('aria-label', 'В избранное');
        fav.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m12 3.5 2.6 5.3 5.9.9-4.3 4.1 1 5.8-5.2-2.7-5.2 2.7 1-5.8L3.5 9.7l5.9-.9z"/></svg>';
        if (heart) {
            fav.addEventListener('click', function () {
                // Отмечаем через настоящую кнопку карточки: у неё уже есть вся логика
                // (браузер, вход, /favorites.ashx). Своя копия разошлась бы с ней.
                try { heart.click(); } catch (e) { }
                var on = heart.getAttribute('aria-pressed') === 'true';
                fav.classList.toggle('is-on', on);
                fav.setAttribute('aria-pressed', on ? 'true' : 'false');
            });
            try { fav.setAttribute('aria-pressed', heart.getAttribute('aria-pressed') === 'true' ? 'true' : 'false'); } catch (e) { }
        } else {
            fav.hidden = true;
        }
        head.appendChild(fav);
        panel.appendChild(head);

        // Полосы фактов (Тип · Звёзды · Расстояние) больше нет: звёзды и тип переехали
        // в блок названия — по просьбе владельца, чтобы не занимать строку в панели.
        // Кнопки «Показать подробности» тоже нет: адрес и что рядом теперь в отдельных
        // блоках «Удобства» и «Расположение», собранных из /hotels/hotel/.

        // ---- Галерея ----
        var photos = photoUrls(card);
        if (photos.length) {
            var band = make('div', 'h24d-band');
            var bandTitle = make('span', 'h24d-band-title');
            bandTitle.textContent = 'Фотографии';
            band.appendChild(bandTitle);

            // Только счётчик: кнопки «развернуть» и «на весь экран» с полосы убраны —
            // кадры открываются кликом по превью номера или по самой фотографии.
            var bandCount = make('span', 'h24d-count');
            bandCount.textContent = photos.length > 1 ? '1 / ' + photos.length : '';
            band.appendChild(bandCount);

            panel.appendChild(band);

            var gallery = make('div', 'h24d-gallery');
            gallery.setAttribute('tabindex', '0');
            gallery.setAttribute('aria-label', 'Фотографии гостиницы');
            for (var p = 0; p < photos.length; p++) {
                var img = make('img', 'h24d-photo is-loading');
                img.alt = (name || 'Гостиница') + ' — фото ' + (p + 1);
                img.loading = p === 0 ? 'eager' : 'lazy';

                // Обработчики вешаем ДО src: для закэшированного снимка load может прийти
                // сразу, и обработчик, повешенный после, его бы пропустил.
                // Через this, а не через переменную цикла: иначе все обработчики смотрели
                // бы на последнюю картинку.
                img.addEventListener('load', function () {
                    this.classList.remove('is-loading');
                });
                img.addEventListener('error', function () {
                    this.classList.remove('is-loading');
                    this.classList.add('is-broken');
                });

                // На компьютере берём размер /L: полноэкранная лента тут не нужна, а вес
                // и память декодирования у XXL в разы больше.
                img.src = gallerySizeUrl(photos[p]);

                // Кадр уже в кэше (первый снимок приходит из карточки списка) — снимаем
                // заглушку сразу, не дожидаясь события: иначе при перерисовке панели он на
                // один кадр показывался серым прямоугольником — то самое «флешит и
                // уменьшается» при открытии.
                if (img.complete) { img.classList.remove('is-loading'); }

                gallery.appendChild(img);
            }
            // Лента сразу кладётся в обёртку: она даёт тёмный фон, поля по краям и место
            // для стрелок. Раньше кадр сначала добавлялся прямо в панель, а обёртка
            // появлялась следом — в этот миг лента показывалась во всю ширину, без полей.
            var stripWrap = make('div', 'h24d-gallery-wrap');
            stripWrap.appendChild(gallery);
            panel.appendChild(stripWrap);

            // Клик по кадру ведёт к партнёру — с той же целью Метрики, что и клик по карточке.
            gallery.addEventListener('click', function () {
                goToPartner(link, card);
            });

            if (photos.length > 1) {
                var prev = make('button', 'h24d-arrow h24d-prev');
                prev.type = 'button';
                prev.setAttribute('aria-label', 'Предыдущее фото');
                prev.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m14.5 5.5-7 6.5 7 6.5"/></svg>';
                var next = make('button', 'h24d-arrow h24d-next');
                next.type = 'button';
                next.setAttribute('aria-label', 'Следующее фото');
                next.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9.5 5.5 7 6.5-7 6.5"/></svg>';

                // Обёртка уже создана выше, когда лента добавлялась в панель: здесь только
                // стрелки поверх неё (у самой ленты overflow-x).
                stripWrap.appendChild(prev);
                stripWrap.appendChild(next);

                // Кружки под лентой. Только телефон (CSS: базово display: none, в мобильном
                // медиа-запросе — flex).
                //
                // Точек ровно столько, сколько помещается в окно: семь. При шестидесяти
                // кадрах полоса из шестидесяти точек читалась как пунктирная линия — по ней
                // не понять ни где ты, ни сколько всего. Окно едет за лентой, активная точка
                // вытянута в белую «пилюлю».
                var DOT_WINDOW = 7;
                var dots = null;
                var dotsStart = 0;

                if (photos.length > 1) {
                    dots = make('div', 'h24d-dots');
                    // Внутрь обёртки ленты, а не в панель: точки лежат поверх нижнего края
                    // фотографии, поэтому их появление НЕ добавляет высоты — иначе блок
                    // галереи вырастал на высоту полосы и контент под ним прыгал.
                    stripWrap.appendChild(dots);

                    var dotCount = Math.min(photos.length, DOT_WINDOW);

                    for (var q = 0; q < dotCount; q++) {
                        var dot = make('button', 'h24d-dot');
                        dot.type = 'button';

                        (function (slot) {
                            dot.addEventListener('click', function () {
                                // slot — место в окне, а не номер кадра: окно едет, поэтому
                                // переводим его в номер кадра на момент нажатия.
                                gallery.scrollTo({
                                    left: (dotsStart + slot) * step(),
                                    behavior: 'smooth'
                                });
                            });
                        })(q);

                        dots.appendChild(dot);
                    }
                }

                var step = function () {
                    var nodes = gallery.querySelectorAll('.h24d-photo');
                    if (nodes.length > 1) { return nodes[1].offsetLeft - nodes[0].offsetLeft; }
                    return gallery.clientWidth;
                };
                var sync = function () {
                    var nodes = gallery.querySelectorAll('.h24d-photo');
                    var index = Math.round(gallery.scrollLeft / Math.max(1, step()));
                    if (index < 0) { index = 0; }
                    if (index > nodes.length - 1) { index = nodes.length - 1; }

                    if (dots) {
                        var items = dots.children;
                        var total = items.length;

                        // Окно держим так, чтобы активная точка была в середине; у краёв
                        // оно просто прижимается к началу или концу.
                        if (nodes.length <= total) {
                            dotsStart = 0;
                        } else {
                            dotsStart = index - Math.floor(total / 2);
                            if (dotsStart < 0) { dotsStart = 0; }
                            if (dotsStart > nodes.length - total) { dotsStart = nodes.length - total; }
                        }

                        for (var k = 0; k < total; k++) {
                            items[k].className = (dotsStart + k) === index
                                ? 'h24d-dot is-active' : 'h24d-dot';
                            items[k].setAttribute('aria-label',
                                'Фото ' + (dotsStart + k + 1) + ' из ' + nodes.length);
                        }
                    }

                    bandCount.textContent = (index + 1) + ' / ' + nodes.length;
                };

                prev.addEventListener('click', function () {
                    gallery.scrollBy({ left: -step(), behavior: 'smooth' });
                });
                next.addEventListener('click', function () {
                    gallery.scrollBy({ left: step(), behavior: 'smooth' });
                });
                gallery.addEventListener('scroll', function () {
                    window.requestAnimationFrame(sync);
                }, { passive: true });

                sync();
            }
        }

        // ---- Текст ----
        var textBox = make('div', 'h24d-text');
        // Время заезда и выезда из API точнее, чем «1 ночь, 1 взрослый» из карточки:
        // показываем его, а условие проживания остаётся в шапке рядом с ценой.
        var noteText = stayNote || stay;
        if (noteText) {
            var note = make('p', 'h24d-note');
            note.textContent = noteText;
            textBox.appendChild(note);
        }
        var nameNode = make('h2', 'h24d-name');
        nameNode.textContent = name || 'Гостиница';

        // Звёзды — сразу после названия: это первое, на что смотрят, и раньше они стояли
        // отдельной ячейкой в полосе фактов.
        if (stars) {
            var starsNode = make('span', 'h24d-stars');
            starsNode.textContent = stars;
            starsNode.setAttribute('aria-label', stars.length + ' звёзд');
            nameNode.appendChild(starsNode);
        }

        textBox.appendChild(nameNode);
        if (rating) {
            var ratingNode = make('span', 'h24d-rating');
            ratingNode.textContent = rating;
            nameNode.appendChild(ratingNode);
        }
        if (city || type) {
            // Тип объекта — тоже сюда, перед адресом: «Отель · Москва, Садовая-Каретная…».
            var cityNode = make('p', 'h24d-desc');
            cityNode.textContent = type ? (city ? type + ' · ' + city : type) : city;
            textBox.appendChild(cityNode);
        }

        // Расстояние до объекта лендинга — то, ради чего страница и сделана («6 мин. пешк.
        // до 1-й Амбулаторный проезд»). На карточке оно лежит в .center-distance: там же
        // бывает и «до центра», но одновременно они не выводятся.
        if (distance) {
            var targetNode = make('p', 'h24d-target');

            // Красная точка, а не булавка: так плашка совпадает с карточкой лендинга.
            targetNode.appendChild(make('span', 'h24d-target-dot'));

            var targetText = make('span', 'h24d-target-text');
            targetText.textContent = distance;
            targetNode.appendChild(targetText);

            textBox.appendChild(targetNode);
        }

        // «4 мин. пешк. до Маяковская» — под адресом. Данные приходят из ответа
        // /hotels/hotel/ позже, поэтому пилюля может появиться уже после открытия.
        var walkPill = buildWalkPill(card, distance);
        if (walkPill) { textBox.appendChild(walkPill); }

        // Название и адрес ставим сразу под шапкой: это первое, что читают в панели,
        // и искать его после фотографий приходилось прокруткой. На телефоне порядок
        // по-прежнему задаёт CSS (order), там всё остаётся как было.
        var headNode = panel.querySelector('.h24d-head');
        if (headNode && headNode.parentNode === panel) {
            panel.insertBefore(textBox, headNode.nextSibling);
        } else {
            panel.appendChild(textBox);
        }

        // Описание от модели — ПОД номерами (по просьбе владельца 06.12.2026). Раньше стояло
        // под адресом, до формы поиска: человек читал текст о гостинице, ещё не зная, есть ли
        // на его даты номера и почём. Теперь сначала номера и цены, потом описание.
        // Текст пишет модель (ручка /hotelabout.ashx), это секунды, поэтому блок появляется
        // скрытым и заполняется ответом.

        // Номера с тарифами — отдельным блоком под описанием: их приезжает вторым запросом,
        // и панель тогда перерисовывается.
        // Пока ответ партнёра в пути (undefined — ещё не спрашивали, null — запрос идёт),
        // показываем скелетон: иначе панель сначала пустая, а потом сразу список.
        // Полоса «Цены на соседние даты» — над номерами: выбранные даты определяют,
        // какие номера показываются ниже. Перед ней — блок «Даты и гости».
        var searchBlock = buildSearchForm(card);
        if (searchBlock) { panel.appendChild(searchBlock); }

        var ratesBlock = buildRateStrip(card);
        if (ratesBlock) { panel.appendChild(ratesBlock); }

        var cachedRooms = roomsCache[hotelIdOf(card)];
        var roomsBlock = buildRooms(cachedRooms, link, card);
        if (!roomsBlock && (cachedRooms === undefined || cachedRooms === null)) {
            roomsBlock = buildRoomsSkeleton();
        } else if (!roomsBlock && Array.isArray(cachedRooms) && !cachedRooms.length) {
            // Загрузились и оказались пустыми: вместо пустоты — вежливое пояснение.
            roomsBlock = buildRoomsEmpty(card);
        }

        // Номера показаны на другие даты (на выбранные мест нет) — говорим об этом прямо,
        // иначе непонятно, почему в блоке не те числа, что в карточке дат.
        withFallbackNote(roomsBlock, card);

        if (roomsBlock) {
            panel.appendChild(roomsBlock);
            updateRoomTrends(hotelIdOf(card));
        }

        // Описание от модели — сразу под номерами: человек уже увидел, есть ли на его даты
        // места и какие цены, и только теперь читает, что это за гостиница. Блок отдельный
        // от .h24d-text, поэтому в раскладке панели он встаёт в стек после номеров, а на
        // компьютере — в правую колонку под ними.
        var aboutBlock = make('section', 'h24d-about');
        aboutBlock.hidden = true;
        panel.appendChild(aboutBlock);
        loadHotelAbout(card, aboutBlock);

        // ---- Нижняя полоса действий ----
        // Оценки гостей — перед удобствами: блок короткий и наглядный, а список удобств
        // длинный и отодвинул бы его вниз.
        var feelBlock = buildFeatureRatings(card);
        if (feelBlock) { panel.appendChild(feelBlock); }

        // Удобства — под номерами, но выше полосы действий: это последний блок карточки.
        var amenitiesBlock = buildAmenities(card);
        if (amenitiesBlock) { panel.appendChild(amenitiesBlock); }

        // Расположение — следом: адрес и что рядом.
        var locationBlock = buildLocation(card);
        if (locationBlock) { panel.appendChild(locationBlock); }

        // Промокод — в самом низу карточки, перед полосой действий: по просьбе владельца
        // он закрывает содержимое. Раньше стоял под номерами.
        var promoBlock = buildPromoBlock();
        if (promoBlock) { panel.appendChild(promoBlock); }

        var foot = make('div', 'h24d-foot');
        var footIcons = make('div', 'h24d-foot-icons');

        if (mapButton) {
            var mapNode;
            if (mapButton.tagName === 'A' && mapButton.getAttribute('href')) {
                mapNode = make('a', 'h24d-map');
                mapNode.href = mapButton.getAttribute('href');
            } else {
                mapNode = make('button', 'h24d-map');
                mapNode.type = 'button';
                mapNode.addEventListener('click', function () {
                    try { mapButton.click(); } catch (e) { }
                });
            }
            mapNode.innerHTML = icons.map + '<span>На карте</span>';
            footIcons.appendChild(mapNode);
        }
        if (footIcons.childNodes.length) { foot.appendChild(footIcons); }

        if (link && link.getAttribute('href')) {
            var cta = make('a', 'h24d-cta');
            // Кнопка ведёт к партнёру на ВЫБРАННЫЕ даты и с выбранным числом гостей:
            // иначе человек видел там другие цены и был бы прав, что виноват сайт.
            cta.href = withStayDates(link.getAttribute('href'), searchOf(hotelIdOf(card)));
            cta.setAttribute('title', 'Откроется Яндекс Путешествия — там бронирование');
            cta.innerHTML = travelLogoMark() + '<span>Забронировать</span>' +
                '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9.5 5.5 7 6.5-7 6.5"/></svg>';
            foot.appendChild(cta);
        }
        if (foot.childNodes.length) { panel.appendChild(foot); }

        // ---- Вкладки левой сцены: фото и карта ----
        // Видны только на компьютере (на телефоне лента остаётся частью карточки, и полосу
        // прячет CSS). Карта — через API Яндекса с ключом сайта: точка ставится по
        // координатам гостиницы из API. Панорам, как в образце, у нас нет, поэтому
        // вкладок две.
        var tabsBar = make('div', 'h24d-tabs');
        var tabPhotos = make('button', 'h24d-tab is-active');
        tabPhotos.type = 'button';
        tabPhotos.textContent = 'Фото';
        var tabMap = make('button', 'h24d-tab');
        tabMap.type = 'button';
        tabMap.textContent = 'Карта';
        tabsBar.appendChild(tabPhotos);
        tabsBar.appendChild(tabMap);

        var mapBox = make('div', 'h24d-map-box');
        mapBox.hidden = true;

        var latitude = api ? Number(api.Latitude) : 0;
        var longitude = api ? Number(api.Longitude) : 0;
        var hasPoint = !isNaN(latitude) && !isNaN(longitude) && latitude !== 0 && longitude !== 0;

        // Координат нет (партнёр не ответил) — вкладка «Карта» бесполезна, не показываем.
        if (!hasPoint) { tabMap.hidden = true; }

        var photoParts = [];
        if (band) { photoParts.push(band); }
        if (stripWrap) { photoParts.push(stripWrap); }
        if (gallery) { photoParts.push(gallery); }
        // Точки отдельным узлом не двигаем: они внутри обёртки ленты и переезжают вместе с ней.

        var setStageMode = function (mode) {
            var isMap = mode === 'map';

            for (var i = 0; i < photoParts.length; i++) {
                photoParts[i].hidden = isMap;
            }
            mapBox.hidden = !isMap;

            tabPhotos.className = isMap ? 'h24d-tab' : 'h24d-tab is-active';
            tabMap.className = isMap ? 'h24d-tab is-active' : 'h24d-tab';

            // Карта создаётся при первом переключении: пока вкладку не открыли, API
            // не грузится вовсе. Ключ — тот же, что на остальных страницах сайта.
            if (isMap && !mapBox.firstChild) {
                var mapNode = make('div', 'h24d-map-canvas');
                mapNode.setAttribute('role', 'application');
                mapNode.setAttribute('aria-label', 'Гостиница на карте');
                mapBox.appendChild(mapNode);

                withYmaps(function () {
                    mapInstance = new window.ymaps.Map(mapNode, {
                        center: [latitude, longitude],
                        zoom: 16,
                        controls: ['zoomControl', 'trafficControl', 'fullscreenControl']
                    });

                    mapInstance.geoObjects.add(new window.ymaps.Placemark([latitude, longitude], {
                        hintContent: name || 'Гостиница'
                    }, {
                        preset: 'islands#blueIcon'
                    }));

                    // Контейнер мог получить размеры уже после создания карты.
                    setTimeout(function () {
                        try { mapInstance.container.fitToViewport(); } catch (e) { }
                    }, 80);
                });
            }

            // Карта переживает переключение вкладок: её не пересоздаём, а подгоняем по
            // размеру — иначе после возврата на вкладку оставалась чёрная полоса.
            if (isMap && mapInstance) {
                setTimeout(function () {
                    try { mapInstance.container.fitToViewport(); } catch (e) { }
                }, 60);
            }
        };

        tabPhotos.addEventListener('click', function () { setStageMode('photos'); });
        tabMap.addEventListener('click', function () { setStageMode('map'); });

        // Фотографий нет, а координаты есть — сразу открываем карту, иначе сцена пустая.
        if (!photos.length) {
            tabsBar.hidden = !hasPoint;
            if (hasPoint) { setStageMode('map'); }
        }

        panel.appendChild(mapBox);
        panel.appendChild(tabsBar);

        // Раскладка. На компьютере фотографии уходят в левую половину экрана, а карточка —
        // в правую. На телефоне обе обёртки «растворяются» (display: contents), дети снова
        // становятся детьми панели, и порядок остаётся прежним: шапка, факты, подробности,
        // фото, текст, действия. Поэтому разметку панели не приходится держать в двух видах.
        var stage = make('div', 'h24d-stage');
        var stack = make('div', 'h24d-stack');
        var stageParts = {
            'h24d-band': 1,
            'h24d-gallery-wrap': 1,
            'h24d-gallery': 1,
            'h24d-dots': 1,
            'h24d-tabs': 1,
            'h24d-map-box': 1
        };

        // Снимок списка детей: children — живая коллекция, и обход по ней во время
        // перемещения узлов пропускал бы элементы.
        var moving = [].slice.call(panel.children);
        for (var m = 0; m < moving.length; m++) {
            var child = moving[m];
            var goesToStage = false;
            for (var part in stageParts) {
                if (child.classList && child.classList.contains(part)) {
                    goesToStage = true;
                    break;
                }
            }
            (goesToStage ? stage : stack).appendChild(child);
        }

        panel.appendChild(stage);
        panel.appendChild(stack);

        // Панель и подложка закрывают ВСЁ окно, включая место полосы прокрутки страницы.
        // Прокрутку страницы не блокируем: это и было причиной вспышки — полоса исчезала,
        // лендинг сдвигался на её толщину, а по краю мелькала полоса фона. Страница
        // остаётся как есть, панель просто ложится поверх.
        panel.style.width = window.innerWidth + 'px';
        if (backdrop) { backdrop.style.width = window.innerWidth + 'px'; }

        document.documentElement.classList.add('h24-drawer-open');

        // Содержимое собрано — возвращаем панель в раскладку. Порядок важен: сначала
        // display, затем чтение offsetWidth (иначе читаем нулевую ширину скрытого узла и
        // переход «с чего» не начинается).
        panel.style.display = '';

        // Обязательное чтение layout перед показом. Панель создаётся в момент ПЕРВОГО
        // клика, и без этого браузер не успевает зафиксировать её закрытое состояние
        // (transform: translateX(102%)): класс is-open вешается в том же кадре, до
        // отрисовки «до», и переходить не с чего — панель появляется рывком, без выезда.
        // Чтение offsetWidth заставляет посчитать стили немедленно, и transition
        // отрабатывает как обычно. На повторных открытиях это лишняя, но безвредная работа.
        void panel.offsetWidth;

        panel.classList.add('is-open');
        backdrop.classList.add('is-open');

        // Отметка для afterDrawerSlide: всё, что придёт раньше конца выезда, отложим.
        drawerOpenedAt = Date.now();

        // Просмотр в Метрике — на каждое открытие карточки (см. trackDrawerHit).
        trackDrawerHit();

        // Даты — карте на странице: балуны и ссылки на партнёра должны быть на те же сутки,
        // что человек видит в панели.
        publishStay();

        // Прогреваем соединение с партнёром заранее: к моменту клика по «Выбрать» DNS и TLS
        // уже установлены. Никаких вкладок и скрытых фреймов при этом не открывается.
        warmPartnerHosts();

        // Запись в истории — без смены адреса: «Назад» закрывает панель, а не уводит
        // со страницы. Ссылку /hotel/{id} в адресную строку не подставляем: по просьбе
        // владельца адрес при выезде карточки остаётся прежним.
        // Флаг __hotelDrawerOpen — сигнал обработчикам страницы не перерисовывать выдачу
        // (см. close() и правку в landing.js / Search_yandex.aspx).
        try {
            if (!drawerPushed) {
                history.pushState({ h24Drawer: 1 }, '');
                drawerPushed = true;
                window.__hotelDrawerOpen = true;
            }
        } catch (e) { }

        // Хеш с номером гостиницы — единственное, что меняется в адресе. Через
        // replaceState, а не pushState: новая запись в истории сломала бы «Назад»,
        // который должен закрывать панель. С хешем ссылку можно переслать, а F5
        // открывает ту же карточку (см. openFromHash).
        setDrawerHash(card);

        // Фокус в панель: иначе Tab продолжает ходить по странице под ней.
        var focusTarget = panel.querySelector('.h24d-back') || panel;
        try { focusTarget.focus(); } catch (e) { }

        // Полный набор фотографий — следом, не задерживая открытие: карточка обычно несёт
        // один-три снимка, а партнёр отдаёт все. Приедет — панель перерисуется.
        loadImages(card);

        // Предложение на выбранные даты: ответ перерисовывает панель (номера и цены).
        // Без него панель остаётся с тем, что дала карточка.
        loadOffer(card);

        // Цены на соседние даты — по одному запросу на окно, вписываются в свои карточки.
        loadPrices(card);

        // Цены по дням для календаря НЕ предзагружаем: до тридцати запросов к партнёру на
        // каждое открытие карточки, даже если календарь никто не открывал. Спрашиваем в
        // момент открытия календаря — см. openPicker.

        // Удобства из /hotels/hotel/: придут — блок под номерами обновится на месте.
        loadHotelDetails(card);

        // Возвращаем прокрутку на прежнее место (см. keepScroll выше).
        panel.scrollTop = keepScroll;
    }

    // Панель добавляет свою запись в историю, чтобы «Назад» закрывал её, а не листал
    // выдачу. Без защиты это ломало страницу: landing.js и Search_yandex.aspx на КАЖДЫЙ
    // popstate зовут ajaxNavigate(window.location.href, false) и перерисовывают таблицу
    // результатов — то есть любой «Назад» выглядел как перезагрузка выдачи.
    //
    // Защита сделана тем же приёмом, что уже есть у карты во весь экран
    // (__hotelMapOverlayOpen в map-fullscreen-claude.js): глобальный флаг, который
    // обработчики страницы проверяют перед своим ajaxNavigate. Флаг снимается асинхронно,
    // в следующем тике: их слушатель мог быть зарегистрирован и позже нашего, и ему нужно
    // увидеть флаг ещё поднятым.
    var drawerPushed = false;

    // ---- Ссылка на открытую карточку: хеш #hotel-<id> ----------------------
    // Единственное изменение адреса при открытии панели, и только через replaceState:
    // pushState добавил бы запись в историю, и «Назад» перестал бы закрывать панель.
    // Хеш даёт две вещи: ссылку можно переслать, а F5 открывает ту же карточку.
    // Сервер хеш не видит вовсе — маршрутизация и подписи адресов не затрагиваются.
    var HASH_PREFIX = '#hotel-';

    function setDrawerHash(card) {
        var id = card ? hotelIdOf(card) : '';
        if (!id) { return; }

        try {
            history.replaceState(history.state, '', HASH_PREFIX + encodeURIComponent(id));
        } catch (e) { }
    }

    function clearDrawerHash() {
        if (!location.hash || location.hash.indexOf(HASH_PREFIX) !== 0) { return; }

        try {
            history.replaceState(history.state, '', location.pathname + location.search);
        } catch (e) { }
    }

    // Открыть карточку из адреса. Список на страницах доезжает по ajax, поэтому карточки
    // может ещё не быть: пробуем несколько секунд, а не один раз.
    function openFromHash() {
        var match = /^#hotel-([^\s]+)$/.exec(location.hash || '');
        if (!match) { return; }

        var wanted = decodeURIComponent(match[1]);
        var attempts = 0;

        var attempt = function () {
            var cards = document.querySelectorAll('.hotel-card[data-hotel-id]');

            for (var i = 0; i < cards.length; i++) {
                if (cards[i].getAttribute('data-hotel-id') === wanted) {
                    open(cards[i]);
                    // Открытие из ссылки — тоже открытие: считаем его целью.
                    if (typeof ym === 'function') {
                        ym(9288445, 'reachGoal', 'open_card_hotel');
                    }
                    return;
                }
            }

            attempts++;
            if (attempts > 20) { return; }   // ~5 секунд ожидания списка
            window.setTimeout(attempt, 250);
        };

        attempt();
    }

    function close(fromHistory) {
        if (!panel) { return; }

        panel.classList.remove('is-open');
        backdrop.classList.remove('is-open');
        document.documentElement.classList.remove('h24-drawer-open');
        panel.style.width = '';
        if (backdrop) { backdrop.style.width = ''; }
        currentCard = null;

        // Следующее открытие снова даёт просмотр в Метрике: проверка в trackDrawerHit
        // снимается вместе с закрытием карточки.
        drawerHitSent = false;

        // Освобождаем содержимое панели ПОСЛЕ того, как она уехала. Иначе в скрытом узле
        // остаются десятки раскодированных фотографий, и чем дольше листаешь выдачу, тем
        // тяжелее становится каждый следующий выезд. Кэши данных (фото, номера, цены)
        // остаются — повторное открытие той же гостиницы по-прежнему без запросов.
        //
        // Ждём transitionend самой панели, а не фиксированные 320 мс: длительность перехода
        // задаёт CSS (сейчас .26s), и при её изменении контент очищался бы ещё во время
        // выезда — панель «мигала» бы пустотой на полпути. Таймер оставлен страховкой на
        // случай, если transitionend не придёт (вкладка в фоне).
        (function () {
            var emptied = false;

            var onSlideOut = function (event) {
                if (event && event.target !== panel) { return; }
                if (event && event.propertyName && event.propertyName !== 'transform') { return; }
                window.setTimeout(emptyPanel, 40);
            };

            var emptyPanel = function () {
                if (emptied) { return; }
                emptied = true;

                panel.removeEventListener('transitionend', onSlideOut);
                if (panel && !panel.classList.contains('is-open')) { panel.innerHTML = ''; }
            };

            panel.addEventListener('transitionend', onSlideOut);
            window.setTimeout(emptyPanel, 600);
        })();

        if (lastFocus && lastFocus.focus) {
            try { lastFocus.focus(); } catch (e) { }
        }

        if (!fromHistory && drawerPushed) {
            // Отматываем нашу запись. Флаг намеренно оставляем поднятым: popstate от этого
            // же back() не должен запустить перерисовку выдачи — снимет его обработчик ниже.
            // Адрес при этом вернётся сам: back уходит на запись, где хеша ещё не было.
            drawerPushed = false;
            try { history.back(); } catch (e) { window.__hotelDrawerOpen = false; }
            return;
        }

        // Сюда попадаем при закрытии «Назад» или когда своей записи в истории нет:
        // убираем хеш вручную, иначе адрес останется «карточкой», которой уже нет.
        if (fromHistory) { clearDrawerHash(); }

        drawerPushed = false;
        window.__hotelDrawerOpen = false;
    }

    window.addEventListener('resize', function () {
        if (panel && panel.classList.contains('is-open')) {
            panel.style.width = window.innerWidth + 'px';
            if (backdrop) { backdrop.style.width = window.innerWidth + 'px'; }
        }
    });

    window.addEventListener('popstate', function () {
        // Карта, открытая из панели, закрывается своей кнопкой и своим Escape. Её закрытие
        // отматывает запись истории, и раньше это же событие закрывало панель — человек
        // закрывал карту, а вместе с ней исчезала и карточка гостиницы.
        if (window.__hotelMapOverlayOpen) { return; }

        if (panel && panel.classList.contains('is-open')) { close(true); }
        drawerPushed = false;
        window.setTimeout(function () { window.__hotelDrawerOpen = false; }, 0);
    }, false);

    // Открытие по клику. Слушаем документ, а не каждую карточку: карточки
    // дорисовываются после поиска и подгрузки страниц.
    //
    // Где панель НЕ перехватывает: лендинги с фидом Островка — панель тянет данные
    // Яндекс.Путешествий и по островковским гостиницам показала бы пустые номера и
    // удобства. Признак такой страницы — meta price-currency: Landing.aspx и
    // Search_yandex.aspx выводят её только для фида Островка.
    //
    // /online (живой поиск Яндекса) перехватывается наравне с лендингами — просил
    // владелец: карточки там те же, с data-hotel-id, и панель открывается по тому же
    // клику. Партнёрская кнопка «Наличие мест» внутри карточки при этом тоже открывает
    // панель, а не уводит к партнёру.
    var ostrovokPage = !!document.querySelector('meta[name="price-currency"]');
    // Решение владельца 07.12.2026: панель по клику работает ТОЛЬКО на лендинге Казани
    // (/kazan/3). На всех остальных страницах — лендингах и живом поиске /online — клик
    // по карточке ведёт сразу к партнёру, как было до появления панели.
    //
    // Островковская выдача остаётся без панели и в Казани: она тянет данные Яндекс.Путешествий
    // и по островковским гостиницам показала бы пустые номера.
    var interceptCards = !ostrovokPage && /^\/kazan\/3(\/|$)/i.test(location.pathname);

    // Ссылка вида /catalog/...#hotel-123 — открыть эту карточку. Список может доехать
    // позже, поэтому openFromHash ждёт появления карточки несколько секунд.
    openFromHash();

    // Фаза перехвата (true) и stopPropagation нужны там, где перехватываем: у страницы
    // выдачи свой обработчик карточки, и для клика мимо ссылки он делает window.open на
    // партнёра — такой вызов preventDefault не останавливает. Гасим клик до него.
    document.addEventListener('click', function (event) {
        if (!interceptCards) { return; }
        if (event.defaultPrevented) { return; }
        if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) { return; }
        if (!event.target || !event.target.closest) { return; }
        if (event.target.closest(skipSelector)) { return; }

        var card = event.target.closest('.hotel-card');
        if (!card) { return; }

        // Карточки локального поиска («рядом с вами») — якорь #local-…, hotel_id у них нет:
        // клик по ним только подсвечивает точку на карте, панель открывать нечему.
        if (!card.hasAttribute('data-hotel-id')) { return; }

        event.preventDefault();
        event.stopPropagation();

        // Цель Метрики — именно открытие карточки человеком. Стоит здесь, а не в open(),
        // потому что open() вызывается ещё и на каждую догрузку данных: там цель считала
        // бы одно открытие по нескольку раз.
        if (typeof ym === 'function') {
            ym(9288445, 'reachGoal', 'open_card_hotel');
        }

        open(card);
    }, true);

    // Клик мимо списка гостей закрывает его. Один слушатель на документ, а не по одному
    // на каждую перерисовку формы: иначе они копились бы с каждым открытием панели.
    document.addEventListener('click', function (event) {
        var menus = document.querySelectorAll('.h24d-guests-menu');

        for (var i = 0; i < menus.length; i++) {
            var menu = menus[i];
            if (menu.hidden) { continue; }

            var box = menu.parentNode;
            if (box && box.contains(event.target)) { continue; }

            menu.hidden = true;

            var button = box ? box.querySelector('.is-guests') : null;
            if (button) { button.setAttribute('aria-expanded', 'false'); }
        }
    }, false);

    document.addEventListener('keydown', function (event) {
        // Пока открыт просмотрщик фото, Esc закрывает его, а не панель.
        if (viewer && viewer.classList.contains('is-open')) { return; }

        if (event.key === 'Escape' || event.keyCode === 27) { close(); }
    }, false);
})();
</script>
<!-- h24-drawer-ready-snippet:end -->


<%-- Билетной панели «Ж/д билеты / Авиабилеты» внизу экрана телефона больше нет —
     убрал владелец. Переменная --ticket-bar-h в footer.css оставлена и равна нулю:
     от неё считают отступы плавающие кнопки помощника. --%>

    <%-- Избранное вошедшего посетителя живёт не только в браузере, но и в базе, и
         скрипту (wishlist.js) нужно знать две вещи: что человек вошёл и каким разовым
         ключом подписывать запросы к /favorites.ashx. Саму cookie входа скрипт
         прочитать не может — она HttpOnly. Не вошёл — этой строки нет вовсе, и скрипт
         работает как раньше, целиком в браузере. --%>
    <% If AccountSignedIn Then %>
    <script>window.hotel24Account = { fk: "<%= AccountFormKey %>" };</script>
    <% End If %>

    <%-- Счётчики — Метрика, своя картинка для клиентов без JavaScript и Google Analytics.
         Страница может их выключить (ShowCounters="false" у тега uc:Footer): так сделано на
         /register, /login и /account — это не страницы сайта в смысле посещаемости, и
         поведение человека на форме входа ни Метрике, ни Google знать незачем. --%>
    <% If ShowCounters Then %>
    <script type="text/javascript">(function(m,e,t,r,i,k,a){m[i] = m[i] || function () { (m[i].a = m[i].a || []).push(arguments) };
m[i].l=1*new Date();for (var j = 0; j < document.scripts.length; j++) {if (document.scripts[j].src === r) { return; }}
k=e.createElement(t),a=e.getElementsByTagName(t)[0],k.async=1,k.src=r,a.parentNode.insertBefore(k,a)})(window, document, "script", "https://mc.yandex.ru/metrika/tag.js", "ym");
ym(9288445, "init", {
clickmap:true,trackLinks:true,accurateTrackBounce:true,
webvisor:true,trackHash:true});</script>
    <noscript><div><img src="https://mc.yandex.ru/watch/9288445" style="position:absolute; left:-9999px;" alt="" /></div></noscript>
    <%-- Своя невидимая картинка рядом с яндексовой и ровно по тому же принципу: содержимое
         noscript браузер грузит только при выключенном JavaScript. Значит каждое обращение к
         px.gif в логе IIS — клиент без JS, то есть почти наверняка обходчик, а не человек.
         Кто это был, видно на /stat?view=logs в разделе "Клиенты без JavaScript".

         Ни обработчика, ни записи в базу: это обычный файл в 43 байта, считает его разбор
         логов. Путь страницы и метка времени в адресе — см. PixelUrl в Footer.ascx.vb. --%>
    <noscript><div><img src="<%= PixelUrl %>" style="position:absolute; left:-9999px;" width="1" height="1" alt="" /></div></noscript>
    <script async src="https://www.googletagmanager.com/gtag/js?id=G-SKK0LCWDQ7"></script>
    <script>window.dataLayer = window.dataLayer || [];
function gtag() {dataLayer.push(arguments); }
gtag("js", new Date());gtag("config", "G-SKK0LCWDQ7");</script>
    <% End If %>

    <script src="/footer.js?v=<%= HotelsFormat.AssetVersion("~/footer.js") %>"></script>
