Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web

Namespace HotelsApp

    ''' <summary>
    ''' Блок «Отзывы гостей» на странице гостиницы — готовая разметка.
    '''
    ''' Отдельным классом и отдельным запросом из браузера (HotelReviews.ashx), а не в
    ''' отрисовке страницы, — по той же причине, что номера и фотографии: ответ партнёра это
    ''' HTTPS-вызов, а у страницы их и без него два. Пока он шёл бы в Page_Load, документ
    ''' отдавался бы заметно дольше, а отзывы читают не все и не сразу.
    '''
    ''' Источник — hotels/hotel/reviews (YandexTravelClient.FetchHotelReviewsCached): текст,
    ''' оценка, дата, снимки и сколько людей счёли отзыв полезным. Автора в ответе нет вовсе —
    ''' ни имени, ни города, — поэтому и отзыв на странице без подписи. Выдумывать «Гость» или
    ''' «Анонимно» не стали: это были бы наши слова, а не слова партнёра.
    '''
    ''' Постранично: десять отзывов за раз (HotelReviewsPageLimit), следующую порцию
    ''' догружает кнопка «Показать ещё» по метке next_page_token. Разметка следующей порции
    ''' приходит такой же и встаёт на место кнопки (см. hotel-booking.js).
    '''
    ''' Пустая строка означает «показывать нечего», и тогда страница убирает блок целиком:
    ''' заголовок «Отзывы» над пустым местом читался бы как «отзывов нет», а это другое
    ''' утверждение — партнёр мог и просто не ответить.
    ''' </summary>
    Public Class HotelReviewsBlock

        ''' <summary>
        ''' Адрес ручки отзывов с подписью — для страницы (первая порция, метка пустая) и для
        ''' кнопки «Показать ещё» (метка следующей страницы от партнёра).
        '''
        ''' Подпись обязательна: без неё ручка отвечает 403, см. HotelReviews.ashx. Считается
        ''' она тем же ключом и тем же приёмом, что подпись адреса выдачи и адреса самой
        ''' страницы гостиницы (SearchUrlSignature.HotelReviewsParamNames).
        '''
        ''' Строчными буквами: правило Lowercase_urls в web.config отдаёт на адрес с заглавной
        ''' 301, и запрос ушёл бы по второму кругу (на этом уже обожглись с hit.ashx).
        ''' </summary>
        Public Shared Function PageUrl(hotelId as string, pageToken as string) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim values as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            values("hotel_id") = hotelId.Trim()
            values("page_token") = if(pageToken, "")

            dim signature as string = SearchUrlSignature.Compute(SearchUrlSignature.HotelReviewsParamNames,
                                                                 function(name) values(name))

            return "/hotelreviews.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
                   "&page_token=" & HttpUtility.UrlEncode(values("page_token")) &
                   "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
        End Function

        ''' <summary>
        ''' Готовая разметка порции отзывов. "" — показывать нечего.
        '''
        ''' Заголовок с общим числом отзывов рисуется только у первой порции (метка страницы
        ''' пустая): у следующих он был бы вторым заголовком посреди списка.
        '''
        ''' Ключи партнёра остаются здесь, на сервере: в браузер уходит только hotel_id и
        ''' метка страницы — тот же приём, что в HotelRooms.ashx и HotelPhotos.ashx.
        ''' </summary>
        Public Shared Function Html(hotelId as string, pageToken as string) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            ' Токен в web.config иногда оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest (как в HotelRoomsBlock).
            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

            dim token as string = if(pageToken, "").Trim()
            dim answer as YandexHotelReviews = Nothing

            Try
                answer = YandexTravelClient.FetchHotelReviewsCached(hotelId.Trim(), token,
                                                                    oauthToken, affiliateClid)
            Catch ex as Exception
                ' Отзывы — не то, ради чего страница существует: не отдались, значит блока
                ' не будет, а страница останется как была.
                return ""
            End Try

            if answer is nothing orelse answer.Reviews is nothing orelse answer.Reviews.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()

            if token.Length = 0 then
                sb.Append("<h2 class=""hotel-page-section-title"">Отзывы гостей</h2>")

                ' Общее число — из того же ответа. На странице уже есть число отзывов из
                ' hotels/hotel (ReviewCountText), но здесь оно от того же API и про то же,
                ' а над списком подпись нужна своя.
                if answer.TotalCount > 0 then
                    sb.Append("<p class=""hp-reviews-total"">").Append(HotelsFormat.H(ReviewCountPhrase(answer.TotalCount)))
                    sb.Append("</p>")
                end if
            end if

            sb.Append("<ul class=""hp-reviews-list"">")

            for each review as YandexHotelReview in answer.Reviews
                sb.Append("<li class=""hp-review"">")

                sb.Append("<div class=""hp-review-head"">")
                sb.Append(StarsHtml(review.Rating))

                if review.UpdatedAt.HasValue then
                    sb.Append("<span class=""hp-review-date"">")
                    sb.Append(HotelsFormat.H(review.UpdatedAt.Value.ToString("d MMMM yyyy",
                                                                            CultureInfo.GetCultureInfo("ru-RU"))))
                    sb.Append("</span>")
                end if

                sb.Append("</div>")

                sb.Append("<div class=""hp-review-text"">").Append(TextHtml(review.Text)).Append("</div>")

                ' Кнопку «Читать дальше» показывает скрипт, и только там, где текст не влез
                ' в коробку: мерить высоту на сервере нечем, а кнопка над коротким отзывом
                ' выглядела бы обманом (см. initReviews в hotel-booking.js).
                sb.Append("<button type=""button"" class=""hp-review-expand"" hidden>Читать дальше</button>")

                sb.Append(PhotosHtml(review))
                sb.Append(VotesHtml(review))

                sb.Append("</li>")
            next

            sb.Append("</ul>")

            ' Кнопка следующей порции — только если партнёр прислал метку. Адрес у неё
            ' подписанный, и подпись ставит сервер: в браузер уходит готовая ссылка.
            if not string.IsNullOrEmpty(answer.NextPageToken) then
                dim nextUrl as string = PageUrl(hotelId, answer.NextPageToken)

                if nextUrl.Length > 0 then
                    sb.Append("<div class=""hp-reviews-more"">")
                    sb.Append("<button type=""button"" class=""hp-reviews-more-btn"" data-url=""")
                    sb.Append(HotelsFormat.H(nextUrl)).Append(""">Показать ещё</button>")
                    sb.Append("</div>")
                end if
            end if

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Отчёт для диагностики: что ручка спросила у партнёра и что получила в ответ.
        ''' Открывается по &amp;debug=1 к подписанному адресу ручки (см. HotelReviews.ashx).
        '''
        ''' Зачем он есть. Пустой блок отзывов молчит о причине: ответ 204 одинаков и когда у
        ''' гостиницы нет отзывов, и когда партнёр не ответил, и когда ответ пришёл в другом
        ''' виде. Раньше это выяснялось бы перевыкладкой с логами; теперь один адрес.
        '''
        ''' Тот же приём, что на выдаче /online (&amp;debug=1 показывает сырой ответ API, см.
        ''' ShowYandexDebug в Search_yandex.aspx.vb) — и те же границы: токен сюда не
        ''' попадает никогда (он уходит заголовком, в LastRequestUrl и LastRawResponse его
        ''' нет), а сам адрес ручки без подписи не открывается.
        '''
        ''' Кэш здесь намеренно обходится: иначе отчёт показывал бы разбор, а не ответ, и
        ''' закэшированный неуспех выглядел бы как молчание партнёра.
        ''' </summary>
        Public Shared Function DebugText(hotelId as string, pageToken as string) as string
            dim sb as new StringBuilder()
            sb.AppendLine("=== отзывы: диагностика ===")
            sb.AppendLine("hotel_id: " & if(hotelId, ""))
            sb.AppendLine("page_token: " & if(pageToken, ""))

            dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
            if string.IsNullOrEmpty(oauthToken) then
                sb.AppendLine("токен YandexTravelOAuthToken: НЕ ЗАДАН в web.config — ручка вернёт пусто")
                return sb.ToString()
            end if

            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            sb.AppendLine("токен YandexTravelOAuthToken: задан, " &
                          oauthToken.Length.ToString(CultureInfo.InvariantCulture) & " символов")

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
            dim client as new YandexTravelClient(oauthToken, affiliateClid)
            dim id as string = if(hotelId, "").Trim()
            dim token as string = if(pageToken, "").Trim()

            ' Обе формы запроса подряд — с меткой страницы и без неё. В рабочем пути вторая
            ' попытка случается только при неудаче первой (см. FetchHotelReviews), а здесь
            ' делаются обе всегда: отчёт затем и нужен, чтобы увидеть, какая из них работает.
            AppendAttempt(sb, client, "с page_token", id, if(token.Length > 0, token, "0"))
            AppendAttempt(sb, client, "без page_token", id, "")

            return sb.ToString()
        End Function

        ''' <summary>Одна попытка запроса для отчёта: что ушло, что пришло, что разобралось.</summary>
        Private Shared Sub AppendAttempt(sb as StringBuilder, client as YandexTravelClient,
                                         label as string, hotelId as string, pageToken as string)
            dim answer as YandexHotelReviews = Nothing
            dim failure as string = ""

            Try
                answer = client.RequestHotelReviews(hotelId, pageToken)
            Catch ex as Exception
                failure = ex.GetType().Name & ": " & ex.Message
            End Try

            sb.AppendLine()
            sb.AppendLine("=== попытка " & label & " ===")
            sb.AppendLine("запрос: " & client.LastRequestUrl)

            if failure.Length > 0 then
                sb.AppendLine("исключение: " & failure)
            end if

            if answer is nothing then
                sb.AppendLine("разбор: НИЧЕГО (до API не достучались или ответ не разобрался)")
            else
                sb.AppendLine("разбор: total_review_count = " &
                              answer.TotalCount.ToString(CultureInfo.InvariantCulture) &
                              ", отзывов с текстом = " & answer.Reviews.Count.ToString(CultureInfo.InvariantCulture) &
                              ", next_page_token = " & if(answer.NextPageToken, ""))
            end if

            sb.AppendLine("сырой ответ партнёра:")
            sb.AppendLine(client.LastRawResponse)
        End Sub

        ''' <summary>«1 583 отзыва» — со склонением и с пробелом между разрядами. Склонение
        ''' своё, а не HotelsFormat.FormatReviewCount: тот отдаёт строку для разметки
        ''' AggregateRating, и менять его ради подписи на странице незачем.</summary>
        Private Shared Function ReviewCountPhrase(count as integer) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")
            ' Разряды пробелом — ru-RU это и делает (N0): «1 583 отзыва». Тот же приём, что
            ' у чисел на лендинге и в статистике.
            dim number as string = count.ToString("N0", ru)

            dim lastTwo as integer = count Mod 100
            dim last as integer = count Mod 10

            if lastTwo >= 11 andalso lastTwo <= 14 then
                return number & " отзывов"
            end if

            if last = 1 then
                return number & " отзыв"
            end if

            if last >= 2 andalso last <= 4 then
                return number & " отзыва"
            end if

            return number & " отзывов"
        End Function

        ''' <summary>
        ''' Звёзды оценки: «★★★★☆» для четвёрки из пяти.
        '''
        ''' Шкала пятибалльная — см. YandexHotelReview.Rating, там и о том, почему она именно
        ''' такая. Значение вне 1..5 (ноля в ответе не было, или пришло что-то неожиданное)
        ''' звёзд не даёт вовсе: пустое место честнее шести звёзд из пяти.
        '''
        ''' aria-label — для скринридера: «★★★★☆» он прочитал бы как четыре с половиной
        ''' названия символа.
        ''' </summary>
        Private Shared Function StarsHtml(rating as integer) as string
            if rating < 1 orelse rating > 5 then
                return ""
            end if

            dim stars as string = new String("★"c, rating) & new String("☆"c, 5 - rating)

            return "<span class=""hp-review-stars"" aria-label=""Оценка " &
                   rating.ToString(CultureInfo.InvariantCulture) & " из 5"">" & stars & "</span>"
        End Function

        ''' <summary>
        ''' Текст отзыва абзацами. В ответе он приходит одной строкой с переводами строк, и
        ''' без разбивки на абзацы длинный отзыв читался бы монолитом.
        '''
        ''' Экранируется каждый абзац: это чужой текст, и попасть в разметку как разметка он
        ''' не должен.
        ''' </summary>
        Private Shared Function TextHtml(text as string) as string
            if string.IsNullOrEmpty(text) then
                return ""
            end if

            dim sb as new StringBuilder()

            for each line as string in text.Replace(ChrW(13) & ChrW(10), ChrW(10)).Split(ChrW(10))
                dim paragraph as string = line.Trim()
                if paragraph.Length = 0 then
                    Continue For
                end if

                sb.Append("<p>").Append(HotelsFormat.H(paragraph)).Append("</p>")
            next

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Снимки отзыва строкой под текстом. По нажатию открывается полноэкранный
        ''' просмотрщик — тот же, что у фотографий номеров (window.hotelRoomPhotos в
        ''' hotel-gallery.js): крупные адреса едут в data-photos через вертикальную черту,
        ''' ровно как у номеров.
        '''
        ''' loading="lazy": снимков в десяти отзывах до тридцати, и грузить их до того, как
        ''' человек долистал до отзывов, незачем.
        ''' </summary>
        Private Shared Function PhotosHtml(review as YandexHotelReview) as string
            if review is nothing orelse review.ThumbUrls is nothing orelse review.ThumbUrls.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("<div class=""hp-review-photos"" data-photos=""")
            sb.Append(HotelsFormat.H(string.Join("|", review.ImageUrls))).Append(""">")

            for i as integer = 0 to review.ThumbUrls.Count - 1
                sb.Append("<img src=""").Append(HotelsFormat.H(review.ThumbUrls(i)))
                sb.Append(""" alt=""Снимок из отзыва"" loading=""lazy"" data-index=""")
                sb.Append(i.ToString(CultureInfo.InvariantCulture)).Append(""" />")
            next

            sb.Append("</div>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' «Полезно: 3» — сколько людей счёли отзыв полезным и бесполезным. Нули не
        ''' показываем: «Полезно: 0» это не сведения, а шум.
        ''' </summary>
        Private Shared Function VotesHtml(review as YandexHotelReview) as string
            if review is nothing then
                return ""
            end if
            if review.LikeCount <= 0 andalso review.DislikeCount <= 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("<div class=""hp-review-votes"">")

            if review.LikeCount > 0 then
                sb.Append("<span>Полезно: ").Append(review.LikeCount.ToString(CultureInfo.InvariantCulture))
                sb.Append("</span>")
            end if

            if review.DislikeCount > 0 then
                sb.Append("<span>Не полезно: ").Append(review.DislikeCount.ToString(CultureInfo.InvariantCulture))
                sb.Append("</span>")
            end if

            sb.Append("</div>")

            return sb.ToString()
        End Function

    End Class

End Namespace
