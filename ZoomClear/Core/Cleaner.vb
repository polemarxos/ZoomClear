Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

Public Class CleanResult
    Public Property Picture As Pic
    ''' <summary>The same spot, only enlarged: for the before/after view.</summary>
    Public Property Before As Pic
    Public Property Spot As Spot
    Public Property Scale As Integer
    Public Property FaceCount As Integer
    ''' <summary>Something the user should know, or empty.</summary>
    Public Property Note As String = ""
    Public Property Seconds As Double
End Class

Public Class StepReport
    Public Property Text As String
    ''' <summary>0 to 1 for the whole job.</summary>
    Public Property Fraction As Double
End Class

''' <summary>Cleans one spot of a photo, step by step.</summary>
Public Class Cleaner
    Private ReadOnly _engine As SdEngine, _gpuIndex As Integer

    Public Sub New(gpu As GpuInfo)
        _engine = New SdEngine(gpu)
        _gpuIndex = If(gpu Is Nothing, -1, gpu.Index)
    End Sub

    ''' <summary>The files a job with these options needs.</summary>
    Public Shared Function Needs(o As CleanOptions, gpu As GpuInfo) As String()
        Dim e As New SdEngine(gpu)
        o = o.Copy()
        While Not e.Plan.Allows(o.Quality) : o.Quality = Below(o.Quality) : End While
        Dim l As New List(Of String)
        l.AddRange(e.Assets())
        l.Add("nomos")
        If o.Faces Then l.AddRange({"onnxruntime", "directml", "yunet", "codeformer"})
        If o.Quality = "clean" OrElse o.Quality = "perfect" Then l.AddRange({e.Plan.Seed, "seedvae"})
        If o.Draws Then l.AddRange({e.Plan.Draw, "qwenvae", "qwenllm", "qwenvision", "lightning"})
        Return l.ToArray()
    End Function

    ''' <summary>What is used instead when a quality is not possible.</summary>
    Public Shared Function Below(quality As String) As String
        Return If(quality = "perfect", "max", If(quality = "max", "clean", "fast"))
    End Function

    Public Function Run(photo As Pic, spot As Spot, options As CleanOptions, report As Action(Of StepReport), ct As CancellationToken) As CleanResult
        Dim clock = Stopwatch.StartNew()
        Dim o = options.Copy()
        o.Fix()
        While Not _engine.Plan.Allows(o.Quality) : o.Quality = Below(o.Quality) : End While
        spot = spot.Inside(photo.W, photo.H)
        If Not spot.Usable Then Throw New ArgumentException(Lang.T("Το σημείο είναι πολύ μικρό. Κάνε μεγαλύτερο πλαίσιο.", "The spot is too small. Draw a larger frame."))
        If Limits.TooLarge(spot) Then Throw New ArgumentException(Lang.T("Το σημείο είναι πολύ μεγάλο. Κάνε μικρότερο πλαίσιο.", "The spot is too large. Draw a smaller frame."))
        Dim notes As New List(Of String)
        Dim scale = Limits.BestScale(spot, o.Scale)
        If scale < o.Scale Then notes.Add(Lang.T($"Μεγάλο σημείο: έγινε {scale}× αντί για {o.Scale}×.", $"Large spot: {scale}× was used instead of {o.Scale}×."))
        If o.Draws AndAlso Not Limits.MaxAllowed(spot) Then
            o.Quality = "clean"
            If Not _engine.Plan.Allows("clean") OrElse Asset.Missing({_engine.Plan.Seed, "seedvae"}).Count > 0 Then o.Quality = "fast"
            notes.Add(Lang.T("Πολύ μικρό σημείο για αυτή την ποιότητα: το AI θα μάντευε τι δείχνει, οπότε έγινε μόνο καθάρισμα.", "This spot is too small for this quality: the AI would guess what it shows, so it was only cleaned."))
        End If

        ' the share of the progress bar each step gets
        Dim faceShare = If(o.Faces, 0.12, 0.0), extra = If(o.Quality = "fast", 0.0, If(o.Quality = "clean", 0.5, If(o.Quality = "max", 0.65, 0.75)))
        Dim baseShare = 1 - faceShare - extra
        Dim from = 0.0
        Dim say = Sub(text As String, share As Double, f As Double) report?.Invoke(New StepReport With {.Text = text, .Fraction = Math.Min(1, from + share * f)})

        Dim folder = Paths.NewTemp()
        Try
            ' everything works on the spot with its surroundings; they are cut off at the end. The redrawing model needs many of them:
            ' a close-up of fur alone looks like skin to it, with the eyes in view it knows that it is a cat
            Dim around = If(o.Draws, spot.Around(Surroundings(o.Quality, spot), 64, photo.W, photo.H), spot.Around(0.1, 16, photo.W, photo.H))
            Dim source = photo.Crop(around.X, around.Y, around.W, around.H)
            Dim tw = around.W * scale, th = around.H * scale
            Dim plain = source.Resize(tw, th)

            Dim t1 = Lang.T("Μεγέθυνση και καθάρισμα", "Enlarging and cleaning")
            say(t1, baseShare, 0.02)
            Dim done = Enlarge(source, scale, folder, Sub(f) say(t1, baseShare, f), ct)
            If Not o.Strong Then done = Mixing.Blend(plain, done, 0.6)
            from += baseShare

            If o.Quality = "clean" Then
                Dim t2 = Lang.T("Βαθύ καθάρισμα", "Deep cleaning")
                say(t2, extra, 0.02)
                ' half of the untouched picture goes along, so that nothing the first step wiped away is lost
                Dim cleaned = Restore(Mixing.Blend(plain, done, 0.6), folder, Sub(f) say(t2, extra, f), ct)
                done = Mixing.Blend(done, Mixing.MatchColors(plain, cleaned), If(o.Strong, 1, 0.65))
                from += extra
            End If

            Dim count = 0
            If o.Faces Then
                Dim t3 = Lang.T("Πρόσωπα", "Faces")
                say(t3, faceShare, 0.05)
                Using nets As New Nets(_gpuIndex)
                    Dim faces = FaceFinder.Find(nets, source, ct).Where(Function(f) FaceRestorer.Usable(f)).ToList()
                    count = faces.Count
                    If count > 0 AndAlso o.FaceAmount > 0 Then
                        Dim better = FaceRestorer.Run(nets, source, done, scale, faces, 0.75, Sub(f) say(t3, faceShare, f), ct)
                        done = Mixing.Blend(done, better, o.FaceAmount)
                    End If
                End Using
                from += faceShare
            End If

            If o.Quality = "perfect" OrElse (o.Quality = "max" AndAlso o.DetailAmount > 0) Then
                Dim full = o.Quality = "perfect", share = If(full, extra * 0.6, extra)
                Dim t4 = Lang.T("Μέγιστη λεπτομέρεια", "Maximum detail")
                say(t4, share, 0.02)
                Dim changed = 0.0
                ' half of the untouched picture goes along: the first step wipes away faint texture that tells the model what it sees
                Dim drawn = Redraw(done, Mixing.Blend(plain, done, 0.5), folder, changed, Sub(f) say(t4, share, 0.1 + 0.85 * f), ct)
                If drawn Is Nothing Then
                    notes.Add(Lang.T("Το AI άλλαξε αυτό που δείχνει η φωτογραφία, οπότε κράτησα το αποτέλεσμα χωρίς τη λεπτομέρεια του AI.", "The AI changed what the photo shows, so the result without its detail was kept."))
                Else
                    done = Mixing.Blend(done, drawn, If(full, 1, o.DetailAmount))
                    If changed > 0.01 Then notes.Add(Lang.T("Το AI πρόσθεσε κάτι που δεν υπήρχε. Σε εκείνα τα σημεία κράτησα την καθαρισμένη φωτογραφία.", "The AI added something that was not there. Those places were taken from the cleaned photo."))
                End If
                from += share
                If full Then
                    ' the model drew at its own size; made sharp again at the final one
                    Dim t5 = Lang.T("Τελικό καθάρισμα", "Final cleaning")
                    say(t5, extra - share, 0.02)
                    done = Mixing.MatchColors(done, Restore(done, folder, Sub(f) say(t5, extra - share, f), ct))
                End If
            End If

            Dim cx = (spot.X - around.X) * scale, cy = (spot.Y - around.Y) * scale, cw = spot.W * scale, ch = spot.H * scale
            say(Lang.T("Έτοιμο", "Done"), 0, 0)
            report?.Invoke(New StepReport With {.Text = Lang.T("Έτοιμο", "Done"), .Fraction = 1})
            Log.Write($"Spot {spot.W} x {spot.H}, {scale}x, {o.Quality}, {count} faces: {clock.Elapsed.TotalSeconds:0.0} s")
            Return New CleanResult With {.Picture = done.Crop(cx, cy, cw, ch), .Before = plain.Crop(cx, cy, cw, ch), .Spot = spot, .Scale = scale, .FaceCount = count,
                .Note = String.Join(" ", notes), .Seconds = clock.Elapsed.TotalSeconds}
        Finally
            Try
                Directory.Delete(folder, True)
            Catch
            End Try
        End Try
    End Function

    ''' <summary>
    ''' How much around the spot the redrawing model sees. "perfect" looks closer, so that the spot itself gets more of the model's
    ''' pixels; a small spot still needs a lot around it to be understood.
    ''' </summary>
    Public Shared Function Surroundings(quality As String, s As Spot) As Double
        If quality <> "perfect" Then Return 0.5
        Return Math.Clamp(0.5 - (Math.Max(s.W, s.H) - 150) / 750.0, 0.15, 0.5)
    End Function

    Private Function Enlarge(source As Pic, scale As Integer, folder As String, progress As Action(Of Double), ct As CancellationToken) As Pic
        Dim once = Function(p As Pic, name As String, a As Double, b As Double) As Pic
                       Dim i = Path.Combine(folder, name & "-in.png"), o = Path.Combine(folder, name & "-out.png")
                       ImageFiles.Save(p, i)
                       _engine.Enlarge(i, o, Sub(f) progress(a + (b - a) * f), ct)
                       Return ImageFiles.Load(o)
                   End Function
        If scale = 8 Then
            ' 4x, half of it back, 4x again: the second pass starts from an already clean picture
            Dim first = once(source, "a", 0, 0.3)
            Return Fit(once(first.Resize(source.W * 2, source.H * 2), "b", 0.3, 1), source.W * 8, source.H * 8)
        End If
        Return Fit(once(source, "a", 0, 1), source.W * scale, source.H * scale)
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

    Private Function Restore(p As Pic, folder As String, progress As Action(Of Double), ct As CancellationToken) As Pic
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
            _engine.Restore(files, folder, Nothing, ct)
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
    Public Shared Function DrawSize(w As Integer, h As Integer, vramGb As Double) As (W As Integer, H As Integer)
        Dim most = If(TestPixels > 0, TestPixels, If(vramGb >= 15, 2100000.0, 1050000.0))
        Dim k = Math.Sqrt(Math.Clamp(CDbl(w) * h, Math.Min(1000000.0, most), most) / (CDbl(w) * h))
        Return (Math.Clamp(CInt(Math.Round(w * k / 32)) * 32, 256, 2560), Math.Clamp(CInt(Math.Round(h * k / 32)) * 32, 256, 2560))
    End Function

    ''' <summary>Nothing when the redrawn picture no longer shows the same thing.</summary>
    Private Function Redraw(p As Pic, look As Pic, folder As String, ByRef changed As Double, progress As Action(Of Double), ct As CancellationToken) As Pic
        Dim size = DrawSize(p.W, p.H, _engine.VramGb)
        Dim i = Path.Combine(folder, "draw-in.png"), o = Path.Combine(folder, "draw-out.png")
        Dim input = Fit(p, size.W, size.H)
        ImageFiles.Save(Fit(look, size.W, size.H), i)
        _engine.Redraw(i, o, size.W, size.H, 42, progress, ct)
        Dim drawn = Fit(ImageFiles.Load(o), size.W, size.H)
        Dim place = Mixing.Locate(input, drawn), far = Mixing.ColorDistance(input, drawn)
        Log.Write($"Redrawn picture: likeness {place.Likeness:0.000}, colours {far:0.0}, moved {place.Dx * size.W:0.0} / {place.Dy * size.W:0.0} px, zoom {place.Zoom:0.000}")
        If Not SameThing(place.Likeness, far) Then Return Nothing
        Dim checked = Mixing.Guard(input, Mixing.MatchColors(input, Mixing.MoveBack(drawn, place, input)), changed)
        Log.Write($"Changed places taken back: {changed * 100:0.0} %")
        If changed > 0.3 Then Return Nothing
        Return Fit(checked, p.W, p.H)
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
