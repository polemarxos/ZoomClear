Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.ML.OnnxRuntime.Tensors

Public Class Face
    Public Property X As Double
    Public Property Y As Double
    Public Property W As Double
    Public Property H As Double
    Public Property Score As Double
    ''' <summary>Left eye, right eye, nose, left and right corner of the mouth (as seen in the picture): x, y, x, y…</summary>
    Public Property Points As Double()
End Class

''' <summary>Finds faces with YuNet.</summary>
Public Module FaceFinder
    Private Const N As Integer = 640

    Public Function Find(nets As Nets, p As Pic, ct As CancellationToken) As List(Of Face)
        Dim all As New List(Of Face)
        Dim side = Math.Max(p.W, p.H)
        Scan(nets, p, 0, 0, side, all)
        ' group photos: look again at quarters so that small faces are large enough to be seen
        If side > 900 Then
            Dim cell = CInt(side * 0.6)
            For Each y In Starts(p.H, cell)
                For Each x In Starts(p.W, cell)
                    ct.ThrowIfCancellationRequested()
                    Scan(nets, p, x, y, cell, all)
                Next
            Next
        End If
        Return Best(all)
    End Function

    Private Function Starts(size As Integer, cell As Integer) As Integer()
        Return If(size <= cell, {0}, {0, size - cell})
    End Function

    Private Sub Scan(nets As Nets, p As Pic, x0 As Integer, y0 As Integer, side As Integer, found As List(Of Face))
        Dim w = Math.Min(side, p.W - x0), h = Math.Min(side, p.H - y0)
        Dim k = N / CDbl(side)
        Dim part = If(w = p.W AndAlso h = p.H, p, p.Crop(x0, y0, w, h)).Resize(Math.Max(1, CInt(w * k)), Math.Max(1, CInt(h * k)))
        Dim t As New DenseTensor(Of Single)({1, 3, N, N})
        Dim s = t.Buffer.Span
        For y = 0 To Math.Min(N, part.H) - 1
            For x = 0 To Math.Min(N, part.W) - 1
                Dim o = (y * part.W + x) * 3
                For c = 0 To 2 : s(c * N * N + y * N + x) = part.D(o + c) : Next
            Next
        Next
        Dim r = nets.Run("yunet", t)
        For Each st In {8, 16, 32}
            Dim cols = N \ st, cls = r("cls_" & st), obj = r("obj_" & st), box = r("bbox_" & st), kps = r("kps_" & st)
            For i = 0 To cls.Length - 1
                Dim score = Math.Sqrt(Math.Clamp(cls(i), 0, 1) * Math.Clamp(obj(i), 0, 1))
                If score < 0.7 Then Continue For
                Dim cx = i Mod cols, cy = i \ cols
                Dim bw = Math.Exp(box(i * 4 + 2)) * st, bh = Math.Exp(box(i * 4 + 3)) * st
                Dim f As New Face With {.Score = score, .W = bw / k, .H = bh / k, .Points = New Double(9) {}}
                f.X = x0 + ((cx + box(i * 4)) * st - bw / 2) / k
                f.Y = y0 + ((cy + box(i * 4 + 1)) * st - bh / 2) / k
                For j = 0 To 4
                    f.Points(j * 2) = x0 + (cx + kps(i * 10 + j * 2)) * st / k
                    f.Points(j * 2 + 1) = y0 + (cy + kps(i * 10 + j * 2 + 1)) * st / k
                Next
                found.Add(f)
            Next
        Next
    End Sub

    Public Function Best(all As List(Of Face)) As List(Of Face)
        Dim keep As New List(Of Face)
        For Each f In all.OrderByDescending(Function(q) q.Score)
            If keep.All(Function(g) Overlap(f, g) < 0.35) Then keep.Add(f)
        Next
        Return keep
    End Function

    Private Function Overlap(a As Face, b As Face) As Double
        Dim w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X), h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y)
        If w <= 0 OrElse h <= 0 Then Return 0
        ' against the smaller one: a cut-off face at the edge of a quarter is the same face
        Return w * h / Math.Min(a.W * a.H, b.W * b.H)
    End Function
