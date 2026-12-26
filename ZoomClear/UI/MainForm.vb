Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>The main window: the photo on the left, the choices on the right.</summary>
Public Class MainForm
    Inherits Form

    Private ReadOnly _set As AppSettings
    Private ReadOnly _top As New Panel, _side As New Panel, _bar As New Panel
    Private ReadOnly _empty As New EmptyView
    Private ReadOnly _view As New Viewer
    Private ReadOnly _open As Btn, _paste As Btn, _phoneBtn As Btn, _update As Btn, _gear As Btn
    Private ReadOnly _scale As Segments, _strong As Segments, _which As Segments
    Private ReadOnly _model As New Choice, _lora As New Choice
    Private ReadOnly _go As Btn, _save As Btn, _copy As Btn, _put As Btn, _fit As Btn
    Private ReadOnly _labels As New List(Of (Label As Label, Above As Control))
    Private ReadOnly _hint As New Label, _status As New Label, _zoomText As New Label, _memory As New Label, _uses As New Label
    Private ReadOnly _tip As New ToolTip
    Private ReadOnly _clock As New System.Windows.Forms.Timer With {.Interval = 1500}
    Private _reading As Boolean
    Private ReadOnly _job As New JobCard With {.Visible = False}
    Private ReadOnly _phone As PhoneServer
    Private _photo As Pic, _file As String = ""
    Private _result As CleanResult
    Private _stop As CancellationTokenSource
    Private _info As UpdateInfo
    Private _closing As Boolean

    ''' <summary>The language or the colours changed: Program opens the window again.</summary>
    Public Property Rebuild As Boolean

    Public Sub New(settings As AppSettings, phone As PhoneServer, Optional photo As Pic = Nothing, Optional file As String = "")
        _set = settings
        _phone = phone
        AutoScaleMode = AutoScaleMode.None
        Text = "ZoomClear"
        Icon = Theme.AppIcon()
        Font = Theme.F(9.5F)
        BackColor = Theme.Back
        ForeColor = Theme.Ink
        KeyPreview = True
        AllowDrop = True
        DoubleBuffered = True
        MinimumSize = New Size(Dip(940), Dip(620))
        StartPosition = FormStartPosition.CenterScreen
        Dim area = Screen.PrimaryScreen.WorkingArea
        Size = New Size(Math.Min(area.Width, If(settings.WindowW > 0, settings.WindowW, Dip(1280))), Math.Min(area.Height, If(settings.WindowH > 0, settings.WindowH, Dip(820))))
        If settings.Maximized Then WindowState = FormWindowState.Maximized

        _open = New Btn(Lang.T("Άνοιγμα", "Open"), "folder", Look.Primary)
        _paste = New Btn(Lang.T("Επικόλληση", "Paste"), "paste")
        _phoneBtn = New Btn(Lang.T("Κινητό", "Phone"), "phone")
        _update = New Btn(Lang.T("Ενημέρωση", "Update"), "export", Look.Primary) With {.Visible = False}
        _gear = New Btn("", "gear")
        _top.BackColor = Theme.Panel : _side.BackColor = Theme.Panel : _bar.BackColor = Theme.Panel
        _top.Controls.AddRange({_open, _paste, _phoneBtn, _update, _gear})

        Dim o = settings.Options
        _scale = New Segments(("2", "2×"), ("4", "4×"), ("8", "8×")) With {.Value = o.Scale.ToString()}
        _strong = New Segments(("0", Lang.T("Ήπιο", "Gentle")), ("1", Lang.T("Δυνατό", "Strong"))) With {.Value = If(o.Strong, "1", "0")}
        _model.Add("auto", Lang.T("Αυτόματα: ", "Automatic: ") & DrawModel.Choose("auto", Gpu.Choose(settings.Device)).Title)
        For Each m In DrawModel.All : _model.Add(m.Id, $"{m.Title} · {m.Steps} " & Lang.T("βήματα", "steps")) : Next
        _model.Value = o.Draw
        _model.Height = Dip(36)
        Head(Lang.T("Μοντέλο AI", "AI model"), _model)
        _lora.Height = Dip(36)
        _lora.Add("", NoLora)
        If o.Lora <> "" Then _lora.Add(o.Lora, Path.GetFileNameWithoutExtension(o.Lora))
        _lora.Value = o.Lora
        _uses.UseMnemonic = False : _uses.ForeColor = Theme.Dim_ : _uses.Font = Theme.F(8.5F) : _uses.AutoEllipsis = True
        Head(Lang.T("LoRA από LocalMind και PastTint", "LoRA from LocalMind and PastTint"), _lora)
        Head(Lang.T("Μεγέθυνση", "Enlarge"), _scale)
        Head(Lang.T("Καθάρισμα", "Cleaning"), _strong)
        _hint.UseMnemonic = False : _hint.ForeColor = If(Theme.Dark, Color.FromArgb(255, 201, 163), Color.FromArgb(160, 78, 20)) : _hint.Font = Theme.F(8.5F)
        _go = New Btn(Lang.T("Καθάρισε το σημείο", "Clean this spot"), "magic", Look.Primary)
        _save = New Btn(Lang.T("Αποθήκευση", "Save"), "export", Look.Primary)
        _copy = New Btn(Lang.T("Αντιγραφή", "Copy"), "copy")
        _put = New Btn(Lang.T("Βάλ' το στη φωτογραφία", "Put it into the photo"), "put")
        _side.Controls.AddRange({_model, _uses, _lora, _scale, _strong, _hint, _go, _save, _copy, _put, _job})

        _which = New Segments(("photo", Lang.T("Φωτογραφία", "Photo")), ("result", Lang.T("Αποτέλεσμα", "Result"))) With {.Value = "photo"}
        _status.UseMnemonic = False : _status.ForeColor = Theme.Dim_ : _status.Font = Theme.F(9) : _status.AutoEllipsis = True : _status.TextAlign = ContentAlignment.MiddleLeft
        _zoomText.UseMnemonic = False : _zoomText.ForeColor = Theme.Dim_ : _zoomText.Font = Theme.F(9) : _zoomText.TextAlign = ContentAlignment.MiddleRight
        _fit = New Btn("", "fit") With {.Height = Dip(32)}
        _memory.UseMnemonic = False : _memory.ForeColor = Theme.Dim_ : _memory.Font = Theme.F(9) : _memory.TextAlign = ContentAlignment.MiddleRight
        _bar.Controls.AddRange({_which, _status, _memory, _zoomText, _fit})
        Controls.AddRange({_top, _side, _bar, _empty, _view})

        AddHandler _open.Click, Sub() ChooseFile()
        AddHandler _empty.Click, Sub() ChooseFile()
        AddHandler _paste.Click, Sub() PastePicture()
        AddHandler _phoneBtn.Click, Sub() ShowPhone()
        AddHandler _gear.Click, Sub() ShowSettings()
        AddHandler _update.Click, Async Sub() Await UpdateNow()
        AddHandler _go.Click, Async Sub() Await CleanAsync(True)
        AddHandler _save.Click, Sub() SaveResult(Nothing)
        AddHandler _copy.Click, Sub() CopyResult()
        AddHandler _put.Click, Sub() PutIntoPhoto()
        AddHandler _job.CancelClicked, Sub() _stop?.Cancel()
        AddHandler _which.Changed, Sub() Switch_(_which.Value = "result")
        AddHandler _fit.Click, Sub() _view.FitView()
        AddHandler _view.SpotChanged, Sub() Refresh_()
        AddHandler _view.ViewChanged, Sub() _zoomText.Text = _view.ZoomPercent & "%"
        For Each c In {_scale, _strong}
            AddHandler c.Changed, Sub() Remember()
        Next
        AddHandler _model.Changed, Sub()
                                       Remember()
                                       ListLoras()
                                   End Sub
        AddHandler _lora.Changed, Sub()
                                      _set.Options.Lora = _lora.Value
                                      _set.Save()
                                  End Sub
        ' the lists are filled when someone wants them, not at the start
        AddHandler _lora.MouseEnter, Sub() If Not _listed Then ListLoras()
        AddHandler _phone.Used, AddressOf PhoneUsed
        AddHandler _clock.Tick, Async Sub() Await ReadMemory()
        _clock.Start()

        _view.ScaleShown = o.Scale
        If photo IsNot Nothing Then SetPhoto(photo, file)
        LayoutView()
        Refresh_()
    End Sub

    Private Shared ReadOnly Property NoLora As String
        Get
            Return Lang.T("Χωρίς LoRA", "No LoRA")
        End Get
    End Property

    Private _listed As Boolean

    ''' <summary>Fills the list with the LoRAs that fit the chosen model, and shows the real name of the model's file.</summary>
    Friend Async Sub ListLoras()
        _listed = True
        Dim id = DrawModel.Choose(_set.Options.Draw, Gpu.Choose(_set.Device)).Id, found As List(Of ExtraLora) = Nothing, net As (File As String, Owner As String) = ("", ""), full = ""
        Try
            Await Task.Run(Sub()
                               Dim a = Asset.ById(DrawModel.Choose(id, 0).Net)
                               net = a.Source()
                               full = a.Target()
                               found = Loras.ForModel(id)
                           End Sub)
        Catch ex As Exception
            Log.Write("Could not list the LoRAs", ex)
        End Try
        ' the model can have changed again in the meantime
        If found Is Nothing OrElse IsDisposed OrElse id <> DrawModel.Choose(_set.Options.Draw, Gpu.Choose(_set.Device)).Id Then Return
        _uses.Text = If(net.Owner = "", Lang.T("Δεν έχει κατέβει: ", "Not downloaded: "), net.Owner & ": ") & Path.GetFileNameWithoutExtension(net.File)
        _tip.SetToolTip(_uses, If(net.Owner = "", net.File, full))
        _lora.Clear()
        _lora.Add("", NoLora)
        For Each l In found : _lora.Add(l.File, l.Title & " · " & LocalMindModels.OwnerOf(l.File)) : Next
        _lora.Value = _set.Options.Lora
        If _lora.Value <> _set.Options.Lora Then
            _set.Options.Lora = ""
            _set.Save()
        End If
    End Sub

    Private Sub Head(text As String, below As Control)
        Dim l As New Label With {.Text = text, .UseMnemonic = False, .Font = Theme.F(9, True), .ForeColor = Theme.Dim_}
        _labels.Add((l, below))
        _side.Controls.Add(l)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.TitleBar(Me)
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If Program.SelfTest IsNot Nothing Then Return
        Dim gpu_ = Gpu.Choose(_set.Device)
        OldFilesDialog.Open(Me, _set, gpu_, True)
        If _set.PhoneAtStart AndAlso Not _phone.IsRunning Then
            Try
                Await _phone.StartAsync(_set.PhonePort, _set.PhoneKey)
            Catch ex As Exception
                Say(ex.Message)
            End Try
        End If
        Refresh_()
        Try
            _info = Await Updater.CheckAsync()
            If _info IsNot Nothing AndAlso Not IsDisposed Then
                _update.Text = Lang.T("Ενημέρωση ", "Update ") & _info.Version.ToString(3)
                _update.Fit()
                _update.Visible = True
                LayoutView()
            End If
        Catch ex As Exception
            Log.Write("Could not look for updates: " & ex.Message)
        End Try
    End Sub

    ' ---------- places ----------

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If _side IsNot Nothing AndAlso _labels.Count > 0 AndAlso WindowState <> FormWindowState.Minimized Then LayoutView()
    End Sub

    Private Sub LayoutView()
        If _which Is Nothing Then Return
        Dim w = ClientSize.Width, h = ClientSize.Height, topH = Dip(56), sideW = Dip(332), barH = Dip(50)
        _top.Bounds = New Rectangle(0, 0, w, topH)
        Dim x = Dip(12)
        For Each b In {_open, _paste, _phoneBtn}
            b.Location = New Point(x, Dip(10))
            x += b.Width + Dip(8)
        Next
        _gear.Location = New Point(w - _gear.Width - Dip(12), Dip(10))
        _update.Location = New Point(_gear.Left - _update.Width - Dip(8), Dip(10))
        _side.Bounds = New Rectangle(w - sideW, topH + 1, sideW, h - topH - 1)
        Dim viewH = h - topH - 1 - barH
        _view.Bounds = New Rectangle(0, topH + 1, w - sideW - 1, viewH)
        _empty.Bounds = _view.Bounds
        _bar.Bounds = New Rectangle(0, topH + 1 + viewH, w - sideW - 1, barH)
        For Each c In {DirectCast(_zoomText, Control), _fit, _status} : c.Visible = _photo IsNot Nothing : Next
        _which.Bounds = New Rectangle(Dip(12), Dip(6), Dip(240), Dip(38))
        _which.Visible = _result IsNot Nothing
        _fit.Location = New Point(_bar.Width - _fit.Width - Dip(12), Dip(9))
        _zoomText.Bounds = New Rectangle(_fit.Left - Dip(64), Dip(10), Dip(56), Dip(30))
        Dim mw = If(_memory.Text = "", 0, TextRenderer.MeasureText(_memory.Text, _memory.Font, Size.Empty, TextFormatFlags.NoPrefix).Width + Dip(6))
        _memory.Bounds = New Rectangle(If(_photo Is Nothing, _bar.Width - Dip(12), _zoomText.Left - Dip(4)) - mw, Dip(10), mw, Dip(30))
        Dim sx = If(_result IsNot Nothing, _which.Right + Dip(14), Dip(14))
        _status.Bounds = New Rectangle(sx, Dip(10), Math.Max(10, _memory.Left - sx - Dip(6)), Dip(30))

        If _status.Width < Dip(90) Then _status.Visible = False
        Dim m = Dip(16), cw = sideW - 2 * m, y = Dip(12)
        Dim place = Sub(c As Control, gap As Integer)
                        For Each l In _labels.Where(Function(q) q.Above Is c)
                            l.Label.Bounds = New Rectangle(m, y, cw, Dip(20))
                            y += Dip(23)
                        Next
                        c.Bounds = New Rectangle(m, y, cw, c.Height)
                        y += c.Height + Dip(gap)
                    End Sub
        place(_model, 4)
        _uses.Bounds = New Rectangle(m, y, cw, Dip(18))
        y += Dip(24)
        place(_lora, 14)
        place(_scale, 14)
        place(_strong, 12)
        ' the buttons sit at the bottom
        Dim yb = _side.Height - Dip(16)
        If _result IsNot Nothing AndAlso Not _job.Visible Then
            _put.Bounds = New Rectangle(m, yb - Dip(38), cw, Dip(38)) : yb = _put.Top - Dip(8)
            Dim half = (cw - Dip(8)) \ 2
            _save.Bounds = New Rectangle(m, yb - Dip(38), half, Dip(38))
            _copy.Bounds = New Rectangle(m + half + Dip(8), yb - Dip(38), cw - half - Dip(8), Dip(38))
            yb = _save.Top - Dip(8)
        End If
        _job.Bounds = New Rectangle(m - Dip(8), yb - _job.Height, cw + Dip(16), _job.Height)
        _go.Bounds = New Rectangle(m, yb - Dip(44), cw, Dip(44))
        yb = If(_job.Visible, _job.Top, _go.Top) - Dip(6)
        Dim need = If(_hint.Text = "", 0, TextRenderer.MeasureText(_hint.Text, _hint.Font, New Size(cw, 999), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height + Dip(4))
        _hint.Bounds = New Rectangle(m, Math.Max(y, yb - need), cw, Math.Max(0, Math.Min(need, yb - y)))
        _hint.Visible = need > 0 AndAlso yb - y >= need
    End Sub

    ''' <summary>Shows and enables what fits the moment.</summary>
    Private Sub Refresh_()
        If IsDisposed Then Return
        Dim s = _view.Spot, busy = _stop IsNot Nothing
        _empty.Visible = _photo Is Nothing
        _view.Visible = _photo IsNot Nothing
        _view.Locked = busy
        _job.Visible = busy
        _go.Visible = Not busy
        _go.Kind = If(_view.ShowsResult, Look.Normal, Look.Primary)
        _go.Invalidate()
        _go.Enabled = _photo IsNot Nothing AndAlso s.Usable AndAlso Not Limits.TooLarge(s)
        For Each b In {_save, _copy, _put} : b.Visible = _result IsNot Nothing AndAlso Not busy : Next
        _phoneBtn.Checked = _phone.IsRunning
        Dim t = ""
        If Not busy AndAlso _photo IsNot Nothing AndAlso s.Usable Then
            If Limits.TooLarge(s) Then
                t = Lang.T("Πολύ μεγάλο σημείο. Κάνε μικρότερο πλαίσιο.", "The spot is too large. Draw a smaller frame.")
            ElseIf Not Limits.RedrawAllowed(s) Then
                t = Lang.T("Πολύ μικρό σημείο: το AI θα μάντευε τι δείχνει. Θα γίνει μόνο μεγέθυνση.", "Very small spot: the AI would guess what it shows. It will only be enlarged.")
            Else
                t = Lang.T("Το AI συμπληρώνει ό,τι λείπει. Πρόσωπα, γράμματα και αριθμοί μπορεί να βγουν λάθος.", "The AI fills in what is missing. Faces, letters and numbers can come out wrong.")
            End If
        End If
        _hint.Text = t
        LayoutView()
    End Sub

    ''' <summary>Free memory of the card and of the PC, for the bar at the bottom.</summary>
    Private Async Function ReadMemory() As Task
        If _reading OrElse IsDisposed OrElse WindowState = FormWindowState.Minimized Then Return
        _reading = True
        Try
            Dim card = Gpu.Choose(_set.Device)
            Dim text = Await Task.Run(Function()
                                          Dim r = MemoryInfo.Ram()
                                          Return MemoryInfo.Summary(MemoryInfo.VramFree(card), If(card Is Nothing, 0, card.VramBytes), r.Free, r.Total)
                                      End Function)
            If IsDisposed OrElse _memory.Text = text Then Return
            Dim longer = text.Length <> _memory.Text.Length
            _memory.Text = text
            If longer Then LayoutView()
        Catch ex As Exception
            _clock.Stop()
            Log.Write("Could not read the free memory", ex)
        Finally
            _reading = False
        End Try
    End Function

    Private Sub Say(text As String)
        If Not IsDisposed Then _status.Text = text
    End Sub

    Private Sub Remember()
        Dim o = _set.Options
        o.Scale = Integer.Parse(_scale.Value)
        o.Strong = _strong.Value = "1"
        o.Draw = _model.Value
        _view.ScaleShown = o.Scale
        _view.Invalidate()
        _set.Save()
        Refresh_()
    End Sub

    ' ---------- photo ----------

    Private Sub ChooseFile()
        If _stop IsNot Nothing Then Return
        Using d As New OpenFileDialog With {.Title = Lang.T("Άνοιγμα φωτογραφίας", "Open a photo"),
            .Filter = Lang.T("Εικόνες", "Pictures") & "|" & String.Join(";", ImageFiles.Common.Concat(ImageFiles.Raw).Select(Function(x) "*" & x)) & "|" & Lang.T("Όλα τα αρχεία", "All files") & "|*.*"}
            If d.ShowDialog(Me) = DialogResult.OK Then OpenFile(d.FileName)
        End Using
    End Sub

    Public Async Sub OpenFile(file As String)
        Await OpenAsync(file)
    End Sub

    Friend Async Function OpenAsync(file As String) As Task
        If _stop IsNot Nothing Then Return
        UseWaitCursor = True
        Dim failure As Exception = Nothing, p As Pic = Nothing
        Try
            p = Await Task.Run(Function() ImageFiles.Load(file))
        Catch ex As Exception
            failure = ex
        End Try
        UseWaitCursor = False
        If failure IsNot Nothing Then
            Log.Write("Could not open " & Path.GetFileName(file), failure)
            If Program.SelfTest Is Nothing Then MsgDialog.Fail(Me, Lang.T("Η φωτογραφία δεν άνοιξε", "The photo could not be opened"), failure.Message)
            Return
        End If
        SetPhoto(p, file)
    End Function

    Private Sub SetPhoto(p As Pic, file As String)
        _photo = p
        _file = file
        _result = Nothing
        Refresh_()
        _which.Value = "photo"
        _view.ShowPhoto(p)
        Say($"{If(file = "", Lang.T("Από το πρόχειρο", "From the clipboard"), Path.GetFileName(file))} · {p.W} × {p.H}")
        Refresh_()
        ListLoras()
    End Sub

    Private Sub PastePicture()
        If _stop IsNot Nothing Then Return
        Try
            If Clipboard.ContainsFileDropList() Then
                Dim f = Clipboard.GetFileDropList().Cast(Of String).FirstOrDefault(Function(x) ImageFiles.IsPicture(x))
                If f IsNot Nothing Then OpenFile(f) : Return
            End If
            ' browsers and editors also put a png there, which keeps everything
            Dim png = TryCast(Clipboard.GetData("PNG"), MemoryStream)
            If png IsNot Nothing Then SetPhoto(ImageFiles.Load(png.ToArray(), "a.png"), "") : Return
            If Clipboard.ContainsImage() Then
                Using i = Clipboard.GetImage(), ms As New MemoryStream
                    i.Save(ms, Drawing.Imaging.ImageFormat.Png)
                    SetPhoto(ImageFiles.Load(ms.ToArray(), "a.png"), "")
                End Using
                Return
            End If
            Say(Lang.T("Δεν υπάρχει εικόνα στο πρόχειρο.", "There is no picture on the clipboard."))
        Catch ex As Exception
            Log.Write("Could not paste", ex)
            MsgDialog.Fail(Me, Lang.T("Η επικόλληση δεν έγινε", "Could not paste"), ex.Message)
        End Try
    End Sub

    Private Shared Function Dropped(e As DragEventArgs) As String
        Dim f = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If f Is Nothing Then Return Nothing
        Return If(f.FirstOrDefault(Function(x) ImageFiles.IsPicture(x)), f.FirstOrDefault(Function(x) File.Exists(x)))
    End Function

    Protected Overrides Sub OnDragEnter(e As DragEventArgs)
        MyBase.OnDragEnter(e)
        If _stop Is Nothing AndAlso Dropped(e) IsNot Nothing Then e.Effect = DragDropEffects.Copy : _empty.Dropping = True : _empty.Invalidate()
    End Sub
    Protected Overrides Sub OnDragLeave(e As EventArgs)
        MyBase.OnDragLeave(e)
        _empty.Dropping = False : _empty.Invalidate()
    End Sub
    Protected Overrides Sub OnDragDrop(e As DragEventArgs)
        MyBase.OnDragDrop(e)
        _empty.Dropping = False : _empty.Invalidate()
        Dim f = Dropped(e)
        If f IsNot Nothing Then BeginInvoke(Sub() OpenFile(f))
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, k As Keys) As Boolean
        Select Case k
            Case Keys.Control Or Keys.O : ChooseFile() : Return True
            Case Keys.Control Or Keys.V : PastePicture() : Return True
            Case Keys.Control Or Keys.S : If _save.Visible Then SaveResult(Nothing)
                Return True
            Case Keys.Control Or Keys.C : If _copy.Visible Then CopyResult()
                Return True
            Case Keys.Control Or Keys.D0 : _view.FitView() : Return True
            Case Keys.Enter
                If _go.Visible AndAlso _go.Enabled Then _go.PerformClick() : Return True
            Case Keys.Escape
                If _stop IsNot Nothing Then _stop.Cancel() : Return True
                If _view.ShowsResult Then Switch_(False) : Return True
                If _view.Spot.Usable Then _view.Spot = New Spot : Refresh_() : Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, k)
    End Function

    ' ---------- cleaning ----------

    Friend Async Function CleanAsync(ask As Boolean) As Task(Of Boolean)
        If _photo Is Nothing OrElse _stop IsNot Nothing OrElse Not _view.Spot.Usable Then Return False
        Dim o = _set.Options.Copy(), s = _view.Spot, gpu_ = Gpu.Choose(_set.Device)
        If ask Then Cursor.Current = Cursors.WaitCursor
        If ask AndAlso Not DownloadDialog.Ensure(Me, Cleaner.Needs(gpu_, o.Draw), Lang.T("Τα μοντέλα AI δεν είναι ακόμα στον υπολογιστή. Κατεβαίνουν μία φορά και μετά όλα γίνονται χωρίς internet.", "The AI models are not on this PC yet. They are downloaded once; after that everything works offline.")) Then Return False
        ListLoras()
        _stop = New CancellationTokenSource
        _job.Title = Lang.T("Ξεκινάει…", "Starting…") : _job.Detail = $"{s.W} × {s.H} · {o.Scale}×" : _job.Fraction = 0
        Switch_(False)
        Refresh_()
        Dim clock = Stopwatch.StartNew(), failure As Exception = Nothing, r As CleanResult = Nothing
        Dim report As New Progress(Of StepReport)(Sub(p)
                                                      If _stop Is Nothing Then Return
                                                      _job.Title = p.Text
                                                      _job.Fraction = p.Fraction
                                                      _job.Invalidate()
                                                  End Sub)
        Try
            r = Await JobQueue.RunAsync(_photo, s, o, _set.Device, Sub(p) DirectCast(report, IProgress(Of StepReport)).Report(p), _stop.Token)
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Cleaning failed", ex)
            failure = ex
        End Try
        _stop.Dispose()
        _stop = Nothing
        If IsDisposed OrElse _closing Then Return False
        If r IsNot Nothing Then
            _result = r
            Switch_(True)
            Say(If(r.Note <> "", r.Note, $"{r.Picture.W} × {r.Picture.H} · {r.Seconds:0.0} s"))
        End If
        Refresh_()
        If failure IsNot Nothing Then
            If Not ask Then Throw New InvalidOperationException(failure.Message, failure)
            MsgDialog.Fail(Me, Lang.T("Δεν ολοκληρώθηκε", "It did not work"), failure.Message)
        End If
        Return r IsNot Nothing
    End Function

    Private Sub Switch_(result As Boolean)
        If result AndAlso _result IsNot Nothing Then
            _which.Value = "result"
            _view.ShowResult(_result.Before, _result.Picture)
        ElseIf _photo IsNot Nothing Then
            _which.Value = "photo"
            _view.ShowPhoto(_photo)
        End If
    End Sub

    ' ---------- result ----------

    Friend Sub SaveResult(target As String)
        If _result Is Nothing Then Return
        Dim name = If(target, AskName($"{Fmt.SafeName(If(_file = "", "photo", Path.GetFileNameWithoutExtension(_file)))}-zoom{_result.Scale}x"))
        If name Is Nothing Then Return
        Write(_result.Picture, name)
    End Sub

    Private Function AskName(stem As String) As String
        Using d As New SaveFileDialog With {.Title = Lang.T("Αποθήκευση", "Save"), .FileName = stem, .Filter = "PNG|*.png|JPG|*.jpg|WebP|*.webp|TIFF|*.tif", .FilterIndex = Array.IndexOf({"png", "jpg", "webp", "tif"}, _set.SaveFormat) + 1, .AddExtension = True}
            If _file <> "" Then d.InitialDirectory = Path.GetDirectoryName(_file)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return Nothing
            If String.Equals(d.FileName, _file, StringComparison.OrdinalIgnoreCase) Then
                MsgDialog.Info(Me, Lang.T("Διάλεξε άλλο όνομα", "Choose another name"), Lang.T("Η αρχική φωτογραφία δεν αντικαθίσταται.", "The original photo is never replaced."))
                Return Nothing
            End If
            _set.SaveFormat = {"png", "jpg", "webp", "tif"}(Math.Clamp(d.FilterIndex - 1, 0, 3))
            _set.Save()
            Return d.FileName
        End Using
    End Function

    Private Sub Write(p As Pic, name As String)
        Try
            Cursor = Cursors.WaitCursor
            ImageFiles.Save(p, name)
            Say(Lang.T("Αποθηκεύτηκε: ", "Saved: ") & Path.GetFileName(name))
        Catch ex As Exception
            Log.Write("Could not save", ex)
            If Program.SelfTest IsNot Nothing Then Throw
            MsgDialog.Fail(Me, Lang.T("Δεν αποθηκεύτηκε", "Could not save"), ex.Message)
        Finally
            Cursor = Cursors.Default
        End Try
    End Sub

    Private Sub CopyResult()
        If _result Is Nothing Then Return
        Try
            Using b = ScreenPic.ToBitmap(_result.Picture)
                Dim d As New DataObject
                d.SetData("PNG", False, New MemoryStream(ImageFiles.Encode(_result.Picture, "png")))
                d.SetImage(b)
                Clipboard.SetDataObject(d, True)
            End Using
            Say(Lang.T("Αντιγράφηκε στο πρόχειρο.", "Copied to the clipboard."))
        Catch ex As Exception
            Log.Write("Could not copy", ex)
            Say(Lang.T("Η αντιγραφή δεν έγινε: ", "Could not copy: ") & ex.Message)
        End Try
    End Sub

    ''' <summary>Saves the whole photo with the cleaned spot in it.</summary>
    Private Sub PutIntoPhoto()
        If _result Is Nothing Then Return
        Dim k = Mixing.PutBackScale(_photo, _result.Scale)
        Dim big = $"{_photo.W * k} × {_photo.H * k}", same = $"{_photo.W} × {_photo.H}"
        Dim scale = 1
        If k > 1 Then
            Select Case MsgDialog.Ask3(Me, Lang.T("Όλη η φωτογραφία με το καθαρό σημείο", "The whole photo with the clean spot"),
                                       Lang.T($"Σε μεγέθυνση ({big}) φαίνεται όλη η λεπτομέρεια του σημείου. Στο αρχικό μέγεθος ({same}) το σημείο μικραίνει ξανά και χάνει ένα μέρος της.", $"Enlarged ({big}) the spot keeps all of its detail. At the original size ({same}) the spot is made small again and loses some of it."),
                                       Lang.T("Αρχικό μέγεθος", "Original size"), Lang.T("Μεγεθυμένη", "Enlarged"))
                Case DialogResult.OK : scale = k
                Case DialogResult.Retry : scale = 1
                Case Else : Return
            End Select
        End If
        Dim name = AskName(Fmt.SafeName(If(_file = "", "photo", Path.GetFileNameWithoutExtension(_file))) & "-clean")
        If name IsNot Nothing Then Write(Mixing.PutBack(_photo, _result.Spot, _result.Picture, scale), name)
    End Sub

    ' ---------- phone, settings, update ----------

    Private Sub PhoneUsed(sender As Object, e As EventArgs)
        Try
            If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(Sub() Say(Lang.T("Το κινητό χρησιμοποιεί το ZoomClear", "A phone is using ZoomClear")))
        Catch ex As InvalidOperationException
        End Try
    End Sub

    Private Sub ShowPhone()
        Using d As New PhoneDialog(_set, _phone) : d.ShowDialog(Me) : End Using
        Refresh_()
    End Sub

    Private Sub ShowSettings()
        If _stop IsNot Nothing Then Return
        Using d As New SettingsDialog(_set)
            Dim done = d.ShowDialog(Me)
            ' the window with the models can change this one
            _model.Value = _set.Options.Draw
            ListLoras()
            If done <> DialogResult.OK Then Return
            If d.Apply() Then
                Rebuild = True
                Close()
            End If
        End Using
    End Sub

    Private Async Function UpdateNow() As Task
        If _info Is Nothing OrElse _stop IsNot Nothing Then Return
        If Not MsgDialog.Ask(Me, Lang.T("Νέα έκδοση ", "New version ") & _info.Version.ToString(3), _info.Notes, Lang.T("Ενημέρωση", "Update")) Then Return
        _update.Enabled = False
        Say(Lang.T("Λήψη ενημέρωσης…", "Downloading the update…"))
        Try
            Await Updater.InstallAsync(_info)
            Program.RestartAfterExit = True
            Close()
        Catch ex As Exception
            Log.Write("The update failed", ex)
            _update.Enabled = True
            MsgDialog.Fail(Me, Lang.T("Η ενημέρωση δεν έγινε", "The update failed"), ex.Message)
        End Try
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _stop IsNot Nothing AndAlso e.CloseReason = CloseReason.UserClosing AndAlso Not MsgDialog.Ask(Me, Lang.T("Να σταματήσει η εργασία;", "Stop the work?"), Lang.T("Το AI δουλεύει ακόμα.", "The AI is still working."), Lang.T("Κλείσιμο", "Close"), True) Then
            e.Cancel = True
            Return
        End If
        _closing = True
        _clock.Dispose()
        _stop?.Cancel()
        _set.Maximized = WindowState = FormWindowState.Maximized
        Dim r = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        If Program.SelfTest Is Nothing Then _set.WindowW = r.Width : _set.WindowH = r.Height : _set.Save()
        RemoveHandler _phone.Used, AddressOf PhoneUsed
        MyBase.OnFormClosing(e)
    End Sub

    Public ReadOnly Property Photo As Pic
        Get
            Return _photo
        End Get
    End Property
    Public ReadOnly Property PhotoFile As String
        Get
            Return _file
        End Get
    End Property

    ' ---------- for the self-test ----------

    Friend ReadOnly Property TestView As Viewer
        Get
            Return _view
        End Get
    End Property
    Friend ReadOnly Property TestResult As CleanResult
        Get
            Return _result
        End Get
    End Property
    Friend ReadOnly Property TestMemory As String
        Get
            Return _memory.Text
        End Get
    End Property
    Friend Sub TestScale(scale As Integer)
        _scale.Value = scale.ToString()
        Remember()
    End Sub
    ''' <summary>A plain enlargement as the result, for pictures of the window without the models.</summary>
    Friend Sub TestPretend(s As Spot, scale As Integer)
        Dim p = _photo.Crop(s.X, s.Y, s.W, s.H).Resize(s.W * scale, s.H * scale)
        _result = New CleanResult With {.Picture = p, .Before = p, .Spot = s, .Scale = scale}
        Switch_(True)
        Refresh_()
    End Sub
    Friend Sub TestShow(r As CleanResult)
        _result = r
        Switch_(True)
        Say($"{r.Picture.W} × {r.Picture.H}")
        Refresh_()
    End Sub

    Friend Sub TestLora()
        ListLoras()
    End Sub

    Friend ReadOnly Property TestUses As String
        Get
            Return _uses.Text
        End Get
    End Property

    Friend ReadOnly Property TestLoraNames As List(Of String)
        Get
            Return _lora.Names
        End Get
    End Property

    Friend Sub TestSpot(s As Spot)
        _view.Spot = s
        Refresh_()
    End Sub
End Class
