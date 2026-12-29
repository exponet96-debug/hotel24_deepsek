<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Chat.aspx.vb" Inherits="ChatPage" %>
<%@ Import Namespace="HotelsApp" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>ИИ-помощник по подбору жилья — Hotel24</title>
    <meta name="description" content="ИИ-помощник Hotel24: назовите город, район и даты — подберёт гостиницы с ценами и фотографиями. Можно спросить голосом." />
    <link rel="canonical" href="https://www.hotel24.ru/chat" />

    <%-- Страница открыта поиску: решение владельца. Раньше стояло noindex, nofollow —
         пока чат был только для владельца, индексировать было нечего и некого.

         Заслонка с капчей проверенным обходчикам не показывается (IsVerifiedCrawler в
         Global.asax), так что Яндекс и Google увидят саму страницу, а не проверку. --%>
    <meta name="robots" content="index, follow" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />

    <%-- Общие стили сайта ради стандартной шапки: .site-header и .site-logo живут в
         site.css, а .site-header-wishlist и .wishlist-count — в footer.css. Обе нужны,
         одной не хватает.

         Платим за это весом: site.css — собранный Tailwind, и он изрядно больше всей
         остальной страницы. Раньше /chat обходилась своими стилями именно поэтому.

         Свой <style> идёт СТРОГО ПОСЛЕ них: сброс Tailwind обнуляет вид кнопок, полей
         и заголовков, и при обратном порядке он перебил бы собственные стили страницы
         при равной силе селекторов. --%>
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        :root { color-scheme: light; }
        * { box-sizing: border-box; }
        html, body { height: 100%; }
        /* Шрифт свой НЕ задаём — берём сайтовый вместе с site.css. Раньше здесь стояло
           "font: 15px/1.55 ...", и это была отдельная типографика для одной страницы.
           Теперь она развела бы страницу с остальным сайтом вдвойне: в site.css стоит
           html { font-size: 19px }, то есть ВСЕ размеры в rem на этой странице и так
           считаются от 19, а не от 16. Оставить текст 15px при разметке, разъехавшейся
           на 19, — худшее из двух. */
        body {
            margin: 0;
            /* Лёгкий перелив вместо ровной заливки: страница перестаёт выглядеть
               служебной таблицей, но читать не мешает — разница в пару тонов. */
            background: linear-gradient(180deg, #f8fafc 0%, #eef2ff 45%, #f8fafc 100%);
            background-attachment: fixed;
            color: #0f172a;
            display: flex;
            flex-direction: column;
        }
        /* Шапка общая, её стили в site.css. Здесь только то, что ей нужно на этой
           странице: не растягиваться вместе с колонкой — и быть видимой на телефоне.

           Второе — не самоволие. В site.css стоит "@media (max-width:760px) {
           .site-header { display: none } }": на узком экране сайт прячет шапку и
           показывает вместо неё мобильную панель из Footer.ascx. Подвала на этой
           странице нет (она во весь экран, с прокруткой внутри переписки), и без
           этой строки на телефоне не было бы ни шапки, ни панели — ни логотипа, ни
           выхода на сайт вовсе. */
        .site-header { flex: 0 0 auto; }

        @media (max-width: 760px) {
            .site-header { display: block; }
        }

        .wrap { max-width: 50rem; margin: 0 auto; width: 100%; }
        .muted { color: #64748b; font-size: .8125rem; }
        main { flex: 1 1 auto; overflow-y: auto; padding: 1rem; }
        .msg { display: flex; margin-bottom: .75rem; }
        .msg.me { justify-content: flex-end; }
        .bubble {
            max-width: 42rem;
            padding: .625rem .875rem;
            border-radius: .875rem;
            background: #fff;
            border: 1px solid #e2e8f0;
            white-space: pre-wrap;
            word-wrap: break-word;
            overflow-wrap: anywhere;
        }
        .bubble { box-shadow: 0 .0625rem .1875rem rgba(15, 23, 42, .06); }

        .msg.me .bubble {
            background: linear-gradient(135deg, #2563eb, #4f46e5);
            border-color: transparent;
            color: #fff;
        }
        .msg.err .bubble { background: #fef2f2; border-color: #fecaca; color: #b91c1c; }

        /* Подсказка в тишине. Выглядит тише ответа намеренно: её написал сайт, а не
           модель, и выдавать её за ответ нечестно. */
        .msg.tip .bubble {
            background: #f8fafc;
            border-style: dashed;
            color: #64748b;
            font-size: .9375em;
        }
        .msg.wait .bubble { color: #64748b; display: flex; align-items: center; gap: .5rem; }

        /* Бегущие точки. Три штуки с разной задержкой — этого хватает, чтобы ожидание
           читалось как работа, а не как зависший экран. Своя анимация, а не картинка:
           картинка — лишний запрос, а страница должна жить и на пустом кэше. */
        .dots { display: inline-flex; gap: .25rem; }
        .dots i {
            width: .375rem; height: .375rem; border-radius: 50%;
            background: #94a3b8; display: block;
            animation: blink 1.4s infinite ease-in-out both;
        }
        .dots i:nth-child(2) { animation-delay: .2s; }
        .dots i:nth-child(3) { animation-delay: .4s; }
        @keyframes blink {
            0%, 80%, 100% { opacity: .25; transform: translateY(0); }
            40%           { opacity: 1;   transform: translateY(-.1875rem); }
        }

        /* Кому движение на экране мешает (настройка системы) — показываем точки
           неподвижно. Ожидание при этом всё равно видно по счётчику секунд. */
        @media (prefers-reduced-motion: reduce) {
            .dots i { animation: none; opacity: .5; }
        }

        .elapsed { font-variant-numeric: tabular-nums; }

        /* Рейсы: как доехать. Строками, а не карточками — у рейса нет фотографии, а
           сравнивают их по времени, и колонка читается глазом сверху вниз. */
        .routes { display: flex; flex-direction: column; gap: .25rem; margin: .25rem 0 .5rem; }
        .route {
            display: flex; flex-wrap: wrap; gap: .25rem .75rem; align-items: baseline;
            padding: .4375rem 0; border-bottom: 1px solid #e2e8f0;
        }
        .route-when { font-weight: 600; font-variant-numeric: tabular-nums; }
        .route-what { color: #334155; }
        .route-meta { color: #64748b; font-size: .875rem; }
        .route-all { display: inline-block; margin-top: .25rem; color: #2563eb; text-decoration: none; }
        .route-all:hover { text-decoration: underline; }

        /* Сохранение поездки. Кнопка негромкая: главное на странице — сам ответ, а это
           предложение, а не призыв. */
        .trip-save {
            font-size: .875rem; font-weight: 600; padding: .4375rem .875rem;
            border: 1px solid #cbd5e1; border-radius: .5rem; background: #fff;
            color: #2563eb; cursor: pointer;
        }
        .trip-save:hover { background: #f1f5f9; }
        .trip-save[disabled] { color: #64748b; cursor: default; }
        .trip-note { margin-left: .625rem; font-size: .875rem; color: #64748b; }
        .trip-note a { color: #2563eb; }

        /* Карточки гостиниц. Рисуются браузером по списку из ответа, а не берутся из
           текста модели: так название и цена остаются ровно теми, что вернул поиск. */
        .cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(13rem, 1fr)); gap: .625rem; margin: .25rem 0 .75rem; }

        /* Сортировка и страницы карточек. Кнопки, а не ссылки: ни адрес, ни запрос от
           них не меняются — весь список уже в браузере, перерисовывается только сетка. */
        /* Вкладки партнёров: «Яндекс Путешествия · 30» и «Островок · 12». Рисуются
           только когда выдач две — одна вкладка над единственным списком не нужна. */
        .cards-tabs { display: flex; flex-wrap: wrap; gap: .375rem; margin: 0 0 .5rem; border-bottom: 1px solid #e2e8f0; }
        .cards-tab {
            border: 0; border-bottom: 2px solid transparent; background: none;
            padding: .375rem .5rem; font-size: .8125rem; color: #64748b; cursor: pointer;
        }
        .cards-tab:hover { color: #0f172a; }
        .cards-tab.on { color: #0f172a; font-weight: 600; border-bottom-color: #2563eb; cursor: default; }

        .cards-tools { display: flex; flex-wrap: wrap; gap: .375rem; margin: .25rem 0 .5rem; }
        .cards-sort {
            border: 1px solid #e2e8f0; border-radius: 999px; background: #fff;
            padding: .25rem .75rem; font-size: .8125rem; color: #334155; cursor: pointer;
        }
        .cards-sort:hover { border-color: #94a3b8; }
        .cards-sort.on { background: #2563eb; border-color: #2563eb; color: #fff; }
        .cards-pager { display: flex; flex-wrap: wrap; gap: .375rem; margin: 0 0 .5rem; }
        .cards-page {
            min-width: 2rem; border: 1px solid #e2e8f0; border-radius: .5rem; background: #fff;
            padding: .25rem .5rem; font-size: .8125rem; color: #334155; cursor: pointer;
        }
        .cards-page:hover { border-color: #94a3b8; }
        .cards-page.on { background: #0f172a; border-color: #0f172a; color: #fff; cursor: default; }
        .card {
            border: 1px solid #e2e8f0; border-radius: .75rem; background: #fff;
            overflow: hidden; display: flex; flex-direction: column; text-decoration: none; color: inherit;
        }
        .card:hover { border-color: #94a3b8; }
        /* 8/3, а не 4/3: фотография вдвое ниже прежней — решение владельца. Высота
           считается от ширины карточки, поэтому отношение именно удваивается по
           горизонтали, а не делится по вертикали. */
        .card .gal { position: relative; aspect-ratio: 8 / 3; background: #f1f5f9; overflow: hidden; }

        /* Кадры лежат в ряд и листаются прокруткой самого браузера: на телефоне это даёт
           настоящий свайп с инерцией и прилипанием, которого руками не написать. Отсюда
           scroll-snap, а не переключение прозрачностью, как было раньше.

           Полосу прокрутки прячем: листают пальцем, стрелками и точками, а полоса поперёк
           фотографии только мешает. overscroll-behavior-x — чтобы свайп до края кадра не
           уводил страницу назад по истории (Safari и Chrome так умеют). */
        .card .gal .track {
            position: absolute; inset: 0;
            display: flex;
            overflow-x: auto;
            overflow-y: hidden;
            scroll-snap-type: x mandatory;
            overscroll-behavior-x: contain;
            scrollbar-width: none;
            -ms-overflow-style: none;
            -webkit-overflow-scrolling: touch;
            user-select: none;
            -webkit-user-select: none;
        }
        .card .gal .track::-webkit-scrollbar { width: 0; height: 0; display: none; }

        .card .gal .slide {
            flex: 0 0 100%;
            scroll-snap-align: start;
            background: center/cover no-repeat;
            background-color: #f1f5f9;
        }

        /* Тащат мышью — прилипание на это время снимаем: иначе каждый сдвиг на пиксель
           браузер тут же возвращает к ближайшему кадру, и кадр не сдвинуть вовсе. */
        .card .gal .track.drag { scroll-snap-type: none; cursor: grabbing; }

        /* Стрелки — span, а не button: карточка целиком это ссылка, а кнопка внутри
           ссылки — недопустимая вложенность. Переход гасится в обработчике. */
        .card .gal .arr {
            position: absolute; top: 50%; transform: translateY(-50%);
            width: 1.75rem; height: 1.75rem; border-radius: 50%;
            background: rgba(15, 23, 42, .55); color: #fff;
            display: flex; align-items: center; justify-content: center;
            font-size: 1rem; line-height: 1; cursor: pointer;
            opacity: 0; transition: opacity .15s linear;
            user-select: none; -webkit-user-select: none;
        }
        .card .gal .arr.l { left: .375rem; }
        .card .gal .arr.r { right: .375rem; }
        .card:hover .gal .arr { opacity: 1; }

        /* Там, где наведения нет (телефон, планшет), стрелки видны всегда: иначе о них
           никто не узнает. */
        @media (hover: none) {
            .card .gal .arr { opacity: .85; }
        }

        /* Класс свой, не общий с точками прелоадера (.dots): там они бегают анимацией и
           серые, здесь стоят на фотографии и белые. Одно имя на две разные вещи рано или
           поздно ломается при первой же правке стилей. */
        .card .gal .gdots {
            position: absolute; left: 0; right: 0; bottom: .375rem;
            display: flex; justify-content: center; gap: .25rem;
        }
        .card .gal .gdots i {
            width: .3125rem; height: .3125rem; border-radius: 50%; display: block;
            background: rgba(255, 255, 255, .55);
        }
        .card .gal .gdots i.on { background: #fff; }
        .card .body { padding: .5rem .625rem .625rem; display: flex; flex-direction: column; gap: .1875rem; }
        .card .nm { font-weight: 600; font-size: .875rem; line-height: 1.3; }
        .card .sub { font-size: .75rem; color: #64748b; }

        /* Звёзды и тип жилья одной строкой. Звёзды жёлтые, как везде на сайте; тип —
           обычным цветом подписи, он уточнение, а не оценка. */
        .card .kind { font-size: .75rem; color: #64748b; }
        .card .kind .stars { color: #f59e0b; letter-spacing: .05em; }

        /* Адрес. Две строки максимум: дальше карточки в ряду разъехались бы по высоте,
           а полный адрес остаётся во всплывающей подсказке (title). */
        .card .addr {
            font-size: .75rem; color: #94a3b8; line-height: 1.3;
            display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical;
            overflow: hidden;
        }
        /* Нижняя строка: цена слева, кнопка справа. margin-top: auto прижимает её к
           низу карточки — адрес у одних в две строки, у других в одну или его нет
           вовсе, и без этого строка в ряду стояла бы на разной высоте. */
        .card .foot {
            display: flex; align-items: center; gap: .5rem;
            margin-top: auto; padding-top: .25rem;
        }
        .card .pr { font-weight: 700; font-size: .9375rem; }

        /* «На карте». Кнопка внутри карточки-ссылки, поэтому выглядит подчёркнуто
           второстепенно: карточка ведёт к партнёру, а это — взгляд на карту рядом.
           margin-left: auto прижимает её вправо и тогда, когда цены рядом нет. */
        .card .on-map {
            margin-left: auto; flex: 0 0 auto;
            border: 1px solid #e2e8f0; border-radius: .5rem; background: #fff;
            padding: .1875rem .5rem; font-size: .75rem; color: #475569; cursor: pointer;
        }
        .card .on-map:hover { border-color: #94a3b8; color: #0f172a; }
        /* Ссылка внутри ответа. Подчёркиванием, а не только цветом: цвет один не всякий
           различает, и ссылка должна быть видна и без него. */
        /* Заголовок ответа. Крупнее и плотнее остального текста, с отбивкой снизу —
           чтобы глаз цеплялся за него, а не за первую попавшуюся строку. */
        .bubble .head {
            font-weight: 700;
            font-size: 1.0625em;
            line-height: 1.3;
            margin-bottom: .375rem;
        }

        /* Разметка ответа: списки, выделения, подзаголовки.

           Модель отвечает размеченным текстом — перечисление дефисами, название
           звёздочками, подзаголовок решётками. Показывать это как есть значит
           показывать черновик: человек читает служебные знаки вместо списка. Разбор
           в fillRich, здесь только вид.

           Списки расписаны подробно не от любви к подробностям: страница подключает
           site.css, а там у ul, ol и li всё снято — list-style: none, нулевые отступы
           и display: flex у пункта. Без этих строк маркеры не появились бы вовсе, а
           пункты встали бы в строку. */
        .bubble .ans-p { margin: 0; }
        .bubble .ans-p + .ans-p,
        .bubble .ans-p + .ans-list,
        .bubble .ans-list + .ans-p,
        .bubble .ans-list + .ans-list,
        .bubble .ans-p + .ans-h,
        .bubble .ans-list + .ans-h { margin-top: .5rem; }

        .bubble .ans-list {
            display: block;
            list-style: disc outside;
            margin: 0;
            padding: 0 0 0 1.125rem;
        }
        .bubble ol.ans-list { list-style: decimal outside; }
        .bubble .ans-list li {
            display: list-item;
            align-items: initial;
            /* Отбивка между пунктами заметнее обычного межстрочья: пункт здесь почти
               всегда переносится на вторую строку, и без неё список читается сплошняком. */
            margin: 0 0 .375rem;
        }
        .bubble .ans-list li:last-child { margin-bottom: 0; }
        .bubble .ans-list li::marker { color: #94a3b8; }

        /* Подзаголовок внутри ответа. Заметно меньше заголовка всего ответа (.head):
           тот один и открывает ответ, этих может быть несколько посреди текста. */
        .bubble .ans-h { font-weight: 700; margin-bottom: .125rem; }
        .bubble .ans-h:first-child { margin-top: 0; }

        .bubble .hlink { color: #2563eb; text-decoration: underline; text-underline-offset: .125rem; }
        .bubble .hlink:hover { color: #1d4ed8; }

        /* Карта под карточками. Высота задана явно: без неё контейнер схлопнется в
           ноль, и карта не нарисуется вовсе — у Яндекса она берёт размер у родителя. */
        .map {
            height: 15rem;
            margin-top: .5rem;
            border-radius: .75rem;
            overflow: hidden;
            background: #e2e8f0;
        }

        /* Карта не загрузилась — объясняем словами, а не оставляем серый прямоугольник. */
        .map-fail {
            display: flex; align-items: center; justify-content: center;
            height: 100%; padding: 1rem;
            color: #64748b; font-size: .8125rem; text-align: center;
        }

        .found { font-size: .875rem; color: #64748b; margin: 0 0 .5rem; }
        .found-count { font-weight: 700; color: #0f172a; }
        .found-where { font-weight: 600; color: #0f172a; }
        .found-dates { color: #64748b; }
        footer {
            flex: 0 0 auto;
            padding: .75rem 1rem 1rem;
            background: #fff;
            border-top: 1px solid #e2e8f0;
        }
        .row { display: flex; gap: .5rem; align-items: flex-end; }
        textarea {
            flex: 1 1 auto;
            resize: none;
            min-height: 2.75rem;
            max-height: 11rem;
            padding: .625rem .75rem;
            border: 1px solid #cbd5e1;
            border-radius: .625rem;
            font: inherit;
            background: #fff;
        }
        button {
            flex: 0 0 auto;
            padding: .6875rem 1.125rem;
            border: 0;
            border-radius: .625rem;
            background: #2563eb;
            color: #fff;
            font-size: .9375rem;
            font-weight: 600;
            cursor: pointer;
        }
        button:disabled { background: #94a3b8; cursor: default; }

        /* Кнопки со значком вместо подписи. Подписи словами рядом с полем ввода съедали
           бы его ширину на телефоне, а значок микрофона и стрелка вверх понятны и так:
           обе кнопки названы для чтения с экрана через aria-label. */
        /* Микрофон. Был призрачным — белый с серой рамкой рядом с яркой синей стрелкой,
           и его просто не замечали. Теперь он сам в цвете: голубая заливка, синий значок,
           мягкая тень. Не сплошной синий, как у отправки: две одинаково яркие кнопки
           рядом спорили бы, а главное действие на странице всё-таки отправка. */
        .mic {
            padding: .6875rem;
            line-height: 0;
            background: #eff6ff;
            /* Рамка целиком, а не один border-color: общее правило для button ставит
               border: 0, и одного цвета было бы мало — рамки не появилось бы вовсе. */
            border: 1px solid #bfdbfe;
            color: #2563eb;
            font-weight: 400;
            box-shadow: 0 .125rem .5rem rgba(37, 99, 235, .18);
        }
        .mic:hover { background: #dbeafe; border-color: #60a5fa; }

        /* Поле пустое — отправки нет, и микрофон остаётся единственным действием.
           Тогда он тихо «дышит»: это приглашение, а не тревога, поэтому движение
           медленное и еле заметное. */
        @media (prefers-reduced-motion: no-preference) {
            .row-idle .mic:not(.on):not(.wait) { animation: mic-breathe 2.8s ease-in-out infinite; }

            @keyframes mic-breathe {
                0%, 100% { box-shadow: 0 .125rem .5rem rgba(37, 99, 235, .18); }
                50%      { box-shadow: 0 .125rem .5rem rgba(37, 99, 235, .18),
                                       0 0 0 .3125rem rgba(37, 99, 235, .12); }
            }
        }
        #send { line-height: 0; }
        .mic svg, #send svg { width: 1.25rem; height: 1.25rem; display: block; }

        /* Идёт запись. Красным, а не синим: это состояние "вас слушают", и оно должно
           читаться с одного взгляда, иначе микрофон остаётся включённым незамеченным.
           Два класса против одного у .mic — вес выше, цвет перебивается. */
        .mic.on { background: #dc2626; border-color: #dc2626; color: #fff; }

        /* Пляшущие столбики на время записи — чтобы было видно, что страница слушает, а
           не задумалась. Значок микрофона на это время прячется: две картинки в одной
           кнопке спорили бы за место. */
        .mic .bars { display: none; }
        .mic.on .bars {
            display: flex;
            align-items: center;
            justify-content: center;
            gap: .125rem;
            width: 1.25rem;
            height: 1.25rem;
        }
        .mic.on svg { display: none; }

        .mic .bars i {
            display: block;
            width: .1875rem;
            height: 100%;
            border-radius: .125rem;
            background: currentColor;
            transform: scaleY(.3);
            transform-origin: center;
        }

        /* Без живого уровня (распознавание самого браузера — громкости мы там не знаем)
           столбики пляшут сами, вразнобой: разные задержки дают вид живой речи. */
        @media (prefers-reduced-motion: no-preference) {
            .mic.on .bars i { animation: mic-bars .9s ease-in-out infinite; }
            .mic.on .bars i:nth-child(2) { animation-delay: .15s; }
            .mic.on .bars i:nth-child(3) { animation-delay: .3s; }
            .mic.on .bars i:nth-child(4) { animation-delay: .45s; }

            @keyframes mic-bars {
                0%, 100% { transform: scaleY(.3); }
                50%      { transform: scaleY(1); }
            }
        }

        /* А когда уровень звука у нас ЕСТЬ (запись со своей расшифровкой — там мы и так
           слушаем громкость ради остановки по тишине), столбики идут за голосом по-
           настоящему: анимация выключается, высота берётся из --lvl. */
        /* Множители подобраны так, чтобы на самом громком (--lvl доходит до 1) самый
           высокий столбик вставал ровно в свою высоту, а не вылезал за кнопку: со
           множителем 1.9 он упирался в скруглённый край и выглядел обрезанным. */
        .mic.live .bars i {
            animation: none;
            transform: scaleY(calc(.25 + var(--lvl, 0) * .7));
            transition: transform .08s linear;
        }
        .mic.live .bars i:nth-child(1) { transform: scaleY(calc(.25 + var(--lvl, 0) * .5)); }
        .mic.live .bars i:nth-child(3) { transform: scaleY(calc(.25 + var(--lvl, 0) * .75)); }
        .mic.live .bars i:nth-child(4) { transform: scaleY(calc(.25 + var(--lvl, 0) * .45)); }

        /* Запись отправлена, ждём расшифровку. Серым и недоступной: нажимать нечего,
           но и пропасть кнопка не должна — иначе строка ввода прыгает. */
        .mic.wait { background: #f1f5f9; color: #94a3b8; border-color: #e2e8f0; }

        @media (prefers-reduced-motion: no-preference) {
            .mic.on { animation: mic-pulse 1.4s ease-in-out infinite; }
            @keyframes mic-pulse {
                50% { box-shadow: 0 0 0 .375rem rgba(220, 38, 38, .22); }
            }
        }
        /* Правило браузера [hidden] { display: none } слабое, и любое будущее
           "button { display: ... }" его перебьёт. Своё правило — чтобы скрытая
           "Отправить" точно не занимала место в строке. */
        button[hidden] { display: none; }

        /* Микрофон недоступен: пока идёт ответ модели или расшифровка. */
        .mic:disabled { background: #f1f5f9; color: #94a3b8; border-color: #e2e8f0; box-shadow: none; }
        /* Приветствие в пустой переписке. */
        /* Отступы скупые намеренно: на телефоне просторное приветствие не помещалось
           целиком, и подсказки обрезались по нижнему краю — а они здесь главное. */
        .hello { text-align: center; padding: .875rem .5rem .25rem; }

        .hello-face {
            width: 3rem; height: 3rem; margin: 0 auto .625rem;
            border-radius: 50%;
            display: flex; align-items: center; justify-content: center;
            background: radial-gradient(circle at 50% 30%, #3b82f6, #1d4ed8 70%);
            color: #fff;
            box-shadow: 0 .5rem 1.25rem rgba(29, 78, 216, .35);
        }
        .hello-face svg { width: 1.5rem; height: 1.5rem; display: block; }

        .hello-title { font-size: 1.125rem; font-weight: 700; margin-bottom: .125rem; }

        /* Чем это вообще является — словами. Значок и приветствие сами по себе не
           объясняют, что отвечает машина, а не живой человек в поддержке. */
        .hello-sub {
            font-size: .75rem; font-weight: 600; letter-spacing: .02em;
            text-transform: uppercase; color: #6366f1; margin-bottom: .375rem;
        }
        .hello-text {
            color: #64748b; font-size: .8125rem; line-height: 1.45;
            max-width: 22rem; margin: 0 auto;
        }

        .chips {
            display: flex; flex-wrap: wrap; justify-content: center;
            gap: .375rem; margin-top: .875rem;
        }

        /* Готовый запрос одним нажатием. Кнопка, а не ссылка: никуда не ведёт, а
           заполняет поле и сразу отправляет. */
        .chip {
            padding: .5rem .875rem;
            border: 1px solid #c7d2fe;
            border-radius: 999px;
            background: #fff;
            color: #3730a3;
            font-size: .8125rem;
            font-weight: 500;
            line-height: 1.2;
            cursor: pointer;
            box-shadow: 0 .0625rem .1875rem rgba(15, 23, 42, .06);
        }
        .chip:hover { background: #eef2ff; border-color: #818cf8; }

        .note {
            background: #fffbeb; border: 1px solid #fde68a; border-radius: .625rem;
            padding: .75rem 1rem; font-size: .875rem;
        }
        .note code { background: #fef3c7; padding: 0 .25rem; border-radius: .25rem; }
    </style>
</head>
<body>

<%-- Шапка общая с остальным сайтом, один в один как на /about: логотип и избранное.
     Выбора валюты в ней нет намеренно — на этой странице валюту выбирать не из чего,
     выдача приходит в валюте страны поиска. --%>
<header class="site-header">
    <div class="site-header-inner">
        <a href="/" class="site-logo">
            <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
        </a>
        <%-- Ссылка на самого себя: шапка одна на весь сайт, и выламывать её ради одной
             страницы незачем. Помечена aria-current, чтобы читалка не предлагала перейти
             туда, где человек уже находится. --%>
        <a href="/chat" class="site-header-ai" aria-current="page" aria-label="ИИ-помощник по подбору жилья">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"
                 stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
                <path d="M8.4 12.2 12 9.3l3.6 2.9" />
                <path d="M9.6 11.8v3.1h4.8v-3.1" />
            </svg>
            <span class="site-header-ai-text">ИИ-помощник</span>
        </a>

        <a href="/promocodes" class="site-header-promo">Промокоды</a>

        <a href="/wishlist" class="site-header-wishlist" aria-label="Избранное">
            ♥
            <span class="wishlist-count"></span>
        </a>
        <%-- Значок посетителя: вошёл — кружок с буквой почты и ссылкой в кабинет,
             не вошёл — человечек со ссылкой на вход. Разметку собирает
             HotelsApp.Accounts.HeaderAvatar: шапка на сайте не общий контрол, а копия
             в каждой странице, и одно место на всех избавляет от полусотни
             одинаковых правок. --%>
        <%= HotelsApp.Accounts.HeaderAvatar() %>
    </div>
</header>

<main id="log">
    <div class="wrap">
        <%-- Пустая переписка — самое бесполезное, что может показать чат: человек видит
             поле ввода и не знает, что в него писать. Вместо пустоты — приветствие и
             готовые запросы одним нажатием. Исчезает с первой же репликой. --%>
        <% If ChatReady Then %>
        <div class="hello" id="hello">
            <div class="hello-face" aria-hidden="true">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6"
                     stroke-linecap="round" stroke-linejoin="round" focusable="false">
                    <path d="M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z" />
                    <path d="M8.4 12.2 12 9.3l3.6 2.9" />
                    <path d="M9.6 11.8v3.1h4.8v-3.1" />
                </svg>
            </div>
            <div class="hello-title">Где будем ночевать?</div>
            <div class="hello-sub">ИИ-помощник Hotel24</div>
            <div class="hello-text">Назовите город или район — и даты, если они уже известны.
                Можно просто сказать голосом. Если нужно, вышлем найденное
                вам на электронную почту.</div>
            <div class="chips">
                <button type="button" class="chip">Гостиница в Питере на сегодня</button>
                <button type="button" class="chip">Сочи на выходные</button>
                <button type="button" class="chip">Недорого в Казани</button>
                <button type="button" class="chip">Минск на две ночи</button>
            </div>
        </div>
        <% End If %>

        <% If Not ChatReady Then %>
        <div class="note">
            Ключ не настроен, поэтому чат не отвечает. Нужно дописать в <code>appSettings</code>
            в web.config настройку <code>CloudRuApiKey</code> со значением ключа Cloud.ru.
            На боевом сервере раздел зашифрован, так что порядок такой: расшифровать раздел,
            дописать настройку, зашифровать обратно — ровно как делали с ключом SmartCaptcha.
            Проверить, что ключ виден приложению, можно по адресу
            <code>/chat?debug=1</code>, а послать пробный вопрос —
            <code>/chat?debug=1&amp;q=привет</code>.
        </div>
        <% End If %>
    </div>
</main>

<footer>
    <div class="wrap">
        <div class="row">
            <%-- Вопрос можно передать адресом: /chat?q=... — он только подставляется в
                 поле (так из кабинета повторяют прошлый запрос к помощнику, см. раздел
                 "Запросы к помощнику" в Account.aspx). А /chat?text=... — сразу
                 отправляется при загрузке, см. обработчик в конце скрипта. Значение
                 экранируется, как и любое чужое. --%>
            <textarea id="box" rows="1" placeholder="Гостиницы в Москве недорого сегодня"
                      <%= If(ChatReady, "", "disabled") %>><%= HotelsFormat.H(StartQuestion) %></textarea>
            <%-- Кнопка скрыта атрибутом hidden и показывается скриптом, только если браузер
                 действительно умеет распознавать речь (и страница открыта по https или на
                 localhost — без этого микрофон не дают). Кнопка, которая ничего не делает,
                 хуже отсутствующей. --%>
            <button id="mic" type="button" class="mic" hidden aria-pressed="false"
                    aria-label="Голосовой ввод" title="Голосовой ввод"
                    <%= If(ChatReady, "", "disabled") %>>
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"
                     stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                    <rect x="9" y="2.5" width="6" height="11" rx="3" />
                    <path d="M5.5 11a6.5 6.5 0 0 0 13 0" />
                    <path d="M12 17.5V21" />
                    <path d="M8.5 21h7" />
                </svg>
                <%-- Полоски-столбики вместо значка на время записи. Показываются стилями,
                     когда у кнопки класс on; от чтения с экрана скрыты — о том, что идёт
                     запись, диктору говорит aria-label самой кнопки. --%>
                <span class="bars" aria-hidden="true"><i></i><i></i><i></i><i></i></span>
            </button>
            <%-- Скрыта изначально: поле при загрузке пустое, а отправлять пустоту некуда.
                 Показывается, как только в поле появляется текст — см. syncSend. --%>
            <button id="send" type="button" hidden aria-label="Отправить" title="Отправить"
                    <%= If(ChatReady, "", "disabled") %>>
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"
                     stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
                    <path d="M12 19.5V5" />
                    <path d="M5.5 11.5 12 5l6.5 6.5" />
                </svg>
            </button>
        </div>
    </div>
</footer>

<script>
(function () {
    'use strict';

    /* Адрес обработчика СТРОЧНЫМИ буквами. Правило Lowercase_urls в web.config отдаёт
       на адрес с заглавной 301, а браузер после 301 повторяет запрос методом GET —
       POST теряется, и обработчик отвечает 405. Ровно так уже ломался Hit.ashx. */
    var API = '/chatsend.ashx';

    /* Тоже строчными и по той же причине, что API выше. */
    var VOICE_API = '/voicetotext.ashx';

    var log = document.getElementById('log');
    var pane = log.querySelector('.wrap');
    var box = document.getElementById('box');
    var sendBtn = document.getElementById('send');
    var hello = document.getElementById('hello');

    /* Переписка живёт только в памяти вкладки. В localStorage её не кладём намеренно:
       это чужие вопросы на чужом, возможно общем, компьютере. */
    var history = [];
    var busy = false;

    /* Сколько карточек гостиниц на одной странице. Поиск отдаёт до тридцати
       (ChatHotelSearch.HotelsPerAnswer), остальные листаются кнопками — см. addCards. */
    var CARDS_PER_PAGE = 10;

    /* Уход на страницу брони из ответа помощника — цель Метрики ai_click.

       Одна цель на все три места, откуда человек туда уходит: название ссылкой в самом
       тексте, карточка под ответом и метка на карте. Дробить незачем — считаем, сколько
       переходов приносит помощник, а не какая часть ответа нажимается чаще.

       typeof проверяется при каждом клике, а не один раз при загрузке: счётчик приходит
       отдельным файлом и асинхронно, и первый клик вполне может случиться раньше него.
       Без проверки это была бы ошибка в консоли вместо перехода. */
    function aiClick() {
        if (typeof ym === 'function') { ym(9288445, 'reachGoal', 'ai_click'); }
    }
    /* Клик по карточке гостиницы, которая ведёт на Яндекс Путешествия: кроме цели
       помощника ai_click шлём общую цель ухода к партнёру travel_yandex — так же,
       как это делает карточка на лендинге (reachPartnerOutboundGoal в footer.js).
       Только для ссылок travel.yandex.ru: карточки Островка эту цель не шлют — у
       Островка своя метка. Решение владельца 29.12.2026. */
    function travelYandexCardGoal(url) {
        if (typeof ym !== 'function') { return; }
        if (!url || url.indexOf('travel.yandex.ru') < 0) { return; }
        ym(9288445, 'reachGoal', 'travel_yandex');
    }

    function add(text, kind, hotels) {
        /* Приветствие живёт до первой реплики и дальше не нужно: оно объясняет пустую
           переписку, а переписка уже не пуста. Убираем узлом, а не стилем — чтобы он не
           занимал место в прокрутке. */
        if (hello && hello.parentNode) { hello.parentNode.removeChild(hello); }

        var row = document.createElement('div');
        row.className = 'msg' + (kind ? ' ' + kind : '');

        var bubble = document.createElement('div');
        bubble.className = 'bubble';

        /* Ответ модели разбирается на заголовок и текст: первая строка отдельно, если
           за ней есть остальное. Так ответ читается с первого взгляда, а не как
           сплошной абзац. Разбор только у ответа бота (kind пустой): своя реплика и
           сообщение об ошибке — всегда одна мысль, заголовок им не нужен. */
        var parts = kind ? null : splitHead(text);

        if (parts) {
            var headNode = document.createElement('div');
            headNode.className = 'head';
            /* Заголовок уже жирный стилем — решётки и звёздочки с него снимаем, а
               выделения внутри оставляем разбору. */
            putInline(headNode, parts.head.replace(/^#{1,6}\s+/, '').replace(/\s*#+$/, ''),
                      hotels);
            bubble.appendChild(headNode);

            var bodyNode = document.createElement('div');
            fillRich(bodyNode, parts.body, hotels);
            bubble.appendChild(bodyNode);
        } else if (kind) {
            /* Своя реплика и сообщение об ошибке — текст как есть. Разбирать в них
               разметку незачем: человек пишет словами, а не списками, и строка
               "- не очень" у него в вопросе должна остаться строкой. */
            fill(bubble, text, hotels);
        } else {
            fillRich(bubble, text, hotels);
        }

        row.appendChild(bubble);
        pane.appendChild(row);
        log.scrollTop = log.scrollHeight;
        return row;
    }

    /* Положить текст в узел: со ссылками на гостиницы, если они есть, иначе как есть.
       textContent, а не innerHTML: ответ модели — чужой текст, и разметка из него
       выполняться не должна ни при каких условиях. */
    function fill(target, text, hotels) {
        if (hotels && hotels.length) {
            linkifyHotels(target, text, hotels);
        } else {
            target.textContent = text;
        }
    }

    /* То же самое, но ДОПИСЫВАЕТ кусок текста, а не заменяет содержимое узла.

       Отдельной функцией, потому что fill присваивает textContent, то есть стирает
       всё, что в узле уже лежало. Для цельной реплики это правильно, а для разбора
       на куски (часть обычная, часть жирная) — потеря всего разобранного до неё. */
    function putRun(target, text, hotels) {
        if (!text) { return; }

        if (hotels && hotels.length) {
            var piece = document.createElement('span');
            linkifyHotels(piece, text, hotels);

            while (piece.firstChild) { target.appendChild(piece.firstChild); }
        } else {
            target.appendChild(document.createTextNode(text));
        }
    }

    /* Выделение внутри строки: **так**. Звёздочки убираются, текст между ними идёт
       в узел b. Разметка по-прежнему не собирается строкой: куски кладутся узлами. */
    /* Наш ли это адрес. Ссылку на свою страницу модель даёт по делу — расписание она
       получает полем page и должна на него сослаться (см. задание в CloudChatAgent).
       А чужой адрес она не получает ниоткуда и может только выдумать: так в ответе и
       появился travel.yandex.ru с придуманным cityId — ссылка в никуда, да ещё и мимо
       нашей партнёрской метки. Такие адреса показываем текстом, без перехода.

       Своим считается путь от корня и наш домен с любой приставкой www. Всё остальное,
       включая javascript: и data:, сюда не попадает. */
    function ownLink(url) {
        var value = String(url == null ? '' : url).trim();

        if (/^\/[^\/]/.test(value)) { return true; }

        return /^https?:\/\/(www\.)?hotel24\.ru(\/|$|\?|#)/i.test(value);
    }

    function putInline(target, text, hotels) {
        var all = String(text == null ? '' : text);

        /* Два вида разметки одним проходом: **жирный** и [подпись](адрес). Порознь их
           разбирать нельзя — вложенные друг в друга, они разъехались бы по кускам. */
        var re = /\*\*([^\n]+?)\*\*|\[([^\]\n]+)\]\(([^)\s]+)\)/g;
        var at = 0;
        var hit;

        while ((hit = re.exec(all)) !== null) {
            putRun(target, all.slice(at, hit.index), hotels);

            if (hit[1] !== undefined) {
                var b = document.createElement('b');
                putRun(b, hit[1], hotels);
                target.appendChild(b);
            } else if (ownLink(hit[3])) {
                var a = document.createElement('a');
                a.setAttribute('href', hit[3]);
                a.textContent = hit[2];
                target.appendChild(a);
            } else {
                /* Чужой адрес отбрасываем, подпись оставляем: человек прочтёт фразу
                   целиком, а не сырые скобки со ссылкой, которой нет. */
                putRun(target, hit[2], hotels);
            }

            at = hit.index + hit[0].length;
        }

        putRun(target, all.slice(at), hotels);
    }

    /* Ответ модели — размеченный текст: перечисление дефисами или цифрами, название
       в двойных звёздочках, подзаголовок решётками. Раньше он падал в узел как есть,
       и человек читал сами знаки: "- **Эспланада** — 2★". Здесь текст режется на
       строки, из строк собираются абзацы и списки, каждый узел создаётся отдельно.

       innerHTML не используется и тут: разметка строится узлами, текст приходит
       только текстовыми узлами, так что ни ответ модели, ни название из выдачи
       партнёра разметкой стать не могут. */
    function fillRich(target, text, hotels) {
        var lines = String(text == null ? '' : text).replace(/\r/g, '').split('\n');
        var para = [];
        var list = null;

        function closePara() {
            if (!para.length) { return; }

            var p = document.createElement('div');
            p.className = 'ans-p';
            putInline(p, para.join('\n'), hotels);
            target.appendChild(p);
            para = [];
        }

        for (var i = 0; i < lines.length; i++) {
            var bare = lines[i].trim();

            if (!bare) { closePara(); list = null; continue; }

            var h = bare.match(/^#{1,6}\s+(.+?)\s*#*$/);

            if (h) {
                closePara();
                list = null;

                var hn = document.createElement('div');
                hn.className = 'ans-h';
                putInline(hn, h[1], hotels);
                target.appendChild(hn);
                continue;
            }

            var dash = bare.match(/^[-*\u2022\u2013\u2014]\s+(.+)$/);
            var num = bare.match(/^(\d{1,2})[.)]\s+(.+)$/);

            if (dash || num) {
                closePara();

                var ordered = !dash;

                /* Новый список начинается и когда сменился вид: перечисление цифрами
                   посреди перечисления дефисами — это уже другой список. */
                if (!list || list.ordered !== ordered) {
                    var box = document.createElement(ordered ? 'ol' : 'ul');
                    box.className = 'ans-list';
                    target.appendChild(box);
                    list = { node: box, ordered: ordered };
                }

                var li = document.createElement('li');
                putInline(li, dash ? dash[1] : num[2], hotels);
                list.node.appendChild(li);
                continue;
            }

            list = null;
            para.push(bare);
        }

        closePara();

        /* Разбирать было нечего — кладём как есть, чтобы ответ не пропал совсем. */
        if (!target.firstChild) { fill(target, text, hotels); }
    }

    /* Первая строка ответа как заголовок — если она на заголовок похожа.

       Похожа значит: за ней есть ещё текст, и сама она короткая. Длинную первую
       фразу заголовком не делаем — выделенный жирным абзац выглядит хуже, чем
       обычный. Не подошло — возвращаем null, и ответ показывается сплошным текстом,
       как раньше. */
    function splitHead(text) {
        var all = String(text == null ? '' : text).replace(/\r/g, '');
        var nl = all.indexOf('\n');

        if (nl < 0) { return null; }

        var head = all.slice(0, nl).trim();
        var body = all.slice(nl + 1).replace(/^\s*\n/, '').trim();

        if (!head || !body || head.length > 90) { return null; }

        return { head: head, body: body };
    }

    /* Названия гостиниц в тексте ответа — ссылками на страницу брони.

       Зачем: модель называет пару вариантов словами, и человек читает про "Приморскую",
       а чтобы по ней перейти, должен глазами искать её же среди карточек ниже. Ссылка
       прямо в тексте убирает этот лишний шаг.

       Разметка НЕ собирается строкой и не вставляется через innerHTML. Текст режется на
       куски, и каждый кусок кладётся либо текстовым узлом, либо элементом <a>, которому
       адрес присваивается свойством. Так ни текст модели, ни название из выдачи партнёра
       не могут стать разметкой, что бы в них ни пришло.

       Длинные названия ищутся первыми: иначе "Приморская" внутри "Приморская Деревня"
       съела бы часть чужого названия и оставила хвост простым текстом. */
    function linkifyHotels(target, text, hotels) {
        var named = [];

        for (var i = 0; i < hotels.length; i++) {
            var h = hotels[i];
            if (h && h.url && h.name && h.name.length >= 3) {
                named.push({ name: h.name, url: h.url });
            }
        }

        if (!named.length) { target.textContent = text; return; }

        named.sort(function (a, b) { return b.name.length - a.name.length; });

        var lower = text.toLowerCase();
        var taken = [];          /* уже занятые куски: [начало, конец) */

        for (var n = 0; n < named.length; n++) {
            var needle = named[n].name.toLowerCase();
            var from = 0;

            while (true) {
                var hit = lower.indexOf(needle, from);
                if (hit < 0) { break; }

                var to = hit + needle.length;
                var free = true;

                for (var t = 0; t < taken.length; t++) {
                    if (hit < taken[t].to && to > taken[t].from) { free = false; break; }
                }

                if (free) { taken.push({ from: hit, to: to, url: named[n].url }); }

                from = to;
            }
        }

        if (!taken.length) { target.textContent = text; return; }

        taken.sort(function (a, b) { return a.from - b.from; });

        var at = 0;

        for (var k = 0; k < taken.length; k++) {
            if (taken[k].from > at) {
                target.appendChild(document.createTextNode(text.slice(at, taken[k].from)));
            }

            var a = document.createElement('a');
            a.className = 'hlink';
            a.href = taken[k].url;
            a.target = '_blank';
            /* Те же значения, что у карточек выдачи (см. HotelCardLinkHtml): ссылка
               партнёрская, вес ей передавать незачем. noindex в rel поисковики не
               понимают и молча пропускают — стоит по просьбе владельца, работу делает
               nofollow. */
            a.rel = 'nofollow noindex noopener noreferrer';
            a.addEventListener('click', aiClick);
            /* Из текста, а не из выдачи: в ответе название может стоять в падеже
               ("в «Приморской»"), и подменять его исходным значило бы ломать фразу. */
            a.textContent = text.slice(taken[k].from, taken[k].to);
            target.appendChild(a);

            at = taken[k].to;
        }

        if (at < text.length) {
            target.appendChild(document.createTextNode(text.slice(at)));
        }
    }

    /* Полоска ожидания: бегущие точки и, если ответ идёт долго, счётчик секунд.

       Счётчик появляется не сразу, а с третьей секунды: на быстром ответе он только
       мелькнул бы и отвлёк, а вот на тридцатой секунде именно он отличает "думает" от
       "всё сломалось". У модели с рассуждением такие ответы обычное дело.

       Возвращает функцию снятия — она же гасит таймер. Если гасить только узел, таймер
       остался бы тикать в фоне на каждое сообщение переписки. */
    function startWaiting() {
        var row = document.createElement('div');
        row.className = 'msg wait';

        var bubble = document.createElement('div');
        bubble.className = 'bubble';

        var dots = document.createElement('span');
        dots.className = 'dots';
        dots.appendChild(document.createElement('i'));
        dots.appendChild(document.createElement('i'));
        dots.appendChild(document.createElement('i'));

        /* Вместо одного «Думает» — что именно сейчас происходит. Фраза меняется каждые
           несколько секунд: на долгом ответе это единственное, что отличает работу от
           зависшего экрана, а одно и то же слово тридцать секунд выглядит именно как
           зависание. Порядок фраз — по ходу дела, а не случайный. */
        /* Фразы и секунда, с которой каждая появляется. Порядок — по ходу дела:
           поиск идёт сначала Яндексом, потом Островком (см. ChatHotelSearch.Find).
           Времена подобраны под обычный ответ партнёров (первые секунды — Яндекс,
           дальше Островок), но это подпись к ожиданию, а не отчёт сервера: запрос
           один, и о том, где поиск прямо сейчас, браузер не знает. */
        var phrases = [
            { at: 0,  text: 'Думает' },
            { at: 1,  text: 'Ищу в Яндекс Путешествиях' },
            { at: 4,  text: 'Ищу в Островке' },
            { at: 8,  text: 'Сверяю даты и цены' },
            { at: 14, text: 'Почти готово' }
        ];
        var phraseAt = 0;

        var label = document.createElement('span');
        label.textContent = phrases[0].text;

        var seconds = document.createElement('span');
        seconds.className = 'elapsed';

        bubble.appendChild(dots);
        bubble.appendChild(label);
        bubble.appendChild(seconds);
        row.appendChild(bubble);
        pane.appendChild(row);
        log.scrollTop = log.scrollHeight;

        var started = Date.now();
        var timer = setInterval(function () {
            var passed = Math.round((Date.now() - started) / 1000);
            seconds.textContent = passed >= 3 ? passed + ' с' : '';

            /* Берём последнюю фразу, чьё время уже прошло. На последней
               останавливаемся: «Почти готово» на сороковой секунде ещё терпимо, а
               бегущие по кругу фразы выглядели бы издёвкой. */
            var next = 0;

            for (var i = 0; i < phrases.length; i++) {
                if (passed >= phrases[i].at) { next = i; }
            }

            if (next !== phraseAt) {
                phraseAt = next;
                label.textContent = phrases[next].text;
            }
        }, 1000);

        return function () {
            clearInterval(timer);
            if (row.parentNode) { row.parentNode.removeChild(row); }
        };
    }

    /* Дата из ГГГГ-ММ-ДД в «26 октября». Не разобралась — отдаём как пришла: лучше
       машинный вид, чем пустое место там, где человек ждёт даты. */
    var MONTHS_OF = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня',
                     'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];

    function humanDay(iso) {
        var m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || '');
        if (!m) { return iso || ''; }
        var month = MONTHS_OF[parseInt(m[2], 10) - 1];
        if (!month) { return iso; }
        return parseInt(m[3], 10) + ' ' + month;
    }

    /* Карточки найденных гостиниц. Отдельным блоком под репликой, а не внутри неё:
       реплику модель пишет словами, а это — данные поиска, и смешивать их нельзя.

       Ссылка ведёт на страницу брони у партнёра (LandingUrl из живой выдачи). target
       _blank с rel noopener — как и карточки на самом сайте. */
    function addCards(data) {
        /* Две выдачи: поиск идёт сначала Яндексом, потом Островком (см.
           ChatHotelSearch.Find). Показываем их вкладками, но только когда обе непустые:
           одна вкладка над единственным списком — это рамка вокруг пустоты.

           Островка спрашивают не везде: его выдачу рисует наша выгрузка фида, а в ней
           десять стран СНГ и России среди них нет. По России вкладок не будет вовсе. */
        var sources = [];

        if ((data.hotels || []).length) {
            sources.push({ name: data.source || 'Яндекс Путешествия', list: data.hotels });
        }

        if ((data.hotelsAlt || []).length) {
            sources.push({ name: data.sourceAlt || 'Островок', list: data.hotelsAlt });
        }

        if (!sources.length) { return; }

        var wrap = document.createElement('div');
        wrap.className = 'msg';

        var box2 = document.createElement('div');
        box2.className = 'bubble';
        box2.style.maxWidth = '100%';
        box2.style.width = '100%';

        var at = 0;          /* выбранная вкладка */
        var order = 'distance';
        var page = 0;

        function list() { return sources[at].list; }

        /* Заголовок находки. Складывается из частей, а не одной строкой: число и место
           выделены, даты остаются подписью — так с одного взгляда видно, сколько нашлось
           и где, а даты не спорят с ними за внимание. */
        var head = document.createElement('p');
        head.className = 'found';

        var countEl = document.createElement('span');
        countEl.className = 'found-count';
        head.appendChild(countEl);

        var where = data.place ? (data.city + ', ' + data.place) : data.city;

        if (where) {
            var whereEl = document.createElement('span');
            whereEl.className = 'found-where';
            whereEl.textContent = where;
            head.appendChild(document.createTextNode(' · '));
            head.appendChild(whereEl);
        }

        /* Даты по-человечески: «26 октября — 27 октября» вместо «2026-10-26 —
           2026-10-27». В самих полях ответа они остаются в виде ГГГГ-ММ-ДД, их читает
           сохранение поездки. */
        if (data.checkin) {
            var datesEl = document.createElement('span');
            datesEl.className = 'found-dates';
            datesEl.textContent = humanDay(data.checkin) + ' — ' + humanDay(data.checkout);
            head.appendChild(document.createTextNode(' · '));
            head.appendChild(datesEl);
        }

        box2.appendChild(head);

        /* Вкладки партнёров. Рисуются только когда выдач две. */
        var tabs = document.createElement('div');
        tabs.className = 'cards-tabs';

        if (sources.length > 1) {
            box2.appendChild(tabs);
        }

        /* Сортировка и страницы. Поиск отдаёт до тридцати гостиниц на партнёра
           (ChatHotelSearch.HotelsPerAnswer), показываем по CARDS_PER_PAGE за раз, а
           остальные листаются кнопками. Новых запросов при листании и переключении
           вкладок нет: обе выдачи уже в браузере, перерисовывается только сетка. */
        var tools = document.createElement('div');
        tools.className = 'cards-tools';

        function sortButton(key, label) {
            var b = document.createElement('button');
            b.type = 'button';
            b.className = 'cards-sort' + (order === key ? ' on' : '');
            b.textContent = label;
            b.addEventListener('click', function () {
                if (order === key) { return; }
                order = key;
                page = 0;
                draw();
            });
            return b;
        }

        var grid = document.createElement('div');
        grid.className = 'cards';

        var pager = document.createElement('div');
        pager.className = 'cards-pager';

        /* Цена для сортировки — число из price_value (см. ChatSend.ashx). Гостиницы без
           цены уходят в конец при любом направлении: иначе при сортировке по возрастанию
           первыми встанут те, у кого цены нет вовсе, а это худший ответ на «подешевле». */
        function priceOf(h) {
            var v = h && h.price_value;
            return (typeof v === 'number' && v > 0) ? v : null;
        }

        /* Направление задаётся множителем, а сравнение целиком НЕ инвертируется: иначе
           вместе с ценами перевернулось бы и правило «без цены — в конец», и при
           сортировке «Дороже» сверху оказались бы гостиницы вообще без цены. */
        function byPrice(a, b, dir) {
            var x = priceOf(a), y = priceOf(b);
            if (x === null && y === null) { return 0; }
            if (x === null) { return 1; }
            if (y === null) { return -1; }
            return (x - y) * dir;
        }

        function sorted() {
            var copy = list().slice();
            if (order === 'price') {
                copy.sort(function (a, b) { return byPrice(a, b, 1); });
            } else if (order === 'price_desc') {
                copy.sort(function (a, b) { return byPrice(a, b, -1); });
            }
            return copy;
        }

        function buildCard(h) {
            var card = h.url ? document.createElement('a') : document.createElement('div');
            card.className = 'card';
            if (h.url) {
                card.href = h.url;
                card.target = '_blank';
                card.rel = 'nofollow noindex noopener noreferrer';
                card.addEventListener('click', function () {
                    aiClick();
                    travelYandexCardGoal(h.url);
                });
            }

            card.appendChild(buildGallery(h));

            var body = document.createElement('div');
            body.className = 'body';

            var nm = document.createElement('div');
            nm.className = 'nm';
            nm.textContent = h.name || 'Без названия';
            body.appendChild(nm);

            /* Звёзды — значками, а не числом: «★★★» читается с одного взгляда, а «3★»
               приходится разбирать. Больше пяти не рисуем: у части гостиниц партнёр
               присылает мусорное значение, и десяток звёзд распёр бы карточку. */
            var starCount = Math.max(0, Math.min(5, parseInt(h.stars, 10) || 0));

            if (starCount || h.type) {
                var kind = document.createElement('div');
                kind.className = 'kind';

                /* Звёзды своим элементом, а не одной строкой с типом: цвет у них свой, а
                   ::first-letter покрасил бы только первую. */
                if (starCount) {
                    var st = document.createElement('span');
                    st.className = 'stars';
                    st.textContent = new Array(starCount + 1).join('★');
                    st.title = starCount + '★';
                    kind.appendChild(st);
                }

                if (h.type) {
                    var tp = document.createElement('span');
                    tp.textContent = starCount ? (' · ' + h.type) : h.type;
                    kind.appendChild(tp);
                }

                body.appendChild(kind);
            }

            if (h.address) {
                var addr = document.createElement('div');
                addr.className = 'addr';
                addr.textContent = h.address;
                addr.title = h.address;
                body.appendChild(addr);
            }

            var bits = [];
            if (h.rating) { bits.push('оценка ' + h.rating); }
            if (h.distance || h.distance === 0) { bits.push(h.distance + ' км'); }

            if (bits.length) {
                var sub = document.createElement('div');
                sub.className = 'sub';
                sub.textContent = bits.join(' · ');
                body.appendChild(sub);
            }

            /* Нижняя строка карточки: цена слева, «На карте» справа. Отдельной
               обёрткой, а не двумя блоками подряд, — иначе кнопку не поставить в одну
               строку с ценой. */
            var foot = document.createElement('div');
            foot.className = 'foot';

            if (h.price) {
                var pr = document.createElement('div');
                pr.className = 'pr';
                pr.textContent = h.price;
                foot.appendChild(pr);
            }

            /* «На карте» — только когда у гостиницы есть координаты: без них наводить
               нечего, а кнопка, которая ничего не делает, хуже её отсутствия.

               Кнопка живёт ВНУТРИ ссылки на бронирование (вся карточка — это <a>),
               поэтому клик гасится обоими способами: preventDefault отменяет переход,
               stopPropagation не пускает событие к обработчику карточки, который считает
               уходы к партнёру. Без этого нажатие на карту засчиталось бы как переход на
               бронирование и открыло бы вкладку партнёра. */
            if (h.lat && h.lng) {
                var onMap = document.createElement('button');
                onMap.type = 'button';
                onMap.className = 'on-map';
                onMap.textContent = 'На карте';
                onMap.addEventListener('click', function (e) {
                    e.preventDefault();
                    e.stopPropagation();

                    if (!mapApi) { return; }

                    mapBox.scrollIntoView({ behavior: 'smooth', block: 'center' });
                    mapApi.focus(h.lat, h.lng);
                });
                foot.appendChild(onMap);
            }

            if (foot.firstChild) {
                body.appendChild(foot);
            }

            card.appendChild(body);
            return card;
        }

        /* Карта под карточками. Строится только когда есть что показывать: хотя бы одна
           гостиница с координатами. Без них карта была бы пустым серым полем.

           При смене вкладки перерисовывается: точки у партнёров разные, и оставить
           чужие было бы прямой неправдой. */
        var mapBox = document.createElement('div');
        mapBox.className = 'map';

        /* Приёмник, которым кнопка «На карте» просит навести карту. Появляется, когда
           карта построилась (ymaps грузится отдельно), и обнуляется на каждой
           перерисовке: карта создаётся заново, и прежний приёмник ведёт на выброшенную. */
        var mapApi = null;

        function drawTabs() {
            tabs.textContent = '';

            for (var i = 0; i < sources.length; i++) {
                (function (num) {
                    var b = document.createElement('button');
                    b.type = 'button';
                    b.className = 'cards-tab' + (num === at ? ' on' : '');
                    b.textContent = sources[num].name + ' · ' + sources[num].list.length;
                    b.addEventListener('click', function () {
                        if (num === at) { return; }
                        at = num;
                        page = 0;
                        draw();
                    });
                    tabs.appendChild(b);
                })(i);
            }
        }

        function draw() {
            var rows = sorted();
            var pages = Math.ceil(rows.length / CARDS_PER_PAGE);
            if (page > pages - 1) { page = Math.max(0, pages - 1); }

            countEl.textContent = 'Найдено ' + rows.length;

            if (sources.length > 1) { drawTabs(); }

            grid.textContent = '';
            var from = page * CARDS_PER_PAGE;
            var slice = rows.slice(from, from + CARDS_PER_PAGE);

            for (var i = 0; i < slice.length; i++) {
                grid.appendChild(buildCard(slice[i]));
            }

            /* Кнопки сортировки рисуются заново вместе с сеткой: у выбранной меняется
               вид, и проще перерисовать три кнопки, чем снимать класс с прежней. */
            tools.textContent = '';
            tools.appendChild(sortButton('distance', 'Ближе'));
            tools.appendChild(sortButton('price', 'Дешевле'));
            tools.appendChild(sortButton('price_desc', 'Дороже'));

            pager.textContent = '';
            if (pages > 1) {
                for (var p = 0; p < pages; p++) {
                    (function (num) {
                        var b = document.createElement('button');
                        b.type = 'button';
                        b.className = 'cards-page' + (num === page ? ' on' : '');
                        b.textContent = String(num + 1);
                        b.addEventListener('click', function () {
                            if (num === page) { return; }
                            page = num;
                            draw();
                            /* Прокрутка к началу блока: страница вторая и дальше иначе
                               открывается серединой, и человек не видит, что список
                               сменился. */
                            box2.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
                        });
                        pager.appendChild(b);
                    })(p);
                }
            }

            var dots = rows.filter(function (h) { return h.lat && h.lng; });

            mapBox.textContent = '';
            mapApi = null;

            if (dots.length) {
                mapBox.hidden = false;
                drawMap(mapBox, dots, data, function (api) { mapApi = api; });
            } else {
                mapBox.hidden = true;
            }
        }

        box2.appendChild(tools);
        box2.appendChild(grid);
        box2.appendChild(pager);
        box2.appendChild(mapBox);
        draw();

        wrap.appendChild(box2);
        pane.appendChild(wrap);

        /* Вниз НЕ прокручиваем: сразу за этим вызывающий показывает начало ответа
           (showTop), и прокрутка в конец сначала утянула бы переписку к последней
           карточке, а потом дёрнула обратно. */
    }

    /* ------------------------------------------------- дорога и сохранение поездки ---

       Рейсы, которые вернул поиск дороги (search_transport). Отдельным блоком над
       карточками жилья и по той же причине, что и они: помощник рассказывает словами, а
       данные показывает страница.

       Ссылок на покупку здесь нет намеренно: билетами мы не торгуем, и единственная
       честная ссылка — наше же расписание, где человек увидит все рейсы, а не восемь. */
    function addRoutes(data) {
        var list = data.routes || [];
        if (!list.length) { return; }

        var wrap = document.createElement('div');
        wrap.className = 'msg';

        var box2 = document.createElement('div');
        box2.className = 'bubble';
        box2.style.maxWidth = '100%';
        box2.style.width = '100%';

        var head = document.createElement('p');
        head.className = 'found';
        head.textContent = 'Как доехать: ' + (data.from || '') + ' — ' + (data.to || '') +
            (data.traveldate ? ', ' + data.traveldate : '');
        box2.appendChild(head);

        var rows = document.createElement('div');
        rows.className = 'routes';

        for (var i = 0; i < list.length; i++) {
            var r = list[i];

            var row = document.createElement('div');
            row.className = 'route';

            var when = document.createElement('span');
            when.className = 'route-when';
            when.textContent = (r.departure || '') + ' — ' + (r.arrival || '');
            row.appendChild(when);

            var what = document.createElement('span');
            what.className = 'route-what';
            what.textContent = [r.transport, r.number, r.carrier].filter(Boolean).join(' · ');
            row.appendChild(what);

            var meta = document.createElement('span');
            meta.className = 'route-meta';
            meta.textContent = [r.duration, r.transfers ? 'с пересадками' : '', r.price]
                .filter(Boolean).join(' · ');
            row.appendChild(meta);

            rows.appendChild(row);
        }

        box2.appendChild(rows);

        if (data.raspPage) {
            var all = document.createElement('a');
            all.className = 'route-all';
            all.href = data.raspPage;
            all.textContent = 'Все рейсы на этот день';
            box2.appendChild(all);
        }

        wrap.appendChild(box2);
        pane.appendChild(wrap);
    }

    /* Кнопка «Сохранить поездку». Показывается только вошедшему (про вход сообщает
       подвал сайта, см. window.hotel24Account) и только когда есть что сохранять:
       найденное жильё, рейсы или хотя бы город с датами.

       Сохраняется СНИМОК находки, а не ссылка на переписку: переписка живёт в браузере и
       пропадает с вкладкой, а план должен пережить её. */
    function addSaveTrip(data) {
        var account = window.hotel24Account;
        if (!account || !account.fk) { return; }

        /* Обе выдачи разом: человек мог смотреть любую вкладку, и план должен помнить
           то же, что он видел. */
        var hotels = (data.hotels || []).concat(data.hotelsAlt || []);
        var routes = data.routes || [];
        if (!hotels.length && !routes.length) { return; }

        var wrap = document.createElement('div');
        wrap.className = 'msg';

        var box2 = document.createElement('div');
        box2.className = 'bubble';

        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'trip-save';
        btn.textContent = 'Сохранить поездку';
        box2.appendChild(btn);

        var note = document.createElement('span');
        note.className = 'trip-note';
        box2.appendChild(note);

        btn.addEventListener('click', function () {
            btn.disabled = true;
            note.textContent = 'сохраняем…';

            var where = data.to || data.city || '';
            var title = (data.from ? data.from + ' — ' : '') + where;

            /* Даты в подписи человеческие: 14.11, а не 2026-11-14. В самих полях плана
               они остаются в виде ГГГГ-ММ-ДД — их читает база. */
            function shortDay(iso) {
                var m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || '');
                return m ? (m[3] + '.' + m[2]) : (iso || '');
            }

            if (data.checkin && data.checkout) {
                title += ', ' + shortDay(data.checkin) + ' — ' + shortDay(data.checkout);
            } else if (data.traveldate) {
                title += ', ' + shortDay(data.traveldate);
            }

            /* В снимок кладём ровно то, что показано на экране: названия, цены и время в
               том виде, в каком их видел человек.

               У гостиниц — только три поля, которые читает страница поездки (см. Trip.aspx:
               ссылка, название, цена). Фотографии, координаты и прочее туда не идут: поиск
               отдаёт до тридцати гостиниц, с галереями снимок перевалил бы за потолок
               MaxSnapshotLength (65536), а обрезанный JSON страница поездки молча не
               разберёт — план сохранился бы без жилья. */
            var slim = hotels.map(function (h) {
                return { name: h.name, price: h.price, url: h.url };
            });

            var snapshot = JSON.stringify({ routes: routes, hotels: slim });

            var body = 'action=save' +
                '&fk=' + encodeURIComponent(account.fk) +
                '&title=' + encodeURIComponent(title) +
                '&from=' + encodeURIComponent(data.from || '') +
                '&to=' + encodeURIComponent(where) +
                '&traveldate=' + encodeURIComponent(data.traveldate || '') +
                '&checkin=' + encodeURIComponent(data.checkin || '') +
                '&checkout=' + encodeURIComponent(data.checkout || '') +
                '&reply=' + encodeURIComponent(data.reply || '') +
                '&snapshot=' + encodeURIComponent(snapshot);

            var x = new XMLHttpRequest();
            x.open('POST', '/trips.ashx', true);
            x.setRequestHeader('Content-Type', 'application/x-www-form-urlencoded');
            x.onload = function () {
                var answer = null;
                try { answer = JSON.parse(x.responseText); } catch (e) { }

                if (answer && answer.ok && answer.url) {
                    note.innerHTML = '';
                    btn.textContent = 'Поездка сохранена';

                    var open = document.createElement('a');
                    open.href = answer.url;
                    open.textContent = 'Открыть';
                    note.appendChild(open);
                    return;
                }

                btn.disabled = false;
                btn.textContent = 'Сохранить поездку';
                note.textContent = (answer && answer.message) ? answer.message : 'сохранить не получилось';
            };
            x.onerror = function () {
                btn.disabled = false;
                note.textContent = 'сохранить не получилось';
            };
            x.send(body);
        });

        wrap.appendChild(box2);
        pane.appendChild(wrap);
    }

    /* ------------------------------------------------------------------ карта ---
       Карта Яндекса под карточками: где именно стоят найденные гостиницы.

       Загружается по требованию, с первого же ответа с координатами, и один раз на всю
       страницу. Грузить её вместе со страницей нельзя: это изрядный сторонний скрипт, а
       до первого поиска он не нужен вовсе — человек может просто поговорить.

       Ключ и адрес API те же, что у карты на карточке гостиницы (map-fullscreen-yandex.js).
       Второго ключа заводить незачем, да и CSP в web.config пускает именно этот адрес. */
    var YMAPS_SRC = 'https://api-maps.yandex.ru/2.1?&coordorder=latlong&lang=ru-RU' +
                    '&apikey=f4c1980d-6b6d-4195-adb1-cadd74595273&csp=true';

    var ymapsPromise = null;

    function loadYmaps() {
        if (ymapsPromise) { return ymapsPromise; }

        ymapsPromise = new Promise(function (resolve, reject) {
            if (window.ymaps) { window.ymaps.ready(resolve); return; }

            var script = document.createElement('script');
            script.src = YMAPS_SRC;
            script.onload = function () { window.ymaps.ready(resolve); };
            script.onerror = reject;
            document.head.appendChild(script);
        });

        return ymapsPromise;
    }

    /* Метка с ценой, как на карте выдачи: цена — то, ради чего в карту и смотрят.
       Цены нет — показываем название, чтобы метка не была безымянной точкой. */
    function mapLabel(hotel) {
        if (hotel.price) { return String(hotel.price).replace(/^от\s+/i, ''); }
        return hotel.name || '';
    }

    /* onReady — необязательный обработчик: получает приёмник, которым карточка просит
       навести карту на свою гостиницу (кнопка «На карте», см. addCards). Отдельным
       вызовом, а не возвратом из функции: карта создаётся после загрузки ymaps, то есть
       уже за пределами этого вызова. */
    function drawMap(box, dots, data, onReady) {
        loadYmaps().then(function () {
            var map = new ymaps.Map(box, {
                center: [data.centerLat || dots[0].lat, data.centerLng || dots[0].lng],
                zoom: 13,
                controls: ['zoomControl']
            }, {
                /* Прокрутка колесом выключена намеренно: карта стоит посреди переписки,
                   и колесо должно листать её, а не приближать карту. Пальцем на телефоне
                   карта двигается как обычно. */
                suppressMapOpenBlock: true
            });

            map.behaviors.disable('scrollZoom');

            var marks = [];

            for (var i = 0; i < dots.length; i++) {
                var hotel = dots[i];

                var mark = new ymaps.Placemark([hotel.lat, hotel.lng], {
                    iconContent: mapLabel(hotel),
                    hintContent: hotel.name || ''
                }, {
                    preset: 'islands#blueStretchyIcon'
                });

                /* Переход по метке — на ту же страницу брони, что и у карточки.
                   Замыкание на отдельной переменной: без неё все метки вели бы на
                   последнюю гостиницу списка. */
                if (hotel.url) {
                    (function (url) {
                        mark.events.add('click', function () {
                            aiClick();
                            window.open(url, '_blank', 'noopener,noreferrer');
                        });
                    })(hotel.url);
                }

                map.geoObjects.add(mark);
                marks.push({ lat: hotel.lat, lng: hotel.lng, mark: mark });
            }

            /* Показываем все метки разом. Одна метка — границами не пользуемся: они
                 выродились бы в точку, и карта прыгнула бы на предельное приближение. */
            if (dots.length > 1) {
                map.setBounds(map.geoObjects.getBounds(), {
                    checkZoomRange: true,
                    zoomMargin: 30
                });
            }

            if (typeof onReady === 'function') {
                var litUp = null;
                var litTimer = null;

                /* Навести карту на одну гостиницу: подвинуть центр и подсветить метку.
                   Подсветка цветом, а не балуном: содержимое балуна — это HTML, а
                   название и адрес приходят от партнёра, и собирать из них разметку
                   ради подсказки незачем. */
                onReady({
                    focus: function (lat, lng) {
                        var found = null;

                        for (var j = 0; j < marks.length; j++) {
                            if (marks[j].lat === lat && marks[j].lng === lng) {
                                found = marks[j].mark;
                                break;
                            }
                        }

                        map.setCenter([lat, lng], 16, { duration: 300 });

                        if (!found) { return; }

                        if (litTimer) { clearTimeout(litTimer); }

                        /* Прежняя подсветка снимается всегда: иначе после второй кнопки
                           на карте горели бы две метки. */
                        if (litUp && litUp !== found) {
                            litUp.options.set('preset', 'islands#blueStretchyIcon');
                        }

                        found.options.set('preset', 'islands#redStretchyIcon');
                        litUp = found;

                        litTimer = setTimeout(function () {
                            found.options.set('preset', 'islands#blueStretchyIcon');
                            if (litUp === found) { litUp = null; }
                        }, 4000);
                    }
                });
            }
        }, function () {
            /* Не загрузилась — говорим словами. Серый прямоугольник молча выглядел бы
               как поломка страницы. */
            var fail = document.createElement('div');
            fail.className = 'map-fail';
            fail.textContent = 'Карта не загрузилась.';
            box.appendChild(fail);
        });
    }

    /* Адрес картинки подставляем стилем, а не в разметку: так он не может стать ни тегом,
       ни обработчиком события, что бы ни пришло с той стороны. Кавычки и обратные косые
       из адреса вырезаются — иначе строкой можно было бы выйти за пределы url(). */
    function cssUrl(src) {
        return 'url("' + String(src).replace(/["\\]/g, '') + '")';
    }

    /* Галерея фотографий одной гостиницы: лента кадров, стрелки, точки.

       Листается прокруткой самого браузера (CSS scroll-snap), а не переключением
       прозрачности, как было раньше. Так на телефоне получается настоящий свайп — с
       инерцией, подтягиванием к ближайшему кадру и реакцией на полпальца, — и всё это
       делает браузер, а не наш код. Мышью лента тащится вручную: прокрутку колесом
       поперёк умеют не все, и без этого на рабочем столе остались бы одни стрелки.

       Картинка подгружается ТОЛЬКО когда кадр показывают (и ещё соседний — чтобы при
       свайпе не выезжала пустота). Восемь карточек по шесть фото это сорок восемь
       запросов, и грузить их все разом ради тех двух, что посмотрят, — впустую
       потраченный трафик посетителя.

       Один кадр — ни стрелок, ни точек: листать нечего. */
    function buildGallery(h) {
        var shots = (h.images && h.images.length) ? h.images : (h.image ? [h.image] : []);

        var gal = document.createElement('div');
        gal.className = 'gal';

        if (!shots.length) { return gal; }

        var track = document.createElement('div');
        track.className = 'track';

        var slides = [];

        for (var i = 0; i < shots.length; i++) {
            var slide = document.createElement('div');
            slide.className = 'slide';
            /* Своё перетаскивание у картинки отнимаем: иначе мышь уносит не ленту, а
               призрак картинки, и ни один сдвиг не доходит до нас. */
            slide.addEventListener('dragstart', function (e) { e.preventDefault(); });
            track.appendChild(slide);
            slides.push(slide);
        }

        gal.appendChild(track);

        var dots = null;

        if (shots.length > 1) {
            dots = document.createElement('div');
            dots.className = 'gdots';

            for (var k = 0; k < shots.length; k++) {
                dots.appendChild(document.createElement('i'));
            }

            gal.appendChild(dots);
        }

        var at = -1;

        function load(index) {
            if (index < 0 || index >= slides.length) { return; }
            if (slides[index].style.backgroundImage) { return; }
            slides[index].style.backgroundImage = cssUrl(shots[index]);
        }

        /* Какой кадр сейчас перед глазами — считаем по прокрутке, а не помним отдельно:
           листать могут и пальцем, мимо нашего кода, и своя память разошлась бы с
           действительностью на первом же свайпе. */
        function current() {
            var w = track.clientWidth || 1;
            var index = Math.round(track.scrollLeft / w);
            if (index < 0) { index = 0; }
            if (index > slides.length - 1) { index = slides.length - 1; }
            return index;
        }

        function mark() {
            var index = current();
            if (index === at) { return; }
            at = index;

            load(index);
            load(index + 1);
            load(index - 1);

            if (dots) {
                for (var d = 0; d < dots.children.length; d++) {
                    dots.children[d].className = (d === at) ? 'on' : '';
                }
            }
        }

        function go(index, smooth) {
            var last = slides.length - 1;
            /* По кругу: со последнего кадра стрелка "вперёд" возвращает к первому.
               Так же вела себя прежняя галерея, и терять это из-за смены устройства
               незачем. */
            if (index < 0) { index = last; }
            if (index > last) { index = 0; }

            load(index);

            var left = index * track.clientWidth;

            if (smooth && track.scrollTo) {
                track.scrollTo({ left: left, behavior: 'smooth' });
            } else {
                track.scrollLeft = left;
            }
        }

        /* Прокрутка сыплется десятками событий в секунду. Считаем не чаще кадра
           отрисовки: больше незачем, а точки и так обновятся вовремя. */
        var ticking = false;

        track.addEventListener('scroll', function () {
            if (ticking) { return; }
            ticking = true;
            requestAnimationFrame(function () { ticking = false; mark(); });
        });

        if (shots.length > 1) {
            gal.appendChild(makeArrow('l', '‹', function () { go(current() - 1, true); }));
            gal.appendChild(makeArrow('r', '›', function () { go(current() + 1, true); }));
            addDragging(track);
        }

        mark();
        load(0);

        return gal;
    }

    /* Перетаскивание ленты мышью. На сенсорном экране не нужно вовсе — там листает сам
       браузер, и вмешиваться в это значит испортить инерцию, — поэтому берём только
       события мыши и пера (pointerType).

       Главная тонкость: карточка целиком это ССЫЛКА. Без оглядки на сдвиг каждое
       перетаскивание заканчивалось бы переходом на сайт партнёра. Поэтому после
       заметного сдвига ближайшее нажатие гасится. */
    /* iPhone или iPad. Новые iPad притворяются маками, поэтому вторая проверка: у
       настольного Safari maxTouchPoints нулевой. */
    function isApple() {
        var ua = navigator.userAgent || '';

        if (/iPad|iPhone|iPod/.test(ua)) { return true; }

        return navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1;
    }

    /* Safari ли это на устройстве Apple. Chrome, Яндекс.Браузер, Firefox и Edge на
       iPhone — это тот же WebKit в чужой обёртке, и распознавание речи в них работает
       не всегда: обёртка может не спросить разрешение вовсе. Узнаём по тому, что все
       они дописывают в строку браузера свою метку. */
    function appleSafari() {
        var ua = navigator.userAgent || '';

        return isApple() && !/CriOS|FxiOS|EdgiOS|OPiOS|YaBrowser|YaSearchBrowser|DuckDuckGo/.test(ua);
    }

    /* Куда нажимать, чтобы дать доступ. На телефоне адресной строки со значком нет, и
       прежний текст про неё человека только путал. */
    function howToAllow() {
        if (!isApple()) { return 'Разрешение выдаётся значком в адресной строке.'; }

        if (!appleSafari()) {
            return 'Разрешение выдаётся в меню браузера, в настройках для этого сайта.';
        }

        return 'В Safari: «аА» слева в адресной строке → «Настройки для веб-сайта» → ' +
               '«Микрофон» → «Разрешить». Если один раз отказали, второй раз Safari уже не спросит.';
    }

    /* Отказала служба распознавания, а не микрофон. На технике Apple у этого две
       обычные причины, и порядок в ответе важен: сначала то, что человек может
       сделать прямо сейчас, а не то, что вернее по существу.

       Не Safari — значит почти наверняка дело в браузере, и советовать копаться в
       настройках диктовки бессмысленно: включит и всё равно не заработает. Поэтому
       там первой строкой идёт "откройте в Safari", и только она.

       Проверено живьём: в Яндекс Браузере на iPhone приходит ровно этот отказ. */
    function whyNoService() {
        if (!isApple()) { return 'Попробуйте ещё раз позже.'; }

        /* Про Safari больше не отсылаем: в стороннем браузере на iPhone голос теперь
           работает через запись со своей расшифровкой, и до этого сообщения дело там
           просто не доходит. Остаётся Safari, где причина одна — выключенная диктовка. */
        return 'Включите диктовку: «Настройки» → «Основные» → «Клавиатура» → ' +
               '«Включить диктовку». Без неё распознавание речи на iPhone не работает.';
    }

    function addDragging(track) {
        if (!window.PointerEvent) { return; }

        var dragging = false;
        var startX = 0;
        var startLeft = 0;
        var moved = 0;

        track.addEventListener('pointerdown', function (e) {
            if (e.pointerType === 'touch' || e.button !== 0) { return; }

            dragging = true;
            moved = 0;
            startX = e.clientX;
            startLeft = track.scrollLeft;
            track.classList.add('drag');

            /* Захват указателя — не украшение. Без него браузер на первом же сдвиге
               решает, что начинается его собственное действие (выделение, перетаскивание
               картинки), и присылает pointercancel: события до нас больше не доходят, и
               лента не двигается вовсе. Проверено — ровно так и было.

               preventDefault здесь же, по той же причине: гасит начало выделения. */
            try { track.setPointerCapture(e.pointerId); } catch (err) { /* и ладно */ }
            e.preventDefault();
        });

        track.addEventListener('pointermove', function (e) {
            if (!dragging) { return; }

            var dx = e.clientX - startX;
            if (Math.abs(dx) > moved) { moved = Math.abs(dx); }

            track.scrollLeft = startLeft - dx;
            e.preventDefault();
        });

        function release() {
            if (!dragging) { return; }
            dragging = false;
            track.classList.remove('drag');

            /* Прилипание вернулось — доводим до ближайшего кадра сами: браузер сделает
               это только при своей прокрутке, а мы двигали ленту руками. */
            var w = track.clientWidth || 1;
            var index = Math.round(track.scrollLeft / w);

            if (track.scrollTo) {
                track.scrollTo({ left: index * w, behavior: 'smooth' });
            } else {
                track.scrollLeft = index * w;
            }
        }

        track.addEventListener('pointerup', release);
        track.addEventListener('pointercancel', release);

        /* pointerleave НЕ слушаем: с захватом указателя он приходит и когда мышь просто
           вышла за край ленты, а тащить при этом не перестали. Отпускание ловится по
           pointerup, который с захватом придёт в любом случае. */

        /* Тащили, а не ткнули — переход по карточке отменяем. Проверка идёт на всплытии
           до самой ссылки, поэтому достаточно одного обработчика на ленте. */
        track.addEventListener('click', function (e) {
            if (moved > 6) {
                e.preventDefault();
                e.stopPropagation();
                moved = 0;
            }
        }, true);
    }

    /* Запасной голосовой ввод: записываем звук сами, расшифровку просим у сайта.

       Включается там, где распознавания в браузере нет (Firefox) или где оно есть, но
       не работает (любой браузер на iPhone, кроме Safari). Снаружи ведёт себя так же,
       как распознавание: то же нажатие, та же красная кнопка, тот же текст в поле.

       Отличие, которое видно человеку: текст появляется не во время речи, а после
       остановки — записать, отправить и расшифровать мгновенно нельзя. Поэтому на время
       расшифровки кнопка показывает ожидание, а отправка сообщения придерживается: иначе
       можно было бы отправить пустое поле за миг до того, как в него ляжет текст.

       Запись уходит одним куском сырым телом запроса — см. voicetotext.ashx, там
       объяснено, почему не multipart. */
    function buildRecorder() {
        var stream = null;
        var recorder = null;
        var chunks = [];
        var on = false;         /* идёт запись */
        var sending = false;    /* идёт расшифровка */
        var limitTimer = 0;

        /* Слежение за громкостью — ради остановки по тишине (см. listen). */
        var audioCtx = null;
        var meter = null;
        var meterTimer = 0;
        var heard = false;      /* речь уже была: до неё тишина ничего не значит */
        var quietSince = 0;

        /* Сколько тишины считать концом фразы. Полторы секунды: меньше — режет на
           паузах между словами, больше — человек успевает решить, что сломалось. */
        var QUIET_MS = 1500;

        /* Порог громкости, выше которого считаем, что говорят. Берём размах сигнала
           от середины: тишина в микрофоне это не ноль, а слабый шум. */
        var LOUD = 0.045;

        /* Тот же предел, что у распознавания: забытый включённым микрофон не должен
           остаться включённым навсегда. Здесь он ещё и про деньги — расшифровка
           длинной записи стоит дороже. */
        var MAX_MS = 120000;

        function paint() {
            micBtn.classList.toggle('on', on);
            micBtn.classList.toggle('wait', sending);
            micBtn.setAttribute('aria-pressed', on ? 'true' : 'false');

            var label = on ? 'Остановить запись' : (sending ? 'Расшифровываю…' : 'Голосовой ввод');
            micBtn.setAttribute('aria-label', label);
            micBtn.title = label;
            micBtn.disabled = sending;
        }

        /* Остановка по тишине.

           Зачем: на этом пути текст появляется не во время речи, а после остановки —
           распознаётся уже отправленная запись. Заставлять человека нажимать "стоп"
           руками незачем: сказал и молчит — значит договорил.

           Как: слушаем громкость через Web Audio. Пока речи не было, тишина ничего не
           значит (человек собирается с мыслями) — отсчёт начинается только после
           первого громкого куска. Полторы секунды тишины после этого — конец фразы.

           Если Web Audio нет или он не завёлся, всё работает как раньше, просто
           останавливать придётся нажатием: это запасное удобство, а не опора. */
        function listen(s) {
            var Ctx = window.AudioContext || window.webkitAudioContext;
            if (!Ctx) { return; }

            try {
                audioCtx = new Ctx();

                /* На iPhone звуковой движок просыпается только по нажатию. Мы и так
                   внутри него, но попросить резерв не мешает. */
                if (audioCtx.resume) { audioCtx.resume(); }

                meter = audioCtx.createAnalyser();
                meter.fftSize = 1024;
                audioCtx.createMediaStreamSource(s).connect(meter);
            } catch (err) {
                audioCtx = null;
                meter = null;
                return;
            }

            var data = new Uint8Array(meter.fftSize);

            meterTimer = setInterval(function () {
                if (!on || !meter) { return; }

                meter.getByteTimeDomainData(data);

                /* Размах сигнала: насколько далеко он уходит от середины (128). Это
                   грубо, но для "говорят или молчат" грубого и достаточно. */
                var peak = 0;

                for (var i = 0; i < data.length; i++) {
                    var d = Math.abs(data[i] - 128) / 128;
                    if (d > peak) { peak = d; }
                }

                var now = Date.now();

                /* Тот же замер идёт в вид кнопки: столбики пляшут по настоящему голосу,
                   а не по таймеру. Класс live переключает их с собственной анимации на
                   высоту из --lvl, см. стили. */
                micBtn.classList.add('live');
                micBtn.style.setProperty('--lvl', Math.min(1, peak * 3).toFixed(2));

                if (peak >= LOUD) {
                    heard = true;
                    quietSince = 0;
                    return;
                }

                /* Речи ещё не было — молчание ничего не значит: человек собирается с
                   мыслями, и обрывать его на этом было бы хуже, чем ждать. */
                if (!heard) { return; }

                if (!quietSince) { quietSince = now; return; }

                if (now - quietSince >= QUIET_MS) { stop(); }
            }, 150);
        }

        function release() {
            if (limitTimer) { clearTimeout(limitTimer); limitTimer = 0; }
            if (meterTimer) { clearInterval(meterTimer); meterTimer = 0; }

            meter = null;
            heard = false;
            quietSince = 0;

            micBtn.classList.remove('live');
            micBtn.style.removeProperty('--lvl');

            if (audioCtx) {
                try { if (audioCtx.close) { audioCtx.close(); } } catch (err) { /* и ладно */ }
                audioCtx = null;
            }

            if (stream) {
                try {
                    var tracks = stream.getTracks ? stream.getTracks() : [];
                    for (var i = 0; i < tracks.length; i++) { tracks[i].stop(); }
                } catch (err) { /* отпускать нечего */ }
            }

            stream = null;
            recorder = null;
        }

        function start() {
            if (on || sending) { return; }

            navigator.mediaDevices.getUserMedia({ audio: true }).then(function (s) {
                stream = s;
                chunks = [];

                try {
                    recorder = new MediaRecorder(s);
                } catch (err) {
                    release();
                    add('Не удалось начать запись.', 'err');
                    return;
                }

                recorder.ondataavailable = function (e) {
                    if (e.data && e.data.size > 0) { chunks.push(e.data); }
                };

                recorder.onstop = function () {
                    var type = (recorder && recorder.mimeType) || 'audio/webm';
                    var blob = new Blob(chunks, { type: type });

                    release();
                    on = false;

                    /* Щелчок вместо речи расшифровывать незачем — и платить за него тоже.
                       Тот же порог стоит и на сервере (MinBytes), здесь он только бережёт
                       лишний запрос. */
                    if (blob.size < 512) { paint(); return; }

                    sending = true;
                    paint();
                    transcribe(blob);
                };

                recorder.start();
                on = true;
                heard = false;
                quietSince = 0;

                /* Поле очищается здесь, когда запись уже пошла, а не по нажатию: откажи
                   браузер в микрофоне — набранное руками осталось бы стёртым ни за что. */
                box.value = '';
                grow();

                paint();
                listen(s);

                limitTimer = setTimeout(function () { stop(); }, MAX_MS);
            }, function (err) {
                var name = err && err.name;

                if (name === 'NotFoundError' || name === 'DevicesNotFoundError') {
                    add('Микрофон не найден.', 'err');
                } else if (name === 'NotAllowedError' || name === 'PermissionDeniedError' ||
                           name === 'SecurityError') {
                    add('Доступ к микрофону запрещён. ' + howToAllow(), 'err');
                } else {
                    add('Не удалось включить микрофон.', 'err');
                }
            });
        }

        function stop() {
            if (!on || !recorder) { return; }

            try {
                recorder.stop();   /* дальше onstop: он и соберёт запись */
            } catch (err) {
                release();
                on = false;
                paint();
            }
        }

        function transcribe(blob) {
            var xhr = new XMLHttpRequest();
            xhr.open('POST', VOICE_API, true);

            /* Тип записи уезжает заголовком: по нему на сервере выбирается имя файла для
               расшифровщика, а он узнаёт формат и по расширению тоже. */
            xhr.setRequestHeader('Content-Type', blob.type || 'audio/webm');

            xhr.onreadystatechange = function () {
                if (xhr.readyState !== 4) { return; }

                sending = false;
                paint();

                var data = null;
                try { data = JSON.parse(xhr.responseText); } catch (e) { data = null; }

                if (!data) {
                    add('Расшифровка не удалась (код ' + xhr.status + ').', 'err');
                    return;
                }

                if (data.error) {
                    add(data.error, 'err');
                    if (data.detail) { add(data.detail, 'err'); }
                    return;
                }

                if (!data.text) { add('Ничего не расслышал.', 'err'); return; }

                put(data.text);
            };

            xhr.onerror = function () {
                sending = false;
                paint();
                add('Не удалось отправить запись.', 'err');
            };

            xhr.send(blob);
        }

        /* Расшифрованное дописывается к тому, что в поле уже есть, — с пробелом, если
           надо. Поле не затирается: человек мог что-то набрать руками до или во время
           записи, и терять это нельзя. */
        function put(text) {
            var head = box.value;

            if (head && !/\s$/.test(head)) { head += ' '; }

            box.value = head + text;
            grow();
            box.focus();
        }

        micBtn.hidden = false;
        paint();

        micBtn.addEventListener('click', function () {
            if (on) { stop(); } else { start(); }
        });

        window.addEventListener('pagehide', function () {
            if (on && recorder) { try { recorder.stop(); } catch (err) { /* и ладно */ } }
            release();
        });

        return {
            supported: true,
            stop: stop,
            /* Пока идёт запись или расшифровка, отправку придерживаем: текст ещё не в
               поле, и отправилось бы пустое или недописанное. */
            busy: function () { return on || sending; },
            enable: function (flag) { micBtn.disabled = !flag || sending; }
        };
    }

    /* Стрелка галереи. Переход по карточке гасится здесь: карточка это ссылка, и без
       preventDefault нажатие на стрелку уводило бы на сайт партнёра вместо листания. */
    function makeArrow(side, glyph, onClick) {
        var arr = document.createElement('span');
        arr.className = 'arr ' + side;
        arr.textContent = glyph;
        arr.setAttribute('role', 'button');
        arr.setAttribute('aria-label', side === 'l' ? 'Предыдущее фото' : 'Следующее фото');

        arr.addEventListener('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            onClick();
        });

        return arr;
    }

    /* "Отправить" показывается, только когда есть что отправлять.
       Вызывается из grow(), а не своим обработчиком на input, потому что grow —
       единственное место, через которое проходит ЛЮБОЕ изменение поля: набор с
       клавиатуры, очистка после отправки и текст, пришедший голосом. Отдельный
       обработчик на input двух последних не увидел бы — input при изменении
       value из кода не срабатывает, и кнопка осталась бы висеть над пустым полем. */
    function syncSend() {
        var empty = box.value.trim().length === 0;

        sendBtn.hidden = empty;

        /* Пометка на строке ввода: по ней стили решают, «дышать» микрофону или нет.
           Делать это селектором нельзя — в CSS нет способа спросить «пусто ли поле».

           Имя row-idle, а НЕ empty: страница подключает site.css, а там класс empty уже
           занят — он даёт padding 4rem сверху и снизу. Строка ввода от него вырастала
           втрое (233 пикселя вместо 81), и между перепиской и полем зияла пустота.
           Любое общеупотребительное имя здесь теперь рискованно по той же причине. */
        if (box.parentNode && box.parentNode.classList) {
            box.parentNode.classList.toggle('row-idle', empty);
        }
    }

    /* Поставить начало узла к верху окна переписки.

       Считаем через getBoundingClientRect, а не offsetTop: offsetTop отмеряется от
       ближайшего позиционированного предка, а он здесь не окно прокрутки, и смещение
       вышло бы чужим. Прокрутка сама упрётся в предел, если ответ короткий и места
       под ним нет. */
    function showTop(row) {
        if (!row) { return; }

        var shift = row.getBoundingClientRect().top - log.getBoundingClientRect().top;

        log.scrollTop = log.scrollTop + shift - 8;
    }

    function grow() {
        box.style.height = 'auto';
        box.style.height = Math.min(box.scrollHeight, 176) + 'px';
        syncSend();
    }

    /* ---------------------------------------------------------------- молчание ---
       Долгая тишина после ответа — подсказка, а не брошенная переписка.

       Человек прочитал ответ и молчит: то ли всё нашлось, то ли он не знает, что ещё
       можно попросить. Через NUDGE_MS в переписку падает короткая строка о том, что
       поиск можно поправить. Это НЕ ответ модели: текст свой, заранее написанный, и
       к площадке за ним никто не ходит — тишина не должна стоить денег.

       В history подсказка тоже не кладётся. Иначе модель увидела бы её своей репликой
       и в следующем ответе пересказывала бы собственное приглашение.

       Подсказок три, по одной после ответа, и всегда по порядку: четвёртый раз человека
       уже не подталкивают, а дёргают. Любое действие — ввод, отправка, микрофон —
       таймер снимает: подсказка нужна молчащему, а не занятому. */
    var NUDGE_MS = 90000;

    var NUDGE_TEXTS = [
        'Если нужно другое — другие даты, район или подешевле, — просто напишите.',
        'Могу поискать в другом городе или ближе к центру. Скажите, что поправить.',
        'Ещё могу показать варианты подороже и получше или, наоборот, самые дешёвые.'
    ];

    var nudgeTimer = null;
    var nudgeAt = 0;

    function cancelNudge() {
        if (nudgeTimer) { clearTimeout(nudgeTimer); nudgeTimer = null; }
    }

    function planNudge() {
        cancelNudge();

        if (nudgeAt >= NUDGE_TEXTS.length) { return; }

        nudgeTimer = setTimeout(function () {
            nudgeTimer = null;

            /* Условия проверяются в момент срабатывания, а не при постановке: за полторы
               минуты человек мог начать набирать вопрос или нажать микрофон. */
            if (busy || box.value.trim() ||
                (micBtn && (micBtn.classList.contains('on') || micBtn.classList.contains('wait')))) {
                return;
            }

            add(NUDGE_TEXTS[nudgeAt], 'tip');
            nudgeAt++;
        }, NUDGE_MS);
    }

    function send() {
        if (busy) { return; }

        /* Идёт запись или расшифровка — отправлять рано: текста в поле ещё нет. */
        if (voice.busy()) { return; }

        cancelNudge();

        /* Останавливаем запись ДО чтения поля: пока микрофон слушает, в поле лежит и
           предположение распознавателя, а stop() оставляет там только окончательное.
           Без этого отправилось бы недослушанное слово. */
        voice.stop();

        var text = box.value.trim();
        if (!text) { return; }

        add(text, 'me');
        history.push({ role: 'user', text: text });

        box.value = '';
        grow();

        busy = true;
        sendBtn.disabled = true;
        voice.enable(false);
        var stopWaiting = startWaiting();

        var xhr = new XMLHttpRequest();
        xhr.open('POST', API, true);
        xhr.setRequestHeader('Content-Type', 'application/json; charset=utf-8');

        xhr.onreadystatechange = function () {
            if (xhr.readyState !== 4) { return; }

            busy = false;
            sendBtn.disabled = false;
            voice.enable(true);
            stopWaiting();

            var data = null;
            try { data = JSON.parse(xhr.responseText); } catch (e) { data = null; }

            if (!data) {
                add('Сервер ответил непонятно (код ' + xhr.status + ').', 'err');
                return;
            }

            if (data.error) {
                add(data.error, 'err');
                return;
            }

            /* Названия в тексте превращаются в ссылки по обеим выдачам: модель видит
               список одного партнёра, но человек читает реплику рядом с вкладками, и
               название из любой из них должно становиться ссылкой. */
            var replyRow = add(data.reply, '', (data.hotels || []).concat(data.hotelsAlt || []));
            addRoutes(data);
            addCards(data);
            addSaveTrip(data);

            /* Показываем НАЧАЛО ответа, а не его хвост. Переписка прокручена вниз, и
               длинный ответ с карточками иначе открывался бы на последней карточке —
               читать приходилось бы, отматывая назад. */
            showTop(replyRow);
            /* В историю ответ кладём ТОЛЬКО после удачи: иначе переписка наполнялась бы
               сообщениями об ошибках, и модель отвечала бы уже на них.

               Карточки в историю НЕ идут: модель и так получила сводку находки через
               инструмент, а повтор съел бы токены и дал бы ей повод пересказать цены. */
            history.push({ role: 'assistant', text: data.reply });

            /* Человек прочитал ответ. Если он надолго замолчит — подскажем, что ещё
               можно попросить, см. planNudge. */
            planNudge();
        };

        xhr.onerror = function () {
            busy = false;
            sendBtn.disabled = false;
            voice.enable(true);
            stopWaiting();
            add('Не удалось связаться с сервером.', 'err');
        };

        xhr.send(JSON.stringify({ messages: history }));
    }

    /* ------------------------------------------------------------------ голос ---
       Голосовой ввод через Web Speech API. Один и тот же код работает в Chrome,
       Edge, Opera, Яндекс.Браузере, Samsung Internet и Safari (macOS и iOS 14.5+),
       но у каждого свои повадки, и почти весь код ниже — именно про них, а не про
       само распознавание.

       Отдельно про iPhone и iPad, потому что там отказывает чаще всего. Распознавание
       есть с iOS 14.5, но держится на двух условиях, которых нет больше нигде: в
       системе должна быть включена диктовка («Настройки» → «Основные» → «Клавиатура» →
       «Включить диктовку»), и надёжно это работает в Safari. Chrome, Яндекс.Браузер,
       Firefox и Edge на iPhone — тот же WebKit в чужой обёртке, и обёртка не всегда
       спрашивает разрешение на микрофон. Поэтому сообщения об отказе разведены по
       причинам: см. howToAllow и whyNoService.

       Там, где этого способа нет или он не работает — Firefox, любой браузер на
       iPhone кроме Safari, — страница записывает звук сама и отправляет на расшифровку
       (см. buildRecorder и voicetotext.ashx). Кнопка одна и та же, разница видна только
       в том, что текст появляется не во время речи, а после остановки.

       Распознавание у всех перечисленных браузеров идёт НЕ на устройстве: звук
       уходит на серверы производителя браузера. Для служебной страницы это
       приемлемо, но знать об этом надо. */
    var micBtn = document.getElementById('mic');

    var voice = (function () {
        var SR = window.SpeechRecognition || window.webkitSpeechRecognition;

        /* Микрофон дают только защищённой странице. На http (кроме localhost) вызов
           сорвётся прямо в обработчике нажатия, и человек увидит только то, что
           кнопка не работает. Проверяем заранее и прячем её. */
        var secure = window.isSecureContext !== false;

        /* Кем распознавать — решается здесь, один раз.

           Распознавание самого браузера быстрее и бесплатно, и текст появляется прямо
           во время речи. Но оно есть не везде: в Firefox его нет вовсе, а на iPhone
           достаётся только Safari — прочие браузеры там WebKit в чужой обёртке, и
           служба им отказывает (проверено живьём в мобильном Chrome).

           Где его нет — записываем звук сами и отправляем на расшифровку (см.
           voicetotext.ashx). Это медленнее и стоит денег, зато работает везде, где
           есть запись звука, то есть практически везде. */
        var useRecorder = !SR || (isApple() && !appleSafari());

        var canRecord = !!(window.MediaRecorder && navigator.mediaDevices &&
                           navigator.mediaDevices.getUserMedia);

        if (useRecorder && !canRecord) { useRecorder = false; }

        if ((!SR && !useRecorder) || !secure || !micBtn) {
            return { supported: false, stop: function () {}, busy: function () { return false; },
                     enable: function () {} };
        }

        if (useRecorder) { return buildRecorder(); }

        var rec = null;
        var on = false;          /* идёт ли запись прямо сейчас */
        var wanted = false;      /* хочет ли человек писать дальше (нажал и не остановил) */
        var baseText = '';       /* что было в поле до начала записи */
        var finalText = '';      /* набранное голосом и уже подтверждённое */
        var writing = false;     /* идёт сеанс: полем распоряжаемся мы */
        var fresh = false;       /* сеанс только начался: поле ещё предстоит очистить */
        var guess = '';          /* последнее НЕподтверждённое предположение распознавателя */
        var startedAt = 0;
        var quickEnds = 0;       /* подряд идущие мгновенные обрывы */
        var limitTimer = 0;

        /* Запись сама останавливается через три минуты. Не ради экономии, а чтобы
           забытый включённым микрофон не остался включённым навсегда: в Chrome
           continuous = true держит его, пока страница открыта. */
        var MAX_MS = 180000;

        /* Кнопка горит по wanted, а не по on. on — это "распознаватель прямо сейчас
           работает", а он гаснет и сам, на паузах между перезапусками (см. onend), и
           кнопка мигала бы посреди фразы. По нажатию "стоп" она же гаснет сразу, не
           дожидаясь onend, который придёт следующим тиком. */
        function paint() {
            micBtn.classList.toggle('on', wanted);
            micBtn.setAttribute('aria-pressed', wanted ? 'true' : 'false');
            micBtn.setAttribute('aria-label', wanted ? 'Остановить запись' : 'Голосовой ввод');
            micBtn.title = micBtn.getAttribute('aria-label');
        }

        function show(interim) {
            /* Вне сеанса в поле не лезем вовсе. Иначе запоздавший onend после отправки
               сообщения вернул бы в очищенное поле только что отправленный текст. */
            if (!writing) { return; }

            interim = interim || '';

            /* Пробел между тем, что было в поле, и надиктованным — иначе "Сочи" после
               "гостиницы в" слиплось бы в "гостиницы вСочи". Добавляем только если в
               поле уже что-то есть, оно не кончается пробелом и есть что приписывать. */
            var head = baseText;
            if (head && !/\s$/.test(head) && (finalText || interim)) { head += ' '; }

            box.value = head + finalText + interim;
            grow();
        }

        function create() {
            var r = new SR();

            r.lang = 'ru-RU';
            r.continuous = true;
            r.interimResults = true;
            r.maxAlternatives = 1;

            r.onstart = function () {
                on = true;
                startedAt = Date.now();

                /* Поле очищается в начале сеанса: надиктованное заменяет набранное, а не
                   дописывается к нему.

                   Именно здесь, а не в start(): onstart означает, что микрофон
                   действительно открыли. Откажи браузер в доступе — набранное руками
                   осталось бы стёртым ни за что.

                   Только в НАЧАЛЕ: после паузы сеанс продолжается сам (см. onend), и
                   очистка на каждом продолжении стирала бы уже надиктованное. */
                if (fresh) {
                    fresh = false;
                    baseText = '';
                    box.value = '';
                    grow();
                }

                paint();
            };

            r.onresult = function (e) {
                var interim = '';

                /* resultIndex, а не ноль: в continuous-режиме список накапливается, и
                   перебор с начала приписал бы уже учтённое ещё раз. */
                for (var i = e.resultIndex; i < e.results.length; i++) {
                    var text = e.results[i][0].transcript;

                    if (e.results[i].isFinal) {
                        finalText += text;
                        quickEnds = 0;   /* речь пошла — счётчик пустых обрывов сбрасываем */
                    } else {
                        interim += text;
                    }
                }

                guess = interim;
                show(interim);
            };

            r.onerror = function (e) {
                var code = e && e.error;

                /* "Речи не было" и "прервали" — не беда, а обычный ход дела: первое
                   сыплется на паузах (особенно на iOS), второе приходит на нашу же
                   остановку. Показывать их сообщением значило бы ругаться на человека
                   за молчание. */
                if (code === 'no-speech' || code === 'aborted') { return; }

                wanted = false;
                keep();
                paint();

                /* not-allowed и service-not-allowed разведены намеренно: по спецификации
                   это РАЗНЫЕ беды, и лечатся они в разных местах. Первое — не дали доступ
                   к микрофону. Второе — отказала сама служба распознавания, микрофон тут
                   ни при чём; на iPhone это чаще всего выключенная диктовка или браузер,
                   который распознавание не умеет. Раньше оба случая показывали один текст
                   про "значок в адресной строке", которого на телефоне нет вовсе. */
                if (code === 'not-allowed') {
                    add('Доступ к микрофону запрещён. ' + howToAllow(), 'err');
                } else if (code === 'service-not-allowed') {
                    add('Распознавание речи недоступно. ' + whyNoService(), 'err');
                } else if (code === 'audio-capture') {
                    add('Микрофон не найден.', 'err');
                } else if (code === 'network') {
                    add('Служба распознавания речи недоступна.', 'err');
                } else {
                    add('Не удалось распознать речь.', 'err');
                }
            };

            r.onend = function () {
                on = false;
                paint();

                if (!wanted) { keep(); finish(); return; }

                /* Safari (и Chrome на Android) заканчивают сеанс сами на паузе, сколько
                   бы ни стояло continuous. Поэтому продолжаем сами, пока человек не
                   остановил. Набранное при этом не теряется: оно уже в finalText, а
                   e.results нового сеанса начнётся с нуля.

                   Защита от круга: если сеанс обрывается мгновенно и подряд, значит
                   продолжать нечем (например, Safari не даёт начать заново без нового
                   нажатия) — останавливаемся и говорим об этом один раз. */
                if (Date.now() - startedAt < 400) {
                    quickEnds++;
                } else {
                    quickEnds = 0;
                }

                if (quickEnds >= 3) {
                    wanted = false;
                    keep();
                    finish();
                    add('Запись прервалась. Нажмите микрофон ещё раз.', 'err');
                    return;
                }

                try {
                    r.start();
                } catch (err) {
                    wanted = false;
                    keep();
                    finish();
                }
            };

            return r;
        }

        /* Конец фразы: НЕподтверждённое предположение становится набранным текстом.

           Раньше оно просто выбрасывалось, и на телефоне это стоило человеку сообщения:
           iOS подтверждает фразу поздно, часто только при закрытии сеанса, поэтому к
           моменту нажатия "отправить" в поле стояло ещё предположение. Оно выбрасывалось,
           поле пустело, и отправлять становилось нечего — ровно то, на что пожаловались.

           Правило простое: человек остановил запись или нажал отправку — значит то, что
           он видит, и есть его текст. Поправить его он всё равно успевает руками: текст
           лежит в обычном поле ввода, а не уходит сразу. */
        function keep() {
            if (!writing) { return; }

            if (guess) {
                finalText += guess;
                guess = '';
            }

            show('');
        }

        /* Только состояние. Текст приводит в порядок stop() — синхронно, до того как
           за остановкой успеет пойти отправка. */
        function finish() {
            on = false;
            wanted = false;
            writing = false;
            paint();

            if (limitTimer) { clearTimeout(limitTimer); limitTimer = 0; }
        }

        function start() {
            if (!rec) { rec = create(); }

            baseText = box.value;
            finalText = '';
            guess = '';
            quickEnds = 0;
            fresh = true;
            wanted = true;
            writing = true;
            paint();

            /* Запуск идёт ПРЯМО ЗДЕСЬ, синхронно, внутри обработчика нажатия — и только
               потом просим разрешение. Порядок именно такой, и он важен.

               Вчера было наоборот: сначала getUserMedia, а start() уже в ответе на него.
               Это ошибка. Ответ приходит следующим шагом, нажатие к этому времени
               "остыло", а разрешение на микрофон браузеры выдают по нажатию. Safari на
               этом отказывает прямо, Chrome — показывает окошко не всегда, то есть
               ровно та беда, которую правка и должна была вылечить.

               Поэтому: start() в нажатии (так и в любом рабочем примере Web Speech API),
               а getUserMedia следом, в том же нажатии. Его дело одно — заставить Chrome
               показать окошко, если на запуск распознавания он его не показал. Ответа
               не ждём и о неудаче не докладываем: про запрет скажет onerror
               распознавателя, и говорить об одном и том же дважды незачем. */
            begin();
            nudgeMic();
        }

        /* Подтолкнуть браузер показать окошко "разрешить сайту микрофон".

           Нужно затем, что в Chrome запуск распознавания просит разрешение не всегда, и
           человек видит кнопку, которая нажимается и молчит. getUserMedia — обычный путь,
           которым окошко показывается.

           Поток сразу отпускаем: микрофон откроет уже распознаватель, а держать его
           вдвоём значит оставить на вкладке гореть значок записи.

           Молчит при любой неудаче намеренно — см. объяснение выше. */
        function nudgeMic() {
            if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) { return; }

            var p;

            try {
                p = navigator.mediaDevices.getUserMedia({ audio: true });
            } catch (err) {
                return;
            }

            if (!p || !p.then) { return; }

            p.then(function (stream) {
                try {
                    var tracks = stream.getTracks ? stream.getTracks() : [];
                    for (var i = 0; i < tracks.length; i++) { tracks[i].stop(); }
                } catch (err) { /* отпускать нечего */ }
            }, function () { /* про запрет скажет onerror распознавателя */ });
        }

        /* Собственно запуск распознавания. Отдельной функцией, чтобы start() читался
           как "начать и подтолкнуть окошко", а не тонул в обработке ошибок запуска.

           Перезапуск после самостоятельного обрыва сеанса (см. onend) зовёт rec.start()
           сам, НЕ через эту функцию: здесь взводится трёхминутный предел, и на каждом
           перезапуске он начинался бы заново — то есть предела бы не было вовсе. */
        function begin() {
            try {
                rec.start();
            } catch (err) {
                /* Chrome бросает InvalidStateError, если сеанс ещё не закрылся после
                   прошлой остановки. Тогда просто ждём onend — он сам перезапустит. */
                if (!on) {
                    wanted = false;
                    writing = false;
                    paint();
                    add('Не удалось включить микрофон.', 'err');
                    return;
                }
            }

            limitTimer = setTimeout(function () { stop(); }, MAX_MS);
        }

        function stop() {
            if (!wanted && !on) { return; }

            wanted = false;

            /* Поле приводим в порядок ПРЯМО СЕЙЧАС, а не в onend: recognition.stop()
               асинхронный во всех браузерах, onend приходит следующим тиком, а отправка
               сообщения идёт сразу за остановкой и читает поле раньше, чем onend
               случится. */
            keep();
            writing = false;
            paint();

            if (rec) {
                /* stop(), а не abort(): stop отдаёт последний кусок речи, abort его
                   выбрасывает. Последнее слово человека терять незачем. */
                try { rec.stop(); } catch (err) { /* уже остановлен */ }
            }

            if (!on) { finish(); }
        }

        micBtn.hidden = false;

        micBtn.addEventListener('click', function () {
            if (wanted || on) { stop(); } else { start(); }
        });

        /* Уходя со страницы, микрофон отпускаем: иначе в Chrome значок записи висит на
           вкладке, пока её не закроют. */
        window.addEventListener('pagehide', function () {
            wanted = false;
            if (rec) { try { rec.abort(); } catch (err) { /* и ладно */ } }
        });

        return {
            supported: true,
            stop: stop,
            busy: function () { return false; },
            enable: function (flag) { micBtn.disabled = !flag; }
        };
    })();

    /* Готовые запросы: нажал — поле заполнилось и ушло. Отдельного подтверждения не
       просим: человек нажал на текст запроса, это и есть подтверждение. */
    if (hello) {
        var chips = hello.querySelectorAll('.chip');

        for (var c = 0; c < chips.length; c++) {
            chips[c].addEventListener('click', function (e) {
                box.value = e.currentTarget.textContent.trim();
                grow();
                send();
            });
        }
    }

    sendBtn.addEventListener('click', send);

    box.addEventListener('input', grow);
    box.addEventListener('input', cancelNudge);

    /* Нажали микрофон — человек занят, подсказка подождёт. Кнопка может быть спрятана
       (браузер без микрофона), поэтому проверяем. */
    if (micBtn) { micBtn.addEventListener('click', cancelNudge); }

    box.addEventListener('keydown', function (e) {
        /* Enter отправляет, Shift+Enter переносит строку. На узких экранах экранная
           клавиатура шлёт Enter как перенос, поэтому кнопка "Отправить" обязательна. */
        if (e.key === 'Enter' && !e.shiftKey) {
            e.preventDefault();
            send();
        }
    });

    grow();

    if (!box.disabled) { box.focus(); }

    /* ?text=... — вопрос из адреса, который отправляется сразу при загрузке страницы,
       как если бы человек нажал «Отправить». Решение владельца 29.12.2026: например
       /chat?text=гостиницы сочи. От ?q= отличается: q только подставляет текст в поле и
       ждёт нажатия, а text спрашивает модель сам.

       Текст берём из location.search на клиенте: URLSearchParams сам раскодирует
       %20 и «+», а чужую строку не вставляем в разметку (XSS через адрес не появится).
       Длина та же, что у q в Chat.aspx.vb — 300 символов. Пустой текст, текст из одних
       пробелов и ненастроенный чат (box.disabled) ничего не отправляют.

       Старый якорь #q= по-прежнему не разбираем: он просто открывает пустой чат. */
    (function () {
        var text = null;
        try { text = new URLSearchParams(window.location.search).get('text'); } catch (e) { text = null; }
        if (!text) { return; }
        text = text.replace(/^\s+|\s+$/g, '');
        if (!text) { return; }
        if (text.length > 300) { text = text.substring(0, 300); }
        if (box.disabled) { return; }
        box.value = text;
        grow();
        send();
    })();
})();
</script>

<%-- Счётчик у сердечка в шапке. Тот же скрипт, что и на остальных страницах: без него
     сердечко стояло бы с пустым кружком, а число избранного живёт в localStorage. --%>
<script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>

<%-- Метрика и Google Analytics — те же счётчики и теми же кусками кода, что в
     Footer.ascx, скопированные дословно. Подвала на этой странице нет (она во весь
     экран, с прокруткой внутри переписки), поэтому счётчики стоят здесь.

     Раньше их тут не было намеренно: страница открывалась только владельцу, и считать
     было некого. Теперь чат открыт всем (ChatAccess.IsPublic), и посещения этой
     страницы должны попадать в ту же статистику, что и остальной сайт.

     Чего тут нет: невидимой картинки px.gif из подвала. Она считает клиентов без
     JavaScript, а её адрес даёт свойство PixelUrl из Footer.ascx.vb, которого у этой
     страницы нет. Добавить можно, но это отдельная правка, и на чат она мало что даёт:
     без JavaScript страница всё равно не работает.

     Метка noindex в шапке остаётся: счётчики к индексации отношения не имеют. --%>
<script type="text/javascript">(function(m,e,t,r,i,k,a){m[i] = m[i] || function () { (m[i].a = m[i].a || []).push(arguments) };
m[i].l=1*new Date();for (var j = 0; j < document.scripts.length; j++) {if (document.scripts[j].src === r) { return; }}
k=e.createElement(t),a=e.getElementsByTagName(t)[0],k.async=1,k.src=r,a.parentNode.insertBefore(k,a)})(window, document, "script", "https://mc.yandex.ru/metrika/tag.js", "ym");
ym(9288445, "init", {
clickmap:true,trackLinks:true,accurateTrackBounce:true,
webvisor:true,trackHash:true});</script>
<noscript><div><img src="https://mc.yandex.ru/watch/9288445" style="position:absolute; left:-9999px;" alt="" /></div></noscript>

<script async src="https://www.googletagmanager.com/gtag/js?id=G-SKK0LCWDQ7"></script>
<script>window.dataLayer = window.dataLayer || [];
function gtag() {dataLayer.push(arguments); }
gtag("js", new Date());gtag("config", "G-SKK0LCWDQ7");</script>

</body>
</html>
