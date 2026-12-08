using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace PiPulse.Desktop;

internal sealed class KeypadHid(string path, FileStream stream) : IDisposable
{
    private const string InterfacePrefix = @"\\?\hid#vid_1189&pid_8890&mi_01#";

    private const int HidSuccess = 0x00110000;

    private const int OutputReport = 1;

    private const int ReportLength = 65;

    private const byte ReportId = 3;

    private const uint GenericWrite = 0x40000000;

    private const uint ShareReadWrite = 3;

    private const uint OpenExisting = 3;

    private const uint Overlapped = 0x40000000;

    private static readonly Guid HidInterface = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    public string Path { get; } = path;

    public static string? FindSingleDevice()
    {
        var guid = HidInterface;
        // Flag 0 lists present interfaces only. Retry on the next poll if the list grew.
        if (CM_Get_Device_Interface_List_SizeW(out var length, ref guid, null, 0) != 0 || length <= 1)
            return null;
        var buffer = new char[length];
        if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, length, 0) != 0) return null;

        string? match = null;
        foreach (var candidate in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!candidate.StartsWith(InterfacePrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (match != null) return null;
            match = candidate;
        }

        return match;
    }

    public static KeypadHid? TryOpen(string path)
    {
        var handle = CreateFileW(
            path,
            GenericWrite,
            ShareReadWrite,
            IntPtr.Zero,
            OpenExisting,
            Overlapped,
            IntPtr.Zero);
        try
        {
            if (!handle.IsInvalid && HasExpectedOutputReport(handle))
                return new KeypadHid(path, new FileStream(handle, FileAccess.Write, bufferSize: 1, isAsync: true));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The device may have been removed between enumeration and opening it.
        }

        handle.Dispose();
        return null;
    }

    // Checking the open handle detects removal even if a quick replug reuses the interface path.
    public bool IsConnected()
    {
        var attributes = new HidAttributes { Size = Marshal.SizeOf<HidAttributes>() };
        return HidD_GetAttributes(stream.SafeFileHandle, ref attributes);
    }

    public async Task<bool> TrySetModeAsync(KeypadLedMode mode, CancellationToken cancellationToken = default)
    {
        // Only issue the live mode report; never send the separate flash-save command.
        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[1] = 0xb0;
        report[2] = 0x18; // Layer 1, LED mode command.
        report[3] = (byte)mode;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
        try
        {
            await stream.WriteAsync(report, timeout.Token)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose() => stream.Dispose();

    private static bool HasExpectedOutputReport(SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle, out var data)) return false;
        try
        {
            return HidP_GetCaps(data, out var caps) == HidSuccess && caps.UsagePage == 0xff00 && caps.Usage == 1 &&
                   caps.OutputReportLength == ReportLength &&
                   HidP_InitializeReportForID(OutputReport, ReportId, data, new byte[ReportLength], ReportLength) ==
                   HidSuccess;
        }
        finally
        {
            HidD_FreePreparsedData(data);
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct HidCaps
    {
        [FieldOffset(0)] public ushort Usage;

        [FieldOffset(2)] public ushort UsagePage;

        [FieldOffset(6)] public ushort OutputReportLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidAttributes
    {
        public int Size;

        public ushort VendorId;

        public ushort ProductId;

        public ushort VersionNumber;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_List_SizeW(
        out uint length,
        ref Guid guid,
        string? deviceId,
        uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_ListW(
        ref Guid guid,
        string? deviceId,
        [Out] char[] buffer,
        uint length,
        uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(
        string path,
        uint access,
        uint share,
        IntPtr security,
        uint disposition,
        uint flags,
        IntPtr template);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HidAttributes attributes);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_InitializeReportForID(
        int reportType,
        byte reportId,
        IntPtr data,
        [Out] byte[] report,
        int length);
}
