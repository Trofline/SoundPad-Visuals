using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals.Services
{
    /// <summary>Registriert systemweite Tastenkürzel über RegisterHotKey.</summary>
    public sealed class GlobalHotkeys : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;

        private readonly IntPtr _hwnd;
        private readonly HwndSource _source;
        private readonly Dictionary<int, Action> _actions = new();

        public GlobalHotkeys(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _source = HwndSource.FromHwnd(hwnd);
            _source.AddHook(Hook);
        }

        /// <summary>Registriert eine Kombination. Liefert false, wenn sie schon belegt ist (z. B. von Soundpad).</summary>
        public bool Register(int id, HotkeySetting? hotkey, Action action)
        {
            Unregister(id);
            if (hotkey == null || !hotkey.IsSet) return true;

            if (!RegisterHotKey(_hwnd, id, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.Key))
                return false;

            _actions[id] = action;
            return true;
        }

        public void Unregister(int id)
        {
            if (_actions.Remove(id))
                UnregisterHotKey(_hwnd, id);
        }

        public void UnregisterAll()
        {
            foreach (var id in new List<int>(_actions.Keys))
                UnregisterHotKey(_hwnd, id);
            _actions.Clear();
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
            {
                action();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            UnregisterAll();
            _source.RemoveHook(Hook);
        }
    }
}
