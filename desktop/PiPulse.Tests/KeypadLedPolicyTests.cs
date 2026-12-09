using PiPulse.Core;
using PiPulse.Desktop;

namespace PiPulse.Tests;

public sealed class KeypadLedPolicyTests
{
    [Fact]
    public void AnyWorkingSessionUsesRainbowEvenWhenAnotherSessionAsks()
    {
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor(Status.Working, Status.Ask));
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor(Status.Ask, Status.Working));
        Assert.Equal(KeypadLedMode.Rainbow, ModeFor(Status.Ready, Status.Working, Status.Disconnected));
    }

    [Fact]
    public void NoWorkingSessionTurnsLightsOff()
    {
        Assert.Equal(KeypadLedMode.Off, ModeFor(Status.Ask));
        Assert.Equal(KeypadLedMode.Off, ModeFor(Status.Ready, Status.Disconnected));
        Assert.Equal(KeypadLedMode.Off, ModeFor());
    }

    private static KeypadLedMode ModeFor(params Status[] statuses) => KeypadLedPolicy.ForRows(
        statuses.Select(status => new SessionRow(Guid.NewGuid(), "Test", "Local", status))
            .ToArray());
}
