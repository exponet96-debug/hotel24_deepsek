Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports HotelsApp

''' <summary>
''' Афиша мероприятий города — страница /{city2}/{city_id}/afisha (см. web.config,
''' правило Rewrites_afisha).
'''
''' Город берётся из адреса (s_city) и резолвится по справочнику: название, падежи и слаг
''' приходят ИЗ БАЗЫ, а не из строки запроса. Города с таким номером нет — уходим на
''' главную, как это делают каталоги.
'''
''' Сами мероприятия не наши: их отдаёт API Яндекс.Билетов (activity.list), обёртка —
''' YandexAfisha. Страница делает из этого ровно два вывода, как гиды выходного дня:
'''   * список этого города уже лежит в памяти приложения — отдаём карточки СЕРВЕРОМ
'''     прямо в разметке. Так их видят и повторные посетители, и поисковые обходчики, и
'''     стоит это ноль обращений к партнёру;
'''   * в памяти пусто — рисуем заглушку, а список просит у ручки /afishalist.ashx уже
'''     браузер. Чужой сервер отвечает не мгновенно, и держать на нём открытие страницы
'''     нельзя.
''' Здесь нарочно НЕ вызывается YandexAfisha.Fetch: первый посетитель не должен ждать
''' партнёра с пустым экраном, а обходчик — заказывать нам обращения к нему.
'''
''' AutoEventWireup="false" в директиве страницы не случайно: обработчик навешен через
''' Handles Me.Load, и при включённом AutoEventWireup он отработал бы дважды — вместе с
''' ним дважды сходили бы в базу все запросы страницы.
''' </summary>
Public Class AfishaPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Радиус поиска по умолчанию, км — городской, как у лендинга города и гидов: точка
    ''' отсчёта здесь центр города, а не конкретный адрес.
    ''' </summary>
    Private Const CitySearchRadiusKm As String = "20"

    Protected ResolvedCityId As Integer = 0
    Protected ResolvedCityName As String = ""
    Protected ResolvedCityNamePred As String = ""
    Protected ResolvedCityUrl As String = ""

    ''' <summary>Регион города (parts.part) и номер города — центра этого региона
    ''' (parts.obl_center). Нужны, чтобы разводить одноимённые города: без региона у
    ''' пятнадцати Александровок заголовок, h1 и описание совпадают слово в слово.</summary>
    Protected ResolvedPartName As String = ""
    Protected ResolvedPartOblCenterCityId As Integer = 0

    ''' <summary>Район города (part_area.part_area) — вторая половина той же развязки:
    ''' одноимённые сёла встречаются и внутри одного региона.</summary>
    Protected ResolvedPartAreaName As String = ""

    ''' <summary>Разделы каталога этого города — только непустые (см.
    ''' HotelsDb.GetAvailableCatalogsForCity): ссылка на каталог метро в городе без метро
    ''' вела бы в пустоту.</summary>
    Protected CityCatalogLinks As New List(Of HotelsDb.CityCatalogLink)

    ''' <summary>Мероприятия из памяти приложения. Nothing — ещё не спрашивали, и
    ''' карточки подгрузит скрипт.</summary>
    Protected CachedEvents As List(Of AfishaEvent) = Nothing

    ''' <summary>Настроены ли ключ внешней системы и соответствие городов. Нет — страница
    ''' честно говорит об этом и не предлагает ждать загрузку, которой не будет.</summary>
    Protected AfishaConfigured As Boolean = False

    ''' <summary>Сколько карточек просить за раз — и у ручки, и при показе «ещё».</summary>
    Protected ReadOnly Property PageLimit As Integer
        Get
            Return YandexAfisha.DefaultLimit
        End Get
    End Property

    ''' <summary>Есть ли что отдавать сервером. Разметка выбирает ветку по этому
    ''' признаку, а не по длине списка, чтобы условие читалось.</summary>
    Protected ReadOnly Property ListReady As Boolean
        Get
            Return CachedEvents IsNot Nothing AndAlso CachedEvents.Count > 0
        End Get
    End Property

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim cityIdRaw As String = Q("s_city")
        Dim cityId As Integer

        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) OrElse cityId <= 0 Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        Dim coords As GeoPoint = Nothing

        Try
            coords = HotelsDb.GetCityCenter(cityId)
        Catch ex As Exception
            coords = Nothing
        End Try

        If coords Is Nothing Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        ResolvedCityId = coords.CityId
        ResolvedCityName = coords.CityName
        ResolvedCityNamePred = coords.CityNamePrepositional
        ResolvedCityUrl = coords.CityUrlSlug
        ResolvedPartName = coords.PartName
        ResolvedPartOblCenterCityId = coords.PartOblCenterCityId

        ' Район города — отдельный запрос, но он кэшируется в HotelsDb (и пустой ответ
        ' тоже), поэтому на каждую загрузку в базу не ходит.
        Try
            ResolvedPartAreaName = HotelsDb.GetPartAreaNameForCity(ResolvedCityId)
        Catch ex As Exception
            ResolvedPartAreaName = ""
        End Try

        ' Канонический адрес — та же проверка, что в каталогах города: слаг в адресе не
        ' тот, что в справочнике, — уводим на правильный, иначе у одной страницы было бы
        ' столько адресов, сколько слов можно написать до номера.
        Dim urlCity2 As String = Q("city2")

        If Not String.IsNullOrEmpty(urlCity2) AndAlso
           Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        Try
            AfishaConfigured = YandexAfisha.AuthConfigured() AndAlso YandexAfisha.YandexCityId(ResolvedCityId) > 0
        Catch ex As Exception
            AfishaConfigured = False
        End Try

        ' Только готовое: Cached к партнёру не ходит и ничего не ждёт.
        If AfishaConfigured Then
            Try
                CachedEvents = YandexAfisha.Cached(ResolvedCityId, PageLimit, 0)
            Catch ex As Exception
                CachedEvents = Nothing
            End Try
        End If

        Try
            CityCatalogLinks = HotelsDb.GetAvailableCatalogsForCity(ResolvedCityId, ResolvedCityUrl)
        Catch ex As Exception
            CityCatalogLinks = New List(Of HotelsDb.CityCatalogLink)()
        End Try

        ' Форма поиска гостиниц наверху: город и его центр уже резолвлены, поэтому поиск
        ' уходит на /online сразу по этому городу — без координат первая же отправка ушла
        ' бы с одним названием (тот же приём, что на каталогах).
        SearchFormControl.DefaultCityName = ResolvedCityName
        SearchFormControl.DefaultDestinationText = "центр " & ResolvedCityName
        SearchFormControl.DefaultLat = coords.Latitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultLng = coords.Longitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultRadius = CitySearchRadiusKm
    End Sub

    ''' <summary>Карточки мероприятий, собранные сервером. Разметка та же, что приходит
    ''' от ручки: собирает её YandexAfisha.RenderCards — одна на оба пути.</summary>
    Protected Function CardsHtml() As String
        If Not ListReady Then
            Return ""
        End If

        Try
            Return YandexAfisha.RenderCards(CachedEvents)
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>Сколько карточек отдано сервером — с этого числа скрипт продолжит
    ''' отсчёт, когда человек нажмёт «Показать ещё».</summary>
    Protected Function CardsCount() As Integer
        If Not ListReady Then
            Return 0
        End If

        Return CachedEvents.Count
    End Function

    ''' <summary>Канонический путь страницы: /{city2}/{city_id}/afisha.</summary>
    Protected Function CanonicalPath() As String
        Return CityPath() & "/afisha"
    End Function

    ''' <summary>Адрес лендинга города — им кончается страница («где остановиться»).</summary>
    Protected Function CityPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Адрес гида «Чем заняться в выходные» этого города.</summary>
    Protected Function WeekendPath() As String
        Return CityPath() & "/weekend"
    End Function

    ''' <summary>Адрес раздела каталога этого города или пустая строка, если раздела у
    ''' города нет вовсе. Пустую ссылку разметка просто не выводит.</summary>
    Protected Function CatalogPath(typeKey As String) As String
        If CityCatalogLinks Is Nothing Then
            Return ""
        End If

        For Each link As HotelsDb.CityCatalogLink In CityCatalogLinks
            If link IsNot Nothing AndAlso String.Equals(link.TypeKey, typeKey, StringComparison.Ordinal) Then
                Return link.Href
            End If
        Next

        Return ""
    End Function

    ''' <summary>
    ''' Город в предложном падеже с предлогом — «в Москве». city_pred в справочнике
    ''' хранится уже с предлогом, так его читают и лендинг, и каталоги. Не заполнен —
    ''' остаётся громоздкое «в городе Сочи»: это хуже на вид, но верно всегда.
    ''' </summary>
    Protected Function CityInPrepositional() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return ResolvedCityNamePred
        End If

        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "в городе " & ResolvedCityName
        End If

        Return ""
    End Function

    ''' <summary>
    ''' ", {район}" — если он известен для города (part_area.part_area), иначе "".
    ''' Та же приставка, что у каталогов города (Restaurants.aspx.vb и соседние).
    ''' </summary>
    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If

        Return ", " & ResolvedPartAreaName
    End Function

    ''' <summary>
    ''' ", {регион}" — "Республика Башкортостан". Пустая строка, если дописывать не нужно.
    '''
    ''' Дописывается только тем городам, про которые ТОЧНО известно, что они не областные
    ''' центры: parts.obl_center хранит номер города — центра региона, и условие здесь —
    ''' центр у региона указан И это не наш город. Когда obl_center пуст, мы не знаем
    ''' ничего, и регион не дописываем: иначе Москва получила бы ", Москва".
    '''
    ''' Правило взято у лендинга города (Landing.aspx.vb, CityRegionSuffix) — заголовки
    ''' одного города на разных страницах не должны расходиться.
    ''' </summary>
    Protected Function CityRegionSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartName) Then
            Return ""
        End If

        If ResolvedPartOblCenterCityId <= 0 Then
            Return ""
        End If

        If ResolvedPartOblCenterCityId = ResolvedCityId Then
            Return ""
        End If

        Return ", " & ResolvedPartName
    End Function

    ''' <summary>
    ''' Район и регион одной строкой — ", Гафурийский район, Республика Башкортостан".
    ''' Этим заголовок, h1 и описание страницы отличаются у одноимённых городов: без него
    ''' у всех Аркасов страны они совпадают слово в слово, и поисковик видит дубли.
    '''
    ''' Порядок от меньшего к большему, как в почтовом адресе. Пусто — ни района, ни
    ''' региона в справочнике нет (или город и есть центр региона), и приписывать нечего.
    ''' </summary>
    Protected Function CityPlaceSuffix() As String
        Return AreaSuffix() & CityRegionSuffix()
    End Function

    ''' <summary>Заголовок страницы и h1 — разметка выводит его в обоих местах.</summary>
    Protected Function GetPageTitle() As String
        Dim city As String = CityInPrepositional()

        If city.Length = 0 Then
            Return "Афиша мероприятий"
        End If

        Return "Афиша мероприятий " & city & CityPlaceSuffix()
    End Function

    ''' <summary>
    ''' Хвост заголовка вкладки — ": концерты, спектакли и выставки". Отдаётся ТОЛЬКО когда к названию
    ''' города нечего дописать: у одноимённых городов его место занимают район и регион,
    ''' и они там нужнее. Хвост одинаков у всех городов и от дублей не спасает, а длину
    ''' съедает — поисковик обрежет заголовок как раз там, где начинается отличие.
    ''' </summary>
    Protected Function TitleTail() As String
        If CityPlaceSuffix().Length > 0 Then
            Return ""
        End If

        Return ": концерты, спектакли и выставки"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>Хлебные крошки: Главная → город (его лендинг) → афиша.</summary>
    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem(ResolvedCityName, CityPath()),
            New HotelsFormat.BreadcrumbItem("Афиша", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function
End Class
