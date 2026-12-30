
(function () {
    'use strict';

    var STORAGE_KEY = 'hotel24_wishlist';

    // Отметка "в этом сеансе браузера список уже сверяли с сервером". Сверка нужна один
    // раз: дальше любое изменение уходит на сервер сразу, и расходиться им неоткуда.
    var SYNC_KEY = 'hotel24_wishlist_synced';

    // Ручка избранного. Адрес строчными буквами: правило Lowercase_urls в web.config
    // отдаёт на адрес с заглавной 301, а после 301 браузер повторяет запрос методом GET,
    // и POST теряется (так уже было с hit.ashx).
    var SYNC_URL = '/favorites.ashx';

    // Кто вошёл, подвал сайта сообщает сюда (Footer.ascx): объект с разовым ключом формы.
    // Прочитать cookie входа скрипт не может и не должен — она HttpOnly.
    function account() {
        var value = window.hotel24Account;
        return (value && value.fk) ? value : null;
    }

    // Запрос к ручке. Молчаливый: избранное уже сохранено в браузере и показано, и
    // неудачный запрос не должен ни мешать человеку, ни что-то у него отнимать.
    function send(params, onDone) {
        var acc = account();
        if (!acc) return;

        var body = 'fk=' + encodeURIComponent(acc.fk);
        Object.keys(params).forEach(function (name) {
            var value = params[name];
            body += '&' + name + '=' + encodeURIComponent(value == null ? '' : value);
        });

        try {
            var x = new XMLHttpRequest();
            x.open('POST', SYNC_URL, true);
            x.setRequestHeader('Content-Type', 'application/x-www-form-urlencoded');
            x.onload = function () {
                if (!onDone) return;
                try {
                    onDone(JSON.parse(x.responseText));
                } catch (e) {
                }
            };
            x.send(body);
        } catch (e) {
        }
    }

    // Сверка списков при первом заходе вошедшего в этом сеансе.
    //
    // Если в браузере что-то есть — отправляем список целиком (merge): человек мог
    // сохранять карточки ДО того, как завёл учётную запись, и терять их нельзя. Если
    // пусто — просто забираем серверный: это и есть "избранное с другого устройства".
    //
    // Ответ сервера становится новым списком браузера: на сервере он полнее.
    function syncOnce() {
        if (!account()) return;

        try {
            if (sessionStorage.getItem(SYNC_KEY)) return;
        } catch (e) {
        }

        var list = readList();
        var params = list.length
            ? { action: 'merge', items: JSON.stringify(list) }
            : { action: 'list' };

        send(params, function (answer) {
            try {
                sessionStorage.setItem(SYNC_KEY, '1');
            } catch (e) {
            }

            if (!answer || !answer.ok || !Array.isArray(answer.items)) return;

            writeList(answer.items);
            updateNavCount();
            refreshHearts();
            renderWishlistPage();
        });
    }

    function readList() {
        try {
            var raw = localStorage.getItem(STORAGE_KEY);
            var list = raw ? JSON.parse(raw) : [];
            return Array.isArray(list) ? list : [];
        } catch (e) {
            return [];
        }
    }

    function writeList(list) {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(list));
        } catch (e) {

        }
    }

    function extractBgImage(el) {
        if (!el) return '';
        var bg = el.style.backgroundImage || '';
        var m = bg.match(/url\((['"]?)(.*?)\1\)/);
        return m ? m[2] : '';
    }

    function closestCard(el) {
        return el.closest('[data-map-url]');
    }

    function cardData(card) {
        var id = card.getAttribute('data-map-url') || '';

        var isRealUrl = id.indexOf('#') !== 0;
        var nameEl = card.querySelector('.title, .map-split-card-name');
        var priceEl = card.querySelector('.price_deal, .map-split-card-price');
        var imgEl = card.querySelector('.myimg, .map-split-card-img');
        return {
            id: id,
            name: (card.getAttribute('data-hotel-name') || (nameEl || {}).textContent || '').trim() || 'Отель',
            price: (card.getAttribute('data-hotel-price') || (priceEl || {}).textContent || '').trim(),
            image: card.getAttribute('data-hotel-image') || extractBgImage(imgEl),
            url: isRealUrl ? id : '',
            addedAt: Date.now()
        };
    }

    function isSaved(id, list) {
        return (list || readList()).some(function (item) { return item.id === id; });
    }

    function setHeartActive(btn, active) {
        btn.classList.toggle('is-active', active);
        btn.setAttribute('aria-pressed', active ? 'true' : 'false');
    }

    function toggleFromCard(btn) {
        var card = closestCard(btn);
        if (!card) return;

        var data = cardData(card);
        if (!data.id) return;

        var list = readList();
        var idx = list.findIndex(function (item) { return item.id === data.id; });
        if (idx >= 0) {
            list.splice(idx, 1);
            setHeartActive(btn, false);
            send({ action: 'remove', id: data.id });
        } else {
            list.push(data);
            setHeartActive(btn, true);
            send({
                action: 'save',
                id: data.id,
                name: data.name,
                price: data.price,
                image: data.image,
                url: data.url
            });
        }
        writeList(list);
        updateNavCount();
    }

    function updateNavCount() {
        var count = readList().length;
        document.querySelectorAll('.wishlist-count').forEach(function (el) {
            el.textContent = count > 0 ? String(count) : '';
        });
    }

    // Перекрасить уже размеченные сердечки по текущему списку. Отдельно от
    // enhanceHearts: тот вешает обработчик один раз и помечает кнопку, поэтому второй
    // его вызов закраску не обновляет.
    function refreshHearts() {
        var list = readList();
        document.querySelectorAll('.wishlist-heart').forEach(function (btn) {
            var card = closestCard(btn);
            var id = card ? (card.getAttribute('data-map-url') || '') : '';
            setHeartActive(btn, !!(id && isSaved(id, list)));
        });
    }

    function enhanceHearts() {
        var list = readList();
        document.querySelectorAll('.wishlist-heart').forEach(function (btn) {
            if (btn.dataset.wishlistEnhanced) return;
            btn.dataset.wishlistEnhanced = '1';

            var card = closestCard(btn);
            var id = card ? (card.getAttribute('data-map-url') || '') : '';
            if (id && isSaved(id, list)) {
                setHeartActive(btn, true);
            }

            btn.addEventListener('click', function (e) {
                e.preventDefault();
                e.stopPropagation();
                toggleFromCard(btn);
            });
        });
    }

    function escapeHtml(value) {
        var div = document.createElement('div');
        div.textContent = value || '';
        return div.innerHTML;
    }

    function renderWishlistPage() {
        var listEl = document.getElementById('wishlistList');
        var emptyEl = document.getElementById('wishlistEmpty');
        if (!listEl) return;

        var items = readList().slice().reverse();

        if (items.length === 0) {
            listEl.innerHTML = '';
            if (emptyEl) emptyEl.style.display = '';
            return;
        }
        if (emptyEl) emptyEl.style.display = 'none';

        listEl.innerHTML = items.map(function (item) {
            var photoHtml = item.image
                ? '<div class="hotel-photo"><img src="' + escapeHtml(item.image) + '" alt="' + escapeHtml(item.name) + '" loading="lazy" /></div>'
                : '<div class="hotel-photo hotel-photo-placeholder"><span>Нет фото</span></div>';

            // rel="nofollow": ссылка партнёрская, вес ей передавать незачем. noindex
            // поисковики в rel не понимают и пропускают — стоит по просьбе владельца сайта.
            var linkHtml = item.url
                ? '<a class="btn-availability" href="' + escapeHtml(item.url) + '" target="_blank" rel="nofollow noindex noopener">Подробнее ›</a>'
                : '';

            // Прозрачная ссылка на всю карточку — та же, что в выдаче и на карте
            // (.hotel-card-link в footer.css): до этого в избранном кликалась только
            // кнопка "Подробнее", а по самой карточке не открывалось ничего.
            var cardLinkHtml = item.url
                ? '<a class="hotel-card-link" href="' + escapeHtml(item.url) + '" target="_blank" rel="nofollow noindex noopener"' +
                  ' aria-label="' + escapeHtml(item.name) + ' — открыть на Яндекс Путешествиях"></a>'
                : '';

            return '' +
                '<div class="hotel-card h-card">' +
                    cardLinkHtml +
                    photoHtml +
                    '<div class="hotel-main">' +
                        '<div class="hotel-name-row"><span class="hotel-name">' + escapeHtml(item.name) + '</span></div>' +
                    '</div>' +
                    '<div class="hotel-stats">' +
                        '<div class="hotel-stat"><span class="price">' + escapeHtml(item.price) + '</span></div>' +
                        linkHtml +
                        '<button type="button" class="wishlist-remove" data-id="' + escapeHtml(item.id) + '">' +
                            '✕ Убрать из избранного' +
                        '</button>' +
                    '</div>' +
                '</div>';
        }).join('');

        listEl.querySelectorAll('.wishlist-remove').forEach(function (btn) {
            btn.addEventListener('click', function () {
                var id = btn.getAttribute('data-id');
                var list = readList().filter(function (item) { return item.id !== id; });
                writeList(list);
                send({ action: 'remove', id: id });
                updateNavCount();
                renderWishlistPage();
            });
        });
    }

    enhanceHearts();
    updateNavCount();
    renderWishlistPage();
    syncOnce();
    new MutationObserver(enhanceHearts).observe(document.body, { childList: true, subtree: true });
})();
