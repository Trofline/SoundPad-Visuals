using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace SoundPad_Visuals.Core
{
    /// <summary>
    /// Liest Soundpad-Listen (soundlist.spl / *.spl, sowie die XML-Antwort von GetSoundlist() der Remote-Schnittstelle).
    ///
    /// Format (Auszug):
    /// &lt;Soundlist&gt;
    ///   &lt;Sound hash=".." url="C:\..\x.mp3" artist="" title="x" duration="0:03" addedOn=".." keyModifiers="2" key="112"/&gt;
    ///   &lt;Categories&gt;&lt;Category name="Memes"&gt;&lt;Sound id="1"/&gt;&lt;/Category&gt;&lt;/Categories&gt;
    /// &lt;/Soundlist&gt;
    /// </summary>
    public static class SoundlistParser
    {
        public static readonly string[] AudioExtensions =
            { ".wav", ".mp3", ".m4a", ".aac", ".mp4", ".ogg", ".flac", ".wma", ".opus", ".aiff", ".webm" };

        public static List<SoundEntry> Parse(string xml)
        {
            var doc = XDocument.Parse(xml);
            var root = doc.Root ?? throw new FormatException("Leere Soundliste");

            var result = new List<SoundEntry>();
            int position = 0;
            foreach (var el in root.Elements().Where(e => e.Name.LocalName == "Sound"))
            {
                position++;
                var url = Attr(el, "url");
                var title = Attr(el, "title");
                if (string.IsNullOrWhiteSpace(title))
                    title = SafeFileName(url);

                var entry = new SoundEntry
                {
                    Index = IntAttr(el, "index") is int idx && idx > 0 ? idx : position,
                    Title = title,
                    Url = url,
                    Artist = Attr(el, "artist"),
                    Duration = Attr(el, "duration"),
                    Hash = Attr(el, "hash"),
                    PlayCount = IntAttr(el, "playCount") ?? 0,
                    HotkeyKey = IntAttr(el, "key") ?? 0,
                    HotkeyModifiers = IntAttr(el, "keyModifiers") ?? 0,
                };
                result.Add(entry);
            }

            ApplyCategories(root, result);
            return result;
        }

        /// <summary>
        /// Soundpads Autosave-Datei (soundlist.spl) verweist im Wurzelelement per url="…" auf die zuletzt
        /// geöffnete/gespeicherte Liste. Liefert diesen Pfad oder einen leeren String.
        /// </summary>
        public static string GetLinkedListPath(string xml)
        {
            try
            {
                var root = XDocument.Parse(xml).Root;
                return root == null ? string.Empty : Attr(root, "url");
            }
            catch { return string.Empty; }
        }

        /// <summary>Ordnet Sounds ihren Kategorien zu (Kategorie-Elemente verweisen per id auf den Listenindex).</summary>
        private static void ApplyCategories(XElement root, List<SoundEntry> sounds)
        {
            var categories = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Categories");
            if (categories == null) return;

            var byIndex = sounds.ToDictionary(s => s.Index);
            foreach (var cat in categories.Descendants().Where(e => e.Name.LocalName == "Category"))
            {
                var name = Attr(cat, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;

                foreach (var s in cat.Elements().Where(e => e.Name.LocalName == "Sound"))
                {
                    var id = IntAttr(s, "id");
                    if (id is int i && byIndex.TryGetValue(i, out var entry) && string.IsNullOrEmpty(entry.Category))
                        entry.Category = name;
                }
            }
        }

        /// <summary>Liest stats.spl (Abspielzähler pro Sound-Hash).</summary>
        public static Dictionary<string, int> ParseStats(string xml)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var root = XDocument.Parse(xml).Root;
            if (root == null) return result;

            foreach (var el in root.Elements().Where(e => e.Name.LocalName == "Sound"))
            {
                var hash = Attr(el, "hash");
                if (string.IsNullOrEmpty(hash)) continue;
                result[hash] = IntAttr(el, "playCount") ?? 0;
            }
            return result;
        }

        /// <summary>Fallback: Alle Audiodateien eines Ordners als Liste (wie die alte "Scan Folder"-Funktion).</summary>
        public static List<SoundEntry> FromFolder(string folder, bool recursive)
        {
            var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var files = Directory.EnumerateFiles(folder, "*.*", option)
                .Where(f => AudioExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            var list = new List<SoundEntry>();
            for (int i = 0; i < files.Count; i++)
            {
                var rel = Path.GetRelativePath(folder, Path.GetDirectoryName(files[i]) ?? folder);
                list.Add(new SoundEntry
                {
                    Index = i + 1,
                    Title = Path.GetFileNameWithoutExtension(files[i]),
                    Url = files[i],
                    Category = rel == "." ? string.Empty : rel,
                });
            }
            return list;
        }

        private static string Attr(XElement el, string name)
            => el.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value ?? string.Empty;

        private static int? IntAttr(XElement el, string name)
            => int.TryParse(Attr(el, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

        private static string SafeFileName(string path)
        {
            try { return Path.GetFileNameWithoutExtension(path); }
            catch { return path; }
        }
    }
}
