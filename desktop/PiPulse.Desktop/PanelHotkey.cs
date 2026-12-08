using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PiPulse.Desktop;

internal sealed class PanelHotkey : IDisposable
{
    public const string Shortcut = "Ctrl+Alt+Shift+F10";

    private const int HotkeyId = 1;

    private const int WmHotkey = 0x0312;

    private const uint ModAlt = 0x0001;

    private const uint ModControl = 0x0002;

    private const uint ModShift = 0x0004;

    private const uint ModNoRepeat = 0x4000;

    private const uint VkF10 = 0x79;

    private readonly HwndSource _source;

    private readonly Action _toggle;

    public PanelHotkey(HwndSource source, Action toggle)
    {
        _source = source;
        _toggle = toggle;
        _source.AddHook(OnMessage);
    }

    private bool _enabled;

    public bool TryEnable()
    {
        if (_source.IsDisposed) return false;
        if (!_enabled)
            _enabled = RegisterHotKey(_source.Handle, HotkeyId, ModControl | ModAlt | ModShift | ModNoRepeat, VkF10);
        return _enabled;
    }

    public void Disable()
    {
        if (_enabled && !_source.IsDisposed) UnregisterHotKey(_source.Handle, HotkeyId);
        _enabled = false;
    }

    public void Dispose()
    {
        Disable();
        if (!_source.IsDisposed) _source.RemoveHook(OnMessage);
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam == (IntPtr)HotkeyId && _enabled)
        {
            handled = true;
            _toggle();
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
