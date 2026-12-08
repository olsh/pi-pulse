using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PiPulse.Core;
using Forms = System.Windows.Forms;

namespace PiPulse.Desktop;

public partial class MainWindow
{
    private readonly DispatcherTimer _saveBoundsTimer;

    private Rect _lastSavedBounds = Rect.Empty;

    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        _saveBoundsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveBoundsTimer.Tick += (_, _) => SaveBounds();
        LocationChanged += QueueBoundsSave;
        SizeChanged += QueueBoundsSave;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (DesktopPreferences.LoadPanelBounds() is not { } saved) return;

        // WPF uses device-independent units; WinForms supplies the screen working areas in pixels.
        var dpi = VisualTreeHelper.GetDpi(this);
        var workArea = SystemParameters.WorkArea;
        var largestOverlap = 0.0;
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var pixels = screen.WorkingArea;
            var area = new Rect(
                pixels.X / dpi.DpiScaleX,
                pixels.Y / dpi.DpiScaleY,
                pixels.Width / dpi.DpiScaleX,
                pixels.Height / dpi.DpiScaleY);
            var overlap = Rect.Intersect(saved, area);
            if (overlap.IsEmpty || overlap.Width * overlap.Height <= largestOverlap) continue;
            largestOverlap = overlap.Width * overlap.Height;
            workArea = area;
        }

        var width = Math.Clamp(saved.Width, MinWidth, Math.Max(MinWidth, workArea.Width));
        var height = Math.Clamp(saved.Height, MinHeight, Math.Max(MinHeight, workArea.Height));
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = width;
        Height = height;
        // Use the primary screen if the saved monitor is no longer available.
        Left = largestOverlap > 0
            ? Math.Clamp(saved.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - width))
            : workArea.Left + Math.Max(0, (workArea.Width - width) / 2);
        Top = largestOverlap > 0
            ? Math.Clamp(saved.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height))
            : workArea.Top + Math.Max(0, (workArea.Height - height) / 2);
        _lastSavedBounds = saved;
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

    public void AllowClose() => _allowClose = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        SaveBounds();
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
    }

    private void HidePanel(object sender, RoutedEventArgs args)
    {
        SaveBounds();
        Hide();
    }

    private void QueueBoundsSave(object? sender, EventArgs e)
    {
        if (!IsVisible || WindowState != WindowState.Normal) return;
        _saveBoundsTimer.Stop();
        _saveBoundsTimer.Start();
    }

    private void SaveBounds()
    {
        _saveBoundsTimer.Stop();
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || bounds == _lastSavedBounds) return;
        DesktopPreferences.SavePanelBounds(bounds);
        _lastSavedBounds = bounds;
    }
}
