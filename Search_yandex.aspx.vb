Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web
Imports System.Web.UI.WebControls
Imports HotelsApp

''' <summary>
''' Полноценный поиdddddddddddddddddск отелей: результаты Яндекс Путешествий (через форму SearchForm.ascx)
''' и локальный поиск по координатам/фильтрам (сайдбар). Вся общая логика (БД, форматирование,
''' клиент API) — в App_Code/HotelsCommon.vb (классы HotelsDb, HotelsFormat, YandexTravelClient).
'''
''' У стран, которые ведём через Островок (их список — в HotelsDb.UsesOstrovokFeed),
''' живой поиск уходит не в Яндекс, а в их API — см. TryHandleOstrovokSearch. Выдача ложится
''' в тот же YandexResults и дальше живёт по тем же правилам (FinishLiveSearch), поэтому
''' разметка карточек, сайдбар, сортировка и пагинация у обоих партнёров одни.
''' </summary>
''' <summary>
''' Список опций фильтра (звёзды/типы), зафиксированный по первой выдаче конкретного поиска —
''' хранится в Session, чтобы дальнейшая фильтрация не пересчитывала и не "плавала".
''' </summary>
Public Class YandexFilterOptionsCache
    Public Property Stars As List(Of Integer)
    Public Property Types As List(Of String)
End Class

