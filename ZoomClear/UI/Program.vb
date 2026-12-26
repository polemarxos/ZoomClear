Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Public Module Program
    Public Property RestartAfterExit As Boolean
    Friend SelfTest As String

    <STAThread>
    Public Function Main(args As String()) As Integer
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler Application.ThreadException, Sub(s, e)
                                                    Log.Write("Unexpected error", e.Exception)
                                                    If SelfTest IsNot Nothing Then Environment.Exit(3)
                                                    MsgDialog.Fail(Nothing, Lang.T("Απρόσμενο σφάλμα", "Unexpected error"), e.Exception.Message & vbCrLf & vbCrLf & Lang.T("Λεπτομέρειες: ", "Details: ") & Log.FilePath)
                                                End Sub
        AddHandler AppDomain.CurrentDomain.UnhandledException, Sub(s, e) Log.Write("Unexpected error in the background", TryCast(e.ExceptionObject, Exception))
        AddHandler AppDomain.CurrentDomain.ProcessExit, Sub() SdEngine.StopAll()

        Dim i = Array.IndexOf(args, "--selftest")
        If i >= 0 AndAlso i + 2 < args.Length Then
            SelfTest = args(i + 1)
            Return Tester.Run(args(i + 1), args(i + 2), args.Skip(i + 3).ToArray())
        End If

        ' one window per folder: two copies would fight over the same settings
        Dim name = "ZoomClear-" & Convert.ToHexString(Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.BaseDir.ToLowerInvariant()))).Substring(0, 16)
        Using one As New Mutex(False, name)
            Dim mine = False
            Try
                mine = one.WaitOne(TimeSpan.FromSeconds(If(args.Contains("--updated"), 15, 1)))
            Catch ex As AbandonedMutexException
                mine = True
            End Try
            Dim settings = AppSettings.Load()
            Lang.Greek = If(settings.Language = "", Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName = "el", settings.Language = "el")
            Theme.Dark = settings.Dark
            If Not mine Then
                MsgDialog.Info(Nothing, Lang.T("Το ZoomClear είναι ήδη ανοιχτό", "ZoomClear is already open"), Lang.T("Κοίτα στη γραμμή εργασιών.", "Look in the taskbar."))
                Return 1
            End If
            Updater.RemoveOld()
            Log.Write($"ZoomClear {Updater.Current().ToString(3)} on {Environment.OSVersion.VersionString}, " & String.Join(", ", Gpu.List().Select(Function(g) $"{g.Name} {g.VramGb:0.#} GB")))
            ' nothing about models happens at the start: the search waits until a photo is open or the models are asked for
            LocalMindModels.SearchWhenNeeded = True
            LocalMindModels.Folder = settings.LocalMindFolder
            Dim phone = MakePhone(settings)
            Dim file_ = args.FirstOrDefault(Function(a) File.Exists(a))
            Dim photo As Pic = Nothing, photoFile = ""
            Do
                Dim again = False
                Using f As New MainForm(settings, phone, photo, photoFile)
                    Dim give = file_
                    file_ = Nothing
                    If give IsNot Nothing Then AddHandler f.Shown, Sub() f.BeginInvoke(Sub() f.OpenFile(give))
                    Application.Run(f)
                    again = f.Rebuild
                    photo = f.Photo
                    photoFile = f.PhotoFile
                End Using
                If Not again Then Exit Do
                Lang.Greek = settings.Language <> "en"
                Theme.Dark = settings.Dark
            Loop
            ' off the window's thread, which no longer answers
            Threading.Tasks.Task.Run(Function() phone.StopAsync()).Wait(4000)
            SdEngine.StopAll()
            one.ReleaseMutex()
        End Using
        If RestartAfterExit Then Process.Start(New ProcessStartInfo(Environment.ProcessPath, "--updated") With {.UseShellExecute = False})?.Dispose()
        Return 0
    End Function

    Friend Function MakePhone(settings As AppSettings) As PhoneServer
        Return New PhoneServer(Function(p, s, o, r, ct)
                                   o.Draw = settings.Options.Draw
                                   o.Lora = settings.Options.Lora
                                   Return JobQueue.RunAsync(p, s, o, settings.Device, r, ct)
                               End Function,
                               Function() String.Join(", ", Asset.Missing(Cleaner.Needs(Gpu.Choose(settings.Device), settings.Options.Draw)).Select(Function(a) a.Title)))
    End Function
End Module
