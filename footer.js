

(function () {
    var bar = document.getElementById('mobileNavBar');
    if (bar) document.body.insertBefore(bar, document.body.firstChild);
})();

function toggleMobileNav() {
    var drawer = document.getElementById('mobileNavDrawer');
    if (drawer.classList.contains('open')) {
        closeMobileNav();
    } else {
        drawer.classList.add('open');
        document.getElementById('mobileNavBackdrop').classList.add('open');
        document.querySelector('.mobile-nav-burger').setAttribute('aria-expanded', 'true');
        document.body.style.overflow = 'hidden';
    }
}
function closeMobileNav() {
    document.getElementById('mobileNavDrawer').classList.remove('open');
    document.getElementById('mobileNavBackdrop').classList.remove('open');
    document.querySelector('.mobile-nav-burger').setAttribute('aria-expanded', 'false');
    document.body.style.overflow = '';
}

/* Спиннер внутри кнопки, по которой только что кликнули: пока браузер грузит следующую
   страницу, кнопка показывает, что клик принят (и заодно не даёт нажать второй раз).
   Вешается на submit формы и на клик по ссылкам-кнопкам — то есть только там, где
   действительно начинается загрузка. Внутри #ajaxRegion не трогаем: там выдача
   перерисовывается аяксом и загрузку показывает скелетон списка (см. landing.js), а
   кнопка так и осталась бы крутиться. Стили — .btn-loading в footer.css. */
(function () {
    var LOADING_CLASS = 'btn-loading';
    /* Ссылки-кнопки, которые уводят на другую страницу. Обычные ссылки в тексте сюда не
       попадают; любому элементу можно включить спиннер атрибутом data-spinner. */
    var LINK_SELECTOR = 'a.page-btn, a.btn, a.rasp-buy-btn, [data-spinner]';
    /* Страховка: если перехода так и не случилось (отменили, ушло в новую вкладку,
       браузер показал диалог), спиннер гаснет сам — вечная крутилка хуже обычной кнопки. */
    var RESET_MS = 12000;

    function startSpinner(el) {
        if (!el || el.disabled || el.classList.contains(LOADING_CLASS)) {
            return;
        }
        /* Спиннер рисуется через ::after, а у <input> псевдоэлементов нет — там кнопка
           просто осталась бы с невидимой надписью. Сейчас все кнопки отправки —
           <button>, но пусть проверка стоит. */
        if (el.tagName === 'INPUT') {
            return;
        }

        /* Цвет спиннера снимаем с кнопки заранее: в .btn-loading текст становится
           прозрачным, и currentColor внутри уже не годится. */
        if (window.getComputedStyle) {
            el.style.setProperty('--btn-spinner', window.getComputedStyle(el).color);
        }

        el.classList.add(LOADING_CLASS);
        el.setAttribute('aria-busy', 'true');
        window.setTimeout(function () { stopSpinner(el); }, RESET_MS);
    }

    function stopSpinner(el) {
        if (!el) {
            return;
        }
        el.classList.remove(LOADING_CLASS);
        el.removeAttribute('aria-busy');
        el.style.removeProperty('--btn-spinner');
    }

    function stopAllSpinners() {
        var list = document.querySelectorAll('.' + LOADING_CLASS);
        for (var i = 0; i < list.length; i++) {
            stopSpinner(list[i]);
        }
    }

    function isAjaxArea(el) {
        return !!(el && el.closest && el.closest('#ajaxRegion'));
    }

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (e.defaultPrevented || !form || isAjaxArea(form)) {
            return;
        }
        /* submitter — сама нажатая кнопка (её и крутим). Если браузер его не даёт,
           берём первую submit-кнопку формы: в наших формах она одна. */
        var btn = e.submitter ||
            form.querySelector('button[type="submit"], input[type="submit"], button:not([type])');
        startSpinner(btn);
    });

    document.addEventListener('click', function (e) {
        if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
            return;
        }
        var el = e.target.closest ? e.target.closest(LINK_SELECTOR) : null;
        if (!el || isAjaxArea(el)) {
            return;
        }
        if (el.classList.contains('disabled') || el.hasAttribute('download')) {
            return;
        }
        if (el.tagName === 'A') {
            /* Новая вкладка, якорь или javascript: — страница остаётся на месте. */
            if (el.target && el.target !== '_self') {
                return;
            }
            var href = el.getAttribute('href');
            if (!href || href.charAt(0) === '#' || href.toLowerCase().indexOf('javascript:') === 0) {
                return;
            }
        }
        startSpinner(el);
    });

    /* Уход со страницы и возврат «назад» из кэша браузера: кнопка не должна остаться
       с крутилкой. */
    window.addEventListener('pagehide', stopAllSpinners);
    window.addEventListener('pageshow', stopAllSpinners);

    /* Для кода, который сам решает, когда загрузка закончилась. */
    window.hotelButtonSpinnerStop = stopAllSpinners;
})();

