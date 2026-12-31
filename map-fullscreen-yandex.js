
(function () {
    'use strict';

    var YMAPS_SRC = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';
    var MAP_MOVE_URL = 'https://www.hotel24.ru/map_move.aspx';

    var MAP_MOVE_MAX_RETRIES = 3;

    var isTouchDevice = ('ontouchstart' in window) || (navigator.maxTouchPoints > 0);

    var styleTag = document.createElement('style');
    styleTag.textContent =

        '.map-pin-btn{height:32px;padding:0 12px 0 10px;flex:none;' +
        'border:1px solid #dfe3e8;border-radius:20px;background:#fff;' +
        'display:flex;align-items:center;gap:6px;cursor:pointer;white-space:nowrap;' +
        'font-family:"Open Sans",sans-serif;font-size:12px;font-weight:600;color:#0071c2;}' +
        '.map-pin-btn:hover{background:#f0f7ff;border-color:#0071c2;}' +
        '.map-pin-btn svg{width:14px;height:14px;flex:none;fill:#0071c2;}' +

        '.map-pin-row{display:flex;align-items:center;justify-content:space-between;' +
        'gap:8px;width:100%;}' +

        '@media screen and (max-width:360px){' +
        '.map-pin-btn{width:32px;padding:0;border-radius:50%;justify-content:center;}' +
        '.map-pin-btn span{display:none;}' +
        '}' +
        '#card-map-fullscreen{position:fixed;top:-9999px;left:-9999px;width:100vw;height:100vh;z-index:99999;background:#fff;}' +

        '#card-map-fullscreen .my_icon{margin-top:-26px !important;margin-left:-32px !important;}' +
        '#card-map-fullscreen .popover-content{width:64px !important;box-sizing:border-box !important;' +
        'padding:3px 4px !important;}' +
        '#card-map-fullscreen .price2{width:100% !important;font-size:12px !important;' +
        'line-height:1.15 !important;white-space:nowrap !important;overflow:hidden !important;' +
        'text-overflow:ellipsis !important;text-align:center !important;margin:0 !important;}' +

        '#card-map-fullscreen .popover-content.map-selected{background-color:#0B8457;' +
        'border-color:#0B8457;color:#fff;}' +
        '#card-map-fullscreen .popover-content.map-selected .price2{color:#fff;}' +
        '#card-map-fullscreen .my_icon.map-selected > .arrow{border-top-color:#0B8457;}' +
        '#card-map-fullscreen .my_icon.map-selected > .arrow:after{border-top-color:#0B8457;}' +

        '.map-balloon-card{display:flex;align-items:stretch;width:280px;max-width:78vw;' +
        'text-decoration:none;color:#222;font-family:"Open Sans",sans-serif;padding:4px;box-sizing:border-box;' +
        'animation:mapBalloonIn .18s ease-out;position:relative;}' +
        '.map-balloon-card:after{content:"";position:absolute;left:50%;bottom:-8px;' +
        'transform:translateX(-50%);width:0;height:0;border-left:8px solid transparent;' +
        'border-right:8px solid transparent;border-top:8px solid #fff;' +
        'filter:drop-shadow(0 2px 1px rgba(0,0,0,.06));}' +
        '.map-balloon-card.closing{opacity:0 !important;transform:translateY(4px) scale(.97);' +
        'transition:opacity .15s ease,transform .15s ease;}' +
        '@keyframes mapBalloonIn{from{opacity:0;transform:translateY(4px) scale(.96);}' +
        'to{opacity:1;transform:translateY(0) scale(1);}}' +
        '.map-balloon-img{width:88px;height:88px;flex:0 0 88px;background-size:cover;' +
        'background-position:center;background-color:#eee;border-radius:8px;}' +
        '.map-balloon-info{padding:0 0 0 10px;display:flex;flex-direction:column;' +
        'justify-content:center;min-width:0;flex:1;}' +
        '.map-balloon-name{font-size:14px;font-weight:600;line-height:1.3;white-space:normal;' +
        'overflow:hidden;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;' +
        'margin-bottom:4px;color:#1A202C;}' +
        '.map-balloon-price{font-size:17px;font-weight:700;color:#0B8457;margin-bottom:6px;white-space:nowrap;}' +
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
        '.map-balloon-card{width:236px;padding:3px;}' +
        '.map-balloon-img{width:68px;height:68px;flex:0 0 68px;}' +
        '.map-balloon-name{font-size:13px;}' +
        '.map-balloon-price{font-size:15px;}' +
        '}' +

        '.map-filter-panel{display:none;position:absolute;top:64px;left:12px;z-index:100000;' +
        'background:#fff;border-radius:10px;box-shadow:0 2px 12px rgba(0,0,0,.18);' +
        'padding:8px;width:172px;font-family:"Open Sans",sans-serif;box-sizing:border-box;}' +
        '@media screen and (min-width:1025px){.map-filter-panel{display:block;}}' +
        '.map-filter-title{font-size:12px;font-weight:700;color:#8C97A7;padding:4px 10px 8px;' +
        'text-transform:uppercase;letter-spacing:.3px;}' +
        '.map-filter-item{display:block;width:100%;text-align:left;padding:8px 10px;border:none;' +
        'background:none;border-radius:8px;cursor:pointer;font-size:14px;color:#222;margin-bottom:2px;}' +
        '.map-filter-item:hover{background:#f0f2f5;}' +
        '.map-filter-item.active{background:#0071c2;color:#fff;}';
    document.head.appendChild(styleTag);

    var mapContainer = document.createElement('div');
    mapContainer.id = 'card-map-fullscreen';
    document.body.appendChild(mapContainer);

    var mapInstance = null;
    var fullscreenControl = null;
    var ymapsLoadPromise = null;
    var markerLayout = null;
    var balloonLayout = null;
    var loadedHotels = null;
    var moveTimer = null;
    var boundsWatchAttached = false;
    var balloonCloseTimer = null;
    var openBalloonPlacemark = null;
    var mapMoveRequestToken = 0;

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

    // Даты, выбранные в панели-карточке. Панель публикует их в window.h24Stay и сообщает
    // событием h24:stay. Без этого на карте висели цены и ссылки за те сутки, с которыми
    // страница открылась, хотя человек уже выбрал другие.
    function stayOf() {
        var stay = window.h24Stay;
        if (!stay || !stay.checkin || !stay.checkout) { return null; }
        return stay;
    }

    // Переписать даты и гостей в адресе: у travel.yandex.ru это checkinDate/checkoutDate,
    // у наших страниц гостиниц — checkin/checkout. Остальные параметры (партнёрская метка,
    // erid) сохраняем как есть.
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

    // Самая низкая цена из ответа партнёра — тем же правилом, что в панели.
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
        var text = String(Math.round(value));
        return text.replace(/\B(?=(\d{3})+(?!\d))/g, ' ') + ' ₽';
    }

    function hotelKey(url) {
        try {
            return new URL(url, window.location.href).pathname;
        } catch (e) {
            return url;
        }
    }

    var TYPE_BADGE_CLASS = {
        'Гостиница': 'badge-hotel',
        'Хостел': 'badge-hostel',
        'Апартаменты': 'badge-apartments'
    };

    var HOTEL_TYPES = ['Гостиница', 'Апартаменты', 'Квартира', 'Хостел', 'Иное жильё'];
    var currentTypeFilter = null;
    var filterButtons = null;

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

    function getAllHotels() {
        var hotels = [];
        document.querySelectorAll('.h-card').forEach(function (card) {
            var coordsNode = card.querySelector('.badge-way [data-lat][data-lng]');
            if (!coordsNode) return;

            var priceText = ((card.getAttribute('data-hotel-price') || ((card.querySelector('.price_deal') || {}).textContent || '')).trim());
            if (!priceText) return;

            hotels.push({
                coords: [
                    parseFloat(coordsNode.getAttribute('data-lat')),
                    parseFloat(coordsNode.getAttribute('data-lng'))
                ],
                name: ((card.getAttribute('data-hotel-name') || ((card.querySelector('.title') || {}).textContent || 'Отель')).trim()),
                price: priceText.replace(/\s+/g, ' '),
                // Адрес — с датами, выбранными в панели (data-map-url у карточки уже собран
                // сервером под даты страницы, поэтому переписываем их здесь).
                url: withStayDates(card.getAttribute('data-map-url') || card.href),
                hotelId: card.getAttribute('data-hotel-id') || '',
                img: card.getAttribute('data-hotel-image') || extractBgImage(card.querySelector('.myimg')),
                type: ((card.getAttribute('data-hotel-type') || ((card.querySelector('.badge') || {}).textContent || '')).trim()),
                dest: ((card.querySelector('.badge-way') || {}).textContent || '').trim()
            });
        });
        return hotels;
    }

    function getMarkerLayout() {
        if (!markerLayout) {
            markerLayout = ymaps.templateLayoutFactory.createClass(
                '<div class="my_icon top $[properties.mclass]">' +
                '<div class="arrow"></div>' +
                '<div class="popover-content $[properties.mclass]">' +
                '<div class="price2">$[properties.price]</div>' +
                '</div>' +
                '</div>'
            );
        }
        return markerLayout;
    }

    function getBalloonLayout() {
        if (!balloonLayout) {
            balloonLayout = ymaps.templateLayoutFactory.createClass(
                '<a href="$[properties.hotelUrl]" class="map-balloon-card" target="_blank" rel="noopener">' +
                '<div class="map-balloon-img" style="background-image:url(&quot;$[properties.img]&quot;);"></div>' +
                '<div class="map-balloon-info">' +
                '<div class="map-balloon-name">$[properties.hotelName]</div>' +
                '<div class="map-balloon-price">$[properties.hotelPrice]</div>' +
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

                        el.addEventListener('click', function () {
                            var partner;
                            if (window.temp && temp.partner === 'yandex') partner = 'travel_yandex';
                            if (window.temp && temp.partner === 'ostrovok') partner = 'ostrovok';
                            if (partner && typeof ym === 'function') ym(9288445, 'reachGoal', partner);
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

    // Цена и ссылка балуна — на выбранные в панели даты. Ссылку меняем сразу (это дёшево),
    // цену спрашиваем у нашего прокси: одно обращение на открытый балун, ответ кэшируется
    // на час, поэтому повторные открытия той же гостиницы бесплатны.
    function refreshBalloonStay(placemark) {
        var stay = stayOf();
        if (!placemark || !stay) { return; }

        var current = placemark.properties.get('hotelUrl');
        var fresh = withStayDates(current);

        if (fresh && fresh !== current) { placemark.properties.set('hotelUrl', fresh); }

        var hotelId = placemark.properties.get('hotelId');
        if (!hotelId) { return; }

        var asked = placemark.properties.get('stayAsked');
        var stamp = stay.checkin + '|' + stay.checkout + '|' + stay.adults;
        if (asked === stamp) { return; }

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

                var text = 'от ' + moneyText(price);
                placemark.properties.set('hotelPrice', text);
                placemark.properties.set('price', text);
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

        var placemark = new ymaps.Placemark(hotel.coords, {
            mclass: isSelected ? 'map-selected' : '',
            price: hotel.price,
            hotelName: hotel.name,
            hotelPrice: hotel.price,
            hotelType: hotel.type || '',
            hotelDest: hotel.dest || '',
            hotelUrl: hotel.url,
            hotelId: hotel.hotelId || '',
            img: hotel.img || '',
            badgeClass: TYPE_BADGE_CLASS[hotel.type] || '',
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
        loadedHotels.set(hotelKey(hotel.url), { placemark: placemark, isSelected: !!isSelected, type: hotel.type || '' });

        if (currentTypeFilter && !isSelected && hotel.type !== currentTypeFilter) {
            placemark.options.set('visible', false);
        }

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

    function buildMapMoveBody(bounds, center) {
        var bboxStr = '[[' + bounds[0][0] + ',' + bounds[0][1] + '],[' + bounds[1][0] + ',' + bounds[1][1] + ']]';

        return '{' +
            ' "partner": "yandex"' +
            ', "longitude": ' + center[1] +
            ', "latitude": ' + center[0] +
            ', "bbox" : "' + bboxStr + '" ' +
            ', "utm" : "---" ' +
            ', "lat_center" : "' + center[0] + '" ' +
            ', "lng_center" : "' + center[1] + '" ' +
            '}';
    }

    function fetchHotelsForBounds(bounds, center, attempt) {
        attempt = attempt || 0;

        return fetch(MAP_MOVE_URL, {
            method: 'POST',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: buildMapMoveBody(bounds, center)
        })
            .then(function (r) { return r.text(); })
            .then(function (text) {
                if (!text) {
                    if (attempt < MAP_MOVE_MAX_RETRIES) {
                        return fetchHotelsForBounds(bounds, center, attempt + 1);
                    }
                    return [];
                }
                if (text === '[]') return [];
                try {
                    var data = JSON.parse(text);
                    return (data && data.geo) ? data.geo : [];
                } catch (e) {
                    return [];
                }
            })
            .catch(function () { return []; });
    }

    function loadHotelsForCurrentView() {
        var bounds = mapInstance.getBounds();
        var center = mapInstance.getCenter();

        pruneOutOfView(bounds);

        mapMoveRequestToken += 1;
        var requestToken = mapMoveRequestToken;

        fetchHotelsForBounds(bounds, center).then(function (geoList) {
            if (requestToken !== mapMoveRequestToken) return;

            geoList.forEach(function (item) {
                if (!item.price) return;

                addHotelPlacemark({
                    coords: [item.lat, item.lng],
                    name: item.name_,
                    price: item.price + ' ' + item.curr,
                    url: item.url_,
                    img: item.images_,
                    type: item.type_hotel,
                    dest: item.dest_
                }, false);
            });
        });
    }

    function attachBoundsWatcher() {
        if (boundsWatchAttached) return;
        boundsWatchAttached = true;
        mapInstance.events.add('actionend', function () {
            clearTimeout(moveTimer);
            moveTimer = setTimeout(loadHotelsForCurrentView, 500);
        });
    }

    function buildFilterPanel() {
        var panel = document.createElement('div');
        panel.className = 'map-filter-panel';

        var title = document.createElement('div');
        title.className = 'map-filter-title';
        title.textContent = 'Тип жилья';
        panel.appendChild(title);

        filterButtons = {};

        var allBtn = document.createElement('button');
        allBtn.type = 'button';
        allBtn.className = 'map-filter-item active';
        allBtn.textContent = 'Все';
        allBtn.addEventListener('click', function () { applyTypeFilter(null); });
        panel.appendChild(allBtn);
        filterButtons.__all__ = allBtn;

        HOTEL_TYPES.forEach(function (type) {
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'map-filter-item';
            btn.textContent = type;
            btn.addEventListener('click', function () { applyTypeFilter(type); });
            panel.appendChild(btn);
            filterButtons[type] = btn;
        });

        mapContainer.appendChild(panel);
    }

    function applyTypeFilter(type) {
        currentTypeFilter = type;

        Object.keys(filterButtons).forEach(function (key) {
            var isActive = (key === '__all__' && type === null) || key === type;
            filterButtons[key].classList.toggle('active', isActive);
        });

        loadedHotels.forEach(function (entry) {
            var visible = entry.isSelected || !type || entry.type === type;
            entry.placemark.options.set('visible', visible);
        });
    }

    function resetFilterUI() {
        currentTypeFilter = null;
        if (!filterButtons) return;
        Object.keys(filterButtons).forEach(function (key) {
            filterButtons[key].classList.toggle('active', key === '__all__');
        });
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
                iconContent: (function () {
                    var loc = (temp.location || '').trim();
                    return loc.length > 9 ? loc.substring(0, 9) + '…' : loc;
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

    function showHotelsOnMap(hotels, selected) {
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
            mapInstance = new ymaps.Map(mapContainer, { center: referenceCoords, zoom: 16, controls: ['zoomControl'] });
            // Один жест колеса — максимум один уровень (см. map-fullscreen-claude.js).
            var scrollZoomBehavior = mapInstance.behaviors.get('scrollZoom');
            if (scrollZoomBehavior && scrollZoomBehavior.options) {
                scrollZoomBehavior.options.set({ maximumDelta: 1, speed: 3 });
            }
            fullscreenControl = new ymaps.control.FullscreenControl();
            mapInstance.controls.add(fullscreenControl);

            var closeButtonLayout = ymaps.templateLayoutFactory.createClass(
                '<div class="newbutton" style="cursor:pointer;">{{ data.content }}</div>'
            );
            var closeButton = new ymaps.control.Button({
                data: { content: 'Закрыть карту' },
                options: { layout: closeButtonLayout, maxWidth: [200, 220, 240], selectOnClick: false }
            });
            mapInstance.controls.add(closeButton, { position: { top: 10, right: 10 } });
            closeButton.events.add('click', function () {
                fullscreenControl.exitFullscreen();
            });

            mapInstance.events.add('click', function () {
                if (openBalloonPlacemark) openBalloonPlacemark.balloon.close();
            });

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

        addLocationLandmark();

        if (selected && window.temp && temp.latitude && temp.longitude) {
            addWalkingRoute(selected.coords, [parseFloat(temp.latitude), parseFloat(temp.longitude)]);
        }

        if (selected) {
            reboundToLandmark(selected.coords);
        } else {
            mapInstance.setBounds(mapInstance.geoObjects.getBounds(), { checkZoomRange: false, zoomMargin: 40 });
        }

        setTimeout(function () {
            if (selectedPlacemark) selectedPlacemark.balloon.open();

            attachBoundsWatcher();
        }, 200);

        fullscreenControl.enterFullscreen();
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
            ensureYmapsLoaded().then(function () {
                var hotels = getAllHotels();
                var selected = hotels.find(function (h) { return h.url === card.href; }) || hotels[0];
                showHotelsOnMap(hotels, selected);
            });
        });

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

    function enhanceAll() {
        document.querySelectorAll('.h-card').forEach(enhanceCard);
    }

    enhanceAll();
    new MutationObserver(enhanceAll).observe(document.body, { childList: true, subtree: true });

    var showMapBtn = document.getElementById('showmap');
    if (showMapBtn) {

        var freshShowMapBtn = showMapBtn.cloneNode(true);
        showMapBtn.parentNode.replaceChild(freshShowMapBtn, showMapBtn);

        freshShowMapBtn.addEventListener('click', function (e) {
            e.preventDefault();
            ensureYmapsLoaded().then(function () {
                var hotels = getAllHotels();
                showHotelsOnMap(hotels, null);
            });
        });
    }

    var showMapStaticBtn = document.getElementById('showmap_static');
    if (showMapStaticBtn) {

        var freshShowMapStaticBtn = showMapStaticBtn.cloneNode(true);
        showMapStaticBtn.parentNode.replaceChild(freshShowMapStaticBtn, showMapStaticBtn);

        freshShowMapStaticBtn.addEventListener('click', function (e) {
            e.preventDefault();
            ensureYmapsLoaded().then(function () {
                var hotels = getAllHotels();
                showHotelsOnMap(hotels, null);
            });
        });
    }
})();
