using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoundPad_Visuals.Core
{
    public enum SourceMode { Soundpad, Folder }
    public enum SortMode { Soundpad, Name, MostPlayed, Hotkey }

    /// <summary>Globale Tastenkombination (Modifier-Bitmaske wie RegisterHotKey + Virtual-Key).</summary>
    public sealed class HotkeySetting
    {
        public int Modifiers { get; set; }
        public int Key { get; set; }

        public HotkeySetting() { }
        public HotkeySetting(int modifiers, int key) { Modifiers = modifiers; Key = key; }

        [JsonIgnore] public bool IsSet => Key > 0;
        public override string ToString() => IsSet ? KeyNames.Format(Modifiers, Key) : "Keine";
    }

    /// <summary>Alle Einstellungen des Overlays. Wird als JSON in %AppData%\SoundOverlay\settings.json gespeichert.</summary>
    public sealed class AppSettings
    {
        public SourceMode Source { get; set; } = SourceMode.Soundpad;
        /// <summary>Leer = automatisch %AppData%\Leppsoft\soundlist.spl.</summary>
        public string SoundlistPath { get; set; } = string.Empty;
        public string FolderPath { get; set; } = string.Empty;
        public bool FolderRecursive { get; set; } = true;
        /// <summary>Wenn Soundpad läuft, die Liste live über die Remote-Schnittstelle holen.</summary>
        public bool UseLiveConnection { get; set; } = true;
        /// <summary>Beim Aktualisieren Soundpad neu starten, damit frisch gesetzte Soundpad-Tasten gelesen werden können.</summary>
        public bool RestartSoundpadOnRefresh { get; set; }
        /// <summary>Zuletzt gesehener Pfad zu Soundpad.exe (zum Neustarten).</summary>
        public string SoundpadExePath { get; set; } = string.Empty;
        /// <summary>Sanfte Ein-/Ausblend- und Seitenwechsel-Animationen.</summary>
        public bool Animations { get; set; } = true;

        public double Left { get; set; } = double.NaN;
        public double Top { get; set; } = double.NaN;
        public double Width { get; set; } = 300;
        public double Height { get; set; } = 440;

        public double Opacity { get; set; } = 0.85;
        public double FontSize { get; set; } = 13;
        public bool Compact { get; set; }
        public bool OnlyWithHotkey { get; set; }
        public bool ShowIndex { get; set; }
        public bool ShowDuration { get; set; }
        public bool GroupByCategory { get; set; }
        public SortMode Sort { get; set; } = SortMode.Soundpad;
        public bool ClickToPlay { get; set; } = true;
        public bool Locked { get; set; }
        public bool Topmost { get; set; } = true;
        public bool StartHidden { get; set; }
        public bool ShowTrayIcon { get; set; } = true;

        public HotkeySetting ToggleOverlay { get; set; } = new(KeyNames.ModControl, 0x60); // Strg+Num 0
        public HotkeySetting FocusSearch { get; set; } = new(KeyNames.ModControl | KeyNames.ModAlt, 0x46);   // Strg+Alt+F
        public HotkeySetting StopSound { get; set; } = new();
        /// <summary>Ziffernblock-Steuerung, nur solange das Overlay sichtbar ist: Num 0 = ausblenden, Num 1–9 = Seite.</summary>
        public bool LegacyNumpadControl { get; set; } = true;
        public int SoundsPerPage { get; set; } = 10;

        public Dictionary<string, string> CustomLabels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Favorites { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Im Overlay festgelegte Tasten pro Sound (Schlüssel = Dateipfad).</summary>
        public Dictionary<string, HotkeySetting> SoundHotkeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool LegacyImported { get; set; }
        /// <summary>Version des Einstellungsformats, um neue Standardwerte einmalig zu übernehmen.</summary>
        public int SettingsVersion { get; set; } = CurrentVersion;
        public const int CurrentVersion = 3;

        // ---------- Laden / Speichern ----------

        public static string DataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundOverlay");

        public static string FilePath => Path.Combine(DataDir, "settings.json");

        /// <summary>Tiefe Kopie (z. B. für den Einstellungsdialog, damit "Abbrechen" nichts verändert).</summary>
        public AppSettings Clone()
            => (JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, JsonOptions), JsonOptions) ?? new AppSettings()).Normalize();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        public static AppSettings Load() => Load(FilePath);

        public static AppSettings Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (s != null)
                    {
                        if (!json.Contains("\"SettingsVersion\"", StringComparison.Ordinal)) s.SettingsVersion = 1; // Datei aus v2.0
                        return s.Normalize();
                    }
                }
            }
            catch
            {
                // Kaputte Datei: sichern und mit Standardwerten starten, statt abzustürzen.
                try { File.Copy(path, path + ".broken", true); } catch { }
            }
            return new AppSettings().Normalize();
        }

        public void Save() => Save(FilePath);

        public void Save(string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tmp, path, true); // atomar, damit beim Absturz nichts halb geschrieben wird
        }

        private AppSettings Normalize()
        {
            CustomLabels = new Dictionary<string, string>(CustomLabels ?? new(), StringComparer.OrdinalIgnoreCase);
            Favorites = new HashSet<string>(Favorites ?? new(), StringComparer.OrdinalIgnoreCase);
            SoundHotkeys = new Dictionary<string, HotkeySetting>(SoundHotkeys ?? new(), StringComparer.OrdinalIgnoreCase);
            if (SettingsVersion < 2)
            {
                // v2: schlichteres Overlay als Standard
                ShowIndex = false;
                ShowDuration = false;
                Width = 300;
                Height = 440;
                Opacity = 0.85;
                Sort = SortMode.Soundpad;
            }
            if (SettingsVersion < 3)
            {
                // v3: Ziffernblock-Steuerung als Standard, Strg+Num 0 blendet ein
                if (ToggleOverlay == null || (ToggleOverlay.Modifiers == (KeyNames.ModControl | KeyNames.ModAlt) && ToggleOverlay.Key == 0x53))
                    ToggleOverlay = new HotkeySetting(KeyNames.ModControl, 0x60);
                LegacyNumpadControl = true;
                SettingsVersion = 3;
            }
            ToggleOverlay ??= new();
            FocusSearch ??= new();
            StopSound ??= new();
            Opacity = Math.Clamp(double.IsNaN(Opacity) ? 0.85 : Opacity, 0.3, 1.0);
            FontSize = Math.Clamp(double.IsNaN(FontSize) ? 13 : FontSize, 9, 24);
            Width = double.IsNaN(Width) ? 300 : Math.Max(200, Width);
            Height = double.IsNaN(Height) ? 440 : Math.Max(140, Height);
            SoundsPerPage = Math.Clamp(SoundsPerPage, 1, 100);
            return this;
        }
    }
}
