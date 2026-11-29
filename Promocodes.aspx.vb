Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница «Промокоды» — /promocodes (см. web.config, правило Rewrites_promocodes).
'''
''' Статический текст, к базе не обращается. Все условия берутся из констант
''' HotelsFormat (PromoCodeValue, PromoCodeDiscountAmount и соседние) — тех же, по
''' которым собирается блок промокода на лендингах, в живом поиске и на странице
''' гостиницы. Второй список условий на этой странице означал бы, что при следующей
''' смене промокода правок будет две, а разойдутся они с первой же.
'''
''' Срок у промокода есть (PromoCodeStayTo), и страница это учитывает: вышел срок —
''' блок не показывается, а вместо него стоит честная строка «сейчас действующих нет».
''' Просроченный промокод хуже, чем никакого.
''' </summary>
Public Class PromocodesPage
    Inherits System.Web.UI.Page

    ''' <summary>Действует ли промокод на проживание — тот же признак, по которому блок
    ''' появляется и исчезает на остальных страницах.</summary>
    Protected Function HotelPromoActive() As Boolean
        Return HotelsFormat.PromoCodeActive()
    End Function

    ''' <summary>Действует ли промокод афиши. У него свой срок и свои даты — это срок
    ''' действия кода, а не проживания.</summary>
    Protected Function AfishaPromoActive() As Boolean
        Return HotelsFormat.AfishaPromoActive()
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Промокоды", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function
End Class
