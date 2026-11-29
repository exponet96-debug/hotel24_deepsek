// Глазок «показать пароль» у полей ввода пароля — вход, регистрация и смена пароля
// в кабинете.
//
// Кнопку рисует скрипт, а не разметка, и это осознанно: переключать тип поля умеет
// только он, и кнопка, которая без скрипта ничего не делает, хуже её отсутствия. Поэтому
// страницам достаточно подключить этот файл — ни одного лишнего тега в формах.
//
// Зачем вообще. Пароль набирают вслепую, а на телефоне с автозаменой и чужой раскладкой
// промахнуться легко: без глазка человек узнаёт об опечатке только из отказа во входе, а
// при регистрации — из «пароли не совпадают», уже набрав оба поля заново.
(function () {
    'use strict';

    // Глаз и перечёркнутый глаз — теми же линиями, что остальные значки сайта
    // (fill: none, stroke: currentColor), чтобы не выбиваться из набора.
    var EYE = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" ' +
        'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">' +
        '<path d="M2 12s3.6-6 10-6 10 6 10 6-3.6 6-10 6-10-6-10-6z"/><circle cx="12" cy="12" r="2.5"/></svg>';

    var EYE_OFF = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" ' +
        'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">' +
        '<path d="M2 12s3.6-6 10-6c1.5 0 2.9.3 4.1.8M22 12s-3.6 6-10 6c-1.5 0-2.9-.3-4.1-.8"/>' +
        '<path d="M9.9 9.9a3 3 0 0 0 4.2 4.2"/><path d="M3 3l18 18"/></svg>';

    function enhance(input) {
        if (!input || !input.parentNode || input.getAttribute('data-eye') === '1') { return; }
        input.setAttribute('data-eye', '1');

        var wrap = document.createElement('div');
        wrap.className = 'auth-pass';
        input.parentNode.insertBefore(wrap, input);
        wrap.appendChild(input);

        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'auth-pass-eye';
        btn.setAttribute('aria-label', 'Показать пароль');
        btn.setAttribute('aria-pressed', 'false');
        // tabindex="-1": при наборе с клавиатуры Tab должен вести со строки пароля на
        // кнопку отправки, а не на глазок. Мышью и пальцем он доступен как обычно.
        btn.tabIndex = -1;
        btn.innerHTML = EYE;

        btn.addEventListener('click', function () {
            var shown = input.getAttribute('type') === 'text';

            input.setAttribute('type', shown ? 'password' : 'text');
            btn.setAttribute('aria-pressed', shown ? 'false' : 'true');
            btn.setAttribute('aria-label', shown ? 'Показать пароль' : 'Скрыть пароль');
            btn.innerHTML = shown ? EYE : EYE_OFF;

            // Курсор возвращаем в конец строки: смена типа уводит его из поля, и человек
            // терял место ввода — продолжать набор приходилось, заново щёлкнув по полю.
            try {
                var end = input.value.length;
                input.focus();
                input.setSelectionRange(end, end);
            } catch (e) {
                // Старый браузер без setSelectionRange — просто оставляем как есть.
            }
        });

        wrap.appendChild(btn);
    }

    function init() {
        var list = document.querySelectorAll('input.auth-input[type="password"]');
        for (var i = 0; i < list.length; i++) { enhance(list[i]); }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
