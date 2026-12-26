Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

Public Class CleanResult
    Public Property Picture As Pic
    ''' <summary>The same spot, only enlarged: for the before/after view.</summary>
    Public Property Before As Pic
    Public Property Spot As Spot
    Public Property Scale As Integer
    ''' <summary>Something the user should know, or empty.</summary>
    Public Property Note As String = ""
    Public Property Seconds As Double
End Class

Public Class StepReport
    Public Property Text As String
    ''' <summary>0 to 1 for the whole job.</summary>
    Public Property Fraction As Double
End Class

''' <summary>One spot of a photo: the chosen Qwen-Image model redraws it from closer up, then SeedVR2 enlarges that to the final size.</summary>
Public Class Cleaner
    Private ReadOnly _engine As SdEngine

    Public Sub New(gpu As GpuInfo)
        _engine = New SdEngine(gpu)
    End Sub

    ''' <summary>The files a job needs: the model that draws with its parts, and SeedVR2.</summary>
    Public Shared Function Needs(gpu As GpuInfo, Optional draw As String = "auto") As String()
        Dim e As New SdEngine(gpu)
        Return e.Assets().Concat(DrawModel.Choose(draw, gpu).Files).Concat({e.Plan.Seed, "seedvae"}).ToArray()
    End Function

    Public Function Run(photo As Pic, spot As Spot, options As CleanOptions, report As Action(Of StepReport), ct As CancellationToken) As CleanResult
        Dim clock = Stopwatch.StartNew()
        Dim o = options.Copy()
        o.Fix()
        Dim model = DrawModel.Choose(o.Draw, _engine.VramGb), lora = Loras.Find(o.Lora, model.Id)
        spot = spot.Inside(photo.W, photo.H)
        If Not spot.Usable Then Throw New ArgumentException(Lang.T("Το σημείο είναι πολύ μικρό. Κάνε μεγαλύτερο πλαίσιο.", "The spot is too small. Draw a larger frame."))
        If Limits.TooLarge(spot) Then Throw New ArgumentException(Lang.T("Το σημείο είναι πολύ μεγάλο. Κάνε μικρότερο πλαίσιο.", "The spot is too large. Draw a smaller frame."))
        Dim notes As New List(Of String)
        Dim scale = Limits.BestScale(spot, o.Scale)
        If scale < o.Scale Then notes.Add(Lang.T($"Μεγάλο σημείο: έγινε {scale}× αντί για {o.Scale}×.", $"Large spot: {scale}× was used instead of {o.Scale}×."))
        Dim redraw_ = Limits.RedrawAllowed(spot)
        If Not redraw_ Then notes.Add(Lang.T("Πολύ μικρό σημείο: το AI θα μάντευε τι δείχνει, οπότε έγινε μόνο μεγέθυνση.", "Very small spot: the AI would guess what it shows, so it was only enlarged."))

        If redraw_ AndAlso o.Lora <> "" AndAlso lora Is Nothing Then notes.Add(Lang.T($"Το LoRA που διάλεξες δεν ταιριάζει στο {model.Title} ή δεν βρέθηκε, οπότε έγινε χωρίς αυτό.", $"The LoRA you chose does not fit {model.Title} or was not found, so it was not used."))

        ' the share of the progress bar the first step gets
        Dim first = If(redraw_, 0.6, 0.0)
        Dim say = Sub(text As String, f As Double) report?.Invoke(New StepReport With {.Text = text, .Fraction = Math.Clamp(f, 0, 1)})

        Dim folder = Paths.NewTemp()
        Try
            ' everything works on the spot with its surroundings; they are cut off at the end. The redrawing model needs many of them:
            ' a close-up of fur alone looks like skin to it, with the eyes in view it knows that it is a cat
            Dim around = If(redraw_, spot.Around(Surroundings(spot), 64, photo.W, photo.H), spot.Around(0.1, 16, photo.W, photo.H))
            Dim source = photo.Crop(around.X, around.Y, around.W, around.H)
            Dim tw = around.W * scale, th = around.H * scale
            Dim plain = source.Resize(tw, th), done = plain

            If redraw_ Then
                Dim t1 = Lang.T($"Το {model.Title} ζωγραφίζει τη λεπτομέρεια", $"{model.Title} draws the detail")
                say(t1, 0.02)
                Dim changed = 0.0
                Dim drawn = Redraw(source, model, lora, folder, changed, Sub(f) say(t1, first * (0.1 + 0.85 * f)), ct)
                If drawn Is Nothing Then
                    notes.Add(Lang.T("Το AI άλλαξε αυτό που δείχνει η φωτογραφία, οπότε κράτησα το σημείο χωρίς τη λεπτομέρεια του AI.", "The AI changed what the photo shows, so the spot was kept without its detail."))
                Else
                    ' gentle: closer to the photo
                    done = Mixing.Blend(plain, Fit(drawn, tw, th), If(o.Strong, 1, 0.65))
                    If changed > 0.01 Then notes.Add(Lang.T("Το AI πρόσθεσε κάτι που δεν υπήρχε. Σε εκείνα τα σημεία κράτησα τη φωτογραφία.", "The AI added something that was not there. Those places were taken from the photo."))
                End If
            End If

            Dim t2 = Lang.T("Το SeedVR2 μεγεθύνει", "SeedVR2 enlarges")
            say(t2, first + 0.02)
            done = Mixing.MatchColors(done, Enlarge(done, folder, Sub(f) say(t2, first + (1 - first) * f), ct))

            Dim cx = (spot.X - around.X) * scale, cy = (spot.Y - around.Y) * scale, cw = spot.W * scale, ch = spot.H * scale
            say(Lang.T("Έτοιμο", "Done"), 1)
            Log.Write($"Spot {spot.W} x {spot.H}, {scale}x{If(redraw_, ", " & model.Title, ", only enlarged")}: {clock.Elapsed.TotalSeconds:0.0} s")
            Return New CleanResult With {.Picture = done.Crop(cx, cy, cw, ch), .Before = plain.Crop(cx, cy, cw, ch), .Spot = spot, .Scale = scale,
                .Note = String.Join(" ", notes), .Seconds = clock.Elapsed.TotalSeconds}
        Finally
            Try
                Directory.Delete(folder, True)
            Catch
            End Try
        End Try
    End Function

    ''' <summary>
    ''' How much around the spot the redrawing model sees: little for a large spot, so that the spot itself gets most of the model's
    ''' pixels; a small one needs a lot around it to be understood.
    ''' </summary>
    Public Shared Function Surroundings(s As Spot) As Double
        Return Math.Clamp(0.5 - (Math.Max(s.W, s.H) - 150) / 750.0, 0.15, 0.5)
    End Function

    Private Shared Function Fit(p As Pic, w As Integer, h As Integer) As Pic
        Return If(p.W = w AndAlso p.H = h, p, p.Resize(w, h))
    End Function

    ''' <summary>Where the parts of a long side begin: equal parts of at most size, overlapping by at least lap.</summary>
    Public Shared Function Parts(length As Integer, size As Integer, lap As Integer) As Integer()
        If length <= size Then Return {0}
        Dim n = CInt(Math.Ceiling((length - lap) / CDbl(size - lap)))
        Return Enumerable.Range(0, n).Select(Function(i) CInt(Math.Round(i * (length - size) / CDbl(n - 1)))).ToArray()
    End Function

    ''' <summary>SeedVR2 over the picture at its final size, in parts that fit the card.</summary>
    Private Function Enlarge(p As Pic, folder As String, progress As Action(Of Double), ct As CancellationToken) As Pic
        Dim size = If(_engine.VramGb >= 15, 1024, If(_engine.VramGb >= 11.5, 768, 512))
        Const Lap As Integer = 96
        Dim xs = Parts(p.W, size, Lap), ys = Parts(p.H, size, Lap)
        Dim w = Math.Min(size, p.W), h = Math.Min(size, p.H)
        Dim files As New List(Of (Input As String, Output As String))
        For Each y In ys
            For Each x In xs
                Dim n = files.Count
                files.Add((Path.Combine(folder, $"part{n}.png"), Path.Combine(folder, $"clean{n}.png")))
                ImageFiles.Save(p.Crop(x, y, w, h), files(n).Input)
            Next
        Next
        ' the engine tells nothing about single parts, but each finished one is a new file
        Using watch As New Timer(Sub() progress(Math.Min(0.97, files.Where(Function(f) File.Exists(f.Output)).Count() / CDbl(files.Count))), Nothing, 500, 500)
            _engine.Enlarge(files, folder, Nothing, ct)
        End Using
        If files.Count = 1 Then Return Fit(ImageFiles.Load(files(0).Output), p.W, p.H)
        Dim sum(p.W * p.H * 3 - 1) As Single, weight(p.W * p.H - 1) As Single
        Dim k = 0
        For Each y0 In ys
            For Each x0 In xs
                Dim t = Fit(ImageFiles.Load(files(k).Output), w, h)
                k += 1
                For y = 0 To h - 1
                    Dim wy = Math.Min(1.0F, Math.Min(If(y0 = 0, 1.0F, (y + 1) / CSng(Lap)), If(y0 + h >= p.H, 1.0F, (h - y) / CSng(Lap))))
                    For x = 0 To w - 1
                        Dim g = wy * Math.Min(1.0F, Math.Min(If(x0 = 0, 1.0F, (x + 1) / CSng(Lap)), If(x0 + w >= p.W, 1.0F, (w - x) / CSng(Lap))))
                        Dim i = (y0 + y) * p.W + x0 + x, j = (y * w + x) * 3
                        weight(i) += g
                        sum(i * 3) += t.D(j) * g : sum(i * 3 + 1) += t.D(j + 1) * g : sum(i * 3 + 2) += t.D(j + 2) * g
                    Next
                Next
            Next
        Next
        Dim r As New Pic(p.W, p.H)
        For i = 0 To weight.Length - 1
            Dim g = Math.Max(0.000001F, weight(i))
            r.D(i * 3) = Pic.ToByte(sum(i * 3) / g) : r.D(i * 3 + 1) = Pic.ToByte(sum(i * 3 + 1) / g) : r.D(i * 3 + 2) = Pic.ToByte(sum(i * 3 + 2) / g)
        Next
        Return r
    End Function

    ''' <summary>Only for tests: a picture that a processor can draw in half an hour.</summary>
    Friend Shared Property TestPixels As Double

    ''' <summary>The size the model works at: about one megapixel (two on large cards), sides that divide by 32.</summary>
    Public Shared Function DrawSize(w As Integer, h As Integer, vramGb As Double, Optional best As Double = 2100000) As (W As Integer, H As Integer)
        Dim most = If(TestPixels > 0, TestPixels, If(vramGb >= 15, best, 1050000.0))
        Dim k = Math.Sqrt(Math.Clamp(CDbl(w) * h, Math.Min(1000000.0, most), most) / (CDbl(w) * h))
        Return (Math.Clamp(CInt(Math.Round(w * k / 32)) * 32, 256, 2560), Math.Clamp(CInt(Math.Round(h * k / 32)) * 32, 256, 2560))
    End Function

    ''' <summary>The redrawn picture at the size of the model; Nothing when it no longer shows the same thing.</summary>
    Private Function Redraw(source As Pic, model As DrawModel, lora As ExtraLora, folder As String, ByRef changed As Double, progress As Action(Of Double), ct As CancellationToken) As Pic
        Dim size = DrawSize(source.W, source.H, _engine.VramGb, model.MostPixels)
        Dim i = Path.Combine(folder, "draw-in.png"), o = Path.Combine(folder, "draw-out.png")
        Dim input = source.Resize(size.W, size.H)
        ImageFiles.Save(input, i)
        _engine.Redraw(model, lora, i, o, size.W, size.H, 42, progress, ct)
        Dim drawn = Fit(ImageFiles.Load(o), size.W, size.H)
        Dim place = Mixing.Locate(input, drawn), far = Mixing.ColorDistance(input, drawn)
        Log.Write($"Redrawn picture: likeness {place.Likeness:0.000}, colours {far:0.0}, moved {place.Dx * size.W:0.0} / {place.Dy * size.W:0.0} px, zoom {place.Zoom:0.000}")
        If Not SameThing(place.Likeness, far) Then Return Nothing
        Dim checked = Mixing.Guard(input, Mixing.MatchColors(input, Mixing.MoveBack(drawn, place, input)), changed)
        Log.Write($"Changed places taken back: {changed * 100:0.0} %")
        Return If(changed > 0.3, Nothing, checked)
    End Function

    Public Shared Function SameThing(likeness As Double, colors As Double) As Boolean
        Return likeness >= 0.86 AndAlso colors <= 34
    End Function
End Class

''' <summary>One job at a time, whether it comes from the window or from a phone.</summary>
Public Module JobQueue
    Private ReadOnly _one As New SemaphoreSlim(1, 1)

    Public Async Function RunAsync(photo As Pic, spot As Spot, options As CleanOptions, device As String, report As Action(Of StepReport), ct As CancellationToken) As Task(Of CleanResult)
        If _one.CurrentCount = 0 Then report?.Invoke(New StepReport With {.Text = Lang.T("Περιμένει να τελειώσει η προηγούμενη εργασία", "Waiting for the previous job"), .Fraction = 0})
        Await _one.WaitAsync(ct).ConfigureAwait(False)
        Try
            Return Await Task.Run(Function() New Cleaner(Gpu.Choose(device)).Run(photo, spot, options, report, ct), ct).ConfigureAwait(False)
        Finally
            _one.Release()
        End Try
    End Function
End Module
