using System.ComponentModel;
using System.Linq;
using System.Windows;
using PiPulse.Core;

namespace PiPulse.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += HideToTray;
    }

    public void SetRows(SessionRow[] rows)
    {
        if ((Sessions.ItemsSource as SessionRow[] ?? []).SequenceEqual(rows)) return;
        Sessions.ItemsSource = rows;
        EmptyState.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var live = rows.Count(row => row.Status != Status.Disconnected);
        var asking = rows.Count(row => row.Status == Status.Ask);
        Summary.Text = rows.Length == 0 ? "No Pi sessions connected" : $"{live} online · {asking} waiting";
    }

    public void SetReceiverMode(ReceiverOptions options)
    {
        var mode = options.HttpsAddress != null ? "Guest HTTPS enabled"
            : options.HttpAddress != null ? "LAN HTTP enabled" : "This PC only";
        ReceiverMode.Text = $"Port {options.Port} · {mode} · Reply in the Pi terminal.";
    }

    public void AllowClose() => Closing -= HideToTray;

    private void HideToTray(object? sender, CancelEventArgs args)
    {
        args.Cancel = true;
        Hide();
    }
}