/* ---- Переход к партнёру: цель Метрики и событие GA4 --------------------------------
   У выдачи Островка цель ostrovok, у яндексовой — travel_yandex. Какой
   партнёр наполнил страницу, говорит она сама в window.temp: "dataSource"/"partner" (см.
   MapTempScript в Search_yandex.aspx.vb и MapTempJson в Landing.aspx.vb) — по тем же полям
   карта решает, куда дозагружать метки при перемещении.

   Живёт в общем файле, потому что переходов к партнёру несколько и они в разных местах:
   карточка выдачи (landing.js и скрипт внутри Search_yandex.aspx), карточка и балун на
   карте (map-fullscreen-claude.js). Цель у них одна, а в карточках до этого стояла жёстко
   вписанная яндексовая — на выдаче Островка она уводила статистику не туда.

   null — партнёра у страницы нет вовсе (страницы без выдачи): цель тогда не отправляется. */
/* Настройки страницы (window.temp) — с подстраховкой.

   Их собирает карта (map-fullscreen-claude.js), читая data-temp у #mapTempData. Беда в
   том, что на лендинге карта грузится ЛЕНИВО, после события load и в простое главного
   потока (см. загрузчик внизу Landing.aspx): до этого момента window.temp не существует.
   А цель перехода определяется именно по нему — то есть клик по карточке в первые секунды
   после открытия страницы не давал ни цели Метрики, ни события GA4. Терялись как раз самые
   быстрые переходы, и терялись молча.

   Поэтому читаем тот же атрибут сами: данные уже лежат в разметке, ждать ради них
   стокилобайтный скрипт карты незачем. Разобранное кладём в window.temp — карта первым
   делом проверяет, не собран ли он уже, и повторно разбирать не станет.

   На странице поиска temp задаётся обычным инлайновым скриптом (MapTempScript), там этой
   беды нет, и ветка с #mapTempData просто не срабатывает. */
function pageTemp() {
    if (window.temp) return window.temp;

    var el = document.getElementById('mapTempData');
    if (!el) return null;

    try {
        window.temp = JSON.parse(el.getAttribute('data-temp'));
    } catch (e) {
        return null;
    }

    return window.temp;
}

function partnerOutboundGoal() {
    var t = pageTemp();
    if (!t) return null;
    if (t.dataSource === 'ostrovok' || t.partner === 'ostrovok') return 'ostrovok';
    if (t.partner === 'yandex' || t.dataSource === 'bigdata') return 'travel_yandex';
    return null;
}

/* Ведёт ли ссылка на наш же сайт.

   Нужно потому, что карточка лендинга ведёт ДВУМЯ способами: к партнёру или на нашу
   страницу гостиницы (/hotel/{id}, см. HotelsFormat.OwnHotelCardLinkHtml). Класс у обеих
   ссылок один — .hotel-card-link, — и до этой правки цель Метрики уходила в обоих
   случаях. Переход внутри сайта партнёрским не является, и считать его так значит
   завышать число уходов к партнёру.

   Сравнение через элемент <a>, а не через URL: тот разбирает относительные адреса только
   с базой, а поддержка его в старых встроенных браузерах неровная. Браузер же достроит
   относительный адрес сам, ровно так же, как при переходе. */
function isOwnSiteUrl(href) {
    if (!href) return true;
    if (href.charAt(0) === '#') return true;

    var probe = document.createElement('a');
    probe.href = href;
    if (!probe.host) return true;

    return probe.host === location.host;
}

/* Название и цена карточки — чтобы в отчёте был виден не только факт перехода.
   Читаются из data-hotel-name/data-hotel-price карточки (старые карточки — из скрытых .title/.price_deal):
   других данных о гостинице в разметке нет, а выдумывать их неоткуда. Чего не нашли —
   того не отправляем: пустой параметр в отчёте хуже отсутствующего. */
