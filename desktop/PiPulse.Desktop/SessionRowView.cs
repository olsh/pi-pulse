using System;
using System.ComponentModel;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal sealed class SessionRowView(SessionRow row) : INotifyPropertyChanged
{
    public SessionRow Row { get; } = row;

    public string StatusLabel { get; private set; } = row.Status.ToString();

    public event PropertyChangedEventHandler? PropertyChanged;

    public void UpdateIdleLabel(long now)
    {
        if (Row.ReadySince is not { } since) return;
        // SessionStore and the panel both use the system monotonic clock.
        var elapsed = TimeProvider.System.GetElapsedTime(since, now);
        var duration = elapsed switch
        {
            { TotalDays: >= 1 } => $"{elapsed.Days}d",
            { TotalHours: >= 1 } => $"{elapsed.Hours}h",
            { TotalMinutes: >= 1 } => $"{elapsed.Minutes}m",
            _ => $"{elapsed.Seconds}s",
        };
        var label = $"Ready · {duration}";
        if (StatusLabel == label) return;
        StatusLabel = label;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusLabel)));
    }
}
