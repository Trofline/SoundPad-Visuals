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
                main.UpdateLayout();

                var settings = new SettingsWindow(AppSettings.Load()) { Owner = main };
                settings.Show();
                settings.UpdateLayout();
                settings.Close();

                var label = new Views.LabelDialog("Test", "", "Strg + F1") { Owner = main };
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
