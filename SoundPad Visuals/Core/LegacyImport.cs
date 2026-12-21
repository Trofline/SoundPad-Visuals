using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SoundPad_Visuals.Core
{
    /// <summary>
    /// Übernimmt die Beschriftungen der alten Version (sounds.txt + hotkeys.txt),
    /// damit beim Update nichts verloren geht.
    /// </summary>
    public static class LegacyImport
    {
        /// <summary>Liefert Soundname → eigene Beschriftung. Automatisch erzeugte Zahlen (1, 2, 3 …) werden ignoriert.</summary>
        public static Dictionary<string, string> Read(string soundsFile, string hotkeysFile, int perPage = 10)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(soundsFile) || !File.Exists(hotkeysFile)) return result;

            var sounds = File.ReadAllLines(soundsFile).ToList();
            int page = 0;

            foreach (var raw in File.ReadAllLines(hotkeysFile))
            {
                var line = raw.Trim();
                if (line.StartsWith("[Page", StringComparison.OrdinalIgnoreCase))
                {
                    var num = line.Substring(5).TrimEnd(']');
                    page = int.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 0;
                    continue;
                }

                int eq = line.IndexOf('=');
                if (page <= 0 || eq < 0) continue;

                // "Sound 3=Strg+1" (Beschriftung darf selbst '=' enthalten)
                var left = line.Substring(0, eq).Trim();
                var label = line.Substring(eq + 1).Trim();
                var slotText = left.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
                if (!int.TryParse(slotText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot)) continue;

                int index = (page - 1) * perPage + slot; // 1-basiert
                if (string.IsNullOrWhiteSpace(label) || label == index.ToString(CultureInfo.InvariantCulture)) continue;
                if (index < 1 || index > sounds.Count) continue;

                var name = sounds[index - 1].Trim();
                if (name.Length > 0) result[name] = label;
            }
            return result;
        }
    }
}
