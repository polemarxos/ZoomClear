Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Public Class PhoneTests
    Private Shared ReadOnly DemoTime As String = Environment.GetEnvironmentVariable("PHONE_DEMO")

    ''' <summary>Pretends to be the AI: the result is the enlarged spot, "before" is a coarse copy.</summary>
    Private Shared Async Function Fake(photo As Pic, spot As Spot, o As CleanOptions, report As Action(Of StepReport), ct As CancellationToken) As Task(Of CleanResult)
        For i = 1 To 5
            report(New StepReport With {.Text = "Μεγέθυνση και καθάρισμα", .Fraction = i / 5})
            Await Task.Delay(If(DemoTime Is Nothing, 10, 600), ct)
        Next
        Dim p = photo.Crop(spot.X, spot.Y, spot.W, spot.H), big = p.Resize(p.W * o.Scale, p.H * o.Scale)
        Return New CleanResult With {.Picture = big, .Before = p.Resize(Math.Max(1, p.W \ 3), Math.Max(1, p.H \ 3)).Resize(big.W, big.H), .Spot = spot, .Scale = o.Scale}
    End Function

    Private Shared Function Server() As PhoneServer
        Return New PhoneServer(AddressOf Fake, Function(o) If(o.Quality = "clean", "SeedVR2", ""), Function(q) True)
    End Function

    Private Shared Function Field(text As String, name As String) As String
        Return JsonDocument.Parse(text).RootElement.GetProperty(name).ToString()
    End Function

    <Fact>
    Public Async Function A_photo_goes_in_and_a_clean_spot_comes_out() As Task
        Dim s = Server()
        Await s.StartAsync(18093, "ABCD2345")
        Using c As New HttpClient With {.BaseAddress = New Uri("http://127.0.0.1:18093/")}
            Assert.Contains("ZoomClear", Await c.GetStringAsync(""))
            Assert.Equal(HttpStatusCode.Unauthorized, (Await c.GetAsync("api/hello")).StatusCode)
            c.DefaultRequestHeaders.Add("X-Key", "abcd2345")
            Assert.True((Await c.GetAsync("api/hello")).IsSuccessStatusCode)
            Dim up = Await c.PostAsync("api/photo?name=cat.jpg", New ByteArrayContent(File.ReadAllBytes(Make.Photo("cat.jpg"))))
            Dim id = Field(Await up.Content.ReadAsStringAsync(), "id")
            Assert.Equal("image/jpeg", (Await c.GetAsync("api/photo/" & id)).Content.Headers.ContentType.MediaType)
            Dim ask = Function(q As String) c.PostAsync("api/clean/" & id, New StringContent("{""x"":10.4,""y"":20,""w"":50,""h"":40,""scale"":4,""quality"":""" & q & """,""strong"":true,""faces"":false}"))
            Dim no = Await ask("clean")
            Assert.Equal(HttpStatusCode.BadRequest, no.StatusCode)
            Assert.Contains("SeedVR2", Await no.Content.ReadAsStringAsync())
            Dim job = Field(Await (Await ask("fast")).Content.ReadAsStringAsync(), "id"), state = ""
            For i = 1 To 100
                state = Field(Await c.GetStringAsync("api/job/" & job), "state")
                If state <> "run" Then Exit For
                Await Task.Delay(50)
            Next
            Assert.Equal("done", state)
            Dim r = ImageFiles.Load(Await c.GetByteArrayAsync("api/job/" & job & "/png"), "r.png")
            Assert.Equal((200, 160), (r.W, r.H))
            Assert.Equal(HttpStatusCode.BadRequest, (Await c.PostAsync("api/photo?name=x.jpg", New StringContent("nonsense"))).StatusCode)
        End Using
        Await s.StopAsync()
    End Function

    <Fact>
    Public Async Function Guessing_the_key_is_stopped() As Task
        Dim s = Server(), last = HttpStatusCode.OK
        Await s.StartAsync(18094, "ABCD2345")
        Using c As New HttpClient
            For i = 1 To 10
                Using q As New HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:18094/api/hello")
                    q.Headers.Add("X-Key", "WRONG" & i)
                    last = (Await c.SendAsync(q)).StatusCode
                End Using
            Next
        End Using
        Assert.Equal(HttpStatusCode.TooManyRequests, last)
        Await s.StopAsync()
    End Function

    ''' <summary>With PHONE_DEMO=seconds the server stays open, to look at the page in a browser.</summary>
    <Fact>
    Public Async Function Demo() As Task
        If DemoTime Is Nothing Then Return
        Dim s = Server()
        Await s.StartAsync(18095, "ABCD2345")
        Await Task.Delay(Integer.Parse(DemoTime) * 1000)
        Await s.StopAsync()
    End Function
End Class
