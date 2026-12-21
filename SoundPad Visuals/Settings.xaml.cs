using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SoundPad_Visuals.Core;
using SoundPad_Visuals.Services;

namespace SoundPad_Visuals
{
    public partial class SettingsWindow : Window
    {
        /// <summary>Bearbeitete Kopie der Einstellungen (wird nur bei "Speichern" übernommen).</summary>
        public AppSettings Settings { get; }
        public bool SourceChanged { get; private set; }

        private readonly SourceMode _origSource;
        private readonly string _origSoundlist;
        private readonly string _origFolder;
        private readonly bool _origRecursive;
        private readonly bool _origLive;

        public SettingsWindow(AppSettings current)
        {
            InitializeComponent();

            // Tiefe Kopie, damit "Abbrechen" wirklich nichts ändert
            Settings = current.Clone();

            _origSource = Settings.Source;
            _origSoundlist = Settings.SoundlistPath;
            _origFolder = Settings.FolderPath;
            _origRecursive = Settings.FolderRecursive;
            _origLive = Settings.UseLiveConnection;

            LoadIntoControls();
        }

        private void LoadIntoControls()
        {
            var s = Settings;
            SourceBox.SelectedIndex = s.Source == SourceMode.Folder ? 1 : 0;
            LiveBox.IsChecked = s.UseLiveConnection;
            RestartSpBox.IsChecked = s.RestartSoundpadOnRefresh;
            AnimBox.IsChecked = s.Animations;
            RecursiveBox.IsChecked = s.FolderRecursive;

            OpacitySlider.Value = s.Opacity;
            FontSlider.Value = s.FontSize;
            SortBox.SelectedIndex = (int)s.Sort;
            OnlyHotkeyBox.IsChecked = s.OnlyWithHotkey;
            CompactBox.IsChecked = s.Compact;
            IndexBox.IsChecked = s.ShowIndex;
            MetaBox.IsChecked = s.ShowDuration;
            GroupBox.IsChecked = s.GroupByCategory;
            TopmostBox.IsChecked = s.Topmost;

            ClickPlayBox.IsChecked = s.ClickToPlay;
            TrayBox.IsChecked = s.ShowTrayIcon;
            AutostartBox.IsChecked = Autostart.IsEnabled;
            StartHiddenBox.IsChecked = s.StartHidden;

            ToggleKey.Hotkey = s.ToggleOverlay;
            SearchKey.Hotkey = s.FocusSearch;
            StopKey.Hotkey = s.StopSound;
            LegacyBox.IsChecked = s.LegacyNumpadControl;
            PerPageSlider.Value = s.SoundsPerPage;

            UpdateSourceInfo();
            UpdateLabelCount();
        }

        private void UpdateSourceInfo()
        {
            bool folder = SourceBox.SelectedIndex == 1;
            SoundpadPanel.Visibility = folder ? Visibility.Collapsed : Visibility.Visible;
            FolderPanel.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;

            // Soundpad-Erkennung
            var path = SoundLibrary.ResolveSoundlistPath(Settings);
            bool exists = File.Exists(path);
            int count = 0, withKey = 0;
            if (exists)
            {
                try
                {
                    var list = SoundlistParser.Parse(File.ReadAllText(path));
                    SoundpadHotkeyMap.Apply(list, SoundpadHotkeyMap.Parse(SoundpadRegistry.ReadSameHotkeys()));
                    count = list.Count;
                    withKey = list.Count(x => x.HotkeyKey > 0);
                }
                catch { }
            }
            bool running = SoundpadRemote.IsRunning;

            DetectTitle.Text = exists
                ? $"Soundpad-Liste gefunden: {count} Sounds, {withKey} mit Taste"
                : "Keine Soundpad-Liste gefunden";
            DetectDot.Fill = (System.Windows.Media.Brush)FindResource(exists ? "SuccessBrush" : "WarnBrush");
            SoundlistPathText.Text = path + (running ? "\nSoundpad läuft gerade." : "\nSoundpad läuft gerade nicht.");
            ResetSoundlistButton.IsEnabled = !string.IsNullOrWhiteSpace(Settings.SoundlistPath);

            // Ordner
            FolderPathText.Text = string.IsNullOrWhiteSpace(Settings.FolderPath) ? "Kein Ordner ausgewählt" : Settings.FolderPath;
            FolderCountText.Text = string.Empty;
            if (Directory.Exists(Settings.FolderPath))
            {
                try
                {
                    int n = SoundlistParser.FromFolder(Settings.FolderPath, RecursiveBox.IsChecked == true).Count;
                    FolderCountText.Text = $"{n} Sounddateien gefunden";
                }
                catch (Exception ex) { FolderCountText.Text = ex.Message; }
            }
        }

