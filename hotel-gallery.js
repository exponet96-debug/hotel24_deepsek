// Фотогалерея страницы гостиницы /hotel/{id}.
//
// Разметку мозаики рисует сервер (HotelsFormat.RenderHotelPageGallery): пять снимков и
// спрятанный блок application/json со всеми адресами. Этот файл добавляет к ней два экрана:
//
//   1. Модалка "все фото" — сетка миниатюр, прокручивается.
//   2. Просмотрщик — один большой кадр, стрелки, лента миниатюр внизу.
//
// Оба собираются один раз при первом открытии и дальше переиспользуются: фото бывают
// сотнями, и держать в DOM три сотни img на странице, которую могут и не открыть, незачем.
//
// Без этого файла страница остаётся рабочей: видно пять фото, клик просто ничего не делает.
(function () {
    'use strict';

    // photos — набор, который сейчас показывает просмотрщик. Обычно это фотографии самой
    // гостиницы (pagePhotos), но тем же просмотрщиком открываются и снимки конкретного
    // номера из блока «Свободные номера» (см. usePhotos и window.hotelRoomPhotos внизу).
    // Поэтому список один, а источников у него два, и перед открытием его всегда задают
    // явно: иначе человек, посмотревший номер, увидел бы его кадры в галерее гостиницы.
    var photos = [];
    var pagePhotos = [];
    var hotelTitle = '';
    var gridModal = null;
    var viewer = null;
    var viewerIndex = 0;
    // Элемент, с которого начали: по Esc возвращаем на него фокус, иначе он улетает в начало
    // страницы и человек с клавиатуры теряет место.
    var lastFocused = null;

    function byClass(parent, cls) {
        return parent ? parent.querySelector('.' + cls) : null;
    }

    function readPhotos(gallery) {
        var holder = byClass(gallery, 'hp-gallery-data');
        if (!holder) { return []; }
        try {
            var parsed = JSON.parse(holder.textContent || holder.innerText || '[]');
            return Object.prototype.toString.call(parsed) === '[object Array]' ? parsed : [];
        } catch (e) {
            return [];
        }
    }

    function lockScroll(on) {
        document.body.style.overflow = on ? 'hidden' : '';
    }

    // ---- модалка "все фото" ----------------------------------------------------------

    function buildGridModal() {
        var root = document.createElement('div');
        root.className = 'hp-modal hp-modal-grid';
        root.setAttribute('role', 'dialog');
        root.setAttribute('aria-modal', 'true');
        root.setAttribute('aria-label', 'Все фотографии');

        var head = document.createElement('div');
        head.className = 'hp-modal-head';

        var title = document.createElement('div');
        title.className = 'hp-modal-title';
        title.textContent = hotelTitle;
        head.appendChild(title);

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'hp-modal-close';
        close.setAttribute('aria-label', 'Закрыть');
        close.innerHTML = '&times;';
        close.addEventListener('click', closeAll);
        head.appendChild(close);

        root.appendChild(head);

        var grid = document.createElement('div');
        grid.className = 'hp-modal-grid-items';

        for (var i = 0; i < photos.length; i++) {
            grid.appendChild(buildGridCell(photos[i], i));
        }

        root.appendChild(grid);
        root.addEventListener('click', function (e) {
            if (e.target === root) { closeAll(); }
        });

        document.body.appendChild(root);
        return root;
    }

    function buildGridCell(url, index) {
        var cell = document.createElement('button');
        cell.type = 'button';
        cell.className = 'hp-modal-cell';
        cell.setAttribute('aria-label', 'Открыть фото ' + (index + 1));

        var img = document.createElement('img');
        img.src = url;
        img.alt = '';
        img.loading = 'lazy';
        cell.appendChild(img);

        cell.addEventListener('click', function () { openViewer(index); });
        return cell;
    }

    // ---- просмотрщик -----------------------------------------------------------------

    function buildViewer() {
        var root = document.createElement('div');
        root.className = 'hp-modal hp-viewer';
        root.setAttribute('role', 'dialog');
        root.setAttribute('aria-modal', 'true');
        root.setAttribute('aria-label', 'Просмотр фотографии');

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'hp-modal-close hp-viewer-close';
        close.setAttribute('aria-label', 'Закрыть');
        close.innerHTML = '&times;';
        close.addEventListener('click', closeViewer);
        root.appendChild(close);

        var stage = document.createElement('div');
        stage.className = 'hp-viewer-stage';

        var prev = document.createElement('button');
        prev.type = 'button';
        prev.className = 'hp-viewer-arrow hp-viewer-prev';
        prev.setAttribute('aria-label', 'Предыдущее фото');
        prev.innerHTML = '&#8249;';
        prev.addEventListener('click', function () { step(-1); });
        stage.appendChild(prev);

        var img = document.createElement('img');
        img.className = 'hp-viewer-img';
        img.alt = '';
        stage.appendChild(img);

        var next = document.createElement('button');
        next.type = 'button';
        next.className = 'hp-viewer-arrow hp-viewer-next';
        next.setAttribute('aria-label', 'Следующее фото');
        next.innerHTML = '&#8250;';
        next.addEventListener('click', function () { step(1); });
        stage.appendChild(next);

        root.appendChild(stage);

        var strip = document.createElement('div');
        strip.className = 'hp-viewer-strip';
        for (var i = 0; i < photos.length; i++) {
            strip.appendChild(buildThumb(photos[i], i));
        }
        root.appendChild(strip);

        root.addEventListener('click', function (e) {
            if (e.target === root || e.target === stage) { closeViewer(); }
        });

        document.body.appendChild(root);
        return root;
    }

    function buildThumb(url, index) {
        var thumb = document.createElement('button');
        thumb.type = 'button';
        thumb.className = 'hp-viewer-thumb';
        thumb.setAttribute('data-index', String(index));
        thumb.setAttribute('aria-label', 'Фото ' + (index + 1));

        var img = document.createElement('img');
        img.src = url;
        img.alt = '';
        img.loading = 'lazy';
        thumb.appendChild(img);

        thumb.addEventListener('click', function () { showPhoto(index); });
        return thumb;
    }

    function showPhoto(index) {
        if (!photos.length) { return; }
        // По кругу: с последнего вперёд — на первый, с первого назад — на последний.
        viewerIndex = ((index % photos.length) + photos.length) % photos.length;

        var img = byClass(viewer, 'hp-viewer-img');
        if (img) { img.src = photos[viewerIndex]; }

        var thumbs = viewer ? viewer.querySelectorAll('.hp-viewer-thumb') : [];
        for (var i = 0; i < thumbs.length; i++) {
            var active = i === viewerIndex;
            if (active) {
                thumbs[i].className = 'hp-viewer-thumb is-active';
                if (thumbs[i].scrollIntoView) {
                    thumbs[i].scrollIntoView({ block: 'nearest', inline: 'center' });
                }
            } else {
                thumbs[i].className = 'hp-viewer-thumb';
            }
        }
    }

    function step(delta) {
        showPhoto(viewerIndex + delta);
    }

    // ---- открытие и закрытие ---------------------------------------------------------

    // Сменить набор фотографий. Собранные модалку и просмотрщик при этом выбрасываем:
    // полоска миниатюр и сетка строятся по списку один раз, и в них остались бы чужие
    // кадры. Пересборка стоит дёшево — это десяток элементов.
    function usePhotos(list) {
        if (!list || !list.length) { return false; }
        if (list === photos) { return true; }

        photos = list;
        dropBuilt();
        return true;
    }

    function openGrid() {
        if (!photos.length) { return; }
        if (!gridModal) { gridModal = buildGridModal(); }
        gridModal.classList.add('is-open');
        lockScroll(true);
    }

    function openViewer(index) {
        if (!photos.length) { return; }
        if (!viewer) { viewer = buildViewer(); }
        viewer.classList.add('is-open');
        lockScroll(true);
        showPhoto(index);
    }

    function closeViewer() {
        if (viewer) { viewer.classList.remove('is-open'); }
        // Модалка со всеми фото могла остаться открытой под просмотрщиком — тогда прокрутку
        // не возвращаем, человек всё ещё в ней.
        if (!gridModal || !gridModal.classList.contains('is-open')) {
            lockScroll(false);
            restoreFocus();
        }
    }

    function closeAll() {
        if (viewer) { viewer.classList.remove('is-open'); }
        if (gridModal) { gridModal.classList.remove('is-open'); }
        lockScroll(false);
        restoreFocus();
    }

    function restoreFocus() {
        if (lastFocused && lastFocused.focus) {
            try { lastFocused.focus(); } catch (e) { /* элемента уже нет — не страшно */ }
        }
        lastFocused = null;
    }

    function isOpen(node) {
        return node && node.classList.contains('is-open');
    }

    document.addEventListener('keydown', function (e) {
        if (isOpen(viewer)) {
            if (e.key === 'Escape') { closeViewer(); }
            else if (e.key === 'ArrowLeft') { step(-1); }
            else if (e.key === 'ArrowRight') { step(1); }
            return;
        }
        if (isOpen(gridModal) && e.key === 'Escape') { closeAll(); }
    });

    // ---- лента со свайпом на телефоне -------------------------------------------------
    //
    // Сама прокрутка — на CSS (см. @media max-width: 760px в footer.css): flex-лента,
    // overflow-x и scroll-snap. Своего обработчика касаний здесь нет намеренно: родная
    // прокрутка даёт инерцию и «резинку», которых самодельный свайп не повторит, а на
    // слабом телефоне он ещё и дёргается.
    //
    // Скриптом делается только то, чего CSS не умеет: дорисовать остальные кадры (сервер
    // рисует пять — мозаике больше не нужно) и показать «3 / 24».
    //
    // Больше SLIDER_MAX кадров в ленту не кладём: это разметка на каждой странице
    // гостиницы, а пролистать два десятка снимков пальцем всё равно никто не станет —
    // для этого есть просмотрщик, он открывается тапом и показывает все.
    var SLIDER_MAX = 20;
    var sliderBadge = null;
    var sliderNode = null;

    function isSliderLayout(gallery) {
        // По самой раскладке, а не по ширине экрана: правило живёт в CSS, и второе такое
        // же число здесь рано или поздно разошлось бы с ним.
        return gallery.scrollWidth > gallery.clientWidth + 4;
    }

    function buildSlide(index) {
        var cell = document.createElement('button');
        cell.type = 'button';
        // hp-gallery-extra — чтобы мозаика на широком экране их не показывала: она
        // рассчитана ровно на пять плиток (см. footer.css, @media min-width: 761px).
        // Это не мелочь: телефон поворачивают, и окно становится широким без перезагрузки.
        cell.className = 'hp-gallery-cell hp-gallery-extra';
        cell.setAttribute('data-index', index);
        cell.setAttribute('aria-label', 'Открыть фото ' + (index + 1) + ' из ' + photos.length);

        var img = document.createElement('img');
        img.src = photos[index];
        img.alt = hotelTitle || 'Фото гостиницы';
        img.loading = 'lazy';
        img.decoding = 'async';

        cell.appendChild(img);
        return cell;
    }

    function fillSlides(gallery) {
        var shown = gallery.querySelectorAll('.hp-gallery-cell').length;
        var limit = Math.min(photos.length, SLIDER_MAX);

        for (var i = shown; i < limit; i++) { gallery.appendChild(buildSlide(i)); }
    }

    function updateBadge() {
        if (!sliderBadge || !sliderNode) { return; }

        var cells = sliderNode.querySelectorAll('.hp-gallery-cell');
        if (!cells.length) { return; }

        // Номер кадра считаем по положению прокрутки, а не по IntersectionObserver: кадры
        // одной ширины, и деления хватает — заодно оно верно и во время самого свайпа.
        var step = sliderNode.scrollWidth / cells.length;
        var index = step > 0 ? Math.round(sliderNode.scrollLeft / step) : 0;

        if (index < 0) { index = 0; }
        if (index > cells.length - 1) { index = cells.length - 1; }

        sliderBadge.textContent = (index + 1) + ' / ' + photos.length;
    }

    function setupSlider(gallery) {
        var wrap = gallery.parentNode;
        if (!wrap || !wrap.classList || !wrap.classList.contains('hotel-page-gallery')) { return; }

        // Прежний счётчик убираем всегда: живые фотографии подменяют ленту целиком, и
        // второй бейдж повис бы поверх первого.
        var old = wrap.querySelector('.hp-gallery-pos');
        if (old) { wrap.removeChild(old); }

        sliderBadge = null;
        sliderNode = null;

        if (!isSliderLayout(gallery) || photos.length < 2) { return; }

        gallery.classList.add('is-slider');

        sliderNode = gallery;
        sliderBadge = document.createElement('span');
        sliderBadge.className = 'hp-gallery-pos';
        wrap.appendChild(sliderBadge);

        updateBadge();

        // Прокрутка сыплет событиями — считаем не чаще кадра отрисовки.
        var waiting = false;
        gallery.addEventListener('scroll', function () {
            if (waiting) { return; }
            waiting = true;
            window.requestAnimationFrame(function () {
                waiting = false;
                updateBadge();
            });
        });
    }

    function init() {
        var gallery = document.querySelector('[data-hotel-gallery]');
        if (!gallery) { return; }

        pagePhotos = readPhotos(gallery);
        photos = pagePhotos;
        if (!photos.length) { return; }

        // Мозаику могли подменить (loadLivePhotos) — модалку и просмотрщик, собранные по
        // прежнему списку, выбрасываем, иначе в них остались бы старые кадры.
        dropBuilt();

        var titleNode = document.querySelector('.hotel-page-head h1');
        hotelTitle = titleNode ? (titleNode.textContent || '').trim() : '';

        // Остальные кадры ленты — до обработчиков, чтобы они достались и дорисованным.
        if (isSliderLayout(gallery)) { fillSlides(gallery); }

        var cells = gallery.querySelectorAll('.hp-gallery-cell');
        for (var i = 0; i < cells.length; i++) {
            cells[i].addEventListener('click', function () {
                lastFocused = this;
                // Набор задаём явно: его мог сменить просмотр номера.
                usePhotos(pagePhotos);
                // Клик по мозаике открывает сразу просмотрщик на этом кадре — как у
                // Яндекс Путешествий. Сетку со всеми фото даёт счётчик "N фото".
                var index = parseInt(this.getAttribute('data-index'), 10);
                openViewer(isNaN(index) ? 0 : index);
            });
        }

        var counter = byClass(gallery, 'hp-gallery-count');
        if (counter) {
            counter.addEventListener('click', function (e) {
                // Счётчик лежит внутри плитки — её обработчик иначе откроет просмотрщик.
                e.stopPropagation();
                lastFocused = this.parentNode;
                usePhotos(pagePhotos);
                openGrid();
            });
        }

        setupSlider(gallery);
    }

    // ---- живые фотографии из Яндекса --------------------------------------------------
    //
    // Сервер отдаёт страницу со снимком фотографий из bigdata и не ждёт ответа API: живой
    // ответ Яндекса — это два последовательных HTTPS-вызова, и в Page_Load они удлиняли
    // отдачу документа на сотни миллисекунд. Адрес, по которому их забрать, стоит на обёртке
    // галереи (data-photos-url, см. HotelPage.aspx.vb/GalleryPhotosUrl); ответ —
    // готовая разметка мозаики (HotelPhotos.ashx), её же рисует и сервер.
    //
    // Не ответил, ответил пустым или упал — на странице остаётся то, что уже показано.
    function dropBuilt() {
        if (gridModal && gridModal.parentNode) { gridModal.parentNode.removeChild(gridModal); }
        if (viewer && viewer.parentNode) { viewer.parentNode.removeChild(viewer); }
        gridModal = null;
        viewer = null;
        lockScroll(false);
    }

    function loadLivePhotos() {
        var wrap = document.querySelector('.hotel-page-gallery[data-photos-url]');
        if (!wrap || !window.fetch) { return; }

        var url = wrap.getAttribute('data-photos-url');
        // Снимаем сразу: второй попытки не делаем, в том числе при возврате кнопкой "назад".
        wrap.removeAttribute('data-photos-url');
        if (!url) { return; }

        fetch(url, { credentials: 'same-origin' })
            .then(function (r) { return r.ok ? r.text() : ''; })
            .then(function (html) {
                if (!html || html.indexOf('hp-gallery') < 0) { return; }
                wrap.innerHTML = html;
                init();
            })
            .catch(function () { /* фотографии не главное: оставляем показанные */ });
    }

    function start() {
        init();
        loadLivePhotos();
    }

    // Просмотрщик фотографий напоказ наружу — им пользуется блок свободных номеров
    // (hotel-booking.js): у номера своя маленькая галерея в карточке, а по клику открывается
    // тот же полноэкранный просмотрщик, что и у фотографий гостиницы. Второй такой же писать
    // незачем: в нём уже есть стрелки, полоска миниатюр, Esc и стрелки клавиатуры.
    window.hotelRoomPhotos = function (list, index) {
        if (!usePhotos(list)) { return; }

        lastFocused = document.activeElement;
        openViewer(index || 0);
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
