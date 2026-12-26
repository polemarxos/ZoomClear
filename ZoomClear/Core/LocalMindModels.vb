Imports System.IO
Imports System.Text.Json
Imports System.Text.RegularExpressions

''' <summary>Finds files that LocalMind and PastTint have already downloaded, so that they are not downloaded twice.</summary>
Public Module LocalMindModels
    Private ReadOnly _gate As New Object
    Private ReadOnly Names As String() = {"LocalMind", "PastTint"}
    Private _index As Dictionary(Of Long, List(Of String))
    Private _folder As String = ""
    Private _places As New List(Of String), _apps As New List(Of String)
    Private ReadOnly _once As New Object
    Private _searched As Boolean

    ''' <summary>True: the disks are searched the first time that a model or a LoRA is asked for, never at the start of the app.</summary>
    Public Property SearchWhenNeeded As Boolean

    ''' <summary>Call it before taking _gate: Search takes that lock too.</summary>
    Private Sub EnsureSearched()
        If _searched OrElse Not SearchWhenNeeded Then Return
        SyncLock _once
            If Not _searched Then Search()
        End SyncLock
    End Sub

    ''' <summary>The folder the user chose; empty when ZoomClear looks by itself.</summary>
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

    ''' <summary>The folders with models that are searched.</summary>
    Public Function Roots() As List(Of String)
        EnsureSearched()
        SyncLock _gate
            Dim all As New List(Of String)
            If _folder <> "" Then all.AddRange(RootsOf(_folder))
            For Each p In _places : all.AddRange(RootsOf(p)) : Next
            ' a folder inside another one would be searched twice
            Dim clean = all.Select(Function(r) Path.GetFullPath(r).TrimEnd("\"c, "/"c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            Return clean.Where(Function(r) Not clean.Any(Function(o) o.Length < r.Length AndAlso r.StartsWith(o & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))).ToList()
        End SyncLock
    End Function

    ''' <summary>LocalMind's folders with engines: "Engine" next to its exe, or in the user profile when that folder is read-only.</summary>
    Public Function EngineRoots() As List(Of String)
        EnsureSearched()
        Dim l As New List(Of String)
        SyncLock _gate
            For Each p In {_folder}.Concat(_apps).Where(Function(x) x <> "")
                l.Add(Path.Combine(p, "Engine"))
                ' the chosen folder may be the one with the models, next to the engines
                Dim up = Path.GetDirectoryName(p.TrimEnd("\"c, "/"c))
                If p = _folder AndAlso up IsNot Nothing Then l.Add(Path.Combine(up, "Engine"))
            Next
        End SyncLock
        Return l.Where(Function(d) Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>"PastTint" or "LocalMind": where a file outside ZoomClear's own folder comes from.</summary>
    Public Function OwnerOf(file As String) As String
        For Each place In ToolFolders()
            If file.StartsWith(place & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) Then Return "PastTint"
        Next
        Return "LocalMind"
    End Function

    ''' <summary>The "tools" folders of PastTint: models, and the same builds of the AI engine as ZoomClear's.</summary>
    Public Function ToolFolders() As List(Of String)
        EnsureSearched()
        SyncLock _gate
            Return {_folder}.Concat(_apps).Where(Function(p) p <> "").Select(Function(p) Path.Combine(p, "tools")).Where(Function(d) Directory.Exists(d) AndAlso Not SameFolder(d, Paths.Tools)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        End SyncLock
    End Function

    Private Function SameFolder(a As String, b As String) As Boolean
        Return Path.GetFullPath(a).TrimEnd("\"c, "/"c).Equals(Path.GetFullPath(b).TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' The folders with models that belong to a folder: LocalMind keeps them in "Models" next to its exe, or anywhere else when
    ''' its settings say so; PastTint in "tools\models". A folder that holds the models itself is fine too.
    ''' </summary>
    Public Function RootsOf(dir As String) As List(Of String)
        Dim l As New List(Of String)
        Try
            If String.IsNullOrWhiteSpace(dir) OrElse Not Directory.Exists(dir) Then Return l
            For Each s In {Path.Combine(dir, "Data", "settings.json"), Path.Combine(dir, "settings.json")}
                Dim other = ModelsFolderIn(s)
                If other <> "" AndAlso Directory.Exists(other) Then l.Add(other)
            Next
            Dim tint = Path.Combine(dir, "tools", "models")
            If Directory.Exists(tint) AndAlso Not SameFolder(Path.Combine(dir, "tools"), Paths.Tools) Then l.Add(tint)
            If Directory.Exists(Path.Combine(dir, "Models")) Then
                l.Add(Path.Combine(dir, "Models"))
            ElseIf {"Images", "Loras"}.Any(Function(n) Directory.Exists(Path.Combine(dir, n))) OrElse
                   Directory.EnumerateFiles(dir).Any(Function(f) {".safetensors", ".gguf"}.Contains(Path.GetExtension(f).ToLowerInvariant())) Then
                l.Add(dir)
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            Log.Write("Could not look into " & dir & ": " & ex.Message)
        End Try
        Return l
    End Function

    Private Function ModelsFolderIn(settings As String) As String
        Try
            If Not File.Exists(settings) Then Return ""
            Using doc = JsonDocument.Parse(File.ReadAllText(settings), New JsonDocumentOptions With {.AllowTrailingCommas = True, .CommentHandling = JsonCommentHandling.Skip})
                Dim v As JsonElement
                If doc.RootElement.ValueKind = JsonValueKind.Object AndAlso doc.RootElement.TryGetProperty("ModelsFolder", v) AndAlso v.ValueKind = JsonValueKind.String Then Return If(v.GetString(), "").Trim()
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Return ""
    End Function

    ''' <summary>The same file by exact size and type: LocalMind uses its own names for some of them.</summary>
    Public Function Find(a As Asset) As String
        EnsureSearched()
        SyncLock _gate
            If _index Is Nothing Then
                _index = New Dictionary(Of Long, List(Of String))
                For Each r In Roots() : Scan(r, _index) : Next
            End If
            Dim hits As List(Of String) = Nothing
            If Not _index.TryGetValue(a.Size, hits) Then Return Nothing
            Dim ext = Path.GetExtension(a.FileName)
            Return hits.FirstOrDefault(Function(f) Path.GetExtension(f).Equals(ext, StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(f))
        End SyncLock
    End Function

    Private Sub Scan(root As String, d As Dictionary(Of Long, List(Of String)))
        Dim n = 0
        Try
            For Each f In New DirectoryInfo(root).EnumerateFiles("*", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True, .AttributesToSkip = 0})
                If f.Extension.Equals(".part", StringComparison.OrdinalIgnoreCase) OrElse f.Extension.Equals(".lmfix", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim size = OriginalSize(f)
                If size < 1L << 20 Then Continue For
                If Not d.ContainsKey(size) Then d(size) = New List(Of String)
                d(size).Add(f.FullName)
                n += 1
            Next
        Catch ex As Exception
            Log.Write("Could not look through " & root, ex)
        End Try
        Log.Write($"Looked for models in {root}: {n} files")
    End Sub

    ''' <summary>LocalMind completes some INT8 files after the download, which makes them longer, and notes the first size next to them.</summary>
    Private Function OriginalSize(f As FileInfo) As Long
        Dim size As Long, marker = f.FullName & ".lmfix"
        Try
            ' a link to a file has no size of its own
            If f.LinkTarget IsNot Nothing Then
                Dim t = TryCast(f.ResolveLinkTarget(True), FileInfo)
                If t IsNot Nothing Then f = t
            End If
            If File.Exists(marker) AndAlso Long.TryParse(File.ReadAllText(marker).Trim(), size) Then Return size
            Return f.Length
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return 0
        End Try
    End Function

    ''' <summary>Looks where LocalMind and PastTint can be: running copies, installer entries, folders in the user profile, and folders with their names.</summary>
    Public Sub Search()
        Dim l As New List(Of String)
        Try
            For Each p In Names.SelectMany(Function(n) Process.GetProcessesByName(n))
                Using p
                    l.Add(Path.GetDirectoryName(p.MainModule.FileName))
                End Using
            Next
        Catch ex As Exception
            Log.Write("Could not ask the running apps: " & ex.Message)
        End Try
        If OperatingSystem.IsWindows() Then
            For Each hive In {Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine}
                Try
                    Using k = hive.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall")
                        If k Is Nothing Then Continue For
                        For Each name In k.GetSubKeyNames()
                            Using s = k.OpenSubKey(name)
                                If Regex.IsMatch(If(TryCast(s?.GetValue("DisplayName"), String), ""), "^(LocalMind|PastTint)\b") Then l.Add(TryCast(s.GetValue("InstallLocation"), String))
                            End Using
                        Next
                    End Using
                Catch
                End Try
            Next
        End If
        l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LocalMind"))
        l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalMind"))
        ' portable copies: any folder with one of the names in its own, at most two levels down in the usual places
        Dim starts As New List(Of String) From {Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")}
        Dim up = Directory.GetParent(Paths.BaseDir)
        If up IsNot Nothing Then starts.Insert(0, up.FullName)
        Try
            starts.AddRange(DriveInfo.GetDrives().Where(Function(d) d.DriveType = DriveType.Fixed AndAlso d.IsReady).Select(Function(d) d.RootDirectory.FullName))
        Catch ex As IOException
        End Try
        Dim clock = Stopwatch.StartNew(), quiet As New EnumerationOptions With {.IgnoreInaccessible = True}
        For Each s In starts.Where(Function(x) x <> "" AndAlso Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase)
            Try
                For Each one In Directory.EnumerateDirectories(s, "*", quiet)
                    If Named(one) Then l.Add(one)
                    If clock.ElapsedMilliseconds > 4000 Then Exit For
                    If OperatingSystem.IsWindows() AndAlso Path.GetFileName(one).Equals("Windows", StringComparison.OrdinalIgnoreCase) Then Continue For
                    For Each n In Names : l.AddRange(Directory.EnumerateDirectories(one, "*" & n & "*", quiet)) : Next
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        Next
        SyncLock _gate
            _apps = l.Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.TrimEnd("\"c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            _places = _apps.Where(Function(p) RootsOf(p).Count > 0).ToList()
            _index = Nothing
        End SyncLock
        _searched = True
        Log.Write("LocalMind and PastTint: " & If(_places.Count = 0, "not found", String.Join(" | ", _places)))
    End Sub

    Private Function Named(dir As String) As Boolean
        Return Names.Any(Function(n) Path.GetFileName(dir).Contains(n, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The files of a list that come from another app and not from ZoomClear's own folder.</summary>
    Public Function Reused(ids As IEnumerable(Of String)) As List(Of Asset)
        Return ids.Select(Function(i) Asset.ById(i)).Where(Function(a) a.InLocalMind AndAlso Find(a) IsNot Nothing AndAlso a.Target() = Find(a)).ToList()
    End Function
End Module
