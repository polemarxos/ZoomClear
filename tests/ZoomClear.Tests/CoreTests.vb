Imports System.IO
Imports System.Text
Imports ImageMagick
Imports Xunit

Public Module Make
    Public Function Photo(name As String) As String
        Return Path.Combine(AppContext.BaseDirectory, "photos", name)
    End Function

    Public Function Gradient(w As Integer, h As Integer) As Pic
        Dim p As New Pic(w, h)
        For y = 0 To h - 1
            For x = 0 To w - 1
                Dim i = (y * w + x) * 3
                p.D(i) = CByte(x * 200 \ w) : p.D(i + 1) = CByte(y * 255 \ h) : p.D(i + 2) = CByte(((x \ 8 + y \ 8) And 1) * 120 + 60)
            Next
        Next
        Return p
    End Function
End Module

Public Class SpotTests
    <Fact>
    Public Sub A_frame_drawn_backwards_and_outside_is_put_right()
        Dim s = New Spot(90, 80, -40, -100).Inside(100, 100)
        Assert.Equal((50, 0, 40, 80), (s.X, s.Y, s.W, s.H))
    End Sub

    <Fact>
    Public Sub Surroundings_stay_inside_the_photo()
        Dim s = New Spot(0, 90, 20, 10).Around(0.25, 16, 100, 100)
        Assert.Equal((0, 74, 36, 26), (s.X, s.Y, s.W, s.H))
    End Sub

    <Fact>
    Public Sub Large_spots_get_a_smaller_scale()
        Assert.Equal(8, Limits.BestScale(New Spot(0, 0, 200, 200), 8))
        Assert.Equal(4, Limits.BestScale(New Spot(0, 0, 1500, 1000), 8))
        Assert.True(Limits.TooLarge(New Spot(0, 0, 6000, 4000)))
    End Sub

    <Theory>
    <InlineData(1000, 1024)> <InlineData(1025, 1024)> <InlineData(4000, 1024)> <InlineData(2000, 512)>
    Public Sub Parts_cover_everything_and_overlap(length As Integer, size As Integer)
        Dim p = Cleaner.Parts(length, size, 96)
        Assert.Equal(0, p(0))
        If length > size Then Assert.Equal(length - size, p.Last())
        For i = 1 To p.Length - 1 : Assert.InRange(p(i) - p(i - 1), 1, size - 96) : Next
    End Sub

    <Theory>
    <InlineData(400, 300, 16)> <InlineData(3000, 400, 16)> <InlineData(4000, 4000, 8)>
    Public Sub The_drawing_size_fits_the_model(w As Integer, h As Integer, gb As Double)
        Dim s = Cleaner.DrawSize(w, h, gb)
        Assert.Equal(0, s.W Mod 32) : Assert.Equal(0, s.H Mod 32)
        Assert.InRange(CLng(s.W) * s.H, 700000L, 2300000L)
    End Sub
End Class

