<%@ Page Title="" Language="VB" AutoEventWireup="false" EnableViewState="false" EnableEventValidation="false" CodeFile="Afisha.aspx.vb" Inherits="AfishaPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= H(GetPageTitle()) %><%= H(TitleTail()) %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <%-- Пока список не пришёл — noindex. Пустую сетку индексировать нечего, и от прихода
         робота она не заполнится: карточки просит скрипт, а робот скриптов не выполняет.
         Как только мероприятия окажутся в памяти приложения, сервер кладёт их прямо в
         разметку, и здесь будет index, follow. Та же развилка, что у гидов (Weekend.aspx). --%>
    <% If ListReady Then %>
    <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1" />
    <% Else %>
    <meta name="robots" content="noindex, follow" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        /* Стили только этой страницы — как у соседних текстовых страниц (Weekend.aspx). */
        .afisha { max-width: 64rem; margin: 0 auto; padding: .5rem 0 2rem; color: #334155; }
        .afisha h1 { margin-bottom: .5rem; }
        .afisha-lead { font-size: 1.0625rem; color: #1e293b; line-height: 1.6; margin-bottom: 1.5rem; }

        .afisha-grid {
            display: grid;
            grid-template-columns: repeat(auto-fill, minmax(15rem, 1fr));
            gap: 1rem;
            margin: 0 0 1.5rem;
        }

        .afisha-card {
            display: flex; flex-direction: column;
            border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #fff; overflow: hidden;
        }

        /* Соотношение сторон задаём коробке, а не картинке: у мероприятий они приходят
           разного размера, и без этого сетка прыгала бы по мере загрузки. */
        .afisha-card-pic { aspect-ratio: 16 / 9; background: #f1f5f9; }
        .afisha-card-pic img { width: 100%; height: 100%; object-fit: cover; display: block; }

        .afisha-card-body { padding: .75rem .875rem 1rem; display: flex; flex-direction: column; gap: .375rem; }
        .afisha-card-name { margin: 0; font-size: 1rem; line-height: 1.35; color: #0f172a; }
        .afisha-card-age {
            align-self: flex-start; font-size: .75rem; font-weight: 600; color: #64748b;
            border: 1px solid #e2e8f0; border-radius: .375rem; padding: .0625rem .375rem;
        }
        .afisha-card-text { margin: 0; font-size: .875rem; line-height: 1.5; color: #475569; }

        .afisha-more { display: flex; justify-content: center; margin: 0 0 1.5rem; }
        .afisha-more button {
            border: 1px solid #cbd5e1; border-radius: .625rem; background: #fff;
            padding: .625rem 1.25rem; font: inherit; font-weight: 600; color: #0f172a; cursor: pointer;
        }
        .afisha-more button[disabled] { color: #94a3b8; cursor: default; }

        /* Заглушка на время загрузки: серые коробки вместо карточек. Разной длины строки —
           ровные одинаковые полосы читаются как сломанная вёрстка, а не как список,
           который вот-вот появится (тот же приём, что у гидов). */
        .afisha-skeleton-card { border: 1px solid #e2e8f0; border-radius: .75rem; overflow: hidden; background: #fff; }
        .afisha-skeleton-pic { aspect-ratio: 16 / 9; }
        .afisha-skeleton-line { height: .75rem; margin: .625rem .875rem; border-radius: .25rem; }
        .afisha-skeleton-line.is-short { width: 60%; }
        .afisha-skeleton-pic, .afisha-skeleton-line {
            background: linear-gradient(90deg, #eef2f7 25%, #e2e8f0 37%, #eef2f7 63%);
            background-size: 400% 100%;
            animation: afisha-shimmer 1.4s ease infinite;
        }
        @keyframes afisha-shimmer {
            0% { background-position: 100% 50%; }
            100% { background-position: 0 50%; }
        }
        @media (prefers-reduced-motion: reduce) {
            .afisha-skeleton-pic, .afisha-skeleton-line { animation: none; }
        }

        .afisha-note { font-size: .9375rem; color: #64748b; line-height: 1.6; margin: 0 0 1.5rem; }

        .afisha-cta {
            margin: 2rem 0 0; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc; padding: 1rem;
        }
        .afisha-cta h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .afisha-cta p { margin-bottom: .75rem; line-height: 1.6; }
        .afisha-cta ul { margin: 0 0 .75rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .afisha-cta a { color: #2563eb; }
        .afisha-source { font-size: .8125rem; color: #94a3b8; margin: 1.5rem 0 0; }
    </style>
    <link rel="stylesheet" href="/search-form.css?v=<%= HotelsFormat.AssetVersion("~/search-form.css") %>" />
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
        <%-- Форма поиска стоит выше списка, как и на каталогах: человек приходит сюда за
             мероприятием, но ночевать ему всё равно где-то надо. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="afisha">
            <h1><%= H(GetPageTitle()) %></h1>
            <p class="afisha-lead">
                Концерты, спектакли, выставки и детские программы <%= H(CityInPrepositional()) %> —
                по данным Яндекс.Билетов. Выбрали мероприятие и остаётесь на ночь — гостиницы
                города ищутся формой выше.
            </p>

            <% If Not AfishaConfigured Then %>
            <%-- Ключ внешней системы или соответствие городов не настроены. Говорим об этом
                 прямо, а не крутим вечную заглушку: ждать тут нечего. --%>
            <p class="afisha-note">
                Афиша для этого города пока не подключена. Как только она появится, список
                мероприятий будет здесь.
            </p>
            <% Else %>

            <%-- Список мероприятий.

                 Первый заход: в памяти приложения пусто, сервер рисует заглушку — карточки
                 просит скрипт у ручки /afishalist.ashx.

                 Все следующие заходы (ближайшие полчаса): список уже в памяти, сервер
                 кладёт карточки прямо в разметку, и ни скрипт, ни обращение к партнёру не
                 нужны. Этим же вариантом страницу видят поисковые обходчики. --%>
            <div class="afisha-grid" id="afishaGrid"><%= CardsHtml() %></div>

            <% If Not ListReady Then %>
            <div class="afisha-grid" id="afishaSkeleton" aria-hidden="true">
                <div class="afisha-skeleton-card">
                    <div class="afisha-skeleton-pic"></div>
                    <div class="afisha-skeleton-line"></div>
                    <div class="afisha-skeleton-line is-short"></div>
                </div>
                <div class="afisha-skeleton-card">
                    <div class="afisha-skeleton-pic"></div>
                    <div class="afisha-skeleton-line"></div>
                    <div class="afisha-skeleton-line is-short"></div>
                </div>
                <div class="afisha-skeleton-card">
                    <div class="afisha-skeleton-pic"></div>
                    <div class="afisha-skeleton-line"></div>
                    <div class="afisha-skeleton-line is-short"></div>
                </div>
            </div>
            <p class="afisha-note" id="afishaWait" role="status">Загружаем афишу…</p>
            <% End If %>

            <div class="afisha-more" id="afishaMoreBox"<% If Not ListReady OrElse CardsCount() < PageLimit Then %> hidden="hidden"<% End If %>>
                <button type="button" id="afishaMore">Показать ещё</button>
            </div>

            <script>
                (function () {
                    var grid = document.getElementById('afishaGrid');
                    if (!grid) { return; }

                    var skeleton = document.getElementById('afishaSkeleton');
                    var wait = document.getElementById('afishaWait');
                    var moreBox = document.getElementById('afishaMoreBox');
                    var more = document.getElementById('afishaMore');

                    var city = <%= ResolvedCityId %>;
                    var limit = <%= PageLimit %>;
                    // Сколько карточек уже на странице: сервер мог отдать первую порцию сам,
                    // и тогда скрипт продолжает с этого места, а не грузит её второй раз.
                    var offset = <%= CardsCount() %>;
                    var busy = false;

                    function hideWait() {
                        if (skeleton) { skeleton.remove(); skeleton = null; }
                        if (wait) { wait.remove(); wait = null; }
                    }

                    function fail(message) {
                        hideWait();
                        if (moreBox) { moreBox.hidden = true; }
                        if (grid.children.length === 0) {
                            var p = document.createElement('p');
                            p.className = 'afisha-note';
                            p.textContent = message;
                            grid.parentNode.insertBefore(p, grid);
                        }
                    }

                    function load() {
                        if (busy) { return; }
                        busy = true;

                        if (more) {
                            more.disabled = true;
                            more.textContent = 'Загружаем…';
                        }

                        // Адрес строчными буквами: правило Lowercase_urls в web.config отдаёт
                        // на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
                        fetch('/afishalist.ashx?c=' + city + '&limit=' + limit + '&offset=' + offset,
                              { credentials: 'same-origin' })
                            .then(function (r) {
                                // 204 — показывать нечего: партнёр не ответил или мероприятия
                                // кончились.
                                if (r.status !== 200) { return ''; }
                                return r.text();
                            })
                            .then(function (html) {
                                busy = false;
                                hideWait();

                                if (!html) {
                                    if (grid.children.length === 0) {
                                        fail('Мероприятий сейчас нет — загляните позже.');
                                    } else if (moreBox) {
                                        moreBox.hidden = true;
                                    }
                                    return;
                                }

                                var box = document.createElement('div');
                                box.innerHTML = html;
                                var added = box.children.length;

                                while (box.firstChild) { grid.appendChild(box.firstChild); }
                                offset += added;

                                if (more) {
                                    more.disabled = false;
                                    more.textContent = 'Показать ещё';
                                }

                                // Пришло меньше, чем просили, — дальше ничего нет.
                                if (moreBox) { moreBox.hidden = added < limit; }
                            })
                            .catch(function () {
                                busy = false;
                                fail('Афиша сейчас недоступна — загляните позже.');
                            });
                    }

                    if (more) { more.addEventListener('click', load); }

                    // Первой порции на странице нет — просим её сразу, не дожидаясь нажатия.
                    if (offset === 0) { load(); }
                })();
            </script>
            <% End If %>

            <div class="afisha-cta">
                <h2>Где остановиться</h2>
                <p>
                    Если мероприятие вечернее, удобнее ночевать рядом с площадкой: после
                    концерта или спектакля дорога через весь город съедает остаток вечера.
                </p>
                <% Dim metroPath As String = CatalogPath("metro") %>
                <% Dim areaPath As String = CatalogPath("area") %>
                <% Dim hallsPath As String = CatalogPath("concert-halls") %>
                <ul>
                    <li><a href="<%= H(CityPath()) %>">Гостиницы города <%= H(ResolvedCityName) %></a> — вся подборка с ценами и отзывами.</li>
                    <% If hallsPath.Length > 0 Then %>
                    <li><a href="<%= H(hallsPath) %>">Концертные залы города</a> — и гостиницы рядом с каждым.</li>
                    <% End If %>
                    <% If metroPath.Length > 0 Then %>
                    <li><a href="<%= H(metroPath) %>">Поиск по станциям метро</a> — если до площадки удобнее на метро.</li>
                    <% End If %>
                    <% If areaPath.Length > 0 Then %>
                    <li><a href="<%= H(areaPath) %>">Поиск по районам</a> — когда важен сам район, а не точка на карте.</li>
                    <% End If %>
                    <li><a href="<%= H(WeekendPath()) %>">Чем заняться в выходные <%= H(CityInPrepositional()) %></a> — маршрут на два-три дня.</li>
                </ul>
            </div>

            <p class="afisha-source">
                Список мероприятий предоставлен Яндекс.Билетами. Расписание, цены и наличие
                мест уточняйте у организатора.
            </p>
        </div>

        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
