Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>A picture ready for the screen at several sizes, so that a large photo moves smoothly.</summary>
Public Class ScreenPic
    Implements IDisposable
    Public ReadOnly Source As Pic
    Private ReadOnly _levels As New Dictionary(Of Integer, Bitmap)

    Public Sub New(p As Pic)
        Source = p
    End Sub

    Public Shared Function ToBitmap(p As Pic) As Bitmap
        Dim b As New Bitmap(p.W, p.H, PixelFormat.Format24bppRgb)
        Dim d = b.LockBits(New Rectangle(0, 0, p.W, p.H), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb)
        For y = 0 To p.H - 1 : Marshal.Copy(p.D, y * p.W * 3, IntPtr.Add(d.Scan0, y * d.Stride), p.W * 3) : Next
        b.UnlockBits(d)
        Return b
    End Function

    ''' <summary>Draws the picture with its corner at (x, y), enlarged by zoom; only the part inside clip.</summary>
    Public Sub Draw(g As Graphics, x As Double, y As Double, zoom As Double, clip As Rectangle)
        Dim n = 0
        While n < 8 AndAlso zoom * (1 << (n + 1)) <= 1.01 : n += 1 : End While
        Dim b As Bitmap = Nothing
        If Not _levels.TryGetValue(n, b) Then b = ToBitmap(Source.Level(n)) : _levels(n) = b
        Dim kx = Source.W * zoom / b.Width, ky = Source.H * zoom / b.Height
        ' only the visible part, in whole pixels, with one more on each side for the smoothing
        Dim x0 = Math.Max(0, CInt(Math.Floor((clip.Left - x) / kx)) - 1), x1 = Math.Min(b.Width, CInt(Math.Ceiling((clip.Right - x) / kx)) + 1)
        Dim y0 = Math.Max(0, CInt(Math.Floor((clip.Top - y) / ky)) - 1), y1 = Math.Min(b.Height, CInt(Math.Ceiling((clip.Bottom - y) / ky)) + 1)
        If x1 <= x0 OrElse y1 <= y0 Then Return
        Dim state = g.Save()
        g.SetClip(clip, CombineMode.Intersect)
        g.InterpolationMode = InterpolationMode.HighQualityBilinear
        g.PixelOffsetMode = PixelOffsetMode.Half
        g.CompositingMode = CompositingMode.SourceCopy
        Using a As New ImageAttributes
            a.SetWrapMode(WrapMode.TileFlipXY)
            Dim dst = {New PointF(CSng(x + x0 * kx), CSng(y + y0 * ky)), New PointF(CSng(x + x1 * kx), CSng(y + y0 * ky)), New PointF(CSng(x + x0 * kx), CSng(y + y1 * ky))}
            g.DrawImage(b, dst, New RectangleF(x0, y0, x1 - x0, y1 - y0), GraphicsUnit.Pixel, a)
        End Using
        g.Restore(state)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each b In _levels.Values : b.Dispose() : Next
        _levels.Clear()
    End Sub
End Class

''' <summary>Shows the photo with the frame, or the result with a before/after line.</summary>
Public Class Viewer
    Inherits Control

    Private Enum Grab
        None
        Pan
        NewFrame
        Move
        Size
        Split
    End Enum

    Private _photo As ScreenPic, _before As ScreenPic, _after As ScreenPic
    Private _zoom As Double = 1, _x As Double, _y As Double, _fitted As Boolean = True
    Private _split As Double = 0.5
    Private _spot As RectangleF
    Private _grab As Grab, _start As Point, _startX As Double, _startY As Double, _startSpot As RectangleF, _side As Integer
    Private _space As Boolean
    Public Property ScaleShown As Integer = 4
    Public Property Locked As Boolean
    Public Event SpotChanged As EventHandler
    Public Event ViewChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        TabStop = True
    End Sub

    Public ReadOnly Property ShowsResult As Boolean
        Get
            Return _after IsNot Nothing
        End Get
    End Property

    Private ReadOnly Property Current As ScreenPic
        Get
            Return If(_after, _photo)
        End Get
    End Property

    Public Sub ShowPhoto(p As Pic)
        If _photo Is Nothing OrElse _photo.Source IsNot p Then
            _photo?.Dispose()
            _photo = If(p Is Nothing, Nothing, New ScreenPic(p))
            _spot = RectangleF.Empty
        End If
        _before?.Dispose() : _after?.Dispose()
        _before = Nothing : _after = Nothing
        FitView()
    End Sub

    Public Sub ShowResult(before As Pic, after As Pic)
        _before?.Dispose() : _after?.Dispose()
        _before = New ScreenPic(before) : _after = New ScreenPic(after)
        _split = 0.5
        FitView()
    End Sub

    Public Property Spot As Spot
        Get
            If _photo Is Nothing OrElse _spot.Width < 1 OrElse _spot.Height < 1 Then Return New Spot
            Dim x0 = CInt(Math.Round(_spot.X)), y0 = CInt(Math.Round(_spot.Y))
            Return New Spot(x0, y0, CInt(Math.Round(_spot.Right)) - x0, CInt(Math.Round(_spot.Bottom)) - y0).Inside(_photo.Source.W, _photo.Source.H)
        End Get
        Set(v As Spot)
            _spot = New RectangleF(v.X, v.Y, v.W, v.H)
            Invalidate()
        End Set
    End Property

    Public ReadOnly Property ZoomPercent As Integer
        Get
            Return CInt(_zoom * 100)
        End Get
    End Property

    Private Function FitZoom() As Double
        Dim c = Current
        If c Is Nothing Then Return 1
        Return Math.Min(Math.Max(1, Width - Dip(32)) / CDbl(c.Source.W), Math.Max(1, Height - Dip(32)) / CDbl(c.Source.H))
    End Function

    Public Sub FitView()
        _fitted = True
        _zoom = FitZoom()
        Hold()
        Invalidate()
        RaiseEvent ViewChanged(Me, EventArgs.Empty)
    End Sub

    Public Sub ZoomTo(z As Double, at As Point)
        If Current Is Nothing Then Return
        Dim fit = FitZoom()
        z = Math.Clamp(z, Math.Min(fit, 1) * 0.5, Math.Max(32, fit * 4))
        _x = at.X - (at.X - _x) * z / _zoom
        _y = at.Y - (at.Y - _y) * z / _zoom
        _zoom = z
        _fitted = False
        Hold()
        Invalidate()
        RaiseEvent ViewChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Keeps the picture in reach: centred when it is smaller than the window.</summary>
    Private Sub Hold()
        Dim c = Current
        If c Is Nothing Then Return
        Dim w = c.Source.W * _zoom, h = c.Source.H * _zoom, edge = Dip(80)
        _x = If(w <= Width, (Width - w) / 2, Math.Clamp(_x, Width - w - edge, edge))
        _y = If(h <= Height, (Height - h) / 2, Math.Clamp(_y, Height - h - edge, edge))
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If _fitted Then FitView() Else Hold()
    End Sub

    Private Function OnScreen(r As RectangleF) As RectangleF
        Return New RectangleF(CSng(_x + r.X * _zoom), CSng(_y + r.Y * _zoom), CSng(r.Width * _zoom), CSng(r.Height * _zoom))
    End Function

    Private Function SplitX() As Integer
        Return CInt(Math.Clamp(_split, 0, 1) * Width)
    End Function

    ' ---------- drawing ----------

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(If(Theme.Dark, Color.FromArgb(11, 13, 18), Color.FromArgb(222, 226, 234)))
        If _after IsNot Nothing Then
            Dim sx = SplitX()
            _before.Draw(g, _x, _y, _zoom, New Rectangle(0, 0, sx, Height))
            _after.Draw(g, _x, _y, _zoom, New Rectangle(sx, 0, Width - sx, Height))
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using b As New SolidBrush(Color.White)
                g.FillRectangle(b, sx - Dip(1), 0, Dip(2), Height)
                Dim r = Dip(17), cy = Height \ 2
                g.FillEllipse(b, sx - r, cy - r, r * 2, r * 2)
                Using pen As New Pen(Color.FromArgb(27, 33, 48), Dip(2)) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
                    g.DrawLines(pen, {New Point(sx - Dip(5), cy - Dip(5)), New Point(sx - Dip(10), cy), New Point(sx - Dip(5), cy + Dip(5))})
                    g.DrawLines(pen, {New Point(sx + Dip(5), cy - Dip(5)), New Point(sx + Dip(10), cy), New Point(sx + Dip(5), cy + Dip(5))})
                End Using
            End Using
            Tag_(g, Lang.T("Πριν", "Before"), Dip(14), Dip(14), False)
            Tag_(g, Lang.T("Μετά", "After"), Width - Dip(14), Dip(14), True)
            Return
        End If
        If _photo Is Nothing Then Return
        _photo.Draw(g, _x, _y, _zoom, ClientRectangle)
        If _spot.Width >= 1 AndAlso _spot.Height >= 1 Then
            Dim r = OnScreen(_spot)
            Using path_ As New GraphicsPath, b As New SolidBrush(Color.FromArgb(140, 0, 0, 0))
                path_.AddRectangle(ClientRectangle)
                path_.AddRectangle(r)
                g.FillPath(b, path_)
            End Using
            Using pen As New Pen(Color.White, Dip(2))
                g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height)
            End Using
            g.SmoothingMode = SmoothingMode.AntiAlias
            For i = 0 To 3
                Dim p = Corner(r, i), d = Dip(6)
                Using b As New SolidBrush(Theme.Accent), pen As New Pen(Color.White, Dip(2))
                    g.FillEllipse(b, p.X - d, p.Y - d, d * 2, d * 2)
                    g.DrawEllipse(pen, p.X - d, p.Y - d, d * 2, d * 2)
                End Using
            Next
            Dim s = Spot, k = Limits.BestScale(s, ScaleShown)
            Dim below = r.Bottom + Dip(12) + Dip(26) < Height
            Tag_(g, $"{s.W} × {s.H}  →  {s.W * k} × {s.H * k}", CInt(Math.Clamp(r.X, Dip(8), Math.Max(Dip(8), Width - Dip(200)))), If(below, CInt(r.Bottom) + Dip(12), Math.Max(Dip(8), CInt(r.Y) - Dip(38))), False)
        ElseIf Not Locked Then
            Dim t = Lang.T("Σύρε με το ποντίκι ένα πλαίσιο γύρω από το σημείο που θέλεις", "Drag a frame around the spot you want")
            Tag_(g, t, (Width - TextWidth(t, Theme.F(9.5F, True)) - Dip(24)) \ 2, Dip(14), False)
        End If
    End Sub

    Private Sub Tag_(g As Graphics, t As String, x As Integer, y As Integer, fromRight As Boolean)
        Dim w = TextWidth(t, Theme.F(9.5F, True)) + Dip(24)
        Dim r As New Rectangle(If(fromRight, x - w, x), y, w, Dip(28))
        Dim old = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using p = Theme.Round(r, Dip(8)), b As New SolidBrush(Color.FromArgb(27, 33, 48))
            g.FillPath(b, p)
        End Using
        g.SmoothingMode = old
        TextRenderer.DrawText(g, t, Theme.F(9.5F, True), r, Color.White, Color.FromArgb(27, 33, 48), CenterText)
    End Sub

    ' ---------- mouse ----------

    Private Shared Function Corner(r As RectangleF, i As Integer) As PointF
        Return New PointF(If(i Mod 2 = 0, r.Left, r.Right), If(i < 2, r.Top, r.Bottom))
    End Function

    ''' <summary>Which side or corner is under the mouse: 1 left, 2 right, 4 top, 8 bottom, added together.</summary>
    Private Function SideAt(p As Point) As Integer
        If _spot.Width < 1 Then Return 0
        Dim r = OnScreen(_spot), d = Dip(9)
        If p.X < r.Left - d OrElse p.X > r.Right + d OrElse p.Y < r.Top - d OrElse p.Y > r.Bottom + d Then Return 0
        Dim s = 0
        If Math.Abs(p.X - r.Left) <= d Then s += 1 Else If Math.Abs(p.X - r.Right) <= d Then s += 2
        If Math.Abs(p.Y - r.Top) <= d Then s += 4 Else If Math.Abs(p.Y - r.Bottom) <= d Then s += 8
        Return s
    End Function

    Private Sub ShowCursor_(p As Point)
        If Current Is Nothing Then Cursor = Cursors.Default : Return
        If _space Then Cursor = Cursors.Hand : Return
        If _after IsNot Nothing Then Cursor = If(Math.Abs(p.X - SplitX()) < Dip(20), Cursors.SizeWE, Cursors.Hand) : Return
        If Locked Then Cursor = Cursors.Default : Return
        Select Case SideAt(p)
            Case 1, 2 : Cursor = Cursors.SizeWE
            Case 4, 8 : Cursor = Cursors.SizeNS
            Case 5, 10 : Cursor = Cursors.SizeNWSE
            Case 6, 9 : Cursor = Cursors.SizeNESW
            Case Else : Cursor = If(OnScreen(_spot).Contains(p), Cursors.SizeAll, Cursors.Cross)
        End Select
    End Sub

    Private Function ToPhoto(p As Point) As PointF
        Return New PointF(CSng(Math.Clamp((p.X - _x) / _zoom, 0, _photo.Source.W)), CSng(Math.Clamp((p.Y - _y) / _zoom, 0, _photo.Source.H)))
    End Function

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        Focus()
        If Current IsNot Nothing Then
            _start = e.Location : _startX = _x : _startY = _y : _startSpot = _spot
            If e.Button = MouseButtons.Middle OrElse e.Button = MouseButtons.Right OrElse (e.Button = MouseButtons.Left AndAlso _space) Then
                _grab = Grab.Pan
            ElseIf e.Button = MouseButtons.Left Then
                If _after IsNot Nothing Then
                    _grab = If(Math.Abs(e.X - SplitX()) < Dip(20), Grab.Split, Grab.Pan)
                ElseIf Not Locked Then
                    _side = SideAt(e.Location)
                    _grab = If(_side > 0, Grab.Size, If(OnScreen(_spot).Contains(e.Location), Grab.Move, Grab.NewFrame))
                End If
            End If
        End If
        MyBase.OnMouseDown(e)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Select Case _grab
            Case Grab.None
                ShowCursor_(e.Location)
            Case Grab.Pan
                _x = _startX + e.X - _start.X : _y = _startY + e.Y - _start.Y
                _fitted = False
                Hold()
            Case Grab.Split
                _split = e.X / CDbl(Math.Max(1, Width))
            Case Grab.NewFrame
                If Math.Abs(e.X - _start.X) + Math.Abs(e.Y - _start.Y) > Dip(6) Then
                    Dim a = ToPhoto(_start), b = ToPhoto(e.Location)
                    ' Shift draws a square
                    If ModifierKeys.HasFlag(Keys.Shift) Then
                        Dim m = Math.Min(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y))
                        b = New PointF(a.X + m * Math.Sign(b.X - a.X), a.Y + m * Math.Sign(b.Y - a.Y))
                    End If
                    _spot = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))
                End If
            Case Grab.Move
                _spot.X = CSng(Math.Clamp(_startSpot.X + (e.X - _start.X) / _zoom, 0, Math.Max(0, _photo.Source.W - _spot.Width)))
                _spot.Y = CSng(Math.Clamp(_startSpot.Y + (e.Y - _start.Y) / _zoom, 0, Math.Max(0, _photo.Source.H - _spot.Height)))
            Case Grab.Size
                Dim p = ToPhoto(e.Location), s = _startSpot
                Dim l = If((_side And 1) > 0, p.X, s.Left), r = If((_side And 2) > 0, p.X, s.Right), t = If((_side And 4) > 0, p.Y, s.Top), b = If((_side And 8) > 0, p.Y, s.Bottom)
                _spot = RectangleF.FromLTRB(Math.Min(l, r), Math.Min(t, b), Math.Max(l, r), Math.Max(t, b))
        End Select
        If _grab <> Grab.None Then
            Invalidate()
            If _grab <> Grab.Pan AndAlso _grab <> Grab.Split Then RaiseEvent SpotChanged(Me, EventArgs.Empty)
        End If
        MyBase.OnMouseMove(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        If _grab <> Grab.None Then
            Dim was = _grab
            _grab = Grab.None
            If was <> Grab.Pan AndAlso was <> Grab.Split Then
                If Not Spot.Usable Then _spot = If(was = Grab.NewFrame, RectangleF.Empty, _startSpot)
                RaiseEvent SpotChanged(Me, EventArgs.Empty)
            End If
            Invalidate()
        End If
        MyBase.OnMouseUp(e)
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        ZoomTo(_zoom * Math.Pow(1.2, e.Delta / 120.0), e.Location)
        MyBase.OnMouseWheel(e)
    End Sub

    Protected Overrides Function IsInputKey(k As Keys) As Boolean
        Return k = Keys.Space OrElse MyBase.IsInputKey(k)
    End Function
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.KeyCode = Keys.Space Then _space = True : Cursor = Cursors.Hand
        MyBase.OnKeyDown(e)
    End Sub
    Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
        If e.KeyCode = Keys.Space Then _space = False : ShowCursor_(PointToClient(MousePosition))
        MyBase.OnKeyUp(e)
    End Sub
    Protected Overrides Sub OnLostFocus(e As EventArgs)
        _space = False
        MyBase.OnLostFocus(e)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _photo?.Dispose() : _before?.Dispose() : _after?.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class
