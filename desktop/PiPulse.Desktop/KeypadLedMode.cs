using System;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal enum KeypadLedMode : byte
{
    Off = 0,

    Purple = 1,

    Rainbow = 2
}

internal static class KeypadLedPolicy
{
    public static KeypadLedMode ForRows(ReadOnlySpan<SessionRow> rows)
    {
        var mode = KeypadLedMode.Off;
        foreach (var row in rows)
        {
            if (row.Status == Status.Ask) return KeypadLedMode.Purple;
            if (row.Status == Status.Working) mode = KeypadLedMode.Rainbow;
        }

        return mode;
    }
}
