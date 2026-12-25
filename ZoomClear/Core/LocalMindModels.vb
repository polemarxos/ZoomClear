Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>Finds model files that LocalMind has already downloaded, so that they are not downloaded twice.</summary>
Public Module LocalMindModels
    Private ReadOnly _gate As New Object
    Private _index As Dictionary(Of Long, List(Of String))
    Private _folder As String = ""

    ''' <summary>LocalMind's folder; empty when there is none.</summary>
    Public Property Folder As String
        Get
            Return _folder
        End Get
        Set(value As String)
            SyncLock _gate
                _folder = If(value, "")
                _index = Nothing
            End SyncLock
        End Set
    End Property

    Public Function IsLocalMind(dir As String) As Boolean
        Return Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(Path.Combine(dir, "Models"))
    End Function

    ''' <summary>The same file by exact size and type: LocalMind uses its own names for some of them.</summary>
    Public Function Find(a As Asset) As String
        SyncLock _gate
            If Not IsLocalMind(_folder) Then Return Nothing
            If _index Is Nothing Then _index = Scan(Path.Combine(_folder, "Models"))
            Dim hits As List(Of String) = Nothing
            If Not _index.TryGetValue(a.Size, hits) Then Return Nothing
            Dim ext = Path.GetExtension(a.FileName)
            Return hits.FirstOrDefault(Function(f) Path.GetExtension(f).Equals(ext, StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(f))
        End SyncLock
    End Function

    Private Function Scan(root As String) As Dictionary(Of Long, List(Of String))
        Dim d As New Dictionary(Of Long, List(Of String))
        Try
            For Each f In New DirectoryInfo(root).EnumerateFiles("*", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True})
                If f.Length < 1L << 20 Then Continue For
                If Not d.ContainsKey(f.Length) Then d(f.Length) = New List(Of String)
                d(f.Length).Add(f.FullName)
            Next
        Catch ex As Exception
            Log.Write("Could not look through " & root, ex)
        End Try
        Return d
    End Function

    ''' <summary>Looks where LocalMind usually is: a running copy, its installer entry, next to ZoomClear.</summary>
    Public Function Guess() As String
        Dim places As New List(Of String)
        Try
            For Each p In Process.GetProcessesByName("LocalMind")
                Using p
                    places.Add(Path.GetDirectoryName(p.MainModule.FileName))
                End Using
            Next
        Catch
        End Try
        If OperatingSystem.IsWindows() Then
            For Each hive In {Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine}
                Try
                    Using k = hive.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall")
                        If k Is Nothing Then Continue For
                        For Each name In k.GetSubKeyNames()
                            Using s = k.OpenSubKey(name)
                                If Regex.IsMatch(If(TryCast(s?.GetValue("DisplayName"), String), ""), "^LocalMind\b") Then places.Add(TryCast(s.GetValue("InstallLocation"), String))
                            End Using
                        Next
                    End Using
                Catch
                End Try
            Next
        End If
        places.Add(Path.Combine(Path.GetDirectoryName(Paths.BaseDir.TrimEnd("\"c, "/"c) & Path.DirectorySeparatorChar & ".."), "LocalMind"))
        Dim up = Directory.GetParent(Paths.BaseDir)
        If up IsNot Nothing Then places.Add(Path.Combine(up.FullName, "LocalMind"))
        Return If(places.FirstOrDefault(Function(p) IsLocalMind(p)), "").TrimEnd("\"c)
    End Function
End Module
