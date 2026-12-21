using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace SoundPad_Visuals.Services
{
    /// <summary>
    /// Schlankes Tray-Symbol direkt über die Windows-API (Shell_NotifyIcon).
    /// Ersetzt WinForms' NotifyIcon, das allein dafür ein ganzes zweites UI-Framework in den Speicher geladen hat.
    /// </summary>
    public sealed class TrayIcon : IDisposable
    {
        private const int WM_APP_TRAY = 0x8000 + 1;
        private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
        private const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10;
        private const int WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205;

        private readonly HwndSource _window;
        private readonly int _taskbarCreated;
        private IntPtr _icon;
        private string _tip;
        private bool _added;

        public event Action? LeftClick;
        public ContextMenu? Menu { get; set; }

        public TrayIcon(Stream ico, string tip)
        {
            _tip = tip;
            // Unsichtbares Nachrichtenfenster, das die Klicks auf das Symbol empfängt
            _window = new HwndSource(new HwndSourceParameters("SoundOverlayTray") { Width = 0, Height = 0, WindowStyle = 0 });
            _window.AddHook(WndProc);
            _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

            int size = GetSystemMetrics(49 /* SM_CXSMICON */);
            _icon = LoadIcon(ico, size);
            Add();
        }

        public string Text
        {
            get => _tip;
            set
            {
                _tip = value.Length > 127 ? value[..127] : value;
                var d = Data(NIF_TIP);
                Shell_NotifyIcon(NIM_MODIFY, ref d);
            }
        }

        public void ShowBalloon(string title, string text)
        {
            var d = Data(NIF_INFO);
            d.szInfoTitle = title;
            d.szInfo = text;
            d.dwInfoFlags = 1; // NIIF_INFO
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        private void Add()
        {
            var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
            _added = Shell_NotifyIcon(NIM_ADD, ref d);
        }

        private NOTIFYICONDATA Data(int flags) => new()
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _window.Handle,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = WM_APP_TRAY,
            hIcon = _icon,
            szTip = _tip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty,
        };

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_APP_TRAY)
            {
                int ev = (int)((long)lParam & 0xFFFF);
                if (ev == WM_LBUTTONUP) LeftClick?.Invoke();
                else if (ev == WM_RBUTTONUP && Menu != null)
                {
                    // Ohne Vordergrund schließt sich das Menü nicht, wenn man daneben klickt
                    SetForegroundWindow(_window.Handle);
                    Menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    Menu.IsOpen = true;
                }
                handled = true;
            }
            else if (msg == _taskbarCreated)
            {
                Add(); // Explorer wurde neu gestartet
            }
            return IntPtr.Zero;
        }

        /// <summary>Passendes Bild aus der .ico-Datei als HICON laden (PNG- und BMP-Einträge).</summary>
        private static IntPtr LoadIcon(Stream s, int size)
        {
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var b = ms.ToArray();
            int count = BitConverter.ToUInt16(b, 4);
            int best = -1, bestDiff = int.MaxValue;
            for (int i = 0; i < count; i++)
            {
                int o = 6 + i * 16;
                int w = b[o] == 0 ? 256 : b[o];
                int diff = w >= size ? w - size : (size - w) * 4; // lieber etwas größer als kleiner
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }
            if (best < 0) return IntPtr.Zero;
            int e = 6 + best * 16;
            int len = BitConverter.ToInt32(b, e + 8), off = BitConverter.ToInt32(b, e + 12);
            var img = new byte[len];
            Array.Copy(b, off, img, 0, len);
            return CreateIconFromResourceEx(img, len, true, 0x00030000, size, size, 0);
        }

        public void Dispose()
        {
            if (_added)
            {
                var d = Data(0);
                Shell_NotifyIcon(NIM_DELETE, ref d);
                _added = false;
            }
            if (_icon != IntPtr.Zero) DestroyIcon(_icon);
            _icon = IntPtr.Zero;
            _window.Dispose();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern IntPtr CreateIconFromResourceEx(byte[] bits, int size, bool icon, int ver, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    }
}
