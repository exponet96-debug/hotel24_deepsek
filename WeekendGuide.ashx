<%@ WebHandler Language="VB" Class="WeekendGuideHandler" %>

Imports System
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Отдаёт статью «Чем заняться в выходные» для страницы города — см. WeekendGuide.
'''
''' Принимает ТОЛЬКО номер города: ?c=. Страница выходных есть у любого города
''' справочника (/{city2}/{city_id}/weekend), поэтому списка разрешённых городов тут
''' нет. Нет сохранённой статьи — всегда идём к модели (решение владельца), суточного
''' потолка больше нет. Название берётся по нему из базы: пустить в задание
''' модели строку из адреса запроса значило бы отдать ей перо любому, кто этот адрес
''' наберёт (то же правило, что у StreetGuide.ashx).
'''
''' Обращаться надо строчными буквами — /weekendguide.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
'''
''' Ответ — кусок разметки, который страница кладёт в блок статьи. Пусто (204) значит
''' «пока показывать нечего»: города нет, модель не ответила или статью прямо сейчас
''' пишет соседний запрос. Страница в этом случае оставляет свою заглушку, а текст
''' появится на следующем заходе.
'''
''' Запрос сюда идёт только при ПЕРВОМ открытии страницы — когда статьи ещё нет ни в
''' памяти, ни в базе. Написанную один раз статью страница дальше отдаёт сервером сама
''' (WeekendGuide.Stored), и до ручки дело не доходит.
''' </summary>
Public Class WeekendGuideHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        ' Только GET: ручка ничего не меняет на стороне посетителя, а POST сюда приходил бы
        ' только по ошибке.
        If Not String.Equals(context.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.ContentType = "text/plain"
            context.Response.Write("GET only.")
            Return
        End If

        Dim cityId As Integer

        If Not Integer.TryParse(context.Request.QueryString("c"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, cityId) OrElse cityId <= 0 Then
            context.Response.StatusCode = 204
            Return
        End If

        ' ?cached=1 — отдать только готовое, к модели не ходить. Нужен для прогрева и
        ' проверки: так можно спросить «написано ли уже», не оплачивая написание.
        Dim cacheOnly As Boolean = String.Equals(context.Request.QueryString("cached"), "1",
                                                 StringComparison.Ordinal)

        ' ?debug=1 — вместо разметки отдаём код исхода и состояние настроек. Снаружи
        ' пустой ответ (204) одинаков для всех причин, и без этого не отличить «нет
        ' ключа» от «модель молчит». Секретов здесь нет: код исхода, имя модели и ДЛИНА
        ' ключа (та же ApiKeyLength, что у служебной страницы), сам ключ не отдаётся никогда.
        If String.Equals(context.Request.QueryString("debug"), "1", StringComparison.Ordinal) Then
            Dim status As String = ""
            Dim text As String = ""

            Try
                text = WeekendGuide.BuildWithStatus(cityId, status)
            Catch ex As Exception
                ' К последнему известному шагу ДОПИСЫВАЕМ, а не затираем его: именно шаг
                ' и говорит, где всё остановилось. Плюс класс и метод — без путей к файлам.
                Dim place As String = ""

                If ex.TargetSite IsNot Nothing Then
                    If ex.TargetSite.DeclaringType IsNot Nothing Then
                        place = " в " & ex.TargetSite.DeclaringType.Name & "." & ex.TargetSite.Name
                    Else
                        place = " в " & ex.TargetSite.Name
                    End If
                End If

                status = status & " -> exception " & ex.GetType().Name & place
            End Try

            context.Response.StatusCode = 200
            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)
            context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
            context.Response.Write("city=" & cityId.ToString(CultureInfo.InvariantCulture) & vbLf)
            context.Response.Write("status=" & status & vbLf)
            context.Response.Write("ai_enabled=" & WeekendGuide.IsEnabled().ToString().ToLowerInvariant() & vbLf)
            context.Response.Write("key_length=" & CloudChatAgent.ApiKeyLength().ToString(CultureInfo.InvariantCulture) & vbLf)
            context.Response.Write("model=" & CloudChatAgent.ModelName() & vbLf)
            context.Response.Write("markup_length=" & text.Length.ToString(CultureInfo.InvariantCulture) & vbLf)

            ' &raw=1 — ещё и сырой ответ площадки на тот же запрос. Только владельцу
            ' (OwnerAccess.IsOwnerRequest учитывает и проверочную копию на localhost): в отказе
            ' площадки бывают и внутренние адреса, и обрывки ключа. Запрос платный, поэтому
            ' только по явному требованию, а не в каждом ?debug=1.
            If String.Equals(context.Request.QueryString("raw"), "1", StringComparison.Ordinal) AndAlso
               OwnerAccess.IsOwnerRequest(context.Request) Then
                context.Response.Write(vbLf & "--- ответ площадки ---" & vbLf)

                Try
                    context.Response.Write(WeekendGuide.DiagnoseModel(cityId) & vbLf)
                Catch ex As Exception
                    context.Response.Write("отладка упала: " & ex.GetType().Name & vbLf)
                End Try
            End If

            ' &store=1 — пробная запись статьи в базу: те же самые запросы, что у обычной
            ' записи, и откат вместо подтверждения. Строки в таблице после пробы не
            ' остаётся. Только владельцу: здесь печатается полный текст отказа базы, а в
            ' нём бывают имена сервера и базы. Модель при этом не трогается — проба про
            ' запись, а не про текст.
            If String.Equals(context.Request.QueryString("store"), "1", StringComparison.Ordinal) AndAlso
               OwnerAccess.IsOwnerRequest(context.Request) Then
                context.Response.Write(vbLf & "--- проба записи в базу ---" & vbLf)

                Try
                    context.Response.Write(WeekendGuide.DiagnoseStore(cityId) & vbLf)
                Catch ex As Exception
                    context.Response.Write("проба упала: " & ex.GetType().Name & ": " & ex.Message & vbLf)
                End Try
            End If

            Return
        End If

        Dim markup As String = ""

        Try
            If cacheOnly Then
                markup = WeekendGuide.Stored(cityId)
            Else
                markup = WeekendGuide.Build(cityId)
            End If
        Catch ex As Exception
            ' Статья — содержание страницы, но не её работоспособность: сбой генерации не
            ' должен оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

        ' Не кэшировать у посетителя: статья и так лежит в памяти приложения и в базе, а
        ' ответ, застрявший в браузере, пережил бы переписывание текста.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
