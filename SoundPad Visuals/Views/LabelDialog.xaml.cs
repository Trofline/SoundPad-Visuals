using System.Windows;
using System.Windows.Input;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals.Views
{
    /// <summary>Taste (und optional eine Beschriftung) für einen Sound festlegen.</summary>
    public partial class LabelDialog : Window
    {
        public HotkeySetting Hotkey => Capture.Hotkey;
        public string Label { get; private set; } = string.Empty;

        public LabelDialog(string soundTitle, HotkeySetting current, string currentLabel, string soundpadHotkey)
        {
            InitializeComponent();
            SoundName.Text = soundTitle;
            Capture.Hotkey = new HotkeySetting(current.Modifiers, current.Key);
            LabelBox.Text = currentLabel;
            SoundpadInfo.Text = string.IsNullOrEmpty(soundpadHotkey)
                ? "In Soundpad hat dieser Sound keine Taste."
                : $"In Soundpad: {soundpadHotkey}";
            RemoveButton.IsEnabled = current.IsSet || currentLabel.Length > 0;

            Loaded += (_, _) => Capture.Focus();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Label = LabelBox.Text.Trim();
            DialogResult = true;
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            Capture.Hotkey = new HotkeySetting();
            Label = string.Empty;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not System.Windows.Controls.TextBox)
                try { DragMove(); } catch { }
        }
    }
}
