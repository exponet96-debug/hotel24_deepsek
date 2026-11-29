// Помощник по подбору жилья: плавающая кнопка, панель переписки, карточки найденных
// гостиниц.
//
// Разметку панели собирает этот файл, а не сервер: до первого клика помощник не нужен
// никому, и держать его в документе каждой страницы — лишние байты в критическом пути.
// Подключается скрипт тоже лениво (см. блок-загрузчик в Landing.aspx).
//
// Переписка живёт в памяти вкладки и в sessionStorage — чтобы она пережила переход на
// страницу гостиницы и обратно, но не осталась навсегда: это разговор, а не настройка.
//
// Ответ приходит от Assistant.ashx, ключ API остаётся на сервере.
(function () {
    'use strict';

    var STORAGE_KEY = 'hotel24:assistant';
    var MAX_KEPT = 12;

    var panel = null;
    var listNode = null;
    var inputNode = null;
    var sendButton = null;
    var busy = false;
    var history = [];

    function readHistory() {
        try {
            var raw = window.sessionStorage.getItem(STORAGE_KEY);
            if (!raw) { return []; }
            var parsed = JSON.parse(raw);
            return Object.prototype.toString.call(parsed) === '[object Array]' ? parsed : [];
        } catch (e) {
            return [];
        }
    }

    function saveHistory() {
        try {
            window.sessionStorage.setItem(STORAGE_KEY, JSON.stringify(history.slice(-MAX_KEPT)));
        } catch (e) {
            // Приватное окно или запрет на данные сайта — разговор просто не переживёт переход.
        }
    }

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) { node.className = className; }
        if (text) { node.textContent = text; }
        return node;
    }

    // ---- разметка ----------------------------------------------------------------------

    function buildPanel() {
        var root = el('div', 'as-panel');
        root.setAttribute('role', 'dialog');
        root.setAttribute('aria-label', 'Помощник по подбору жилья');

        var head = el('div', 'as-head');
        head.appendChild(el('div', 'as-title', 'Подбор жилья'));

        var close = el('button', 'as-close');
        close.type = 'button';
        close.setAttribute('aria-label', 'Закрыть');
        close.innerHTML = '&times;';
        close.addEventListener('click', closePanel);
        head.appendChild(close);
        root.appendChild(head);

        listNode = el('div', 'as-list');
        root.appendChild(listNode);

        var form = el('form', 'as-form');
        inputNode = el('input', 'as-input');
        inputNode.type = 'text';
        inputNode.maxLength = 1000;
        inputNode.placeholder = 'Например: Сочи у моря до 5000 ₽';
        inputNode.setAttribute('aria-label', 'Сообщение помощнику');
        form.appendChild(inputNode);

        sendButton = el('button', 'as-send', 'Спросить');
        sendButton.type = 'submit';
        form.appendChild(sendButton);

        form.addEventListener('submit', function (e) {
            e.preventDefault();
            send(inputNode.value);
        });
        root.appendChild(form);

        document.body.appendChild(root);
        return root;
    }

    function addBubble(role, text) {
        var bubble = el('div', 'as-msg as-msg-' + role, text);
        listNode.appendChild(bubble);
        listNode.scrollTop = listNode.scrollHeight;
        return bubble;
    }

    function addHotels(hotels, city) {
        if (!hotels || !hotels.length) { return; }

        var box = el('div', 'as-hotels');
        for (var i = 0; i < hotels.length; i++) {
            box.appendChild(buildHotelCard(hotels[i]));
        }

        if (city && city.url && city.name) {
            var more = el('a', 'as-more', 'Все гостиницы: ' + city.name);
            more.href = city.url;
            box.appendChild(more);
        }

        listNode.appendChild(box);
        listNode.scrollTop = listNode.scrollHeight;
    }

    function buildHotelCard(hotel) {
        var card = el('a', 'as-card');
        card.href = hotel.url || '#';

        if (hotel.image) {
            var photo = el('span', 'as-card-photo');
            photo.style.backgroundImage = 'url("' + hotel.image.replace(/"/g, '%22') + '")';
            card.appendChild(photo);
        }

        var body = el('span', 'as-card-body');
        body.appendChild(el('span', 'as-card-name', hotel.name || 'Без названия'));

        var meta = el('span', 'as-card-meta');
        if (hotel.stars > 0) {
            meta.appendChild(el('span', 'as-card-stars', new Array(hotel.stars + 1).join('★')));
        }
        if (hotel.rating) {
            meta.appendChild(el('span', 'as-card-rating', String(hotel.rating)));
        }
        if (hotel.type) {
            meta.appendChild(el('span', 'as-card-type', hotel.type));
        }
        body.appendChild(meta);

        if (hotel.price) {
            body.appendChild(el('span', 'as-card-price', hotel.price));
        }

        card.appendChild(body);
        return card;
    }

    // ---- обмен -------------------------------------------------------------------------

    function send(rawText) {
        var text = (rawText || '').trim();
        if (!text || busy) { return; }

        inputNode.value = '';
        addBubble('user', text);
        history.push({ role: 'user', text: text });
        saveHistory();

        busy = true;
        sendButton.disabled = true;
        var waiting = addBubble('bot', 'Ищу…');
        waiting.classList.add('as-msg-wait');

        fetch('/Assistant.ashx', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ messages: history.slice(-MAX_KEPT) })
        })
            .then(function (r) { return r.json(); })
            .then(function (data) {
                waiting.parentNode.removeChild(waiting);

                if (data.error) {
                    addBubble('bot', data.error);
                    return;
                }

                var reply = data.reply || 'Не понял запрос. Напишите город и примерную цену.';
                addBubble('bot', reply);
                history.push({ role: 'assistant', text: reply });
                saveHistory();

                addHotels(data.hotels, data.city);
            })
            .catch(function () {
                if (waiting.parentNode) { waiting.parentNode.removeChild(waiting); }
                addBubble('bot', 'Связь оборвалась. Попробуйте ещё раз.');
            })
            .then(function () {
                busy = false;
                sendButton.disabled = false;
                inputNode.focus();
            });
    }

    // ---- открытие и закрытие -----------------------------------------------------------

    function openPanel() {
        if (!panel) {
            panel = buildPanel();
            history = readHistory();

            if (history.length) {
                for (var i = 0; i < history.length; i++) {
                    addBubble(history[i].role === 'assistant' ? 'bot' : 'user', history[i].text);
                }
            } else {
                addBubble('bot', 'Напишите, куда и когда едете — подберу из нашей базы. Например: «Казань на выходные вдвоём до 4000».');
            }
        }

        panel.classList.add('is-open');
        document.body.classList.add('as-open');
        inputNode.focus();
    }

    function closePanel() {
        if (panel) { panel.classList.remove('is-open'); }
        document.body.classList.remove('as-open');
    }

    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && panel && panel.classList.contains('is-open')) {
            closePanel();
        }
    });

    function init() {
        var button = document.getElementById('assistantButton');
        if (!button) { return; }
        button.addEventListener('click', function (e) {
            e.preventDefault();
            openPanel();
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
