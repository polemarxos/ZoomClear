Imports System.Threading.Tasks
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports QRCoder

Public Module Shell_
    Public Sub Open(path As String)
        Try
            Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})?.Dispose()
        Catch ex As Exception
            Log.Write("Could not open " & path, ex)
        End Try
    End Sub
End Module

''' <summary>Shown at the first start: which models suit this graphics card, and downloading them.</summary>
Public Class OldFilesDialog
    Inherits DialogBase

    Private ReadOnly _rows As New List(Of (Box As CheckBox, Item As OldFile))
    Private ReadOnly _delete As Btn

    ''' <summary>What this version never uses is ticked; what only another choice of model needs is not.</summary>
    Public Sub New(items As List(Of OldFile))
        MyBase.New(Lang.T("Παλιά αρχεία", "Old files"), 560, 236 + Math.Min(items.Count, 7) * 48)
        AddLabel(Lang.T("Αρχεία που δεν χρειάζονται πια", "Files that are no longer needed"), 24, 20, 512, 28, False, 12, True)
        AddLabel(Lang.T("Το ZoomClear άλλαξε μοντέλα AI. Όσα είναι επιλεγμένα θα διαγραφούν οριστικά από τον φάκελο tools του ZoomClear. Τα αρχεία του LocalMind και του PastTint δεν πειράζονται.", "ZoomClear changed its AI models. The ticked ones will be deleted for good from ZoomClear's own tools folder. Files of LocalMind and PastTint are not touched."), 24, 52, 512, 62, True)
        Dim list As New Panel With {.AutoScroll = items.Count > 7, .BackColor = Theme.Panel, .Bounds = New Rectangle(Dip(24), Dip(120), Dip(520), Dip(Math.Min(items.Count, 7) * 48))}
        Dim y = 0
        For Each i In items.OrderByDescending(Function(x) x.Retired).ThenByDescending(Function(x) x.Size)
            Dim box As New CheckBox With {.Text = i.Title & If(i.Retired, "", Lang.T(" · για άλλη επιλογή μοντέλου", " · for another choice of model")), .Checked = i.Retired, .UseMnemonic = False, .ForeColor = Theme.Ink, .Font = Theme.F(9.5F, True), .Bounds = New Rectangle(0, Dip(y), Dip(390), Dip(24))}
            Dim size As New Label With {.Text = Fmt.Bytes(i.Size), .ForeColor = Theme.Ink, .Font = Theme.F(9.5F), .TextAlign = ContentAlignment.TopRight, .Bounds = New Rectangle(Dip(396), Dip(y + 2), Dip(100), Dip(22))}
            Dim name As New Label With {.Text = Path.GetFileName(i.Files(0)) & If(i.Files.Count > 1, Lang.T($" και άλλα {i.Files.Count - 1}", $" and {i.Files.Count - 1} more"), ""), .UseMnemonic = False, .AutoEllipsis = True, .ForeColor = Theme.Dim_, .Font = Theme.F(8.5F), .Bounds = New Rectangle(Dip(18), Dip(y + 24), Dip(478), Dip(18))}
            AddHandler box.CheckedChanged, Sub() Count()
            list.Controls.AddRange({box, size, name})
            _rows.Add((box, i))
            y += 48
        Next
        Body.Controls.Add(list)
        _delete = AddButton(Lang.T("Διαγραφή", "Delete") & " (000,0 GB)", Look.Danger, DialogResult.OK)
        AddButton(Lang.T("Κράτησέ τα", "Keep them"), Look.Normal, DialogResult.Cancel)
        Count()
    End Sub

    Private Sub Count()
        Dim n = Chosen().Sum(Function(i) i.Size)
        _delete.Text = Lang.T("Διαγραφή", "Delete") & If(n > 0, $" ({Fmt.Bytes(n)})", "")
        _delete.Enabled = Chosen().Count > 0
        _delete.Invalidate()
    End Sub

    Public Function Chosen() As List(Of OldFile)
        Return _rows.Where(Function(r) r.Box.Checked).Select(Function(r) r.Item).ToList()
    End Function

    ''' <summary>Shows the list and deletes what is ticked. atStart: only when there is something that this version never uses, and not again for files the user kept.</summary>
    Public Shared Sub Open(owner As IWin32Window, settings As AppSettings, gpu As GpuInfo, atStart As Boolean)
        Dim items = Retired.Find(Retired.Needed(gpu, settings.Options.Draw))
        Dim names = Function() String.Join("|", Retired.Find({}).Where(Function(i) i.Retired).Select(Function(i) i.Title))
        If items.Count = 0 OrElse (atStart AndAlso (names() = "" OrElse names() = settings.OldFilesKept)) Then Return
        Using d As New OldFilesDialog(items)
            If d.ShowDialog(owner) = DialogResult.OK Then
                Dim done = Retired.Delete(d.Chosen())
                If done.Failed.Count > 0 Then
                    MsgDialog.Fail(owner, Lang.T("Κάποια αρχεία δεν διαγράφηκαν", "Some files were not deleted"), String.Join(", ", done.Failed))
                Else
                    MsgDialog.Info(owner, Lang.T("Έγινε", "Done"), Lang.T($"Ελευθερώθηκαν {Fmt.Bytes(done.Freed)}.", $"{Fmt.Bytes(done.Freed)} are free again."))
                End If
            End If
        End Using
        settings.OldFilesKept = names()
        settings.Save()
    End Sub
End Class

Public Class ModelsDialog
    Inherits DialogBase

    Public Sub New(gpu As GpuInfo, settings As AppSettings)
        MyBase.New(Lang.T("Μοντέλα AI", "AI models"), 620, 612)
        Dim plan = ModelPlan.ForCard(gpu), model = DrawModel.Choose(settings.Options.Draw, gpu), everything = Cleaner.Needs(gpu, settings.Options.Draw)
        AddLabel(If(gpu Is Nothing, Lang.T("Δεν βρέθηκε κατάλληλη κάρτα γραφικών", "No suitable graphics card was found"), $"{gpu.Name} · {gpu.VramGb:0.#} GB"), 24, 20, 572, 28, False, 12, True)
        AddLabel(If(plan.Slow, Lang.T("Με λιγότερο από 8 GB μνήμη γραφικών δουλεύει, αλλά πολύ αργά: από πολλά λεπτά μέχρι πάνω από μία ώρα για κάθε σημείο.", "With less than 8 GB of graphics memory it works, but very slowly: from many minutes to more than an hour for each spot."), Lang.T("Το ZoomClear χρησιμοποιεί δύο μοντέλα AI. Κατεβαίνουν μία φορά και μετά όλα γίνονται στον υπολογιστή σου.", "ZoomClear uses two AI models. They are downloaded once; after that everything runs on your PC.")), 24, 50, 572, 44, True)
        Dim choose As New Choice
        choose.Add("auto", Lang.T("Αυτόματα για την κάρτα σου: ", "Automatic for your card: ") & DrawModel.Choose("auto", gpu).Title)
        For Each m In DrawModel.All : choose.Add(m.Id, m.Title) : Next
        choose.Value = settings.Options.Draw
        choose.Bounds = New Rectangle(Dip(24), Dip(102), Dip(572), Dip(36))
        AddHandler choose.Changed, Sub()
                                       settings.Options.Draw = choose.Value
                                       settings.Save()
                                       DialogResult = DialogResult.Retry
                                   End Sub
        Body.Controls.Add(choose)
        Dim y = 150, tip As New ToolTip
        For Each id In Retired.Needed(gpu, settings.Options.Draw)
            Dim a = Asset.ById(id), from = a.Source()
            AddLabel($"{a.Title} · {Fmt.Bytes(a.Size)} · " & If(from.Owner = "", Lang.T("δεν έχει κατέβει", "not downloaded"), Lang.T("από ", "from ") & from.Owner), 24, y, 432, 20, False, 9, True).AutoEllipsis = True
            Dim name = AddLabel(from.File, 24, y + 20, 432, 18, True, 8.5F)
            name.AutoEllipsis = True
            tip.SetToolTip(name, If(from.Owner = "", a.Url, a.Target()))
            If from.Owner <> "ZoomClear" Then
                Dim get_ As New Btn(Lang.T("Λήψη", "Download"), "export") With {.Height = Dip(32)}
                get_.Location = New Point(Dip(596) - get_.Width, Dip(y + 3))
                tip.SetToolTip(get_, If(from.Owner = "", "", Lang.T("Κατεβάζει δικό του αντίγραφο στο ZoomClear", "Downloads ZoomClear's own copy")))
                AddHandler get_.Click, Sub() Fetch({id}, True, DialogResult.Retry)
                Body.Controls.Add(get_)
            End If
            y += 43
        Next
        Dim ram = MemoryInfo.Ram().Total / CDbl(1L << 30)
        Dim reused = LocalMindModels.Reused(everything), roots = LocalMindModels.Roots(), engine = New SdEngine(gpu).Shared_
        Dim about As String, names = String.Join(" + ", reused.Select(Function(a) LocalMindModels.OwnerOf(a.Target())).Distinct())
        If reused.Count > 0 Then
            about = Lang.T($"Από το {names}: {reused.Count} αρχεία, {Fmt.Bytes(reused.Sum(Function(a) a.Size))}. Χρησιμοποιούνται από εκεί. Η «Λήψη» φτιάχνει αντίγραφο για το ZoomClear.", $"From {names}: {reused.Count} files, {Fmt.Bytes(reused.Sum(Function(a) a.Size))}. They are used from there. ""Download"" makes a copy for ZoomClear.")
        ElseIf roots.Count > 0 Then
            about = Lang.T("Δεν χρησιμοποιείται κανένα μοντέλο από άλλη εφαρμογή. Έψαξα εδώ: ", "No model of another app is used. Searched: ") & String.Join(", ", roots.Take(2))
        Else
            about = Lang.T("Αν έχεις το LocalMind ή το PastTint, διάλεξε τον φάκελό του για να μην κατέβουν ξανά όσα έχει.", "If you have LocalMind or PastTint, choose its folder so that its models are not downloaded again.")
        End If
        If ram > 0 AndAlso ram < model.RamGb - 1 Then about = Lang.T($"Το {model.Title} θέλει {model.RamGb} GB RAM. ", $"{model.Title} needs {model.RamGb} GB of RAM. ") & about
        If engine IsNot Nothing Then about = Lang.T($"Μηχανή AI από το LocalMind: {engine.Title}. ", $"AI engine from LocalMind: {engine.Title}. ") & about
        If New SdEngine(gpu).BorrowedFolder() <> "" AndAlso engine Is Nothing Then about = Lang.T("Μηχανή AI από το PastTint. ", "AI engine from PastTint. ") & about
        Dim pick As New Btn(Lang.T("Φάκελος", "Folder"), "folder")
        pick.Location = New Point(Dip(596) - pick.Width, Dip(y + 8))
        AddHandler pick.Click, Sub()
                                   Dim f = AskFolder(Me)
                                   If f = "" Then Return
                                   LocalMindModels.Folder = f
                                   DialogResult = DialogResult.Retry
                               End Sub
        Body.Controls.Add(pick)
        AddLabel(about, 24, y + 6, 440, 72, True, 9).AutoEllipsis = True
        Dim total = Asset.Missing(everything).Sum(Function(a) a.Size)
        If total > 0 Then
            Dim all = AddButton(Lang.T("Κατέβασέ τα όλα", "Download all") & $" ({Fmt.Bytes(total)})", Look.Primary, DialogResult.None)
            AddHandler all.Click, Sub() Fetch(everything, False, DialogResult.OK)
        End If
        If reused.Count > 0 Then
            Dim copy_ = AddButton(Lang.T("Αντίγραφα όλων", "Copy of all") & $" ({Fmt.Bytes(reused.Sum(Function(a) a.Size))})", Look.Normal, DialogResult.None)
            tip.SetToolTip(copy_, Lang.T($"Κατεβάζει και όσα έχει το {names}", $"Downloads what {names} has too"))
            AddHandler copy_.Click, Sub() Fetch(reused.Select(Function(a) a.Id).ToArray(), True, DialogResult.Retry)
        End If
        AddButton(If(total > 0, Lang.T("Αργότερα", "Later"), "OK"), Look.Normal, DialogResult.Cancel)
    End Sub

    Public Shared Sub Open(owner As IWin32Window, gpu As GpuInfo, settings As AppSettings)
        Cursor.Current = Cursors.WaitCursor
        Do
            Using d As New ModelsDialog(gpu, settings)
                If d.ShowDialog(owner) <> DialogResult.Retry Then Return
            End Using
            settings.LocalMindFolder = LocalMindModels.Folder
            settings.Save()
        Loop
    End Sub

    ''' <summary>Asks for a folder with models; empty when nothing useful was chosen.</summary>
    Public Shared Function AskFolder(owner As IWin32Window) As String
        Using d As New FolderBrowserDialog With {.UseDescriptionForTitle = True, .Description = Lang.T("Ο φάκελος του LocalMind ή του PastTint, ή ο φάκελος με τα μοντέλα", "The folder of LocalMind or PastTint, or the folder with the models")}
            Dim now = LocalMindModels.Roots().FirstOrDefault()
            If now IsNot Nothing Then d.InitialDirectory = now
            If d.ShowDialog(owner) <> DialogResult.OK Then Return ""
            If LocalMindModels.RootsOf(d.SelectedPath).Count > 0 OrElse Directory.Exists(Path.Combine(d.SelectedPath, "Engine")) Then Return d.SelectedPath
        End Using
        MsgDialog.Info(owner, Lang.T("Δεν βρέθηκαν μοντέλα εκεί", "No models were found there"), Lang.T("Διάλεξε τον φάκελο που περιέχει το LocalMind.exe ή το PastTint.exe, ή τον φάκελο με τα μοντέλα.", "Choose the folder that contains LocalMind.exe or PastTint.exe, or the folder with the models."))
        Return ""
    End Function

    Private Sub Fetch(ids As String(), own As Boolean, after As DialogResult)
        Using d As New DownloadDialog(ids, own)
            If d.ShowDialog(Me) = DialogResult.OK Then
                DialogResult = after
            ElseIf d.Failure IsNot Nothing Then
                MsgDialog.Fail(Me, Lang.T("Η λήψη δεν ολοκληρώθηκε", "The download did not finish"), d.Failure.Message)
            End If
        End Using
    End Sub
