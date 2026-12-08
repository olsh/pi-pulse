using System;
using System.Threading;
using System.Threading.Tasks;
using PiPulse.Core;

namespace PiPulse.Desktop;

internal sealed class KeypadLights : IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    private Task? _worker;

    private volatile bool _enabled;

    private volatile KeypadLedMode _mode = KeypadLedMode.Rainbow;

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled) _worker ??= Task.Run(RunAsync);
    }

    public void SetRows(SessionRow[] rows) => _mode = KeypadLedPolicy.ForRows(rows);

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _worker?.GetAwaiter()
                .GetResult();
        }
        finally
        {
            _stop.Dispose();
        }
    }

    private async Task RunAsync()
    {
        KeypadHid? device = null;
        KeypadLedMode? applied = null;
        long nextProbe = 0;
        var stop = _stop.Token;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(stop)
                       .ConfigureAwait(false))
            {
                if (!_enabled)
                {
                    await ReleaseAsync(device, applied)
                        .ConfigureAwait(false);
                    device = null;
                    applied = null;
                    nextProbe = 0;
                    continue;
                }

                var now = Environment.TickCount64;
                if (now >= nextProbe)
                {
                    nextProbe = now + 1_000;
                    var path = KeypadHid.FindSingleDevice();
                    if (device != null && (!string.Equals(path, device.Path, StringComparison.OrdinalIgnoreCase) ||
                                           !device.IsConnected()))
                    {
                        device.Dispose();
                        device = null;
                        applied = null;
                    }

                    if (device == null && path != null) device = KeypadHid.TryOpen(path);
                }

                var mode = _mode;
                if (device == null || mode == applied || !_enabled) continue;

                if (await device.TrySetModeAsync(mode, stop)
                        .ConfigureAwait(false)) applied = mode;
                else if (!stop.IsCancellationRequested)
                {
                    device.Dispose();
                    device = null;
                    applied = null;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        finally
        {
            await ReleaseAsync(device, applied)
                .ConfigureAwait(false);
        }
    }

    private static async Task ReleaseAsync(KeypadHid? device, KeypadLedMode? applied)
    {
        if (device == null) return;
        using (device)
        {
            if (applied is KeypadLedMode.Purple or KeypadLedMode.Rainbow)
                await device.TrySetModeAsync(KeypadLedMode.Dark)
                    .ConfigureAwait(false);
        }
    }
}
