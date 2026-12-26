Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Public Class EngineException
    Inherits Exception
    Public Property Memory As Boolean
    Public Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

''' <summary>
''' Runs stable-diffusion.cpp (sd-cli.exe), the same engine as LocalMind: once per step, so the graphics memory is free again
''' as soon as a step is done.
''' </summary>
Public Class SdEngine
    Public ReadOnly Package As String
    Public ReadOnly VramGb As Double
    Private Shared _running As Process
    Private Shared ReadOnly Gate As New Object

    ''' <summary>LocalMind's engine, when this PC has one that fits.</summary>
    Public ReadOnly Shared_ As LocalMindEngine

    Public Sub New(gpu As GpuInfo)
        Package = PackageFor(gpu)
        If Package = "sd-cuda" Then Shared_ = LocalMindEngine.Find(gpu)
        VramGb = If(gpu Is Nothing, 0, gpu.VramGb)
    End Sub

    Public Shared Function PackageFor(gpu As GpuInfo) As String
        If gpu Is Nothing Then Return "sd-cpu"
        Return If(gpu.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase), "sd-cuda", "sd-vulkan")
    End Function

    ''' <summary>The files this engine consists of.</summary>
    Public Shared Function AssetsFor(package As String) As String()
        Return If(package = "sd-cuda", {"sd-cuda", "sd-cudart"}, {package})
    End Function

    ''' <summary>What has to be downloaded for the engine: nothing when another app's is used.</summary>
    Public Function Assets() As String()
        Return If(Shared_ IsNot Nothing OrElse BorrowedFolder() <> "", {}, AssetsFor(Package))
    End Function

    ''' <summary>PastTint's copy of the same engine build, when it is complete and ZoomClear has none of its own; else empty.</summary>
    Public Function BorrowedFolder() As String
        Dim parts = AssetsFor(Package).Select(Function(i) Asset.ById(i)).ToArray()
        If parts.All(Function(a) a.IsInstalled()) Then Return ""
        For Each place In LocalMindModels.ToolFolders()
            Dim dir = Path.Combine(place, parts(0).Folder)
            Try
                If parts.All(Function(a) File.Exists(Path.Combine(dir, a.Id & ".ok")) AndAlso File.ReadAllText(Path.Combine(dir, a.Id & ".ok")).Trim() = a.Sha256) Then Return dir
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        Next
        Return ""
    End Function

    Public ReadOnly Property OnGpu As Boolean
        Get
            Return Package <> "sd-cpu"
        End Get
    End Property

    Public ReadOnly Property Plan As ModelPlan
        Get
            Return ModelPlan.ForVram(VramGb)
        End Get
    End Property

    Private Function Exe() As String
        If Shared_ IsNot Nothing AndAlso File.Exists(Shared_.Exe) Then Return Shared_.Exe
        Dim dir = BorrowedFolder()
        If dir = "" Then dir = Path.Combine(Paths.Tools, Asset.ById(Package).Folder)
        Dim hit = Directory.GetFiles(dir, If(OperatingSystem.IsWindows(), "sd-cli.exe", "sd-cli"), SearchOption.AllDirectories).FirstOrDefault()
        If hit Is Nothing Then Throw New FileNotFoundException(Lang.T("Λείπει η μηχανή AI.", "The AI engine is missing."))
        Return hit
    End Function

    ' ---------- the two jobs ----------

    ''' <summary>SeedVR2 gives pictures that were stretched to their final size the detail of that size. All parts of one spot share one loading of the model.</summary>
    Public Sub Enlarge(files As List(Of (Input As String, Output As String)), folder As String, progress As Action(Of Double), ct As CancellationToken)
        Dim script = Path.Combine(folder, "seedvr2.dgl")
        IO.File.WriteAllText(script, SeedScript(files, Asset.ById(Plan.Seed).Target(), Asset.ById("seedvae").Target(), OnGpu AndAlso VramGb < 15), New UTF8Encoding(False))
        Dim args As New List(Of String) From {"-M", "dgl", "--script", script, "-v"}
        If Package = "sd-cuda" Then args.AddRange({"--max-vram", "-0.75"})
        Run(args.ToArray(), files.Last().Output, progress, ct)
    End Sub

    ''' <summary>Only for tests on PCs without a card: a smaller file in place of Qwen-Image Edit 2511.</summary>
    Friend Shared Property TestEdit As String = ""

    ''' <summary>What the engine is told for one redrawing: the settings of LocalMind, with the Lightning LoRA of the model.</summary>
    Public Function DrawArgs(m As DrawModel, extra As ExtraLora, input As String, output As String, w As Integer, h As Integer, seed As Integer, ramGb As Double) As String()
        Dim lora = Asset.ById(m.Lora).Target(), net = If(m.Id = "2511" AndAlso TestEdit <> "", TestEdit, Asset.ById(m.Net).Target())
        Dim loras_ = Path.GetDirectoryName(lora), words = $"<lora:{Path.GetFileNameWithoutExtension(lora)}:1>"
        If extra IsNot Nothing Then
            ' the engine knows one folder with LoRAs and no drive letters in their names: the way from that folder to the other file
            If Path.GetPathRoot(Path.GetFullPath(extra.File)).Equals(Path.GetPathRoot(Path.GetFullPath(lora)), StringComparison.OrdinalIgnoreCase) Then
                words &= $"<lora:{Path.GetRelativePath(loras_, extra.File).Replace("\", "/")}:1>"
            Else
                loras_ = Path.GetDirectoryName(output)
                File.Copy(lora, Path.Combine(loras_, "speed.safetensors"), True)
                File.Copy(extra.File, Path.Combine(loras_, "extra.safetensors"), True)
                words = "<lora:speed:1><lora:extra:1>"
            End If
        End If
        Dim args As New List(Of String) From {
            "--diffusion-model", net, "--vae", Asset.ById(m.Vae).Target(),
            "--llm", Asset.ById(m.Llm).Target(), "--llm_vision", Asset.ById(m.Vision).Target(),
            "--lora-model-dir", loras_, "-p", Prompt.Text & words,
            "--cfg-scale", "1", "--steps", m.Steps.ToString(), "--sampling-method", "euler", "-W", w.ToString(), "-H", h.ToString(), "--seed", seed.ToString(), "-r", input}
        If m.FlowShift > 0 Then args.AddRange({"--flow-shift", m.FlowShift.ToString()})
        ' parts wait in the memory of the PC until the card needs them
        Dim whole = (Asset.ById(m.Net).Size + Asset.ById(m.Llm).Size) / CDbl(1L << 30)
        If OnGpu AndAlso VramGb < whole + 11.6 Then
            args.Add("--offload-to-cpu")
            If ramGb > 0 AndAlso whole > ramGb * 0.6 Then args.Add("--mmap")
        End If
        If Not OnGpu Then args.AddRange({"--params-backend", "disk"})
        If VramGb < 15.5 OrElse CLng(w) * h > 1400000 OrElse m.Id = "2511" Then args.Add("--vae-tiling")
        If Package = "sd-cuda" Then args.AddRange({"--attn-type", "off,diffusion=flash", "--max-vram", "-0.75"})
        args.AddRange({"--conditioning-cache-size", "0", "-o", output, "-v"})
        Return args.ToArray()
    End Function

    ''' <summary>Redraws the picture with one of the Qwen-Image models.</summary>
    Public Sub Redraw(m As DrawModel, extra As ExtraLora, input As String, output As String, w As Integer, h As Integer, seed As Integer, progress As Action(Of Double), ct As CancellationToken)
        Log.Write($"Drawing {w} x {h} with {m.Title} in {m.Steps} steps, LoRA: {If(extra Is Nothing, "none", extra.Title)}")
        Run(DrawArgs(m, extra, input, output, w, h, seed, MemoryInfo.Ram().Total / CDbl(1L << 30)), output, progress, ct)
    End Sub

    Friend Shared Function Quote(s As String) As String
        Return """" & s.Replace("\", "/").Replace("""", "\""") & """"
    End Function

    ''' <summary>After the SeedVR2 example of stable-diffusion.cpp, without enlarging and for several pictures.</summary>
    Public Shared Function SeedScript(files As List(Of (Input As String, Output As String)), dit As String, vae As String, waitInRam As Boolean) As String
        Dim sb As New StringBuilder
        Dim wait = If(waitInRam, ", params_backend = ""cpu""", "")
        sb.Append("# version: 0.0.0" & vbLf & vbLf)
        sb.Append("fn restore(path, target, dit, vae, embedding, rng) {
    frames = tensor::unsqueeze(image::load(path, channels = 3), axis = 3)
    shape = tensor::shape(frames)
    width = shape[1]
    height = shape[2]
    aligned_width = math::ceil_div(width, 16) * 16
    aligned_height = math::ceil_div(height, 16) * 16
    planar = tensor::permute(tensor::cast(frames, ""f32""), axes = [1, 2, 3, 0])
    pixels = tensor::div(planar, 255.0)
    padded = tensor::pad(pixels, [0, aligned_width - width, 0, aligned_height - height])
    ready = tensor::reshape(padded, [aligned_width, aligned_height, 1, 3, 1])
    encoded = vae_encode(vae, ready, rng = rng, posterior = ""mode"")
    condition_latent = vae_to_dit_latents(vae, encoded)
    encoded_shape = tensor::shape(encoded)
    mask = tensor::full([encoded_shape[0], encoded_shape[1], encoded_shape[2], 1, encoded_shape[4]], 1)
    condition = { crossattn = embedding, concat = tensor::concat([condition_latent, mask], axis = 3) }
    noise = tensor::randn_like(condition_latent, rng = rng)
    sigmas = tensor::vector([1.0, 0.0])
    latent = sample(noise, sigmas, predict = predictor(dit, condition), method = ""euler"", rng = rng)
    decoded = vae_decode(vae, dit_to_vae_latents(vae, latent), dtype = ""f32"")
    cropped = tensor::crop(decoded, axes = [0, 1, 2], start = [0, 0, 0], size = [width, height, 1])
    flat = tensor::reshape(cropped, [width, height, 1, 3])
    output = tensor::cast(tensor::mul(tensor::permute(flat, axes = [3, 0, 1, 2]), 255.0), ""u8"")
    return image::save(target, output[:, :, :, 0])
}

".Replace(vbCrLf, vbLf))
        sb.Append("fn main() {" & vbLf)
        sb.Append($"    dit = load_dit({Quote(dit)}{wait})" & vbLf & $"    vae = load_vae({Quote(vae)})" & vbLf)
        sb.Append("    rng = make_rng(""cuda"", seed = 42)" & vbLf & "    embedding = seedvr2::positive_embedding(dit)" & vbLf)
        For i = 0 To files.Count - 1
            sb.Append($"    saved{i} = restore({Quote(files(i).Input)}, {Quote(files(i).Output)}, dit, vae, embedding, rng)" & vbLf)
        Next
        sb.Append($"    return {{output_path = saved{files.Count - 1}}}" & vbLf & "}" & vbLf)
        Return sb.ToString()
    End Function

    ' ---------- running ----------

    Private Shared ReadOnly StepText As New Regex("(\d+)/(\d+)\s*-\s*[\d.]+\s*(?:s/it|it/s)")

    Public Shared Function ReadProgress(line As String) As Double
        Dim m = StepText.Match(If(line, ""))
        If Not m.Success Then Return -1
        Return Math.Clamp(Integer.Parse(m.Groups(1).Value) / CDbl(Math.Max(1, Integer.Parse(m.Groups(2).Value))), 0, 1)
    End Function

    Private Sub Run(args As String(), output As String, progress As Action(Of Double), ct As CancellationToken)
        ct.ThrowIfCancellationRequested()
        Dim exe_ = Exe()
        Dim si As New ProcessStartInfo(exe_) With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8, .WorkingDirectory = Path.GetDirectoryName(exe_)}
        For Each a In args : si.ArgumentList.Add(a) : Next
        Dim lines As New Queue(Of String)
        Dim clock = Stopwatch.StartNew()
        Dim take = Sub(s As Object, e As DataReceivedEventArgs)
                       If e.Data Is Nothing Then Return
                       SyncLock lines
                           lines.Enqueue(e.Data)
                           If lines.Count > 160 Then lines.Dequeue()
                       End SyncLock
                       Dim f = ReadProgress(e.Data)
                       If f >= 0 Then progress?.Invoke(f)
                   End Sub
        Dim code As Integer
        Using p As New Process With {.StartInfo = si}
            AddHandler p.OutputDataReceived, New DataReceivedEventHandler(Sub(s, e) take(s, e))
            AddHandler p.ErrorDataReceived, New DataReceivedEventHandler(Sub(s, e) take(s, e))
            p.Start()
            SyncLock Gate : _running = p : End SyncLock
            Try
                p.BeginOutputReadLine()
                p.BeginErrorReadLine()
                Using ct.Register(Sub() Kill(p))
                    p.WaitForExit()
                End Using
                code = p.ExitCode
            Finally
                SyncLock Gate : _running = Nothing : End SyncLock
            End Try
        End Using
        ct.ThrowIfCancellationRequested()
        Dim all As String
        SyncLock lines : all = String.Join(vbLf, lines) : End SyncLock
        If code = 0 AndAlso File.Exists(output) Then
            Log.Write($"{If(Shared_ Is Nothing, Package, "LocalMind " & Shared_.Flavor)} {args(0)} {args(1)}: {clock.Elapsed.TotalSeconds:0.0} s")
            Return
        End If
        Log.Write($"{Package} failed with code {code}: {String.Join(" ", args)}{vbLf}{all}")
        Dim mem = Regex.IsMatch(all, "out of memory|failed to allocate|ErrorOutOfDeviceMemory|cudaMalloc failed", RegexOptions.IgnoreCase)
        If mem Then Throw New EngineException(Lang.T("Δεν έφτασε η μνήμη της κάρτας γραφικών. Κλείσε άλλα προγράμματα που τη χρησιμοποιούν ή διάλεξε μικρότερο σημείο.", "The graphics card ran out of memory. Close other programs that use it, or choose a smaller spot.")) With {.Memory = True}
        If Shared_ IsNot Nothing Then
            Shared_.MarkFailed()
            Throw New EngineException(Lang.T("Η μηχανή AI του LocalMind δεν τα κατάφερε με αυτή τη δουλειά. Πάτησε ξανά και το ZoomClear θα χρησιμοποιήσει τη δική του.", "LocalMind's AI engine could not do this job. Press the button again and ZoomClear will use its own."))
        End If
        Dim why = all.Split(vbLf).Where(Function(l) l.Contains("[E]") OrElse l.Contains("ERROR", StringComparison.OrdinalIgnoreCase)).LastOrDefault()
        Throw New EngineException(Lang.T("Η μηχανή AI σταμάτησε με σφάλμα.", "The AI engine stopped with an error.") & If(why Is Nothing, "", vbCrLf & why.Trim()))
    End Sub

    Private Shared Sub Kill(p As Process)
        Try
            If Not p.HasExited Then p.Kill(True)
        Catch
        End Try
    End Sub

    ''' <summary>Called when the app closes: the engine must not go on alone.</summary>
    Public Shared Sub StopAll()
        SyncLock Gate
            If _running IsNot Nothing Then Kill(_running)
        End SyncLock
    End Sub
End Class

''' <summary>
''' What the model is asked to do. Always the same, in English, and not shown in the window. Chosen by comparing several on the
''' same pictures: one that listed skin, faces and text made the model draw skin and letters on the fur of a cat.
''' </summary>
Public Module Prompt
    Public Const Text As String = "Turn this blurry, compressed photo into a sharp, detailed version of the same photo, with the same content, the same shapes, the same colors and the same framing."
End Module
