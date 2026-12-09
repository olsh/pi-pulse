using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace PiPulse.Desktop;

internal sealed class TrayStatusIcon : IDisposable
{
    private const int Size = 32;

    private const int FrameCount = 16;

    private static readonly Color Background = Color.FromArgb(22, 32, 48);

    private readonly Forms.NotifyIcon _tray;

    private readonly DispatcherTimer _pulseTimer;

    private readonly List<Icon> _workingFrames = new(FrameCount);

    // These can still be null if rendering fails partway through construction.
    private readonly Icon? _idle;

    private readonly Icon? _attention;

    private TrayStatus? _status;

    private int _frame;

    public TrayStatusIcon(Forms.NotifyIcon tray)
    {
        _tray = tray;
        _pulseTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _pulseTimer.Tick += AdvancePulse;
        try
        {
            _idle = DrawIcon(Color.FromArgb(152, 165, 183), TrayStatus.Idle);
            _attention = DrawIcon(Color.FromArgb(255, 195, 87), TrayStatus.Attention);
            for (var i = 0; i < FrameCount; i++)
            {
                var strength = (1 + Math.Cos(Math.Tau * i / FrameCount)) / 2;
                var blue = Color.FromArgb(86 + (int)(54 * strength), 164 + (int)(50 * strength), 255);
                _workingFrames.Add(DrawIcon(blue, TrayStatus.Working, (float)strength));
            }

            SetStatus(TrayStatus.Idle);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void SetStatus(TrayStatus status)
    {
        var animate = status == TrayStatus.Working && SystemParameters.ClientAreaAnimation;
        if (_status == status && _pulseTimer.IsEnabled == animate) return;

        _pulseTimer.Stop();
        _status = status;
        _frame = 0;
        (_tray.Icon, _tray.Text) = status switch
        {
            TrayStatus.Attention => (_attention, "Pi Pulse · Input needed"),
            TrayStatus.Working => (_workingFrames[0], "Pi Pulse · Working"),
            _ => (_idle, "Pi Pulse · Idle"),
        };
        if (animate) _pulseTimer.Start();
    }

    private void AdvancePulse(object? sender, EventArgs e)
    {
        _frame = (_frame + 1) % _workingFrames.Count;
        _tray.Icon = _workingFrames[_frame];
    }

    public void Dispose()
    {
        _pulseTimer.Stop();
        _pulseTimer.Tick -= AdvancePulse;
        _idle?.Dispose();
        _attention?.Dispose();
        foreach (var frame in _workingFrames) frame.Dispose();
    }

    private static Icon DrawIcon(Color accent, TrayStatus status, float strength = 0)
    {
        using var bitmap = new Bitmap(Size, Size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = new GraphicsPath();
        outline.AddRoundedRectangle(new RectangleF(2, 2, 28, 28), new SizeF(6, 6));
        var attention = status == TrayStatus.Attention;
        using var fill = new SolidBrush(attention ? accent : Background);
        using var border = new Pen(attention ? Color.FromArgb(133, 77, 20) : Color.FromArgb(88, 109, 137), 1.5f);
        graphics.FillPath(fill, outline);
        graphics.DrawPath(border, outline);

        if (attention) DrawAttentionGlyph(graphics);
        else DrawWaveform(graphics, accent, 5 + 4 * strength);

        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void DrawAttentionGlyph(Graphics graphics)
    {
        // Keep the stem, gap, and dot distinguishable when downscaled to 16 px.
        using var glyph = new SolidBrush(Background);
        graphics.FillRectangle(glyph, 13, 6, 6, 12);
        graphics.FillEllipse(glyph, 13, 21, 6, 6);
    }

    private static void DrawWaveform(Graphics graphics, Color accent, float amplitude)
    {
        using var glyph = new Pen(accent, 2.8f);
        glyph.StartCap = LineCap.Round;
        glyph.EndCap = LineCap.Round;
        glyph.LineJoin = LineJoin.Round;
        graphics.DrawLines(
            glyph,
            [
                new PointF(5.5f, 16), new PointF(10, 16), new PointF(13, 16 - amplitude),
                new PointF(17, 16 + amplitude), new PointF(21, 16 - amplitude * 0.45f),
                new PointF(22.7f, 16), new PointF(26.5f, 16),
            ]);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
