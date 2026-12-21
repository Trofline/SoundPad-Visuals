using System.Collections.Generic;
using System.Text;

namespace SoundPad_Visuals.Core
{
    /// <summary>
    /// Wandelt Windows Virtual-Key-Codes und Modifier in lesbare Namen um
    /// (z. B. "Strg + Umschalt + F1" oder "Num 5").
    /// Reine Logik ohne WPF-Abhängigkeit, damit sie getestet werden kann.
    /// </summary>
    public static class KeyNames
    {
        // Bitmaske wie bei RegisterHotKey (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8).
        public const int ModAlt = 0x1;
        public const int ModControl = 0x2;
        public const int ModShift = 0x4;
        public const int ModWin = 0x8;

        private static readonly Dictionary<int, string> Names = BuildNames();

        private static Dictionary<int, string> BuildNames()
        {
            var d = new Dictionary<int, string>
            {
                [0x01] = "Linke Maustaste",
                [0x02] = "Rechte Maustaste",
                [0x04] = "Mittlere Maustaste",
                [0x05] = "Maus 4",
                [0x06] = "Maus 5",
                [0x08] = "Rücktaste",
                [0x09] = "Tab",
                [0x0C] = "Num 5 (ohne Num)",
                [0x0D] = "Enter",
                [0x13] = "Pause",
                [0x14] = "Feststell",
                [0x1B] = "Esc",
                [0x20] = "Leertaste",
                [0x21] = "Bild auf",
                [0x22] = "Bild ab",
                [0x23] = "Ende",
                [0x24] = "Pos1",
                [0x25] = "Links",
                [0x26] = "Hoch",
                [0x27] = "Rechts",
                [0x28] = "Runter",
                [0x2C] = "Druck",
                [0x2D] = "Einfg",
                [0x2E] = "Entf",
                [0x5B] = "Win",
                [0x5C] = "Win",
                [0x5D] = "Menü",
                [0x6A] = "Num *",
                [0x6B] = "Num +",
                [0x6C] = "Num Trenn",
                [0x6D] = "Num -",
                [0x6E] = "Num ,",
                [0x6F] = "Num /",
                [0x90] = "Num-Lock",
                [0x91] = "Rollen",
                [0xA0] = "Umschalt",
                [0xA1] = "Umschalt",
                [0xA2] = "Strg",
                [0xA3] = "Strg",
                [0xA4] = "Alt",
                [0xA5] = "Alt Gr",
                [0xAD] = "Stumm",
                [0xAE] = "Leiser",
                [0xAF] = "Lauter",
                [0xB0] = "Nächster Titel",
                [0xB1] = "Vorheriger Titel",
                [0xB2] = "Medien Stopp",
                [0xB3] = "Play/Pause",
                [0xBA] = "Ü",
                [0xBB] = "+",
                [0xBC] = ",",
                [0xBD] = "-",
                [0xBE] = ".",
                [0xBF] = "#",
                [0xC0] = "Ö",
                [0xDB] = "ß",
                [0xDC] = "^",
                [0xDD] = "´",
                [0xDE] = "Ä",
                [0xE2] = "<",
            };

            for (int i = 0; i <= 9; i++) d[0x30 + i] = i.ToString();             // 0-9
            for (int i = 0; i < 26; i++) d[0x41 + i] = ((char)('A' + i)).ToString(); // A-Z
            for (int i = 0; i <= 9; i++) d[0x60 + i] = $"Num {i}";               // Numpad 0-9
            for (int i = 1; i <= 24; i++) d[0x6F + i] = $"F{i}";                 // F1-F24
            return d;
        }

        /// <summary>Name einer einzelnen Taste.</summary>
        public static string KeyName(int vk)
        {
            if (Names.TryGetValue(vk, out var name)) return name;
            return $"Taste {vk}";
        }

        /// <summary>Kombination aus Modifier-Bitmaske und Taste, z. B. "Strg + Alt + F3".</summary>
        public static string Format(int modifiers, int vk)
        {
            if (vk <= 0) return string.Empty;

            var sb = new StringBuilder();
            if ((modifiers & ModControl) != 0) sb.Append("Strg + ");
            if ((modifiers & ModAlt) != 0) sb.Append("Alt + ");
            if ((modifiers & ModShift) != 0) sb.Append("Umschalt + ");
            if ((modifiers & ModWin) != 0) sb.Append("Win + ");
            sb.Append(KeyName(vk));
            return sb.ToString();
        }
    }
}
