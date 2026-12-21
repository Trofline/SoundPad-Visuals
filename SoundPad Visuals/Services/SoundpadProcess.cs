using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace SoundPad_Visuals.Services
{
    /// <summary>
    /// Merkt sich den laufenden Soundpad-Prozess, damit nicht ständig alle Prozesse aufgezählt werden müssen
    /// (das kostet spürbar CPU). Kann Soundpad außerdem sauber neu starten.
    /// </summary>
    public static class SoundpadProcess
    {
        private static Process? _proc;
        private static DateTime _lastSearch = DateTime.MinValue;

        /// <summary>Laufender Soundpad-Prozess oder null. Gesucht wird höchstens alle 2 Sekunden.</summary>
        public static Process? Current
        {
            get
            {
                try
                {
                    if (_proc != null && !_proc.HasExited) return _proc;
                }
                catch { }
                _proc?.Dispose();
                _proc = null;

                if ((DateTime.UtcNow - _lastSearch).TotalSeconds < 2) return null;
                _lastSearch = DateTime.UtcNow;
                try
                {
                    var all = Process.GetProcessesByName("Soundpad");
                    _proc = all.FirstOrDefault();
                    foreach (var p in all) if (p != _proc) p.Dispose();
                }
                catch { _proc = null; }
                return _proc;
            }
        }

        public static bool IsRunning => Current != null;

        /// <summary>Nach Start/Beenden sofort neu suchen statt bis zu 2 s zu warten.</summary>
        public static void Invalidate() => _lastSearch = DateTime.MinValue;

        /// <summary>Vollständiger Pfad der laufenden Soundpad.exe (klappt auch, wenn Soundpad als Admin läuft).</summary>
        public static string? ExePath(Process p)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, p.Id);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        public enum RestartResult { Restarted, Started, NotFound, WouldNotClose, StartFailed }

        /// <summary>
        /// Soundpad sauber beenden (damit es seine Tasten in die Registry schreibt) und wieder starten.
        /// Es wird nie hart abgeschossen – sonst gingen genau diese Tasten verloren.
        /// </summary>
        public static async Task<RestartResult> RestartAsync(string? knownPath)
        {
            Invalidate();
            var p = Current;
            string? path = p != null ? ExePath(p) : null;
            if (string.IsNullOrEmpty(path)) path = knownPath;

            if (p != null)
            {
                // Liste vorher speichern, sonst fragt Soundpad beim Schließen nach
                await SoundpadRemote.SendAsync("DoSaveSoundlist()", timeoutMs: 1500);

                foreach (var h in TopWindows(p.Id)) PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                if (!await WaitExitAsync(p, 4000))
                {
                    // Schließt Soundpad nur in den Infobereich? Dann wie beim Abmelden von Windows beenden lassen.
                    foreach (var h in TopWindows(p.Id))
                    {
                        SendMessageTimeout(h, 0x0011 /* WM_QUERYENDSESSION */, IntPtr.Zero, (IntPtr)1 /* ENDSESSION_CLOSEAPP */, 2, 2000, out _);
                        SendMessageTimeout(h, 0x0016 /* WM_ENDSESSION */, (IntPtr)1, (IntPtr)1, 2, 2000, out _);
                    }
                    if (!await WaitExitAsync(p, 4000)) return RestartResult.WouldNotClose;
                }
                await Task.Delay(400);
            }

            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return RestartResult.NotFound;

            try
            {
                Process.Start(new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(path) ?? string.Empty,
                    WindowStyle = ProcessWindowStyle.Minimized,
                })?.Dispose();
            }
            catch { return RestartResult.StartFailed; }

            // Warten, bis die Remote-Schnittstelle antwortet (max. ~12 s)
            for (int i = 0; i < 24; i++)
            {
                await Task.Delay(500);
                Invalidate();
                if (IsRunning && await SoundpadRemote.SendAsync("GetPlayStatus()", timeoutMs: 800) != null) break;
            }
            return p != null ? RestartResult.Restarted : RestartResult.Started;
        }

        private static async Task<bool> WaitExitAsync(Process p, int ms)
        {
            for (int waited = 0; waited < ms; waited += 200)
            {
                try { if (p.HasExited) { Invalidate(); return true; } } catch { return true; }
                await Task.Delay(200);
            }
            return false;
        }

        private static IntPtr[] TopWindows(int pid)
        {
            var list = new System.Collections.Generic.List<IntPtr>();
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var wp);
                if (wp == (uint)pid) list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list.ToArray();
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
    }
}
