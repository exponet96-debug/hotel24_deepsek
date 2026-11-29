<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="Rasp.aspx.vb" Inherits="RaspPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>
<%@ Register Src="~/RaspResults.ascx" TagPrefix="uc" TagName="RaspResults" %>
<%@ Register Src="~/RaspForm.ascx" TagPrefix="uc" TagName="RaspForm" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title><%= H(GetPageTitle()) %> — Hotel24</title>
    <meta name="description" content="Расписание поездов, электричек, автобусов и самолётов между городами — по данным Яндекс.Расписаний." />

    <%-- noindex, nofollow. Было noindex, follow — изменилась только вторая половина.

         noindex: страница целиком состоит из чужих данных, которые меняются каждый
         день, и в индексе от неё пользы нет — как и у страницы поиска отелей.

         nofollow: ссылки с этой страницы ведут к партнёру (travel.yandex.ru) и
         размечать их как обычные нельзя — это партнёрские ссылки, и по правилам
         поисковиков вес по ним передаваться не должен. Одним тегом на страницу это
         делается надёжнее, чем rel на каждой ссылке в разметке и в JS. --%>
    <meta name="robots" content="noindex, nofollow" />

    <%-- Канонический адрес — всегда голый /rasp, без параметров поиска: форма уходит на
         /rasp методом GET, и каждый поиск даёт свой адрес
         (?from=...&to=...&date=...&transport=...).

         Оговорка на будущее: вместе с noindex выше это противоречивая пара сигналов —
         поисковикам говорят одновременно "не индексируй" и "вот правильный адрес для
         индекса", и руководства обоих рекомендуют так не делать. Тег оставлен
         сознательно: если noindex когда-нибудь снимут, canonical сразу не даст уйти в
         индекс тысячам почти одинаковых страниц под каждое сочетание городов и дат.
         Страницы под конкретные направления у нас уже есть, и это не /rasp: лендинги
         "ж/д билеты город — город" (TrainLanding.aspx), у них свой canonical на себя. --%>
    <link rel="canonical" href="https://www.hotel24.ru/rasp" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <link rel="stylesheet" href="/rasp-form.css?v=<%= HotelsFormat.AssetVersion("~/rasp-form.css") %>" />
    <link rel="stylesheet" href="/rasp-results.css?v=<%= HotelsFormat.AssetVersion("~/rasp-results.css") %>" />

    <style>
        .content-page { max-width: 1040px; margin: 0 auto; padding: 1rem 0 2rem; }

        .rasp-table { width: 100%; border-collapse: collapse; font-size: .875rem; }
        .rasp-table th {
            text-align: left; padding: .5rem .625rem;
            border-bottom: 1px solid #e2e8f0; color: #64748b; font-weight: 600; font-size: .75rem;
            text-transform: uppercase; letter-spacing: .3px;
        }
        .rasp-table td { padding: .625rem; border-bottom: 1px solid #f1f5f9; color: #0f172a; vertical-align: top; }
        .rasp-table td.rasp-cell-time { font-weight: 600; white-space: nowrap; }
        .rasp-secondary { color: #64748b; }

        .rasp-raw {
            margin: .5rem 0 0; padding: .875rem 1rem; border-radius: .625rem;
            background: #0f172a; color: #e2e8f0; font-size: .75rem; line-height: 1.5;
            white-space: pre-wrap; word-break: break-all; max-height: 30rem; overflow: auto;
        }
        .rasp-error {
            padding: .75rem 1rem; border-radius: .625rem;
            background: #fef3c7; color: #92400e; font-size: .875rem; margin: 1.25rem 0;
        }
</style>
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

    <div class="container">
        <div class="content-page">
            <h1><%= H(GetPageTitle()) %></h1>
            <p class="subtitle">Поезда, электрички, автобусы и самолёты. Данные — Яндекс.Расписания.</p>

            <%-- Форма GET: адрес остаётся осмысленным, им можно поделиться. Подписывать тут
                 нечего — параметры ведут только к чужому справочному API. Поля from/to — это
                 название города, оно резолвится по своему справочнику; если название
                 неоднозначное, страница ниже предложит выбрать. --%>
            <uc:RaspForm runat="server" id="SearchBar" />

            <div class="rasp-quick-row">
                <div class="rasp-quick-cell">
                    <% For Each quickCity In QuickCities %>
                    <a class="rasp-chip" href="<%= QuickCityUrl("from", quickCity) %>"><%= H(quickCity) %></a>
                    <% Next %>
                </div>
                <div class="rasp-quick-cell is-swap"></div>
                <div class="rasp-quick-cell">
                    <% For Each quickCity In QuickCities %>
                    <a class="rasp-chip" href="<%= QuickCityUrl("to", quickCity) %>"><%= H(quickCity) %></a>
                    <% Next %>
                </div>
                <div class="rasp-quick-cell">
                    <a class="rasp-chip<%= If(IsQuickDateActive(0), " is-active", "") %>" href="<%= QuickDateUrl(0) %>">Сегодня</a>
                    <a class="rasp-chip<%= If(IsQuickDateActive(1), " is-active", "") %>" href="<%= QuickDateUrl(1) %>">Завтра</a>
                </div>
                <div class="rasp-quick-cell is-submit"></div>
            </div>

            <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
            <div class="rasp-error"><%= H(ErrorMessage) %></div>
            <% End If %>

            <%-- Название города оказалось неоднозначным — предлагаем выбрать, какой имелся в виду. --%>
            <% If FromChoices.Count > 0 Then %>
            <div class="rasp-section-title">Уточните город отправления</div>
            <div class="rasp-chips">
                <% For Each city In FromChoices %>
                <a class="rasp-chip" href="<%= CityChoiceUrl("from", city) %>"><%= H(city.CityName) %><% If Not String.IsNullOrEmpty(city.RegionName) Then %><span class="rasp-chip-note"><%= H(city.RegionName) %></span><% End If %></a>
                <% Next %>
            </div>
            <% End If %>

            <% If ToChoices.Count > 0 Then %>
            <div class="rasp-section-title">Уточните город прибытия</div>
            <div class="rasp-chips">
                <% For Each city In ToChoices %>
                <a class="rasp-chip" href="<%= CityChoiceUrl("to", city) %>"><%= H(city.CityName) %><% If Not String.IsNullOrEmpty(city.RegionName) Then %><span class="rasp-chip-note"><%= H(city.RegionName) %></span><% End If %></a>
                <% Next %>
            </div>
            <% End If %>

            <% If FromCity Is Nothing AndAlso FromChoices.Count = 0 AndAlso Not String.IsNullOrEmpty(FromQuery) Then %>
            <div class="rasp-empty">Город «<%= H(FromQuery) %>» не найден. Попробуйте начало названия — например, «Тул».</div>
            <% End If %>

            <% If FromCity IsNot Nothing Then %>

                <div class="rasp-dates">
                    <% If Not String.IsNullOrEmpty(DateShiftUrl(-1)) Then %>
                    <a class="rasp-dates-arrow" href="<%= DateShiftUrl(-1) %>" title="Раньше" aria-label="Раньше">‹</a>
                    <% Else %>
                    <span class="rasp-dates-arrow is-disabled" aria-hidden="true">‹</span>
                    <% End If %>

                    <div class="rasp-dates-strip">
                        <% For Each stripDay In DateStripDays() %>
                        <a class="rasp-day<%= If(IsScheduleDate(stripDay), " is-active", "") %>" href="<%= DateUrl(stripDay) %>"><%= H(FormatDateChip(stripDay)) %></a>
                        <% Next %>
                    </div>

                    <% If Not String.IsNullOrEmpty(DateShiftUrl(1)) Then %>
                    <a class="rasp-dates-arrow" href="<%= DateShiftUrl(1) %>" title="Позже" aria-label="Позже">›</a>
                    <% Else %>
                    <span class="rasp-dates-arrow is-disabled" aria-hidden="true">›</span>
                    <% End If %>
                </div>

                <div class="rasp-chips">
                    <% For Each transport In TransportTypes %>
                    <a class="rasp-chip<%= If(transport.Key = SelectedTransportType, " is-active", "") %>" href="<%= TransportUrl(transport.Key) %>"><%= H(transport.Value) %></a>
                    <% Next %>
                </div>

                <% If HasRouteSearch() Then %>

                    <%-- Режим "откуда → куда": рейсы между городами. Карточки рисует общий
                         контрол — те же, что на лендингах "ж/д билеты город — город". --%>
                    <uc:RaspResults runat="server" id="RouteResults" />

                <% Else %>

                    <%-- Режим "только откуда": станции рядом и расписание выбранной. --%>
                    <div class="rasp-section-title">Станции рядом с городом <%= H(FromCity.CityName) %></div>

                    <% If Stations.Count = 0 Then %>
                    <div class="rasp-empty">Станций рядом не нашлось.</div>
                    <% Else %>
                    <div class="rasp-chips">
                        <% For Each station In Stations %>
                        <a class="rasp-chip<%= If(station.Code = SelectedStationCode, " is-active", "") %>" href="<%= StationUrl(station.Code) %>">
                            <%= H(station.Title) %>
                            <span class="rasp-chip-note"><%= H(TransportLabel(station.TransportType)) %><% If station.DistanceKm > 0 Then %>, <%= H(HotelsFormat.FormatDistance(station.DistanceKm)) %><% End If %></span>
                        </a>
                        <% Next %>
                    </div>
                    <% End If %>

                    <% If Not String.IsNullOrEmpty(SelectedStationCode) Then %>
                    <div class="rasp-section-title">Расписание: <%= H(SelectedStationTitle) %></div>

                    <% If Threads.Count = 0 Then %>
                    <div class="rasp-empty">На эту дату рейсов не нашлось. Попробуйте другой день или другой вид транспорта.</div>
                    <% Else %>
                    <table class="rasp-table">
                        <thead>
                            <tr>
                                <th>Отправление</th>
                                <th>Прибытие</th>
                                <th>Рейс</th>
                                <th>Перевозчик</th>
                            </tr>
                        </thead>
                        <tbody>
                            <% For Each thread In Threads %>
                            <tr>
                                <td class="rasp-cell-time"><%= H(FormatTime(thread.Departure)) %></td>
                                <td class="rasp-cell-time"><%= H(FormatTime(thread.Arrival)) %></td>
                                <td>
                                    <%= H(thread.Title) %>
                                    <% If Not String.IsNullOrEmpty(thread.Number) Then %>
                                    <div class="rasp-secondary"><%= H(thread.Number) %><% If Not String.IsNullOrEmpty(TransportLabel(thread.TransportType)) Then %> · <%= H(TransportLabel(thread.TransportType)) %><% End If %></div>
                                    <% End If %>
                                </td>
                                <td class="rasp-secondary"><%= H(thread.CarrierTitle) %></td>
                            </tr>
                            <% Next %>
                        </tbody>
                    </table>
                    <p class="rasp-note">Расписание может меняться — точное время смотрите у перевозчика.</p>
                    <% End If %>
                    <% End If %>

                <% End If %>

                <% If Not String.IsNullOrEmpty(RawResponse) Then %>
                <div class="rasp-section-title">Ответ API (отладка)</div>
                <pre class="rasp-raw"><%= H(RawResponse) %></pre>
                <% End If %>

            <% End If %>
        </div>
    </div>

    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>

    <uc:Footer runat="server" id="SiteFooterControl" />
    <script src="/rasp.js?v=<%= HotelsFormat.AssetVersion("~/rasp.js") %>"></script>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>
</body>
</html>
