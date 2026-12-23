imports System
imports System.Collections.Generic
imports System.Configuration
imports System.Diagnostics
imports System.Globalization
imports System.IO
imports System.Linq
imports System.Text
imports System.Web
imports System.Web.Caching

namespace HotelsApp

    ''' <summary>
    ''' Одна строка свода "значение — сколько раз".
    ''' </summary>
    Public Class IisCountRow
        Public Property Key As String = ""
        Public Property Count As Integer
    End Class

    ''' <summary>
    ''' Адрес и его время ответа: медиана, 95-й процентиль, максимум и сколько запросов
    ''' набралось.
    ''' </summary>
    Public Class IisSlowPage
        Public Property Url As String = ""
        Public Property MedianMs As Integer
        Public Property P95Ms As Integer
        Public Property MaxMs As Integer
        Public Property Count As Integer
    End Class

    ''' <summary>
    ''' Адрес, ответивший ошибкой сервера (5xx): код, сколько раз и когда в последний раз.
    '''
    ''' Время здесь не украшение. Ошибка 500 почти всегда с чем-то связана — с выкладкой,
    ''' с накатыванием процедуры, с ночным заданием, — и первый вопрос по ней не "где", а
    ''' "когда началось". Без времени последнего случая приходится лезть в сам лог.
    ''' </summary>
    Public Class IisErrorPage
        Public Property Url As String = ""
        Public Property Code As String = ""
        Public Property Count As Integer
        Public Property LastSeenUtc As String = ""

        ''' <summary>Кто словил ошибку в последний раз. Вместе с LastSeenUtc это полный
        ''' ответ на "кто и когда": по агенту сразу видно, бот это или живой браузер.</summary>
        Public Property LastIp As String = ""
        Public Property LastAgent As String = ""

        ''' <summary>
        ''' Сколько РАЗНЫХ адресов словили эту ошибку. Отличает две совершенно разные
        ''' истории: четыре ошибки с одного адреса — это обходчик долбится в одно место,
        ''' четыре с четырёх — ломается у живых людей.
        ''' </summary>
        Public Property DistinctIpCount As Integer

        ''' <summary>Сами адреса — только чтобы посчитать разные. Потолок есть: сломанную
        ''' страницу может обходить и тысяча адресов, а память не резиновая.</summary>
        Friend Property Ips As New HashSet(Of String)(StringComparer.Ordinal)
    End Class

    ''' <summary>
    ''' Один запрос, которому мы ответили 403 — строка выборки, а не сводки.
    '''
    ''' Сводка по адресам (IisBlockedIp ниже) отвечает на вопрос «кто» и «сколько».
    ''' Эта выборка отвечает на вопрос «что именно просили»: с параметрами запроса,
    ''' которые в сводке не видны, а в них весь смысл. Перебор каталога узнаётся
    ''' ровно по ним — letter, part_area_id и sort во всех сочетаниях.
    ''' </summary>
    Public Class IisBlockedRequest
        Public Property SeenAt As String = ""
        Public Property Ip As String = ""
        Public Property Url As String = ""
        Public Property Agent As String = ""
    End Class

    ''' <summary>
    ''' Адрес, которому мы ответили 403: сколько раз, со скольких разных User-Agent
    ''' и что он просил в последний раз.
    '''
    ''' Столбец «разных агентов» здесь не любопытство, а главный различитель двух
    ''' совершенно разных причин отказа. Живой человек из закрытой страны ходит с
    ''' ОДНИМ браузером, и в этом столбце у него будет 1. Перебор через пул прокси
    ''' меняет User-Agent от запроса к запросу, и у него будет четыре и больше
    ''' (на этом признаке построено правило IsUserAgentRotator в Global.asax).
    ''' То есть по одному числу видно, кого именно мы отбили.
    ''' </summary>
    Public Class IisBlockedIp
        Public Property Ip As String = ""
        Public Property Count As Integer
        Public Property DistinctAgentCount As Integer
        Public Property LastAgent As String = ""
        Public Property LastUrl As String = ""

        ''' <summary>Сами агенты — только чтобы посчитать разные. Потолок есть:
        ''' память не резиновая, а для ответа «один или много» десятка хватает.</summary>
        Friend Property Agents As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>
    ''' Готовый свод по логам за выбранные сутки.
    ''' </summary>
    ''' <summary>
    ''' Клиент, загрузивший пиксель из noscript (px.gif). Таких клиентов объединяет одно:
    ''' JavaScript у них выключен или не исполняется вовсе — иначе блок noscript браузер бы
    ''' пропустил и картинку не запросил.
    '''
    ''' Читать эту таблицу надо с осторожностью. Она показывает НЕ всех обходчиков, а только
    ''' тех, кто грузит картинки: простой скрипт на curl страницу заберёт, а за картинкой не
    ''' пойдёт, и сюда не попадёт. Зато попавший сюда клиент точно не человек с обычным
    ''' браузером.
    ''' </summary>
    Public Class IisPixelClient
        Public Property Ip As String = ""
        Public Property Count As Integer
        Public Property LastAgent As String = ""

        ''' <summary>Страница, с которой пиксель запросили последний раз. Берётся из параметра
        ''' p в адресе картинки, а не из реферера: реферер шлют не все.</summary>
        Public Property LastPage As String = ""

        ''' <summary>Когда видели последний раз, в виде "ГГГГ-ММ-ДД ЧЧ:ММ:СС" по UTC — ровно
        ''' так, как пишет IIS.</summary>
        Public Property SeenAt As String = ""
    End Class

    ''' <summary>
    ''' Поведение одного адреса: сколько страниц забрал и сколько при этом запросил статики
    ''' (картинки, стили, скрипты, шрифты).
    '''
    ''' Ради одного числа всё и считается: у живого человека на каждую страницу приходится
    ''' три-четыре десятка обращений к статике — браузер тянет оформление, картинки
    ''' гостиниц, шрифты. У парсера на curl или requests статики НОЛЬ: ему нужен только
    ''' HTML, остальное он не запрашивает, потому что не рисует страницу.
    '''
    ''' Чего так НЕ поймать: парсера на настоящем браузере (Puppeteer, Playwright,
    ''' Selenium). Он грузит всё как человек, и в этой таблице будет выглядеть человеком.
    ''' Против него работают другие средства — ограничение запросов в секунду и блокировки
    ''' по странам.
    ''' </summary>
    Public Class IisClientProfile
        Public Property Ip As String = ""

        ''' <summary>Обращений к страницам, то есть ко всему, что не статика.</summary>
        Public Property PageHits As Integer

        ''' <summary>Обращений к статике: картинки, css, js, шрифты.</summary>
        Public Property StaticHits As Integer

        Public Property LastAgent As String = ""
        Public Property LastPage As String = ""
        Public Property SeenAt As String = ""

        ''' <summary>Статики на одну страницу. Ноль — верный признак парсера, который берёт
        ''' только HTML.</summary>
        Public ReadOnly Property StaticPerPage As Double
            Get
                If PageHits <= 0 Then
                    Return 0
                End If

                Return CDbl(StaticHits) / CDbl(PageHits)
            End Get
        End Property
    End Class

    ''' <summary>Один час суток: сколько разных адресов и сколько страниц.</summary>
    Public Class IisHourBucket
        Public Property Hour As Integer

        ''' <summary>Сколько РАЗНЫХ адресов брали страницы в этот час. Главное число:
        ''' количество запросов легко накрутить с одного адреса, количество адресов — нет.</summary>
        Public Property Hosts As Integer

        ''' <summary>Сколько страниц взято за час. Рядом с числом адресов показывает,
        ''' по сколько страниц берёт один адрес.</summary>
        Public Property Hits As Integer
    End Class

    ''' <summary>
    ''' Хосты по часам за выбранные сутки — для графика на /clicks.
    '''
    ''' Отбор тот же, что у таблицы "Кто ходит прямо сейчас": только страницы (в адресе нет
    ''' точки, то есть ни картинок, ни .aspx), без /online, только ответы 200, без своего
    ''' адреса и без известных поисковых роботов. Одинаковый отбор не для красоты: иначе
    ''' график и таблица на одной странице показывали бы разное и спорили бы друг с другом.
    ''' </summary>
    Public Class IisHostsByHourStats
        ''' <summary>Сутки по МОСКОВСКОМУ времени. В журнале IIS время записано в UTC, и
        ''' перевод делается при разборе: см. BuildHostsByHourCore.</summary>
        Public Property Day As Date

        ''' <summary>Какой код ответа считали: "200", "403", "404", "5xx" или "" — все.</summary>
        Public Property StatusFilter As String = ""

        ''' <summary>Отсеивались ли боты — все, кто называет себя ботом, плюс запросы без
        ''' User-Agent. См. CountHostRow: при коде 200 они мешают (вопрос "сколько людей
        ''' пришло"), при остальных кодах — наоборот, самое интересное.</summary>
        Public Property CrawlersExcluded As Boolean

        ''' <summary>Ровно 24 часа, включая пустые: пропуск часа на графике читался бы как
        ''' "данных нет", а не как "в этот час никого не было".</summary>
        Public Property Hours As New List(Of IisHourBucket)

        ''' <summary>Разных адресов за сутки целиком. Это НЕ сумма по часам: один и тот же
        ''' адрес, заходивший в разные часы, посчитан здесь один раз.</summary>
        Public Property TotalHosts As Integer

        Public Property TotalHits As Integer

        ''' <summary>Самый высокий столбик — от него считается высота остальных.</summary>
        Public Property MaxHosts As Integer

        Public Property ErrorText As String = ""
        Public Property ElapsedMs As Long
    End Class

    ''' <summary>Адрес и сколько страниц он взял за последний час (см. IisHourStats).</summary>
    Public Class IisHourClient
        Public Property Ip As String = ""
        Public Property Count As Integer
        Public Property LastAgent As String = ""
        Public Property LastPage As String = ""
        Public Property SeenAt As String = ""
    End Class

    ''' <summary>
    ''' Свод за последний час: кто прямо сейчас ходит по сайту.
    '''
    ''' Считается отдельно от суточного свода и по другим правилам — запрос владельца:
    '''   только страницы: в адресе нет точки, то есть ни картинок, ни .aspx, ни .ashx;
    '''   без /online — это служебный раздел, не страницы сайта;
    '''   только успешные ответы 200;
    '''   без своего адреса и без известных поисковых роботов.
    '''
    ''' Остаётся то, ради чего свод и нужен: живые посетители вперемешку с чужими
    ''' обходчиками, и сразу видно, кто берёт десятки страниц за час.
    ''' </summary>
    Public Class IisHourStats
        Public Property Clients As New List(Of IisHourClient)

        ''' <summary>Сколько всего страниц взято за час (после всех отсечений).</summary>
        Public Property Hits As Integer

        ''' <summary>Границы окна по UTC — чтобы на странице было видно, за что именно
        ''' посчитано, а не просто "за час".</summary>
        Public Property FromUtc As DateTime
        Public Property ToUtc As DateTime

        Public Property ErrorText As String = ""
        Public Property ElapsedMs As Long
    End Class

    Public Class IisLogStats
        Public Property Files As New List(Of String)

        ''' <summary>Папка, из которой читали. На странице видна: иначе "логов нет" не
        ''' отличить от "смотрели не туда".</summary>
        Public Property UsedRoot As String = ""

        ''' <summary>Папки, которые не удалось прочитать (чужие права). Рядом с логами сайта
        ''' лежат логи FTP, и доступа к ним у пула приложения нет — это нормально, но знать
        ''' об этом надо: иначе "логов нет" не отличить от "логи есть, но их не показали".</summary>
        Public Property SkippedFolders As New List(Of String)
        Public Property TotalBytes As Long
        Public Property LinesRead As Integer
        Public Property LinesSkipped As Integer
        Public Property Counted As Integer
        Public Property ElapsedMs As Long
        Public Property ErrorText As String = ""

        Public Property ByDay As New List(Of IisCountRow)
        Public Property ByStatus As New List(Of IisCountRow)
        Public Property TopPages As New List(Of IisCountRow)
        Public Property SlowPages As New List(Of IisSlowPage)
        Public Property Bots As New List(Of IisCountRow)
        Public Property BlockedAgents As New List(Of IisCountRow)
        Public Property BlockedIps As New List(Of IisBlockedIp)

        ''' <summary>Сами запросы с отказом 403, самые свежие сверху.</summary>
        Public Property BlockedRequests As New List(Of IisBlockedRequest)
        Public Property NotFound As New List(Of IisCountRow)

        ''' <summary>Адреса, ответившие ошибкой сервера (5xx). Самое важное на этой
        ''' странице: 404 бывают от чужих сканеров, а 500 — всегда наши.</summary>
        Public Property ServerErrors As New List(Of IisErrorPage)

        ''' <summary>Сколько всего ответов 5xx за период.</summary>
        Public Property ServerErrorHits As Integer

        ''' <summary>
        ''' Сколько РАЗНЫХ адресов получили отказ 403. Отвечает на главный вопрос по этому
        ''' своду: кого мы отбиваем. Десяток адресов — это пара назойливых обходчиков.
        ''' Тысячи — это блокировка по странам, то есть живые люди.
        ''' </summary>
        Public Property BlockedDistinctIps As Integer
        Public Property Referers As New List(Of IisCountRow)
        Public Property ClientIps As New List(Of IisCountRow)

        ''' <summary>
        ''' Адреса, которые берут страницы и почти не берут статику, — самые активные сверху.
        ''' Отбор и его порог описаны у IisLogReader.NoStaticClients.
        ''' </summary>
        Public Property NoStaticClients As New List(Of IisClientProfile)

        ''' <summary>Сколько всего таких адресов нашлось (список показывается не целиком).</summary>
        Public Property NoStaticCount As Integer

        ''' <summary>Клиенты, загрузившие noscript-пиксель, самые частые сверху.</summary>
        Public Property PixelClients As New List(Of IisPixelClient)

        ''' <summary>Сколько всего обращений к пикселю за период.</summary>
        Public Property PixelHits As Integer

        Public Property HumanHits As Integer
        Public Property BotHits As Integer
        Public Property EmptyAgentHits As Integer

        ''' <summary>
        ''' Код ответа, по которому отобраны строки. Пусто значит "все коды".
        '''
        ''' Хранится в своде, а не только в адресе страницы: свод кладётся в кэш, и по нему
        ''' надо видеть, что именно посчитано. Иначе отфильтрованный свод не отличить от
        ''' полного, а числа в плитках у них разные.
        ''' </summary>
        Public Property StatusFilter As String = ""
    End Class

    ''' <summary>
    ''' Заходы роботов Яндекса по времени: по дням (Days суток, первая — FirstDay), по
    ''' часам выбранных суток (24 числа) и по минутам выбранного часа (60 чисел).
    ''' Время московское. Строит IisLogReader.BuildYandexBot одним проходом по журналам.
    ''' </summary>
    Public Class IisYandexBotStats
        ''' <summary>Выбранные московские сутки.</summary>
        Public Property Day As Date = Date.MinValue

        ''' <summary>Выбранный час этих суток (0..23).</summary>
        Public Property Hour As Integer = 0

        ''' <summary>Сколько суток в дневном графике (включая выбранные).</summary>
        Public Property Days As Integer = 14

        ''' <summary>Первый день дневного графика (по Москве).</summary>
        Public Property FirstDay As Date = Date.MinValue

        ''' <summary>Запросов роботов Яндекса по дням: длина Days, первая — FirstDay.</summary>
        Public Property DayCounts As Integer()

        ''' <summary>Запросов роботов Яндекса по часам выбранных суток: 24 числа.</summary>
        Public Property HourCounts As Integer()

        ''' <summary>Запросов роботов Яндекса по минутам выбранного часа: 60 чисел.</summary>
        Public Property MinuteCounts As Integer()

        ''' <summary>Запросов роботов за выбранные сутки.</summary>
        Public Property DayTotal As Integer = 0

        ''' <summary>Запросов роботов за весь дневной период.</summary>
        Public Property RangeTotal As Integer = 0

        Public Property ErrorText As String = ""
        Public Property ElapsedMs As Long

        ''' <summary>Когда (UTC) собран этот свод — чтобы на странице показать, на какое время данные.</summary>
        Public Property BuiltAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' Разбор логов IIS (формат W3C) для страницы /stat?view=logs.
    '''
    ''' Зачем, если есть Метрика и GA4. Те считают только тех, у кого выполнился JavaScript:
    ''' боты, блокировщики и люди с выключенным JS туда не попадают вовсе. В логе лежат ВСЕ
    ''' дошедшие до сервера запросы — включая те, что мы сами отбили кодом 403 (Amazonbot,
    ''' блокировка по странам), все 404 и настоящее время ответа по каждому адресу.
    '''
    ''' Чего в логе НЕТ: ухода к партнёру. Клик по карточке уводит человека на
    ''' travel.yandex.ru или ostrovok.ru напрямую, мимо нашего сервера, — такого запроса в
    ''' логе не будет никогда. Это считают цели Метрики и событие partner_click в GA4.
    '''
    ''' То же самое умеет tools/iis_log_report.py, запускаемый через Actions на сервере
    ''' (workflow "IIS log report"). Здесь то же правило разбора, но с показом на странице:
    ''' смотреть выдачу в журнале задания неудобно, а ходить за ней в Actions — лишний шаг.
    ''' </summary>
    Public Class IisLogReader

        ''' <summary>Где лежат логи, если путь когда-нибудь поменяется. Настройка
        ''' необязательная: без неё берётся папка сайта, см. LogRoot.</summary>
        Public Const LogRootAppSettingName As String = "IisLogRoot"

        ''' <summary>
        ''' Папка логов этого сайта — подтверждена владельцем. Берётся первой, если
        ''' существует.
        '''
        ''' Почему зашита в коде, а не настройкой: appSettings в web.config RSA-зашифрован,
        ''' и дописать туда ключ без ключа шифрования с сервера нельзя, а ему в репозитории
        ''' не место. Путь при этом не секрет и не выдумка.
        '''
        ''' Польза не только в том, что работает без настройки: обход начинается сразу с
        ''' нужной папки и не заходит к соседям — логам FTP, к которым у пула приложения
        ''' прав нет. Быстрее, и на странице не появляется сообщение о пропущенных папках.
        ''' </summary>
        Private Const SiteLogRoot As String = "C:\inetpub\logs\LogFiles\hotel24\W3SVC3"

        ''' <summary>Общий корень логов IIS — запасной путь, если папки сайта на месте не
        ''' оказалось (сайт переехал, номер W3SVC сменился). Оттуда обход найдёт её сам,
        ''' просто дольше.</summary>
        Private Const DefaultLogRoot As String = "C:\inetpub\logs\LogFiles"

        ''' <summary>Разбор одних суток занимает секунды, а смотрят страницу подряд по
        ''' нескольку раз. Держим готовый свод четверть часа.</summary>
        Private Const CacheMinutes As Integer = 15

        ''' <summary>
        ''' Сколько адресов максимум держим в памяти для подсчёта времени ответа. Потолок
        ''' нужен: адрес с параметрами запроса у нас нормализуется до пути, но случайный
        ''' мусор от сканеров всё равно способен развести десятки тысяч разных строк, и без
        ''' ограничения разбор съел бы память рабочего процесса.
        ''' </summary>
        Private Const MaxTrackedUrls As Integer = 20000

        ''' <summary>Сколько замеров времени держим на один адрес. Для медианы и 95-го
        ''' процентиля этого с запасом, а память не растёт на популярных страницах.</summary>
        Private Const MaxSamplesPerUrl As Integer = 5000

        ''' <summary>Сколько разных адресов запоминаем на одну ошибку — для подсчёта. Больше
        ''' тысячи и не нужно: вывод "ошибка у многих" от этого не изменится.</summary>
        Private Const MaxErrorIps As Integer = 1000

        ''' <summary>Сколько адресов с отказом 403 держать в памяти. Блокировка по
        ''' странам даёт десятки тысяч разных адресов за сутки, а в своде видны верхние
        ''' двадцать пять. Дойдя до потолка, новые адреса перестают добавляться, но счёт
        ''' уже попавшим продолжается — именно они и нужны: самые настырные появляются
        ''' в логе рано.</summary>
        Private Const MaxBlockedIps As Integer = 20000

        ''' <summary>Сколько разных User-Agent запоминать на один адрес.</summary>
        Private Const MaxBlockedIpAgents As Integer = 10

        ''' <summary>Сколько запросов с отказом 403 держать в выборке. Их за сутки бывают
        ''' десятки тысяч, поэтому список подрезается: при достижении двойного потолка он
        ''' сортируется по времени и хвост отбрасывается. Так в памяти всегда не больше
        ''' двойного потолка, а остаются самые свежие — именно они и нужны.</summary>
        Private Const MaxBlockedRequests As Integer = 500

        ''' <summary>Расширения, которые не считаем страницами. Статика составляет
        ''' большую часть строк лога, и без отсева любой топ состоит из картинок.</summary>
        Private Shared ReadOnly StaticExtensions As New HashSet(Of String)(
            StringComparer.OrdinalIgnoreCase) From {
            ".css", ".js", ".map", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif",
            ".svg", ".ico", ".woff", ".woff2", ".ttf", ".eot", ".mp4", ".webm", ".txt",
            ".xml", ".json"}

        ''' <summary>
        ''' Признаки бота в User-Agent, без учёта регистра. Список сознательно скромный:
        ''' сюда попадает только то, что называет себя ботом прямо. Всё остальное считается
        ''' людьми — это честнее, чем записывать в боты по догадке.
        '''
        ''' ИИ-обходчики, открытые 23.12.2026 (решение владельца) — тот же список, что
        ''' AiCrawlerAgents в Global.asax. У части из них в User-Agent нет слова "bot"
        ''' (ChatGPT-User, Perplexity-User, Claude-User, anthropic-ai, meta-externalagent,
        ''' cohere, webzio, mistralai и т.д.), поэтому без этих маркеров график на /charts
        ''' считал бы их живыми посетителями — и после открытия ботов час их прихода
        ''' нарисовался бы огромным столбиком, сжав остальные. Править вместе с
        ''' AiCrawlerAgents.
        ''' </summary>
        Private Shared ReadOnly BotMarkers As String() = {
            "bot", "crawler", "spider", "slurp", "mediapartners", "facebookexternalhit",
            "python-requests", "go-http-client", "curl/", "wget", "headlesschrome",
            "apache-httpclient", "java/", "scrapy", "ahrefs", "semrush",
            "gptbot", "oai-searchbot", "chatgpt-user", "perplexity", "claude", "anthropic",
            "ccbot", "facebookbot", "meta-externalagent", "meta-externalfetcher", "youbot",
            "amazonbot", "cohere", "webzio", "omgili", "diffbot", "bytespider",
            "gemini-deep-research", "applebot", "duckassistbot", "mistralai", "ai2bot",
            "kangaroo", "pangubot", "petalbot", "semrushbot-ocob"}

        ''' <summary>
        ''' Откуда читать логи. По порядку: настройка, если задана; папка этого сайта, если
        ''' она на месте; общий корень логов IIS.
        ''' </summary>
        ''' <summary>
        ''' Роботы, которых НЕ показывает таблица "Кто ходит прямо сейчас" на /stat. Список
        ''' владельца: это те, чей обход нас устраивает, и в живой таблице они только мешают.
        ''' Сравнение по вхождению в User-Agent, без учёта регистра.
        '''
        ''' График посетителей на /charts отсекает шире — там IsBot, то есть все, кто
        ''' называет себя ботом. Разница намеренная: таблица живая, агент в ней виден, и
        ''' чужой обходчик в ней полезен; график отвечает на вопрос "сколько пришло людей",
        ''' и обходчик в этом числе — враньё.
        ''' </summary>
        Private Const HourSkipAgents as string = "yandexbot,googlebot,googleother,saelmon,bingbot,applebot"

        ''' <summary>Сколько адресов показывать в своде за час.</summary>
        Private Const MaxHourClients as integer = 200

        ''' <summary>На сколько минут запоминается свод за час. Две: он про "прямо сейчас", и
        ''' получасовой кэш остального свода тут не годится — к концу получаса таблица
        ''' показывала бы позапрошлый час.</summary>
        Private Const HourCacheMinutes as integer = 2

        ''' <summary>
        ''' Смещение московского времени от UTC, часов.
        '''
        ''' Числом, а не через TimeZoneInfo, и вот почему. Во-первых, тем же смещением
        ''' пользуется запрос к базе на странице графиков (DATEADD), а там зоны Windows
        ''' недоступны — и два источника на одной картинке обязаны сдвигаться одинаково.
        ''' Во-вторых, в России смещение не менялось с 2014 года, а журналы и таблица кликов
        ''' начинаются много позже. Для показа времени в таблицах зона всё же берётся
        ''' настоящая (см. Clicks.aspx.vb): там это касается и старых записей.
        ''' </summary>
        Public Const MoscowOffsetHours as integer = 3

        ''' <summary>На сколько минут запоминается свод хостов по часам. Десять: сутки
        ''' целиком, свежесть до минуты тут не нужна, а чтение суточного файла журнала —
        ''' самая дорогая работа на этой странице.</summary>
        Private Const HostsByHourCacheMinutes as integer = 10

        ''' <summary>
        ''' Разные адреса по часам за выбранные сутки.
        '''
        ''' Считаются именно АДРЕСА, а не запросы: число запросов легко накрутить с одного
        ''' адреса, число адресов — нет. Поэтому на графике видно не громкость одного
        ''' назойливого клиента, а то, сколько разных клиентов приходило.
        '''
        ''' Отбор тот же, что у свода за час (CountHourRow), и это не случайность: две
        ''' картинки на одной странице обязаны считать одно и то же, иначе они спорят.
        ''' </summary>
        Public Shared Function BuildHostsByHour(dayLocal as Date, statusFilter as string, excludedIps as string()) as IisHostsByHourStats
            dim cacheKey as string = "iishosts|" & If(statusFilter, "") & "|" & dayLocal.ToString("yyyyMMdd", CultureInfo.InvariantCulture) &
                "|" & DateTime.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture) &
                "|" & (DateTime.UtcNow.Minute \ HostsByHourCacheMinutes).ToString(CultureInfo.InvariantCulture)

            dim cached as IisHostsByHourStats = TryCast(CacheGet(cacheKey), IisHostsByHourStats)
            if cached isnot nothing then
                return cached
            end if

            dim result as IisHostsByHourStats = BuildHostsByHourCore(dayLocal, statusFilter, excludedIps)

            HttpRuntime.Cache.Insert(cacheKey, result, Nothing,
                DateTime.UtcNow.AddMinutes(HostsByHourCacheMinutes), Cache.NoSlidingExpiration)

            return result
        End Function

        ''' <summary>Подсостояние, которым заслонка браузера помечает себя в журнале
        ''' (Global.asax, RespondChallenge). Код ответа у неё 200, адрес — тот же, что у
        ''' страницы, и в журнале она иначе неотличима от выданной страницы.</summary>
        Private Const ChallengeSubStatus as string = "9"

        Private Shared Function BuildHostsByHourCore(dayLocal as Date, statusFilter as string,
                                                    excludedIps as string()) as IisHostsByHourStats
            dim stats as new IisHostsByHourStats()
            dim watch as Stopwatch = Stopwatch.StartNew()

            stats.Day = dayLocal.Date
            stats.StatusFilter = If(statusFilter, "")

            ' Роботов отсеиваем ТОЛЬКО при коде 200, и это осознанно.
            '
            ' При 200 вопрос звучит "сколько живых людей пришло", и Googlebot с роботом
            ' Яндекса в этом числе только мешают. А при 403 вопрос обратный — "кого мы
            ' отбиваем", и спрятать там робота значит спрятать единственный случай, ради
            ' которого на эту картинку и стоит смотреть: если мы однажды начнём отказывать
            ' поисковику, увидеть это надо сразу, а не через месяц по проседанию выдачи.
            stats.CrawlersExcluded = (stats.StatusFilter = "200")

            ' Двадцать четыре ведра заводим сразу, до чтения файлов: час без посетителей
            ' должен быть на графике нулевым столбиком, а не дырой. Дыра читается как
            ' "данных нет", и это другое.
            dim hostsByHour as HashSet(Of String)() = new HashSet(Of String)(23) {}
            dim hitsByHour as integer() = new integer(23) {}

            for hour as integer = 0 to 23
                hostsByHour(hour) = new HashSet(Of String)(StringComparer.Ordinal)
            next

            dim allHosts as new HashSet(Of String)(StringComparer.Ordinal)

            ' Московские сутки в журнале лежат ДВУМЯ кусками: с 21:00 предыдущего дня по
            ' UTC и до 21:00 выбранного. Поэтому отбираем не по дате строки, а по окну
            ' "дата и время" — сравнением строк, как и везде здесь: формат у IIS
            ' постоянный ("2026-10-14 09:15:33"), и лексическое сравнение для него точное.
            dim fromUtc as DateTime = stats.Day.AddHours(-MoscowOffsetHours)
            dim toUtc as DateTime = fromUtc.AddDays(1)
            dim fromText as string = fromUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            dim toText as string = toUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)

            Try
                dim root as string = LogRoot()

                if not Directory.Exists(root) then
                    stats.ErrorText = "Каталог логов не найден: " & root
                    return stats
                end if

                dim skipped as new List(Of String)
                dim allLogs as List(Of String) = FindLogFiles(root, "*.log", skipped)

                ' Файлы отбираем и по имени, и по времени изменения. По имени — потому что у
                ' суточной и почасовой схем в нём есть отметка даты; по времени — потому что
                ' схем именования у IIS несколько, и под иную отметка не подойдёт.
                ' Отметки ДВУХ суток по UTC: московские сутки лежат в файлах за выбранный
                ' день и за предыдущий. Искать только за выбранный значило бы потерять
                ' первые три часа ночи.
                dim stamp as string = toUtc.ToString("yyMMdd", CultureInfo.InvariantCulture)
                dim stampPrev as string = fromUtc.ToString("yyMMdd", CultureInfo.InvariantCulture)
                dim fresh as new List(Of String)

                for each logPath as string in allLogs
                    dim fileName as string = Path.GetFileName(logPath)
                    dim take as boolean = fileName.IndexOf(stamp, StringComparison.OrdinalIgnoreCase) >= 0 orelse
                                          fileName.IndexOf(stampPrev, StringComparison.OrdinalIgnoreCase) >= 0

                    if not take then
                        Try
                            dim written as DateTime = File.GetLastWriteTimeUtc(logPath)
                            take = written >= fromUtc AndAlso written <= toUtc.AddDays(1)
                        Catch ex as Exception
                            ' Файл исчез при ротации — не повод ронять весь свод.
                        End Try
                    end if

                    if take then
                        fresh.Add(logPath)
                    end if
                next

                for each logPath as string in fresh
                    ScanHostsFile(logPath, fromText, toText, stats, excludedIps, hostsByHour, hitsByHour, allHosts)
                next
            Catch ex as Exception
                stats.ErrorText = "Не удалось разобрать логи: " & ex.Message
            End Try

            for hour as integer = 0 to 23
                dim bucket as new IisHourBucket()
                bucket.Hour = hour
                bucket.Hosts = hostsByHour(hour).Count
                bucket.Hits = hitsByHour(hour)
                stats.Hours.Add(bucket)

                if bucket.Hosts > stats.MaxHosts then
                    stats.MaxHosts = bucket.Hosts
                end if

                stats.TotalHits += bucket.Hits
            next

            stats.TotalHosts = allHosts.Count

            watch.Stop()
            stats.ElapsedMs = watch.ElapsedMilliseconds
            return stats
        End Function

        ''' <summary>
        ''' Подходит ли код ответа под выбранный фильтр.
        '''
        ''' Пустой фильтр значит "все коды". Запись вида 5xx сравнивается по первому знаку —
        ''' так в одну строку умещается весь разряд, а перечислять 500, 502, 503 и прочие
        ''' поодиночке пришлось бы без конца.
        ''' </summary>
        Private Shared Function StatusMatches(code as string, filter as string) as boolean
            if string.IsNullOrEmpty(filter) then
                return true
            end if

            if string.IsNullOrEmpty(code) then
                return false
            end if

            if filter.Length = 3 andalso filter.EndsWith("xx", StringComparison.OrdinalIgnoreCase) then
                return code.Length > 0 andalso code(0) = filter(0)
            end if

            return code = filter
        End Function

        ''' <summary>Разбор одного файла журнала для свода хостов по часам.</summary>
        Private Shared Sub ScanHostsFile(logPath as string, fromText as string, toText as string,
                                         stats as IisHostsByHourStats, excludedIps as string(),
                                         hostsByHour as HashSet(Of String)(), hitsByHour as integer(),
                                         allHosts as HashSet(Of String))
            dim fields as string() = Nothing

            using stream as new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                using reader as new StreamReader(stream, Encoding.UTF8)
                    dim line as string = reader.ReadLine()

                    while line isnot nothing
                        if line.Length > 0 then
                            if line(0) = "#"c then
                                if line.StartsWith("#Fields:", StringComparison.OrdinalIgnoreCase) then
                                    fields = line.Substring(8).Split(" "c).
                                        Where(Function(part) part.Length > 0).ToArray()
                                end if
                            elseif fields isnot nothing then
                                dim values as string() = line.Split(" "c)

                                if values.Length = fields.Length then
                                    CountHostRow(fields, values, fromText, toText, stats, excludedIps, hostsByHour, hitsByHour, allHosts)
                                end if
                            end if
                        end if

                        line = reader.ReadLine()
                    end while
                end using
            end using
        End Sub

        ''' <summary>Одна строка журнала в свод хостов по часам — если проходит отбор.</summary>
        Private Shared Sub CountHostRow(fields as string(), values as string(), fromText as string, toText as string,
                                        stats as IisHostsByHourStats, excludedIps as string(),
                                        hostsByHour as HashSet(Of String)(), hitsByHour as integer(),
                                        allHosts as HashSet(Of String))
            dim rowDay as string = FieldValue(fields, values, "date")
            dim rowTime as string = FieldValue(fields, values, "time")

            if string.IsNullOrEmpty(rowDay) orelse string.IsNullOrEmpty(rowTime) orelse rowTime.Length < 2 then
                return
            end if

            dim moment as string = rowDay & " " & rowTime

            if string.CompareOrdinal(moment, fromText) < 0 orelse string.CompareOrdinal(moment, toText) >= 0 then
                return
            end if

            dim code as string = FieldValue(fields, values, "sc-status")

            if not StatusMatches(code, stats.StatusFilter) then
                return
            end if

            ' Заслонку браузера в посетители не записываем. Код ответа у неё обычный 200 и
            ' адрес тот же, что у страницы (см. RespondChallenge в Global.asax), поэтому
            ' отличить её можно только по подсостоянию 9, которое она себе и ставит. Без
            ' этой проверки график считал бы показ проверки приходом человека — а человек
            ' либо пройдёт её и придёт следующей строкой, либо не пройдёт вовсе.
            '
            ' Проверяем ВМЕСТЕ с кодом 200: подсостояние 9 бывает и у чужих ответов
            ' (403.9, 404.9 у самого IIS), и отбрасывать их на фильтрах "отказы 403" или
            ' "ненайденные 404" значило бы прятать как раз то, ради чего туда смотрят.
            '
            ' Поля sc-substatus в журнале может не быть вовсе (оно включается в настройках
            ' журнала сайта) — тогда FieldValue вернёт пусто и строка пройдёт, как раньше.
            if code = "200" andalso FieldValue(fields, values, "sc-substatus") = ChallengeSubStatus then
                return
            end if

            dim uri as string = FieldValue(fields, values, "cs-uri-stem")

            if string.IsNullOrEmpty(uri) orelse uri.IndexOf("."c) >= 0 then
                return
            end if

            if uri.IndexOf("online", StringComparison.OrdinalIgnoreCase) >= 0 then
                return
            end if

            dim ip as string = FieldValue(fields, values, "c-ip")

            if string.IsNullOrEmpty(ip) then
                return
            end if

            if excludedIps isnot nothing then
                for each excluded as string in excludedIps
                    if string.Equals(ip, excluded, StringComparison.OrdinalIgnoreCase) then
                        return
                    end if
                next
            end if

            if stats.CrawlersExcluded then
                dim agent as string = FieldValue(fields, values, "cs(User-Agent)")

                ' Пустой User-Agent — тоже не человек. Браузер шлёт его всегда; не шлёт
                ' его тот, кто писал запрос руками и о заголовке не позаботился.
                if string.IsNullOrEmpty(agent) then
                    return
                end if

                ' Отсекаем ВСЕХ, кто называет себя ботом, а не только поисковых.
                '
                ' Раньше здесь был короткий список HourSkipAgents — Яндекс, Google, Bing,
                ' Apple, — и всё остальное шло в "посетители": curl, python-requests,
                ' headless-браузеры, Ahrefs, Semrush. То есть график отвечал на вопрос
                ' "сколько пришло людей" числом, в котором людей было меньшинство.
                '
                ' IsBot — тот же разбор, по которому строится сводка "Боты" на /stat, так
                ' что два места считают ботов одинаково. Список его заведомо неполный, и
                ' это не лечится: обходчик, назвавшийся Chrome, неотличим от Chrome по
                ' заголовку вовсе. Против таких работают другие средства — отсутствие
                ' статики, смена агента, заслонка на каталоге.
                if IsBot(agent) then
                    return
                end if
            end if

            ' Час берём из первых двух знаков времени ("09:15:33"), без разбора в дату:
            ' формат у IIS постоянный, а разбор миллиона строк в DateTime стоил бы заметно.
            ' Сутки уже отобраны окном выше, поэтому здесь довольно сдвинуть час на
            ' смещение Москвы: 21:00 UTC становится полуночью следующих местных суток.
            dim utcHour as integer

            if not Integer.TryParse(rowTime.Substring(0, 2), utcHour) then
                return
            end if

            if utcHour < 0 orelse utcHour > 23 then
                return
            end if

            dim hour as integer = (utcHour + MoscowOffsetHours) Mod 24

            hostsByHour(hour).Add(ip)
            hitsByHour(hour) += 1
            allHosts.Add(ip)
        End Sub

        ''' <summary>
        ''' Свод за последний час. Отдельный разбор, а не часть суточного, по трём причинам:
        ''' другое окно (час, а не сутки), другие правила отбора и другой срок кэша.
        '''
        ''' Читаются только те файлы журнала, в которых может быть последний час: сегодняшний
        ''' и вчерашний. Вчерашний нужен из-за полуночи — в 00:30 половина окна лежит в нём.
        ''' </summary>
        Public Shared Function BuildLastHour(excludedIps as string()) as IisHourStats
            ' Ключ округляется до HourCacheMinutes: иначе он менялся бы каждую минуту, и
            ' кэш не работал бы вовсе — каждый заход перечитывал бы файл журнала целиком.
            dim now as DateTime = DateTime.UtcNow
            dim slot as integer = now.Minute \ HourCacheMinutes
            dim cacheKey as string = "iishour|" & now.ToString("yyyyMMddHH", CultureInfo.InvariantCulture) &
                "|" & slot.ToString(CultureInfo.InvariantCulture)

            dim cached as IisHourStats = TryCast(CacheGet(cacheKey), IisHourStats)
            if cached isnot nothing then
                return cached
            end if

            dim result as IisHourStats = BuildLastHourCore(excludedIps)

            HttpRuntime.Cache.Insert(cacheKey, result, Nothing,
                DateTime.UtcNow.AddMinutes(HourCacheMinutes), Cache.NoSlidingExpiration)

            return result
        End Function

        Private Shared Function BuildLastHourCore(excludedIps as string()) as IisHourStats
            dim stats as new IisHourStats()
            dim watch as Stopwatch = Stopwatch.StartNew()

            stats.ToUtc = DateTime.UtcNow
            stats.FromUtc = stats.ToUtc.AddHours(-1)

            dim clients as new Dictionary(Of String, IisHourClient)(StringComparer.Ordinal)

            Try
                dim root as string = LogRoot()

                if not Directory.Exists(root) then
                    stats.ErrorText = "Каталог логов не найден: " & root
                    return stats
                end if

                dim skipped as new List(Of String)
                dim allLogs as List(Of String) = FindLogFiles(root, "*.log", skipped)

                ' Отбираем файлы по времени изменения: за последний час могли писать только
                ' те, которые меняли только что. Имя файла при этом не разбираем — схем
                ' именования у IIS несколько (см. комментарий в BuildCore).
                dim fresh as new List(Of String)

                for each logPath as string in allLogs
                    Try
                        if File.GetLastWriteTimeUtc(logPath) >= stats.FromUtc.AddHours(-1) then
                            fresh.Add(logPath)
                        end if
                    Catch ex as Exception
                        ' Файл исчез при ротации — не повод ронять весь свод.
                    End Try
                next

                dim fromText as string = stats.FromUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)

                for each logPath as string in fresh
                    ScanHourFile(logPath, fromText, excludedIps, clients, stats)
                next
            Catch ex as Exception
                stats.ErrorText = "Не удалось разобрать логи: " & ex.Message
            End Try

            stats.Clients = clients.Values.
                OrderByDescending(Function(row) row.Count).
                ThenBy(Function(row) row.Ip, StringComparer.Ordinal).
                Take(MaxHourClients).ToList()

            watch.Stop()
            stats.ElapsedMs = watch.ElapsedMilliseconds
            return stats
        End Function

        ''' <summary>
        ''' Разбор одного файла журнала для свода за час.
        '''
        ''' Отсечение по времени сравнением строк: в логе дата и время лежат как
        ''' "2026-10-14 09:15:33", и склеенная строка сравнивается с границей окна лексически —
        ''' это и быстрее разбора в дату, и честнее, потому что сравнивается ровно то, что
        ''' записано.
        ''' </summary>
        Private Shared Sub ScanHourFile(logPath as string, fromText as string, excludedIps as string(),
                                        clients as Dictionary(Of String, IisHourClient), stats as IisHourStats)
            dim fields as string() = Nothing

            using stream as new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                using reader as new StreamReader(stream, Encoding.UTF8)
                    dim line as string = reader.ReadLine()

                    while line isnot nothing
                        if line.Length > 0 then
                            if line(0) = "#"c then
                                if line.StartsWith("#Fields:", StringComparison.OrdinalIgnoreCase) then
                                    fields = line.Substring(8).Split(" "c).
                                        Where(Function(part) part.Length > 0).ToArray()
                                end if
                            elseif fields isnot nothing then
                                dim values as string() = line.Split(" "c)

                                if values.Length = fields.Length then
                                    CountHourRow(fields, values, fromText, excludedIps, clients, stats)
                                end if
                            end if
                        end if

                        line = reader.ReadLine()
                    end while
                end using
            end using
        End Sub

        ''' <summary>Одна строка журнала в свод за час — если проходит все отсечения.</summary>
        Private Shared Sub CountHourRow(fields as string(), values as string(), fromText as string,
                                        excludedIps as string(),
                                        clients as Dictionary(Of String, IisHourClient), stats as IisHourStats)
            dim rowDay as string = FieldValue(fields, values, "date")
            dim rowTime as string = FieldValue(fields, values, "time")

            if string.IsNullOrEmpty(rowDay) orelse string.IsNullOrEmpty(rowTime) then
                return
            end if

            dim moment as string = rowDay & " " & rowTime

            if string.CompareOrdinal(moment, fromText) < 0 then
                return
            end if

            if FieldValue(fields, values, "sc-status") <> "200" then
                return
            end if

            dim uri as string = FieldValue(fields, values, "cs-uri-stem")

            if string.IsNullOrEmpty(uri) then
                return
            end if

            ' Точка в адресе означает файл: картинку, скрипт, .aspx или .ashx. Нас
            ' интересуют только страницы, то есть короткие адреса без расширения.
            if uri.IndexOf("."c) >= 0 then
                return
            end if

            if uri.IndexOf("online", StringComparison.OrdinalIgnoreCase) >= 0 then
                return
            end if

            dim ip as string = FieldValue(fields, values, "c-ip")

            if string.IsNullOrEmpty(ip) then
                return
            end if

            if excludedIps isnot nothing then
                for each excluded as string in excludedIps
                    if string.Equals(ip, excluded, StringComparison.OrdinalIgnoreCase) then
                        return
                    end if
                next
            end if

            dim agent as string = FieldValue(fields, values, "cs(User-Agent)")

            if not string.IsNullOrEmpty(agent) then
                dim lowerAgent as string = agent.ToLowerInvariant()

                for each marker as string in HourSkipAgents.Split(","c)
                    if marker.Length > 0 andalso lowerAgent.IndexOf(marker, StringComparison.Ordinal) >= 0 then
                        return
                    end if
                next
            end if

            stats.Hits += 1

            dim row as IisHourClient = Nothing

            if not clients.TryGetValue(ip, row) then
                row = new IisHourClient()
                row.Ip = ip
                clients(ip) = row
            end if

            row.Count += 1
            row.LastPage = uri
            row.SeenAt = moment

            if string.IsNullOrEmpty(agent) then
                row.LastAgent = "(агент пустой)"
            else
                row.LastAgent = ShortAgent(agent)
            end if
        End Sub

        ''' <summary>Адрес пикселя из noscript (см. Footer.ascx). Сравнивается без учёта
        ''' регистра: в логе лежит то, что прислал клиент.</summary>
        Private Const PixelUri as string = "/px.gif"

        ''' <summary>
        ''' Сколько страниц должен забрать адрес, чтобы попасть в список "берёт страницы, не
        ''' берёт статику". Порог нужен: один-два запроса без статики — это кто угодно,
        ''' например проверка доступности или ошибшийся адресом бот, и список из таких строк
        ''' был бы длиной в тысячи и бесполезен.
        ''' </summary>
        Private Const NoStaticMinPages as integer = 3

        ''' <summary>Сколько таких адресов показывать. Остальные есть в NoStaticCount.</summary>
        Private Const MaxNoStaticClients as integer = 200

        ''' <summary>Сколько клиентов пикселя показывать. Больше двухсот строк глазами всё
        ''' равно не просматривают, а память на своде экономить незачем.</summary>
        Private Const MaxPixelClients as integer = 200

        Public Shared Function LogRoot() as string
            dim configured as string = ConfigurationManager.AppSettings(LogRootAppSettingName)
            if not string.IsNullOrEmpty(configured) then
                return configured.Trim()
            end if

            Try
                if Directory.Exists(SiteLogRoot) then
                    return SiteLogRoot
                end if
            Catch
                ' Проверка существования тоже способна бросить отказ в доступе — тогда
                ' просто идём общим путём.
            End Try

            return DefaultLogRoot
        End Function

        ''' <summary>
        ''' Свод за сутки lastDayUtc и daysBack-1 предшествующих. Любая неудача возвращается
        ''' текстом в ErrorText, а не исключением: страница должна показать причину, а не
        ''' упасть жёлтым экраном.
        ''' </summary>
        Public Shared Function Build(lastDayUtc as Date, daysBack as integer,
                                     includeStatic as boolean,
                                     statusFilter as string) as IisLogStats
            if daysBack < 1 then daysBack = 1
            if daysBack > 31 then daysBack = 31

            if statusFilter is nothing then statusFilter = ""
            statusFilter = statusFilter.Trim().ToLowerInvariant()

            ' Фильтр входит в ключ кэша. Без этого первый же заход с фильтром лёг бы в кэш
            ' под общим ключом, и следующий заход без фильтра получил бы отфильтрованный
            ' свод — на четверть часа, до истечения срока.
            dim cacheKey as string = "iislog|" & lastDayUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture) &
                "|" & daysBack.ToString(CultureInfo.InvariantCulture) & "|" & includeStatic.ToString() &
                "|" & statusFilter

            dim cached as IisLogStats = TryCast(CacheGet(cacheKey), IisLogStats)
            if cached isnot nothing then
                return cached
            end if

            dim result as IisLogStats = BuildCore(lastDayUtc, daysBack, includeStatic, statusFilter)

            HttpRuntime.Cache.Insert(cacheKey, result, Nothing,
                DateTime.UtcNow.AddMinutes(CacheMinutes), Cache.NoSlidingExpiration)

            return result
        End Function

        Private Shared Function BuildCore(lastDayUtc as Date, daysBack as integer,
                                          includeStatic as boolean,
                                          statusFilter as string) as IisLogStats
            dim stats as new IisLogStats()
            stats.StatusFilter = statusFilter
            dim watch as Stopwatch = Stopwatch.StartNew()

            dim root as string = LogRoot()
            stats.UsedRoot = root

            Try
                if not Directory.Exists(root) then
                    stats.ErrorText = "Каталог логов не найден: " & root &
                        ". Если у IIS он другой, укажите его настройкой " & LogRootAppSettingName &
                        " в appSettings."
                    return stats
                end if

                ' ВСЕ файлы журналов в папке. Имя не угадываем, а смотрим, что лежит:
                ' схем именования у IIS несколько, и они зависят от настроек сайта.
                '   u_exYYMMDD.log   — ротация раз в сутки по UTC;
                '   exYYMMDD.log     — то же, но по МЕСТНОМУ времени (префикса u_ нет);
                '   u_exYYMMDDHH.log — ротация почасовая;
                '   u_exYYMM.log     — помесячная; u_extend1.log — по размеру файла.
                ' Прежний код искал ровно "u_exYYMMDD.log" и на любой другой схеме честно
                ' сообщал "файлов нет", хотя они лежали рядом.
                dim allLogs as List(Of String) = FindLogFiles(root, "*.log", stats.SkippedFolders)

                dim firstDay as Date = lastDayUtc.AddDays(-(daysBack - 1))

                ' Сначала по имени: у суточной и почасовой схем в имени есть отметка даты, и
                ' это самый точный отбор. StartsWith, а не равенство — так почасовые файлы
                ' (в имени ещё и час) тоже попадают.
                for each logPath as string in allLogs
                    dim fileName as string = Path.GetFileName(logPath)
                    for offset as integer = 0 to daysBack - 1
                        dim stamp as string = lastDayUtc.AddDays(-offset).ToString("yyMMdd", CultureInfo.InvariantCulture)
                        if fileName.StartsWith("u_ex" & stamp, StringComparison.OrdinalIgnoreCase) orelse
                           fileName.StartsWith("ex" & stamp, StringComparison.OrdinalIgnoreCase) then
                            stats.Files.Add(logPath)
                            Exit For
                        end if
                    next
                next

                ' По имени не нашлось — берём по времени изменения файла. Это выручает
                ' схемы, где даты в имени нет вовсе (ротация по размеру, u_extend1.log), и
                ' случай, когда ротация отключена и всё пишется в один файл.
                if stats.Files.Count = 0 then
                    for each logPath as string in allLogs
                        Try
                            dim written as Date = File.GetLastWriteTimeUtc(logPath)
                            if written >= firstDay andalso written < lastDayUtc.AddDays(1) then
                                stats.Files.Add(logPath)
                            end if
                        Catch
                            ' Файл исчез при ротации — пропускаем.
                        End Try
                    next
                end if

                for each logPath as string in stats.Files
                    Try
                        stats.TotalBytes += new FileInfo(logPath).Length
                    Catch
                        ' Размер — украшение отчёта, из-за него падать незачем.
                    End Try
                next

                if stats.Files.Count = 0 then
                    dim message as string = "За выбранные сутки файлов лога нет. Искали в " & root &
                        " за " & firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
                        " — " & lastDayUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & "."

                    ' Что в папке есть на самом деле. Без этого списка остаётся гадать о схеме
                    ' именования, а она у IIS зависит от настроек сайта.
                    if allLogs.Count > 0 then
                        message = message & " В папке всего файлов журналов: " &
                            allLogs.Count.ToString(CultureInfo.InvariantCulture) & ". Например: " &
                            string.Join(", ", allLogs.Select(Function(item) Path.GetFileName(item)).Take(10)) & "."
                    else
                        message = message & " Файлов *.log в папке нет вовсе."
                    end if

                    if stats.SkippedFolders.Count > 0 then
                        message = message & " Пропущены папки без прав на чтение: " &
                            string.Join(", ", stats.SkippedFolders) & "."
                    end if

                    stats.ErrorText = message
                    return stats
                end if

                ScanFiles(stats, includeStatic, firstDay, lastDayUtc, statusFilter)
            Catch ex as UnauthorizedAccessException
                stats.ErrorText = "Нет доступа к каталогу логов (" & root & "). Пулу приложения " &
                    "IIS нужно право на чтение этой папки — выдаётся администратором сервера. " &
                    "Подробности: " & ex.Message
            Catch ex as Exception
                stats.ErrorText = "Не удалось разобрать логи: " & ex.Message
            End Try

            watch.Stop()
            stats.ElapsedMs = watch.ElapsedMilliseconds
            return stats
        End Function

        ''' <summary>
        ''' Поиск файлов лога по всем подкаталогам — с обходом вручную, а не одним
        ''' Directory.GetFiles(SearchOption.AllDirectories).
        '''
        ''' Разница принципиальная. Рекурсивный GetFiles бросает UnauthorizedAccessException
        ''' на ПЕРВОЙ же недоступной папке и не возвращает ничего — ни одного файла, даже
        ''' уже найденного. На сервере рядом с логами сайта лежат логи FTP (FTPSVC10), к
        ''' которым у пула приложения прав нет, и из-за одной этой соседки страница
        ''' сообщала "нет доступа к каталогу логов", хотя нужная папка (hotel24\W3SVC3)
        ''' читается прекрасно.
        '''
        ''' Поэтому идём по дереву сами и недоступные ветки пропускаем, записав их в
        ''' SkippedFolders: пропуск должен быть виден на странице, иначе "логов нет" не
        ''' отличить от "логи есть, но их не показали".
        ''' </summary>
        Private Shared Function FindLogFiles(root as string, mask as string,
                                             skipped as List(Of String)) as List(Of String)
            dim found as new List(Of String)
            dim pending as new Queue(Of String)
            pending.Enqueue(root)

            while pending.Count > 0
                dim folder as string = pending.Dequeue()

                Try
                    found.AddRange(Directory.GetFiles(folder, mask))
                Catch ex as UnauthorizedAccessException
                    if not skipped.Contains(folder) then
                        skipped.Add(folder)
                    end if
                    Continue While
                Catch
                    ' Папка исчезла между перечислением и чтением — бывает при ротации.
                    Continue While
                End Try

                Try
                    for each child as string in Directory.GetDirectories(folder)
                        pending.Enqueue(child)
                    next
                Catch ex as UnauthorizedAccessException
                    if not skipped.Contains(folder) then
                        skipped.Add(folder)
                    end if
                Catch
                    ' То же самое: пропускаем ветку, а не валим весь обход.
                End Try
            end while

            return found
        End Function

        ''' <param name="firstDay">Начало запрошенного периода, по UTC.</param>
        ''' <param name="lastDay">Конец запрошенного периода, по UTC, включительно. Строки вне
        ''' периода пропускаются: файл могли взять по времени изменения, и тогда в нём есть
        ''' записи соседних суток — в отчёт им попадать незачем.</param>
        Private Shared Sub ScanFiles(stats as IisLogStats, includeStatic as boolean,
                                     firstDay as Date, lastDay as Date,
                                     statusFilter as string)
            dim firstDayText as string = firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            dim lastDayText as string = lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

            dim byDay as new Dictionary(Of String, Integer)(StringComparer.Ordinal)
            dim byStatus as new Dictionary(Of String, Integer)(StringComparer.Ordinal)
            dim pages as new Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            dim bots as new Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            dim blockedAgents as new Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            dim blockedIps as new Dictionary(Of String, IisBlockedIp)(StringComparer.Ordinal)
            dim blockedRequests as new List(Of IisBlockedRequest)
            dim notFound as new Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            dim referers as new Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            dim clientIps as new Dictionary(Of String, Integer)(StringComparer.Ordinal)
            dim samples as new Dictionary(Of String, List(Of Integer))(StringComparer.OrdinalIgnoreCase)
            dim serverErrors as new Dictionary(Of String, IisErrorPage)(StringComparer.OrdinalIgnoreCase)
            dim pixelClients as new Dictionary(Of String, IisPixelClient)(StringComparer.Ordinal)
            dim clientProfiles as new Dictionary(Of String, IisClientProfile)(StringComparer.Ordinal)

            for each logPath as string in stats.Files
                dim fields as string() = Nothing

                ' FileShare.ReadWrite обязателен: файл текущих суток IIS держит открытым на
                ' запись, и без этого чтение упало бы на "файл используется другим процессом".
                using stream as new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    using reader as new StreamReader(stream, Encoding.UTF8)
                        dim line as string = reader.ReadLine()
                        while line isnot nothing
                            stats.LinesRead += 1

                            if line.Length = 0 then
                                line = reader.ReadLine()
                                Continue While
                            end if

                            if line(0) = "#"c then
                                ' "#Fields: date time cs-method ..." — объявление порядка колонок.
                                ' Встречается не только в начале файла: IIS пишет его заново после
                                ' смены настроек логирования, иногда посреди суток.
                                if line.StartsWith("#Fields:", StringComparison.OrdinalIgnoreCase) then
                                    fields = line.Substring(8).Split(" "c).
                                        Where(Function(part) part.Length > 0).ToArray()
                                end if
                                line = reader.ReadLine()
                                Continue While
                            end if

                            if fields is nothing then
                                stats.LinesSkipped += 1
                                line = reader.ReadLine()
                                Continue While
                            end if

                            dim values as string() = line.Split(" "c)
                            if values.Length <> fields.Length then
                                ' Файл, оборванный перезапуском, даёт неполную последнюю строку.
                                ' Ронять из-за неё весь свод незачем.
                                stats.LinesSkipped += 1
                                line = reader.ReadLine()
                                Continue While
                            end if

                            CountRow(stats, fields, values, includeStatic, byDay, byStatus, pages,
                                     bots, blockedAgents, blockedIps, blockedRequests, notFound,
                                     referers, clientIps,
                                     samples, serverErrors, pixelClients, clientProfiles,
                                     firstDayText, lastDayText, statusFilter)

                            line = reader.ReadLine()
                        end while
                    end using
                end using
            next

            stats.ByDay = SortedByKey(byDay)
            stats.ByStatus = SortedByKey(byStatus)
            stats.TopPages = TopRows(pages)
            stats.Bots = TopRows(bots)
            stats.BlockedAgents = TopRows(blockedAgents)
            stats.BlockedDistinctIps = blockedIps.Count

            for each row as IisBlockedIp in blockedIps.Values
                row.DistinctAgentCount = row.Agents.Count
            next

            stats.BlockedIps = blockedIps.Values.
                OrderByDescending(Function(row) row.Count).
                ThenBy(Function(row) row.Ip, StringComparer.Ordinal).ToList()

            stats.BlockedRequests = blockedRequests.
                OrderByDescending(Function(row) row.SeenAt, StringComparer.Ordinal).
                Take(MaxBlockedRequests).ToList()
            stats.NotFound = TopRows(notFound)
            stats.Referers = TopRows(referers)
            stats.ClientIps = TopRows(clientIps)
            stats.SlowPages = BuildSlowPages(samples)

            for each row as IisErrorPage in serverErrors.Values
                row.DistinctIpCount = row.Ips.Count
            next

            stats.ServerErrors = serverErrors.Values.
                OrderByDescending(Function(row) row.Count).
                ThenBy(Function(row) row.Url, StringComparer.Ordinal).ToList()

            ' "Почти не берёт статику" — это статики меньше, чем страниц. Порог грубый, и
            ' намеренно: у живого браузера статики в десятки раз БОЛЬШЕ, чем страниц (на одну
            ' страницу тянутся стили, скрипты, шрифты и картинки гостиниц), так что разница с
            ' парсером не в процентах, а на два порядка. Тонкая настройка тут только создала
            ' бы ложное ощущение точности.
            '
            ' Сортировка по ОТНОШЕНИЮ, а не по числу страниц: наверху должны быть те, у кого
            ' статики ноль, — это и есть парсеры. Если сортировать по страницам, первым встанет
            ' кто-нибудь с отношением 0,9, то есть почти обычный клиент, просто активный.
            '
            ' Ложные попадания тут есть, и их надо знать: вернувшийся посетитель держит стили
            ' и шрифты в кэше браузера и заново их не запрашивает — у него отношение тоже может
            ' оказаться меньше единицы. Поэтому доверять стоит не самому попаданию в список, а
            ' нулю в колонке "на страницу" при десятках страниц.
            dim suspicious as List(Of IisClientProfile) = clientProfiles.Values.
                Where(Function(row) row.PageHits >= NoStaticMinPages andalso row.StaticHits < row.PageHits).
                OrderBy(Function(row) row.StaticPerPage).
                ThenByDescending(Function(row) row.PageHits).
                ThenBy(Function(row) row.Ip, StringComparer.Ordinal).ToList()

            stats.NoStaticCount = suspicious.Count
            stats.NoStaticClients = suspicious.Take(MaxNoStaticClients).ToList()

            stats.PixelClients = pixelClients.Values.
                OrderByDescending(Function(row) row.Count).
                ThenBy(Function(row) row.Ip, StringComparer.Ordinal).
                Take(MaxPixelClients).ToList()
        End Sub

        ''' <summary>
        ''' Одна строка лога в копилку адреса: страница это была или статика.
        '''
        ''' Считаются только успешные ответы (код меньше 400). Это важно: отказ 403 и
        ''' ненайденное 404 означают, что клиент НИЧЕГО не получил, и статике взяться было
        ''' неоткуда. Без этого условия верх списка заняли бы все, кого мы и так отбиваем
        ''' блокировками, — "тысяча страниц, ноль статики" у каждого, и ни одной новости.
        ''' </summary>
        Private Shared Sub CountClientProfile(fields as string(), values as string(), uri as string,
                                              clientProfiles as Dictionary(Of String, IisClientProfile))
            dim code as string = FieldValue(fields, values, "sc-status")
            dim codeNumber as integer

            if not Integer.TryParse(code, codeNumber) then
                return
            end if

            if codeNumber >= 400 then
                return
            end if

            dim ip as string = FieldValue(fields, values, "c-ip")
            if string.IsNullOrEmpty(ip) then
                return
            end if

            dim row as IisClientProfile = Nothing

            if not clientProfiles.TryGetValue(ip, row) then
                row = new IisClientProfile()
                row.Ip = ip
                clientProfiles(ip) = row
            end if

            if IsStatic(uri) then
                row.StaticHits += 1
                return
            end if

            ' Агент, страницу и время запоминаем только по страницам: по картинке нечего
            ' показывать в колонке "последняя страница".
            row.PageHits += 1
            row.LastPage = uri

            dim agent as string = FieldValue(fields, values, "cs(User-Agent)")
            if string.IsNullOrEmpty(agent) then
                row.LastAgent = "(агент пустой)"
            else
                row.LastAgent = ShortAgent(agent)
            end if

            dim rowDay as string = FieldValue(fields, values, "date")
            dim rowTime as string = FieldValue(fields, values, "time")
            if not string.IsNullOrEmpty(rowDay) then
                row.SeenAt = rowDay & " " & If(rowTime, "")
            end if
        End Sub

        ''' <summary>
        ''' Одно обращение к пикселю: по адресу клиента копим число, последнюю страницу,
        ''' агента и время.
        '''
        ''' Страница берётся из параметра p в адресе картинки (её подставляет Footer.ascx), а
        ''' не из реферера: реферер шлют не все, а параметр есть всегда.
        ''' </summary>
        Private Shared Sub CountPixel(stats as IisLogStats, fields as string(), values as string(),
                                      pixelClients as Dictionary(Of String, IisPixelClient))
            stats.PixelHits += 1

            dim ip as string = FieldValue(fields, values, "c-ip")
            if string.IsNullOrEmpty(ip) then
                return
            end if

            dim row as IisPixelClient = Nothing

            if not pixelClients.TryGetValue(ip, row) then
                row = new IisPixelClient()
                row.Ip = ip
                pixelClients(ip) = row
            end if

            row.Count += 1

            dim agent as string = FieldValue(fields, values, "cs(User-Agent)")
            if string.IsNullOrEmpty(agent) then
                row.LastAgent = "(агент пустой)"
            else
                row.LastAgent = ShortAgent(agent)
            end if

            ' Страница: сначала реферер, потом параметр p.
            '
            ' Реферер для картинки — это адрес страницы, на которой она стоит, тот самый, что
            ' был в адресной строке. Он надёжнее параметра: p подставляет наш же код, и если
            ' он однажды ошибётся (как уже было — отдавал /Landing.aspx вместо /moskva/1),
            ' реферер всё равно покажет правду.
            '
            ' Но шлют реферер не все, поэтому p остаётся запасным путём.
            row.LastPage = UrlPath(FieldValue(fields, values, "cs(Referer)"))

            if string.IsNullOrEmpty(row.LastPage) then
                row.LastPage = PixelPage(FieldValue(fields, values, "cs-uri-query"))
            end if

            dim rowDay as string = FieldValue(fields, values, "date")
            dim rowTime as string = FieldValue(fields, values, "time")
            if not string.IsNullOrEmpty(rowDay) then
                row.SeenAt = rowDay & " " & If(rowTime, "")
            end if
        End Sub

        ''' <summary>
        ''' Путь из полного адреса: https://www.hotel24.ru/moskva/1?x=1 -> /moskva/1.
        '''
        ''' Разбор вручную, без класса Uri: адрес приходит из лога, то есть от кого угодно, а
        ''' New Uri на мусоре бросает исключение. Прочерк в логе ("-") означает "реферера не
        ''' было" и тоже даёт пустую строку.
        ''' </summary>
        Private Shared Function UrlPath(url as string) as string
            if string.IsNullOrEmpty(url) orelse url = "-" then
                return ""
            end if

            dim result as string = url
            dim schemeAt as integer = result.IndexOf("://", StringComparison.Ordinal)

            if schemeAt >= 0 then
                dim pathAt as integer = result.IndexOf("/"c, schemeAt + 3)

                if pathAt < 0 then
                    return "/"
                end if

                result = result.Substring(pathAt)
            end if

            dim cutAt as integer = result.IndexOfAny(new Char() {"?"c, "#"c})

            if cutAt = 0 then
                return "/"
            end if

            if cutAt > 0 then
                result = result.Substring(0, cutAt)
            end if

            return result
        End Function

        ''' <summary>
        ''' Страница из строки запроса пикселя: p=%2fmoskva%2f1 -> /moskva/1.
        '''
        ''' Разбор вручную: строка приходит из лога, то есть от кого угодно, и ждать от неё
        ''' правильного вида нельзя. Нет параметра — возвращаем пустое, а не выдумываем.
        ''' </summary>
        Private Shared Function PixelPage(query as string) as string
            if string.IsNullOrEmpty(query) then
                return ""
            end if

            for each part as string in query.Split("&"c)
                if part.StartsWith("p=", StringComparison.OrdinalIgnoreCase) then
                    Try
                        return HttpUtility.UrlDecode(part.Substring(2))
                    Catch ex as Exception
                        return part.Substring(2)
                    End Try
                end if
            next

            return ""
        End Function

        Private Shared Sub CountRow(stats as IisLogStats, fields as string(), values as string(),
                                    includeStatic as boolean,
                                    byDay as Dictionary(Of String, Integer),
                                    byStatus as Dictionary(Of String, Integer),
                                    pages as Dictionary(Of String, Integer),
                                    bots as Dictionary(Of String, Integer),
                                    blockedAgents as Dictionary(Of String, Integer),
                                    blockedIps as Dictionary(Of String, IisBlockedIp),
                                    blockedRequests as List(Of IisBlockedRequest),
                                    notFound as Dictionary(Of String, Integer),
                                    referers as Dictionary(Of String, Integer),
                                    clientIps as Dictionary(Of String, Integer),
                                    samples as Dictionary(Of String, List(Of Integer)),
                                    serverErrors as Dictionary(Of String, IisErrorPage),
                                    pixelClients as Dictionary(Of String, IisPixelClient),
                                    clientProfiles as Dictionary(Of String, IisClientProfile),
                                    firstDayText as string, lastDayText as string,
                                    statusFilter as string)
            ' Дата строки — текстом, в формате ГГГГ-ММ-ДД: ровно в таком виде её пишет IIS,
            ' поэтому сравнение строк тут честнее разбора в дату и дешевле.
            dim rowDay as string = FieldValue(fields, values, "date")
            if not string.IsNullOrEmpty(rowDay) then
                if string.Compare(rowDay, firstDayText, StringComparison.Ordinal) < 0 orelse
                   string.Compare(rowDay, lastDayText, StringComparison.Ordinal) > 0 then
                    return
                end if
            end if

            ' Отбор по коду ответа — ДО всего остального, включая пиксель и поведение
            ' адреса. Правило одно на весь свод: с выбранным фильтром в нём учитываются
            ' только строки с этим кодом, и плитки сверху тоже считают их. Разделять
            ' "эти таблицы фильтруем, эти нет" было бы хуже: на странице появились бы
            ' числа, посчитанные по разным наборам строк, и сравнивать их стало бы нельзя.
            if not string.IsNullOrEmpty(statusFilter) then
                if not StatusMatches(FieldValue(fields, values, "sc-status"), statusFilter) then
                    return
                end if
            end if

            dim uri as string = FieldValue(fields, values, "cs-uri-stem")
            if uri is nothing then uri = ""

            ' Пиксель считаем ДО отсечения статики. Он .gif, то есть статика, и при
            ' выключенной галочке "со статикой" в свод бы не попал — а это единственное, ради
            ' чего он на странице и стоит.
            if string.Equals(uri, PixelUri, StringComparison.OrdinalIgnoreCase) then
                CountPixel(stats, fields, values, pixelClients)
            end if

            ' Поведение адреса тоже считаем ДО отсечения статики: весь смысл в том, чтобы
            ' сравнить страницы со статикой, а с отсечённой статикой сравнивать нечего.
            CountClientProfile(fields, values, uri, clientProfiles)

            if not includeStatic andalso IsStatic(uri) then
                return
            end if

            stats.Counted += 1

            if not string.IsNullOrEmpty(rowDay) then
                Bump(byDay, rowDay)
            end if

            dim code as string = FieldValue(fields, values, "sc-status")
            if string.IsNullOrEmpty(code) then code = "?"
            Bump(byStatus, code)

            Bump(pages, uri)

            dim ip as string = FieldValue(fields, values, "c-ip")
            if not string.IsNullOrEmpty(ip) then
                Bump(clientIps, ip)
            end if

            dim agent as string = FieldValue(fields, values, "cs(User-Agent)")
            if string.IsNullOrEmpty(agent) then
                stats.EmptyAgentHits += 1
            elseif IsBot(agent) then
                stats.BotHits += 1
                Bump(bots, BotName(agent))
            else
                stats.HumanHits += 1
            end if

            if code = "403" then
                ' Агент целиком, а НЕ короткое имя бота. Среди отбитых кодом 403 львиная
                ' доля — не боты, а живые браузеры из стран, закрытых в Global.asax. У них
                ' имя бота не распознаётся, и BotName возвращал первое слово агента: в
                ' отчёте выходила строка "Mozilla" с четырьмя тысячами запросов, которая не
                ' говорит ровно ничего. Полный агент хотя бы показывает, Windows это или
                ' iPhone, браузер или скрипт.
                if string.IsNullOrEmpty(agent) then
                    Bump(blockedAgents, "(агент пустой)")
                else
                    Bump(blockedAgents, ShortAgent(agent))
                end if
                if not string.IsNullOrEmpty(ip) then
                    dim blockedRow as IisBlockedIp = Nothing

                    if blockedIps.TryGetValue(ip, blockedRow) then
                        blockedRow.Count += 1
                        blockedRow.LastAgent = ShortAgent(agent)
                        blockedRow.LastUrl = uri
                    elseif blockedIps.Count < MaxBlockedIps then
                        blockedRow = new IisBlockedIp() With {
                            .Ip = ip, .Count = 1,
                            .LastAgent = ShortAgent(agent), .LastUrl = uri}
                        blockedIps(ip) = blockedRow
                    end if

                    if blockedRow IsNot Nothing andalso
                       blockedRow.Agents.Count < MaxBlockedIpAgents then
                        if string.IsNullOrEmpty(agent) then
                            blockedRow.Agents.Add("(агент пустой)")
                        else
                            blockedRow.Agents.Add(agent)
                        end if
                    end if

                    ' Строка выборки. Адрес запроса — вместе со строкой параметров: в
                    ' сводке по адресам её нет, а перебор каталога узнаётся именно по
                    ' ней (letter, part_area_id и sort во всех сочетаниях).
                    dim blockedQuery as string = FieldValue(fields, values, "cs-uri-query")
                    dim blockedUrl as string = uri
                    if not string.IsNullOrEmpty(blockedQuery) andalso blockedQuery <> "-" then
                        blockedUrl = uri & "?" & blockedQuery
                    end if

                    blockedRequests.Add(new IisBlockedRequest() With {
                        .SeenAt = (rowDay & " " & FieldValue(fields, values, "time")).Trim(),
                        .Ip = ip, .Url = blockedUrl, .Agent = ShortAgent(agent)})

                    ' Подрезаем, не дожидаясь конца разбора: иначе за сутки с блокировкой
                    ' по странам список вырос бы до десятков тысяч строк.
                    if blockedRequests.Count >= MaxBlockedRequests * 2 then
                        dim freshest as List(Of IisBlockedRequest) = blockedRequests.
                            OrderByDescending(Function(row) row.SeenAt, StringComparer.Ordinal).
                            Take(MaxBlockedRequests).ToList()
                        blockedRequests.Clear()
                        blockedRequests.AddRange(freshest)
                    end if
                end if
            elseif code = "404" then
                Bump(notFound, uri)
            elseif code.Length = 3 andalso code(0) = "5"c then
                ' Ошибка сервера — наша. В ключ идёт и строка запроса: у 500 она часто и
                ' есть причина (кривой параметр в адресе), а без неё случай не повторить.
                stats.ServerErrorHits += 1

                dim query as string = FieldValue(fields, values, "cs-uri-query")
                dim fullUrl as string = uri
                if not string.IsNullOrEmpty(query) then
                    fullUrl = uri & "?" & query
                end if

                dim seenAt as string = (rowDay & " " & FieldValue(fields, values, "time")).Trim()

                dim key as string = code & " " & fullUrl
                dim row as IisErrorPage = Nothing
                if serverErrors.TryGetValue(key, row) then
                    row.Count += 1
                    ' Строки в логе идут по возрастанию времени, но файлов может быть
                    ' несколько и порядок их обхода обратный — поэтому берём больший,
                    ' а не последний встреченный. Агент и адрес обновляем вместе со
                    ' временем: они должны описывать один и тот же случай, а не разные.
                    if string.Compare(seenAt, row.LastSeenUtc, StringComparison.Ordinal) > 0 then
                        row.LastSeenUtc = seenAt
                        row.LastIp = ip
                        row.LastAgent = ShortAgent(agent)
                    end if
                else
                    row = new IisErrorPage() With {
                        .Url = fullUrl, .Code = code, .Count = 1, .LastSeenUtc = seenAt,
                        .LastIp = ip, .LastAgent = ShortAgent(agent)}
                    serverErrors(key) = row
                end if

                if not string.IsNullOrEmpty(ip) andalso row.Ips.Count < MaxErrorIps then
                    row.Ips.Add(ip)
                end if
            end if

            dim referer as string = FieldValue(fields, values, "cs(Referer)")
            if not string.IsNullOrEmpty(referer) andalso
               referer.IndexOf("hotel24.ru", StringComparison.OrdinalIgnoreCase) < 0 then
                Bump(referers, RefererHost(referer))
            end if

            dim taken as integer
            if integer.TryParse(FieldValue(fields, values, "time-taken"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, taken) then
                dim list as List(Of Integer) = Nothing
                if samples.TryGetValue(uri, list) then
                    if list.Count < MaxSamplesPerUrl then
                        list.Add(taken)
                    end if
                elseif samples.Count < MaxTrackedUrls then
                    samples(uri) = new List(Of Integer)() From {taken}
                end if
            end if
        End Sub

        ''' <summary>
        ''' Значение колонки по имени. Порядок полей НЕ зашит: IIS объявляет его строкой
        ''' "#Fields" и переписывает заново при смене настроек, поэтому берём по имени.
        ''' Прочерк — то же, что пусто.
        ''' </summary>
        Private Shared Function FieldValue(fields as string(), values as string(), name as string) as string
            for index as integer = 0 to fields.Length - 1
                if string.Equals(fields(index), name, StringComparison.OrdinalIgnoreCase) then
                    dim value as string = values(index)
                    if value = "-" then
                        return ""
                    end if
                    return value
                end if
            next
            return ""
        End Function

        Private Shared Sub Bump(map as Dictionary(Of String, Integer), key as string)
            dim current as integer
            if map.TryGetValue(key, current) then
                map(key) = current + 1
            else
                map(key) = 1
            end if
        End Sub

        Private Shared Function IsStatic(uri as string) as boolean
            dim ext as string = Path.GetExtension(uri)
            if string.IsNullOrEmpty(ext) then
                return false
            end if
            return StaticExtensions.Contains(ext)
        End Function

        Private Shared Function IsBot(agent as string) as boolean
            dim low as string = agent.ToLowerInvariant()
            for each marker as string in BotMarkers
                if low.IndexOf(marker, StringComparison.Ordinal) >= 0 then
                    return true
                end if
            next
            return false
        End Function

        ''' <summary>
        ''' Короткое имя бота из его User-Agent.
        '''
        ''' Наивное "взять до первой косой черты" тут не годится, и это не мелочь: половина
        ''' обходчиков представляется как "Mozilla/5.0 (compatible; YandexBot/3.0; ...)", и
        ''' свод получался бы с "Mozilla" на первом месте, то есть врал бы. Поэтому среди
        ''' кусков вида Имя/версия ищем тот, чьё имя само похоже на бота.
        ''' </summary>
        Private Shared Function BotName(agent as string) as string
            dim matches as System.Text.RegularExpressions.MatchCollection =
                System.Text.RegularExpressions.Regex.Matches(agent, "([A-Za-z][A-Za-z0-9._\-]*)/[0-9]")

            for each item as System.Text.RegularExpressions.Match in matches
                dim name as string = item.Groups(1).Value
                if IsBot(name) then
                    return name
                end if
            next

            ' Бот без версии в имени ("PetalBot", "Googlebot-Image") — отдаём само слово.
            for each item as System.Text.RegularExpressions.Match in
                System.Text.RegularExpressions.Regex.Matches(agent, "[A-Za-z][A-Za-z0-9._\-]*")
                if IsBot(item.Value) then
                    return item.Value
                end if
            next

            dim head as string = agent.Split("/"c)(0).Split(";"c)(0).Trim()
            if head.Length = 0 then
                return "(без имени)"
            end if
            if head.Length > 60 then
                head = head.Substring(0, 60)
            end if
            return head
        End Function

        ''' <summary>
        ''' Агент для показа в таблице ошибок. Целиком он бывает в полтораста символов и
        ''' разносит вёрстку, а в логе ещё и с плюсами вместо пробелов — IIS так кодирует
        ''' пробелы в полях. Возвращаем читаемый кусок.
        ''' </summary>
        Private Shared Function ShortAgent(agent as string) as string
            if string.IsNullOrEmpty(agent) then
                return "(пусто)"
            end if

            dim text as string = agent.Replace("+"c, " "c).Trim()
            if text.Length > 120 then
                text = text.Substring(0, 119) & "…"
            end if
            return text
        End Function

        Private Shared Function RefererHost(referer as string) as string
            dim host as string = referer
            dim scheme as integer = host.IndexOf("://", StringComparison.Ordinal)
            if scheme >= 0 then
                host = host.Substring(scheme + 3)
            end if
            dim slash as integer = host.IndexOf("/"c)
            if slash >= 0 then
                host = host.Substring(0, slash)
            end if
            if host.Length > 60 then
                host = host.Substring(0, 60)
            end if
            return host
        End Function

        Private Shared Function SortedByKey(map as Dictionary(Of String, Integer)) as List(Of IisCountRow)
            return map.OrderBy(Function(pair) pair.Key, StringComparer.Ordinal).
                Select(Function(pair) new IisCountRow() With {.Key = pair.Key, .Count = pair.Value}).
                ToList()
        End Function

        Private Shared Function TopRows(map as Dictionary(Of String, Integer)) as List(Of IisCountRow)
            return map.OrderByDescending(Function(pair) pair.Value).
                ThenBy(Function(pair) pair.Key, StringComparer.Ordinal).
                Select(Function(pair) new IisCountRow() With {.Key = pair.Key, .Count = pair.Value}).
                ToList()
        End Function

        ''' <summary>
        ''' Медленные адреса — по медиане, а не по максимуму: один случайный выброс не должен
        ''' выносить страницу наверх. Адреса реже пяти запросов не берём вовсе — медиана по
        ''' двум значениям не говорит ни о чём.
        ''' </summary>
        Private Shared Function BuildSlowPages(samples as Dictionary(Of String, List(Of Integer))) as List(Of IisSlowPage)
            dim result as new List(Of IisSlowPage)

            for each pair as KeyValuePair(Of String, List(Of Integer)) in samples
                if pair.Value.Count < 5 then
                    Continue For
                end if

                dim sorted as List(Of Integer) = pair.Value
                sorted.Sort()

                result.Add(new IisSlowPage() With {
                    .Url = pair.Key,
                    .MedianMs = Percentile(sorted, 0.5R),
                    .P95Ms = Percentile(sorted, 0.95R),
                    .MaxMs = sorted(sorted.Count - 1),
                    .Count = sorted.Count})
            next

            return result.OrderByDescending(Function(row) row.MedianMs).
                ThenByDescending(Function(row) row.Count).ToList()
        End Function

        Private Shared Function Percentile(sorted as List(Of Integer), share as double) as integer
            if sorted.Count = 0 then
                return 0
            end if
            dim index as integer = CInt(Math.Round((sorted.Count - 1) * share))
            if index < 0 then index = 0
            if index > sorted.Count - 1 then index = sorted.Count - 1
            return sorted(index)
        End Function

        ''' <summary>
        ''' Заходы роботов Яндекса по времени (решение владельца 22.12.2026): по дням за
        ''' последние daysBack суток (включая dayLocal), по часам этих суток и по минутам
        ''' часа hour. Время — московское (журнал IIS пишет UTC).
        '''
        ''' Робот — тот, кто называет себя им в User-Agent: yandex.com/bots (есть у всех
        ''' роботов Яндекса) либо yandexbot. Считаются ВСЕ запросы с таким агентом, любой
        ''' код ответа: вопрос графика — когда Яндекс приходит, а не сколько ему отдали.
        '''
        ''' Один проход по файлам за весь период; результат кладётся в кэш на
        ''' YandexBotCacheMinutes, потому что чтение журналов — самая дорогая работа здесь.
        ''' </summary>
        Public Shared Function BuildYandexBot(dayLocal As Date, hour As Integer, daysBack As Integer, Optional logRootOverride As String = Nothing) As IisYandexBotStats
            dayLocal = dayLocal.Date

            If daysBack < 1 Then daysBack = 1
            If daysBack > 60 Then daysBack = 60
            If hour < 0 OrElse hour > 23 Then hour = 0

            ' Сегодняшние сутки читаем заново каждую минуту: владелец смотрит текущий час,
            ' и кэш на пять минут показывал бы вчерашнюю картину — столбика текущего часа
            ' просто нет (решение владельца 22.12.2026). Прошлые сутки — как раньше, пять минут.
            Dim moscowToday As Date = DateTime.UtcNow.AddHours(MoscowOffsetHours).Date
            Dim isTodayView As Boolean = (dayLocal = moscowToday)
            Dim bucketMinutes As Integer = If(isTodayView, 1, YandexBotCacheMinutes)

            Dim bucket As Long = DateTime.UtcNow.Ticks \ TimeSpan.FromMinutes(bucketMinutes).Ticks
            Dim cacheKey As String = "iisyb|" & dayLocal.ToString("yyyyMMdd", CultureInfo.InvariantCulture) &
                "|" & hour.ToString(CultureInfo.InvariantCulture) &
                "|" & daysBack.ToString(CultureInfo.InvariantCulture) &
                "|" & If(logRootOverride, "").GetHashCode().ToString(CultureInfo.InvariantCulture) &
                "|" & bucket.ToString(CultureInfo.InvariantCulture)

            Dim cached As IisYandexBotStats = TryCast(CacheGet(cacheKey), IisYandexBotStats)
            If cached IsNot Nothing Then
                Return cached
            End If

            Dim result As IisYandexBotStats = BuildYandexBotCore(dayLocal, hour, daysBack, logRootOverride)

            HttpRuntime.Cache.Insert(cacheKey, result, Nothing,
                DateTime.UtcNow.AddMinutes(bucketMinutes), Cache.NoSlidingExpiration)

            Return result
        End Function

        Private Shared Function BuildYandexBotCore(dayLocal As Date, hour As Integer, daysBack As Integer, logRootOverride As String) As IisYandexBotStats
            Dim stats As New IisYandexBotStats()
            Dim watch As Stopwatch = Stopwatch.StartNew()

            stats.BuiltAt = DateTime.UtcNow
            stats.Day = dayLocal
            stats.Hour = hour
            stats.Days = daysBack
            stats.FirstDay = dayLocal.AddDays(-(daysBack - 1))
            stats.DayCounts = New Integer(daysBack - 1) {}
            stats.HourCounts = New Integer(23) {}
            stats.MinuteCounts = New Integer(59) {}

            ' Московские сутки в журнале (UTC) начинаются в 21:00 предыдущего дня.
            Dim fromUtc As DateTime = stats.FirstDay.AddHours(-MoscowOffsetHours)
            Dim toUtc As DateTime = dayLocal.AddDays(1).AddHours(-MoscowOffsetHours)
            Dim fromText As String = fromUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            Dim toText As String = toUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)

            Try
                Dim rootPath As String = If(String.IsNullOrEmpty(logRootOverride), LogRoot(), logRootOverride)

                If Not Directory.Exists(rootPath) Then
                    stats.ErrorText = "Каталог логов не найден: " & rootPath
                    Return stats
                End If

                Dim skipped As New List(Of String)
                Dim allLogs As List(Of String) = FindLogFiles(rootPath, "*.log", skipped)
                Dim fresh As New List(Of String)

                For Each logPath As String In allLogs
                    Dim take As Boolean = False

                    Try
                        Dim written As DateTime = File.GetLastWriteTimeUtc(logPath)
                        take = written >= fromUtc.AddDays(-1) AndAlso written <= toUtc.AddDays(1)
                    Catch ex As Exception
                        ' файл исчез при ротации — не повод ронять свод
                    End Try

                    If Not Take Then
                        ' Имя суточного файла содержит дату (yyMMdd) — запасной признак.
                        Dim fileName As String = Path.GetFileName(logPath)
                        Dim probeDay As DateTime = fromUtc.Date.AddDays(-1)

                        While probeDay <= toUtc.Date.AddDays(1)
                            If fileName.IndexOf(probeDay.ToString("yyMMdd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase) >= 0 Then
                                take = True
                                Exit While
                            End If
                            probeDay = probeDay.AddDays(1)
                        End While
                    End If

                    If take Then
                        fresh.Add(logPath)
                    End If
                Next

                For Each logPath As String In fresh
                    ScanYandexBotFile(logPath, fromText, toText, stats)
                Next
            Catch ex As Exception
                stats.ErrorText = "Не удалось разобрать логи: " & ex.Message
            End Try

            For i As Integer = 0 To stats.DayCounts.Length - 1
                stats.RangeTotal += stats.DayCounts(i)
            Next

            For i As Integer = 0 To 23
                stats.DayTotal += stats.HourCounts(i)
            Next

            watch.Stop()
            stats.ElapsedMs = watch.ElapsedMilliseconds
            Return stats
        End Function

        ''' <summary>Робот ли это Яндекса по User-Agent: yandex.com/bots либо yandexbot.</summary>
        Private Shared Function IsYandexBotAgent(agent As String) As Boolean
            If String.IsNullOrEmpty(agent) Then
                Return False
            End If

            Dim low As String = agent.ToLowerInvariant()
            Return low.IndexOf("yandex.com/bots", StringComparison.Ordinal) >= 0 OrElse
                   low.IndexOf("yandexbot", StringComparison.Ordinal) >= 0
        End Function

        ''' <summary>Разбор одного файла журнала: строки в окне, у которых агент — робот Яндекса.</summary>
        Private Shared Sub ScanYandexBotFile(logPath As String, fromText As String, toText As String,
                                              stats As IisYandexBotStats)
            Dim fields As String() = Nothing
            Dim cachedDayText As String = ""
            Dim cachedDay As DateTime = Date.MinValue

            Using stream As New FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using reader As New StreamReader(stream, Encoding.UTF8)
                    Dim line As String = reader.ReadLine()

                    While line IsNot Nothing
                        If line.Length > 0 Then
                            If line(0) = "#"c Then
                                If line.StartsWith("#Fields:", StringComparison.OrdinalIgnoreCase) Then
                                    fields = line.Substring(8).Split(" "c).
                                        Where(Function(part) part.Length > 0).ToArray()
                                End If
                            ElseIf fields IsNot Nothing Then
                                Dim values As String() = line.Split(" "c)

                                If values.Length = fields.Length Then
                                    Dim rowDay As String = FieldValue(fields, values, "date")
                                    Dim rowTime As String = FieldValue(fields, values, "time")

                                    If rowDay.Length = 10 AndAlso rowTime.Length >= 5 Then
                                        Dim moment As String = rowDay & " " & rowTime

                                        If String.CompareOrdinal(moment, fromText) >= 0 AndAlso String.CompareOrdinal(moment, toText) < 0 Then
                                            Dim agent As String = FieldValue(fields, values, "cs(User-Agent)")

                                            If IsYandexBotAgent(agent) Then
                                                CountYandexBotHit(rowDay, rowTime, stats, cachedDayText, cachedDay)
                                            End If
                                        End If
                                    End If
                                End If
                            End If
                        End If

                        line = reader.ReadLine()
                    End While
                End Using
            End Using
        End Sub

        ''' <summary>Одна строка робота Яндекса: в какой московский день, час и минуту она попала.</summary>
        Private Shared Sub CountYandexBotHit(rowDay As String, rowTime As String, stats As IisYandexBotStats,
                                              ByRef cachedDayText As String, ByRef cachedDay As DateTime)
            Dim utcHour As Integer
            If Not Integer.TryParse(rowTime.Substring(0, 2), utcHour) Then
                Return
            End If

            ' Дата в журнале — строка; разбираем её заново только когда сменились сутки.
            If cachedDayText <> rowDay Then
                Dim parsed As DateTime
                If Not DateTime.TryParseExact(rowDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
                    Return
                End If
                cachedDay = parsed
                cachedDayText = rowDay
            End If

            Dim localDay As DateTime = cachedDay
            Dim localHour As Integer = utcHour + MoscowOffsetHours

            If localHour >= 24 Then
                localDay = localDay.AddDays(1)
                localHour -= 24
            End If

            Dim dayIndex As Integer = CInt((localDay - stats.FirstDay).TotalDays)
            If dayIndex >= 0 AndAlso dayIndex < stats.DayCounts.Length Then
                stats.DayCounts(dayIndex) += 1
            End If

            If localDay = stats.Day Then
                stats.HourCounts(localHour) += 1

                If localHour = stats.Hour Then
                    Dim minuteNo As Integer
                    If Integer.TryParse(rowTime.Substring(3, 2), minuteNo) AndAlso minuteNo >= 0 AndAlso minuteNo <= 59 Then
                        stats.MinuteCounts(minuteNo) += 1
                    End If
                End If
            End If
        End Sub

        ''' <summary>Сколько минут держать кэш графика роботов: пять — журнал читается долго,
        ''' а свежесть до пяти минут в графике про обход вопросов не вызывает.</summary>
        Private Const YandexBotCacheMinutes As Integer = 5
    End Class

end namespace