function partnerOutboundCardInfo(context) {
    var info = {};
    var card = context.card;

    /* Карточка выдачи: имя и цена лежат в скрытых span'ах. Карточка карты строится
       скриптом, этих span'ов у неё нет — там те же данные приходят в context готовыми
       (name/price), их и берём. */
    var name = context.name || '';
    var priceText = context.price ? String(context.price) : '';

    if (card && card.getAttribute) {
        if (!name) name = card.getAttribute('data-hotel-name') || '';
        if (!priceText) priceText = card.getAttribute('data-hotel-price') || '';
    }
    if (card && card.querySelector) {
        if (!name) {
            var nameEl = card.querySelector('.title');
            if (nameEl) name = nameEl.textContent || '';
        }
        if (!priceText) {
            var priceEl = card.querySelector('.price_deal');
            if (priceEl) priceText = priceEl.textContent || '';
        }
    }

    name = name.trim();
    if (name) info.hotel_name = name.slice(0, 100);

    /* Цена приходит текстом ("от 12 000 ₸"), поэтому число вытаскиваем цифрами — тем же
       приёмом, что и карта (getAllHotels в map-fullscreen-claude.js). Не разобралось или
       ноль — параметра просто не будет. */
    var priceDigits = priceText.replace(/[^\d]/g, '');
    if (priceDigits) {
        var price = parseInt(priceDigits, 10);
        if (price > 0) info.hotel_price = price;
    }

    return info;
}

/* Отправить цель Метрики и событие GA4. Вызывается прямо из обработчика клика: переход
   делает браузер сам, ничего не отменяем и ничего не ждём — карточки открываются в новой
   вкладке, страница остаётся, и времени на отправку достаточно.

   context (всё необязательно):
     place — откуда ушли: 'card', 'map_card', 'map_balloon';
     link  — сам элемент ссылки, по нему проверяется, наружу ли она ведёт;
     url   — адрес перехода, когда ссылки как элемента нет (карточки карты и избранного
             открываются через window.open);
     card  — элемент карточки выдачи, из него берутся название и цена;
     name, price — то же самое готовыми значениями, для карточек карты: их строит скрипт,
             и скрытых span'ов с названием и ценой у них нет.

   Вызов без аргументов работает как раньше — цель уходит, событие тоже, просто без
   подробностей. */
/* Партнёр по адресу перехода — запасной путь для страниц без выдачи.

   На странице гостиницы (/hotel/{id}) никакого window.temp нет: выдачи там нет и карта
   своя. А переходы к партнёру есть — кнопка "Посмотреть цены" и кнопка "Найти" в блоке
   дат, — и определить партнёра по странице не по чему. Зато видно по самому адресу, куда
   ссылка ведёт.

   Для карточек выдачи этот путь НЕ используется: там партнёр берётся по странице, и это
   осознанно (см. partnerOutboundGoal выше). Здесь он только тогда, когда страница о
   партнёре молчит. */
function partnerFromUrl(href) {
    if (!href) return null;

    var probe = document.createElement('a');
    probe.href = href;

    var host = (probe.host || '').toLowerCase();
    if (host.indexOf('ostrovok.ru') >= 0) return 'ostrovok';
    if (host.indexOf('yandex.') >= 0) return 'travel_yandex';

    return null;
}

/* Сохранить клик в своей базе — рядом с целями Метрики и GA4, но независимо от них.

   Зачем вообще, если уход к партнёру уже считают два счётчика: в их отчётах клик виден
   числом, а сверить это число со списком заказов из партнёрского отчёта нечем — ни
   страницы, ни точного времени там не достать. Своя таблица даёт и то и другое
   (см. partner_clicks_table.sql и Hit.ashx).

   sendBeacon, а не fetch или XHR: карточки выдачи открываются в новой вкладке, но не все
   переходы такие — кнопка "Найти рейсы" на лендингах расписаний уходит из той же, — а
   обычный запрос браузер при уходе со страницы отменяет. Beacon он обязан довезти.
   Ответ не нужен: обработчик отвечает 204 и пишет в базу уже после ответа.

   Нет поддержки beacon (старые встроенные браузеры) — просто не пишем. Клик всё равно
   сосчитан Метрикой, и ронять переход ради своей статистики нельзя: любая ошибка здесь
   прервала бы обработчик клика, а за ним и сам переход. Отсюда try.

   Тело идёт как Blob с типом формы — иначе sendBeacon ставит text/plain, и Request.Form
   на стороне ASP.NET остаётся пустым. Где Blob не знают, те же поля уходят строкой
   запроса: обработчик читает сначала форму, потом её (Field в Hit.ashx). */
