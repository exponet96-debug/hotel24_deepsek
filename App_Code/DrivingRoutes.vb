Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>
    ''' Маршрутная оценка OSRM: время в пути и длина именно автомобильного маршрута,
    ''' а не расстояние по прямой. Используется только для SEO-ветки «в N минутах езды»
    ''' у лендингов, где ближайший отель далеко от геообъекта.
    ''' </summary>
    Public Class DriveRouteEstimate
        Public Property DurationSeconds As Double
        Public Property DistanceMeters As Double

        ''' <summary>Целая минута вверх: 6 мин 35 с — это «в 7 минутах».</summary>
        Public ReadOnly Property Minutes As Integer
            Get
                Return CInt(Math.Ceiling(DurationSeconds / 60.0R))
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Тонкая обёртка над публичным табличным сервисом OSRM (OpenStreetMap data).
    ''' Ответы кэшируются попарно «геообъект → отель»: минуты маршрута не нужно
    ''' пересчитывать на каждый запрос страницы. При недоступности сервиса возвращается
    ''' пустая оценка — лендинг молча остаётся на прежнем title/description.
    ''' </summary>
    Public Class DrivingRoutes
        Private Const BaseUrl As String = "https://router.project-osrm.org"
        Private Const RouteCacheDays As Integer = 14
        Private Const FailureCacheMinutes As Integer = 10
        Private Shared ReadOnly FailureMarker As New Object()
        Private Shared ReadOnly Json As New JavaScriptSerializer()

        Public Shared Function GetFrom(originLat As Double, originLng As Double,
                                       hotels As IList(Of BigDataHotel)) As List(Of DriveRouteEstimate)
            Dim result As New List(Of DriveRouteEstimate)()
            If hotels Is Nothing Then Return result
            If Not IsValidCoordinate(originLat, originLng) Then Return result

            Dim pending As New List(Of Integer)()
            Dim pendingHotels As New List(Of BigDataHotel)()
            Dim pendingKeys As New List(Of String)()

            For i As Integer = 0 To hotels.Count - 1
                result.Add(Nothing)
                Dim hotel As BigDataHotel = hotels(i)
                If hotel Is Nothing OrElse Not IsValidCoordinate(hotel.Latitude, hotel.Longitude) Then
                    Continue For
                End If

                Dim key As String = PairKey(originLat, originLng, hotel.Latitude, hotel.Longitude)
                Dim cached As Object = HttpRuntime.Cache(key)
                If TypeOf cached Is DriveRouteEstimate Then
                    result(i) = CType(cached, DriveRouteEstimate)
                ElseIf Object.ReferenceEquals(cached, FailureMarker) Then
                    Continue For
                Else
                    pending.Add(i)
                    pendingHotels.Add(hotel)
                    pendingKeys.Add(key)
                End If
            Next

            If pending.Count = 0 Then Return result

            Dim estimates As List(Of DriveRouteEstimate) = FetchTable(originLat, originLng, pendingHotels)
            If estimates Is Nothing Then
                For Each key As String In pendingKeys
                    HttpRuntime.Cache.Insert(key, FailureMarker, Nothing,
                                             DateTime.UtcNow.AddMinutes(FailureCacheMinutes), Cache.NoSlidingExpiration)
                Next
                Return result
            End If

            For j As Integer = 0 To estimates.Count - 1
                Dim estimate As DriveRouteEstimate = estimates(j)
                If estimate Is Nothing Then Continue For
                result(pending(j)) = estimate
                HttpRuntime.Cache.Insert(pendingKeys(j), estimate, Nothing,
                                         DateTime.UtcNow.AddDays(RouteCacheDays), Cache.NoSlidingExpiration,
                                         CacheItemPriority.Low, Nothing)
            Next
            Return result
        End Function

        Private Shared Function FetchTable(originLat As Double, originLng As Double,
                                           hotels As IList(Of BigDataHotel)) As List(Of DriveRouteEstimate)
            ' OSRM принимает не больше 100 точек в таблице. У лендинга на странице
            ' обычно до 30 отелей; если когда-нибудь станет больше — считаем первые 90,
            ' а не отправляем заведомо невалидный запрос.
            Dim count As Integer = Math.Min(hotels.Count, 90)
            If count <= 0 Then Return New List(Of DriveRouteEstimate)()

            Dim coordinates As New List(Of String)()
            coordinates.Add(Coordinate(originLng, originLat))
            For i As Integer = 0 To count - 1
                coordinates.Add(Coordinate(hotels(i).Longitude, hotels(i).Latitude))
            Next

            Dim url As String = BaseUrl & "/table/v1/driving/" & String.Join(";", coordinates) &
                                "?annotations=duration,distance"
            Dim body As String = Download(url)
            If String.IsNullOrEmpty(body) Then Return Nothing

            Dim parsed As List(Of DriveRouteEstimate) = ParseTable(body, count)
            If parsed Is Nothing Then Return Nothing
            If count < hotels.Count Then
                For i As Integer = count To hotels.Count - 1
                    parsed.Add(Nothing)
                Next
            End If
            Return parsed
        End Function

        Private Shared Function ParseTable(body As String, hotelCount As Integer) As List(Of DriveRouteEstimate)
            Try
                Dim root As Dictionary(Of String, Object) =
                    TryCast(Json.DeserializeObject(body), Dictionary(Of String, Object))
                If root Is Nothing Then Return Nothing
                Dim code As String = Convert.ToString(root("code"), CultureInfo.InvariantCulture)
                If Not String.Equals(code, "Ok", StringComparison.OrdinalIgnoreCase) Then Return Nothing

                Dim durationsRows As IList = TryCast(root("durations"), IList)
                Dim distancesRows As IList = TryCast(root("distances"), IList)
                If durationsRows Is Nothing OrElse distancesRows Is Nothing OrElse durationsRows.Count = 0 Then Return Nothing

                Dim durations As IList = TryCast(durationsRows(0), IList)
                Dim distances As IList = TryCast(distancesRows(0), IList)
                If durations Is Nothing OrElse distances Is Nothing Then Return Nothing
                If durations.Count < hotelCount + 1 OrElse distances.Count < hotelCount + 1 Then Return Nothing

                Dim result As New List(Of DriveRouteEstimate)()
                For i As Integer = 1 To hotelCount
                    Dim seconds As Double
                    Dim meters As Double
                    Try
                        seconds = Convert.ToDouble(durations(i), CultureInfo.InvariantCulture)
                        meters = Convert.ToDouble(distances(i), CultureInfo.InvariantCulture)
                    Catch
                        result.Add(Nothing)
                        Continue For
                    End Try
                    If Double.IsNaN(seconds) OrElse Double.IsInfinity(seconds) OrElse seconds <= 0 OrElse
                       Double.IsNaN(meters) OrElse Double.IsInfinity(meters) OrElse meters <= 0 Then
                        result.Add(Nothing)
                    Else
                        result.Add(New DriveRouteEstimate With {.DurationSeconds = seconds, .DistanceMeters = meters})
                    End If
                Next
                Return result
            Catch
                Return Nothing
            End Try
        End Function

        Private Shared Function Download(url As String) As String
            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "GET"
                request.Accept = "application/json"
                request.UserAgent = "Hotel24/1.0 (https://www.hotel24.ru/)"
                request.Timeout = 4500
                request.ReadWriteTimeout = 4500
                request.AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate
                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Return reader.ReadToEnd()
                    End Using
                End Using
            Catch
                Return Nothing
            End Try
        End Function

        Private Shared Function Coordinate(lng As Double, lat As Double) As String
            Return lng.ToString("0.######", CultureInfo.InvariantCulture) & "," &
                   lat.ToString("0.######", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function IsValidCoordinate(lat As Double, lng As Double) As Boolean
            Return lat >= -90 AndAlso lat <= 90 AndAlso lng >= -180 AndAlso lng <= 180 AndAlso
                   Not (lat = 0 AndAlso lng = 0)
        End Function

        Private Shared Function PairKey(originLat As Double, originLng As Double,
                                         hotelLat As Double, hotelLng As Double) As String
            Return String.Format(CultureInfo.InvariantCulture,
                                 "hotel24:osrm:driving:{0:F5}:{1:F5}>{2:F5}:{3:F5}",
                                 originLat, originLng, hotelLat, hotelLng)
        End Function

        ''' <summary>
        ''' ID отелей из bigdata, у которых в value_features_json стоит тип парковки
        ''' «parking type free». Только чтение; при любой ошибке БД возвращается пустой
        ''' набор, и description не обещает бесплатную парковку.
        ''' </summary>
        Public Shared Function GetFreeParkingHotelIds(hotelIds As IEnumerable(Of String)) As HashSet(Of String)
            Dim ids As List(Of String) = If(hotelIds, Enumerable.Empty(Of String)()).
                Where(Function(x) Not String.IsNullOrEmpty(x) AndAlso x.All(AddressOf Char.IsDigit)).
                Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Function(x) x, StringComparer.Ordinal).ToList()
            Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If ids.Count = 0 Then Return result

            Dim key As String = "hotel24:drive:freeparking:" & String.Join(",", ids)
            Dim cached As Object = HttpRuntime.Cache(key)
            If TypeOf cached Is HashSet(Of String) Then Return CType(cached, HashSet(Of String))

            Try
                Dim connString As ConnectionStringSettings = ConfigurationManager.ConnectionStrings("SqlServer")
                If connString Is Nothing Then Return result
                Using conn As New SqlConnection(connString.ConnectionString)
                    conn.Open()
                    Using cmd As SqlCommand = conn.CreateCommand()
                        cmd.CommandTimeout = 5
                        Dim names As New List(Of String)()
                        For i As Integer = 0 To ids.Count - 1
                            Dim name As String = "@id" & i.ToString(CultureInfo.InvariantCulture)
                            names.Add(name)
                            cmd.Parameters.Add(name, SqlDbType.NVarChar, 100).Value = ids(i)
                        Next
                        cmd.CommandText = "SELECT h.hotel_id, CAST(h.value_features_json AS nvarchar(max)) AS value_features " &
                                          "FROM bigdata.dbo.Hotels AS h WHERE h.hotel_id IN (" & String.Join(",", names) & ")"
                        Using rd As SqlDataReader = cmd.ExecuteReader()
                            While rd.Read()
                                Dim hotelId As String = Convert.ToString(rd.GetValue(0), CultureInfo.InvariantCulture).Trim()
                                If rd.IsDBNull(1) Then Continue While
                                Dim raw As String = Convert.ToString(rd.GetValue(1), CultureInfo.InvariantCulture)
                                If HasFreeParking(raw) Then result.Add(hotelId)
                            End While
                        End Using
                    End Using
                End Using
                HttpRuntime.Cache.Insert(key, result, Nothing, DateTime.UtcNow.AddHours(6), Cache.NoSlidingExpiration,
                                         CacheItemPriority.Low, Nothing)
            Catch
                ' Не блокируем лендинг из-за необязательной фразы о парковке.
            End Try
            Return result
        End Function

        Private Shared Function HasFreeParking(rawValueFeatures As String) As Boolean
            If String.IsNullOrWhiteSpace(rawValueFeatures) Then Return False
            Try
                Dim items As IEnumerable = TryCast(Json.DeserializeObject(rawValueFeatures), IEnumerable)
                If items Is Nothing Then Return False
                For Each item As Object In items
                    Dim row As Dictionary(Of String, Object) = TryCast(item, Dictionary(Of String, Object))
                    If row Is Nothing Then Continue For
                    Dim idValue As Object = Nothing
                    If Not row.TryGetValue("id", idValue) OrElse
                       Not String.Equals(Convert.ToString(idValue, CultureInfo.InvariantCulture).Trim(),
                                         "parking type", StringComparison.OrdinalIgnoreCase) Then
                        Continue For
                    End If
                    Dim value As Object = Nothing
                    If Not row.TryGetValue("value", value) OrElse value Is Nothing Then Continue For
                    Dim values As IEnumerable = TryCast(value, IEnumerable)
                    If values Is Nothing Then Continue For
                    For Each part As Object In values
                        If String.Equals(Convert.ToString(part, CultureInfo.InvariantCulture).Trim(),
                                         "parking type free", StringComparison.OrdinalIgnoreCase) Then
                            Return True
                        End If
                    Next
                Next
            Catch
            End Try
            Return False
        End Function
    End Class

End Namespace
