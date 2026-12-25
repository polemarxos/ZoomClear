Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' ZoomClear.exe --selftest [folder for results] [folder with photos]: downloads the engine for PCs without a graphics card and
''' the small models, cleans a spot like a user would, and takes pictures of every window. Used by the automatic build.
''' </summary>
Public Module Tester
    Private _out As String
    Private _failed As Integer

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
        If opts.Length = 6 Then Return Shots(photos, opts)
        ' a PC without a card tries the models of small cards
        ModelPlan.Forced = New ModelPlan With {.Seed = "seed3b", .Draw = "noct"}
        Try
            Dim ids = Cleaner.Needs(New CleanOptions With {.Quality = "clean", .Faces = True}, Nothing)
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
        If e.Shared_ Is Nothing Then Return
        Try
            ModelPlan.Forced = New ModelPlan With {.Seed = "seed3b", .Draw = "noct"}
            Dim small = Path.Combine(_out, "lm-in.png"), big = Path.Combine(_out, "lm-fast.png"), clean = Path.Combine(_out, "lm-clean.png")
            ImageFiles.Save(ImageFiles.Load(Path.Combine(photos, "cat.jpg")).Crop(170, 80, 64, 64), small)
            Task.Run(Sub() e.Enlarge(small, big, Nothing, CancellationToken.None)).GetAwaiter().GetResult()
            Say(ImageFiles.Load(big).W = 256, "LocalMind's engine enlarged a picture")
            Task.Run(Sub() e.Restore(New List(Of (Input As String, Output As String)) From {(big, clean)}, _out, Nothing, CancellationToken.None)).GetAwaiter().GetResult()
            Say(ImageFiles.Load(clean).W = 256, "LocalMind's engine cleaned it with SeedVR2")
        Catch ex As Exception
            Say(False, "LocalMind's engine: " & ex.Message)
        Finally
            ModelPlan.Forced = Nothing
        End Try
    End Sub

    ''' <summary>Pictures for the web page: one real "flawless" job, shown in both languages. opts: x y w h scale pixels.</summary>
    Private Function Shots(photo As String, opts As String()) As Integer
        Dim n = opts.Select(Function(o) Integer.Parse(o)).ToArray(), stem = Path.GetFileNameWithoutExtension(photo)
        ModelPlan.Forced = New ModelPlan With {.Seed = "seed3b", .Draw = "noct"}
        Cleaner.TestPixels = n(5)
        Dim s As New Spot(n(0), n(1), n(2), n(3)), o_ As New CleanOptions With {.Quality = "perfect", .Scale = n(4), .Faces = False}
        Dim ids = Cleaner.Needs(o_, Nothing), r As CleanResult = Nothing
        Task.Run(Async Function()
                     Await Downloader.EnsureAsync(ids, Nothing, CancellationToken.None)
                     r = New Cleaner(Nothing).Run(ImageFiles.Load(photo), s, o_, Nothing, CancellationToken.None)
                 End Function).GetAwaiter().GetResult()
        ImageFiles.Save(r.Before, Path.Combine(_out, stem & "-before.png")) : ImageFiles.Save(r.Picture, Path.Combine(_out, stem & "-after.png"))
        File.WriteAllText(Path.Combine(_out, "note.txt"), r.Note & " " & r.Seconds.ToString("0"))
        For Each el In {True, False}
            For Each dark In {True, False}
                Lang.Greek = el : Theme.Dark = dark
                Dim tag = $"{stem}-{If(el, "el", "en")}-{If(dark, "dark", "light")}"
                Dim settings As New AppSettings With {.WindowW = Dip(1320), .WindowH = Dip(840), .Device = "cpu", .PhoneKey = "ABCD2345"}
                Using f As New MainForm(settings, Program.MakePhone(settings))
                    f.Show()
                    Finish(f.OpenAsync(photo), 30)
                    f.TestOptions("perfect", n(4))
                    f.TestSpot(s)
                    Shot(f, tag & "-spot")
                    f.TestShow(r)
                    Shot(f, tag & "-result")
                    f.Close()
                End Using
            Next
        Next
        Return 0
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
        Dim shown = c.Controls.Cast(Of Control).Where(Function(k) k.Visible AndAlso k.Width > 0 AndAlso k.Height > 0).ToList()
        For Each k In shown
            Dim id = $"{name}: {k.GetType().Name} '{k.Text}'"
            If k.Left < -1 OrElse k.Top < -1 OrElse k.Right > c.ClientSize.Width + 1 OrElse k.Bottom > c.ClientSize.Height + 1 Then Say(False, id & $" sticks out {k.Bounds} of {c.ClientSize}")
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
            f.TestOptions("max", 4)
            Shot(f, tag & "-2-spot")
            f.TestOptions("perfect", 4)
            Wait(2500)
            Say(f.TestMemory.Contains("RAM"), "bottom bar: " & f.TestMemory)
            Shot(f, tag & "-2-flawless")
            f.TestOptions("max", 4)
            f.TestSpot(New Spot(170, 90, 40, 40))
            Shot(f, tag & "-3-small-spot")
            If full Then
                For Each job In {(New Spot(150, 60, 160, 110), "fast", 4), (New Spot(170, 80, 64, 64), "clean", 2), (New Spot(170, 80, 40, 40), "fast", 8)}
                    f.TestSpot(job.Item1)
                    f.TestOptions(job.Item2, job.Item3)
                    Dim run_ = f.CleanAsync(False)
                    Wait(2500)
                    If job.Item2 = "clean" Then Shot(f, tag & "-4-working")
                    Dim ok = Finish(run_, 1500) AndAlso run_.IsCompletedSuccessfully AndAlso run_.Result
                    Dim r = f.TestResult
                    Say(ok AndAlso r.Picture.W = job.Item1.W * job.Item3 AndAlso r.Picture.H = job.Item1.H * job.Item3, $"{job.Item2} {job.Item3}x of {job.Item1.W} x {job.Item1.H}: {If(ok, r.Seconds.ToString("0.0") & " s, likeness " & Mixing.Locate(r.Before, r.Picture).Likeness.ToString("0.000"), run_.Exception?.ToString())}")
                    If Not ok Then Continue For
                    Say(Mixing.Locate(r.Before, r.Picture).Likeness > 0.9, "still the same picture")
                    Shot(f, tag & $"-5-{job.Item2}-{job.Item3}x")
                    ImageFiles.Save(r.Before, Path.Combine(_out, $"spot-{job.Item2}-{job.Item3}x-before.png"))
                    ImageFiles.Save(r.Picture, Path.Combine(_out, $"spot-{job.Item2}-{job.Item3}x-after.png"))
                Next
                Dim target = Path.Combine(_out, "saved.jpg"), last = f.TestResult
                f.SaveResult(target)
                Say(File.Exists(target) AndAlso ImageFiles.Load(target).W = last.Picture.W, "saved and opened again")
                Dim whole = Mixing.PutBack(f.Photo, last.Spot, last.Picture, 2)
                ImageFiles.Save(whole, Path.Combine(_out, "put-back.jpg"))
                Finish(f.OpenAsync(Path.Combine(photos, "officers.jpg")), 30)
                Using nets As New Nets(-1)
                    Dim one = FaceFinder.Find(nets, f.Photo, CancellationToken.None).OrderByDescending(Function(q) q.W).FirstOrDefault()
                    Say(one IsNot Nothing, "a face was found")
                    f.TestSpot(New Spot(CInt(one.X - one.W * 0.4), CInt(one.Y - one.H * 0.4), CInt(one.W * 1.8), CInt(one.H * 1.8)).Inside(f.Photo.W, f.Photo.H))
                End Using
                f.TestOptions("fast", 2)
                Dim face_ = f.CleanAsync(False)
                Say(Finish(face_, 1500) AndAlso face_.IsCompletedSuccessfully AndAlso face_.Result AndAlso f.TestResult.FaceCount > 0, $"faces repaired: {f.TestResult?.FaceCount}, {f.TestResult?.Seconds:0.0} s" & If(face_.Exception Is Nothing, "", face_.Exception.ToString()))
                Shot(f, tag & "-5-face")
            End If
            f.Size = f.MinimumSize
            f.TestOptions("max", 4)
            Shot(f, tag & "-6-smallest-window")
            f.TestOptions("perfect", 4)
            Shot(f, tag & "-6-smallest-flawless")
            Dim gpu_ As New GpuInfo With {.Name = "NVIDIA GeForce RTX 5070 Ti", .VramBytes = 16L << 30}
            ModelPlan.Forced = Nothing
            If full Then
                ' a pretended LocalMind that keeps its models in another folder
                Dim mind = Path.Combine(_out, "LocalMind"), store = Path.Combine(_out, "store", "Images")
                Directory.CreateDirectory(Path.Combine(mind, "Data")) : Directory.CreateDirectory(store)
                File.WriteAllText(Path.Combine(mind, "Data", "settings.json"), "{""ModelsFolder"": """ & Path.GetDirectoryName(store).Replace("\", "\\") & """}")
                For Each id In {"qwenvae", "lightning"}
                    Using s = File.Create(Path.Combine(store, id & ".safetensors")) : s.SetLength(Asset.ById(id).Size) : End Using
                Next
                LocalMindModels.Folder = mind
                Say(LocalMindModels.Reused({"qwenvae", "lightning", "noct"}).Count = 2, "models of LocalMind found in another folder")
                LocalMindEngineWorks(photos, gpu_)
            Else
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
            For Each d In {(DirectCast(New SettingsDialog(settings), Form), "9-settings"), (New ModelsDialog(gpu_), "10-models")}
                Using d.Item1
                    d.Item1.Show(f)
                    Shot(d.Item1, tag & "-" & d.Item2)
                End Using
            Next
            ModelPlan.Forced = New ModelPlan With {.Seed = "seed3b", .Draw = "noct"}
        End Using
    End Sub
End Module
