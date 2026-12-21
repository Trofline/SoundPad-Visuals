using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SoundPad_Visuals.Services
{
    /// <summary>Findet Soundpads Hauptfenster und liest dessen Titel (darin steht der gerade laufende Sound).</summary>
    public sealed class SoundpadWindow
    {
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private IntPtr _hwnd;
        private DateTime _lastSearch = DateTime.MinValue;

        /// <summary>Aktueller Fenstertitel oder null, wenn Soundpad nicht läuft.</summary>
        public string? ReadTitle()
        {
            if (_hwnd == IntPtr.Zero || !IsWindow(_hwnd))
            {
                _hwnd = IntPtr.Zero;
                if ((DateTime.UtcNow - _lastSearch).TotalSeconds < 2) return null; // nicht dauernd suchen
                _lastSearch = DateTime.UtcNow;
                _hwnd = Find();
                if (_hwnd == IntPtr.Zero) return null;
            }

            var t = Title(_hwnd);
            if (!t.StartsWith("Soundpad", StringComparison.OrdinalIgnoreCase)) { _hwnd = IntPtr.Zero; return null; }
            return t;
        }

        private static IntPtr Find()
        {
            uint[] pids;
            try { pids = Process.GetProcessesByName("Soundpad").Select(p => (uint)p.Id).ToArray(); }
            catch { return IntPtr.Zero; }
            if (pids.Length == 0) return IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (Array.IndexOf(pids, pid) >= 0 && Title(h).StartsWith("Soundpad", StringComparison.OrdinalIgnoreCase))
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string Title(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
