Imports System.Threading.Tasks

''' <summary>A picture in memory: 3 bytes per pixel, blue green red, without gaps between rows.</summary>
Public Class Pic
    Public ReadOnly W As Integer, H As Integer
    Public ReadOnly D As Byte()
    Private _smaller As Pic

    Public Sub New(w As Integer, h As Integer, Optional data As Byte() = Nothing)
        If w < 1 OrElse h < 1 Then Throw New ArgumentException("Empty picture")
        Me.W = w : Me.H = h
        D = If(data, New Byte(w * h * 3 - 1) {})
        If D.Length <> w * h * 3 Then Throw New ArgumentException("Wrong picture size")
    End Sub

    Public Function Clone() As Pic
        Return New Pic(W, H, DirectCast(D.Clone(), Byte()))
    End Function

    ''' <summary>Half the size each step; level 0 is the picture itself. Used to draw it small without flicker.</summary>
    Public Function Level(n As Integer) As Pic
        Dim p = Me
        For i = 1 To n
            If p.W < 2 OrElse p.H < 2 Then Exit For
            SyncLock p
                If p._smaller Is Nothing Then p._smaller = p.Half()
            End SyncLock
            p = p._smaller
        Next
        Return p
    End Function

    Public Sub Changed()
        _smaller = Nothing
    End Sub

    Private Function Half() As Pic
        Dim r As New Pic(Math.Max(1, W \ 2), Math.Max(1, H \ 2))
        Dim src = D, dst = r.D, sw = W, dw = r.W
        Parallel.For(0, r.H, Sub(y)
                                 Dim a = y * 2 * sw * 3, b = a + sw * 3, o = y * dw * 3
                                 For x = 0 To dw * 3 - 1 Step 3
                                     For c = 0 To 2
                                         dst(o + x + c) = CByte((CInt(src(a + x * 2 + c)) + src(a + x * 2 + 3 + c) + src(b + x * 2 + c) + src(b + x * 2 + 3 + c) + 2) >> 2)
                                     Next
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>Any size: averages when it gets smaller, interpolates when it gets larger.</summary>
    Public Function Resize(nw As Integer, nh As Integer) As Pic
        If nw = W AndAlso nh = H Then Return Clone()
        Dim ratio = Math.Min(W / CDbl(nw), H / CDbl(nh))
        Dim src = Level(If(ratio >= 2, CInt(Math.Floor(Math.Log2(ratio))), 0))
        Dim r As New Pic(nw, nh)
        Dim fx = src.W / CDbl(nw), fy = src.H / CDbl(nh)
        ' a box as large as one new pixel, sampled 2 x 2
        Dim many = Math.Max(fx, fy) > 1.05
        Parallel.For(0, nh, Sub(y)
                                Dim v0 = 0.0F, v1 = 0.0F, v2 = 0.0F
                                For x = 0 To nw - 1
                                    Dim s0 = 0.0F, s1 = 0.0F, s2 = 0.0F
                                    If many Then
                                        For j = 0 To 1
                                            For i = 0 To 1
                                                src.Sample((x + 0.25 + 0.5 * i) * fx - 0.5, (y + 0.25 + 0.5 * j) * fy - 0.5, v0, v1, v2)
                                                s0 += v0 : s1 += v1 : s2 += v2
                                            Next
                                        Next
                                        s0 *= 0.25F : s1 *= 0.25F : s2 *= 0.25F
                                    Else
                                        src.Sample((x + 0.5) * fx - 0.5, (y + 0.5) * fy - 0.5, s0, s1, s2)
                                    End If
                                    Dim o = (y * nw + x) * 3
                                    r.D(o) = ToByte(s0) : r.D(o + 1) = ToByte(s1) : r.D(o + 2) = ToByte(s2)
                                Next
                            End Sub)
        Return r
    End Function

    ''' <summary>Bilinear; pixel centres are at whole numbers, outside the picture the edge repeats.</summary>
    Public Sub Sample(x As Double, y As Double, ByRef b As Single, ByRef g As Single, ByRef r As Single)
        If x < 0 Then x = 0 Else If x > W - 1 Then x = W - 1
        If y < 0 Then y = 0 Else If y > H - 1 Then y = H - 1
        Dim x0 = CInt(Fix(x)), y0 = CInt(Fix(y))
        Dim tx = CSng(x - x0), ty = CSng(y - y0)
        Dim i = (y0 * W + x0) * 3
        Dim dx = If(x0 < W - 1, 3, 0), dy = If(y0 < H - 1, W * 3, 0)
        Dim a00 = (1 - tx) * (1 - ty), a10 = tx * (1 - ty), a01 = (1 - tx) * ty, a11 = tx * ty
        b = D(i) * a00 + D(i + dx) * a10 + D(i + dy) * a01 + D(i + dx + dy) * a11
        g = D(i + 1) * a00 + D(i + dx + 1) * a10 + D(i + dy + 1) * a01 + D(i + dx + dy + 1) * a11
        r = D(i + 2) * a00 + D(i + dx + 2) * a10 + D(i + dy + 2) * a01 + D(i + dx + dy + 2) * a11
    End Sub

    Public Shared Function ToByte(v As Single) As Byte
        If v <= 0 Then Return 0
        If v >= 255 Then Return 255
        Return CByte(Fix(v + 0.5F))
    End Function

    Public Shared Function Luma(b As Single, g As Single, r As Single) As Single
        Return 0.114F * b + 0.587F * g + 0.299F * r
    End Function

    Public Function Crop(x As Integer, y As Integer, cw As Integer, ch As Integer) As Pic
        Dim r As New Pic(cw, ch)
        For j = 0 To ch - 1
            Buffer.BlockCopy(D, ((y + j) * W + x) * 3, r.D, j * cw * 3, cw * 3)
        Next
        Return r
    End Function

End Class
