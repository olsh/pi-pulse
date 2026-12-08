using PiPulse.Core;

namespace PiPulse.Tests;

public class SessionStoreTests
{
    private sealed class Clock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public void Advance(TimeSpan amount) => _now += amount.Ticks;
    }

    private static Snapshot Ready(Guid id) => new(id, 1, "Project", "Host", "ready", null, false);

    [Fact]
    public void SeparatesMatchingTitlesByInstanceAndSortsAskFirst()
    {
        var store = new SessionStore();
        var a = Ready(Guid.NewGuid());
        var b = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true };
        store.Accept(a);
        store.Accept(b);
        var (rows, notifications) = store.Read();
        Assert.Equal(new[] { b.InstanceId, a.InstanceId }, rows.Select(row => row.InstanceId));
        Assert.Equal(Status.Ask, Assert.Single(notifications).Status);
    }

    [Fact]
    public void NotifiesOnlyOncePerAskEvenAfterReconnectAndExpiry()
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var ask = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true };
        store.Accept(ask);
        Assert.Single(store.Read().Notifications);
        store.Accept(ask with { Sequence = 2 });
        Assert.Empty(store.Read().Notifications);

        clock.Advance(SessionStore.ExpireAfter);
        Assert.Empty(store.Read().Rows);
        store.Accept(ask); // An old retry can't resurrect an expired row.
        Assert.Empty(store.Read().Rows);
        store.Accept(ask with { Sequence = 3 });
        Assert.Equal(Status.Ask, Assert.Single(store.Read().Rows).Status);
        Assert.Empty(store.Read().Notifications);

        store.Accept(ask with { Sequence = 4, AskId = 2 });
        Assert.Single(store.Read().Notifications);
    }

    [Fact]
    public void StaleAskDoesNotNotifyAndOldSnapshotDoesNotRefreshLiveness()
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var ask = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true, Sequence = 2 };
        store.Accept(ask);
        clock.Advance(SessionStore.DisconnectAfter);
        store.Accept(ask with { Sequence = 1 });
        var (rows, notifications) = store.Read();
        Assert.Equal(Status.Disconnected, Assert.Single(rows).Status);
        Assert.Empty(notifications);
    }

    [Fact]
    public void NewerUpdateRenamesAndClearsAskBeforeNotificationIsDisplayed()
    {
        var store = new SessionStore();
        var ready = Ready(Guid.NewGuid());
        var ask = ready with { State = "ask", AskId = 1, Announce = true };
        store.Accept(ask);
        store.Accept(ready with { Title = "Updated", State = "working", Sequence = 2 });
        store.Accept(ask);
        var (rows, notifications) = store.Read();
        Assert.Equal("Updated", Assert.Single(rows).Title);
        Assert.Equal(Status.Working, Assert.Single(rows).Status);
        Assert.Empty(notifications);
    }

    [Fact]
    public void FreshReceiverRendersAHeartbeatWithoutNotifying()
    {
        var fresh = new SessionStore();
        fresh.Accept(Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Sequence = 9 });
        Assert.Equal(Status.Ask, Assert.Single(fresh.Read().Rows).Status);
        Assert.Empty(fresh.Read().Notifications);
    }
}
