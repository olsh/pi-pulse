using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;
using Microsoft.Win32;

namespace PiPulse.Desktop;

internal static class DesktopPreferences
{
    private const string RegistryPath = @"HKEY_CURRENT_USER\Software\PiPulse";

    private const string AlwaysOnTop = "AlwaysOnTop";

    private const string PanelBounds = "PanelBounds";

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

    public static Rect? LoadPanelBounds()
    {
        try
        {
            if (Registry.GetValue(RegistryPath, PanelBounds, null) is not string value) return null;
            var bounds = Rect.Parse(value);
            return IsValidBounds(bounds) ? bounds : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
                                          or FormatException or InvalidOperationException or ArgumentException)
        {
            Trace.TraceWarning("Could not read the Pi Pulse panel bounds.");
            return null;
        }
    }

    public static void SavePanelBounds(Rect bounds)
    {
        if (!IsValidBounds(bounds)) return;
        try
        {
            Registry.SetValue(
                RegistryPath,
                PanelBounds,
                bounds.ToString(CultureInfo.InvariantCulture),
                RegistryValueKind.String);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning("Could not save the Pi Pulse panel bounds.");
        }
    }

    private static bool IsValidBounds(Rect bounds) =>
        bounds.Width > 0 && bounds.Height > 0 &&
        double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) &&
        double.IsFinite(bounds.Right) && double.IsFinite(bounds.Bottom);
}
