Imports System.IO
Imports System.Text.Json
Imports System.Text.RegularExpressions

''' <summary>A LoRA of LocalMind or PastTint that can be used together with the model that draws.</summary>
Public Class ExtraLora
    Public Property File As String
    Public Property Title As String
    ''' <summary>The Id of the DrawModel it was made for.</summary>
    Public Property Model As String
End Class

''' <summary>
''' Finds the LoRAs that LocalMind and PastTint have and reads from the files themselves which model they fit. LoRAs that only make a
''' model faster are left out, because ZoomClear always uses the right one, and so are LoRAs for adult pictures: ZoomClear redraws
''' photos of real people.
''' </summary>
Public Module Loras
    Private ReadOnly _gate As New Object
    Private ReadOnly _known As New Dictionary(Of (String, Long), ExtraLora)

    Private ReadOnly Speed As New Regex("lightning|turbo|lcm|\bhyper\b|distill|\d+[-_ ]?steps?\b|^(speed|builtin)-", RegexOptions.IgnoreCase)
    Private ReadOnly Adult As New Regex("snofs|nsfw|nud(e|es|ity|ify|ism)(?![a-z])|naked|topless|undress|uncensor|porn|hentai|erotic|xxx|(?<![a-z])(sex|sexual|sexy|penis|vagina|vulva|pussy|cock|dick|genitals?|nipples?|blowjob|cumshot|orgasm|fuck\w*|milf|boobs?|tits)(?![a-z])", RegexOptions.IgnoreCase)
    ''' <summary>Size in bytes of adult LoRAs that can have any name: Qwen_Snofs_1_3.</summary>
    Private ReadOnly AdultSizes As Long() = {613841472}

    ''' <summary>The LoRAs that fit a model, by name.</summary>
    Public Function ForModel(id As String) As List(Of ExtraLora)
        Return All().Where(Function(l) l.Model = id).ToList()
    End Function

    ''' <summary>The chosen one; Nothing when none is chosen, the file is gone, or it is for another model.</summary>
    Public Function Find(path_ As String, id As String) As ExtraLora
        If String.IsNullOrEmpty(path_) Then Return Nothing
        Return ForModel(id).FirstOrDefault(Function(l) l.File.Equals(path_, StringComparison.OrdinalIgnoreCase))
    End Function

    Public Function All() As List(Of ExtraLora)
        Dim l As New List(Of ExtraLora)
        For Each root In LocalMindModels.Roots()
            Try
                For Each f In New DirectoryInfo(root).EnumerateFiles("*.safetensors", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True, .AttributesToSkip = 0})
                    ' models are larger, and LocalMind keeps files that the engine can't read in "_original"
                    If f.Length > 3L << 30 OrElse f.Directory.Name = "_original" Then Continue For
                    Dim x = Read(f)
                    If x IsNot Nothing Then l.Add(x)
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write("Could not look for LoRAs in " & root & ": " & ex.Message)
            End Try
        Next
        Return l.GroupBy(Function(x) x.Title & x.Model, StringComparer.OrdinalIgnoreCase).Select(Function(g) g.First()).OrderBy(Function(x) x.Title, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    Private Function Read(f As FileInfo) As ExtraLora
        SyncLock _gate
            Dim key = (f.FullName, f.Length), known As ExtraLora = Nothing
            If _known.TryGetValue(key, known) Then Return known
            Dim name = Path.GetFileNameWithoutExtension(f.Name), found As ExtraLora = Nothing
            If Not AdultSizes.Contains(f.Length) AndAlso Not Speed.IsMatch(name) AndAlso Not Adult.IsMatch(name) Then
                Try
                    Dim model = ModelOf(f.FullName)
                    If model <> "" Then found = New ExtraLora With {.File = f.FullName, .Title = name, .Model = model}
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
                    ' unreadable: not offered
                End Try
            End If
            _known(key) = found
            Return found
        End SyncLock
    End Function

    Private ReadOnly Down As New Regex("(^|[._])transformer_blocks[._]\d+[._].*to_[qk][._]lora([._]down|_A)\.(default\.)?weight$")
    Private ReadOnly Known_ As New Regex("^(diffusion_model\.|transformer\.|transformer_blocks|lora_unet_|lora_transformer|lycoris_transformer)")

    ''' <summary>Which model a LoRA was made for, by the width of its layers: 3072 is Qwen-Image Edit 2511, 4096 is Qwen-Image 2.1. Empty for others, and for adult ones.</summary>
    Public Function ModelOf(file As String) As String
        Dim head As Byte()
        Using s As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Dim b(7) As Byte
            If s.Length < 16 Then Return ""
            s.ReadExactly(b)
            Dim n = BitConverter.ToInt64(b)
            If n <= 2 OrElse n > 50000000 OrElse n > s.Length - 8 Then Return ""
            ReDim head(CInt(n) - 1)
            s.ReadExactly(head)
        End Using
        Using doc = JsonDocument.Parse(head)
            Dim width = 0L
            For Each p In doc.RootElement.EnumerateObject()
                If p.Name = "__metadata__" Then
                    If Adult.IsMatch(p.Value.GetRawText()) Then Return ""
                    Continue For
                End If
                ' FLUX has layers of the same width, and these too
                If p.Name.Contains("single_transformer_blocks") Then Return ""
                If width = 0 AndAlso Known_.IsMatch(p.Name) AndAlso Down.IsMatch(p.Name) Then
                    Dim shape = p.Value.GetProperty("shape")
                    If shape.GetArrayLength() = 2 Then width = shape(1).GetInt64()
                End If
            Next
            Return If(width = 3072, "2511", If(width = 4096, "2.1", ""))
        End Using
    End Function
End Module
