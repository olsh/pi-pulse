using System.ComponentModel;
using System.Linq;
using System.Windows;
using PiPulse.Core;

namespace PiPulse.Desktop;

public partial class MainWindow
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
        SessionTable.Visibility = rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var live = rows.Count(row => row.Status != Status.Disconnected);
        var asking = rows.Count(row => row.Status == Status.Ask);
        Summary.Text = $"{live} online · {asking} waiting";
    }

    public void AllowClose() => Closing -= HideToTray;

    private void HidePanel(object sender, RoutedEventArgs args) => Hide();

    private void HideToTray(object? sender, CancelEventArgs args)
    {
        args.Cancel = true;
        Hide();
    }
}
