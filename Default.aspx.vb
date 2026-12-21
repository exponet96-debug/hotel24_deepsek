Imports System
Imports System.Diagnostics
Imports System.Web
Imports HotelsApp

''' <summary>
''' Главная страница сайта (/, IIS default document) — поиск отелей (та же форма, что и на
''' Search_yandex.aspx/Landing.aspx), строка доверия под формой поиска и ссылка на
''' каталог стран. Блоки «Популярные направления» и «Золотое кольцо России» убраны
''' 21.12.2026 — их данные (витрина городов, фото, кольцо) больше не запрашиваются.
''' </summary>
Public Class DefaultPage
    Inherits System.Web.UI.Page

    Protected Stats As HotelsDb.HotelStats = New HotelsDb.HotelStats

    ' ---- Замер скорости (служебный комментарий внизу страницы) ----
    Private ReadOnly PageTimer As Stopwatch = Stopwatch.StartNew()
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
        Stats = HotelsDb.GetHotelStats()
        StatsMs = stepTimer.ElapsedMilliseconds
    End Sub

    ''' <summary>
    ''' Строка доверия в шапке — "N гостиниц в M странах" (см. HotelsDb.GetHotelStats).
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
End Class