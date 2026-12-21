using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SoundPad_Visuals.Core;
using SoundPad_Visuals.Services;
using SoundPad_Visuals.Views;

namespace SoundPad_Visuals
{
    public partial class MainWindow : Window
    {
        // IDs für globale Hotkeys
        private const int HkToggle = 1;
        private const int HkSearch = 2;
        private const int HkStop = 3;
        private const int HkLegacyBase = 200; // 200..209 = Num 0..9
        private const int HkSoundBase = 1000; // Sound-Tasten aus dem Overlay

        private AppSettings _settings = new();
        private readonly ObservableCollection<SoundEntry> _sounds = new();
        private ICollectionView? _view;
        private GlobalHotkeys? _hotkeys;
        private System.Windows.Forms.NotifyIcon? _tray;
        private readonly DispatcherTimer _reloadDebounce;
        private readonly DispatcherTimer _liveTimer;
        private readonly DispatcherTimer _saveDebounce;
        private bool _loading;
        private bool _exiting;
        private bool _isLive;
        private string _lastSignature = string.Empty;
        private string _lastRegistryHotkeys = string.Empty;
        private readonly SoundpadWindow _spWindow = new();
        private double _maxKeyTextWidth;
        private bool _hiding;
        private SoundEntry? _playing;
        private int _currentPage; // 0 = alle (nur bei alter Numpad-Steuerung relevant)

        public MainWindow()
        {
            InitializeComponent();

            _reloadDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _reloadDebounce.Tick += async (_, _) => { _reloadDebounce.Stop(); await ReloadAsync(false); };

            // Solange das Overlay sichtbar ist, alle paar Sekunden prüfen, ob sich in Soundpad etwas geändert hat.
            // Ausgeblendet läuft dieser Timer gar nicht (spart CPU beim Zocken).
            _liveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };
            _liveTimer.Tick += async (_, _) => await LivePollAsync();

            // Was spielt Soundpad gerade? Steht im Fenstertitel – Windows meldet Änderungen selbst, kein Dauer-Abfragen.
            _spWindow.TitleChanged += () => { if (IsVisible) UpdateNowPlaying(); };