function sendPartnerClickHit(goal, context) {
    if (!navigator || typeof navigator.sendBeacon !== 'function') return;

    try {
        var info = partnerOutboundCardInfo(context);
        var t = pageTemp();

        var body = 'u=' + encodeURIComponent(location.href.slice(0, 300)) +
            '&p=' + encodeURIComponent(goal) +
            '&pl=' + encodeURIComponent(context.place || 'card');

        /* Метка «клик со страницы-лендинга»: Hit.ashx по ней ставит подсостояние 701
           (журнал IIS: sc-substatus=701), без неё — 702. Лендинг узнаётся по тому же
           признаку, что отличает его от /online: #ajaxRegion с data-landing-region. */
        if (document.querySelector('#ajaxRegion[data-landing-region="1"]')) {
            body += '&ld=1';
        }

        if (info.hotel_name) body += '&h=' + encodeURIComponent(info.hotel_name);
        if (info.hotel_price) body += '&pr=' + encodeURIComponent(info.hotel_price);
        if (t && t.currency) body += '&c=' + encodeURIComponent(t.currency);

        /* Адрес СТРОГО в нижнем регистре, хотя файл на диске называется Hit.ashx.

           В web.config есть правило Lowercase_urls: любой адрес с заглавной буквой оно
           отдаёт как 301 на тот же адрес в нижнем регистре. А браузер, получив 301,
           повторяет запрос методом GET — метод POST при таком перенаправлении теряется.
           Обработчик принимает только POST и отвечал 405, запись не делалась:
             GET http://localhost:81/hit.ashx 405 (Method Not Allowed)
           Остальным вызовам .ashx на сайте (CitySuggest, RaspCitySuggest) это лишний
           переход, но они и так GET, поэтому работают и беды не видно. Здесь видно.

           Не "исправлять" обратно на /Hit.ashx: Windows регистр в именах файлов не
           различает, и обработчик по адресу в нижнем регистре находится. */
        if (typeof Blob === 'function') {
            navigator.sendBeacon('/hit.ashx', new Blob([body], { type: 'application/x-www-form-urlencoded' }));
        } else {
            navigator.sendBeacon('/hit.ashx?' + body);
        }
    } catch (e) {
    }
}

function reachPartnerOutboundGoal(context) {
    context = context || {};

    /* Переход внутри сайта партнёрским не считаем. Проверяем только когда адрес известен:
       иначе (вызов без контекста) ведём себя как прежде и отправляем. */
    var href = context.url || (context.link ? context.link.getAttribute('href') : '');
    if (href && isOwnSiteUrl(href)) return;

    /* Сначала партнёр страницы, и только если страница молчит — партнёр по адресу.
       Исключение — лендинг Казани: выдача там из Островка, а карта и window.temp
       по-прежнему bigdata (Яндекс), поэтому страница называет не того партнёра.
       Если сама ссылка ведёт на Островок, верим ссылке: цель Метрики должна совпадать
       с тем, куда человек действительно ушёл. */
    var pageGoal = partnerOutboundGoal();
    var urlGoal = partnerFromUrl(href);
    var goal = (urlGoal === 'ostrovok' && pageGoal === 'travel_yandex') ? urlGoal : (pageGoal || urlGoal);
    if (!goal) return;

    if (typeof ym === 'function') ym(9288445, 'reachGoal', goal);

    if (typeof gtag === 'function') {
        var params = partnerOutboundCardInfo(context);
        params.partner = goal;
        params.place = context.place || 'card';

        /* Валюта страницы — та же, в которой показана цена (см. temp.currency,
           MapTempJson). Без неё hotel_price нечитаем: 12 000 чего? */
        var t = pageTemp();
        if (t && t.currency) params.currency = t.currency;

        /* Имя события своё, а не рекомендованное GA4 select_item: это уход на сайт
           партнёра, а не выбор товара внутри своей витрины. value намеренно не ставим —
           в GA4 это денежная ценность события, и цена гостиницы ею не является:
           комиссию мы получаем не с клика и не в этом размере. */
        gtag('event', 'partner_click', params);
    }

    sendPartnerClickHit(goal, context);
}


