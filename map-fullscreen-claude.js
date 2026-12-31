
(function () {
    'use strict';

    if (!window.temp) {
        var tempDataEl = document.getElementById('mapTempData');
        if (tempDataEl) {
            try {
                window.temp = JSON.parse(tempDataEl.getAttribute('data-temp'));
            } catch (e) {

            }
        }
    }

    var YMAPS_SRC = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';

    var MAP_MOVE_URL = '/mapmove.ashx';

    var isTouchDevice = ('ontouchstart' in window) || (navigator.maxTouchPoints > 0);

    var styleTag = document.createElement('style');
    styleTag.textContent =

        // Белая кнопка с синим текстом, а не сплошная синяя: она стоит в строке
        // с расстоянием, и заливка перетягивала внимание с названия и цены. Стиль тот же,
        // что у этой кнопки в map-fullscreen-yandex.js — иначе один и тот же элемент
        // выглядел бы по-разному в зависимости от того, чей скрипт вставил стили позже.
        '.map-pin-btn{height:32px;padding:0 14px 0 10px;flex:none;' +
        'border:1px solid #dfe3e8;border-radius:20px;background:#fff;' +
        'display:flex;align-items:center;gap:6px;cursor:pointer;white-space:nowrap;' +
        'font-family:"Open Sans",sans-serif;font-size:12px;font-weight:600;color:#0071c2;}' +
        '.map-pin-btn:hover{background:#f0f7ff;border-color:#0071c2;}' +
        '.map-pin-btn svg{width:14px;height:14px;flex:none;fill:#0071c2;}' +

        '.map-pin-row{display:flex;align-items:center;justify-content:space-between;' +
        'gap:8px;width:100%;}' +
        // Адрес занимает всё место, кроме кнопки, и обрезается многоточием, если не
        // помещается. min-width:0 обязателен: без него флекс-элемент не даёт себя
        // сжать меньше своего текста, и кнопку вытесняло бы за край карточки.
        '.map-pin-row .hotel-city{flex:1 1 auto;min-width:0;margin:0;' +
        'overflow:hidden;text-overflow:ellipsis;white-space:nowrap;}' +

        // Запасные места для кнопки (строка расстояния, строка типа) — там она
        // прижимается к правому краю, иначе при коротком тексте повисала бы посреди
        // строки. В основном месте, рядом с адресом, этим занимается сам flex.
        '.hotel-distance-row .map-pin-btn{margin-left:auto;}' +
        '.hotel-type-row .map-pin-btn{margin-left:auto;}' +

        '@media screen and (max-width:360px){' +
        '.map-pin-btn{width:32px;padding:0;border-radius:50%;justify-content:center;}' +
        '.map-pin-btn span{display:none;}' +
        '}' +
        '#card-map-fullscreen{position:fixed;top:-9999px;left:-9999px;width:100vw;height:100vh;z-index:99999;' +
        'background:#fff;overflow:hidden;}' +

        '.my_icon{position:absolute;top:0;left:0;z-index:1060;display:block;' +
        'margin-top:-29px;margin-left:-32px;cursor:pointer;background-color:#fff;' +
        'text-align:center;white-space:normal;border:1px solid #aaaaaa75;' +
        'box-shadow:0 -5px 5px 0 rgba(0,0,0,0.2);}' +
        '.my_icon>.arrow,.my_icon>.arrow:after{position:absolute;display:block;' +
        'width:0;height:0;border-color:transparent;border-style:solid;}' +
        '.my_icon>.arrow{border-width:11px;}' +
        '.my_icon>.arrow:after{content:"";border-width:10px;}' +
        '.my_icon.top>.arrow{bottom:-11px;left:50%;margin-left:-11px;' +
        'border-top-color:#003580;border-bottom-width:0;}' +
        '.my_icon.top>.arrow:after{bottom:1px;margin-left:-10px;content:" ";' +
        'border-top-color:#003580;border-bottom-width:0;}' +

        '@keyframes mapMarkerBounce{0%,100%{transform:translateX(-50%) translateY(0);}' +
        '30%{transform:translateX(-50%) translateY(-14px);}50%{transform:translateX(-50%) translateY(0);}' +
        '70%{transform:translateX(-50%) translateY(-7px);}85%{transform:translateX(-50%) translateY(0);}}' +
        '.my_icon.map-marker-bounce{animation:mapMarkerBounce .6s ease;}' +
        '.price2{margin:0.3rem;font-weight:bolder;font-size:0.85rem;' +
        'line-height:1 !important;z-index:999999999;}' +
        '.popover-content{display:block;font-size:14px;}' +
        '.red_class{color:#000;z-index:9999999;background-color:red !important;' +
        'border:red solid 1px !important;}' +
        '.red_class>.arrow{bottom:-11px;left:50%;margin-left:-11px;' +
        'border-top-color:red !important;border-bottom-width:0;}' +
        '.red_class>.arrow:after{bottom:1px;margin-left:-10px;content:" ";' +
        'border-top-color:red !important;border-bottom-width:0;}' +
        '.green_class{z-index:9999;color:#ffffff !important;background-color:green !important;}' +
        '.green_class>.arrow{bottom:-11px;left:50%;margin-left:-11px;' +
        'border-top-color:green !important;border-bottom-width:0;}' +
        '.green_class>.arrow:after{bottom:1px;margin-left:-10px;content:" ";' +
        'border-top-color:green !important;border-bottom-width:0;}' +
        '.blue_class{z-index:9999;background-color:blue !important;border:green solid 1px !important;}' +
        '.newbutton{display:inline-block;padding:6px 12px;border:2px solid transparent;' +
        'border-color:transparent transparent rgba(0,0,0,0.1) transparent;border-radius:80px;' +
        'font-size:13px;line-height:17px;text-align:center;text-decoration:none;' +
        'box-shadow:none;cursor:pointer;vertical-align:middle;user-select:none;' +
        'color:#222;background-color:#fff;font-weight:400;' +
        'box-shadow:0 2px 8px rgba(15,23,42,.2);}' +
        '.newbutton:hover{background:#f0f2f5;}' +

        '#card-map-fullscreen .my_icon{margin-top:-26px !important;margin-left:0 !important;' +
        'transform:translateX(-50%) !important;}' +
        '#card-map-fullscreen .popover-content{width:auto !important;min-width:36px !important;' +
        'max-width:160px !important;box-sizing:border-box !important;padding:3px 8px !important;}' +
        '#card-map-fullscreen .price2{width:auto !important;font-size:12px !important;' +
        'line-height:1.15 !important;white-space:nowrap !important;overflow:hidden !important;' +
        'text-overflow:ellipsis !important;text-align:center !important;margin:0 !important;}' +

        '#card-map-fullscreen .popover-content.map-selected{background-color:#0B8457;' +
        'border-color:#0B8457;color:#fff;}' +
        '#card-map-fullscreen .popover-content.map-selected .price2{color:#fff;}' +
        '#card-map-fullscreen .my_icon.map-selected > .arrow{border-top-color:#0B8457;}' +
        '#card-map-fullscreen .my_icon.map-selected > .arrow:after{border-top-color:#0B8457;}' +

        /* Без внутренних полей: фото должно упираться в края балуна. Отступы текста
           перенесены в .map-balloon-info, поле самого балуна (у Яндекса это padding
           блока balloon__content) снимает build у макета — см. getBalloonLayout. */
        '.map-balloon-card{display:flex;align-items:stretch;width:280px;max-width:78vw;' +
        'text-decoration:none;color:#222;font-family:"Open Sans",sans-serif;padding:0;box-sizing:border-box;' +
        'animation:mapBalloonIn .18s ease-out;position:relative;}' +
        '.map-balloon-card:after{content:"";position:absolute;left:50%;bottom:-8px;' +
        'transform:translateX(-50%);width:0;height:0;border-left:8px solid transparent;' +
        'border-right:8px solid transparent;border-top:8px solid #fff;' +
        'filter:drop-shadow(0 2px 1px rgba(0,0,0,.06));}' +
        '.map-balloon-card.closing{opacity:0 !important;transform:translateY(4px) scale(.97);' +
        'transition:opacity .15s ease,transform .15s ease;}' +
        '@keyframes mapBalloonIn{from{opacity:0;transform:translateY(4px) scale(.96);}' +
        'to{opacity:1;transform:translateY(0) scale(1);}}' +
        /* Фото тянется по высоте балуна (align-items:stretch у карточки), а не квадратом:
           высоту задаёт текстовая колонка, min-height — чтобы у короткого текста фото не
           превратилось в полоску. */
        '.map-balloon-img{width:88px;flex:0 0 88px;align-self:stretch;min-height:88px;' +
        'position:relative;overflow:hidden;background-size:cover;' +
        'background-position:center;background-color:#eee;border-radius:8px 0 0 8px;}' +
        /* Галерея внутри фото: стрелки и счётчик появляются, только если фото больше одного
           (их дорисовывает build у балуна). Слои — для плавной смены кадра: новый кадр
           проявляется поверх старого, поэтому их два и они меняются ролями. */
        '.map-balloon-slide{position:absolute;top:0;left:0;right:0;bottom:0;z-index:1;' +
        'background-size:cover;background-position:center;opacity:0;' +
        'transition:opacity .22s ease;}' +
        '.map-balloon-nav{position:absolute;top:50%;transform:translateY(-50%);z-index:2;' +
        'width:20px;height:20px;display:flex;align-items:center;justify-content:center;' +
        'border:none;border-radius:50%;background:rgba(255,255,255,.9);color:#333;' +
        'font-size:13px;line-height:1;cursor:pointer;padding:0;transition:opacity .15s ease;}' +
        '.map-balloon-nav:hover{background:#fff;}' +
        /* Стрелки показываем по наведению — там, где наведение вообще есть. На тач-экранах
           (hover: none) они видны всегда, иначе до них не добраться. */
        '@media (hover:hover){' +
        '.map-balloon-nav{opacity:0;}' +
        '.map-balloon-img:hover .map-balloon-nav{opacity:1;}' +
        '}' +
        '.map-balloon-nav.prev{left:3px;}' +
        '.map-balloon-nav.next{right:3px;}' +
        '.map-balloon-count{position:absolute;bottom:3px;left:50%;transform:translateX(-50%);' +
        'z-index:2;padding:1px 6px;border-radius:10px;background:rgba(0,0,0,.55);color:#fff;' +
        'font-size:10px;line-height:1.5;white-space:nowrap;}' +
        '.map-balloon-info{padding:10px 12px 10px 10px;display:flex;flex-direction:column;' +
        'justify-content:center;min-width:0;flex:1;}' +
        '.map-balloon-name{font-size:14px;font-weight:600;line-height:1.3;white-space:normal;' +
        'overflow:hidden;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;' +
        'margin-bottom:4px;color:#1A202C;}' +
        '.map-balloon-price{font-size:17px;font-weight:700;color:#0B8457;margin-bottom:2px;white-space:nowrap;}' +
        '.map-balloon-stay{font-size:12px;color:#767676;margin-bottom:6px;white-space:nowrap;}' +
        '.map-balloon-dest{font-size:12px;color:#767676;margin-bottom:6px;line-height:1.3;}' +
        '.map-balloon-row{display:flex;align-items:center;gap:6px;flex-wrap:wrap;}' +
        '.map-balloon-badge{font-size:11px;font-weight:600;padding:3px 8px;border-radius:20px;' +
        'background:#EDF2F7;color:#4A5568;white-space:nowrap;}' +
        '.map-balloon-badge.badge-hotel{background:#E6F6EA;color:#1E7A3D;}' +
        '.map-balloon-badge.badge-hostel{background:#E7EEFF;color:#275EFE;}' +
        '.map-balloon-badge.badge-apartments{background:#E3F6FC;color:#0277A8;}' +
        '.map-balloon-btn{font-size:12px;font-weight:600;padding:4px 10px;border-radius:14px;' +
        'background:#0071c2;color:#fff;white-space:nowrap;}' +

        '@media screen and (max-width:380px){' +
        '.map-balloon-card{width:236px;}' +
        '.map-balloon-img{width:68px;flex:0 0 68px;min-height:68px;}' +
        '.map-balloon-name{font-size:13px;}' +
        '.map-balloon-price{font-size:15px;}' +
        '}' +

        '.map-filter-panel{flex:0 0 25vw;max-width:25vw;box-sizing:border-box;' +
        'padding:12px 8px;border-right:1px solid #eef1f4;overflow-y:auto;min-height:0;' +
        'font-family:"Open Sans",sans-serif;}' +

        '.map-mobile-filter-body .map-filter-panel{flex:1 1 auto;max-width:100%;' +
        'width:100%;border-right:none;overflow-y:visible;padding:4px 8px;}' +
        '.map-filter-title{font-size:12px;font-weight:700;color:#8C97A7;padding:10px 10px 8px;' +
        'text-transform:uppercase;letter-spacing:.3px;}' +
        '.map-filter-title:first-child{padding-top:4px;}' +
        '.map-filter-item{display:block;width:100%;text-align:left;padding:8px 10px;border:none;' +
        'background:none;border-radius:8px;cursor:pointer;font-size:14px;color:#222;margin-bottom:2px;}' +
        '.map-filter-item:hover{background:#f0f2f5;}' +
        '.map-filter-item.active{background:#0071c2;color:#fff;}' +

        '.map-filter-item[hidden]{display:none;}' +

        '.map-filter-panel .price-range-display,.map-filter-panel .price-slider-track{' +
        'margin-left:10px;margin-right:10px;}' +

        '.map-filter-amenity-list{padding:0 4px 8px;}' +
        '.map-filter-amenity-item{display:flex;align-items:center;gap:8px;padding:6px 6px;' +
        'font-size:13px;color:#222;cursor:pointer;border-radius:8px;}' +
        '.map-filter-amenity-item:hover{background:#f0f2f5;}' +
        '.map-filter-amenity-item input{flex:none;margin:0;}' +
        '.map-filter-amenity-item[hidden]{display:none;}' +
        '.map-filter-amenity-empty{padding:4px 10px 8px;font-size:12px;color:#8C97A7;}' +

        '.map-filter-reset{display:block;width:calc(100% - 20px);margin:8px 10px 12px;' +
        'padding:8px 10px;border:1px solid #d6dbe1;border-radius:8px;background:#fff;' +
        'font-size:13px;color:#0071c2;cursor:pointer;}' +
        '.map-filter-reset:hover{background:#f0f2f5;}' +

        '#map-split-overlay{display:none;position:fixed;inset:0;z-index:100010;' +
        'background:#fff;flex-direction:column;font-family:"Open Sans",sans-serif;}' +
        '#map-split-overlay.open{display:flex;}' +

        '.map-split-close-btn{position:absolute;top:14px;right:14px;z-index:100025;' +
        'width:36px;height:36px;border-radius:50%;border:none;background:#fff;' +
        'box-shadow:0 2px 10px rgba(0,0,0,.2);cursor:pointer;display:flex;' +
        'align-items:center;justify-content:center;color:#222;font-size:22px;line-height:1;' +
        'padding:0;font-family:"Open Sans",sans-serif;}' +
        '.map-split-close-btn:hover{background:#f0f2f5;}' +
        '.map-split-body{flex:1;display:flex;min-height:0;}' +

        '.map-split-sidebar{flex:0 0 auto;display:flex;flex-direction:row;' +
        'border-right:1px solid #e2e8f0;min-width:0;min-height:0;}' +

        '.map-split-list{flex-grow:0;flex-shrink:0;flex-basis:25vw;max-width:25vw;' +
        'overflow-y:auto;overflow-x:hidden;padding:8px 0 16px;min-height:0;min-width:0;' +
        'transition:flex-basis .25s ease,max-width .25s ease;}' +
        '.map-split-list.collapsed{flex-basis:0;max-width:0;}' +
        '.map-split-empty{padding:24px 16px;color:#767676;font-size:14px;text-align:center;}' +
        '.map-split-card{display:flex;gap:10px;padding:10px 16px;width:100%;box-sizing:border-box;' +
        'border-radius:0;border-bottom:1px solid #eef1f4;cursor:pointer;transition:background .12s ease;}' +
        '.map-split-card:last-child{border-bottom:none;}' +
        // Подложка лежит поверх содержимого, но ниже сердца избранного (z-index 2 выше).
        '.map-split-card{position:relative;}' +
        '.map-split-card-link{position:absolute;inset:0;z-index:1;outline-offset:-2px;}' +
        '.map-split-card-link:focus-visible{outline:2px solid #0071c2;}' +
        '.map-split-card:hover{background:#f5f7fa;}' +
        '.map-split-card.active{background:#E6F6EA;}' +
        '.map-split-card-img{position:relative;width:72px;height:72px;flex:0 0 72px;border-radius:8px;' +
        'background-size:cover;background-position:center;background-color:#eee;}' +

        '.map-split-card-img .wishlist-heart{position:absolute;top:4px;right:4px;z-index:2;' +
        'width:22px;height:22px;font-size:12px;box-shadow:0 1px 3px rgba(15,23,42,.3);}' +
        '.map-split-card-info{min-width:0;flex:1;display:flex;flex-direction:column;justify-content:center;}' +
        '.map-split-card-name{font-size:14px;font-weight:600;color:#1A202C;overflow:hidden;' +
        'text-overflow:ellipsis;white-space:nowrap;}' +

        '.map-split-card-rating{display:flex;align-items:center;gap:6px;margin:2px 0;}' +
        '.map-split-card-rating-pill{display:inline-flex;align-items:center;justify-content:center;' +
        'flex-shrink:0;padding:.05rem .45rem;border-radius:999px;background:#22c55e;color:#fff;' +
        'font-weight:700;font-size:11px;}' +
        '.map-split-card-stars{font-size:12px;color:#dc2626;flex-shrink:0;white-space:nowrap;}' +
        '.map-split-card-type{font-size:12px;font-weight:600;color:#0071c2;margin:2px 0;overflow:hidden;' +
        'text-overflow:ellipsis;white-space:nowrap;}' +
        '.map-split-card-offer{font-size:12px;color:#475569;margin:2px 0;overflow:hidden;' +
        'text-overflow:ellipsis;white-space:nowrap;}' +
        '.map-split-card-dest{font-size:12px;color:#767676;margin:2px 0;overflow:hidden;' +
        'text-overflow:ellipsis;white-space:nowrap;}' +
        '.map-split-card-stay{font-size:12px;color:#767676;margin:2px 0;overflow:hidden;' +
        'text-overflow:ellipsis;white-space:nowrap;}' +
        '.map-split-card-price{font-size:15px;font-weight:700;color:#0B8457;}' +
        '.map-split-mapwrap{flex:1 1 50%;position:relative;min-width:0;}' +

        '.map-split-collapse-btn{position:absolute;top:16px;left:-16px;' +
        'width:32px;height:32px;border-radius:6px;border:none;background:#fff;' +
        'box-shadow:0 2px 8px rgba(15,23,42,.2);cursor:pointer;z-index:100020;display:flex;' +
        'align-items:center;justify-content:center;color:#0071c2;font-size:18px;line-height:1;' +
        'padding:0;font-family:"Open Sans",sans-serif;transition:transform .25s ease,background .12s ease;}' +
        '.map-split-collapse-btn:hover{background:#f0f2f5;}' +
        '.map-split-collapse-btn.rotated{transform:rotate(180deg);}' +

        '.map-split-mapwrap #card-map-fullscreen{position:absolute !important;inset:0 !important;' +
        'top:0 !important;left:0 !important;width:100% !important;height:100% !important;}' +

        '.map-mobile-filters-btn{display:none;}' +
        '@media (max-width:1024px){' +
        '.map-mobile-filters-btn{display:flex;position:absolute;top:14px;left:14px;z-index:100025;' +
        'align-items:center;justify-content:center;height:36px;padding:0 16px;border-radius:999px;' +
        'border:none;background:#fff;box-shadow:0 2px 10px rgba(0,0,0,.2);cursor:pointer;' +
        'color:#222;font-size:14px;font-weight:600;font-family:"Open Sans",sans-serif;}' +
        '.map-mobile-filters-btn:hover{background:#f0f2f5;}' +

        '.map-split-sidebar{display:none;}' +
        '.map-split-collapse-btn{display:none;}' +
        '}' +

        '.map-mobile-filter-backdrop{display:none;position:fixed;inset:0;z-index:100030;' +
        'background:rgba(15,23,42,.5);}' +
        '.map-mobile-filter-backdrop.open{display:block;}' +
        '.map-mobile-filter-modal{display:none;position:fixed;left:0;right:0;bottom:0;' +
        'z-index:100031;max-height:80vh;background:#fff;border-radius:16px 16px 0 0;' +
        'box-shadow:0 -4px 24px rgba(15,23,42,.25);flex-direction:column;' +
        'font-family:"Open Sans",sans-serif;}' +
        '.map-mobile-filter-modal.open{display:flex;}' +
        '.map-mobile-filter-header{display:flex;align-items:center;justify-content:space-between;' +
        'padding:14px 16px;border-bottom:1px solid #eef1f4;font-size:15px;font-weight:700;' +
        'color:#222;flex:none;}' +
        '.map-mobile-filter-close{border:none;background:none;font-size:22px;line-height:1;' +
        'color:#767676;cursor:pointer;padding:4px;}' +
        '.map-mobile-filter-body{flex:1 1 auto;overflow-y:auto;padding:4px 8px 16px;min-height:0;}' +
        // Футер с кнопкой прижат к низу модалки и не уезжает при прокрутке фильтров:
        // список длинный, и без этого кнопку пришлось бы искать в самом конце.
        // Отступ снизу учитывает системную полосу жестов на телефонах.
        '.map-mobile-filter-footer{flex:none;padding:10px 12px;border-top:1px solid #eef1f4;' +
        'background:#fff;padding-bottom:calc(10px + env(safe-area-inset-bottom,0px));}' +
        '.map-mobile-filter-apply{display:block;width:100%;padding:13px 12px;border:none;' +
        'border-radius:10px;background:#0071c2;color:#fff;font-size:15px;font-weight:700;' +
        'cursor:pointer;font-family:inherit;}' +
        '.map-mobile-filter-apply:active{background:#005a9e;}' +

        '.map-loading-indicator{position:absolute;top:12px;left:50%;z-index:100001;' +
        'transform:translate(-50%,-8px);display:flex;align-items:center;gap:8px;' +
        'background:#fff;border-radius:20px;box-shadow:0 2px 12px rgba(0,0,0,.18);' +
        'padding:7px 14px 7px 10px;font-family:"Open Sans",sans-serif;font-size:13px;' +
        'font-weight:600;color:#475569;opacity:0;pointer-events:none;' +
        'transition:opacity .15s ease,transform .15s ease;}' +
        '.map-loading-indicator.visible{opacity:1;transform:translate(-50%,0);}' +
        '.map-loading-spinner{width:16px;height:16px;flex:none;border-radius:50%;' +
        'border:2px solid #dfe3e8;border-top-color:#0071c2;' +
        'animation:mapLoadingSpin 0.8s linear infinite;}' +
        '@keyframes mapLoadingSpin{to{transform:rotate(360deg);}}';
    document.head.appendChild(styleTag);

    var mapContainer = document.createElement('div');
    mapContainer.id = 'card-map-fullscreen';
    document.body.appendChild(mapContainer);

    var mapInstance = null;
    var ymapsLoadPromise = null;

    var mapJustClosedAt = 0;
    var MAP_REOPEN_GUARD_MS = 500;
    function wasMapJustClosed() {
        return (Date.now() - mapJustClosedAt) < MAP_REOPEN_GUARD_MS;
    }
    var markerLayout = null;
    var balloonLayout = null;
    var loadedHotels = null;
    var moveTimer = null;
    var boundsWatchAttached = false;

    var skipNextBoundsReload = false;
    var balloonCloseTimer = null;
    var openBalloonPlacemark = null;
    var loadingIndicatorEl = null;
    var loadingIndicatorShownAt = 0;
    var loadingIndicatorHideTimer = null;

    var MIN_LOADING_INDICATOR_MS = 400;

    function showLoadingIndicator() {
        clearTimeout(loadingIndicatorHideTimer);

        if (!loadingIndicatorEl) {
            loadingIndicatorEl = document.createElement('div');
            loadingIndicatorEl.className = 'map-loading-indicator';
            loadingIndicatorEl.innerHTML = '<span class="map-loading-spinner"></span>Загружаем отели…';
            mapContainer.appendChild(loadingIndicatorEl);
        }

        void loadingIndicatorEl.offsetWidth;

        loadingIndicatorEl.classList.add('visible');
        loadingIndicatorShownAt = Date.now();
    }

    function hideLoadingIndicator() {
        if (!loadingIndicatorEl) return;

        var elapsed = Date.now() - loadingIndicatorShownAt;
        var remaining = MIN_LOADING_INDICATOR_MS - elapsed;

        clearTimeout(loadingIndicatorHideTimer);
        if (remaining > 0) {
            loadingIndicatorHideTimer = setTimeout(function () {
                loadingIndicatorEl.classList.remove('visible');
            }, remaining);
        } else {
            loadingIndicatorEl.classList.remove('visible');
        }
    }

    // Даты, выбранные в панели-карточке: панель публикует их в window.h24Stay и сообщает
    // событием h24:stay. Без этого на карте оставались цены и ссылки за те сутки, с
    // которыми открылась страница.
    function stayOf() {
        var stay = window.h24Stay;
        if (!stay || !stay.checkin || !stay.checkout) { return null; }
        return stay;
    }

    // Переписать даты и гостей в адресе: у travel.yandex.ru это checkinDate/checkoutDate,
    // у наших страниц гостиниц — checkin/checkout. Партнёрскую метку и erid сохраняем.
    function withStayDates(href) {
        var stay = stayOf();
        if (!href || !stay) { return href; }

        var ours = href.indexOf('/hotel/') >= 0 && href.indexOf('travel.yandex.ru') < 0;
        var inName = ours ? 'checkin' : 'checkinDate';
        var outName = ours ? 'checkout' : 'checkoutDate';

        var fragment = '';
        var head = href;
        var hashAt = head.indexOf('#');
        if (hashAt >= 0) { fragment = head.substring(hashAt); head = head.substring(0, hashAt); }

        var query = '';
        var askAt = head.indexOf('?');
        if (askAt >= 0) { query = head.substring(askAt + 1); head = head.substring(0, askAt); }

        var keep = [];

        if (query) {
            var pairs = query.split('&');

            for (var i = 0; i < pairs.length; i++) {
                if (!pairs[i]) { continue; }

                var name = pairs[i].split('=')[0].toLowerCase();
                if (name === 'checkindate' || name === 'checkoutdate' ||
                    name === 'checkin' || name === 'checkout' || name === 'adults') {
                    continue;
                }

                keep.push(pairs[i]);
            }
        }

        keep.push(inName + '=' + stay.checkin);
        keep.push(outName + '=' + stay.checkout);
        keep.push('adults=' + stay.adults);

        return head + '?' + keep.join('&') + fragment;
    }

    function minStayPrice(rooms) {
        var best = 0;
        if (!rooms) { return best; }

        for (var i = 0; i < rooms.length; i++) {
            var offers = (rooms[i] && rooms[i].offers) || [];

            for (var j = 0; j < offers.length; j++) {
                var value = Number(offers[j] && offers[j].price && offers[j].price.value);
                if (!value) { continue; }
                if (!best || value < best) { best = value; }
            }
        }

        return best;
    }

    function moneyText(value) {
        return String(Math.round(value)).replace(/\B(?=(\d{3})+(?!\d))/g, ' ') + ' ₽';
    }

    function cardUrl(card) {
        // data-map-url собран сервером под даты страницы — переписываем их на выбранные в
        // панели, иначе человек с другими сутками попадал к партнёру на старые даты.
        return withStayDates(card.getAttribute('data-map-url') ||
                             card.getAttribute('href') || card.href || '');
    }

    function findBalloonEl() {
        return mapContainer.querySelector('.map-balloon-card') || document.querySelector('.map-balloon-card');
    }

    function cancelSmoothClose() {
        clearTimeout(balloonCloseTimer);
        var el = findBalloonEl();
        if (el) el.classList.remove('closing');
    }

    function scheduleSmoothClose(placemark) {
        var el = findBalloonEl();
        if (el) el.classList.add('closing');
        clearTimeout(balloonCloseTimer);
        balloonCloseTimer = setTimeout(function () {
            placemark.balloon.close();
        }, 150);
    }

    function hotelKey(url) {
        try {
            return new URL(url, window.location.href).pathname;
        } catch (e) {
            return url;
        }
    }

    /* Цель перехода к партнёру — одна на весь сайт, считает её partnerOutboundGoal в
       footer.js (он есть на каждой странице, его подключает Footer.ascx). Здесь остался
       только вызов: раньше то же правило было записано и тут, и в карточках выдачи, и они
       разошлись — в карточках стояла жёстко вписанная яндексовая цель. */
    function mapOutboundGoal() {
        return (typeof partnerOutboundGoal === 'function') ? partnerOutboundGoal() : null;
    }

    var MAP_CURRENCY_SYMBOLS = { RUB: '₽', USD: '$', EUR: '€' };
    function formatMapPrice(price, currencyCode) {
        var num = Math.round(parseFloat(price));
        var priceText = isNaN(num) ? String(price) : num.toLocaleString('ru-RU');
        var symbol = MAP_CURRENCY_SYMBOLS[(currencyCode || '').toUpperCase()] || currencyCode || '';
        return (priceText + ' ' + symbol).trim();
    }

    function getAccommTypeLabel(typeValue) {
        if (!typeValue) return '';
        var options = window.temp && temp.accommTypeOptions;
        return (options && options[typeValue]) || typeValue;
    }

    var TYPE_BADGE_CLASS = {
        'Гостиница': 'badge-hotel',
        'Хостел': 'badge-hostel',
        'Апартаменты': 'badge-apartments'
    };

    var currentTypeFilter = null;
    var currentPriceMin = null;
    var currentPriceMax = null;
    var currentAmenityFilters = new Set();

    var currentStarsFilter = new Set();
    var typeFilterListEl = null;
    var filterButtons = null;
    var mobileFilterApplyBtnEl = null;
    var amenityCheckboxItems = null;
    var starsFilterListEl = null;
    var starsCheckboxItems = null;

    /* Звёздность на карте — фиксированный список, а не «что нашлось в выдаче» (как в
       сайдбаре): область карты меняется на каждом движении, и список, который то появляется,
       то исчезает, сбрасывал бы выбор. Значения — те же, что уходят в stars на сервере
       (MapMove.ashx), 0 — «Без звёзд». */
    var MAP_STARS_OPTIONS = [
        ['5', '★★★★★'],
        ['4', '★★★★'],
        ['3', '★★★'],
        ['2', '★★'],
        ['1', '★'],
        ['0', 'Без звёзд']
    ];

    var knownTypeKeys = [];
    var knownAmenityKeys = [];

    /* Сколько фото показываем в балуне. У гостиницы их бывают сотни (в карточке на
       лендинге фото догружает HotelGallery.ashx, а он отдаёт весь images_json — у
       «Националя» это 499 штук), и счётчик «4 / 499» в балуне только сбивает с толку:
       листать столько там всё равно никто не станет. */
    var BALLOON_GALLERY_MAX = 10;

    /* Радиус балуна — тот же, что у фото внутри (.map-balloon-img), иначе угол фото
       выпирает из-под скругления балуна. Меняется вместе с ним. */
    var BALLOON_RADIUS = '8px';

    var MAP_PRICE_MIN = 0;
    var MAP_PRICE_MAX = 30000;
    var MAP_PRICE_STEP = 500;
    var priceMinInput = null;
    var priceMaxInput = null;
    var mapPriceFillEl = null;
    var mapPriceFromEl = null;
    var mapPriceToEl = null;
    var amenityFilterListEl = null;

    var splitOverlayEl = null;
    var splitSidebarEl = null;
    var splitSidebarListEl = null;
    var splitFilterBarEl = null;
    var splitCollapseBtnEl = null;
    var splitCloseBtnEl = null;
    var splitOverlayOpen = false;

    var mobileFilterModalEl = null;
    var mobileFilterBodyEl = null;
    var mobileFilterBackdropEl = null;
    var mobileFiltersBtnEl = null;
    var mobileFilterModalOpen = false;

    function ensureSplitOverlay() {
        if (splitOverlayEl) return;

        splitOverlayEl = document.createElement('div');
        splitOverlayEl.id = 'map-split-overlay';

        splitCloseBtnEl = document.createElement('button');
        splitCloseBtnEl.type = 'button';
        splitCloseBtnEl.className = 'map-split-close-btn';
        splitCloseBtnEl.setAttribute('aria-label', 'Закрыть карту');
        splitCloseBtnEl.textContent = '×';
        splitCloseBtnEl.addEventListener('click', function () {
            mapJustClosedAt = Date.now();
            setTimeout(requestCloseMap, 0);
        });

        mobileFiltersBtnEl = document.createElement('button');
        mobileFiltersBtnEl.type = 'button';
        mobileFiltersBtnEl.className = 'map-mobile-filters-btn';
        mobileFiltersBtnEl.textContent = 'Фильтры';
        mobileFiltersBtnEl.addEventListener('click', openMobileFilters);

        var body = document.createElement('div');
        body.className = 'map-split-body';

        splitSidebarEl = document.createElement('div');
        splitSidebarEl.className = 'map-split-sidebar';

        splitFilterBarEl = document.createElement('div');
        splitFilterBarEl.className = 'map-filter-panel';

        splitSidebarListEl = document.createElement('div');
        splitSidebarListEl.className = 'map-split-list';

        splitSidebarEl.appendChild(splitFilterBarEl);
        splitSidebarEl.appendChild(splitSidebarListEl);

        var mapWrap = document.createElement('div');
        mapWrap.className = 'map-split-mapwrap';

        splitCollapseBtnEl = document.createElement('button');
        splitCollapseBtnEl.type = 'button';
        splitCollapseBtnEl.className = 'map-split-collapse-btn';
        splitCollapseBtnEl.setAttribute('aria-label', 'Скрыть список отелей');
        splitCollapseBtnEl.textContent = '‹';
        splitCollapseBtnEl.addEventListener('click', function () {
            var collapsed = splitSidebarListEl.classList.toggle('collapsed');
            splitCollapseBtnEl.classList.toggle('rotated', collapsed);
            splitCollapseBtnEl.setAttribute('aria-label', collapsed ? 'Показать список отелей' : 'Скрыть список отелей');
        });
        mapWrap.appendChild(splitCollapseBtnEl);

        splitSidebarListEl.addEventListener('transitionend', function (e) {
            if (e.propertyName === 'flex-basis' && mapInstance) {
                mapInstance.container.fitToViewport();
            }
        });

        body.appendChild(splitSidebarEl);
        body.appendChild(mapWrap);

        splitOverlayEl.appendChild(body);
        splitOverlayEl.appendChild(splitCloseBtnEl);
        splitOverlayEl.appendChild(mobileFiltersBtnEl);
        document.body.appendChild(splitOverlayEl);
    }

    function openSplitOverlay() {
        ensureSplitOverlay();
        splitOverlayEl.querySelector('.map-split-mapwrap').appendChild(mapContainer);
        splitOverlayEl.classList.add('open');
        splitOverlayOpen = true;

        if (mapInstance) mapInstance.container.fitToViewport();
        renderSplitList();
    }

    function closeSplitOverlay() {
        if (!splitOverlayEl) return;
        splitOverlayEl.classList.remove('open');
        splitOverlayOpen = false;
        mapJustClosedAt = Date.now();

        document.body.appendChild(mapContainer);
    }

    function ensureMobileFilterModal() {
        if (mobileFilterModalEl) return;

        mobileFilterBackdropEl = document.createElement('div');
        mobileFilterBackdropEl.className = 'map-mobile-filter-backdrop';
        mobileFilterBackdropEl.addEventListener('click', closeMobileFilters);

        mobileFilterModalEl = document.createElement('div');
        mobileFilterModalEl.className = 'map-mobile-filter-modal';

        var header = document.createElement('div');
        header.className = 'map-mobile-filter-header';
        var title = document.createElement('span');
        title.textContent = 'Фильтры';
        var closeBtn = document.createElement('button');
        closeBtn.type = 'button';
        closeBtn.className = 'map-mobile-filter-close';
        closeBtn.setAttribute('aria-label', 'Закрыть');
        closeBtn.textContent = '×';
        closeBtn.addEventListener('click', closeMobileFilters);
        header.appendChild(title);
        header.appendChild(closeBtn);

        mobileFilterBodyEl = document.createElement('div');
        mobileFilterBodyEl.className = 'map-mobile-filter-body';

        var footer = document.createElement('div');
        footer.className = 'map-mobile-filter-footer';

        // Фильтры применяются сразу, по нажатию на сам фильтр, поэтому кнопка только
        // закрывает окно. Но без неё непонятно, как вернуться к карте, а число в
        // подписи показывает, что выбор уже дал результат.
        mobileFilterApplyBtnEl = document.createElement('button');
        mobileFilterApplyBtnEl.type = 'button';
        mobileFilterApplyBtnEl.className = 'map-mobile-filter-apply';
        mobileFilterApplyBtnEl.textContent = 'Применить';
        mobileFilterApplyBtnEl.addEventListener('click', closeMobileFilters);
        footer.appendChild(mobileFilterApplyBtnEl);

        mobileFilterModalEl.appendChild(header);
        mobileFilterModalEl.appendChild(mobileFilterBodyEl);
        mobileFilterModalEl.appendChild(footer);

        document.body.appendChild(mobileFilterBackdropEl);
        document.body.appendChild(mobileFilterModalEl);
    }

    function openMobileFilters() {
        ensureMobileFilterModal();

        mobileFilterBodyEl.appendChild(splitFilterBarEl);
        updateMobileApplyLabel();
        mobileFilterBackdropEl.classList.add('open');
        mobileFilterModalEl.classList.add('open');
        mobileFilterModalOpen = true;
        document.body.style.overflow = 'hidden';
    }

    function closeMobileFilters() {
        if (!mobileFilterModalOpen) return;
        mobileFilterBackdropEl.classList.remove('open');
        mobileFilterModalEl.classList.remove('open');
        mobileFilterModalOpen = false;

        if (!window.__hotelMapOverlayOpen) document.body.style.overflow = '';

        if (splitSidebarEl && splitFilterBarEl) {
            splitSidebarEl.insertBefore(splitFilterBarEl, splitSidebarListEl);
        }
    }

    function pluralizeRu(n, one, few, many) {
        var mod100 = n % 100, mod10 = n % 10;
        if (mod100 >= 11 && mod100 <= 14) return many;
        if (mod10 === 1) return one;
        if (mod10 >= 2 && mod10 <= 4) return few;
        return many;
    }

    function getSearchNights() {
        if (window.temp && temp.checkIn && temp.checkOut) {
            var diffMs = new Date(temp.checkOut) - new Date(temp.checkIn);
            var diffDays = Math.round(diffMs / 86400000);
            if (diffDays > 0) return diffDays;
        }
        return 1;
    }

    function formatStayInfo() {
        if (!window.temp) return '';

        var nights = getSearchNights();
        var adults = parseInt(temp.adults, 10) || 1;

        return nights + ' ' + pluralizeRu(nights, 'ночь', 'ночи', 'ночей') + ', ' +
            adults + ' ' + pluralizeRu(adults, 'взрослый', 'взрослых', 'взрослых');
    }

    // Сколько отелей сейчас проходит фильтр — для подписи кнопки "Применить".
    var lastShownCount = 0;

    function updateMobileApplyLabel() {
        if (!mobileFilterApplyBtnEl) return;

        mobileFilterApplyBtnEl.textContent = lastShownCount > 0
            ? 'Применить · ' + lastShownCount + ' ' +
              pluralizeRu(lastShownCount, 'гостиница', 'гостиницы', 'гостиниц')
            : 'Применить';
    }

    function renderSplitList() {
        if (!splitSidebarListEl || !loadedHotels) return;

        splitSidebarListEl.innerHTML = '';

        var stayInfo = formatStayInfo();
        var shown = 0;
        loadedHotels.forEach(function (entry) {
            if (entry.placemark.options.get('visible') === false) return;
            shown++;

            var props = entry.placemark.properties;

            var card = document.createElement('div');
            card.className = 'map-split-card' + (entry.isSelected ? ' active' : '');

            card.setAttribute('data-map-url', props.get('hotelUrl') || '');

            var img = document.createElement('div');
            img.className = 'map-split-card-img';
            var imgUrl = props.get('img');
            if (imgUrl) img.style.backgroundImage = 'url("' + imgUrl.replace(/"/g, '%22') + '")';

            var heart = document.createElement('button');
            heart.type = 'button';
            heart.className = 'wishlist-heart';
            heart.setAttribute('aria-label', 'В избранное');
            heart.setAttribute('aria-pressed', 'false');
            heart.textContent = '♥';
            img.appendChild(heart);

            var info = document.createElement('div');
            info.className = 'map-split-card-info';

            var name = document.createElement('div');
            name.className = 'map-split-card-name';
            name.textContent = props.get('hotelName') || '';

            info.appendChild(name);

            if (entry.rating || entry.stars) {
                var ratingLine = document.createElement('div');
                ratingLine.className = 'map-split-card-rating';
                if (entry.rating) {
                    var ratingPill = document.createElement('span');
                    ratingPill.className = 'map-split-card-rating-pill';
                    ratingPill.textContent = entry.rating;
                    ratingLine.appendChild(ratingPill);
                }
                if (entry.stars) {
                    var starsSpan = document.createElement('span');
                    starsSpan.className = 'map-split-card-stars';
                    starsSpan.textContent = entry.stars;
                    ratingLine.appendChild(starsSpan);
                }
                info.appendChild(ratingLine);
            }

            if (entry.type) {
                var typeLine = document.createElement('div');
                typeLine.className = 'map-split-card-type';
                typeLine.textContent = entry.type;
                info.appendChild(typeLine);
            }

            if (entry.offerInfo) {
                var offerLine = document.createElement('div');
                offerLine.className = 'map-split-card-offer';
                offerLine.textContent = entry.offerInfo;
                info.appendChild(offerLine);
            }

            var dest = document.createElement('div');
            dest.className = 'map-split-card-dest';
            dest.textContent = props.get('hotelDest') || '';
            info.appendChild(dest);

            if (stayInfo) {
                var stayLine = document.createElement('div');
                stayLine.className = 'map-split-card-stay';
                stayLine.textContent = stayInfo;
                info.appendChild(stayLine);
            }

            var price = document.createElement('div');
            price.className = 'map-split-card-price';
            price.textContent = props.get('hotelPrice') || '';
            info.appendChild(price);

            card.appendChild(img);
            card.appendChild(info);

            // Переход — настоящей ссылкой-подложкой, а не window.open: тот режет
            // блокировщик всплывающих окон во встроенных браузерах (ВКонтакте, Telegram,
            // Instagram), переход уходил в текущую вкладку, и после редиректа Яндекса в
            // приложение "назад" приводил на пустую страницу вместо карты. Подложка, а не
            // <a> вокруг всей карточки: внутри лежит кнопка избранного, а кнопка внутри
            // ссылки — невалидная вложенность. Сердце выше по z-index и остаётся нажимаемым.
            var hotelUrl = props.get('hotelUrl');
            if (hotelUrl) {
                var cardLink = document.createElement('a');
                cardLink.className = 'map-split-card-link';
                cardLink.href = hotelUrl;
                cardLink.target = '_blank';
                /* Подпись и rel зависят от того, куда ведёт ссылка. В городах из
                   HotelsDb.UsesOwnHotelPage карта ведёт на НАШУ страницу гостиницы (см.
                   MapCardUrl на лендинге и в выдаче), и обещать скринридеру «Яндекс
                   Путешествия» там нельзя — человек попадёт не туда, куда ему сказали.
                   noindex своей странице тоже ни к чему: владелец открыл её поиску. */
                var ownPage = typeof isOwnSiteUrl === 'function' && isOwnSiteUrl(hotelUrl);

                cardLink.rel = ownPage ? 'nofollow noopener' : 'nofollow noindex noopener';
                cardLink.setAttribute('aria-label', (props.get('hotelName') || 'Отель') +
                    (ownPage ? ' — открыть страницу гостиницы' : ' — открыть на Яндекс Путешествиях'));
                card.appendChild(cardLink);

                cardLink.addEventListener('click', function () {
                    /* Через общий помощник, а не своим ym: он шлёт и цель Метрики, и
                       событие GA4 (см. reachPartnerOutboundGoal в footer.js). Цель та же
                       самая — mapOutboundGoal внутри зовёт тот же partnerOutboundGoal. */
                    if (typeof reachPartnerOutboundGoal === 'function') {
                        reachPartnerOutboundGoal({
                            place: 'map_card',
                            url: hotelUrl,
                            name: props.get('hotelName'),
                            price: props.get('hotelPrice')
                        });
                    } else if (typeof ym === 'function') {
                        var partner = mapOutboundGoal();
                        if (partner) ym(9288445, 'reachGoal', partner);
                    }
                });
            }

            var bounceTimer = null;
            card.addEventListener('mouseenter', function () {
                if (entry.placemark.properties.get('mclass') !== 'map-selected') {
                    entry.placemark.properties.set('mclass', 'green_class');
                }
                entry.placemark.properties.set('bounceClass', 'map-marker-bounce');
                clearTimeout(bounceTimer);
                bounceTimer = setTimeout(function () {
                    entry.placemark.properties.set('bounceClass', '');
                }, 650);
            });
            card.addEventListener('mouseleave', function () {
                if (entry.placemark.properties.get('mclass') !== 'map-selected') {
                    entry.placemark.properties.set('mclass', '');
                }
            });

            splitSidebarListEl.appendChild(card);
        });

        lastShownCount = shown;
        updateMobileApplyLabel();

        if (shown === 0) {
            var empty = document.createElement('div');
            empty.className = 'map-split-empty';
            empty.textContent = 'Нет отелей, подходящих под фильтр в этой области карты.';
            splitSidebarListEl.appendChild(empty);
        }
    }

    function ensureYmapsLoaded() {
        if (ymapsLoadPromise) return ymapsLoadPromise;
        ymapsLoadPromise = new Promise(function (resolve, reject) {
            if (window.ymaps) { resolve(); return; }
            var script = document.createElement('script');
            script.src = YMAPS_SRC;
            script.onload = function () { ymaps.ready(resolve); };
            script.onerror = reject;
            document.head.appendChild(script);
        });
        return ymapsLoadPromise;
    }

    function extractBgImage(el) {
        if (!el) return '';
        var bg = el.style.backgroundImage || '';
        var m = bg.match(/url\((['"]?)(.*?)\1\)/);
        return m ? m[2] : '';
    }

    function parseAmenityLabels(offerInfoText) {
        if (!offerInfoText || offerInfoText.indexOf('·') !== -1) return [];
        return offerInfoText.split(',').map(function (s) { return s.trim(); }).filter(Boolean);
    }

    function getAllHotels() {
        var hotels = [];
        document.querySelectorAll('.h-card').forEach(function (card) {
            var coordsNode = card.querySelector('.badge-way [data-lat][data-lng]');
            if (!coordsNode) return;

            var priceText = ((card.getAttribute('data-hotel-price') || ((card.querySelector('.price_deal') || {}).textContent || '')).trim());
            if (!priceText) return;

            var offerInfoText = '';
            var amenityLabels = [];
            card.querySelectorAll('.hotel-offer-info').forEach(function (el) {
                var text = (el.textContent || '').trim();
                if (!text) return;
                if (text.indexOf('·') !== -1) {
                    offerInfoText = text;
                } else {
                    amenityLabels = amenityLabels.concat(parseAmenityLabels(text));
                }
            });
            var priceDigits = priceText.replace(/[^\d]/g, '');

            var ratingEl = card.querySelector('.rating-pill');
            var ratingText = (ratingEl && !ratingEl.classList.contains('na')) ? (ratingEl.textContent || '').trim() : '';
            var starsEl = card.querySelector('.stars');
            var starsText = starsEl ? (starsEl.textContent || '').trim() : '';

            /* Все фото карточки — для галереи в балуне. В треке галереи у части слайдов
               ещё только data-src (их грузит landing.js по мере перелистывания), поэтому
               берём и его. */
            var cardImages = [];
            card.querySelectorAll('.hotel-gallery-img').forEach(function (img) {
                if (cardImages.length >= BALLOON_GALLERY_MAX) return;
                var src = img.getAttribute('src') || img.getAttribute('data-src') || '';
                if (src && cardImages.indexOf(src) === -1) cardImages.push(src);
            });

            /* На лендинге галерея карточки ленивая: до наведения в ней лежит одно фото, а
               остальные landing.js догружает через HotelGallery.ashx. Если на карту ушли с
               такой карточки, фото для балуна здесь всего одно — поэтому забираем id, по
               которому галерею можно дозапросить самим (см. buildBalloonGallery). */
            var galleryEl = card.querySelector('.hotel-gallery[data-gallery-id]');

            hotels.push({
                coords: [
                    parseFloat(coordsNode.getAttribute('data-lat')),
                    parseFloat(coordsNode.getAttribute('data-lng'))
                ],
                name: ((card.getAttribute('data-hotel-name') || ((card.querySelector('.title') || {}).textContent || 'Отель')).trim()),
                priceValue: priceDigits ? parseInt(priceDigits, 10) : null,
                price: priceText.replace(/\s+/g, ' '),
                url: cardUrl(card),
                hotelId: card.getAttribute('data-hotel-id') || '',
                img: card.getAttribute('data-hotel-image') || extractBgImage(card.querySelector('.myimg')),
                images: cardImages,
                galleryId: galleryEl ? galleryEl.getAttribute('data-gallery-id') : '',
                type: ((card.getAttribute('data-hotel-type') || ((card.querySelector('.badge') || {}).textContent || '')).trim()),
                dest: ((card.querySelector('.badge-way') || {}).textContent || '').trim(),
                offerInfo: offerInfoText,
                amenityLabels: amenityLabels,
                rating: ratingText,
                stars: starsText
            });
        });
        return hotels;
    }

    function getMarkerLayout() {
        if (!markerLayout) {
            markerLayout = ymaps.templateLayoutFactory.createClass(
                '<div class="my_icon top $[properties.mclass] $[properties.bounceClass]">' +
                '<div class="arrow"></div>' +
                '<div class="popover-content $[properties.mclass]">' +
                '<div class="price2">$[properties.price]</div>' +
                '</div>' +
                '</div>'
            );
        }
        return markerLayout;
    }

    /* Уже дозапрошенные галереи: ключ — id гостиницы. Балун открывают по многу раз, и
       второй запрос за тем же списком ни к чему. */
    var balloonGalleryCache = {};

    function balloonGalleryUrls(images) {
        return (images || []).filter(Boolean).slice(0, BALLOON_GALLERY_MAX);
    }

    /* Галерея внутри фото балуна: перелистывание стрелками + счётчик «2 / 7». Трека со
       слайдами здесь нет — кадр проявляется на втором слое поверх первого: балун живёт
       недолго, а лишняя разметка на каждое открытие ни к чему. Клик по стрелке не должен
       ни открывать отель (весь балун — одна ссылка), ни закрывать балун, отсюда
       preventDefault/stopPropagation. */
    function installBalloonGallery(photoEl, urls) {
        /* Галерею могли уже собрать — с одним фото, пока не приехали остальные. */
        photoEl.querySelectorAll('.map-balloon-slide, .map-balloon-nav, .map-balloon-count')
            .forEach(function (el) { el.parentNode.removeChild(el); });

        if (urls.length === 0) {
            return;
        }

        var index = 0;

        /* Два слоя поверх фото: кадр проявляется на невидимом слое, а прежний гаснет —
           отсюда плавность. Менять background у одного блока нельзя: смена мгновенная и
           с миганием, пока новый файл не загрузится. */
        var layers = [document.createElement('span'), document.createElement('span')];
        layers.forEach(function (layer) {
            layer.className = 'map-balloon-slide';
            photoEl.appendChild(layer);
        });
        var activeLayer = 0;

        function paint(url) {
            var target = layers[1 - activeLayer];
            target.style.backgroundImage = 'url("' + url.replace(/"/g, '%22') + '")';
            target.style.opacity = '1';
            layers[activeLayer].style.opacity = '0';
            activeLayer = 1 - activeLayer;
        }

        function show(next) {
            index = ((next % urls.length) + urls.length) % urls.length;

            var url = urls[index];
            if (counter) {
                counter.textContent = (index + 1) + ' / ' + urls.length;
            }

            /* Ждём загрузки кадра, иначе проявлялся бы пустой слой, а картинка
               появлялась бы в нём рывком уже после перехода. Если файл не открылся —
               оставляем то, что было. */
            var painted = false;
            var applyOnce = function () {
                if (painted || urls[index] !== url) return;
                painted = true;
                paint(url);
            };

            var preload = new Image();
            preload.onload = applyOnce;
            preload.src = url;
            /* Кадр уже в кэше браузера: onload у такой картинки может и не сработать. */
            if (preload.complete) applyOnce();
        }

        var counter = null;
        if (urls.length > 1) {
            /* span, а не button: вся карточка балуна — это <a>, а кнопка внутри ссылки —
               вложенный интерактивный элемент, который браузеры вправе вынести из неё. */
            var prev = document.createElement('span');
            prev.className = 'map-balloon-nav prev';
            prev.setAttribute('role', 'button');
            prev.setAttribute('aria-label', 'Предыдущее фото');
            prev.textContent = '‹';

            var next = document.createElement('span');
            next.className = 'map-balloon-nav next';
            next.setAttribute('role', 'button');
            next.setAttribute('aria-label', 'Следующее фото');
            next.textContent = '›';

            counter = document.createElement('span');
            counter.className = 'map-balloon-count';

            var step = function (direction) {
                return function (e) {
                    e.preventDefault();
                    e.stopPropagation();
                    show(index + direction);
                };
            };
            prev.addEventListener('click', step(-1));
            next.addEventListener('click', step(1));

            photoEl.appendChild(prev);
            photoEl.appendChild(next);
            photoEl.appendChild(counter);
        }

        show(0);
    }

    function buildBalloonGallery(photoEl, images, galleryId) {
        if (!photoEl) {
            return;
        }

        var urls = balloonGalleryUrls(images);

        /* Уже дозапрошенный список берём, только если он длиннее: у гостиницы без фото в
           своей базе он пустой, и им не стоит затирать то единственное фото, что есть. */
        var cached = galleryId ? balloonGalleryCache[galleryId] : null;
        if (cached && balloonGalleryUrls(cached).length > urls.length) {
            urls = balloonGalleryUrls(cached);
        }

        installBalloonGallery(photoEl, urls);

        /* Фото всего одно, но id гостиницы известен — спрашиваем остальные сами. Так было
           с картой, открытой из карточки лендинга: там галерея карточки ленивая, до
           наведения в ней лежит одно фото, и в балун попадало тоже одно — листать было
           нечего. */
        if (!galleryId || urls.length > 1 || balloonGalleryCache[galleryId]) {
            return;
        }

        fetch('/HotelGallery.ashx?id=' + encodeURIComponent(galleryId), { credentials: 'same-origin' })
            .then(function (r) { return r.json(); })
            .then(function (list) {
                if (!Array.isArray(list)) return;
                balloonGalleryCache[galleryId] = list;
                /* Балун за это время могли закрыть — тогда его разметки уже нет в странице. */
                if (!document.body.contains(photoEl)) return;
                var loaded = balloonGalleryUrls(list);
                if (loaded.length > urls.length) installBalloonGallery(photoEl, loaded);
            })
            .catch(function () { });
    }

    function getBalloonLayout() {
        if (!balloonLayout) {
            balloonLayout = ymaps.templateLayoutFactory.createClass(
                '<a href="$[properties.hotelUrl]" class="map-balloon-card" target="_blank" rel="nofollow noindex noopener">' +
                '<div class="map-balloon-img" style="background-image:url(&quot;$[properties.img]&quot;);"></div>' +
                '<div class="map-balloon-info">' +
                '<div class="map-balloon-name">$[properties.hotelName]</div>' +
                '<div class="map-balloon-price">$[properties.hotelPrice]</div>' +
                '<div class="map-balloon-stay">$[properties.hotelStay]</div>' +
                '<div class="map-balloon-dest">$[properties.hotelDest]</div>' +
                '<div class="map-balloon-row">' +
                '<span class="map-balloon-badge $[properties.badgeClass]">$[properties.hotelType]</span>' +
                '<span class="map-balloon-btn">Подробно</span>' +
                '</div>' +
                '</div>' +
                '</a>',
                {
                    build: function () {
                        balloonLayout.superclass.build.call(this);

                        var el = this.getParentElement() && this.getParentElement().querySelector('.map-balloon-card');
                        if (!el) return;

                        /* Поле вокруг содержимого балуна ставит сам Яндекс (класс вида
                           ymaps-2-1-79-balloon__content), из-за него фото не доходило до
                           краёв. Номер версии в классе меняется, поэтому ищем контейнер по
                           куску имени и снимаем поле прямо на элементе, а не селектором. */
                        var contentEl = el.parentElement;
                        while (contentEl && String(contentEl.className || '').indexOf('balloon__content') === -1) {
                            contentEl = contentEl.parentElement;
                        }
                        if (contentEl) {
                            contentEl.style.padding = '0';
                            contentEl.style.margin = '0';
                            /* Скругление, а не overflow: hidden — хвостик балуна рисуется
                               за нижней границей карточки (.map-balloon-card:after), и
                               обрезка содержимого его бы срезала. Углы фото и балуна
                               совпадают по радиусу, этого достаточно. */
                            contentEl.style.borderRadius = BALLOON_RADIUS;

                            var layoutEl = contentEl.parentElement;
                            while (layoutEl && String(layoutEl.className || '').indexOf('balloon__layout') === -1) {
                                layoutEl = layoutEl.parentElement;
                            }
                            if (layoutEl) layoutEl.style.borderRadius = BALLOON_RADIUS;
                        }

                        /* Свойства берём у самого макета, а если их нет — у метки. На
                           первом открытии балуна getData().geoObject бывает ещё не
                           проставлен, и галерея тогда не собиралась: стрелки появлялись
                           только со второго клика. */
                        var balloonData = this.getData() || {};
                        var balloonProps = balloonData.properties ||
                            (balloonData.geoObject && balloonData.geoObject.properties);
                        buildBalloonGallery(
                            el.querySelector('.map-balloon-img'),
                            (balloonProps && balloonProps.get) ? balloonProps.get('images') : null,
                            (balloonProps && balloonProps.get) ? balloonProps.get('galleryId') : '');

                        el.addEventListener('click', function () {
                            /* То же, что у карточки карты: общий помощник шлёт цель
                               Метрики и событие GA4 (footer.js). */
                            if (typeof reachPartnerOutboundGoal === 'function') {
                                reachPartnerOutboundGoal({ place: 'map_balloon' });
                            } else if (typeof ym === 'function') {
                                var partner = mapOutboundGoal();
                                if (partner) ym(9288445, 'reachGoal', partner);
                            }
                        });

                        if (isTouchDevice) return;

                        var geoObject = this.getData().geoObject;
                        if (geoObject) {
                            el.addEventListener('mouseenter', cancelSmoothClose);
                            el.addEventListener('mouseleave', function () { scheduleSmoothClose(geoObject); });
                        }
                    }
                }
            );
        }
        return balloonLayout;
    }

    var MARKER_PRICE_PREFIX_RE = /^\s*от\s+/i;
    function markerPriceText(priceText) {
        return (priceText || '').replace(MARKER_PRICE_PREFIX_RE, '');
    }

    // Цена и ссылка балуна — на даты, выбранные в панели. Ссылку меняем сразу, цену
    // спрашиваем у нашего прокси: одно обращение на открытый балун, ответ кэшируется на
    // час, поэтому повторные открытия бесплатны.
    function refreshBalloonStay(placemark) {
        var stay = stayOf();
        if (!placemark || !stay) { return; }

        var current = placemark.properties.get('hotelUrl');
        var fresh = withStayDates(current);
        if (fresh && fresh !== current) { placemark.properties.set('hotelUrl', fresh); }

        var hotelId = placemark.properties.get('hotelId');
        if (!hotelId) { return; }

        var stamp = stay.checkin + '|' + stay.checkout + '|' + stay.adults;
        if (placemark.properties.get('stayAsked') === stamp) { return; }

        placemark.properties.set('stayAsked', stamp);

        var url = '/yandexapi.ashx?path=' + encodeURIComponent('hotels/hotel/offers') +
                  '&query=' + encodeURIComponent('hotel_id=' + hotelId +
                      '&checkin_date=' + stay.checkin +
                      '&checkout_date=' + stay.checkout +
                      '&adults=' + stay.adults);

        fetch(url, { credentials: 'same-origin' })
            .then(function (response) { return response.ok ? response.json() : null; })
            .then(function (data) {
                var price = minStayPrice(data && data.rooms);
                if (!price) { return; }

                placemark.properties.set('hotelPrice', 'от ' + moneyText(price));
                placemark.properties.set('price', moneyText(price));
            })
            .catch(function () { /* не смогли — остаётся цена страницы */ });
    }

    // Даты в панели поменялись — переписываем ссылки у всех маркеров сразу; цены обновятся
    // при открытии балуна, чтобы не дёргать партнёра десятками запросов.
    document.addEventListener('h24:stay', function () {
        if (!loadedHotels) { return; }

        loadedHotels.forEach(function (entry) {
            var placemark = entry && entry.placemark;
            if (!placemark) { return; }

            var current = placemark.properties.get('hotelUrl');
            var fresh = withStayDates(current);

            if (fresh && fresh !== current) { placemark.properties.set('hotelUrl', fresh); }
            placemark.properties.set('stayAsked', '');
        });
    });

    function addHotelPlacemark(hotel, isSelected) {
        if (!hotel.price) return null;
        if (loadedHotels.has(hotelKey(hotel.url))) return null;

        var typeLabel = getAccommTypeLabel(hotel.type);

        var placemark = new ymaps.Placemark(hotel.coords, {
            mclass: isSelected ? 'map-selected' : '',
            bounceClass: '',
            price: markerPriceText(hotel.price),
            hotelName: hotel.name,
            hotelPrice: hotel.price,
            hotelStay: formatStayInfo(),
            hotelType: typeLabel,
            hotelDest: hotel.dest || '',
            hotelUrl: hotel.url,
            hotelId: hotel.hotelId || '',
            img: hotel.img || '',
            /* Все фото — для галереи в балуне (см. buildBalloonGallery). */
            images: (hotel.images && hotel.images.length) ? hotel.images : (hotel.img ? [hotel.img] : []),
            galleryId: hotel.galleryId || '',
            badgeClass: TYPE_BADGE_CLASS[typeLabel] || '',
            hintContent: hotel.name
        }, {
            iconLayout: getMarkerLayout(),
            iconShape: { type: 'Rectangle', coordinates: [[-34, -30], [34, 12]] },
            balloonContentLayout: getBalloonLayout(),
            balloonOffset: [0, -34],
            hideIconOnBalloonOpen: false,
            zIndex: isSelected ? 1000 : 1
        });

        placemark.events.add('balloonopen', function () {
            openBalloonPlacemark = placemark;
            if (typeof ym === 'function') ym(9288445, 'reachGoal', 'marker');

            refreshBalloonStay(placemark);
        });

        placemark.events.add('click', function (e) {
            var target = e.get('target');
            if (target.properties.get('mclass') !== 'map-selected') target.properties.set('mclass', 'green_class');
        });
        placemark.events.add('balloonclose', function (e) {
            var target = e.get('target');
            if (target.properties.get('mclass') !== 'map-selected') target.properties.set('mclass', '');
            if (openBalloonPlacemark === placemark) openBalloonPlacemark = null;
        });

        if (!isTouchDevice) {
            placemark.events.add('mouseenter', function (e) {
                var target = e.get('target');
                if (target.properties.get('mclass') !== 'map-selected') target.properties.set('mclass', 'green_class');
                cancelSmoothClose();
                target.balloon.open();
            });
            placemark.events.add('mouseleave', function (e) {
                var target = e.get('target');
                if (target.properties.get('mclass') !== 'map-selected') target.properties.set('mclass', '');
                scheduleSmoothClose(target);
            });
        } else {

        }

        mapInstance.geoObjects.add(placemark);
        loadedHotels.set(hotelKey(hotel.url), {
            placemark: placemark,
            isSelected: !!isSelected,
            type: typeLabel,
            priceValue: (typeof hotel.priceValue === 'number' && !isNaN(hotel.priceValue)) ? hotel.priceValue : null,
            offerInfo: hotel.offerInfo || '',
            amenityLabels: hotel.amenityLabels || [],
            rating: hotel.rating || '',
            stars: hotel.stars || ''
        });

        return placemark;
    }

    function pruneOutOfView(bounds) {
        var minLat = bounds[0][0], minLng = bounds[0][1];
        var maxLat = bounds[1][0], maxLng = bounds[1][1];

        loadedHotels.forEach(function (entry, key) {
            if (entry.isSelected) return;

            var coords = entry.placemark.geometry.getCoordinates();
            var lat = coords[0], lng = coords[1];
            var isInside = lat >= minLat && lat <= maxLat && lng >= minLng && lng <= maxLng;

            if (!isInside) {
                mapInstance.geoObjects.remove(entry.placemark);
                loadedHotels.delete(key);
            }
        });
    }

    // Локальный фид лендинга. Их два: 'bigdata' (bigdata.dbo.Hotels) и 'ostrovok'
    // (bigdata.dbo.PartnerFeed, страны, которые ведём через Островок). Оба обслуживает
    // MapMove.ashx по bbox, geoId/cityName для них не нужны.
    function isLocalFeed() {
        if (!window.temp) return false;
        return temp.dataSource === 'bigdata' || temp.dataSource === 'ostrovok';
    }

    function canQueryMapMove() {
        if (isLocalFeed()) return true;
        return !!(window.temp && (temp.geoId || temp.cityName));
    }

    function buildFilterRequestParams() {
        var nights = getSearchNights();
        var params = {};

        if (currentTypeFilter) params.accomm_type = currentTypeFilter;
        if (currentPriceMin !== null) params.price_min = currentPriceMin * nights;
        if (currentPriceMax !== null) params.price_max = currentPriceMax * nights;
        if (currentAmenityFilters.size > 0) params.flags = Array.from(currentAmenityFilters);
        if (currentStarsFilter.size > 0) params.stars = Array.from(currentStarsFilter);

        return params;
    }

    function fetchHotelsForBounds(bounds, center, extraParams) {
        var bboxStr = '[[' + bounds[0][0] + ',' + bounds[0][1] + '],[' + bounds[1][0] + ',' + bounds[1][1] + ']]';

        var payload = {
            partner: 'yandex',

            data_source: (window.temp && temp.dataSource) || 'yandex',
            /* Код страны фида Островка — чтобы запрос к нему не просматривал фид по всем
               странам ради bbox внутри одной (см. SearchOstrovokHotelsInBounds). */
            country_code: (window.temp && temp.countryCode) || '',
            /* Валюта выдачи — уезжает в ссылки балунов: они ведут на того же партнёра, что и
               карточки, и валюта там должна совпадать. Ей же приводятся к одной валюте цены
               на метках (см. MapMove.ashx). */
            currency: (window.temp && temp.currency) || '',
            /* Апартаменты на метках — только когда тип выбран в фильтре. Правило лендинга,
               и решает его страница, а не карта: на странице живого поиска апартаменты
               показываются наравне с остальными. */
            hide_apartments: (window.temp && temp.hideApartments) ? 1 : 0,
            /* Родная валюта страны фида: метки показываются только с ценой в ней — то же
               правило, что у выдачи. Пусто на странице живого поиска: там фильтра нет. */
            feed_currency: (window.temp && temp.feedCurrency) || '',
            longitude: center[1],
            latitude: center[0],
            bbox: bboxStr,
            utm: '---',
            lat_center: String(center[0]),
            lng_center: String(center[1]),
            sw_lat: bounds[0][0],
            sw_lng: bounds[0][1],
            ne_lat: bounds[1][0],
            ne_lng: bounds[1][1],
            geo_id: window.temp && temp.geoId,
            /* Город ведёт карточки на нашу страницу гостиницы (HotelsDb.UsesOwnHotelPage) —
               значит и метки, догруженные перемещением карты, должны вести туда же, а не к
               партнёру. Решает это страница, а не карта: адрес с сутками подписывается на
               сервере (см. MapMove.ashx). */
            own_hotel_page: (window.temp && temp.ownHotelPage) ? 1 : 0,

            city_name: window.temp && temp.cityName,
            checkin: window.temp && temp.checkIn,
            checkout: window.temp && temp.checkOut,
            adults: window.temp && temp.adults
        };
        if (extraParams) {
            for (var key in extraParams) {
                if (Object.prototype.hasOwnProperty.call(extraParams, key)) payload[key] = extraParams[key];
            }
        }

        return fetch(MAP_MOVE_URL, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        })
            .then(function (r) { return r.text(); })
            .then(function (text) {
                if (!text) return [];
                try {
                    var data = JSON.parse(text);
                    return (data && data.geo) ? data.geo : [];
                } catch (e) { return []; }
            })
            .catch(function () { return []; });
    }

    function geoItemToHotel(item) {
        return {
            coords: [item.lat, item.lng],
            name: item.name_,
            priceValue: parseFloat(item.price),

            price: formatMapPrice(item.price, item.curr),
            url: item.url_,
            img: item.images_,
            /* images_all — все фото отеля для галереи в балуне (см. MapMove.ashx). У старых
               ответов поля нет, поэтому откатываемся на одно фото. */
            images: (item.images_all && item.images_all.length) ? item.images_all
                : (item.images_ ? [item.images_] : []),
            galleryId: item.hotel_id || '',
            type: item.type_hotel,
            dest: item.dest_,

            stars: (item.stars > 0) ? new Array(Math.min(item.stars, 5) + 1).join('★') : '',

            rating: item.guest_review ? String(item.guest_review).replace('.', ',') : ''

        };
    }

    function loadHotelsForCurrentView() {
        if (!canQueryMapMove()) return;

        var bounds = mapInstance.getBounds();
        var center = mapInstance.getCenter();

        pruneOutOfView(bounds);

        showLoadingIndicator();

        fetchHotelsForBounds(bounds, center, buildFilterRequestParams()).then(function (geoList) {
            geoList.forEach(function (item) {
                if (!item.price) return;
                addHotelPlacemark(geoItemToHotel(item), false);
            });

            if (!currentTypeFilter && currentAmenityFilters.size === 0) revealFilterOptionsFromLoaded();
            renderSplitList();
        }).then(hideLoadingIndicator, hideLoadingIndicator);
    }

    function attachBoundsWatcher() {
        if (boundsWatchAttached) return;
        boundsWatchAttached = true;
        mapInstance.events.add('actionend', function () {

            if (skipNextBoundsReload) {
                skipNextBoundsReload = false;
                return;
            }
            clearTimeout(moveTimer);
            moveTimer = setTimeout(loadHotelsForCurrentView, 500);
        });
    }

    function buildFilterPanel() {
        var panel = splitFilterBarEl;

        var typeTitle = document.createElement('div');
        typeTitle.className = 'map-filter-title';
        typeTitle.textContent = 'Тип жилья';
        panel.appendChild(typeTitle);

        filterButtons = {};

        var allBtn = document.createElement('button');
        allBtn.type = 'button';
        allBtn.className = 'map-filter-item active';
        allBtn.textContent = 'Все';
        allBtn.addEventListener('click', function () { applyTypeFilter(null); });
        panel.appendChild(allBtn);
        filterButtons.__all__ = allBtn;

        typeFilterListEl = document.createElement('div');
        panel.appendChild(typeFilterListEl);
        buildTypeFilterButtons();

        var priceTitle = document.createElement('div');
        priceTitle.className = 'map-filter-title';
        priceTitle.textContent = 'Цена за ночь';
        panel.appendChild(priceTitle);

        var priceDisplay = document.createElement('div');
        priceDisplay.className = 'price-range-display';
        mapPriceFromEl = document.createElement('div');
        mapPriceFromEl.className = 'price-box';
        mapPriceToEl = document.createElement('div');
        mapPriceToEl.className = 'price-box';
        priceDisplay.appendChild(mapPriceFromEl);
        priceDisplay.appendChild(mapPriceToEl);
        panel.appendChild(priceDisplay);

        var priceTrack = document.createElement('div');
        priceTrack.className = 'price-slider-track';

        mapPriceFillEl = document.createElement('div');
        mapPriceFillEl.className = 'price-slider-fill';

        priceMinInput = document.createElement('input');
        priceMinInput.type = 'range';
        priceMinInput.className = 'price-range-input';
        priceMinInput.min = String(MAP_PRICE_MIN);
        priceMinInput.max = String(MAP_PRICE_MAX);
        priceMinInput.step = String(MAP_PRICE_STEP);
        priceMinInput.value = String(MAP_PRICE_MIN);

        priceMaxInput = document.createElement('input');
        priceMaxInput.type = 'range';
        priceMaxInput.className = 'price-range-input';
        priceMaxInput.min = String(MAP_PRICE_MIN);
        priceMaxInput.max = String(MAP_PRICE_MAX);
        priceMaxInput.step = String(MAP_PRICE_STEP);
        priceMaxInput.value = String(MAP_PRICE_MAX);

        var priceDebounceTimer = null;
        var onPriceInput = function (e) {
            updateMapPriceSliderVisuals(e.target);
            clearTimeout(priceDebounceTimer);
            priceDebounceTimer = setTimeout(refreshMapForFilters, 500);
        };
        priceMinInput.addEventListener('input', onPriceInput);
        priceMaxInput.addEventListener('input', onPriceInput);

        priceTrack.appendChild(mapPriceFillEl);
        priceTrack.appendChild(priceMinInput);
        priceTrack.appendChild(priceMaxInput);
        panel.appendChild(priceTrack);

        updateMapPriceSliderVisuals(null);

        /* Звёздность обязана быть на карте: фильтр приезжает сюда из адреса страницы
           (readPageFilterState) и уходит в каждый запрос. Пока блока не было, выбранные на
           списке звёзды продолжали резать выдачу, но их не было видно — выбор типа жилья на
           карте давал пустую карту без объяснений. */
        var starsTitle = document.createElement('div');
        starsTitle.className = 'map-filter-title';
        starsTitle.textContent = 'Звёздность';
        panel.appendChild(starsTitle);

        starsFilterListEl = document.createElement('div');
        starsFilterListEl.className = 'map-filter-amenity-list';
        panel.appendChild(starsFilterListEl);
        buildStarsFilterCheckboxes();

        var amenityTitle = document.createElement('div');
        amenityTitle.className = 'map-filter-title';
        amenityTitle.textContent = 'Удобства';
        panel.appendChild(amenityTitle);

        amenityFilterListEl = document.createElement('div');
        amenityFilterListEl.className = 'map-filter-amenity-list';
        panel.appendChild(amenityFilterListEl);
        buildAmenityFilterCheckboxes();

        var resetBtn = document.createElement('button');
        resetBtn.type = 'button';
        resetBtn.className = 'map-filter-reset';
        resetBtn.textContent = 'Сбросить фильтры';
        resetBtn.addEventListener('click', clearAllMapFilters);
        panel.appendChild(resetBtn);
    }

    /* Снять все фильтры карты сразу — включая унаследованные из адреса страницы. Отдельная
       кнопка нужна потому, что по одному их снимать долго, а часть (цена, звёзды) могла
       приехать с выдачи, а не быть выбранной здесь. */
    function clearAllMapFilters() {
        resetTypeFilterSelection();
        resetStarsFilterSelection();
        currentAmenityFilters = new Set();
        currentPriceMin = null;
        currentPriceMax = null;
        if (priceMinInput && priceMaxInput) {
            priceMinInput.value = String(MAP_PRICE_MIN);
            priceMaxInput.value = String(MAP_PRICE_MAX);
            updateMapPriceSliderVisuals(null);
        }
        if (amenityCheckboxItems) {
            Object.keys(amenityCheckboxItems).forEach(function (key) {
                var checkbox = amenityCheckboxItems[key].querySelector('input[type=checkbox]');
                if (checkbox) checkbox.checked = false;
            });
        }

        refreshMapForFilters();
    }

    function sortedOptionKeys(options) {
        return Object.keys(options).sort(function (a, b) {
            return options[a].localeCompare(options[b], 'ru');
        });
    }

    // На лендинге (dataSource = bigdata) accommTypeOptions — не общий справочник типов, а
    // ровно те типы, что нашлись в выдаче (BigDataAccommTypeOptionsJson от AvailableTypes,
    // тот же список со счётчиками стоит в сайдбаре). Прятать их и раскрывать по мере того,
    // как в видимую область карты попадут отели, незачем — так часть категорий никогда не
    // показывалась: их не было среди загруженных пинов, либо раскрытие вообще пропускалось,
    // потому что уже стоял какой-то фильтр (см. revealFilterOptionsFromLoaded и resetFilterUI).
    // На Search_yandex.aspx список приходит из полного справочника API Яндекса, где типов
    // заметно больше, чем реально встречается — там раскрытие по факту остаётся.
    function isBigDataSource() {
        // Список типов размещения на лендинге — только реально встречающиеся, независимо от
        // того, из какого из двух локальных фидов пришла выдача (см. isLocalFeed).
        return isLocalFeed();
    }

    function buildTypeFilterButtons() {
        var options = (window.temp && temp.accommTypeOptions) || {};
        sortedOptionKeys(options).forEach(function (key) {
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.hidden = !isBigDataSource();
            btn.className = 'map-filter-item';
            btn.textContent = options[key];
            btn.addEventListener('click', function () { applyTypeFilter(key); });
            typeFilterListEl.appendChild(btn);
            filterButtons[key] = btn;
        });
    }

    function buildAmenityFilterCheckboxes() {
        var options = (window.temp && temp.flagOptions) || {};
        var keys = sortedOptionKeys(options);

        amenityCheckboxItems = {};

        if (keys.length === 0) {
            var empty = document.createElement('div');
            empty.className = 'map-filter-amenity-empty';
            empty.textContent = 'Нет данных об удобствах.';
            amenityFilterListEl.appendChild(empty);
            return;
        }

        keys.forEach(function (key) {
            var item = document.createElement('label');
            item.className = 'map-filter-amenity-item';
            item.hidden = true;

            var checkbox = document.createElement('input');
            checkbox.type = 'checkbox';
            checkbox.addEventListener('change', function () {
                if (checkbox.checked) {
                    currentAmenityFilters.add(key);
                } else {
                    currentAmenityFilters.delete(key);
                }
                refreshMapForFilters();
            });

            var text = document.createElement('span');
            text.textContent = options[key];

            item.appendChild(checkbox);
            item.appendChild(text);
            amenityFilterListEl.appendChild(item);
            amenityCheckboxItems[key] = item;
        });
    }

    function buildStarsFilterCheckboxes() {
        starsCheckboxItems = {};

        MAP_STARS_OPTIONS.forEach(function (option) {
            var value = option[0];

            var item = document.createElement('label');
            item.className = 'map-filter-amenity-item';

            var checkbox = document.createElement('input');
            checkbox.type = 'checkbox';
            checkbox.addEventListener('change', function () {
                if (checkbox.checked) {
                    currentStarsFilter.add(value);
                    /* Звёзды и тип жилья на карте работают как переключатель: вместе они
                       почти всегда дают пустую карту (звёзды есть у отелей, а у квартир и
                       хостелов их нет), и человек не понимает, что именно отрезало выдачу.
                       Поэтому выбор звёзд снимает выбранный тип — и наоборот. */
                    resetTypeFilterSelection();
                } else {
                    currentStarsFilter.delete(value);
                }
                refreshMapForFilters();
            });

            var text = document.createElement('span');
            text.textContent = option[1];

            item.appendChild(checkbox);
            item.appendChild(text);
            starsFilterListEl.appendChild(item);
            starsCheckboxItems[value] = item;
        });
    }

    /* Сколько звёзд у загруженной точки: в entry.stars лежит строка «★★★★» (см.
       geoItemToHotel и чтение карточек выдачи), поэтому просто считаем звёзды. */
    function entryStarsValue(entry) {
        var text = (entry && entry.stars) || '';
        return String((text.match(/★/g) || []).length);
    }

    function findKeyByLabel(options, label) {
        for (var key in options) {
            if (Object.prototype.hasOwnProperty.call(options, key) && options[key] === label) return key;
        }
        return null;
    }

    function revealFilterOptionsFromLoaded() {
        var typeOptions = (window.temp && temp.accommTypeOptions) || {};
        var flagOptions = (window.temp && temp.flagOptions) || {};

        loadedHotels.forEach(function (entry) {
            if (entry.type) {
                var typeKey = findKeyByLabel(typeOptions, entry.type);
                if (typeKey && knownTypeKeys.indexOf(typeKey) === -1) {
                    knownTypeKeys.push(typeKey);
                    if (filterButtons[typeKey]) filterButtons[typeKey].hidden = false;
                }
            }
            (entry.amenityLabels || []).forEach(function (label) {
                var amenityKey = findKeyByLabel(flagOptions, label);
                if (amenityKey && knownAmenityKeys.indexOf(amenityKey) === -1) {
                    knownAmenityKeys.push(amenityKey);
                    if (amenityCheckboxItems && amenityCheckboxItems[amenityKey]) {
                        amenityCheckboxItems[amenityKey].hidden = false;
                    }
                }
            });
        });
    }

    /* Снять выбранный тип жилья (состояние + кнопки), не перезагружая карту: вызывающий
       сам решает, когда обновлять выдачу. */
    function resetTypeFilterSelection() {
        currentTypeFilter = null;
        if (!filterButtons) {
            return;
        }
        Object.keys(filterButtons).forEach(function (btnKey) {
            filterButtons[btnKey].classList.toggle('active', btnKey === '__all__');
        });
    }

    /* То же для звёздности. */
    function resetStarsFilterSelection() {
        currentStarsFilter = new Set();
        if (!starsCheckboxItems) {
            return;
        }
        Object.keys(starsCheckboxItems).forEach(function (value) {
            var checkbox = starsCheckboxItems[value].querySelector('input[type=checkbox]');
            if (checkbox) checkbox.checked = false;
        });
    }

    function applyTypeFilter(key) {
        currentTypeFilter = key;

        Object.keys(filterButtons).forEach(function (btnKey) {
            var isActive = (btnKey === '__all__' && key === null) || btnKey === key;
            filterButtons[btnKey].classList.toggle('active', isActive);
        });

        /* Выбрали конкретный тип — звёзды снимаем (см. комментарий у чекбоксов звёзд).
           Кнопка «Все» ничего не выбирает, а снимает фильтр, поэтому её не трогаем. */
        if (key !== null) {
            resetStarsFilterSelection();
        }

        refreshMapForFilters();
    }

    function updateMapPriceSliderVisuals(triggeredInput) {
        var minVal = parseInt(priceMinInput.value, 10);
        var maxVal = parseInt(priceMaxInput.value, 10);

        if (minVal > maxVal) {
            if (triggeredInput === priceMinInput) {
                minVal = maxVal;
                priceMinInput.value = minVal;
            } else {
                maxVal = minVal;
                priceMaxInput.value = maxVal;
            }
        }

        var minPercent = ((minVal - MAP_PRICE_MIN) / (MAP_PRICE_MAX - MAP_PRICE_MIN)) * 100;
        var maxPercent = ((maxVal - MAP_PRICE_MIN) / (MAP_PRICE_MAX - MAP_PRICE_MIN)) * 100;
        mapPriceFillEl.style.left = minPercent + '%';
        mapPriceFillEl.style.right = (100 - maxPercent) + '%';

        mapPriceFromEl.textContent = minVal.toLocaleString('ru-RU') + ' ₽';
        mapPriceToEl.textContent = maxVal >= MAP_PRICE_MAX
            ? (maxVal.toLocaleString('ru-RU') + '+ ₽')
            : (maxVal.toLocaleString('ru-RU') + ' ₽');

        currentPriceMin = minVal > MAP_PRICE_MIN ? minVal : null;
        currentPriceMax = maxVal < MAP_PRICE_MAX ? maxVal : null;
    }

    function clearNonSelectedMarkers() {
        loadedHotels.forEach(function (entry, key) {
            if (entry.isSelected) return;
            mapInstance.geoObjects.remove(entry.placemark);
            loadedHotels.delete(key);
        });
    }

    function refreshMapForFilters() {
        if (!canQueryMapMove() || !mapInstance) {
            applyMapFiltersLocally();
            return;
        }

        var bounds = mapInstance.getBounds();
        var center = mapInstance.getCenter();

        showLoadingIndicator();

        fetchHotelsForBounds(bounds, center, buildFilterRequestParams()).then(function (geoList) {
            clearNonSelectedMarkers();
            geoList.forEach(function (item) {
                if (!item.price) return;
                addHotelPlacemark(geoItemToHotel(item), false);
            });
            renderSplitList();
        }).then(hideLoadingIndicator, hideLoadingIndicator);
    }

    function applyMapFiltersLocally() {
        var nights = getSearchNights();
        var typeLabel = currentTypeFilter ? getAccommTypeLabel(currentTypeFilter) : null;
        var amenityLabels = [];
        currentAmenityFilters.forEach(function (key) {
            var options = window.temp && temp.flagOptions;
            amenityLabels.push((options && options[key]) || key);
        });

        loadedHotels.forEach(function (entry) {
            if (entry.isSelected) {
                entry.placemark.options.set('visible', true);
                return;
            }

            var matches = true;

            var pricePerNight = entry.priceValue === null ? null : entry.priceValue / nights;

            if (typeLabel && entry.type !== typeLabel) {
                matches = false;
            }
            if (matches && currentPriceMin !== null &&
                (pricePerNight === null || pricePerNight < currentPriceMin)) {
                matches = false;
            }
            if (matches && currentPriceMax !== null &&
                (pricePerNight === null || pricePerNight > currentPriceMax)) {
                matches = false;
            }
            if (matches && amenityLabels.length > 0) {
                amenityLabels.forEach(function (label) {
                    if (entry.amenityLabels.indexOf(label) === -1) matches = false;
                });
            }
            /* Тот же фильтр, что уходит на сервер: без этого на картах, которые сервер не
               опрашивает (нет geoId/города), звёздность молча не работала бы. */
            if (matches && currentStarsFilter.size > 0 && !currentStarsFilter.has(entryStarsValue(entry))) {
                matches = false;
            }

            entry.placemark.options.set('visible', matches);
        });

        renderSplitList();
    }

    function readPageFilterState() {
        var params = new URLSearchParams(window.location.search);
        var flagOptions = (window.temp && temp.flagOptions) || {};

        var ytypeValues = params.getAll('ytype').filter(Boolean);
        var typeKey = ytypeValues.length === 1 ? ytypeValues[0] : null;

        var amenityKeys = new Set(params.getAll('amenities').filter(Boolean));
        Object.keys(flagOptions).forEach(function (key) {
            if (params.get(key) === '1') amenityKeys.add(key);
        });

        var starsKeys = new Set(params.getAll('stars').filter(Boolean));

        var priceMinRaw = parseFloat(params.get('pricemin'));
        var priceMaxRaw = parseFloat(params.get('pricemax'));

        return {
            typeKey: typeKey,
            amenityKeys: amenityKeys,
            starsKeys: starsKeys,
            priceMin: (!isNaN(priceMinRaw) && priceMinRaw > MAP_PRICE_MIN) ? priceMinRaw : null,
            priceMax: (!isNaN(priceMaxRaw) && priceMaxRaw < MAP_PRICE_MAX) ? priceMaxRaw : null
        };
    }

    function resetFilterUI() {
        var inherited = readPageFilterState();

        currentTypeFilter = inherited.typeKey;
        currentPriceMin = inherited.priceMin;
        currentPriceMax = inherited.priceMax;
        currentAmenityFilters = inherited.amenityKeys;
        currentStarsFilter = inherited.starsKeys;

        knownTypeKeys = currentTypeFilter ? [currentTypeFilter] : [];
        knownAmenityKeys = Array.from(currentAmenityFilters);

        if (filterButtons) {
            Object.keys(filterButtons).forEach(function (key) {
                var isActive = (key === '__all__' && !currentTypeFilter) || key === currentTypeFilter;
                filterButtons[key].classList.toggle('active', isActive);
                // На лендинге держим весь список видимым (см. buildTypeFilterButtons).
                // Иначе при переходе на карту с уже выбранным типом оставалась одна кнопка —
                // выбранная, и переключиться на другую категорию было нечем.
                if (key !== '__all__') {
                    filterButtons[key].hidden = isBigDataSource() ? false : (key !== currentTypeFilter);
                }
            });
        }
        if (priceMinInput && priceMaxInput) {
            priceMinInput.value = String(currentPriceMin !== null ? currentPriceMin : MAP_PRICE_MIN);
            priceMaxInput.value = String(currentPriceMax !== null ? currentPriceMax : MAP_PRICE_MAX);
            updateMapPriceSliderVisuals(null);
        }
        if (amenityCheckboxItems) {
            Object.keys(amenityCheckboxItems).forEach(function (key) {
                var item = amenityCheckboxItems[key];
                var active = currentAmenityFilters.has(key);
                item.hidden = !active;
                var checkbox = item.querySelector('input[type=checkbox]');
                if (checkbox) checkbox.checked = active;
            });
        }
        /* Звёзды, в отличие от удобств, не прячем: список короткий, и главное — видеть
           унаследованный из адреса выбор, чтобы его можно было снять. */
        if (starsCheckboxItems) {
            Object.keys(starsCheckboxItems).forEach(function (value) {
                var checkbox = starsCheckboxItems[value].querySelector('input[type=checkbox]');
                if (checkbox) checkbox.checked = currentStarsFilter.has(value);
            });
        }

        if (splitSidebarListEl) splitSidebarListEl.classList.remove('collapsed');
        if (splitCollapseBtnEl) {
            splitCollapseBtnEl.classList.remove('rotated');
            splitCollapseBtnEl.setAttribute('aria-label', 'Скрыть список отелей');
        }
    }

    function addWalkingRoute(fromCoords, toCoords) {
        if (!ymaps.multiRouter) return null;

        var multiRoute = new ymaps.multiRouter.MultiRoute({
            referencePoints: [fromCoords, toCoords],
            params: { routingMode: 'pedestrian' }
        }, {
            boundsAutoApply: false,
            wayPointVisible: false,
            viaPointVisible: false,
            pinIconFillColor: '#BFEFFF',
            viaPointIconFillColor: '#FFD39B',
            routeActiveMarkerVisible: false,
            routeStrokeWidth: 3,
            routeActiveStrokeWidth: 5,
            routeStrokeColor: '000088',
            routeActiveStrokeColor: '#FF4500',
            routeOpenBalloonOnClick: false
        });

        mapInstance.geoObjects.add(multiRoute);
        return multiRoute;
    }

    function addLocationLandmark() {
        if (!window.temp || !temp.latitude || !temp.longitude) return;

        var landmark = new ymaps.Placemark(
            [parseFloat(temp.latitude), parseFloat(temp.longitude)],
            {
                /* Название места целиком, а не первые девять букв: метка стоит на объекте,
                   про который вся страница, и "Галерея P…" вместо "Галерея Pop/off/art"
                   не говорит ни о чём. Обрезка осталась только как предохранитель от
                   действительно длинных названий из справочника — иначе растягивающаяся
                   метка (redStretchyIcon) уедет за край карты на телефоне. Полное название
                   в любом случае остаётся в подсказке (hintContent). */
                iconContent: (function () {
                    var loc = (temp.location || '').trim();
                    return loc.length > 40 ? loc.substring(0, 40) + '…' : loc;
                })(),
                hintContent: temp.location || ''
            },
            {
                preset: 'islands#redStretchyIcon',
                draggable: false,
                zIndex: 2000
            }
        );
        mapInstance.geoObjects.add(landmark);
    }

    /* Рамка улицы на карте — прямоугольник по boundingbox из street.json_response
       (window.temp.streetBounds = [юг, север, запад, восток], порядок самого геокодера;
       собирает StreetBoundsJsonPart в Landing.aspx.vb). Поля нет — на лендинге города,
       вокзала, метро и у улиц без boundingbox — тогда ничего не рисуем.

       Заливка почти прозрачная, а обводка пунктиром: рамка должна подсказывать границы
       улицы, а не спорить с метками гостиниц. Прямоугольник добавляется в geoObjects, то
       есть попадает в getBounds() — при открытии карты без выбранной гостиницы она сама
       встаёт так, чтобы вся улица была видна. */
    function addStreetBounds() {
        if (!window.temp || !temp.streetBounds) return;

        var box = temp.streetBounds;
        if (!box || box.length !== 4) return;

        var south = parseFloat(box[0]), north = parseFloat(box[1]);
        var west = parseFloat(box[2]), east = parseFloat(box[3]);
        if (!isFinite(south) || !isFinite(north) || !isFinite(west) || !isFinite(east)) return;

        var rectangle = new ymaps.Rectangle(
            [[Math.min(south, north), Math.min(west, east)],
             [Math.max(south, north), Math.max(west, east)]],
            { hintContent: (window.temp && temp.location) || '' },
            {
                fillColor: '#0071c233',
                strokeColor: '#0071c2',
                strokeWidth: 2,
                strokeStyle: 'shortdash',
                zIndex: 1,
                interactivityModel: 'default#transparent'
            }
        );

        mapInstance.geoObjects.add(rectangle);
    }

    function distanceSq(a, b) {
        var dLat = a[0] - b[0], dLng = a[1] - b[1];
        return dLat * dLat + dLng * dLng;
    }

    var INITIAL_MARKERS_LIMIT = 10;

    function reboundToLandmark(hotelCoords) {
        if (!mapInstance || !window.temp || !temp.latitude || !temp.longitude) return;

        var lat2 = parseFloat(temp.latitude), lng2 = parseFloat(temp.longitude);
        var minLat = Math.min(hotelCoords[0], lat2), maxLat = Math.max(hotelCoords[0], lat2);
        var minLng = Math.min(hotelCoords[1], lng2), maxLng = Math.max(hotelCoords[1], lng2);

        mapInstance.setBounds([[minLat, minLng], [maxLat, maxLng]], { checkZoomRange: false, zoomMargin: 60 });
    }

    var pendingMapOpen = null;

    // Карта открыта из карточки гостиницы? Тогда запись в истории уже занята панелью, и
    // второй pushState приводил к тому, что закрытие карты отматывало историю на запись
    // панели — панель закрывалась вместе с картой.
    function drawerIsOpen() {
        return !!(window.__hotelDrawerOpen ||
                  document.documentElement.classList.contains('h24-drawer-open'));
    }

    function pushMapHistoryState() {
        if (drawerIsOpen()) { return; }

        try {
            history.pushState({ hotelMapOpen: true }, '', location.href);
        } catch (e) {

        }
    }

    function closeMapNow() {
        window.__hotelMapOverlayOpen = false;
        document.body.style.overflow = '';
        if (mobileFilterModalOpen) closeMobileFilters();
        if (splitOverlayOpen) closeSplitOverlay();
    }

    function requestCloseMap() {
        // Из карточки гостиницы карту закрываем напрямую: history.back() отмотал бы запись
        // панели, и она закрылась бы вместе с картой.
        if (!drawerIsOpen() && history.state && history.state.hotelMapOpen) {
            history.back();
        } else {
            closeMapNow();
        }
    }

    window.addEventListener('popstate', function (e) {
        if (e.state && e.state.hotelMapOpen) {

            if (pendingMapOpen) {
                showHotelsOnMap(pendingMapOpen.hotels, pendingMapOpen.selected, true);
            }
        } else {

            closeMapNow();
        }
    });

    /* Обзорный масштаб для карты города: весь город целиком и ближайшие пригороды.
       Тот же порядок, что у радиуса поиска на лендинге города (20 км). */
    var CITY_OVERVIEW_ZOOM = 11;
    var cityOverview = false;

    function showHotelsOnMap(hotels, selected, fromHistory) {
        pendingMapOpen = { hotels: hotels, selected: selected };
        if (!fromHistory) pushMapHistoryState();

        loadedHotels = new Map();

        var referenceCoords = selected
            ? selected.coords
            : [parseFloat(window.temp && temp.latitude), parseFloat(window.temp && temp.longitude)];

        var others = hotels.filter(function (h) { return h !== selected; });
        others.sort(function (a, b) {
            return distanceSq(referenceCoords, a.coords) - distanceSq(referenceCoords, b.coords);
        });
        var initialHotels = selected
            ? [selected].concat(others.slice(0, INITIAL_MARKERS_LIMIT - 1))
            : others.slice(0, INITIAL_MARKERS_LIMIT);

        if (!mapInstance) {
            mapInstance = new ymaps.Map(mapContainer, {
                center: referenceCoords,
                zoom: cityOverview ? CITY_OVERVIEW_ZOOM : 16,
                controls: ['zoomControl']
            });

            // 01.01.2027: колесо мыши прокручивали одним движением — карта прыгала
            // сразу на несколько уровней. ScrollZoom по умолчанию копит до 5 уровней
            // за одно непрерывное вращение. Ограничиваем шаг одним уровнем и чуть
            // замедляем анимацию; кнопки +/− и pinch не трогаем.
            var scrollZoomBehavior = mapInstance.behaviors.get('scrollZoom');
            if (scrollZoomBehavior && scrollZoomBehavior.options) {
                scrollZoomBehavior.options.set({ maximumDelta: 1, speed: 3 });
            }

            mapInstance.events.add('click', function () {
                if (openBalloonPlacemark) openBalloonPlacemark.balloon.close();
            });

            ensureSplitOverlay();
            buildFilterPanel();
        } else {
            mapInstance.geoObjects.removeAll();
        }

        resetFilterUI();

        var selectedPlacemark = null;
        initialHotels.forEach(function (hotel) {
            var pm = addHotelPlacemark(hotel, hotel === selected);
            if (hotel === selected) selectedPlacemark = pm;
        });
        revealFilterOptionsFromLoaded();

        addLocationLandmark();
        addStreetBounds();

        if (selected && window.temp && temp.latitude && temp.longitude) {
            addWalkingRoute(selected.coords, [parseFloat(temp.latitude), parseFloat(temp.longitude)]);
        }

        document.body.style.overflow = 'hidden';

        window.__hotelMapOverlayOpen = true;

        openSplitOverlay();

        if (selected) {
            reboundToLandmark(selected.coords);
        } else if (cityOverview) {
            /* Карта города: меток на старте нет вовсе, подгонять границы не по чему:
               getBounds() вернул бы точку метки города и увёл карту на максимальный масштаб.
               Ставим обзорный вид по центру города — метки приедут следом. */
            mapInstance.setCenter(referenceCoords, CITY_OVERVIEW_ZOOM);
        } else {
            mapInstance.setBounds(mapInstance.geoObjects.getBounds(), { checkZoomRange: false, zoomMargin: 40 });
        }

        setTimeout(function () {
            if (selectedPlacemark) selectedPlacemark.balloon.open();

            skipNextBoundsReload = true;
            attachBoundsWatcher();
            renderSplitList();
        }, 200);
    }

    var pinSvg = '<svg viewBox="0 0 24 24"><path d="M12 2C7.6 2 4 5.6 4 10c0 5.4 7 11.6 7.3 11.9.2.1.5.1.7 0C12.3 21.6 20 15.4 20 10c0-4.4-3.6-8-8-8zm0 11a3 3 0 110-6 3 3 0 010 6z"/></svg>';

    function enhanceCard(card) {
        if (card.dataset.mapEnhanced) return;
        card.dataset.mapEnhanced = '1';

        var coordsNode = card.querySelector('.badge-way [data-lat][data-lng]');
        if (!coordsNode) return;

        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'map-pin-btn';
        btn.setAttribute('aria-label', 'Показать на карте');
        btn.innerHTML = pinSvg + '<span>На карте</span>';

        btn.addEventListener('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            if (wasMapJustClosed()) return;
            ensureYmapsLoaded().then(function () {
                var hotels = getAllHotels();
                var cardHref = cardUrl(card);
                var selected = hotels.find(function (h) { return h.url === cardHref; }) || hotels[0];
                showHotelsOnMap(hotels, selected);
            });
        });

        // Кнопку ставим в строку с адресом: "где это" и "показать это на карте" —
        // об одном и том же, а расстояние остаётся отдельной строкой и получает всю
        // ширину карточки (длинные названия улиц иначе обрезались слишком рано).
        //
        // Адрес — блочный элемент, поэтому оборачиваем его вместе с кнопкой в общую
        // флекс-строку: адрес тянется и обрезается многоточием, кнопка не сжимается.
        var addressNode = card.querySelector('.hotel-city');
        var typeRow = card.querySelector('.hotel-type-row');
        // Родителя запоминаем ДО переноса адреса: после appendChild адрес уже внутри нашей
        // строки, и обращение к его parentNode дало бы её же — вставка строки в саму себя
        // падала бы с HierarchyRequestError (на этом уже обожглись).
        var addressParent = addressNode ? addressNode.parentNode : null;

        if (addressNode && addressParent) {
            var addressRow = document.createElement('div');
            addressRow.className = 'map-pin-row';

            // Владелец попросил держать адрес с кнопкой В ОДНОЙ СТРОКЕ с типом и звёздами,
            // слева от них: отдельной строкой они отнимали высоту у каждой карточки.
            // Поэтому кладём строку внутрь .hotel-type-row первым элементом — она уже
            // display:flex, и адрес с кнопкой встают слева от типа.
            //
            // Если строки типа нет (другая разметка карточки), остаётся прежнее место —
            // отдельной строкой там, где был адрес.
            if (typeRow && typeRow.parentNode === addressParent) {
                typeRow.insertBefore(addressRow, typeRow.firstChild);
            } else {
                addressParent.insertBefore(addressRow, addressNode);
            }

            addressRow.appendChild(addressNode);
            addressRow.appendChild(btn);
            return;
        }

        // Дальше — запасные пути на случай карточки без адреса: строка расстояния,
        // строка типа и звёзд, а если нет и их — своя строка вокруг .badge-way. Сам
        // .badge-way никуда не переносим, он нужен только как источник data-lat/data-lng
        // и текста dest.
        var distanceRow = card.querySelector('.hotel-distance-row');
        if (distanceRow) {
            distanceRow.appendChild(btn);
            return;
        }

        var typeRow = card.querySelector('.hotel-type-row');
        if (typeRow) {
            typeRow.appendChild(btn);
            return;
        }

        var badgeWayNode = card.querySelector('.badge-way');
        if (badgeWayNode) {
            var row = document.createElement('div');
            row.className = 'map-pin-row';
            badgeWayNode.parentNode.insertBefore(row, badgeWayNode);
            row.appendChild(badgeWayNode);
            row.appendChild(btn);
        } else {

            card.appendChild(btn);
        }
    }

    /* Карта для страницы без карточек выдачи — каталога города (/{city}/{id}/museums и
       прочих). Собирать с такой страницы нечего, поэтому карта открывается по городу из
       window.temp (#mapTempData: центр, название, сутки, источник данных), а метки догружаются
       тем же запросом по видимой части (MapMove.ashx), что и при перемещении карты. */
    function showCityHotelsOnMap() {
        cityOverview = true;
        try {
            showHotelsOnMap([], null);
        } finally {
            cityOverview = false;
        }
        loadHotelsForCurrentView();
    }

    /* Кнопка «Показать на карте»: есть карточки — показываем их, нет ни одной — карта
       города. Второе случается на каталогах и, заодно, на пустой выдаче — там такая карта
       полезнее пустой. Без координат в window.temp показывать нечего — остаётся прежнее поведение. */
    function openMapFromButton() {
        var hotels = getAllHotels();
        if (hotels.length === 0 && window.temp && temp.latitude && temp.longitude) {
            showCityHotelsOnMap();
            return;
        }
        showHotelsOnMap(hotels, null);
    }

    function enhanceShowMapButton() {
        var btn = document.getElementById('showmap');
        if (!btn || btn.dataset.mapEnhanced) return;
        btn.dataset.mapEnhanced = '1';

        btn.addEventListener('click', function (e) {
            e.preventDefault();
            if (wasMapJustClosed()) return;
            ensureYmapsLoaded().then(openMapFromButton);
        });
    }

    function enhanceAll() {
        document.querySelectorAll('.h-card').forEach(enhanceCard);
        enhanceShowMapButton();
    }

    /* Открыть карту снаружи — для страниц без карточек выдачи.

       Нужно странице гостиницы (/hotel/{id}): карточек .h-card там нет и собирать с них
       нечего, а карта нужна та же самая — со списком сбоку, фильтрами и догрузкой соседей
       при перемещении (см. hotel-booking.js, там гостиница приходит готовым объектом от
       сервера, MapHotelJson). Отдаём одну функцию, а не внутренности: ymaps она дожидается
       сама, как и кнопки выдачи.

       hotels — массив в том же виде, что собирает getAllHotels; selected — тот из них, на
       котором карта откроется (можно null); loadVisible — сразу запросить гостиницы в
       видимой части карты, не дожидаясь, пока её подвинут. Выдаче это не нужно (метки у
       неё уже есть, свои), а странице гостиницы нужно: метка там одна, и без этого карта
       открывалась бы с пустым списком сбоку. */
    window.openHotelsMap = function (hotels, selected, loadVisible) {
        // Та же защёлка, что у кнопок выдачи: на телефоне закрытие карты даёт «призрачный»
        // клик по тому, что оказалось под ней, и карта открывалась бы снова.
        if (wasMapJustClosed()) return Promise.resolve();

        return ensureYmapsLoaded().then(function () {
            showHotelsOnMap(hotels || [], selected || null);

            // Границы карты к этому моменту уже окончательные: без точки отсчёта в
            // window.temp (а у страницы гостиницы её нет) showHotelsOnMap оставляет центр
            // и масштаб, с которыми карта создана, и ничего не досчитывает позже.
            if (loadVisible) loadHotelsForCurrentView();
        });
    };

    enhanceAll();
    new MutationObserver(enhanceAll).observe(document.body, { childList: true, subtree: true });

    var showMapStaticBtn = document.getElementById('showmap_static');
    if (showMapStaticBtn) {

        var freshShowMapStaticBtn = showMapStaticBtn.cloneNode(true);
        showMapStaticBtn.parentNode.replaceChild(freshShowMapStaticBtn, showMapStaticBtn);

        freshShowMapStaticBtn.addEventListener('click', function (e) {
            e.preventDefault();
            if (wasMapJustClosed()) return;
            ensureYmapsLoaded().then(openMapFromButton);
        });
    }
})();
