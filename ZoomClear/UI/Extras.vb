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
