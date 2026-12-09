using PiPulse.Core;
using PiPulse.Desktop;

namespace PiPulse.Tests;

public sealed class TrayStatusPolicyTests
{
    [Fact]
    public void AttentionWinsOverWorkingInEitherOrder()
    {
        Assert.Equal(TrayStatus.Attention, StatusFor(Status.Working, Status.Ask));
        Assert.Equal(TrayStatus.Attention, StatusFor(Status.Ask, Status.Working));
        Assert.Equal(TrayStatus.Attention, StatusFor(Status.Ask));
    }

    [Fact]
    public void WorkingWinsOverReadyAndDisconnected()
    {
        Assert.Equal(TrayStatus.Working, StatusFor(Status.Ready, Status.Working, Status.Disconnected));
    }

    [Fact]
    public void ReadyDisconnectedOrNoSessionsAreIdle()
    {
        Assert.Equal(TrayStatus.Idle, StatusFor(Status.Ready, Status.Disconnected));
        Assert.Equal(TrayStatus.Idle, StatusFor(Status.Disconnected));
        Assert.Equal(TrayStatus.Idle, StatusFor());
    }

    private static TrayStatus StatusFor(params Status[] statuses) => TrayStatusPolicy.ForRows(
        statuses.Select(status => new SessionRow(Guid.NewGuid(), "Test", "Local", status))
            .ToArray());
}
