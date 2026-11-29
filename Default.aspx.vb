Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Главная страница сайта (/, IIS default document) — поиск отелей (та же форма, что и на
''' Search_yandex.aspx/Landing.aspx), витрина городов (HotelsDb.GetHomeShowcaseGroups: 10
''' крупнейших городов России + 5 курортов России + по 5 крупнейших городов Казахстана/
''' Беларуси/Узбекистана + по 5 популярных курортов Турции/ОАЭ/Египта, фото —
''' HotelsDb.GetCityPhotoUrls), блок «Золотое кольцо России» с пояснением и ссылками на
''' города маршрута (HotelsDb.GetGoldenRingCities) и ссылка
''' на каталог стран для просмотра по иерархии страна → регион → город.
''' </summary>
Public Class DefaultPage
    Inherits System.Web.UI.Page

    Protected ShowcaseGroups As New List(Of HotelsDb.HomeShowcaseGroup)
    Protected GoldenRingCities As New List(Of HotelsDb.PartCityListItem)
    Protected CityPhotos As New Dictionary(Of Integer, String)
    Protected Stats As HotelsDb.HotelStats = New HotelsDb.HotelStats

    ' ---- Замер скорости (служебный комментарий внизу страницы) ----
    ' Время каждого шага по отдельности: видно, что именно занимает время — витрина
    ' городов, Золотое кольцо, фото городов (единственный шаг, который в холодном
    ' состоянии ходит в сеть) или статистика.
    Private ReadOnly PageTimer As Stopwatch = Stopwatch.StartNew()
    Protected ShowcaseMs As Long = 0
    Protected GoldenRingMs As Long = 0
    Protected PhotosMs As Long = 0
    Protected StatsMs As Long = 0

    Protected ReadOnly Property PageElapsedMs As Long
        Get
            Return PageTimer.ElapsedMilliseconds
        End Get
    End Property

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        ' Холодный замер: с nocache=1 в адресе справочники читаются заново (см. CacheGet
        ' в HotelsCommon.vb), а ответ помечается как не подлежащий сохранению.
        If Request.QueryString("nocache") = "1" Then
            Response.Cache.SetCacheability(HttpCacheability.NoCache)
            Response.Cache.SetNoStore()
            Response.Cache.SetExpires(DateTime.UtcNow.AddDays(-1))
        End If

        Dim stepTimer As Stopwatch = Stopwatch.StartNew()

        ShowcaseGroups = HotelsDb.GetHomeShowcaseGroups()
        ShowcaseMs = stepTimer.ElapsedMilliseconds

        stepTimer.Restart()
        GoldenRingCities = HotelsDb.GetGoldenRingCities()
        GoldenRingMs = stepTimer.ElapsedMilliseconds

        ' Фото — одним запросом на все города страницы сразу (витрина + Золотое кольцо),
        ' см. GetCityPhotoUrls: он сам отбрасывает повторы по city_id.
        stepTimer.Restart()
        Dim allCities As List(Of HotelsDb.PartCityListItem) =
            ShowcaseGroups.SelectMany(Function(g) g.Cities).Concat(GoldenRingCities).ToList()
        CityPhotos = HotelsDb.GetCityPhotoUrls(allCities)
        PhotosMs = stepTimer.ElapsedMilliseconds

        stepTimer.Restart()
        Stats = HotelsDb.GetHotelStats()
        StatsMs = stepTimer.ElapsedMilliseconds
    End Sub

    ''' <summary>
    ''' Чем известен город Золотого кольца — строка под названием в карточке блока. Ключ —
    ''' название города из справочника (city.city), то есть официальное: "Ростов", а не
    ''' "Ростов Великий".
    ''' </summary>
    Private Shared ReadOnly GoldenRingNotes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Сергиев Посад", "Троице-Сергиева лавра"},
        {"Переславль-Залесский", "Плещеево озеро и Спасо-Преображенский собор"},
        {"Ростов", "Ростов Великий: кремль, звонница, озеро Неро"},
        {"Ярославль", "Стрелка Волги и Которосли"},
        {"Кострома", "Ипатьевский монастырь и Сусанинская площадь"},
        {"Иваново", "Город невест и конструктивизм"},
        {"Суздаль", "Кремль и музей деревянного зодчества"},
        {"Владимир", "Золотые ворота и Успенский собор"}
    }

    ''' <summary>
    ''' Подпись города Золотого кольца — "" для города, которого нет в GoldenRingNotes
    ''' (тогда в карточке просто не будет второй строки).
    ''' </summary>
    Protected Function GoldenRingNote(cityName As String) As String
        Dim note As String = Nothing
        If Not String.IsNullOrEmpty(cityName) AndAlso GoldenRingNotes.TryGetValue(cityName, note) Then
            Return note
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Строка доверия под формой поиска — "N гостиниц в M странах" (см. HotelsDb.GetHotelStats).
    ''' Пусто, если статистику посчитать не удалось (нет строки подключения и т.п.) —
    ''' тогда блок просто не выводится (см. Default.aspx).
    ''' </summary>
    Protected Function StatsLine() As String
        If Stats Is Nothing OrElse Stats.TotalHotelCount <= 0 Then
            Return ""
        End If
        Return HotelsFormat.PluralHotelsCount(Stats.TotalHotelCount) &
            If(Stats.CountryCount > 0, " в " & HotelsFormat.PluralCountriesCount(Stats.CountryCount), "")
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    ''' <summary>
    ''' Ссылка на лендинг города — /{city2}/{city_id} (см. Landing.aspx).
    ''' </summary>
    Protected Function CityHref(item As HotelsDb.PartCityListItem) As String
        ' H() — UrlSlug только URL-кодирует (HttpUtility.UrlPathEncode), не экранирует HTML-
        ' спецсимволы вроде " — CityUrl (city.city2) из БД, выводится прямо в href="...".
        Return H("/" & HotelsFormat.UrlSlug(item.CityUrl) & "/" & item.CityId)
    End Function

    ''' <summary>
    ''' Фото города (см. HotelsDb.GetCityPhotoUrls) — "" у городов без найденной картинки,
    ''' тогда карточка показывает только градиентную заглушку.
    ''' </summary>
    Protected Function CityPhotoUrl(item As HotelsDb.PartCityListItem) As String
        Dim url As String = Nothing
        If CityPhotos.TryGetValue(item.CityId, url) Then
            Return url
        End If
        Return ""
    End Function
End Class
