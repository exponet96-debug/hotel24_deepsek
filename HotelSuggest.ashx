<%@ WebHandler Language="VB" Class="HotelSuggestHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Подсказка по названию гостиницы для поля "Куда поедете?" — в дополнение к
''' CitySuggest.ashx, который подсказывает города. Тот ходит в API Яндекса, этот — в
''' свою базу (bigdata.dbo.Hotels, колонка name_ru, см. add_hotels_name_ru.sql).
'''
''' Запрос: GET HotelSuggest.ashx?q=Азим
''' Ответ:  [{"name":"Азимут Отель Москва","locality":"Москва","url":"https://...","stars":4}]
'''
''' Пустой массив, если колонки name_ru ещё нет или ничего не нашлось — форма поиска от
''' этого не меняется, просто не показывает гостиниц.
''' </summary>
Public Class HotelSuggestHandler
    Implements IHttpHandler

    ' Больше десяти строк в выпадающий список не помещается: под ними ещё города.
    Private Const MaxResults As Integer = 8

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8: тот пишет BOM в начало
        ' ответа, из-за которого JSON.parse в браузере падает на внешне нормальном ответе
        ' (подробности — в Districts.ashx).
        context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

        Dim q As String = context.Request.QueryString("q")

        If String.IsNullOrWhiteSpace(q) OrElse q.Trim().Length < 2 Then
            context.Response.Write("[]")
            Return
        End If

        ' city — необязательное сужение до одного города. Его передаёт модалка "Отель по
        ' названию" на лендинге: человек уже смотрит конкретный город, и гостиница с другого
        ' конца страны ему там не нужна. Подсказка в форме поиска города не передаёт — там
        ' человек ещё только выбирает, куда ехать.
        Dim city As String = context.Request.QueryString("city")

        Dim items As List(Of HotelsDb.HotelSuggestItem)
        Try
            items = HotelsDb.SuggestHotelsByName(q, MaxResults, city)

            ' В этом городе ничего не нашлось — ищем по всей базе. Пустой список в модалке
            ' выглядит как поломка, а строка с чужим городом сразу объясняет себя: город
            ' показан второй строкой у каждой гостиницы.
            If items.Count = 0 AndAlso Not String.IsNullOrWhiteSpace(city) Then
                items = HotelsDb.SuggestHotelsByName(q, MaxResults)
            End If
        Catch
            context.Response.Write("[]")
            Return
        End Try

        Dim payload As New List(Of Dictionary(Of String, Object))()
        For Each item As HotelsDb.HotelSuggestItem In items
            If String.IsNullOrEmpty(item.Name) OrElse String.IsNullOrEmpty(item.HotelUrl) Then
                Continue For
            End If

            Dim row As New Dictionary(Of String, Object)()
            row("name") = item.Name
            row("locality") = item.Locality
            ' Ссылка достраивается тем же EnrichBigDataHotelUrl, что и в карточках выдачи:
            ' партнёрский код и даты должны быть и здесь, иначе переход из подсказки уйдёт
            ' без нашей атрибуции.
            row("url") = HotelsFormat.EnrichBigDataHotelUrl(item.HotelUrl, item.Locality)
            row("stars") = item.Stars
            payload.Add(row)
        Next

        Dim serializer As New JavaScriptSerializer()
        context.Response.Write(serializer.Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
