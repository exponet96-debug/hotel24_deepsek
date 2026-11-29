<%@ Control Language="VB" AutoEventWireup="true" CodeFile="RaspResults.ascx.vb" Inherits="RaspResults" %>
<%@ Import Namespace="HotelsApp" %>

<% If Segments.Count = 0 Then %>
<div class="rasp-empty"><%= H(EmptyText) %></div>
<% If Not String.IsNullOrEmpty(BuyUrl) Then %>
<p class="rasp-buy-line"><a class="rasp-buy-link" href="<%= H(BuyUrl) %>" target="_blank" rel="nofollow noindex noopener">Посмотреть этот маршрут на Яндекс Путешествиях →</a></p>
<% End If %>
<% Else %>

<% If Not String.IsNullOrEmpty(Title) Then %>
<% Dim minPrice As String = MinPriceLabel() %>
<h2 class="rasp-result-title"><%= H(Title) %><% If Not String.IsNullOrEmpty(minPrice) Then %> <span class="rasp-result-price"><%= H(minPrice) %></span><% End If %></h2>
<% End If %>

<% Dim headerUrl As String = HeaderBuyUrl() %>
<% If Not String.IsNullOrEmpty(headerUrl) Then %>
<p class="rasp-buy-line"><a class="rasp-buy-link" href="<%= H(headerUrl) %>" target="_blank" rel="nofollow noindex noopener"><%= H(HeaderBuyText()) %></a></p>
<% End If %>

<div class="rasp-cards">
    <% For Each segment In Segments %>
    <div class="rasp-card">

        <div class="rasp-col rasp-col-point">
            <div class="rasp-time-row">
                <span class="rasp-time"><%= H(RaspFormat.TimeText(segment.Departure)) %></span>
                <span class="rasp-time-date"><%= H(RaspFormat.ShortDate(segment.Departure)) %></span>
            </div>
            <div class="rasp-station"><%= H(segment.FromTitle) %></div>
        </div>

        <div class="rasp-col rasp-col-point">
            <div class="rasp-time-row">
                <span class="rasp-time"><%= H(RaspFormat.TimeText(segment.Arrival)) %></span>
                <span class="rasp-time-date"><%= H(RaspFormat.ShortDate(segment.Arrival)) %></span>
            </div>
            <div class="rasp-station"><%= H(segment.ToTitle) %></div>
        </div>

        <div class="rasp-col rasp-col-info">
            <div class="rasp-duration"><%= H(RaspFormat.Duration(segment.DurationSeconds)) %></div>
            <div class="rasp-train">
                <% If Not String.IsNullOrEmpty(segment.Number) Then %><span class="rasp-train-number"><%= H(segment.Number) %></span> <% End If %>
                <% If Not String.IsNullOrEmpty(segment.Title) Then %><span class="rasp-train-title"><%= H(segment.Title) %></span><% ElseIf String.IsNullOrEmpty(segment.Number) Then %><span class="rasp-train-title"><%= H(RaspFormat.TransportLabel(segment.TransportType)) %></span><% End If %>
                <% If Not String.IsNullOrEmpty(segment.CarrierTitle) Then %><span class="rasp-train-carrier"> · <%= H(segment.CarrierTitle) %></span><% End If %>
            </div>
            <% If segment.HasTransfers Then %>
            <div class="rasp-train-carrier">с пересадками</div>
            <% End If %>
        </div>

        <div class="rasp-col rasp-col-places">
            <% For Each place In RaspFormat.SegmentPlaces(segment) %>
            <div class="rasp-place">
                <span class="rasp-place-name"><%= H(place.Name) %></span>
                <span class="rasp-place-price"><%= H(RaspFormat.PlacePrice(place)) %></span>
            </div>
            <% Next %>
        </div>

        <div class="rasp-col rasp-col-price">
            <% If Not String.IsNullOrEmpty(RaspFormat.SegmentPrice(segment)) Then %>
            <div class="rasp-price"><%= H(RaspFormat.SegmentPrice(segment)) %></div>
            <% End If %>
            <% If Not String.IsNullOrEmpty(SegmentBuyUrl(segment)) Then %>
            <a class="rasp-buy-btn" href="<%= H(SegmentBuyUrl(segment)) %>" target="_blank" rel="nofollow noindex noopener"><%= H(SegmentBuyText(segment)) %></a>
            <% End If %>
        </div>

    </div>
    <% Next %>
</div>

<% If Not String.IsNullOrEmpty(NoteText) Then %>
<p class="rasp-note"><%= H(NoteText) %></p>
<% End If %>

<% If String.IsNullOrEmpty(MinPriceLabel()) Then %>
<p class="rasp-note">Цен по этим рейсам API не прислал — приходят они не для всех направлений и видов транспорта.</p>
<% End If %>

<% End If %>
