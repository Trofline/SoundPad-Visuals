using System.Collections.Generic;
using System.Globalization;

namespace SoundPad_Visuals.Core
{
    /// <summary>
    /// Neuere Soundpad-Versionen speichern Tastenkürzel nicht mehr in der .spl-Liste, sondern in der Registry
    /// (HKCU\Software\Leppsoft\Soundpad\MainFrame, Wert "sameHotkeys"), wenn "gleiche Tastenkürzel erlauben" aktiv ist.
    /// Format: "6:393328|7:65637" = Listenposition (0-basiert) : (Modifier &lt;&lt; 16 | Virtual-Key).
    /// Beispiel: 393328 = 0x6_0070 → Strg+Umschalt (6) + F1 (0x70).
    /// </summary>
    public static class SoundpadHotkeyMap
    {
        public static Dictionary<int, (int Modifiers, int Key)> Parse(string? value)
        {
            var result = new Dictionary<int, (int, int)>();
            if (string.IsNullOrWhiteSpace(value)) return result;

            foreach (var part in value.Split('|', System.StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(':');
                if (kv.Length != 2) continue;
                if (!int.TryParse(kv[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) continue;
                if (!long.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var packed)) continue;

                int vk = (int)(packed & 0xFFFF);
                int mods = (int)((packed >> 16) & 0xFFFF);
                if (index >= 0 && vk > 0) result[index] = (mods, vk);
            }
            return result;
        }

        /// <summary>Trägt die Tasten in die Liste ein (Position 0 = erster Sound der Liste). Tasten aus der Datei haben Vorrang.</summary>
        public static int Apply(IList<SoundEntry> sounds, Dictionary<int, (int Modifiers, int Key)> map)
        {
            int applied = 0;
            for (int i = 0; i < sounds.Count; i++)
            {
                var s = sounds[i];
                int pos = s.Index > 0 ? s.Index - 1 : i;
                if (s.HotkeyKey == 0 && map.TryGetValue(pos, out var hk))
                {
                    s.HotkeyModifiers = hk.Modifiers;
                    s.HotkeyKey = hk.Key;
                    applied++;
                }
            }
            return applied;
        }
    }
}
