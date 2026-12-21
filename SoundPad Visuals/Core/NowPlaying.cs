namespace SoundPad_Visuals.Core
{
    /// <summary>
    /// Soundpad zeigt den gerade laufenden Sound im Fenstertitel an:
    /// "Soundpad [C:\...\Liste.spl] - Eeeee" bzw. "Soundpad - Eeeee". Ohne Wiedergabe fehlt der Teil nach " - ".
    /// </summary>
    public static class NowPlaying
    {
        public static string? FromWindowTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title) || !title.StartsWith("Soundpad", System.StringComparison.OrdinalIgnoreCase))
                return null;

            int start = 0;
            int bracket = title.IndexOf(']');
            if (title.IndexOf('[') >= 0 && bracket > 0) start = bracket + 1;

            int dash = title.IndexOf(" - ", start, System.StringComparison.Ordinal);
            if (dash < 0) return null;

            var name = title[(dash + 3)..].Trim();
            return name.Length > 0 ? name : null;
        }
    }
}