Public Class ModelTests
    <Theory>
    <InlineData(15.6, "seed7b", False)> <InlineData(24, "seed7b", False)> <InlineData(12, "seed7b", False)> <InlineData(8, "seed3b", False)> <InlineData(6, "seed3b", True)> <InlineData(0, "seed3b", True)>
    Public Sub SeedVR2_follows_the_memory_of_the_card(gb As Double, seed As String, slow As Boolean)
        Dim p = ModelPlan.ForVram(gb)
        Assert.Equal((seed, slow), (p.Seed, p.Slow))
    End Sub

    <Fact>
    Public Sub Qwen_draws_and_SeedVR2_enlarges()
        For Each gb In {0, 6, 8, 16}
            For Each name In {"NVIDIA GeForce RTX", "AMD Radeon"}
                Dim card = If(gb = 0, Nothing, New GpuInfo With {.Name = name, .VramBytes = CLng(gb) << 30}), seed = If(gb = 16, "seed7b", "seed3b")
                Assert.Equal(Cleaner.Needs(card, If(gb = 16, "2511", "2.1")), Cleaner.Needs(card))
                For Each id In Cleaner.Needs(card, "2511") : Assert.NotNull(Asset.ById(id)) : Next
                Assert.Equal({"qwen", "lightning", "qwenvae", "qwenllm", "qwenvision", seed, "seedvae"}, Cleaner.Needs(card, "2.1").Where(Function(x) Not x.StartsWith("sd-")))
                Assert.Equal({"edit", "editlightning", "editvae", "editllm", "editvision", seed, "seedvae"}, Cleaner.Needs(card, "2511").Where(Function(x) Not x.StartsWith("sd-")))
            Next
        Next
        Assert.DoesNotContain(Asset.All, Function(a) {"nomos", "codeformer", "yunet", "onnxruntime", "directml", "qwenq4"}.Contains(a.Id))
        Assert.Equal(Asset.All.Length, Asset.All.Select(Function(a) a.Id).Distinct().Count())
        For Each a In Asset.All : Assert.Matches("^[0-9a-f]{64}$", a.Sha256) : Next
    End Sub

    <Theory>
    <InlineData(24, "2511")> <InlineData(15.6, "2511")> <InlineData(12, "2.1")> <InlineData(8, "2.1")> <InlineData(0, "2.1")>
    Public Sub The_model_follows_the_memory_of_the_card(gb As Double, id As String)
        Assert.Equal("auto", New CleanOptions().Draw)
        Assert.Equal(id, DrawModel.Choose("auto", gb).Id)
        For Each m In DrawModel.All : Assert.Same(m, DrawModel.Choose(m.Id, gb)) : Next
        Dim o As New CleanOptions With {.Draw = "other"}
        o.Fix()
        Assert.Equal("auto", o.Draw)
    End Sub

    <Theory>
    <InlineData("2.1", "4", "qwen_image_2.1_int8_convrot.safetensors", False)> <InlineData("2511", "8", "qwen_image_edit_2511_int8_convrot.safetensors", True)>
    Public Sub Each_model_runs_with_its_own_steps(id As String, steps As String, file As String, shift As Boolean)
        Dim e As New SdEngine(New GpuInfo With {.Name = "NVIDIA GeForce RTX 5070 Ti", .VramBytes = 16L << 30})
        Dim a = e.DrawArgs(DrawModel.Choose(id, 16), Nothing, "in.png", "out.png", 1024, 1024, 42, 32)
        Assert.Equal(steps, a(Array.IndexOf(a, "--steps") + 1))
        Assert.Equal("1", a(Array.IndexOf(a, "--cfg-scale") + 1))
        Assert.Equal(file, Path.GetFileName(a(Array.IndexOf(a, "--diffusion-model") + 1)))
        Assert.Equal(shift, a.Contains("--flow-shift"))
        Assert.Contains("--offload-to-cpu", a)
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(a(Array.IndexOf(a, "-p") + 1), "<lora:"))
    End Sub

    Private Shared Sub WriteLora(file As String, json As String)
        Directory.CreateDirectory(Path.GetDirectoryName(file))
        Dim b = Global.System.Text.Encoding.UTF8.GetBytes(json)
        IO.File.WriteAllBytes(file, BitConverter.GetBytes(CLng(b.Length)).Concat(b).Concat(New Byte(31) {}).ToArray())
    End Sub

    <Fact>
    Public Sub Loras_are_listed_for_the_model_they_fit()
        ' on the drive of the app: from another one the files are copied, which the self-test tries with real ones
        Dim dir = Path.Combine(Paths.BaseDir, "lora-" & Guid.NewGuid().ToString("N")), folder = Path.Combine(dir, "Models", "Loras")
        Dim layer = Function(name As String, width As Integer) $"{{""{name}"":{{""dtype"":""F16"",""shape"":[16,{width}],""data_offsets"":[0,32]}}}}"
        Try
            WriteLora(Path.Combine(folder, "Fine fur.safetensors"), layer("diffusion_model.transformer_blocks.0.attn.to_k.lora_A.weight", 3072))
            WriteLora(Path.Combine(folder, "old_photo.safetensors"), layer("transformer_blocks.7.attn.to_q.lora_down.weight", 3072))
            WriteLora(Path.Combine(folder, "kohya.safetensors"), layer("lora_unet_transformer_blocks_3_attn_to_q.lora_down.weight", 3072))
            WriteLora(Path.Combine(folder, "small.safetensors"), layer("transformer.transformer_blocks.0.attn.to_q.lora.down.weight", 4096))
            ' not offered: another kind of model, speed, adult by name and by its own notes, broken
            WriteLora(Path.Combine(folder, "wan.safetensors"), layer("diffusion_model.blocks.0.self_attn.q.lora_A.weight", 3072))
            WriteLora(Path.Combine(folder, "speed-qwen.safetensors"), layer("transformer_blocks.0.attn.to_q.lora_down.weight", 3072))
            WriteLora(Path.Combine(folder, "Qwen_Snofs_1_3.safetensors"), layer("transformer_blocks.0.attn.to_q.lora_down.weight", 3072))
            WriteLora(Path.Combine(folder, "renamed.safetensors"), "{""__metadata__"":{""ss_tag_frequency"":""nsfw, woman""}," & layer("transformer_blocks.0.attn.to_q.lora_down.weight", 3072).Substring(1))
            File.WriteAllText(Path.Combine(folder, "broken.safetensors"), "this is not a LoRA at all")
            LocalMindModels.Folder = dir
            Assert.Equal({"Fine fur", "kohya", "old_photo"}, Loras.ForModel("2511").Select(Function(l) l.Title))
            Assert.Equal({"small"}, Loras.ForModel("2.1").Select(Function(l) l.Title))
            Dim fur = Loras.ForModel("2511")(0)
            Assert.Same(fur, Loras.Find(fur.File, "2511"))
            Assert.Null(Loras.Find(fur.File, "2.1")) : Assert.Null(Loras.Find("", "2511"))
            Assert.Null(Loras.Find(Path.Combine(folder, "Qwen_Snofs_1_3.safetensors"), "2511"))
            ' the engine gets the way from the folder of the speed LoRA to this one
            Dim e As New SdEngine(New GpuInfo With {.Name = "NVIDIA GeForce RTX 5070 Ti", .VramBytes = 16L << 30})
            Dim a = e.DrawArgs(DrawModel.Choose("2511", 16), fur, "in.png", Path.Combine(dir, "out.png"), 1024, 1024, 42, 32)
            Dim tags = Global.System.Text.RegularExpressions.Regex.Matches(a(Array.IndexOf(a, "-p") + 1), "<lora:([^:>]+):1>"), from = a(Array.IndexOf(a, "--lora-model-dir") + 1)
            Assert.Equal(2, tags.Count)
            Assert.True(File.Exists(Path.Combine(from, tags(1).Groups(1).Value)))
        Finally
            LocalMindModels.Folder = ""
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Old_files_are_listed_and_only_the_chosen_ones_deleted()
        Dim dir = Path.Combine(Paths.Tools, "models"), onnx = Path.Combine(Paths.Tools, "onnxruntime"), other = Path.Combine(Path.GetTempPath(), "other-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir) : Directory.CreateDirectory(onnx)
        Dim made = {"4xNomos8kSC.safetensors", "codeformer.onnx", "codeformer-21710e7a.part", "NoctQ_V4_int8_convrot.safetensors", Asset.ById("qwen").FileName, Asset.ById("edit").FileName, "mine.safetensors"}
        For Each f In made : File.WriteAllText(Path.Combine(dir, f), "1234") : Next
        File.WriteAllText(Path.Combine(onnx, "onnxruntime.dll"), "1234") : File.WriteAllText(other, "1234")
        Try
            Dim found = Retired.Find({"edit"})
            Assert.Equal({"4xNomos8kSC", "CodeFormer", "Noct Q V4", "ONNX Runtime"}, found.Where(Function(o) o.Retired).Select(Function(o) o.Title).Order())
            Assert.Equal({"Qwen-Image 2.1"}, found.Where(Function(o) Not o.Retired).Select(Function(o) o.Title))
            Assert.Equal(8L, found.Single(Function(o) o.Title = "CodeFormer").Size)
            ' looking deletes nothing
            Assert.Equal(made.Length, Directory.GetFiles(dir).Length)
            Dim done = Retired.Delete(found.Where(Function(o) o.Retired AndAlso o.Title <> "Noct Q V4").Append(New OldFile With {.Files = New List(Of String) From {other}}))
            Assert.Equal(16L, done.Freed) : Assert.Empty(done.Failed)
            Assert.Equal({"NoctQ_V4_int8_convrot.safetensors", Asset.ById("qwen").FileName, Asset.ById("edit").FileName, "mine.safetensors"}.Order(), Directory.GetFiles(dir).Select(Function(f) Path.GetFileName(f)).Order())
            Assert.False(Directory.Exists(onnx))
            Assert.True(File.Exists(other))
        Finally
            For Each f In made : File.Delete(Path.Combine(dir, f)) : Next
            File.Delete(other)
        End Try
    End Sub

    <Fact>
    Public Sub Files_of_LocalMind_are_found_by_size()
        Dim dir = Paths.NewTemp()
        Try
            Dim a = Asset.ById("lightning"), f = Path.Combine(dir, "Models", "Loras", "speed-qwen.safetensors")
            Directory.CreateDirectory(Path.GetDirectoryName(f))
            Using s = File.Create(f) : s.SetLength(a.Size) : End Using
            LocalMindModels.Folder = dir
            Assert.Equal(f, a.Target())
            Assert.True(a.IsInstalled())
            Assert.Null(LocalMindModels.Find(Asset.ById("qwen")))
        Finally
            LocalMindModels.Folder = ""
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub LocalMind_can_keep_its_models_elsewhere_and_complete_them()
        Dim dir = Paths.NewTemp()
        Try
            Dim app = Path.Combine(dir, "LocalMind"), store = Path.Combine(dir, "AI", "Store"), a = Asset.ById("lightning")
            Dim repo = Path.Combine(store, "Images", "repo"), f = Path.Combine(repo, "x.safetensors")
            Directory.CreateDirectory(Path.Combine(app, "Data")) : Directory.CreateDirectory(Path.Combine(app, "Models")) : Directory.CreateDirectory(repo)
            File.WriteAllText(Path.Combine(app, "Data", "settings.json"), System.Text.Json.JsonSerializer.Serialize(New With {.Language = "el", .ModelsFolder = store}))
            ' LocalMind has made the file longer; without its note about the first size it is not taken
            Using s = File.Create(f) : s.SetLength(a.Size + 73) : End Using
            LocalMindModels.Folder = app
            Assert.Null(LocalMindModels.Find(a))
            File.WriteAllText(f & ".lmfix", a.Size.ToString())
            For Each chosen In {app, store, repo}
                LocalMindModels.Folder = chosen
                Assert.Equal(f, LocalMindModels.Find(a))
            Next
            Assert.Equal({"lightning"}, LocalMindModels.Reused({"lightning", "qwen", "seedvae"}).Select(Function(x) x.Id))
            ' the name that LocalMind gave it is shown, and an own copy can still be downloaded
            Assert.Equal(("x.safetensors", "LocalMind"), a.Source())
            Assert.Empty(Asset.Missing({"lightning"}))
            Assert.Equal({"lightning"}, Asset.Missing({"lightning"}, True).Select(Function(x) x.Id))
            Dim own = Path.Combine(Paths.Tools, "models", a.FileName)
            Directory.CreateDirectory(Path.GetDirectoryName(own))
            Using s = File.Create(own) : s.SetLength(a.Size) : End Using
            Try
                Assert.Equal((a.FileName, "ZoomClear"), a.Source())
                Assert.Equal(own, a.Target())
                Assert.Empty(Asset.Missing({"lightning"}, True))
            Finally
                File.Delete(own)
            End Try
        Finally
            LocalMindModels.Folder = ""
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Files_and_engine_of_PastTint_are_used_together_with_LocalMind()
        ' both apps lie next to ZoomClear's folder and are found without being chosen
        Dim up = Directory.GetParent(Paths.BaseDir).FullName, id = Guid.NewGuid().ToString("N")
        Dim tint = Path.Combine(up, "PastTint-" & id), mind = Path.Combine(up, "LocalMind-" & id), amd As New GpuInfo With {.Name = "AMD Radeon", .VramBytes = 16L << 30}
        Dim put = Sub(f As String, size As Long)
                      Directory.CreateDirectory(Path.GetDirectoryName(f))
                      Using s = File.Create(f) : s.SetLength(size) : End Using
                  End Sub
        Try
            Dim seed = Path.Combine(tint, "tools", "models", "seedvr2_ema_vae_fp16.safetensors"), lora = Path.Combine(mind, "Models", "Loras", "x.safetensors")
            put(seed, Asset.ById("seedvae").Size) : put(lora, Asset.ById("lightning").Size)
            Dim engine = Path.Combine(tint, "tools", "sd-vulkan")
            Directory.CreateDirectory(engine)
            LocalMindModels.Folder = ""
            LocalMindModels.Search()
            Assert.Equal(seed, Asset.ById("seedvae").Target())
            Assert.Equal(lora, Asset.ById("lightning").Target())
            Assert.Equal(("PastTint", "LocalMind"), (LocalMindModels.OwnerOf(seed), LocalMindModels.OwnerOf(lora)))
            Assert.Contains("sd-vulkan", Cleaner.Needs(amd))                         ' the engine is not complete yet
            File.WriteAllText(Path.Combine(engine, "sd-vulkan.ok"), "another version")
            Assert.Contains("sd-vulkan", Cleaner.Needs(amd))
            File.WriteAllText(Path.Combine(engine, "sd-vulkan.ok"), Asset.ById("sd-vulkan").Sha256)
            Assert.DoesNotContain("sd-vulkan", Cleaner.Needs(amd))
            Assert.Equal(engine, New SdEngine(amd).BorrowedFolder())
            Assert.Equal({"lightning", "seedvae"}, LocalMindModels.Reused(Cleaner.Needs(amd, "2.1")).Select(Function(a) a.Id))
        Finally
            Directory.Delete(tint, True) : Directory.Delete(mind, True)
            LocalMindModels.Search()
        End Try
    End Sub

    <Fact>
    Public Sub The_engine_of_LocalMind_is_used_from_its_folder()
        Assert.Equal(1307, LocalMindEngine.VersionOf("master-1307-0a45f1e"))
        Assert.Equal(1310, LocalMindEngine.VersionOf("engines-cuda13/sd-master-1310-abcdef1-r12-bin-win-cuda13-x64.zip"))
        Assert.Equal(0, LocalMindEngine.VersionOf("master-0a45f1e"))
        Dim dir = Paths.NewTemp(), card As New GpuInfo With {.Name = "NVIDIA GeForce RTX 5070 Ti", .VramBytes = 16L << 30}
        Dim mark = Path.Combine(Paths.Tools, "localmind-engine-failed.txt")
        Try
            Dim place = Path.Combine(dir, "Engine", "sd", "cuda13"), exe = Path.Combine(place, If(OperatingSystem.IsWindows(), "sd-cli.exe", "sd-cli"))
            Directory.CreateDirectory(place) : Directory.CreateDirectory(Path.Combine(dir, "Models"))
            File.WriteAllText(exe, "") : File.WriteAllText(Path.Combine(place, "version.txt"), "engines-cuda13/sd-master-1200-abcdef1-r9-bin-win-cuda13-x64.zip")
            LocalMindModels.Folder = dir
            Assert.Null(LocalMindEngine.Find(card))                                         ' too old
            File.WriteAllText(Path.Combine(place, "version.txt"), "engines-cuda13/sd-master-1310-abcdef1-r12-bin-win-cuda13-x64.zip")
            Assert.Null(LocalMindEngine.Find(card))                                         ' the CUDA files are missing
            File.WriteAllText(Path.Combine(place, "cudart64_13.dll"), "")
            For Each chosen In {dir, Path.Combine(dir, "Models")}
                LocalMindModels.Folder = chosen
                Assert.Equal(exe, LocalMindEngine.Find(card).Exe)
            Next
            Assert.DoesNotContain("sd-cuda", Cleaner.Needs(card))
            Assert.DoesNotContain("sd-cuda", Cleaner.Needs(New GpuInfo With {.Name = "AMD Radeon", .VramBytes = 16L << 30}))
            ' other NVIDIA cards leave CUDA 13 alone and take CUDA 12
            Dim older As New GpuInfo With {.Name = "NVIDIA GeForce RTX 4070", .VramBytes = 12L << 30}
            Assert.Null(LocalMindEngine.Find(older))
            Assert.Contains("sd-cuda", Cleaner.Needs(older))
            For Each c In {("NVIDIA GeForce RTX 5070 Ti", 581.57, "cuda13"), ("NVIDIA GeForce RTX 5060 Laptop GPU", 0.0, "cuda13"), ("NVIDIA GeForce RTX 5090", 572.16, "cuda12"),
                           ("NVIDIA GeForce RTX 4090", 581.57, "cuda12"), ("NVIDIA GeForce GTX 1050 Ti", 581.57, "cuda12"), ("NVIDIA RTX 5000 Ada Generation", 581.57, "cuda12")}
                Assert.Equal(c.Item3, LocalMindEngine.KindFor(c.Item1, c.Item2))
            Next
            Assert.Equal(581.57, LocalMindEngine.DriverOf("32.0.15.8157"))
            Assert.Equal(580.05, LocalMindEngine.DriverOf("32.0.15.8005"))
            Assert.Equal(0.0, LocalMindEngine.DriverOf(""))
            LocalMindEngine.Find(card).MarkFailed()
            Assert.Null(LocalMindEngine.Find(card))
            Assert.Contains("sd-cuda", Cleaner.Needs(card))
        Finally
            LocalMindModels.Folder = ""
            If File.Exists(mark) Then File.Delete(mark)
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub The_script_names_every_part()
        Dim files As New List(Of (Input As String, Output As String)) From {("C:\a b\in0.png", "C:\a b\out0.png"), ("C:\a b\in1.png", "C:\a b\out1.png")}
        Dim t = SdEngine.SeedScript(files, "C:\m\dit.safetensors", "C:\m\vae.safetensors", False)
        Assert.Contains("restore(""C:/a b/in1.png"", ""C:/a b/out1.png""", t)
        Assert.Contains("output_path = saved1", t)
        Assert.DoesNotContain(vbCr, t)
    End Sub

    <Fact>
    Public Sub Progress_is_read_from_the_engine()
        Assert.Equal(0.5, SdEngine.ReadProgress("  |====>   | 2/4 - 1.20s/it"), 3)
        Assert.Equal(-1.0, SdEngine.ReadProgress("loading model"))
    End Sub

    <Fact>
    Public Sub Versions_and_checksums()
        Assert.True(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("1.0.10"), New Version(1, 0, 9, 0)))
        Assert.False(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("1.0.0"), New Version(1, 0, 0, 0)))
        Assert.Equal(New String("a"c, 64), UpdateLogic.HashFromSums(New String("A"c, 64) & "  ZoomClear-win-x64.zip" & vbCrLf, "ZoomClear-win-x64.zip"))
    End Sub
