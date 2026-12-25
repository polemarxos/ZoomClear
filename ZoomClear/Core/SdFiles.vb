''' <summary>The builds of stable-diffusion.cpp for NVIDIA cards, other cards and PCs without one. All of the same version.</summary>
Public Module SdFiles
    Private Const Base As String = "https://github.com/leejet/stable-diffusion.cpp/releases/download/master-1307-0a45f1e/"

    Public ReadOnly Packages As Asset() = {
        New Asset With {.Id = "sd-cuda", .Title = "stable-diffusion.cpp (NVIDIA)", .Folder = "sd-cuda", .Size = 450331959, .UnpackAll = True,
            .Url = Base & "sd-master-0a45f1e-bin-win-cuda12-x64.zip", .Sha256 = "b5af0f0f6ef5e758646ff217bada1ac2a922890c9ffab1871120efcd1a9f51c7"},
        New Asset With {.Id = "sd-cudart", .Title = "CUDA 12", .Folder = "sd-cuda", .Size = 563452046, .UnpackAll = True,
            .Url = Base & "cudart-sd-bin-win-cu12-x64.zip", .Sha256 = "fe20366827d357c00797eebb58244dddab7fd9a348d70090c3871004c320f38d"},
        New Asset With {.Id = "sd-vulkan", .Title = "stable-diffusion.cpp (Vulkan)", .Folder = "sd-vulkan", .Size = 32977078, .UnpackAll = True,
            .Url = Base & "sd-master-0a45f1e-bin-win-vulkan-x64.zip", .Sha256 = "c5243240d92027d2b59e835e8e863d83bfad5494b2ba551707189767ef56b8f8"},
        New Asset With {.Id = "sd-cpu", .Title = "stable-diffusion.cpp", .Folder = "sd-cpu", .Size = 20744200, .UnpackAll = True,
            .Url = Base & "sd-master-0a45f1e-bin-win-cpu-x64.zip", .Sha256 = "c607a9bff99c0c654561e666a26d95d266e559fca16b997b6eae28b244c137d8"}}
End Module

''' <summary>Which models suit the memory of the graphics card. The app decides this alone.</summary>
Public Class ModelPlan
    ''' <summary>For "clean"; empty when the PC can't run it in a sensible time.</summary>
    Public Property Seed As String = ""
    ''' <summary>For "max"; empty when the PC can't run it in a sensible time.</summary>
    Public Property Draw As String = ""

    Public Shared Function ForCard(gpu As GpuInfo) As ModelPlan
        Return ForVram(If(gpu Is Nothing, 0, gpu.VramGb))
    End Function

    ''' <summary>Only for the self-test: a PC without a card tries the models of small cards.</summary>
    Friend Shared Property Forced As ModelPlan

    Public Shared Function ForVram(gb As Double) As ModelPlan
        If Forced IsNot Nothing Then Return Forced
        ' cards report a little less than their name says: 16 GB is 15.6 to 16.0
        If gb >= 14.5 Then Return New ModelPlan With {.Seed = "seed7b", .Draw = "noct"}      ' 16 GB and more: always this set
        If gb >= 11.0 Then Return New ModelPlan With {.Seed = "seed7b", .Draw = "noct"}      ' 12 GB: the same, in smaller parts
        If gb >= 7.3 Then Return New ModelPlan With {.Seed = "seed3b", .Draw = "noct"}       ' 8 GB
        If gb >= 5.3 Then Return New ModelPlan With {.Seed = "seed3b", .Draw = "qwenq4"}     ' 6 GB
        If gb >= 3.5 Then Return New ModelPlan With {.Seed = "seed3b"}                       ' 4 GB
        Return New ModelPlan
    End Function

    Public Function Allows(quality As String) As Boolean
        Return quality = "fast" OrElse (quality = "clean" AndAlso Seed <> "") OrElse (quality = "max" AndAlso Draw <> "") OrElse (quality = "perfect" AndAlso Draw <> "" AndAlso Seed <> "")
    End Function

    ''' <summary>Everything the app can use on this PC.</summary>
    Public Shared Function Everything(gpu As GpuInfo) As String()
        Dim p = ForCard(gpu)
        Return CleanOptions.Qualities.Where(Function(q) p.Allows(q)).SelectMany(Function(q) Cleaner.Needs(New CleanOptions With {.Quality = q, .Faces = True}, gpu)).Distinct().ToArray()
    End Function
End Class
