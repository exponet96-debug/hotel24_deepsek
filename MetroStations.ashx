<%@ WebHandler Language="VB" Class="MetroStationsHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Список станций метро города для модалки выбора станции (#metroModal, Landing.aspx) —
''' подгружается по AJAX при открытии модалки (см. loadMetroStations в landing.js), а не
''' рендерится сразу в разметке страницы: список может быть большим, а модалку открывает
''' не каждый посетитель лендинга. Сама выборка (и OBJECT_ID-проверка на случай отсутствия
''' таблиц metro/vetka в БД) — в HotelsDb.GetMetroStationsForCity, тот же кэш на
''' HttpRuntime.Cache, что уже использует Landing.aspx для проверки "есть ли вообще метро
''' у города" (AvailableMetroStations).
'''
''' Запрос:  GET MetroStations.ashx?s_city=1
''' Ответ:   [{"id":42,"name":"Тверская","lat":55.1,"lng":37.1,"line":"Замоскворецкая линия",
'''           "line_css":"#2DBE2C","url":"/moskva/213/metro/tverskaya/42"}, ...]
'''
''' url — адрес лендинга станции. Нужен затем, что клик по станции в модалке теперь ведёт
''' на её лендинг, а не применяет фильтр (см. обработчик .location-modal-option в
''' landing.js). Собирается здесь, а не на клиенте, по той же формуле, что в каталоге
''' (Metro.aspx.vb.MetroHref): слаг берётся из metro.metro2, и подменять его на Slugify от
''' названия нельзя — у станций с уточнением линии в названии ("Арбатская (Филевская
''' линия)") это РАЗНЫЕ строки, и ссылка со вторым вариантом отдаёт 404. Пустая строка,
''' если города с таким номером нет — тогда клиент оставляет прежнее поведение, фильтр.
''' </summary>
Public Class MetroStationsHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа (3 служебных байта), а fetch().then(r => r.json()) в браузере ломается на
        ' JSON с BOM (SyntaxError, уходит в .catch), хотя во вкладке Network ответ выглядит
        ' нормальным JSON — так и был найден этот баг (см. loadMetroStations в landing.js).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim cityIdRaw As String = context.Request.QueryString("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            context.Response.Write("[]")
            Return
        End If

        Dim items As List(Of HotelsDb.MetroStation) = HotelsDb.GetMetroStationsForCity(cityId)

        ' Слаг города для адресов лендингов. Отдельного запроса это не стоит:
        ' GetCityCenter кэшируется и к этому моменту уже прогрет самим лендингом, с
        ' которого открыли модалку.
        Dim cityBase As String = ""

        Try
            Dim city As GeoPoint = HotelsDb.GetCityCenter(cityId)

            If city IsNot Nothing AndAlso Not String.IsNullOrEmpty(city.CityUrlSlug) Then
                cityBase = "/" & HotelsFormat.UrlSlug(city.CityUrlSlug) & "/" &
                           cityId.ToString(CultureInfo.InvariantCulture) & "/metro/"
            End If
        Catch ex As Exception
            ' Город не прочитался — список станций всё равно отдаём, просто без адресов:
            ' модалка тогда работает как прежде, фильтром.
            cityBase = ""
        End Try

        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To items.Count - 1
            If i > 0 Then
                sb.Append(",")
            End If
            Dim item As HotelsDb.MetroStation = items(i)
            sb.Append("{""id"":").Append(item.StationId).Append(",")
            sb.Append("""name"":""").Append(JsonEscape(item.StationName)).Append(""",")
            sb.Append("""lat"":").Append(item.Latitude.ToString(inv)).Append(",")
            sb.Append("""lng"":").Append(item.Longitude.ToString(inv)).Append(",")
            sb.Append("""line"":""").Append(JsonEscape(item.LineName)).Append(""",")
            sb.Append("""line_css"":""").Append(JsonEscape(item.LineCss)).Append(""",")
            sb.Append("""url"":""").Append(JsonEscape(StationHref(cityBase, item))).Append("""}")
        Next
        sb.Append("]")

        context.Response.Write(sb.ToString())
    End Sub

    ''' <summary>
    ''' Адрес лендинга станции — /{city2}/{city_id}/metro/{slug}/{metro_id}. Пустая строка,
    ''' если слага города нет (cityBase пустой).
    '''
    ''' Slugify от названия — запасной вариант на случай пустого metro2, ровно как в
    ''' Metro.aspx.vb.MetroHref.
    ''' </summary>
    Private Function StationHref(cityBase As String, item As HotelsDb.MetroStation) As String
        If String.IsNullOrEmpty(cityBase) Then
            Return ""
        End If

        Dim slug As String = If(Not String.IsNullOrEmpty(item.Slug), item.Slug,
                                HotelsFormat.Slugify(item.StationName))

        If String.IsNullOrEmpty(slug) Then
            Return ""
        End If

        Return cityBase & HttpUtility.UrlPathEncode(slug) & "/" &
               item.StationId.ToString(CultureInfo.InvariantCulture)
    End Function

    Private Function JsonEscape(value As String) As String
        If value Is Nothing Then
            Return ""
        End If
        Return value.Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "").Replace(vbLf, " ")
    End Function

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
