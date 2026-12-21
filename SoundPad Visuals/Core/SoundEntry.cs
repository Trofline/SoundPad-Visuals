using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SoundPad_Visuals.Core
{
    /// <summary>Ein Sound aus der Soundpad-Liste (oder aus einem gescannten Ordner).</summary>
    public sealed class SoundEntry : INotifyPropertyChanged
    {
        /// <summary>Position in der Soundpad-Liste (1-basiert). Wird zum Abspielen über Soundpad benutzt.</summary>
        public int Index { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string Duration { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        /// <summary>Gruppenname in der Liste.</summary>
        public string CategoryDisplay => string.IsNullOrWhiteSpace(Category) ? "Ohne Kategorie" : Category;
        public int PlayCount { get; set; }

        /// <summary>Tastenkürzel wie in Soundpad hinterlegt (leer, wenn keins gesetzt ist).</summary>
        public int HotkeyModifiers { get; set; }
        public int HotkeyKey { get; set; }
        /// <summary>Taste, wie sie gerade live im Soundpad-Fenster steht (hat Vorrang, weil am aktuellsten).</summary>
        public string LiveHotkeyText { get; set; } = string.Empty;
        public string SoundpadHotkey => !string.IsNullOrWhiteSpace(LiveHotkeyText) ? LiveHotkeyText : KeyNames.Format(HotkeyModifiers, HotkeyKey);

        private string _customLabel = string.Empty;
        /// <summary>Eigene Beschriftung, die der Nutzer im Overlay vergeben hat (überschreibt die Soundpad-Taste).</summary>
        public string CustomLabel
        {
            get => _customLabel;
            set
            {
                if (_customLabel == value) return;
                _customLabel = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayHotkey));
                OnPropertyChanged(nameof(HasHotkey));
                OnPropertyChanged(nameof(IsCustom));
            }
        }

        private int _overlayModifiers;
        private int _overlayKey;
        /// <summary>Tastenkürzel, das im Overlay festgelegt wurde (spielt den Sound über Soundpad ab).</summary>
        public int OverlayHotkeyModifiers => _overlayModifiers;
        public int OverlayHotkeyKey => _overlayKey;
        public string OverlayHotkey => KeyNames.Format(_overlayModifiers, _overlayKey);

        public void SetOverlayHotkey(int modifiers, int key)
        {
            _overlayModifiers = key > 0 ? modifiers : 0;
            _overlayKey = Math.Max(0, key);
            OnPropertyChanged(nameof(OverlayHotkey));
            OnPropertyChanged(nameof(DisplayHotkey));
            OnPropertyChanged(nameof(HasHotkey));
            OnPropertyChanged(nameof(IsCustom));
        }

        /// <summary>Was in der Tastenkappe steht: eigene Beschriftung › Overlay-Taste › Soundpad-Taste.</summary>
        public string DisplayHotkey =>
            !string.IsNullOrWhiteSpace(CustomLabel) ? CustomLabel
            : _overlayKey > 0 ? OverlayHotkey
            : SoundpadHotkey;
        public bool HasHotkey => !string.IsNullOrWhiteSpace(DisplayHotkey);
        public bool IsCustom => !string.IsNullOrWhiteSpace(CustomLabel) || _overlayKey > 0;

        /// <summary>Schlüssel, unter dem eigene Beschriftungen gespeichert werden.</summary>
        public string Key => !string.IsNullOrEmpty(Url) ? Url.ToLowerInvariant() : Title.ToLowerInvariant();

        private bool _isFavorite;
        public bool IsFavorite
        {
            get => _isFavorite;
            set { if (_isFavorite != value) { _isFavorite = value; OnPropertyChanged(); } }
        }

        private bool _isPlaying;
        /// <summary>Kurzes Aufleuchten nach dem Abspielen.</summary>
        public bool IsPlaying
        {
            get => _isPlaying;
            set { if (_isPlaying != value) { _isPlaying = value; OnPropertyChanged(); } }
        }

        /// <summary>Zweite Zeile im Overlay: Kategorie · Dauer · Abspielzähler.</summary>
        public string Meta
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>(3);
                if (!string.IsNullOrWhiteSpace(Category)) parts.Add(Category);
                if (!string.IsNullOrWhiteSpace(Duration)) parts.Add(Duration);
                if (PlayCount > 0) parts.Add($"{PlayCount}× gespielt");
                return string.Join("  ·  ", parts);
            }
        }

        public string SearchText => $"{Title} {Artist} {Category} {DisplayHotkey} {Index}";

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
