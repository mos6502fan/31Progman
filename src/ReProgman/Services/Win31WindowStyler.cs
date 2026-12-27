using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ReProgman.Services;

/// <summary>
/// Переоформляет чужое окно в стиле Windows 3.1: убирает стандартный
/// заголовок/рамку и рисует свою non-client area через хук WM_NCPAINT.
/// Только Windows. Работает не со всеми приложениями (Chromium/Electron,
/// UWP, игры могут игнорировать или ломаться).
/// </summary>
public sealed class Win31WindowStyler : IDisposable
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_BORDER = 0x00800000;
    private const int WS_DLGFRAME = 0x00400000;

    private const int WS_EX_CLIENTEDGE = 0x00000200;
    private const int WS_EX_DLGMODALFRAME = 0x00000001;

    private const int WM_NCPAINT = 0x0085;
    private const int WM_NCACTIVATE = 0x0086;
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_ACTIVATE = 0x0006;

    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private const int SC_MINIMIZE = 0xF020;
    private const int SC_MAXIMIZE = 0xF030;
    private const int SC_RESTORE = 0xF120;
    private const int SC_CLOSE = 0xF060;

    private const int SWP_NOSIZE = 0x0001;
    private const int SWP_NOMOVE = 0x0002;
    private const int SWP_NOZORDER = 0x0004;
    private const int SWP_NOACTIVATE = 0x0010;
    private const int SWP_FRAMECHANGED = 0x0020;

    private const int SW_SHOW = 5;
    private const int SW_HIDE = 0;

    private const int COLOR_WINDOW = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0, rgrc1, rgrc2;
        public IntPtr lppos;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool Rectangle(IntPtr hDC, int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool FrameRect(IntPtr hDC, ref RECT rect, IntPtr hBrush);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(IntPtr hDC, int mode);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(IntPtr hDC, uint color);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool DrawText(IntPtr hDC, string text, int count, ref RECT rect, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    private const int TRANSPARENT = 1;
    private const uint DT_LEFT = 0x00000000;
    private const uint DT_CENTER = 0x00000001;
    private const uint DT_VCENTER = 0x00000004;
    private const uint DT_SINGLELINE = 0x00000020;
    private const uint DT_END_ELLIPSIS = 0x00008000;
    private const int NULL_BRUSH = 5;

    private readonly IntPtr _hwnd;
    private readonly WndProcDelegate _wndProc;
    private IntPtr _prevWndProc;
    private bool _disposed;

    // Win 3.1-ish palette
    private const uint ColorFrameActive = 0x000000;      // black
    private const uint ColorCaptionActive = 0x800000;     // dark blue
    private const uint ColorCaptionInactive = 0x808080;   // gray
    private const uint ColorCaptionText = 0xFFFFFF;       // white
    private const uint ColorBorder = 0xC0C0C0;            // silver

    private const int CaptionHeight = 20;
    private const int BorderWidth = 3;

    public Win31WindowStyler(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        _hwnd = WaitForMainWindow(process, TimeSpan.FromSeconds(10));
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("Process has no main window.");
        }

        _wndProc = WndProc;
        _prevWndProc = SetWindowLongPtr(_hwnd, -4 /*GWLP_WNDPROC*/, Marshal.GetFunctionPointerForDelegate(_wndProc));

        // Убираем стандартную рамку/заголовок, но оставляем WS_THICKFRAME,
        // чтобы окно можно было ресайзить (свой WM_NCHITTEST).
        var style = GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64();
        style &= ~(WS_CAPTION | WS_BORDER | WS_DLGFRAME);
        style |= WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
        SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(style));

        var exStyle = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        exStyle &= ~(WS_EX_CLIENTEDGE | WS_EX_DLGMODALFRAME);
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

        SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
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

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_NCCALCSIZE:
                // Клиентская область = всё окно минус наша рамка/заголовок.
                if (wParam != IntPtr.Zero && lParam != IntPtr.Zero)
                {
                    var p = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(lParam);
                    p.rgrc0.Left += BorderWidth;
                    p.rgrc0.Top += CaptionHeight + BorderWidth;
                    p.rgrc0.Right -= BorderWidth;
                    p.rgrc0.Bottom -= BorderWidth;
                    Marshal.StructureToPtr(p, lParam, false);
                    return IntPtr.Zero;
                }
                break;

            case WM_NCPAINT:
            case WM_NCACTIVATE:
                PaintNonClient(hWnd);
                return IntPtr.Zero;

            case WM_NCHITTEST:
                return HitTest(hWnd, lParam);

            case WM_NCLBUTTONDOWN:
                // Двойной клик по заголовку — maximize/restore.
                break;
        }

        return CallWindowProc(_prevWndProc, hWnd, msg, wParam, lParam);
    }

    private IntPtr HitTest(IntPtr hWnd, IntPtr lParam)
    {
        GetWindowRect(hWnd, out var rect);
        var x = (short)(lParam.ToInt64() & 0xFFFF);
        var y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);

        var left = rect.Left;
        var top = rect.Top;
        var right = rect.Right;
        var bottom = rect.Bottom;

        var onLeft = x < left + BorderWidth;
        var onRight = x >= right - BorderWidth;
        var onTop = y < top + BorderWidth;
        var onBottom = y >= bottom - BorderWidth;

        if (onTop && onLeft) return new IntPtr(HTTOPLEFT);
        if (onTop && onRight) return new IntPtr(HTTOPRIGHT);
        if (onBottom && onLeft) return new IntPtr(HTBOTTOMLEFT);
        if (onBottom && onRight) return new IntPtr(HTBOTTOMRIGHT);
        if (onLeft) return new IntPtr(HTLEFT);
        if (onRight) return new IntPtr(HTRIGHT);
        if (onTop) return new IntPtr(HTTOP);
        if (onBottom) return new IntPtr(HTBOTTOM);

        if (y < top + CaptionHeight + BorderWidth)
        {
            // Заголовок: клик по кнопкам не должен тащить окно.
            // Кнопки рисуем в правой части заголовка.
            var captionRight = right - BorderWidth;
            var closeLeft = captionRight - CaptionHeight;
            var maxLeft = closeLeft - CaptionHeight;
            var minLeft = maxLeft - CaptionHeight;

            if (x >= closeLeft) return new IntPtr(HTCLIENT); // обработаем в WM_NCLBUTTONDOWN? нет, проще через NC hit
            if (x >= maxLeft) return new IntPtr(HTCLIENT);
            if (x >= minLeft) return new IntPtr(HTCLIENT);

            return new IntPtr(HTCAPTION);
        }

        return new IntPtr(HTCLIENT);
    }

    private void PaintNonClient(IntPtr hWnd)
    {
        var hdc = GetWindowDC(hWnd);
        if (hdc == IntPtr.Zero)
        {
            return;
        }

        try
        {
            GetWindowRect(hWnd, out var rect);
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            var active = GetWindowLongPtr(hWnd, -16).ToInt64() != 0 && IsWindow(hWnd);

            // Фон рамки
            var borderBrush = CreateSolidBrush(ColorBorder);
            var old = SelectObject(hdc, borderBrush);
            Rectangle(hdc, 0, 0, width, height);
            SelectObject(hdc, old);
            DeleteObject(borderBrush);

            // Заголовок
            var captionBrush = CreateSolidBrush(active ? ColorCaptionActive : ColorCaptionInactive);
            old = SelectObject(hdc, captionBrush);
            Rectangle(hdc, BorderWidth, BorderWidth, width - BorderWidth, BorderWidth + CaptionHeight);
            SelectObject(hdc, old);
            DeleteObject(captionBrush);

            // Текст заголовка
            var sb = new StringBuilder(256);
            GetWindowText(hWnd, sb, sb.Capacity);

            SetBkMode(hdc, TRANSPARENT);
            SetTextColor(hdc, ColorCaptionText);
            var textRect = new RECT
            {
                Left = BorderWidth + 4,
                Top = BorderWidth,
                Right = width - BorderWidth - CaptionHeight * 3 - 2,
                Bottom = BorderWidth + CaptionHeight,
            };
            DrawText(hdc, sb.ToString(), sb.Length, ref textRect,
                DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);

            // Кнопки (min/max/close) — просто квадраты с символами
            DrawButton(hdc, width - BorderWidth - CaptionHeight * 3, BorderWidth, CaptionHeight, CaptionHeight, "–");
            DrawButton(hdc, width - BorderWidth - CaptionHeight * 2, BorderWidth, CaptionHeight, CaptionHeight, "□");
            DrawButton(hdc, width - BorderWidth - CaptionHeight, BorderWidth, CaptionHeight, CaptionHeight, "×");
        }
        finally
        {
            ReleaseDC(hWnd, hdc);
        }
    }

    private static void DrawButton(IntPtr hdc, int x, int y, int w, int h, string glyph)
    {
        var brush = CreateSolidBrush(0xC0C0C0);
        var old = SelectObject(hdc, brush);
        Rectangle(hdc, x, y, x + w, y + h);
        SelectObject(hdc, old);
        DeleteObject(brush);

        var rect = new RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        SetBkMode(hdc, TRANSPARENT);
        SetTextColor(hdc, 0x000000);
        DrawText(hdc, glyph, glyph.Length, ref rect, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (IsWindow(_hwnd))
        {
            SetWindowLongPtr(_hwnd, -4, _prevWndProc);
            SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }

        GC.KeepAlive(_wndProc);
    }
}