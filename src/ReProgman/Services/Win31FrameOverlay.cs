using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace ReProgman.Services;

public sealed class Win31FrameOverlay : Window, IDisposable
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_BORDER = 0x00800000;
    private const int WS_DLGFRAME = 0x00400000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int SWP_NOMOVE = 0x0002;
    private const int SWP_NOSIZE = 0x0001;
    private const int SWP_NOZORDER = 0x0004;
    private const int SWP_NOACTIVATE = 0x0010;
    private const int SWP_FRAMECHANGED = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder sb, int max);

    private readonly IntPtr _targetHwnd;
    private readonly IntPtr _previousStyle;
    private readonly DispatcherTimer _timer;
    private readonly TextBlock _titleText;
    private bool _disposed;

    private const int BorderWidth = 3;
    private const int CaptionHeight = 20;

    public Win31FrameOverlay(Process process)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();

        _targetHwnd = WaitForMainWindow(process, TimeSpan.FromSeconds(10));
        if (_targetHwnd == IntPtr.Zero) throw new InvalidOperationException("Process has no main window.");

        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = 0;

        _titleText = new TextBlock
        {
            Foreground = Brushes.White,
            FontFamily = new FontFamily("MS Sans Serif, Tahoma, Arial"),
            FontSize = 11,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };

        Content = BuildFrame();

        var style = GetWindowLongPtr(_targetHwnd, GWL_STYLE).ToInt64();
        _previousStyle = new IntPtr(style);
        style &= ~(WS_CAPTION | WS_BORDER | WS_DLGFRAME);
        SetWindowLongPtr(_targetHwnd, GWL_STYLE, new IntPtr(style));
        SetWindowPos(_targetHwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => FollowTarget();
        _timer.Start();

        Opened += (_, _) =>
        {
            MakeClickThrough();
            FollowTarget();
        };
    }

    private Control BuildFrame()
    {
        // Внешний бордер-рамка
        var root = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0)),
            BorderThickness = new Thickness(BorderWidth),
            Background = Brushes.Transparent,
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions($"{CaptionHeight},*"),
                Children =
                {
                    new Border
                    {
                        Background = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80)),
                        Child = _titleText,
                    },
                },
            },
        };

        var grid = (Grid)root.Child!;
        Grid.SetRow((Control)grid.Children[0], 0);

        var content = new Border { Background = Brushes.Transparent };
        Grid.SetRow(content, 1);
        grid.Children.Add(content);

        return root;
    }

    private void MakeClickThrough()
    {
        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) return;

        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        ex |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    private void FollowTarget()
    {
        if (_disposed || !IsWindow(_targetHwnd))
        {
            Close();
            return;
        }

        if (IsIconic(_targetHwnd))
        {
            Hide();
            return;
        }

        if (!IsVisible) Show();

        GetWindowRect(_targetHwnd, out var rect);
        Position = new PixelPoint(rect.Left, rect.Top);
        Width = rect.Right - rect.Left;
        Height = rect.Bottom - rect.Top;

        var sb = new System.Text.StringBuilder(256);
        GetWindowText(_targetHwnd, sb, sb.Capacity);
        _titleText.Text = sb.ToString();
    }

    private static IntPtr WaitForMainWindow(Process process, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            process.Refresh();
            if (process.HasExited) return IntPtr.Zero;
            if (process.MainWindowHandle != IntPtr.Zero) return process.MainWindowHandle;
            Thread.Sleep(50);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        if (IsWindow(_targetHwnd))
        {
            SetWindowLongPtr(_targetHwnd, GWL_STYLE, _previousStyle);
            SetWindowPos(_targetHwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }
        Close();
    }
}