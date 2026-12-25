Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>
''' LocalMind's own copy of stable-diffusion.cpp, run from its folder. For RTX 50 cards it is the CUDA 13 build, which the project
''' itself does not publish. Used when it is not older than the version ZoomClear was tested with and it has not failed here.
''' </summary>
Public Class LocalMindEngine
    ''' <summary>The build machine runs ZoomClear's jobs with this version (LocalMind's newest CUDA 13 build in December 2026).</summary>
    Public Const OldestVersion As Integer = 1300

    Private Shared _told As String = ""

    Public Property Exe As String
    Public Property Flavor As String
    Public Property Tag As String

    Public ReadOnly Property Title As String
        Get
            Return If(Flavor = "cuda13", "CUDA 13", "CUDA 12")
        End Get
    End Property

    Private Shared ReadOnly Property BadFile As String
        Get
            Return Path.Combine(Paths.Tools, "localmind-engine-failed.txt")
        End Get
    End Property

    ''' <summary>"master-1307-0a45f1e", or LocalMind's own "engines-cuda13/sd-master-1310-…-bin-win-cuda13-x64.zip".</summary>
    Public Shared Function VersionOf(tag As String) As Integer
        Dim m = Regex.Match(If(tag, ""), "master-(\d{1,6})-")
        Return If(m.Success, Integer.Parse(m.Groups(1).Value), 0)
    End Function

    ''' <summary>The engine to use, CUDA 13 first; Nothing when LocalMind has none that fits.</summary>
    Public Shared Function Find() As LocalMindEngine
        Dim failed = ""
        Try
            If File.Exists(BadFile) Then failed = File.ReadAllText(BadFile)
        Catch ex As IOException
        End Try
        For Each kind In {"cuda13", "cuda12"}
            For Each root In LocalMindModels.EngineRoots()
                Try
                    Dim dir = Path.Combine(root, "sd", kind), note = Path.Combine(dir, "version.txt")
                    If Not File.Exists(note) Then Continue For
                    Dim tag = File.ReadAllText(note).Trim()
                    If VersionOf(tag) < OldestVersion Then
                        If _told <> tag Then Log.Write($"LocalMind's engine {kind} {tag} is older than {OldestVersion}: not used")
                        _told = tag
                        Continue For
                    End If
                    If failed.Split(vbLf).Contains(kind & " " & tag) Then Continue For
                    Dim exe = Directory.GetFiles(dir, If(OperatingSystem.IsWindows(), "sd-cli.exe", "sd-cli"), SearchOption.AllDirectories).FirstOrDefault()
                    ' without the CUDA files next to it, it would quietly work on the processor
                    If exe Is Nothing OrElse Directory.GetFiles(Path.GetDirectoryName(exe), "cudart64_*.dll").Length = 0 Then Continue For
                    Return New LocalMindEngine With {.Exe = exe, .Flavor = kind, .Tag = tag}
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                End Try
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>Not used again until LocalMind has another version.</summary>
    Public Sub MarkFailed()
        Log.Write($"LocalMind's engine {Flavor} {Tag} failed; ZoomClear uses its own from now on")
        Try
            Directory.CreateDirectory(Paths.Tools)
            File.AppendAllText(BadFile, Flavor & " " & Tag & vbLf)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub
End Class
