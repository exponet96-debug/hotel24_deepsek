Imports System
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Страница чата с моделью Cloud.ru: /chat.
'''
''' Своя страница, а не виджет в углу сайта — так просил владелец. Ничего общего с
''' помощником по подбору жилья (assistant.js): тот ищет гостиницы в нашей базе, этот
''' просто разговаривает.
'''
''' Страница самодостаточная: свои стили, свой скрипт, без общего подвала. Так же сделаны
''' /stat, /clicks и /charts, и по той же причине — служебной странице общий подвал со
''' счётчиками не нужен, а CSP и чужие скрипты только мешают.
'''
''' Доступ: открыта всем — см. ChatAccess, там же разобрано, чем это ограничено и чего
''' в ограничениях нет. Закрыть обратно — ChatAccess.IsPublic, одно место на страницу,
''' ручку и кнопку на лендинге. Закрытой странице отвечаем 404 без тела, а не
''' "403 Forbidden": отказ подтвердил бы, что по этому адресу что-то есть.
'''
''' А вот диагностика (?debug=1) осталась ТОЛЬКО владельцу, и это не недосмотр: она
''' печатает длину ключа и ответ площадки целиком. Проверка у неё своя, отдельная от
''' ChatAccess, — см. Page_Load.
'''
''' Метрика и Google Analytics на странице есть — те же, что в Footer.ascx, и теми же
''' кусками кода (подвала здесь нет, поэтому они вставлены прямо в Chat.aspx). Пока
''' страница была только для владельца, счётчиков не было: считать было некого.
''' </summary>
Public Class ChatPage
    Inherits System.Web.UI.Page

    ''' <summary>Настроен ли ключ. Нет — вместо поля ввода объяснение, что сделать.</summary>
    Protected ChatReady As Boolean = False

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        ' Правило доступа общее с ручкой и кнопкой на лендинге — см. ChatAccess.
        If Not ChatAccess.IsAllowed(Request) Then
            Response.Clear()
            Response.StatusCode = 404
            Response.StatusDescription = "Not Found"
            Response.TrySkipIisCustomErrors = True
            Response.End()
            Return
        End If

        ChatReady = CloudChatAgent.IsEnabled()

        ' Проверка связи с площадкой: /chat?debug=1 покажет настройки, а с &q=вопрос ещё и
        ' отправит пробный запрос и вернёт ответ площадки ЦЕЛИКОМ, вместе с текстом ошибки.
        ' Нужно затем, чтобы "Модель не ответила" можно было отличить от "неверный ключ" и
        ' "кончились деньги", не лазая в журнал сервера. Страница и так только для владельца,
        ' но проверку на всякий случай повторяем: вывод тут откровенный.
        If Q("debug") = "1" AndAlso OwnerAccess.IsOwnerRequest(Request) Then
            Response.Clear()
            Response.ContentType = "text/plain; charset=utf-8"
            Response.ContentEncoding = System.Text.Encoding.UTF8
            Response.TrySkipIisCustomErrors = True
            Response.AppendHeader("Cache-Control", "no-store")
            ' Три разбора под одним адресом, по параметру:
            '   &mailto= — отправка почты: что настроено и что ответил SMTP. Ответ сервера
            '              печатается целиком, в нём и бывает причина, а наружу ChatMail
            '              отдаёт только «Письмо отправить не удалось».
            '   &city=   — сам поиск: каким городом название оказалось в справочнике, какой
            '              страной он числится и кто по этой стране даёт выдачу.
            '              Понадобилось, когда Ташкент ушёл к Яндексу вместо Островка, а по
            '              ответу чата причину было не отличить от пустой выдачи.
            '   иначе    — связь с площадкой модели.
            If Q("mailto").Length > 0 Then
                Response.Write(ChatMail.Diagnose(Q("mailto")))
            ElseIf Q("city").Length > 0 Then
                Response.Write(ChatHotelSearch.Diagnose(Q("city"), Q("place"),
                                                        Q("checkin"), Q("checkout")))
            Else
                Response.Write(CloudChatAgent.Diagnose(Q("q")))
            End If
            Response.End()
            Return
        End If
    End Sub

    ''' <summary>Параметр адреса; Nothing превращается в пустую строку.</summary>
    ''' <summary>
    ''' Вопрос, с которым человек пришёл на страницу: /chat?q=... Подставляется прямо в
    ''' поле ввода, отправляет его человек сам — спрашивать модель без нажатия нельзя,
    ''' обращение к ней платное.
    '''
    ''' Длина ограничена: в поле приезжает чужая строка, и незачем позволять набивать
    ''' страницу килобайтами через адрес.
    ''' </summary>
    Protected ReadOnly Property StartQuestion As String
        Get
            Dim value As String = Q("q").Trim()

            If value.Length > 300 Then
                value = value.Substring(0, 300)
            End If

            Return value
        End Get
    End Property

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function

    ''' <summary>Экранирование для разметки — общее с остальным сайтом.</summary>
    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function
End Class
