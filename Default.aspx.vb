Imports System
Imports System.Diagnostics
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Главная страница сайта (/, IIS default document) — поиск отелей (та же форма, что и на
''' Search_yandex.aspx/Landing.aspx), строка доверия под формой поиска, блок «Популярные
''' направления» и ссылка на каталог стран. Блоки-витрины с фото убраны 21.12.2026;
''' 31.12.2026 «Популярные направления» возвращены как статический SEO-хаб без витрины.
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
        Return CountWithNoun(Stats.TotalHotelCount, "гостиница", "гостиницы", "гостиниц") &
            If(Stats.CountryCount > 0, " в " & CountWithNoun(Stats.CountryCount, "стране", "странах", "странах"), "")
    End Function

    ''' <summary>
    ''' Description главной: без фразы про ИИ-помощника, с живыми числами каталога.
    ''' «Поиск и бронирование гостиниц по всей России и в 69 странах: 106 712 вариантов,
    ''' актуальные цены, фото и отзывы. Онлайн-бронирование.»
    ''' </summary>
    Protected Function HomeDescription() As String
        If Stats Is Nothing OrElse Stats.TotalHotelCount <= 0 Then
            Return "Поиск и бронирование гостиниц по всей России: актуальные цены, фото и отзывы. Онлайн-бронирование."
        End If

        Dim text As String = "Поиск и бронирование гостиниц по всей России"
        If Stats.CountryCount > 0 Then
            text &= " и в " & CountWithNoun(Stats.CountryCount, "стране", "странах", "странах")
        End If
        text &= ": " & CountWithNoun(Stats.TotalHotelCount, "вариант", "варианта", "вариантов") &
                ", актуальные цены, фото и отзывы. Онлайн-бронирование."
        Return text
    End Function

    ''' <summary>
    ''' H1 главной: «Найдите гостиницу по всей России и в 69 странах». Страна не
    ''' должна расходиться с description/счётчиком; число стран — из HotelStats.
    ''' </summary>
    Protected Function HomeH1() As String
        Dim text As String = "Найдите гостиницу по всей России"
        If Stats IsNot Nothing AndAlso Stats.CountryCount > 0 Then
            text &= " и в " & CountWithNoun(Stats.CountryCount, "стране", "странах", "странах")
        End If
        Return text
    End Function

    ''' <summary>Целое с пробелом между тысячами: 106 712 (не 106712).</summary>
    Private Shared Function SpacedCount(value As Integer) As String
        Dim format As NumberFormatInfo = CType(CultureInfo.InvariantCulture.NumberFormat.Clone(), NumberFormatInfo)
        format.NumberGroupSeparator = " "
        Return value.ToString("N0", format)
    End Function

    ''' <summary>«106 712 гостиниц»: пробелы в числе + правильная форма числительного.</summary>
    Private Shared Function CountWithNoun(value As Integer, formOne As String, formFew As String, formMany As String) As String
        Dim plural As String = HotelsFormat.PluralCount(value, formOne, formFew, formMany)
        Dim rawNumber As String = value.ToString(CultureInfo.InvariantCulture)
        Return SpacedCount(value) & plural.Substring(rawNumber.Length)
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function
End Class
