using PiPulse.Core;
using PiPulse.Desktop;

namespace PiPulse.Tests;

public sealed class KeypadLedPolicyTests
{
    [Fact]
    public void AskWinsOverWorkingInEitherOrder()
    {
        Assert.Equal(KeypadLedMode.Purple, ModeFor(Status.Working, Status.Ask));
        Assert.Equal(KeypadLedMode.Purple, ModeFor(Status.Ask, Status.Working));
        Assert.Equal(KeypadLedMode.Purple, ModeFor(Status.Ask));
    }

    [Fact]
    public void WorkingWithoutAskIsDark()
    {
        Assert.Equal(KeypadLedMode.Dark, ModeFor(Status.Ready, Status.Working, Status.Disconnected));
    }

    [Fact]
    public void ReadyDisconnectedOrNoSessionsAreRainbow()
    {
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor(Status.Ready, Status.Disconnected));
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor(Status.Disconnected));
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor());
    }

    private static KeypadLedMode ModeFor(params Status[] statuses) => KeypadLedPolicy.ForRows(
        statuses.Select(status => new SessionRow(Guid.NewGuid(), "Test", "Local", status))
            .ToArray());
}
