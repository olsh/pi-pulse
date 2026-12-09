using System;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal enum KeypadLedMode : byte
{
    Off = 0,

    Rainbow = 2
}

internal static class KeypadLedPolicy
{
    public static KeypadLedMode ForRows(ReadOnlySpan<SessionRow> rows)
    {
        foreach (var row in rows)
        {
            if (row.Status == Status.Working) return KeypadLedMode.Rainbow;
        }

        return KeypadLedMode.Off;
    }
}