End Class

''' <summary>Turns the server for phones on and off and shows the QR code.</summary>
Public Class PhoneDialog
    Inherits DialogBase

    Private ReadOnly _set As AppSettings, _server As PhoneServer
    Private ReadOnly _qr As New PictureBox With {.SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.White}
    Private ReadOnly _on As New Switch(Lang.T("Χρήση από το κινητό", "Use from the phone")), _start As New Switch(Lang.T("Να ανοίγει μαζί με το ZoomClear", "Turn on when ZoomClear starts"))
    Private ReadOnly _address As New Choice
    Private ReadOnly _text As Label, _key As Label
    Private _busy As Boolean

    Public Sub New(settings As AppSettings, server As PhoneServer)
        MyBase.New(Lang.T("ZoomClear στο κινητό", "ZoomClear on the phone"), 640, 436)
        _set = settings
        _server = server
        _qr.Bounds = New Rectangle(Dip(24), Dip(24), Dip(272), Dip(272))
        Body.Controls.Add(_qr)
        Dim place = Sub(c As Control, y As Integer, h As Integer)
                        c.Bounds = New Rectangle(Dip(320), Dip(y), Dip(296), Dip(h))
                        Body.Controls.Add(c)
                    End Sub
        place(_on, 22, 30)
        place(_start, 58, 30)
        _text = AddLabel("", 320, 98, 296, 108, True)
        place(_address, 212, 36)
        _key = AddLabel("", 320, 258, 296, 24, False, 10, True)
        Dim wall As New Btn(Lang.T("Δεν ανοίγει στο κινητό;", "Does it not open on the phone?"), "shield")
        wall.Location = New Point(Dip(24), Dip(312))
        Body.Controls.Add(wall)
        Dim fresh As New Btn(Lang.T("Νέος κωδικός", "New key"), "undo")
        fresh.Location = New Point(Dip(616) - fresh.Width, Dip(312))
        Body.Controls.Add(fresh)
        AddButton(Lang.T("Κλείσιμο", "Close"), Look.Primary, DialogResult.Cancel)
        _start.IsOn = settings.PhoneAtStart
        AddHandler _on.Changed, Async Sub() Await Turn(_on.IsOn)
        AddHandler _start.Changed, Sub()
                                       _set.PhoneAtStart = _start.IsOn
                                       _set.Save()
                                   End Sub
        AddHandler _address.Changed, Sub() Show_()
        AddHandler wall.Click, Sub() OpenWall()
        AddHandler fresh.Click, Async Sub()
                                    _set.PhoneKey = AppSettings.NewKey()
                                    _set.Save()
                                    If _server.IsRunning Then Await Turn(True)
                                    Show_()
                                End Sub
        For Each ip In PhoneServer.Addresses() : _address.Add(ip, $"{ip}:{settings.PhonePort}") : Next
        Show_()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        ' whoever opens this window wants to use the phone
        If Program.SelfTest Is Nothing AndAlso Not _server.IsRunning Then Await Turn(True)
    End Sub

    Friend Async Function Turn(on_ As Boolean) As Threading.Tasks.Task
        If _busy Then Return
        _busy = True
        Dim failure As Exception = Nothing
        Try
            If on_ Then Await _server.StartAsync(_set.PhonePort, _set.PhoneKey) Else Await _server.StopAsync()
        Catch ex As Exception
            failure = ex
        End Try
        _busy = False
        If IsDisposed Then Return
        Show_()
        If failure IsNot Nothing Then _text.Text = failure.Message
    End Function

    Private Sub Show_()
        _on.IsOn = _server.IsRunning
        If _address.Value = "" AndAlso PhoneServer.Addresses().Count > 0 Then _address.Value = PhoneServer.Addresses()(0)
        Dim ready = _server.IsRunning AndAlso _address.Value <> ""
        _address.Visible = ready
        _key.Visible = ready
        _key.Text = Lang.T("Κωδικός: ", "Key: ") & _set.PhoneKey
        _text.Text = If(ready, Lang.T("Σκάναρε τον κωδικό QR με την κάμερα του κινητού. Κινητό και υπολογιστής πρέπει να είναι στο ίδιο Wi-Fi. Το AI τρέχει εδώ, στον υπολογιστή.", "Scan the QR code with the phone's camera. Phone and PC must be on the same Wi-Fi. The AI runs here, on the PC."),
                        If(_server.IsRunning, Lang.T("Ο υπολογιστής δεν είναι συνδεδεμένος σε δίκτυο.", "This PC is not connected to a network."), Lang.T("Άνοιξέ το για να στέλνεις φωτογραφίες από το κινητό. Λειτουργεί μόνο στο δικό σου δίκτυο και θέλει τον κωδικό.", "Turn it on to send photos from the phone. It only works in your own network and needs the key.")))
        _qr.Image?.Dispose()
        _qr.Image = Nothing
        _qr.BackColor = If(ready, Color.White, Theme.Raised)
        If Not ready Then Return
        Using gen As New QRCodeGenerator, data = gen.CreateQrCode(_server.Link(_address.Value), QRCodeGenerator.ECCLevel.M), code As New PngByteQRCode(data), ms As New MemoryStream(code.GetGraphic(12)), b As New Bitmap(ms)
            _qr.Image = New Bitmap(b)
        End Using
    End Sub

    Private Sub OpenWall()
        If Not MsgDialog.Ask(Me, Lang.T("Τείχος προστασίας των Windows", "Windows Firewall"), Lang.T($"Αν η σελίδα δεν ανοίγει στο κινητό, συνήθως τη σταματά το τείχος προστασίας. Να επιτραπεί η θύρα {_set.PhonePort} για συσκευές του δικτύου σου; Τα Windows θα ζητήσουν άδεια διαχειριστή.", $"When the page does not open on the phone, the firewall usually stops it. Allow port {_set.PhonePort} for devices in your network? Windows will ask for administrator permission."), Lang.T("Να επιτραπεί", "Allow")) Then Return
        Const Rule As String = "ZoomClear phone"
        Try
            Using p = Process.Start(New ProcessStartInfo("cmd.exe", $"/c netsh advfirewall firewall delete rule name=""{Rule}"" >nul 2>&1 & netsh advfirewall firewall add rule name=""{Rule}"" dir=in action=allow protocol=TCP localport={_set.PhonePort} remoteip=localsubnet") With {.UseShellExecute = True, .Verb = "runas", .WindowStyle = ProcessWindowStyle.Hidden})
                p.WaitForExit(20000)
                _text.Text = If(p.HasExited AndAlso p.ExitCode = 0, Lang.T("Επιτράπηκε. Δοκίμασε ξανά από το κινητό.", "Allowed. Try again from the phone."), Lang.T("Ο κανόνας δεν προστέθηκε.", "The rule was not added."))
            End Using
        Catch ex As System.ComponentModel.Win32Exception
            _text.Text = Lang.T("Δεν δόθηκε άδεια διαχειριστή.", "Administrator permission was not given.")
        End Try
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _qr.Image?.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class

Public Class SettingsDialog
    Inherits DialogBase

    Private ReadOnly _lang As New Choice, _theme As New Choice, _device As New Choice
    Private ReadOnly _port As New TextBox
    Private ReadOnly _mind As Label
    Private ReadOnly _set As AppSettings
    Private _folder As String

    Public Sub New(settings As AppSettings)
        MyBase.New(Lang.T("Ρυθμίσεις", "Settings"), 580, 470)
        _set = settings
        _folder = LocalMindModels.Folder
        Row(20, Lang.T("Συσκευή", "Device"), _device)
        _device.Add("auto", Lang.T("Αυτόματα (προτείνεται)", "Automatic (recommended)"))
        For Each g In Gpu.List() : _device.Add("gpu:" & g.Name, $"{g.Name} ({g.VramGb:0.#} GB)") : Next
        _device.Add("cpu", Lang.T("Επεξεργαστής (αργό)", "Processor (slow)"))
        _device.Value = settings.Device
        Row(70, Lang.T("Γλώσσα", "Language"), _lang)
        _lang.Add("el", "Ελληνικά") : _lang.Add("en", "English")
        _lang.Value = If(Lang.Greek, "el", "en")
        Row(120, Lang.T("Εμφάνιση", "Appearance"), _theme)
        _theme.Add("dark", Lang.T("Σκούρα", "Dark")) : _theme.Add("light", Lang.T("Φωτεινή", "Light"))
        _theme.Value = If(settings.Dark, "dark", "light")

        AddLabel("LocalMind, PastTint", 24, 177, 172, 24, False, 9.5F, True)
        _mind = AddLabel("", 200, 178, 250, 22, True, 9)
        _mind.AutoEllipsis = True
        Dim pick As New Btn(Lang.T("Φάκελος", "Folder"), "folder") With {.Top = Dip(170)}
        pick.Left = Dip(556) - pick.Width
        _mind.Width = pick.Left - Dip(210)
        AddHandler pick.Click, Sub() ChooseMind()
        Body.Controls.Add(pick)
        AddLabel(Lang.T("Ό,τι έχουν ήδη χρησιμοποιείται από εκεί, χωρίς νέα λήψη.", "What they already have is used, not downloaded again."), 200, 208, 356, 22, True, 8.5F)
        ShowMind()

        AddLabel(Lang.T("Θύρα για το κινητό", "Port for the phone"), 24, 247, 170, 24, False, 9.5F, True)
        _port.Text = settings.PhonePort.ToString() : _port.BorderStyle = BorderStyle.FixedSingle : _port.BackColor = Theme.Raised : _port.ForeColor = Theme.Ink : _port.Font = Theme.F(10) : _port.MaxLength = 5
        _port.Bounds = New Rectangle(Dip(200), Dip(244), Dip(90), Dip(28))
        Body.Controls.Add(_port)

        AddLabel(Lang.T("Μοντέλα AI", "AI models"), 24, 299, 110, 24, False, 9.5F, True)
        Dim used = Directory.GetFiles(Paths.Tools, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length)
        Dim used_ = AddLabel(Fmt.Bytes(used), 140, 300, 90, 22, True, 9)
        Dim models As New Btn(Lang.T("Λήψη", "Download"), "export") With {.Top = Dip(292)}
        Dim open_ As New Btn(Lang.T("Φάκελος", "Folder"), "folder") With {.Top = Dip(292)}
        Dim log_ As New Btn("", "info") With {.Top = Dip(292)}
        log_.Left = Dip(556) - log_.Width : open_.Left = log_.Left - Dip(8) - open_.Width : models.Left = open_.Left - Dip(8) - models.Width
        AddHandler models.Click, Sub()
                                     ModelsDialog.Open(Me, Gpu.Choose(_device.Value), _set)
                                     _folder = LocalMindModels.Folder
                                     ShowMind()
                                 End Sub
        AddHandler open_.Click, Sub() Shell_.Open(Paths.Tools)
        AddHandler log_.Click, Sub() If File.Exists(Log.FilePath) Then Shell_.Open(Log.FilePath)
        Dim tip As New ToolTip
        tip.SetToolTip(log_, Lang.T("Αρχείο καταγραφής", "Log file"))
        Body.Controls.AddRange({models, open_, log_})
        AddLabel("ZoomClear " & Updater.Current().ToString(3) & Lang.T(" · όλα γίνονται στον υπολογιστή σου", " · everything runs on your computer"), 24, 358, 380, 22, True, 9)
        Dim old As New Btn(Lang.T("Παλιά αρχεία", "Old files"), "folder") With {.Top = Dip(350), .Visible = Retired.Find(Retired.Needed(Gpu.Choose(settings.Device), settings.Options.Draw)).Count > 0}
        old.Left = Dip(556) - old.Width
        AddHandler old.Click, Sub()
                                  OldFilesDialog.Open(Me, _set, Gpu.Choose(_set.Device), False)
                                  old.Visible = Retired.Find(Retired.Needed(Gpu.Choose(_set.Device), _set.Options.Draw)).Count > 0
                                  used_.Text = Fmt.Bytes(Directory.GetFiles(Paths.Tools, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length))
                              End Sub
        Body.Controls.Add(old)
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
    End Sub

    Private Sub Row(y As Integer, caption As String, c As Choice)
        AddLabel(caption, 24, y + 7, 172, 24, False, 9.5F, True)
        c.Bounds = New Rectangle(Dip(200), Dip(y), Dip(356), Dip(36))
        Body.Controls.Add(c)
    End Sub

    Private Async Sub ShowMind()
        Dim folder = _folder
        _mind.Text = Lang.T("Ψάχνω…", "Searching…")
        Dim r = Await Task.Run(Function() If(folder <> "", LocalMindModels.RootsOf(folder), LocalMindModels.Roots()))
        If IsDisposed OrElse folder <> _folder Then Return
        _mind.Text = If(r.Count > 0, String.Join(" · ", r), Lang.T("Δεν βρέθηκαν", "Not found"))
    End Sub

    Private Sub ChooseMind()
        Dim f = ModelsDialog.AskFolder(Me)
        If f = "" Then Return
        _folder = f
        ShowMind()
    End Sub

    ''' <summary>True when the window has to be built again.</summary>
    Public Function Apply() As Boolean
        Dim again = (_lang.Value = "el") <> Lang.Greek OrElse (_theme.Value = "dark") <> Theme.Dark OrElse _device.Value <> _set.Device
        _set.Device = _device.Value
        _set.Language = _lang.Value
        _set.Dark = _theme.Value = "dark"
        _set.LocalMindFolder = _folder
        LocalMindModels.Folder = _folder
        Dim p As Integer
        If Integer.TryParse(_port.Text, p) AndAlso p >= 1024 AndAlso p <= 65535 Then _set.PhonePort = p
        _set.Save()
        Return again
    End Function
End Class
