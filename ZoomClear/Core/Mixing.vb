Imports System.Threading.Tasks

''' <summary>Puts pictures together and checks whether a redrawn one still shows the same thing.</summary>
Public Module Mixing
    ''' <summary>amount 0 = a, 1 = b. Both have the same size.</summary>
    Public Function Blend(a As Pic, b As Pic, amount As Double) As Pic
        If amount <= 0 Then Return a.Clone()
        If amount >= 1 Then Return b.Clone()
        Dim r As New Pic(a.W, a.H), k = CSng(amount), row = a.W * 3
        Parallel.For(0, a.H, Sub(y)
                                 For i = y * row To y * row + row - 1
                                     r.D(i) = Pic.ToByte(a.D(i) + (CSng(b.D(i)) - a.D(i)) * k)
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>
    ''' Gives b the large-scale colours of a: redrawn pictures often come out a little warmer or darker. Only slow changes over the
    ''' whole picture: where a single place differs much, something moved there, and following it would leave coloured fog around it.
    ''' </summary>
    Public Function MatchColors(a As Pic, b As Pic) As Pic
        Const Most As Single = 10, Reach As Integer = 3
        Dim sw = Math.Max(2, Math.Min(24, a.W \ 24)), sh = Math.Max(2, Math.Min(24, a.H \ 24))
        Dim la = a.Resize(sw, sh), lb = b.Resize(sw, sh)
        Dim soft(sw * sh * 3 - 1) As Single
        For c = 0 To 2
            Dim ch = c, diff = Enumerable.Range(0, sw * sh).Select(Function(q) CSng(la.D(q * 3 + ch)) - lb.D(q * 3 + ch)).ToArray()
            Dim middle = diff.OrderBy(Function(v) v).ElementAt(diff.Length \ 2)
            For q = 0 To diff.Length - 1 : diff(q) = Math.Clamp(diff(q), middle - Most, middle + Most) : Next
            For y = 0 To sh - 1
                For x = 0 To sw - 1
                    Dim s = 0.0F, n = 0.0F
                    For j = Math.Max(0, y - Reach) To Math.Min(sh - 1, y + Reach)
                        For i = Math.Max(0, x - Reach) To Math.Min(sw - 1, x + Reach)
                            Dim k = 1.0F / (1 + (i - x) * (i - x) + (j - y) * (j - y))
                            s += diff(j * sw + i) * k : n += k
                        Next
                    Next
                    soft((y * sw + x) * 3 + c) = s / n
                Next
            Next
        Next
        Dim r As New Pic(b.W, b.H)
        Parallel.For(0, b.H, Sub(y)
                                 Dim v = Math.Clamp((y + 0.5) * sh / b.H - 0.5, 0, sh - 1), y0 = Math.Min(sh - 2, CInt(Math.Floor(v))), tv = CSng(v - y0)
                                 For x = 0 To b.W - 1
                                     Dim u = Math.Clamp((x + 0.5) * sw / b.W - 0.5, 0, sw - 1), x0 = Math.Min(sw - 2, CInt(Math.Floor(u))), tu = CSng(u - x0)
                                     Dim i = (y * b.W + x) * 3, q = (y0 * sw + x0) * 3
                                     For c = 0 To 2
                                         Dim d = (soft(q + c) * (1 - tu) + soft(q + 3 + c) * tu) * (1 - tv) + (soft(q + sw * 3 + c) * (1 - tu) + soft(q + sw * 3 + 3 + c) * tu) * tv
                                         r.D(i + c) = Pic.ToByte(b.D(i + c) + d)
                                     Next
                                 Next
                             End Sub)
        Return r
    End Function

    Public Structure Place
        Public Dx As Double, Dy As Double, Zoom As Double, Likeness As Double
    End Structure

    Private Function Grey(p As Pic, w As Integer, h As Integer) As Single()
        Dim s = p.Resize(w, h), g(w * h - 1) As Single
        For i = 0 To g.Length - 1 : g(i) = Pic.Luma(s.D(i * 3), s.D(i * 3 + 1), s.D(i * 3 + 2)) : Next
        Return g
    End Function

    ''' <summary>
    ''' Redrawing can shift or zoom the picture a little. Finds how: a point (x, y) of a, measured from the centre in widths of
    ''' the picture, lies at (x·Zoom + Dx, y·Zoom + Dy) in b. Likeness is 1 for the same picture and about 0 for an unrelated one.
    ''' </summary>
    Public Function Locate(a As Pic, b As Pic) As Place
        Dim k = 64.0 / Math.Max(a.W, a.H)
        Dim w = Math.Max(8, CInt(a.W * k)), h = Math.Max(8, CInt(a.H * k))
        Dim ga = Grey(a, w, h), gb = Grey(b, w, h)
        Dim best As New Place With {.Zoom = 1, .Likeness = Compare(ga, gb, w, h, 0, 0, 1)}
        Dim stepS = 2.0, stepZ = 0.02
        While stepS >= 0.12
            Dim better = False
            For Each m In {(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)}
                Dim dx = best.Dx + m.Item1 * stepS, dy = best.Dy + m.Item2 * stepS, z = best.Zoom + m.Item3 * stepZ
                If Math.Abs(dx) > w * 0.08 OrElse Math.Abs(dy) > h * 0.08 OrElse Math.Abs(z - 1) > 0.09 Then Continue For
                Dim c = Compare(ga, gb, w, h, dx, dy, z)
                If c > best.Likeness + 0.00001 Then best = New Place With {.Dx = dx, .Dy = dy, .Zoom = z, .Likeness = c} : better = True
            Next
            If Not better Then stepS /= 2 : stepZ /= 2
        End While
        best.Dx /= w : best.Dy /= w
        Return best
    End Function

    Private Function Compare(a As Single(), b As Single(), w As Integer, h As Integer, dx As Double, dy As Double, z As Double) As Double
        Dim n = 0.0, sa = 0.0, sb = 0.0, saa = 0.0, sbb = 0.0, sab = 0.0
        Dim cx = (w - 1) / 2.0, cy = (h - 1) / 2.0
        For y = 2 To h - 3
            For x = 2 To w - 3
                Dim u = (x - cx) * z + cx + dx, v = (y - cy) * z + cy + dy
                If u < 0 OrElse v < 0 OrElse u > w - 1.001 OrElse v > h - 1.001 Then Continue For
                Dim ui = CInt(Math.Floor(u)), vi = CInt(Math.Floor(v)), tu = u - ui, tv = v - vi, q = vi * w + ui
                Dim bv = (b(q) * (1 - tu) + b(q + 1) * tu) * (1 - tv) + (b(q + w) * (1 - tu) + b(q + w + 1) * tu) * tv
                Dim av = CDbl(a(y * w + x))
                n += 1 : sa += av : sb += bv : saa += av * av : sbb += bv * bv : sab += av * bv
            Next
        Next
        If n < 16 Then Return -1
        Dim va = saa / n - sa / n * (sa / n), vb = sbb / n - sb / n * (sb / n)
        ' flat areas (a clear sky) have nothing to compare: they count as alike when both are flat
        If va < 2 AndAlso vb < 2 Then Return 1
        Return (sab / n - sa / n * (sb / n)) / Math.Sqrt(Math.Max(va, 0.5) * Math.Max(vb, 0.5))
    End Function

    ''' <summary>b moved back so that it lies exactly on a. Where b has nothing to show, a is used.</summary>
    Public Function MoveBack(b As Pic, p As Place, Optional a As Pic = Nothing) As Pic
        If Math.Abs(p.Dx) < 0.0005 AndAlso Math.Abs(p.Dy) < 0.0005 AndAlso Math.Abs(p.Zoom - 1) < 0.0005 Then Return b
        Dim r As New Pic(b.W, b.H), cx = (b.W - 1) / 2.0, cy = (b.H - 1) / 2.0
        Parallel.For(0, b.H, Sub(y)
                                 Dim v0 = 0.0F, v1 = 0.0F, v2 = 0.0F
                                 For x = 0 To b.W - 1
                                     Dim u = (x - cx) * p.Zoom + cx + p.Dx * b.W, v = (y - cy) * p.Zoom + cy + p.Dy * b.W
                                     b.Sample(u, v, v0, v1, v2)
                                     Dim i = (y * b.W + x) * 3
                                     If a IsNot Nothing Then
                                         ' a soft change over the last pixels before the edge
                                         Dim k = CSng(Math.Clamp(Math.Min(Math.Min(u, b.W - 1 - u), Math.Min(v, b.H - 1 - v)) / 12, 0, 1))
                                         If (p.Dx * b.W < -1 AndAlso u < 12) OrElse (p.Dx * b.W > 1 AndAlso u > b.W - 13) OrElse (p.Dy * b.W < -1 AndAlso v < 12) OrElse (p.Dy * b.W > 1 AndAlso v > b.H - 13) OrElse k = 0 Then
                                             v0 = a.D(i) + (v0 - a.D(i)) * k : v1 = a.D(i + 1) + (v1 - a.D(i + 1)) * k : v2 = a.D(i + 2) + (v2 - a.D(i + 2)) * k
                                         End If
                                     End If
                                     r.D(i) = Pic.ToByte(v0) : r.D(i + 1) = Pic.ToByte(v1) : r.D(i + 2) = Pic.ToByte(v2)
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>Mean difference of the colours, 0 to 255, seen from far away.</summary>
    Public Function ColorDistance(a As Pic, b As Pic) As Double
        Dim x = a.Resize(16, 16), y = b.Resize(16, 16), s = 0.0
        For i = 0 To x.D.Length - 1 : s += Math.Abs(CInt(x.D(i)) - y.D(i)) : Next
        Return s / x.D.Length
    End Function

    ''' <summary>
    ''' Looks for places where the redrawn picture shows something that was not there (letters, objects, a missing part). Sharper
    ''' detail stays within the light and dark that the photo has right there; something new is darker, lighter or of another
    ''' colour (measured on real cases: letters up to 66 steps outside that range, sharp fur seldom more than 15). Those places
    ''' are taken from a again. share says how much of the picture that was, 0 to 1.
    ''' </summary>
    Public Function Guard(a As Pic, drawn As Pic, ByRef share As Double) As Pic
        Const Near As Integer = 2, Edge As Integer = 4
        Dim k = 64.0 / Math.Max(a.W, a.H)
        Dim w = Math.Max(8, CInt(a.W * k)), h = Math.Max(8, CInt(a.H * k))
        Dim la = a.Resize(w, h), lb = drawn.Resize(w, h)
        Dim odd(w * h - 1) As Single, total = 0.0
        For y = 0 To h - 1
            For x = 0 To w - 1
                Dim most = 0
                For c = 0 To 2
                    Dim lo = 255, hi = 0
                    For j = Math.Max(0, y - Near) To Math.Min(h - 1, y + Near)
                        For i = Math.Max(0, x - Near) To Math.Min(w - 1, x + Near)
                            Dim q = CInt(la.D((j * w + i) * 3 + c))
                            If q < lo Then lo = q
                            If q > hi Then hi = q
                        Next
                    Next
                    Dim v = CInt(lb.D((y * w + x) * 3 + c))
                    most = Math.Max(most, Math.Max(lo - v, v - hi))
                Next
                odd(y * w + x) = Math.Clamp((most - 27) / 10.0F, 0.0F, 1.0F)
                total += odd(y * w + x)
            Next
        Next
        If total = 0 Then share = 0 : Return drawn
        ' a little further on every side: the edges of a new thing belong to it
        Dim wide(w * h - 1) As Single
        For y = 0 To h - 1
            For x = 0 To w - 1
                If odd(y * w + x) = 0 Then Continue For
                For j = Math.Max(0, y - Edge) To Math.Min(h - 1, y + Edge)
                    For i = Math.Max(0, x - Edge) To Math.Min(w - 1, x + Edge)
                        Dim far = CSng(Math.Clamp(Edge + 1 - Math.Sqrt((i - x) * (i - x) + (j - y) * (j - y)), 0, 2) / 2)
                        wide(j * w + i) = Math.Max(wide(j * w + i), odd(y * w + x) * far)
                    Next
                Next
            Next
        Next
        share = wide.Sum() / wide.Length
        Dim r As New Pic(a.W, a.H)
        Parallel.For(0, a.H, Sub(y)
                                 Dim v = Math.Clamp((y + 0.5) * h / a.H - 0.5, 0, h - 1.001), y0 = CInt(Math.Floor(v)), tv = CSng(v - y0)
                                 For x = 0 To a.W - 1
                                     Dim u = Math.Clamp((x + 0.5) * w / a.W - 0.5, 0, w - 1.001), x0 = CInt(Math.Floor(u)), tu = CSng(u - x0), q = y0 * w + x0
                                     Dim m = (wide(q) * (1 - tu) + wide(q + 1) * tu) * (1 - tv) + (wide(q + w) * (1 - tu) + wide(q + w + 1) * tu) * tv
                                     Dim i = (y * a.W + x) * 3
                                     For c = 0 To 2 : r.D(i + c) = Pic.ToByte(drawn.D(i + c) + (CSng(a.D(i + c)) - drawn.D(i + c)) * m) : Next
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>The whole photo, enlarged by scale, with the cleaned spot in its place and soft edges.</summary>
    Public Function PutBack(photo As Pic, spot As Spot, result As Pic, scale As Integer) As Pic
        Dim r = If(scale = 1, photo.Clone(), photo.Resize(photo.W * scale, photo.H * scale))
        Dim w = spot.W * scale, h = spot.H * scale
        Dim s = If(result.W = w AndAlso result.H = h, result, result.Resize(w, h))
        Dim soft = Math.Max(2.0, Math.Min(w, h) * 0.06)
        Dim atLeft = spot.X = 0, atTop = spot.Y = 0, atRight = spot.X + spot.W >= photo.W, atBottom = spot.Y + spot.H >= photo.H
        Parallel.For(0, h, Sub(y)
                               For x = 0 To w - 1
                                   ' no soft edge where the spot ends with the photo
                                   Dim d = 1.0E+9
                                   If Not atLeft Then d = Math.Min(d, x + 0.5)
                                   If Not atRight Then d = Math.Min(d, w - x - 0.5)
                                   If Not atTop Then d = Math.Min(d, y + 0.5)
                                   If Not atBottom Then d = Math.Min(d, h - y - 0.5)
                                   Dim t = Math.Min(1, d / soft), k = CSng(t * t * (3 - 2 * t))
                                   Dim i = ((spot.Y * scale + y) * r.W + spot.X * scale + x) * 3, j = (y * w + x) * 3
                                   For c = 0 To 2 : r.D(i + c) = Pic.ToByte(r.D(i + c) + (CSng(s.D(j + c)) - r.D(i + c)) * k) : Next
                               Next
                           End Sub)
        Return r
    End Function

    ''' <summary>The scale for the whole photo: smaller when it would become enormous.</summary>
    Public Function PutBackScale(photo As Pic, wanted As Integer) As Integer
        Dim k = wanted
        While k > 1 AndAlso CLng(photo.W) * photo.H * k * k > 120000000L : k \= 2 : End While
        Return k
    End Function
End Module
