''' <summary>What the user chooses for one spot.</summary>
Public Class CleanOptions
    Public Shared ReadOnly Qualities As String() = {"fast", "clean", "max", "perfect"}

    ''' <summary>The AI draws detail that the photo does not have.</summary>
    Public ReadOnly Property Draws As Boolean
        Get
            Return Quality = "max" OrElse Quality = "perfect"
        End Get
    End Property

    ''' <summary>2, 4 or 8 times larger.</summary>
    Public Property Scale As Integer = 4
    ''' <summary>fast = Nomos, clean = SeedVR2 as well, max = redrawn with Noct Q V4, perfect = redrawn closer and cleaned again at the final size.</summary>
    Public Property Quality As String = "fast"
    Public Property Strong As Boolean = True
    Public Property Faces As Boolean = True
    ''' <summary>How much of the restored face is used, 0 to 1.</summary>
    Public Property FaceAmount As Double = 0.8
    ''' <summary>How much of the redrawn picture is used in "max", 0 to 1.</summary>
    Public Property DetailAmount As Double = 0.8

    Public Sub Fix()
        If Not {2, 4, 8}.Contains(Scale) Then Scale = 4
        If Not CleanOptions.Qualities.Contains(Quality) Then Quality = "fast"
        FaceAmount = If(Double.IsFinite(FaceAmount), Math.Clamp(FaceAmount, 0, 1), 0.8)
        DetailAmount = If(Double.IsFinite(DetailAmount), Math.Clamp(DetailAmount, 0, 1), 0.8)
    End Sub

    Public Function Copy() As CleanOptions
        Return DirectCast(MemberwiseClone(), CleanOptions)
    End Function
End Class

''' <summary>The chosen spot, in pixels of the photo.</summary>
Public Structure Spot
    Public X As Integer, Y As Integer, W As Integer, H As Integer

    Public Sub New(x As Integer, y As Integer, w As Integer, h As Integer)
        Me.X = x : Me.Y = y : Me.W = w : Me.H = h
    End Sub

    Public Const Smallest As Integer = 8

    ''' <summary>Moved and cut so that it lies inside the photo.</summary>
    Public Function Inside(pw As Integer, ph As Integer) As Spot
        Dim x0 = Math.Clamp(Math.Min(X, X + W), 0, pw), x1 = Math.Clamp(Math.Max(X, X + W), 0, pw)
        Dim y0 = Math.Clamp(Math.Min(Y, Y + H), 0, ph), y1 = Math.Clamp(Math.Max(Y, Y + H), 0, ph)
        Return New Spot(x0, y0, x1 - x0, y1 - y0)
    End Function

    Public ReadOnly Property Usable As Boolean
        Get
            Return W >= Smallest AndAlso H >= Smallest
        End Get
    End Property

    ''' <summary>The spot with its surroundings: the networks need to see what is around it.</summary>
    Public Function Around(share As Double, least As Integer, pw As Integer, ph As Integer) As Spot
        Dim m = Math.Max(least, CInt(Math.Max(W, H) * share))
        Dim x0 = Math.Max(0, X - m), y0 = Math.Max(0, Y - m)
        Return New Spot(x0, y0, Math.Min(pw, X + W + m) - x0, Math.Min(ph, Y + H + m) - y0)
    End Function
End Structure

''' <summary>What can and can't be done with a spot of a certain size.</summary>
Public Module Limits
    ''' <summary>Under this many pixels the redrawing model would invent what it sees.</summary>
    Public Const SmallestForMax As Integer = 48
    Public Const MostOutput As Long = 40000000

    Public Function MaxAllowed(s As Spot) As Boolean
        Return Math.Min(s.W, s.H) >= SmallestForMax
    End Function

    ''' <summary>The largest scale up to the wanted one that keeps the result at a sensible size.</summary>
    Public Function BestScale(s As Spot, wanted As Integer) As Integer
        Dim k = wanted
        While k > 2 AndAlso CLng(s.W) * s.H * k * k > MostOutput : k \= 2 : End While
        Return k
    End Function

    Public Function TooLarge(s As Spot) As Boolean
        Return CLng(s.W) * s.H * 4 > MostOutput
    End Function
End Module
