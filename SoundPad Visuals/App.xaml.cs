using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SoundPad_Visuals.Core;

namespace SoundPad_Visuals
{
    public partial class App : Application
    {
        private const string MutexName = "SoundOverlay_SingleInstance_7f3c";
        private const string ShowEventName = "SoundOverlay_ShowWindow_7f3c";

        private Mutex? _mutex;
        private EventWaitHandle? _showEvent;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Animationen mit 40 statt 60 Bildern/s: sieht bei so kurzen Übergängen gleich weich aus, kostet aber weniger.
            System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
                typeof(System.Windows.Media.Animation.Timeline), new FrameworkPropertyMetadata { DefaultValue = 40 });

            if (Array.IndexOf(e.Args, "--selftest") >= 0)
            {
                RunSelfTest();
                return;
            }

            // Nur eine Instanz: ein zweiter Start holt das bestehende Overlay nach vorne.
            _mutex = new Mutex(true, MutexName, out bool isFirst);
            if (!isFirst)
            {
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var waiter = new Thread(() =>
            {
                while (_showEvent.WaitOne())
                    Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.ShowOverlay());
            }) { IsBackground = true };
            waiter.Start();

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            TaskScheduler.UnobservedTaskException += (_, args) => { Log(args.Exception); args.SetObserved(); };
            AppDomain.CurrentDomain.UnhandledException += (_, args) => Log(args.ExceptionObject as Exception);

            base.OnStartup(e);

            var window = new MainWindow();
            MainWindow = window;
            window.Start();
        }

        /// <summary>
        /// Wird von der CI auf Windows aufgerufen: öffnet alle Fenster einmal (lädt also alle XAML-Ressourcen)
        /// und beendet sich mit Code 0 bei Erfolg, 1 bei einem Fehler.
        /// </summary>
        private void RunSelfTest()
        {
            try
            {
                var main = new MainWindow();
                MainWindow = main;
                main.Start();
                main.Show();
                main.LoadDemo();
                main.UpdateLayout();

                int shotIdx = Array.IndexOf(Environment.GetCommandLineArgs(), "--screenshot");
                if (shotIdx >= 0 && shotIdx + 1 < Environment.GetCommandLineArgs().Length)
                {
                    var dir = Environment.GetCommandLineArgs()[shotIdx + 1];
                    Directory.CreateDirectory(dir);
                    SaveShot(main, Path.Combine(dir, "overlay.png"));
                }

                var settings = new SettingsWindow(AppSettings.Load()) { Owner = main };
                settings.Show();
                settings.UpdateLayout();
                {
                    int i = Array.IndexOf(Environment.GetCommandLineArgs(), "--screenshot");
                    if (i >= 0 && i + 1 < Environment.GetCommandLineArgs().Length)
                        SaveShot(settings, Path.Combine(Environment.GetCommandLineArgs()[i + 1], "settings.png"));
                }
                settings.Close();

                var label = new Views.LabelDialog("Test", new AppSettings().StopSound, "", "Strg + F1") { Owner = main };
                label.Show();
                label.UpdateLayout();
                label.Close();

                Dispatcher.BeginInvoke(() =>
                {
                    main.ExitApp();
                    Shutdown(0);
                }, DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Log(ex);
                Shutdown(1);
            }
        }

        private static void SaveShot(Window w, string file)
        {
            w.UpdateLayout();
            var content = (System.Windows.FrameworkElement)w.Content;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(content.ActualWidth * 2), (int)Math.Ceiling(content.ActualHeight * 2), 192, 192,
                System.Windows.Media.PixelFormats.Pbgra32);
            // dunkler Hintergrund, damit Transparenz sichtbar bleibt
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x3f, 0x4a)), null,
                    new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            }
            bmp.Render(dv);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var fs = File.Create(file);
            enc.Save(fs);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Statt kommentarlos abzustürzen: Fehler protokollieren und weiterlaufen.
            Log(e.Exception);
            e.Handled = true;
            MessageBox.Show($"Ein Fehler ist aufgetreten, das Overlay läuft weiter.\n\n{e.Exception.Message}\n\nDetails: {LogPath}",
                "Sound Overlay", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public static string LogPath => Path.Combine(AppSettings.DataDir, "error.log");

        public static void Log(Exception? ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _mutex?.ReleaseMutex(); } catch { }
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}
