using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace PiPulse.Desktop;

internal static class DesktopPreferences
{
    private const string RegistryPath = @"HKEY_CURRENT_USER\Software\PiPulse";

    private const string AlwaysOnTop = "AlwaysOnTop";

    public static bool LoadAlwaysOnTop()
    {
        try
        {
            // Only an explicit DWORD 0 disables it; the default is enabled.
            return Registry.GetValue(RegistryPath, AlwaysOnTop, null) is not 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning("Could not read the Pi Pulse Always on top preference.");
            return true;
        }
    }

    public static void SaveAlwaysOnTop(bool enabled)
    {
        try
        {
            Registry.SetValue(RegistryPath, AlwaysOnTop, enabled ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning("Could not save the Pi Pulse Always on top preference.");
        }
    }
}
