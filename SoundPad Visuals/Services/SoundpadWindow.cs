using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SoundPad_Visuals.Services
{
    /// <summary>
    /// Findet Soundpads Hauptfenster und liest dessen Titel (darin steht der gerade laufende Sound).
    /// Statt dauernd nachzufragen, meldet Windows selbst, wenn sich der Titel ändert (WinEvent-Hook) –
    /// das kostet im Leerlauf praktisch null CPU.
    /// </summary>
    public sealed class SoundpadWindow : IDisposable
    {
        private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const int OBJID_WINDOW = 0;

        private IntPtr _hwnd;
        private IntPtr _hook;
        private int _hookPid;
        private DateTime _lastFind = DateTime.MinValue;
        private readonly WinEventProc _proc; // Delegate festhalten, sonst sammelt der GC ihn ein

        /// <summary>Wird auf dem UI-Thread ausgelöst, wenn sich Soundpads Fenstertitel ändert.</summary>
        public event Action? TitleChanged;

        public SoundpadWindow() => _proc = OnWinEvent;

        /// <summary>Hook an den laufenden Soundpad-Prozess hängen (oder lösen, wenn er weg ist). Günstig, darf oft aufgerufen werden.</summary>
        public void EnsureHook()
        {
            var p = SoundpadProcess.Current;
            int pid = p?.Id ?? 0;
            if (pid == _hookPid && (_hook != IntPtr.Zero || pid == 0)) return;

            Unhook();
            _hwnd = IntPtr.Zero;
            _hookPid = pid;
            if (pid == 0) return;
            _hook = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _proc, (uint)pid, 0, WINEVENT_OUTOFCONTEXT);
        }

        private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != OBJID_WINDOW || idChild != 0) return;
            if (_hwnd != IntPtr.Zero && hwnd != _hwnd) return;
            TitleChanged?.Invoke();
        }

        /// <summary>Aktueller Fenstertitel oder null, wenn Soundpad nicht läuft.</summary>
        public string? ReadTitle()
        {
            if (_hwnd == IntPtr.Zero || !IsWindow(_hwnd))
            {
                _hwnd = IntPtr.Zero;
                if ((DateTime.UtcNow - _lastFind).TotalMilliseconds < 1000) return null; // nicht dauernd suchen
                _lastFind = DateTime.UtcNow;
                _hwnd = Find();
                if (_hwnd == IntPtr.Zero) return null;
            }

            var t = Title(_hwnd);
            if (!t.StartsWith("Soundpad", StringComparison.OrdinalIgnoreCase)) { _hwnd = IntPtr.Zero; return null; }
            return t;
        }

        private static IntPtr Find()
        {
            var p = SoundpadProcess.Current;
            if (p == null) return IntPtr.Zero;
            uint want = (uint)p.Id;

            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (pid == want && Title(h).StartsWith("Soundpad", StringComparison.OrdinalIgnoreCase))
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
            int len = GetWindowTextLength(h);
            if (len <= 0) return string.Empty;
            var sb = new StringBuilder(len + 1);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private void Unhook()
        {
            if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }

        public void Dispose() => Unhook();

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    }
}