End Class

Public Class MixingTests
    <Fact>
    Public Sub A_moved_picture_is_found_and_moved_back()
        Dim a = ImageFiles.Load(Make.Photo("cat.jpg")).Resize(640, 426)
        Dim moved = Mixing.MoveBack(a, New Mixing.Place With {.Dx = 0.012, .Dy = -0.008, .Zoom = 1.02})
        Dim p = Mixing.Locate(moved, a)
        Assert.InRange(p.Likeness, 0.97, 1.0001)
        Assert.InRange(p.Dx, 0.006, 0.018) : Assert.InRange(p.Dy, -0.014, -0.002) : Assert.InRange(p.Zoom, 1.012, 1.028)
    End Sub

    <Fact>
    Public Sub Another_picture_is_refused()
        Dim a = ImageFiles.Load(Make.Photo("cat.jpg")).Resize(512, 512), b = ImageFiles.Load(Make.Photo("coffee.jpg")).Resize(512, 512)
        Assert.False(Cleaner.SameThing(Mixing.Locate(a, b).Likeness, Mixing.ColorDistance(a, b)))
        Assert.True(Cleaner.SameThing(Mixing.Locate(a, a).Likeness, Mixing.ColorDistance(a, a)))
    End Sub

    <Fact>
    Public Sub Invented_letters_are_taken_back()
        ' a real case: the model wrote letters on the fur of the cat
        Dim a = ImageFiles.Load(Make.Photo("mid.png")), b = ImageFiles.Load(Make.Photo("invented.png"))
        Dim moved = Mixing.MatchColors(a, Mixing.MoveBack(b, Mixing.Locate(a, b), a)), share = 0.0
        Dim r = Mixing.Guard(a, moved, share)
        If Environment.GetEnvironmentVariable("SHOW") IsNot Nothing Then ImageFiles.Save(moved, "/tmp/moved.png") : ImageFiles.Save(r, "/tmp/guard.png")
        Assert.InRange(share, 0.01, 0.6)
        Dim before = moved.Crop(115, 75, 80, 110), after = r.Crop(115, 75, 80, 110), photo = a.Crop(115, 75, 80, 110)
        Assert.True(Dark(photo) < 5 AndAlso Dark(before) > 150, $"{Dark(photo)} {Dark(before)}")
        Assert.True(Dark(after) < Dark(before) * 0.1, Dark(after).ToString())
        Mixing.Guard(a, a, share)
        Assert.Equal(0.0, share)
    End Sub

    <Fact>
    Public Sub Real_detail_is_kept()
        ' the same model with enough surroundings: only fur, nothing invented
        Dim a = ImageFiles.Load(Make.Photo("eyes-384.png")), b = ImageFiles.Load(Make.Photo("redrawn.png")), share = 0.0
        Dim place = Mixing.Locate(a, b)
        Assert.True(Cleaner.SameThing(place.Likeness, Mixing.ColorDistance(a, b)), $"{place.Likeness}")
        Dim moved = Mixing.MatchColors(a, Mixing.MoveBack(b, place, a)), r = Mixing.Guard(a, moved, share)
        If Environment.GetEnvironmentVariable("SHOW") IsNot Nothing Then ImageFiles.Save(moved, "/tmp/moved2.png") : ImageFiles.Save(r, "/tmp/guard2.png")
        Assert.True(share < 0.04, $"share {share:0.000} likeness {place.Likeness:0.000} {place.Dx * 384:0.0} {place.Dy * 384:0.0} {place.Zoom:0.000}")
    End Sub

    Private Shared Function Dark(p As Pic) As Integer
        Return Enumerable.Range(0, p.W * p.H).Count(Function(i) Pic.Luma(p.D(i * 3), p.D(i * 3 + 1), p.D(i * 3 + 2)) < 85)
    End Function

    <Fact>
    Public Sub Colours_are_matched()
        Dim a = Make.Gradient(200, 150), b = a.Clone()
        For i = 0 To b.D.Length - 1 Step 3 : b.D(i) = CByte(Math.Min(255, b.D(i) + 20)) : Next
        Assert.InRange(Mixing.ColorDistance(a, Mixing.MatchColors(a, b)), 0, 1.5)
    End Sub

    <Fact>
    Public Sub Something_that_moved_leaves_no_coloured_fog()
        ' a dark branch in a bright sky that lies a little further to the right in the redrawn picture
        Dim make_ = Function(from As Integer) As Pic
                        Dim p As New Pic(600, 480)
                        Array.Fill(p.D, CByte(210))
                        For y = 0 To 479 : For x = from To from + 59 : For c = 0 To 2 : p.D((y * 600 + x) * 3 + c) = 40 : Next : Next : Next
                        Return p
                    End Function
        Dim r = Mixing.MatchColors(make_(270), make_(284))
        For Each x In {200, 262, 350, 420} : Assert.InRange(CInt(r.D((240 * 600 + x) * 3)), 200, 220) : Next
    End Sub

    <Fact>
    Public Sub Large_spots_are_looked_at_from_closer()
        Assert.Equal(0.5, Cleaner.Surroundings(New Spot(0, 0, 60, 60)))
        Assert.InRange(Cleaner.Surroundings(New Spot(0, 0, 438, 355)), 0.1, 0.2)
    End Sub

    <Fact>
    Public Sub Free_memory_is_written_shortly()
        Lang.Greek = False
        Assert.Equal("Free VRAM 14.2 / 16 GB  ·  RAM 40.0 / 64 GB", MemoryInfo.Summary(CLng(14.2 * 1073741824), CLng(15.6 * 1073741824), 40L << 30, 64L << 30).Replace(",", "."))
        Assert.Equal("Free RAM 40.0 / 64 GB", MemoryInfo.Summary(-1, 0, 40L << 30, 64L << 30).Replace(",", "."))
        Assert.Equal("", MemoryInfo.Summary(-1, 0, 0, 0))
        Assert.Equal("luid_0x00000000_0x0000D3F2", MemoryInfo.LuidName(0, &HD3F2UI))
    End Sub

    <Fact>
    Public Sub Putting_back_changes_only_the_spot()
        Dim a = Make.Gradient(60, 40), white As New Pic(40, 40)
        Array.Fill(white.D, CByte(255))
        Dim r = Mixing.PutBack(a, New Spot(20, 10, 20, 20), white, 2)
        Assert.Equal((120, 80), (r.W, r.H))
        Assert.Equal(CByte(255), r.D((40 * 120 + 60) * 3))
        Assert.Equal(a.Resize(120, 80).D.Take(120 * 3 * 19), r.D.Take(120 * 3 * 19))
    End Sub
