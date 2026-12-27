using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Wallpaper
{
    public partial class Form1 : Form
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;

        private Timer _zOrderTimer;
        private IntPtr _reProgmanHwnd = IntPtr.Zero;
        private bool _wallpaperLoaded;

        public Form1()
        {
            InitializeComponent();

            this.DoubleBuffered = true;
            this.SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint,
                true);

            this.TopMost = false;
            this.FormBorderStyle = FormBorderStyle.None;
            this.WindowState = FormWindowState.Maximized;
            this.ShowInTaskbar = false;

            this.BackgroundImageLayout = ImageLayout.Tile;

            this.Shown += OnShown;
            this.Activated += (s, e) => KeepBehindReProgman();
            this.Deactivate += (s, e) => KeepBehindReProgman();
        }

        private void OnShown(object sender, EventArgs e)
        {
            if (this.BackgroundImage == null)
                LoadSystemWallpaper();

            KeepBehindReProgman();

            // 每 1000ms 检查一次，兼顾响应与性能
            _zOrderTimer = new Timer { Interval = 1000 };
            _zOrderTimer.Tick += (s, ev) => KeepBehindReProgman();
            _zOrderTimer.Start();
        }

        private void LoadSystemWallpaper()
        {
            if (_wallpaperLoaded) return;

            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                var path = key?.GetValue("WallPaper") as string;

                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    this.BackgroundImage = Image.FromFile(path);
                    _wallpaperLoaded = true;
                }
            }
            catch { }
        }

        private void KeepBehindReProgman()
        {
            if (!this.IsHandleCreated) return;

            if (_reProgmanHwnd == IntPtr.Zero || !IsWindow(_reProgmanHwnd))
            {
                _reProgmanHwnd = FindReProgmanWindow();
            }

            if (_reProgmanHwnd != IntPtr.Zero && IsWindow(_reProgmanHwnd))
            {
                // 将 Wallpaper 窗口放到 ReProgman 窗口之后
                SetWindowPos(
                    this.Handle,
                    _reProgmanHwnd,
                    0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else
            {
                // ReProgman 未运行时，保持普通底层行为
                SetWindowPos(
                    this.Handle,
                    HWND_BOTTOM,
                    0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        private static IntPtr FindReProgmanWindow()
        {
            foreach (var proc in Process.GetProcessesByName("ReProgman"))
            {
                if (proc.MainWindowHandle != IntPtr.Zero)
                    return proc.MainWindowHandle;
            }
            return IntPtr.Zero;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _zOrderTimer?.Stop();
            _zOrderTimer?.Dispose();
            base.OnFormClosed(e);
        }
    }
}