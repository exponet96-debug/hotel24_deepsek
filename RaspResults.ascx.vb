Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Выдача расписаний карточками. Вставляется так:
'''   &lt;%@ Register Src="~/RaspResults.ascx" TagPrefix="uc" TagName="RaspResults" %&gt;
'''   &lt;uc:RaspResults runat="server" id="Results" /&gt;
''' и заполняется из кода страницы (Segments, Title, BuyUrl).
'''
''' Своей логики поиска у контрола нет — он только показывает то, что ему дали: и страница
''' /rasp, и лендинги "ж/д билеты город — город" рисуют одни и те же карточки.
''' Стили лежат в rasp-results.css, его подключает сама страница.
''' </summary>
Public Class RaspResults
    Inherits System.Web.UI.UserControl

    ''' <summary>Рейсы для показа. Пустой список — покажется строка "ничего не нашлось".</summary>
    Public Property Segments As New List(Of RaspSegment)

    ''' <summary>Заголовок над списком ("Москва — Санкт-Петербург, 23 сентября"). Можно не задавать.</summary>
    Public Property Title As String = ""

    ''' <summary>Куда ведёт кнопка "Купить билет" (Яндекс Путешествия). Пусто — кнопок не будет.</summary>
    Public Property BuyUrl As String = ""

    Public Property EmptyText As String =
        "На эту дату прямых рейсов не нашлось. Попробуйте другой день или другой вид транспорта."

    Public Property NoteText As String =
        "Показаны прямые рейсы. Расписание может меняться — точное время смотрите у перевозчика."

    Protected Function H(value As Object) As String
        Return HttpUtility.HtmlEncode(If(value, "").ToString())
    End Function

    ''' <summary>Самая низкая цена по выдаче — приписка к заголовку.</summary>
    Protected Function MinPriceLabel() As String
        Return RaspFormat.MinPriceLabel(Segments)
    End Function

    ''' <summary>
    ''' Ссылка над списком. Для поездов это маршрут с датой, для авиарейсов — авиапоиск:
    ''' когда в выдаче одни самолёты, ссылка на поезда бессмысленна.
    ''' </summary>
    Protected Function HeaderBuyUrl() As String
        If Not String.IsNullOrEmpty(BuyUrl) Then
            Return BuyUrl
        End If
        If Segments.Any(Function(s) s.TransportType = "plane") Then
            Return TravelLinks.AviaUrl()
        End If
        Return ""
    End Function

    Protected Function HeaderBuyText() As String
        If String.IsNullOrEmpty(BuyUrl) Then
            Return "Найти авиабилеты на Яндекс Путешествиях →"
        End If
        Return "Купить билеты на Яндекс Путешествиях →"
    End Function

    ''' <summary>
    ''' Куда ведёт кнопка покупки в карточке. У поездов — на этот же маршрут и день (BuyUrl,
    ''' его даёт страница), у самолётов — на авиапоиск Яндекса: как устроен адрес готовой
    ''' авиавыдачи, не проверено, а выдумывать его значит вести людей на битую ссылку.
    ''' У электричек и автобусов продажи через Яндекс нет — кнопки не будет.
    ''' </summary>
    Protected Function SegmentBuyUrl(segment As RaspSegment) As String
        If segment Is Nothing Then
            Return ""
        End If

        Select Case segment.TransportType
            Case "train"
                Return BuyUrl
            Case "plane"
                Return TravelLinks.AviaUrl()
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>
    ''' Надпись на кнопке. У самолёта она ведёт на поиск, а не на этот рейс, поэтому и
    ''' обещать "купить билет" нечестно.
    ''' </summary>
    Protected Function SegmentBuyText(segment As RaspSegment) As String
        If segment IsNot Nothing AndAlso segment.TransportType = "plane" Then
            Return "Найти авиабилет"
        End If
        Return "Купить билет"
    End Function
End Class
