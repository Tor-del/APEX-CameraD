using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task ResetConfiguration(bool restart)
    {
        var previous = pipeline.Settings;
        saveTimer.Stop();
        Process? successor = null;
        try
        {
            if (restart)
            {
                var executable = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "APEX CameraD.exe");
                string? assembly = Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? typeof(MainWindow).Assembly.Location : null;
                successor = Process.Start(AppRestart.StartInfo(executable, Environment.ProcessId, assembly));
                if (successor == null)
                    throw new IOException("Application restart failed");
            }

            if (!smokeMode)
                StartupRegistration.Set(false);
            var defaults = store.ResetCurrent();
            pipeline.Update(defaults);
        }
        catch
        {
            if (successor != null)
            {
                try
                {
                    if (!successor.HasExited)
                        successor.Kill();
                }
                catch (InvalidOperationException)
                {
                }
                finally
                {
                    successor.Dispose();
                }
            }

            store.Save(previous);
            pipeline.Update(previous);
            if (!smokeMode)
                StartupRegistration.Set(previous.Ui.StartWithWindows);
            throw;
        }

        successor?.Dispose();
        if (restart)
        {
            rememberRuntimeOnExit = false;
            await Exit();
        }
    }

    async Task ConfirmResetConfiguration()
    {
        if (closing)
            return;
        var answer = System.Windows.MessageBox.Show(
            this,
            T(
                "Сбросить текущую конфигурацию и перезапустить приложение? Пресеты и доступы API/OBS сохранятся.",
                "Reset the current configuration and restart? Presets and API/OBS access will be preserved."
            ),
            T("Сброс настроек", "Reset settings"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No
        );
        if (answer != MessageBoxResult.Yes)
            return;
        try
        {
            await ResetConfiguration(true);
        }
        catch (Exception e)
        {
            System.Windows.MessageBox.Show(this, e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
