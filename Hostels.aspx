<%@ Page Title="" Language="VB" AutoEventWireup="false" EnableViewState="false" EnableEventValidation="false" CodeFile="Hostels.aspx.vb" Inherits="HostelsPage" %>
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
    <%-- Пока статьи нет — noindex. Заглушку индексировать нечего, а сама она от прихода
         робота и не заполнится: текст просит скрипт, а робот скриптов не выполняет.
         Статья пишется по заходу человека, и тогда же о странице узнают IndexNow и карта
         сайта — робот придёт уже на готовое, и здесь будет index, follow. --%>
    <% If GuideReady Then %>
    <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1" />
    <% Else %>
    <meta name="robots" content="noindex, follow" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        /* Стили только этой страницы — как у остальных текстовых страниц (About.aspx). */
        .guide { max-width: 44rem; margin: 0 auto; padding: .5rem 0 2rem; color: #334155; }
        .guide h1 { margin-bottom: .5rem; }
        .guide-lead { font-size: 1.0625rem; color: #1e293b; line-height: 1.6; }

        /* Разметку статьи собирает HostelsGuide.Render, и теги в ней ровно эти:
           h2, h3, p, ul, li, b. Маркеры списков задаём явно: site.css собран Tailwind,
           его preflight сносит list-style, и пункты читались бы сплошными абзацами. */
        .guide-body h2 {
            margin: 2rem 0 .75rem; padding-top: 1.25rem; border-top: 1px solid #e2e8f0;
            font-size: 1.375rem; line-height: 1.3; color: #0f172a;
        }
        .guide-body h3 { margin: 1.25rem 0 .5rem; font-size: 1.0625rem; color: #0f172a; }
        .guide-body p { margin-bottom: .875rem; line-height: 1.65; }
        .guide-body ul { margin: 0 0 1rem; padding-left: 1.25rem; line-height: 1.65; list-style: disc outside; }
        .guide-body li { margin-bottom: .4375rem; }
        .guide-body b { color: #0f172a; }

        /* Заглушка на время, пока статью пишет модель: серые полосы вместо строк.
           Кости разной длины — ровные одинаковые полосы читаются как сломанная вёрстка,
           а не как текст, который вот-вот появится. */
        .guide-skeleton { margin: 1.5rem 0; }
        .guide-skeleton-line {
            height: .75rem; margin-bottom: .625rem; border-radius: .25rem;
            background: linear-gradient(90deg, #eef2f7 25%, #e2e8f0 37%, #eef2f7 63%);
            background-size: 400% 100%;
            animation: guide-shimmer 1.4s ease infinite;
        }
        .guide-skeleton-line.is-head { height: 1.125rem; width: 55%; margin: 1.5rem 0 1rem; }
        .guide-skeleton-line.is-short { width: 72%; }
        @keyframes guide-shimmer {
            0% { background-position: 100% 50%; }
            100% { background-position: 0 50%; }
        }
        @media (prefers-reduced-motion: reduce) {
            .guide-skeleton-line { animation: none; }
        }
        .guide-wait { font-size: .875rem; color: #64748b; }

        /* Ссылка на соседний гид этого же города. Выводится, только когда у того есть
           текст, — см. BusinessGuideReady/HostelsGuideReady в code-behind. */
        .guide-cross {
            margin: 1.5rem 0 0; border-left: 3px solid #cbd5e1; padding: .125rem 0 .125rem .75rem;
            font-size: .9375rem; line-height: 1.6;
        }
        .guide-cross a { color: #2563eb; }

        .guide-cta {
            margin: 2rem 0 0; border: 1px solid #e2e8f0; border-radius: .75rem;
            background: #f8fafc; padding: 1rem;
        }
        .guide-cta h2 { margin: 0 0 .5rem; font-size: 1.125rem; color: #0f172a; }
        .guide-cta p { margin-bottom: .75rem; line-height: 1.6; }
        .guide-cta ul { margin: 0 0 .75rem; padding-left: 1.25rem; line-height: 1.7; list-style: disc outside; }
        .guide-cta a { color: #2563eb; }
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
        <%-- Форма поиска стоит выше текста, как и на каталогах: человек приходит сюда за
             гидом по хостелам, но бронировать ему всё равно на конкретные даты. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />

        <div class="guide">
            <h1><%= H(GetPageTitle()) %></h1>
            <p class="guide-lead">
                Чем хостел отличается от гостиницы и квартиры посуточно, в каких районах
                их больше, сколько стоит койко-место и отдельный номер, какие бывают
                форматы, что входит в цену и за что доплачивают, кому такое жильё подойдёт,
                а кому нет — всё про <%= H(ResolvedCityName) %>.
            </p>

            <%-- Текст статьи.

                 Первый заход: в базе ещё ничего нет, и сервер отдаёт заглушку — статью
                 просит скрипт у ручки /hostelsguide.ashx, она идёт к модели несколько
                 секунд (см. HostelsGuide).

                 Все следующие заходы: статья уже написана и лежит в базе, сервер кладёт
                 её прямо в разметку, и ни скрипт, ни ручка не нужны вовсе. Этим же
                 вариантом страницу видят поисковые обходчики. --%>
            <% If GuideReady Then %>
            <div class="guide-body"><%= GuideHtml %></div>
            <% Else %>
            <div class="guide-body" id="guideBody">
                <div class="guide-skeleton" id="guideSkeleton" aria-hidden="true">
                    <div class="guide-skeleton-line is-head"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line is-short"></div>
                    <div class="guide-skeleton-line is-head"></div>
                    <div class="guide-skeleton-line"></div>
                    <div class="guide-skeleton-line is-short"></div>
                </div>
                <p class="guide-wait" id="guideWait" role="status">
                    Собираем гид — это занимает несколько секунд…
                </p>
            </div>
            <script>
                (function () {
                    var box = document.getElementById('guideBody');
                    var wait = document.getElementById('guideWait');
                    var skeleton = document.getElementById('guideSkeleton');

                    if (!box) { return; }

                    function fail() {
                        if (skeleton) { skeleton.remove(); }
                        if (wait) {
                            wait.textContent = 'Гид пока не готов — загляните чуть позже.';
                        }
                    }

                    // Адрес строчными буквами: правило Lowercase_urls в web.config отдаёт
                    // на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
                    fetch('/hostelsguide.ashx?c=<%= ResolvedCityId %>', { credentials: 'same-origin' })
                        .then(function (r) {
                            // 204 — «пока показывать нечего»: модель не ответила или
                            // упёрлись в суточный потолок статей.
                            if (r.status !== 200) { return ''; }
                            return r.text();
                        })
                        .then(function (html) {
                            if (!html) { fail(); return; }
                            box.innerHTML = html;
                        })
                        .catch(fail);
                })();
            </script>
            <% End If %>

            <%-- Соседний гид этого же города. Ставится, только когда текст у него уже
                 есть: вести на пустую заглушку незачем, она и сама отдаёт noindex. --%>
            <% If BusinessGuideReady Then %>
            <p class="guide-cross">
                Едете по работе? <a href="<%= H(BusinessPath()) %>">Где проходят выставки и
                деловые форумы <%= H(CityInPrepositional()) %></a> — площадки города,
                гостиницы рядом и карта.
            </p>
            <% End If %>
            <% If WeekendGuideReady Then %>
            <p class="guide-cross">
                Останется свободный день? <a href="<%= H(WeekendPath()) %>">Чем заняться
                в выходные <%= H(CityInPrepositional()) %></a> — план на три дня: кофе,
                смотровые и места с характером.
            </p>
            <% End If %>

            <div class="guide-cta">
                <h2>Где остановиться</h2>
                <p>
                    Выбрали формат — посмотрите, что есть на ваши даты. В выдаче рядом с
                    хостелами стоят мини-отели и апартаменты: иногда отдельный номер
                    выходит немногим дороже койко-места на двоих.
                </p>
                <%-- Ссылки на разделы каталога выводятся только для тех, что у города есть:
                     метро есть далеко не везде, и ссылка на пустой каталог хуже, чем её
                     отсутствие (список разделов — HotelsDb.GetAvailableCatalogsForCity). --%>
                <% Dim metroPath As String = CatalogPath("metro") %>
                <% Dim areaPath As String = CatalogPath("area") %>
                <% Dim streetPath As String = CatalogPath("street") %>
                <ul>
                    <li><a href="<%= H(CityHostelsPath()) %>">Хостелы <%= H(ResolvedCityName) %> с ценами</a> — выдача города с уже выбранным типом жилья.</li>
                    <li><a href="<%= H(CityPath()) %>">Всё жильё города <%= H(ResolvedCityName) %></a> — вместе с мини-отелями и апартаментами.</li>
                    <% If metroPath.Length > 0 Then %>
                    <li><a href="<%= H(metroPath) %>">Поиск по станциям метро</a> — если хотите жить у конкретной станции.</li>
                    <% End If %>
                    <% If areaPath.Length > 0 Then %>
                    <li><a href="<%= H(areaPath) %>">Поиск по районам</a> — когда важен сам район, а не точка на карте.</li>
                    <% End If %>
                    <% If streetPath.Length > 0 Then %>
                    <li><a href="<%= H(streetPath) %>">Поиск по улицам</a> — если уже знаете адрес, рядом с которым ищете.</li>
                    <% End If %>
                </ul>
                <p>
                    Или просто укажите даты в форме поиска вверху страницы — она уже настроена
                    на центр города.
                </p>
            </div>
        </div>

        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
