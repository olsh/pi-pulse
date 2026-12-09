using System;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal enum TrayStatus
{
    Idle,

    Working,

    Attention
}

internal static class TrayStatusPolicy
{
    public static TrayStatus ForRows(ReadOnlySpan<SessionRow> rows)
    {
        var status = TrayStatus.Idle;
        foreach (var row in rows)
        {
            if (row.Status == Status.Ask) return TrayStatus.Attention;
            if (row.Status == Status.Working) status = TrayStatus.Working;
        }

        return status;
    }
}
