Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Namespace HotelsApp

    ''' <summary>
    ''' График позиций по дням: линия в SVG, как графики на /stat, без библиотек и скриптов.
    '''
    ''' Ось Y перевёрнута, как в выдаче: первое место сверху, десятое ниже. Точка — лучшая
    ''' позиция за московские сутки; разрыв линии — день без проверок или день, когда сайт
    ''' не нашёлся среди просмотренных страниц (позиция 0 в график не попадает).
    ''' </summary>
    Public Class PositionChart

        Public Shared Function Build(points As IList(Of PositionHistory.DayPoint), days As Integer,
                                     lastDay As DateTime, query As String) As String
            If points Is Nothing OrElse points.Count = 0 Then
                Return ""
            End If

            days = Math.Min(Math.Max(days, 1), 3650)
            lastDay = lastDay.Date
            Dim firstDay As DateTime = lastDay.AddDays(-(days - 1))

            Const plotTop As Double = 34.0
            Const plotBottom As Double = 262.0
            Const plotLeft As Double = 54.0
            Const plotRight As Double = 18.0
            Const width As Double = 900.0

            Dim plotWidth As Double = width - plotLeft - plotRight
            Dim plotHeight As Double = plotBottom - plotTop

            Dim maximum As Integer = 10

            For Each one As PositionHistory.DayPoint In points
                maximum = Math.Max(maximum, one.Position)
            Next

            maximum = CInt(Math.Ceiling(maximum / 10.0) * 10)

            Dim xStep As Double = If(days > 1, plotWidth / (days - 1), 0.0)

            Dim yFor As Func(Of Integer, Double) =
                Function(position As Integer)
                    If maximum <= 1 Then
                        Return plotBottom
                    End If

                    Return plotTop + (position - 1) * plotHeight / (maximum - 1)
                End Function

            Dim xFor As Func(Of DateTime, Double) =
                Function(day As DateTime)
                    If days = 1 Then
                        Return plotLeft + plotWidth / 2
                    End If

                    Return plotLeft + (day.Date - firstDay).Days * xStep
                End Function

            Dim title As String = "Позиция по запросу «" & query & "», лучшая за сутки (МСК)"
            Dim svg As New StringBuilder()

            svg.Append("<svg xmlns=""http://www.w3.org/2000/svg"" width=""").Append(SvgNumber(width)).
                Append(""" height=""300"" viewBox=""0 0 ").Append(SvgNumber(width)).
                Append(" 300"" role=""img"" aria-label=""").Append(Html(title)).Append(""">")
            svg.Append("<rect width=""100%"" height=""100%"" fill=""#fff""/>")
            svg.Append("<text x=""").Append(SvgNumber(plotLeft)).
                Append(""" y=""18"" font-size=""12"" fill=""#64748b"">").Append(Html(title)).Append("</text>")

            ' Сетка по позициям: 1, 10, 20, ... и максимум. Больше линий не нужно.
            Dim ticks As New List(Of Integer)()
            ticks.Add(1)

            Dim tick As Integer = 10

            While tick < maximum
                ticks.Add(tick)
                tick += 10
            End While

            If maximum > 1 AndAlso Not ticks.Contains(maximum) Then
                ticks.Add(maximum)
            End If

            For Each position As Integer In ticks
                Dim y As Double = yFor(position)

                svg.Append("<line x1=""").Append(SvgNumber(plotLeft)).
                    Append(""" y1=""").Append(SvgNumber(y)).
                    Append(""" x2=""").Append(SvgNumber(width - plotRight)).
                    Append(""" y2=""").Append(SvgNumber(y)).
                    Append(""" stroke=""").Append(If(position = 1, "#cbd5e1", "#e2e8f0")).Append("""/>")
                svg.Append("<text x=""").Append(SvgNumber(plotLeft - 8)).
                    Append(""" y=""").Append(SvgNumber(y + 4)).
                    Append(""" text-anchor=""end"" font-size=""12"" fill=""#64748b"">").
                    Append(position.ToString(CultureInfo.InvariantCulture)).Append("</text>")
            Next

            Dim labelDays As New List(Of DateTime)()
            labelDays.Add(firstDay)

            If days > 2 Then
                labelDays.Add(firstDay.AddDays((days - 1) \ 2))
            End If

            labelDays.Add(lastDay)

            For Each day As DateTime In labelDays
                svg.Append("<text x=""").Append(SvgNumber(xFor(day))).
                    Append(""" y=""284"" text-anchor=""middle"" font-size=""11"" fill=""#64748b"">").
                    Append(day.ToString("dd.MM", CultureInfo.InvariantCulture)).Append("</text>")
            Next

            ' Линия рвётся там, где между точками пропущены сутки: соединять через пропуск
            ' значило бы рисовать дни, которых не проверяли.
            Dim index As Integer = 0

            While index < points.Count
                Dim run As New List(Of PositionHistory.DayPoint)()
                run.Add(points(index))

                While index + 1 < points.Count AndAlso
                      (points(index + 1).Day.Date - points(index).Day.Date).Days = 1
                    index += 1
                    run.Add(points(index))
                End While

                If run.Count > 1 Then
                    svg.Append("<polyline fill=""none"" stroke=""#2563eb"" stroke-width=""2"" points=""")

                    For Each one As PositionHistory.DayPoint In run
                        svg.Append(SvgNumber(xFor(one.Day))).Append(",").
                            Append(SvgNumber(yFor(one.Position))).Append(" ")
                    Next

                    svg.Append("""/>")
                End If

                For Each one As PositionHistory.DayPoint In run
                    Dim tip As String = one.Day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) &
                                        " — " & one.Position.ToString(CultureInfo.InvariantCulture) & " место"

                    svg.Append("<circle cx=""").Append(SvgNumber(xFor(one.Day))).
                        Append(""" cy=""").Append(SvgNumber(yFor(one.Position))).
                        Append(""" r=""3.5"" fill=""#2563eb"">").
                        Append("<title>").Append(Html(tip)).Append("</title></circle>")
                Next

                index += 1
            End While

            svg.Append("</svg>")

            Return svg.ToString()
        End Function

        Private Shared Function SvgNumber(value As Double) As String
            Return value.ToString("0.##", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Html(value As String) As String
            Return System.Web.HttpUtility.HtmlEncode(If(value, ""))
        End Function
    End Class
End Namespace