Public Class SearchPage
    Inherits System.Web.UI.Page

    ' Абсолютный (root-relative) путь /online — фактический файл переименован в
    ' Search_yandex.aspx, но снаружи страница открывается через friendly-URL rewrite
    ' /online (см. web.config). Относительный "Search_yandex.aspx?..." тут не годится:
    ' если когда-нибудь появится вложенный pretty-путь (как у Landing.aspx), он резолвился
    ' бы неправильно — используем тот же паттерн, что и Landing.aspx.CanonicalPath().
    Private Const SelfPage As String = "/online"
    ''' <summary>
    ''' Сколько гостиниц в одной порции выдачи — и первой, которую отдаёт страница, и
    ''' каждой следующей, которую дописывает прокрутка. Двадцать: решение владельца.
    '''
    ''' Два числа, а не одно, потому что ветки выдачи две и независимы: PageSize режет
    ''' список bigdata (и Островка), YandexPageSize — живой поиск Яндекса. Держать их
    ''' равными никто не обязывает, но разъехавшись они дали бы на одной странице порции
    ''' разного размера, а скелетоны в скрипте рисуются по одному числу (ENDLESS_BATCH в
    ''' Search_yandex.aspx) — поэтому меняются вместе.
    '''
    ''' На самом запросе к партнёру это не отражается: оба числа — только нарезка уже
    ''' полученного списка (Skip/Take ниже).
    ''' </summary>
    Private Const PageSize As Integer = 20
    Private Const YandexPageSize As Integer = 20
    ' Порог для чекбокса "Центр города" в фильтре "Расположение" — отель считается "в центре",
    ' если он не дальше этого расстояния от точки поиска (h.DistanceKm).
    Private Const CityCenterRadiusKm As Double = 3.0

    Private Shared ReadOnly StateKeys As String() = {
        "lat", "lng", "radius", "minstars", "type", "pricemin", "pricemax", "minrating", "sort", "page",
        "yq", "checkin", "checkout", "adults", "children_ages", "ya", "ypage", "debug", "street_id", "ysort", "loc",
        "ts", "sig", "metro", "district", "beach", "city_id", "center", "cur", "top_hotel"
    }

    ' ---- Данные для разметки: локальный поиск ----
    Protected HasSearched As Boolean = False
    Protected ResolvedStreetName As String = ""
    Protected ResolvedCityName As String = ""
    ' Для GetResultsHeading() — когда показана эта, а не Yandex-ветка (см. YandexSearched).
    Protected LocalTotalCount As Integer = 0
    Protected CurrentPageNumber As Integer = 1
    Protected TotalPagesCount As Integer = 1
    Protected HasPrevPage As Boolean = False
    Protected HasNextPage As Boolean = False
    Protected PrevPageUrl As String = "#"
    Protected NextPageUrl As String = "#"
    Protected AvailableTypes As New List(Of String)
    ' Форма поиска отправлена (скрытое поле "ya"), но место не указано ни текстом, ни
    ' координатами — см. HandleYandexSearch. "" — напоминать не нужно.
    Protected LocationReminderMessage As String = ""

    ' ---- Данные для блока живого поиска: Яндекс Путешествия или Островок ----
    ' Имена полей остались яндексовскими (YandexResults, YandexSearched и т.д.): выдача у
    ' обоих партнёров одна и та же разметка и один и тот же набор состояний, а переименование
    ' тридцати полей и всех их упоминаний в разметке ничего бы не прояснило. Какой партнёр
    ' наполнил выдачу, говорит OstrovokSearched.
    Protected YandexResults As New List(Of YandexHotel)
    ' Снимок YandexResults до постфильтрации по питанию (см. HandleYandexSearch) — нужен
    ' отдельно от YandexResults для MealHotelCount: питание — это ИЛИ по выбранным категориям
    ' (selectedMealTypes.Any(...)), а не И, как у остальных фильтров/удобств. Если считать
    ' количество отелей на каждую опцию питания уже ПОСЛЕ применения этого же фильтра — как
    ' только выбрана одна категория, все остальные покажут 0 (в выдаче остались только отели
    ' выбранной категории) и пропадут из списка, хотя на самом деле в поиске без учёта этого
    ' конкретного фильтра они есть и добавление второй категории расширило бы, а не сузило
    ' выдачу.
    Protected YandexResultsBeforeMealFilter As New List(Of YandexHotel)
    ' То же самое, но для постфильтра по типу размещения (см. HandleYandexSearch/TypeHotelCount) —
    ' тип тоже ИЛИ по выбранным значениям (у отеля один AccommType), та же причина, что у
    ' YandexResultsBeforeMealFilter.
    Protected YandexResultsBeforeTypeFilter As New List(Of YandexHotel)
    ' Сколько отелей партнёр вернул ДО всех постфильтров сайдбара (звёзды, тип, цена, рейтинг,
    ' расположение, питание). Нужно, чтобы отличить "в этом месте и на эти даты вообще ничего
    ' нет" от "отели есть, но их отсекли выбранные фильтры": на экране это одно и то же пустое
    ' место, а делать человеку надо прямо противоположное — в первом случае менять запрос или
    ' даты, во втором снять фильтр. См. YandexFiltersCutToZero ниже.
    Protected YandexCountBeforeFilters As Integer = 0
    ' Выдача обнулилась именно фильтрами. Разметка в этом случае показывает, какими, и ставит
    ' рядом ссылку "Сбросить фильтры" — та же, что внизу сайдбара (ResetFiltersUrl), но на
    ' пустой странице её нужно иметь под рукой, а не в конце длинной колонки фильтров.
    Protected YandexFiltersCutToZero As Boolean = False
    Protected YandexSearched As Boolean = False
    Protected YandexErrorMessage As String = ""
    Protected YandexDebugJson As String = ""
    Protected ShowYandexDebug As Boolean = False
    Protected YandexNights As Integer = 1
    Protected YandexAdults As Integer = 2
    ' geo_id/даты заезда-выезда уже резолвленного поиска — переиспользуются в MapTempScript()
    ' для дозагрузки отелей с карты (MapMove.ashx) при зуме/перемещении, без повторного
    ' обращения к hotels/suggest на каждое движение карты.
    Protected YandexGeoId As Integer = 0
    Protected YandexCheckIn As String = ""
    Protected YandexCheckOut As String = ""
    ' Реальный центр текущего поиска (для текстового запроса — центр bbox выдачи Яндекса,
    ' для координатного — сами переданные lat/lng), см. HandleYandexSearch. MapTempScript()
    ' должен центрировать карту/метку по НЕМУ, а не по "сырым" Q("lat")/Q("lng") — те могут
    ' остаться от предыдущего координатного поиска (например, лендинга) в скрытых полях
    ' формы, если пользователь потом ввёл текстом другой город (см. баг: метка ставилась
    ' на старое место, хотя сама выдача отелей была уже по новому).
    Protected YandexCenterLat As Double? = Nothing
    Protected YandexCenterLng As Double? = Nothing
    Protected YandexPageNumber As Integer = 1
    Protected YandexTotalPages As Integer = 1
    Protected YandexTotalCount As Integer = 0
    Protected YandexHasPrevPage As Boolean = False
    Protected YandexHasNextPage As Boolean = False
    Protected YandexPrevPageUrl As String = "#"
    Protected YandexNextPageUrl As String = "#"
    ' Звёзды/типы размещения, которые реально встречаются в текущей выдаче Яндекса —
    ' чекбоксы в сайдбаре строятся по этим спискам, а не по полному статичному справочнику.
    Protected AvailableYandexStars As New List(Of Integer)
    Protected AvailableYandexTypes As New List(Of String)

    Private ReadOnly QueryOverrides As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        ' Защита от ботов/перебора — см. RateLimiter в HotelsCommon.vb. Cookie выставляется
        ' первой же (даже если сам запрос будет ограничен) — иначе посетитель никогда не
        ' перешёл бы в более мягкий лимит "с UID". Проверка — раньше всего остального в
        ' Page_Load, до любых обращений к БД/API Яндекса, которые как раз и защищаем.
        RateLimiter.EnsureVisitorUidCookie(HttpContext.Current)
        If RateLimiter.IsRateLimited(HttpContext.Current) Then
            Response.Clear()
            Response.StatusCode = 429
            Response.StatusDescription = "Too Many Requests"
            Response.Headers.Add("Retry-After", "30")
            Response.ContentType = "text/plain; charset=utf-8"
            Response.Write("Слишком много запросов с этого адреса. Попробуйте через минуту.")
            HttpContext.Current.ApplicationInstance.CompleteRequest()
            Return
        End If

        ' Форма поиска отправляется методом POST: сервер проверяет значения, подписывает их
        ' и уводит редиректом на адрес с подписью (см. BuildSignedSearchUrl). Так подписанный
        ' адрес нельзя получить, просто набрав его в строке браузера, — а ссылкой на выдачу
        ' по-прежнему можно поделиться, подпись едет вместе с ней.
        ' Исключение — отправка подборки на почту: её форма тоже шлёт POST, но ищет
        ' заново не надо, адрес выдачи у неё уже свой и подписанный (см. HandleMailRequest).
        ' Без этой проверки редирект увёл бы запрос на тот же адрес, потеряв введённую почту.
        If String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) AndAlso
           String.IsNullOrEmpty(Request.Form("mail_to")) Then
            Response.Redirect(BuildSignedSearchUrl(), False)
            HttpContext.Current.ApplicationInstance.CompleteRequest()
            Return
        End If

        ' Адрес с параметрами поиска принимается только со своей подписью. Подобранный
        ' руками — на главную: подпись выдаётся лишь в ответ на отправку формы.
        If HasSearchParams() AndAlso
           Not SearchUrlSignature.IsValid(AddressOf RawQueryValue, RawQueryValue(SearchUrlSignature.ParamName)) Then
            Response.Redirect("/", False)
            HttpContext.Current.ApplicationInstance.CompleteRequest()
            Return
        End If

        ' Поиск, сделанный давно, показывать нельзя: цены и наличие мест живут недолго.
        ' Метка времени ts проставляется скриптом в момент отправки формы поиска (см.
        ' yaHandleSubmit в search-form.js) и тянется дальше по ссылкам фильтров и страниц
        ' (StateKeys). Открыли вчерашнюю вкладку и обновили — уводим на главную, пусть
        ' ищут заново.
        If IsSearchExpired() Then
            Response.Redirect("/", False)
            HttpContext.Current.ApplicationInstance.CompleteRequest()
            Return
        End If

        ' Страница сильно зависит от строки запроса (фильтры) — запрещаем браузеру/прокси
        ' отдавать закешированную версию по тому же URL, иначе после смены фильтра можно
        ' увидеть старые результаты, пока не будет "жёсткого" обновления (Ctrl+F5).
        '
        ' NoCache — да, SetNoStore — НЕТ, и это важно. no-store запрещает браузеру держать
        ' страницу у себя вовсе, и возврат по кнопке «назад» означает полную пересборку
        ' страницы с живым поиском у партнёра — несколько секунд ожидания на ровном месте.
        ' Владелец это и заметил, когда выдача стала промежуточным шагом по пути на
        ' страницу гостиницы (см. скрипт в начале Search_yandex.aspx).
        '
        ' Проверено на том же браузере, что и у людей: с no-store «назад» заставляет
        ' сервер собрать страницу заново, без него — не заставляет вовсе.
        '
        ' Защиту от старых результатов это не ослабляет. no-cache остаётся, и при обычном
        ' переходе и обновлении браузер обязан спросить сервер заново; ETag и
        ' Last-Modified страница не отдаёт, значит ответ всегда собирается с нуля. По
        ' «назад» и «вперёд» браузер показывает то, что человек только что видел сам, —
        ' это и есть правильное поведение. Устаревший же поиск отсекает проверка ts выше
        ' (IsSearchExpired): она срабатывает при настоящей перезагрузке.
        Response.Cache.SetCacheability(HttpCacheability.NoCache)
        Response.Cache.SetExpires(DateTime.UtcNow.AddDays(-1))

        ' street_id (пришедший, например, со страницы Landing.aspx через форму) резолвится в
        ' координаты + название — для этого запроса, без редиректа. Ссылки ниже унаследуют lat/lng.
        Dim streetIdRaw As String = Q("street_id")

        If Not String.IsNullOrEmpty(streetIdRaw) Then
            Dim streetId As Integer

            If Not Integer.TryParse(streetIdRaw, streetId) Then
                ShowError("Некорректный параметр street_id в адресе страницы.")
                Return
            End If

            If String.IsNullOrEmpty(Q("lat")) Then
                Dim coords As GeoPoint = HotelsDb.GetStreetCoordinates(streetId)
                If coords Is Nothing Then
                    ShowError("Улица с street_id=" & streetId & " не найдена в базе данных.")
                    Return
                End If

                QueryOverrides("lat") = coords.Latitude.ToString(CultureInfo.InvariantCulture)
                QueryOverrides("lng") = coords.Longitude.ToString(CultureInfo.InvariantCulture)
                If String.IsNullOrEmpty(Q("radius")) Then
                    QueryOverrides("radius") = "10"
                End If
                ResolvedStreetName = coords.StreetName
            Else
                Dim nameOnly As GeoPoint = HotelsDb.GetStreetCoordinates(streetId)
                If nameOnly IsNot Nothing Then
                    ResolvedStreetName = nameOnly.StreetName
                End If
            End If

            ResolvedCityName = HotelsDb.GetCityNameByStreetId(streetId)
        End If

        SearchFormControl.DefaultCityName = ResolvedCityName
        SearchFormControl.DefaultLocationName = ResolvedStreetName
        ' "loc" — описание места ("центр Москвы" и т.п.), переданное формой поиска с другой
        ' страницы (см. SearchForm.ascx, hidden-поле "loc"). Своего street_id тут может не быть
        ' вовсе (пришли с городского лендинга по координатам), так что без "loc" поле "Куда
        ' поедете?" на этой странице осталось бы пустым.
        SearchFormControl.DefaultDestinationText = Q("loc")

        ' Текущие фильтры и сортировка уезжают вместе с формой поиска скрытыми полями —
        ' иначе новый поиск сбрасывал бы весь выбор слева (см. CarriedFilterParamNames).
        ' GetValues, а не Q(): звёзды, тип, удобства и питание — чекбоксы, параметр в адресе
        ' повторяется. Q() вернул бы их одной строкой через запятую ("4,5"), и новый поиск
        ' уезжал бы с фильтром, которого нет ни у одного отеля (читаются они тоже через
        ' GetValues, см. ReadSelectedStars и рядом).
        For Each name As String In CarriedFilterParamNames
            Dim values As String() = Request.QueryString.GetValues(name)
            If values Is Nothing Then
                Continue For
            End If
            For Each value As String In values
                If Not String.IsNullOrEmpty(value) Then
                    SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)(name, value))
                End If
            Next
        Next

        ' Выбранное место — отдельным списком: при смене города в форме скрипт его обнулит,
        ' а звёзды и сортировку оставит (см. CarriedLocationFields в SearchForm.ascx).
        For Each name As String In CarriedLocationParamNames
            Dim locationValue As String = Q(name)
            If Not String.IsNullOrEmpty(locationValue) Then
                SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(name, locationValue))
            End If
        Next

        ' Район/метро/пляж переопределяют точку поиска, поэтому резолвятся до обоих поисков —
        ' и живого яндексовского, и локального.
        ResolveLocationFilters()

        ' Поиск через Яндекс Путешествия — независимый блок, обрабатывается всегда.
        HandleYandexSearch()

        ' Справочники места — уже от реального центра найденного города, см. метод. Если он
        ' применил выбранные район/метро/пляж, точка поиска сдвинулась — ищем заново от неё.
        ' Второй запрос к API уходит только в этом случае: когда фильтр места реально выбран.
        If RefreshLocationFiltersForSearchCenter() Then
            HandleYandexSearch(EffectiveCenterLat, EffectiveCenterLng)
        End If

        ' Город мог определиться только что — по центру найденной выдачи, см. метод выше.
        ' А карточки связаны раньше, внутри HandleYandexSearch, когда город был ещё
        ' неизвестен: ссылки в них собрались к партнёру. Для городов, где карточка должна
        ' вести на нашу страницу гостиницы (HotelsDb.UsesOwnHotelPage), пересобираем
        ' разметку.
        '
        ' Это именно перерисовка, а не повторный поиск: данные те же, к API никто не идёт,
        ' стоит она отрисовки двадцати карточек. Случай обычный — текстовый поиск «Сочи»
        ' приходит без координат, и город до выдачи взяться неоткуда.
        If YandexSearched AndAlso UsesOwnHotelPageLinks() Then
            rptYandexHotels.DataBind()
        End If

        Dim latText As String = Q("lat")
        Dim lngText As String = Q("lng")

        If String.IsNullOrEmpty(latText) OrElse String.IsNullOrEmpty(lngText) Then
            rptHotels.DataSource = Nothing
            rptHotels.DataBind()
            pnlEmpty.Visible = False
            pnlPager.Visible = False
            Return
        End If

        Dim lat As Double
        Dim lng As Double

        If Not HotelsDb.TryParseInvariant(latText, lat) OrElse Not HotelsDb.TryParseInvariant(lngText, lng) Then
            ShowError("Некорректные координаты в адресе страницы.")
            Return
        End If

        If lat < -90 OrElse lat > 90 OrElse lng < -180 OrElse lng > 180 Then
            ShowError("Широта должна быть в диапазоне от -90 до 90, долгота — от -180 до 180.")
            Return
        End If

        ' Выбран район, метро или пляж — ищем от него, а не от точки из адреса.
        If EffectiveCenterLat.HasValue AndAlso EffectiveCenterLng.HasValue Then
            lat = EffectiveCenterLat.Value
            lng = EffectiveCenterLng.Value
        End If

        Dim radius As Double
        If Not HotelsDb.TryParseInvariant(Q("radius"), radius) OrElse radius <= 0 Then
            radius = 10
        End If

        Dim filters As FilterState = ReadFiltersFromQuery()

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        HasSearched = True

        If Not YandexSearched Then
            BindResults(lat, lng, radius, filters, pageNumber)
        End If

        ' Письмо — последним делом: к этому мигу показанный список уже собран.
        HandleMailRequest()
    End Sub

    ' ---- GET-параметры и построение ссылок ----

    Protected Function Q(key As String) As String
        Dim overrideValue As String = Nothing
        If QueryOverrides.TryGetValue(key, overrideValue) Then
            Return overrideValue
        End If
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    Protected Function QH(key As String, Optional defaultValue As String = "") As String
        Dim v As String = Q(key)
        If String.IsNullOrEmpty(v) Then
            v = defaultValue
        End If
        Return HttpUtility.HtmlEncode(v)
    End Function

    Protected Function SelAttr(key As String, optionValue As String, Optional defaultValue As String = "") As String
        Dim current As String = Q(key)
        If String.IsNullOrEmpty(current) Then
            current = defaultValue
        End If
        If String.Equals(current, optionValue, StringComparison.OrdinalIgnoreCase) Then
            Return " selected=""selected"""
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Адрес кнопки помощника — просто /chat, без готового вопроса.
    '''
    ''' Раньше страница собирала вопрос по текущему поиску и отдавала его чату якорем, а
    ''' чат спрашивал его сразу. Владелец это убрал: пусть человек напишет сам. Заодно ушёл
    ''' расход на ответ модели, которого никто не просил — переход по кнопке стоил денег
    ''' ещё до первого слова посетителя. То же сделано на лендинге (ChatHref в
    ''' Landing.aspx.vb).
    '''
    ''' Функция оставлена, хотя отдаёт постоянную строку: её зовут две разметки (шапка и
    ''' круглая кнопка), и когда адрес снова станет непостоянным — менять его в одном
    ''' месте, а не искать по разметке.
    ''' </summary>
    Protected Function ChatHref() As String
        Return "/chat"
    End Function

    Protected Function ChatButtonVisible() As Boolean
        Return ChatAccess.ShowEntryButton(Request)
    End Function

    ''' <summary>
    ''' Последний день, когда промокод Яндекс Путешествий ещё имеет смысл показывать:
    ''' скидка даётся на проживание в 2027 году. Срок совпадает с HotelsFormat.PromoCodeStayTo.
    ''' </summary>
    Private Shared ReadOnly YandexPromoUntil As Date = New Date(2027, 12, 31)

    ''' <summary>
    ''' Показывать ли блок с промокодом. Только когда выдачу даёт Яндекс: поиск по странам
    ''' Островка (OstrovokSearched) уходит к другому партнёру, и его промокод там не примут.
    ''' </summary>
    Protected Function ShowYandexPromo() As Boolean
        Return Not OstrovokSearched AndAlso Date.Today <= YandexPromoUntil
    End Function

    ''' <summary>
    ''' Что показано на странице — для письма. Два списка, потому что и показываются два
    ''' разных: живая выдача партнёра (MailLiveItems) и наша, из базы (MailLocalItems).
    ''' Заполняются там же, где связываются с разметкой, — чтобы в письмо ушло ровно то,
    ''' что человек видит.
    ''' </summary>
    Private MailLiveItems As List(Of YandexHotel) = Nothing
    Private MailLocalItems As List(Of Hotel) = Nothing

    ''' <summary>Итог отправки для показа под формой. Пусто — ничего не отправляли.</summary>
    Protected MailNotice As String = ""

    ''' <summary>Письмо ушло (True) или не ушло (False). Читается только с непустым MailNotice.</summary>
    Protected MailSent As Boolean = False

    ''' <summary>
    ''' Отправка показанной подборки на почту — то же, что внизу лендинга.
    '''
    ''' Зовётся последним делом, когда оба списка уже связаны: письмо собирается из того
    ''' же, что на экране. Живая выдача идёт первой — ради неё страницу и открывают.
    ''' </summary>
    Private Sub HandleMailRequest()
        If Not String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            Return
        End If

        Dim address As String = Convert.ToString(Request.Form("mail_to"))

        If String.IsNullOrEmpty(address) Then
            Return
        End If

        Dim letter As New ChatHotelSearchResult()
        letter.CityName = MailCityName()
        letter.CheckIn = YandexCheckIn
        letter.CheckOut = YandexCheckOut
        letter.Hotels = MailHotels()

        If letter.Hotels.Count = 0 Then
            MailNotice = "Отправлять нечего: на странице нет подходящих вариантов."
            Return
        End If

        Dim failure As String = ChatMail.SendResults(address, letter, "online")

        If failure.Length = 0 Then
            MailSent = True
            MailNotice = "Отправили подборку на " & address.Trim() & "."
        Else
            MailNotice = failure
        End If
    End Sub

    ''' <summary>Гостиницы для письма: сначала живая выдача, иначе — своя из базы.</summary>
    Private Function MailHotels() As List(Of YandexHotel)
        Dim result As New List(Of YandexHotel)

        If MailLiveItems IsNot Nothing AndAlso MailLiveItems.Count > 0 Then
            For Each hotel As YandexHotel In MailLiveItems
                result.Add(hotel)
            Next

            Return result
        End If

        If MailLocalItems Is Nothing Then
            Return result
        End If

        ' Переносим в тот вид, в котором письмо умеет их показать. Это НЕ BigDataHotel:
        ' здешняя выдача из базы приходит классом Hotel, и поля у него свои —
        ' PricePerNight вместо Price, GuestRating вместо Rating, а ссылки на бронирование
        ' нет вовсе (её нет и на карточках этой страницы).
        For Each item As Hotel In MailLocalItems
            Dim hotel As New YandexHotel()
            hotel.Name = item.Name
            hotel.Stars = item.Stars
            hotel.Rating = item.GuestRating
            hotel.ImageUrl = item.ImageUrl
            hotel.Latitude = item.Latitude
            hotel.Longitude = item.Longitude

            ' Цена и расстояние тут не Nullable, и ноль означает «неизвестно»: ставим
            ' только настоящие значения, иначе в письме появилось бы «0 ₽» и «в 0 км».
            If item.PricePerNight > 0 Then
                hotel.Price = item.PricePerNight
                ' Эта выдача — из нашей базы по России, цены в ней рублёвые: на карточке
                ' они и выводятся рублями ({0:C0}). Валюту ставим явно, иначе письмо
                ' показало бы сумму без знака.
                hotel.Currency = "RUB"
            End If

            If item.DistanceKm > 0 Then
                hotel.DistanceKm = item.DistanceKm
            End If

            result.Add(hotel)
        Next

        Return result
    End Function

    ''' <summary>
    ''' Можно ли показать кнопку «Следить за ценой»: человек вошёл, поиск что-то нашёл и
    ''' таблица сохранённых запросов на месте. Нет чего-то одного — кнопки нет вовсе:
    ''' кнопка, которая ответит «не получилось», хуже отсутствующей.
    ''' </summary>
    Protected ReadOnly Property CanWatchPrice As Boolean
        Get
            Return Accounts.Current() IsNot Nothing AndAlso
                   WatchCity.Length > 0 AndAlso
                   SavedSearches.TableReady()
        End Get
    End Property

    ''' <summary>Город, за ценой в котором будем следить.</summary>
    Protected ReadOnly Property WatchCity As String
        Get
            Return MailCityName()
        End Get
    End Property

    ''' <summary>Разовый ключ для ручки /searches.ashx — парный к cookie h24_fk.</summary>
    Protected ReadOnly Property WatchFormKey As String
        Get
            Return Accounts.FormToken(Context)
        End Get
    End Property

    ''' <summary>Город для шапки письма: что нашёл поиск, иначе — что набрал человек.</summary>
    Private Function MailCityName() As String
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return ResolvedCityName
        End If

        Return Q("yq")
    End Function

    Protected Function BuildUrl(overrideValues As Dictionary(Of String, String)) As String
        Dim parts As New List(Of String)()
        For Each key As String In StateKeys
            Dim value As String = Nothing
            If overrideValues IsNot Nothing AndAlso overrideValues.ContainsKey(key) Then
                value = overrideValues(key)
            Else
                value = Q(key)
            End If
            If Not String.IsNullOrEmpty(value) Then
                parts.Add(key & "=" & HttpUtility.UrlEncode(value))
            End If
        Next

        ' ytype — тип размещения для Яндекса (чекбоксы, тоже множественный параметр), тот же приём.
        Dim clearYTypes As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("ytype") AndAlso String.IsNullOrEmpty(overrideValues("ytype"))
        If Not clearYTypes Then
            For Each accommType As String In ReadSelectedYandexTypes()
                parts.Add("ytype=" & HttpUtility.UrlEncode(accommType))
            Next
        End If

        ' yflags — булевы фильтры Яндекса (wi_fi, pool, car_park, ...), тот же приём.
        Dim clearYFlags As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("yflags") AndAlso String.IsNullOrEmpty(overrideValues("yflags"))
        If Not clearYFlags Then
            For Each flag As String In ReadSelectedYandexFlags()
                parts.Add("yflags=" & HttpUtility.UrlEncode(flag))
            Next
        End If

        ' stars — звёздность чекбоксами (несколько значений), тот же приём.
        Dim clearStars As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("stars") AndAlso String.IsNullOrEmpty(overrideValues("stars"))
        If Not clearStars Then
            For Each starValue As String In ReadSelectedStars()
                parts.Add("stars=" & HttpUtility.UrlEncode(starValue))
            Next
        End If

        ' meal — питание чекбоксами (несколько значений), тот же приём.
        Dim clearMeal As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("meal") AndAlso String.IsNullOrEmpty(overrideValues("meal"))
        If Not clearMeal Then
            For Each mealKey As String In ReadSelectedMealTypes()
                parts.Add("meal=" & HttpUtility.UrlEncode(mealKey))
            Next
        End If

        Return SelfPage & "?" & String.Join("&", parts)
    End Function

    Protected Function PageUrl(pageNumber As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"page", pageNumber.ToString()}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function YandexPageUrl(pageNumber As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"ypage", pageNumber.ToString()}}
        Return BuildUrl(overrideValues)
    End Function

    ''' <summary>Ссылка на точно заданный вариант сортировки — раньше price_asc был особым
    ''' случаем (единственная ссылка "Цена", переключающая направление по повторному клику),
    ''' теперь "Сначала дешевле"/"Сначала дороже" — два отдельных пункта списка (см.
    ''' sort-panel-list/sort-dropdown-list в Search_yandex.aspx), переключать нечего.</summary>
    Protected Function SortUrl(sortKey As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"sort", sortKey}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function SortActiveClass(sortKey As String) As String
        Dim current As String = If(String.IsNullOrEmpty(Q("sort")), "distance", Q("sort"))
        Return If(current = sortKey, "sort-link active", "sort-link")
    End Function

    ''' <summary>Подпись текущего варианта сортировки для кнопки "Сортировать: ..." в шапке
    ''' списка (десктоп) — см. .sort-dropdown в Search_yandex.aspx.</summary>
    Protected Function CurrentSortLabel() As String
        Dim current As String = If(String.IsNullOrEmpty(Q("sort")), "distance", Q("sort"))
        Select Case current
            Case "stars_desc" : Return "Звёзды"
            Case "rating_desc" : Return "Оценка"
            Case "price_asc" : Return "Сначала дешевле"
            Case "price_desc" : Return "Сначала дороже"
            Case Else : Return "Расстояние"
        End Select
    End Function

    ' ---- Сортировка результатов Яндекс Путешествий (отдельный параметр ysort, не путать
    ' с "sort" у локальных результатов). Для цены/оценки — реальный запрос к API с order_by
    ' (Яндекс поддерживает это нативно). Для расстояния/звёзд, которых у API нет — пересортировка
    ' уже полученных данных на своей стороне (см. ApplyYandexSort). ----

    ''' <summary>См. комментарий у SortUrl — тот же переход с одной переключаемой ссылки
    ''' "Цена" на два отдельных пункта "Сначала дешевле"/"Сначала дороже".</summary>
    Protected Function YandexSortUrl(sortKey As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"ysort", sortKey}, {"ypage", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function YandexSortActiveClass(sortKey As String) As String
        Dim current As String = If(String.IsNullOrEmpty(Q("ysort")), "distance", Q("ysort"))
        Return If(current = sortKey, "sort-link active", "sort-link")
    End Function

    ''' <summary>Подпись текущего варианта сортировки для кнопки "Сортировать: ..." в шапке
    ''' списка (десктоп) — см. .sort-dropdown в Search_yandex.aspx.</summary>
    Protected Function YandexCurrentSortLabel() As String
        Dim current As String = If(String.IsNullOrEmpty(Q("ysort")), "distance", Q("ysort"))
        Select Case current
            Case "stars_desc" : Return "Звёзды"
            Case "rating_desc" : Return "Оценка"
            Case "price_asc" : Return "Сначала дешевле"
            Case "price_desc" : Return "Сначала дороже"
            Case Else : Return "Расстояние"
        End Select
    End Function

    ''' <summary>
    ''' Переводит наш ysort в order_by API Яндекса (price-asc/price-desc/rating-desc) — только
    ''' для того, что API реально умеет сортировать сам. Для "distance"/"stars_desc" возвращает
    ''' Nothing — там своей сортировки у API нет, досортировываем на своей стороне.
    ''' </summary>
    Private Function GetYandexOrderBy() As String
        Select Case Q("ysort")
            Case "price_asc"
                Return "price-asc"
            Case "price_desc"
                Return "price-desc"
            Case "rating_desc"
                Return "rating-desc"
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>
    ''' Досортировывает результаты на своей стороне для ВСЕХ вариантов сортировки — раньше для
    ''' price_asc/price_desc/rating_desc полагались на order_by в самом запросе к API (см.
    ''' GetYandexOrderBy) и ничего не делали здесь, но порядок из API не гарантирован (после
    ''' постфильтрации по звёздам/типу/цене/питанию порядок сохраняется, но сам API мог с самого
    ''' начала отсортировать не так, как ожидалось, — "сортировка по цене не работает"). order_by
    ''' в запросе всё равно оставлен как подсказка (может ускорить/улучшить сам ответ API), но
    ''' финальный порядок теперь ГАРАНТИРУЕТСЯ здесь, локально. Цена — за ночь (h.Price — цена за
    ''' весь период, см. постфильтр по цене выше), для той же согласованности, что и фильтр.
    ''' </summary>
    Private Sub ApplyYandexSort()
        Dim sortBy As String = If(String.IsNullOrEmpty(Q("ysort")), "distance", Q("ysort"))

        Select Case sortBy
            Case "stars_desc"
                YandexResults = YandexResults.OrderByDescending(Function(h) h.Stars).
                    ThenBy(Function(h) If(h.DistanceKm, Double.MaxValue)).ToList()
            Case "price_asc"
                YandexResults = YandexResults.
                    OrderBy(Function(h) If(h.Price.HasValue, h.Price.Value / YandexNights, Decimal.MaxValue)).
                    ToList()
            Case "price_desc"
                YandexResults = YandexResults.
                    OrderByDescending(Function(h) If(h.Price.HasValue, h.Price.Value / YandexNights, Decimal.MinValue)).
                    ToList()
            Case "rating_desc"
                YandexResults = YandexResults.OrderByDescending(Function(h) If(h.Rating, 0.0)).ToList()
            Case Else ' "distance" по умолчанию
                YandexResults = YandexResults.OrderBy(Function(h) If(h.DistanceKm, Double.MaxValue)).ToList()
        End Select

        PinTopHotel()
    End Sub

    ''' <summary>
    ''' Гостиница, со страницы которой пришёл этот поиск: её ставим первой.
    ''' 
    ''' Откуда берётся. Форма поиска на странице гостиницы (HotelPage.aspx) кладёт её
    ''' hotel_id в скрытое поле top_hotel. Человек искал, стоя на этой гостинице, — значит
    ''' ответ на его вопрос «а есть ли в ней места на эти даты» должен быть первым, а не
    ''' где-то в середине списка.
    '''
    ''' В подпись адреса (SearchUrlSignature.SignedParamNames) параметр не входит намеренно:
    ''' он ничего не спрашивает у партнёра и ничего не стоит — только меняет порядок уже
    ''' полученного. Так же не подписаны фильтры и сортировка.
    ''' </summary>
    Protected ReadOnly Property TopHotelId As String
        Get
            Dim raw As String = If(Q("top_hotel"), "").Trim()

            ' Длину ограничиваем, чтобы в запрос к базе (см. AddUnavailableTopHotel) не ушла
            ' строка произвольного размера.
            If raw.Length = 0 OrElse raw.Length > 100 Then
                Return ""
            End If

            Return raw
        End Get
    End Property

    ''' <summary>
    ''' True — гостиницу, с чьей страницы пришёл поиск, партнёр на эти сутки не отдал, и мы
    ''' показываем её первой отдельной карточкой с пометкой (см. AddUnavailableTopHotel).
    ''' </summary>
    Private TopHotelUnavailable As Boolean = False

    ''' <summary>Переставить гостиницу поиска в начало — если партнёр её вернул.</summary>
    Private Sub PinTopHotel()
        Dim id As String = TopHotelId
        If id.Length = 0 Then
            Return
        End If

        Dim index As Integer = YandexResults.FindIndex(
            Function(h) String.Equals(h.HotelId, id, StringComparison.OrdinalIgnoreCase))

        If index <= 0 Then
            Return      ' не нашлась вовсе или и так первая
        End If

        Dim hotel As YandexHotel = YandexResults(index)
        YandexResults.RemoveAt(index)
        YandexResults.Insert(0, hotel)
    End Sub

    ''' <summary>
    ''' Гостиницы поиска в выдаче нет — показываем её первой карточкой с пометкой «мест
    ''' нет». Так решил владелец, и это честнее молчания: человек искал, стоя именно на ней,
    ''' и ответ «на эти даты её нет» — тоже ответ. Иначе он искал бы её глазами по всей
    ''' выдаче и не нашёл.
    '''
    ''' Только когда фильтры сайдбара не выбраны. С фильтрами выдачу сузил сам человек, и
    ''' сказать «мест нет» было бы неправдой: места могут быть, просто гостиница не подошла
    ''' под его же условия.
    '''
    ''' Только на первой странице и только после подсчёта: в число найденных гостиница не
    ''' попадает — забронировать её на эти сутки нельзя, и считать её найденной нельзя тоже.
    '''
    ''' Данные берём из bigdata: в ответе партнёра этой гостиницы нет вовсе, а название,
    ''' снимок и адрес у нас свои.
    ''' </summary>
    Private Sub AddUnavailableTopHotel(pageItems As List(Of YandexHotel))
        Dim id As String = TopHotelId
        If id.Length = 0 OrElse YandexPageNumber <> 1 Then
            Return
        End If

        If YandexResults.Any(Function(h) String.Equals(h.HotelId, id, StringComparison.OrdinalIgnoreCase)) Then
            Return
        End If

        If ActiveFilterLabels().Count > 0 Then
            Return
        End If

        Dim found As Dictionary(Of String, BigDataHotel) =
            HotelsDb.FetchBigDataHotelsByIds(New List(Of String) From {id})

        Dim local As BigDataHotel = Nothing
        If found Is Nothing OrElse Not found.TryGetValue(id, local) OrElse local Is Nothing Then
            Return
        End If

        Dim hotel As New YandexHotel()
        hotel.HotelId = local.HotelId
        hotel.Name = local.Name
        hotel.Address = local.Address
        hotel.Stars = local.Stars
        hotel.Rating = local.Rating
        hotel.ImageUrl = local.ImageUrl
        hotel.ImageUrls = local.ImageUrls
        hotel.Latitude = local.Latitude
        hotel.Longitude = local.Longitude
        hotel.AccommType = local.TypeHotel
        hotel.LocalMatch = local

        ' Цены нет и быть не может: партнёр на эти сутки гостиницу не отдал. Ссылка ведёт к
        ' нему же — там человек посмотрит другие даты.
        hotel.Price = Nothing
        hotel.LandingUrl = HotelsFormat.EnrichBigDataHotelUrl(local.HotelUrl, ResolvedCityName)

        TopHotelUnavailable = True
        pageItems.Insert(0, hotel)
    End Sub

    ''' <summary>
    ''' Пометка на карточке гостиницы, которую партнёр на эти сутки не отдал. Для остальных
    ''' карточек — пустая строка, и ничего не рисуется.
    ''' </summary>
    Protected Function TopHotelNoteHtml(hotelIdValue As Object) As String
        If Not TopHotelUnavailable Then
            Return ""
        End If

        If Not String.Equals(Convert.ToString(hotelIdValue), TopHotelId, StringComparison.OrdinalIgnoreCase) Then
            Return ""
        End If

        Return "<span class=""hotel-top-note"">На эти даты мест нет</span>"
    End Function

    ''' <summary>
    ''' Названия фильтров, выбранных в текущем запросе, — для сообщения на пустой выдаче
    ''' (см. YandexFiltersCutToZero). Порядок тот же, что в сайдбаре. У типа размещения и
    ''' звёздности дописываем сами значения: "тип размещения" человеку ничего не говорит,
    ''' а "тип размещения: Апартаменты" сразу показывает, что снимать.
    ''' </summary>
    Protected Function ActiveFilterLabels() As List(Of String)
        Dim labels As New List(Of String)()

        Dim stars As List(Of String) = ReadSelectedStars()
        If stars.Count > 0 Then
            labels.Add("звёздность: " & String.Join(", ", stars))
        End If

        Dim types As List(Of String) = ReadSelectedYandexTypes()
        If types.Count > 0 Then
            labels.Add("тип размещения: " & String.Join(", ", types.Select(Function(t) GetAccommTypeLabel(t))))
        End If

        Dim flags As String() = Request.QueryString.GetValues("yflags")
        If flags IsNot Nothing AndAlso flags.Length > 0 Then
            labels.Add("удобства")
        End If

        If Not String.IsNullOrEmpty(Q("pricemin")) OrElse Not String.IsNullOrEmpty(Q("pricemax")) Then
            labels.Add("цена")
        End If

        If Not String.IsNullOrEmpty(Q("minrating")) Then
            labels.Add("рейтинг")
        End If

        If IsCenterCheckedBool() Then
            labels.Add("рядом центр города")
        End If

        If ReadSelectedMealTypes().Count > 0 Then
            labels.Add("питание")
        End If

        Return labels
    End Function

    Protected Function ResetFiltersUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {"pricemin", ""}, {"pricemax", ""}, {"minrating", ""}, {"page", "1"},
            {"ytype", ""}, {"yflags", ""}, {"stars", ""}, {"meal", ""}
        }
        Return BuildUrl(overrideValues)
    End Function

    Private Function ReadFiltersFromQuery() As FilterState
        Dim state As New FilterState()

        Dim minStars As Integer
        Integer.TryParse(Q("minstars"), minStars)
        state.MinStars = minStars

        state.TypeHotel = If(String.IsNullOrEmpty(Q("type")), "any", Q("type"))
        state.SortBy = If(String.IsNullOrEmpty(Q("sort")), "distance", Q("sort"))

        Dim priceMin As Double
        If HotelsDb.TryParseInvariant(Q("pricemin"), priceMin) Then
            state.PriceMin = priceMin
        End If

        Dim priceMax As Double
        If HotelsDb.TryParseInvariant(Q("pricemax"), priceMax) Then
            state.PriceMax = priceMax
        End If

        Dim minRating As Double
        If HotelsDb.TryParseInvariant(Q("minrating"), minRating) Then
            state.MinGuestRating = minRating
        End If

        Return state
    End Function

    Private Function ReadSelectedYandexTypes() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("ytype")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    ''' <summary>
    ''' Отмечен ли данный чекбокс типа размещения в текущем запросе (для checked="checked").
    ''' </summary>
    Protected Function IsYandexTypeCheckedBool(typeKey As String) As Boolean
        Dim values As String() = Request.QueryString.GetValues("ytype")
        Return values IsNot Nothing AndAlso values.Contains(typeKey)
    End Function

    Protected Function IsYandexTypeChecked(typeKey As String) As String
        Return If(IsYandexTypeCheckedBool(typeKey), " checked=""checked""", "")
    End Function

    ''' <summary>Количество гостиниц с этим типом размещения — считаем по
    ''' YandexResultsBeforeTypeFilter (снимок ДО постфильтра типа, см. HandleYandexSearch), а не
    ''' по YandexResults: у каждого отеля ровно один AccommType, а фильтр типа — ИЛИ по
    ''' выбранным типам (selectedTypesTrimmed.Any(...)) — если считать по уже отфильтрованному
    ''' списку, все типы кроме уже выбранного(-ых) всегда показали бы 0 (тот же случай, что и
    ''' у MealHotelCount выше).</summary>
    Protected Function TypeHotelCount(typeKey As String) As Integer
        Dim typeKeyTrimmed As String = typeKey.Trim()
        Return YandexResultsBeforeTypeFilter.
            Where(Function(h) String.Equals(typeKeyTrimmed, If(h.AccommType, "").Trim(), StringComparison.OrdinalIgnoreCase)).
            Count()
    End Function

    ''' <summary>Есть ли хоть одна опция "Тип размещения", которую стоит показать — тот же
    ''' приём, что у AnyAmenityFlagVisible/AnyMealOptionVisible.</summary>
    Protected Function AnyTypeOptionVisible() As Boolean
        Return TypeFilterOptions().Any(Function(t) TypeHotelCount(t) > 0 OrElse IsYandexTypeCheckedBool(t))
    End Function

    ''' <summary>
    ''' Список типов размещения для чекбоксов в сайдбаре (ключ + подпись на русском) —
    ''' соответствуют значениям параметра accomm_type у API Яндекс Путешествий.
    ''' </summary>
    Protected ReadOnly Property YandexAccommTypeOptions As Dictionary(Of String, String)
        Get
            Return HotelsDb.AccommTypeLabels
        End Get
    End Property

    ''' <summary>
    ''' Подпись на русском для ключа типа размещения (accomm_type). Если ключа нет в справочнике
    ''' (у Яндекса появился новый тип, которого мы ещё не знаем) — просто показываем ключ как есть.
    ''' </summary>
    Protected Function GetAccommTypeLabel(key As String) As String
        Return HotelsFormat.GetAccommTypeLabel(key)
    End Function

    Private Function ReadSelectedYandexFlags() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("yflags")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    Private Function ReadSelectedStars() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("stars")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    ''' <summary>
    ''' Значения для чекбоксов звёздности: встреченные в этой выдаче (AvailableYandexStars) плюс
    ''' уже выбранные — даже если отелей с такой звёздностью здесь не нашлось. Так бывает, когда
    ''' фильтр пришёл вместе с поиском (выбран на городской странице, см. CarriedFields в
    ''' Landing.aspx.vb): без этого чекбокс не нарисовался бы вовсе, и снять фильтр, который
    ''' сузил выдачу до нуля, было бы нечем. Тот же приём, что у удобств, питания и типа
    ''' размещения (там условие "count > 0 OrElse отмечено").
    ''' </summary>
    Protected Function StarFilterOptions() As List(Of Integer)
        Dim options As New List(Of Integer)(AvailableYandexStars)
        For Each raw As String In ReadSelectedStars()
            Dim value As Integer
            If Integer.TryParse(raw, value) AndAlso Not options.Contains(value) Then
                options.Add(value)
            End If
        Next
        options.Sort()
        options.Reverse()
        Return options
    End Function

    ''' <summary>
    ''' То же самое для типа размещения: типы из выдачи плюс выбранные, которых в ней не
    ''' оказалось. См. StarFilterOptions.
    ''' </summary>
    Protected Function TypeFilterOptions() As List(Of String)
        Dim options As New List(Of String)(AvailableYandexTypes)
        For Each typeKey As String In ReadSelectedYandexTypes()
            If Not options.Any(Function(t) String.Equals(t, typeKey, StringComparison.OrdinalIgnoreCase)) Then
                options.Add(typeKey)
            End If
        Next
        Return options
    End Function

    ''' <summary>
    ''' Отмечен ли данный чекбокс звёздности в текущем запросе.
    ''' </summary>
    Protected Function IsStarChecked(starValue As Integer) As String
        Dim values As String() = Request.QueryString.GetValues("stars")
        If values IsNot Nothing AndAlso values.Contains(starValue.ToString()) Then
            Return " checked=""checked"""
        End If
        Return ""
    End Function

    ''' <summary>Отмечен ли данный чекбокс булева фильтра Яндекса в текущем запросе (см. также
    ''' IsYandexFlagChecked ниже — обёртка для атрибута checked в разметке).</summary>
    Protected Function IsYandexFlagCheckedBool(flagKey As String) As Boolean
        Dim values As String() = Request.QueryString.GetValues("yflags")
        Return values IsNot Nothing AndAlso values.Contains(flagKey)
    End Function

    Protected Function IsYandexFlagChecked(flagKey As String) As String
        Return If(IsYandexFlagCheckedBool(flagKey), " checked=""checked""", "")
    End Function

    ''' <summary>
    ''' Количество гостиниц с этим удобством среди уже полученных YandexResults (см.
    ''' HandleYandexSearch) — сам API hotels/search не отдаёт удобства по каждому отелю в ответе
    ''' (флаги wi_fi/pool/... — только параметры ЗАПРОСА, фильтрация происходит на стороне
    ''' Яндекса), поэтому источник — YandexHotel.LocalMatch.Amenities (локальная таблица
    ''' bigdata.dbo.Hotels, boolean_features_json, см. BigDataHotel.Amenities и
    ''' HotelsDb.FetchBigDataHotelsByIds). У отеля без LocalMatch (не нашёлся в bigdata по
    ''' точному hotel_id) удобства неизвестны — не считается ни за, ни против. Поэтому число —
    ''' не "все гостиницы города с этим удобством", а "сколько из уже показанных на этой
    ''' странице" (может быть меньше реального, если у части отелей просто нет местного
    ''' совпадения) — дополнительных запросов к API это не требует.
    ''' </summary>
    Protected Function AmenityHotelCount(flagKey As String) As Integer
        ' Не YandexResults.Count(predicate) — у List(Of T) есть своё свойство Count без
        ' параметров, оно перекрывает LINQ-метод Enumerable.Count(predicate) (VB подставляет
        ' свойство и пытается проиндексировать Integer им же, отсюда BC32016). Where+Count() —
        ' сначала честный LINQ-метод расширения, потом уже безпараметрый Count как свойство.
        Return YandexResults.Where(Function(h) HotelHasAmenityFlag(h, flagKey)).Count()
    End Function

    ''' <summary>
    ''' Есть ли у гостиницы это удобство — по её локальному совпадению (LocalMatch.Amenities).
    '''
    ''' Ключи там из словаря своего фида, а чекбоксы сайдбара — в ключах Яндекса, и словари
    ''' эти разные: парковка у фидов зовётся has_parking, у Яндекса — car_park. Поэтому
    ''' сравниваем и напрямую, и через HotelsDb.AmenityToYandexFlag (он для этого и заведён).
    ''' Без этого удобства фида не попадали в счётчики вовсе: у белорусской выдачи (фид
    ''' Островка, serp_filters_json) весь блок "Удобства" просто не показывался, а у выдачи
    ''' Яндекса не считались гостиницы, у которых в bigdata лежит has_parking вместо car_park.
    ''' Удобства неизвестны (совпадения нет) — не считается ни за, ни против.
    ''' </summary>
    Protected Function HotelHasAmenityFlag(hotel As YandexHotel, flagKey As String) As Boolean
        If hotel Is Nothing OrElse hotel.LocalMatch Is Nothing OrElse hotel.LocalMatch.Amenities Is Nothing Then
            Return False
        End If

        For Each key As String In hotel.LocalMatch.Amenities
            If String.Equals(key, flagKey, StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If

            Dim mappedFlag As String = Nothing
            If HotelsDb.AmenityToYandexFlag.TryGetValue(key, mappedFlag) AndAlso
               String.Equals(mappedFlag, flagKey, StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
        Next

        Return False
    End Function

    ''' <summary>Есть ли хоть одна опция "Удобства", которую стоит показать (см. Search_yandex.aspx) —
    ''' ненулевой счётчик или уже выбрана в URL. Если нет ни одной — весь блок фильтра скрывается
    ''' целиком (тот же приём, что у "Тип размещения"/"Звёздность" — AvailableYandexTypes.Count > 0),
    ''' а не заголовок "Удобства" висит пустым.</summary>
    Protected Function AnyAmenityFlagVisible() As Boolean
        Return YandexFlagOptions.Keys.Any(Function(k) AmenityHotelCount(k) > 0 OrElse IsYandexFlagCheckedBool(k))
    End Function

    ''' <summary>Ключи HotelsDb.YandexFlagLabels, которые показываются в отдельной группе
    ''' "Расположение" (Search_yandex.aspx), а не в общей "Удобства" — сам ключ/API-параметр
    ''' не меняется (это по-прежнему обычные булевы флаги запроса hotels/search, см.
    ''' IsYandexFlagChecked/AmenityHotelCount — переиспользуются как есть), меняется только то,
    ''' в какой из двух чекбокс-групп сайдбара их рисуют.</summary>
    Private Shared ReadOnly LocationFlagKeys As New HashSet(Of String) From {"nearby_sea", "nearby_park", "nearby_airport"}

    ''' <summary>
    ''' Список булевых фильтров Яндекса для чекбоксов группы "Удобства" в сайдбаре (ключ + подпись
    ''' на русском) — реально передаются в запрос к hotels/search, а не постфильтрация. Без ключей
    ''' из LocationFlagKeys — те показываются отдельной группой "Расположение" (см. LocationFlagOptions).
    ''' </summary>
    Protected ReadOnly Property YandexFlagOptions As Dictionary(Of String, String)
        Get
            Return HotelsDb.YandexFlagLabels.
                Where(Function(kv) Not LocationFlagKeys.Contains(kv.Key)).
                ToDictionary(Function(kv) kv.Key, Function(kv) kv.Value)
        End Get
    End Property

    ''' <summary>Подмножество HotelsDb.YandexFlagLabels для группы "Расположение" (пляж/парк/
    ''' аэропорт рядом) — те же булевы флаги запроса hotels/search, что и "Удобства", просто
    ''' в отдельной визуальной группе (см. LocationFlagKeys).</summary>
    Protected ReadOnly Property LocationFlagOptions As Dictionary(Of String, String)
        Get
            Return HotelsDb.YandexFlagLabels.
                Where(Function(kv) LocationFlagKeys.Contains(kv.Key)).
                ToDictionary(Function(kv) kv.Key, Function(kv) kv.Value)
        End Get
    End Property

    ''' <summary>Отмечен ли чекбокс "Центр города" (постфильтр по расстоянию — см.
    ''' CityCenterRadiusKm в HandleYandexSearch) в текущем запросе.</summary>
    Protected Function IsCenterCheckedBool() As Boolean
        Return Q("center") = "1"
    End Function

    Protected Function IsCenterChecked() As String
        Return If(IsCenterCheckedBool(), " checked=""checked""", "")
    End Function

    ''' <summary>Количество гостиниц среди уже найденных (YandexResults) не дальше
    ''' CityCenterRadiusKm от точки поиска — для подписи чекбокса "Центр города".</summary>
    Protected Function CenterHotelCount() As Integer
        Return YandexResults.Where(Function(h) h.DistanceKm.HasValue AndAlso h.DistanceKm.Value <= CityCenterRadiusKm).Count()
    End Function

    ''' <summary>Есть ли хоть одна опция "Расположение" (пляж/парк/аэропорт рядом или "Центр
    ''' города"), которую стоит показать — тот же приём, что у AnyAmenityFlagVisible.</summary>
    Protected Function AnyLocationOptionVisible() As Boolean
        Return LocationFlagOptions.Keys.Any(Function(k) AmenityHotelCount(k) > 0 OrElse IsYandexFlagCheckedBool(k)) OrElse
            CenterHotelCount() > 0 OrElse IsCenterCheckedBool()
    End Function

    ''' <summary>
    ''' Питание — у hotels/search нет отдельного параметра запроса для этого (в отличие от
    ''' звёзд/типа/удобств), только свободный текст meal_type.name на каждом предложении
    ''' (top_offers[0], см. YandexHotel.MealTypeName) — поэтому это постфильтрация уже
    ''' полученной выдачи по ключевым словам в этом тексте (см. MatchesMealCategory), а не
    ''' параметр в запросе. Точные формулировки, которые реально возвращает API, не проверялись —
    ''' если после деплоя окажется, что часть предложений не распознаётся ни в одну категорию,
    ''' нужно посмотреть реальные значения meal_type.name (например, через ShowYandexDebug) и
    ''' поправить ключевые слова.
    ''' </summary>
    Protected ReadOnly Property MealTypeOptions As Dictionary(Of String, String)
        Get
            Return New Dictionary(Of String, String) From {
                {"breakfast", "Завтрак"},
                {"half_board", "Завтрак + ужин"},
                {"all_inclusive", "Всё включено"}
            }
        End Get
    End Property

    Private Function ReadSelectedMealTypes() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("meal")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    ''' <summary>Отмечен ли данный чекбокс питания в текущем запросе (см. также IsMealChecked
    ''' ниже — обёртка для атрибута checked в разметке).</summary>
    Protected Function IsMealCheckedBool(mealKey As String) As Boolean
        Dim values As String() = Request.QueryString.GetValues("meal")
        Return values IsNot Nothing AndAlso values.Contains(mealKey)
    End Function

    Protected Function IsMealChecked(mealKey As String) As String
        Return If(IsMealCheckedBool(mealKey), " checked=""checked""", "")
    End Function

    ''' <summary>
    ''' Соответствует ли свободный текст meal_type.name (например, "Завтрак включён" или
    ''' "Всё включено") выбранной категории питания. "Всё включено" проверяется первым и
    ''' исключается из "завтрак"/"завтрак + ужин" — иначе предложение all-inclusive (в тексте
    ''' которого могут упоминаться и завтрак, и ужин) засчиталось бы сразу в несколько категорий.
    ''' </summary>
    Private Function MatchesMealCategory(mealTypeName As String, category As String) As Boolean
        If String.IsNullOrEmpty(mealTypeName) Then
            Return False
        End If
        Dim text As String = mealTypeName.ToLowerInvariant()
        Dim isAllInclusive As Boolean = text.Contains("всё включ") OrElse text.Contains("все включ")

        Select Case category
            Case "all_inclusive"
                Return isAllInclusive
            Case "half_board"
                Return Not isAllInclusive AndAlso text.Contains("завтрак") AndAlso
                    (text.Contains("ужин") OrElse text.Contains("обед"))
            Case "breakfast"
                Return Not isAllInclusive AndAlso text.Contains("завтрак") AndAlso
                    Not text.Contains("ужин") AndAlso Not text.Contains("обед")
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>Количество гостиниц с этой категорией питания — считаем по
    ''' YandexResultsBeforeMealFilter (снимок ДО постфильтра питания, см. HandleYandexSearch),
    ''' а не по YandexResults: сам фильтр питания — ИЛИ по выбранным категориям, поэтому если
    ''' считать по уже отфильтрованному списку, все категории кроме уже выбранной(-ых) всегда
    ''' показали бы 0 и пропали — хотя добавление ещё одной категории должно РАСШИРЯТЬ выдачу,
    ''' а не сужать.</summary>
    Protected Function MealHotelCount(mealKey As String) As Integer
        Return YandexResultsBeforeMealFilter.Where(Function(h) MatchesMealCategory(h.MealTypeName, mealKey)).Count()
    End Function

    ''' <summary>Есть ли хоть одна опция "Питание", которую стоит показать — тот же приём,
    ''' что у AnyAmenityFlagVisible (см. выше).</summary>
    Protected Function AnyMealOptionVisible() As Boolean
        Return MealTypeOptions.Keys.Any(Function(k) MealHotelCount(k) > 0 OrElse IsMealCheckedBool(k))
    End Function

    ' ---- Локальный поиск ----

    Private Sub BindResults(lat As Double, lng As Double, radius As Double, filters As FilterState, pageNumber As Integer)
        Dim hotelsInRadius = HotelsDb.FetchHotelsInRadius(lat, lng, radius)

        AvailableTypes = hotelsInRadius.
            Where(Function(h) Not String.IsNullOrWhiteSpace(h.TypeHotel)).
            Select(Function(h) h.TypeHotel).
            Distinct(StringComparer.OrdinalIgnoreCase).
            OrderBy(Function(t) t, StringComparer.OrdinalIgnoreCase).
            ToList()

        Dim allResults = HotelsDb.ApplyFiltersAndSort(hotelsInRadius, filters)

        Dim totalCount As Integer = allResults.Count
        Dim totalPages As Integer = Math.Max(1, CInt(Math.Ceiling(totalCount / CDbl(PageSize))))

        If pageNumber > totalPages Then
            pageNumber = totalPages
        End If
        If pageNumber < 1 Then
            pageNumber = 1
        End If

        LocalTotalCount = totalCount
        CurrentPageNumber = pageNumber
        TotalPagesCount = totalPages

        Dim pageItems = allResults.Skip((pageNumber - 1) * PageSize).Take(PageSize).ToList()

        ' Тот же список — для письма «отправить подборку», см. HandleMailRequest.
        MailLocalItems = pageItems

        rptHotels.DataSource = pageItems
        rptHotels.DataBind()

        pnlEmpty.Visible = (totalCount = 0)

        If totalCount = 0 Then
            pnlPager.Visible = False
            lblPageInfo.Text = ""
        Else
            pnlPager.Visible = (totalPages > 1)
            lblPageInfo.Text = String.Format("Страница {0} из {1} · всего найдено: {2}", pageNumber, totalPages, totalCount)

            HasPrevPage = (pageNumber > 1)
            HasNextPage = (pageNumber < totalPages)
            PrevPageUrl = PageUrl(pageNumber - 1)
            NextPageUrl = PageUrl(pageNumber + 1)

            BindPageNumbers(totalPages, pageNumber)
        End If
    End Sub

    Private Sub BindPageNumbers(totalPages As Integer, currentPage As Integer)
        Const windowSize As Integer = 7
        Dim firstPage As Integer = Math.Max(1, currentPage - windowSize \ 2)
        Dim lastPage As Integer = Math.Min(totalPages, firstPage + windowSize - 1)
        firstPage = Math.Max(1, lastPage - windowSize + 1)

        Dim pageNumbers As New List(Of Object)()
        For pageNum As Integer = firstPage To lastPage
            pageNumbers.Add(New With {
                .PageNumber = pageNum,
                .IsActive = (pageNum = currentPage),
                .Url = PageUrl(pageNum)
            })
        Next

        rptPageNumbers.DataSource = pageNumbers
        rptPageNumbers.DataBind()
    End Sub

    Private Sub ShowError(message As String)
        lblError.Text = message
        lblError.Visible = True
        rptHotels.DataSource = Nothing
        rptHotels.DataBind()
        pnlEmpty.Visible = False
        pnlPager.Visible = False
        lblPageInfo.Text = ""
    End Sub

    Protected Function GetPageTitle() As String
        Dim searchedCity As String = Q("yq")
        If Not String.IsNullOrEmpty(searchedCity) Then
            Return "Гостиницы рядом с " & H(searchedCity)
        End If
        If Not String.IsNullOrEmpty(ResolvedStreetName) Then
            Return "Гостиницы рядом с " & H(ResolvedStreetName)
        End If
        ' Выбранное метро/район/пляж — выдача собрана вокруг него, и это куда понятнее
        ' безымянной "локации" ниже.
        Dim selectedPlace As String = SelectedLocationLabel()
        If Not String.IsNullOrEmpty(selectedPlace) Then
            Return "Гостиницы рядом с " & H(selectedPlace)
        End If
        Return "Гостиницы рядом с локацией"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' var temp = {...} для map-fullscreen-claude.js — опорная точка карты (широта/долгота
    ''' поиска) и подпись для её маркера-флажка. Собирается прямо здесь (не через HotelsFormat)
    ''' и выводится в разметке как есть — уже готовый безопасный JS. geoId/checkIn/checkOut/adults
    ''' заполнены только когда результаты — из живого поиска Яндекса (YandexSearched, см.
    ''' HandleYandexSearch): скрипт дозагружает отели на карте при зуме/перемещении через
    ''' MapMove.ashx (свой прокси к hotels/search, без geo_id запрос не построить), только когда
    ''' temp.geoId задан. Для локальной выдачи (bigdata) на этой же странице geoId нет — карта
    ''' просто не дозагружает при перемещении.
    '''
    ''' latitude/longitude — YandexCenterLat/Lng (реальный центр текущего поиска), а НЕ
    ''' Q("lat")/Q("lng") напрямую: при текстовом запросе (hasQuery) эти поля формы могут
    ''' остаться от предыдущего координатного поиска (например, с лендинга) и не совпадать с
    ''' городом, который пользователь только что ввёл текстом — метка на карте вставала бы на
    ''' старое место, хотя сама выдача отелей уже была бы по новому. Q("lat")/Q("lng") — только
    ''' запасной вариант для локальной (bigdata) выдачи, где YandexCenterLat не резолвится.
    ''' </summary>
    Protected Function MapTempScript() As String
        Dim location As String = ResolvedStreetName
        If String.IsNullOrEmpty(location) Then location = ResolvedCityName
        If String.IsNullOrEmpty(location) Then location = Q("yq")

        Dim mapLat As String = If(YandexCenterLat.HasValue, YandexCenterLat.Value.ToString(CultureInfo.InvariantCulture), Q("lat"))
        Dim mapLng As String = If(YandexCenterLng.HasValue, YandexCenterLng.Value.ToString(CultureInfo.InvariantCulture), Q("lng"))

        ' Источник выдачи карта обязана знать: от него зависит и куда она дозагружает
        ' метки при перемещении (MapMove.ashx, data_source), и какая цель Метрики уходит на
        ' переход по балуну (см. isLocalFeed/mapOutboundGoal в map-fullscreen-claude.js).
        ' У белорусского поиска геоидентификатора Яндекса нет вовсе, и без этой подписи
        ' дозагрузка меток просто не работала бы.
        Dim partnerName As String = If(OstrovokSearched, "ostrovok", "yandex")
        Dim dataSourceName As String = If(OstrovokSearched, "ostrovok", "yandex")

        Return "var temp = {" &
            "latitude: " & HotelsFormat.JsString(mapLat) & ", " &
            "longitude: " & HotelsFormat.JsString(mapLng) & ", " &
            "location: " & HotelsFormat.JsString(location) & ", " &
            "partner: " & HotelsFormat.JsString(partnerName) & ", " &
            "dataSource: " & HotelsFormat.JsString(dataSourceName) & ", " &
            "countryCode: " & HotelsFormat.JsString(OstrovokCountryCode) & ", " &
            "currency: " & HotelsFormat.JsString(If(OstrovokSearched, SelectedOstrovokCurrency(), "")) & ", " &
            "geoId: " & If(YandexSearched AndAlso YandexGeoId > 0, YandexGeoId.ToString(CultureInfo.InvariantCulture), "0") & ", " &
            "ownHotelPage: " & If(UsesOwnHotelPageLinks(), "true", "false") & ", " &
            "checkIn: " & HotelsFormat.JsString(YandexCheckIn) & ", " &
            "checkOut: " & HotelsFormat.JsString(YandexCheckOut) & ", " &
            "adults: " & YandexAdults.ToString(CultureInfo.InvariantCulture) & ", " &
            "accommTypeOptions: " & HotelsFormat.AccommTypeOptionsJson() & ", " &
            "flagOptions: " & HotelsFormat.YandexFlagOptionsJson() &
            "};"
    End Function


    ' ---- Поиск через Яндекс Путешествия ----

    ''' <summary>
    ''' forcedLat/forcedLng — искать от этой точки, а не по тому, что в адресе. Нужно для
    ''' второго прохода: город нашёлся по тексту запроса, от его центра подтянулись
    ''' справочники района/метро, и выбранную в них точку надо применить к выдаче (см.
    ''' Page_Load). Текстовая ветка точку не учитывает вовсе — поэтому уводим запрос на
    ''' координатную, подставив выбранное место вместо текста.
    ''' </summary>
    Private Sub HandleYandexSearch(Optional forcedLat As Double? = Nothing, Optional forcedLng As Double? = Nothing)
        Dim query As String = Q("yq")
        Dim latText As String = Q("lat")
        Dim lngText As String = Q("lng")

        Dim forcedPoint As Boolean = forcedLat.HasValue AndAlso forcedLng.HasValue
        If forcedPoint Then
            query = ""
            latText = forcedLat.Value.ToString(CultureInfo.InvariantCulture)
            lngText = forcedLng.Value.ToString(CultureInfo.InvariantCulture)
            ' Результаты первого прохода перезаписываются целиком, вместе с его ошибкой.
            YandexErrorMessage = ""
            LocationReminderMessage = ""
        End If

        Dim hasQuery As Boolean = Not String.IsNullOrEmpty(query)
        Dim hasCoords As Boolean = Not String.IsNullOrEmpty(latText) AndAlso Not String.IsNullOrEmpty(lngText)

        If Not hasQuery AndAlso Not (hasCoords AndAlso (forcedPoint OrElse Q("ya") = "1")) Then
            ' Форма поиска реально отправлена (скрытое поле "ya"), а место не указано ни текстом,
            ' ни координатами — например, с главной страницы (Default.aspx), где у формы нет
            ' запасных lat/lng, в отличие от Landing.aspx. Молча ничего не искать тут не годится —
            ' напоминаем клиенту заполнить "Куда поедете?".
            If Q("ya") = "1" Then
                LocationReminderMessage = "Пожалуйста, укажите город или регион в поле «Куда поедете?», чтобы найти отели."
            End If
            Return
        End If

        YandexSearched = True
        ShowYandexDebug = (Q("debug") = "1")

        ' Диагностика контекста места: по этим строкам видно, доехал ли выбор до выдачи
        ' (metro/district/beach в адресе), какой город взят под справочники и определился ли
        ' он по самому месту или географически — см. TryResolveLocationCityByPlace.
        If ShowYandexDebug Then
            YandexDebugJson &= "=== место поиска ===" & vbCrLf &
                "адрес: metro=" & Q("metro") & " district=" & Q("district") &
                " beach=" & Q("beach") & " city_id=" & Q("city_id") & " loc=" & Q("loc") & vbCrLf &
                "город справочников: " & NearbyCityId & " " & NearbyCityName &
                " (определён по месту: " & LocationCityResolvedByPlace & ")" & vbCrLf &
                "выбрано: " & SelectedLocationLabel() & vbCrLf & vbCrLf
        End If

        Dim checkIn As String = Q("checkin")
        Dim checkOut As String = Q("checkout")

        If String.IsNullOrEmpty(checkIn) Then
            checkIn = DateTime.Today.ToString("yyyy-MM-dd")
        End If
        If String.IsNullOrEmpty(checkOut) Then
            checkOut = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")
        End If
        YandexCheckIn = checkIn
        YandexCheckOut = checkOut

        Dim checkInDate As DateTime
        Dim checkOutDate As DateTime
        If DateTime.TryParse(checkIn, CultureInfo.InvariantCulture, DateTimeStyles.None, checkInDate) AndAlso
           DateTime.TryParse(checkOut, CultureInfo.InvariantCulture, DateTimeStyles.None, checkOutDate) Then
            Dim nights As Integer = CInt((checkOutDate - checkInDate).TotalDays)
            If nights > 0 Then
                YandexNights = nights
            End If
        End If

        Dim adults As Integer
        If Not Integer.TryParse(Q("adults"), adults) OrElse adults < 1 Then
            adults = 2
        End If
        YandexAdults = adults

        Dim childrenAges As New List(Of Integer)
        If Not String.IsNullOrEmpty(Q("children_ages")) Then
            For Each part As String In Q("children_ages").Split(","c)
                Dim age As Integer
                If Integer.TryParse(part, age) AndAlso age >= 0 AndAlso age <= 17 Then
                    childrenAges.Add(age)
                End If
            Next
        End If

        ' Даты и гости разобраны выше — они одинаковы для обоих партнёров, и ветка Островка
        ' (ниже) ими пользуется. Токен Яндекса читается уже после неё: белорусскому поиску он
        ' не нужен вовсе, и незаполненный токен не должен ронять поиск, который к Яндексу не
        ' обращается.
        If TryHandleOstrovokSearch(query, latText, lngText, checkIn, checkOut, adults, childrenAges) Then
            Return
        End If

        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If Not String.IsNullOrEmpty(oauthToken) Then
            oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End If
        If String.IsNullOrEmpty(oauthToken) Then
            YandexErrorMessage = "В web.config не задан YandexTravelOAuthToken (раздел <appSettings>)."
            Return
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Dim client As New YandexTravelClient(oauthToken, affiliateClid)

        ' Общий бюджет времени на все запросы к партнёру с этой страницы.
        '
        ' По логам сервера /online доходил до 48,9 секунды при медиане 820 мс. Поиск у
        ' Яндекса асинхронный: ответ приходит с "complete": false, и клиент опрашивает его до
        ' шести раз с паузой 1,2 секунды — на каждую страницу выдачи, а страница запрашивает
        ' выдачу до трёх раз подряд. Таймаут был только у отдельного запроса, у страницы
        ' целиком — никакого.
        '
        ' Двенадцать секунд: заметно больше обычного ответа (медиана меньше секунды), но в
        ' четыре раза меньше наблюдавшегося максимума. Человек, прождавший сорок восемь
        ' секунд, уже ушёл, и показать ему половину выдачи лучше, чем всю, но никому.
        '
        ' Бюджет общий на клиента, поэтому три вызова подряд делят его между собой.
        client.TimeBudgetMs = LiveSearchBudgetMs

        ' Удобства — реальный параметр запроса к hotels/search (&wi_fi=1 и т.п., см.
        ' HotelsDb.YandexFlagLabels), а не постфильтрация локальной БД — иначе выдача не совпадала
        ' бы с тем, что Яндекс сам считает отелями с этим удобством (bigdata.dbo.Hotels знает
        ' далеко не про все отели из выдачи, у остальных удобства просто отсутствовали бы).
        Dim selectedFlags As List(Of String) = ReadSelectedYandexFlags()

        ' Координаты предыдущего поиска (например, оставшиеся от street_id) используем как точку
        ' отсчёта ТОЛЬКО если это тот же координатный поиск (не hasQuery) — иначе, если пользователь
        ' вручную сменил город в форме, расстояния считались бы от старого, уже неактуального места.
        If hasCoords AndAlso Not hasQuery Then
            Dim knownLat As Double
            Dim knownLng As Double
            If HotelsDb.TryParseInvariant(latText, knownLat) AndAlso HotelsDb.TryParseInvariant(lngText, knownLng) Then
                YandexCenterLat = knownLat
                YandexCenterLng = knownLng
            End If
        End If

        ' Радиус последнего шага лестницы ниже — нужен за пределами ветки, для дозапроса по
        ' типу размещения (см. ниже). 0 = bbox не использовался (поиск по названию города).
        Dim typedSearchRadiusKm As Double = 0

        If hasQuery Then
            ' ---- Поиск по названию: hotels/suggest -> geo_id -> hotels/search ----
            ' Подпись "Расстояние до ..." — сразу на реально искомый город (из query), а не на
            ' старую улицу/город, оставшиеся в URL от предыдущего поиска. Раньше это обновлялось
            ' только вместе с центром bbox ниже — если API его не вернул, подпись откатывалась
            ' на безымянную "локацию", хотя название города уже известно из самого запроса.
            ResolvedStreetName = ""
            ResolvedCityName = query

            Dim geoId As Integer? = client.SuggestRegionId(query)

            If ShowYandexDebug Then
                YandexDebugJson &= "=== hotels/suggest ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
            End If

            If Not geoId.HasValue Then
                YandexErrorMessage = "Не удалось найти регион по запросу «" & query & "». Попробуйте ввести название города точнее."
                Return
            End If
            YandexGeoId = geoId.Value

            YandexResults = client.SearchHotels(geoId.Value, checkIn, checkOut, adults,
                orderBy:=GetYandexOrderBy(), childrenAges:=childrenAges, flags:=selectedFlags)

            If ShowYandexDebug Then
                YandexDebugJson &= "=== hotels/search (попытка 1): найдено " & YandexResults.Count & " ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
            End If

            ' Первая попытка часто возвращает меньше, чем есть на самом деле: у API бывает и
            ' совсем пустой ответ для валидного региона, и куцый. Поэтому при результате
            ' меньше MinResultsTarget повторяем запрос ещё раз — один, не больше: это тот же
            ' запрос к тому же региону, и дальше повторять смысла нет.
            If YandexResults.Count < MinResultsTarget Then
                If ShowYandexDebug Then
                    YandexDebugJson &= "=== Найдено меньше " & MinResultsTarget & " — повторяем запрос (попытка 2) ===" & vbCrLf
                End If

                Dim firstAttempt As List(Of YandexHotel) = YandexResults

                YandexResults = client.SearchHotels(geoId.Value, checkIn, checkOut, adults,
                    orderBy:=GetYandexOrderBy(), childrenAges:=childrenAges, flags:=selectedFlags)

                If ShowYandexDebug Then
                    YandexDebugJson &= "=== hotels/search (попытка 2): найдено " & YandexResults.Count & " ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
                End If

                ' Повтор может вернуть и меньше первого — тогда оставляем первый ответ, иначе
                ' повтор ради большего числа отелей приводил бы к меньшему.
                If firstAttempt.Count > YandexResults.Count Then
                    YandexResults = firstAttempt
                End If
            End If

            ' Своих координат поиска нет (город введён текстом) — берём центр области выдачи
            ' (bbox из ответа API) как приблизительный "центр города" для расстояния в карточках.
            ' ResolvedCityName для подписи уже выставлен выше, независимо от наличия bbox.
            If client.LastBboxCenterLat.HasValue AndAlso client.LastBboxCenterLng.HasValue Then
                YandexCenterLat = client.LastBboxCenterLat
                YandexCenterLng = client.LastBboxCenterLng
            End If
        Else
            ' ---- Поиск по координатам: город из локальной БД -> hotels/suggest -> geo_id -> hotels/search с bbox ----
            Dim lat As Double
            Dim lng As Double

            If Not HotelsDb.TryParseInvariant(latText, lat) OrElse Not HotelsDb.TryParseInvariant(lngText, lng) Then
                YandexErrorMessage = "Некорректные координаты для поиска."
                Return
            End If

            ' Выбран район, метро или пляж — ищем от него (см. ResolveLocationFilters). Он же
            ' становится точкой отсчёта расстояний в карточках: YandexCenterLat/Lng ниже.
            If EffectiveCenterLat.HasValue AndAlso EffectiveCenterLng.HasValue Then
                lat = EffectiveCenterLat.Value
                lng = EffectiveCenterLng.Value
            End If

            Dim radiusKm As Double
            If Not HotelsDb.TryParseInvariant(Q("radius"), radiusKm) OrElse radiusKm <= 0 Then
                radiusKm = 10
            End If

            Dim cityName As String = HotelsDb.GetNearbyCityName(lat, lng, radiusKm)

            ' GetNearbyCityName ищет город по ближайшей гостинице в hotels_ru, а там только
            ' российские гостиницы. Для зарубежной точки он не находит ничего, и поиск
            ' обрывался с "Не удалось определить город по координатам" — в том числе при
            ' переходе с лендинга Харбина или Пхукета, где координаты заведомо верные.
            ' Поэтому запасной путь: ближайший город из справочника городов, он не про
            ' гостиницы и знает весь мир.
            If String.IsNullOrEmpty(cityName) Then
                cityName = HotelsDb.GetNearbyCityNameFromGeoDb(lat, lng, radiusKm)
            End If

            If String.IsNullOrEmpty(cityName) Then
                YandexErrorMessage = "Не удалось определить город по координатам. Введите город вручную в поле «Куда поедете?»."
                Return
            End If

            ' Подпись "Расстояние до ..." — раньше не заполнялась в этой ветке вовсе (только
            ' street_id в Page_Load её выставляет), поэтому при поиске по координатам без своей
            ' улицы (например, "центр Москвы") карточки откатывались на безымянную "локацию",
            ' хотя город уже резолвлен здесь же. Не перезаписываем, если street_id уже задал
            ' более точную улицу/город выше в Page_Load.
            If String.IsNullOrEmpty(ResolvedCityName) Then
                ResolvedCityName = cityName
            End If

            Dim geoId As Integer? = client.SuggestRegionId(cityName)

            If ShowYandexDebug Then
                YandexDebugJson &= "=== найденный город: " & cityName & " ===" & vbCrLf
                YandexDebugJson &= "=== hotels/suggest ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
            End If

            If Not geoId.HasValue Then
                YandexErrorMessage = "Не удалось найти регион «" & cityName & "» (определён по вашим координатам)."
                Return
            End If
            YandexGeoId = geoId.Value

            Const targetHotelCount As Integer = 50

            ' Шаговый радиус — та же модель, что и у поиска по bigdata (usp_LandingHotelSearch,
            ' см. Landing.aspx.vb/BindResults): пустая выдача в маленьком радиусе — не обязательно
            ' ошибка, просто рядом мало отелей, поэтому расширяем bbox и пробуем снова, вместо
            ' того чтобы просто повторять запрос с тем же самым (фиксированным 10 км) радиусом.
            ' Останавливаемся на первом непустом результате.
            Dim radiusStepsKm As Double() = {10.0, 25.0, 50.0, 100.0}

            ' Лучшая выдача по всем шагам, а не просто последняя: шаг с большим радиусом обычно
            ' возвращает больше, но не обязан — API может ответить и куце. Отдавать при этом
            ' меньший набор, чем уже был получен, нет причин.
            Dim bestResults As New List(Of YandexHotel)

            For attemptNumber As Integer = 1 To radiusStepsKm.Length
                Dim stepRadiusKm As Double = radiusStepsKm(attemptNumber - 1)
                typedSearchRadiusKm = stepRadiusKm
                Dim bboxLatDelta As Double = stepRadiusKm / 111.0
                Dim bboxLngDelta As Double = stepRadiusKm / (111.0 * Math.Max(0.1, Math.Cos(HotelsDb.ToRadians(lat))))

                YandexResults = client.SearchHotels(geoId.Value, checkIn, checkOut, adults,
                    lat - bboxLatDelta, lng - bboxLngDelta,
                    lat + bboxLatDelta, lng + bboxLngDelta,
                    targetHotelCount, orderBy:=GetYandexOrderBy(), childrenAges:=childrenAges, flags:=selectedFlags)

                If ShowYandexDebug Then
                    YandexDebugJson &= "=== hotels/search (geo_id + bbox " & stepRadiusKm.ToString("0.0", CultureInfo.InvariantCulture) & " км, попытка " & attemptNumber & "): " &
                        "найдено " & YandexResults.Count & " ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
                End If

                If YandexResults.Count > bestResults.Count Then
                    bestResults = YandexResults
                End If

                ' Раньше выходили на первом же непустом ответе — и страница показывала, скажем,
                ' три отеля, хотя шагом дальше их нашлось бы три десятка. Теперь продолжаем,
                ' пока не наберётся MinResultsTarget.
                If YandexResults.Count >= MinResultsTarget Then Exit For

                If ShowYandexDebug AndAlso attemptNumber < radiusStepsKm.Length Then
                    YandexDebugJson &= "=== Найдено меньше " & MinResultsTarget & " — увеличиваем радиус до " & radiusStepsKm(attemptNumber).ToString("0.0", CultureInfo.InvariantCulture) & " км ===" & vbCrLf
                End If
            Next

            YandexResults = bestResults

            YandexCenterLat = lat
            YandexCenterLng = lng
        End If

        ' Тип размещения — отдельный запрос к API, уже с accomm_type. Сам фильтр применяется
        ' постфильтрацией ниже (см. FinishLiveSearch), но отфильтровать можно только то, что API
        ' успел вернуть, а возвращает он лучшие 50 отелей региона без разбора типа. Апартаментов
        ' среди них может не оказаться ни одного — и выбранный в сайдбаре тип "Апартаменты" давал
        ' пустую страницу при полусотне отелей рядом. Поэтому спрашиваем у API ровно выбранные
        ' типы отдельным запросом.
        '
        ' Именно ДОБАВЛЯЕМ к уже полученному, а не заменяем его: счётчики у чекбоксов считаются
        ' по выдаче ДО фильтра типа (YandexResultsBeforeTypeFilter/TypeHotelCount), и замена
        ' обнулила бы в сайдбаре все остальные типы — ровно то, от чего предостерегает
        ' комментарий про постфильтрацию в FinishLiveSearch. Добавление может счётчики только
        ' уточнить вверх.
        '
        ' Дубли по hotel_id отсекаем: отель выбранного типа мог попасть и в основную выдачу.
        Dim selectedTypesForApi As List(Of String) = ReadSelectedYandexTypes()
        If selectedTypesForApi.Count > 0 AndAlso YandexGeoId > 0 Then
            Dim typedResults As List(Of YandexHotel)
            If typedSearchRadiusKm > 0 AndAlso YandexCenterLat.HasValue AndAlso YandexCenterLng.HasValue Then
                ' Координатный поиск — тот же bbox, что у последнего шага лестницы радиусов,
                ' чтобы апартаменты приехали из той же местности, что и остальная выдача.
                Dim typedLatDelta As Double = typedSearchRadiusKm / 111.0
                Dim typedLngDelta As Double = typedSearchRadiusKm / (111.0 * Math.Max(0.1, Math.Cos(HotelsDb.ToRadians(YandexCenterLat.Value))))
                typedResults = client.SearchHotels(YandexGeoId, checkIn, checkOut, adults,
                    YandexCenterLat.Value - typedLatDelta, YandexCenterLng.Value - typedLngDelta,
                    YandexCenterLat.Value + typedLatDelta, YandexCenterLng.Value + typedLngDelta,
                    orderBy:=GetYandexOrderBy(), accommTypes:=selectedTypesForApi,
                    childrenAges:=childrenAges, flags:=selectedFlags)
            Else
                ' Поиск по названию города — bbox не использовался и здесь, спрашиваем регион целиком.
                typedResults = client.SearchHotels(YandexGeoId, checkIn, checkOut, adults,
                    orderBy:=GetYandexOrderBy(), accommTypes:=selectedTypesForApi,
                    childrenAges:=childrenAges, flags:=selectedFlags)
            End If

            If ShowYandexDebug Then
                YandexDebugJson &= "=== hotels/search (accomm_type=" & String.Join("|", selectedTypesForApi) & "): " &
                    "найдено " & typedResults.Count & " ===" & vbCrLf & client.LastRawResponse & vbCrLf & vbCrLf
            End If

            Dim knownHotelIds As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each known As YandexHotel In YandexResults
                If Not String.IsNullOrEmpty(known.HotelId) Then
                    knownHotelIds.Add(known.HotelId)
                End If
            Next
            For Each added As YandexHotel In typedResults
                If String.IsNullOrEmpty(added.HotelId) OrElse knownHotelIds.Add(added.HotelId) Then
                    YandexResults.Add(added)
                End If
            Next
        End If

        ' "LEFT JOIN" к bigdata.dbo.Hotels по точному совпадению hotel_id — один запрос сразу для
        ' всех результатов Яндекса. Наполняет карточки статикой (заезд/выезд, отзывы, удобства),
        ' если этот же отель нашёлся в bigdata — без отдельного блока, только обогащение карточек.
        Dim bigDataById = HotelsDb.FetchBigDataHotelsByIds(YandexResults.Select(Function(h) h.HotelId).ToList())
        For Each h As YandexHotel In YandexResults
            Dim matched As BigDataHotel = Nothing
            If Not String.IsNullOrEmpty(h.HotelId) AndAlso bigDataById.TryGetValue(h.HotelId, matched) Then
                h.LocalMatch = matched
            End If
        Next

        FinishLiveSearch()
    End Sub

    ''' <summary>
    ''' Общий хвост живого поиска: расстояния до точки поиска, список опций фильтров,
    ''' постфильтрация, сортировка, пагинация и привязка к разметке.
    '''
    ''' Вынесен из HandleYandexSearch, потому что выдача Островка (см. HandleOstrovokSearch)
    ''' кладётся в тот же YandexResults и дальше должна жить ровно по тем же правилам: одни и
    ''' те же чекбоксы сайдбара, одна и та же сортировка, одна и та же пагинация. Второй копии
    ''' этих правил быть не должно — разъедутся при первой же правке.
    ''' </summary>
    Private Sub FinishLiveSearch()
        Dim sidebarFilters As FilterState = ReadFiltersFromQuery()
        Dim yandexMinPrice As Double? = sidebarFilters.PriceMin
        Dim yandexMaxPrice As Double? = sidebarFilters.PriceMax
        Dim yandexMinRating As Double? = sidebarFilters.MinGuestRating

        If YandexCenterLat.HasValue AndAlso YandexCenterLng.HasValue Then
            For Each h As YandexHotel In YandexResults
                If h.Latitude <> 0 AndAlso h.Longitude <> 0 Then
                    h.DistanceKm = HotelsDb.HaversineDistanceKm(YandexCenterLat.Value, YandexCenterLng.Value, h.Latitude, h.Longitude)
                End If
            Next
            YandexResults = YandexResults.OrderBy(Function(h) If(h.DistanceKm, Double.MaxValue)).ToList()
        End If

        ' Определяем, какие звёзды/типы реально встречаются в этой выдаче. Считаем это только
        ' на САМОМ ПЕРВОМ запросе для данного поиска (город/даты/гости, без учёта фильтров) и
        ' сохраняем в Session — при дальнейшем применении фильтров список чекбоксов не пересчитывается
        ' и не "плавает" от выдачи к выдаче, а остаётся привязан к первой выдаче.
        Dim searchIdentityKey As String = "YandexFilterOptions:" &
            Q("yq") & "|" & Q("lat") & "|" & Q("lng") & "|" & Q("radius") & "|" &
            Q("checkin") & "|" & Q("checkout") & "|" & Q("adults")

        Dim cachedOptions = TryCast(Session(searchIdentityKey), YandexFilterOptionsCache)

        If cachedOptions Is Nothing Then
            ' Первая выдача для этого поиска — считаем и запоминаем.
            AvailableYandexStars = YandexResults.
                Select(Function(h) h.Stars).
                Distinct().
                OrderByDescending(Function(s) s).
                ToList()

            AvailableYandexTypes = YandexResults.
                Where(Function(h) Not String.IsNullOrEmpty(h.AccommType)).
                Select(Function(h) h.AccommType).
                Distinct(StringComparer.OrdinalIgnoreCase).
                ToList()

            Session(searchIdentityKey) = New YandexFilterOptionsCache With {
                .Stars = AvailableYandexStars,
                .Types = AvailableYandexTypes
            }
        Else
            ' Фильтры уже применялись для этого поиска раньше — берём список опций из первой выдачи.
            AvailableYandexStars = cachedOptions.Stars
            AvailableYandexTypes = cachedOptions.Types
        End If

        ' Сами фильтры по звёздам/типу — на своей стороне (постфильтрация уже полученной выдачи),
        ' а не параметром в запросе к API — иначе список опций в чекбоксах было бы неоткуда взять
        ' (не показывать же чекбоксы для типов, которых нет ни у одного отеля в этой выдаче).
        ' Сколько пришло от партнёра до того, как сайдбар начал резать, — см.
        ' YandexCountBeforeFilters.
        YandexCountBeforeFilters = YandexResults.Count

        Dim selectedStars As List(Of String) = ReadSelectedStars()
        If selectedStars.Count > 0 Then
            YandexResults = YandexResults.
                Where(Function(h) selectedStars.Contains(h.Stars.ToString())).
                ToList()
        End If

        ' Снимок ДО фильтра типа — см. YandexResultsBeforeTypeFilter (честные счётчики на каждый
        ' тип, раз сам фильтр — ИЛИ по значениям). После звёзд — их сужение остаётся в силе
        ' (независимое измерение, накопительно, как и должно быть).
        YandexResultsBeforeTypeFilter = YandexResults
        Dim selectedTypes As List(Of String) = ReadSelectedYandexTypes()
        If selectedTypes.Count > 0 Then
            Dim selectedTypesTrimmed = selectedTypes.Select(Function(t) t.Trim()).ToList()
            YandexResults = YandexResults.
                Where(Function(h) selectedTypesTrimmed.Any(Function(t) String.Equals(t, If(h.AccommType, "").Trim(), StringComparison.OrdinalIgnoreCase))).
                ToList()
        End If

        ' Цена — тоже постфильтрация на своей стороне (не параметр запроса к API), по той же причине,
        ' что и звёзды/тип: иначе список доступных типов/звёзд сужался бы вместе с ценой и мог
        ' насовсем "потеряться" из сайдбара, если в узком ценовом диапазоне отелей не осталось.
        ' h.Price — цена ЗА ВЕСЬ период (top_offers[0].price у hotels/search Яндекса, а не за
        ' ночь), а фильтр в сайдбаре подписан "Цена за ночь" и принимает цену за ночь — делим на
        ' YandexNights, иначе при поиске на несколько ночей фильтр сравнивал бы цену за ночь с
        ' ценой за весь период (при 3 ночах отель за 3000₽/ночь пришлось бы искать по границе 9000).
        If yandexMinPrice.HasValue Then
            Dim minPriceValue As Decimal = CDec(yandexMinPrice.Value)
            YandexResults = YandexResults.
                Where(Function(h) Not h.Price.HasValue OrElse (h.Price.Value / YandexNights) >= minPriceValue).
                ToList()
        End If
        If yandexMaxPrice.HasValue Then
            Dim maxPriceValue As Decimal = CDec(yandexMaxPrice.Value)
            YandexResults = YandexResults.
                Where(Function(h) Not h.Price.HasValue OrElse (h.Price.Value / YandexNights) <= maxPriceValue).
                ToList()
        End If

        If yandexMinRating.HasValue Then
            Dim minRatingValue As Double = yandexMinRating.Value
            YandexResults = YandexResults.
                Where(Function(h) h.Rating.HasValue AndAlso h.Rating.Value >= minRatingValue).
                ToList()
        End If

        ' "Центр города" (фильтр "Расположение") — постфильтрация по уже посчитанному расстоянию
        ' до точки поиска (h.DistanceKm, см. выше): своего параметра для этого у hotels/search
        ' нет, только фильтр по региону/bbox целиком, а не "ближе N км от центра".
        If IsCenterCheckedBool() Then
            YandexResults = YandexResults.
                Where(Function(h) h.DistanceKm.HasValue AndAlso h.DistanceKm.Value <= CityCenterRadiusKm).
                ToList()
        End If

        ' Удобства уже отфильтрованы Яндексом на уровне самого запроса hotels/search (см.
        ' selectedFlags/flags:= в HandleYandexSearch выше) — постфильтрации здесь больше не нужно.

        ' Питание — постфильтрация (см. MealTypeOptions/MatchesMealCategory): у hotels/search
        ' нет параметра запроса для этого, только свободный текст meal_type.name на предложении.
        ' Снимок ДО фильтра — см. YandexResultsBeforeMealFilter (нужен для честных счётчиков
        ' на вкладке "Питание", раз сам фильтр — ИЛИ по категориям, а не И).
        YandexResultsBeforeMealFilter = YandexResults
        Dim selectedMealTypes As List(Of String) = ReadSelectedMealTypes()
        If selectedMealTypes.Count > 0 Then
            YandexResults = YandexResults.
                Where(Function(h) selectedMealTypes.Any(Function(m) MatchesMealCategory(h.MealTypeName, m))).
                ToList()
        End If

        If ShowYandexDebug Then
            YandexDebugJson &= "=== фильтры (постфильтрация) ===" & vbCrLf &
                "stars из URL: [" & String.Join(", ", ReadSelectedStars()) & "]" & vbCrLf &
                "ytype из URL: [" & String.Join(", ", ReadSelectedYandexTypes()) & "]" & vbCrLf &
                "AccommType у отелей в этой выдаче: [" & String.Join(", ", YandexResults.Select(Function(h) "'" & h.AccommType & "'").Distinct()) & "]" & vbCrLf &
                "после всех фильтров осталось: " & YandexResults.Count & " отелей" & vbCrLf & vbCrLf
        End If

        ApplyYandexSort()

        YandexTotalCount = YandexResults.Count
        YandexTotalPages = Math.Max(1, CInt(Math.Ceiling(YandexTotalCount / CDbl(YandexPageSize))))

        If Not Integer.TryParse(Q("ypage"), YandexPageNumber) OrElse YandexPageNumber < 1 Then
            YandexPageNumber = 1
        End If
        If YandexPageNumber > YandexTotalPages Then
            YandexPageNumber = YandexTotalPages
        End If

        Dim pageItems = YandexResults.Skip((YandexPageNumber - 1) * YandexPageSize).Take(YandexPageSize).ToList()

        ' Тот же список — для письма «отправить подборку», см. HandleMailRequest. Копией, а
        ' не ссылкой: ниже в pageItems может добавиться гостиница, которой на эти сутки нет
        ' (AddUnavailableTopHotel), а в письме с подборкой ей не место.
        MailLiveItems = pageItems.ToList()

        AddUnavailableTopHotel(pageItems)

        rptYandexHotels.DataSource = pageItems
        rptYandexHotels.DataBind()

        If YandexTotalCount = 0 Then
            Dim filterNames As List(Of String) = ActiveFilterLabels()
            If YandexCountBeforeFilters > 0 AndAlso filterNames.Count > 0 Then
                ' Отели на эти даты есть — их отсекли фильтры сайдбара. Говорим об этом прямо и
                ' называем виновные: иначе страница выглядит так, будто в городе нет гостиниц,
                ' хотя в сайдбаре рядом стоят их счётчики.
                YandexFiltersCutToZero = True
                YandexErrorMessage = "Отели на эти даты есть (" & YandexCountBeforeFilters &
                    "), но под выбранные фильтры не подошёл ни один: " &
                    String.Join(", ", filterNames) & "."
            ElseIf filterNames.Count > 0 Then
                ' До постфильтров уже было пусто, но фильтры выбраны. Удобства Яндекс применяет
                ' на своей стороне (flags: в запросе hotels/search), поэтому обнулить выдачу они
                ' успевают ещё до YandexCountBeforeFilters — утверждать, что дело в фильтрах,
                ' нельзя, но и молчать о них неправильно: снять их стоит в первую очередь.
                YandexFiltersCutToZero = True
                YandexErrorMessage = "Не найдено отелей по этому запросу и датам. Возможно, дело в фильтрах: " &
                    String.Join(", ", filterNames) & "."
            Else
                YandexErrorMessage = "Не найдено отелей по этому запросу и датам."
            End If
        Else
            YandexHasPrevPage = (YandexPageNumber > 1)
            YandexHasNextPage = (YandexPageNumber < YandexTotalPages)
            YandexPrevPageUrl = YandexPageUrl(YandexPageNumber - 1)
            YandexNextPageUrl = YandexPageUrl(YandexPageNumber + 1)
            BindYandexPageNumbers(YandexTotalPages, YandexPageNumber)
        End If
    End Sub

    ' ---- Живой поиск через Островок (страны из HotelsDb.UsesOstrovokFeed) ----

    ''' <summary>Выдача на странице — из живого поиска Островка, а не Яндекса. Нужно карте
    ''' (MapTempScript) и заголовку: источник у страницы один на весь запрос.</summary>
    ''' <summary>Сколько всего ждём партнёра на этой странице — см. применение в
    ''' живом поиске Яндекса.</summary>
    Private Const LiveSearchBudgetMs As Integer = 12000

    Protected OstrovokSearched As Boolean = False

    ''' <summary>Код страны фида для этого поиска ("BY"). Карта отдаёт его в MapMove.ashx,
    ''' чтобы запрос к фиду не просматривал все страны ради bbox внутри одной.</summary>
    Protected OstrovokCountryCode As String = ""

    ''' <summary>Дети в поиске были, но ушли в запрос без них — см. TryHandleOstrovokSearch.</summary>
    Protected OstrovokChildrenIgnored As Boolean = False

    ''' <summary>
    ''' Первый ответ по странам Островка отдаётся без выдачи: сам поиск уходит вторым,
    ''' ajax-запросом (бутстрап в конце Search_yandex.aspx). Так форма, сайдбар и карта
    ''' появляются сразу, а на месте списка стоит скелетон, пока партнёр считает цены: живой
    ''' запрос к их API идёт секунды, и всё это время страница просто не отвечала. Для
    ''' Яндекса так не делаем — его выдача приходит из нашего кэша.
    ''' </summary>
    Protected OstrovokDeferred As Boolean = False

    ''' <summary>
    ''' Это и есть тот второй запрос — ему поиск делать нужно. Признак намеренно не входит ни
    ''' в StateKeys, ни в подписываемые параметры (SearchUrlSignature.SignedParamNames): он
    ''' не меняет выдачу, не должен тянуться по ссылкам фильтров и страниц (ajax добавляет
    ''' его сам, см. ajaxFetchUrl) и не участвует в подписи адреса, которым делятся.
    ''' </summary>
    Private Function IsOstrovokAjaxRequest() As Boolean
        Return Request.QueryString("ostrovok") = "1"
    End Function

    ''' <summary>
    ''' Город, страна и точка поиска для ветки Островка.
    ''' </summary>
    Private Class OstrovokSearchContext
        Public Property CityId As Integer
        Public Property CityName As String = ""
        Public Property CountryId As Integer
        Public Property Latitude As Double
        Public Property Longitude As Double
    End Class

    ''' <summary>
    ''' Относится ли этот поиск к странам Островка, и если да — от какой точки искать.
    ''' Nothing — поиск обычный, идёт в Яндекс Путешествия (это поведение по умолчанию для
    ''' всего мира, и уводить в чужой фид из-за незаполненного справочника нельзя — тот же
    ''' принцип, что в HotelsDb.UsesOstrovokFeed).
    '''
    ''' Страну определяет наш справочник городов, а не API партнёра: там же лежат и
    ''' координаты центра города, то есть один запрос по id вместо подсказок у двух API.
    ''' Текстовый запрос ("Минск") ищем по названию (HotelsDb.FindCitiesByNamePrefix),
    ''' координатный — городом по координатам, который к этому моменту уже найден для
    ''' справочников района и метро (NearbyCityId).
    ''' </summary>
    Private Function ResolveOstrovokSearchContext(query As String, latText As String, lngText As String) As OstrovokSearchContext
        Dim cityId As Integer = 0
        Dim lat As Double = 0
        Dim lng As Double = 0
        Dim hasOwnPoint As Boolean = False

        If Not String.IsNullOrEmpty(query) Then
            Dim trimmedQuery As String = query.Trim()
            Dim matches As List(Of HotelsDb.PartCityListItem) = HotelsDb.FindCitiesByNamePrefix(trimmedQuery, 5)

            ' Точное совпадение названия важнее первого в списке: по "Минск" справочник отдаёт
            ' и сам Минск, и "Минское" с "Минск-Мазовецки", а порядок там по длине названия.
            Dim best As HotelsDb.PartCityListItem = matches.FirstOrDefault(
                Function(c) String.Equals(If(c.CityName, "").Trim(), trimmedQuery, StringComparison.OrdinalIgnoreCase))
            If best Is Nothing Then
                best = matches.FirstOrDefault()
            End If

            If best IsNot Nothing Then
                cityId = best.CityId
            End If
        ElseIf HotelsDb.TryParseInvariant(latText, lat) AndAlso HotelsDb.TryParseInvariant(lngText, lng) Then
            hasOwnPoint = True
            cityId = NearbyCityId
            If cityId <= 0 Then
                Dim nearbyCity As HotelsDb.PartCityListItem =
                    HotelsDb.GetNearbyCityFromGeoDb(lat, lng, NearbyCityLookupRadiusKm)
                If nearbyCity IsNot Nothing Then
                    cityId = nearbyCity.CityId
                End If
            End If
        End If

        If cityId <= 0 Then
            Return Nothing
        End If

        Dim cityPoint As GeoPoint = HotelsDb.GetCityCenter(cityId)
        If cityPoint Is Nothing Then
            Return Nothing
        End If

        ' Решение владельца 18.12.2026: поиск /online тоже берёт гостиницы из API Островка
        ' на ВСЕХ городах России — как лендинги. Для стран Островка (UsesOstrovokFeed) всё
        ' как было: фид. Россию узнаём по ISO-коду справочника ("RU").
        If Not HotelsDb.UsesOstrovokFeed(cityPoint.CountryId) AndAlso
           Not String.Equals(HotelsDb.GetCountryIsoCode(cityPoint.CountryId), "RU", StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If

        If Not hasOwnPoint Then
            lat = cityPoint.Latitude
            lng = cityPoint.Longitude
        End If

        ' Выбран район, метро или пляж — ищем от него, как и в ветке Яндекса.
        If EffectiveCenterLat.HasValue AndAlso EffectiveCenterLng.HasValue Then
            lat = EffectiveCenterLat.Value
            lng = EffectiveCenterLng.Value
        End If

        If lat = 0 AndAlso lng = 0 Then
            Return Nothing
        End If

        Return New OstrovokSearchContext With {
            .CityId = cityId,
            .CityName = If(cityPoint.CityName, ""),
            .CountryId = cityPoint.CountryId,
            .Latitude = lat,
            .Longitude = lng
        }
    End Function

    ''' <summary>
    ''' Живой поиск через Островок. True — поиск был сделан здесь, и ветка Яндекса на этом
    ''' запросе не нужна.
    '''
    ''' Что откуда: цены, номера и питание — из живого ответа search/serp/geo (на
    ''' запрошенные даты и число гостей), всё остальное — название, адрес, звёзды,
    ''' координаты, фотографии, удобства — из нашей выгрузки фида
    ''' (HotelsDb.FetchPartnerFeedHotelsByHids) по hid. В ответе их API контента нет вовсе.
    '''
    ''' Результаты кладутся в тот же YandexResults и дальше обрабатываются общим хвостом
    ''' (FinishLiveSearch) — сайдбар, сортировка, пагинация и разметка карточек не знают,
    ''' какой из партнёров их наполнил.
    ''' </summary>
    Private Function TryHandleOstrovokSearch(query As String, latText As String, lngText As String,
                                             checkIn As String, checkOut As String,
                                             adults As Integer, childrenAges As List(Of Integer)) As Boolean
        Dim context As OstrovokSearchContext = ResolveOstrovokSearchContext(query, latText, lngText)
        If context Is Nothing Then
            Return False
        End If

        OstrovokSearched = True
        OstrovokChildrenIgnored = False
        OstrovokCountryCode = HotelsDb.OstrovokFeedCountryCode(context.CountryId)
        ' По России кода страны фида нет (её в фиде нет вовсе) — задаём ISO напрямую: им
        ' пользуется валюта выдачи и метка страны для карты.
        If String.IsNullOrEmpty(OstrovokCountryCode) AndAlso
           String.Equals(HotelsDb.GetCountryIsoCode(context.CountryId), "RU", StringComparison.OrdinalIgnoreCase) Then
            OstrovokCountryCode = "RU"
        End If

        If String.IsNullOrEmpty(ResolvedCityName) Then
            ResolvedCityName = context.CityName
        End If

        YandexCenterLat = context.Latitude
        YandexCenterLng = context.Longitude

        ' Дальше — живой запрос к партнёру, и он небыстрый. На первом (обычном) запросе
        ' страницы его не делаем вовсе: отдаём страницу со скелетоном, а выдачу приносит
        ' второй запрос с ostrovok=1 (см. OstrovokDeferred). True — ветка Яндекса не нужна,
        ' выдача этой страницы всё равно островковая.
        If Not IsOstrovokAjaxRequest() Then
            OstrovokDeferred = True
            Return True
        End If

        ' Радиус geo-запроса берётся настройкой, а не из адреса страницы: единицы, в которых
        ' его понимает их API, не подтверждены (см. OstrovokApiClient.GeoRadius), а километры
        ' страницы отправлять в неизвестных единицах — именно то, из-за чего выдача по Минску
        ' приходила пустой. Шагового расширения, как у ветки Яндекса, здесь нет намеренно:
        ' каждый шаг — отдельный запрос, а лимит частоты у них жёсткий (в ответе видно окно
        ' вида 10 запросов в минуту). Ближние гостиницы и так окажутся первыми — выдача
        ' сортируется по расстоянию.
        Dim apiRadius As Integer = OstrovokApiClient.GeoRadius()

        Dim client As New OstrovokApiClient()

        ' Каким запросом искать — настройкой OstrovokSearchEndpoint (см.
        ' OstrovokApiClient.PrefersRegionSearch). По умолчанию по точке с радиусом; "region"
        ' просит город целиком — тогда не нужно ни радиуса, ни догадок о его единицах, и
        ' гостиницы на окраине не отсекаются, но нужен region_id, а он есть не у всякого
        ' города. Выбранные район, метро или пляж на выбор пути не влияют: выдача по городу их
        ' накрывает, а ближние к выбранной точке окажутся первыми — расстояние считается от неё
        ' (YandexCenterLat/Lng выше).
        Dim regionId As Integer = 0
        If OstrovokApiClient.PrefersRegionSearch() Then
            regionId = HotelsDb.FindOstrovokRegionId(context.CityName, context.CountryId)
        End If

        Dim serp As List(Of OstrovokSerpHotel)
        If regionId > 0 Then
            serp = client.SearchSerpRegion(regionId, checkIn, checkOut,
                adults, childrenAges, OstrovokApiClient.Residency(), OstrovokApiClient.Language(), SelectedOstrovokCurrency())
        Else
            serp = client.SearchSerpGeo(
                context.Latitude, context.Longitude, apiRadius, checkIn, checkOut,
                adults, childrenAges, OstrovokApiClient.Residency(), OstrovokApiClient.Language(), SelectedOstrovokCurrency())
        End If

        ' Возраст детей уходит в guests[].children простым списком чисел. Это единственное
        ' место, где форма запроса не подтверждена присланным образцом: там этот список пуст.
        ' Поэтому при ошибке запроса с детьми повторяем его без них — с формой, которая точно
        ' принимается. Отличить отказ по детям от сетевого сбоя тут нечем, и это не страшно:
        ' в обоих случаях повтор либо даёт выдачу (тогда говорим в самой выдаче, что цены без
        ' детей), либо не даёт, и показывается ошибка. Повтор ровно один — лимит частоты
        ' запросов у них жёсткий.
        If Not String.IsNullOrEmpty(client.LastError) AndAlso childrenAges IsNot Nothing AndAlso childrenAges.Count > 0 Then
            Dim debugFirstError As String = client.LastError

            Dim retry As List(Of OstrovokSerpHotel)
            If regionId > 0 Then
                retry = client.SearchSerpRegion(regionId, checkIn, checkOut,
                    adults, New List(Of Integer)(), OstrovokApiClient.Residency(), OstrovokApiClient.Language(), SelectedOstrovokCurrency())
            Else
                retry = client.SearchSerpGeo(
                    context.Latitude, context.Longitude, apiRadius, checkIn, checkOut,
                    adults, New List(Of Integer)(), OstrovokApiClient.Residency(), OstrovokApiClient.Language(), SelectedOstrovokCurrency())
            End If

            If String.IsNullOrEmpty(client.LastError) Then
                serp = retry
                OstrovokChildrenIgnored = True
            End If

            If ShowYandexDebug Then
                YandexDebugJson &= "=== первая попытка с детьми не удалась ===" & vbCrLf &
                    debugFirstError & vbCrLf & vbCrLf
            End If
        End If

        If ShowYandexDebug Then
            YandexDebugJson &= "=== Островок: живой поиск ===" & vbCrLf &
                "город: " & context.CityName & " (city_id=" & context.CityId &
                ", country_id=" & context.CountryId & ")" & vbCrLf &
                "эндпоинт: " & If(OstrovokApiClient.PrefersRegionSearch(), "region", "geo") &
                ", region_id Островка: " & regionId &
                " (0 — ищем по точке, радиус из настройки: " & apiRadius & ")" & vbCrLf &
                "резидентство/язык/валюта: " & OstrovokApiClient.Residency() & " / " &
                OstrovokApiClient.Language() & " / " & SelectedOstrovokCurrency() & vbCrLf &
                "адрес API: " & OstrovokApiClient.BaseUrlForDiagnostics() & vbCrLf &
                "запрос: " & client.LastRequestBody & vbCrLf &
                "из кэша: " & client.LastFromCache & vbCrLf &
                "total_hotels: " & client.LastTotalHotels & vbCrLf &
                "осталось запросов в окне лимита: " & client.LastRateLimitRemaining & vbCrLf &
                "гостиниц с тарифами в ответе: " & serp.Count & vbCrLf &
                "ошибка запроса или разбора: " &
                If(String.IsNullOrEmpty(client.LastError), "нет", client.LastError) & vbCrLf &
                client.LastRawResponse & vbCrLf & vbCrLf
        End If

        If Not String.IsNullOrEmpty(client.LastError) Then
            ' Незаданные ключи — это состояние настройки, а не сбой: показываем прямо, как и
            ' для токена Яндекса. Ответ самого API посетителю не показываем (там бывает и
            ' текст про ключи, и внутренние идентификаторы) — он уходит в ?debug=1 выше.
            If Not OstrovokApiClient.IsConfigured() Then
                YandexErrorMessage = client.LastError
            Else
                YandexErrorMessage = "Не удалось получить цены у партнёра. Попробуйте повторить поиск через минуту."
            End If
            Return True
        End If

        Dim checkInDate As DateTime? = ParseSearchDate(checkIn)
        Dim checkOutDate As DateTime? = ParseSearchDate(checkOut)

        ' Валюта уезжает и в ссылку на отель: цена на карточке и цена на странице партнёра
        ' должны быть в одной валюте, иначе переход выглядит как подмена.
        Dim staticByHid As Dictionary(Of String, BigDataHotel) = HotelsDb.FetchPartnerFeedHotelsByHids(
            serp.Select(Function(h) h.Hid).ToList(), context.CountryId, checkInDate, checkOutDate,
            adults, SelectedOstrovokCurrency())

        ' Второй проход (выбранные район/метро/пляж, см. Page_Load) приходит сюда повторно —
        ' список собираем заново, иначе выдача удвоилась бы.
        YandexResults = New List(Of YandexHotel)()
        ' Сколько описаний дозапросили у API Островка в этом запросе — для отладки.
        Dim matchedFromApi As Integer = 0
        Dim missingInFeed As Integer = 0

        ' Описания гостиниц, которых нет в фиде, дозапрашиваем ПАРАЛЛЕЛЬНО. Последовательно
        ' двенадцать запросов к Островку давали больше двадцати секунд ожидания: каждый —
        ' отдельный HTTPS-вызов со своей задержкой. Шесть одновременно сокращают это втрое-
        ' вчетверо, а лимит частоты не нарушают: он считается за минуту, а не за секунду.
        '
        ' Каждый запрос идёт СВОИМ клиентом: LastError и LastRawResponse у клиента общие,
        ' и делить один экземпляр между потоками нельзя.
        ' Кого нет в выгрузке фида (по России — никого), берём описание из нашего кэша
        ' OstrovokHotelInfo — его наполняют лендинги и этот же поиск, — а чего нет и там,
        ' спрашиваем у API hotel/info и складываем в тот же кэш. Раньше был только
        ' суточный кэш в памяти приложения: после перезапуска он пуст, и по России
        ' выдача снова собиралась с нуля.
        Dim infoByHid As Dictionary(Of String, OstrovokStaticHotel) = HotelsDb.FetchOstrovokInfoByHids(
            serp.Where(Function(h) Not staticByHid.ContainsKey(h.Hid)).Select(Function(h) h.Hid).ToList())
        If infoByHid Is Nothing Then
            infoByHid = New Dictionary(Of String, OstrovokStaticHotel)(StringComparer.OrdinalIgnoreCase)
        End If

        Dim needInfo As New List(Of OstrovokSerpHotel)()

        For Each candidate As OstrovokSerpHotel In serp
            If Not staticByHid.ContainsKey(candidate.Hid) AndAlso Not infoByHid.ContainsKey(candidate.Hid) AndAlso
               Not String.IsNullOrEmpty(candidate.IdSlug) Then
                needInfo.Add(candidate)
                If needInfo.Count >= OstrovokInfoPerRequestLimit Then Exit For
            End If
        Next

        If needInfo.Count > 0 Then
            Dim parallelOptions As New System.Threading.Tasks.ParallelOptions()
            parallelOptions.MaxDegreeOfParallelism = 6

            Try
                System.Threading.Tasks.Parallel.ForEach(needInfo, parallelOptions,
                    Sub(candidate As OstrovokSerpHotel)
                        Dim description As OstrovokStaticHotel =
                            OstrovokInfoCached(New OstrovokApiClient(), candidate.IdSlug)

                        If description IsNot Nothing Then
                            If String.IsNullOrEmpty(description.Hid) Then
                                description.Hid = candidate.Hid
                            End If

                            HotelsDb.StoreOstrovokInfo(description)

                            SyncLock infoByHid
                                infoByHid(candidate.Hid) = description
                            End SyncLock
                        End If
                    End Sub)
            Catch
                ' Один сбойный запрос не должен ронять выдачу: что успело прийти — покажем.
            End Try
        End If

        For Each offer As OstrovokSerpHotel In serp
            Dim feedHotel As BigDataHotel = Nothing
            If Not staticByHid.TryGetValue(offer.Hid, feedHotel) Then
                ' Гостиницы нет в нашей выгрузке фида — по России её нет вовсе. Раньше такая
                ' гостиница пропускалась, и выдача по Москве выходила пустой, хотя Островок
                ' отдавал 2683 отеля с ценами. Теперь описание спрашиваем у самого API
                ' (hotel/info): там название, адрес, координаты, звёзды и фотографии.
                '
                ' Спрашиваем не всё подряд: у них жёсткий лимит частоты, а человеку нужны
                ' первые карточки. Описание кэшируется на сутки (см. OstrovokInfoCached),
                ' поэтому повторные показы тех же гостиниц идут уже без запросов.
                Dim info As OstrovokStaticHotel = Nothing
                infoByHid.TryGetValue(offer.Hid, info)
                If info Is Nothing OrElse String.IsNullOrEmpty(info.Name) Then
                    missingInFeed += 1
                    Continue For
                End If

                feedHotel = New BigDataHotel()
                feedHotel.Name = info.Name
                feedHotel.Address = info.Address
                feedHotel.City = If(String.IsNullOrEmpty(info.CityName), context.CityName, info.CityName)
                feedHotel.Stars = info.Stars
                feedHotel.TypeHotel = info.Kind
                feedHotel.Latitude = info.Latitude
                feedHotel.Longitude = info.Longitude
                ' Только одно фото: галерею в карточке не показываем. У Островка в описании
                ' десятки кадров, и лента с точками в выдаче не нужна — человеку достаточно
                ' одного снимка, а вес страницы с десятком галерей в разы больше.
                feedHotel.ImageUrls = New List(Of String)()
                If info.ImageUrls IsNot Nothing AndAlso info.ImageUrls.Count > 0 Then
                    feedHotel.ImageUrls.Add(info.ImageUrls(0))
                End If
                feedHotel.ImageUrl = If(info.ImageUrls IsNot Nothing AndAlso info.ImageUrls.Count > 0, info.ImageUrls(0), "")
                ' Своей ссылки у этой гостиницы нет — по России фида нет вовсе, — поэтому
                ' собираем адрес страницы Островка, как на лендинге: короткая форма
                ' /rooms/{slug} с датами и валютой.
                feedHotel.HotelUrl = HotelsFormat.OstrovokRoomsUrl(
                    offer.Hid, checkInDate, checkOutDate, adults, SelectedOstrovokCurrency(),
                    If(String.IsNullOrEmpty(info.IdSlug), offer.IdSlug, info.IdSlug))
                matchedFromApi += 1
            End If

            Dim hotel As New YandexHotel()
            hotel.HotelId = offer.Hid
            hotel.Name = feedHotel.Name
            hotel.Address = feedHotel.Address
            hotel.CityName = feedHotel.City
            hotel.Stars = feedHotel.Stars
            hotel.AccommType = If(feedHotel.TypeHotel, "")
            hotel.Latitude = feedHotel.Latitude
            hotel.Longitude = feedHotel.Longitude
            hotel.ImageUrls = feedHotel.ImageUrls
            hotel.ImageUrl = feedHotel.ImageUrl
            hotel.LandingUrl = HotelsFormat.WithYandexErid(feedHotel.HotelUrl)
            ' Цена — за всё проживание, как и у Яндекса (там это top_offers[0].price): фильтр
            ' "Цена за ночь" в сайдбаре делит её на число ночей, см. FinishLiveSearch.
            hotel.Price = offer.TotalPrice
            hotel.Currency = offer.Currency
            hotel.RoomTypeName = offer.RoomName
            hotel.MealTypeName = OstrovokApiClient.MealLabel(offer.MealToken)
            ' Оценок гостей и отзывов в фиде нет вовсе — Rating остаётся пустым, карточка
            ' показывает место под оценку серым (та же ветка, что у отелей Яндекса без оценки).
            hotel.LocalMatch = feedHotel

            YandexResults.Add(hotel)
        Next

        ' Удобства: у Яндекса это параметры самого запроса (он фильтрует на своей стороне,
        ' см. flags:= в HandleYandexSearch), а у Островка в живом ответе удобств гостиницы нет
        ' вовсе — они в фиде. Поэтому фильтр применяется здесь, по фиду, и именно И по всем
        ' отмеченным (так же, как у лендинга), а не ИЛИ.
        Dim matchedInFeed As Integer = YandexResults.Count

        Dim selectedFlags As List(Of String) = ReadSelectedYandexFlags()
        If selectedFlags.Count > 0 Then
            YandexResults = YandexResults.
                Where(Function(h) selectedFlags.All(Function(flagKey) HotelHasAmenityFlag(h, flagKey))).
                ToList()
        End If

        If ShowYandexDebug Then
            YandexDebugJson &= "=== сопоставление с фидом PartnerFeed ===" & vbCrLf &
                "нашлось в фиде: " & matchedInFeed & vbCrLf &
                "не нашлось (пропущены): " & missingInFeed & vbCrLf &
                "фильтр удобств: [" & String.Join(", ", selectedFlags) & "]" & vbCrLf &
                "осталось после фильтра удобств: " & YandexResults.Count & vbCrLf & vbCrLf
        End If

        ' Островок по этому городу ничего не нашёл (у него нет покрытия — например, Анадырь)
        ' и ошибки при этом не было: пусть ищет Яндекс, как было до переключения на Островок.
        ' Ошибку самого API не подменяем — её и показываем.
        If YandexResults.Count = 0 AndAlso String.IsNullOrEmpty(client.LastError) Then
            OstrovokSearched = False
            Return False
        End If

        FinishLiveSearch()

        Return True
    End Function


    ''' <summary>
    ''' Валюты для кнопки выбора — общий список с лендингом (OstrovokApiClient.CurrencyOptions).
    ''' Выбор есть только там, где выдачу ведёт Островок: он получает валюту параметром
    ''' запроса, а цены Яндекса всегда рублёвые.
    ''' </summary>
    Protected ReadOnly Property OstrovokCurrencyOptions As List(Of KeyValuePair(Of String, String))
        Get
            Return OstrovokApiClient.CurrencyOptions
        End Get
    End Property

    ''' <summary>Валюта текущей выдачи: из адреса (cur), иначе своя валюта страны поиска —
    ''' см. OstrovokApiClient.ResolveCurrency. OstrovokCountryCode к этому времени уже
    ''' проставлен: его ставит TryHandleOstrovokSearch до первого обращения к валюте.</summary>
    Protected Function SelectedOstrovokCurrency() As String
        Return OstrovokApiClient.ResolveCurrency(Q("cur"), OstrovokCountryCode)
    End Function

    ''' <summary>
    ''' Подпись кнопки валюты — знак и код ("₸ KZT"). У валют без своего знака (BYN)
    ''' CurrencySymbol возвращает сам код, и подпись вышла бы "BYN BYN" — тогда показываем
    ''' его один раз.
    ''' </summary>
    Protected Function CurrencyButtonLabel() As String
        Dim code As String = SelectedOstrovokCurrency()
        Dim sign As String = HotelsFormat.CurrencySymbol(code)
        If String.Equals(sign, code, StringComparison.Ordinal) Then
            Return code
        End If
        Return sign & " " & code
    End Function

    ''' <summary>
    ''' Кнопка валюты в мобильной панели (Footer.ascx). Ставится отсюда, а не в самой панели:
    ''' про Островок и выбранную валюту знает страница, а панель общая для всего сайта. На
    ''' телефоне это единственная кнопка валюты: шапку (.site-header) там скрывает site.css.
    ''' </summary>
    Protected Sub Page_PreRender(sender As Object, e As EventArgs) Handles Me.PreRender
        If SiteFooterControl Is Nothing Then
            Return
        End If

        SiteFooterControl.ShowCurrencyButton = OstrovokSearched
        SiteFooterControl.CurrencyButtonLabel = CurrencyButtonLabel()
    End Sub

    ''' <summary>
    ''' Адрес выдачи в другой валюте. Границы цены при этом сбрасываются намеренно: число в
    ''' них задано в прежней валюте, и 5000 рублей, прочитанные как 5000 долларов, просто
    ''' опустошили бы выдачу, а человек бы не понял, почему.
    ''' </summary>
    Protected Function OstrovokCurrencyUrl(currencyCode As String) As String
        Return BuildUrl(New Dictionary(Of String, String) From {
            {"cur", currencyCode},
            {"pricemin", ""},
            {"pricemax", ""},
            {"page", ""},
            {"ypage", ""}
        })
    End Function

    Protected Function IsOstrovokCurrencyActive(currencyCode As String) As Boolean
        Return String.Equals(SelectedOstrovokCurrency(), currencyCode, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Знак валюты для подписи фильтра "Цена за ночь". У выдачи Яндекса он всегда рублёвый.
    ''' </summary>
    Protected Function PriceFilterCurrencySymbol() As String
        If Not OstrovokSearched Then
            Return "₽"
        End If
        Return HotelsFormat.CurrencySymbol(SelectedOstrovokCurrency())
    End Function

    ''' <summary>
    ''' Верхняя граница ползунка цены и его шаг — по валюте выдачи (см.
    ''' OstrovokApiClient.PriceSliderMax). У выдачи Яндекса валюта всегда рублёвая.
    ''' </summary>
    Protected Function PriceSliderMax() As Integer
        Return OstrovokApiClient.PriceSliderMax(PriceSliderCurrency())
    End Function

    Protected Function PriceSliderStep() As Integer
        Return OstrovokApiClient.PriceSliderStep(PriceSliderCurrency())
    End Function

    Private Function PriceSliderCurrency() As String
        If Not OstrovokSearched Then
            Return "RUB"
        End If
        Return SelectedOstrovokCurrency().ToUpperInvariant()
    End Function

    ''' <summary>
    ''' Дата поиска ("yyyy-MM-dd" из адреса) — для ссылки на Островок, где даты в другом
    ''' формате. Nothing — дата не разобралась, тогда ссылка соберётся со своими датами по
    ''' умолчанию (см. HotelsFormat.OstrovokHotelUrl).
    ''' </summary>
    Private Shared Function ParseSearchDate(value As String) As DateTime?
        Dim parsed As DateTime
        If DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            Return parsed.Date
        End If
        Return Nothing
    End Function

    Private Sub BindYandexPageNumbers(totalPages As Integer, currentPage As Integer)
        Const windowSize As Integer = 7
        Dim firstPage As Integer = Math.Max(1, currentPage - windowSize \ 2)
        Dim lastPage As Integer = Math.Min(totalPages, firstPage + windowSize - 1)
        firstPage = Math.Max(1, lastPage - windowSize + 1)

        Dim pageNumbers As New List(Of Object)()
        For pageNum As Integer = firstPage To lastPage
            pageNumbers.Add(New With {
                .PageNumber = pageNum,
                .IsActive = (pageNum = currentPage),
                .Url = YandexPageUrl(pageNum)
            })
        Next

        rptYandexPageNumbers.DataSource = pageNumbers
        rptYandexPageNumbers.DataBind()
    End Sub

    Protected Function RenderPageLink(pageNumberObj As Object, isActiveObj As Object, urlObj As Object) As String
        Dim pageNumber As String = Convert.ToString(pageNumberObj)
        Dim isActive As Boolean = Convert.ToBoolean(isActiveObj)
        Dim url As String = Convert.ToString(urlObj)

        If isActive Then
            Return "<span class=""page-btn page-num active"">" & HttpUtility.HtmlEncode(pageNumber) & "</span>"
        End If
        Return "<a class=""page-btn page-num"" href=""" & HttpUtility.HtmlEncode(url) & """>" & HttpUtility.HtmlEncode(pageNumber) & "</a>"
    End Function

    ''' <summary>
    ''' Список или плитка карточек. По умолчанию СПИСОК, в один столбец — так просил
    ''' владелец, и так же сделано на лендинге города.
    '''
    ''' Правило одно на обе страницы: cookie "hotelCardView" со значением "grid" означает
    ''' плитку, всё остальное (в том числе отсутствие cookie) — список. Условие поэтому
    ''' перевёрнуто и проверяет "grid", а не "list".
    '''
    ''' Cookie пишет переключатель на лендинге (setCardView в landing.js). Своего
    ''' переключателя на этой странице нет: человек выбирает вид там, а здесь мы его выбор
    ''' уважаем. Разойдись правила — одна и та же выдача выглядела бы на двух страницах
    ''' по-разному у того, кто вид выбирал.
    '''
    ''' Класс ставится сервером, а не скриптом: иначе страница приезжала бы плиткой и
    ''' перестраивалась уже после загрузки — заметный скачок вёрстки.
    '''
    ''' Касается только широких экранов: до 761 пикселя карточки и так в один столбец
    ''' (footer.css).
    ''' </summary>
    Protected ReadOnly Property IsListCardView As Boolean
        Get
            Dim cookie As HttpCookie = Request.Cookies("hotelCardView")
            Return cookie Is Nothing OrElse cookie.Value <> "grid"
        End Get
    End Property

    ''' <summary>Класс для контейнера выдачи: "hotel-list" или "hotel-list view-list".
    ''' Отдельной функцией, потому что контейнеров на странице три — у выдачи Яндекса, у
    ''' локальной и пустой под отложенную выдачу Островка, — и расходиться им нельзя.</summary>
    Protected Function HotelListClass() As String
        Return "hotel-list" & If(IsListCardView, " view-list", "")
    End Function

    ' ---- Обёртки над общими функциями форматирования (для удобства в разметке) ----

    ''' <summary>
    ''' Прозрачная ссылка-подложка на всю карточку.
    '''
    ''' В городах из HotelsDb.UsesOwnHotelPage (сейчас это все) карточка ведёт на НАШУ
    ''' страницу гостиницы /hotel/{hotel_id}, а не к партнёру — так же, как на лендинге
    ''' города. Так просил владелец. Адрес партнёра при этом никуда не девается: он остаётся
    ''' на самой странице гостиницы, в кнопке «Посмотреть цены и забронировать».
    '''
    ''' Два условия, и оба обязательны.
    '''
    ''' Первое — город. Берётся NearbyCityId, город справочников по месту поиска: именно он,
    ''' а не набранная строка, потому что искать можно и по координатам, и по метро, и по
    ''' пляжу. Город не разобрался (ноль) — ведём к партнёру, как раньше.
    '''
    ''' Второго условия больше нет. Раньше требовалось, чтобы гостиница нашлась в bigdata
    ''' (признак LocalMatch): наша страница строилась только по ней и на незнакомый id
    ''' отвечала ошибкой. Теперь нет записи в bigdata — страница собирается из самого API
    ''' (hotels/hotel плюс карточка из hotels/search, см. BuildHotelFromYandexDetails в
    ''' HotelPage.aspx.vb), и проверка лишь уводила часть гостиниц к партнёру без причины.
    ''' Владелец это и заметил: в выдаче по Сочи часть карточек вела к нам, а часть нет.
    '''
    ''' Город не разобрался — обычная ссылка к партнёру. LandingUrl живого поиска приходит
    ''' от API уже полностью готовой (партнёрский код, даты, гости), достраивать её нечем и
    ''' незачем.
    ''' </summary>
    ''' <summary>
    ''' Ведёт ли карточка этой выдачи на нашу страницу гостиницы, а не к партнёру.
    '''
    ''' Город — общее правило HotelsDb.UsesOwnHotelPage (сейчас это все города), берётся
    ''' NearbyCityId: город справочников по месту поиска. Именно он, а не набранная строка,
    ''' потому что искать можно и по координатам, и по метро, и по пляжу. Город не
    ''' разобрался — ведём к партнёру, как раньше.
    '''
    ''' Выдача Островка — исключение: у тех гостиниц идентификаторы Островка, а наша
    ''' страница строится по hotel_id Яндекса и по чужому номеру не найдёт ничего.
    ''' </summary>
    Protected Function UsesOwnHotelPageLinks() As Boolean
        If OstrovokSearched Then
            Return False
        End If

        Return HotelsDb.UsesOwnHotelPage(NearbyCityId)
    End Function

    Protected Function HotelCardLink(hotelUrlValue As Object, nameValue As Object,
                                     hotelIdValue As Object, localMatchValue As Object) As String
        If UsesOwnHotelPageLinks() Then
            Dim hotelId As String = Convert.ToString(hotelIdValue)

            If Not String.IsNullOrEmpty(hotelId) Then
                Return HotelsFormat.OwnHotelCardLinkHtml(hotelId, Convert.ToString(nameValue),
                                                         OwnHotelPageStayQuery(hotelId))
            End If
        End If

        Return HotelsFormat.HotelCardLinkHtml(WithOnlineAffiliateVid(Convert.ToString(hotelUrlValue)), Convert.ToString(nameValue))
    End Function

    ''' <summary>
    ''' Кнопка «Наличие мест» в правом нижнем углу карточки выдачи — такая же, как на
    ''' лендинге города (см. HotelCardCta в Landing.aspx.vb). Ведёт ровно туда же, куда и
    ''' сама карточка: решение про адрес одно на всех трёх — у ссылки-подложки
    ''' (HotelCardLink), у карты (MapCardUrl) и здесь.
    '''
    ''' Почему настоящая ссылка, а не нарисованная кнопка. Поверх карточки лежит прозрачная
    ''' ссылка на всю её площадь, но .btn-availability поднята над ней (z-index: 2 в
    ''' footer.css — иначе она бы не нажималась вовсе). Значит щелчок по кнопке до той
    ''' ссылки не доходит, и своего адреса у кнопки быть обязано.
    '''
    ''' aria-hidden и tabindex="-1" — намеренно. Это вторая ссылка на тот же адрес: у
    ''' читалки она читалась бы повтором, а с клавиатуры добавляла бы лишнюю остановку.
    ''' Первая ссылка никуда не делась, и подпись у неё осмысленная, так что ни один путь
    ''' не теряется.
    '''
    ''' На телефоне кнопки нет: её прячет footer.css в @media (max-width: 760px). Там вся
    ''' карточка и так нажимается пальцем, а место дороже.
    '''
    ''' Пусто, если адреса нет вовсе: рисовать ссылку в никуда нельзя.
    ''' </summary>
    Protected Function HotelCardCta(hotelUrlValue As Object, hotelIdValue As Object) As String
        Dim href As String = ""
        Dim isOwnPage As Boolean = False

        If UsesOwnHotelPageLinks() Then
            Dim ownId As String = Convert.ToString(hotelIdValue)

            If Not String.IsNullOrEmpty(ownId) Then
                href = "/hotel/" & ownId.Trim() & OwnHotelPageStayQuery(ownId)
                isOwnPage = True
            End If
        End If

        If Not isOwnPage Then
            href = Convert.ToString(hotelUrlValue)
        End If

        If String.IsNullOrEmpty(href) Then
            Return ""
        End If

        ' data-no-ajax — чтобы перехватчик ссылок не принял переход на нашу страницу
        ' гостиницы за подмену выдачи (та же пометка и по той же причине стоит у прозрачной
        ' ссылки, см. HotelsFormat.OwnHotelCardLinkHtml).
        '
        ' Новая вкладка у обеих ветвей: кнопка лежит на той же карточке, что и прозрачная
        ' ссылка, и открываться они должны одинаково.
        Dim attrs As String = If(isOwnPage,
                                 " data-no-ajax=""1"" target=""_blank"" rel=""noopener""",
                                 " target=""_blank"" rel=""nofollow noindex noopener""")

        Return "<a class=""btn-availability"" href=""" & HotelsFormat.H(href) & """" & attrs &
               " tabindex=""-1"" aria-hidden=""true"">Наличие мест ›</a>"
    End Function

    ''' <summary>
    ''' Адрес карточки для карты (data-map-url). По нему карта строит и балуны, и свои
    ''' карточки сбоку — один источник на всё (см. cardUrl в map-fullscreen-claude.js).
    '''
    ''' Условия те же, что у ссылки-подложки карточки (HotelCardLink выше), и это важно:
    ''' раньше карта вела к партнёру даже там, где список вёл на нашу страницу, и одна и та
    ''' же гостиница открывалась по-разному, смотря куда нажали.
    '''
    ''' Сутки поиска уезжают в адрес вместе с подписью — тем же OwnHotelPageStayQuery, что
    ''' у карточки: человек искал на свои даты, и с карты он должен попасть на них же.
    ''' </summary>
    Protected Function MapCardUrl(hotelUrlValue As Object, hotelIdValue As Object,
                                  localMatchValue As Object) As String
        If UsesOwnHotelPageLinks() Then
            Dim hotelId As String = Convert.ToString(hotelIdValue)

            If Not String.IsNullOrEmpty(hotelId) Then
                Return H("/hotel/" & hotelId.Trim() & OwnHotelPageStayQuery(hotelId))
            End If
        End If

        Return H(Convert.ToString(hotelUrlValue))
    End Function

    ''' <summary>
    ''' Даты и гости поиска строкой запроса для ссылки на нашу страницу гостиницы:
    ''' "?checkin=2026-11-03&checkout=2026-11-05&adults=2".
    '''
    ''' Зачем. Человек искал на свои сутки — и номера с ценами на странице гостиницы он
    ''' должен увидеть на них же, а не на сегодня. Страница эти параметры читает и проверяет
    ''' (HotelPage.aspx.vb, общая с ручкой номеров HotelRoomsBlock.ResolveStay).
    '''
    ''' Даты берутся уже разобранными полями страницы (YandexCheckIn/YandexCheckOut/
    ''' YandexAdults), но в ссылку идут только если это и правда даты формата yyyy-MM-dd:
    ''' в адрес их кладёт кто угодно, а мы их тут же отдаём обратно в чужой адрес. Не
    ''' сошлось — ссылка без параметров, и страница покажет сегодня-завтра, как раньше.
    '''
    ''' Подпись (sig) обязательна: без неё страница гостиницы сутки из адреса не примет и
    ''' уведёт на себя же без них. Подписывается hotel_id вместе с сутками — тем же ключом,
    ''' которым подписан адрес этой выдачи, см. SearchUrlSignature.HotelPageParamNames.
    ''' Своей подписи у выдачи здесь не берём: набор параметров у страницы гостиницы свой.
    '''
    ''' Дети не передаются: страница гостиницы спрашивает номера на взрослых, и обещать
    ''' цену с детьми, которую мы не запрашивали, нельзя. Их человек выберет в форме на
    ''' самой странице.
    ''' </summary>
    Private Function OwnHotelPageStayQuery(hotelId As String) As String
        Dim checkIn As Date
        Dim checkOut As Date

        If Not Date.TryParseExact(If(YandexCheckIn, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, checkIn) Then
            Return ""
        End If

        If Not Date.TryParseExact(If(YandexCheckOut, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, checkOut) Then
            Return ""
        End If

        If checkOut <= checkIn Then
            Return ""
        End If

        Dim adults As Integer = YandexAdults
        If adults < 1 Then
            adults = 2
        End If

        ' Саму строку собирает HotelsFormat.OwnHotelPageStayQuery — одна на всех, кто ставит
        ' ссылки на нашу страницу гостиницы: карточка выдачи, карточка карты, дозагрузка
        ' меток и полоса соседних дат. Подпись не прощает расхождений даже в порядке
        ' параметров, а здесь остаётся только проверка дат самой выдачи.
        Return HotelsFormat.OwnHotelPageStayQuery(If(hotelId, ""), checkIn, checkOut, adults)
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    Protected Function AmenityIconClass(amenityKey As String) As String
        Return HotelsFormat.AmenityIconClass(amenityKey)
    End Function

    Protected Function AccommTypeIconClass(accommTypeKey As String) As String
        Return HotelsFormat.AccommTypeIconClass(accommTypeKey)
    End Function

    Protected Function Coord(value As Object) As String
        Return HotelsFormat.Coord(value)
    End Function

    Protected Function FormatDistance(value As Object) As String
        Return HotelsFormat.FormatDistance(value)
    End Function

    ''' <summary>
    ''' Звёзды карточки или значок «без звёзд» у жилья без категории — см.
    ''' HotelsFormat.StarsCell.
    ''' </summary>
    Protected Function StarsCell(value As Object) As String
        Return HotelsFormat.StarsCell(value)
    End Function

    Protected Function FormatRating(value As Object) As String
        Return HotelsFormat.FormatRating(value)
    End Function

    Protected Function FormatReviewCount(value As Object) As String
        Return HotelsFormat.FormatReviewCount(value)
    End Function

    Protected Function FormatCheckInOut(checkIn As Object, checkOut As Object) As String
        Return HotelsFormat.FormatCheckInOut(Convert.ToString(checkIn), Convert.ToString(checkOut))
    End Function

    Protected Function FormatDistanceLabel() As String
        Return HotelsFormat.FormatDistanceLabel(ResolvedStreetName, ResolvedCityName)
    End Function

    ''' <summary>Место поиска для GetResultsHeading() — тот же порядок разрешения, что и у
    ''' GetPageTitle() (текст запроса → улица → город), но без фразы "Гостиницы рядом с":
    ''' здесь оно идёт перед двоеточием ("Париж: найдено N вариантов").</summary>
    ''' <summary>
    ''' Место поиска так, как его назвал сам человек: "loc" — подпись, пришедшая с формой
    ''' поиска ("Москва, метро Аникеевка"). Нужна там, где иначе показался бы город,
    ''' определённый географически по координатам: точка на краю агломерации физически стоит
    ''' в другом городе (у метро Аникеевка это Красногорск), и страница объявляла бы поиск
    ''' чужим городом, хотя человек ничего про него не спрашивал.
    '''
    ''' Фразы вида "центр Москвы" сюда не годятся — это подпись точки для поля формы, а не
    ''' название места; в заголовке и крошках там и так будет имя города.
    ''' </summary>
    Private Function SearchedPlaceFromLoc() As String
        Dim loc As String = Q("loc").Trim()
        If loc.StartsWith("центр ", StringComparison.OrdinalIgnoreCase) Then
            Return ""
        End If
        Return loc
    End Function

    Protected Function ResultsLocationLabel() As String
        ' Выбранное метро, район или пляж — самое точное описание этой выдачи: она собрана
        ' вокруг него. С городом вместе, если он известен: "Москва, метро Аникеевка" —
        ' станция может стоять и в соседнем городе, одно её имя запутало бы.
        Dim selectedPlace As String = SelectedLocationLabel()
        If Not String.IsNullOrEmpty(selectedPlace) Then
            If Not String.IsNullOrEmpty(NearbyCityName) Then
                Return NearbyCityName & ", " & selectedPlace
            End If
            Return selectedPlace
        End If

        Dim searchedCity As String = Q("yq")
        If Not String.IsNullOrEmpty(searchedCity) Then
            Return searchedCity
        End If
        If Not String.IsNullOrEmpty(ResolvedStreetName) Then
            Return ResolvedStreetName
        End If
        ' Город не подтверждён выбранным местом — значит он определён по координатам и может
        ' оказаться соседним. Подпись из формы честнее, см. SearchedPlaceFromLoc.
        If Not LocationCityResolvedByPlace Then
            Dim placeFromLoc As String = SearchedPlaceFromLoc()
            If Not String.IsNullOrEmpty(placeFromLoc) Then
                Return placeFromLoc
            End If
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return ResolvedCityName
        End If
        Return "Поиск отелей"
    End Function

    ''' <summary>Заголовок h1 — "{место}: найдено N вариантов размещения", число из активной
    ''' ветки выдачи (YandexSearched — живой поиск Яндекса, иначе локальная — см. BindResults/
    ''' LocalTotalCount). Заменяет собой отдельный ya-results-title.</summary>
    Protected Function GetResultsHeading() As String
        ' Поиск Островка ещё не сделан (он уйдёт вторым запросом, см. OstrovokDeferred) —
        ' число вариантов называть нечем, а "найдено 0" было бы прямой неправдой.
        If OstrovokDeferred Then
            Return H(ResultsLocationLabel()) & ": подбираем варианты размещения…"
        End If

        Dim count As Integer = If(YandexSearched, YandexTotalCount, LocalTotalCount)
        Return H(ResultsLocationLabel()) & ": " & HotelsFormat.FormatFoundHousingCount(count)
    End Function

    ''' <summary>Лучшее доступное название точки поиска для строки "N мин. пешком до X" в
    ''' карточке — раньше бралась только ResolvedStreetName (только у поиска по конкретной
    ''' улице, через street_id), и на живом поиске по городу/произвольной точке карты (без
    ''' street_id — обычный случай на этой странице) расстояние вообще не показывалось.
    ''' Теперь: улица (самая точная) → "loc" (свободный текст из формы поиска, см. Q("loc")
    ''' выше — "центр Москвы" и т.п., уже готовая фраза) → город (свой текст поиска сбрасывает
    ''' "loc" в пустоту, см. yaOnDestInput/yaPickSuggest в search-form.js — при поиске просто по
    ''' городу, без конкретной улицы, здесь остаётся только голое название города, поэтому
    ''' добавляем "центр " сами — то же самое слово, что и в SearchFormControl.DefaultDestinationText
    ''' у Landing.aspx.vb для точки поиска "весь город"). Возвращаемое значение — сырой текст,
    ''' при выводе в разметку обязательно через H() (loc — из query string, не из БД).</summary>
    Protected Function EffectiveDistanceLabel() As String
        ' Выбранные метро, район или пляж — самое точное, что тут есть: выдача собрана вокруг
        ' этой точки (EffectiveCenter), от неё же считается DistanceKm у отелей, значит и
        ' подпись должна называть её, а не улицу поиска или центр города.
        Dim selectedPlace As String = SelectedLocationLabel()
        If Not String.IsNullOrEmpty(selectedPlace) Then
            Return selectedPlace
        End If

        If Not String.IsNullOrEmpty(ResolvedStreetName) Then
            Return ResolvedStreetName
        End If
        Dim loc As String = Q("loc")
        If Not String.IsNullOrEmpty(loc) Then
            Return loc.Trim()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "центр " & ResolvedCityName
        End If
        Return ""
    End Function

    ' ---- Фильтры по месту: район, метро, пляж ----

    ''' <summary>
    ''' Город, к которому относятся фильтры по месту. Резолвится по координатам поиска
    ''' (HotelsDb.GetNearbyCityFromGeoDb): в адресе страницы есть только lat/lng, а справочники
    ''' районов, метро и пляжей живут по city_id.
    ''' </summary>
    Protected NearbyCityId As Integer = 0
    Protected NearbyCityName As String = ""

    Protected AvailableMetroStations As New List(Of HotelsDb.MetroStation)
    Protected AvailableDistricts As New List(Of HotelsDb.CityDistrict)
    Protected AvailableBeaches As New List(Of HotelsDb.BeachInfo)

    Protected SelectedMetroStation As HotelsDb.MetroStation = Nothing
    Protected SelectedDistrict As HotelsDb.CityDistrict = Nothing
    Protected SelectedBeach As HotelsDb.BeachInfo = Nothing

    ''' <summary>
    ''' Точка поиска с учётом выбранного района, метро или пляжа. Nothing — выбор не сделан или
    ''' не нашёлся, тогда ищем от исходных координат адреса.
    ''' </summary>
    Protected EffectiveCenterLat As Double? = Nothing
    Protected EffectiveCenterLng As Double? = Nothing

    ''' <summary>
    ''' Сколько километров вокруг точки поиска ищем город для этих фильтров. Точка обычно и есть
    ''' центр города, но может быть и окраиной или отдельной точкой на карте.
    ''' </summary>
    Private Const NearbyCityLookupRadiusKm As Double = 25.0

    ''' <summary>
    ''' Город для фильтров по месту определён по самому выбранному месту (или взят из формы), а
    ''' не найден географически по координатам. Тогда пересчитывать его по точке поиска не
    ''' нужно — см. TryResolveLocationCityByPlace и RefreshLocationFiltersForSearchCenter.
    ''' </summary>
    Private LocationCityResolvedByPlace As Boolean = False

    ''' <summary>
    ''' Определяет город для справочников по выбранному месту (metro/district/beach), а не по
    ''' координатам точки поиска.
    '''
    ''' Зачем: иначе город ищется географически (GetNearbyCityFromGeoDb), а место на краю
    ''' агломерации формально стоит в другом городе — метро Аникеевка приписано к Москве, но
    ''' находится в Красногорске. Грузился красногорский справочник, московский id станции в нём
    ''' не находился, фильтр молча слетал, а вся страница (заголовок, крошки, списки метро и
    ''' районов) уезжала в Красногорск.
    '''
    ''' Кандидаты по порядку: город из формы поиска (city_id — его кладёт городская страница
    ''' вместе с выбором, лишнего запроса к БД не потребует) и город самого места по его id
    ''' (HotelsDb.GetCityIdForMetroStation и соседние). Второй нужен не про запас: адрес выдачи
    ''' живёт дальше своей формы — ссылка, сохранённая вкладка, повторный поиск с самой выдачи, —
    ''' и city_id в нём может не быть вовсе.
    '''
    ''' Кандидат принимается, только если выбранное место в его справочнике реально есть:
    ''' проверяем справочником, а не расстоянием — у агломерации оно ничего не доказывает.
    ''' Ни один не подошёл — ищем город по координатам, как раньше.
    '''
    ''' Свой текст запроса (yq) отменяет всё это: человек ищет другой город, и место от прежнего
    ''' здесь ни при чём (форма такие поля и так чистит — см. yaClearSearchCoords в
    ''' search-form.js, — но адрес мог быть собран и руками).
    ''' </summary>
    Private Function TryResolveLocationCityByPlace() As Boolean
        If Not String.IsNullOrEmpty(Q("yq")) Then
            Return False
        End If

        ' Без выбранного места проверять кандидата нечем, и город по координатам тут точнее.
        If String.IsNullOrEmpty(Q("metro")) AndAlso String.IsNullOrEmpty(Q("district")) AndAlso
           String.IsNullOrEmpty(Q("beach")) Then
            Return False
        End If

        Dim candidates As New List(Of Integer)()

        Dim formCityId As Integer
        If Integer.TryParse(Q("city_id"), formCityId) Then
            AddCityCandidate(candidates, formCityId)
        End If

        ' Порядок тот же, что и у применения выбора (пляж → район → метро).
        Dim beachId As Integer
        If Integer.TryParse(Q("beach"), beachId) AndAlso beachId > 0 Then
            AddCityCandidate(candidates, HotelsDb.GetCityIdForBeach(beachId))
        End If
        Dim districtId As Integer
        If Integer.TryParse(Q("district"), districtId) AndAlso districtId > 0 Then
            AddCityCandidate(candidates, HotelsDb.GetCityIdForDistrict(districtId))
        End If
        Dim metroId As Integer
        If Integer.TryParse(Q("metro"), metroId) AndAlso metroId > 0 Then
            AddCityCandidate(candidates, HotelsDb.GetCityIdForMetroStation(metroId))
        End If

        For Each cityId As Integer In candidates
            NearbyCityId = cityId
            LoadLocationDirectories()
            ApplySelectedLocationFromQuery()

            If SelectedMetroStation IsNot Nothing OrElse SelectedDistrict IsNot Nothing OrElse
               SelectedBeach IsNot Nothing Then
                ' Название города — из справочника по id (кэшируется), а не из адреса: в адрес
                ' его пришлось бы тащить текстом, а он идёт в заголовок и хлебные крошки.
                Dim cityPoint As GeoPoint = HotelsDb.GetCityCenter(cityId)
                If cityPoint IsNot Nothing Then
                    NearbyCityName = cityPoint.CityName
                    ' Город страницы — тот, к которому приписано место, а не тот, в котором оно
                    ' физически стоит: иначе "Красногорск" в заголовке и крошках при поиске у
                    ' московского метро.
                    If String.IsNullOrEmpty(ResolvedCityName) Then
                        ResolvedCityName = cityPoint.CityName
                    End If
                End If

                LocationCityResolvedByPlace = True
                Return True
            End If

            ResetLocationState()
        Next

        Return False
    End Function

    ''' <summary>Добавляет город в список кандидатов — без нулей и повторов.</summary>
    Private Shared Sub AddCityCandidate(candidates As List(Of Integer), cityId As Integer)
        If cityId > 0 AndAlso Not candidates.Contains(cityId) Then
            candidates.Add(cityId)
        End If
    End Sub

    ''' <summary>Сбрасывает город, справочники и выбор места в исходное — перед следующей
    ''' попыткой или перед поиском города по координатам.</summary>
    Private Sub ResetLocationState()
        NearbyCityId = 0
        NearbyCityName = ""
        AvailableMetroStations = New List(Of HotelsDb.MetroStation)
        AvailableDistricts = New List(Of HotelsDb.CityDistrict)
        AvailableBeaches = New List(Of HotelsDb.BeachInfo)
        SelectedMetroStation = Nothing
        SelectedDistrict = Nothing
        SelectedBeach = Nothing
        EffectiveCenterLat = Nothing
        EffectiveCenterLng = Nothing
    End Sub

    ''' <summary>
    ''' Загружает справочники района/метро/пляжа для города поиска и применяет выбранное
    ''' значение к точке поиска.
    '''
    ''' Выбор — числовой id в адресе (metro/district/beach), как на лендинге: устойчивее к
    ''' совпадающим названиям. Значения не подписываются — это фильтры, человек меняет их по
    ''' ссылкам на самой странице; координаты по id берёт сервер из справочника, а не из
    ''' адреса, поэтому подделать точку поиска через них нельзя.
    '''
    ''' Если в адресе заданы сразу несколько, побеждает пляж (проверяется последним) — тот же
    ''' порядок, что на лендинге, чтобы поведение страниц не расходилось.
    ''' </summary>
    Private Sub ResolveLocationFilters()
        ' Город по самому выбранному месту — он точнее географии, см.
        ' TryResolveLocationCityByPlace.
        If TryResolveLocationCityByPlace() Then
            Return
        End If

        Dim lat As Double
        Dim lng As Double
        If Not HotelsDb.TryParseInvariant(Q("lat"), lat) OrElse Not HotelsDb.TryParseInvariant(Q("lng"), lng) Then
            Return
        End If

        Dim nearbyCity As HotelsDb.PartCityListItem =
            HotelsDb.GetNearbyCityFromGeoDb(lat, lng, NearbyCityLookupRadiusKm)
        If nearbyCity Is Nothing OrElse nearbyCity.CityId <= 0 Then
            Return
        End If

        NearbyCityId = nearbyCity.CityId
        NearbyCityName = nearbyCity.CityName

        LoadLocationDirectories()
        ApplySelectedLocationFromQuery()
    End Sub

    ''' <summary>
    ''' Справочники района/метро/пляжа для NearbyCityId.
    ''' </summary>
    Private Sub LoadLocationDirectories()
        AvailableMetroStations = HotelsDb.GetMetroStationsForCity(NearbyCityId)
        AvailableDistricts = HotelsDb.GetDistrictsForCity(NearbyCityId)
        AvailableBeaches = HotelsDb.GetBeachesForCity(NearbyCityId)
    End Sub

    ''' <summary>
    ''' Применяет выбор места из адреса (metro/district/beach) к уже загруженным справочникам:
    ''' отмечает выбранный вариант и переносит на него точку поиска. Id, которого в
    ''' справочниках нет (например, остался от другого города), просто не находится — выбор
    ''' тогда не применяется.
    '''
    ''' Возвращает True, если точка поиска сдвинулась — вызывающему это сигнал, что выдачу
    ''' надо искать заново от неё.
    ''' </summary>
    Private Function ApplySelectedLocationFromQuery() As Boolean
        Dim beforeLat As Double? = EffectiveCenterLat
        Dim beforeLng As Double? = EffectiveCenterLng

        Dim selectedMetroId As Integer
        If Integer.TryParse(Q("metro"), selectedMetroId) Then
            SelectedMetroStation = AvailableMetroStations.FirstOrDefault(Function(m) m.StationId = selectedMetroId)
            ' Координаты проверяем: со станциями без ветки (см. GetMetroStationsForCity)
            ' сюда доходят и строки без координат, а нулевые увели бы поиск в Атлантику.
            If SelectedMetroStation IsNot Nothing AndAlso
               (SelectedMetroStation.Latitude <> 0 OrElse SelectedMetroStation.Longitude <> 0) Then
                EffectiveCenterLat = SelectedMetroStation.Latitude
                EffectiveCenterLng = SelectedMetroStation.Longitude
            End If
        End If

        Dim selectedDistrictId As Integer
        If Integer.TryParse(Q("district"), selectedDistrictId) Then
            SelectedDistrict = AvailableDistricts.FirstOrDefault(Function(d) d.AreaId = selectedDistrictId)
            If SelectedDistrict IsNot Nothing Then
                EffectiveCenterLat = SelectedDistrict.Latitude
                EffectiveCenterLng = SelectedDistrict.Longitude
            End If
        End If

        Dim selectedBeachId As Integer
        If Integer.TryParse(Q("beach"), selectedBeachId) Then
            SelectedBeach = AvailableBeaches.FirstOrDefault(Function(b) b.BeachId = selectedBeachId)
            If SelectedBeach IsNot Nothing Then
                EffectiveCenterLat = SelectedBeach.Latitude
                EffectiveCenterLng = SelectedBeach.Longitude
            End If
        End If

        Return EffectiveCenterLat.HasValue AndAlso EffectiveCenterLng.HasValue AndAlso
               (Not beforeLat.HasValue OrElse Not beforeLng.HasValue OrElse
                beforeLat.Value <> EffectiveCenterLat.Value OrElse beforeLng.Value <> EffectiveCenterLng.Value)
    End Function

    ''' <summary>
    ''' Подтягивает справочники района/метро/пляжа к реальному центру поиска и применяет к
    ''' ним выбор из адреса. Вызывается после поиска — до него центр ещё не известен.
    '''
    ''' Зачем: город человек вводит текстом, а координаты в форме остаются от прежнего места
    ''' (на лендинге это центр его города) или отсутствуют вовсе. По ним справочники либо не
    ''' грузились совсем, либо грузились от чужого города — поиск по Калининграду с лендинга
    ''' Москвы показывал слева московские районы и метро.
    '''
    ''' Возвращает True, если выбранное место сдвинуло точку поиска: значит, выдачу надо
    ''' переспросить уже от неё (см. Page_Load) — текстовый поиск точку не учитывает.
    ''' Выбор, оставшийся от другого города, в новых справочниках просто не находится.
    ''' </summary>
    Private Function RefreshLocationFiltersForSearchCenter() As Boolean
        ' Город определён по самому выбранному месту и подтверждён справочником —
        ' пересчитывать его по координатам нечего (см. TryResolveLocationCityByPlace).
        If LocationCityResolvedByPlace Then
            Return False
        End If

        If Not YandexCenterLat.HasValue OrElse Not YandexCenterLng.HasValue Then
            Return False
        End If

        ' Справочники уже от этого же места — перезагружать нечего.
        Dim lat As Double
        Dim lng As Double
        If NearbyCityId > 0 AndAlso
           HotelsDb.TryParseInvariant(Q("lat"), lat) AndAlso
           HotelsDb.TryParseInvariant(Q("lng"), lng) AndAlso
           HotelsDb.HaversineDistanceKm(lat, lng, YandexCenterLat.Value, YandexCenterLng.Value) <= NearbyCityLookupRadiusKm Then
            Return False
        End If

        Dim nearbyCity As HotelsDb.PartCityListItem =
            HotelsDb.GetNearbyCityFromGeoDb(YandexCenterLat.Value, YandexCenterLng.Value, NearbyCityLookupRadiusKm)

        ResetLocationState()

        If nearbyCity Is Nothing OrElse nearbyCity.CityId <= 0 Then
            Return False
        End If

        NearbyCityId = nearbyCity.CityId
        NearbyCityName = nearbyCity.CityName

        LoadLocationDirectories()
        Return ApplySelectedLocationFromQuery()
    End Function

    ''' <summary>
    ''' Есть ли что показывать в фильтрах по месту. Пусто — блоки не рисуем совсем: у большинства
    ''' городов нет ни метро, ни пляжей.
    ''' </summary>
    Protected Function HasLocationFilters() As Boolean
        Return AvailableMetroStations.Count > 0 OrElse AvailableDistricts.Count > 0 OrElse AvailableBeaches.Count > 0
    End Function

    ''' <summary>
    ''' Ссылка на выдачу без выбранного места. Все три параметра сбрасываются: это
    ''' взаимоисключающие способы указать точку. Страница тоже сбрасывается — выдача
    ''' становится другой.
    '''
    ''' Выбор конкретного места ссылкой больше не делается: варианты в модалке — кнопки,
    ''' они пишут id в скрытые поля формы фильтров, а применяется выбор вместе с остальными
    ''' фильтрами (на мобильном — по кнопке "Показать", см. selectLocationValue).
    ''' </summary>
    Protected Function ClearLocationUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {"metro", ""}, {"district", ""}, {"beach", ""}, {"page", "1"}, {"ypage", "1"}
        }
        Return BuildUrl(overrideValues)
    End Function

    ''' <summary>
    ''' Подпись выбранного места — для строки "ищем рядом с ..." над списком фильтров.
    ''' </summary>
    Protected Function SelectedLocationLabel() As String
        If SelectedBeach IsNot Nothing Then
            Return "пляж " & SelectedBeach.BeachName
        End If
        If SelectedDistrict IsNot Nothing Then
            Return SelectedDistrict.AreaName
        End If
        If SelectedMetroStation IsNot Nothing Then
            Return "метро " & SelectedMetroStation.StationName
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Хлебные крошки страницы поиска: Главная / Поиск отелей / <куда ищем>.
    '''
    ''' Последний пункт — без ссылки: у страницы поиска нет "родителя", на который стоило бы
    ''' вести, а сама выдача и есть текущее место. Город и улица тоже без ссылок: здесь
    ''' известны только их названия (резолвятся по координатам, см. GetNearbyCityName), а
    ''' для ссылки на лендинг нужен city_id, которого на этой странице нет.
    '''
    ''' Пустая строка, пока поиск не сделан: крошки из одной "Главной" ничего не сообщают.
    ''' </summary>
    Protected Function RenderBreadcrumbs() As String
        If Not HasSearched AndAlso Not YandexSearched Then
            Return ""
        End If

        Dim items As New List(Of HotelsFormat.BreadcrumbItem)
        items.Add(New HotelsFormat.BreadcrumbItem("Главная", "/"))

        items.Add(New HotelsFormat.BreadcrumbItem("Поиск отелей", ""))

        ' Название города берём резолвленное, а не loc из адреса: в loc лежит подпись для
        ' формы вида "центр Харбин", в крошках такое читается плохо. loc и yq — запасные
        ' варианты, когда город по координатам не определился (например, искали текстом).
        Dim place As String = ResolvedCityName
        ' Город, не подтверждённый выбранным местом, определён географически и может оказаться
        ' соседним — тогда подпись из формы честнее (см. SearchedPlaceFromLoc). У поиска по
        ' конкретной улице ниже и так есть свой пункт, туда не лезем.
        If String.IsNullOrEmpty(ResolvedStreetName) AndAlso Not LocationCityResolvedByPlace Then
            Dim placeFromLoc As String = SearchedPlaceFromLoc()
            If Not String.IsNullOrEmpty(placeFromLoc) Then
                place = placeFromLoc
            End If
        End If
        If String.IsNullOrEmpty(place) Then
            place = Q("loc").Trim()
        End If
        If String.IsNullOrEmpty(place) Then
            place = Q("yq").Trim()
        End If

        If Not String.IsNullOrEmpty(place) Then
            items.Add(New HotelsFormat.BreadcrumbItem(place, ""))
        End If

        ' Улица уточняет город, поэтому идёт отдельным пунктом после него.
        If Not String.IsNullOrEmpty(ResolvedStreetName) AndAlso
           Not String.Equals(ResolvedStreetName, place, StringComparison.OrdinalIgnoreCase) Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedStreetName, ""))
        End If

        ' Выбранное место — тоже уточнение города, отдельным пунктом после него
        ' ("Главная / Поиск отелей / Москва / метро Аникеевка").
        Dim selectedPlace As String = SelectedLocationLabel()
        If Not String.IsNullOrEmpty(selectedPlace) AndAlso
           Not String.Equals(selectedPlace, place, StringComparison.OrdinalIgnoreCase) Then
            items.Add(New HotelsFormat.BreadcrumbItem(selectedPlace, ""))
        End If

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ''' <summary>
    ''' Значение параметра поиска строго из query string — для проверки подписи. Q() здесь не
    ''' годится: он умеет подставлять значения через QueryOverrides (см. street_id), а
    ''' подписывали мы то, что реально стоит в адресе.
    ''' </summary>
    Private Function RawQueryValue(name As String) As String
        Dim value As String = Request.QueryString(name)
        If value Is Nothing Then
            Return ""
        End If
        Return value
    End Function

    ''' <summary>
    ''' Есть ли в адресе хоть один параметр поиска. Пустой /online (без параметров) до
    ''' страницы вообще не доходит — правило Rewrites_online_empty_to_home в web.config
    ''' уводит его на главную, — но проверять подпись у адреса без параметров всё равно
    ''' незачем.
    ''' </summary>
    Private Function HasSearchParams() As Boolean
        For Each name As String In SearchUrlSignature.SignedParamNames
            If Not String.IsNullOrEmpty(RawQueryValue(name)) Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' Приводит значение параметра поиска к допустимому виду. Вызывается один раз — на
    ''' отправке формы, перед подписью, — поэтому дальше по ссылкам ходят уже проверенные
    ''' значения, и подпись закрепляет именно их.
    '''
    ''' Смысл не в защите от кривого ввода (форма и так шлёт разумное), а в том, чтобы
    ''' подписанным оказалось только то, что мы сами считаем допустимым: радиус в 5000 км
    ''' или тысяча гостей не должны получить подпись и начать ходить по ссылкам как
    ''' законный поиск.
    ''' </summary>
    Private Shared Function NormalizeSearchParam(name As String, rawValue As String) As String
        Dim value As String = If(rawValue, "").Trim()
        If value.Length = 0 Then
            Return ""
        End If

        Select Case name
            Case "lat", "lng"
                Dim coord As Double
                If Not HotelsDb.TryParseInvariant(value, coord) Then
                    Return ""
                End If
                Dim limit As Double = If(name = "lat", 90.0, 180.0)
                If coord < -limit OrElse coord > limit Then
                    Return ""
                End If
                Return coord.ToString("0.######", CultureInfo.InvariantCulture)

            Case "radius"
                Dim radius As Double
                If Not HotelsDb.TryParseInvariant(value, radius) Then
                    Return ""
                End If
                ' Верхняя граница — как у поиска по bigdata: дальше 100 км выдача всё равно
                ' не расширяется (см. usp_LandingHotelSearch).
                If radius < 1 Then radius = 1
                If radius > 100 Then radius = 100
                Return radius.ToString("0.##", CultureInfo.InvariantCulture)

            Case "adults"
                Dim adults As Integer
                If Not Integer.TryParse(value, adults) Then
                    Return ""
                End If
                If adults < 1 Then adults = 1
                If adults > 10 Then adults = 10
                Return adults.ToString(CultureInfo.InvariantCulture)

            Case "children_ages"
                ' Список возрастов через запятую. Каждый — 0..17, не больше десяти детей.
                Dim ages As New List(Of String)
                For Each part As String In value.Split(","c)
                    Dim age As Integer
                    If Integer.TryParse(part.Trim(), age) AndAlso age >= 0 AndAlso age <= 17 Then
                        ages.Add(age.ToString(CultureInfo.InvariantCulture))
                    End If
                    If ages.Count >= 10 Then Exit For
                Next
                Return String.Join(",", ages)

            Case "checkin", "checkout"
                Dim parsed As Date
                If Not Date.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                          DateTimeStyles.None, parsed) Then
                    Return ""
                End If
                ' Прошлое и слишком далёкое будущее не подписываем: заезда в прошлом не
                ' бывает, а год вперёд — уже не поиск, а перебор.
                If parsed < Date.Today Then
                    parsed = Date.Today
                End If
                If parsed > Date.Today.AddDays(365) Then
                    parsed = Date.Today.AddDays(365)
                End If
                Return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

            Case "street_id", "ts"
                Dim number As Long
                If Not Long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, number) OrElse number < 0 Then
                    Return ""
                End If
                Return number.ToString(CultureInfo.InvariantCulture)

            Case "ya"
                Return If(value = "1", "1", "")

            Case Else
                ' yq и loc — свободный текст (название города). Ограничиваем длину, чтобы
                ' в подписанном адресе не оказалось километровой строки.
                If value.Length > 200 Then
                    value = value.Substring(0, 200)
                End If
                Return value
        End Select
    End Function

    ''' <summary>
    ''' Собирает подписанный адрес выдачи из значений отправленной формы. Даты дополнительно
    ''' сверяются между собой: выезд обязан быть позже заезда, иначе Яндекс вернёт ошибку.
    ''' </summary>
    Private Function BuildSignedSearchUrl() As String
        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each name As String In SearchUrlSignature.SignedParamNames
            values(name) = NormalizeSearchParam(name, Request.Form(name))
        Next

        Dim checkIn As Date
        Dim checkOut As Date
        Dim hasCheckIn As Boolean = Date.TryParseExact(values("checkin"), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, checkIn)
        Dim hasCheckOut As Boolean = Date.TryParseExact(values("checkout"), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, checkOut)

        If hasCheckIn AndAlso hasCheckOut AndAlso checkOut <= checkIn Then
            values("checkout") = checkIn.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End If

        Dim query As New List(Of String)
        For Each name As String In SearchUrlSignature.SignedParamNames
            If Not String.IsNullOrEmpty(values(name)) Then
                query.Add(name & "=" & HttpUtility.UrlEncode(values(name)))
            End If
        Next

        Dim signature As String = SearchUrlSignature.Compute(Function(name) values(name))
        If Not String.IsNullOrEmpty(signature) Then
            query.Add(SearchUrlSignature.ParamName & "=" & signature)
        End If

        ' Фильтры и сортировка идут следом, уже без подписи: их человек и так меняет по
        ' ссылкам на странице, подписывать их значило бы ломать эти ссылки. Длину всё же
        ' ограничиваем — в адрес не должна попасть километровая строка.
        ' Form.GetValues, а не Form(name): у чекбоксных фильтров скрытых полей с одним именем
        ' несколько, и Form(name) склеил бы их в "4,5" — в адресе параметр должен повториться,
        ' иначе фильтр на той стороне не прочитается (см. ReadSelectedStars и рядом).
        For Each name As String In CarriedFilterParamNames.Concat(CarriedLocationParamNames)
            Dim formValues As String() = Request.Form.GetValues(name)
            If formValues Is Nothing Then
                Continue For
            End If
            For Each rawValue As String In formValues
                Dim value As String = If(rawValue, "").Trim()
                If value.Length > 200 Then
                    value = value.Substring(0, 200)
                End If
                If value.Length > 0 Then
                    query.Add(name & "=" & HttpUtility.UrlEncode(value))
                End If
            Next
        Next

        If query.Count = 0 Then
            Return "/"
        End If
        Return SelfPage & "?" & String.Join("&", query)
    End Function

    ''' <summary>
    ''' Сколько живёт поиск. Дольше — выдача уже не про сегодняшние цены и свободные номера.
    ''' </summary>
    Private Const SearchLifetimeHours As Double = 5

    ''' <summary>
    ''' То же число секундами — для скрипта на самой странице.
    '''
    ''' Зачем он нужен. Проверка ниже (IsSearchExpired) работает, только когда запрос дошёл
    ''' до сервера. По кнопке «назад» он не доходит: браузер показывает страницу из своей
    ''' памяти, не спрашивая нас (ради этого с ответа и снят no-store — иначе каждый
    ''' возврат означал полную пересборку с живым поиском у партнёра). Значит вернуться к
    ''' вчерашней выдаче можно, минуя проверку, — и страница должна отсечь это сама.
    '''
    ''' Значение одно на обе проверки и берётся отсюда: разойдись они, серверная и
    ''' браузерная сторона спорили бы о возрасте одного и того же поиска.
    ''' </summary>
    Protected ReadOnly Property SearchLifetimeSeconds As Integer
        Get
            Return CInt(SearchLifetimeHours * 3600)
        End Get
    End Property

    ''' <summary>
    ''' Фильтры и сортировка, которые переживают новый поиск: сменили даты или город — выбор
    ''' слева остаётся. Номера страниц (page/ypage) сюда намеренно не входят: новая выдача
    ''' начинается с первой страницы, иначе человек попал бы на седьмую страницу нового
    ''' поиска, а то и за её пределы.
    ''' </summary>
    Private Shared ReadOnly CarriedFilterParamNames As String() = {
        "stars", "ytype", "yflags", "meal", "center", "pricemin", "pricemax", "minrating",
        "minstars", "type", "sort", "ysort", "cur"
    }

    ''' <summary>
    ''' Выбранное место (метро/район/пляж) — тоже переживает новый поиск, но списком отдельно
    ''' от CarriedFilterParamNames: это id из справочника конкретного города, и при смене места
    ''' поиска форма их обнуляет (см. CarriedLocationFields в SearchForm.ascx и
    ''' yaClearSearchCoords в search-form.js), а звёзды с сортировкой — нет.
    ''' </summary>
    Private Shared ReadOnly CarriedLocationParamNames As String() = {"metro", "district", "beach", "city_id"}

    ''' <summary>
    ''' Сколько отелей считаем приличной выдачей. Меньше — стоит попробовать ещё раз
    ''' (текстовый поиск) или расширить радиус (поиск по координатам), см. HandleYandexSearch.
    ''' </summary>
    Private Const MinResultsTarget As Integer = 10

    ''' <summary>
    ''' True, если поиск сделан больше SearchLifetimeHours назад. Метка ts — Unix-время в
    ''' секундах, его ставит скрипт формы при отправке.
    '''
    ''' Нет метки, она нечисловая или из будущего — False, то есть страница показывается как
    ''' обычно. Так и задумано: метки нет у ссылок, сохранённых до этой правки, у переходов
    ''' с карты и вообще у всего, что собрало адрес само. Отправлять посетителя на главную
    ''' из-за того, что мы не знаем возраст поиска, было бы хуже, чем показать выдачу.
    ''' "Из будущего" — это часы посетителя, сбитые вперёд; отрицательный возраст тоже не
    ''' повод никуда уводить.
    ''' </summary>
    Private Function IsSearchExpired() As Boolean
        Dim tsRaw As String = Q("ts")
        If String.IsNullOrEmpty(tsRaw) Then
            Return False
        End If

        Dim tsSeconds As Long
        If Not Long.TryParse(tsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, tsSeconds) Then
            Return False
        End If

        Dim ageHours As Double = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - tsSeconds) / 3600.0
        Return ageHours > SearchLifetimeHours
    End Function

    Protected Function ShowDistanceLine(distanceKmValue As Object) As Boolean
        Return Not String.IsNullOrEmpty(EffectiveDistanceLabel()) AndAlso distanceKmValue IsNot Nothing
    End Function

    Protected Function FormatDistanceLine(distanceKmValue As Object) As String
        Return HotelsFormat.FormatDistanceLine(distanceKmValue, EffectiveDistanceLabel())
    End Function

    Protected Function FormatOfferInfo(roomTypeValue As Object, mealTypeValue As Object, roomCountValue As Object) As String
        Return HotelsFormat.FormatOfferInfo(roomTypeValue, mealTypeValue, roomCountValue)
    End Function

    Protected Function FormatYandexPrice(priceValue As Object, currencyValue As Object) As String
        Return HotelsFormat.FormatYandexPrice(priceValue, currencyValue)
    End Function

    Protected Function FormatStayInfo() As String
        Return HotelsFormat.FormatStayInfo(YandexNights, YandexAdults)
    End Function

    ''' <summary>
    ''' Строит разметку галереи фото для карточки отеля (десктоп): несколько фото со стрелками
    ''' и точками-индикаторами, переключение через JS (см. hotel-gallery-* в &lt;script&gt; внизу
    ''' Search_yandex.aspx). Если фото одно или их нет — просто одна картинка/заглушка, без стрелок.
    ''' </summary>
    Protected Function RenderImageGallery(imageUrlsValue As Object, nameValue As Object, Optional isPriority As Boolean = False) As String
        Return HotelsFormat.RenderImageGallery(imageUrlsValue, nameValue, isPriority)
        ' По решению владельца 11.12.2026 галерей в выдаче /online нет: показываем один кадр.
        ' Лента с точками и стрелками на каждой карточке — это десятки лишних запросов и
        ' заметный вес страницы, а человеку для выбора хватает одного снимка.
        Dim urls As List(Of String) = TryCast(imageUrlsValue, List(Of String))

        If urls Is Nothing OrElse urls.Count = 0 Then
            Return ""
        End If

        Dim onlyFirst As New List(Of String)()
        onlyFirst.Add(urls(0))

        ' Через общий RenderImageGallery: он держит разметку и атрибуты загрузки в одном
        ' месте, а при одном кадре не рисует ни стрелок, ни точек.
        Return HotelsFormat.RenderImageGallery(onlyFirst, nameValue, isPriority)
    End Function

    ''' <summary>
    ''' Атрибуты loading/fetchpriority для одиночного &lt;img&gt; карточки (не через галерею) —
    ''' первая карточка списка (обычно LCP-элемент страницы) без loading="lazy" и с
    ''' fetchpriority="high", остальные — как раньше, lazy.
    ''' </summary>
    Protected Function ImagePriorityAttrs(isFirst As Boolean) As String
        If isFirst Then
            Return "loading=""eager"" fetchpriority=""high"""
        End If
        Return "loading=""lazy"""
    End Function

    ''' <summary>
    ''' Данные, подмешанные из bigdata.dbo.Hotels по совпадению hotel_id (время заезда/выезда +
    ''' число отзывов) — для строки под названием отеля в карточке Яндекса. Возвращает "",
    ''' если совпадения не было или в нём нет этих полей.
    ''' </summary>
    Protected Function FormatLocalMatchInfo(localMatchValue As Object) As String
        Dim localMatch As BigDataHotel = TryCast(localMatchValue, BigDataHotel)
        If localMatch Is Nothing Then
            Return ""
        End If

        Dim parts As New List(Of String)()

        Dim checkInOut As String = HotelsFormat.FormatCheckInOut(localMatch.CheckIn, localMatch.CheckOut)
        If Not String.IsNullOrEmpty(checkInOut) Then
            parts.Add(checkInOut)
        End If

        If localMatch.TotalReviewCount IsNot Nothing Then
            parts.Add(HotelsFormat.FormatReviewCount(localMatch.TotalReviewCount))
        End If

        Return String.Join(" · ", parts)
    End Function

    ''' <summary>
    ''' Удобства из локального совпадения (bigdata.dbo.Hotels), в виде готовой строки бейджей
    ''' через запятую — например "Wi-Fi, Парковка, Ресторан". Показывает не больше 5. Возвращает
    ''' "", если совпадения нет или удобств нет.
    ''' </summary>
    Protected Function FormatLocalAmenities(localMatchValue As Object) As String
        Dim localMatch As BigDataHotel = TryCast(localMatchValue, BigDataHotel)
        If localMatch Is Nothing OrElse localMatch.Amenities Is Nothing OrElse localMatch.Amenities.Count = 0 Then
            Return ""
        End If

        Dim labels As New List(Of String)()
        For Each key As String In localMatch.Amenities
            Dim label As String = Nothing
            If HotelsDb.AmenityLabels.TryGetValue(key, label) Then
                labels.Add(label)
            End If
            If labels.Count >= 5 Then
                Exit For
            End If
        Next

        Return String.Join(", ", labels)
    End Function



    ''' <summary>
    ''' Это запрос страницы /online (а не Search_yandex.aspx напрямую и не лендинг).
    '''
    ''' Нужен, чтобы включить островковую выдачу на /online для всех городов: адрес
    ''' /online переписывается на этот файл (правило Rewrites_online в web.config), и
    ''' RawUrl сохраняет исходный путь, а Path — уже подменённый.
    ''' </summary>
    Private Function IsOnlinePageRequest() As Boolean
        Dim raw As String = If(Request.RawUrl, "")
        Return raw.StartsWith("/online", StringComparison.OrdinalIgnoreCase) OrElse _
               raw.StartsWith("~/online", StringComparison.OrdinalIgnoreCase)
    End Function
    ''' <summary>
    ''' Сколько гостиниц за один запрос дозапрашиваем у API Островка, если их нет в фиде.
    '''
    ''' У Островка лимит частоты (в отладке видно окно вида 10 запросов в минуту), поэтому
    ''' берём столько, сколько видно на первой странице выдачи, и кэшируем описания на сутки:
    ''' следующий показ тех же гостиниц идёт уже без запросов.
    ''' </summary>
    Private Const OstrovokInfoPerRequestLimit As Integer = 12

    ''' <summary>
    ''' Описание гостиницы Островка (hotel/info) с кэшем на сутки. Нужно для стран, по которым
    ''' нет выгрузки фида PartnerFeed: в ответе поиска нет ни названия, ни координат, ни фото,
    ''' и без этого запроса карточку не собрать.
    ''' </summary>
    Private Function OstrovokInfoCached(client As OstrovokApiClient, idSlug As String) As OstrovokStaticHotel
        If String.IsNullOrEmpty(idSlug) Then
            Return Nothing
        End If

        Dim key As String = "h24_ostrovok_info|" & idSlug.Trim().ToLowerInvariant()
        Dim cached As OstrovokStaticHotel = TryCast(HttpRuntime.Cache(key), OstrovokStaticHotel)

        If cached IsNot Nothing Then
            Return cached
        End If

        Dim info As OstrovokStaticHotel = client.HotelInfo(idSlug)
        If info Is Nothing Then
            Return Nothing
        End If

        HttpRuntime.Cache.Insert(key, info, Nothing, DateTime.UtcNow.AddHours(24), Cache.NoSlidingExpiration)
        Return info
    End Function
    ''' <summary>
    ''' Метка места клика для партнёра: на выдаче /online всегда affiliate_vid=online.
    '''
    ''' Партнёр по affiliate_vid различает, откуда пришёл человек (город, топ-виджет, форма
    ''' поиска). На живой выдаче это должна быть сама выдача, а не название города: город
    ''' уже приезжает в affiliate_clid и в самом адресе гостиницы.
    '''
    ''' Если параметр уже стоит — меняем значение, а не дописываем второй: два affiliate_vid
    ''' в адресе часть систем считает битой меткой (та же причина, что у StripAffiliateParams).
    ''' Ссылки не на Яндекс не трогаем: у Островка свои метки.
    ''' </summary>
    Private Function WithOnlineAffiliateVid(url As String) As String
        If String.IsNullOrEmpty(url) Then
            Return url
        End If

        If url.IndexOf("travel.yandex.ru", StringComparison.OrdinalIgnoreCase) < 0 Then
            Return url
        End If

        Dim pattern As String = "([?&])affiliate_vid=[^&]*"
        Dim withVid As String

        If System.Text.RegularExpressions.Regex.IsMatch(url, pattern) Then
            withVid = System.Text.RegularExpressions.Regex.Replace(url, pattern, "$1affiliate_vid=online")
        Else
            withVid = url & (If(url.Contains("?"), "&", "?")) & "affiliate_vid=online"
        End If

        ' Маркировка рекламы на всех партнёрских ссылках Яндекса (см. HotelsFormat.WithYandexErid).
        Return HotelsFormat.WithYandexErid(withVid)
    End Function
End Class
