Imports System.Collections.Concurrent
Imports System.IO
Imports System.Net
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.AspNetCore.Builder
Imports Microsoft.AspNetCore.Hosting
Imports Microsoft.AspNetCore.Http
Imports Microsoft.Extensions.Logging

''' <summary>
''' A small web server for phones and tablets on the same network. The page itself is open, everything else needs the key that
''' is part of the QR code. Photos stay in memory and disappear when the server stops.
''' </summary>
Public Class PhoneServer
    Private Class Photo
        Public Property Picture As Pic
        Public Property View As Byte()
        Public Property Name As String
        Public Property Used As DateTime
    End Class

    Private Class Job
        Public Property Name As String
        Public Property Text As String = ""
        Public Property Fraction As Double
        Public Property State As String = "run"        ' run, done, failed, stopped
        Public Property Result As CleanResult
        Public Property Failure As String = ""
        Public ReadOnly Property Cancel As New CancellationTokenSource
        Public Property Made As DateTime = DateTime.UtcNow
    End Class

    Public Delegate Function Runner(photo As Pic, spot As Spot, options As CleanOptions, report As Action(Of StepReport), ct As CancellationToken) As Task(Of CleanResult)

    Private _app As WebApplication
    Private ReadOnly _photos As New ConcurrentDictionary(Of String, Photo)
    Private ReadOnly _jobs As New ConcurrentDictionary(Of String, Job)
    Private ReadOnly _wrong As New ConcurrentDictionary(Of String, (Count As Integer, Until As DateTime))
    Private ReadOnly _run As Runner
    Private ReadOnly _missing As Func(Of CleanOptions, String)
    Private ReadOnly _allows As Func(Of String, Boolean)
    Private _key As String = ""
    Public Property Port As Integer
    ''' <summary>A phone has just used the server.</summary>
    Public Event Used As EventHandler

    ''' <param name="missing">What still has to be downloaded on the PC for these options, or empty.</param>
    Public Sub New(run As Runner, missing As Func(Of CleanOptions, String), allows As Func(Of String, Boolean))
        _run = run
        _allows = allows
        _missing = missing
    End Sub

    Public ReadOnly Property IsRunning As Boolean
        Get
            Return _app IsNot Nothing
        End Get
    End Property

    Public Async Function StartAsync(port As Integer, key As String) As Task
        If _app IsNot Nothing Then Await StopAsync()
        Dim builder = WebApplication.CreateSlimBuilder(New WebApplicationOptions With {.ContentRootPath = AppContext.BaseDirectory, .Args = Array.Empty(Of String)()})
        builder.Logging.ClearProviders()
        builder.WebHost.ConfigureKestrel(Sub(o)
                                             o.ListenAnyIP(port)
                                             o.Limits.MaxRequestBodySize = 200L << 20
                                             o.AddServerHeader = False
                                         End Sub)
        Dim app = builder.Build()
        RunExtensions.Run(app, New RequestDelegate(AddressOf HandleAsync))
        Dim failure As Exception = Nothing
        Try
            Await app.StartAsync().ConfigureAwait(False)
        Catch ex As Exception
            failure = ex
        End Try
        If failure IsNot Nothing Then
            Await app.DisposeAsync().ConfigureAwait(False)
            Throw New IOException(Lang.T($"Η θύρα {port} χρησιμοποιείται από άλλο πρόγραμμα. Άλλαξέ την στις ρυθμίσεις.", $"Port {port} is used by another program. Change it in the settings."), failure)
        End If
        _key = key
        Me.Port = port
        _app = app
        Log.Write("Phone server started on port " & port)
    End Function

    Public Async Function StopAsync() As Task
        Dim app = _app
        _app = Nothing
        If app Is Nothing Then Return
        For Each j In _jobs.Values : j.Cancel.Cancel() : Next
        Try
            Using t As New CancellationTokenSource(2000)
                Await app.StopAsync(t.Token).ConfigureAwait(False)
            End Using
        Catch
        End Try
        Await app.DisposeAsync().ConfigureAwait(False)
        _photos.Clear()
        _jobs.Clear()
        Log.Write("Phone server stopped")
    End Function

    ''' <summary>The addresses other devices can reach, the likeliest first.</summary>
    Public Shared Function Addresses() As List(Of String)
        Dim found As New List(Of (Rank As Integer, Ip As String))
        Try
            For Each n In NetworkInterface.GetAllNetworkInterfaces()
                If n.OperationalStatus <> OperationalStatus.Up OrElse n.NetworkInterfaceType = NetworkInterfaceType.Loopback OrElse n.NetworkInterfaceType = NetworkInterfaceType.Tunnel Then Continue For
                Dim props = n.GetIPProperties()
                Dim about = (n.Description & " " & n.Name).ToLowerInvariant()
                Dim made = {"virtual", "vethernet", "hyper-v", "vmware", "virtualbox", "wsl", "vpn", "wireguard", "tap-"}.Any(Function(v) about.Contains(v))
                ' the network with a router is the one the phone is in
                Dim routed = props.GatewayAddresses.Any(Function(g) g.Address.AddressFamily = AddressFamily.InterNetwork AndAlso Not g.Address.Equals(IPAddress.Any))
                For Each u In props.UnicastAddresses
                    If u.Address.AddressFamily <> AddressFamily.InterNetwork Then Continue For
                    Dim b = u.Address.GetAddressBytes()
                    If b(0) = 169 AndAlso b(1) = 254 Then Continue For
                    found.Add((If(routed, 0, 4) + If(made, 8, 0) + If(b(0) = 192 AndAlso b(1) = 168, 0, 1), u.Address.ToString()))
                Next
            Next
        Catch ex As Exception
            Log.Write("Could not read the network addresses", ex)
        End Try
        Return found.OrderBy(Function(f) f.Rank).Select(Function(f) f.Ip).Distinct().ToList()
    End Function

    ''' <summary>The key goes after #: the browser keeps it to itself and never puts it in an address it asks for.</summary>
    Public Function Link(ip As String) As String
        Return $"http://{ip}:{Port}/#{_key}"
    End Function

    ' ---------- requests ----------

    Private Async Function HandleAsync(c As HttpContext) As Task
        Dim path_ = If(c.Request.Path.Value, "/")
        c.Response.Headers("X-Content-Type-Options") = "nosniff"
        c.Response.Headers("Cache-Control") = "no-store"
        c.Response.Headers("Referrer-Policy") = "no-referrer"
        Dim failure As Exception = Nothing, status = 500
        Try
            If path_ = "/" AndAlso HttpMethods.IsGet(c.Request.Method) Then
                c.Response.Headers("Content-Security-Policy") = "default-src 'none'; img-src 'self' blob: data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; manifest-src 'self'; frame-ancestors 'none'"
                Await SendAsync(c, Resource("phone.html"), "text/html; charset=utf-8")
                Return
            End If
            If path_ = "/icon.png" Then
                Await SendAsync(c, Resource("icon.png"), "image/png")
                Return
            End If
            If Not path_.StartsWith("/api/") Then
                c.Response.StatusCode = 404
                Return
            End If
            If Not Allowed(c) Then Return
            Await ApiAsync(c, path_.Substring(5).Split("/"c))
        Catch ex As OperationCanceledException
        Catch ex As BadHttpRequestException
            failure = ex : status = ex.StatusCode
        Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is JsonException
            failure = ex : status = 400
        Catch ex As Exception
            Log.Write("Phone request " & path_ & " failed", ex)
            failure = ex
        End Try
        If failure IsNot Nothing AndAlso Not c.Response.HasStarted Then
            c.Response.StatusCode = status
            Await JsonAsync(c, New With {.error = failure.Message})
        End If
    End Function

    Private Function Allowed(c As HttpContext) As Boolean
        Dim who = If(c.Connection.RemoteIpAddress?.ToString(), "?")
        Dim w As (Count As Integer, Until As DateTime) = Nothing
        If _wrong.TryGetValue(who, w) AndAlso w.Count >= 8 AndAlso w.Until > DateTime.UtcNow Then
            c.Response.StatusCode = 429
            Return False
        End If
        Dim given = c.Request.Headers("X-Key").ToString().Trim().ToUpperInvariant()
        If CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(_key))) Then
            Dim gone As (Integer, DateTime) = Nothing
            _wrong.TryRemove(who, gone)
            Return True
        End If
        _wrong.AddOrUpdate(who, (1, DateTime.UtcNow.AddMinutes(5)), Function(k, old) (If(old.Until < DateTime.UtcNow, 1, old.Count + 1), DateTime.UtcNow.AddMinutes(5)))
        c.Response.StatusCode = 401
        Return False
    End Function

    Private Async Function ApiAsync(c As HttpContext, p As String()) As Task
        Dim post = HttpMethods.IsPost(c.Request.Method)
        Select Case p(0)
            Case "hello"
                Await JsonAsync(c, New With {.app = "ZoomClear", .greek = Lang.Greek, .smallest = Limits.SmallestForMax, .qualities = {"fast", "clean", "max"}.Where(Function(q) _allows(q)).ToArray()})
            Case "photo"
                If post Then
                    RaiseEvent Used(Me, EventArgs.Empty)
                    Dim data As Byte()
                    Using ms As New MemoryStream
                        Await c.Request.Body.CopyToAsync(ms, c.RequestAborted)
                        data = ms.ToArray()
                    End Using
                    Dim name = Path.GetFileName(c.Request.Query("name").ToString())
                    Dim ph As New Photo With {.Name = name, .Used = DateTime.UtcNow}
                    Await Task.Run(Sub()
                                       ph.Picture = ImageFiles.Load(data, name)
                                       Dim k = Math.Min(1, 2000.0 / Math.Max(ph.Picture.W, ph.Picture.H))
                                       Dim small = If(k < 1, ph.Picture.Resize(Math.Max(1, CInt(ph.Picture.W * k)), Math.Max(1, CInt(ph.Picture.H * k))), ph.Picture)
                                       ph.View = ImageFiles.Encode(small, "jpg", 88)
                                   End Sub)
                    ' a phone photo takes 150 MB in memory: only the last few stay
                    For Each old In _photos.OrderByDescending(Function(x) x.Value.Used).Skip(2).ToArray()
                        Dim gone As Photo = Nothing
                        _photos.TryRemove(old.Key, gone)
                    Next
                    Dim id = NewId()
                    _photos(id) = ph
                    Await JsonAsync(c, New With {.id = id, .w = ph.Picture.W, .h = ph.Picture.H})
                Else
                    Dim ph = FindPhoto(p)
                    If ph Is Nothing Then c.Response.StatusCode = 404 Else Await SendAsync(c, ph.View, "image/jpeg")
                End If
            Case "clean"
                If Not post Then
                    c.Response.StatusCode = 405
                    Return
                End If
                Dim ph = FindPhoto(p)
                If ph Is Nothing Then
                    c.Response.StatusCode = 404
                    Return
                End If
                RaiseEvent Used(Me, EventArgs.Empty)
                Using doc = Await JsonDocument.ParseAsync(c.Request.Body, Nothing, c.RequestAborted)
                    Dim r = doc.RootElement
                    Dim o As New CleanOptions With {.Scale = r.GetProperty("scale").GetInt32(), .Quality = r.GetProperty("quality").GetString(), .Strong = r.GetProperty("strong").GetBoolean(), .Faces = r.GetProperty("faces").GetBoolean()}
                    o.Fix()
                    Dim num = Function(n As String) CInt(Math.Clamp(Math.Round(r.GetProperty(n).GetDouble()), -100000, 100000))
                    Dim s = New Spot(num("x"), num("y"), num("w"), num("h")).Inside(ph.Picture.W, ph.Picture.H)
                    Dim need = _missing(o)
                    If need <> "" Then Throw New InvalidDataException(Lang.T("Λείπουν μοντέλα. Κατέβασέ τα πρώτα από τον υπολογιστή: ", "Some models are missing. Download them on the PC first: ") & need)
                    Dim id = Begin(ph, s, o)
                    Await JsonAsync(c, New With {.id = id})
                End Using
            Case "job"
                Dim j As Job = Nothing
                If p.Length < 2 OrElse Not _jobs.TryGetValue(p(1), j) Then
                    c.Response.StatusCode = 404
                ElseIf p.Length = 2 Then
                    Await JsonAsync(c, New With {.state = j.State, .text = j.Text, .fraction = j.Fraction, .error = j.Failure, .note = If(j.Result?.Note, ""), .scale = If(j.Result Is Nothing, 0, j.Result.Scale), .w = If(j.Result Is Nothing, 0, j.Result.Picture.W), .h = If(j.Result Is Nothing, 0, j.Result.Picture.H)})
                ElseIf p(2) = "stop" AndAlso post Then
                    j.Cancel.Cancel()
                    Await JsonAsync(c, New With {.ok = True})
                ElseIf j.Result Is Nothing Then
                    c.Response.StatusCode = 404
                ElseIf p(2) = "before" Then
                    Await SendAsync(c, ImageFiles.Encode(j.Result.Before, "jpg", 92), "image/jpeg")
                ElseIf p(2) = "after" Then
                    Await SendAsync(c, ImageFiles.Encode(j.Result.Picture, "jpg", 95), "image/jpeg")
                ElseIf p(2) = "png" Then
                    Await SendAsync(c, ImageFiles.Encode(j.Result.Picture, "png"), "image/png")
                Else
                    c.Response.StatusCode = 404
                End If
            Case Else
                c.Response.StatusCode = 404
        End Select
    End Function

    Private Function FindPhoto(p As String()) As Photo
        Dim ph As Photo = Nothing
        If p.Length < 2 OrElse Not _photos.TryGetValue(p(1), ph) Then Return Nothing
        ph.Used = DateTime.UtcNow
        Return ph
    End Function

    Private Function Begin(ph As Photo, s As Spot, o As CleanOptions) As String
        For Each old In _jobs.Where(Function(x) x.Value.State <> "run").OrderByDescending(Function(x) x.Value.Made).Skip(4).ToArray()
            Dim gone As Job = Nothing
            _jobs.TryRemove(old.Key, gone)
        Next
        If _jobs.Values.Where(Function(x) x.State = "run").Count() >= 5 Then Throw New InvalidDataException(Lang.T("Περιμένουν ήδη πολλές εργασίες.", "Too many jobs are already waiting."))
        Dim j As New Job With {.Name = ph.Name}, id = NewId()
        _jobs(id) = j
        Dim t = Task.Run(Async Function()
                             Try
                                 j.Result = Await _run(ph.Picture, s, o, Sub(r)
                                                                             j.Text = r.Text
                                                                             j.Fraction = r.Fraction
                                                                         End Sub, j.Cancel.Token)
                                 j.State = "done"
                             Catch ex As OperationCanceledException
                                 j.State = "stopped"
                             Catch ex As Exception
                                 Log.Write("A job from the phone failed", ex)
                                 j.Failure = ex.Message
                                 j.State = "failed"
                             End Try
                         End Function)
        Return id
    End Function

    Private Shared Function NewId() As String
        Return Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()
    End Function

    Private Shared Function Resource(name As String) As Byte()
        Using s = GetType(PhoneServer).Assembly.GetManifestResourceStream(name), m As New MemoryStream
            s.CopyTo(m)
            Return m.ToArray()
        End Using
    End Function

    Private Shared Async Function SendAsync(c As HttpContext, data As Byte(), kind As String) As Task
        c.Response.ContentType = kind
        c.Response.ContentLength = data.Length
        Await c.Response.Body.WriteAsync(data.AsMemory(), c.RequestAborted)
    End Function

    Private Shared Function JsonAsync(c As HttpContext, item As Object) As Task
        Return SendAsync(c, JsonSerializer.SerializeToUtf8Bytes(item), "application/json")
    End Function
End Class
