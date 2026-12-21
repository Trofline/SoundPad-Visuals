using System;
using Microsoft.Win32;

namespace SoundPad_Visuals.Services
{
    /// <summary>Liest Soundpads Einstellungen aus der Registry (HKCU\Software\Leppsoft\Soundpad\MainFrame).</summary>
    public static class SoundpadRegistry
    {
        private const string MainFrame = @"Software\Leppsoft\Soundpad\MainFrame";

        /// <summary>Rohwert der Tastenkürzel-Zuordnung (z. B. "6:393328|7:65637") oder leer.</summary>
        public static string ReadSameHotkeys()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(MainFrame);
                return key?.GetValue("sameHotkeys") as string ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
