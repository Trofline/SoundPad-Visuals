using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SoundPad_Visuals.Core
{
    /// <summary>Übersetzt Soundpads Tastentext (z. B. "Ctrl+Alt+Shift+O", "Alt+Num5") in die deutsche Schreibweise des Overlays.</summary>
    public static class SoundpadHotkeyText
    {
        private static readonly Dictionary<string, string> Words = new(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Ctrl"] = "Strg", ["Control"] = "Strg", ["Strg"] = "Strg",
            ["Shift"] = "Umschalt", ["Umschalt"] = "Umschalt",
            ["Alt"] = "Alt", ["Win"] = "Win", ["Windows"] = "Win",
            ["Space"] = "Leertaste", ["Enter"] = "Enter", ["Return"] = "Enter", ["Escape"] = "Esc", ["Esc"] = "Esc",
            ["Delete"] = "Entf", ["Del"] = "Entf", ["Insert"] = "Einfg", ["Ins"] = "Einfg", ["Home"] = "Pos1", ["End"] = "Ende",
            ["PageUp"] = "Bild auf", ["PageDown"] = "Bild ab", ["Pgup"] = "Bild auf", ["Pgdn"] = "Bild ab",
            ["Left"] = "Links", ["Right"] = "Rechts", ["Up"] = "Hoch", ["Down"] = "Runter",
            ["Back"] = "Rücktaste", ["Backspace"] = "Rücktaste", ["Tab"] = "Tab", ["Pause"] = "Pause",
        };

        private static readonly Regex Num = new(@"^Num(?:pad)?\s*(\S+)$", RegexOptions.IgnoreCase);
        private static readonly Regex LooksLikeKey = new(@"^(?:(?:Ctrl|Control|Alt|Shift|Win|Strg|Umschalt)\+)*\S{1,12}$", RegexOptions.IgnoreCase);

        /// <summary>Ist der Text plausibel eine Tastenkombination (und nicht z. B. ein Dateiname)?</summary>
        public static bool IsHotkey(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var t = text.Trim();
            if (t.Contains('.') || t.Contains(':') || t.Length > 40) return false; // Dateiname, Dauer
            if (int.TryParse(t, out _)) return false;                               // Index
            if (t.Contains('+') && t.Length > 1) return true;                      // "Ctrl+F1", "Num+" usw.
            return Regex.IsMatch(t, @"^(F\d{1,2}|Num\s?\S+|Mouse\s?\d|XButton\d|Pause|Insert|Home|End|Delete|Page(Up|Down))$", RegexOptions.IgnoreCase);
        }

        public static string ToGerman(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var t = text.Trim();
            string? lastKey = null;
            if (t.EndsWith('+'))
            {
                // Die Plus-Taste selbst: "Ctrl++" (Strg + +) oder "Num+" (Num +)
                var rest = t[..^1];
                if (rest.Length == 0 || rest.EndsWith('+')) { lastKey = "+"; t = rest.TrimEnd('+'); }
                else
                {
                    int cut = rest.LastIndexOf('+');
                    lastKey = (cut >= 0 ? rest[(cut + 1)..] : rest) + "+";
                    t = cut >= 0 ? rest[..cut] : string.Empty;
                }
            }

            var tokens = t.Split('+', System.StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
            if (lastKey != null) tokens.Add(lastKey);

            return string.Join(" + ", tokens.Select(Translate));
        }

        private static string Translate(string token)
        {
            if (Words.TryGetValue(token, out var w)) return w;
            var m = Num.Match(token);
            if (m.Success) return $"Num {m.Groups[1].Value}";
            if (token.Equals("Num+", System.StringComparison.OrdinalIgnoreCase)) return "Num +";
            return token;
        }
    }
}
