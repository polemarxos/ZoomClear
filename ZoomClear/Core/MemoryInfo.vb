Imports System.Runtime.InteropServices

''' <summary>Free graphics memory and RAM right now. Uses the counters of Windows, which work for NVIDIA, AMD and Intel.</summary>
Public Module MemoryInfo
    <StructLayout(LayoutKind.Sequential)>
    Private Structure MemoryStatus
        Public Length As UInteger, Load As UInteger
        Public TotalPhys As ULong, FreePhys As ULong, TotalPage As ULong, FreePage As ULong, TotalVirtual As ULong, FreeVirtual As ULong, FreeExtended As ULong
    End Structure

    <DllImport("kernel32.dll")> Private Function GlobalMemoryStatusEx(ByRef m As MemoryStatus) As Boolean
    End Function
    <DllImport("pdh.dll", CharSet:=CharSet.Unicode)> Private Function PdhOpenQuery(source As String, user As IntPtr, ByRef query As IntPtr) As Integer
    End Function
    <DllImport("pdh.dll", CharSet:=CharSet.Unicode)> Private Function PdhAddEnglishCounter(query As IntPtr, path As String, user As IntPtr, ByRef counter As IntPtr) As Integer
    End Function
    <DllImport("pdh.dll")> Private Function PdhCollectQueryData(query As IntPtr) As Integer
    End Function
    <DllImport("pdh.dll", CharSet:=CharSet.Unicode)> Private Function PdhGetFormattedCounterArray(counter As IntPtr, format As UInteger, ByRef size As UInteger, ByRef count As UInteger, buffer As IntPtr) As Integer
    End Function

    Private ReadOnly _gate As New Object
    Private _query As IntPtr, _counter As IntPtr, _failed As Boolean

    ''' <summary>Bytes; Total is 0 when it can't be read.</summary>
    Public Function Ram() As (Free As Long, Total As Long)
        If Not OperatingSystem.IsWindows() Then Return (0, 0)
        Dim m As New MemoryStatus With {.Length = CUInt(Marshal.SizeOf(Of MemoryStatus)())}
        Return If(GlobalMemoryStatusEx(m), (CLng(m.FreePhys), CLng(m.TotalPhys)), (0L, 0L))
    End Function

    ''' <summary>Free memory of one card in bytes; -1 when Windows doesn't say.</summary>
    Public Function VramFree(gpu As GpuInfo) As Long
        If gpu Is Nothing OrElse gpu.VramBytes <= 0 Then Return -1
        Dim used = VramUsed(gpu.Luid)
        Return If(used < 0, -1, Math.Max(0, gpu.VramBytes - used))
    End Function

    Private Function VramUsed(luid As String) As Long
        If Not OperatingSystem.IsWindows() Then Return -1
        SyncLock _gate
            If _failed Then Return -1
            Dim buffer As IntPtr
            Try
                If _query = IntPtr.Zero AndAlso (PdhOpenQuery(Nothing, IntPtr.Zero, _query) <> 0 OrElse PdhAddEnglishCounter(_query, "\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, _counter) <> 0) Then
                    _failed = True
                    Return -1
                End If
                If PdhCollectQueryData(_query) <> 0 Then Return -1
                Const Large As UInteger = &H400
                Dim size, count As UInteger
                PdhGetFormattedCounterArray(_counter, Large, size, count, IntPtr.Zero)
                If size = 0 Then Return -1
                buffer = Marshal.AllocHGlobal(CInt(size))
                If PdhGetFormattedCounterArray(_counter, Large, size, count, buffer) <> 0 Then Return -1
                ' every entry: pointer to the name, status (4) + nothing (4), value (8)
                Dim entry = IntPtr.Size + 16, sum = 0L, found = False
                For i = 0 To CInt(count) - 1
                    Dim name = If(Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * entry)), "")
                    If Not name.StartsWith(luid, StringComparison.OrdinalIgnoreCase) Then Continue For
                    sum += Marshal.ReadInt64(buffer, i * entry + IntPtr.Size + 8)
                    found = True
                Next
                Return If(found, sum, -1)
            Catch ex As Exception When TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
                _failed = True
                Return -1
            Finally
                If buffer <> IntPtr.Zero Then Marshal.FreeHGlobal(buffer)
            End Try
        End SyncLock
    End Function

    ''' <summary>The name of a card in the counters of Windows: "luid_0x00000000_0x0000D3F2".</summary>
    Public Function LuidName(high As Integer, low As UInteger) As String
        Return $"luid_0x{high:X8}_0x{low:X8}"
    End Function

    Public Function Summary(vramFree As Long, vramTotal As Long, ramFree As Long, ramTotal As Long) As String
        Dim gb = Function(b As Long) (b / 1073741824.0).ToString("0.0")
        Dim l As New List(Of String)
        If vramFree >= 0 AndAlso vramTotal > 0 Then l.Add($"VRAM {gb(vramFree)} / {vramTotal / 1073741824.0:0} GB")
        If ramTotal > 0 Then l.Add($"RAM {gb(ramFree)} / {ramTotal / 1073741824.0:0} GB")
        If l.Count = 0 Then Return ""
        Return Lang.T("Ελεύθερη ", "Free ") & String.Join("  ·  ", l)
    End Function
End Module
