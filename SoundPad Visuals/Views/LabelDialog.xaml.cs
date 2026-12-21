using System.Windows;
using System.Windows.Input;

namespace SoundPad_Visuals.Views
{
    public partial class LabelDialog : Window
    {
        public string Result { get; private set; } = string.Empty;

        public LabelDialog(string soundTitle, string currentLabel, string soundpadHotkey)
        {
            InitializeComponent();
            SoundName.Text = soundTitle;
            LabelBox.Text = currentLabel;
            SoundpadInfo.Text = string.IsNullOrEmpty(soundpadHotkey)
                ? "In Soundpad ist für diesen Sound keine Taste hinterlegt. Leer lassen = keine Beschriftung."
                : $"Taste in Soundpad: {soundpadHotkey}. Leer lassen = diese anzeigen.";

            Capture.TextChanged += (_, _) =>
            {
                if (Capture.IsKeyboardFocused && Capture.Hotkey.IsSet)
                    LabelBox.Text = Capture.Hotkey.ToString();
            };

            Loaded += (_, _) => { LabelBox.Focus(); LabelBox.SelectAll(); };
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Result = LabelBox.Text.Trim();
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