        private void UpdateLabelCount()
        {
            LabelCountText.Text = $"{Settings.CustomLabels.Count} eigene Beschriftungen, {Settings.Favorites.Count} Favoriten gespeichert.";
        }

        private void SourceBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (IsLoaded || SoundpadPanel != null) UpdateSourceInfo();
        }

        private void PickSoundlist_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Soundpad-Liste (*.spl)|*.spl|Alle Dateien (*.*)|*.*",
                InitialDirectory = Path.GetDirectoryName(SoundLibrary.ResolveSoundlistPath(Settings)),
            };
            if (dlg.ShowDialog(this) == true)
            {
                Settings.SoundlistPath = dlg.FileName;
                UpdateSourceInfo();
            }
        }

        private void ResetSoundlist_Click(object sender, RoutedEventArgs e)
        {
            Settings.SoundlistPath = string.Empty;
            UpdateSourceInfo();
        }

        private void PickFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog { FolderName = Settings.FolderPath };
            if (dlg.ShowDialog(this) == true && !string.IsNullOrEmpty(dlg.FolderName))
            {
                Settings.FolderPath = dlg.FolderName;
                UpdateSourceInfo();
            }
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppSettings.DataDir}\"") { UseShellExecute = true });
            }
            catch { }
        }

        private void ClearLabels_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Alle eigenen Beschriftungen und Favoriten löschen?", "Sound Overlay",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Settings.CustomLabels.Clear();
            Settings.Favorites.Clear();
            UpdateLabelCount();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var s = Settings;
            s.Source = SourceBox.SelectedIndex == 1 ? SourceMode.Folder : SourceMode.Soundpad;
            s.UseLiveConnection = LiveBox.IsChecked == true;
            s.RestartSoundpadOnRefresh = RestartSpBox.IsChecked == true;
            s.Animations = AnimBox.IsChecked == true;
            s.FolderRecursive = RecursiveBox.IsChecked == true;

            s.Opacity = OpacitySlider.Value;
            s.FontSize = FontSlider.Value;
            s.Sort = (SortMode)Math.Max(0, SortBox.SelectedIndex);
            s.OnlyWithHotkey = OnlyHotkeyBox.IsChecked == true;
            s.Compact = CompactBox.IsChecked == true;
            s.ShowIndex = IndexBox.IsChecked == true;
            s.ShowDuration = MetaBox.IsChecked == true;
            s.GroupByCategory = GroupBox.IsChecked == true;
            s.Topmost = TopmostBox.IsChecked == true;

            s.ClickToPlay = ClickPlayBox.IsChecked == true;
            s.ShowTrayIcon = TrayBox.IsChecked == true;
            s.StartHidden = StartHiddenBox.IsChecked == true;

            s.ToggleOverlay = ToggleKey.Hotkey;
            s.FocusSearch = SearchKey.Hotkey;
            s.StopSound = StopKey.Hotkey;
            s.LegacyNumpadControl = LegacyBox.IsChecked == true;
            s.SoundsPerPage = (int)PerPageSlider.Value;

            // Ohne Tray und ohne Hotkey käme man nach dem Ausblenden nicht mehr ans Overlay.
            if (!s.ShowTrayIcon && !s.ToggleOverlay.IsSet && !s.LegacyNumpadControl)
            {
                MessageBox.Show(this, "Bitte entweder das Tray-Symbol aktiviert lassen oder ein Tastenkürzel für \"Overlay ein/aus\" festlegen, sonst kommst du nach dem Ausblenden nicht mehr an das Overlay.",
                    "Sound Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (s.StartHidden && !s.ShowTrayIcon && !s.ToggleOverlay.IsSet)
                s.StartHidden = false;

            Autostart.Set(AutostartBox.IsChecked == true);

            SourceChanged = s.Source != _origSource || s.SoundlistPath != _origSoundlist || s.FolderPath != _origFolder
                            || s.FolderRecursive != _origRecursive || s.UseLiveConnection != _origLive;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            try { DragMove(); } catch { }
        }
    }
}
