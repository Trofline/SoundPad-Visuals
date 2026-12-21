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

                // 1) Tabelle über GridPattern lesen (Soundpad nutzt eine Windows-Listenansicht mit Spalten)
                var gridCond = new PropertyCondition(AutomationElement.IsGridPatternAvailableProperty, true);
                foreach (AutomationElement grid in root.FindAll(TreeScope.Descendants, gridCond))
                {
                    if (!grid.TryGetCurrentPattern(GridPattern.Pattern, out var gp)) continue;
                    var g = (GridPattern)gp;
                    int rowsN = g.Current.RowCount, colsN = g.Current.ColumnCount;
                    var headers = ColumnHeaders(grid, colsN);
                    diag?.AppendLine($"Grid: {grid.Current.ClassName} {rowsN}x{colsN} Spalten: {string.Join(" | ", headers)}");
                    if (rowsN == 0 || colsN < 2) continue;

                    int hotCol = headers.FindIndex(h => h.Contains("Hotkey", StringComparison.OrdinalIgnoreCase)
                                                        || h.Contains("Taste", StringComparison.OrdinalIgnoreCase)
                                                        || h.Contains("Tastenk", StringComparison.OrdinalIgnoreCase));
                    int idxCol = headers.FindIndex(h => h.StartsWith("Ind", StringComparison.OrdinalIgnoreCase) || h == "#" || h.StartsWith("Nr", StringComparison.OrdinalIgnoreCase));
                    if (idxCol < 0) idxCol = 0;
                    int filledRows = 0;

                    for (int r = 0; r < rowsN; r++)
                    {
                        var cells = new List<string>();
                        for (int c = 0; c < colsN; c++)
                        {
                            try { cells.Add(g.GetItem(r, c)?.Current.Name ?? string.Empty); }
                            catch { cells.Add(string.Empty); }
                        }
                        if (r < 40) diag?.AppendLine("  " + string.Join(" | ", cells));
                        if (cells.Count(c => c.Trim().Length > 0) >= 2) filledRows++;

                        if (!int.TryParse(cells[idxCol].Trim(), out var index)) index = r + 1;
                        string hk = hotCol >= 0 ? cells[hotCol] : cells.Skip(1).LastOrDefault(SoundpadHotkeyText.IsHotkey) ?? string.Empty;
                        result[index] = SoundpadHotkeyText.IsHotkey(hk) ? SoundpadHotkeyText.ToGerman(hk) : string.Empty;
                    }

                    // Nur verwenden, wenn die Tabelle wirklich Spalteninhalte liefert
                    bool hasCells = (hotCol >= 0 && filledRows >= rowsN / 2) || result.Values.Any(v => v.Length > 0);
                    if (!hasCells) result.Clear();
                    if (result.Count > 0) break;
                }

                // 2) Diagnose: wie sieht eine Zeile in der rohen Baumansicht aus?
                if (diag != null)
                {
                    var rowCond = new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                    var first = root.FindFirst(TreeScope.Descendants, rowCond);
                    if (first != null)
                    {
                        diag.AppendLine($"Erste Zeile: '{first.Current.Name}' Klasse={first.Current.ClassName} Patterns={string.Join(",", first.GetSupportedPatterns().Select(p => p.ProgrammaticName))}");
                        var walker = TreeWalker.RawViewWalker;
                        for (var c = walker.GetFirstChild(first); c != null; c = walker.GetNextSibling(c))
                            diag.AppendLine($"  Kind: {c.Current.ControlType.ProgrammaticName} '{c.Current.Name}'");
                    }
                    var parent = first != null ? TreeWalker.RawViewWalker.GetParent(first) : null;
                    if (parent != null)
                        diag.AppendLine($"Liste: Klasse={parent.Current.ClassName} Patterns={string.Join(",", parent.GetSupportedPatterns().Select(p => p.ProgrammaticName))}");
                }

                if (diag != null)
                {
                    diag.Insert(0, $"Soundpad-Fenster: {Title(hwnd)}  Gefunden: {result.Count}\n");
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

        private static List<string> ColumnHeaders(AutomationElement grid, int cols)
        {
            var names = new List<string>();
            try
            {
                if (grid.TryGetCurrentPattern(TablePattern.Pattern, out var tp))
                    names.AddRange(((TablePattern)tp).Current.GetColumnHeaders().Select(h => h.Current.Name ?? string.Empty));
            }
            catch { }
            if (names.Count == 0)
            {
                var header = grid.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Header));
                if (header != null)
                    foreach (AutomationElement h in header.FindAll(TreeScope.Children, Condition.TrueCondition))
                        names.Add(h.Current.Name ?? string.Empty);
            }
            while (names.Count < cols) names.Add(string.Empty);
            return names;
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
