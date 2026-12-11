using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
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
    private const int WmSettingChange = 0x001A;
    private const int WmDisplayChange = 0x007E;
    private const int WmEnterSizeMove = 0x0231;
    private const int WmExitSizeMove = 0x0232;

    private readonly DispatcherTimer _saveBoundsTimer;
    private readonly Thickness _manualResizeBorder;
    private readonly double _manualMinHeight;

    private Rect _lastSavedBounds = Rect.Empty;
    private Size _manualSize;
    private bool _autoFit;
    private bool _fitting;
    private bool _moving;

    private SessionRow[] _rows = [];
    private SessionRowView[] _rowViews = [];

    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        _manualSize = new Size(Width, Height);
        _manualMinHeight = MinHeight;
        _manualResizeBorder = WindowChrome.GetWindowChrome(this).ResizeBorderThickness;
        _saveBoundsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveBoundsTimer.Tick += (_, _) => SaveBounds();
        LocationChanged += QueueBoundsSave;
        SizeChanged += QueueBoundsSave;
        SizeChanged += (_, _) => QueueAutoFit();
        StateChanged += (_, _) => QueueAutoFit();
        IsVisibleChanged += (_, _) => QueueAutoFit();
        DpiChanged += (_, _) => QueueAutoFit();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source) source.AddHook(OnWindowMessage);
        if (DesktopPreferences.LoadPanelBounds() is { } saved)
        {
            var workAreas = Forms.Screen.AllScreens.Select(GetWorkArea).ToArray();
            var manualMinimum = new Size(MinWidth, _manualMinHeight);
            var manual = FitPanelBounds(saved, SystemParameters.WorkArea, workAreas, manualMinimum);
            _manualSize = manual.Size;
            var restored = _autoFit
                ? FitPanelBounds(new Rect(saved.Location, new Size(MinWidth, 1)),
                    SystemParameters.WorkArea, workAreas, new Size(MinWidth, 1))
                : manual;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = _manualSize.Width;
            Height = _manualSize.Height;
            Left = restored.Left;
            Top = restored.Top;
            _lastSavedBounds = saved;
        }
        if (_autoFit) LimitToWorkArea(GetCurrentWorkArea());
    }

    private Rect GetCurrentWorkArea()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return SystemParameters.WorkArea;
        if (_autoFit && IsVisible && WindowState == WindowState.Normal)
        {
            // Growing across a screen edge must not switch monitors. Follow the panel's anchor instead.
            var anchor = PointToScreen(new Point());
            return GetWorkArea(Forms.Screen.FromPoint(new System.Drawing.Point((int)anchor.X, (int)anchor.Y)));
        }
        return GetWorkArea(Forms.Screen.FromHandle(handle));
    }

    private Rect GetWorkArea(Forms.Screen screen)
    {
        // WPF window coordinates are in DIPs; WinForms supplies screen working areas in pixels.
        var dpi = VisualTreeHelper.GetDpi(this);
        var pixels = screen.WorkingArea;
        return new Rect(pixels.X / dpi.DpiScaleX, pixels.Y / dpi.DpiScaleY,
            pixels.Width / dpi.DpiScaleX, pixels.Height / dpi.DpiScaleY);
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

    public void SetAutoFit(bool enabled)
    {
        if (_autoFit == enabled) return;
        _autoFit = enabled;
        var chrome = WindowChrome.GetWindowChrome(this);
        var area = GetCurrentWorkArea();
        if (enabled)
        {
            var bounds = GetNormalBounds();
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0) _manualSize = bounds.Size;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanMinimize;
            chrome.ResizeBorderThickness = new Thickness(0);
            MinHeight = 0;
            LimitToWorkArea(area);
            SizeToContent = SizeToContent.WidthAndHeight;
            QueueAutoFit();
        }
        else
        {
            SizeToContent = SizeToContent.Manual;
            ResizeMode = ResizeMode.CanResize;
            chrome.ResizeBorderThickness = _manualResizeBorder;
            MaxWidth = MaxHeight = double.PositiveInfinity;
            MinHeight = _manualMinHeight;
            Width = Math.Clamp(_manualSize.Width, MinWidth, Math.Max(area.Width, MinWidth));
            Height = Math.Clamp(_manualSize.Height, MinHeight, Math.Max(area.Height, MinHeight));
            KeepOnScreen(area, Width, Height);
        }
        QueueBoundsSave(this, EventArgs.Empty);
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmEnterSizeMove) _moving = true;
        if (message == WmExitSizeMove) _moving = false;
        if (message is WmExitSizeMove or WmDisplayChange or WmSettingChange) QueueAutoFit();
        return IntPtr.Zero;
    }

    private void QueueAutoFit()
    {
        if (!CanFit() || _fitting) return;
        _fitting = true;
        Dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (!CanFit()) return;
                var area = GetCurrentWorkArea();
                LimitToWorkArea(area);
                UpdateLayout();
                KeepOnScreen(area, ActualWidth, ActualHeight);
            }
            finally
            {
                _fitting = false;
            }
        }, DispatcherPriority.Loaded);
    }

    private bool CanFit() => _autoFit && !_moving && IsVisible && WindowState == WindowState.Normal;

    private void LimitToWorkArea(Rect area)
    {
        MaxWidth = Math.Max(MinWidth, area.Width);
        MaxHeight = area.Height;
    }

    private void KeepOnScreen(Rect area, double width, double height)
    {
        Left = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - width));
        Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - height));
    }

    public void SetRows(SessionRow[] rows)
    {
        var changed = !_rows.SequenceEqual(rows);
        if (changed)
        {
            _rows = rows;
            _rowViews = rows.Select(row => new SessionRowView(row)).ToArray();
        }
        // Update elapsed labels without replacing the items or resetting their scroll position.
        var now = TimeProvider.System.GetTimestamp();
        foreach (var view in _rowViews) view.UpdateIdleLabel(now);
        if (!changed) return;

        Sessions.ItemsSource = _rowViews;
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
        var bounds = GetNormalBounds();
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
        // Only the position is meaningful to persist in auto-fit mode.
        if (_autoFit) bounds.Size = _manualSize;
        if (bounds == _lastSavedBounds) return;
        DesktopPreferences.SavePanelBounds(bounds);
        _lastSavedBounds = bounds;
    }

    // A snapped window is Normal, but RestoreBounds can still hold its pre-snap placement.
    private Rect GetNormalBounds() => WindowState == WindowState.Normal
        ? new Rect(Left, Top, ActualWidth, ActualHeight)
        : RestoreBounds;

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
