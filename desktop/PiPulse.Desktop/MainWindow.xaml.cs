using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PiPulse.Core;
using Forms = System.Windows.Forms;

namespace PiPulse.Desktop;

public partial class MainWindow
{
    private const int SwShowNoActivate = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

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
        var workAreas = Forms.Screen.AllScreens.Select(screen =>
        {
            var pixels = screen.WorkingArea;
            return new Rect(
                pixels.X / dpi.DpiScaleX,
                pixels.Y / dpi.DpiScaleY,
                pixels.Width / dpi.DpiScaleX,
                pixels.Height / dpi.DpiScaleY);
        });
        var restored = FitPanelBounds(saved, SystemParameters.WorkArea, workAreas, new Size(MinWidth, MinHeight));
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = restored.Width;
        Height = restored.Height;
        Left = restored.Left;
        Top = restored.Top;
        _lastSavedBounds = saved;
    }

    private static Rect FitPanelBounds(Rect saved, Rect primary, IEnumerable<Rect> workAreas, Size minimum)
    {
        var workArea = primary;
        var largestOverlap = 0.0;
        var covered = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var area in workAreas)
        {
            var overlap = Rect.Intersect(saved, area);
            if (overlap.IsEmpty || overlap.Width == 0 || overlap.Height == 0) continue;
            covered.Children.Add(new RectangleGeometry(overlap));
            var overlapArea = overlap.Width * overlap.Height;
            if (overlapArea <= largestOverlap) continue;
            largestOverlap = overlapArea;
            workArea = area;
        }

        // Keep an already visible placement, including a panel that spans multiple displays.
        if (saved.Width >= minimum.Width && saved.Height >= minimum.Height && covered.Bounds.Contains(saved) &&
            Geometry.Combine(new RectangleGeometry(saved), covered, GeometryCombineMode.Exclude, null)
                .IsEmpty())
            return saved;

        var width = Math.Clamp(saved.Width, minimum.Width, Math.Max(minimum.Width, workArea.Width));
        var height = Math.Clamp(saved.Height, minimum.Height, Math.Max(minimum.Height, workArea.Height));
        // Use the primary screen if the saved monitor is no longer available.
        var left = largestOverlap > 0
            ? Math.Clamp(saved.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - width))
            : workArea.Left + Math.Max(0, (workArea.Width - width) / 2);
        var top = largestOverlap > 0
            ? Math.Clamp(saved.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height))
            : workArea.Top + Math.Max(0, (workArea.Height - height) / 2);
        return new Rect(left, top, width, height);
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

    public void RevealWithoutActivation()
    {
        var restore = WindowState == WindowState.Minimized;
        if (!IsVisible)
        {
            // WPF cannot show a hidden maximized window without activating it.
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                restore = true;
            }
            var showActivated = ShowActivated;
            ShowActivated = false;
            try
            {
                Show();
            }
            finally
            {
                ShowActivated = showActivated;
            }
        }

        var handle = new WindowInteropHelper(this).Handle;
        // WPF can activate when restoring a window that was maximized before minimizing.
        if (restore) ShowWindow(handle, SwShowNoActivate);

        // Raise the panel within its current z-order band without changing Always on top.
        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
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

    private void HidePanel(object sender, RoutedEventArgs args) => HidePanel();

    public void HidePanel()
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
        // A snapped window is Normal, but RestoreBounds can still hold its pre-snap placement.
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;
        if (bounds.IsEmpty || bounds == _lastSavedBounds) return;
        DesktopPreferences.SavePanelBounds(bounds);
        _lastSavedBounds = bounds;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
