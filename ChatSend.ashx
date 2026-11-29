<%@ WebHandler Language="VB" Class="ChatSendHandler" %>

Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Чат с моделью Cloud.ru — обмен репликами со страницей /chat.
'''
''' Запрос:  POST chatsend.ashx, тело — JSON {"messages":[{"role":"user","text":"..."}, ...]}
''' Ответ:   {"reply":"...","error":""}
'''
''' Адрес в разметке пишется СТРОЧНЫМИ. В web.config есть правило Lowercase_urls: любой
''' адрес с заглавной буквой оно отдаёт как 301 на тот же адрес в нижнем регистре, а
''' браузер, получив 301, повторяет запрос методом GET — POST при этом теряется, и
''' обработчик отвечает 405. Ровно на этом уже обожглись с Hit.ashx, см. footer.js.
'''
''' Вся работа с моделью — в HotelsApp.CloudChatAgent; здесь только разбор запроса, защита
''' от перебора и сборка ответа. Ключ API в браузер не уходит ни при каких условиях.
'''
''' Ограничения намеренно жёсткие: за каждый вызов платит владелец сайта, а эта сессия
''' целиком была про обходчиков, которые находят открытые ручки за часы. Длина реплики,
''' длина переписки и число запросов с одного адреса в минуту ограничены; превышение —
''' отказ БЕЗ обращения к модели, то есть бесплатно.
''' </summary>
Public Class ChatSendHandler
    Implements IHttpHandler

    ' Кому открыта ручка, решает ChatAccess (App_Code/HotelsCommon.vb) — одно место на
    ' ручку, страницу /chat и кнопку перехода на лендинге. Сейчас открыта всем, по
    ' решению владельца, и ограничители ниже — единственное, что стоит между платной
    ' моделью и кем угодно. Поэтому они не "на всякий случай", а по делу: счёт за вызовы
    ' приходит владельцу. Перебор через пул адресов они не остановят — у каждого адреса
    ' свои 10 в минуту; общего потолка на день нет, см. ChatAccess.
    '
    ' Обычный комментарий, а не ''' — документирующий комментарий без следующего за ним
    ' члена класса компилятор отбрасывает с предупреждением.

    ''' <summary>Сколько запросов с одного адреса разрешено в минуту.</summary>
    Private Const RequestsPerMinute As Integer = 10

    ''' <summary>Длина одной реплики посетителя.</summary>
    Private Const MaxMessageLength As Integer = 4000

    ''' <summary>Сколько последних реплик переписки берём в работу.</summary>
    Private Const MaxHistory As Integer = 20

    ''' <summary>
    ''' Сколько фотографий на гостиницу отдаём в браузер. У части гостиниц их десятки, а
    ''' в галерее карточки больше шести всё равно никто не пролистывает: потолок экономит
    ''' и трафик посетителя, и время отрисовки.
    ''' </summary>
    Private Const MaxPhotosPerHotel As Integer = 6

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM, на котором ломается
        ' разбор JSON в браузере (та же грабля, что в MetroStations.ashx и Assistant.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.Cache.SetCacheability(HttpCacheability.NoCache)

        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            WriteError(context, "Только POST.")
            Return
        End If

        ' Доступ сверяется по Request.UserHostAddress — адресу соединения. Заголовку
        ' X-Forwarded-For верить нельзя: подделать его может кто угодно одной строкой, и
        ' платная ручка открылась бы всем желающим. Тот же порядок, что у /stat и /clicks.
        ' Страница, ручка и кнопка на лендинге спрашивают одно и то же — см. ChatAccess.
        ' Иначе страница открылась бы, а отправка сообщения отвечала бы 404.
        If Not ChatAccess.IsAllowed(context.Request) Then
            context.Response.StatusCode = 404
            context.Response.StatusDescription = "Not Found"
            context.Response.TrySkipIisCustomErrors = True
            Return
        End If

        ' Отметки о пройденной проверке браузера ручка больше НЕ спрашивает: заслонку
        ' с /chat сняли (Global.asax, IsGuardedByChallenge), и отметки у человека,
        ' пришедшего прямо на страницу помощника, просто нет — спрашивать её значило бы
        ' отвечать 403 всем подряд.
        '
        ' Что осталось от перебора: ограничитель частоты по адресу ниже. Он не отличает
        ' браузер от скрипта, но держит потолок обращений к платной модели.

        If Not CloudChatAgent.IsEnabled() Then
            WriteError(context, "Чат сейчас недоступен: ключ CloudRuApiKey не настроен.")
            Return
        End If

        If Not AllowRequest(context) Then
            context.Response.StatusCode = 429
            WriteError(context, "Слишком много запросов подряд. Подождите минуту.")
            Return
        End If

        Dim serializer As New JavaScriptSerializer()
        Dim history As List(Of CloudChatMessage) = ReadHistory(context, serializer)

        If history Is Nothing OrElse history.Count = 0 Then
            WriteError(context, "Пустой запрос.")
            Return
        End If

        Dim outcome As CloudChatAnswer = CloudChatAgent.Answer(history)

        ' Гостиницы уходят в браузер отдельным списком, а не внутри текста: карточки рисует
        ' страница, и так модель не может переписать название или цену своими словами.
        '
        ' Списка два: поиск идёт сначала Яндексом, потом Островком, и страница показывает
        ' выдачи вкладками (см. ChatHotelSearch.Find и addCards в Chat.aspx). Второй
        ' пустой — вкладки у него не будет.
        Dim hotels As List(Of Object) = HotelRows(outcome.Hotels)
        Dim hotelsAlt As List(Of Object) = HotelRows(outcome.HotelsAlt)

        ' Рейсы — вторым списком рядом с гостиницами. Полей у рейса немного и все
        ' показываемые: время, в пути, перевозчик, цена. Цены может не быть вовсе
        ' (перевозчик её не прислал) — тогда поля нет, и страница просто не рисует строку
        ' с ценой, а не пишет «0 ₽».
        Dim routes As New List(Of Object)

        If outcome.Transport IsNot Nothing Then
            For Each segment As RaspSegment In outcome.Transport
                Dim row As New Dictionary(Of String, Object)

                row("transport") = RaspFormat.TransportLabel(segment.TransportType)
                row("departure") = RaspFormat.TimeText(segment.Departure)
                row("arrival") = RaspFormat.TimeText(segment.Arrival)
                row("from") = segment.FromTitle
                row("to") = segment.ToTitle

                If segment.DurationSeconds > 0 Then
                    row("duration") = RaspFormat.Duration(segment.DurationSeconds)
                End If

                If Not String.IsNullOrEmpty(segment.Number) Then
                    row("number") = segment.Number
                End If

                If Not String.IsNullOrEmpty(segment.Title) Then
                    row("title") = segment.Title
                End If

                If Not String.IsNullOrEmpty(segment.CarrierTitle) Then
                    row("carrier") = segment.CarrierTitle
                End If

                If segment.HasTransfers Then
                    row("transfers") = True
                End If

                Dim price As String = RaspFormat.SegmentPrice(segment)

                If price.Length > 0 Then
                    row("price") = price
                End If

                routes.Add(row)
            Next
        End If

        Dim payload As New Dictionary(Of String, Object)
        payload("reply") = outcome.Reply
        payload("routes") = routes
        payload("from") = outcome.FromCity
        payload("to") = outcome.ToCity
        payload("traveldate") = outcome.TravelDate
        payload("raspPage") = outcome.TransportPage
        payload("error") = outcome.ErrorMessage
        payload("hotels") = hotels
        payload("hotelsAlt") = hotelsAlt
        payload("source") = outcome.Source
        payload("sourceAlt") = outcome.SourceAlt
        payload("city") = outcome.CityName
        payload("place") = outcome.PlaceName
        payload("checkin") = outcome.CheckIn
        payload("checkout") = outcome.CheckOut

        ' Точка поиска для карты: по ней она встаёт, если у найденных гостиниц координат
        ' не оказалось вовсе (так бывает у выдачи Островка — координаты приходят из нашего
        ' фида, и в нём они есть не у всех).
        If outcome.CenterLat <> 0 AndAlso outcome.CenterLng <> 0 Then
            payload("centerLat") = outcome.CenterLat
            payload("centerLng") = outcome.CenterLng
        End If

        ' Вошедшему — сохраняем запрос в его учётную запись, чтобы он нашёлся в кабинете
        ' и после закрытия вкладки. Молча и последним действием: ответ помощника уже
        ' собран, и никакая беда с записью не должна до человека дойти (см. ChatHistory).
        Remember(outcome, history, hotels.Count + hotelsAlt.Count)

        context.Response.Write(serializer.Serialize(payload))
    End Sub

    ''' <summary>
    ''' Сохранить запрос и ответ в учётную запись — если человек вошёл и если таблица
    ''' для этого накатана. Вопрос берётся последний из переписки: именно его человек
    ''' только что отправил.
    ''' </summary>
    ''' <summary>
    ''' Карточки одного партнёра: из списка выдачи — список словарей для JSON.
    '''
    ''' Вынесено в функцию, когда партнёров стало два: один и тот же разбор, написанный
    ''' дважды, разошёлся бы на первой же правке — у одного списка поле добавили, у
    ''' другого забыли.
    ''' </summary>
    Private Shared Function HotelRows(list As List(Of YandexHotel)) As List(Of Object)
        Dim rows As New List(Of Object)

        If list Is Nothing Then
            Return rows
        End If

        For Each hotel As YandexHotel In list
            Dim row As New Dictionary(Of String, Object)
            row("name") = hotel.Name

            ' Адрес — через тот же FormatHotelAddress, что и в карточках на сайте: из
            ' него убираются страна, область и район. В карточке чата места мало, а
            ' «Россия, Московская область, Москва, улица Тверская, 12» — это почтовая
            ' строка, а не ориентир.
            row("address") = HotelsFormat.FormatHotelAddress(hotel.Address)

            ' Тип жилья по-русски («Апартаменты», «Хостел») — тем же переводчиком, что
            ' на лендингах и в живом поиске. Пусто у партнёра — поля нет, и карточка
            ' просто не рисует строку.
            If Not String.IsNullOrEmpty(hotel.AccommType) Then
                row("type") = HotelsFormat.GetAccommTypeLabel(hotel.AccommType)
            End If

            ' Координаты — ради карты под карточками. Нули не шлём: у Яндекса это
            ' точка в Атлантике, и одна гостиница без координат растянула бы карту
            ' на полмира.
            If hotel.Latitude <> 0 AndAlso hotel.Longitude <> 0 Then
                row("lat") = hotel.Latitude
                row("lng") = hotel.Longitude
            End If

            row("stars") = hotel.Stars
            row("image") = hotel.ImageUrl

            ' Все фото отеля, а не только первое — из них страница собирает галерею.
            ' Потолок нужен: у части гостиниц фотографий десятки, и без него один ответ
            ' на восемь карточек тянул бы в браузер сотни картинок.
            Dim shots As New List(Of Object)

            If hotel.ImageUrls IsNot Nothing Then
                For Each shot As String In hotel.ImageUrls
                    If Not String.IsNullOrEmpty(shot) AndAlso shots.Count < MaxPhotosPerHotel Then
                        shots.Add(shot)
                    End If
                Next
            End If

            ' Фото нет вовсе, но есть обложка — пусть галерея будет из одного кадра,
            ' чтобы разметка карточки не ветвилась.
            If shots.Count = 0 AndAlso Not String.IsNullOrEmpty(hotel.ImageUrl) Then
                shots.Add(hotel.ImageUrl)
            End If

            row("images") = shots
            row("url") = hotel.LandingUrl

            If hotel.Rating.HasValue Then
                row("rating") = Math.Round(hotel.Rating.Value, 1)
            End If

            If hotel.Price.HasValue Then
                row("price") = HotelsFormat.FormatYandexPrice(hotel.Price.Value, hotel.Currency)

                ' Та же цена числом — ТОЛЬКО для сортировки карточек по цене в
                ' браузере. Показывается по-прежнему price: там и разряды, и знак
                ' валюты, а сортировать отформатированную строку нельзя — "1 200 ₽"
                ' окажется меньше "900 ₽".
                row("price_value") = Math.Round(hotel.Price.Value)
            End If

            If hotel.DistanceKm.HasValue Then
                row("distance") = Math.Round(hotel.DistanceKm.Value, 1)
            End If

            rows.Add(row)
        Next

        Return rows
    End Function

    Private Shared Sub Remember(outcome As CloudChatAnswer, history As List(Of CloudChatMessage), hotelsCount As Integer)
        Try
            Dim account As AccountRow = Accounts.Current()

            If account Is Nothing OrElse history Is Nothing OrElse history.Count = 0 Then
                Exit Sub
            End If

            Dim question As String = ""

            For index As Integer = history.Count - 1 To 0 Step -1
                If String.Equals(history(index).Role, "user", StringComparison.OrdinalIgnoreCase) Then
                    question = history(index).Text
                    Exit For
                End If
            Next

            If String.IsNullOrEmpty(question) Then
                Exit Sub
            End If

            ChatHistory.Save(account.Id, question, outcome.Reply, outcome.CityName, outcome.PlaceName,
                             outcome.CheckIn, outcome.CheckOut, hotelsCount)
        Catch ex As Exception
            ' Запись в кабинет — дело десятое: ответ человеку уже готов.
        End Try
    End Sub

    ''' <summary>
    ''' Разбор тела запроса. Берём только последние MaxHistory реплик: переписку хранит
    ''' браузер, и доверять её длине нельзя — за длинный хвост платил бы владелец сайта.
    ''' </summary>
    Private Function ReadHistory(context As HttpContext, serializer As JavaScriptSerializer) As List(Of CloudChatMessage)
        Dim body As String = ""

        Try
            Using reader As New StreamReader(context.Request.InputStream, Encoding.UTF8)
                body = reader.ReadToEnd()
            End Using
        Catch
            Return Nothing
        End Try

        If String.IsNullOrEmpty(body) OrElse body.Length > 200000 Then
            Return Nothing
        End If

        Dim root As Dictionary(Of String, Object) = Nothing

        Try
            root = TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(body), Dictionary(Of String, Object))
        Catch
            Return Nothing
        End Try

        If root Is Nothing Then
            Return Nothing
        End If

        Dim rawMessages As Object = Nothing

        If Not root.TryGetValue("messages", rawMessages) Then
            Return Nothing
        End If

        Dim list = TryCast(rawMessages, ArrayList)

        If list Is Nothing Then
            Return Nothing
        End If

        Dim result As New List(Of CloudChatMessage)

        For Each rawItem As Object In list
            Dim item = TryCast(rawItem, Dictionary(Of String, Object))

            If item IsNot Nothing Then
                Dim text As Object = Nothing
                item.TryGetValue("text", text)
                Dim value As String = Convert.ToString(text)

                If Not String.IsNullOrEmpty(value) Then
                    If value.Length > MaxMessageLength Then
                        value = value.Substring(0, MaxMessageLength)
                    End If

                    Dim role As Object = Nothing
                    item.TryGetValue("role", role)

                    Dim message As New CloudChatMessage()
                    message.Role = If(Convert.ToString(role) = "assistant", "assistant", "user")
                    message.Text = value
                    result.Add(message)
                End If
            End If
        Next

        If result.Count > MaxHistory Then
            result = result.GetRange(result.Count - MaxHistory, MaxHistory)
        End If

        Return result
    End Function

    ''' <summary>
    ''' Счётчик запросов по адресу в окне в одну минуту. Устройство взято у Assistant.ashx
    ''' слово в слово, включая грабли: счётчик меняется В САМОМ объекте, а не присваиванием
    ''' через Cache(key) = ... — то кладёт запись заново, уже без срока жизни, и окно
    ''' перестало бы заканчиваться вовсе.
    ''' </summary>
    Private Function AllowRequest(context As HttpContext) As Boolean
        Dim ip As String = context.Request.UserHostAddress

        If String.IsNullOrEmpty(ip) Then
            Return True
        End If

        Dim key As String = "cloudchat_rate|" & ip
        Dim window As RateWindow = TryCast(HttpRuntime.Cache(key), RateWindow)

        If window Is Nothing Then
            window = New RateWindow()
            window.Count = 1
            HttpRuntime.Cache.Insert(key, window, Nothing, DateTime.UtcNow.AddMinutes(1), Cache.NoSlidingExpiration)
            Return True
        End If

        If window.Count >= RequestsPerMinute Then
            Return False
        End If

        window.Count += 1
        Return True
    End Function

    ''' <summary>Счётчик запросов одного адреса в текущем окне. См. AllowRequest.</summary>
    Private Class RateWindow
        Public Property Count As Integer = 0
    End Class

    Private Sub WriteError(context As HttpContext, message As String)
        Dim serializer As New JavaScriptSerializer()
        Dim payload As New Dictionary(Of String, Object)
        payload("reply") = ""
        payload("hotels") = New List(Of Object)
        payload("hotelsAlt") = New List(Of Object)
        payload("error") = message
        context.Response.Write(serializer.Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
