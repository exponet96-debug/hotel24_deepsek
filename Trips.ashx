<%@ WebHandler Language="VB" Class="TripsHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Сохранение планов поездок: /trips.ashx
'''
''' Два действия, оба только для вошедшего:
'''   save   — запомнить то, что помощник только что собрал (кнопка «Сохранить поездку»
'''            под ответом в чате). В ответ приезжает адрес страницы плана;
'''   remove — убрать план из кабинета.
'''
''' Снимок находки приходит из браузера: сервер прошлый ответ помощника не помнит —
''' переписку держит страница. Отсюда меры: ручка работает только со СВОИМИ записями
''' вошедшего, размер снимка ограничен (TripPlans.MaxSnapshotLength), а показывает его
''' страница плана с экранированием. Подделать человек может только собственный план,
''' который больше никто не увидит.
'''
''' От запроса с чужого сайта — тот же разовый ключ формы, что у избранного и
''' сохранённых поисков (поле fk, парное к cookie h24_fk).
'''
''' АДРЕС ТОЛЬКО В НИЖНЕМ РЕГИСТРЕ: /trips.ashx — правило Lowercase_urls отдаёт на адрес
''' с заглавной 301, а после 301 браузер повторяет запрос методом GET.
''' </summary>
Public Class TripsHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.AppendHeader("Cache-Control", "no-store")

        Dim account As AccountRow = Accounts.Current()

        If account Is Nothing Then
            Write(context, False, "Войдите, чтобы сохранить поездку.", 0)
            Return
        End If

        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            Write(context, False, "Только POST.", 0)
            Return
        End If

        If Not Accounts.FormTokenValid(context) Then
            Write(context, False, "Форма устарела, обновите страницу.", 0)
            Return
        End If

        Dim action As String = Field(context, "action")
        Dim detail As String = ""

        If action = "remove" Then
            TripPlans.Remove(account.Id, LongNumber(Field(context, "id")), detail)
            Write(context, True, "", 0)
            Return
        End If

        If action <> "save" Then
            Write(context, False, "Непонятное действие.", 0)
            Return
        End If

        Dim plan As New TripPlan()

        plan.Title = Field(context, "title")
        plan.FromCity = Field(context, "from")
        plan.ToCity = Field(context, "to")
        plan.TravelDate = Field(context, "traveldate")
        plan.CheckIn = Field(context, "checkin")
        plan.CheckOut = Field(context, "checkout")
        plan.Adults = Number(Field(context, "adults"))
        plan.Reply = Field(context, "reply")
        plan.Snapshot = Field(context, "snapshot")

        Dim savedId As Long = 0
        Dim failure As String = TripPlans.Save(account.Id, plan, savedId, detail)

        If failure.Length > 0 Then
            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(context.Request) Then
                failure &= " (" & detail & ")"
            End If

            Write(context, False, failure, 0)
            Return
        End If

        Write(context, True, "", savedId)
    End Sub

    Private Shared Sub Write(context As HttpContext, ok As Boolean, message As String, planId As Long)
        Dim answer As New Dictionary(Of String, Object)

        answer("ok") = ok
        answer("message") = message

        If planId > 0 Then
            answer("id") = planId
            answer("url") = "/trip?id=" & planId.ToString(CultureInfo.InvariantCulture)
        End If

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
