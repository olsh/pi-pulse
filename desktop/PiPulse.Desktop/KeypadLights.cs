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

    private volatile KeypadLedMode _mode = KeypadLedMode.Off;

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
        var connection = new Connection();
        var stop = _stop.Token;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(stop)
                       .ConfigureAwait(false))
            {
                if (!_enabled)
                {
                    await connection.ReleaseAsync()
                        .ConfigureAwait(false);
                    continue;
                }

                connection.ProbeIfDue();
                var mode = _mode;
                if (_enabled)
                    await connection.ApplyAsync(mode, stop)
                        .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        finally
        {
            await connection.ReleaseAsync()
                .ConfigureAwait(false);
        }
    }

    // All device state belongs to the polling worker.
    private sealed class Connection
    {
        private KeypadHid? _device;

        private KeypadLedMode? _applied;

        private long _nextProbe;

        public void ProbeIfDue()
        {
            var now = Environment.TickCount64;
            if (now < _nextProbe) return;

            _nextProbe = now + 1_000;
            var path = KeypadHid.FindSingleDevice();
            if (_device != null)
            {
                if (string.Equals(path, _device.Path, StringComparison.OrdinalIgnoreCase) && _device.IsConnected())
                    return;

                Disconnect();
            }

            if (path != null) _device = KeypadHid.TryOpen(path);
        }

        public async ValueTask ApplyAsync(KeypadLedMode mode, CancellationToken stop)
        {
            if (_device == null || mode == _applied) return;
            if (await _device.TrySetModeAsync(mode, stop)
                    .ConfigureAwait(false)) _applied = mode;
            else if (!stop.IsCancellationRequested) Disconnect();
        }

        public async ValueTask ReleaseAsync()
        {
            _nextProbe = 0;
            try
            {
                if (_device != null && _applied is KeypadLedMode.Purple or KeypadLedMode.Rainbow)
                    await _device.TrySetModeAsync(KeypadLedMode.Off)
                        .ConfigureAwait(false);
            }
            finally
            {
                Disconnect();
            }
        }

        private void Disconnect()
        {
            _device?.Dispose();
            _device = null;
            _applied = null;
        }
    }
}
