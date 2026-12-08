using System;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal enum KeypadLedMode : byte
{
    Dark = 0,

    Purple = 1,

    Rainbow = 2
}

internal static class KeypadLedPolicy
{
    public static KeypadLedMode ForRows(ReadOnlySpan<SessionRow> rows)
    {
        var mode = KeypadLedMode.Rainbow;
        foreach (var row in rows)
        {
            if (row.Status == Status.Ask) return KeypadLedMode.Purple;
            if (row.Status == Status.Working) mode = KeypadLedMode.Dark;
        }

        return mode;
    }
}