End Class

Public Class FileTests
    <Theory>
    <InlineData(MagickFormat.Jpeg, "a.jpg")> <InlineData(MagickFormat.Png, "a.png")> <InlineData(MagickFormat.WebP, "a.webp")> <InlineData(MagickFormat.Avif, "a.avif")>
    <InlineData(MagickFormat.Jxl, "a.jxl")> <InlineData(MagickFormat.Tiff, "a.tif")> <InlineData(MagickFormat.Bmp, "a.bmp")> <InlineData(MagickFormat.Gif, "a.gif")>
    <InlineData(MagickFormat.Psd, "a.psd")> <InlineData(MagickFormat.Tga, "a.tga")> <InlineData(MagickFormat.Jp2, "a.jp2")> <InlineData(MagickFormat.Exr, "a.exr")>
    <InlineData(MagickFormat.Dds, "a.dds")> <InlineData(MagickFormat.Ppm, "a.ppm")> <InlineData(MagickFormat.Qoi, "a.qoi")> <InlineData(MagickFormat.Hdr, "a.hdr")>
    Public Sub Opens_every_common_kind(f As MagickFormat, name As String)
        Dim data As Byte()
        Using m As New MagickImage(Make.Photo("cat.jpg")) : data = m.ToByteArray(f) : End Using
        Dim p = ImageFiles.Load(data, name)
        Assert.Equal((451, 300), (p.W, p.H))
        Assert.InRange(Mixing.ColorDistance(p, ImageFiles.Load(Make.Photo("cat.jpg"))), 0, 6)
        Assert.True(ImageFiles.IsPicture(name.ToUpperInvariant()))
    End Sub

    <Fact>
    Public Sub Opens_heic_svg_and_raw_kinds()
        For Each f In {MagickFormat.Heic, MagickFormat.Dng, MagickFormat.Cr2, MagickFormat.Cr3, MagickFormat.Nef, MagickFormat.Arw, MagickFormat.Orf, MagickFormat.Rw2, MagickFormat.Raf}
            Assert.True(MagickNET.SupportedFormats.Any(Function(x) x.Format = f AndAlso x.SupportsReading), f.ToString())
        Next
        Dim p = ImageFiles.Load(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><rect width='40' height='20' fill='#f00'/></svg>"), "a.svg")
        Assert.True(p.W >= 40)
        Assert.Equal((CByte(0), CByte(255)), (p.D(0), p.D(2)))
    End Sub

    <Fact>
    Public Sub Turns_photos_the_right_way_up_and_fills_holes_with_white()
        Using m As New MagickImage(MagickColors.Transparent, 30, 20)
            Assert.Equal(CByte(255), ImageFiles.Load(m.ToByteArray(MagickFormat.Png), "a.png").D(0))
        End Using
        Using m As New MagickImage(MagickColors.Red, 30, 20)
            Dim e As New ExifProfile
            e.SetValue(ExifTag.Orientation, CUShort(6))
            m.SetProfile(e)
            m.Orientation = Orientation.RightTop
            Dim p = ImageFiles.Load(m.ToByteArray(MagickFormat.Jpeg), "a.jpg")
            Assert.Equal((20, 30), (p.W, p.H))
        End Using
    End Sub

    <Theory>
    <InlineData("push graphic-context", "a.mvg")> <InlineData("hello", "a.txt")> <InlineData("not a picture at all", "a.jpg")> <InlineData("", "a.png")>
    Public Sub Refuses_what_is_not_a_picture(text As String, name As String)
        Assert.ThrowsAny(Of Exception)(Sub() ImageFiles.Load(Encoding.UTF8.GetBytes(text), name))
    End Sub

    <Theory>
    <InlineData("png")> <InlineData("jpg")> <InlineData("webp")> <InlineData("tif")>
    Public Sub Saves_and_opens_again(kind As String)
        Dim p = ImageFiles.Load(Make.Photo("cat.jpg"))
        Dim q = ImageFiles.Load(ImageFiles.Encode(p, kind), "a." & kind)
        Assert.Equal((p.W, p.H), (q.W, q.H))
        If kind = "png" OrElse kind = "tif" Then Assert.Equal(p.D, q.D)
    End Sub
End Class
