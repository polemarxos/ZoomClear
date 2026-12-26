Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>A file the app needs, with its exact version and checksum.</summary>
Public Class Asset
    Public Property Id As String
    Public Property Title As String
    Public Property Url As String
    Public Property Sha256 As String
    Public Property Size As Long
    ''' <summary>Folder inside "tools".</summary>
    Public Property Folder As String
    ''' <summary>For archives: path inside the archive -> file name. Empty: the download itself is the file.</summary>
    Public Property Extract As Dictionary(Of String, String)
    Public Property FileName As String

    ''' <summary>LocalMind or PastTint may already have this file.</summary>
    Public Property InLocalMind As Boolean
    ''' <summary>A zip whose files all go into the folder.</summary>
    Public Property UnpackAll As Boolean

    Public Function Target() As String
        Dim own = Path.Combine(Paths.Tools, Folder, If(FileName, If(Extract Is Nothing, "", Extract.Values.First())))
        If InLocalMind AndAlso Not File.Exists(own) Then Return If(LocalMindModels.Find(Me), own)
        Return own
    End Function

    ''' <summary>ZoomClear's own tools folder has this model, whatever other apps have.</summary>
    Public Function HasOwn() As Boolean
        Dim f As New FileInfo(Path.Combine(Paths.Tools, Folder, FileName))
        Return f.Exists AndAlso f.Length = Size
    End Function

    ''' <summary>The real name of the file that will be used, and the app it belongs to.</summary>
    Public Function Source() As (File As String, Owner As String)
        If HasOwn() Then Return (FileName, "ZoomClear")
        Dim other = LocalMindModels.Find(Me)
        If other Is Nothing Then Return (FileName, "")
        Return (Path.GetFileName(other), LocalMindModels.OwnerOf(other))
    End Function

    Public Function IsInstalled() As Boolean
        Dim dir = Path.Combine(Paths.Tools, Folder)
        If Extract Is Nothing AndAlso Not UnpackAll Then
            Dim f As New FileInfo(Path.Combine(dir, FileName))
            If f.Exists AndAlso f.Length = Size Then Return True
            Return InLocalMind AndAlso LocalMindModels.Find(Me) IsNot Nothing
        End If
        Dim marker = Path.Combine(dir, Id & ".ok")
        If Not File.Exists(marker) OrElse File.ReadAllText(marker).Trim() <> Sha256 Then Return False
        Return UnpackAll OrElse Extract.Values.All(Function(v) File.Exists(Path.Combine(dir, v)))
    End Function

    Private Const Hf As String = "https://huggingface.co/"

    Public Shared ReadOnly All As Asset() = {
        New Asset With {.Id = "seed7b", .Title = "SeedVR2 7B Sharp", .Folder = "models", .FileName = "seedvr2_7b_sharp_int8_convrot.safetensors", .Size = 8334897976, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/diffusion_models/seedvr2_7b_sharp_int8_convrot.safetensors",
            .Sha256 = "db48be2f1cc7e36b01a2aa529810f5d9c6a971edd29be225cf1b0eb18d51c366"},
        New Asset With {.Id = "seed3b", .Title = "SeedVR2 3B", .Folder = "models", .FileName = "seedvr2_3b_int8_convrot.safetensors", .Size = 3458259704, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/diffusion_models/seedvr2_3b_int8_convrot.safetensors",
            .Sha256 = "c3dec8bcc5916843a8a858572970597462e1f2dc598d6dfd818f6cd40f53a157"},
        New Asset With {.Id = "seedvae", .Title = "SeedVR2 VAE", .Folder = "models", .FileName = "seedvr2_ema_vae_fp16.safetensors", .Size = 501324814, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/vae/seedvr2_ema_vae_fp16.safetensors",
            .Sha256 = "20678548f420d98d26f11442d3528f8b8c94e57ee046ef93dbb7633da8612ca1"},
        New Asset With {.Id = "qwen", .Title = "Qwen-Image 2.1", .Folder = "models", .FileName = "qwen_image_2.1_int8_convrot.safetensors", .Size = 7256783064, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/Qwen-Image-2.1/resolve/aacf31a6d48e707f352ecba714cee0680da3479b/diffusion_models/qwen_image_2.1_int8_convrot.safetensors",
            .Sha256 = "cb74113cb03faecd79611b01fd7fd642f0aa60d6f0b95086abee214d75eaa57d"},
        New Asset With {.Id = "qwenvae", .Title = "Qwen-Image 2.1 VAE", .Folder = "models", .FileName = "qwen_image_2.1_vae_bf16.safetensors", .Size = 675509688, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/Qwen-Image-2.1/resolve/aacf31a6d48e707f352ecba714cee0680da3479b/vae/qwen_image_2.1_vae_bf16.safetensors",
            .Sha256 = "bb21f7473051e1ac368515dd3f2e15cd44d7a11748ee8823e1ddca3e4876b7c9"},
        New Asset With {.Id = "qwenllm", .Title = "Qwen3-VL 8B", .Folder = "models", .FileName = "Qwen3VL-8B-Instruct-Q4_K_M.gguf", .Size = 5027784800, .InLocalMind = True,
            .Url = Hf & "Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/f982a07559d4a2f6c8744d840bf6fccab30eea96/Qwen3VL-8B-Instruct-Q4_K_M.gguf",
            .Sha256 = "67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2"},
        New Asset With {.Id = "qwenvision", .Title = "Qwen3-VL vision", .Folder = "models", .FileName = "mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf", .Size = 752289728, .InLocalMind = True,
            .Url = Hf & "Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/f982a07559d4a2f6c8744d840bf6fccab30eea96/mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf",
            .Sha256 = "c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd"},
        New Asset With {.Id = "lightning", .Title = "Qwen-Image 2.1 Lightning", .Folder = "models", .FileName = "qwen-image-2.1-lightning-4step.safetensors", .Size = 67144280, .InLocalMind = True,
            .Url = Hf & "lightx2v/Qwen-Image-2.1-Lightning/resolve/6b0a1176327c01522a44276c5da67331a025b6fc/pytorch_lora_weights.safetensors",
            .Sha256 = "53c69320d4163da51032f90275074028cb098556039c72b45f8dce9f0f9e34a3"},
        New Asset With {.Id = "edit", .Title = "Qwen-Image Edit 2511", .Folder = "models", .FileName = "qwen_image_edit_2511_int8_convrot.safetensors", .Size = 20555752311, .InLocalMind = True,
            .Url = Hf & "cardamonnl/Qwen-Image-Edit-2511-int8-convrot/resolve/576bf3dec2352ce855e52113cdf6cd1ba61d9202/qwen_image_edit_2511_int8_convrot.safetensors",
            .Sha256 = "d2d0fb46564616d7b1b7f8a2b420ca429ea9532c280d0628b569d1fd7bc98ac0"},
        New Asset With {.Id = "editlightning", .Title = "Qwen-Image Edit 2511 Lightning", .Folder = "models", .FileName = "Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors", .Size = 849608296, .InLocalMind = True,
            .Url = Hf & "lightx2v/Qwen-Image-Edit-2511-Lightning/resolve/107d238d68b8387e32843d0b4a2e24ceb0d3ad86/Qwen-Image-Edit-2511-Lightning-8steps-V1.0-bf16.safetensors",
            .Sha256 = "a9e81a58a78f260f67b337a6f615e8fa4cd3bc79847c77b7d61a581b789b1ba8"},
        New Asset With {.Id = "editvae", .Title = "Qwen-Image VAE", .Folder = "models", .FileName = "qwen_image_vae.safetensors", .Size = 253806246, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/Qwen-Image/resolve/1f12b17be14c89b026c51a91d67c32f84bb047bc/split_files/vae/qwen_image_vae.safetensors",
            .Sha256 = "a70580f0213e67967ee9c95f05bb400e8fb08307e017a924bf3441223e023d1f"},
        New Asset With {.Id = "editllm", .Title = "Qwen2.5-VL 7B", .Folder = "models", .FileName = "Qwen2.5-VL-7B-Instruct-Q4_K_M.gguf", .Size = 4683072384, .InLocalMind = True,
            .Url = Hf & "unsloth/Qwen2.5-VL-7B-Instruct-GGUF/resolve/68bb8bc4b7df5289c143aaec0ab477a7d4051aab/Qwen2.5-VL-7B-Instruct-Q4_K_M.gguf",
            .Sha256 = "d16776dcd9a28d42758c2958ed3a752aabf20a305252cd64ff2be72b4a78c503"},
        New Asset With {.Id = "editvision", .Title = "Qwen2.5-VL vision", .Folder = "models", .FileName = "mmproj-F16.gguf", .Size = 1354163040, .InLocalMind = True,
            .Url = Hf & "unsloth/Qwen2.5-VL-7B-Instruct-GGUF/resolve/68bb8bc4b7df5289c143aaec0ab477a7d4051aab/mmproj-F16.gguf",
            .Sha256 = "987dd0733033fb5dd9b124d1ca926ae865572e432384eee7618b2eec3e735e17"}
    }.Concat(SdFiles.Packages).ToArray()

    Public Shared Function ById(id As String) As Asset
        Return All.First(Function(a) a.Id = id)
    End Function

    ''' <summary>own: also what other apps have, but ZoomClear's own folder has not.</summary>
    Public Shared Function Missing(ids As IEnumerable(Of String), Optional own As Boolean = False) As List(Of Asset)
        Return ids.Select(Function(i) ById(i)).Where(Function(a) If(own AndAlso a.InLocalMind, Not a.HasOwn(), Not a.IsInstalled())).ToList()
    End Function
End Class

Public Class DownloadProgress
    Public Property Title As String
    Public Property Done As Long
    Public Property Total As Long
    Public Property BytesPerSecond As Double
    Public Property Checking As Boolean
End Class

Public Module Downloader
    Private ReadOnly Http As HttpClient = MakeClient()

    Private Function MakeClient() As HttpClient
        Dim c As New HttpClient(New SocketsHttpHandler With {.ConnectTimeout = TimeSpan.FromSeconds(30), .AutomaticDecompression = DecompressionMethods.None}) With {.Timeout = Timeout.InfiniteTimeSpan}
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ZoomClear/1.0")
        Return c
    End Function

    ''' <summary>Downloads, checks and unpacks every file that is missing.</summary>
    Public Async Function EnsureAsync(ids As IEnumerable(Of String), progress As Action(Of DownloadProgress), ct As CancellationToken, Optional own As Boolean = False) As Task
        For Each a In Asset.Missing(ids, own)
            Await FetchAsync(a, progress, ct).ConfigureAwait(False)
        Next
    End Function

    Private Async Function FetchAsync(a As Asset, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim dir = Path.Combine(Paths.Tools, a.Folder)
        Directory.CreateDirectory(dir)
        ' the checksum in the name means that a half download of another version is never continued
        Dim part = Path.Combine(dir, a.Id & "-" & a.Sha256.Substring(0, 8) & ".part")
        CheckSpace(dir, a, If(File.Exists(part), New FileInfo(part).Length, 0L))
        Log.Write("Downloading " & a.Id & " from " & a.Url)
        Dim attempt = 0
        Do
            attempt += 1
            Dim failure As Exception = Nothing
            Try
                Await DownloadAsync(a, part, progress, ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is OperationCanceledException
                failure = ex
            End Try
            If failure Is Nothing Then
                progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = 1, .Total = 1, .Checking = True})
                Dim actual = Await HashAsync(part, ct).ConfigureAwait(False)
                If actual = a.Sha256 Then Exit Do
                File.Delete(part)
                failure = New InvalidDataException(Lang.T("Το αρχείο που κατέβηκε δεν είναι σωστό: ", "The downloaded file is not correct: ") & a.Title)
            End If
            Log.Write($"Download of {a.Id}, attempt {attempt} failed", failure)
            If attempt >= 4 Then Throw New IOException(Lang.T("Δεν ολοκληρώθηκε η λήψη του ", "Could not download ") & a.Title & ". " & Lang.T("Έλεγξε τη σύνδεση και δοκίμασε ξανά: η λήψη θα συνεχίσει από εκεί που έμεινε.", "Check your connection and try again: the download continues where it stopped."), failure)
            Await Task.Delay(1500 * attempt, ct).ConfigureAwait(False)
        Loop
        Await Task.Run(Sub() Install(a, part, dir), ct).ConfigureAwait(False)
        Log.Write("Installed " & a.Id)
    End Function

    Private Sub CheckSpace(dir As String, a As Asset, already As Long)
        Dim free As Long
        Try
            free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace
        Catch
            Return
        End Try
        Dim need = Math.Max(a.Size, 60L << 20) * If(a.Extract Is Nothing AndAlso Not a.UnpackAll, 1, 3) - already + (100L << 20)
        If free < need Then Throw New IOException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(free)}.", $"Not enough disk space: {Fmt.Bytes(need)} needed, {Fmt.Bytes(free)} free."))
    End Sub

    Private Async Function DownloadAsync(a As Asset, part As String, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim have = If(File.Exists(part), New FileInfo(part).Length, 0L)
        If a.Size > 0 AndAlso have = a.Size Then Return
        Using req As New HttpRequestMessage(HttpMethod.Get, a.Url)
            If have > 0 Then req.Headers.Range = New RangeHeaderValue(have, Nothing)
            Using resp = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(False)
                If resp.StatusCode = HttpStatusCode.RequestedRangeNotSatisfiable Then Return ' already complete; the checksum decides
                resp.EnsureSuccessStatusCode()
                If resp.StatusCode <> HttpStatusCode.PartialContent Then have = 0
                Dim total = have + If(resp.Content.Headers.ContentLength, 0L)
                Dim clock = Stopwatch.StartNew()
                Dim lastShown = -1000L, got = 0L
                Using src = Await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(False),
                      dst As New FileStream(part, If(have > 0, FileMode.Append, FileMode.Create), FileAccess.Write, FileShare.None, 1 << 20)
                    Dim buf(131071) As Byte
                    Do
                        Dim n As Integer
                        ' a connection that goes quiet for 40 seconds counts as lost
                        Using quiet = CancellationTokenSource.CreateLinkedTokenSource(ct)
                            quiet.CancelAfter(TimeSpan.FromSeconds(40))
                            n = Await src.ReadAsync(buf.AsMemory(), quiet.Token).ConfigureAwait(False)
                        End Using
                        If n = 0 Then Exit Do
                        dst.Write(buf, 0, n)
                        got += n
                        If clock.ElapsedMilliseconds - lastShown > 200 Then
                            lastShown = clock.ElapsedMilliseconds
                            progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = have + got, .Total = total, .BytesPerSecond = got / Math.Max(0.2, clock.Elapsed.TotalSeconds)})
                        End If
                    Loop
                End Using
                If total > 0 AndAlso have + got < total Then Throw New IOException("The connection closed early.")
            End Using
        End Using
    End Function

    Private Async Function HashAsync(file As String, ct As CancellationToken) As Task(Of String)
        Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, True)
            Return Convert.ToHexString(Await SHA256.HashDataAsync(fs, ct).ConfigureAwait(False)).ToLowerInvariant()
        End Using
    End Function

    Private Sub Install(a As Asset, part As String, dir As String)
        If a.UnpackAll Then
            ZipFile.ExtractToDirectory(part, dir, True)
            File.WriteAllText(Path.Combine(dir, a.Id & ".ok"), a.Sha256)
            File.Delete(part)
            Return
        End If
        If a.Extract Is Nothing Then
            File.Move(part, Path.Combine(dir, a.FileName), True)
            Return
        End If
        Using z = ZipFile.OpenRead(part)
            For Each pair In a.Extract
                Dim star = pair.Key.IndexOf("*"c)
                Dim e = z.Entries.FirstOrDefault(Function(x) If(star < 0, x.FullName = pair.Key, x.FullName.StartsWith(pair.Key.Substring(0, star)) AndAlso x.FullName.EndsWith(pair.Key.Substring(star + 1))))
                If e Is Nothing Then Throw New InvalidDataException(pair.Key & " is missing from the download of " & a.Title)
                Dim target = Path.Combine(dir, pair.Value)
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                e.ExtractToFile(target, True)
            Next
        End Using
        File.WriteAllText(Path.Combine(dir, a.Id & ".ok"), a.Sha256)
        File.Delete(part)
    End Sub
