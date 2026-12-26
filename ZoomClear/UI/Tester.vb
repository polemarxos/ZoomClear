Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' ZoomClear.exe --selftest [folder for results] [folder with photos]: downloads the engine for PCs without a graphics card and
''' the models, cleans two spots like a user would, and takes pictures of every window. Used by the automatic build.
''' </summary>
Public Module Tester
    Private _out As String
    Private _failed As Integer
    ''' <summary>Without models and real jobs: only the windows and the search for shared files.</summary>
    Private _short As Boolean

    Private Sub Say(ok As Boolean, text As String)
        If Not ok Then _failed += 1
        File.AppendAllText(Path.Combine(_out, "selftest.txt"), If(ok, "ok    ", "FAIL  ") & text & Environment.NewLine)
    End Sub

    Public Function Run(outDir As String, photos As String, opts As String()) As Integer
        _out = Path.GetFullPath(outDir)
        Directory.CreateDirectory(_out)
        ' DoEvents would take the window's context away after every call, and awaited work would go on in another thread
        WindowsFormsSynchronizationContext.AutoInstall = False
        SynchronizationContext.SetSynchronizationContext(New WindowsFormsSynchronizationContext)
        Cleaner.TestPixels = 300 * 300
        _short = opts.Contains("short")
        If opts.Contains("one") Then Return One(photos, opts)
        Try
            If _short Then Exit Try
            Dim ids = Cleaner.Needs(Nothing)
            Task.Run(Function() Downloader.EnsureAsync(ids, Nothing, CancellationToken.None)).GetAwaiter().GetResult()
            Say(Asset.Missing(ids).Count = 0, "models downloaded")
        Catch ex As Exception
            Say(False, ex.ToString())
        End Try
        For Each look In {(True, True), (False, False)}
            Theme.Dark = look.Item1
            Lang.Greek = look.Item2
            Dim tag = If(look.Item1, "dark-el", "light-en")
            Try
                Windows(tag, photos, look.Item1)
            Catch ex As Exception
                Say(False, "windows " & tag & ": " & ex.ToString())
            End Try
        Next
        Return If(_failed = 0, 0, 2)
    End Function

    ''' <summary>The build put a real CUDA 13 engine of LocalMind into the pretended folder: it must do ZoomClear's jobs (here on the processor).</summary>
    Private Sub LocalMindEngineWorks(photos As String, card As GpuInfo)
        Dim e As New SdEngine(card)
        Say(e.Shared_ IsNot Nothing AndAlso e.Shared_.Flavor = "cuda13" AndAlso e.Assets().Length = 0, "CUDA 13 engine of LocalMind found: " & e.Shared_?.Tag)
        If e.Shared_ Is Nothing OrElse _short Then Return
        Try
            Dim small = Path.Combine(_out, "lm-in.png"), big = Path.Combine(_out, "lm-large.png")
            ImageFiles.Save(ImageFiles.Load(Path.Combine(photos, "cat.jpg")).Crop(170, 80, 64, 64).Resize(256, 256), small)
            ' the small SeedVR2, which this machine has
            Dim e2 As New SdEngine(New GpuInfo With {.Name = card.Name, .VramBytes = 8L << 30})
            Task.Run(Sub() e2.Enlarge(New List(Of (Input As String, Output As String)) From {(small, big)}, _out, Nothing, CancellationToken.None)).GetAwaiter().GetResult()
            Say(ImageFiles.Load(big).W = 256, "LocalMind's engine ran SeedVR2")
        Catch ex As Exception
            Say(False, "LocalMind's engine: " & ex.Message)
        End Try
    End Sub

    ''' <summary>One real job. photos: the photo; opts: one, model, x, y, w, h, scale, pixels, a smaller file for Qwen-Image Edit 2511 when this PC can't hold the real one, and a folder with one LoRA to use.</summary>
    Private Function One(photo As String, opts As String()) As Integer
        Try
            Dim n = opts.Skip(2).Take(6).Select(Function(x) Integer.Parse(x)).ToArray(), stem = Path.GetFileNameWithoutExtension(photo) & "-" & opts(1)
            Cleaner.TestPixels = n(5)
            If opts.Length > 8 Then SdEngine.TestEdit = opts(8)
            Dim extra = ""
            If opts.Length > 9 Then
                LocalMindModels.Folder = opts(9)
                extra = Loras.ForModel(opts(1)).Single().File
            End If
            Dim r As CleanResult = Nothing, o As New CleanOptions With {.Draw = opts(1), .Scale = n(4), .Lora = extra}
            Dim ids = Cleaner.Needs(Nothing, o.Draw).Where(Function(i) i <> "edit" OrElse SdEngine.TestEdit = "").ToArray()
            Task.Run(Async Function()
                         Await Downloader.EnsureAsync(ids, Nothing, CancellationToken.None)
                         r = New Cleaner(Nothing).Run(ImageFiles.Load(photo), New Spot(n(0), n(1), n(2), n(3)), o, Nothing, CancellationToken.None)
                     End Function).GetAwaiter().GetResult()
            ImageFiles.Save(r.Before, Path.Combine(_out, stem & "-before.png")) : ImageFiles.Save(r.Picture, Path.Combine(_out, stem & "-after.png"))
            Say(o.Draw = opts(1) AndAlso Mixing.Locate(r.Before, r.Picture).Likeness > 0.86, $"{stem}: {r.Seconds:0} s {r.Note}")
            ' the same in the window, for the web page
            For Each greek_ In {True, False}
                Lang.Greek = greek_ : Theme.Dark = greek_
                Dim look = stem & If(greek_, "-dark-el", "-light-en"), settings As New AppSettings With {.WindowW = Dip(1320), .WindowH = Dip(840), .Device = "cpu", .PhoneKey = "ABCD2345"}
                settings.Options.Scale = n(4) : settings.Options.Draw = opts(1)
                Using f As New MainForm(settings, Program.MakePhone(settings))
                    f.Show()
                    Finish(f.OpenAsync(photo), 30)
                    f.TestSpot(New Spot(n(0), n(1), n(2), n(3)))
                    Shot(f, look & "-spot")
                    f.TestShow(r)
                    Shot(f, look & "-result")
                End Using
            Next
        Catch ex As Exception
            Say(False, ex.ToString())
        End Try
        Return If(_failed = 0, 0, 2)
    End Function

    ''' <summary>Goes through the window with the old files, with a pretended old file and one to keep.</summary>
    Private Sub OldFilesWork(tag As String, settings As AppSettings)
        Dim dir = Path.Combine(Paths.Tools, "models"), old = Path.Combine(dir, "codeformer.onnx"), keep = Path.Combine(dir, "mine.safetensors"), seen = 0
        Directory.CreateDirectory(dir)
        File.WriteAllBytes(old, New Byte(5000000) {}) : File.WriteAllText(keep, "x")
        Using d As New SettingsDialog(settings)
            d.StartPosition = FormStartPosition.CenterScreen
            d.Show()
            Shot(d, tag & "-15-settings-old-files")
        End Using
        Using t As New System.Windows.Forms.Timer With {.Interval = 700}
            Dim answer = DialogResult.Cancel
            AddHandler t.Tick, Sub()
                                   Dim top = Application.OpenForms.Cast(Of Form).LastOrDefault(Function(x) TypeOf x Is DialogBase)
                                   If top Is Nothing Then Return
                                   seen += 1
                                   top.DialogResult = If(TypeOf top Is OldFilesDialog, answer, DialogResult.OK)
                               End Sub
            t.Start()
            settings.OldFilesKept = ""
            OldFilesDialog.Open(Nothing, settings, Nothing, True)
            Say(seen = 1 AndAlso File.Exists(old), "old files: kept when the user wants to")
            OldFilesDialog.Open(Nothing, settings, Nothing, True)
            Say(seen = 1, "old files: not asked again at the start")
            answer = DialogResult.OK
            OldFilesDialog.Open(Nothing, settings, Nothing, False)
            Say(seen = 3 AndAlso Not File.Exists(old) AndAlso File.Exists(keep), "old files: the ticked one deleted, the other one stays")
        End Using
        File.Delete(keep)
    End Sub

    ''' <summary>Starts the app as a user does: without a photo it must not look for models, with one it must.</summary>
    Private Sub StartLooksForNothing(photo As String)
        For Each file_ In {"", photo}
            Dim before = File.ReadAllLines(Log.FilePath).Length, ran = False
            Dim start As New ProcessStartInfo(Environment.ProcessPath) With {.UseShellExecute = False}
            If file_ <> "" Then start.ArgumentList.Add(file_)
            Using p = Process.Start(start)
                Wait(9000)
                ran = Not p.HasExited
                If ran Then p.Kill()
                p.WaitForExit(5000)
            End Using
            Dim lines = File.ReadAllLines(Log.FilePath).Skip(before).ToArray()
            Dim looked = lines.Any(Function(l) l.Contains("LocalMind and PastTint:") OrElse l.Contains("Looked for models"))
            Say(ran AndAlso lines.Any(Function(l) l.Contains("  ZoomClear ")) AndAlso looked = (file_ <> ""), $"normal start {If(file_ = "", "without", "with")} a photo: {If(looked, "looked for models", "nothing about models")}")
        Next
    End Sub

    Private Function TestOld(n As Integer) As List(Of OldFile)
        Return {("Noct Q V4", "NoctQ_V4_int8_convrot.safetensors", 7256784368L, True), ("CodeFormer", "codeformer.onnx", 376951650L, True), ("Qwen3-VL 8B", "Qwen3VL-8B-Instruct-Q4_K_M.gguf", 5027784800L, False), ("4xNomos8kSC", "4xNomos8kSC.safetensors", 33467822L, True), ("YuNet", "yunet.onnx", 232589L, True),
            ("Qwen-Image 2.1 Q4", "qwen_image_2.1-Q4_0.gguf", 4197494816L, True), ("Qwen-Image 2.1 VAE", "qwen_image_2.1_vae_bf16.safetensors", 675509688L, False), ("Qwen3-VL vision", "mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf", 752289728L, False), ("Qwen-Image 2.1 Lightning", "qwen-image-2.1-lightning-4step.safetensors", 67144280L, False)}.
            Take(n).Select(Function(x) New OldFile With {.Title = x.Item1, .Files = New List(Of String) From {x.Item2}, .Size = x.Item3, .Retired = x.Item4}).ToList()
    End Function

    Private Sub Wait(ms As Integer)
        Dim t = Stopwatch.StartNew()
        While t.ElapsedMilliseconds < ms
            Application.DoEvents()
            Thread.Sleep(10)
        End While
    End Sub

    Private Sub Shot(f As Form, name As String)
        Wait(500)
        Using b As New Bitmap(f.Width, f.Height)
            f.DrawToBitmap(b, New Rectangle(Point.Empty, b.Size))
            b.Save(Path.Combine(_out, name & ".png"))
        End Using
        CheckLayout(f, name)
    End Sub

    ''' <summary>Finds controls that stick out of their parent, overlap, or have text that does not fit.</summary>
    Private Sub CheckLayout(c As Control, name As String)
        Dim scrolls = TypeOf c Is Panel AndAlso DirectCast(c, Panel).AutoScroll
        Dim shown = c.Controls.Cast(Of Control).Where(Function(k) k.Visible AndAlso k.Width > 0 AndAlso k.Height > 0).ToList()
        For Each k In shown
            Dim id = $"{name}: {k.GetType().Name} '{k.Text}'"
            If k.Left < -1 OrElse k.Top < -1 OrElse k.Right > c.ClientSize.Width + 1 OrElse (k.Bottom > c.ClientSize.Height + 1 AndAlso Not scrolls) Then Say(False, id & $" sticks out {k.Bounds} of {c.ClientSize}")
            If TypeOf k Is Btn AndAlso k.Text <> "" AndAlso Not TypeOf k Is Choice Then
                Dim b = DirectCast(k, Btn)
                If TextWidth(b.Text, b.Font) + If(b.IconName Is Nothing, 0, Dip(b.IconSize + 8)) > b.Width - Dip(8) Then Say(False, id & " text is cut")
            End If
            If TypeOf k Is Label AndAlso k.Text <> "" AndAlso Not DirectCast(k, Label).AutoEllipsis Then
                Dim need = TextRenderer.MeasureText(k.Text, k.Font, New Size(k.Width, 9999), TextFormatFlags.WordBreak)
                If need.Height > k.Height + Dip(4) Then Say(False, id & $" needs {need.Height} px, has {k.Height}")
            End If
            CheckLayout(k, name)
        Next
        For i = 0 To shown.Count - 1
            For j = i + 1 To shown.Count - 1
                If shown(i).Bounds.IntersectsWith(shown(j).Bounds) Then Say(False, $"{name}: {shown(i).GetType().Name} '{shown(i).Text}' overlaps {shown(j).GetType().Name} '{shown(j).Text}'")
            Next
        Next
    End Sub

    Private Function Finish(t As Task, seconds As Integer) As Boolean
        Dim clock = Stopwatch.StartNew()
        While Not t.IsCompleted AndAlso clock.Elapsed.TotalSeconds < seconds : Wait(50) : End While
        Return t.IsCompleted
    End Function

    Private Sub Windows(tag As String, photos As String, full As Boolean)
        Dim settings As New AppSettings With {.WindowW = Dip(1280), .WindowH = Dip(820), .Device = "cpu", .PhoneKey = "ABCD2345"}
        Dim phone = Program.MakePhone(settings)
        Using f As New MainForm(settings, phone)
            f.Show()
            Shot(f, tag & "-0-empty")
            Finish(f.OpenAsync(Path.Combine(photos, "cat.jpg")), 30)
            Say(f.Photo IsNot Nothing AndAlso f.Photo.W = 451, "photo opened")
            Shot(f, tag & "-1-photo")
            f.TestSpot(New Spot(150, 60, 160, 110))
            f.TestScale(4)
            Wait(2500)
            Say(f.TestMemory.Contains("RAM"), "bottom bar: " & f.TestMemory)
            Shot(f, tag & "-2-spot")
            f.TestSpot(New Spot(170, 90, 40, 40))
            Shot(f, tag & "-3-small-spot")
            If full Then
                For Each job In {(New Spot(170, 80, 40, 40), "small", 4), (New Spot(180, 70, 130, 110), "large", 2)}
                    If _short Then Exit For
                    f.TestSpot(job.Item1)
                    f.TestScale(job.Item3)
                    Dim run_ = f.CleanAsync(False)
                    Wait(2500)
                    If job.Item2 = "large" Then Shot(f, tag & "-4-working")
                    Dim ok = Finish(run_, 6000) AndAlso run_.IsCompletedSuccessfully AndAlso run_.Result
                    Dim r = f.TestResult
                    Say(ok AndAlso r.Picture.W = job.Item1.W * job.Item3 AndAlso r.Picture.H = job.Item1.H * job.Item3, $"{job.Item2} spot {job.Item1.W} x {job.Item1.H}, {job.Item3}x: {If(ok, r.Seconds.ToString("0.0") & " s, likeness " & Mixing.Locate(r.Before, r.Picture).Likeness.ToString("0.000") & " " & r.Note, run_.Exception?.ToString())}")
                    If Not ok Then Continue For
                    Say(Mixing.Locate(r.Before, r.Picture).Likeness > 0.86, "still the same picture")
                    Shot(f, tag & $"-5-{job.Item2}")
                    ImageFiles.Save(r.Before, Path.Combine(_out, $"spot-{job.Item2}-before.png"))
                    ImageFiles.Save(r.Picture, Path.Combine(_out, $"spot-{job.Item2}-after.png"))
                Next
                If _short Then f.TestPretend(New Spot(180, 70, 130, 110), 2)
                Dim target = Path.Combine(_out, "saved.jpg"), last = f.TestResult
                f.SaveResult(target)
                Say(File.Exists(target) AndAlso ImageFiles.Load(target).W = last.Picture.W, "saved and opened again")
                Dim whole = Mixing.PutBack(f.Photo, last.Spot, last.Picture, 2)
                ImageFiles.Save(whole, Path.Combine(_out, "put-back.jpg"))
            End If
            f.Size = f.MinimumSize
            Shot(f, tag & "-6-smallest-window")
            Dim gpu_ As New GpuInfo With {.Name = "NVIDIA GeForce RTX 5070 Ti", .VramBytes = 16L << 30}
            If full Then
                ' a pretended LocalMind that keeps its models in another folder
                Dim mind = Path.Combine(_out, "LocalMind"), store = Path.Combine(_out, "store", "Images")
                Directory.CreateDirectory(Path.Combine(mind, "Data")) : Directory.CreateDirectory(store)
                File.WriteAllText(Path.Combine(mind, "Data", "settings.json"), "{""ModelsFolder"": """ & Path.GetDirectoryName(store).Replace("\", "\\") & """}")
                For Each id In {"qwenvae", "lightning"}
                    Using s = File.Create(Path.Combine(store, id & ".safetensors")) : s.SetLength(Asset.ById(id).Size) : End Using
                Next
                LocalMindModels.Folder = mind
                ' a LoRA that fits the small model, which this PC gets
                Dim head = System.Text.Encoding.UTF8.GetBytes("{""transformer_blocks.0.attn.to_q.lora_down.weight"":{""dtype"":""F16"",""shape"":[1,4096],""data_offsets"":[0,8192]}}")
                Directory.CreateDirectory(Path.Combine(_out, "store", "Loras"))
                File.WriteAllBytes(Path.Combine(_out, "store", "Loras", "Fine fur.safetensors"), BitConverter.GetBytes(CLng(head.Length)).Concat(head).Concat(New Byte(8191) {}).ToArray())
                f.TestLora()
                Wait(1500)
                Say(f.TestUses <> "", "the model that is used: " & f.TestUses)
                Say(f.TestLoraNames.Count = 2, "LoRAs in the list: " & String.Join(" | ", f.TestLoraNames))
                Shot(f, tag & "-6-lora")
                Say(LocalMindModels.Find(Asset.ById("qwenvae")) <> "" AndAlso LocalMindModels.Find(Asset.ById("lightning")) <> "" AndAlso LocalMindModels.Find(Asset.ById("qwen")) = "", "models of LocalMind found in another folder")
                ' an own copy of a file that LocalMind has: a real download of 64 MB
                Dim twice = Asset.ById("lightning")
                If _short AndAlso Not twice.HasOwn() Then
                    Dim first = twice.Source().Owner
                    Task.Run(Function() Downloader.EnsureAsync({"lightning"}, Nothing, CancellationToken.None, True)).GetAwaiter().GetResult()
                    Say(first = "LocalMind" AndAlso twice.HasOwn() AndAlso twice.Source().Owner = "ZoomClear", $"own copy downloaded although {first} has it: {twice.Target()}")
                    File.Delete(twice.Target())
                End If
                LocalMindEngineWorks(photos, gpu_)
                ' a pretended PastTint next to ZoomClear's folder, found without being chosen
                Dim tint = Path.Combine(Directory.GetParent(Paths.BaseDir).FullName, "PastTint"), models = Path.Combine(tint, "tools", "models")
                Directory.CreateDirectory(models)
                If _short Then
                    Using s = File.Create(Path.Combine(models, "seedvr2_7b_sharp_int8_convrot.safetensors")) : s.SetLength(Asset.ById("seed7b").Size) : End Using
                    LocalMindModels.Search()
                    Say(LocalMindModels.Reused({"seed7b"}).Count = 1 AndAlso LocalMindModels.OwnerOf(Asset.ById("seed7b").Target()) = "PastTint", "SeedVR2 of PastTint found: " & Asset.ById("seed7b").Target())
                    StartLooksForNothing(Path.Combine(photos, "cat.jpg"))
                End If
            Else
                Directory.Delete(Path.Combine(Directory.GetParent(Paths.BaseDir).FullName, "PastTint"), True)
                LocalMindModels.Search()
                LocalMindModels.Folder = ""
                Directory.Delete(Path.Combine(_out, "store"), True)
            End If
            Using d As New PhoneDialog(settings, phone)
                d.Show(f)
                Shot(d, tag & "-7-phone-off")
                Finish(d.Turn(True), 20)
                Say(phone.IsRunning, "phone server runs")
                Shot(d, tag & "-8-phone-on")
            End Using
            Finish(phone.StopAsync(), 10)
            For Each d In {(DirectCast(New SettingsDialog(settings), Form), "9-settings"), (New OldFilesDialog(TestOld(3)), "13-old-files"), (New OldFilesDialog(TestOld(9)), "14-old-files-many"), (New ModelsDialog(gpu_, settings), "10-models"), (New ModelsDialog(Nothing, settings), "11-models-no-card"), (New ModelsDialog(New GpuInfo With {.Name = "NVIDIA GeForce RTX 4070", .VramBytes = 12L << 30}, settings), "12-models-12gb")}
                Using d.Item1
                    d.Item1.Show(f)
                    Shot(d.Item1, tag & "-" & d.Item2)
                End Using
            Next
        End Using
        OldFilesWork(tag, New AppSettings With {.Device = "cpu", .PhoneKey = "ABCD2345"})
    End Sub
End Module
