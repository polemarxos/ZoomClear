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

    ''' <summary>LocalMind may already have this file.</summary>
    Public Property InLocalMind As Boolean
    ''' <summary>A zip whose files all go into the folder.</summary>
    Public Property UnpackAll As Boolean

    Public Function Target() As String
        Dim own = Path.Combine(Paths.Tools, Folder, If(FileName, If(Extract Is Nothing, "", Extract.Values.First())))
        If InLocalMind AndAlso Not File.Exists(own) Then Return If(LocalMindModels.Find(Me), own)
        Return own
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
    Private Const Nuget As String = "https://api.nuget.org/v3-flatcontainer/"

    Public Shared ReadOnly All As Asset() = {
        New Asset With {.Id = "onnxruntime", .Title = "ONNX Runtime", .Folder = "onnxruntime", .Size = 0,
            .Url = Nuget & "microsoft.ml.onnxruntime.directml/1.24.4/microsoft.ml.onnxruntime.directml.1.24.4.nupkg",
            .Sha256 = "57e9f11b73437bef7a309496135d4c1f96b1a8e9ddba60013fa27bfc1d788681",
            .Extract = New Dictionary(Of String, String) From {{"runtimes/win-x64/native/onnxruntime.dll", "onnxruntime.dll"}, {"runtimes/win-x64/native/onnxruntime_providers_shared.dll", "onnxruntime_providers_shared.dll"}}},
        New Asset With {.Id = "directml", .Title = "DirectML", .Folder = "onnxruntime", .Size = 0,
            .Url = Nuget & "microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg",
            .Sha256 = "4e7cb7ddce8cf837a7a75dc029209b520ca0101470fcdf275c1f49736a3615b9",
            .Extract = New Dictionary(Of String, String) From {{"bin/x64-win/DirectML.dll", "DirectML.dll"}}},
        New Asset With {.Id = "yunet", .Title = "YuNet", .Folder = "models", .FileName = "yunet.onnx", .Size = 232589,
            .Url = Hf & "opencv/face_detection_yunet/resolve/3cc26e7f1014a5ee5d74a42acee58bafc9d0a310/face_detection_yunet_2023mar.onnx",
            .Sha256 = "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4"},
        New Asset With {.Id = "codeformer", .Title = "CodeFormer", .Folder = "models", .FileName = "codeformer.onnx", .Size = 376951650, .InLocalMind = False,
            .Url = Hf & "facefusion/models-3.0.0/resolve/728b9659bd9691bf32cbf7f61af478d94b7ba81e/codeformer.onnx",
            .Sha256 = "21710e7ab61c82683576c428e9c1b6fe1ed419586b7b39e394c3449c294b550f"},
        New Asset With {.Id = "nomos", .Title = "4xNomos8kSC", .Folder = "models", .FileName = "4xNomos8kSC.safetensors", .Size = 33467822, .InLocalMind = False,
            .Url = Hf & "Phips/4xNomos8kSC/resolve/623bdf3d1ec5bccb02548a79eec1b62d32ff86fd/4xNomos8kSC.safetensors",
            .Sha256 = "9e158a603ceb1a21de7159cbdf32c402d1d68d03397f3d6d473d0152fc12122c"},
        New Asset With {.Id = "seed7b", .Title = "SeedVR2 7B Sharp", .Folder = "models", .FileName = "seedvr2_7b_sharp_int8_convrot.safetensors", .Size = 8334897976, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/diffusion_models/seedvr2_7b_sharp_int8_convrot.safetensors",
            .Sha256 = "db48be2f1cc7e36b01a2aa529810f5d9c6a971edd29be225cf1b0eb18d51c366"},
        New Asset With {.Id = "seed3b", .Title = "SeedVR2 3B", .Folder = "models", .FileName = "seedvr2_3b_int8_convrot.safetensors", .Size = 3458259704, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/diffusion_models/seedvr2_3b_int8_convrot.safetensors",
            .Sha256 = "c3dec8bcc5916843a8a858572970597462e1f2dc598d6dfd818f6cd40f53a157"},
        New Asset With {.Id = "seedvae", .Title = "SeedVR2 VAE", .Folder = "models", .FileName = "seedvr2_ema_vae_fp16.safetensors", .Size = 501324814, .InLocalMind = True,
            .Url = Hf & "Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/vae/seedvr2_ema_vae_fp16.safetensors",
            .Sha256 = "20678548f420d98d26f11442d3528f8b8c94e57ee046ef93dbb7633da8612ca1"},
        New Asset With {.Id = "noct", .Title = "Noct Q V4", .Folder = "models", .FileName = "NoctQ_V4_int8_convrot.safetensors", .Size = 7256784368, .InLocalMind = True,
            .Url = Hf & "Noctaluna/Noct-Q-Uncensored-Qwen-Image-2.1/resolve/a81b9af51120a78e285e57906f2250a2a02080e9/NoctQ_V4_int8_convrot.safetensors",
            .Sha256 = "4d92d5538253ab36e6a73b056cce5f697950f4303cb9e6686a3198d0ea13f9e8"},
        New Asset With {.Id = "qwenq4", .Title = "Qwen-Image 2.1 Q4", .Folder = "models", .FileName = "qwen_image_2.1-Q4_0.gguf", .Size = 4197494816, .InLocalMind = False,
            .Url = Hf & "leejet/Qwen-Image-2.1-GGUF/resolve/0bca76da6edd8a18211e9717454615c1bbaaf6ed/qwen_image_2.1-Q4_0.gguf",
            .Sha256 = "8d992dc95dcbf13196a4aca893697fb56a5c9263e19e7b40c898be2cf29e9147"},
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
            .Sha256 = "53c69320d4163da51032f90275074028cb098556039c72b45f8dce9f0f9e34a3"}
    }.Concat(SdFiles.Packages).ToArray()

    Public Shared Function ById(id As String) As Asset
        Return All.First(Function(a) a.Id = id)
    End Function

    Public Shared Function Missing(ids As IEnumerable(Of String)) As List(Of Asset)
        Return ids.Select(Function(i) ById(i)).Where(Function(a) Not a.IsInstalled()).ToList()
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
    Public Async Function EnsureAsync(ids As IEnumerable(Of String), progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        For Each a In Asset.Missing(ids)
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
