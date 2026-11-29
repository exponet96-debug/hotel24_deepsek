/*
 * Подсказки городов в форме расписаний (/rasp).
 *
 * Список берётся из своего справочника через RaspCitySuggest.ashx. Вместе с названием
 * подставляется идентификатор города в скрытое поле from_id/to_id — по нему страница берёт
 * координаты и не гадает по тексту. Как только текст правят руками, идентификатор
 * сбрасывается: иначе "Тула" осталась бы Тулой, даже если в поле уже написано другое.
 */
(function () {
    'use strict';

    var MIN_QUERY_LENGTH = 2;
    var DEBOUNCE_MS = 200;

    function createSuggest(input, hiddenId) {
        var box = document.createElement('div');
        box.className = 'rasp-suggest';
        box.setAttribute('role', 'listbox');
        input.parentNode.appendChild(box);

        var items = [];
        var activeIndex = -1;
        var timer = null;
        var lastQuery = '';
        var request = null;

        function close() {
            box.classList.remove('is-open');
            box.innerHTML = '';
            items = [];
            activeIndex = -1;
        }

        function choose(item) {
            input.value = item.name;
            if (hiddenId) {
                hiddenId.value = item.id;
            }
            close();
        }

        function highlight(index) {
            var rows = box.querySelectorAll('.rasp-suggest-item');
            for (var i = 0; i < rows.length; i++) {
                rows[i].classList.toggle('is-active', i === index);
            }
            activeIndex = index;
        }

        function render(list) {
            items = list;
            activeIndex = -1;
            box.innerHTML = '';

            if (!list.length) {
                close();
                return;
            }

            list.forEach(function (item, index) {
                var row = document.createElement('div');
                row.className = 'rasp-suggest-item';
                row.setAttribute('role', 'option');

                var name = document.createElement('span');
                name.className = 'rasp-suggest-name';
                name.textContent = item.name;
                row.appendChild(name);

                if (item.region) {
                    var region = document.createElement('span');
                    region.className = 'rasp-suggest-region';
                    region.textContent = item.region;
                    row.appendChild(region);
                }

                // mousedown, а не click: blur поля успевает закрыть список раньше клика.
                row.addEventListener('mousedown', function (event) {
                    event.preventDefault();
                    choose(item);
                });
                row.addEventListener('mouseenter', function () {
                    highlight(index);
                });

                box.appendChild(row);
            });

            box.classList.add('is-open');
        }

        function load(query) {
            if (request) {
                request.abort();
                request = null;
            }

            var xhr = new XMLHttpRequest();
            request = xhr;
            xhr.open('GET', '/RaspCitySuggest.ashx?q=' + encodeURIComponent(query), true);
            xhr.onload = function () {
                request = null;
                if (xhr.status !== 200) {
                    close();
                    return;
                }
                try {
                    render(JSON.parse(xhr.responseText) || []);
                } catch (e) {
                    close();
                }
            };
            xhr.onerror = function () {
                request = null;
                close();
            };
            xhr.send();
        }

        input.addEventListener('input', function () {
            // Текст правят руками — выбранный раньше город больше не тот.
            if (hiddenId) {
                hiddenId.value = '';
            }

            var query = input.value.trim();
            if (timer) {
                window.clearTimeout(timer);
            }

            if (query.length < MIN_QUERY_LENGTH) {
                close();
                return;
            }
            if (query === lastQuery) {
                return;
            }
            lastQuery = query;

            timer = window.setTimeout(function () {
                load(query);
            }, DEBOUNCE_MS);
        });

        input.addEventListener('keydown', function (event) {
            if (!box.classList.contains('is-open')) {
                return;
            }

            if (event.key === 'ArrowDown') {
                event.preventDefault();
                highlight(activeIndex + 1 >= items.length ? 0 : activeIndex + 1);
            } else if (event.key === 'ArrowUp') {
                event.preventDefault();
                highlight(activeIndex - 1 < 0 ? items.length - 1 : activeIndex - 1);
            } else if (event.key === 'Enter') {
                if (activeIndex >= 0 && activeIndex < items.length) {
                    event.preventDefault();
                    choose(items[activeIndex]);
                }
            } else if (event.key === 'Escape') {
                close();
            }
        });

        input.addEventListener('blur', function () {
            window.setTimeout(close, 120);
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        var fromInput = document.getElementById('raspFrom');
        var toInput = document.getElementById('raspTo');
        var fromId = document.getElementById('raspFromId');
        var toId = document.getElementById('raspToId');

        if (fromInput) {
            createSuggest(fromInput, fromId);
        }
        if (toInput) {
            createSuggest(toInput, toId);
        }

        // Календарь по клику в любое место поля, а не только по значку: в Chrome значок
        // маленький, и попасть в него на телефоне почти невозможно. showPicker есть не везде
        // и требует жеста пользователя — отсюда и проверка, и клик.
        var dateInput = document.getElementById('raspDate');
        if (dateInput && typeof dateInput.showPicker === 'function') {
            dateInput.addEventListener('click', function () {
                try {
                    dateInput.showPicker();
                } catch (e) {
                    // Браузер отказался открыть календарь — останется обычное поле.
                }
            });
        }

        // Переход к партнёру с кнопки "Найти рейсы". Считаем тем же общим
        // обработчиком, что и уходы с карточек отелей (reachPartnerOutboundGoal в
        // footer.js): цель Метрики и событие partner_click в GA4 одни на весь сайт.
        //
        // Проверка на функцию обязательна: footer.js подключён не на каждой странице,
        // где встречается эта форма, и без проверки клик падал бы с ошибкой, не уводя
        // человека никуда.
        var partnerSubmit = document.querySelector('.rasp-submit-partner');
        if (partnerSubmit) {
            partnerSubmit.addEventListener('click', function () {
                if (typeof reachPartnerOutboundGoal === 'function') {
                    reachPartnerOutboundGoal({
                        place: 'rasp_search',
                        url: partnerSubmit.getAttribute('href')
                    });
                }
            });
        }

        // Пустые скрытые поля в адресе не нужны: from_id= и to_id= ничего не значат,
        // а строку запроса засоряют.
        var form = document.getElementById('raspForm');
        if (form) {
            form.addEventListener('submit', function () {
                [fromId, toId].forEach(function (field) {
                    if (field && !field.value) {
                        field.disabled = true;
                    }
                });
            });
        }
    });
})();
