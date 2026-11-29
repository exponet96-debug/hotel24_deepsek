Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница "Избранное" — сам список по-прежнему строит wishlist.js из localStorage, и это
''' не пережиток: так он появляется мгновенно, не дожидаясь сети.
'''
''' Изменилось другое. У вошедшего посетителя тот же список лежит ещё и в базе
''' (dbo.Favorites, ручка /favorites.ashx): wishlist.js один раз за сеанс сливает оба и
''' дальше шлёт туда каждое изменение. Поэтому подпись под заголовком у вошедшего другая —
''' обещать "хранится в этом браузере" ему больше незачем.
'''
''' Своих обращений к базе у страницы как не было, так и нет: единственное, что она
''' спрашивает, — вошёл ли человек, а это разбор одной подписанной cookie.
''' </summary>
Public Class WishlistPage
    Inherits System.Web.UI.Page

    ''' <summary>Вошёл ли посетитель — от этого зависит подпись под заголовком.</summary>
    Protected ReadOnly Property SignedIn As Boolean
        Get
            Return Accounts.Current() IsNot Nothing
        End Get
    End Property

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Избранное", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
