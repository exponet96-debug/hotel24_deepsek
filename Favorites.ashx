<%@ WebHandler Language="VB" Class="FavoritesHandler" %>

Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Избранное вошедшего посетителя: /favorites.ashx
'''
''' Работает в паре с wishlist.js. Там список по-прежнему живёт в localStorage и рисуется
''' мгновенно, без сети; сюда он приезжает зеркалом, чтобы пережить браузер и доехать до
''' телефона. Не вошёл — скрипт сюда не обращается вовсе.
'''
''' Действия (поле action в теле запроса):
'''   list   — отдать список (его же отдают save/remove/merge, чтобы не ходить дважды);
'''   save   — сохранить одну карточку;
'''   remove — убрать одну карточку;
'''   merge  — слить список браузера с тем, что на сервере. Делается один раз за сеанс,
'''            при первом заходе вошедшего: до входа человек мог что-то сохранить, и
'''            терять это нельзя.
'''
''' Ответ всегда JSON, всегда с кодом 200: отказ "вы не вошли" — это не ошибка сети, и
''' разбирать его скрипту проще как данные ({"ok":false,"auth":false}).
'''
''' Защита. Своей нет и не нужно: ручка работает ТОЛЬКО с избранным того, кто уже вошёл
''' (cookie входа подписана ключом приложения), а от отправки запроса с чужого сайта
''' стоит тот же разовый ключ, что у форм входа и регистрации — поле fk, парное к
''' cookie h24_fk (Accounts.FormTokenValid). Ключ скрипту отдаёт подвал сайта.
'''
''' АДРЕС ТОЛЬКО В НИЖНЕМ РЕГИСТРЕ: /favorites.ashx. Правило Lowercase_urls в web.config
''' отдаёт на адрес с заглавной буквой 301, а браузер после 301 повторяет запрос методом
''' GET — POST теряется. Так уже было с hit.ashx и captchacheck.ashx.
''' </summary>
Public Class FavoritesHandler
    Implements IHttpHandler

    ''' <summary>Сколько карточек принимаем в одном merge. Столько же, сколько всего
    ''' помещается в избранное (Favorites.MaxPerAccount): больше незачем, а меньше
    ''' означало бы молча потерять часть списка.</summary>
    Private Const MaxMergeItems As Integer = Favorites.MaxPerAccount

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.AppendHeader("Cache-Control", "no-store")

        Dim account As AccountRow = Accounts.Current()

        If account Is Nothing Then
            context.Response.Write("{""ok"":false,""auth"":false}")
            Return
        End If

        Dim action As String = Field(context, "action")

        If action.Length = 0 Then
            action = "list"
        End If

        ' Менять список можно только методом POST и только со своим разовым ключом.
        If action <> "list" Then
            If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
                context.Response.StatusCode = 405
                context.Response.Write("{""ok"":false,""error"":""post""}")
                Return
            End If

            If Not Accounts.FormTokenValid(context) Then
                context.Response.Write("{""ok"":false,""error"":""token""}")
                Return
            End If
        End If

        Dim detail As String = ""

        If action = "save" Then
            Favorites.Save(account.Id, ItemFromForm(context), detail)
        ElseIf action = "remove" Then
            Favorites.Remove(account.Id, Field(context, "id"), detail)
        ElseIf action = "merge" Then
            MergeFromForm(context, account.Id, detail)
        End If

        WriteList(context, account.Id, detail)
    End Sub

    ''' <summary>Список текущего состояния — им отвечают все действия.</summary>
    Private Shared Sub WriteList(context As HttpContext, accountId As String, detail As String)
        Dim listDetail As String = ""
        Dim items As List(Of FavoriteItem) = Favorites.Saved(accountId, listDetail)
        Dim rows As New List(Of Object)

        For Each item As FavoriteItem In items
            Dim row As New Dictionary(Of String, Object)

            row("id") = item.Id
            row("name") = item.Name
            row("price") = item.Price
            row("image") = item.Image
            row("url") = item.Url
            row("addedAt") = item.AddedAt

            rows.Add(row)
        Next

        Dim answer As New Dictionary(Of String, Object)

        answer("ok") = True
        answer("auth") = True
        answer("items") = rows

        ' Ошибку базы наружу не отдаём — только владельцу: в сообщении бывают имена
        ' таблиц и строение запроса.
        Dim trouble As String = If(detail.Length > 0, detail, listDetail)

        If trouble.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(context.Request) Then
            answer("detail") = trouble
        End If

        Dim serializer As New JavaScriptSerializer()

        context.Response.Write(serializer.Serialize(answer))
    End Sub

    Private Shared Function ItemFromForm(context As HttpContext) As FavoriteItem
        Dim item As New FavoriteItem()

        item.Id = Field(context, "id")
        item.Name = Field(context, "name")
        item.Price = Field(context, "price")
        item.Image = Field(context, "image")
        item.Url = Field(context, "url")

        Return item
    End Function

    ''' <summary>
    ''' Слияние: берём список браузера целиком и дописываем его к серверному. Ничего не
    ''' удаляем — на сервере может лежать то, что сохранено с другого устройства, и
    ''' «синхронизация» с потерей чужой половины была бы хуже её отсутствия.
    ''' </summary>
    Private Shared Sub MergeFromForm(context As HttpContext, accountId As String, ByRef detail As String)
        Dim payload As String = Field(context, "items")

        If payload.Length = 0 Then
            Return
        End If

        Dim parsed As Object = Nothing

        Try
            Dim serializer As New JavaScriptSerializer()

            ' Список приходит из браузера, то есть снаружи: разбираем его в Try целиком.
            parsed = serializer.DeserializeObject(payload)
        Catch ex As Exception
            detail = "список не разобрался: " & ex.Message
            Return
        End Try

        Dim rows As Object() = TryCast(parsed, Object())

        If rows Is Nothing Then
            Return
        End If

        Dim taken As Integer = 0

        For Each row As Object In rows
            If taken >= MaxMergeItems Then
                Exit For
            End If

            Dim fields As Dictionary(Of String, Object) = TryCast(row, Dictionary(Of String, Object))

            If fields Is Nothing Then
                Continue For
            End If

            Dim item As New FavoriteItem()

            item.Id = Text(fields, "id")
            item.Name = Text(fields, "name")
            item.Price = Text(fields, "price")
            item.Image = Text(fields, "image")
            item.Url = Text(fields, "url")

            If item.Id.Length > 0 Then
                Favorites.Save(accountId, item, detail)
                taken += 1
            End If
        Next
    End Sub

    Private Shared Function Text(fields As Dictionary(Of String, Object), name As String) As String
        If fields Is Nothing OrElse Not fields.ContainsKey(name) OrElse fields(name) Is Nothing Then
            Return ""
        End If

        Return Convert.ToString(fields(name), System.Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Значение поля: сначала из тела запроса, потом из строки запроса — тот же
    ''' порядок, что у hit.ashx.</summary>
    Private Shared Function Field(context As HttpContext, name As String) As String
        Dim value As String = context.Request.Form(name)

        If String.IsNullOrEmpty(value) Then
            value = context.Request.QueryString(name)
        End If

        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        Return value.Trim()
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