            _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); SaveSettings(); };

            LocationChanged += (_, _) => QueueSave();
            IsVisibleChanged += (_, _) =>
            {
                RegisterNumpad();
                if (IsVisible)
                {
                    _liveTimer.Start();
                    _ = LivePollAsync();
                    UpdateNowPlaying();
                }
                else
                {
                    _liveTimer.Stop();
                    SaveSettings();
                    TrimMemory();
                }
            };
            SizeChanged += (_, _) => { QueueSave(); ApplyKeyColumnWidth(); };
            PreviewKeyDown += Window_PreviewKeyDown;
            PreviewTextInput += Window_PreviewTextInput;
        }

        // ================================================================
        // Start
        // ================================================================

        public void Start()
        {
            _settings = AppSettings.Load();

            _view = CollectionViewSource.GetDefaultView(_sounds);
            _view.Filter = FilterSound;
            SoundList.ItemsSource = _view;

            ApplyGeometry();
            ApplyAppearance();
            SyncFilterControls();
            SetupTray();

            if (!_settings.StartHidden)
                Show();
            else
            {
                // Fenster-Handle trotzdem erzeugen, damit die globalen Hotkeys funktionieren.
                new WindowInteropHelper(this).EnsureHandle();
                SetupHotkeys();
            }

            if (IsVisible) _liveTimer.Start();
            _ = ReloadAsync(false).ContinueWith(_ => Dispatcher.BeginInvoke(TrimMemory, DispatcherPriority.ApplicationIdle));
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            SetupHotkeys();
        }

        // ================================================================
        // Laden
        // ================================================================

        private async Task ReloadAsync(bool showToast)
        {
            if (_loading) return;
            _loading = true;
            RefreshButton.IsEnabled = false;
            SetStatus("Lade …", "MutedTextBrush");

            try
            {
                var result = await SoundLibrary.LoadAsync(_settings);
                ImportLegacyLabelsOnce(result.Sounds);
                ApplyUserData(result.Sounds);

                // Auswahl und Scrollposition möglichst behalten
                var selectedKey = (SoundList.SelectedItem as SoundEntry)?.Key;

                _sounds.Clear();
                _playing = null;
                foreach (var s in result.Sounds) _sounds.Add(s);
                _lastSignature = Signature(result.Sounds);
                _lastRegistryHotkeys = SoundpadRegistry.ReadSameHotkeys();
                _isLive = result.IsLive;
                _spWindow.EnsureHook();
                RememberSoundpadPath();

                ApplySortAndGroup();
                UpdateKeyColumn();

                if (selectedKey != null)
                    SoundList.SelectedItem = _sounds.FirstOrDefault(s => s.Key == selectedKey);

                if (result.Error != null)
                    SetStatus(result.Error.Length > 48 ? "Keine Sounds gefunden" : result.Error, "WarnBrush");
                else if (result.IsLive)
                    SetStatus("Mit Soundpad verbunden", "SuccessBrush");
                else
                    SetStatus(result.Source, "AccentBrush");

                UpdateEmptyState(result.Error);
                UpdateCounts();
                SetupWatcher();
                SetupHotkeys();

                if (showToast && result.Error == null)
                    ShowToast($"{result.Sounds.Count} Sounds geladen");
            }
            catch (Exception ex)
            {
                App.Log(ex);
                SetStatus("Fehler beim Laden", "DangerBrush");
                UpdateEmptyState(ex.Message);
            }
            finally
            {
                _loading = false;
                RefreshButton.IsEnabled = true;
            }
        }

        private void RememberSoundpadPath()
        {
            var p = SoundpadProcess.Current;
            if (p == null) return;
            var path = SoundpadProcess.ExePath(p);
            if (!string.IsNullOrEmpty(path) && path != _settings.SoundpadExePath)
            {
                _settings.SoundpadExePath = path;
                QueueSave();
            }
        }

        /// <summary>Aktualisieren-Knopf / F5: optional Soundpad neu starten (dann sind neue Soundpad-Tasten lesbar), dann neu laden.</summary>
        private async Task RefreshAsync()
        {
            if (_settings.RestartSoundpadOnRefresh && _settings.Source == SourceMode.Soundpad && !_loading)
            {
                RefreshButton.IsEnabled = false;
                SetStatus("Soundpad wird neu gestartet …", "MutedTextBrush");
                ShowToast("Soundpad wird neu gestartet …", 2500);
                var r = await SoundpadProcess.RestartAsync(_settings.SoundpadExePath);
                RefreshButton.IsEnabled = true;
                switch (r)
                {
                    case SoundpadProcess.RestartResult.WouldNotClose:
                        ShowToast("Soundpad ließ sich nicht schließen (offener Dialog?)", 3500); break;
                    case SoundpadProcess.RestartResult.NotFound:
                        ShowToast("Soundpad nicht gefunden – bitte einmal selbst starten", 3500); break;
                    case SoundpadProcess.RestartResult.StartFailed:
                        ShowToast("Soundpad konnte nicht gestartet werden", 3500); break;
                }
            }
            await ReloadAsync(true);
        }

        private void UpdateNowPlaying()
        {
            if (_settings.Source != SourceMode.Soundpad) { SetPlaying(null); return; }

            var name = NowPlaying.FromWindowTitle(_spWindow.ReadTitle());
            SoundEntry? entry = null;
            if (name != null)
            {
                entry = _sounds.FirstOrDefault(x => string.Equals(x.Title, name, StringComparison.CurrentCultureIgnoreCase))
                     ?? _sounds.FirstOrDefault(x => string.Equals(Path.GetFileNameWithoutExtension(x.Url), name, StringComparison.CurrentCultureIgnoreCase))
                     ?? _sounds.FirstOrDefault(x => name.StartsWith(x.Title, StringComparison.CurrentCultureIgnoreCase) && x.Title.Length > 2);
            }
            if (entry != _playing) SetPlaying(entry);
        }

        private void SetPlaying(SoundEntry? entry)
        {
            if (_playing != null) _playing.IsPlaying = false;
            _playing = entry;
            if (entry == null) return;

            entry.IsPlaying = true;

            // Auf der passenden Seite anzeigen
            if (_currentPage > 0)
            {
                int page = (entry.Index - 1) / Math.Max(1, _settings.SoundsPerPage) + 1;
                if (page != _currentPage)
                {
                    int dir = page > _currentPage ? 1 : -1;
                    _currentPage = page;
                    RefreshView();
                    AnimatePageChange(dir);
                }
            }
            if (IsVisible && SoundList.Items.Contains(entry))
                SoundList.ScrollIntoView(entry);
        }

        /// <summary>Beispieldaten für Screenshots im Selbsttest (CI).</summary>
        internal void LoadDemo()
        {
            _liveTimer.Stop();
            _sounds.Clear();
            string[] names = { "ba dum tss", "Bei mir läuft nicht, bei mir rennt", "Huh sound effect", "boom sound effect",
                               "AAAAUUUGHHHH Meme Sound Effect", "JoJo's meme music", "firework", "Deine mudder", "aua", "scream" };
            for (int i = 0; i < names.Length; i++)
                _sounds.Add(new SoundEntry { Index = i + 1, Title = names[i], Duration = "0:02", HotkeyKey = i < 7 ? 0x61 + i : 0,
                                             HotkeyModifiers = i == 6 ? KeyNames.ModControl : 0 });
            _sounds[2].IsFavorite = true;
            ApplySortAndGroup();
            SetStatus("Mit Soundpad verbunden", "SuccessBrush");
            UpdateEmptyState(null);
        }

        private async Task LivePollAsync()
        {
            if (_loading || !IsVisible || _settings.Source != SourceMode.Soundpad) return;
            _spWindow.EnsureHook();

            // Tasten in Soundpad geändert? (stehen bei neueren Versionen in der Registry)
            var reg = SoundpadRegistry.ReadSameHotkeys();
            if (reg != _lastRegistryHotkeys)
            {
                await ReloadAsync(false);
                return;
            }
            if (!_settings.UseLiveConnection) return;

            bool running = SoundpadRemote.IsRunning;
            if (running != _isLive)
            {
                // Soundpad wurde gestartet oder beendet
                await ReloadAsync(false);
                return;
            }
            if (!running) return;

            var xml = await SoundpadRemote.GetSoundlistAsync();
            if (xml == null) return;
            try
            {
                var live = SoundlistParser.Parse(xml);
                if (Signature(live) != _lastSignature)
                    await ReloadAsync(false);
            }
            catch { }
        }

        private static string Signature(IEnumerable<SoundEntry> list)
            => string.Join("|", list.Select(s => $"{s.Index}:{s.Title}"));

        private readonly List<FileSystemWatcher> _watchers = new();

        private void SetupWatcher()
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();

            try
            {
                if (_settings.Source == SourceMode.Soundpad)
                {
                    Watch(SoundLibrary.ResolveSoundlistPath(_settings));
                    if (SoundLibrary.LinkedListPath != null) Watch(SoundLibrary.LinkedListPath);
                }
                else if (Directory.Exists(_settings.FolderPath))
                {
                    AddWatcher(_settings.FolderPath, "*.*", _settings.FolderRecursive);
                }
            }
            catch (Exception ex)
            {
                App.Log(ex);
            }
        }

        private void Watch(string file)
        {
            var dir = Path.GetDirectoryName(file);
            if (dir != null && Directory.Exists(dir)) AddWatcher(dir, Path.GetFileName(file), false);
        }

        private void AddWatcher(string dir, string filter, bool sub)
        {
            var w = new FileSystemWatcher(dir, filter)
            {
                IncludeSubdirectories = sub,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            FileSystemEventHandler h = (_, _) => Dispatcher.BeginInvoke(() => { _reloadDebounce.Stop(); _reloadDebounce.Start(); });
            w.Changed += h;
            w.Created += h;
            w.Deleted += h;
            w.Renamed += (_, _) => Dispatcher.BeginInvoke(() => { _reloadDebounce.Stop(); _reloadDebounce.Start(); });
            w.EnableRaisingEvents = true;
            _watchers.Add(w);
        }

        /// <summary>Eigene Beschriftungen und Favoriten auf die geladenen Sounds anwenden.</summary>
        private void ApplyUserData(List<SoundEntry> sounds)
        {
            foreach (var s in sounds)
            {
                if (_settings.CustomLabels.TryGetValue(s.Key, out var label)) s.CustomLabel = label;
                if (_settings.SoundHotkeys.TryGetValue(s.Key, out var hk) && hk.IsSet) s.SetOverlayHotkey(hk.Modifiers, hk.Key);
                s.IsFavorite = _settings.Favorites.Contains(s.Key);
            }
        }

        /// <summary>Beschriftungen aus der alten Version (hotkeys.txt) einmalig übernehmen.</summary>
        private void ImportLegacyLabelsOnce(List<SoundEntry> sounds)
        {
            if (_settings.LegacyImported || sounds.Count == 0) return;
            try
            {
                var dir = AppSettings.DataDir;
                var legacy = LegacyImport.Read(Path.Combine(dir, "sounds.txt"), Path.Combine(dir, "hotkeys.txt"));
                foreach (var s in sounds)
                {
                    if (legacy.TryGetValue(s.Title, out var label) && !_settings.CustomLabels.ContainsKey(s.Key) && s.HotkeyKey == 0)
                        _settings.CustomLabels[s.Key] = label;
                }
                _settings.LegacyImported = true;
                SaveSettings();
            }
            catch (Exception ex) { App.Log(ex); }
        }

        // ================================================================
        // Filtern / Sortieren
        // ================================================================

        private bool FilterSound(object o)
        {
            if (o is not SoundEntry s) return false;
            if (_settings.OnlyWithHotkey && !s.HasHotkey) return false;

            if (_currentPage > 0)
            {
                int per = Math.Max(1, _settings.SoundsPerPage);
                if ((s.Index - 1) / per + 1 != _currentPage) return false;
            }

            var q = SearchBox.Text.Trim();
            if (q.Length == 0) return true;

            // Jedes Suchwort muss vorkommen (Titel, Kategorie, Taste, Nummer)
            var text = s.SearchText;
            return q.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        }

        private void ApplySortAndGroup()
        {
            if (_view == null) return;
            using (_view.DeferRefresh())
            {
                _view.SortDescriptions.Clear();
                _view.GroupDescriptions.Clear();

                if (_settings.GroupByCategory)
                    _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SoundEntry.CategoryDisplay)));

                if (_settings.GroupByCategory)
                    _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.CategoryDisplay), ListSortDirection.Ascending));

                switch (_settings.Sort)
                {
                    case SortMode.Name:
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.Title), ListSortDirection.Ascending));
                        break;
                    case SortMode.MostPlayed:
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.PlayCount), ListSortDirection.Descending));
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.Index), ListSortDirection.Ascending));
                        break;
                    case SortMode.Hotkey:
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.HasHotkey), ListSortDirection.Descending));
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.DisplayHotkey), ListSortDirection.Ascending));
                        break;
                    default:
                        _view.SortDescriptions.Add(new SortDescription(nameof(SoundEntry.Index), ListSortDirection.Ascending));
                        break;
                }
            }
            UpdateCounts();
        }

        /// <summary>Tastenspalte so breit wie die längste Taste (begrenzt), damit alle Namen bündig starten.</summary>
        private void UpdateKeyColumn()
        {
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var face = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double max = 0;
            foreach (var s in _sounds)
            {
                if (!s.HasHotkey) continue;
                var ft = new FormattedText(s.DisplayHotkey, System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, face, 11, Brushes.White, dpi);
                max = Math.Max(max, ft.WidthIncludingTrailingWhitespace);
            }
            _maxKeyTextWidth = max;
            ApplyKeyColumnWidth();
        }

        /// <summary>
        /// Spalte so breit wie die längste Taste, höchstens gut die Hälfte des Fensters.
        /// Passt eine Taste dann nicht ganz rein, wird ihre Schrift etwas kleiner (Viewbox) – abgeschnitten wird nichts.
        /// </summary>
        private void ApplyKeyColumnWidth()
        {
            if (_maxKeyTextWidth <= 0) { Resources["KeyColumnWidth"] = new GridLength(0); return; }
            // Kappe (Padding 7+7, Rahmen 1+1) + Abstand zum Namen (10) + etwas Luft
            double wanted = _maxKeyTextWidth + 16 + 10 + 2;
            double cap = Math.Max(100, (ActualWidth > 0 ? ActualWidth : Width) * 0.55);
            Resources["KeyColumnWidth"] = new GridLength(Math.Ceiling(Math.Min(wanted, cap)));
        }

        private void RefreshView()
        {
            UpdateKeyColumn();
            _view?.Refresh();
            UpdateCounts();
            UpdateEmptyState(null);
        }

        private void UpdateCounts()
        {
            int total = _sounds.Count;
            int withKey = _sounds.Count(s => s.HasHotkey);
            int shown = _view?.Cast<object>().Count() ?? total;

            string page = _currentPage > 0 ? $"Seite {_currentPage} · " : string.Empty;
            PageText.Text = _currentPage > 0 ? $"Seite {_currentPage}/{PageCount}" : string.Empty;
            PageText.Visibility = _currentPage > 0 ? Visibility.Visible : Visibility.Collapsed;
            TitlePanel.ToolTip = (shown == total
                ? $"{page}{total} Sounds · {withKey} mit Taste"
                : $"{page}{shown} von {total} Sounds") + $"\n{StatusText.Text}";
        }

        private void UpdateEmptyState(string? error)
        {
            bool noSounds = _sounds.Count == 0;
            bool noMatches = !noSounds && !(_view?.Cast<object>().Any() ?? false);

            if (noSounds)
            {
                EmptyTitle.Text = "Keine Sounds gefunden";
                EmptyText.Text = error ?? "Starte Soundpad oder wähle in den Einstellungen eine Soundliste bzw. einen Ordner.";
                EmptyActions.Visibility = Visibility.Visible;
                EmptyState.Visibility = Visibility.Visible;
            }
            else if (noMatches)
            {
                EmptyTitle.Text = "Nichts gefunden";
                EmptyText.Text = "Kein Sound passt zu Suche oder Filter.";
                EmptyActions.Visibility = Visibility.Collapsed;
                EmptyState.Visibility = Visibility.Visible;
            }
            else
            {
                EmptyState.Visibility = Visibility.Collapsed;
            }
        }

        // ================================================================
        // Abspielen
        // ================================================================

        private async Task PlayAsync(SoundEntry? s)
        {
            if (s == null) return;

            if (_settings.Source != SourceMode.Soundpad)
            {
                ShowToast("Abspielen geht nur mit Soundpad als Quelle");
                return;
            }
            if (!SoundpadRemote.IsRunning)
            {
                ShowToast("Soundpad läuft nicht");
                return;
            }

            bool ok = await SoundpadRemote.PlayAsync(s.Index);
            if (!ok)
            {
                // Liste war evtl. veraltet → neu laden und einmal wiederholen
                await ReloadAsync(false);
                var again = _sounds.FirstOrDefault(x => x.Key == s.Key);
                ok = again != null && await SoundpadRemote.PlayAsync(again.Index);
                s = again ?? s;
            }

            if (ok)
            {
                s.IsPlaying = true;
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                var target = s;
                t.Tick += (_, _) => { t.Stop(); if (_playing != target) target.IsPlaying = false; };
                t.Start();
            }
            else
            {
                ShowToast("Soundpad hat nicht reagiert");
            }
        }

        private async void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (!await SoundpadRemote.StopAsync())
                ShowToast("Soundpad läuft nicht");
        }

        private async void SoundList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_settings.ClickToPlay) return;
            var item = ItemFromEvent(e.OriginalSource);
            if (item?.DataContext is SoundEntry s)
            {
                SoundList.SelectedItem = null; // keine weiße Markierung stehen lassen, grün zeigt die Wiedergabe
                await PlayAsync(s);
            }
        }

        private void SoundList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var item = ItemFromEvent(e.OriginalSource);
            if (item == null) return;
            item.IsSelected = true;
            var menu = (ContextMenu)FindResource("ItemMenu");
            menu.DataContext = item.DataContext;
            menu.PlacementTarget = item;
            menu.IsOpen = true;
            e.Handled = true;
        }

        private static ListBoxItem? ItemFromEvent(object source)
        {
            var d = source as DependencyObject;
            while (d != null && d is not ListBoxItem)
            {
                if (d is ScrollBar) return null; // Klick auf die Scrollbar ignorieren
                d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return d as ListBoxItem;
        }

        private async void SoundList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SoundList.SelectedItem is SoundEntry s)
            {
                await PlayAsync(s);
                e.Handled = true;
            }
        }

        // ================================================================
        // Kontextmenü
        // ================================================================

        private SoundEntry? MenuSound(object sender)
            => (sender as FrameworkElement)?.DataContext as SoundEntry ?? SoundList.SelectedItem as SoundEntry;

        private void ItemMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (sender is ContextMenu menu && menu.Items[0] is MenuItem play)
                play.IsEnabled = _settings.Source == SourceMode.Soundpad;
        }

        private async void MenuPlay_Click(object sender, RoutedEventArgs e) => await PlayAsync(MenuSound(sender));

        private void MenuEditLabel_Click(object sender, RoutedEventArgs e) => EditHotkey(MenuSound(sender));

        private void EditHotkey(SoundEntry? s)
        {
            if (s == null) return;
            var current = new HotkeySetting(s.OverlayHotkeyModifiers, s.OverlayHotkeyKey);
            var dlg = new LabelDialog(s.Title, current, s.CustomLabel, s.SoundpadHotkey) { Owner = this };

            // Während der Aufnahme dürfen die eigenen globalen Tasten nicht dazwischenfunken
            _hotkeys?.UnregisterAll();
            bool ok = dlg.ShowDialog() == true;
            if (ok) ApplySoundHotkey(s, dlg.Hotkey, dlg.Label);
            SetupHotkeys();
        }

        private void MenuResetLabel_Click(object sender, RoutedEventArgs e)
        {
            var s = MenuSound(sender);
            if (s == null) return;
            ApplySoundHotkey(s, new HotkeySetting(), string.Empty);
            SetupHotkeys();
        }

        private void ApplySoundHotkey(SoundEntry s, HotkeySetting hk, string label)
        {
            // Dieselbe Taste darf nur ein Sound haben: beim bisherigen Besitzer entfernen
            if (hk.IsSet)
            {
                foreach (var other in _sounds.Where(o => o != s && o.OverlayHotkeyKey == hk.Key && o.OverlayHotkeyModifiers == hk.Modifiers).ToList())
                {
                    other.SetOverlayHotkey(0, 0);
                    _settings.SoundHotkeys.Remove(other.Key);
                    ShowToast($"Taste von „{other.Title}“ übernommen");
                }
            }

            s.SetOverlayHotkey(hk.Modifiers, hk.Key);
            if (hk.IsSet) _settings.SoundHotkeys[s.Key] = new HotkeySetting(hk.Modifiers, hk.Key);
            else _settings.SoundHotkeys.Remove(s.Key);

            label = label.Trim();
            s.CustomLabel = label;
            if (label.Length == 0) _settings.CustomLabels.Remove(s.Key);
            else _settings.CustomLabels[s.Key] = label;

            SaveSettings();
            RefreshView();
        }

        private void MenuFavorite_Click(object sender, RoutedEventArgs e)
        {
            var s = MenuSound(sender);
            if (s == null) return;
            s.IsFavorite = !s.IsFavorite;
            if (s.IsFavorite) _settings.Favorites.Add(s.Key);
            else _settings.Favorites.Remove(s.Key);
            SaveSettings();
            RefreshView();
        }

        private void MenuCopy_Click(object sender, RoutedEventArgs e)
        {
            var s = MenuSound(sender);
            if (s == null) return;
            try { Clipboard.SetText(s.Title); ShowToast("Name kopiert"); } catch { }
        }

        private void MenuExplorer_Click(object sender, RoutedEventArgs e)
        {
            var s = MenuSound(sender);
            if (s == null || string.IsNullOrEmpty(s.Url)) return;
            if (!File.Exists(s.Url)) { ShowToast("Datei nicht gefunden"); return; }
            try { Process.Start("explorer.exe", $"/select,\"{s.Url}\""); } catch { }
        }

        // ================================================================
        // Suche / Filter / Tastatur
        // ================================================================

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            bool has = SearchBox.Text.Length > 0;
            SearchPlaceholder.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            if (has) SearchRow.Visibility = Visibility.Visible;
            if (has) _currentPage = 0;
            RefreshView();

            if (has && SoundList.Items.Count > 0)
                SoundList.SelectedIndex = 0;
        }

        private async void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Down:
                    MoveSelection(1); e.Handled = true; break;
                case Key.Up:
                    MoveSelection(-1); e.Handled = true; break;
                case Key.Enter:
                    await PlayAsync(SoundList.SelectedItem as SoundEntry ?? SoundList.Items.OfType<SoundEntry>().FirstOrDefault());
                    e.Handled = true; break;
            }
        }

        private void MoveSelection(int delta)
        {
            int count = SoundList.Items.Count;
            if (count == 0) return;
            int i = Math.Clamp(SoundList.SelectedIndex + delta, 0, count - 1);
            SoundList.SelectedIndex = i;
            SoundList.ScrollIntoView(SoundList.SelectedItem);
        }

        private void ClearSearch_Click(object sender, RoutedEventArgs e) => CloseSearch();

        private void CloseSearch()
        {
            SearchBox.Clear();
            SearchRow.Visibility = Visibility.Collapsed;
            SoundList.Focus();
        }

        private void SearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();

        /// <summary>Leere Suche wieder einklappen, damit das Overlay schlicht bleibt.</summary>
        private void SearchBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (SearchBox.Text.Length == 0) SearchRow.Visibility = Visibility.Collapsed;
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5)
            {
                await RefreshAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (SearchRow.Visibility == Visibility.Visible) CloseSearch();
                else if (_currentPage > 0) { _currentPage = 0; RefreshView(); }
                else HideOverlay();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                FocusSearch();
                e.Handled = true;
            }
        }

        /// <summary>Einfach lostippen: Buchstaben landen automatisch in der Suche.</summary>
        private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (SearchBox.IsKeyboardFocusWithin || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            SearchRow.Visibility = Visibility.Visible;
            SearchBox.Focus();
            SearchBox.Text += e.Text;
            SearchBox.CaretIndex = SearchBox.Text.Length;
            e.Handled = true;
        }

        private void FocusSearch()
        {
            ShowOverlay();
            Activate();
            SearchRow.Visibility = Visibility.Visible;
            SearchBox.Focus();
            SearchBox.SelectAll();
        }

        // ================================================================
        // Fenster
        // ================================================================

        private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_settings.Locked || e.ButtonState != MouseButtonState.Pressed) return;
            if (e.OriginalSource is DependencyObject d && FindParent<ButtonBase>(d) != null) return;
            try { DragMove(); } catch (InvalidOperationException) { }
        }

        private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T t) return t;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

        private void Lock_Click(object sender, RoutedEventArgs e)
        {
            _settings.Locked = !_settings.Locked;
            ApplyAppearance();
            SaveSettings();
            ShowToast(_settings.Locked ? "Position fixiert" : "Position gelöst");
        }

        private void Hide_Click(object sender, RoutedEventArgs e)
        {
            HideOverlay();
            if (_settings.ShowTrayIcon && _tray != null && !_settings.ToggleOverlay.IsSet)
                _tray.ShowBalloonTip(2500, "Sound Overlay", "Läuft im Infobereich weiter. Doppelklick holt es zurück.", System.Windows.Forms.ToolTipIcon.Info);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => ExitApp();

        private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

        public void ShowOverlay()
        {
            bool wasHidden = !IsVisible || _hiding;
            _hiding = false;
            if (wasHidden) PrepareShowAnimation();
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Topmost = false;
            Topmost = _settings.Topmost; // nach vorne holen
            if (wasHidden) RunShowAnimation();
        }

        public void HideOverlay()
        {
            if (!IsVisible || _hiding) return;
            if (!_settings.Animations) { Hide(); return; }

            // Kurz ausblenden und leicht nach oben gleiten, dann wirklich verstecken
            _hiding = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = Anim(0, 130, ease);
            fade.Completed += (_, _) =>
            {
                if (!_hiding) return; // inzwischen wieder eingeblendet
                _hiding = false;
                Hide();
                ResetRootTransform();
            };
            Root.BeginAnimation(OpacityProperty, fade);
            RootShift.BeginAnimation(TranslateTransform.YProperty, Anim(-6, 130, ease));
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0.98, 130, ease));
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(0.98, 130, ease));
        }

        public void ToggleOverlay()
        {
            if (IsVisible && !_hiding) HideOverlay();
            else ShowOverlay();
        }

        private void PrepareShowAnimation()
        {
            if (!_settings.Animations) { ResetRootTransform(); return; }
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 0;
        }

        private void RunShowAnimation()
        {
            if (!_settings.Animations) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Root.BeginAnimation(OpacityProperty, Anim(1, 180, ease, 0));
            RootShift.BeginAnimation(TranslateTransform.YProperty, Anim(0, 220, ease, -8));
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1, 220, ease, 0.97));
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 220, ease, 0.97));
            FlashPageBadge();
        }

        private void ResetRootTransform()
        {
            Root.BeginAnimation(OpacityProperty, null);
            RootShift.BeginAnimation(TranslateTransform.YProperty, null);
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Root.Opacity = 1;
            RootShift.Y = 0;
            RootScale.ScaleX = RootScale.ScaleY = 1;
        }

        private static DoubleAnimation Anim(double to, int ms, IEasingFunction? ease = null, double? from = null)
        {
            var a = new DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = ease };
            if (from.HasValue) a.From = from.Value;
            return a;
        }

        /// <summary>Liste gleitet beim Seitenwechsel kurz von der Seite herein.</summary>
        private void AnimatePageChange(int direction)
        {
            FlashPageBadge();
            if (!_settings.Animations || !IsVisible) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ListShift.BeginAnimation(TranslateTransform.XProperty, Anim(0, 200, ease, 16 * direction));
            ListHost.BeginAnimation(OpacityProperty, Anim(1, 200, ease, 0.2));
        }

        /// <summary>Seitenanzeige kurz zeigen und nach 3 Sekunden langsam ausblenden.</summary>
        private void FlashPageBadge()
        {
            if (_currentPage <= 0) { PageBadge.BeginAnimation(OpacityProperty, null); PageBadge.Opacity = 0; return; }
            if (!_settings.Animations)
            {
                PageBadge.BeginAnimation(OpacityProperty, null);
                PageBadge.Opacity = 1;
                return;
            }
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3150))));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3900)), new SineEase()));
            PageBadge.BeginAnimation(OpacityProperty, a);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            FlashPageBadge(); // beim Drüberfahren sieht man kurz wieder die Seite
        }

        // ================================================================
        // Speicher sparen
        // ================================================================

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        /// <summary>
        /// Nach dem Laden und beim Ausblenden ungenutzten Speicher an Windows zurückgeben,
        /// damit Spiele den RAM bekommen. Kostet nichts, solange das Overlay nicht gebraucht wird.
        /// </summary>
        private static void TrimMemory()
        {
            try
            {
                GC.Collect(2, GCCollectionMode.Optimized, false, true);
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        private void OpenSettings()
        {
            ShowOverlay();
            var dlg = new SettingsWindow(_settings) { Owner = this };
            bool wasTopmost = Topmost;
            Topmost = false; // sonst liegt das Overlay über dem Dialog
            var ok = dlg.ShowDialog() == true;
            Topmost = wasTopmost;

            if (!ok) return;

            bool sourceChanged = dlg.SourceChanged;
            _settings = dlg.Settings;
            SaveSettings();

            ApplyAppearance();
            SyncFilterControls();
            SetupHotkeys();
            SetupTray();
            ApplySortAndGroup();
            RefreshView();

            if (sourceChanged) _ = ReloadAsync(true);
        }

        private void ApplyGeometry()
        {
            Width = _settings.Width;
            Height = _settings.Height;

            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;

            bool valid = !double.IsNaN(_settings.Left) && !double.IsNaN(_settings.Top)
                         && _settings.Left > vl - Width + 60 && _settings.Left < vl + vw - 60
                         && _settings.Top > vt - 20 && _settings.Top < vt + vh - 60;

            if (valid)
            {
                Left = _settings.Left;
                Top = _settings.Top;
            }
            else
            {
                // Standard: rechts oben auf dem Hauptbildschirm (auch wenn der alte Monitor fehlt)
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 20;
                Top = wa.Top + 20;
            }
        }

        private void ApplyAppearance()
        {
            Topmost = _settings.Topmost;

            var bg = Color.FromRgb(0x16, 0x16, 0x1D);
            Root.Background = new SolidColorBrush(Color.FromArgb((byte)(_settings.Opacity * 255), bg.R, bg.G, bg.B));

            SoundList.FontSize = _settings.FontSize;
            Resources["RowPadding"] = _settings.Compact ? new Thickness(8, 3, 8, 3) : new Thickness(8, 6, 8, 6);
            Resources["MetaVisibility"] = _settings.Compact || !_settings.ShowDuration ? Visibility.Collapsed : Visibility.Visible;
            Resources["IndexVisibility"] = _settings.ShowIndex ? Visibility.Visible : Visibility.Collapsed;

            LockButton.Content = _settings.Locked ? "\uE72E" : "\uE785";
            LockButton.ToolTip = _settings.Locked ? "Position lösen" : "Position fixieren";
            ResizeMode = _settings.Locked ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;

            bool playable = _settings.Source == SourceMode.Soundpad;
            StopButton.Visibility = playable ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SyncFilterControls() { }

        private void QueueSave()
        {
            _saveDebounce.Stop();
            _saveDebounce.Start();
        }

        private void SaveSettings()
        {
            try
            {
                if (WindowState == WindowState.Normal && IsLoaded)
                {
                    _settings.Left = Left;
                    _settings.Top = Top;
                    _settings.Width = ActualWidth > 0 ? ActualWidth : Width;
                    _settings.Height = ActualHeight > 0 ? ActualHeight : Height;
                }
                _settings.Save();
            }
            catch (Exception ex)
            {
                App.Log(ex);
            }
        }

        // ================================================================
        // Globale Hotkeys
        // ================================================================

        private void SetupHotkeys()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            _hotkeys ??= new GlobalHotkeys(hwnd);
            _hotkeys.UnregisterAll();

            var failed = new List<string>();
            if (!_hotkeys.Register(HkToggle, _settings.ToggleOverlay, ToggleOverlay)) failed.Add(_settings.ToggleOverlay.ToString());
            if (!_hotkeys.Register(HkSearch, _settings.FocusSearch, FocusSearch)) failed.Add(_settings.FocusSearch.ToString());
            if (!_hotkeys.Register(HkStop, _settings.StopSound, () => _ = SoundpadRemote.StopAsync())) failed.Add(_settings.StopSound.ToString());

            RegisterNumpad(failed);

            // Im Overlay festgelegte Sound-Tasten
            int id = HkSoundBase;
            foreach (var s in _sounds.Where(x => x.OverlayHotkeyKey > 0))
            {
                var key = s.Key;
                var hk = new HotkeySetting(s.OverlayHotkeyModifiers, s.OverlayHotkeyKey);
                if (!_hotkeys.Register(id++, hk, () => _ = PlayAsync(_sounds.FirstOrDefault(x => x.Key == key))))
                    failed.Add($"{hk} ({s.Title})");
            }

            if (failed.Count > 0)
                ShowToast($"Taste schon belegt: {string.Join(", ", failed)}", 4000);
        }

        /// <summary>
        /// Ziffernblock-Steuerung: Nur solange das Overlay sichtbar ist, gehören Num 1–9 dem Overlay (Seite wählen).
        /// Num 0 bleibt frei; aus- und eingeblendet wird mit dem normalen Kürzel (Standard Strg + Num 0).
        /// Ausgeblendet funktioniert der Ziffernblock ganz normal.
        /// </summary>
        private void RegisterNumpad(List<string>? failed = null)
        {
            if (_hotkeys == null) return;
            for (int i = 0; i <= 9; i++) _hotkeys.Unregister(HkLegacyBase + i);
            if (!_settings.LegacyNumpadControl || !IsVisible) return;

            for (int i = 1; i <= 9; i++)
            {
                int n = i;
                var hk = new HotkeySetting(0, 0x60 + i);
                // Gleiche Taste wie "Overlay ein/aus"? Dann nicht doppelt belegen.
                if (_settings.ToggleOverlay.Key == hk.Key && _settings.ToggleOverlay.Modifiers == 0) continue;
                if (!_hotkeys.Register(HkLegacyBase + i, hk, () => NumpadPressed(n))) failed?.Add(hk.ToString());
            }
        }

        private void NumpadPressed(int n) => ShowPage(n);

        private int PageCount => _sounds.Count == 0 ? 0 : (_sounds.Max(s => s.Index) - 1) / Math.Max(1, _settings.SoundsPerPage) + 1;

        /// <summary>Zeigt nur die Sounds einer Seite (Seite 1 = Soundpad-Nr. 1–10 usw.). Dieselbe Taste nochmal = alle.</summary>
        private void ShowPage(int n)
        {
            if (n > PageCount)
            {
                ShowToast(PageCount <= 1 ? "Es gibt nur eine Seite" : $"Es gibt nur {PageCount} Seiten");
                return;
            }
            int old = _currentPage;
            _currentPage = _currentPage == n ? 0 : n;
            if (SearchBox.Text.Length > 0) SearchBox.Clear();
            SearchRow.Visibility = Visibility.Collapsed;
            RefreshView();
            AnimatePageChange(_currentPage == 0 || _currentPage < old ? -1 : 1);
            if (SoundList.Items.Count > 0) SoundList.ScrollIntoView(SoundList.Items[0]);
        }

        // ================================================================
        // Tray-Icon
        // ================================================================

        private void SetupTray()
        {
            if (!_settings.ShowTrayIcon)
            {
                _tray?.Dispose();
                _tray = null;
                return;
            }
            if (_tray != null) return;

            System.Drawing.Icon icon;
            try
            {
                // Eigenes Logo in der passenden kleinen Größe (16/20/24 px je nach Skalierung)
                var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
                icon = new System.Drawing.Icon(res.Stream, System.Windows.Forms.SystemInformation.SmallIconSize);
            }
            catch { icon = System.Drawing.SystemIcons.Application; }

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Anzeigen / Ausblenden", null, (_, _) => Dispatcher.Invoke(ToggleOverlay));
            menu.Items.Add("Neu laden", null, (_, _) => Dispatcher.Invoke(() => _ = RefreshAsync()));
            menu.Items.Add("Einstellungen …", null, (_, _) => Dispatcher.Invoke(OpenSettings));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Beenden", null, (_, _) => Dispatcher.Invoke(ExitApp));

            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Text = "Sound Overlay",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _tray.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    Dispatcher.Invoke(ToggleOverlay);
            };
        }

        // ================================================================
        // Status / Toast
        // ================================================================

        private void SetStatus(string text, string brushKey)
        {
            StatusText.Text = text;
            StatusDot.Fill = (Brush)FindResource(brushKey);
            if (_tray != null)
            {
                var t = $"Sound Overlay – {text}";
                _tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
            }
        }

        private void ShowToast(string text, int ms = 1800)
        {
            ToastText.Text = text;
            var anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150 + ms))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450 + ms))));
            Toast.BeginAnimation(OpacityProperty, anim);
            if (_settings.Animations)
                ToastShift.BeginAnimation(TranslateTransform.YProperty, Anim(0, 220, new CubicEase { EasingMode = EasingMode.EaseOut }, 8));
        }

        // ================================================================
        // Beenden
        // ================================================================

        public void ExitApp()
        {
            _exiting = true;
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Alt+F4 o. ä. beendet nicht, sondern blendet nur aus, solange ein Tray-Icon da ist.
            if (!_exiting && _tray != null)
            {
                e.Cancel = true;
                HideOverlay();
                return;
            }

            SaveSettings();
            _liveTimer.Stop();
            _spWindow.Dispose();
            foreach (var w in _watchers) w.Dispose();
            _hotkeys?.Dispose();
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            Application.Current.Shutdown();
        }
    }
}
