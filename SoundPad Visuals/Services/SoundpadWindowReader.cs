using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals.Services
{
    /// <summary>
    /// Liest die Tastenkürzel direkt aus dem geöffneten Soundpad-Fenster (Spalte "Hotkey"), über die
    /// Windows-Bedienungshilfen-Schnittstelle (UI Automation). So erkennt das Overlay neue Tasten sofort,
    /// auch bevor Soundpad sie beim Beenden in die Registry schreibt.
    /// </summary>
    public static class SoundpadWindowReader
    {
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        /// <summary>Soundpad-Listenposition (1-basiert) → Tastentext, oder null, wenn das Fenster nicht lesbar ist.</summary>
        public static Dictionary<int, string>? ReadHotkeys(bool writeDiagnostics = false)
        {
            try
            {
                var hwnd = FindMainWindow();
                if (hwnd == IntPtr.Zero) return null;

                var root = AutomationElement.FromHandle(hwnd);
                var diag = writeDiagnostics ? new StringBuilder() : null;
                var result = new Dictionary<int, string>();

                // Zeilen der Soundliste: DataItem (Grid/ListView) oder ListItem
                var rowCond = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                var rows = root.FindAll(TreeScope.Descendants, rowCond);

                foreach (AutomationElement row in rows)
                {
                    var texts = CellTexts(row);
                    diag?.AppendLine(string.Join(" | ", texts));

                    // Erste Zahl = Index, Text der wie eine Taste aussieht = Hotkey
                    int? index = null;
                    foreach (var t in texts)
                        if (int.TryParse(t.Trim(), out var n) && n > 0) { index = n; break; }
                    if (index == null) continue;

                    var hk = texts.Skip(1).LastOrDefault(SoundpadHotkeyText.IsHotkey);
                    result[index.Value] = hk != null ? SoundpadHotkeyText.ToGerman(hk) : string.Empty;
                }

                if (diag != null)
                {
                    diag.Insert(0, $"Soundpad-Fenster: {Title(hwnd)}  Zeilen: {rows.Count}\n");
                    Directory.CreateDirectory(AppSettings.DataDir);
                    File.WriteAllText(Path.Combine(AppSettings.DataDir, "soundpad-window.txt"), diag.ToString());
                }

                return result.Count > 0 ? result : null;
            }
            catch (Exception ex)
            {
                if (writeDiagnostics)
                {
                    try { File.WriteAllText(Path.Combine(AppSettings.DataDir, "soundpad-window.txt"), ex.ToString()); } catch { }
                }
                return null;
            }
        }

        private static List<string> CellTexts(AutomationElement row)
        {
            var list = new List<string>();
            var name = row.Current.Name;
            if (!string.IsNullOrWhiteSpace(name)) list.Add(name);

            foreach (AutomationElement child in row.FindAll(TreeScope.Children, Condition.TrueCondition))
            {
                string t = child.Current.Name;
                if (string.IsNullOrEmpty(t) && child.TryGetCurrentPattern(ValuePattern.Pattern, out var vp))
                    t = ((ValuePattern)vp).Current.Value;
                list.Add(t ?? string.Empty);
            }
            return list;
        }

        private static IntPtr FindMainWindow()
        {
            var pids = Process.GetProcessesByName("Soundpad").Select(p => (uint)p.Id).ToHashSet();
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (pids.Contains(pid) && Title(h).StartsWith("Soundpad", StringComparison.OrdinalIgnoreCase))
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
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
