Imports System
Imports System.Web
Imports HotelsApp

''' <summary>
''' Общий футер сайта (копирайт + навигация) — подключается директивой Register на каждой
''' странице (см. Footer.ascx), тегом uc:Footer, чтобы редактировать в одном месте.
''' </summary>
Public Class SiteFooter
    Inherits System.Web.UI.UserControl

    Protected ReadOnly Property CurrentYear As Integer
        Get
            Return DateTime.Now.Year
        End Get
    End Property

    ''' <summary>
    ''' Вошёл ли посетитель. Спрашивается здесь затем, что подвал стоит на КАЖДОЙ
    ''' странице сайта и это единственное общее место, откуда можно сказать об этом
    ''' скрипту избранного (wishlist.js). Проверка дешёвая: разбор одной подписанной
    ''' cookie, ответ держится в пределах запроса (Accounts.Current).
    ''' </summary>
    Protected ReadOnly Property AccountSignedIn As Boolean
        Get
            Return Accounts.Current() IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' Разовый ключ формы для ручки избранного. Тот же самый, что у форм входа и
    ''' регистрации: он парный к cookie h24_fk, и без него ручка /favorites.ashx запрос
    ''' не примет. Скрипту он нужен потому, что саму cookie входа прочитать нельзя —
    ''' она HttpOnly, и это правильно.
    ''' </summary>
    Protected ReadOnly Property AccountFormKey As String
        Get
            Return Accounts.FormToken(Context)
        End Get
    End Property

    ''' <summary>
    ''' Показывать ли ссылку на учётную запись в подвале и в мобильном меню.
    '''
    ''' Какое-то время была выключена: страницы /register, /login и /account работали и
    ''' открывались по прямому адресу, но пока владелец их проверял, звать на них
    ''' посетителей было незачем. Проверил — включено обратно, его же решением, вместе со
    ''' значком посетителя в шапках (HotelsApp.Accounts.HeaderAvatar).
    ''' </summary>
    Protected ReadOnly Property ShowAccountLink As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>
    ''' Куда ведёт ссылка на учётную запись: вошёл — в кабинет, не вошёл — на вход.
    '''
    ''' Спрашиваем Accounts.Current(), а он разбирает ОДНУ cookie и держит разобранное в
    ''' пределах запроса. К базе этот подвал не обращается и обращаться не должен: он стоит
    ''' на каждой странице сайта, и лишний запрос здесь — это лишний запрос везде.
    ''' </summary>
    Protected ReadOnly Property AccountLinkUrl As String
        Get
            If Accounts.Current() Is Nothing Then
                Return "/login"
            End If

            Return "/account"
        End Get
    End Property

    Protected ReadOnly Property AccountLinkText As String
        Get
            If Accounts.Current() Is Nothing Then
                Return "Вход"
            End If

            Return "Кабинет"
        End Get
    End Property

    ''' <summary>
    ''' Показывать ли кнопку выбора валюты в мобильной панели. Ставит её страница, у которой
    ''' выдача идёт через Островок (Landing.aspx.vb и Search_yandex.aspx.vb): валюта есть
    ''' только там, а панель — общая для всего сайта.
    '''
    ''' Кнопка нужна именно здесь, а не только в шапке: на телефоне настоящая шапка
    ''' (.site-header) скрыта совсем — см. @media (max-width:760px) в site.css, — и кнопка
    ''' валюты в ней не видна. Её место на узком экране занимает эта панель: footer.js
    ''' переносит её первым элементом body.
    '''
    ''' Сам выбор открывает модал страницы (openCurrencyModal), поэтому кнопка и не знает,
    ''' из чего выбирать: список валют и то, куда уходит выбор, у лендинга и у поиска разные.
    ''' </summary>
    ''' <summary>
    ''' Рисовать ли счётчики посещаемости (Метрика, Google Analytics и своя картинка для
    ''' клиентов без JavaScript). По умолчанию да — подвал стоит на всех страницах сайта.
    '''
    ''' Выключают его страницы учётной записи: /register, /login, /account. Считать их
    ''' вместе с остальным сайтом нечего — это не содержание, а служебные формы, и в
    ''' отчётах они только портили бы картину входов и отказов; а Вебвизор Метрики пишет
    ''' ещё и то, что человек набирает на странице.
    ''' </summary>
    Public Property ShowCounters As Boolean = True

    Public Property ShowCurrencyButton As Boolean = False

    ''' <summary>Подпись кнопки — знак валюты и её код ("₸ KZT").</summary>
    Public Property CurrencyButtonLabel As String = ""

    ''' <summary>
    ''' Адрес невидимой картинки, которая стоит в блоке noscript (см. Footer.ascx).
    '''
    ''' Зачем она. Браузер загружает содержимое noscript только когда JavaScript выключен или
    ''' не исполняется вовсе. Значит каждое обращение к этой картинке в логе IIS — клиент без
    ''' JS, то есть почти наверняка не человек. Кто это был, видно на /stat?view=logs.
    '''
    ''' Своего обработчика у неё нет и базы она не трогает: это обычный файл px.gif в 43
    ''' байта, а считает обращения разбор логов, который на /stat уже есть.
    '''
    ''' Два параметра в адресе, и оба по делу:
    '''   p — путь страницы. Без него в логе видно только саму картинку, и непонятно, где её
    '''       загрузили. На реферер полагаться нельзя: шлют его не все.
    '''   t — метка времени. Она делает адрес уникальным, иначе браузер и промежуточные
    '''       прокси отдали бы картинку из кэша, и второе обращение того же клиента в лог бы
    '''       не попало. Нам же интересно именно "сколько раз и когда".
    '''
    ''' Путь берётся ИСХОДНЫЙ, тот, что набрал посетитель, а не тот, на который IIS переписал
    ''' запрос правилами из web.config. Разница не теоретическая: на лендинге /moskva/1
    ''' Request.Url.AbsolutePath возвращает /Landing.aspx, и в логе у всех лендингов сайта
    ''' была бы одна и та же строка.
    '''
    ''' Исходный адрес модуль переписывания кладёт в серверную переменную HTTP_X_ORIGINAL_URL.
    ''' Её может не оказаться (запрос пришёл на реальный файл и ничего не переписывалось),
    ''' тогда берём RawUrl. Строку запроса отрезаем: метки рекламных кампаний к вопросу
    ''' "кто ходит без JS" отношения не имеют, а адрес картинки раздувают.
    '''
    ''' Имя System.Globalization ниже пишется целиком. После Imports System.Web короткое
    ''' Globalization становится неоднозначным: такое пространство имён есть и в System, и в
    ''' System.Web, и компилятор отказывается выбирать (BC30561).
    ''' </summary>
    Protected ReadOnly Property PixelUrl As String
        Get
            Dim pagePath As String = ""

            If Request IsNot Nothing Then
                pagePath = Request.ServerVariables("HTTP_X_ORIGINAL_URL")

                If String.IsNullOrEmpty(pagePath) Then
                    pagePath = Request.RawUrl
                End If

                If pagePath Is Nothing Then
                    pagePath = ""
                End If

                Dim cutAt As Integer = pagePath.IndexOf("?"c)

                If cutAt >= 0 Then
                    pagePath = pagePath.Substring(0, cutAt)
                End If
            End If

            Return "/px.gif?p=" & HttpUtility.UrlEncode(pagePath) &
                   "&t=" & DateTime.UtcNow.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)
        End Get
    End Property
End Class
