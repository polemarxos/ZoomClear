Imports System.IO
Imports ImageMagick

''' <summary>Opens and saves pictures of (nearly) every kind.</summary>
Public Module ImageFiles
    Public ReadOnly Common As String() = {".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".webp", ".heic", ".heif", ".hif", ".avif", ".jxl", ".tif", ".tiff", ".bmp", ".dib", ".gif", ".ico", ".psd", ".psb", ".svg", ".tga",
        ".jp2", ".j2k", ".jpf", ".jpx", ".jng", ".mng", ".apng", ".exr", ".hdr", ".dds", ".qoi", ".pcx", ".ppm", ".pgm", ".pbm", ".pnm", ".pam", ".pfm", ".sgi", ".xcf", ".dpx", ".cin", ".fits", ".wbmp", ".xbm", ".xpm", ".cur", ".farbfeld", ".ff"}
    Public ReadOnly Raw As String() = {".dng", ".cr2", ".cr3", ".crw", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".orf", ".rw2", ".raf", ".pef", ".rwl", ".srw", ".x3f", ".erf", ".mef", ".mos", ".mrw", ".kdc", ".dcr", ".3fr", ".fff", ".iiq", ".raw"}
    Public Const MostPixels As Long = 150000000

    Public Function IsPicture(file As String) As Boolean
        Dim e = Path.GetExtension(If(file, "")).ToLowerInvariant()
        Return Common.Contains(e) OrElse Raw.Contains(e)
    End Function

    Public Function Load(file As String) As Pic
        Return Load(IO.File.ReadAllBytes(file), Path.GetFileName(file))
    End Function

    ''' <param name="name">The file name: some kinds can only be told by their ending.</param>
    Public Function Load(data As Byte(), name As String) As Pic
        If data Is Nothing OrElse data.Length = 0 Then Throw New InvalidDataException(Lang.T("Το αρχείο είναι άδειο.", "The file is empty."))
        Dim ext = Path.GetExtension(If(name, "")).ToLowerInvariant()
        Dim byName = Format(ext)
        Dim last As Exception = Nothing
        ' the content decides; the name only helps when the content does not say what it is
        For Each hint In If(Raw.Contains(ext), {byName, MagickFormat.Unknown}, {MagickFormat.Unknown, byName}).Distinct()
            Try
                Return Read(data, hint)
            Catch ex As MagickException
                last = ex
            End Try
        Next
        Throw New InvalidDataException(Lang.T("Δεν μπορώ να ανοίξω αυτό το αρχείο εικόνας: ", "This picture can't be opened: ") & name, last)
    End Function

    Private Function Format(ext As String) As MagickFormat
        Dim f As MagickFormat
        Select Case ext
            Case ".jpe", ".jfif" : Return MagickFormat.Jpeg
            Case ".hif" : Return MagickFormat.Heic
            Case ".j2k", ".jpf", ".jpx" : Return MagickFormat.Jp2
            Case ".psb" : Return MagickFormat.Psb
            Case ".raw", ".srf", ".sr2" : Return MagickFormat.Arw
            Case ".ff" : Return MagickFormat.Farbfeld
        End Select
        If ext.Length > 1 AndAlso [Enum].TryParse(If(Char.IsDigit(ext(1)), "ThreeFr", ext.Substring(1)), True, f) Then Return f
        If Raw.Contains(ext) Then Return MagickFormat.Dng
        Return MagickFormat.Unknown
    End Function

    ''' <summary>Kinds that are small programs or point to other files are never opened.</summary>
    Private Function Forbidden(f As MagickFormat) As Boolean
        Return {MagickFormat.Mvg, MagickFormat.Msl, MagickFormat.Txt, MagickFormat.Text, MagickFormat.Http, MagickFormat.Https, MagickFormat.Ftp, MagickFormat.File, MagickFormat.Ps, MagickFormat.Eps, MagickFormat.Pdf}.Contains(f)
    End Function

    Private Function Read(data As Byte(), hint As MagickFormat) As Pic
        If Forbidden(hint) Then Throw New InvalidDataException("Not a picture")
        Dim set_ As New MagickReadSettings With {.FrameIndex = 0, .FrameCount = 1, .BackgroundColor = MagickColors.White}
        If hint <> MagickFormat.Unknown Then set_.Format = hint
        If hint = MagickFormat.Svg Then set_.Density = New Density(192)
        Try
            Dim info = New MagickImageInfo(data, set_)
            If Forbidden(info.Format) Then Throw New InvalidDataException("Not a picture")
            If CLng(info.Width) * info.Height > MostPixels Then Throw New InvalidDataException(Lang.T("Η εικόνα είναι πολύ μεγάλη.", "The picture is too large."))
        Catch ex As MagickException
            ' some kinds have no quick look; reading them tells
        End Try
        Using img As New MagickImage(data, set_)
            If CLng(img.Width) * img.Height > MostPixels Then Throw New InvalidDataException(Lang.T("Η εικόνα είναι πολύ μεγάλη.", "The picture is too large."))
            img.AutoOrient()
            If img.GetColorProfile() IsNot Nothing Then
                Try
                    img.TransformColorSpace(ColorProfiles.SRGB)
                Catch ex As MagickException
                    Log.Write("The colour profile was not used: " & ex.Message)
                End Try
            End If
            If img.ColorSpace <> ColorSpace.sRGB Then img.ColorSpace = ColorSpace.sRGB
            If img.HasAlpha Then
                img.BackgroundColor = MagickColors.White
                img.Alpha(AlphaAction.Remove)
            End If
            Using px = img.GetPixelsUnsafe()
                Return New Pic(CInt(img.Width), CInt(img.Height), px.ToByteArray(PixelMapping.BGR))
            End Using
        End Using
    End Function

    Private Function ToImage(p As Pic) As MagickImage
        Dim img As New MagickImage
        img.ReadPixels(p.D, New PixelReadSettings(CUInt(p.W), CUInt(p.H), StorageType.Char, PixelMapping.BGR))
        img.ColorSpace = ColorSpace.sRGB
        Return img
    End Function

    ''' <summary>Encodes as png, jpg, webp or tif.</summary>
    Public Function Encode(p As Pic, kind As String, Optional quality As Integer = 95) As Byte()
        Using img = ToImage(p)
            Select Case kind
                Case "jpg" : img.Format = MagickFormat.Jpeg : img.Quality = CUInt(quality)
                Case "webp" : img.Format = MagickFormat.WebP : img.Quality = CUInt(quality)
                Case "tif" : img.Format = MagickFormat.Tiff : img.Settings.Compression = CompressionMethod.LZW
                Case Else : img.Format = MagickFormat.Png24 : img.Quality = 15
            End Select
            Return img.ToByteArray()
        End Using
    End Function

    Public Sub Save(p As Pic, file As String)
        Dim ext = Path.GetExtension(file).ToLowerInvariant()
        Dim data = Encode(p, If(ext = ".jpg" OrElse ext = ".jpeg", "jpg", If(ext = ".webp", "webp", If(ext = ".tif" OrElse ext = ".tiff", "tif", "png"))))
        ' never leaves half a file behind
        Dim tmp = file & ".tmp"
        IO.File.WriteAllBytes(tmp, data)
        IO.File.Move(tmp, file, True)
    End Sub
End Module
