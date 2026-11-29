Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Личный кабинет: /account
'''
''' В нём: какая почта и подтверждена ли она, сколько сохранено в избранном, что человек
''' недавно смотрел, пароль (задать или сменить) и выход.
'''
''' Избранное и просмотренное берутся из базы, а не из браузера: в том и смысл учётной
''' записи, чтобы они не зависели от устройства. Избранное — своя таблица (Favorites),
''' просмотренное — уже существующие уходы к партнёру (RecentViews), своей таблицы ему
''' не понадобилось.
'''
''' Три разных случая на одной странице:
'''   /account?confirm=... — переход по ссылке из письма. Его открывают и НЕ войдя (письмо
'''                          прочли в другом браузере), поэтому подтверждение разбирается
'''                          раньше проверки входа, и человеку просто говорят, что почта
'''                          подтверждена, и предлагают войти.
'''   /account?welcome=1   — только что зарегистрировался (переход из /register).
'''   /account?logout=1    — выход.
''' </summary>
Public Class AccountPage
    Inherits System.Web.UI.Page

    Protected Property Problem As String = ""
    Protected Property Notice As String = ""
    Protected Property FormKey As String = ""

    ''' <summary>Показывать ли карточку кабинета (вошёл) или только сообщение.</summary>
    Protected Property ShowCard As Boolean = False

    Protected Property AccountEmail As String = ""
    Protected Property EmailConfirmed As Boolean = False

    ''' <summary>Можно ли предлагать «отправить письмо заново» — почта на сайте настроена.</summary>
    Protected Property MailWorks As Boolean = False

    ''' <summary>Сколько карточек сохранено в избранном (dbo.Favorites).</summary>
    Protected Property FavoritesCount As Integer = 0

    ''' <summary>Последние просмотренные гостиницы — из уходов к партнёру.</summary>
    Protected Property Viewed As List(Of ViewedItem) = New List(Of ViewedItem)()

    ''' <summary>Последние заявки на письмо с подборкой — из dbo.MailRequests.</summary>
    Protected Property Mailed As List(Of MailedItem) = New List(Of MailedItem)()

    ''' <summary>Последние запросы к ИИ-помощнику — из dbo.ChatRequests.</summary>
    Protected Property Asked As List(Of ChatItem) = New List(Of ChatItem)()

    ''' <summary>Сохранённые поиски со слежением за ценой — из dbo.SavedSearches.</summary>
    Protected Property Searches As List(Of SavedSearch) = New List(Of SavedSearch)()

    ''' <summary>Сохранённые планы поездок — из dbo.TripPlans.</summary>
    Protected Property Trips As List(Of TripPlan) = New List(Of TripPlan)()

    ''' <summary>
    ''' Есть ли у записи пароль. У тех, кто завёл учётную запись через Яндекс, его нет
    ''' вовсе, и форма в кабинете у них другая: задать первый, а не сменить нынешний.
    ''' </summary>
    Protected Property HasPassword As Boolean = False

    ''' <summary>Слово, которое нужно написать, чтобы удалить учётную запись. Выбрано
    ''' так, чтобы его нельзя было набрать случайно и чтобы оно не требовало раскладки,
    ''' которой у человека может не быть.</summary>
    Protected Const EraseWord As String = "УДАЛИТЬ"

    ''' <summary>Привязан ли к записи вход через Яндекс.</summary>
    Protected Property YandexLinked As Boolean = False

    ''' <summary>
    ''' Можно ли вообще показывать раздел про Яндекс: вход настроен (есть ключи
    ''' приложения) И таблица связей доступна. Нет чего-то одного — раздела нет, потому
    ''' что ни привязать, ни отвязать мы всё равно не сможем.
    ''' </summary>
    Protected Property YandexReady As Boolean = False

    Protected Sub Page_Load(sender As Object, e As EventArgs)
        Response.AppendHeader("Cache-Control", "no-store")

        ' Запрет на выдачу — ещё и заголовком, не только тегом meta в разметке. Тег
        ' поисковик видит только там, где есть разметка, а страница отвечает и переходом
        ' (302 на /login, на /account), и у такого ответа тела нет вовсе.
        Response.AppendHeader("X-Robots-Tag", "noindex, nofollow")

        ' Выход. Переходом на /login?out=1, а не разметкой: иначе кнопка «назад» показала бы
        ' кабинет человеку, который только что вышел.
        If Request.QueryString("logout") = "1" Then
            Accounts.SignOut(Context)
            Response.Redirect("/login?out=1", True)
            Exit Sub
        End If

        FormKey = Accounts.FormToken(Context)
        MailWorks = ChatMail.IsEnabled()

        Dim code As String = If(Request.QueryString("confirm"), "")

        If code.Length > 0 Then
            Dim confirmed As AccountRow = Nothing
            Dim confirmDetail As String = ""
            Dim confirmFailure As String = Accounts.Confirm(code, confirmed, confirmDetail)

            If confirmFailure.Length > 0 Then
                Problem = confirmFailure

                If confirmDetail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                    Problem &= " (" & confirmDetail & ")"
                End If
            Else
                Notice = "Почта подтверждена."
            End If
        End If

        Dim current As AccountRow = Accounts.Current()

        If current Is Nothing Then
            ' Не вошёл. Если пришёл по ссылке из письма — сообщение уже есть, показываем его
            ' и предлагаем войти. Если просто открыл адрес — отправляем на вход.
            If Notice.Length = 0 AndAlso Problem.Length = 0 Then
                Response.Redirect("/login", True)
                Exit Sub
            End If

            Exit Sub
        End If

        AccountEmail = current.Email
        ShowCard = True

        ' Запись из базы — только она знает, подтверждена ли почта сейчас. Не ответила база
        ' (нет связи, нет прав) — показываем кабинет по одной cookie: вход от этого не
        ' зависит, а молча отдавать переход на страницу входа вошедшему человеку хуже.
        Dim detail As String = ""
        Dim stored As AccountRow = Accounts.FindById(current.Id, detail)

        If stored IsNot Nothing Then
            AccountEmail = stored.Email
            EmailConfirmed = stored.EmailConfirmed
            HasPassword = stored.PasswordHash.Length > 0
        End If

        If String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            Dim action As String = If(Request.Form("action"), "")

            If action = "resend" Then
                HandleResend(stored)
            ElseIf action = "password" Then
                HandlePassword(stored)
            ElseIf action = "unlink" Then
                HandleUnlink(stored)
            ElseIf action = "export" Then
                HandleExport(stored)
                Exit Sub
            ElseIf action = "erase" Then
                HandleErase(stored)
            End If
        End If

        ' Избранное и просмотренное — два коротких запроса, и оба только для вошедшего.
        ' Считаются ПОСЛЕ разбора формы: смена пароля на них не влияет, а вот порядок
        ' «сначала показать, потом поменять» дал бы устаревшие цифры.
        Dim favoritesDetail As String = ""

        FavoritesCount = Favorites.Count(current.Id)
        Viewed = RecentViews.Seen(current.Id, favoritesDetail)
        Mailed = MailHistory.Asked(current.Id, favoritesDetail)
        Asked = ChatHistory.Asked(current.Id, favoritesDetail)
        Searches = SavedSearches.All(current.Id, favoritesDetail)
        Trips = TripPlans.All(current.Id, favoritesDetail)

        YandexReady = YandexLogin.IsEnabled() AndAlso ExternalLogins.Usable()

        ' Спрашиваем базу только если раздел вообще будет показан. Отвязка, если она
        ' только что прошла, уже выставила False — и база ответит тем же: связи больше
        ' нет. Если же отвязать не удалось, база честно скажет, что связь на месте.
        If YandexReady AndAlso Not YandexLinked Then
            YandexLinked = ExternalLogins.Linked(current.Id, ExternalLogins.YandexProvider)
        End If

        If Request.QueryString("linked") = "1" AndAlso Notice.Length = 0 Then
            Notice = "Яндекс привязан — теперь можно входить одной кнопкой."
        End If

        If Request.QueryString("welcome") = "1" AndAlso Notice.Length = 0 Then
            If EmailConfirmed Then
                Notice = "Регистрация прошла — добро пожаловать."
            ElseIf MailWorks Then
                Notice = "Регистрация прошла. Мы отправили письмо на " & AccountEmail &
                         " — перейдите по ссылке из него, чтобы подтвердить адрес."
            Else
                Notice = "Регистрация прошла — добро пожаловать."
            End If
        End If
    End Sub

    ''' <summary>Письмо с подтверждением заново — по кнопке в кабинете.</summary>
    Private Sub HandleResend(stored As AccountRow)
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Обновите страницу и попробуйте ещё раз."
            Exit Sub
        End If

        If EmailConfirmed Then
            Notice = "Почта уже подтверждена."
            Exit Sub
        End If

        If stored Is Nothing Then
            Problem = "Отправить письмо сейчас не получилось. Попробуйте позже."
            Exit Sub
        End If

        ' Тот же потолок, что у регистрации: ручка шлёт письмо наружу, и без потолка ею
        ' можно было бы заваливать чужой ящик.
        If Not Accounts.AllowRegistration(Request) Then
            Problem = "Слишком много писем. Попробуйте через час."
            Exit Sub
        End If

        Dim failure As String = Accounts.SendConfirmLetter(stored)

        If failure.Length > 0 Then
            Problem = failure
            Exit Sub
        End If

        Notice = "Письмо отправлено на " & AccountEmail & "."
    End Sub

    ''' <summary>
    ''' Задать или сменить пароль — по форме в кабинете. Сама проверка и запись в
    ''' Accounts.ChangePassword, здесь только разбор формы и ответ человеку.
    ''' </summary>
    Private Sub HandlePassword(stored As AccountRow)
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Обновите страницу и попробуйте ещё раз."
            Exit Sub
        End If

        If stored Is Nothing Then
            Problem = "Сменить пароль сейчас не получилось. Попробуйте позже."
            Exit Sub
        End If

        Dim again As String = If(Request.Form("password2"), "")
        Dim fresh As String = If(Request.Form("password"), "")

        If Not String.Equals(fresh, again, StringComparison.Ordinal) Then
            Problem = "Пароли не совпадают."
            Exit Sub
        End If

        Dim detail As String = ""
        Dim failure As String = Accounts.ChangePassword(stored, If(Request.Form("current"), ""), fresh, detail)

        If failure.Length > 0 Then
            Problem = failure

            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        HasPassword = True
        Notice = "Пароль сохранён."
    End Sub

    ''' <summary>
    ''' Когда смотрели — словами. Время в базе московское не бывает: там UTC, как и у
    ''' всего остального времени на сайте, поэтому +3 часа. Год не пишем: раздел про
    ''' «недавно», и год в нём только мешал бы.
    ''' </summary>
    ''' <summary>
    ''' Подпись заявки на письмо: "Сочи, 14.11 — 16.11". Место (район, метро) дописывается,
    ''' если человек его называл; дат может не быть вовсе — тогда их просто нет.
    ''' </summary>
    Protected Function MailedText(item As MailedItem) As String
        If item Is Nothing Then
            Return ""
        End If

        Dim text As String = item.City

        If item.Place.Length > 0 Then
            text &= ", " & item.Place
        End If

        If item.CheckIn.Length > 0 AndAlso item.CheckOut.Length > 0 Then
            text &= ", " & item.CheckIn & " — " & item.CheckOut
        End If

        Return text
    End Function

    ''' <summary>
    ''' Какой раздел кабинета показан сейчас. Разделов семь, и показывается ровно один:
    ''' сплошная лента из всех сразу была длинной настолько, что до смены пароля
    ''' приходилось листать мимо чужих гостиниц и писем.
    '''
    ''' Без раздела в адресе открывается «недавно смотрели» — то, зачем в кабинет заходят
    ''' чаще всего; если смотреть ещё нечего, открывается учётная запись.
    '''
    ''' Раздел берётся из адреса (/account?tab=searches), а не из состояния скрипта. Отсюда
    ''' всё остальное: кабинет работает без JavaScript, адрес раздела можно сохранить в
    ''' закладках или послать себе, кнопка «назад» возвращает к предыдущему разделу, а
    ''' форма внутри раздела после отправки показывает ЕГО же, а не начало кабинета.
    ''' </summary>
    Protected ReadOnly Property CurrentTab As String
        Get
            If TabCache.Length > 0 Then
                Return TabCache
            End If

            Dim asked As String = If(Request.QueryString("tab"), "").Trim().ToLowerInvariant()

            ' Раздел, которого нет, и раздел, за которым пусто (ничего не сохранено), —
            ' это одно и то же: показываем начало кабинета. Так адрес из старой закладки
            ' не приводит на пустую страницу.
            If asked = "trips" AndAlso Trips.Count > 0 Then
                TabCache = asked
            ElseIf asked = "viewed" AndAlso Viewed.Count > 0 Then
                TabCache = asked
            ElseIf asked = "searches" AndAlso Searches.Count > 0 Then
                TabCache = asked
            ElseIf asked = "asked" AndAlso Asked.Count > 0 Then
                TabCache = asked
            ElseIf asked = "mailed" AndAlso Mailed.Count > 0 Then
                TabCache = asked
            ElseIf asked = "access" OrElse asked = "data" Then
                TabCache = asked
            ElseIf asked.Length = 0 AndAlso Viewed.Count > 0 Then
                ' Кабинет открывается на «недавно смотрели», а не на учётной записи:
                ' человек заходит сюда посмотреть, что он присмотрел, а не перечитать
                ' свою почту. Смотреть пока нечего — остаётся учётная запись.
                TabCache = "viewed"
            Else
                TabCache = "profile"
            End If

            Return TabCache
        End Get
    End Property

    ''' <summary>Разобранный раздел в пределах запроса: его спрашивает каждая строка меню
    ''' и каждый блок разметки.</summary>
    Private Property TabCache As String = ""

    ''' <summary>
    ''' Значок пункта меню — готовая разметка SVG.
    '''
    ''' Своей разметкой, а не шрифтом значков и не картинками: восемь значков в виде
    ''' шрифта — это отдельный файл на каждой странице кабинета ради восьми фигур, а
    ''' картинками они не красились бы вместе с текстом пункта. Здесь они наследуют цвет
    ''' (stroke="currentColor"), поэтому активный пункт синеет целиком, вместе со значком.
    '''
    ''' Фигуры нарочно простые, в одну-две линии: в размере 18 пикселей подробности всё
    ''' равно не видны, а разметка растёт.
    ''' </summary>
    Protected Function TabIcon(name As String) As String
        Dim body As String = ""

        Select Case name
            Case "profile"
                ' Человечек.
                body = "<circle cx=""12"" cy=""8"" r=""4""/>" &
                       "<path d=""M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7""/>"

            Case "trips"
                ' Бумажный самолётик — поездка.
                body = "<path d=""M21 3 3 10.5l7 2.5 2.5 7L21 3z""/>" &
                       "<path d=""m10 13 4-4""/>"

            Case "viewed"
                ' Глаз — что человек смотрел.
                body = "<path d=""M2 12s3.6-6 10-6 10 6 10 6-3.6 6-10 6-10-6-10-6z""/>" &
                       "<circle cx=""12"" cy=""12"" r=""2.5""/>"

            Case "searches"
                ' Ценник со стрелкой вниз — слежу за ценой.
                body = "<path d=""M3 12V4h8l9 9-8 8-9-9z""/>" &
                       "<circle cx=""7.5"" cy=""7.5"" r=""1.5""/>"

            Case "asked"
                ' Облачко разговора — тот же знак, что у помощника в шапке.
                body = "<path d=""M21 11.5a8.4 8.4 0 0 1-8.5 8.3 9 9 0 0 1-3.8-.8L3 20.5l1.6-4.3a8 8 0 0 1-1.1-4.1" &
                       "A8.4 8.4 0 0 1 12 3.2a8.4 8.4 0 0 1 9 8.3z""/>"

            Case "mailed"
                ' Конверт.
                body = "<rect x=""3"" y=""5"" width=""18"" height=""14"" rx=""2""/>" &
                       "<path d=""m3 7 9 6 9-6""/>"

            Case "access"
                ' Ключ.
                body = "<circle cx=""8"" cy=""15"" r=""4""/>" &
                       "<path d=""m11 12 9-9 2 2-2 2 2 2-3 3-2-2-2 2""/>"

            Case "data"
                ' Лист со стрелкой вниз — выгрузка и удаление.
                body = "<path d=""M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z""/>" &
                       "<path d=""M14 3v5h5""/>" &
                       "<path d=""M12 11v6m0 0-2.5-2.5M12 17l2.5-2.5""/>"

            Case "logout"
                ' Дверь со стрелкой наружу — выход.
                body = "<path d=""M10 21H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4""/>" &
                       "<path d=""m16 16 4-4-4-4""/>" &
                       "<path d=""M20 12H10""/>"

            Case Else
                Return ""
        End Select

        Return "<svg class=""account-nav-icon"" viewBox=""0 0 24 24"" fill=""none"" stroke=""currentColor"" " &
               "stroke-width=""1.7"" stroke-linecap=""round"" stroke-linejoin=""round"" " &
               "aria-hidden=""true"" focusable=""false"">" & body & "</svg>"
    End Function

    ''' <summary>Показывать ли этот раздел.</summary>
    Protected Function ShowTab(name As String) As Boolean
        Return String.Equals(CurrentTab, name, StringComparison.Ordinal)
    End Function

    ''' <summary>Подсветка пункта меню — сервером, а не скриптом: раздел он и так знает.</summary>
    Protected Function TabClass(name As String) As String
        If ShowTab(name) Then
            Return " class=""is-active"""
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Адрес, по которому форма возвращается в СВОЙ раздел. Без него отправка формы из
    ''' «Вход и пароль» показывала бы начало кабинета, и человек не увидел бы ответа на
    ''' то, что он только что сделал.
    ''' </summary>
    Protected Function TabAction() As String
        Return "/account?tab=" & CurrentTab
    End Function

    ''' <summary>
    ''' Когда поездка сохранена — словами. Год не пишем: поездки свежие, а если нет,
    ''' человек и так помнит, какой это был год.
    ''' </summary>
    Protected Function TripText(item As TripPlan) As String
        If item Is Nothing OrElse item.SavedAt = DateTime.MinValue Then
            Return ""
        End If

        Return "сохранено " & item.SavedAt.AddHours(3).ToString("d MMMM", New CultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Подпись сохранённого запроса: «Сочи, 14.11 — 16.11, двое». Дат может не быть —
    ''' тогда их просто нет, выдумывать «на любые даты» незачем.
    ''' </summary>
    Protected Function SearchText(item As SavedSearch) As String
        If item Is Nothing Then
            Return ""
        End If

        Dim text As String = item.CityName

        If item.PlaceName.Length > 0 Then
            text &= ", " & item.PlaceName
        End If

        If item.CheckIn.Length > 0 AndAlso item.CheckOut.Length > 0 Then
            text &= ", " & ShortDay(item.CheckIn) & " — " & ShortDay(item.CheckOut)
        End If

        If item.Adults > 0 Then
            ' PluralCount сам пишет и число, и слово: "2 гостя".
            text &= ", " & HotelsFormat.PluralCount(item.Adults, "гость", "гостя", "гостей")
        End If

        Return text
    End Function

    ''' <summary>Дата 2026-11-14 коротко: 14.11. Пришедшее не в том виде показываем как есть.</summary>
    Private Function ShortDay(value As String) As String
        Dim parsed As DateTime

        If DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return parsed.ToString("dd.MM", CultureInfo.InvariantCulture)
        End If

        Return value
    End Function

    ''' <summary>
    ''' Что стало с ценой. Сравниваем только цены в ОДНОЙ валюте: выдача бывает и в
    ''' рублях, и в тенге, и «было 30 000, стало 4 000» на смене валюты — не скидка, а
    ''' разные деньги.
    ''' </summary>
    Protected Function SearchPriceText(item As SavedSearch) As String
        If item Is Nothing Then
            Return ""
        End If

        If item.LastPrice <= 0 Then
            Return "цену ещё не знаем"
        End If

        Dim now As String = HotelsFormat.MoneyNumber(item.LastPrice) & " " &
                            HotelsFormat.CurrencySymbol(item.LastCurrency)

        If item.FirstPrice <= 0 OrElse
           Not String.Equals(item.FirstCurrency, item.LastCurrency, StringComparison.OrdinalIgnoreCase) Then
            Return "сейчас от " & now
        End If

        Dim difference As Double = item.LastPrice - item.FirstPrice

        If Math.Abs(difference) < 1 Then
            Return "сейчас от " & now & ", как и было"
        End If

        Dim was As String = HotelsFormat.MoneyNumber(item.FirstPrice) & " " &
                            HotelsFormat.CurrencySymbol(item.FirstCurrency)

        If difference < 0 Then
            Return "сейчас от " & now & ", было " & was & " — дешевле на " &
                   HotelsFormat.MoneyNumber(Math.Abs(difference)) & " " &
                   HotelsFormat.CurrencySymbol(item.LastCurrency)
        End If

        Return "сейчас от " & now & ", было " & was & " — дороже на " &
               HotelsFormat.MoneyNumber(difference) & " " &
               HotelsFormat.CurrencySymbol(item.LastCurrency)
    End Function

    ''' <summary>Когда последний раз проверяли цену.</summary>
    Protected Function CheckedText(item As SavedSearch) As String
        If item Is Nothing OrElse item.CheckedAt = DateTime.MinValue Then
            Return ""
        End If

        Return "проверено " & item.CheckedAt.AddHours(3).ToString("d MMMM", New CultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Подпись запроса к помощнику: что он искал и когда. Если город не распознался —
    ''' остаётся только дата, и это честнее выдуманного «по вашему запросу».
    ''' </summary>
    Protected Function AskedText(item As ChatItem) As String
        If item Is Nothing Then
            Return ""
        End If

        Dim parts As New List(Of String)

        If item.City.Length > 0 Then
            Dim place As String = item.City

            If item.Place.Length > 0 Then
                place &= ", " & item.Place
            End If

            parts.Add(place)
        End If

        If item.CheckIn.Length > 0 AndAlso item.CheckOut.Length > 0 Then
            parts.Add(item.CheckIn & " — " & item.CheckOut)
        End If

        If item.HotelsCount > 0 Then
            parts.Add(HotelsFormat.PluralHotelsCount(item.HotelsCount))
        End If

        If item.AskedAt <> DateTime.MinValue Then
            parts.Add(item.AskedAt.AddHours(3).ToString("d MMMM", New CultureInfo("ru-RU")))
        End If

        Return String.Join(" · ", parts.ToArray())
    End Function

    ''' <summary>Адрес, по которому тот же вопрос откроется в помощнике готовым.</summary>
    Protected Function AskedLink(item As ChatItem) As String
        If item Is Nothing OrElse item.Question.Length = 0 Then
            Return "/chat"
        End If

        Return "/chat?q=" & HttpUtility.UrlEncode(item.Question)
    End Function

    ''' <summary>
    ''' Ответ помощника коротко: в кабинете он нужен как напоминание, а не как чтение.
    ''' Обрезаем по границе слова и ставим многоточие — обрыв на полуслове выглядит
    ''' как брак.
    ''' </summary>
    Protected Function AskedReply(item As ChatItem) As String
        If item Is Nothing OrElse item.Reply.Length = 0 Then
            Return ""
        End If

        Dim text As String = item.Reply.Trim()

        If text.Length <= 220 Then
            Return text
        End If

        Dim cut As String = text.Substring(0, 220)
        Dim space As Integer = cut.LastIndexOf(" "c)

        If space > 150 Then
            cut = cut.Substring(0, space)
        End If

        Return cut & "…"
    End Function

    ''' <summary>Чем кончилась отправка и сколько вариантов ушло.</summary>
    Protected Function MailedResult(item As MailedItem) As String
        If item Is Nothing Then
            Return ""
        End If

        Dim parts As New List(Of String)

        If item.HotelsCount > 0 Then
            parts.Add(HotelsFormat.PluralHotelsCount(item.HotelsCount))
        End If

        parts.Add(If(item.Sent, "письмо отправлено", "отправить не удалось"))

        If item.AskedAt <> DateTime.MinValue Then
            parts.Add(item.AskedAt.AddHours(3).ToString("d MMMM", New CultureInfo("ru-RU")))
        End If

        Return String.Join(" · ", parts.ToArray())
    End Function

    Protected Function SeenText(item As ViewedItem) As String
        If item Is Nothing OrElse item.SeenAt = DateTime.MinValue Then
            Return ""
        End If

        Return item.SeenAt.AddHours(3).ToString("d MMMM", New CultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Отвязать Яндекс от учётной записи.
    '''
    ''' Единственная проверка, которой тут нельзя не быть: пароль. У записи, заведённой
    ''' через Яндекс, пароля нет вовсе, и отвязка оставила бы человека без единого способа
    ''' войти — то есть без учётной записи, хотя он просил не этого.
    ''' </summary>
    Private Sub HandleUnlink(stored As AccountRow)
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Обновите страницу и попробуйте ещё раз."
            Exit Sub
        End If

        If Not HasPassword Then
            Problem = "Сначала задайте пароль — иначе входить будет нечем."
            Exit Sub
        End If

        If stored Is Nothing Then
            Problem = "Отвязать сейчас не получилось. Попробуйте позже."
            Exit Sub
        End If

        Dim detail As String = ""

        If Not ExternalLogins.Unlink(stored.Id, ExternalLogins.YandexProvider, detail) Then
            Problem = "Отвязать сейчас не получилось. Попробуйте позже."

            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        YandexLinked = False
        Notice = "Яндекс отвязан."
    End Sub

    ''' <summary>
    ''' Отдать человеку всё, что сайт о нём знает, файлом. Ответ обрывается здесь же:
    ''' дальше идти незачем, это не страница, а файл.
    ''' </summary>
    Private Sub HandleExport(stored As AccountRow)
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Обновите страницу и попробуйте ещё раз."
            Exit Sub
        End If

        If stored Is Nothing Then
            Problem = "Выгрузить сейчас не получилось. Попробуйте позже."
            Exit Sub
        End If

        Response.Clear()
        Response.ContentType = "application/json; charset=utf-8"
        Response.ContentEncoding = System.Text.Encoding.UTF8
        Response.AppendHeader("Content-Disposition", "attachment; filename=hotel24-account.json")
        Response.Write(AccountErase.Export(stored))
        Context.ApplicationInstance.CompleteRequest()
    End Sub

    ''' <summary>
    ''' Удалить учётную запись. Нажатия мало: действие необратимое, и человек должен
    ''' написать слово подтверждения — случайно его не набирают.
    ''' </summary>
    Private Sub HandleErase(stored As AccountRow)
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Обновите страницу и попробуйте ещё раз."
            Exit Sub
        End If

        Dim word As String = If(Request.Form("confirm"), "").Trim().ToUpperInvariant()

        If word <> EraseWord Then
            Problem = "Чтобы удалить учётную запись, напишите в поле слово " & EraseWord & "."
            Exit Sub
        End If

        If stored Is Nothing Then
            Problem = "Удалить сейчас не получилось. Попробуйте позже."
            Exit Sub
        End If

        Dim detail As String = ""
        Dim failure As String = AccountErase.EraseAll(stored, detail)

        If failure.Length > 0 Then
            Problem = failure

            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        ' Записи больше нет — отметка входа тоже должна исчезнуть, иначе человек увидит
        ' кабинет записи, которой уже не существует.
        Accounts.SignOut(Context)
        Response.Redirect("/login?erased=1", True)
    End Sub

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Личный кабинет", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
