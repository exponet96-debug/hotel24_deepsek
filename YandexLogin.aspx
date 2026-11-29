<%@ Page Title="" Language="VB" AutoEventWireup="true" EnableViewState="false" EnableEventValidation="false" CodeFile="YandexLogin.aspx.vb" Inherits="YandexLoginPage" %>
<%@ Import Namespace="HotelsApp" %>
<%@ Register Src="~/Footer.ascx" TagPrefix="uc" TagName="Footer" %>

<!doctype html>
<html lang="ru">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=5" />
    <title>Вход через Яндекс — Hotel24</title>
    <meta name="robots" content="noindex, nofollow" />
    <link rel="icon" href="https://www.hotel24.ru/favicon.ico" />
    <link rel="stylesheet" href="/site.css?v=<%= HotelsFormat.AssetVersion("~/site.css") %>" />
    <link rel="stylesheet" href="/footer.css?v=<%= HotelsFormat.AssetVersion("~/footer.css") %>" />
</head>
<body>
    <header class="site-header">
        <div class="site-header-inner">
            <a href="/" class="site-logo">
                <img src="https://www.hotel24.ru/logo-mid.png" alt="Hotel24" class="site-logo-img" />
            </a>
        </div>
    </header>

    <div class="container">
        <div class="auth-page">
            <h1 class="auth-title">Вход через Яндекс</h1>

            <% If Problem.Length > 0 Then %>
            <p class="auth-problem"><%= HotelsFormat.H(Problem) %></p>
            <% End If %>

            <p class="auth-switch"><a href="/login">Войти с паролем</a> · <a href="/register">Зарегистрироваться</a></p>
        </div>
    </div>

    <%-- Счётчиков на страницах учётной записи нет, см. ShowCounters в Footer.ascx.vb. --%>
    <uc:Footer runat="server" id="SiteFooterControl" ShowCounters="false" />
</body>
</html>
