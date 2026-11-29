Imports System
Imports System.Collections.Generic
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог стран: /catalog → список стран (SELECT country, country2, id FROM countries),
''' только те, для которых есть отели с ценой в bigdata.dbo.Hotels (country_code = ISO страны,
''' price IS NOT NULL, см. HotelsDb.GetAllCountries). Каждая страна ссылается на свой каталог
''' регионов (/catalog/{country2}/{country_id}, см. Parts.aspx).
''' </summary>
Public Class CountriesCatalog
    Inherits System.Web.UI.Page

    Protected Countries As New List(Of HotelsDb.CountryListItem)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Countries = HotelsDb.GetAllCountries()
    End Sub

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    Protected Function CountryHref(item As HotelsDb.CountryListItem) As String
        ' H() — UrlSlug только URL-кодирует, не экранирует HTML-спецсимволы (CountryUrl из БД,
        ' выводится прямо в href="...").
        Return H("/catalog/" & HotelsFormat.UrlSlug(item.CountryUrl) & "/" & item.CountryId)
    End Function

    Protected Function FlagUrl(item As HotelsDb.CountryListItem) As String
        Return HotelsFormat.FlagUrl(item.CountryIsoCode)
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Каталог стран", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
