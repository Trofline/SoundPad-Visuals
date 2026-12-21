using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals.Services
{
    public sealed class LoadResult
    {
        public List<SoundEntry> Sounds { get; init; } = new();
        public string Source { get; init; } = string.Empty;
        public bool IsLive { get; init; }
        public string? Error { get; init; }
    }

    /// <summary>Lädt die Sounds – bevorzugt direkt aus Soundpad, sonst aus der gespeicherten Liste oder einem Ordner.</summary>
    public static class SoundLibrary
    {
        public static string DefaultSoundlistPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Leppsoft", "soundlist.spl");

        /// <summary>Die von Soundpad zuletzt gespeicherte Liste (falls vorhanden), wird ebenfalls überwacht.</summary>
        public static string? LinkedListPath { get; private set; }

        public static string ResolveSoundlistPath(AppSettings s) =>
            string.IsNullOrWhiteSpace(s.SoundlistPath) ? DefaultSoundlistPath : s.SoundlistPath;

        public static async Task<LoadResult> LoadAsync(AppSettings settings)
        {
            try
            {
                if (settings.Source == SourceMode.Folder)
                    return await Task.Run(() => LoadFolder(settings));

                return await LoadSoundpadAsync(settings);
            }
            catch (Exception ex)
            {
                return new LoadResult { Error = ex.Message, Source = "Fehler" };
            }
        }

        private static LoadResult LoadFolder(AppSettings s)
        {
            if (string.IsNullOrWhiteSpace(s.FolderPath) || !Directory.Exists(s.FolderPath))
                return new LoadResult { Error = "Kein Sound-Ordner ausgewählt.", Source = "Ordner" };

            var list = SoundlistParser.FromFolder(s.FolderPath, s.FolderRecursive);
            return new LoadResult { Sounds = list, Source = "Ordner" };
        }

        private static async Task<LoadResult> LoadSoundpadAsync(AppSettings s)
        {
            var path = ResolveSoundlistPath(s);

            // 1) Gespeicherte Liste lesen (enthält die Tastenkürzel)
            List<SoundEntry> fromFile = new();
            string? fileError = null;
            if (File.Exists(path))
            {
                try
                {
                    var xml = await ReadSharedAsync(path);
                    fromFile = SoundlistParser.Parse(xml);

                    // Zusätzlich die verknüpfte Liste (z. B. Documents\...\Edited.spl) lesen: Dort landen die
                    // Tastenkürzel, wenn man in Soundpad Strg+S drückt. Die neuere Datei gewinnt.
                    var linked = SoundlistParser.GetLinkedListPath(xml);
                    if (!string.IsNullOrWhiteSpace(linked) && File.Exists(linked)
                        && !string.Equals(Path.GetFullPath(linked), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                    {
                        LinkedListPath = linked;
                        var linkedSounds = SoundlistParser.Parse(await ReadSharedAsync(linked));
                        bool linkedNewer = File.GetLastWriteTimeUtc(linked) > File.GetLastWriteTimeUtc(path);
                        MergeHotkeys(fromFile, linkedSounds, overwrite: linkedNewer);
                    }
                    else
                    {
                        LinkedListPath = null;
                    }
                }
                catch (Exception ex) { fileError = $"Soundliste konnte nicht gelesen werden: {ex.Message}"; }
            }

            // 2) Wenn Soundpad läuft: aktuelle Liste live abfragen (enthält auch noch nicht gespeicherte Änderungen)
            List<SoundEntry>? live = null;
            if (s.UseLiveConnection)
            {
                var xml = await SoundpadRemote.GetSoundlistAsync();
                if (xml != null)
                {
                    try { live = SoundlistParser.Parse(xml); } catch { live = null; }
                }
            }

            List<SoundEntry> result;
            bool isLive = false;
            if (live != null && live.Count > 0)
            {
                MergeHotkeys(live, fromFile);
                result = live;
                isLive = true;
            }
            else
            {
                result = fromFile;
            }

            // Tastenkürzel neuerer Soundpad-Versionen stehen in der Registry
            SoundpadHotkeyMap.Apply(result, SoundpadHotkeyMap.Parse(SoundpadRegistry.ReadSameHotkeys()));

            // Am aktuellsten: was gerade im offenen Soundpad-Fenster in der Spalte "Hotkey" steht
            if (SoundpadRemote.IsRunning)
            {
                bool diag = !_diagnosticsWritten;
                _diagnosticsWritten = true;
                var window = await Task.Run(() => SoundpadWindowReader.ReadHotkeys(diag));
                ApplyWindowHotkeys(result, window);
                LastWindowSignature = WindowSignature(window);
            }

            ApplyStats(result, Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, "stats.spl"));

            if (result.Count == 0)
            {
                string err = fileError
                    ?? (File.Exists(path)
                        ? "Deine Soundpad-Liste ist leer."
                        : "Soundpad-Liste nicht gefunden. Ist Soundpad installiert? Du kannst in den Einstellungen auch einen Ordner wählen.");
                return new LoadResult { Error = err, Source = "Soundpad" };
            }

            return new LoadResult { Sounds = result, IsLive = isLive, Source = isLive ? "Soundpad live" : "Soundpad-Liste" };
        }

        private static bool _diagnosticsWritten;

        /// <summary>Stand des Soundpad-Fensters beim letzten Laden (zum Erkennen von Änderungen).</summary>
        public static string LastWindowSignature { get; private set; } = string.Empty;

        public static string WindowSignature(Dictionary<int, string>? map)
            => map == null ? string.Empty : string.Join("|", map.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}"));

        public static void ApplyWindowHotkeys(List<SoundEntry> sounds, Dictionary<int, string>? map)
        {
            if (map == null) return;
            foreach (var s in sounds)
            {
                if (!map.TryGetValue(s.Index, out var text)) continue;
                if (string.IsNullOrWhiteSpace(text))
                {
                    // In Soundpad entfernt
                    s.HotkeyKey = 0;
                    s.HotkeyModifiers = 0;
                    s.LiveHotkeyText = string.Empty;
                }
                else
                {
                    s.LiveHotkeyText = text;
                }
            }
        }

        /// <summary>Überträgt Tastenkürzel und Kategorien aus der Datei auf die Live-Liste (Abgleich über Pfad, sonst Titel).</summary>
        public static void MergeHotkeys(List<SoundEntry> target, List<SoundEntry> source, bool overwrite = false)
        {
            var byUrl = source.Where(x => !string.IsNullOrEmpty(x.Url))
                              .GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase)
                              .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var byTitle = source.GroupBy(x => x.Title, StringComparer.OrdinalIgnoreCase)
                                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var t in target)
            {
                if ((!string.IsNullOrEmpty(t.Url) && byUrl.TryGetValue(t.Url, out var src)) || byTitle.TryGetValue(t.Title, out src))
                {
                    if (t.HotkeyKey == 0 || (overwrite && src.HotkeyKey != 0) || (overwrite && src.HotkeyKey == 0))
                    {
                        t.HotkeyKey = src.HotkeyKey;
                        t.HotkeyModifiers = src.HotkeyModifiers;
                    }
                    if (string.IsNullOrEmpty(t.Category)) t.Category = src.Category;
                    if (string.IsNullOrEmpty(t.Hash)) t.Hash = src.Hash;
                }
            }
        }

        private static void ApplyStats(List<SoundEntry> sounds, string statsPath)
        {
            if (!File.Exists(statsPath)) return;
            try
            {
                var stats = SoundlistParser.ParseStats(File.ReadAllText(statsPath));
                foreach (var s in sounds)
                    if (s.PlayCount == 0 && !string.IsNullOrEmpty(s.Hash) && stats.TryGetValue(s.Hash, out var c))
                        s.PlayCount = c;
            }
            catch { /* Statistik ist optional */ }
        }

        /// <summary>Liest eine Datei, auch wenn Soundpad sie gerade geöffnet hat.</summary>
        private static async Task<string> ReadSharedAsync(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(fs);
                    return await reader.ReadToEndAsync();
                }
                catch (IOException) when (attempt < 4)
                {
                    await Task.Delay(150);
                }
            }
        }
    }
}
