namespace PiPulse.Core;

public sealed record Snapshot(
    Guid InstanceId,
    long Sequence,
    string Title,
    string Environment,
    string State,
    long? AskId,
    bool Announce)
{
    public bool IsValid() =>
        InstanceId != Guid.Empty && Sequence > 0 && IsDisplayText(Title, 160) &&
        IsDisplayText(Environment, 48) &&
        (State == "ask" ? AskId is > 0 : (State is "ready" or "working") && AskId is null && !Announce);

    private static bool IsDisplayText(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
}

public enum Status
{
    Ask,

    Working,

    Ready,

    Disconnected
}

public sealed record SessionRow(
    Guid InstanceId,
    string Title,
    string Environment,
    Status Status,
    string? Directory = null,
    long? ReadySince = null)
{
    public string? DirectorySubtitle => string.Equals(Directory, Title, StringComparison.Ordinal) ? null : Directory;
}

public sealed class SessionStore(TimeProvider? time = null)
{
    public static readonly TimeSpan DisconnectAfter = TimeSpan.FromSeconds(25);

    public static readonly TimeSpan ExpireAfter = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(5);

    private const int Capacity = 1024;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private readonly object _gate = new();

    private readonly Dictionary<Guid, Entry> _entries = new();

    private sealed record Entry(
        Snapshot Snapshot, string? Directory, long Seen, long? ReadySince, long LastAnnouncement,
        bool PendingNotification, bool PendingAttention);

    // Returns false only when a previously unseen instance cannot be admitted.
    // Duplicate/old deliveries do not refresh liveness or replace newer state.
    public bool Accept(Snapshot snapshot, string? directory = null)
    {
        lock (_gate)
        {
            var now = _time.GetTimestamp();
            if (_entries.Count >= Capacity) Prune(now);
            _entries.TryGetValue(snapshot.InstanceId, out var previous);
            if (previous != null && snapshot.Sequence <= previous.Snapshot.Sequence) return true;
            if (previous == null && _entries.Count >= Capacity) return false;

            var last = previous?.LastAnnouncement ?? 0;
            var sameAsk = previous?.Snapshot.AskId == snapshot.AskId ? previous : null;
            var pendingNotification = sameAsk?.PendingNotification == true;
            var pendingAttention = sameAsk?.PendingAttention == true;
            if (snapshot is { Announce: true, AskId: { } askId } && askId > last)
            {
                pendingNotification = pendingAttention = true;
                last = askId;
            }

            // Heartbeats and renames keep the current Ready span. A gap long enough to disconnect starts a new span.
            long? readySince = snapshot.State != "ready" ? null
                : previous is { ReadySince: { } since } && _time.GetElapsedTime(previous.Seen, now) < DisconnectAfter
                    ? since : now;
            _entries[snapshot.InstanceId] = new(snapshot, directory, now, readySince, last,
                pendingNotification, pendingAttention);
            return true;
        }
    }

    public (SessionRow[] Rows, SessionRow[] Notifications, bool HasNewAsk) Read(int notificationLimit = int.MaxValue)
    {
        lock (_gate)
        {
            var now = _time.GetTimestamp();
            Prune(now);
            var rows = new List<SessionRow>();
            var notifications = new List<SessionRow>();
            var hasNewAsk = false;
            foreach (var (id, entry) in _entries)
            {
                var age = _time.GetElapsedTime(entry.Seen, now);
                var status = age >= DisconnectAfter
                    ? Status.Disconnected
                    : entry.Snapshot.State switch
                    {
                        "ask" => Status.Ask,
                        "working" => Status.Working,
                        _ => Status.Ready,
                    };
                var asking = status == Status.Ask;
                var notify = entry.PendingNotification && asking && notifications.Count < notificationLimit;
                // The panel consumes new Ask signals immediately, independent of the tray's balloon queue.
                hasNewAsk |= entry.PendingAttention && asking;
                if (entry.PendingAttention || (entry.PendingNotification && (!asking || notify)))
                    _entries[id] = entry with
                    {
                        PendingAttention = false,
                        PendingNotification = entry.PendingNotification && asking && !notify,
                    };

                if (age >= ExpireAfter) continue;
                var row = new SessionRow(id, entry.Snapshot.Title, entry.Snapshot.Environment, status, entry.Directory,
                    status == Status.Ready ? entry.ReadySince : null);
                rows.Add(row);
                if (notify) notifications.Add(row);
            }

            return (rows.OrderBy(row => row.Status)
                .ThenBy(row => row.Environment, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.InstanceId)
                .ToArray(), notifications.ToArray(), hasNewAsk);
        }
    }

    private void Prune(long now)
    {
        // Keep the sequence watermark briefly after removing the visible row.
        foreach (var id in _entries.Where(pair => _time.GetElapsedTime(pair.Value.Seen, now) >= ForgetAfter)
                     .Select(pair => pair.Key)
                     .ToArray())
            _entries.Remove(id);
    }
}
