Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net
Imports System.Net.Sockets
Imports System.Web

''' <summary>
''' Сети AS26548 PureVoltage Hosting Inc., AS6079, AS5089, AS6739 и AS20910 — отказ 403 на всём сайте.
'''
''' Списки лежат рядом, в blocked-asn-26548.txt, blocked-asn-6079.txt,
''' blocked-asn-5089.txt, blocked-asn-6739.txt и blocked-asn-20910.txt: строки вида
''' "2.27.84.0/24" и "2602:f5e5::/36". В Global.asax такое не записать: там сравнение по началу строки, а
''' здесь нужны настоящие CIDR — и /22, и /21, и шестнадцатеричные IPv6, где сравнение по
''' строке давало бы и лишние адреса, и пропуски.
'''
''' Права по списку у Global.asax те же: блокируются оба адреса — клиентский (из
''' X-Forwarded-For, его можно подделать) и адрес самого соединения, а исключение
''' «ru + пустой Referer + Россия» сильнее и здесь, иначе живому человеку из закрытой
''' сети отказали бы за то, что он пришёл из закрытой сети.
'''
''' Списки читаются один раз за жизнь приложения. Нет файла — нет запрета по нему:
''' правило не должно ронять сайт из-за пропавшего txt.
''' </summary>
Public NotInheritable Class BlockedAsn

    Private Shared ReadOnly FileNames As String() = {"blocked-asn-26548.txt", "blocked-asn-6079.txt", "blocked-asn-5089.txt", "blocked-asn-6739.txt", "blocked-asn-20910.txt"}

    Private Class Range
        Public Address As Byte()
        Public PrefixLength As Integer
    End Class

    Private Shared ReadOnly Ranges As List(Of Range) = LoadRanges()

    ' Три списка — это уже почти 3 800 сетей. Линейная проверка каждой на каждом
    ' запросе съедала бы CPU на ровном месте, поэтому раскладываем сети по первому
    ' байту адреса (все префиксы в списках не короче /13, так что он всегда значим).
    ' Ищем только в корзине нужного адреса — максимум несколько сотен проверок вместо
    ' тысяч. Корзина разделена и по длине адреса: IPv4 и IPv6 не смешиваются.
    Private Shared ReadOnly RangesByFirstByte As Dictionary(Of Integer, List(Of Range)) = BuildIndex(Ranges)

    Private Shared Function BuildIndex(source As List(Of Range)) As Dictionary(Of Integer, List(Of Range))
        Dim index As New Dictionary(Of Integer, List(Of Range))()
        For Each item As Range In source
            If item.Address Is Nothing OrElse item.Address.Length = 0 Then Continue For
            Dim key As Integer = item.Address.Length * 256 + CInt(item.Address(0))
            Dim bucket As List(Of Range) = Nothing
            If Not index.TryGetValue(key, bucket) Then
                bucket = New List(Of Range)()
                index(key) = bucket
            End If
            bucket.Add(item)
        Next
        Return index
    End Function

    Private Shared Function LoadRanges() As List(Of Range)
        Dim result As New List(Of Range)()

        For Each fileName As String In FileNames
            Try
                Dim path As String = System.IO.Path.Combine(HttpRuntime.AppDomainAppPath, "App_Code", fileName)

                If Not System.IO.File.Exists(path) Then
                    Continue For
                End If

                For Each line As String In System.IO.File.ReadAllLines(path)
                    Dim entry As String = line.Trim()

                    If entry.Length = 0 OrElse entry.StartsWith("#") Then
                        Continue For
                    End If

                    Dim parts As String() = entry.Split("/"c)

                    If parts.Length = 0 Then
                        Continue For
                    End If

                    Dim address As IPAddress = Nothing

                    If Not IPAddress.TryParse(parts(0), address) Then
                        Continue For
                    End If

                    Dim bits As Integer = If(address.AddressFamily = AddressFamily.InterNetwork, 32, 128)

                    If parts.Length > 1 Then
                        Dim parsed As Integer

                        If Not Integer.TryParse(parts(1), parsed) OrElse parsed < 0 OrElse parsed > bits Then
                            Continue For
                        End If

                        bits = parsed
                    End If

                    Dim item As New Range()
                    item.Address = address.GetAddressBytes()
                    item.PrefixLength = bits
                    result.Add(item)
                Next
            Catch
                ' Файла нет или он не читается — запрета по этому списку просто не будет.
            End Try
        Next

        Return result
    End Function

    ''' <summary>Адрес входит в одну из сетей списка.</summary>
    Public Shared Function IsBlocked(clientIp As String) As Boolean
        If String.IsNullOrEmpty(clientIp) OrElse Ranges.Count = 0 Then
            Return False
        End If

        Dim value As String = clientIp.Trim()

        ' "1.2.3.4:1234" и "[2a14::1]:443" — адрес с портом, который приходит из
        ' X-Forwarded-For от некоторых прокси.
        Dim portAt As Integer = value.LastIndexOf(":"c)

        If portAt > 0 AndAlso value.IndexOf(":"c) = portAt Then
            value = value.Substring(0, portAt)
        End If

        If value.StartsWith("[", StringComparison.Ordinal) AndAlso value.EndsWith("]", StringComparison.Ordinal) Then
            value = value.Substring(1, value.Length - 2)
        End If

        Dim parsed As IPAddress = Nothing

        If Not IPAddress.TryParse(value, parsed) Then
            Return False
        End If

        If parsed.IsIPv4MappedToIPv6 Then
            parsed = parsed.MapToIPv4()
        End If

        Dim bytes As Byte() = parsed.GetAddressBytes()

        Dim bucket As List(Of Range) = Nothing
        If Not RangesByFirstByte.TryGetValue(bytes.Length * 256 + CInt(bytes(0)), bucket) Then
            Return False
        End If

        For Each item As Range In bucket
            If item.Address.Length <> bytes.Length Then
                Continue For
            End If

            If Matches(bytes, item) Then
                Return True
            End If
        Next

        Return False
    End Function

    Private Shared Function Matches(bytes As Byte(), item As Range) As Boolean
        Dim fullBytes As Integer = item.PrefixLength \ 8
        Dim restBits As Integer = item.PrefixLength Mod 8

        For i As Integer = 0 To fullBytes - 1
            If bytes(i) <> item.Address(i) Then
                Return False
            End If
        Next

        If restBits = 0 Then
            Return True
        End If

        Dim mask As Integer = Not ((1 << (8 - restBits)) - 1) And &HFF

        Return (bytes(fullBytes) And mask) = (item.Address(fullBytes) And mask)
    End Function

End Class
