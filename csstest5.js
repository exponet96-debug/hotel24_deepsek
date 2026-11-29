

(function () {
    var items = document.querySelectorAll('.myimg.blazy[data-src]');
    if (!items.length) return;

    function reveal(el) {
        var src = el.getAttribute('data-src');
        if (src) {
            el.style.backgroundImage = 'url("' + src + '")';
        }
        el.removeAttribute('data-src');
        el.classList.remove('blazy');
    }

    if (!('IntersectionObserver' in window)) {
        items.forEach(reveal);
        return;
    }

    var observer = new IntersectionObserver(function (entries) {
        entries.forEach(function (entry) {
            if (!entry.isIntersecting) return;
            reveal(entry.target);
            observer.unobserve(entry.target);
        });
    }, { rootMargin: '200px 0px' });

    items.forEach(function (el) { observer.observe(el); });
})();

document.addEventListener('click', function (e) {
    var el = e.target.closest('[data-href]');
    if (!el) return;
    var href = el.getAttribute('data-href');
    if (!href) return;
    window.location.href = href;
});

document.addEventListener('click', function (e) {
    if (!e.target.closest('.h-card')) return;
    if (typeof ym === 'function') ym(9288445, 'reachGoal', 'travel_yandex');
});

(function () {
    var body = document.body;
    var openBtns = document.querySelectorAll('.navbar .menu-button, #show_sort');
    var closeBtn = document.querySelector('.sidebar .menu-button');
    var overlay = document.querySelector('.screen-overlay');

    openBtns.forEach(function (btn) {
        btn.addEventListener('click', function () {
            body.classList.remove('sidebar-hidden');
        });
    });
    if (closeBtn) {
        closeBtn.addEventListener('click', function () {
            body.classList.add('sidebar-hidden');
        });
    }
    if (overlay) {
        overlay.addEventListener('click', function () {
            body.classList.add('sidebar-hidden');
        });
    }
})();
