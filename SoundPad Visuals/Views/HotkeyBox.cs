using System.Windows.Controls;
using System.Windows.Input;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals.Views
{
    /// <summary>Textfeld, das eine Tastenkombination aufnimmt (einfach drücken; Entf/Rücktaste löscht).</summary>
    public sealed class HotkeyBox : TextBox
    {
        private HotkeySetting _hotkey = new();

        public HotkeySetting Hotkey
        {
            get => _hotkey;
            set { _hotkey = value ?? new HotkeySetting(); Text = _hotkey.ToString(); }
        }

        /// <summary>Wenn true, sind auch Tasten ohne Strg/Alt/Umschalt erlaubt (z. B. F9 oder Num 1).</summary>
        public bool AllowPlainKeys { get; set; } = true;

        public HotkeyBox()
        {
            IsReadOnly = true;
            IsReadOnlyCaretVisible = false;
            Cursor = Cursors.Hand;
            ToolTip = "Klicken und gewünschte Tastenkombination drücken. Entf löscht.";
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key is Key.Tab) { e.Handled = false; return; }

            if (key is Key.Delete or Key.Back or Key.Escape)
            {
                Hotkey = new HotkeySetting();
                return;
            }

            // Reine Modifier-Tasten noch nicht übernehmen
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
                or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed)
                return;

            int mods = 0;
            var m = Keyboard.Modifiers;
            if (m.HasFlag(ModifierKeys.Control)) mods |= KeyNames.ModControl;
            if (m.HasFlag(ModifierKeys.Alt)) mods |= KeyNames.ModAlt;
            if (m.HasFlag(ModifierKeys.Shift)) mods |= KeyNames.ModShift;
            if (m.HasFlag(ModifierKeys.Windows)) mods |= KeyNames.ModWin;

            if (mods == 0 && !AllowPlainKeys) return;

            int vk = KeyInterop.VirtualKeyFromKey(key);
            if (vk > 0) Hotkey = new HotkeySetting(mods, vk);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            Text = "Taste drücken …";
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            Text = _hotkey.ToString();
        }
    }
}