End Module

''' <summary>Restores faces with CodeFormer and puts them back in place.</summary>
Public Module FaceRestorer
    Private Const N As Integer = 512
    Private ReadOnly Model As Double() = {192.98138, 239.94708, 318.90277, 240.1936, 256.63416, 314.01935, 201.26117, 371.41043, 313.08905, 371.15118}

    ''' <summary>The turn, size and shift that best move the five points of a face onto the model: u = a·x − b·y + c, v = b·x + a·y + d.</summary>
    Public Function Align(points As Double()) As (A As Double, B As Double, C As Double, D As Double)
        Dim mx = 0.0, my = 0.0, mu = 0.0, mv = 0.0
        For i = 0 To 4
            mx += points(i * 2) / 5 : my += points(i * 2 + 1) / 5 : mu += Model(i * 2) / 5 : mv += Model(i * 2 + 1) / 5
        Next
        Dim p = 0.0, q = 0.0, s = 0.0
        For i = 0 To 4
            Dim x = points(i * 2) - mx, y = points(i * 2 + 1) - my, u = Model(i * 2) - mu, v = Model(i * 2 + 1) - mv
            p += x * u + y * v : q += x * v - y * u : s += x * x + y * y
        Next
        If s < 0.000001 Then Return (0, 0, 0, 0)
        Dim a = p / s, b = q / s
        Return (a, b, mu - a * mx + b * my, mv - b * mx - a * my)
    End Function

    ''' <summary>A copy of target with the restored faces. source is the photo before enlarging, target is scale times larger.</summary>
    Public Function Run(nets As Nets, source As Pic, target As Pic, scale As Integer, faces As List(Of Face), fidelity As Double, progress As Action(Of Double), ct As CancellationToken) As Pic
        Dim res = target.Clone()
        For n_ = 0 To faces.Count - 1
            ct.ThrowIfCancellationRequested()
            One(nets, source, res, scale, faces(n_), fidelity)
            progress?.Invoke((n_ + 1) / CDbl(faces.Count))
        Next
        Return res
    End Function

    ''' <summary>Too small faces would be invented, not restored; very large ones are already sharper than the network's 512 pixels.</summary>
    Public Function Usable(f As Face) As Boolean
        Dim m = Align(f.Points)
        Dim k = Math.Sqrt(m.A * m.A + m.B * m.B)
        Return k > 0.35 AndAlso k < 16
    End Function

    Private Sub One(nets As Nets, source As Pic, res As Pic, scale As Integer, f As Face, fidelity As Double)
        Dim m = Align(f.Points)
        Dim k2 = m.A * m.A + m.B * m.B, k = Math.Sqrt(k2)
        Dim lev = Math.Max(0, CInt(Math.Floor(Math.Log2(1 / k))))
        Dim src = source.Level(lev)
        Dim lx = source.W / CDbl(src.W), ly = source.H / CDbl(src.H)
        Dim t As New DenseTensor(Of Single)({1, 3, N, N})
        Dim s = t.Buffer.Span
        Dim b0 = 0.0F, g0 = 0.0F, r0 = 0.0F
        Dim n1 = 0.0, sIn = 0.0, qIn = 0.0
        For v = 0 To N - 1
            For u = 0 To N - 1
                Dim x = (m.A * (u - m.C) + m.B * (v - m.D)) / k2, y = (-m.B * (u - m.C) + m.A * (v - m.D)) / k2
                src.Sample((x + 0.5) / lx - 0.5, (y + 0.5) / ly - 0.5, b0, g0, r0)
                Dim q = v * N + u
                s(q) = r0 / 127.5F - 1 : s(N * N + q) = g0 / 127.5F - 1 : s(2 * N * N + q) = b0 / 127.5F - 1
                If Central(u, v) Then
                    Dim l = Pic.Luma(b0, g0, r0)
                    n1 += 1 : sIn += l : qIn += l * l
                End If
            Next
        Next
        Dim o = nets.RunFace(t, fidelity)
        For i = 0 To o.Length - 1 : o(i) = (Math.Clamp(o(i), -1.0F, 1.0F) + 1) * 127.5F : Next
        Dim sOut = 0.0, qOut = 0.0
        For v = 0 To N - 1
            For u = 0 To N - 1
                Dim q = v * N + u
                Dim l = Pic.Luma(o(2 * N * N + q), o(N * N + q), o(q))
                If Central(u, v) Then sOut += l : qOut += l * l
            Next
        Next
        ' same brightness and contrast as the photo has there
        Dim meanIn = sIn / n1, meanOut = sOut / n1
        Dim gain = CSng(Math.Clamp(Math.Sqrt(Math.Max(1, qIn / n1 - meanIn * meanIn) / Math.Max(1, qOut / n1 - meanOut * meanOut)), 0.6, 1.4))
        Dim shift = CSng(meanIn - meanOut * gain)
        ' where the 512 x 512 window lies in the photo
        Dim xs As New List(Of Double), ys As New List(Of Double)
        For Each c In {(0, 0), (N, 0), (0, N), (N, N)}
            xs.Add((m.A * (c.Item1 - m.C) + m.B * (c.Item2 - m.D)) / k2) : ys.Add((-m.B * (c.Item1 - m.C) + m.A * (c.Item2 - m.D)) / k2)
        Next
        Dim x0 = Math.Max(0, CInt(Math.Floor(xs.Min() * scale))), x1 = Math.Min(res.W - 1, CInt(Math.Ceiling(xs.Max() * scale)))
        Dim y0 = Math.Max(0, CInt(Math.Floor(ys.Min() * scale))), y1 = Math.Min(res.H - 1, CInt(Math.Ceiling(ys.Max() * scale)))
        If x1 < x0 OrElse y1 < y0 Then Return
        ' a face larger than 512 pixels in the photo has more detail than the result, so it gets less of it
        Dim most = CSng(Math.Clamp(k * 1.6, 0.25, 1))
        Parallel.For(y0, y1 + 1, Sub(y)
                                     For x = x0 To x1
                                         Dim px = (x + 0.5) / scale - 0.5, py = (y + 0.5) / scale - 0.5
                                         Dim u = m.A * px - m.B * py + m.C, v = m.B * px + m.A * py + m.D
                                         Dim w = Weight(u, v) * most
                                         If w <= 0 Then Continue For
                                         Dim u0 = Math.Clamp(CInt(Math.Floor(u)), 0, N - 2), v0 = Math.Clamp(CInt(Math.Floor(v)), 0, N - 2)
                                         Dim tu = CSng(u - u0), tv = CSng(v - v0), q = v0 * N + u0
                                         Dim i = (y * res.W + x) * 3
                                         For c = 0 To 2
                                             Dim pl = (2 - c) * N * N + q
                                             Dim nv = ((o(pl) * (1 - tu) + o(pl + 1) * tu) * (1 - tv) + (o(pl + N) * (1 - tu) + o(pl + N + 1) * tu) * tv) * gain + shift
                                             res.D(i + c) = Pic.ToByte(res.D(i + c) + (nv - res.D(i + c)) * w)
                                         Next
                                     Next
                                 End Sub)
        res.Changed()
    End Sub

    Private Function Central(u As Integer, v As Integer) As Boolean
        Dim x = (u - 256) / 130.0, y = (v - 290) / 165.0
        Return x * x + y * y < 1
    End Function

    ''' <summary>1 on the face, falling to 0 before the edge of the window.</summary>
    Public Function Weight(u As Double, v As Double) As Single
        Dim x = (u - 256) / 225.0, y = (v - 268) / 235.0
        Dim d = Math.Sqrt(x * x + y * y)
        If d >= 1 Then Return 0
        If d <= 0.7 Then Return 1
        Dim t = (1 - d) / 0.3
        Return CSng(t * t * (3 - 2 * t))
    End Function
End Module

