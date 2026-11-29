Imports System
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Полоса поиска расписаний "Откуда — Куда — Когда". Вставляется так:
'''   &lt;%@ Register Src="~/RaspForm.ascx" TagPrefix="uc" TagName="RaspForm" %&gt;
'''   &lt;uc:RaspForm runat="server" id="SearchBar" /&gt;
''' и заполняется из кода страницы.
'''
''' Отправляет GET на /rasp: на самой /rasp это повторный поиск, на лендингах
''' "ж/д билеты город — город" — переход в полный поиск с уже вписанными городами.
'''
''' Подсказки городов и сброс идентификаторов при правке текста — в rasp.js, он ищет поля
''' по идентификаторам raspFrom/raspTo/raspFromId/raspToId, поэтому на странице эта форма
''' должна быть одна. Стили — rasp-form.css, его подключает сама страница.
''' </summary>
Public Class RaspForm
    Inherits System.Web.UI.UserControl

    ''' <summary>Куда уходит форма, если кнопка отправляет её. Пусто — форма никуда не
    ''' отправляется; так и сделано там, где задан SubmitUrl ниже.</summary>
    Public Property Action As String = ""

    ''' <summary>
    ''' Адрес для кнопки. Пусто — кнопка отправляет форму, как и раньше. Задан — вместо
    ''' кнопки рисуется ссылка на этот адрес, а поля формы в запрос не идут.
    '''
    ''' Нужно это там, где своего поиска рейсов у нас больше нет и человека надо увести
    ''' к партнёру. Передавать ему наши from/to/date бессмысленно: имена полей у него
    ''' другие, и он их просто не поймёт.
    ''' </summary>
    Public Property SubmitUrl As String = ""

    Public Property FromValue As String = ""
    Public Property FromId As String = ""
    Public Property ToValue As String = ""
    Public Property ToId As String = ""

    ''' <summary>Дата в поле, в формате yyyy-MM-dd (его и понимает input type="date").</summary>
    Public Property DateValue As String = ""

    ''' <summary>Границы выбора даты, тоже yyyy-MM-dd.</summary>
    Public Property MinDateValue As String = ""
    Public Property MaxDateValue As String = ""

    ''' <summary>Адрес "поменять местами". Пусто — колонка со стрелками останется пустой.</summary>
    Public Property SwapUrl As String = ""

    Public Property ToPlaceholder As String = "Город (необязательно)"
    Public Property SubmitText As String = "Найти рейсы"

    Protected Function H(value As Object) As String
        Return HttpUtility.HtmlEncode(If(value, "").ToString())
    End Function
End Class
