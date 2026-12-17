using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using PiPulse.Core;
using Forms = System.Windows.Forms;

namespace PiPulse.Desktop;

public partial class App
{
    private readonly SessionStore _store = new();

    private Receiver? _receiver;

    private MainWindow? _panel;

    private Forms.NotifyIcon? _tray;

    private Forms.ContextMenuStrip? _menu;

    private TrayStatusIcon? _trayStatusIcon;

    private DispatcherTimer? _timer;

    private PanelHotkey? _panelHotkey;

    private KeypadLights? _keypadLights;

    private long _nextNotificationAt;

    private bool _showPanelOnAsk;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var options = ReceiverOptions.FromEnvironment();
            _receiver = new Receiver(options, _store);
            await _receiver.StartAsync();
            StartDesktop(e.Args.Contains(WindowsStartup.TrayArgument, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception error)
        {
            // Never surface certificate paths, passwords, or listener settings from an exception.
            var detail = error is InvalidOperationException &&
                         error.Message.StartsWith("PI_PULSE_", StringComparison.Ordinal)
                ? error.Message
                : "Check for another Pi Pulse process or a port conflict. If enabling LAN access, check the private address and any HTTPS certificate.";
            MessageBox.Show(detail, "Pi Pulse couldn't start", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void StartDesktop(bool startInTray)
    {
        var panel = new MainWindow { Topmost = DesktopPreferences.LoadAlwaysOnTop() };
        _panel = panel;
        MainWindow = panel;
        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add("Show Pi Pulse", null, (_, _) => ShowPanel());
        var alwaysOnTop = new Forms.ToolStripMenuItem("Always on top") { CheckOnClick = true, Checked = panel.Topmost };
        alwaysOnTop.CheckedChanged += (_, _) =>
        {
            panel.Topmost = alwaysOnTop.Checked;
            DesktopPreferences.SaveAlwaysOnTop(panel.Topmost);
        };
        _menu.Items.Add(alwaysOnTop);
        var autoFit = new Forms.ToolStripMenuItem("Auto-fit panel")
        {
            CheckOnClick = true,
            Checked = DesktopPreferences.LoadAutoFitPanel(),
        };
        panel.SetAutoFit(autoFit.Checked);
        autoFit.CheckedChanged += (_, _) =>
        {
            panel.SetAutoFit(autoFit.Checked);
            DesktopPreferences.SaveAutoFitPanel(autoFit.Checked);
        };
        _menu.Items.Add(autoFit);
        var showOnAsk = new Forms.ToolStripMenuItem("Show panel when input is needed")
        {
            CheckOnClick = true,
            Checked = _showPanelOnAsk = DesktopPreferences.LoadShowPanelOnAsk(),
        };
        showOnAsk.CheckedChanged += (_, _) =>
        {
            _showPanelOnAsk = showOnAsk.Checked;
            DesktopPreferences.SaveShowPanelOnAsk(_showPanelOnAsk);
        };
        _menu.Items.Add(showOnAsk);
        _menu.Items.Add(CreateWindowsStartupItem());
        var hotkeyItem = new Forms.ToolStripMenuItem($"Toggle panel with {PanelHotkey.Shortcut}");
        _menu.Items.Add(hotkeyItem);
        var keypadLights = _keypadLights = new KeypadLights();
        var keypadItem = new Forms.ToolStripMenuItem("Keypad status lights")
        {
            CheckOnClick = true,
            Checked = DesktopPreferences.LoadKeypadLights(),
        };
        keypadItem.CheckedChanged += (_, _) =>
        {
            keypadLights.SetEnabled(keypadItem.Checked);
            DesktopPreferences.SaveKeypadLights(keypadItem.Checked);
        };
        _menu.Items.Add(keypadItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(
            "Exit",
            null,
            (_, _) =>
            {
                panel.AllowClose();
                Shutdown();
            });
        _tray = new Forms.NotifyIcon { ContextMenuStrip = _menu };
        _trayStatusIcon = new TrayStatusIcon(_tray);
        _tray.Visible = true;
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) ShowPanel();
        };

        _tray.BalloonTipClosed += (_, _) => _nextNotificationAt = 0;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Refresh();
        if (!startInTray) ShowPanel();
        Refresh();
        keypadLights.SetEnabled(keypadItem.Checked);
        _timer.Start();
        StartPanelHotkey(panel, hotkeyItem);
    }

    private static Forms.ToolStripMenuItem CreateWindowsStartupItem()
    {
        var registered = WindowsStartup.ReadRegistration();
        var item = new Forms.ToolStripMenuItem(registered.HasValue ? "Start with Windows" : "Start with Windows (unavailable)")
        {
            Checked = registered == true,
            Enabled = registered.HasValue,
        };
        item.Click += (_, _) =>
        {
            var enable = !item.Checked;
            if (WindowsStartup.TrySetEnabled(enable)) item.Checked = enable;
            else MessageBox.Show(
                "Pi Pulse couldn't update its Windows startup entry. Try running PiPulse.exe from a permanent folder.",
                "Pi Pulse startup setting unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        };
        return item;
    }

    private void StartPanelHotkey(MainWindow panel, Forms.ToolStripMenuItem item)
    {
        var label = item.Text;
        // A tray-only launch still needs a window handle to receive the global hotkey.
        if (HwndSource.FromHwnd(new WindowInteropHelper(panel).EnsureHandle()) is not { } source)
        {
            item.Enabled = false;
            return;
        }

        var hotkey = _panelHotkey = new PanelHotkey(source, TogglePanel);
        item.Checked = DesktopPreferences.LoadPanelHotkey();
        if (item.Checked && !hotkey.TryEnable()) item.Text = $"{label} (unavailable)";

        item.Click += (_, _) =>
        {
            var enable = !item.Checked;
            if (!enable) hotkey.Disable();
            else if (!hotkey.TryEnable())
            {
                item.Text = $"{label} (unavailable)";
                MessageBox.Show(
                    $"Windows couldn't register {PanelHotkey.Shortcut}. Another app may be using it.",
                    "Pi Pulse shortcut unavailable",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            item.Checked = enable;
            item.Text = label;
            DesktopPreferences.SavePanelHotkey(enable);
        };
    }

    private void TogglePanel()
    {
        if (_panel is { IsVisible: true, WindowState: not WindowState.Minimized } panel) panel.HidePanel();
        else ShowPanel();
    }

    private void ShowPanel()
    {
        if (_panel == null) return;
        _panel.Show();
        if (_panel.WindowState == WindowState.Minimized) _panel.WindowState = WindowState.Normal;
        _panel.Activate();
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        var (rows, notifications, hasNewAsk) = _store.Read(notificationLimit: now >= _nextNotificationAt ? 1 : 0);
        _panel!.SetRows(rows);
        _keypadLights?.SetRows(rows);
        _trayStatusIcon?.SetStatus(TrayStatusPolicy.ForRows(rows));
        if (_showPanelOnAsk && hasNewAsk) _panel.RevealWithoutActivation();
        if (notifications.FirstOrDefault() is { } row)
        {
            // Reusing the tray icon immediately can replace an earlier balloon.
            // The shell may suppress the popup and never send a closed event.
            _nextNotificationAt = now + 15_000;
            _tray!.ShowBalloonTip(
                10_000,
                "Pi Pulse · Input needed",
                $"{row.Title} ({row.Environment}) is waiting. Reply in its Pi terminal.",
                Forms.ToolTipIcon.Info);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _timer?.Stop();
        _panelHotkey?.Dispose();
        _keypadLights?.Dispose();
        if (_tray != null) _tray.Visible = false;
        _tray?.Dispose();
        _trayStatusIcon?.Dispose();
        _menu?.Dispose();
        if (_receiver != null)
        {
            try
            {
                Task.Run(async () => await _receiver.DisposeAsync())
                    .GetAwaiter()
                    .GetResult();
            }
            catch (OperationCanceledException)
            {
            }
        }

        base.OnExit(e);
    }
}
