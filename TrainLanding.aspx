<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="TrainLanding.aspx.vb" Inherits="TrainLandingPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>
<%@ Register Src="~/RaspResults.ascx" TagPrefix="uc" TagName="RaspResults" %>
<%@ Register Src="~/RaspForm.ascx" TagPrefix="uc" TagName="RaspForm" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <% If FromCity IsNot Nothing AndAlso ToCity IsNot Nothing Then %>
    <title><%= H(GetPageTitle()) %> — Hotel24</title>
    <meta name="description" content="<%= H(GetPageDescription()) %>" />
    <meta name="robots" content="<%= H(RobotsValue()) %>" />
    <link rel="canonical" href="https://www.hotel24.ru<%= H(CanonicalPath()) %>" />
    <% Else %>
    <title>Страница не найдена — Hotel24</title>
    <meta name="robots" content="noindex, follow" />
    <% End If %>
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
    <link rel="stylesheet" href="/rasp-form.css?v=<%= HotelsFormat.AssetVersion("~/rasp-form.css") %>" />
    <link rel="stylesheet" href="/rasp-results.css?v=<%= HotelsFormat.AssetVersion("~/rasp-results.css") %>" />

    <style>
        .content-page { max-width: 1040px; margin: 0 auto; padding: 1rem 0 2rem; }

        .train-title { margin: .5rem 0 .375rem; font-size: 1.75rem; font-weight: 700; color: #0f172a; }
        .train-lead { margin: 0 0 1.25rem; color: #64748b; font-size: .9375rem; }

        .train-error {
            padding: .75rem 1rem; border-radius: .625rem;
            background: #fef3c7; color: #92400e; font-size: .875rem; margin: 1.25rem 0;
        }

        .train-form { margin: 0 0 1.5rem; }

        .train-links { display: flex; flex-wrap: wrap; gap: .5rem; margin: 1.75rem 0 0; }
        .train-link {
            padding: .5rem .875rem; border-radius: .625rem; border: 1px solid #e2e8f0;
            background: #fff; color: #0f172a; font-size: .875rem; text-decoration: none;
        }
        .train-link:hover { border-color: #4f46e5; color: #3730a3; }

        .train-about { margin: 1.75rem 0 0; color: #475569; font-size: .9375rem; line-height: 1.6; }
        .train-about h2 { margin: 0 0 .5rem; font-size: 1.0625rem; font-weight: 600; color: #0f172a; }
    </style>
</head>
<body>

    <div class="container">
        <div class="content-page">

            <% If FromCity Is Nothing OrElse ToCity Is Nothing Then %>

            <h1 class="train-title">Страница не найдена</h1>
            <p class="train-lead">Такого направления у нас нет. Посмотрите расписание в <a href="https://travel.yandex.ru/trains/?affiliate_clid=2767477&erid=5jtCeReNx12oajjGdv7hBCK&utm_source=distribution&utm_medium=cpa" target="_blank" rel="nofollow noindex noopener">поиске рейсов Яндекс Путешествий</a>.</p>

            <% Else %>

            <h1 class="train-title">Ж/д билеты <%= H(RouteName()) %></h1>
            <p class="train-lead">Расписание поездов на <%= H(RaspFormat.DayAndMonth(ScheduleDate)) %>: время отправления и прибытия, вокзалы, время в пути и цены билетов.</p>

            <%-- Та же полоса поиска, что на /rasp, но города уже вписаны: менять надо дату,
                 а не набирать маршрут заново. --%>
            <div class="train-form">
                <uc:RaspForm runat="server" id="SearchBar" />
            </div>

            <% If Not String.IsNullOrEmpty(ErrorMessage) Then %>
            <div class="train-error"><%= H(ErrorMessage) %></div>
            <% End If %>

            <div class="rasp-dates">
                <div class="rasp-dates-strip">
                    <% For Each stripDay In DateStripDays() %>
                    <a class="rasp-day<%= If(IsScheduleDate(stripDay), " is-active", "") %>" href="<%= DateUrl(stripDay) %>"><%= H(FormatDateChip(stripDay)) %></a>
                    <% Next %>
                </div>
            </div>

            <uc:RaspResults runat="server" id="RouteResults" />

            <div class="train-links">
                <a class="train-link" href="<%= RaspSearchUrl() %>">Другие дни и виды транспорта</a>
                <a class="train-link" href="<%= CityHotelsUrl(ToCity) %>">Гостиницы <%= H(CityIn(ToCity)) %></a>
                <a class="train-link" href="<%= CityHotelsUrl(FromCity) %>">Гостиницы <%= H(CityIn(FromCity)) %></a>
            </div>

            <div class="train-about">
                <h2>О направлении <%= H(RouteName()) %></h2>
                <p>
                    Расписание приходит из Яндекс.Расписаний и меняется вместе с расписанием перевозчика,
                    поэтому перед поездкой сверяйтесь с ним же. Цены показаны там, где их отдаёт сервис:
                    это цена самого дешёвого места в поезде, без учёта мест, которые уже выкупили.
                    Билеты продаёт Яндекс Путешествия — кнопка в карточке ведёт на этот же маршрут и день.
                </p>
                <p>
                    Приехали — остановитесь: у нас собраны <a href="<%= CityHotelsUrl(ToCity) %>">гостиницы <%= H(CityIn(ToCity)) %></a>
                    с ценами, картой и отзывами.
                </p>
            </div>

            <% End If %>

        </div>
    </div>

    <% If FromCity IsNot Nothing AndAlso ToCity IsNot Nothing Then %>
    <div class="container">
        <%= RenderBreadcrumbs() %>
    </div>
    <% End If %>

    <uc:Footer runat="server" id="SiteFooterControl" />

    <script src="/rasp.js?v=<%= HotelsFormat.AssetVersion("~/rasp.js") %>"></script>
    <script src="/wishlist.js?v=<%= HotelsFormat.AssetVersion("~/wishlist.js") %>"></script>

</body>
</html>
