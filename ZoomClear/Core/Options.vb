''' <summary>What the user chooses for one spot.</summary>
Public Class CleanOptions
    ''' <summary>2, 4 or 8 times larger.</summary>
    Public Property Scale As Integer = 4
    ''' <summary>False = gentle: a third of the photo as it is stays in the picture.</summary>
    Public Property Strong As Boolean = True
    ''' <summary>"auto": the model follows the memory of the graphics card. Or the Id of a DrawModel.</summary>
    Public Property Draw As String = "auto"
    ''' <summary>The file of a LoRA of LocalMind or PastTint, or empty for none.</summary>
    Public Property Lora As String = ""

    Public Sub Fix()
        If Not {2, 4, 8}.Contains(Scale) Then Scale = 4
        If Not DrawModel.All.Any(Function(m) m.Id = Draw) Then Draw = "auto"
        If Lora Is Nothing Then Lora = ""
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
    Public Const SmallestToRedraw As Integer = 48
    Public Const MostOutput As Long = 40000000

    Public Function RedrawAllowed(s As Spot) As Boolean
        Return Math.Min(s.W, s.H) >= SmallestToRedraw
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

''' <summary>A model that can redraw a spot, with everything it needs. SeedVR2 enlarges after each of them.</summary>
Public Class DrawModel
    Public Property Id As String
    Public Property Title As String
    Public Property Steps As Integer
    ''' <summary>0 = the engine's own value.</summary>
    Public Property FlowShift As Integer
    ''' <summary>The most pixels it draws well.</summary>
    Public Property MostPixels As Double
    ''' <summary>RAM in GB that a PC should have: what the card can't hold waits there.</summary>
    Public Property RamGb As Integer
    Public Property Net As String
    Public Property Lora As String
    Public Property Vae As String
    Public Property Llm As String
    Public Property Vision As String

    Public ReadOnly Property Files As String()
        Get
            Return {Net, Lora, Vae, Llm, Vision}
        End Get
    End Property

    ''' <summary>The same settings as LocalMind: Lightning LoRA, cfg 1.</summary>
    Public Shared ReadOnly All As DrawModel() = {
        New DrawModel With {.Id = "2511", .Title = "Qwen-Image Edit 2511", .Steps = 8, .FlowShift = 3, .MostPixels = 1050000, .RamGb = 30,
            .Net = "edit", .Lora = "editlightning", .Vae = "editvae", .Llm = "editllm", .Vision = "editvision"},
        New DrawModel With {.Id = "2.1", .Title = "Qwen-Image 2.1", .Steps = 4, .MostPixels = 2100000, .RamGb = 16,
            .Net = "qwen", .Lora = "lightning", .Vae = "qwenvae", .Llm = "qwenllm", .Vision = "qwenvision"}}

    ''' <summary>The chosen model. By itself: Qwen-Image Edit 2511 on cards with 16 GB (they report 15.6 to 16.0) or more, as LocalMind does; Qwen-Image 2.1 on smaller ones.</summary>
    Public Shared Function Choose(draw As String, vramGb As Double) As DrawModel
        Return If(All.FirstOrDefault(Function(m) m.Id = draw), All.First(Function(m) m.Id = If(vramGb >= 15, "2511", "2.1")))
    End Function

    Public Shared Function Choose(draw As String, gpu As GpuInfo) As DrawModel
        Return Choose(draw, If(gpu Is Nothing, 0, gpu.VramGb))
    End Function
End Class