/* ---- Панель «Сортировать / Фильтры / Карта»: показывать при движении вверх ----
 *
 * На телефоне эта панель липкая и раньше висела наверху всегда, отъедая у выдачи полсотни
 * точек высоты. Просил владелец: листаешь вниз — панель уезжает, повёл вверх — вернулась.
 *
 * Прячет и показывает только класс (is-tucked), сдвиг и движение — в footer.css: скрипту
 * тут знать про точки и миллисекунды незачем.
 *
 * Живёт в footer.js, а не в landing.js, потому что панель одна и та же на лендинге и на
 * выдаче /online, а footer.js подключён на обеих (Footer.ascx). Второй копии быть не
 * должно: разойдутся — и на одной странице панель поведёт себя иначе, чем на другой.
 *
 * Три решения, которые стоит знать.
 *
 * Порог в 8 точек: без него панель дёргалась бы на каждом дрожании пальца и на отскоке
 * прокрутки в конце списка.
 *
 * Верхние 120 точек страницы — панель всегда видна. Там она и так стоит на своём месте в
 * потоке, и прятать её значит мигать ею на первом же касании.
 *
 * Считаем в requestAnimationFrame: обработчик прокрутки на телефоне зовут десятки раз в
 * секунду, и трогать разметку на каждый вызов — верный способ получить рывки. */
(function () {
    var bar = document.querySelector('.mobile-toolbar');

    if (!bar) {
        return;
    }

    var lastY = Math.max(0, window.pageYOffset || 0);
    var waiting = false;


    function scrollTop() {
        return Math.max(0, window.pageYOffset || document.documentElement.scrollTop || 0);
    }

    function apply() {
        waiting = false;

        var y = scrollTop();
        var delta = y - lastY;

        if (y <= 120) {
            bar.classList.remove('is-tucked');
            lastY = y;
            return;
        }

        if (Math.abs(delta) < 8) {
            return;
        }

        bar.classList.toggle('is-tucked', delta > 0);
        lastY = y;
    }

    window.addEventListener('scroll', function () {
        if (waiting) {
            return;
        }

        waiting = true;
        window.requestAnimationFrame(apply);
    }, { passive: true });
})();

/* Панель «Сортировать · Фильтры · Карта» на телефоне стоит рядом со списком гостиниц,
   а не под строкой поиска (просил владелец): кнопки относятся именно к списку, а под
   поиском панель отодвигала заголовок и текст.

   Переносим ТОТ ЖЕ элемент, а не копию: на нём уже висят обработчики (карта — из
   map-fullscreen-claude.js, «прилипание» при прокрутке — из блока выше), и копия их
   потеряла бы.

   После подмены #ajaxRegion (сортировка, фильтры, номера страниц) сервер отдаёт разметку
   без панели, и наш элемент остаётся отсоединённым, но живым. Поэтому следим за
   изменениями и вставляем его на место снова; на компьютере возвращаем туда, где он
   стоял в разметке.

   Наблюдатель смотрит за всем body: панель нужна и на лендинге, и в живом поиске (/online),
   а регион подмены у них один и тот же. Своя же вставка вызовет ещё одно срабатывание —
   на нём проверка «уже на месте» срабатывает и ничего не меняется, поэтому цикла нет. */
(function () {
    var bar = document.querySelector('.mobile-toolbar');

    if (!bar || !bar.parentNode) {
        return;
    }

    var home = bar.parentNode;
    var homeNext = bar.nextSibling;
    var mobile = window.matchMedia('(max-width: 760px)');

    function anchor() {
        var region = document.getElementById('ajaxRegion') || document;

        return region.querySelector('.hotel-list-header') ||
               region.querySelector('.hotel-list') ||
               region.querySelector('.ya-results');
    }

    function place() {
        if (!mobile.matches) {
            if (bar.parentNode !== home) {
                home.insertBefore(bar, homeNext && homeNext.parentNode === home ? homeNext : null);
            }

            return;
        }

        var target = anchor();

        if (!target || !target.parentNode) {
            return;
        }

        if (bar.parentNode === target.parentNode && bar.nextElementSibling === target) {
            return;
        }

        target.parentNode.insertBefore(bar, target);
    }

    place();

    if (window.MutationObserver) {
        var scheduled = false;

        new MutationObserver(function () {
            if (scheduled) {
                return;
            }

            scheduled = true;
            window.requestAnimationFrame(function () {
                scheduled = false;
                place();
            });
        }).observe(document.body, { childList: true, subtree: true });
    }

    if (mobile.addEventListener) {
        mobile.addEventListener('change', place);
    } else if (mobile.addListener) {
        mobile.addListener(place);
    }
})();

