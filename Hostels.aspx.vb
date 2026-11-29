Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Гид «Хостелы в городе» — страница /{city2}/{city_id}/hostels (см. web.config,
''' правило Rewrites_hostels).
'''
''' Город берётся из адреса (s_city) и резолвится по справочнику: название, падежи и слаг
''' приходят ИЗ БАЗЫ, а не из строки запроса. Города с таким номером нет — уходим на
''' главную, как это делают каталоги.
'''
''' Сам текст статьи пишет модель, а не мы: задание владельца и всё хозяйство вокруг него
''' лежат в HostelsGuide. Страница делает из этого ровно два вывода:
'''   * статья уже написана (память приложения или таблица PlaceGuides) — отдаём её
'''     СЕРВЕРОМ прямо в разметке. Так её видят и все повторные посетители, и поисковые
'''     обходчики, и стоит это один SELECT;
'''   * статьи ещё нет — рисуем заглушку, а текст просит у ручки /hostelsguide.ashx уже
'''     браузер. Ответ модели идёт секунды, и держать на них саму страницу нельзя.
''' Здесь нарочно НЕ вызывается HostelsGuide.Build: первый посетитель не должен ждать
''' модель с пустым экраном, а обходчик — заказывать нам платную генерацию.
'''
''' AutoEventWireup="false" в директиве страницы не случайно: обработчик навешен через
''' Handles Me.Load, и при включённом AutoEventWireup он отработал бы дважды — вместе с
''' ним дважды сходили бы в базу все запросы страницы.
''' </summary>
Public Class HostelsPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Радиус поиска по умолчанию, км — городской, как у лендинга города (MaxRadiusKm в
    ''' Landing.aspx.vb): точка отсчёта здесь центр города, а не конкретный адрес.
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

    ''' <summary>Разделы каталога этого города — только непустые. По ним собирается блок
    ''' «где остановиться»: ссылка на каталог метро в городе без метро вела бы в пустоту
    ''' (справочник один общий, см. HotelsDb.GetAvailableCatalogsForCity).</summary>
    Protected CityCatalogLinks As New List(Of HotelsDb.CityCatalogLink)

    ''' <summary>Готовая статья из памяти или базы. Пусто — её ещё не писали, и страница
    ''' покажет заглушку, а текст подгрузит скрипт.</summary>
    Protected GuideHtml As String = ""

    ''' <summary>Есть ли что отдавать сервером — разметка выбирает ветку по этому
    ''' признаку, а не по длине строки, чтобы условие читалось.</summary>
    Protected ReadOnly Property GuideReady As Boolean
        Get
            Return GuideHtml.Length > 0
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

        ' Канонический адрес — та же проверка, что в каталогах города (Zoo.aspx.vb и
        ' соседние): слаг в адресе не тот, что в справочнике, — уводим на правильный, иначе
        ' у одной страницы было бы столько адресов, сколько слов можно написать до номера.
        Dim urlCity2 As String = Q("city2")

        If Not String.IsNullOrEmpty(urlCity2) AndAlso
           Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        ' Только готовое: Stored не ходит к модели и не стоит денег (см. HostelsGuide).
        Try
            GuideHtml = HostelsGuide.Stored(ResolvedCityId)
        Catch ex As Exception
            GuideHtml = ""
        End Try

        ' Соседний гид этого же города — ссылка на него появится, только если текст у
        ' него уже есть (см. BusinessGuideReady/HostelsGuideReady).
        Try
            BusinessGuideReady = BusinessGuide.HasStored(ResolvedCityId)
        Catch ex As Exception
            BusinessGuideReady = False
        End Try

        Try
            WeekendGuideReady = WeekendGuide.HasStored(ResolvedCityId)
        Catch ex As Exception
            WeekendGuideReady = False
        End Try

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


    ''' <summary>
    ''' Есть ли у этого города готовый гид по деловым площадкам. Если есть — внизу стоит
    ''' ссылка на него (взаимная: там такая же ведёт сюда).
    '''
    ''' Спрашивается коротким HasStored, а не чтением статьи: страницам друг от друга нужен
    ''' ответ «да или нет», а не чужой текст.
    '''
    ''' Ссылку ставим ТОЛЬКО когда текст есть. Вести человека и робота на пустую заглушку
    ''' незачем: она и сама отдаёт noindex, пока её не написали.
    ''' </summary>
    Protected BusinessGuideReady As Boolean = False

    ''' <summary>Адрес гида по деловым площадкам этого города.</summary>
    Protected Function BusinessPath() As String
        Return CityPath() & "/business"
    End Function

    ''' <summary>
    ''' Есть ли у этого города готовый гид «Чем заняться в выходные».
    '''
    ''' Спрашивается коротким HasStored: страницам друг от друга нужен ответ «да или нет»,
    ''' а не чужой текст. Ссылка ставится, только когда текст есть.
    ''' </summary>
    Protected WeekendGuideReady As Boolean = False

    ''' <summary>Адрес соседнего гида этого города.</summary>
    Protected Function WeekendPath() As String
        Return CityPath() & "/weekend"
    End Function

    ''' <summary>
    ''' Адрес выдачи города с уже выбранным типом жилья «Хостел» — тот самый фильтр, что
    ''' стоит в сайдбаре лендинга (?ytype=). Так человек из гида попадает сразу к ценам на
    ''' даты, а не к общей выдаче, где хостелы перемешаны с отелями.
    '''
    ''' Значение фильтра — русская подпись типа, как её понимает лендинг. Кодируется, а не
    ''' вставляется как есть: в адресе оно кириллицей.
    ''' </summary>
    Protected Function CityHostelsPath() As String
        Return CityPath() & "?ytype=" & HttpUtility.UrlEncode("Хостел")
    End Function

    ''' <summary>Канонический путь страницы: /{city2}/{city_id}/hostels.</summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture) & "/hostels"
    End Function

    ''' <summary>Адрес лендинга города — им кончается страница («где остановиться»).</summary>
    Protected Function CityPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture)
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
            Return "Хостелы"
        End If

        Return "Хостелы " & city & CityPlaceSuffix()
    End Function

    ''' <summary>
    ''' Хвост заголовка вкладки — ": цены, районы, форматы и что внутри". Отдаётся ТОЛЬКО когда к названию
    ''' города нечего дописать: у одноимённых городов его место занимают район и регион,
    ''' и они там нужнее. Хвост одинаков у всех городов и от дублей не спасает, а длину
    ''' съедает — поисковик обрежет заголовок как раз там, где начинается отличие.
    ''' </summary>
    Protected Function TitleTail() As String
        If CityPlaceSuffix().Length > 0 Then
            Return ""
        End If

        Return ": цены, районы, форматы и что внутри"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>Хлебные крошки: Главная → город (его лендинг) → этот гид.</summary>
    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem(ResolvedCityName, CityPath()),
            New HotelsFormat.BreadcrumbItem("Хостелы", "")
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