End Module

''' <summary>Something in the tools folder that can be deleted: one model or one engine with all its files.</summary>
Public Class OldFile
    Public Property Title As String
    Public Property Files As List(Of String)
    Public Property Size As Long
    ''' <summary>True: this version never uses it. False: only another choice of model needs it.</summary>
    Public Property Retired As Boolean
End Class

''' <summary>Finds files that ZoomClear downloaded and no longer needs. Only in its own tools folder, never in those of other apps. Nothing is deleted before the user has seen the list.</summary>
Public Module Retired
    ''' <summary>File name or pattern in tools\models, and the name of the model.</summary>
    Private ReadOnly Models As (Pattern As String, Title As String)() = {
        ("NoctQ_V4_int8_convrot.safetensors", "Noct Q V4"), ("noct-*.part", "Noct Q V4"),
        ("qwen_image_2.1-Q4_0.gguf", "Qwen-Image 2.1 Q4"), ("qwenq4-*.part", "Qwen-Image 2.1 Q4"),
        ("codeformer.onnx", "CodeFormer"), ("codeformer-*.part", "CodeFormer"),
        ("4xNomos8kSC.safetensors", "4xNomos8kSC"), ("nomos-*.part", "4xNomos8kSC"),
        ("yunet.onnx", "YuNet"), ("yunet-*.part", "YuNet")}

    ''' <summary>The models that the choice of the user and this graphics card use. Does not search for other apps.</summary>
    Public Function Needed(gpu As GpuInfo, draw As String) As String()
        Return DrawModel.Choose(draw, gpu).Files.Concat({ModelPlan.ForCard(gpu).Seed, "seedvae"}).ToArray()
    End Function

    ''' <summary>needed: the files that the chosen model and this graphics card use.</summary>
    Public Function Find(needed As IEnumerable(Of String)) As List(Of OldFile)
        Dim l As New List(Of OldFile), dir = Path.Combine(Paths.Tools, "models"), onnx = Path.Combine(Paths.Tools, "onnxruntime")
        Try
            If Directory.Exists(dir) Then
                For Each g In Models.GroupBy(Function(m) m.Title)
                    Add(l, g.Key, g.SelectMany(Function(m) Directory.GetFiles(dir, m.Pattern)), True)
                Next
            End If
            If Directory.Exists(onnx) Then Add(l, "ONNX Runtime", Directory.GetFiles(onnx, "*", SearchOption.AllDirectories), True)
            Dim keep = needed.ToHashSet()
            For Each a In Asset.All.Where(Function(x) x.Folder = "models" AndAlso Not keep.Contains(x.Id))
                Add(l, a.Title, {Path.Combine(dir, a.FileName)}.Where(Function(f) File.Exists(f)), False)
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Log.Write("Could not look for old files", ex)
        End Try
        Return l
    End Function

    Private Sub Add(l As List(Of OldFile), title As String, files As IEnumerable(Of String), retired_ As Boolean)
        Dim all = files.ToList()
        If all.Count > 0 Then l.Add(New OldFile With {.Title = title, .Files = all, .Size = all.Sum(Function(f) New FileInfo(f).Length), .Retired = retired_})
    End Sub

    ''' <summary>Deletes what the user chose. Returns the bytes that became free and the files that could not be deleted.</summary>
    Public Function Delete(chosen As IEnumerable(Of OldFile)) As (Freed As Long, Failed As List(Of String))
        Dim freed = 0L, failed As New List(Of String), root = Path.GetFullPath(Paths.Tools).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        For Each f In chosen.SelectMany(Function(c) c.Files)
            If Not Path.GetFullPath(f).StartsWith(root, StringComparison.OrdinalIgnoreCase) Then Continue For
            Try
                Dim n = New FileInfo(f).Length
                File.Delete(f)
                freed += n
                Log.Write($"Deleted {Path.GetFileName(f)}, {Fmt.Bytes(n)}")
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                failed.Add(Path.GetFileName(f))
                Log.Write("Could not delete " & f & ": " & ex.Message)
            End Try
        Next
        Dim onnx = Path.Combine(Paths.Tools, "onnxruntime")
        Try
            If Directory.Exists(onnx) AndAlso Not Directory.EnumerateFiles(onnx, "*", SearchOption.AllDirectories).Any() Then Directory.Delete(onnx, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Return (freed, failed)
    End Function
End Module
