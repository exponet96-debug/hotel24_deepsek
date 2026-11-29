<%@ WebHandler Language="VB" Class="StreetGuideHandler" %>

Imports System
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Отдаёт рассказ об улице для блока внизу лендинга — см. StreetGuide.
'''
''' Принимает ТОЛЬКО номер места: ?s= — улица, ?m= — станция метро, ?v= — вокзал или
''' аэропорт, ?a= — район города, ?b= — автовокзал, ?h= — концертный зал, ?p= — пляж,
''' ?c= — город.
''' Названия берутся по нему из базы: пустить в задание модели строку из адреса запроса
''' значило бы отдать ей перо любому, кто этот адрес наберёт.
'''
''' Обращаться надо строчными буквами — /streetguide.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу (с
''' hit.ashx на этом уже обожглись).
'''
''' Ответ — кусок разметки, который страница кладёт в блок. Пусто (204) значит "показывать
''' нечего": улицы нет, модель не ответила или упёрлись в потолок расходов. Страница в
''' этом случае убирает блок целиком.
''' </summary>
Public Class StreetGuideHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        ' Только GET: ручка ничего не меняет, а POST сюда приходил бы только по ошибке.
        If Not String.Equals(context.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.ContentType = "text/plain"
            context.Response.Write("GET only.")
            Return
        End If

        ' Улица, станция или город — по тому, какой параметр пришёл. Нескольких сразу не
        ' бывает: страница ставит ровно один, а если прислали несколько, старше тот, что
        ' точнее — улица, потом станция, потом город.
        Dim kind As String = StreetGuide.StreetKind
        Dim placeId As Integer

        If Not TryReadId(context, "s", placeId) Then
            kind = StreetGuide.MetroKind

            If Not TryReadId(context, "m", placeId) Then
                kind = StreetGuide.VokKind

                If Not TryReadId(context, "v", placeId) Then
                    kind = StreetGuide.AreaKind

                    If Not TryReadId(context, "a", placeId) Then
                        kind = StreetGuide.BusKind

                        If Not TryReadId(context, "b", placeId) Then
                            kind = StreetGuide.HallKind

                            If Not TryReadId(context, "h", placeId) Then
                                kind = StreetGuide.BeachKind

                                ' Пляж — ?p=, а не ?b=: тот уже занят автовокзалом.
                                If Not TryReadId(context, "p", placeId) Then
                                    kind = StreetGuide.CityKind

                                    If Not TryReadId(context, "c", placeId) Then
                                        context.Response.StatusCode = 204
                                        Return
                                    End If
                                End If
                            End If
                        End If
                    End If
                End If
            End If
        End If

        ' ?cached=1 — страница просит ТОЛЬКО готовый рассказ, без обращения к модели. Так
        ' она спрашивает при пагинации и смене фильтров: место на всех страницах выдачи
        ' одно, рассказ о нём тоже, и писать его заново незачем. Нет готового — ответим
        ' 204, и блок на этой странице не появится (на обычной загрузке появится).
        Dim cacheOnly As Boolean = String.Equals(context.Request.QueryString("cached"), "1",
                                                 StringComparison.Ordinal)

        Dim markup As String = ""

        Try
            markup = StreetGuide.Html(kind, placeId, cacheOnly)
        Catch ex As Exception
            ' Рассказ — украшение страницы, а не её содержание: его сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

        ' Не кэшировать нигде, кроме памяти самого приложения (там рассказ и лежит).
        ' Раньше тут стоял private, max-age=3600 — и он ломал даты заезда в партнёрских
        ' ссылках: разметка теперь собирается под сегодняшнее число
        ' (HotelsFormat.FreshenPartnerDates), а ответ, пролежавший в браузере час, после
        ' полуночи уводил к партнёру на вчера. Запросов это добавляет немного: блок
        ' грузится лениво, один раз на просмотр страницы.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    ''' <summary>Номер места из строки запроса. Ноль, минус и мусор не принимаем: по ним
    ''' в справочнике всё равно ничего нет, а ручка должна отвечать "нечего показывать", а
    ''' не ходить в базу.</summary>
    Private Shared Function TryReadId(context As HttpContext, name As String, ByRef placeId As Integer) As Boolean
        If Not Integer.TryParse(context.Request.QueryString(name), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, placeId) Then
            Return False
        End If

        Return placeId > 0
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
