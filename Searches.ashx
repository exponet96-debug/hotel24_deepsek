<%@ WebHandler Language="VB" Class="SearchesHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Сохранённые поиски и слежение за ценой: /searches.ashx
'''
''' Три действия, все только для вошедшего:
'''   save   — запомнить запрос со страницы поиска (кнопка «Следить за ценой»);
'''   remove — убрать его из кабинета;
'''   check  — пересчитать цену по этому запросу прямо сейчас.
'''
''' Про check важно помнить, что это ПЛАТНОЕ действие: пересчёт — такое же обращение к
''' партнёрскому API, как обычный поиск. Поэтому он делается по нажатию человека, а не
''' сам собой, и ограничен потолком в SavedSearches.
'''
''' Ответ всегда JSON и всегда с кодом 200: «вы не вошли» — это не сбой сети, и разбирать
''' его скрипту проще как данные.
'''
''' Защита — та же, что у избранного: ручка работает только со своими записями вошедшего,
''' а от запроса с чужого сайта стоит разовый ключ формы (поле fk, парное к cookie h24_fk).
'''
''' АДРЕС ТОЛЬКО В НИЖНЕМ РЕГИСТРЕ: /searches.ashx — правило Lowercase_urls отдаёт на
''' адрес с заглавной 301, а после 301 браузер повторяет запрос методом GET.
''' </summary>
Public Class SearchesHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.AppendHeader("Cache-Control", "no-store")

        Dim account As AccountRow = Accounts.Current()

        If account Is Nothing Then
            Write(context, False, "Войдите, чтобы следить за ценой.")
            Return
        End If

        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            Write(context, False, "Только POST.")
            Return
        End If

        If Not Accounts.FormTokenValid(context) Then
            Write(context, False, "Форма устарела, обновите страницу.")
            Return
        End If

        Dim action As String = Field(context, "action")
        Dim detail As String = ""

        If action = "save" Then
            Dim failure As String = SavedSearches.Save(account.Id,
                                                       Field(context, "city"),
                                                       Field(context, "place"),
                                                       Number(Field(context, "adults")),
                                                       Field(context, "checkin"),
                                                       Field(context, "checkout"),
                                                       Field(context, "url"),
                                                       detail)

            Write(context, failure.Length = 0, Explain(context, failure, detail))
            Return
        End If

        If action = "remove" Then
            SavedSearches.Remove(account.Id, LongNumber(Field(context, "id")), detail)
            Write(context, True, "")
            Return
        End If

        If action = "check" Then
            Dim failure As String = SavedSearches.Refresh(account.Id, LongNumber(Field(context, "id")), detail)

            Write(context, failure.Length = 0, Explain(context, failure, detail))
            Return
        End If

        Write(context, False, "Непонятное действие.")
    End Sub

    ''' <summary>Сообщение человеку, а владельцу — ещё и подробность базы.</summary>
    Private Shared Function Explain(context As HttpContext, failure As String, detail As String) As String
        If failure.Length = 0 Then
            Return ""
        End If

        If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(context.Request) Then
            Return failure & " (" & detail & ")"
        End If

        Return failure
    End Function

    Private Shared Sub Write(context As HttpContext, ok As Boolean, message As String)
        Dim answer As New Dictionary(Of String, Object)

        answer("ok") = ok
        answer("message") = message

        Dim serializer As New JavaScriptSerializer()

        context.Response.Write(serializer.Serialize(answer))
    End Sub

    Private Shared Function Field(context As HttpContext, name As String) As String
        Dim value As String = context.Request.Form(name)

        If String.IsNullOrEmpty(value) Then
            value = context.Request.QueryString(name)
        End If

        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        Return value.Trim()
    End Function

    Private Shared Function Number(value As String) As Integer
        Dim parsed As Integer

        If Integer.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
            Return parsed
        End If

        Return 0
    End Function

    Private Shared Function LongNumber(value As String) As Long
        Dim parsed As Long

        If Long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
            Return parsed
        End If

        Return 0
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
