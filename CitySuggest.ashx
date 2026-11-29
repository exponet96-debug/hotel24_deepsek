<%@ WebHandler Language="VB" Class="CitySuggestHandler" %>

Imports System
Imports System.Configuration
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports System.Collections
Imports System.Collections.Generic
Imports System.Globalization

''' <summary>
''' Автокомплит для поля "Куда поедете?" — прокси к hotels/suggest Партнёрского API
''' Яндекс Путешествий (https://yandex.ru/dev/travel-partners-api/). OAuth-токен остаётся
''' только на сервере (в web.config), в браузер он не попадает.
''' Запрос: GET CitySuggest.ashx?q=Моск
''' Ответ:  [{"type":"region","name":"Москва","description":"","geo_id":213}, ...]
''' </summary>
Public Class CitySuggestHandler
    Implements IHttpHandler

    Private Const ApiHost As String = "https://whitelabel.travel.yandex-net.ru"

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа, из-за которого JS-парсинг JSON (fetch/JSON.parse) может падать с ошибкой,
        ' хотя ответ выглядит нормальным (см. подробности в Districts.ashx).
        context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

        Dim q As String = context.Request.QueryString("q")

        If String.IsNullOrWhiteSpace(q) OrElse q.Trim().Length < 2 Then
            context.Response.Write("[]")
            Return
        End If

        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then
            context.Response.StatusCode = 500
            context.Response.Write("[]")
            Return
        End If
        ' Защита от невидимых символов при копировании токена в web.config (перенос строки и т.п.).
        Dim cleanChars As New List(Of Char)
        For Each c As Char In oauthToken
            If Not Char.IsControl(c) Then
                cleanChars.Add(c)
            End If
        Next
        oauthToken = New String(cleanChars.ToArray()).Trim()

        Dim url As String = ApiHost & "/hotels/suggest/?query=" & HttpUtility.UrlEncode(q.Trim()) &
            "&region_limit=8&hotel_limit=0"

        Dim json As String = CallYandex(url, oauthToken)
        If json Is Nothing Then
            context.Response.Write("[]")
            Return
        End If

        context.Response.Write(BuildSuggestJson(json))
    End Sub

    ''' <summary>
    ''' Выполняет GET-запрос к hotels/suggest и возвращает сырой JSON, либо Nothing при ошибке.
    ''' </summary>
    Private Function CallYandex(url As String, oauthToken As String) As String
        Try
            Dim request As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
            request.Method = "GET"
            request.Accept = "application/json"
            request.Headers("Authorization") = "OAuth " & oauthToken
            request.Timeout = 8000

            Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                    Return reader.ReadToEnd()
                End Using
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Разбирает ответ hotels/suggest ({"regions":[{"geo_id","type","name","description"}], "hotels":[...]})
    ''' и строит упрощённый JSON-массив для автокомплита (берём только регионы — они нужны для geo_id).
    ''' </summary>
    Private Function BuildSuggestJson(rawJson As String) As String
        Dim sb As New StringBuilder()
        sb.Append("[")
        Dim isFirst As Boolean = True

        Try
            Dim serializer As New JavaScriptSerializer()
            Dim root As Dictionary(Of String, Object) = serializer.Deserialize(Of Dictionary(Of String, Object))(rawJson)

            Dim regionsObj As Object = Nothing
            If root IsNot Nothing AndAlso root.TryGetValue("regions", regionsObj) Then
                Dim regionsList = TryCast(regionsObj, ArrayList)
                If regionsList IsNot Nothing Then
                    For Each rawRegion As Object In regionsList
                        Dim region = TryCast(rawRegion, Dictionary(Of String, Object))
                        If region Is Nothing Then
                            Continue For
                        End If

                        If Not isFirst Then
                            sb.Append(",")
                        End If
                        isFirst = False

                        sb.Append("{""type"":""region"",")
                        sb.Append("""name"":""").Append(JsonEscape(DictString(region, "name"))).Append(""",")
                        sb.Append("""description"":""").Append(JsonEscape(DictString(region, "description"))).Append(""",")
                        sb.Append("""region_type"":""").Append(JsonEscape(DictString(region, "type"))).Append(""",")
                        sb.Append("""geo_id"":").Append(DictRawNumber(region, "geo_id")).Append("}")
                    Next
                End If
            End If
        Catch
            ' При ошибке разбора просто вернём то, что успели собрать (может быть пустой список).
        End Try

        sb.Append("]")
        Return sb.ToString()
    End Function

    Private Function DictString(dict As Dictionary(Of String, Object), key As String) As String
        Dim v As Object = Nothing
        If dict IsNot Nothing AndAlso dict.TryGetValue(key, v) AndAlso v IsNot Nothing Then
            Return Convert.ToString(v, CultureInfo.InvariantCulture)
        End If
        Return ""
    End Function

    Private Function DictRawNumber(dict As Dictionary(Of String, Object), key As String) As String
        Dim v As Object = Nothing
        If dict IsNot Nothing AndAlso dict.TryGetValue(key, v) AndAlso v IsNot Nothing Then
            Dim result As Integer
            If Integer.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), result) Then
                Return result.ToString(CultureInfo.InvariantCulture)
            End If
        End If
        Return "null"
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
