using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ApexCamera;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--enable-startup")
        {
            try
            {
                var store = new SettingsStore();
                store.InitializeFirstRun(InitialLanguage.ReadInstallation(AppContext.BaseDirectory));
                StartupRegistration.EnableForInstallation(store);
            }
            catch (Exception exception)
            {
                System.Windows.MessageBox.Show(exception.Message, "APEX CameraD");
                Environment.ExitCode = 1;
            }
            return;
        }

        if (args.Length == 1 && args[0] == "--setup-vcam")
        {
            try
            {
                if (VirtualCameraDevice.Supported)
                {
                    var device = new VirtualCameraDevice();
                    if (!device.Installed)
                        device.Install(false).GetAwaiter().GetResult();
                }
            }
            catch (Exception e)
            {
                System.Windows.MessageBox.Show(e.Message, "APEX CameraD");
                Environment.ExitCode = 1;
            }

            return;
        }

        if ((args.Length == 2 && args[0] is "--install-vcam" or "--remove-vcam") || (args.Length == 1 && args[0] == "--remove-vcam"))
        {
            try
            {
                Environment.ExitCode = VirtualCameraDevice.SetupComponent(args.Length == 2 ? args[1] : "", args[0] == "--remove-vcam");
            }
            catch (Exception e)
            {
                System.Windows.MessageBox.Show(e.Message, "APEX CameraD");
                Environment.ExitCode = 1;
            }

            return;
        }

        if (args.Length == 2 && args[0] == "--vcam-host" && int.TryParse(args[1], out var parent))
        {
            Environment.ExitCode = Task.Run(() => VirtualCameraHost.RunNative(parent)).GetAwaiter().GetResult();
            return;
        }

        if (args.Length == 2 && args[0] == "--capture-host" && int.TryParse(args[1], out var captureParent))
        {
            Environment.ExitCode = CameraCaptureHost.RunSta(captureParent);
            return;
        }

        if (args.Length == 3 && args[0] == "--guide-capture-host" && int.TryParse(args[1], out var guideParent))
        {
            Environment.ExitCode = CameraCaptureHost.RunSta(guideParent, () => new GuideCaptureBackend(args[2]));
            return;
        }

        args = AppRestart.WaitForPreviousInstance(args);
        bool recording = args.Length == 3 && args[0] is "--record-guide" or "--record-guide-obs" or "--record-recognition";
        bool smoke = recording || (args.Length is 2 or 3 && args[0] == "--ui-smoke") || (args.Length == 2 && args[0] is "--close-smoke" or "--update-ui-smoke" or "--update-restart-smoke" or "--art-ui-smoke");
        using var mutex = new Mutex(true, smoke ? @"Local\APEXCameraD.UiSmoke" : @"Local\APEXCameraD.Desktop", out var first);
        if (!first)
            return;
        var app = new System.Windows.Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            if (smoke)
            {
                File.WriteAllText(args[1] + ".error.txt", e.Exception.ToString());
                Environment.ExitCode = 1;
                app.Shutdown();
            }
            else
                System.Windows.MessageBox.Show(e.Exception.Message, "APEX CameraD");
            e.Handled = true;
        };
        Window? splash = null;
        var splashTime = new Stopwatch();
        try
        {
            var store = smoke ? new SettingsStore(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "ui-smoke-data")) : new SettingsStore();
            if (!smoke)
                store.InitializeFirstRun(InitialLanguage.ReadInstallation(AppContext.BaseDirectory));
            if (!smoke && !store.Load().Ui.StartMinimized && !args.Contains("--startup"))
            {
                splash = StartupBrand.Show(store.Load().Ui.Animations);
                splashTime.Start();
            }
            var window = new MainWindow(store, smoke ? 17482 : 17381, smoke, recording ? GuideCaptureBackend.Create(args[2]) : null, startMinimized: args.Contains("--startup"));
            if (smoke && args[0] == "--update-restart-smoke")
                window.LoadUpdateSmokeProfile();
            var startupReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.StartupReady = splash == null ? Task.CompletedTask : startupReady.Task;
            app.MainWindow = window;
            window.ContentRendered += async (_, _) =>
            {
                var currentSplash = splash;
                splash = null;
                if (currentSplash == null)
                    return;
                try
                {
                    currentSplash.Owner = window;
                    await StartupBrand.CloseWhenReady(currentSplash, splashTime.Elapsed);
                }
                finally
                {
                    startupReady.TrySetResult();
                }
            };
            if (smoke)
                window.Loaded += async (_, _) =>
                {
                    await Task.Delay(800);
                    try
                    {
                        if (args[0] == "--record-recognition")
                            await window.RecordRecognition(args[1], args[2]);
                        else if (recording)
                            await window.RecordGuide(args[1], args[0] == "--record-guide-obs");
                        else if (args[0] == "--art-ui-smoke")
                            await window.ArtEffectsUiSmoke(args[1]);
                        else if (args[0] == "--update-ui-smoke")
                            await window.DirectUpdateUiSmoke(args[1]);
                        else if (args[0] is "--close-smoke" or "--update-restart-smoke")
                            await window.ClosingWithoutPromptSmoke(args[1]);
                        else
                            await window.UiSmoke(args[1], args.Length == 3 ? args[2] : null);
                    }
                    catch (Exception e)
                    {
                        File.WriteAllText(args[1] + ".error.txt", e.ToString());
                        Environment.ExitCode = 1;
                    }
                    finally
                    {
                        await window.Exit();
                    }
                };
            app.Run(window);
        }
        catch (Exception e)
        {
            splash?.Close();
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "APEX-CameraD-startup-error.txt"), e.ToString());
            if (smoke)
                File.WriteAllText(args[1] + ".error.txt", e.ToString());
            else
                System.Windows.MessageBox.Show(e.Message, "APEX CameraD");
            Environment.ExitCode = 1;
        }
    }
}
