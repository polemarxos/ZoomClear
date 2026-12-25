Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>A few choices side by side.</summary>
Public Class Segments
    Inherits Control

    Private ReadOnly _items As New List(Of (Key As String, Name As String))
    Private _value As String = "", _over As Integer = -1
    Public Event Changed As EventHandler

    Public Sub New(ParamArray items As (String, String)())
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        For Each i In items : _items.Add((i.Item1, i.Item2)) : Next
        Height = Dip(38)
        Cursor = Cursors.Hand
    End Sub

    Public Property Value As String
        Get
            Return _value
        End Get
        Set(v As String)
            If _value = v Then Return
            _value = v
            Invalidate()
        End Set
    End Property

    Private Function Cell(i As Integer) As Rectangle
        Dim w = (Width - Dip(6)) / CDbl(_items.Count)
        Return New Rectangle(Dip(3) + CInt(w * i), Dip(3), CInt(w), Height - Dip(6))
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Parent.BackColor)
        Theme.Fill(g, New Rectangle(0, 0, Width - 1, Height - 1), Dip(9), If(Theme.Dark, Theme.Back, Theme.Raised))
        For i = 0 To _items.Count - 1
            Dim on_ = _items(i).Key = _value
            If on_ Then Theme.Fill(g, Cell(i), Dip(7), If(Theme.Dark, Theme.Hover, Theme.Panel))
            Theme.Text(g, _items(i).Name, Theme.F(9.5F, on_), Cell(i), If(Not Enabled, Theme.Mix(Theme.Dim_, Theme.Back, 0.5), If(on_ OrElse i = _over, Theme.Ink, Theme.Dim_)), CenterText)
        Next
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Dim o = Enumerable.Range(0, _items.Count).FirstOrDefault(Function(i) Cell(i).Contains(e.Location), -1)
        If o <> _over Then _over = o : Invalidate()
        MyBase.OnMouseMove(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _over = -1 : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        If _over >= 0 AndAlso _items(_over).Key <> _value Then Value = _items(_over).Key : RaiseEvent Changed(Me, EventArgs.Empty)
        MyBase.OnMouseClick(e)
    End Sub
    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e) : Invalidate()
    End Sub
End Class

''' <summary>Choices below each other, each with a line that explains it; some can be locked.</summary>
Public Class Cards
    Inherits Control

    Public Class Item
        Public Property Key As String
        Public Property Name As String
        Public Property About As String
        Public Property Locked As Boolean
    End Class

    Private ReadOnly _items As Item()
    Private _value As String = "", _over As Integer = -1
    Public Event Changed As EventHandler
    Private _row As Integer = Dip(58)
    Private _compact As Boolean

    ''' <summary>In a low window the explanations are left out.</summary>
    Public Property Compact As Boolean
        Get
            Return _compact
        End Get
        Set(v As Boolean)
            If _compact = v Then Return
            _compact = v
            _row = Dip(If(v, 38, 58))
            Height = _items.Length * (_row + Dip(6)) - Dip(6)
            Invalidate()
        End Set
    End Property

    Public Sub New(ParamArray items As Item())
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        _items = items
        Height = items.Length * (_row + Dip(6)) - Dip(6)
    End Sub

    Public Property Value As String
        Get
            Return _value
        End Get
        Set(v As String)
            _value = v
            Invalidate()
        End Set
    End Property

    Private Function Cell(i As Integer) As Rectangle
        Return New Rectangle(0, i * (_row + Dip(6)), Width - 1, _row)
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Parent.BackColor)
        For i = 0 To _items.Length - 1
            Dim it = _items(i), r = Cell(i), on_ = it.Key = _value
            Theme.Fill(g, r, Dip(9), If(on_, Theme.AccentSoft, If(i = _over AndAlso Not it.Locked, Theme.Hover, Theme.Raised)))
            If on_ Then Theme.Border(g, r, Dip(9), Theme.Accent)
            Dim ink = If(it.Locked OrElse Not Enabled, Theme.Mix(Theme.Dim_, Theme.Panel, 0.35), Theme.Ink)
            Theme.Text(g, it.Name, Theme.F(10, True), New Rectangle(r.X + Dip(14), r.Y + Dip(8), r.Width - Dip(44), Dip(22)), ink, LeftText)
            If Not _compact Then Theme.Text(g, it.About, Theme.F(8.5F), New Rectangle(r.X + Dip(14), r.Y + Dip(31), r.Width - Dip(24), Dip(18)), If(it.Locked, ink, Theme.Dim_), LeftText)
            If it.Locked Then Icons.Draw(g, "lock", New Rectangle(r.Right - Dip(30), r.Y + Dip(11), Dip(16), Dip(16)), ink)
        Next
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Dim o = Enumerable.Range(0, _items.Length).FirstOrDefault(Function(i) Cell(i).Contains(e.Location), -1)
        If o <> _over Then _over = o : Cursor = If(o >= 0 AndAlso Not _items(o).Locked, Cursors.Hand, Cursors.Default) : Invalidate()
        MyBase.OnMouseMove(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _over = -1 : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        If _over >= 0 AndAlso Not _items(_over).Locked AndAlso _items(_over).Key <> _value Then Value = _items(_over).Key : RaiseEvent Changed(Me, EventArgs.Empty)
        MyBase.OnMouseClick(e)
    End Sub
End Class

''' <summary>A switch with its text on the left.</summary>
Public Class Switch
    Inherits Control

    Private _on As Boolean
    Public Event Changed As EventHandler

    Public Sub New(text As String)
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        Me.Text = text
        Height = Dip(30)
        Cursor = Cursors.Hand
    End Sub

    Public Property IsOn As Boolean
        Get
            Return _on
        End Get
        Set(v As Boolean)
            _on = v
            Invalidate()
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Parent.BackColor)
        Dim w = Dip(40), h = Dip(22), r As New Rectangle(Width - w - 1, (Height - h) \ 2, w, h)
        Theme.Text(g, Text, Theme.F(9.5F, True), New Rectangle(0, 0, r.X - Dip(8), Height), If(Enabled, Theme.Ink, Theme.Dim_), LeftText)
        Theme.Fill(g, r, h \ 2, If(_on, Theme.Accent, Theme.Hover))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim d = h - Dip(6)
        Using b As New SolidBrush(If(_on OrElse Theme.Dark, Color.White, Theme.Dim_))
            g.FillEllipse(b, If(_on, r.Right - d - Dip(3), r.X + Dip(3)), r.Y + Dip(3), d, d)
        End Using
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        IsOn = Not _on
        RaiseEvent Changed(Me, EventArgs.Empty)
        MyBase.OnMouseClick(e)
    End Sub
    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        OnMouseClick(e)
    End Sub
End Class
