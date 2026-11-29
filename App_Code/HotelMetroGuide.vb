Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web
Imports System.Web.Caching

Namespace HotelsApp

    ''' <summary>
    ''' Пояснение гида: чем эта гостиница удобна относительно станции метро, с которой на
    ''' неё пришли.
    '''
    ''' Зачем. Человек, который ищет жильё у «Комсомольской», выбирает не гостиницу вообще,
    ''' а гостиницу ОТНОСИТЕЛЬНО станции: сколько идти, с вещами ли это, что с ночным
    ''' возвращением. Страница гостиницы об этом молчала, хотя с лендинга метро на неё
    ''' приходят именно с этим вопросом. Так просил владелец.
    '''
    ''' Откуда станция. Лендинг метро дописывает её номер в адрес карточки
    ''' (/hotel/{id}?metro=123). Номер не подписан — подписывать его незачем, но и верить
    ''' ему на слово нельзя: станция проверяется по справочнику и по расстоянию (см.
    ''' MaxDistanceKm). Чужой номер в адресе даст пустой ответ, а не рассказ про станцию на
    ''' другом конце страны.
    '''
    ''' Текст пишет модель (CloudChatAgent.AskOnce). Факты в задание уходят только наши:
    ''' название и адрес гостиницы из базы, станция из справочника, расстояние посчитано
    ''' здесь же. Модели прямо запрещено придумывать выходы, линии и время работы метро —
    ''' ничего этого в наших данных нет.
    '''
    ''' Деньги. Ограничителей два: готовый текст лежит в памяти приложения GuideCacheDays
    ''' суток (пара «гостиница + станция» не меняется), и на всё приложение не больше
    ''' GuidesPerDay новых пояснений в сутки. Упёрлись — блок просто не показывается.
    '''
    ''' Базы под это пока нет, в отличие от рассказов о местах (PlaceGuides): пар
    ''' «гостиница + станция» на порядок больше, и прежде чем заводить под них таблицу,
    ''' стоит посмотреть, пользуются ли блоком вообще. Пока переживает выкладку только то,
    ''' что лежит в памяти.
    ''' </summary>
    Public Class HotelMetroGuide

        ''' <summary>Сколько суток держим готовое пояснение в памяти. Ни гостиница, ни
        ''' станция за это время никуда не денутся.</summary>
        Private Const GuideCacheDays As Integer = 30

        ''' <summary>Сколько новых пояснений разрешено всему сайту в сутки. Потолок на
        ''' расходы: гостиниц у станции десятки, станций в стране тысячи.</summary>
        Private Const GuidesPerDay As Integer = 500

        ''' <summary>Потолок длины ответа. Просим три-четыре предложения, 700 токенов — с
        ''' запасом; запас нужен, чтобы ответ не обрывался на полуслове.</summary>
        Private Const GuideMaxTokens As Integer = 700

        ''' <summary>
        ''' Дальше этого расстояния пояснять нечего: «удобно относительно метро» — это про
        ''' пешую доступность, а не про «в том же городе». Три километра — это примерно
        ''' сорок минут пешком, дальше честнее промолчать, чем сочинять удобство.
        ''' </summary>
        Private Const MaxDistanceKm As Double = 3.0

        ''' <summary>Скорость пешком, км/ч. Четыре с половиной — обычный городской шаг;
        ''' по ней считаем минуты, чтобы их не выдумывала модель.</summary>
        Private Const WalkSpeedKmH As Double = 4.5

        Public Shared Function IsEnabled() as boolean
            return CloudChatAgent.IsEnabled()
        End Function

        ''' <summary>
        ''' Готовая разметка блока или пустая строка. Пусто бывает по многим поводам — нет
        ''' такой станции, она далеко, модель не ответила, упёрлись в потолок, — и для
        ''' страницы все они одинаковы: блока просто не будет.
        ''' </summary>
        Public Shared Function Html(hotelId as string, metroId as integer) as string
            if string.IsNullOrEmpty(hotelId) orelse metroId <= 0 orelse not IsEnabled() then
                return ""
            end if

            dim cacheKey as string = "hotelmetroguide|" & hotelId.Trim() & "|" &
                                     metroId.ToString(CultureInfo.InvariantCulture)
            dim cached as string = TryCast(HttpRuntime.Cache(cacheKey), String)

            if cached isnot nothing then
                return cached
            end if

            ' Станция из справочника, а не из адреса: в задание модели уходит название
            ' отсюда, и подставить в него свою строку через адрес нельзя.
            dim station as GeoPoint = Nothing

            Try
                station = HotelsDb.GetMetroStationCoordinatesWithCity(metroId)
            Catch ex as Exception
                station = Nothing
            End Try

            if station is nothing orelse string.IsNullOrEmpty(station.MetroName) then
                return ""
            end if

            if station.Latitude = 0 andalso station.Longitude = 0 then
                return ""
            end if

            dim hotelName as string = ""
            dim hotelAddress as string = ""
            dim hotelType as string = ""
            dim hotelLat as double = 0
            dim hotelLng as double = 0

            if not LoadHotel(hotelId.Trim(), hotelName, hotelAddress, hotelType, hotelLat, hotelLng) then
                return ""
            end if

            if hotelLat = 0 andalso hotelLng = 0 then
                return ""
            end if

            dim distanceKm as double = HotelsDb.HaversineDistanceKm(hotelLat, hotelLng,
                                                                    station.Latitude, station.Longitude)

            if distanceKm > MaxDistanceKm then
                return ""
            end if

            if not AllowNewGuide() then
                return ""
            end if

            dim answer as string = CloudChatAgent.AskOnce(
                Prompt(hotelName, hotelAddress, hotelType, station, distanceKm), GuideMaxTokens)

            if string.IsNullOrEmpty(answer) then
                return ""
            end if

            dim body as string = Render(answer)

            if body.Length = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("<h3 class=""hp-guide-title"">Как отсюда до метро «")
            sb.Append(HotelsFormat.H(station.MetroName)).Append("»</h3>")
            sb.Append("<div class=""hp-guide-body"">").Append(body).Append("</div>")
            ' Пометка об авторстве обязательна: это текст модели, а не наш, и человек
            ' должен это видеть — он же решает, насколько ему верить.
            sb.Append("<p class=""hp-guide-note"">Пояснение составил ИИ-помощник по нашим данным о ")
            sb.Append("расположении гостиницы и станции.</p>")

            dim markup as string = sb.ToString()

            HttpRuntime.Cache.Insert(cacheKey, markup, Nothing,
                                     DateTime.UtcNow.AddDays(GuideCacheDays), Cache.NoSlidingExpiration)

            return markup
        End Function

        ''' <summary>
        ''' Название, адрес, тип и координаты гостиницы. Сначала своя база, запас — ответ
        ''' партнёра: страница гостиницы собирается и так, и так (см.
        ''' BuildHotelFromYandexDetails в HotelPage.aspx.vb), и пояснение не должно
        ''' пропадать у тех гостиниц, которых в базе нет.
        '''
        ''' False — ничего не нашли, рассказывать не о чем.
        ''' </summary>
        Private Shared Function LoadHotel(hotelId as string, byref name as string, byref address as string,
                                          byref typeName as string, byref lat as double, byref lng as double) as boolean
            Try
                dim rows as Dictionary(Of String, BigDataHotel) =
                    HotelsDb.FetchBigDataHotelsByIds(new List(Of String) from {hotelId})

                dim row as BigDataHotel = Nothing

                if rows isnot nothing andalso rows.TryGetValue(hotelId, row) andalso row isnot nothing then
                    name = if(row.Name, "")
                    address = if(row.Address, "")
                    typeName = if(row.TypeHotel, "")
                    lat = row.Latitude
                    lng = row.Longitude
                end if
            Catch ex as Exception
                ' База не ответила — попробуем партнёра.
            End Try

            if name.Length > 0 andalso (lat <> 0 orelse lng <> 0) then
                return True
            end if

            Try
                dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")

                if string.IsNullOrEmpty(oauthToken) then
                    return False
                end if

                ' Токен в web.config иногда оказывается с переносом строки, а управляющие
                ' символы в заголовок Authorization не пропускает сам HttpWebRequest.
                oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()

                if oauthToken.Length = 0 then
                    return False
                end if

                dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

                dim details as YandexHotelDetails =
                    YandexTravelClient.FetchHotelDetailsCached(hotelId, oauthToken, affiliateClid)

                if details is nothing then
                    return False
                end if

                if name.Length = 0 then
                    name = if(details.Name, "")
                end if
                if address.Length = 0 then
                    address = if(details.Address, "")
                end if
                if lat = 0 andalso lng = 0 then
                    lat = details.Latitude.GetValueOrDefault()
                    lng = details.Longitude.GetValueOrDefault()
                end if
            Catch ex as Exception
                return False
            End Try

            return name.Length > 0
        End Function

        ''' <summary>
        ''' Задание модели. Все факты — наши, и список их закрытый: выходы со станции,
        ''' номера линий, время работы метро, магазины и достопримечательности модель знать
        ''' не может, и придумывать их ей запрещено прямо в задании.
        '''
        ''' Минуты пешком считаем сами (WalkSpeedKmH) и отдаём готовыми — иначе модель
        ''' насчитает своё, и в тексте появится «семь минут» там, где идти двадцать.
        '''
        ''' Расстояние по прямой, и в задании это названо прямо: по улицам всегда дальше,
        ''' и обещать точную цифру нельзя.
        ''' </summary>
        Private Shared Function Prompt(hotelName as string, hotelAddress as string, hotelType as string,
                                       station as GeoPoint, distanceKm as double) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")
            dim minutes as integer = CInt(Math.Round(distanceKm / WalkSpeedKmH * 60.0))

            if minutes < 1 then
                minutes = 1
            end if

            dim sb as new StringBuilder()

            sb.AppendLine("Ты пишешь короткое пояснение для страницы гостиницы на сайте поиска жилья.")
            sb.AppendLine("Человек пришёл на эту страницу со страницы станции метро и хочет понять одно:")
            sb.AppendLine("удобно ли жить здесь, если ездить от этой станции.")
            sb.AppendLine()
            sb.AppendLine("Вот всё, что известно:")
            sb.AppendLine("- Гостиница: " & hotelName)

            if hotelType.Length > 0 then
                sb.AppendLine("- Тип жилья: " & hotelType)
            end if

            if hotelAddress.Length > 0 then
                sb.AppendLine("- Адрес: " & hotelAddress)
            end if

            sb.AppendLine("- Станция метро: " & station.MetroName)

            if not string.IsNullOrEmpty(station.CityName) then
                sb.AppendLine("- Город: " & station.CityName)
            end if

            sb.AppendLine("- Расстояние по прямой: " & distanceKm.ToString("0.0", ru) & " км")
            sb.AppendLine("- Пешком примерно: " & minutes.ToString(CultureInfo.InvariantCulture) & " мин")
            sb.AppendLine()
            sb.AppendLine("Правила:")
            sb.AppendLine("1. Три-четыре предложения обычным текстом. Без заголовков, списков и разметки.")
            sb.AppendLine("2. Пиши только о том, что следует из данных выше.")
            sb.AppendLine("3. НЕ придумывай номера выходов со станции, названия линий, время работы метро,")
            sb.AppendLine("   магазины, кафе, достопримечательности и соседние станции. Этого мы не знаем.")
            sb.AppendLine("4. Не рекламируй гостиницу, не хвали её и не упоминай цены и свободные номера.")
            sb.AppendLine("5. Скажи прямо, сколько идти пешком, и напомни, что расстояние по прямой,")
            sb.AppendLine("   а по улицам выходит немного дальше.")
            sb.AppendLine("6. Если идти больше двадцати минут, так и напиши: это уже не прогулка,")
            sb.AppendLine("   особенно с чемоданом.")
            sb.AppendLine("7. Пиши по-русски, спокойно и по делу, без восклицаний.")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Ответ модели в разметку: абзацы и ничего больше. Заголовков и списков мы не
        ''' просили, а если модель их всё равно прислала — они станут обычными абзацами.
        ''' Текст экранируется: это ответ модели, а не наша строка.
        ''' </summary>
        Private Shared Function Render(answer as string) as string
            dim lines as string() = answer.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(ChrW(10))
            dim sb as new StringBuilder()

            For Each raw as string in lines
                dim line as string = raw.Trim()

                if line.Length = 0 then
                    Continue For
                end if

                ' Решётки и маркеры списка срезаем: в абзаце они выглядят мусором.
                line = line.TrimStart("#"c, "-"c, "*"c, " "c).Trim()

                if line.Length = 0 then
                    Continue For
                end if

                sb.Append("<p>").Append(HotelsFormat.H(line)).Append("</p>")
            Next

            return sb.ToString()
        End Function

        ''' <summary>Суточный потолок на всё приложение. Тот же приём, что у рассказов о
        ''' местах (StreetGuide.Allow): счётчик в памяти, Add вместо Insert, чтобы его не
        ''' обнулил одновременный запрос.</summary>
        Private Shared Function AllowNewGuide() as boolean
            dim today as string = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
            dim key as string = "hotelmetroguide_day|" & today
            dim expires as DateTime = DateTime.UtcNow.Date.AddDays(1)

            dim counter as integer() = TryCast(HttpRuntime.Cache(key), integer())

            if counter is nothing then
                counter = New integer() {0}

                dim existing as object = HttpRuntime.Cache.Add(key, counter, Nothing, expires,
                                                               Cache.NoSlidingExpiration,
                                                               CacheItemPriority.Normal, Nothing)

                if existing isnot nothing then
                    counter = TryCast(existing, integer())
                end if
            end if

            if counter is nothing then
                return True
            end if

            return System.Threading.Interlocked.Increment(counter(0)) <= GuidesPerDay
        End Function

    End Class

End Namespace
