using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SoundPad_Visuals.Services
{
    /// <summary>
    /// Spricht mit Soundpad über dessen offizielle Remote-Control-Pipe (\\.\pipe\sp_remote_control).
    /// Damit kann das Overlay Sounds per Klick abspielen und die aktuelle Liste live abfragen.
    /// </summary>
    public static class SoundpadRemote
    {
        private const string PipeName = "sp_remote_control";
        private static readonly SemaphoreSlim Gate = new(1, 1); // Soundpad verträgt nur eine Anfrage gleichzeitig

        public static bool IsRunning
        {
            get
            {
                try { return Process.GetProcessesByName("Soundpad").Length > 0; }
                catch { return false; }
            }
        }

        public static async Task<bool> PlayAsync(int index)
        {
            var r = await SendAsync($"DoPlaySound({index})");
            return r != null && r.StartsWith("R-200", StringComparison.Ordinal);
        }

        public static async Task<bool> StopAsync()
        {
            var r = await SendAsync("DoStopSound()");
            return r != null && r.StartsWith("R-200", StringComparison.Ordinal);
        }

        /// <summary>Aktuelle Soundliste als XML oder null, wenn Soundpad nicht erreichbar ist.</summary>
        public static async Task<string?> GetSoundlistAsync()
        {
            var r = await SendAsync("GetSoundlist()", expectXml: true);
            return r != null && r.TrimStart().StartsWith("<", StringComparison.Ordinal) ? r : null;
        }

        public static async Task<string?> SendAsync(string command, bool expectXml = false, int timeoutMs = 1500)
        {
            if (!IsRunning) return null;

            await Gate.WaitAsync();
            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(Math.Min(timeoutMs, 600), cts.Token);

                bool messageMode = false;
                try { pipe.ReadMode = PipeTransmissionMode.Message; messageMode = true; } catch { }

                var bytes = Encoding.UTF8.GetBytes(command);
                await pipe.WriteAsync(bytes, cts.Token);
                await pipe.FlushAsync(cts.Token);

                using var ms = new MemoryStream();
                var buffer = new byte[64 * 1024];
                while (true)
                {
                    int read = await pipe.ReadAsync(buffer, cts.Token);
                    if (read <= 0) break;
                    ms.Write(buffer, 0, read);

                    if (messageMode)
                    {
                        if (pipe.IsMessageComplete) break;
                        continue;
                    }

                    // Byte-Modus: bei XML weiterlesen, bis die Liste vollständig ist.
                    if (!expectXml) break;
                    var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length).TrimEnd('\0', ' ', '\r', '\n');
                    if (text.EndsWith("</Soundlist>", StringComparison.Ordinal) || text.EndsWith("/>", StringComparison.Ordinal) && !text.Contains("<Soundlist") || text.StartsWith("R-", StringComparison.Ordinal))
                        break;
                }

                return Encoding.UTF8.GetString(ms.ToArray()).TrimEnd('\0');
            }
            catch
            {
                return null; // Soundpad nicht erreichbar / Timeout
            }
            finally
            {
                Gate.Release();
            }
        }
    }
}
