<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Promocodes.aspx.vb" Inherits="PromocodesPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Промокоды и скидки партнёров — Hotel24</title>
    <meta name="description" content="<%= HotelsFormat.WithChatSentence("Действующие промокоды партнёров Hotel24: скидка на проживание в Яндекс.Путешествиях и скидка на билеты в Яндекс Афише. Условия, сроки и куда вводить код.") %>" />
    <link rel="canonical" href="https://www.hotel24.ru/promocodes" />
    <meta name="robots" content="index, follow, max-snippet:-1" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <style>
        /* Стили только этой страницы — те же, что у соседних текстовых (Help.aspx). Блок
           самого промокода своих стилей не просит: он собирается общей разметкой
           (HotelsFormat.PromoCodeBlockHtml), а стили к ней лежат в footer.css. */
        .content-page { max-width: 760px; margin: 0 auto; padding: 1rem 0 2rem; }
        .content-page p { margin-bottom: 1rem; line-height: 1.6; color: #334155; }
        .content-page h2 {
            margin-top: 2.25rem; margin-bottom: .75rem; font-size: 1.25rem; color: #0f172a;
            padding-top: .25rem; border-top: 1px solid #e2e8f0;
        }
        .content-page h2:first-of-type { border-top: none; padding-top: 0; }
        /* Маркеры и номера задаём явно: site.css — сборка Tailwind, и её preflight
           снимает list-style у списков. Без этих двух строк «Как пользоваться» читалось
           бы тремя абзацами подряд, а не тремя шагами по порядку (та же оговорка в
           Weekend.aspx). */
        .content-page ul, .content-page ol { margin: 0 0 1rem 1.25rem; padding: 0; color: #334155; line-height: 1.7; }
        .content-page ul { list-style: disc outside; }
        .content-page ol { list-style: decimal outside; }
        .content-page li { margin-bottom: .4375rem; }
        .content-page a { color: #2563eb; }

        .promo-lead { font-size: 1.0625rem; color: #1e293b; line-height: 1.6; }

        /* Оглавление: ряд ссылок-таблеток. scroll-margin-top у карточек обязателен —
           без него якорь ставит заголовок карточки вплотную к верхнему краю окна, и
           кажется, что страница «прыгнула мимо». */
        .promo-nav {
            display: flex; flex-wrap: wrap; align-items: center; gap: .5rem;
            margin: 0 0 1.5rem;
        }
        .promo-nav-title { font-size: .875rem; font-weight: 600; color: #475569; }
        .content-page .promo-nav a {
            border: 1px solid #e2e8f0; border-radius: 999px;
            padding: .3125rem .75rem;
            background: #f8fafc;
            font-size: .875rem; font-weight: 600; color: #334155; text-decoration: none;
        }
        .content-page .promo-nav a:hover { background: #eef2ff; border-color: #c7d2fe; color: #4338ca; }
        .promo-card { scroll-margin-top: 1rem; }

        /* Карточка партнёра: заголовок, условия, кнопка. Рамка общая, чтобы два
           предложения не слипались в один текст. */
        .promo-card {
            margin: 0 0 1.5rem; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #fff; padding: 1.25rem;
        }
        .promo-card h2 { margin-top: 0; border-top: none; padding-top: 0; }
        .promo-card-terms { margin: 0 0 1rem 1.25rem; padding: 0; line-height: 1.7; color: #334155; list-style: disc outside; }
        /* Селектор с тегом: правило .content-page a выше задаёт ссылкам синий цвет, и у
           него вес выше (класс + тег), чем у одного класса — кнопка получала синий текст
           на синем фоне и не читалась вовсе. Проверено в браузере: было #2563eb. */
        .content-page a.promo-card-go {
            display: inline-block; border-radius: .625rem; background: #4338ca;
            padding: .625rem 1.25rem; font-weight: 600; color: #fff; text-decoration: none;
        }
        .content-page a.promo-card-go:hover { background: #3730a3; color: #fff; }

        /* Баннер афиши: нужный файл выбирает сам браузер через picture. width: auto
           обязателен: у img проставлены width/height мобильного баннера (336x280) — они
           держат место до загрузки, но на широком экране picture подставляет ДРУГОЙ файл,
           и атрибут ужимал его до 336 px (проверено в браузере: 728x90 рисовался 336x42). */
        .promo-banner { margin: 0 0 1rem; }
        .promo-banner img { display: block; width: auto; max-width: 100%; height: auto; border-radius: .5rem; }

        .promo-note { font-size: .875rem; color: #64748b; line-height: 1.6; }
    </style>
</head>
<body>
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
            <a href="/chat" class="site-header-ai" aria-label="ИИ-помощник по подбору жилья">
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
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <div class="container">
        <div class="content-page">
            <h1>Промокоды</h1>
            <p class="promo-lead">
                Hotel24 ничего не продаёт сам: поиск и сравнение у нас, а бронирование и
                оплата — у партнёров. Поэтому и промокоды здесь партнёрские: код вводится
                на их стороне, при оплате. Ниже всё, что действует сейчас.
            </p>

            <%-- Оглавление: ряд ссылок на карточки ниже. Нужен не для красоты — карточек
                 уже пять, и на телефоне последняя лежит за три экрана от заголовка.
                 Подписки перечисляются тем же списком, что и сами карточки, и ровно те,
                 что действуют сегодня: ссылка на карточку, которой нет, вела бы в пустоту. --%>
            <nav class="promo-nav" aria-label="Промокоды на странице">
                <span class="promo-nav-title">На странице:</span>
                <a href="#promo-travel">Яндекс.Путешествия</a>
                <a href="#promo-afisha">Яндекс Афиша</a>
                <% For Each navPromo As HotelsFormat.SubscriptionPromo In HotelsFormat.SubscriptionPromos() %>
                <% If HotelsFormat.SubscriptionPromoActive(navPromo) Then %>
                <a href="#promo-<%= H(navPromo.GoalName) %>"><%= H(navPromo.ShortName) %></a>
                <% End If %>
                <% Next %>
            </nav>

            <div class="promo-card" id="promo-travel">
                <h2>Яндекс.Путешествия — скидка на проживание</h2>

                <% If HotelPromoActive() Then %>
                <%-- Блок собирает HotelsFormat.PromoCodeBlockHtml — та же разметка, что в
                     живом поиске и на странице гостиницы. Вместе с ней работает кнопка
                     «Скопировать» (обработчик в footer.js). --%>
                <%= HotelsFormat.PromoCodeBlockHtml() %>

                <ul class="promo-card-terms">
                    <li><%= H(HotelsFormat.PromoCodeDiscountAmount) %> <%= H(HotelsFormat.PromoCodeDiscountThreshold) %>.</li>
                    <li><%= H(HotelsFormat.PromoCodeWhereText) %>.</li>
                    <li><%= H(HotelsFormat.PromoCodeStayText()) %></li>
                </ul>

                <a class="promo-card-go" href="/">Найти гостиницу</a>
                <% Else %>
                <p>
                    Срок действия прошлого промокода на проживание закончился. Новый
                    появится здесь, как только партнёр его даст.
                </p>
                <a class="promo-card-go" href="/">Найти гостиницу</a>
                <% End If %>
            </div>

            <div class="promo-card" id="promo-afisha">
                <h2>Яндекс Афиша — скидка на билеты</h2>

                <%-- Баннер владельца. Размер выбирает браузер: широкому экрану полоса,
                     узкому прямоугольник — вытянутая полоска на телефоне ужалась бы до
                     нечитаемой мелочи. Ссылка чужая: новая вкладка, nofollow/noindex,
                     цель Метрики по data-goal (обработчик в footer.js). --%>
                <p class="promo-banner">
                    <a href="<%= HotelsFormat.AfishaPromoUrl %>" target="_blank"
                       rel="nofollow noindex noopener" data-goal="afisha"
                       aria-label="Яндекс Афиша: промокод на скидку 10% при покупке от 3000 ₽">
                        <picture>
                            <source media="(min-width: 768px)" srcset="/banners/afisha-600x90.png" width="600" height="90" />
                            <source media="(min-width: 520px)" srcset="/banners/afisha-468x60.png" width="468" height="60" />
                            <img src="/banners/afisha-336x280.png" width="336" height="280"
                                 alt="Яндекс Афиша — промокод на скидку 10% при покупке от 3000 ₽"
                                 loading="lazy" decoding="async" />
                        </picture>
                    </a>
                </p>

                <% If AfishaPromoActive() Then %>
                <%-- Блок собирает HotelsFormat.AfishaPromoBlockHtml — та же разметка и та же
                     кнопка «Скопировать», что у промокода на проживание. --%>
                <%= HotelsFormat.AfishaPromoBlockHtml() %>

                <ul class="promo-card-terms">
                    <li><%= H(HotelsFormat.AfishaPromoDiscountAmount) %> <%= H(HotelsFormat.AfishaPromoDiscountThreshold) %>.</li>
                    <li><%= H(HotelsFormat.AfishaPromoWhereText) %>.</li>
                    <li><%= H(HotelsFormat.AfishaPromoValidityText()) %></li>
                    <li>Концерты, спектакли, выставки и кино.</li>
                </ul>
                <% Else %>
                <p>
                    Срок действия прошлого промокода на билеты закончился. Новый появится
                    здесь, как только партнёр его даст.
                </p>
                <% End If %>

                <a class="promo-card-go" href="<%= HotelsFormat.AfishaPromoUrl %>" target="_blank"
                   rel="nofollow noindex noopener" data-goal="afisha">Открыть афишу</a>
            </div>

            <%-- Партнёрские подписки — Кинопоиск, Книги, Музыка. Карточки одинаковые, и
                 собираются они циклом по списку HotelsFormat.SubscriptionPromos: новый
                 партнёр добавляется одной записью там, а не третьей копией разметки здесь.
                 Просроченный (или ещё не начавшийся) код карточки не получает вовсе —
                 обещать скидку, которую сегодня не примут, нельзя. --%>
            <% For Each subPromo As HotelsFormat.SubscriptionPromo In HotelsFormat.SubscriptionPromos() %>
            <% If HotelsFormat.SubscriptionPromoActive(subPromo) Then %>
            <div class="promo-card" id="promo-<%= H(subPromo.GoalName) %>">
                <h2><%= H(subPromo.Title) %></h2>

                <%= HotelsFormat.SubscriptionPromoBlockHtml(subPromo) %>

                <ul class="promo-card-terms">
                    <li><%= H(subPromo.OfferText) %>.</li>
                    <li><%= H(subPromo.WhereText) %>.</li>
                    <li><%= H(HotelsFormat.SubscriptionPromoValidityText(subPromo)) %></li>
                </ul>

                <%-- Адрес прислал владелец целиком: в нём и промокод, и метки кампании, и
                     erid. Имя цели Метрики лежит в той же записи — обработчик в footer.js
                     отправит её по data-goal; нет такой цели в Метрике — событие просто не
                     учтётся, а код трогать не придётся. --%>
                <a class="promo-card-go" href="<%= subPromo.Url %>" target="_blank"
                   rel="nofollow noindex noopener" data-goal="<%= H(subPromo.GoalName) %>"><%= H(subPromo.ButtonText) %></a>

                <%-- Пометка рекламы: erid тот же, что в адресе перехода. Названия
                     рекламодателя здесь нет намеренно — владелец его не присылал, а
                     выдумывать реквизиты в рекламной пометке нельзя. --%>
                <p class="promo-note">Реклама. erid: <%= H(subPromo.Erid) %></p>
            </div>
            <% End If %>
            <% Next %>

            <h2>Как пользоваться</h2>
            <ol>
                <li>Скопируйте код кнопкой рядом с ним — он скопируется целиком, без лишних пробелов.</li>
                <li>Выберите гостиницу у нас и перейдите к партнёру: сравнение и карта остаются здесь, оплата у него.</li>
                <li>Вставьте код в поле промокода при оплате. Скидка пересчитает сумму до подтверждения брони.</li>
            </ol>

            <h2>Что важно знать</h2>
            <ul>
                <li>Условия и срок устанавливает партнёр — мы показываем их такими, какими их дал он.</li>
                <li>Даты у кодов означают разное: у промокода на проживание это даты заезда и
                    выезда, а не день бронирования; у промокода на билеты — срок, в который
                    код принимают.</li>
                <li>Скидка применяется у партнёра при оплате. Если поле не принимает код, проверьте сумму заказа и даты проживания.</li>
                <li>Просроченные коды со страницы убираются — здесь всегда только то, что действует.</li>
            </ul>

            <p class="promo-note">
                Hotel24 не принимает оплату и не оформляет брони. Все расчёты и правила
                возврата — на стороне партнёра, у которого вы бронируете.
            </p>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
