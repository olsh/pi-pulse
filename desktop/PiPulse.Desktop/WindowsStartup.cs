using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace PiPulse.Desktop;

internal static class WindowsStartup
{
    public const string TrayArgument = "--tray";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "PiPulse";
    private const int MaxCommandLength = 260;

    public static bool? ReadRegistration()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) != null;
        }
        catch (Exception error) when (IsRegistryAccessError(error))
        {
            Trace.TraceWarning("Could not read the Pi Pulse Windows startup entry.");
            return null;
        }
    }

    public static bool TrySetEnabled(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                key?.DeleteValue(EntryName, throwOnMissingValue: false);
                return true;
            }

            // Don't register the .NET host if the app was started via `dotnet PiPulse.dll`.
            var path = Environment.ProcessPath;
            if (!string.Equals(Path.GetFileName(path), "PiPulse.exe", StringComparison.OrdinalIgnoreCase)) return false;
            var command = $"\"{path}\" {TrayArgument}";
            if (command.Length > MaxCommandLength) return false;

            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (run == null) return false;
            run.SetValue(EntryName, command, RegistryValueKind.String);
            return true;
        }
        catch (Exception error) when (IsRegistryAccessError(error))
        {
            Trace.TraceWarning("Could not update the Pi Pulse Windows startup entry.");
            return false;
        }
    }

    private static bool IsRegistryAccessError(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException;
}
