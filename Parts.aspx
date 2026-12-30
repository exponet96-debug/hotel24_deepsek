<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Parts.aspx.vb" Inherits="PartsCatalog" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= GetPageTitle() %></title>
    <meta name="description" content="<%= GetPageDescription() %>" />
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />

    <style>
        .streets-grid {
            display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: .5rem;
            margin-bottom: 1.5rem;
        }
        .street-chip {
            display: block; border: 1px solid #e2e8f0; border-radius: .5rem; padding: .625rem .875rem;
            font-size: .875rem; color: #334155; text-decoration: none; background: #fff;
        }
        .street-chip:hover { border-color: #94a3b8; background: #f8fafc; }
        .street-chip-district { display: block; margin-top: .125rem; font-size: .75rem; color: #94a3b8; }
        .streets-districts { display: flex; flex-direction: column; gap: .125rem; max-height: 480px; overflow-y: auto; }
        .district-link {
            display: block; padding: .5rem .625rem; border-radius: .5rem; font-size: .8125rem;
            color: #334155; text-decoration: none;
        }
        .district-link:hover { background: #f1f5f9; }
        .district-link.is-active { background: #2563eb; color: #fff; }
        .district-clear { display: inline-block; margin-top: .5rem; font-size: .8125rem; color: #64748b; text-decoration: underline; }

        /* Популярные направления страны — тот же чип, что и у регионов, только заметнее:
           это подсказка "куда обычно едут", а не часть алфавитного справочника. */
        .resorts-block { margin-bottom: 1.5rem; }
        .resorts-title { margin: 0 0 .625rem; font-size: 1.0625rem; font-weight: 600; color: #0f172a; }
        .resorts-grid {
            display: flex; flex-wrap: wrap; gap: .5rem;
        }
        .resort-chip {
            display: inline-flex; align-items: baseline; gap: .375rem;
            border: 1px solid #c7d2fe; border-radius: 999px; padding: .4375rem .875rem;
            font-size: .875rem; color: #3730a3; text-decoration: none; background: #eef2ff;
        }
        .resort-chip:hover { border-color: #4f46e5; background: #e0e7ff; }
        .resort-chip-count { font-size: .75rem; color: #6366f1; }
</style>
    <link rel="stylesheet" href="/search-form.css?v=<%= HotelsFormat.AssetVersion("~/search-form.css") %>" />
</head>
<body>
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
            <%-- ИИ-помощник. Значок тот же, что у кнопки на лендингах: облачко разговора с
                 крышей дома внутри — чтобы человек узнавал одно и то же место. --%>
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
            <%-- Значок посетителя: вошёл — кружок с буквой почты и ссылкой в кабинет,
                 не вошёл — человечек со ссылкой на вход. Разметку собирает
                 HotelsApp.Accounts.HeaderAvatar: шапка на сайте не общий контрол, а копия
                 в каждой странице, и одно место на всех избавляет от полусотни
                 одинаковых правок. --%>
            <%= HotelsApp.Accounts.HeaderAvatar() %>
        </div>
    </header>

    <% If String.IsNullOrEmpty(ErrorMessage) AndAlso AvailableFedOkrugs.Count > 0 Then %>
    <div class="mobile-topbar">
        <span class="mobile-topbar-title"><%= GetPageTitle() %></span>
        <button type="button" class="btn-open-filters" onclick="openFiltersModal()">☰ Округа</button>
    </div>
    <% End If %>

    <div class="container">
        <%-- Поиск гостиниц прямо из каталога — та же форма, что на главной и
             на лендингах (SearchForm.ascx), и уходит туда же: POST на /online. Каталог
             отвечает на вопрос "что есть в городе", а отсюда человек сразу идёт
             искать жильё, не возвращаясь на главную.

             Выше h1 и вне веток с ошибкой: контрол с runat="server" может быть на
             странице только один — одно место для всех веток разметки и сразу
             под шапкой, где его и ищут. --%>
        <uc:SearchForm runat="server" id="SearchFormControl" />
        <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
        <h1><%= GetPageTitle() %></h1>
        <div class="error"><%= H(ErrorMessage) %></div>
        <% ElseIf AvailableFedOkrugs.Count = 0 Then %>

        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <% If ResortCities.Count > 0 Then %>
        <div class="resorts-block">
            <h2 class="resorts-title">Популярные направления<% If Not String.IsNullOrEmpty(ResolvedCountryName) Then %>: <%= H(ResolvedCountryName) %><% End If %></h2>
            <div class="resorts-grid">
                <% For Each resort In ResortCities %>
                <a class="resort-chip" href="<%= CityHref(resort) %>">
                    <span><%= H(resort.CityName) %></span>
                    <% If resort.HotelCount > 0 Then %>
                    <span class="resort-chip-count"><%= H(HotelsFormat.PluralHotelsCount(resort.HotelCount)) %></span>
                    <% End If %>
                </a>
                <% Next %>
            </div>
        </div>
        <% End If %>


        <% If Parts.Count > 0 Then %>
        <div class="streets-grid">
            <% For Each part In Parts %>
            <a class="street-chip" href="<%= PartHref(part) %>">
                <%= H(part.PartName) %>
                <% If Not String.IsNullOrEmpty(part.PartName2) Then %>
                <span class="street-chip-district"><%= H(part.PartName2) %></span>
                <% End If %>
            </a>
            <% Next %>
        </div>
        <% ElseIf CountryCities.Count > 0 Then %>
        <p class="subtitle">В этой стране регионы не выделены — показаны все города.</p>
        <div class="streets-grid">
            <% For Each city In CountryCities %>
            <a class="street-chip" href="<%= CityHref(city) %>"><%= H(city.CityName) %></a>
            <% Next %>
        </div>
        <% Else %>
        <div class="empty">Регионы и города не найдены.</div>
        <% End If %>
        <% Else %>

        <h1><%= GetPageTitle() %></h1>
        <p class="subtitle"><%= H(GetPageSnippet()) %></p>

        <% If ResortCities.Count > 0 Then %>
        <div class="resorts-block">
            <h2 class="resorts-title">Популярные направления<% If Not String.IsNullOrEmpty(ResolvedCountryName) Then %>: <%= H(ResolvedCountryName) %><% End If %></h2>
            <div class="resorts-grid">
                <% For Each resort In ResortCities %>
                <a class="resort-chip" href="<%= CityHref(resort) %>">
                    <span><%= H(resort.CityName) %></span>
                    <% If resort.HotelCount > 0 Then %>
                    <span class="resort-chip-count"><%= H(HotelsFormat.PluralHotelsCount(resort.HotelCount)) %></span>
                    <% End If %>
                </a>
                <% Next %>
            </div>
        </div>
        <% End If %>


        <div id="modalBackdrop" class="modal-backdrop" onclick="closeFiltersModal()"></div>

        <div class="page-layout">
            <aside class="sidebar" id="filtersPanel">
                <div class="sidebar-mobile-header">
                    <span>Округа</span>
                    <button type="button" class="btn-close-filters" onclick="closeFiltersModal()" aria-label="Закрыть">×</button>
                </div>

                <div class="filter-group">
                    <label>Федеральный округ</label>
                    <div class="streets-districts">
                        <% For Each okrug In AvailableFedOkrugs %>
                        <a class="district-link<%= If(SelectedFedOkrugId = okrug.FedOkrugId, " is-active", "") %>"
                           href="<%= FedOkrugOptionUrl(okrug.FedOkrugId) %>"><%= H(okrug.FedOkrugName) %></a>
                        <% Next %>
                    </div>
                    <% If SelectedFedOkrugId > 0 Then %>
                    <a class="district-clear" href="<%= ClearFedOkrugUrl() %>">Сбросить округ</a>
                    <% End If %>
                </div>
            </aside>

            <main class="content">

        <% If Parts.Count > 0 Then %>
        <div class="streets-grid">
            <% For Each part In Parts %>
            <a class="street-chip" href="<%= PartHref(part) %>">
                <%= H(part.PartName) %>
                <% If Not String.IsNullOrEmpty(part.PartName2) Then %>
                <span class="street-chip-district"><%= H(part.PartName2) %></span>
                <% End If %>
            </a>
            <% Next %>
        </div>
        <% ElseIf CountryCities.Count > 0 Then %>
        <p class="subtitle">В этой стране регионы не выделены — показаны все города.</p>
        <div class="streets-grid">
            <% For Each city In CountryCities %>
            <a class="street-chip" href="<%= CityHref(city) %>"><%= H(city.CityName) %></a>
            <% Next %>
        </div>
        <% Else %>
        <div class="empty">Регионы и города не найдены.</div>
        <% End If %>

            </main>
        </div>

        <script type="text/javascript">
            function openFiltersModal() {
                document.getElementById('filtersPanel').classList.add('open');
                document.getElementById('modalBackdrop').classList.add('open');
                document.body.style.overflow = 'hidden';
            }
            function closeFiltersModal() {
                document.getElementById('filtersPanel').classList.remove('open');
                document.getElementById('modalBackdrop').classList.remove('open');
                document.body.style.overflow = '';
            }
</script>

        <% End If %>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
