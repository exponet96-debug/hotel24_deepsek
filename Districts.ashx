<%@ WebHandler Language="VB" Class="DistrictsHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Список районов города для вкладки "Районы" в модалке выбора точки поиска (#locationModal,
''' Landing.aspx) — подгружается по AJAX при переключении на эту вкладку (см. loadDistricts
''' в landing.js), а не рендерится сразу в разметке страницы (тот же приём, что и у станций
''' метро — см. MetroStations.ashx). Сама выборка (и OBJECT_ID-проверка на случай отсутствия
''' таблицы area в БД) — в HotelsDb.GetDistrictsForCity, тот же кэш на HttpRuntime.Cache, что
''' уже использует Landing.aspx для проверки "есть ли вообще районы у города"
''' (AvailableDistricts).
'''
''' Запрос:  GET Districts.ashx?s_city=1
''' Ответ:   [{"id":7,"name":"Центральный округ","lat":55.75,"lng":37.62,
'''           "url":"/moskva/213/area/centralnyy-okrug/7"}, ...]
'''
''' url — адрес лендинга района. Нужен затем, что клик по району в модалке теперь ведёт на
''' его лендинг, а не применяет фильтр (см. обработчик .location-modal-option в
''' landing.js). Собирается здесь, а не на клиенте, по той же формуле, что в каталоге
''' (Districts.aspx.vb): слаг — реальный area.area2 из базы, а не Slugify от названия.
''' Пустая строка, если города или слага нет — тогда клиент оставляет прежнее поведение,
''' фильтр.
''' </summary>
Public Class DistrictsHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа (3 служебных байта), а fetch().then(r => r.json()) в браузере ломается на
        ' JSON с BOM (SyntaxError, уходит в .catch), хотя во вкладке Network ответ выглядит
        ' нормальным JSON — так и был найден этот баг (см. loadDistricts в landing.js).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim cityIdRaw As String = context.Request.QueryString("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            context.Response.Write("[]")
            Return
        End If

        Dim items As List(Of HotelsDb.CityDistrict) = HotelsDb.GetDistrictsForCity(cityId)

        ' Слаг города для адресов лендингов. Отдельного запроса это не стоит:
        ' GetCityCenter кэшируется и к этому моменту уже прогрет самим лендингом, с
        ' которого открыли модалку.
        Dim cityBase As String = ""

        Try
            Dim city As GeoPoint = HotelsDb.GetCityCenter(cityId)

            If city IsNot Nothing AndAlso Not String.IsNullOrEmpty(city.CityUrlSlug) Then
                cityBase = "/" & HotelsFormat.UrlSlug(city.CityUrlSlug) & "/" &
                           cityId.ToString(CultureInfo.InvariantCulture) & "/area/"
            End If
        Catch ex As Exception
            ' Город не прочитался — список районов всё равно отдаём, просто без адресов:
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
            Dim item As HotelsDb.CityDistrict = items(i)
            sb.Append("{""id"":").Append(item.AreaId).Append(",")
            sb.Append("""name"":""").Append(JsonEscape(item.AreaName)).Append(""",")
            sb.Append("""lat"":").Append(item.Latitude.ToString(inv)).Append(",")
            sb.Append("""lng"":").Append(item.Longitude.ToString(inv)).Append(",")
            sb.Append("""url"":""").Append(JsonEscape(DistrictHref(cityBase, item))).Append("""}")
        Next
        sb.Append("]")

        context.Response.Write(sb.ToString())
    End Sub

    ''' <summary>
    ''' Адрес лендинга района — /{city2}/{city_id}/area/{area2}/{id}. Пустая строка, если
    ''' слага города нет (cityBase пустой) или у района пуст area2: Slugify от названия
    ''' сюда не подставляется, иначе получился бы адрес, которого на сайте нет.
    '''
    ''' Слаг идёт через HotelsFormat.UrlSlug, а не просто UrlPathEncode: канонический
    ''' адрес лендинга района собран ровно так же (Landing.aspx.vb.CanonicalPath), а
    ''' UrlSlug вдобавок приводит к нижнему регистру. Без этого слаг с заглавными дал бы
    ''' адрес, с которого правило Lowercase_urls тут же отправило бы 301.
    ''' </summary>
    Private Function DistrictHref(cityBase As String, item As HotelsDb.CityDistrict) As String
        If String.IsNullOrEmpty(cityBase) OrElse String.IsNullOrEmpty(item.AreaSlug) Then
            Return ""
        End If

        Return cityBase & HotelsFormat.UrlSlug(item.AreaSlug) & "/" &
               item.AreaId.ToString(CultureInfo.InvariantCulture)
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
