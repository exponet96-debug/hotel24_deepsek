Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Страница одной гостиницы: /hotel/{hotel_id}.
'''
''' Данные целиком из bigdata.dbo.Hotels через HotelsDb.FetchBigDataHotelsByIds — той же
''' функции, которой лендинг дополняет карточки выдачи. Своего запроса здесь нет намеренно:
''' она уже разбирает names_json/addresses_json/images_json/boolean_features_json ровно так,
''' как это делается в карточках, и страница гарантированно показывает то же самое.
'''
''' Записи в bigdata может не быть вовсе: карточки живого поиска приходят от API Яндекса,
''' и совпадения по hotel_id у части из них нет. Тогда страница собирается из самого API —
''' hotels/hotel даёт название, адрес, звёзды, оценку и удобства, а hotels/search по этому же
''' hotel_id — фотографии, цену и ссылку на бронирование (см. BuildHotelFromYandexDetails).
''' 404 остаётся на случай, когда гостиницы нет ни там, ни там.
'''
''' Поверх этого страница подтягивает подробности из hotels/hotel API Яндекс Путешествий
''' (YandexTravelClient.FetchHotelDetailsCached): оценки по отдельным сторонам, метро и
''' остановки рядом с расстояниями, удобства группами, время заезда и выезда, число отзывов.
''' Этого в bigdata нет вовсе. Ответ кэшируется на 6 часов и не обязателен: без него
''' страница просто показывает то же, что карточка выдачи.
'''
''' Слага в адресе нет намеренно: своей колонки-слага у гостиниц в bigdata не существует,
''' собранный из названия он ни на что не влиял бы (поиск идёт по hotel_id), а при смене
''' названия плодил бы редиректы на ровном месте. Поэтому и сверки канонического адреса
''' здесь нет — сверять нечего, адрес у страницы ровно один.
'''
''' Со страниц выдачи сюда ведут карточки только тех городов, что перечислены в
''' Landing.aspx.vb/OwnHotelPageCityIds (пока это один Сочи) — и только те, чей hotel_id есть
''' в bigdata. В остальных городах карточка по-прежнему ведёт сразу на Яндекс.Путешествия.
'''
''' Решение владельца 23.12.2026: отдельной страницы гостиницы в поиске нет — любой
''' заход на /hotel/{hotel_id} (и /HotelPage.aspx?hotel_id=…) отвечает 301 на городской
''' лендинг гостиницы, см. Page_Load. Disallow: /hotel/* из robots.txt вместе с этим снят,
''' чтобы поисковик видел редирект.
''' </summary>
Public Class HotelPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Сообщение об ошибке для разметки. Сейчас НЕ заполняется ничем: единственные две
    ''' беды этой страницы — нет id и гостиницы с таким id не существует — уводят на
    ''' главную (см. GoHome). Поле и ветка в разметке оставлены как запасной выход на
    ''' случай новой ошибки, которую показывать человеку уместнее, чем молча увозить.
    ''' </summary>
    Protected ErrorMessage As String = ""
    Protected ResolvedHotel As BigDataHotel = Nothing
    Protected ResolvedHotelId As String = ""

    ''' <summary>
    ''' Город гостиницы со страной и регионом — только для хлебных крошек (см.
    ''' RenderBreadcrumbs). Nothing, если город не определился: цепочка тогда короче, на самой
    ''' странице это ни на что больше не влияет.
    ''' </summary>
    Protected ResolvedCityPoint As GeoPoint = Nothing

    ''' <summary>Тот же город числом — его спрашивает HotelsDb.UsesOwnHotelPage, когда
    ''' страница собирает настройки карты (MapTempJson). 0 — город не определился.</summary>
    Private ResolvedCityId As Integer = 0

    ''' <summary>
    ''' True — ResolvedHotel.HotelUrl уже собран Яндексом полностью (LandingUrl живого поиска,
    ''' с партнёрской меткой внутри). Тогда BookingUrl отдаёт его как есть: EnrichBigDataHotelUrl
    ''' дописывает параметры не глядя и продублировал бы их.
    ''' </summary>
    Protected ResolvedHotelUrlReady As Boolean = False

    ''' <summary>Карточка hotels/search этой гостиницы и признак того, что за ней уже ходили
    ''' (ответ бывает и пустым). См. SearchCard.</summary>
    Private SearchCardValue As YandexHotel = Nothing
    Private SearchCardLoaded As Boolean = False

    ''' <summary>True — фотографии у гостиницы уже из Яндекса (страница собрана из API, см.
    ''' BuildHotelFromYandexDetails), и догружать их браузеру не нужно.</summary>
    Private PhotosAlreadyFromYandex As Boolean = False

    ''' <summary>
    ''' Ответ hotels/hotel — то, чего в bigdata нет: оценки по сторонам, метро и остановки
    ''' рядом, удобства группами, время заезда и выезда, число отзывов и фотографий.
    ''' Nothing, если API недоступен или у гостиницы там нет карточки — страница в этом
    ''' случае показывает только данные bigdata.
    ''' </summary>
    Protected ResolvedDetails As YandexHotelDetails = Nothing

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        ApplyOutputCaching()

        Dim hotelId As String = Q("hotel_id")
        If String.IsNullOrEmpty(hotelId) Then
            GoHome()
            Return
        End If

        ' hotel_id в bigdata — строка (в запросах он и передаётся как nvarchar), поэтому в
        ' число его не разбираем. Ограничиваем длину: параметр объявлен как nvarchar(200),
        ' более длинное значение всё равно не совпало бы ни с одной записью.
        If hotelId.Length > 200 Then
            GoHome()
            Return
        End If

        ' Форма «Даты и гости» отправляется сюда методом POST: сервер проверяет сутки,
        ' подписывает их и отвечает редиректом на подписанный адрес. Подписать их больше
        ' некому — ключ в браузер не уходит (см. RedirectToSignedStay).
        If String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            RedirectToSignedStay(hotelId)
            Return
        End If

        ' Сутки в адресе принимаются только с нашей подписью. Набранные или подправленные
        ' руками — на этот же адрес без суток: страница там есть и работает (см.
        ' StayQueryAccepted).
        If Not StayQueryAccepted() Then
            GoToOwnPathWithoutStay(hotelId)
            Return
        End If

        Dim found As Dictionary(Of String, BigDataHotel) =
            HotelsDb.FetchBigDataHotelsByIds(New List(Of String) From {hotelId})

        ResolvedHotelId = hotelId

        Dim hotel As BigDataHotel = Nothing
        If found IsNot Nothing AndAlso found.TryGetValue(hotelId, hotel) AndAlso hotel IsNot Nothing Then
            ' Запись есть, а вести к партнёру некуда: hotel_url в bigdata пуст. Решение
            ' владельца — уводить на главную. Страница такой гостиницы показывала бы фото,
            ' адрес и цену, но кнопка «Выбрать» у неё пустая (BookingUrl отдаёт "" именно по
            ' этому признаку), то есть человек доходит до брони и упирается в пустоту.
            '
            ' Проверка стоит ДО LoadYandexDetails: к API за подробностями такой страницы
            ' ходить незачем, а вызов этот не бесплатный.
            '
            ' 302, а не 301, по той же причине, что у ненайденной гостиницы (см. GoHome):
            ' колонка заполняется выгрузкой, запись может получить адрес завтра, и 301
            ' браузер запомнил бы навсегда.
            '
            ' Касается только записей bigdata. Гостиница, собранная из ответа API
            ' (BuildHotelFromYandexDetails, ветка ниже), сюда не попадает: записи в Hotels у
            ' неё нет вовсе, а адрес она берёт из LandingUrl живого поиска.
            If String.IsNullOrEmpty(hotel.HotelUrl) Then
                GoHome(permanent:=False)
                Return
            End If

            ResolvedHotel = hotel
            LoadYandexDetails()
        Else
            ' В bigdata такой гостиницы нет. Это не обязательно выдумка: карточки живого
            ' поиска приходят от API Яндекса, и совпадения в bigdata у части из них нет вовсе
            ' (см. OwnHotelPageKnownIds в Landing.aspx.vb — ссылки на такие id мы больше не
            ' ставим, но старые могли остаться в закладках и в уже открытых вкладках).
            ' Поэтому прежде чем отвечать 404, пробуем собрать страницу из API.
            LoadYandexDetails()
            ResolvedHotel = BuildHotelFromYandexDetails()
        End If

        If ResolvedHotel Is Nothing Then
            ' Гостиницы с таким id нет ни в bigdata, ни у Яндекса — уводим на главную, но
            ' временно (302): API мог и просто промолчать, а 301 браузер запомнил бы
            ' навсегда (см. GoHome).
            GoHome(permanent:=False)
            Return
        End If

        LoadCityForBreadcrumbs()

        ' Решение владельца 23.12.2026: страницы гостиниц /hotel/{hotel_id} — 301 на
        ' родительский городской лендинг. Отдельной страницы гостиницы в поиске больше
        ' нет: город — тот же, что у хлебных крошек (ResolvedCityPoint), адрес — как у
        ' ссылки на город в них.
        ' Редирект. Поисковики увидят его, только если снят Disallow: /hotel/* в
        ' robots.txt (снят там же, 23.12.2026).
        If ResolvedCityPoint IsNot Nothing AndAlso ResolvedCityPoint.CityId > 0 AndAlso _
           Not String.IsNullOrEmpty(ResolvedCityPoint.CityUrlSlug) Then
            Dim cityPath As String = "/" & HotelsFormat.UrlSlug(ResolvedCityPoint.CityUrlSlug) & "/" &
                                     ResolvedCityPoint.CityId.ToString(CultureInfo.InvariantCulture)

            Response.Cache.SetNoServerCaching()
            Response.Clear()
            Response.RedirectPermanent(cityPath, True)
            Return
        End If

        FillSearchForm()
    End Sub

    ''' <summary>
    ''' Форма поиска над названием гостиницы: что ей подставить.
    '''
    ''' Город — чтобы «Найти» искал там же, где стоит гостиница, а не просил вводить
    ''' название заново. Сутки и гости — те же, что у самой страницы: человек их уже
    ''' выбрал, и предлагать выбрать заново незачем (форма сама читает их из адреса, но на
    ''' странице гостиницы сутки живут ещё и в cookie — см. HotelRoomsBlock.ResolveRequestStay).
    '''
    ''' top_hotel — hotel_id этой гостиницы: выдача поставит её первой (PinTopHotel в
    ''' Search_yandex.aspx.vb). Ради этого владелец форму сюда и просил.
    '''
    ''' Вызывается в самом конце Page_Load: к этому моменту известны и гостиница, и город
    ''' (LoadCityForBreadcrumbs выше).
    ''' </summary>
    Private Sub FillSearchForm()
        If SearchFormControl Is Nothing Then
            Return
        End If

        If ResolvedCityPoint IsNot Nothing Then
            SearchFormControl.DefaultCityName = ResolvedCityPoint.CityName
        End If

        ' Точка поиска. Без неё форма уходит на выдачу без координат и без yq — выдача
        ' честно отвечает «укажите город или регион» и находит ноль, хотя город в поле
        ' написан: само поле — текст для человека, а ищет страница по координатам
        ' (или по yq, который проставляет подсказка при выборе города).
        '
        ' Точка — сама гостиница, а не центр города, и это важно: радиус по умолчанию
        ' 10 км, и от центра Москвы гостиница на окраине в него не попадёт. А ей нужно не
        ' просто попасть, а стоять первой (top_hotel, см. PinTopHotel) — иначе человек
        ' получил бы «на эти даты мест нет» там, где места есть.
        '
        ' Центр города — запасной вариант, если у гостиницы нет координат. Сменил человек
        ' город в поле — координаты чистит сам скрипт формы (yaClearSearchCoords).
        Dim searchLat As Double = 0
        Dim searchLng As Double = 0

        If ResolvedHotel IsNot Nothing AndAlso ResolvedHotel.Latitude <> 0 AndAlso ResolvedHotel.Longitude <> 0 Then
            searchLat = ResolvedHotel.Latitude
            searchLng = ResolvedHotel.Longitude
        ElseIf ResolvedCityPoint IsNot Nothing Then
            searchLat = ResolvedCityPoint.Latitude
            searchLng = ResolvedCityPoint.Longitude
        End If

        If searchLat <> 0 AndAlso searchLng <> 0 Then
            ' Тот же вид, что у координат карты (MapLat): шести знаков хватает с запасом, а
            ' длинный хвост дробной части только раздувает адрес выдачи.
            SearchFormControl.DefaultLat = searchLat.ToString("0.######", CultureInfo.InvariantCulture)
            SearchFormControl.DefaultLng = searchLng.ToString("0.######", CultureInfo.InvariantCulture)
        End If

        SearchFormControl.DefaultCheckIn = DefaultCheckInIso()
        SearchFormControl.DefaultCheckOut = DefaultCheckOutIso()
        SearchFormControl.DefaultAdultsCount = DefaultAdults().ToString(CultureInfo.InvariantCulture)

        If ResolvedHotel IsNot Nothing Then
            SearchFormControl.TopHotelId = ResolvedHotel.HotelId
        End If
    End Sub

    ''' <summary>
    ''' Кэшировать ли вывод этой страницы (см. директиву OutputCache в HotelPage.aspx).
    '''
    ''' Директива включает серверный кэш на все заходы, а здесь он снимается с тех, где
    ''' навредил бы. Порядок именно такой — «по умолчанию кэшируем, исключения снимаем», —
    ''' потому что снять кэш у ответа можно в любой момент обработки, а включить его
    ''' директивой — только заранее.
    '''
    ''' Сутки посетителя кэшу больше не мешают: ключ копии несёт в себе ту тройку суток,
    ''' которую заход увидит (VaryByCustom="stay", см. Global.asax и HotelRoomsBlock.
    ''' RequestStayKey). Поэтому кэшируются оба варианта адреса — и с датами, и без них.
    '''
    ''' Остаётся не-GET: серверной формы на странице нет вовсе, и POST сюда приходить не
    ''' должен, но если придёт — пусть считается заново. Кэш снимают с себя ещё и редиректы,
    ''' каждый у себя: GoHome и GoToOwnPathWithoutStay.
    ''' </summary>
    Private Sub ApplyOutputCaching()
        ' Заход с ?debug=1 в кэш не кладём вовсе: служебные ссылки на страницах обычных
        ' посетителей появляться не должны. В ключ кэша debug при этом входит (VaryByParam),
        ' иначе обычная копия отдавалась бы и по отладочному адресу — и наоборот.
        If Q("debug").Length > 0 Then
            Response.Cache.SetNoServerCaching()
            Return
        End If

        ' 30.12.2026: вошедшим страницу не кладём в общий серверный кэш. Footer выводит
        ' window.hotel24Account.fk — это разовый CSRF-ключ, парный к HttpOnly-cookie h24_fk.
        ' Закэшированный ответ от одного пользователя другому отдал бы чужой ключ (и
        ' сломал бы избранное этому другому); анонимная копия без fk безопасна и кэшируется.
        If Accounts.Current() IsNot Nothing Then
            Response.Cache.SetNoServerCaching()
            Return
        End If

        If String.Equals(Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            Return
        End If

        Response.Cache.SetNoServerCaching()
    End Sub

    ''' <summary>
    ''' Можно ли верить суткам, пришедшим в адресе: стоит ли при них наша подпись.
    '''
    ''' Зачем подпись. Сутки в адресе — это запрос к API Яндекса за ценами и номерами и своя
    ''' копия страницы в серверном кэше. Пока их можно было набрать руками, любой мог
    ''' перебирать даты сколько угодно, минуя и живой поиск, и форму на странице. Теперь
    ''' сутки принимаются только с подписью, а выдаёт её сервер: в ссылке карточки живого
    ''' поиска (OwnHotelPageStayQuery в Search_yandex.aspx.vb) и в адресе ручки номеров
    ''' (RoomsUrl ниже). Тем же приёмом и тем же ключом закрыт адрес выдачи /online.
    '''
    ''' True в двух случаях, и только в них:
    '''   в адресе нет ни суток, ни подписи — проверять нечего, страница откроется на
    '''   запомненных сутках или на сегодня-завтра;
    '''   подпись сошлась и сутки прошли проверку — показываем их.
    ''' Всё остальное — False, и страница уводит на свой адрес без суток.
    '''
    ''' Подпись без суток — тоже False, и это не придирка: по ней разделён серверный кэш
    ''' (VaryByParam, см. HotelPage.aspx), и будь она при пустых сутках не нужна, кэш можно
    ''' было бы набить копиями одной и той же страницы, меняя в адресе одну только подпись.
    '''
    ''' Подпись считается по тем же значениям, что стоят в адресе, вместе с hotel_id: иначе
    ''' подпись от одной гостиницы работала бы на всех остальных. hotel_id в строке запроса
    ''' не виден — его дописывает правило Rewrites_hotel_page из web.config, из пути.
    '''
    ''' Q() здесь годится (в отличие от выдачи, где для этого есть RawQueryValue): он читает
    ''' строго строку запроса и ничего не подставляет. Раскодированные значения против
    ''' сырых роли не играют: в подписанных параметрах только цифры, дефисы и буквы
    ''' идентификатора, кодировать там нечего.
    ''' </summary>
    Private Function StayQueryAccepted() As Boolean
        If Q("checkin").Length = 0 AndAlso Q("checkout").Length = 0 AndAlso
           Q(SearchUrlSignature.ParamName).Length = 0 Then
            Return True
        End If

        If Not SearchUrlSignature.IsValid(SearchUrlSignature.HotelPageParamNames,
                                          AddressOf Q, Q(SearchUrlSignature.ParamName)) Then
            Return False
        End If

        ' Подпись сошлась — но сутки могли и протухнуть: ссылка, выданная вчера, несёт уже
        ' прошедший заезд, и ResolveStay его отвергнет. Показывать при таком адресе другие
        ' сутки нельзя — адрес обманывал бы, — поэтому тоже уводим на адрес без суток.
        ResolveStay()

        Return StayFromQuery
    End Function

    ''' <summary>
    ''' Форма «Даты и гости» пришла методом POST — подписать сутки и увести на подписанный
    ''' адрес этой же страницы.
    '''
    ''' Зачем так. Сутки в адресе страница принимает только со своей подписью (см.
    ''' StayQueryAccepted), а подписать их может лишь сервер: ключ подписи в браузер не
    ''' уходит. Поэтому «Найти» отправляет настоящую форму, а ответом идёт редирект на
    ''' готовый адрес. Тот же приём, что у формы поиска на /online (BuildSignedSearchUrl в
    ''' Search_yandex.aspx.vb).
    '''
    ''' Побочная польза: кнопка работает и без JavaScript — форма обычная.
    '''
    ''' Негодные значения не отвергаются, а заменяются на сегодня-завтра для двоих (это
    ''' делает та же HotelRoomsBlock.ResolveStay, что и везде): человек нажал «Найти», и
    ''' страница обязана открыться, а не показать ошибку.
    '''
    ''' Детей форма несёт (children_ages), но в адрес они не уходят: страница спрашивает у
    ''' партнёра номера на взрослых, и обещать цену с детьми, которую мы не запрашивали,
    ''' нельзя. Выбрать их человек может в форме у партнёра.
    '''
    ''' 302, а не 301: это ответ на отправку формы, а не переезд адреса.
    ''' </summary>
    Private Sub RedirectToSignedStay(hotelId As String)
        Dim checkIn As Date
        Dim checkOut As Date
        Dim adults As Integer

        HotelRoomsBlock.ResolveStay(Request.Form("checkin"), Request.Form("checkout"),
                                    Request.Form("adults"), checkIn, checkOut, adults)

        Dim url As String = HotelsFormat.OwnHotelPageUrl(
            hotelId, HotelsFormat.OwnHotelPageStayQuery(hotelId, checkIn, checkOut, adults))

        ' Кэш с ответа уже снят (ApplyOutputCaching снимает его со всего, что не GET).
        Response.Clear()
        Response.Redirect(url, True)
    End Sub

    ''' <summary>
    ''' Увести на свой же адрес без суток: /hotel/{hotel_id}.
    '''
    ''' 302, а не 301: страница по этому адресу есть и работает, просто сутки в нём нам не
    ''' подходят. 301 поисковик запомнил бы навсегда, а подписанные ссылки с суток уводить
    ''' не надо вовсе.
    '''
    ''' Из кэша ответ исключаем: иначе один подобранный руками адрес занял бы в кэше место
    ''' на полчаса, а их можно набрать сколько угодно.
    '''
    ''' endResponse:=True — обязательно: с False страница дошла бы до разметки и нарисовала
    ''' гостиницу, которую ещё не искала (та же причина, что в GoHome).
    ''' </summary>
    Private Sub GoToOwnPathWithoutStay(hotelId As String)
        Response.Cache.SetNoServerCaching()
        Response.Clear()
        Response.Redirect("/hotel/" & HttpUtility.UrlPathEncode(hotelId), True)
    End Sub

    ''' <summary>
    ''' Показывать нечего — уводим на главную.
    '''
    ''' Решение владельца. Раньше страница отвечала 404 с надписью «Гостиница не найдена»:
    ''' формально вернее, но человеку по такой ссылке (из закладки, из чужого списка, из
    ''' поиска) нужна не надпись, а гостиницы — и выбор их на главной.
    '''
    ''' 301 или 302 — смотря почему уводим, и разница тут не формальная.
    '''
    ''' Негодный адрес (id нет вовсе или он длиннее, чем бывает) — 301: такого адреса не
    ''' будет и дальше, пусть поисковик забудет. Тем же 301 на сайте уводятся и другие
    ''' исчезнувшие объекты (Voenkomats, правила Gone в web.config).
    '''
    ''' Гостиница не нашлась — 302. Раньше и здесь стоял 301, и это было верно, пока
    ''' страница строилась только по bigdata: не нашли — значит её нет. Теперь страница
    ''' опирается ещё и на API партнёра, а карточки выдачи ведут сюда ЛЮБУЮ гостиницу
    ''' города, в том числе ту, которой в bigdata нет вовсе. Промолчал API одну минуту — с
    ''' 301 браузер запомнил бы увод на главную навсегда, и живая гостиница перестала бы
    ''' открываться даже после того, как API ответит.
    '''
    ''' endResponse:=True — обязательно, и это не перестраховка. С False страница
    ''' продолжила бы жить дальше и дошла бы до разметки, а та рисует гостиницу, которой
    ''' нет (ResolvedHotel = Nothing): вместо редиректа получили бы ошибку. True обрывает
    ''' обработку сразу. Та же пара строк стоит в Voenkomats.aspx.vb.
    ''' </summary>
    Private Sub GoHome(Optional permanent As Boolean = True)
        ' Редирект в общий кэш не кладём: появись такая гостиница в bigdata через
        ' минуту, кэш ещё полчаса увозил бы с неё на главную.
        Response.Cache.SetNoServerCaching()
        Response.Clear()

        If permanent Then
            Response.RedirectPermanent("/", True)
        Else
            Response.Redirect("/", True)
        End If
    End Sub

    ''' <summary>
    ''' Подробности гостиницы из hotels/hotel API Яндекс Путешествий.
    '''
    ''' Отдельный запрос тут оправдан тем, что страница одна, а кэш общий на 6 часов
    ''' (YandexTravelClient.FetchHotelDetailsCached): в ответе одна статика — адрес,
    ''' метро рядом, удобства, время заезда, — ни цен, ни наличия мест в нём нет.
    '''
    ''' Молча пропускаем неуспех: ни ошибки посетителю, ни пустой страницы — основа
    ''' страницы (название, фото, цена, кнопка брони) целиком из bigdata и уже собрана.
    ''' </summary>
    Private Sub LoadYandexDetails()
        Dim oauthToken As String = YandexOAuthToken()
        If String.IsNullOrEmpty(oauthToken) Then
            Return
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Try
            ResolvedDetails = YandexTravelClient.FetchHotelDetailsCached(ResolvedHotelId, oauthToken, affiliateClid)
        Catch ex As Exception
            ResolvedDetails = Nothing
        End Try
    End Sub

    ''' <summary>
    ''' OAuth-токен Яндекс Путешествий из web.config без управляющих символов. Тот же приём,
    ''' что на лендинге: в web.config токен иногда оказывается с переносом строки, а в
    ''' заголовок Authorization управляющие символы не пропускает сам HttpWebRequest.
    ''' "" — токена нет, и в API мы не ходим вовсе.
    ''' </summary>
    Private Function YandexOAuthToken() As String
        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then
            Return ""
        End If
        Return New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
    End Function

    ''' <summary>
    ''' Сборка ResolvedHotel из ответа hotels/hotel — для гостиницы, которой нет в
    ''' bigdata.dbo.Hotels. Вся остальная страница работает с BigDataHotel и не знает, откуда
    ''' он взялся: так не пришлось переписывать ни один из её блоков.
    '''
    ''' Что откуда:
    '''   — название, адрес, звёзды, оценка, число отзывов, координаты — из hotels/hotel;
    '''   — время заезда и выезда НЕ переносим: в bigdata это готовая строка, а здесь from и
    '''     until отдельными полями, и CheckInText/CheckOutText сами возьмут их из
    '''     ResolvedDetails (там это второй источник);
    '''   — удобства тоже не переносим: AmenityKeyLabelList/ExtraAmenityKeyLabelList и так
    '''     собирают их из групп ответа API;
    '''   — фотографии, цена, тип жилья и ссылка на бронирование — из hotels/search
    '''     (см. LoadYandexSearchCard), потому что в hotels/hotel их нет вовсе.
    '''
    ''' Nothing — ответа API нет или в нём нет даже названия: тогда страница честно отдаёт 404.
    ''' </summary>
    Private Function BuildHotelFromYandexDetails() As BigDataHotel
        If ResolvedDetails Is Nothing OrElse String.IsNullOrEmpty(ResolvedDetails.Name) Then
            Return Nothing
        End If

        Dim hotel As New BigDataHotel()
        hotel.HotelId = ResolvedHotelId
        hotel.Name = ResolvedDetails.Name
        hotel.Address = ResolvedDetails.Address
        hotel.Stars = ResolvedDetails.Stars
        hotel.Rating = ResolvedDetails.Rating
        hotel.City = ResolvedDetails.SettlementName
        hotel.Latitude = ResolvedDetails.Latitude.GetValueOrDefault()
        hotel.Longitude = ResolvedDetails.Longitude.GetValueOrDefault()

        If ResolvedDetails.TotalReviewsCount > 0 Then
            hotel.TotalReviewCount = ResolvedDetails.TotalReviewsCount
        End If

        ' ResolvedHotel на этот момент ещё Nothing, поэтому SearchCard возьмёт координаты и
        ' город из ответа hotels/hotel — они уже заполнены выше.
        Dim card As YandexHotel = SearchCard()
        If card IsNot Nothing Then
            hotel.ImageUrl = card.ImageUrl
            If card.ImageUrls IsNot Nothing AndAlso card.ImageUrls.Count > 0 Then
                hotel.ImageUrls = New List(Of String)(card.ImageUrls)
                PhotosAlreadyFromYandex = True
            End If
            hotel.Price = card.Price
            hotel.Currency = card.Currency

            If Not String.IsNullOrEmpty(card.AccommType) Then
                hotel.TypeHotel = HotelsFormat.GetAccommTypeLabel(card.AccommType)
            End If

            If Not String.IsNullOrEmpty(card.LandingUrl) Then
                ' LandingUrl живого поиска приходит от API уже полностью собранной, вместе с
                ' партнёрской меткой, — дописывать к ней что-либо нельзя (см. BookingUrl).
                hotel.HotelUrl = card.LandingUrl
                ResolvedHotelUrlReady = True
            End If
        End If

        Return hotel
    End Function

    ''' <summary>
    ''' Карточка этой же гостиницы из hotels/search (YandexTravelClient.
    ''' FetchHotelCardFromSearchCached) — ради фотографий, а когда записи в bigdata нет, ещё и
    ''' ради цены, типа жилья и ссылки на бронирование, которых в hotels/hotel нет.
    '''
    ''' Даты — сегодня/завтра, те же, что подставлены в форму страницы
    ''' (DefaultCheckInIso/DefaultCheckOutIso), гостей двое: цена на странице и так
    ''' показывается как "от", а точную человек увидит у партнёра на выбранные даты.
    '''
    ''' Запрашивается не больше одного раза за заход (отсюда SearchCardLoaded): к этой
    ''' карточке обращаются и сборка гостиницы, и галерея. Сам ответ ещё и кэшируется на 30
    ''' минут на всех посетителей.
    '''
    ''' Координаты и населённый пункт берём у гостиницы, если она уже собрана, иначе из
    ''' ответа hotels/hotel — на момент сборки ResolvedHotel ещё пуст.
    '''
    ''' Nothing — не нашлось; тогда фотографии остаются из bigdata (а если и там пусто — их
    ''' просто нет).
    ''' </summary>
    Private Function SearchCard() As YandexHotel
        If SearchCardLoaded Then
            Return SearchCardValue
        End If
        SearchCardLoaded = True

        Dim lat As Double = 0
        Dim lng As Double = 0
        Dim settlementName As String = ""

        If ResolvedHotel IsNot Nothing Then
            lat = ResolvedHotel.Latitude
            lng = ResolvedHotel.Longitude
            settlementName = ResolvedHotel.City
        End If

        If ResolvedDetails IsNot Nothing Then
            If lat = 0 OrElse lng = 0 Then
                lat = ResolvedDetails.Latitude.GetValueOrDefault()
                lng = ResolvedDetails.Longitude.GetValueOrDefault()
            End If
            If String.IsNullOrEmpty(settlementName) Then
                settlementName = ResolvedDetails.SettlementName
            End If
        End If

        Dim oauthToken As String = YandexOAuthToken()
        If String.IsNullOrEmpty(oauthToken) Then
            Return Nothing
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Try
            SearchCardValue = YandexTravelClient.FetchHotelCardFromSearchCached(
                ResolvedHotelId, settlementName, lat, lng,
                DefaultCheckInIso(), DefaultCheckOutIso(), 2,
                oauthToken, affiliateClid)
        Catch ex As Exception
            SearchCardValue = Nothing
        End Try

        Return SearchCardValue
    End Function

    ''' <summary>
    ''' Адрес, по которому браузер догрузит живые фотографии из Яндекса (HotelPhotos.ashx,
    ''' оттуда приходит готовая мозаика, подменяющая показанную). "" — догружать нечего.
    '''
    ''' Фотографии на странице должны быть живые: в bigdata лежит слепок фида, и у части
    ''' записей он устарел. Но живой ответ Яндекса — это два последовательных HTTPS-вызова, и
    ''' пока они шли в Page_Load, документ отдавался на сотни миллисекунд дольше. Поэтому
    ''' сервер рисует страницу по bigdata и сразу её отдаёт, а фотографии подменяются отдельным
    ''' запросом (см. hotel-gallery.js, data-photos-url).
    '''
    ''' Пусто в двух случаях: нет токена (тогда и запрашивать нечего) и страница собрана из
    ''' самого API — там фотографии уже из Яндекса, второй раз за ними ходить незачем.
    ''' </summary>
    Protected Function GalleryPhotosUrl() As String
        If ResolvedHotel Is Nothing OrElse String.IsNullOrEmpty(ResolvedHotelId) Then
            Return ""
        End If
        If PhotosAlreadyFromYandex Then
            Return ""
        End If
        If String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        ' Сутки уходят в ручку, и это не придирка. Фотографии партнёр отдаёт не отдельным
        ' методом, а в карточке живого поиска (hotels/search), а живой поиск возвращает
        ' только то, что СВОБОДНО на запрошенные сутки. Ручка искала «сегодня-завтра» — и у
        ' гостиницы, занятой на сегодня, фотографий не было вовсе, хотя на выбранные даты
        ' она свободна и карточка у партнёра есть.
        '
        ' Подпись — та же, что у ручки номеров (SearchUrlSignature.HotelPageParamNames): за
        ' адресом стоит живой запрос к партнёру, и подбирать сутки руками нельзя.
        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        values("hotel_id") = ResolvedHotelId
        values("checkin") = DefaultCheckInIso()
        values("checkout") = DefaultCheckOutIso()
        values("adults") = DefaultAdults().ToString(CultureInfo.InvariantCulture)

        Dim signature As String = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                             Function(name) values(name))

        ' Адрес строчными: правило Lowercase_urls в web.config отвечает на заглавные буквы
        ' переходом 301, и каждая страница платила бы лишним запросом (та же грабля, что у
        ' /hit.ashx — см. footer.js).
        Return "/hotelphotos.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
               "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
               "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
               "&adults=" & HttpUtility.UrlEncode(values("adults")) &
               "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
    End Function

    ''' <summary>
    ''' Адрес ручки пояснения гида — без номера станции: его допишет браузер.
    '''
    ''' Почему так. Станция приезжает в адресе страницы (/hotel/{id}?metro=123, ставит
    ''' лендинг метро), а страница лежит в серверном кэше и одна на всех. Попади номер
    ''' станции в разметку — следующий посетитель, пришедший сам по себе, увидел бы
    ''' пояснение про чужую станцию. Поэтому в разметке только подписанная часть —
    ''' гостиница и сутки, — а номер станции скрипт берёт из адреса сам (hotel-booking.js).
    '''
    ''' Подпись та же, что у ручки номеров: за ручкой стоит запрос к модели, и дёргать её
    ''' подобранными адресами незачем.
    ''' </summary>
    Protected Function GuideUrl() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse Not HotelMetroGuide.IsEnabled() Then
            Return ""
        End If

        ResolveStay()

        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        values("hotel_id") = ResolvedHotelId
        values("checkin") = DefaultCheckInIso()
        values("checkout") = DefaultCheckOutIso()
        values("adults") = DefaultAdults().ToString(CultureInfo.InvariantCulture)

        Dim signature As String = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                             Function(name) values(name))

        Return "/hotelguide.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
               "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
               "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
               "&adults=" & HttpUtility.UrlEncode(values("adults")) &
               "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
    End Function

    ''' <summary>
    ''' Адреса ручки цен календаря по месяцам — JSON вида
    ''' {"2026-11":"/hotelcalendar.ashx?…","2026-12":"…"}.
    '''
    ''' Почему списком, а не одним адресом. Каждый адрес подписан (подпись считает только
    ''' сервер, и подобрать её в браузере нельзя), а месяц человек выбирает сам, листая
    ''' календарь. Значит, подписать надо заранее каждый месяц, который он может открыть.
    '''
    ''' Сколько месяцев: текущий и CalendarMonthsAhead следующих. Календарь показывает два
    ''' месяца сразу, так что трёх хватает на открытие и один перелистывание вперёд; дальше
    ''' клетки останутся без цен, и это честно — за ценами туда никто не ходит.
    '''
    ''' Длительность берётся выбранная: цена в клетке — это цена заезда ИМЕННО в этот день
    ''' на те же ночи, что человек ищет. То же правило, что в полосе соседних дат.
    ''' </summary>
    Private Const CalendarMonthsAhead As Integer = 2

    Protected Function CalendarUrlsJson() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        ResolveStay()

        Dim nights As Integer = CInt((StayCheckOut - StayCheckIn).TotalDays)
        If nights < 1 Then
            nights = 1
        End If

        ' Полное имя типа: System.Text в этом файле не импортирован, а тащить импорт ради
        ' одной сборки строки незачем.
        Dim sb As New System.Text.StringBuilder()
        sb.Append("{")

        For shift As Integer = 0 To CalendarMonthsAhead
            Dim monthStart As Date = New Date(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(shift)
            Dim url As String = HotelCalendarPrices.PageUrl(ResolvedHotelId, monthStart, nights, StayAdults)

            If url.Length = 0 Then
                Continue For
            End If

            If sb.Length > 1 Then
                sb.Append(",")
            End If

            sb.Append("""").Append(monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture)).Append(""":")
            sb.Append(HotelsFormat.JsString(url))
        Next

        sb.Append("}")

        Return sb.ToString()
    End Function

    Protected Function Q(key As String) As String
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    Protected Function CanonicalPath() As String
        Return "/hotel/" & HttpUtility.UrlPathEncode(ResolvedHotelId)
    End Function

    ''' <summary>
    ''' Заголовок страницы: «Бронирование гостиницы — Космос в Москве».
    '''
    ''' Раньше здесь стояло «Название — адрес». Адрес в заголовке не работал: он длинный,
    ''' в выдаче обрезается на полуслове, и слова, по которому человек ищет
    ''' («бронирование», тип жилья, город), в нём не было вовсе.
    '''
    ''' Тип в родительном падеже — «Бронирование» требует именно его: «бронирование
    ''' гостиницы», а не «бронирование гостиница». Перевод в родительный — по словарю
    ''' AccommTypeGenitiveForms ниже; незнакомое значение остаётся как есть.
    '''
    ''' Город — предложным падежом из справочника (city_pred хранится уже с предлогом:
    ''' «в Москве»), тем же, что в h1 городского лендинга. Нет справочной записи — «в
    ''' городе Сочи» по названию из ответа партнёра: громоздко, но верно всегда.
    '''
    ''' Каждый кусок, пришедший извне, прогоняется через H(): заголовок уходит и в
    ''' &lt;title&gt;, и в атрибут meta (GetPageDescription собрано из него же).
    '''
    ''' h1 страницы это не трогает — он свой (hp-head-name в разметке).
    ''' </summary>
    Protected Function GetPageTitle() As String
        If ResolvedHotel Is Nothing Then
            Return "Гостиница"
        End If

        Dim title As String = "Бронирование"
        Dim kind As String = AccommTypeGenitive(ResolvedHotel.TypeHotel)

        If kind.Length > 0 Then
            title &= " " & H(kind)
        End If

        Dim name As String = H(ResolvedHotel.Name)

        If name.Length > 0 Then
            ' Тире — только когда перед ним есть тип. Без него «Бронирование — Космос»
            ' выглядело бы обрывком.
            title &= If(kind.Length > 0, " — ", " ") & name
        End If

        Dim city As String = CityInPrepositional()

        If city.Length > 0 Then
            title &= " " & H(city)
        End If

        Return title
    End Function

    ''' <summary>
    ''' Город с предлогом — «в Москве».
    '''
    ''' Сначала справочная запись города (она уже загружена для хлебных крошек, см.
    ''' LoadCityForBreadcrumbs, и нового обращения к базе тут нет): city_pred хранится
    ''' вместе с предлогом, так его читают лендинг и каталоги.
    '''
    ''' Справочной записи нет — остаётся название из ответа партнёра, и тогда «в городе
    ''' Сочи»: падежа у него нет, а «в Сочи» для склоняемого названия вышло бы неверным
    ''' («в Москва»). Та же запасная формулировка, что в строках вокзала и метро.
    ''' </summary>
    Private Function CityInPrepositional() As String
        If ResolvedCityPoint IsNot Nothing Then
            If Not String.IsNullOrEmpty(ResolvedCityPoint.CityNamePrepositional) Then
                Return ResolvedCityPoint.CityNamePrepositional
            End If

            If Not String.IsNullOrEmpty(ResolvedCityPoint.CityName) Then
                Return "в городе " & ResolvedCityPoint.CityName
            End If
        End If

        Dim fallback As String = ""

        If ResolvedDetails IsNot Nothing Then
            fallback = Convert.ToString(ResolvedDetails.SettlementName)
        End If

        If String.IsNullOrEmpty(fallback) AndAlso ResolvedHotel IsNot Nothing Then
            fallback = Convert.ToString(ResolvedHotel.City)
        End If

        If String.IsNullOrEmpty(fallback) Then
            Return ""
        End If

        Return "в городе " & fallback.Trim()
    End Function

    ''' <summary>
    ''' Тип размещения в родительном падеже: «Гостиница» -> «гостиницы».
    '''
    ''' Ключи — русские подписи, а не значения из TypeHotel напрямую: там, в зависимости от
    ''' площадки, лежит то подпись, то английский ключ. Перевод делает AccommTypeLabel выше,
    ''' и сюда значение приходит уже подписью. Именно этого перевода и не хватало — в
    ''' заголовке стояло «Бронирование apartment — …».
    '''
    ''' Все подписи из HotelsDb.AccommTypeLabels перечислены здесь полностью. Несколько слов
    ''' сверх того (Отель, База отдыха, Квартира, Гостиничный комплекс) — на случай, если в
    ''' колонке bigdata встретится своё написание: лишний ключ просто никогда не совпадёт.
    '''
    ''' Незнакомое значение возвращается как есть, без порчи: «Бронирование Глэмпинг-люкс —
    ''' ...» читается хуже родительного, но лучше выдуманной формы. Список распознанных
    ''' значений пополняется по факту: достаточно увидеть, что реально лежит в колонке.
    ''' </summary>
    Private Shared ReadOnly AccommTypeGenitiveForms As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Гостиница", "гостиницы"},
        {"Отель", "отеля"},
        {"Хостел", "хостела"},
        {"Апартаменты", "апартаментов"},
        {"Апарт-отель", "апарт-отеля"},
        {"Мини-отель", "мини-отеля"},
        {"Мини-гостиница (BNB)", "мини-гостиницы (BNB)"},
        {"Гостевой дом", "гостевого дома"},
        {"Дом отдыха", "дома отдыха"},
        {"База отдыха", "базы отдыха"},
        {"Санаторий", "санатория"},
        {"Кемпинг", "кемпинга"},
        {"Глэмпинг", "глэмпинга"},
        {"Замок", "замка"},
        {"Ферма", "фермы"},
        {"Отдых на ферме", "отдыха на ферме"},
        {"Курорт", "курорта"},
        {"Горнолыжный курорт", "горнолыжного курорта"},
        {"Туристический курорт", "туристического курорта"},
        {"Жилой комплекс", "жилого комплекса"},
        {"Гостиничный комплекс", "гостиничного комплекса"},
        {"Коттеджи и дома", "коттеджей и домов"},
        {"Виллы и бунгало", "вилл и бунгало"},
        {"Бутик-отель дизайн-отель", "бутик-отеля дизайн-отеля"},
        {"Квартира", "квартиры"},
        {"Другое размещение", "другого размещения"}
    }

    ''' <summary>
    ''' Русская подпись типа размещения: "apartment" -> "Апартаменты".
    '''
    ''' В TypeHotel приезжает РАЗНОЕ, в зависимости от того, откуда гостиница. У bigdata в
    ''' колонке type_hotel лежит английский ключ ("apartment"), у Островка — его kind_key,
    ''' а у Яндекса и у ветки с fn_GetAccommodationTypeRu — уже готовая русская подпись.
    ''' Из-за этого в заголовке и вышло «Бронирование apartment — …»: словарь падежей
    ''' составлен по подписям, а пришёл ключ.
    '''
    ''' Ключи обеих площадок перечислены в HotelsDb.AccommTypeLabels — он и переводит.
    ''' Словарь там с обычным сравнением, по точному написанию, поэтому незнакомое значение
    ''' пробуется ещё раз в нижнем регистре. Не нашлось — возвращаем как есть: в заголовок
    ''' попадёт хотя бы исходное слово, а не пустота.
    '''
    ''' HotelsFormat.GetAccommTypeLabel для этого не годится: неизвестный ключ он отдаёт
    ''' уже прогнанным через H(), а здесь результат экранируется на месте вывода — вышло бы
    ''' двойное экранирование.
    ''' </summary>
    Protected Function AccommTypeLabel(typeValue As String) As String
        If String.IsNullOrEmpty(typeValue) Then
            Return ""
        End If

        Dim trimmed As String = typeValue.Trim()

        If trimmed.Length = 0 Then
            Return ""
        End If

        Dim label As String = Nothing

        If HotelsDb.AccommTypeLabels.TryGetValue(trimmed, label) AndAlso Not String.IsNullOrEmpty(label) Then
            Return label
        End If

        If HotelsDb.AccommTypeLabels.TryGetValue(trimmed.ToLowerInvariant(), label) AndAlso
           Not String.IsNullOrEmpty(label) Then
            Return label
        End If

        Return trimmed
    End Function

    ''' <summary>Тип размещения в родительном падеже или "" — см. словарь выше.</summary>
    Private Function AccommTypeGenitive(typeValue As String) As String
        Dim label As String = AccommTypeLabel(typeValue)

        If label.Length = 0 Then
            Return ""
        End If

        Dim genitive As String = ""

        If AccommTypeGenitiveForms.TryGetValue(label, genitive) Then
            Return genitive
        End If

        Return label
    End Function

    ''' <summary>
    ''' h1 страницы — только название гостиницы, без «Бронирование …» и города: решение
    ''' владельца. Title вкладки остаётся прежним (его собирает GetPageTitle).
    '''
    ''' Экранируем здесь, как это делал GetPageTitle для всей строки: в разметке h1
    ''' выводится без H().
    ''' </summary>
    Protected Function GetPageH1() As String
        Return HttpUtility.HtmlEncode(ResolvedHotel.Name)
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(DescriptionSubject())
    End Function

    ''' <summary>
    ''' То, о чём описание: «Космос — Калининград, Железнодорожная улица, 7».
    '''
    ''' Раньше описание собиралось прямо из GetPageTitle, и это было верно, пока заголовок
    ''' был таким же. Теперь заголовок начинается со слова «Бронирование», а
    ''' HotelsFormat.PageDescription дописывает «— актуальные цены, отзывы и бронирование
    ''' онлайн на Hotel24»: вышло бы два «бронирования» в одной строке и два тире подряд.
    '''
    ''' Поэтому у описания своё начало — ровно то, что стояло в заголовке до правки.
    ''' Заодно в описании остаётся адрес, которому в новом заголовке места не нашлось: в
    ''' описании он к месту, там длина больше и обрезается оно позже.
    '''
    ''' H() — как и в заголовке: строка уходит в атрибут meta. В JSON-LD её разворачивают
    ''' обратно (см. HttpUtility.HtmlDecode в JsonLd).
    ''' </summary>
    Private Function DescriptionSubject() As String
        If ResolvedHotel Is Nothing Then
            Return "Гостиница"
        End If

        Dim subject As String = H(ResolvedHotel.Name)
        Dim address As String = FormattedAddress()

        If Not String.IsNullOrEmpty(address) Then
            subject &= " — " & H(address)
        End If

        Return subject
    End Function

    ''' <summary>
    ''' Адрес без области, района, округа и страны — тот же вид, что в карточках выдачи.
    '''
    ''' Основной источник — bigdata (так адрес совпадает с карточкой, из которой посетитель
    ''' сюда пришёл). Если там его нет, берём location.address из hotels/hotel. Название
    ''' страны передаём вторым аргументом: FormatHotelAddress отрезает его из строки, а в
    ''' ответе API страна приходит отдельным полем.
    ''' </summary>
    ''' <summary>
    ''' Меню разделов страницы: якорь → подпись, по порядку, в каком разделы идут на
    ''' странице.
    '''
    ''' Зачем. Страница длинная — даты, номера, карта, оценки, окрестности, удобства,
    ''' отзывы, — и до нижних разделов долистывают не все. Меню собрано здесь, а не в
    ''' разметке, по одной причине: пункт обязан появляться ровно тогда, когда на странице
    ''' есть сам раздел, а условия эти проверяются теми же вызовами, что и в разметке
    ''' (RoomsUrl, MapLat, FeatureRatingsList и далее). Собери меню на глазок — и получишь
    ''' пункт, ведущий в пустоту.
    '''
    ''' Два раздела приезжают скриптом и могут не приехать вовсе (номера и отзывы: ответ
    ''' 204 — «показывать нечего», слот убирается). Сервер об этом знать не может, поэтому
    ''' такие пункты убирает уже hotel-booking.js — он прячет ссылку, у которой не стало
    ''' цели.
    '''
    ''' Пустой список — меню не выводится: одна-две ссылки на короткой странице только
    ''' занимают место.
    ''' </summary>
    Protected Function PageNavItems() As List(Of KeyValuePair(Of String, String))
        Dim items As New List(Of KeyValuePair(Of String, String))

        If ResolvedHotel Is Nothing Then
            Return items
        End If

        If Not String.IsNullOrEmpty(RoomsUrl()) Then
            items.Add(New KeyValuePair(Of String, String)("hpRooms", "Номера"))
        End If

        If Not String.IsNullOrEmpty(MapLat()) AndAlso Not String.IsNullOrEmpty(MapLng()) Then
            items.Add(New KeyValuePair(Of String, String)("hpWhere", "Где находится"))
        End If

        If FeatureRatingsList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpFeatures", "Оценки"))
        End If

        If LocationFeaturesList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpAround", "Рядом"))
        End If

        If AmenityGroupsList().Count > 0 OrElse ExtraAmenityKeyLabelList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpAmenities", "Удобства"))
        End If

        If NearbyRestaurantsList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpFood", "Где поесть"))
        End If

        If NearbyFactoriesList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpFactories", "Заводы рядом"))
        End If

        If NearbyMetroList().Count > 0 Then
            items.Add(New KeyValuePair(Of String, String)("hpMetro", "Метро"))
        End If

        If Not String.IsNullOrEmpty(ReviewsUrl()) Then
            items.Add(New KeyValuePair(Of String, String)("hpReviews", "Отзывы"))
        End If

        ' Один пункт — это не меню, а строчка сбоку: ведёт туда же, куда и так видно.
        If items.Count < 2 Then
            items.Clear()
        End If

        Return items
    End Function

    ''' <summary>
    ''' Данные о гостинице машинам — JSON-LD schema.org/Hotel в &lt;head&gt;.
    '''
    ''' Зачем. Страницу читают не только люди: поисковики, их ответы с пересказом и
    ''' ИИ-помощники берут со страницы то, что на ней написано машинным языком, а не то, что
    ''' красиво нарисовано. У нас же всё главное — цена, оценка, координаты, удобства —
    ''' лежало только в разметке для глаза, а часть (свободные номера) и вовсе догружается
    ''' скриптом, которого обходчик не выполняет. Отсюда и этот блок: один раз сказать
    ''' словами машины то, что страница и так знает на сервере.
    '''
    ''' Собирается сериализатором, а не склейкой строк. Название гостиницы, адрес и подписи
    ''' удобств приходят из внешних источников, в них бывают и кавычки, и угловые скобки, и
    ''' одна такая в склеенной строке превратила бы JSON в мусор. JavaScriptSerializer
    ''' экранирует сам, а &lt; и &gt; после него добиваются на всякий случай — иначе
    ''' "&lt;/script" внутри названия закрыл бы блок раньше времени.
    '''
    ''' Пустых полей тут нет: поле без значения в структурированных данных хуже
    ''' отсутствующего — машина решит, что у гостиницы нет адреса, а не что мы его не знаем.
    ''' По той же причине оценка идёт только вместе с числом отзывов (AggregateRating без
    ''' количества невалиден — то же правило, что в HotelsFormat.HotelMicrodata), а время
    ''' заезда — только из полей API, где это именно время ("14:00"), а не наша фраза для
    ''' человека («с 14:00 до 18:00»): в checkinTime ждут время.
    '''
    ''' "" — показывать нечего (гостиница не нашлась), и блока в разметке не будет.
    ''' </summary>
    Protected Function HotelJsonLd() As String
        If ResolvedHotel Is Nothing OrElse String.IsNullOrEmpty(ResolvedHotel.Name) Then
            Return ""
        End If

        Dim data As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        data("@context") = "https://schema.org"
        data("@type") = "Hotel"
        data("name") = ResolvedHotel.Name
        data("url") = SiteOrigin & CanonicalPath()

        ' Описание разворачивается обратно из HTML: GetPageDescription собрано из
        ' DescriptionSubject, а тот прогоняет название и адрес через H() — строка ведь
        ' уходит в атрибут meta. В JSON-LD то же самое превратилось бы в «Отель
        ' &amp;quot;Заря&amp;quot;»: экранирование тут другое, и его делает сериализатор.
        Dim description As String = HttpUtility.HtmlDecode(GetPageDescription())
        If Not String.IsNullOrEmpty(description) Then
            data("description") = description
        End If

        Dim images As List(Of String) = JsonLdImages()
        If images.Count > 0 Then
            data("image") = images
        End If

        Dim address As Dictionary(Of String, Object) = JsonLdAddress()
        If address IsNot Nothing Then
            data("address") = address
        End If

        Dim latitude As Double
        Dim longitude As Double
        If Double.TryParse(MapLat(), NumberStyles.Float, CultureInfo.InvariantCulture, latitude) AndAlso
           Double.TryParse(MapLng(), NumberStyles.Float, CultureInfo.InvariantCulture, longitude) Then
            Dim geo As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            geo("@type") = "GeoCoordinates"
            geo("latitude") = latitude
            geo("longitude") = longitude
            data("geo") = geo
        End If

        Dim stars As Integer = EffectiveStars()
        If stars > 0 Then
            Dim starRating As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            starRating("@type") = "Rating"
            starRating("ratingValue") = stars
            starRating("bestRating") = 5
            data("starRating") = starRating
        End If

        Dim aggregate As Dictionary(Of String, Object) = JsonLdRating()
        If aggregate IsNot Nothing Then
            data("aggregateRating") = aggregate
        End If

        Dim offer As Dictionary(Of String, Object) = JsonLdOffer()
        If offer IsNot Nothing Then
            data("makesOffer") = offer
        End If

        If ResolvedDetails IsNot Nothing Then
            ' Заезд — время начала, выезд — время, до которого нужно освободить номер:
            ' именно эти два поля и значат checkinTime/checkoutTime.
            Dim checkIn As String = JsonLdTime(ResolvedDetails.CheckInFrom)
            Dim checkOut As String = JsonLdTime(ResolvedDetails.CheckOutUntil)

            If checkIn.Length > 0 Then
                data("checkinTime") = checkIn
            End If

            If checkOut.Length > 0 Then
                data("checkoutTime") = checkOut
            End If
        End If

        Dim amenities As List(Of Object) = JsonLdAmenities()
        If amenities.Count > 0 Then
            data("amenityFeature") = amenities
        End If

        Dim serializer As New JavaScriptSerializer()
        Dim json As String = serializer.Serialize(data)

        ' Обратная косая в заменах настоящая: в VB строковые литералы её не толкуют,
        ' и в файле лежат ровно те шесть знаков, которые JSON понимает как "<".
        ' Сериализатор угловые скобки экранирует и сам, так что обычно эти два вызова
        ' ничего не меняют. Оставлены намеренно: одна такая скобка в названии
        ' гостиницы («</script») закрыла бы блок раньше времени, и страница бы
        ' поехала — а проверить поведение сериализатора здесь нечем.
        Return json.Replace("<", "\u003c").Replace(">", "\u003e")
    End Function

    ''' <summary>Узел сайта для адресов в структурированных данных — тот же, что в canonical
    ''' выше и в карте сайта: адрес страницы обязан совпадать с каноническим, а запрос может
    ''' прийти и на поддомен, и на localhost:81.</summary>
    Private Const SiteOrigin As String = "https://www.hotel24.ru"

    ''' <summary>
    ''' Фотографии для структурированных данных: те же, что в галерее, не больше десяти.
    ''' Десяти достаточно — это иллюстрация карточки в выдаче, а не весь альбом; отдавать
    ''' сотню ссылок значило бы раздувать страницу без пользы.
    '''
    ''' Берутся только полные адреса (http/https): относительный путь машина разберёт от
    ''' своего узла, и ссылка окажется битой.
    ''' </summary>
    Private Function JsonLdImages() As List(Of String)
        Dim result As New List(Of String)

        If ResolvedHotel Is Nothing Then
            Return result
        End If

        Dim source As New List(Of String)

        If ResolvedHotel.ImageUrls IsNot Nothing Then
            source.AddRange(ResolvedHotel.ImageUrls)
        End If

        If Not String.IsNullOrEmpty(ResolvedHotel.ImageUrl) Then
            source.Add(ResolvedHotel.ImageUrl)
        End If

        For Each url As String In source
            If String.IsNullOrEmpty(url) Then
                Continue For
            End If

            Dim trimmed As String = url.Trim()

            If Not trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) AndAlso
               Not trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) Then
                Continue For
            End If

            If Not result.Contains(trimmed) Then
                result.Add(trimmed)
            End If

            If result.Count >= 10 Then
                Exit For
            End If
        Next

        Return result
    End Function

    ''' <summary>
    ''' Адрес почтовым блоком. Nothing — улицы не знаем, и блока не будет: PostalAddress из
    ''' одной страны ничего машине не говорит.
    '''
    ''' streetAddress — сырой адрес из источника, без приписанной страны: страна и город
    ''' стоят в своих полях, и повторять их в строке улицы значило бы говорить дважды.
    ''' </summary>
    Private Function JsonLdAddress() As Dictionary(Of String, Object)
        Dim street As String = ""

        If ResolvedHotel IsNot Nothing Then
            street = If(ResolvedHotel.Address, "")
        End If

        If street.Length = 0 AndAlso ResolvedDetails IsNot Nothing Then
            street = If(ResolvedDetails.Address, "")
        End If

        street = street.Trim()

        If street.Length = 0 Then
            Return Nothing
        End If

        Dim address As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        address("@type") = "PostalAddress"
        address("streetAddress") = street

        If ResolvedDetails IsNot Nothing Then
            Dim locality As String = If(ResolvedDetails.SettlementName, "").Trim()

            If locality.Length > 0 Then
                address("addressLocality") = locality
            End If

            Dim country As String = If(ResolvedDetails.CountryName, "").Trim()

            If country.Length > 0 Then
                address("addressCountry") = country
            End If
        End If

        Return address
    End Function

    ''' <summary>
    ''' Оценка гостей. Nothing — нет оценки либо нет числа отзывов: AggregateRating без
    ''' количества поисковик считает невалидным, а оценка без отзывов и человеку ничего не
    ''' говорит.
    '''
    ''' Шкала задана явно (bestRating 10): у Яндекса оценка десятибалльная, а по умолчанию
    ''' schema.org считает пятибалльную — 9,1 из 5 машина прочитала бы как ошибку.
    ''' </summary>
    Private Function JsonLdRating() As Dictionary(Of String, Object)
        Dim rating As Double? = Nothing

        If ResolvedHotel IsNot Nothing Then
            rating = ResolvedHotel.Rating
        End If

        If Not rating.HasValue AndAlso ResolvedDetails IsNot Nothing Then
            rating = ResolvedDetails.Rating
        End If

        If Not rating.HasValue OrElse rating.Value <= 0 Then
            Return Nothing
        End If

        Dim count As Integer = 0

        If ResolvedDetails IsNot Nothing Then
            count = ResolvedDetails.TotalReviewsCount
        End If

        If count <= 0 AndAlso ResolvedHotel IsNot Nothing AndAlso ResolvedHotel.TotalReviewCount.HasValue Then
            count = ResolvedHotel.TotalReviewCount.Value
        End If

        If count <= 0 Then
            Return Nothing
        End If

        Dim result As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        result("@type") = "AggregateRating"
        result("ratingValue") = Math.Round(rating.Value, 1)
        result("bestRating") = 10
        result("worstRating") = 1
        result("reviewCount") = count

        Return result
    End Function

    ''' <summary>
    ''' Цена предложением. Nothing — цены нет: сочинять «от нуля» нельзя.
    '''
    ''' Числом и кодом валюты отдельно, а не строкой «5 000 ₽»: строку машина не сравнит ни
    ''' с чем. Код валюты проверяется на вид (три буквы) — он приходит из выгрузки партнёра,
    ''' и мусор в priceCurrency сделал бы предложение невалидным целиком.
    '''
    ''' Адрес предложения — наша же страница, а не ссылка к партнёру: партнёрская ведёт
    ''' через переход с метками, живёт недолго и в структурированных данных ей не место.
    ''' </summary>
    Private Function JsonLdOffer() As Dictionary(Of String, Object)
        If ResolvedHotel Is Nothing OrElse Not ResolvedHotel.Price.HasValue Then
            Return Nothing
        End If

        If ResolvedHotel.Price.Value <= 0 Then
            Return Nothing
        End If

        Dim currency As String = If(ResolvedHotel.Currency, "").Trim().ToUpperInvariant()

        If currency.Length <> 3 OrElse Not currency.All(Function(symbol) Char.IsLetter(symbol)) Then
            Return Nothing
        End If

        Dim offer As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        offer("@type") = "Offer"
        offer("price") = Decimal.Round(ResolvedHotel.Price.Value, 2)
        offer("priceCurrency") = currency
        offer("url") = SiteOrigin & CanonicalPath()
        offer("description") = "Цена за ночь"

        Return offer
    End Function

    ''' <summary>
    ''' Удобства — подписями, по тридцать штук максимум. Берутся те же два источника, что и
    ''' на странице: группы из ответа API и набор из bigdata, которого в группах не нашлось.
    ''' Повторы по подписи отбрасываются — машине «Wi-Fi» дважды ни к чему.
    ''' </summary>
    Private Function JsonLdAmenities() As List(Of Object)
        Dim result As New List(Of Object)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ' Имя amenityGroup, а не group: Group — слово запросов LINQ (Group By), и спорить
        ' с компилятором из-за красоты имени незачем.
        For Each amenityGroup As YandexAmenityGroup In AmenityGroupsList()
            If amenityGroup Is Nothing OrElse amenityGroup.Amenities Is Nothing Then
                Continue For
            End If

            For Each amenity As YandexAmenity In amenityGroup.Amenities
                AddJsonLdAmenity(result, seen, If(amenity Is Nothing, "", amenity.Name))

                If result.Count >= 30 Then
                    Return result
                End If
            Next
        Next

        For Each pair As KeyValuePair(Of String, String) In AmenityKeyLabelList()
            AddJsonLdAmenity(result, seen, pair.Value)

            If result.Count >= 30 Then
                Return result
            End If
        Next

        Return result
    End Function

    Private Sub AddJsonLdAmenity(result As List(Of Object), seen As HashSet(Of String), label As String)
        Dim name As String = If(label, "").Trim()

        If name.Length = 0 OrElse Not seen.Add(name) Then
            Return
        End If

        Dim feature As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        feature("@type") = "LocationFeatureSpecification"
        feature("name") = name
        feature("value") = True

        result.Add(feature)
    End Sub

    ''' <summary>
    ''' Время в том виде, в каком его ждут checkinTime/checkoutTime: "14:00". Всё, что на
    ''' время не похоже, отбрасывается — в этом поле лучше молчание, чем фраза.
    ''' </summary>
    Private Function JsonLdTime(value As String) As String
        Dim text As String = If(value, "").Trim()

        If text.Length = 0 Then
            Return ""
        End If

        Dim parsed As DateTime

        ' Виды записи — явным массивом строк: в вызове с фигурными скобками тип вывелся бы
        ' сам, а здесь нужен именно String(), и полагаться на вывод не стоит.
        Dim formats As String() = {"HH:mm", "H:mm", "HH:mm:ss"}

        If DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return parsed.ToString("HH:mm", CultureInfo.InvariantCulture)
        End If

        Return ""
    End Function

    Protected Function FormattedAddress() As String
        Dim raw As String = ""
        If ResolvedHotel IsNot Nothing Then
            raw = ResolvedHotel.Address
        End If
        If String.IsNullOrEmpty(raw) AndAlso ResolvedDetails IsNot Nothing Then
            raw = ResolvedDetails.Address
        End If
        If String.IsNullOrEmpty(raw) Then
            Return ""
        End If

        Dim countryName As String = ""
        If ResolvedDetails IsNot Nothing Then
            countryName = ResolvedDetails.CountryName
        End If

        Return HotelsFormat.FormatHotelAddress(raw, countryName)
    End Function

    ''' <summary>
    ''' Звёзды: bigdata, а при нуле — stars из hotels/hotel. Ноль в bigdata встречается и у
    ''' гостиниц, которым звёзды присвоены, — у записи просто не заполнено поле.
    ''' </summary>
    Protected Function EffectiveStars() As Integer
        Dim stars As Integer = 0
        If ResolvedHotel IsNot Nothing Then
            stars = ResolvedHotel.Stars
        End If
        If stars <= 0 AndAlso ResolvedDetails IsNot Nothing Then
            stars = ResolvedDetails.Stars
        End If

        ' В bigdata попадаются записи с мусорным stars, и строка из сотни символов
        ' растянула бы заголовок — поэтому пять максимум.
        Return Math.Max(0, Math.Min(5, stars))
    End Function

    Protected Function FormattedRating() As String
        Dim rating As Double? = Nothing
        If ResolvedHotel IsNot Nothing Then
            rating = ResolvedHotel.Rating
        End If
        If Not rating.HasValue AndAlso ResolvedDetails IsNot Nothing Then
            rating = ResolvedDetails.Rating
        End If
        If Not rating.HasValue Then
            Return ""
        End If

        ' Ноль — это не оценка «ноль», а её отсутствие: у гостиницы, которую ещё никто не
        ' оценил, и bigdata, и API отдают 0. Показанный «0,0» в зелёном кружке читается как
        ' самая плохая оценка на свете — и это прямая ложь о гостинице. Пусто — значит
        ' оценки нет, и ни кружка, ни строки в фактах не будет.
        If rating.Value <= 0 Then
            Return ""
        End If

        Return HotelsFormat.FormatRating(rating.Value)
    End Function

    ''' <summary>
    ''' "158 отзывов" — число из hotels/hotel, а при отсутствии из bigdata. Склонение
    ''' считает HotelsFormat.FormatReviewCount (тот же, что в разметке AggregateRating).
    ''' </summary>
    Protected Function ReviewCountText() As String
        Dim count As Integer = 0
        If ResolvedDetails IsNot Nothing Then
            count = ResolvedDetails.TotalReviewsCount
        End If
        If count <= 0 AndAlso ResolvedHotel IsNot Nothing AndAlso ResolvedHotel.TotalReviewCount.HasValue Then
            count = ResolvedHotel.TotalReviewCount.Value
        End If
        If count <= 0 Then
            Return ""
        End If
        Return HotelsFormat.FormatReviewCount(count)
    End Function

    ''' <summary>
    ''' "с 14:00", "с 14:00 до 18:00" — время заезда. Основной источник bigdata (там оно уже
    ''' строкой), запас — check_in из hotels/hotel, где from и until отдельными полями и
    ''' любое из них может быть null.
    ''' </summary>
    Protected Function CheckInText() As String
        If ResolvedHotel IsNot Nothing AndAlso Not String.IsNullOrEmpty(ResolvedHotel.CheckIn) Then
            Return ResolvedHotel.CheckIn
        End If
        If ResolvedDetails Is Nothing Then
            Return ""
        End If
        Return FormatTimeRange(ResolvedDetails.CheckInFrom, ResolvedDetails.CheckInUntil)
    End Function

    ''' <summary>
    ''' То же для выезда: bigdata, затем check_out из hotels/hotel (в примере ответа там
    ''' заполнено только until — "до 12:00").
    ''' </summary>
    Protected Function CheckOutText() As String
        If ResolvedHotel IsNot Nothing AndAlso Not String.IsNullOrEmpty(ResolvedHotel.CheckOut) Then
            Return ResolvedHotel.CheckOut
        End If
        If ResolvedDetails Is Nothing Then
            Return ""
        End If
        Return FormatTimeRange(ResolvedDetails.CheckOutFrom, ResolvedDetails.CheckOutUntil)
    End Function

    Private Function FormatTimeRange(fromTime As String, untilTime As String) As String
        Dim hasFrom As Boolean = Not String.IsNullOrEmpty(fromTime)
        Dim hasUntil As Boolean = Not String.IsNullOrEmpty(untilTime)

        If hasFrom AndAlso hasUntil Then
            Return "с " & fromTime & " до " & untilTime
        End If
        If hasFrom Then
            Return "с " & fromTime
        End If
        If hasUntil Then
            Return "до " & untilTime
        End If
        Return ""
    End Function

    Protected Function FormattedPrice() As String
        If ResolvedHotel Is Nothing OrElse Not ResolvedHotel.Price.HasValue Then
            Return ""
        End If
        Return HotelsFormat.FormatYandexPrice(ResolvedHotel.Price.Value, ResolvedHotel.Currency)
    End Function

    ''' <summary>
    ''' Адрес, по которому браузер догрузит блок свободных номеров (HotelRooms.ashx). "" —
    ''' догружать нечего.
    '''
    ''' Отдельным запросом, а не в отрисовке: ответ партнёра (hotels/hotel/offers) — это
    ''' HTTPS-вызов, а у страницы и без него два таких. Пока он шёл бы здесь, документ
    ''' отдавался бы заметно дольше. Тот же приём и по той же причине, что у живых
    ''' фотографий (GalleryPhotosUrl выше).
    '''
    ''' Саму разметку собирает HotelsApp.HotelRoomsBlock — и ключи партнёра остаются на
    ''' сервере: в браузер уходит только hotel_id.
    '''
    ''' Строчными буквами: правило Lowercase_urls в web.config отдаёт на адрес с заглавной
    ''' 301, и запрос ушёл бы по второму кругу.
    ''' </summary>
    Protected Function RoomsUrl() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        ' Даты и гостей передаём ручке явно, а не оставляем ей догадываться: страница уже
        ' их разобрала и показала в форме, и блок номеров обязан говорить о тех же сутках.
        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        values("hotel_id") = ResolvedHotelId
        values("checkin") = DefaultCheckInIso()
        values("checkout") = DefaultCheckOutIso()
        values("adults") = DefaultAdults().ToString(CultureInfo.InvariantCulture)

        ' Подпись — та же, что у адреса страницы (SearchUrlSignature.HotelPageParamNames), и
        ' здесь она нужна по той же причине: за каждым обращением к ручке стоит живой запрос
        ' к API Яндекса, и подбирать даты руками нельзя. Имена параметров поэтому совпадают
        ' с подписываемыми — hotel_id, а не id.
        Dim signature As String = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                             Function(name) values(name))

        Return "/hotelrooms.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
               "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
               "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
               "&adults=" & HttpUtility.UrlEncode(values("adults")) &
               "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
    End Function

    ''' <summary>
    ''' Адрес, по которому браузер догрузит отзывы гостей (HotelReviews.ashx). "" — догружать
    ''' нечего: нет гостиницы или нет токена партнёра.
    '''
    ''' Отдельным запросом, а не в отрисовке: ответ партнёра (hotels/hotel/reviews) — это
    ''' HTTPS-вызов, а у страницы и без него два. Та же причина, что у номеров (RoomsUrl) и
    ''' живых фотографий (GalleryPhotosUrl).
    '''
    ''' Адрес подписанный, подпись ставит HotelReviewsBlock.PageUrl — тем же ключом, которым
    ''' подписан адрес самой страницы: без неё ручка отвечает 403. Метка страницы пустая —
    ''' это первая порция, следующие догружает кнопка «Показать ещё» уже своим подписанным
    ''' адресом.
    ''' </summary>
    Protected Function ReviewsUrl() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        Return HotelReviewsBlock.PageUrl(ResolvedHotelId, "")
    End Function

    ''' <summary>
    ''' Адрес, по которому браузер догрузит полосу «Цены на соседние даты»
    ''' (HotelPrices.ashx). "" — догружать нечего.
    '''
    ''' Отдельным запросом, а не в отрисовке: на каждые сутки в полосе свой запрос к
    ''' партнёру, их до семи. Та же причина, что у номеров и отзывов, только острее.
    '''
    ''' Сутки передаём разобранные (те же, что в форме и в блоке номеров), а подпись ставит
    ''' HotelDatesStrip.PageUrl — тем же ключом и тем же набором параметров, что у ручки
    ''' номеров.
    ''' </summary>
    Protected Function DatesStripUrl() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        ResolveStay()

        Return HotelDatesStrip.PageUrl(ResolvedHotelId, StayCheckIn, StayCheckOut, StayAdults)
    End Function

    ''' <summary>
    ''' Адрес, по которому браузер догрузит блок «Жильё рядом» (HotelNearby.ashx). "" —
    ''' догружать нечего.
    '''
    ''' Отдельным запросом, а не в отрисовке: соседей ищет ещё один вызов к партнёру, а
    ''' документ и так ждёт двух. Та же причина, что у номеров, цен на соседние даты и
    ''' отзывов.
    ''' </summary>
    Protected Function NearbyUrl() As String
        If String.IsNullOrEmpty(ResolvedHotelId) OrElse String.IsNullOrEmpty(YandexOAuthToken()) Then
            Return ""
        End If

        ResolveStay()

        Return HotelNearbyBlock.PageUrl(ResolvedHotelId, StayCheckIn, StayCheckOut, StayAdults)
    End Function

    ''' <summary>
    ''' Показывать ли служебные ссылки для диагностики — по ?debug=1 в адресе страницы.
    '''
    ''' Зачем. Адреса ручек номеров и отзывов подписаны, и набрать их руками нельзя: любая
    ''' правка ломает подпись, а переписать её с экрана без ошибки трудно (в base64 соседствуют
    ''' I и l). Поэтому страница сама показывает готовые ссылки — щёлкнуть и прочитать ответ.
    '''
    ''' Тот же приём, что на выдаче /online (ShowYandexDebug в Search_yandex.aspx.vb).
    ''' Ничего секретного они не открывают: в адресах только hotel_id и сутки, а подпись
    ''' в них и так стоит в разметке страницы.
    ''' </summary>
    Protected Function ShowDebugLinks() As Boolean
        Return Q("debug") = "1"
    End Function

    ''' <summary>
    ''' Удобства из bigdata парами "ключ - подпись на русском" (HotelsDb.AmenityLabels — тот же
    ''' словарь, что у фильтра "Удобства" на лендинге). Ключ нужен для иконки
    ''' (HotelsFormat.AmenityIconClass), подпись — для текста. Ключи, которых в словаре нет,
    ''' пропускаем: показывать посетителю сырое "wi_fi" незачем.
    ''' </summary>
    Protected Function AmenityKeyLabelList() As List(Of KeyValuePair(Of String, String))
        Dim items As New List(Of KeyValuePair(Of String, String))()
        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Amenities Is Nothing Then
            Return items
        End If

        For Each key As String In ResolvedHotel.Amenities
            Dim label As String = Nothing
            If HotelsDb.AmenityLabels.TryGetValue(key, label) AndAlso Not String.IsNullOrEmpty(label) Then
                items.Add(New KeyValuePair(Of String, String)(key, label))
            End If
        Next
        Return items
    End Function

    ''' <summary>
    ''' Удобства из bigdata, которых НЕТ среди групп из ответа hotels/hotel.
    '''
    ''' Раньше два источника были взаимоисключающими: есть ответ API — показываем только его
    ''' группы, нет — только набор из bigdata. На практике это теряло часть удобств: группы
    ''' Яндекса подробнее по формулировкам, но у нас в boolean_features_json встречается то,
    ''' чего в них нет вовсе. Теперь группы показываются как были, а всё, чего в них не
    ''' нашлось, дописывается отдельным блоком — выдача только прирастает.
    '''
    ''' Сверка по подписи, а не по ключу: у API свои идентификаторы (YandexAmenity.Id), и
    ''' совпадают они с ключами bigdata далеко не всегда. Регистр и пробелы по краям
    ''' игнорируются.
    ''' </summary>
    Protected Function ExtraAmenityKeyLabelList() As List(Of KeyValuePair(Of String, String))
        Dim all As List(Of KeyValuePair(Of String, String)) = AmenityKeyLabelList()

        Dim known As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each group As YandexAmenityGroup In AmenityGroupsList()
            If group Is Nothing OrElse group.Amenities Is Nothing Then
                Continue For
            End If
            For Each amenity As YandexAmenity In group.Amenities
                If Not String.IsNullOrEmpty(amenity.Name) Then
                    known.Add(amenity.Name.Trim())
                End If
            Next
        Next

        If known.Count = 0 Then
            Return all
        End If

        Dim extra As New List(Of KeyValuePair(Of String, String))()
        For Each item As KeyValuePair(Of String, String) In all
            If Not known.Contains(item.Value.Trim()) Then
                extra.Add(item)
            End If
        Next
        Return extra
    End Function

    ''' <summary>
    ''' Галерея — та же разметка, что в карточках выдачи (HotelsFormat.RenderImageGallery).
    '''
    ''' Фото берутся отдельным запросом HotelsDb.GetHotelGalleryUrls, а не из
    ''' BigDataHotel.ImageUrls: FetchBigDataHotelsByIds заполняет только ImageUrl (первое
    ''' фото), список остаётся пустым, и галерея показала бы заглушку "Нет фото".
    ''' GetHotelGalleryUrls разбирает images_json по одному hotel_id и кэширует результат —
    ''' ровно то, что нужно странице с одной гостиницей.
    '''
    ''' isPriority = True: фото тут главное изображение страницы, придерживать его нечем.
    ''' deferFirstImage не передаём — ленивая загрузка нужна выдаче из двух десятков карточек,
    ''' а здесь карточка одна, и landing.js на этой странице не подключён.
    ''' </summary>
    Protected Function RenderGallery() As String
        If ResolvedHotel Is Nothing Then
            Return ""
        End If

        ' Сначала то, что уже лежит у гостиницы: там фото из hotels/search, если страница
        ' собрана из API (см. BuildHotelFromYandexDetails). У обычной страницы это пусто, и
        ' мозаика рисуется по bigdata — живые фотографии подменят её отдельным запросом
        ' (GalleryPhotosUrl → HotelPhotos.ashx).
        Dim urls As List(Of String) = Nothing
        If ResolvedHotel.ImageUrls IsNot Nothing AndAlso ResolvedHotel.ImageUrls.Count > 0 Then
            urls = ResolvedHotel.ImageUrls
        End If

        If urls Is Nothing OrElse urls.Count = 0 Then
            urls = HotelsDb.GetHotelGalleryUrls(ResolvedHotelId)
        End If

        If (urls Is Nothing OrElse urls.Count = 0) AndAlso Not String.IsNullOrEmpty(ResolvedHotel.ImageUrl) Then
            urls = New List(Of String) From {ResolvedHotel.ImageUrl}
        End If

        ' Мозаика страницы гостиницы, а не слайдер карточки выдачи: тут надо рассмотреть
        ' одну гостиницу целиком, см. HotelsFormat.RenderHotelPageGallery.
        Return HotelsFormat.RenderHotelPageGallery(urls, ResolvedHotel.Name)
    End Function

    ''' <summary>
    ''' Ссылка "Забронировать" — на Яндекс.Путешествия, с партнёрской меткой и датами
    ''' (HotelsFormat.EnrichBigDataHotelUrl, тот же приём, что в карточках выдачи). Своей
    ''' брони у сайта нет, поэтому это внешняя ссылка, и открывается она в новой вкладке.
    ''' </summary>
    ''' <summary>
    ''' Заезд, выезд и гости страницы — те, с которыми на неё пришли, а если их в адресе нет
    ''' или они не прошли проверку — запомненные в cookie, а на худой конец сегодня, завтра
    ''' и двое. Весь порядок и вся проверка — в HotelRoomsBlock.ResolveRequestStay.
    '''
    ''' Откуда они берутся в адресе: с живого поиска. Карточка в городах из
    ''' HotelsDb.UsesOwnHotelPage ведёт сюда и несёт с собой даты и гостей того поиска (см.
    ''' HotelCardLink в Search_yandex.aspx.vb) — человек искал на свои сутки, и номера с
    ''' ценами он должен увидеть на них же, а не на сегодня.
    ''' </summary>
    Private StayResolved As Boolean = False
    Private StayCheckIn As Date
    Private StayCheckOut As Date
    Private StayAdults As Integer

    ''' <summary>True — сутки взяты из адреса и приняты проверкой. По нему страница решает
    ''' две вещи: запоминать ли их в cookie (RememberStay) и верить ли адресу вообще
    ''' (StayQueryAccepted выше).</summary>
    Private StayFromQuery As Boolean = False

    ''' <summary>
    ''' Сутки и гости страницы. Разбор общий — HotelRoomsBlock.ResolveRequestStay: адрес,
    ''' потом cookie, потом сегодня-завтра. Там же он живёт и для ключа серверного кэша,
    ''' чтобы страница и её копия в кэше не разошлись в сутках.
    '''
    ''' Считается один раз за заход: спрашивают пятеро — форма, адрес ручки номеров, ссылка
    ''' брони, карточка из поиска и ключ кэша.
    ''' </summary>
    Private Sub ResolveStay()
        If StayResolved Then
            Return
        End If
        StayResolved = True

        HotelRoomsBlock.ResolveRequestStay(Request, StayCheckIn, StayCheckOut, StayAdults, StayFromQuery)

        If StayFromQuery Then
            RememberStay()
        End If
    End Sub

    ''' <summary>
    ''' Запомнить сутки на время сессии — «сессионная память дат», как просил владелец.
    '''
    ''' Зачем. Человек выбрал даты один раз — на живом поиске или в форме этой страницы — и
    ''' дальше ходит по гостиницам. Без памяти каждая следующая страница открывалась бы на
    ''' сегодня-завтра, и даты пришлось бы выбирать заново на каждой.
    '''
    ''' Пишется только когда сутки пришли В АДРЕСЕ: это осознанный выбор человека, сделанный
    ''' на другой странице. Сутки по умолчанию не запоминаем — завтра они протухнут сами, а
    ''' в cookie остались бы вчерашним числом.
    '''
    ''' Живёт до закрытия браузера: срок жизни не задаём вовсе. Так и просили — привязать к
    ''' сессии, а не запоминать навсегда: через неделю прошлые даты были бы не памятью, а
    ''' помехой (и к тому же прошедшими — разбор их всё равно отвергнет).
    '''
    ''' Имя cookie и её формат лежат в HotelRoomsBlock (StayCookieName): читают её и
    ''' страница, и ключ серверного кэша, и браузер, а второе объявление того же имени рано
    ''' или поздно разошлось бы с первым.
    '''
    ''' Дальше, пока человек не ушёл с сайта, их же будет писать и форма «Даты и гости» —
    ''' уже из браузера (hotel-booking.js): выбор в ней до сервера не доходит, форма уводит
    ''' к партнёру.
    ''' </summary>
    Private Sub RememberStay()
        Dim cookie As New HttpCookie(HotelRoomsBlock.StayCookieName,
                                     StayCheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & "." &
                                     StayCheckOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & "." &
                                     StayAdults.ToString(CultureInfo.InvariantCulture))

        cookie.Path = "/"

        ' Ни Expires, ни Secure. Без Expires это cookie сессии — ровно то, что просили. Без
        ' Secure, потому что тестовая копия сайта живёт на http://localhost:81 и cookie с
        ' ним там просто не сохранилась бы (та же причина, что у отметки входа в
        ' Accounts.vb). Секрета в датах нет.
        Response.Cookies.Add(cookie)
    End Sub

    ''' <summary>Заезд в формате yyyy-MM-dd: его ждёт и input type="date", и параметры
    ''' checkinDate/checkoutDate у партнёра.</summary>
    Protected Function DefaultCheckInIso() As String
        ResolveStay()
        Return StayCheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    Protected Function DefaultCheckOutIso() As String
        ResolveStay()
        Return StayCheckOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Гостей на странице — столько же, сколько уйдёт в запрос номеров.</summary>
    Protected Function DefaultAdults() As Integer
        ResolveStay()
        Return StayAdults
    End Function

    ''' <summary>Подпись в поле «Гости»: «2 взрослых». Склонение то же, что в блоке номеров
    ''' (HotelRoomsBlock), — слово одно, и расходиться подписям на одной странице незачем.
    ''' Детей форма не несёт: с живого поиска они не передаются (см. HotelCardLink там),
    ''' а на этой странице их выбирает сам человек, и скрипт перепишет подпись сам.</summary>
    Protected Function GuestsLabel() As String
        Dim adults As Integer = DefaultAdults()

        Dim lastTwo As Integer = adults Mod 100
        If adults Mod 10 = 1 AndAlso (lastTwo < 11 OrElse lastTwo > 14) Then
            Return adults & " взрослый"
        End If

        Return adults & " взрослых"
    End Function

    ''' <summary>
    ''' Координаты для карты в блоке "Где находится". "" — координат нет, и блок не выводится:
    ''' карта без метки хуже отсутствующей.
    ''' </summary>
    ''' <summary>
    ''' Значок посетителя в шапке — через подстановку после кэша.
    '''
    ''' Эта страница лежит в серверном кэше целиком (см. ApplyOutputCaching), и значок,
    ''' выведенный обычным способом, застрял бы в нём вместе с разметкой: следующие
    ''' посетители увидели бы букву чужой почты. Поэтому
    ''' Response.WriteSubstitution: в кэш ложится место под значок, а собирается он заново
    ''' на каждый запрос (HotelsApp.Accounts.HeaderAvatarForCache).
    '''
    ''' Try — чтобы страница не падала из-за значка: его не будет, страница останется.
    ''' </summary>
    Protected Sub WriteHeaderUser()
        Try
            Response.WriteSubstitution(AddressOf HotelsApp.Accounts.HeaderAvatarForCache)
        Catch ex As Exception
            ' Значка не будет. В кабинет по-прежнему ведёт ссылка в подвале.
        End Try
    End Sub

    Protected Function MapLat() As String
        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Latitude = 0 Then
            Return ""
        End If
        Return ResolvedHotel.Latitude.ToString("0.######", CultureInfo.InvariantCulture)
    End Function

    Protected Function MapLng() As String
        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Longitude = 0 Then
            Return ""
        End If
        Return ResolvedHotel.Longitude.ToString("0.######", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Настройки карты во весь экран (window.temp) — те же, что у страницы живого поиска,
    ''' и читает их тот же скрипт (map-fullscreen-claude.js).
    '''
    ''' Зачем они здесь. По клику на карточку карты в блоке «Где находится» открывается не
    ''' своя модалка с одной меткой, а полноэкранная карта сайта: со списком гостиниц
    ''' сбоку, фильтрами, ценами на метках и догрузкой соседей при перемещении. Владелец
    ''' просил «такую же карту, как в /online», — а чтобы она была той же, ей нужно то же,
    ''' что знает о себе страница поиска.
    '''
    ''' dataSource = "yandex": соседние гостиницы карта догружает живым поиском на ТЕ ЖЕ
    ''' сутки, что выбраны на странице (MapMove.ashx, ветка по умолчанию). Геоидентификатор
    ''' страница не резолвит — его ручка добьёт по названию города и запомнит на час
    ''' (ResolveGeoIdCached); нет города — меток соседей просто не будет, а сама гостиница
    ''' на карте останется.
    '''
    ''' latitude/longitude пусты намеренно. На лендинге и в поиске это точка, вокруг которой
    ''' собрана выдача: карта ставит на неё красную метку и чертит от гостиницы пеший
    ''' маршрут. Здесь такой точки нет — выдача и есть эта гостиница, и маршрут из неё в
    ''' неё же рисовать незачем. Скрипт оба куска пропускает, когда координат нет
    ''' (addLocationLandmark, addWalkingRoute).
    ''' </summary>
    Protected Function MapTempJson() As String
        Dim cityName As String = ""
        If ResolvedCityPoint IsNot Nothing Then
            cityName = ResolvedCityPoint.CityName
        End If
        If String.IsNullOrEmpty(cityName) AndAlso ResolvedDetails IsNot Nothing Then
            cityName = ResolvedDetails.SettlementName
        End If
        If String.IsNullOrEmpty(cityName) AndAlso ResolvedHotel IsNot Nothing Then
            cityName = ResolvedHotel.City
        End If

        ResolveStay()

        Return "{" &
            """latitude"":""""," &
            """longitude"":""""," &
            """location"":""""," &
            """partner"":" & HotelsFormat.JsString("yandex") & "," &
            """dataSource"":" & HotelsFormat.JsString("yandex") & "," &
            """countryCode"":""""," &
            """currency"":""""," &
            """geoId"":0," &
            """ownHotelPage"":" & If(HotelsDb.UsesOwnHotelPage(ResolvedCityId), "true", "false") & "," &
            """cityName"":" & HotelsFormat.JsString(cityName) & "," &
            """checkIn"":" & HotelsFormat.JsString(DefaultCheckInIso()) & "," &
            """checkOut"":" & HotelsFormat.JsString(DefaultCheckOutIso()) & "," &
            """adults"":" & StayAdults.ToString(CultureInfo.InvariantCulture) & "," &
            """accommTypeOptions"":" & HotelsFormat.AccommTypeOptionsJson() & "," &
            """flagOptions"":" & HotelsFormat.YandexFlagOptionsJson() &
            "}"
    End Function

    ''' <summary>
    ''' Сама гостиница для полноэкранной карты — то же, что скрипт собирает с карточки
    ''' выдачи (getAllHotels в map-fullscreen-claude.js), только карточки тут нет, и поля
    ''' отдаёт сервер.
    '''
    ''' Ссылка — на эту же страницу: в городах из HotelsDb.UsesOwnHotelPage туда же ведут и
    ''' соседние метки, и расходиться они не должны.
    '''
    ''' Цена здесь та же, что в шапке, — из bigdata и за ночь. Она запасная: если блок
    ''' номеров уже приехал, браузер подменит её самым дешёвым предложением на выбранные
    ''' сутки (см. hotelForBigMap в hotel-booking.js) — у сервера этого числа нет.
    '''
    ''' Пусто ("") — координат нет, карту открывать не из чего.
    ''' </summary>
    Protected Function MapHotelJson() As String
        If ResolvedHotel Is Nothing OrElse String.IsNullOrEmpty(MapLat()) OrElse String.IsNullOrEmpty(MapLng()) Then
            Return ""
        End If

        ' Фотографии для галереи в балуне. Те же, что в мозаике страницы; живые фотографии
        ' подменяют её уже в браузере (HotelPhotos.ashx), и сюда они не попадают — для
        ' балуна хватает и этих, а ждать ради него второй ответ партнёра незачем.
        ' Десять — столько же, сколько скрипт берёт с карточки выдачи
        ' (BALLOON_GALLERY_MAX): больше в галерее балуна всё равно не листают.
        Dim images As New List(Of String)()
        If ResolvedHotel.ImageUrls IsNot Nothing Then
            For Each url As String In ResolvedHotel.ImageUrls
                If String.IsNullOrEmpty(url) Then
                    Continue For
                End If
                images.Add(HotelsFormat.JsString(url))
                If images.Count >= 10 Then
                    Exit For
                End If
            Next
        End If

        Dim firstImage As String = ""
        If ResolvedHotel.ImageUrls IsNot Nothing AndAlso ResolvedHotel.ImageUrls.Count > 0 Then
            firstImage = ResolvedHotel.ImageUrls(0)
        End If

        Return "{" &
            """coords"":[" & MapLat() & "," & MapLng() & "]," &
            """name"":" & HotelsFormat.JsString(ResolvedHotel.Name) & "," &
            """price"":" & HotelsFormat.JsString(FormattedPrice()) & "," &
            """url"":" & HotelsFormat.JsString(CanonicalPath()) & "," &
            """img"":" & HotelsFormat.JsString(firstImage) & "," &
            """images"":[" & String.Join(",", images.ToArray()) & "]," &
            """galleryId"":" & HotelsFormat.JsString(ResolvedHotelId) & "," &
            """type"":" & HotelsFormat.JsString(ResolvedHotel.TypeHotel) & "," &
            """dest"":" & HotelsFormat.JsString(FormattedAddress()) & "," &
            """rating"":" & HotelsFormat.JsString(FormattedRating()) & "," &
            """stars"":" & HotelsFormat.JsString(New String("★"c, EffectiveStars())) &
            "}"
    End Function

    ''' <summary>
    ''' Несколько удобств для шапки — те, у которых есть иконка. Без иконки строка в шапке
    ''' выглядит оборванной, а подходящая картинка есть примерно у трети ключей (см.
    ''' HotelsFormat.AmenityIconClass), так что выбор всё равно найдётся почти всегда.
    '''
    ''' Источник тот же, что у полного списка ниже на странице: сначала группы из ответа
    ''' hotels/hotel, следом то из bigdata, чего в них не нашлось. Порядок сохраняется —
    ''' первыми идут те, что партнёр считает заметными.
    ''' </summary>
    Protected Function HeadAmenities(maxItems As Integer) As List(Of KeyValuePair(Of String, String))
        Dim picked As New List(Of KeyValuePair(Of String, String))()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For Each group As YandexAmenityGroup In AmenityGroupsList()
            If group Is Nothing OrElse group.Amenities Is Nothing Then
                Continue For
            End If
            For Each amenity As YandexAmenity In group.Amenities
                If picked.Count >= maxItems Then
                    Return picked
                End If
                If String.IsNullOrEmpty(amenity.Name) OrElse seen.Contains(amenity.Name.Trim()) Then
                    Continue For
                End If
                If String.IsNullOrEmpty(HotelsFormat.AmenityIconClass(amenity.Id)) Then
                    Continue For
                End If
                seen.Add(amenity.Name.Trim())
                picked.Add(New KeyValuePair(Of String, String)(amenity.Id, amenity.Name))
            Next
        Next

        For Each item As KeyValuePair(Of String, String) In AmenityKeyLabelList()
            If picked.Count >= maxItems Then
                Return picked
            End If
            If seen.Contains(item.Value.Trim()) Then
                Continue For
            End If
            If String.IsNullOrEmpty(HotelsFormat.AmenityIconClass(item.Key)) Then
                Continue For
            End If
            seen.Add(item.Value.Trim())
            picked.Add(item)
        Next

        Return picked
    End Function

    ''' <summary>
    ''' Подпись кнопки брони в шапке: "Выбрать от 1 500 ₽", а без цены просто "Выбрать".
    '''
    ''' Своё "от" не дописываем: HotelsFormat.FormatYandexPrice уже возвращает строку с ним
    ''' ("от 1 500 ₽") — пометка, что это ориентир, а не гарантированная цена. Приписанное
    ''' сверху давало "Выбрать от от 1 250 ₽".
    ''' </summary>
    ''' <summary>
    ''' Подпись верхней кнопки. Просто «Выбрать» — цену дописывает скрипт, когда приедет
    ''' блок номеров (см. hotel-booking.js).
    '''
    ''' Почему не сервером. Цена у сервера есть только из bigdata — это слепок фида, он
    ''' НЕ привязан к суткам, выбранным на странице. Кнопка с такой ценой обещала бы одно,
    ''' а номера под ней и полоса соседних дат показывали бы другое, и права была бы не
    ''' кнопка. Считать живую цену в отрисовке нельзя: это ещё один вызов к партнёру, а
    ''' документ и так ждёт двух.
    '''
    ''' Поэтому цену ставит тот, кто её уже знает: блок номеров приходит отдельным запросом
    ''' на ТЕ ЖЕ сутки и несёт самое дешёвое предложение (data-cheapest у списка). Пока он
    ''' не приехал — кнопка просто «Выбрать», и это честно. Номеров на эти сутки нет —
    ''' кнопка такой и остаётся.
    ''' </summary>
    Protected Function HeadBookingLabel() As String
        Return "Выбрать"
    End Function

    ''' <summary>
    ''' Ссылка к партнёру — с ВЫБРАННЫМИ на странице сутками и числом гостей.
    '''
    ''' Это важнее, чем кажется. Раньше сюда уходили сегодня-завтра на двоих — их
    ''' проставляет EnrichBigDataHotelUrl, и на лендинге иначе нельзя (там поиск не по
    ''' датам). Но здесь сутки выбраны: по ним посчитаны и цены номеров, и полоса соседних
    ''' дат. Человек, нажавший «Выбрать» после всего этого, попадал к партнёру на другие
    ''' сутки — с другими ценами и другим наличием.
    '''
    ''' Поэтому поверх собранной ссылки всегда идёт HotelsFormat.WithYandexStay: он
    ''' переписывает checkinDate, checkoutDate и adults, не трогая остального — ни
    ''' партнёрской метки, ни erid в ссылке живого поиска.
    ''' </summary>
    Protected Function BookingUrl() As String
        If ResolvedHotel Is Nothing OrElse String.IsNullOrEmpty(ResolvedHotel.HotelUrl) Then
            Return ""
        End If

        ResolveStay()

        ' ResolvedHotelUrlReady — ссылка уже собрана Яндексом целиком (LandingUrl живого
        ' поиска, с меткой внутри), дописывать к ней параметры не надо. Иначе собираем сами.
        Dim url As String = ResolvedHotel.HotelUrl
        If Not ResolvedHotelUrlReady Then
            url = HotelsFormat.EnrichBigDataHotelUrl(url, "")
        End If

        Return HotelsFormat.WithYandexStay(url, StayCheckIn, StayCheckOut, StayAdults)
    End Function


    ''' <summary>
    ''' Город гостиницы для хлебных крошек: city_id по колонке locality_ru
    ''' (HotelsDb.GetCityIdForBigDataHotel), затем справочная запись города со страной и
    ''' регионом тем же GetCityCenter, которым их берёт городской лендинг.
    '''
    ''' Молча пропускаем неуспех: крошки — не то, ради чего страница существует, и падать
    ''' из-за них она не должна (GetCityCenter бросает исключение, если в web.config нет
    ''' строки подключения). Без города цепочка просто короче.
    ''' </summary>
    Private Sub LoadCityForBreadcrumbs()
        If ResolvedHotel Is Nothing Then
            Return
        End If

        Try
            Dim cityId As Integer = HotelsDb.GetCityIdForBigDataHotel(ResolvedHotelId)

            If cityId <= 0 Then
                cityId = NearestCityIdForBreadcrumbs()
            End If

            If cityId <= 0 Then
                Return
            End If

            ResolvedCityId = cityId
            ResolvedCityPoint = HotelsDb.GetCityCenter(cityId)
        Catch
            ResolvedCityId = 0
            ResolvedCityPoint = Nothing
        End Try
    End Sub
    ''' <summary>
    ''' Запасной способ определить город для крошек — по координатам самой гостиницы
    ''' (HotelsDb.GetNearestCitiesWithHotels, тот же список, которым лендинг предлагает города
    ''' рядом, когда в радиусе ничего не нашлось). Нужен, когда записи в bigdata нет вовсе
    ''' (страница собрана из API, см. BuildHotelFromYandexDetails) или когда у записи пуста
    ''' колонка locality_ru, по которой работает основной способ.
    '''
    ''' Берём ближайший населённый пункт и только если он не дальше 30 км: это подсказка по
    ''' координатам, а не запись в справочнике, и увести человека из крошек в город за сотню
    ''' километров хуже, чем обойтись без города. Список строится от гостиниц России
    ''' (country_code), поэтому для зарубежной гостиницы он пуст — и крошки остаются
    ''' короткими.
    ''' </summary>
    Private Function NearestCityIdForBreadcrumbs() As Integer
        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Latitude = 0 OrElse ResolvedHotel.Longitude = 0 Then
            Return 0
        End If

        Dim nearby = HotelsDb.GetNearestCitiesWithHotels(
            ResolvedHotel.Latitude, ResolvedHotel.Longitude, ResolvedHotel.CountryCode, 1)

        If nearby Is Nothing OrElse nearby.Count = 0 Then
            Return 0
        End If
        If nearby(0).DistanceKm > BreadcrumbsNearbyCityMaxKm Then
            Return 0
        End If

        Return nearby(0).CityId
    End Function

    Private Const BreadcrumbsNearbyCityMaxKm As Double = 30

    ''' <summary>
    ''' Хлебные крошки: Главная → Каталог стран → Страна → Регион → Город → Гостиница — та же
    ''' цепочка и те же адреса ссылок, что у городского лендинга (см. RenderBreadcrumbs в
    ''' Landing.aspx.vb): /catalog/{country2}/{country_id}, .../part/{слаг}/{part_id},
    ''' /{city2}/{city_id}.
    '''
    ''' Город берётся не из адреса строкой, а через HotelsDb.GetCityIdForBigDataHotel (колонка
    ''' locality_ru + справочник городов) — см. ResolvedCityPoint. Не нашёлся город, страна или
    ''' регион — соответствующие уровни просто не выводятся, и в пределе остаётся прежняя
    ''' короткая цепочка Главная → Название гостиницы. Последний пункт без ссылки: мы на нём.
    ''' </summary>
    Protected Function RenderBreadcrumbs() As String
        If ResolvedHotel Is Nothing Then
            Return ""
        End If

        Dim items As New List(Of HotelsFormat.BreadcrumbItem)
        items.Add(New HotelsFormat.BreadcrumbItem("Главная", "/"))

        Dim cityPoint As GeoPoint = ResolvedCityPoint
        If cityPoint IsNot Nothing AndAlso cityPoint.CityId > 0 AndAlso Not String.IsNullOrEmpty(cityPoint.CityUrlSlug) Then
            If cityPoint.CountryId > 0 AndAlso Not String.IsNullOrEmpty(cityPoint.CountryName) Then
                Dim countryPath As String =
                    "/catalog/" & HotelsFormat.UrlSlug(cityPoint.CountryUrlSlug) & "/" & cityPoint.CountryId
                items.Add(New HotelsFormat.BreadcrumbItem("Каталог стран", "/catalog"))
                items.Add(New HotelsFormat.BreadcrumbItem(cityPoint.CountryName, countryPath))

                If cityPoint.PartId > 0 AndAlso Not String.IsNullOrEmpty(cityPoint.PartName) Then
                    Dim partPath As String = countryPath & "/part/" &
                        HttpUtility.UrlPathEncode(HotelsFormat.Slugify(cityPoint.PartName)) & "/" & cityPoint.PartId
                    items.Add(New HotelsFormat.BreadcrumbItem(cityPoint.PartName, partPath))
                End If
            End If

            Dim cityPath As String = "/" & HotelsFormat.UrlSlug(cityPoint.CityUrlSlug) & "/" & cityPoint.CityId
            items.Add(New HotelsFormat.BreadcrumbItem(cityPoint.CityName, cityPath))
        End If

        items.Add(New HotelsFormat.BreadcrumbItem(ResolvedHotel.Name, ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ''' <summary>
    ''' ratings.teaser — готовая фраза Яндекса вида "100% гостей понравилось питание".
    ''' Отдаём как есть: своей её не пересобираем, чтобы не расходиться с источником оценки.
    ''' </summary>
    Protected Function RatingTeaser() As String
        If ResolvedDetails Is Nothing Then
            Return ""
        End If
        Return ResolvedDetails.RatingTeaser
    End Function

    ''' <summary>
    ''' Оценки по отдельным сторонам (ratings.feature_ratings): "Питание — 100%".
    ''' В bigdata таких оценок нет вовсе, так что блок появляется только с ответом API.
    ''' </summary>
    Protected Function FeatureRatingsList() As List(Of YandexFeatureRating)
        If ResolvedDetails Is Nothing Then
            Return New List(Of YandexFeatureRating)()
        End If
        Return ResolvedDetails.FeatureRatings
    End Function

    ''' <summary>
    ''' Что рядом (location_features): метро, остановки и фразы без координат вроде
    ''' "1,8 км до центра". Порядок ответа не меняем — API отдаёт от ближайшего.
    ''' </summary>
    Protected Function LocationFeaturesList() As List(Of YandexLocationFeature)
        If ResolvedDetails Is Nothing Then
            Return New List(Of YandexLocationFeature)()
        End If
        Return ResolvedDetails.LocationFeatures
    End Function

    ''' <summary>
    ''' Расстояние словами: до километра в метрах ("192 м"), дальше в километрах с одним
    ''' знаком ("1,2 км"). У type = OTHER расстояния в ответе нет — тогда пустая строка,
    ''' и в разметке остаётся только название.
    ''' </summary>
    Protected Function FormatDistance(meters As Integer?) As String
        If Not meters.HasValue OrElse meters.Value <= 0 Then
            Return ""
        End If
        If meters.Value < 1000 Then
            Return meters.Value.ToString(CultureInfo.InvariantCulture) & " м"
        End If

        Dim km As Double = meters.Value / 1000.0
        Return km.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) & " км"
    End Function

    ''' <summary>
    ''' Радиус блоков «Кафе и рестораны рядом» и «Заводы и предприятия рядом» — пять
    ''' километров, как просил владелец. Пешком это уже далеко, но в небольшом городе
    ''' двух-трёх кварталов не хватит: в справочниках записей меньше, чем кажется, и при
    ''' километре списки выходили бы пустыми у большинства гостиниц.
    ''' </summary>
    Private Const NearbyPlacesRadiusKm As Double = 5.0

    ''' <summary>Сколько мест показываем в каждом блоке — владелец просил три-пять. Берём
    ''' пять, а меньше выходит само, когда в радиусе их меньше.</summary>
    Private Const NearbyPlacesMaxCount As Integer = 5

    ''' <summary>
    ''' Одна строка готового списка: название, адрес лендинга и расстояние словами. Запрос
    ''' к базе отдаёт сырые поля (HotelsDb.NearbyPlace), а разметке нужно ровно это, и
    ''' одинаково для обоих блоков.
    ''' </summary>
    Public Class NearbyPlaceLink
        Public Property Name As String
        Public Property Href As String
        Public Property Distance As String
    End Class

    ''' <summary>Считается один раз за запрос: списки спрашивают и меню разделов
    ''' (PageNavItems), и сама разметка, и служебный отчёт.</summary>
    Private _nearbyRestaurants As List(Of NearbyPlaceLink) = Nothing
    Private _nearbyFactories As List(Of NearbyPlaceLink) = Nothing
    Private _nearbyMetro As List(Of NearbyPlaceLink) = Nothing

    ''' <summary>
    ''' Кафе и рестораны в пяти километрах от гостиницы. Каждое ведёт на свой лендинг
    ''' /{city2}/{city_id}/restaurants/hotels-near-restaurant/{id}.
    '''
    ''' Зачем блок. Человеку это ответ на вопрос «а где тут поесть», а страницам раздела
    ''' ресторанов — входящие ссылки: до сих пор на лендинг заведения вела только его
    ''' карточка в каталоге города. Обратная ссылка, с лендинга ресторана на страницы
    ''' гостиниц, уже есть (см. HotelsDb.OwnHotelPageOnPlaceLandingsOn).
    ''' </summary>
    Protected Function NearbyRestaurantsList() As List(Of NearbyPlaceLink)
        If _nearbyRestaurants Is Nothing Then
            _nearbyRestaurants = BuildNearbyPlaceLinks("restaurant", "restaurants",
                                                       "hotels-near-restaurant", NearbyPlacesRadiusKm)
        End If

        Return _nearbyRestaurants
    End Function

    ''' <summary>
    ''' Заводы и предприятия в тех же пяти километрах, ссылки на
    ''' /{city2}/{city_id}/factories/hotels-near-factory/{id}.
    '''
    ''' Тот же смысл, что у ресторанов, только читатель другой: рядом с заводом
    ''' останавливаются в командировке, и «что это за предприятие по соседству» —
    ''' осмысленный вопрос на странице гостиницы.
    ''' </summary>
    Protected Function NearbyFactoriesList() As List(Of NearbyPlaceLink)
        If _nearbyFactories Is Nothing Then
            _nearbyFactories = BuildNearbyPlaceLinks("factories", "factories",
                                                     "hotels-near-factory", NearbyPlacesRadiusKm)
        End If

        Return _nearbyFactories
    End Function

    ''' <summary>
    ''' Радиус блока «Метро рядом» — полтора километра, а не пять, как у остальных. Метро в
    ''' пяти километрах от гостиницы — это не «рядом», от него не дойти пешком, и такая
    ''' подсказка только путала бы. Подборку станций «в шаговой доступности» делает сам
    ''' радиус, а не отбор по числу.
    ''' </summary>
    Private Const NearbyMetroRadiusKm As Double = 1.5

    ''' <summary>
    ''' Станции метро вокруг гостиницы — ссылки на лендинги
    ''' /{city2}/{city_id}/metro/{слаг}/{metro_id}.
    '''
    ''' Отличие от списка «Рядом с гостиницей» выше: там станции приходят от Яндекса и
    ''' ссылками не являются вовсе (у нас нет надёжного способа сопоставить их название с
    ''' записью в своём справочнике). Здесь станции берутся из нашей таблицы metro по
    ''' координатам, поэтому у каждой есть своя страница, на которую можно вести.
    ''' </summary>
    Protected Function NearbyMetroList() As List(Of NearbyPlaceLink)
        If _nearbyMetro Is Nothing Then
            _nearbyMetro = BuildNearbyPlaceLinks("metro", "metro", "", NearbyMetroRadiusKm)
        End If

        Return _nearbyMetro
    End Function

    ''' <summary>
    ''' Готовый список ссылок на лендинги мест вокруг гостиницы. placeTable — справочник
    ''' (см. HotelsDb.GetNearbyPlaces), urlSegment и urlSlug — две неизменные части адреса
    ''' лендинга этого раздела.
    '''
    ''' Адрес собран ровно так же, как в каталоге города (RestaurantHref в
    ''' Restaurants.aspx.vb, FactoryHref в Factories.aspx.vb): своей колонки-слага у этих
    ''' таблиц нет, в адресе всегда одно и то же слово, и правило web.config ждёт именно
    ''' его.
    '''
    ''' Записи, от которых некуда вести (нет города или номера), выбрасываются здесь, а не
    ''' в разметке: по длине списка решается и пункт меню (PageNavItems), и то, будет ли
    ''' раздел вообще. Пункт, ведущий в пустоту, — ровно то, чего там быть не должно.
    '''
    ''' Координат у гостиницы нет — список пуст и блока не будет: искать вокруг нечего.
    ''' </summary>
    Private Function BuildNearbyPlaceLinks(placeTable As String, urlSegment As String,
                                           urlSlug As String, radiusKm As Double) As List(Of NearbyPlaceLink)
        Dim links As New List(Of NearbyPlaceLink)()

        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Latitude = 0 OrElse ResolvedHotel.Longitude = 0 Then
            Return links
        End If

        For Each item As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces(
            placeTable, ResolvedHotel.Latitude, ResolvedHotel.Longitude,
            radiusKm, NearbyPlacesMaxCount)

            If item Is Nothing OrElse item.PlaceId <= 0 OrElse item.CityId <= 0 OrElse
               String.IsNullOrEmpty(item.PlaceName) OrElse String.IsNullOrEmpty(item.CityUrlSlug) Then
                Continue For
            End If

            ' Слаг у станции метро свой на каждую запись (metro.metro2), у ресторанов и
            ' заводов — один на весь раздел. Берём свой, если он есть: так адрес совпадёт с
            ' каноническим и страница не станет исправлять его 301-м редиректом.
            Dim slug As String = urlSlug
            If Not String.IsNullOrEmpty(item.PlaceSlug) Then
                slug = HttpUtility.UrlPathEncode(item.PlaceSlug)
            ElseIf slug.Length = 0 Then
                ' У справочника слаг свой, но у этой записи он пуст — собираем из названия,
                ' как это делает сам лендинг (см. CanonicalPath в Landing.aspx.vb). Не вышло
                ' и так — записи в списке не будет: адрес без слага ведёт в никуда.
                slug = HttpUtility.UrlPathEncode(HotelsFormat.Slugify(item.PlaceName))
            End If

            If slug.Length = 0 Then
                Continue For
            End If

            links.Add(New NearbyPlaceLink With {
                .Name = item.PlaceName,
                .Href = "/" & HotelsFormat.UrlSlug(item.CityUrlSlug) & "/" &
                        item.CityId.ToString(CultureInfo.InvariantCulture) & "/" &
                        urlSegment & "/" & slug & "/" &
                        item.PlaceId.ToString(CultureInfo.InvariantCulture),
                .Distance = NearbyPlaceDistance(item.DistanceKm)
            })
        Next

        Return links
    End Function

    ''' <summary>
    ''' Расстояние до места словами. Считает его база (STDistance), а показываем тем же
    ''' FormatDistance, что и расстояния Яндекса в блоке «Рядом с гостиницей», — чтобы на
    ''' одной странице метры и километры выглядели одинаково.
    ''' </summary>
    Private Function NearbyPlaceDistance(distanceKm As Double) As String
        If distanceKm <= 0 Then
            Return ""
        End If

        Return FormatDistance(CInt(Math.Round(distanceKm * 1000.0)))
    End Function

    ''' <summary>
    ''' Отчёт по блокам «что рядом» для служебного режима (?debug=1): где обрывается
    ''' цепочка, если блоков на странице нет. Пустая строка — координат гостиницы нет, и
    ''' спрашивать нечего.
    '''
    ''' Зачем он тут. Блоки собираются запросами к чужим справочникам, у которых даже тип
    ''' колонок с координатами не объявлен (см. HotelsDb.CoordinateFloatSql). Пустой блок
    ''' без отчёта означает «что-то не сошлось» и проверяется только догадками — а так
    ''' видно, сколько записей отсеял каждый шаг.
    ''' </summary>
    Protected Function NearbyPlacesDebugLine() As String
        If ResolvedHotel Is Nothing OrElse ResolvedHotel.Latitude = 0 OrElse ResolvedHotel.Longitude = 0 Then
            Return ""
        End If

        Dim parsedStreet As HotelsFormat.AddressStreetPart = HotelsFormat.StreetCoreFromAddress(FormattedAddress())
        Dim streetReport As String = "улица из адреса: не разобрана"

        If parsedStreet IsNot Nothing Then
            streetReport = "улица из адреса: «" & parsedStreet.Core & "» (тип " & parsedStreet.TypeStem & ")"

            If HotelStreetLink() IsNot Nothing Then
                streetReport &= ", ссылка на " & HotelStreetHref()
            Else
                streetReport &= ", в справочнике города не нашлась"
            End If
        End If

        Return streetReport & ". " &
               "Рядом найдено (из " & NearbyPlacesMaxCount & " возможных): кафе и рестораны " &
               NearbyRestaurantsList().Count & ", заводы " & NearbyFactoriesList().Count &
               ", метро " & NearbyMetroList().Count & ". " &
               HotelsDb.DiagnoseNearbyPlaces("restaurant", ResolvedHotel.Latitude,
                                             ResolvedHotel.Longitude, NearbyPlacesRadiusKm) &
               " // " &
               HotelsDb.DiagnoseNearbyPlaces("factories", ResolvedHotel.Latitude,
                                             ResolvedHotel.Longitude, NearbyPlacesRadiusKm) &
               " // " &
               HotelsDb.DiagnoseNearbyPlaces("metro", ResolvedHotel.Latitude,
                                             ResolvedHotel.Longitude, NearbyMetroRadiusKm)
    End Function


    ''' <summary>
    ''' Сколько улиц-кандидатов спрашивать у справочника. Пяти хватает: запрос отдаёт их
    ''' уже в нужном порядке (ближайшие к гостинице сначала), а выбор здесь — отбросить те,
    ''' у которых в названии стоит чужой тип.
    ''' </summary>
    Private Const StreetCandidatesMaxCount As Integer = 5

    ''' <summary>Считается один раз за запрос: ссылку спрашивают и разметка, и служебный
    ''' отчёт.</summary>
    Private _hotelStreet As HotelsDb.StreetLandingLink = Nothing
    Private _hotelStreetAsked As Boolean = False

    ''' <summary>
    ''' Улица гостиницы как ссылка на свой лендинг — связь /hotel/{id} с
    ''' /{city2}/{city_id}/street/{street_url}/{street_id}. Просил владелец.
    '''
    ''' Откуда берётся. Из адреса гостиницы достаётся ядро названия и тип улицы
    ''' (HotelsFormat.StreetCoreFromAddress), ядро ищется по справочнику улиц ЭТОГО города
    ''' (HotelsDb.FindStreetsByNameCore), а из найденного отбрасываются записи с чужим типом
    ''' в названии: при адресе «ул. Ленина» ссылка не должна вести на «площадь Ленина».
    ''' Остальное решает порядок из запроса — ближайшая к гостинице улица первая.
    '''
    ''' Nothing — в адресе нет слова-типа улицы, город гостиницы не разобран, в справочнике
    ''' такой улицы нет или все кандидаты оказались другого типа. Тогда ссылки на странице
    ''' просто не будет: адрес останется текстом, как и был.
    '''
    ''' Почему не по координатам. У улицы в справочнике одна точка на всю улицу, и
    ''' ближайшая к гостинице точка — часто соседняя улица, а не её собственная. Поэтому
    ''' название — главный признак, а расстояние только выбирает между однокоренными.
    ''' </summary>
    Private Function HotelStreetLink() As HotelsDb.StreetLandingLink
        If _hotelStreetAsked Then
            Return _hotelStreet
        End If

        _hotelStreetAsked = True

        If ResolvedHotel Is Nothing Then
            Return Nothing
        End If

        Dim cityPoint As GeoPoint = ResolvedCityPoint
        If cityPoint Is Nothing OrElse cityPoint.CityId <= 0 OrElse String.IsNullOrEmpty(cityPoint.CityUrlSlug) Then
            Return Nothing
        End If

        Dim parsed As HotelsFormat.AddressStreetPart = HotelsFormat.StreetCoreFromAddress(FormattedAddress())
        If parsed Is Nothing Then
            Return Nothing
        End If

        Dim candidates As List(Of HotelsDb.StreetLandingLink) = HotelsDb.FindStreetsByNameCore(
            cityPoint.CityId, parsed.Core, ResolvedHotel.Latitude, ResolvedHotel.Longitude,
            StreetCandidatesMaxCount)

        ' Типа улицы в адресе не было (см. HotelsFormat.StreetCoreFromAddress) — сверить
        ' название с найденным нечем, и ссылка ставится только на ЕДИНСТВЕННОЕ совпадение.
        ' Две улицы с таким названием в городе — и уже непонятно, которая из них адресная.
        If String.IsNullOrEmpty(parsed.TypeStem) AndAlso candidates.Count <> 1 Then
            Return Nothing
        End If

        For Each candidate As HotelsDb.StreetLandingLink In candidates

            If candidate Is Nothing OrElse candidate.StreetId <= 0 OrElse
               String.IsNullOrEmpty(candidate.StreetUrl) OrElse
               String.IsNullOrEmpty(candidate.StreetNamePred) Then
                Continue For
            End If

            If HotelsFormat.StreetNameHasOtherType(candidate.StreetName, parsed.TypeStem) Then
                Continue For
            End If

            _hotelStreet = candidate
            Exit For
        Next

        Return _hotelStreet
    End Function

    ''' <summary>
    ''' Адрес лендинга улицы — тот же вид, что в каталоге улиц города (StreetHref в
    ''' Streets.aspx.vb) и в CanonicalPath самого лендинга: /{city2}/{city_id}/street/
    ''' {street_url}/{street_id}. "" — улицы нет (см. HotelStreetLink).
    ''' </summary>
    Protected Function HotelStreetHref() As String
        Dim street As HotelsDb.StreetLandingLink = HotelStreetLink()
        If street Is Nothing Then
            Return ""
        End If

        Dim cityPoint As GeoPoint = ResolvedCityPoint
        If cityPoint Is Nothing Then
            Return ""
        End If

        Return "/" & HotelsFormat.UrlSlug(cityPoint.CityUrlSlug) & "/" &
               cityPoint.CityId.ToString(CultureInfo.InvariantCulture) & "/street/" &
               HttpUtility.UrlPathEncode(street.StreetUrl) & "/" &
               street.StreetId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Подпись ссылки на улицу: «Все гостиницы на улице Намёткина». Предложная форма берётся
    ''' готовой из справочника (street.street_pred — она уже с предлогом, см.
    ''' BuildPageTitleFallback в Landing.aspx.vb), поэтому падеж не выдумывается. Своей
    ''' формы у записи нет — такие улицы в выборку и не попадают, у них и лендинга нет.
    ''' </summary>
    Protected Function HotelStreetLinkText() As String
        Dim street As HotelsDb.StreetLandingLink = HotelStreetLink()
        If street Is Nothing Then
            Return ""
        End If

        Return "Все гостиницы " & street.StreetNamePred
    End Function

    ''' <summary>
    ''' Цвет ветки метро из metro_line.color — только если он похож на HEX (#3aa63a).
    ''' Значение уезжает в атрибут style, поэтому чужую строку туда без проверки не пускаем.
    ''' </summary>
    Protected Function MetroLineColor(feature As YandexLocationFeature) As String
        If feature Is Nothing OrElse String.IsNullOrEmpty(feature.MetroLineColor) Then
            Return ""
        End If

        Dim value As String = feature.MetroLineColor.Trim()
        If value.Length <> 4 AndAlso value.Length <> 7 Then
            Return ""
        End If
        If Not value.StartsWith("#", StringComparison.Ordinal) Then
            Return ""
        End If
        For i As Integer = 1 To value.Length - 1
            If Not Uri.IsHexDigit(value(i)) Then
                Return ""
            End If
        Next
        Return value
    End Function

    ''' <summary>
    ''' Удобства группами (amenities.groups) — подробнее, чем набор ключей в bigdata:
    ''' с названиями групп ("Интернет") и человеческими подписями пунктов. Если ответа API
    ''' нет, разметка показывает только то, что набралось из bigdata (см.
    ''' ExtraAmenityKeyLabelList).
    ''' </summary>
    Protected Function AmenityGroupsList() As List(Of YandexAmenityGroup)
        If ResolvedDetails Is Nothing Then
            Return New List(Of YandexAmenityGroup)()
        End If
        Return ResolvedDetails.AmenityGroups
    End Function
End Class
