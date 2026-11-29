<%@ Control Language="VB" AutoEventWireup="true" CodeFile="RaspForm.ascx.vb" Inherits="RaspForm" %>
<%@ Import Namespace="HotelsApp" %>

<form method="get" action="<%= H(Action) %>" id="raspForm">
    <div class="rasp-bar">
        <div class="rasp-field">
            <label for="raspFrom">Откуда</label>
            <input type="text" id="raspFrom" name="from" value="<%= H(FromValue) %>" placeholder="Город" autocomplete="off" />
            <input type="hidden" id="raspFromId" name="from_id" value="<%= H(FromId) %>" />
        </div>

        <%-- Ссылка, а не кнопка: меняет местами уже выбранные города и уводит на готовый
             адрес, без отправки формы. Пустой адрес — просто пустая колонка. --%>
        <% If Not String.IsNullOrEmpty(SwapUrl) Then %>
        <a class="rasp-swap" href="<%= H(SwapUrl) %>" title="Поменять местами" aria-label="Поменять местами">⇄</a>
        <% End If %>

        <div class="rasp-field">
            <label for="raspTo">Куда</label>
            <input type="text" id="raspTo" name="to" value="<%= H(ToValue) %>" placeholder="<%= H(ToPlaceholder) %>" autocomplete="off" />
            <input type="hidden" id="raspToId" name="to_id" value="<%= H(ToId) %>" />
        </div>

        <div class="rasp-field">
            <label for="raspDate">Когда</label>
            <input type="date" id="raspDate" name="date" value="<%= H(DateValue) %>"
                   min="<%= H(MinDateValue) %>" max="<%= H(MaxDateValue) %>" />
        </div>

        <%-- Кнопка отправки формы либо ссылка — смотря что просила страница.
             Ссылка нужна там, где искать рейсы у нас уже негде и человека надо увести
             к партнёру: тогда поля формы в запрос не идут вовсе, и это правильно —
             адрес партнёра наши имена полей всё равно не понимает. --%>
        <% If String.IsNullOrEmpty(SubmitUrl) Then %>
        <button type="submit" class="rasp-submit"><%= H(SubmitText) %></button>
        <% Else %>
        <a class="rasp-submit rasp-submit-partner" href="<%= H(SubmitUrl) %>"
           target="_blank" rel="nofollow noindex noopener"><%= H(SubmitText) %></a>
        <% End If %>
    </div>
</form>
