using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ReProgman.Services;

/// <summary>
/// Встраивает главное окно чужого процесса в клиентскую область Avalonia-окна
/// через Win32 SetParent. Только Windows.
/// </summary>
public sealed class WindowEmbedder : IDisposable
{
    private const int GWL_STYLE = -16;
    private const int WS_CHILD = 0x40000000;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_SYSMENU = 0x00080000;

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    private readonly IntPtr _childHwnd;
    private readonly IntPtr _parentHwnd;
    private readonly Window _host;
    private readonly Control _anchor;
    private readonly DispatcherTimer _timer;
    private bool _disposed;

    public WindowEmbedder(Process process, Window host, Control anchor)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        _host = host;
        _anchor = anchor;
        _childHwnd = WaitForMainWindow(process, TimeSpan.FromSeconds(10));
        _parentHwnd = host.TryGetPlatformHandle()?.Handle
            ?? throw new InvalidOperationException("Avalonia HWND is not available.");

        if (_childHwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("Process has no main window.");
        }

        Embed();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => SyncBounds();
        _timer.Start();
    }

    private static IntPtr WaitForMainWindow(Process process, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            process.Refresh();
            if (process.HasExited)
            {
                return IntPtr.Zero;
            }

            if (process.MainWindowHandle != IntPtr.Zero)
            {
                return process.MainWindowHandle;
            }

            Thread.Sleep(50);
        }

        return IntPtr.Zero;
    }

    private void Embed()
    {
        var style = GetWindowLong(_childHwnd, GWL_STYLE);
        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU);
        style |= WS_CHILD;
        SetWindowLong(_childHwnd, GWL_STYLE, style);

        SetParent(_childHwnd, _parentHwnd);

        SetWindowPos(_childHwnd, IntPtr.Zero, 0, 0, 100, 100,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
    }

    public void SyncBounds()
    {
        if (_disposed || !IsWindow(_childHwnd))
        {
            return;
        }

        // Координаты anchor относительно окна-хоста
        var topLeft = _anchor.TranslatePoint(new Point(0, 0), _host);
        if (topLeft is null)
        {
            return;
        }

        var scale = _host.RenderScaling;
        var x = (int)Math.Round(topLeft.Value.X * scale);
        var y = (int)Math.Round(topLeft.Value.Y * scale);
        var w = (int)Math.Round(_anchor.Bounds.Width * scale);
        var h = (int)Math.Round(_anchor.Bounds.Height * scale);

        if (w <= 0 || h <= 0)
        {
            return;
        }

        SetWindowPos(_childHwnd, IntPtr.Zero, x, y, w, h,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void SetVisible(bool visible)
    {
        if (_disposed || !IsWindow(_childHwnd))
        {
            return;
        }

        ShowWindow(_childHwnd, visible ? SW_SHOW : SW_HIDE);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        if (IsWindow(_childHwnd))
        {
            // Отцепляем обратно, чтобы окно не умерло вместе с хостом некорректно
            SetParent(_childHwnd, IntPtr.Zero);
        }
    }
}