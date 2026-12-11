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

    private const string AutoFitPanel = "AutoFitPanel";

    private const string ShowPanelOnAsk = "ShowPanelOnAsk";

    private const string PanelBounds = "PanelBounds";

    private const string PanelHotkey = "PanelHotkey";

    private const string KeypadLights = "KeypadLights";

    public static bool LoadAlwaysOnTop() => LoadFlag(AlwaysOnTop, defaultValue: true);

    public static void SaveAlwaysOnTop(bool enabled) => SaveFlag(AlwaysOnTop, enabled);

    public static bool LoadAutoFitPanel() => LoadFlag(AutoFitPanel, defaultValue: true);

    public static void SaveAutoFitPanel(bool enabled) => SaveFlag(AutoFitPanel, enabled);

    public static bool LoadShowPanelOnAsk() => LoadFlag(ShowPanelOnAsk, defaultValue: true);

    public static void SaveShowPanelOnAsk(bool enabled) => SaveFlag(ShowPanelOnAsk, enabled);

    public static bool LoadPanelHotkey() => LoadFlag(PanelHotkey, defaultValue: false);

    public static void SavePanelHotkey(bool enabled) => SaveFlag(PanelHotkey, enabled);

    public static bool LoadKeypadLights() => LoadFlag(KeypadLights, defaultValue: false);

    public static void SaveKeypadLights(bool enabled) => SaveFlag(KeypadLights, enabled);

    private static bool LoadFlag(string name, bool defaultValue)
    {
        try
        {
            return Registry.GetValue(RegistryPath, name, null) switch
            {
                0 => false,
                1 => true,
                _ => defaultValue,
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning($"Could not read the Pi Pulse {name} preference.");
            return defaultValue;
        }
    }

    private static void SaveFlag(string name, bool enabled)
    {
        try
        {
            Registry.SetValue(RegistryPath, name, enabled ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning($"Could not save the Pi Pulse {name} preference.");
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
