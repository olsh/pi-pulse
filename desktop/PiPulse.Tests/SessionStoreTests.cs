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
    public void ReadyTimeSurvivesHeartbeatsAndRenames()
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var ready = Ready(Guid.NewGuid());
        store.Accept(ready);
        Assert.Equal(0L, Assert.Single(store.Read().Rows).ReadySince);

        clock.Advance(TimeSpan.FromSeconds(20));
        store.Accept(ready with { Sequence = 2, Title = "Renamed" });
        clock.Advance(TimeSpan.FromSeconds(20));
        var row = Assert.Single(store.Read().Rows);
        Assert.Equal("Renamed", row.Title);
        Assert.Equal(TimeSpan.FromSeconds(40), clock.GetElapsedTime(row.ReadySince!.Value));
    }

    [Theory]
    [InlineData("working", null)]
    [InlineData("ask", 1L)]
    public void LeavingReadyClearsTheTimerEvenIfNoReadSeesTheTransition(string state, long? askId)
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var ready = Ready(Guid.NewGuid());
        var busy = ready with { Sequence = 2, State = state, AskId = askId };
        store.Accept(ready);
        clock.Advance(TimeSpan.FromSeconds(10));
        store.Accept(busy);
        clock.Advance(TimeSpan.FromSeconds(5));
        store.Accept(ready with { Sequence = 3 });
        Assert.Equal(clock.GetTimestamp(), Assert.Single(store.Read().Rows).ReadySince);

        // An old delivery must not alter the active timer; a new one clears it.
        store.Accept(busy);
        Assert.Equal(clock.GetTimestamp(), Assert.Single(store.Read().Rows).ReadySince);
        store.Accept(busy with { Sequence = 4 });
        Assert.Null(Assert.Single(store.Read().Rows).ReadySince);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadyTimeRestartsAfterDisconnectWhetherOrNotThePanelSawIt(bool readWhileDisconnected)
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var ready = Ready(Guid.NewGuid());
        store.Accept(ready);
        clock.Advance(SessionStore.DisconnectAfter);
        store.Accept(ready); // A duplicate cannot restart the timer or refresh liveness.
        if (readWhileDisconnected)
        {
            var row = Assert.Single(store.Read().Rows);
            Assert.Equal(Status.Disconnected, row.Status);
            Assert.Null(row.ReadySince);
        }

        store.Accept(ready with { Sequence = 2 });
        Assert.Equal(clock.GetTimestamp(), Assert.Single(store.Read().Rows).ReadySince);
    }

    [Fact]
    public void SeparatesMatchingTitlesByInstanceAndSortsAskFirst()
    {
        var store = new SessionStore();
        var a = Ready(Guid.NewGuid());
        var b = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true };
        store.Accept(a);
        store.Accept(b);
        var (rows, notifications, hasNewAsk) = store.Read();
        Assert.True(hasNewAsk);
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
        var (rows, notifications, hasNewAsk) = store.Read();
        Assert.False(hasNewAsk);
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
        var (rows, notifications, hasNewAsk) = store.Read();
        Assert.False(hasNewAsk);
        Assert.Equal("Updated", Assert.Single(rows).Title);
        Assert.Equal(Status.Working, Assert.Single(rows).Status);
        Assert.Empty(notifications);
    }

    [Fact]
    public void KeepsSimultaneousAlertsPendingUntilTheTrayCanPresentThem()
    {
        var clock = new Clock();
        var store = new SessionStore(clock);
        var a = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true };
        var b = a with { InstanceId = Guid.NewGuid() };
        var c = a with { InstanceId = Guid.NewGuid() };
        store.Accept(a);
        store.Accept(b);
        store.Accept(c);
        var paused = store.Read(notificationLimit: 0);
        Assert.Equal(3, paused.Rows.Length);
        Assert.Empty(paused.Notifications);
        var first = Assert.Single(store.Read(notificationLimit: 1).Notifications);
        var second = Assert.Single(store.Read(notificationLimit: 1).Notifications);
        Assert.NotEqual(first.InstanceId, second.InstanceId);
        clock.Advance(SessionStore.DisconnectAfter);
        Assert.Empty(store.Read(notificationLimit: 0).Notifications);
        foreach (var ask in new[] { a, b, c })
            store.Accept(ask with { Sequence = 2, Announce = false });
        Assert.Empty(store.Read(notificationLimit: 1).Notifications);
    }

    [Fact]
    public void SurfacesNewAsksImmediatelyWithoutConsumingOrReplayingTrayAlerts()
    {
        var store = new SessionStore();
        var first = Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Announce = true };
        var second = first with { InstanceId = Guid.NewGuid() };
        store.Accept(first);
        Assert.True(store.Read(notificationLimit: 0).HasNewAsk);
        store.Accept(first with { Sequence = 2 });
        Assert.False(store.Read(notificationLimit: 0).HasNewAsk);

        store.Accept(second);
        store.Accept(second with { Sequence = 2, Announce = false });
        var paused = store.Read(notificationLimit: 0);
        Assert.True(paused.HasNewAsk);
        Assert.Empty(paused.Notifications);

        var resumed = store.Read();
        Assert.False(resumed.HasNewAsk);
        Assert.Equal(2, resumed.Notifications.Length);

        store.Accept(first with { Sequence = 3, AskId = 2 });
        Assert.True(store.Read(notificationLimit: 0).HasNewAsk);
    }

    [Fact]
    public void FreshReceiverRendersAHeartbeatWithoutNotifying()
    {
        var fresh = new SessionStore();
        fresh.Accept(Ready(Guid.NewGuid()) with { State = "ask", AskId = 1, Sequence = 9 });
        var (rows, notifications, hasNewAsk) = fresh.Read();
        Assert.Equal(Status.Ask, Assert.Single(rows).Status);
        Assert.Empty(notifications);
        Assert.False(hasNewAsk);
    }
}
