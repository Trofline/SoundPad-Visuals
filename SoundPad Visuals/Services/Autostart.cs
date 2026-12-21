using System;
using Microsoft.Win32;

namespace SoundPad_Visuals.Services
{
    /// <summary>Mit Windows starten (Eintrag unter HKCU\...\Run, keine Adminrechte nötig).</summary>
    public static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SoundOverlay";

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                    return key?.GetValue(ValueName) is string;
                }
                catch { return false; }
            }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled && Environment.ProcessPath is string exe)
                    key.SetValue(ValueName, $"\"{exe}\"");
                else
                    key.DeleteValue(ValueName, false);
            }
            catch { /* ohne Rechte einfach ignorieren */ }
        }
    }
}
