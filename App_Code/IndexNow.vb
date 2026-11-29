Imports System
Imports System.Globalization
Imports System.Net
Imports System.Threading
Imports System.Web
Imports System.Web.Caching

Namespace HotelsApp

    ''' <summary>
    ''' IndexNow: сказать Яндексу, что страница изменилась, не дожидаясь обхода.
    '''
    ''' Зачем он тут. Рассказ модели появляется на странице не в момент выкладки, а когда
    ''' до него долистал первый человек. Робот к этому времени страницу уже обошёл и
    ''' вернётся к ней когда-нибудь сам — то есть новый текст пролежал бы невидимым для
    ''' поиска неделями. IndexNow — это просьба зайти сейчас.
    '''
    ''' КЛЮЧ НЕ СЕКРЕТ. Так устроен сам протокол: тем же ключом названа текстовая
    ''' страница в корне сайта (см. KeyFileName), и Яндекс читает её, чтобы убедиться, что
    ''' адреса шлёт хозяин сайта, а не посторонний. Поэтому ключ лежит прямо здесь, а не в
    ''' зашифрованных настройках: прятать то, что сайт обязан отдавать всем, незачем.
    ''' Сменить ключ — поменять константу И переименовать файл в корне; одно без другого
    ''' означает отказ проверки.
    '''
    ''' Ошибки не всплывают никуда: адрес отправляется в фоне, и человек, из-за которого
    ''' всё затевалось, о нём даже не знает. Не дошло — страницу обойдут как раньше.
    ''' </summary>
    Public Class IndexNow

        ''' <summary>Ключ, он же имя файла в корне сайта: /eb1ed8787114b75f4f9d4da40c2767c0.txt
        ''' с этой же строкой внутри. Файл лежит в репозитории рядом с robots.txt.</summary>
        Public Const Key as string = "eb1ed8787114b75f4f9d4da40c2767c0"

        ''' <summary>Имя файла-подтверждения — чтобы его было видно из кода, а не только
        ''' в корне репозитория.</summary>
        Public Const KeyFileName as string = "eb1ed8787114b75f4f9d4da40c2767c0.txt"

        ''' <summary>Куда шлём. Это ручка Яндекса; общий api.indexnow.org раздаёт адрес
        ''' всем участникам протокола сразу, но просили сказать именно Яндексу.</summary>
        Private Const Endpoint as string = "https://yandex.com/indexnow"

        ''' <summary>Имя узла сайта. В адресе для IndexNow он обязан совпадать с тем, где
        ''' лежит файл-подтверждение, поэтому берётся постоянным, а не из запроса: запрос
        ''' может прийти и на поддомен, и на адрес вида localhost:81.</summary>
        Private Const SiteHost as string = "https://www.hotel24.ru"

        ''' <summary>Сколько суток не повторять один и тот же адрес. Рассказ пишется раз в
        ''' три месяца (см. GuideRefreshDays), но сайт перезапускается часто, а дважды
        ''' просить робота об одном и том же — верный способ, чтобы перестали слушать.</summary>
        Private Const RepeatDays as integer = 3

        ''' <summary>Сколько ждать ответа. Ответ нам не нужен вовсе, но без потолка поток
        ''' мог бы висеть минутами.</summary>
        Private Const TimeoutMs as integer = 10000

        ''' <summary>
        ''' Отправить адрес страницы. Путь — от корня сайта, с ведущей косой чертой
        ''' ("/moscow/123/street/veernaya/456").
        '''
        ''' Возвращает управление сразу: сам запрос уходит в фоновом потоке. Страница в
        ''' это время уже отдана человеку, и ждать ответа чужого сервера, чтобы показать
        ''' ему абзац текста, было бы странно.
        ''' </summary>
        Public Shared Sub Ping(path as string)
            if string.IsNullOrEmpty(path) orelse not path.StartsWith("/") then
                return
            end if

            dim address as string = SiteHost & path

            ' Один адрес — один раз за окно. Проверка и отметка здесь, до потока: два
            ' запроса подряд иначе успели бы отправить оба.
            dim cacheKey as string = "indexnow|" & address

            if HttpRuntime.Cache(cacheKey) isnot nothing then
                return
            end if

            HttpRuntime.Cache.Insert(cacheKey, True, Nothing,
                                     DateTime.UtcNow.AddDays(RepeatDays),
                                     Cache.NoSlidingExpiration)

            ThreadPool.QueueUserWorkItem(Sub(state)
                                             Send(address)
                                         End Sub)
        End Sub

        ''' <summary>Сам запрос. Обычный GET: у Яндекса это и есть простая форма
        ''' протокола — адрес и ключ в строке запроса.</summary>
        Private Shared Sub Send(address as string)
            Try
                dim url as string = Endpoint &
                    "?url=" & HttpUtility.UrlEncode(address) &
                    "&key=" & HttpUtility.UrlEncode(Key)

                dim request as HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "GET"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.UserAgent = "hotel24.ru IndexNow"

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    System.Diagnostics.Trace.WriteLine("IndexNow " & CInt(response.StatusCode).ToString(CultureInfo.InvariantCulture) &
                                                       " " & address)
                end using
            Catch ex as Exception
                ' Не дошло — страницу обойдут как раньше. Ронять из-за этого нечего:
                ' запрос и так идёт в фоне, человеку он не виден.
                System.Diagnostics.Trace.WriteLine("IndexNow error: " & ex.Message)
            End Try
        End Sub

    End Class

End Namespace