/* Кнопка «Скопировать» у промокода. Разметку блока собирает
   HotelsFormat.PromoCodeBlockHtml, и стоит он в живом поиске, на странице гостиницы и в
   /promocodes — то есть на страницах с разными скриптами. Поэтому обработчик здесь:
   footer.js подключён везде.

   Слушаем документ, чтобы один обработчик работал для всех промоблоков на странице.

   Копируем не текст кнопки и не содержимое соседнего элемента, а значение из
   data-promo-code: так копируется ровно код, без пробелов и переносов, которые могли бы
   попасть из разметки.

   Два способа копирования, и второй не лишний: navigator.clipboard есть только на HTTPS
   (и на localhost), а на сайте бывают и http-адреса — там работает старый execCommand. Не
   вышло ни так, ни так — код остаётся на экране, его можно выделить двойным щелчком
   (user-select: all в footer.css), поэтому молчим, а не пугаем ошибкой. */
(function () {
    var RESTORE_MS = 2000;

    function copyText(text) {
        if (navigator.clipboard && window.isSecureContext) {
            return navigator.clipboard.writeText(text);
        }

        return new Promise(function (resolve, reject) {
            var area = document.createElement('textarea');
            area.value = text;
            // Вне экрана, но не display:none: из скрытого поля копировать нечего.
            area.setAttribute('readonly', '');
            area.style.position = 'fixed';
            area.style.top = '-1000px';
            area.style.opacity = '0';
            document.body.appendChild(area);
            area.select();

            var ok = false;
            try {
                ok = document.execCommand('copy');
            } catch (e) {
                ok = false;
            }

            document.body.removeChild(area);
            if (ok) { resolve(); } else { reject(); }
        });
    }

    function done(button) {
        if (button.dataset.restoreTimer) {
            clearTimeout(Number(button.dataset.restoreTimer));
        }

        var original = button.dataset.copyLabel || button.textContent;
        button.dataset.copyLabel = original;
        button.textContent = 'Скопировано';
        button.classList.add('is-copied');

        button.dataset.restoreTimer = String(setTimeout(function () {
            button.textContent = original;
            button.classList.remove('is-copied');
            delete button.dataset.restoreTimer;
        }, RESTORE_MS));
    }

    document.addEventListener('click', function (event) {
        var button = event.target.closest ? event.target.closest('.promo-copy') : null;
        if (!button) {
            return;
        }

        var code = button.getAttribute('data-promo-code');
        if (!code) {
            return;
        }

        event.preventDefault();

        copyText(code).then(function () {
            done(button);
        }, function () {
            /* Копирование не разрешили — ничего не говорим: код виден на странице. */
        });
    });
})();

/* Цель Метрики на переходах в афишу Яндекса: баннер в ленте карточек лендинга и ссылка
   в сниппете под заголовком — обе собирает Landing.aspx.vb.

   Обработчик один и на делегировании: ссылки рисует сервер, их две, и свой обработчик
   на каждую был бы двумя местами, которые однажды разойдутся.

   Имя цели берётся из самой ссылки (data-goal), а не зашито здесь: понадобится вторая
   цель — хватит атрибута в разметке, скрипт трогать не придётся.

   Переход открывается в новой вкладке (target="_blank"), страница остаётся на месте, и
   Метрика успевает отправить событие сама — ни sendBeacon, ни задержки перед уходом тут
   не нужны. */
(function () {
    document.addEventListener('click', function (event) {
        var link = event.target && event.target.closest ? event.target.closest('a[data-goal]') : null;

        if (!link) {
            return;
        }

        var goal = link.getAttribute('data-goal');

        if (!goal) {
            return;
        }

        if (typeof ym === 'function') {
            ym(9288445, 'reachGoal', goal);
        }
    });
})();
