using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task WorkflowSmoke(Func<FrameworkElement, string, Task> capture)
    {
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element)
                yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        timer.Stop();
        try
        {
            ShowCameraNotice(T(
                    "Камера занята другим приложением. Освободите её и повторите запуск.",
                    "Camera is in use by another application. Release it and try again."
                ));
            ShowVirtualNotice(T("Компонент виртуальной камеры требует обновления.", "The virtual camera component needs an update."));
            if (!SystemParameters.HighContrast && new[] {
                retryCaptureButton!,
                updateVirtualButton!
            }.Any(b => b.Background is not SolidColorBrush brush || brush.Color.R < brush.Color.G + 30))
                throw new InvalidOperationException("Error actions must use a red background");
            await capture(this, "camera-access-notice");
            if (cameraNotice!.TranslatePoint(new Point(), this).Y < ActualHeight * .5 || virtualNotice?.Visibility != Visibility.Visible || retryCaptureButton == null || updateVirtualButton == null)
                throw new InvalidOperationException("Actionable errors are not docked at the bottom");
            if (cameraNotice?.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Camera ownership notice is hidden");
            ShowCameraNotice(null);
            ShowVirtualNotice(null);
        }
        finally
        {
            timer.Start();
        }

        var splash = StartupBrand.Show();
        var splashTime = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await capture(splash, "startup-splash");
            if (!splash.AllowsTransparency || Elements(splash).OfType<Grid>().All(g => g.Clip is not RectangleGeometry { RadiusX: 18 }))
                throw new InvalidOperationException("Startup splash corners are not clipped");
            if (!SystemParameters.HighContrast && Elements(splash).OfType<Border>().Single(b => b.Name == "SplashCard").Effect is not System.Windows.Media.Effects.DropShadowEffect)
                throw new InvalidOperationException("Startup splash has no window shadow");
            var closeSplash = StartupBrand.CloseWhenReady(splash, splashTime.Elapsed);
            bool dispatcherResponsive = false;
            await Dispatcher.InvokeAsync(() => dispatcherResponsive = true, DispatcherPriority.Background);
            await closeSplash;
            if (!dispatcherResponsive || splashTime.Elapsed < StartupBrand.MinimumDisplayTime || splash.IsVisible)
                throw new InvalidOperationException("Startup splash must remain for two seconds without blocking the dispatcher");
        }
        finally
        {
            splash.Close();
        }

        var original = pipeline.Settings;
        page = "vcam";
        BuildPage();
        pageScroll!.ScrollToHome();
        await capture(this, "virtual-camera");
        if (virtualCamera.Active)
            throw new InvalidOperationException("Virtual camera was enabled without user action");
        if (virtualPreview == null)
            AddVirtualPreview();
        UpdateLayout();
        if (virtualPreview?.Source == null)
            throw new InvalidOperationException("Virtual output preview did not show the source-off slate");
        await capture(this, "virtual-output-preview");
        page = "obs";
        BuildPage();
        pageScroll!.ScrollToHome();
        UpdateLayout();
        var url = (TextBox)Elements(body).Single(e => e.Name == "ObsUrl");
        var row = (Grid)Elements(body).Single(e => e.Name == "ObsLinkRow");
        if (!url.IsReadOnly || url.Text != server.ObsUrl || row.Children.OfType<Button>().Count() != 2)
            throw new InvalidOperationException("OBS URL actions are not beside the read-only input");
        await capture(this, "obs-url");
        foreach (var module in new[] {
            "face",
            "hands",
            "pose"
        }

        )
        {
            page = module;
            BuildPage();
            var type = (TextBox)Elements(body).First(e => e.Name == "RecognitionGestureType");
            if (!type.IsReadOnly || type.Text == "")
                throw new InvalidOperationException("Gesture type is not read-only in " + module);
        }

        page = "camera";
        BuildPage();
        await Task.Delay(50);
        UpdateLayout();
        var quality = (Grid)Elements(body).Single(e => e.Name == "CameraQualityRow");
        var choices = Elements(quality).OfType<ComboBox>().ToArray();
        if (choices.Length != 3 || choices.Select(c => Math.Round(c.TranslatePoint(new Point(), this).Y)).Distinct().Count() != 1)
            throw new InvalidOperationException("Camera quality selectors do not share a row");
        await capture(this, "camera-quality");
        var active = store.ActivePresetId!;
        store.Save(original);
        var id = store.CreatePreset("Эфир — копия", original with
        {
            Effects = [EffectOptions.Create("sepia")]
        });
        page = "presets";
        BuildPage();
        UpdateLayout();
        var activate = (CheckBox)Elements(body).Single(e => e.Name == "ActivatePreset" && (string)e.Tag == id);
        activate.IsChecked = true;
        activate.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (store.ActivePresetId != id || pipeline.Settings.Effects.Single().Id != "sepia")
            throw new InvalidOperationException("Preset selection did not activate its configuration");
        Apply(s => s with { Effects = [s.Effects[0] with { Intensity = 42 }] });
        await Task.Delay(500);
        if (store.ReadPreset(id).Effects.Single().Intensity != 42)
            throw new InvalidOperationException("Active preset was not autosaved");
        pageScroll.ScrollToHome();
        await capture(this, "presets-active");
        var more = (Button)Elements(body).First(e => e.Name == "PresetMore");
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (more.ContextMenu?.Items.Count != 4)
            throw new InvalidOperationException("Preset menu must have four actions");
        await capture(more.ContextMenu, "preset-menu");
        more.ContextMenu.IsOpen = false;
        var selected = (CheckBox)Elements(body).Single(e => e.Name == "ActivatePreset" && (string)e.Tag == id);
        selected.IsChecked = false;
        selected.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        if (store.ActivePresetId != null || pipeline.Settings.Effects.Single().Intensity != 42)
            throw new InvalidOperationException("Unchecking a preset must retain settings without an active preset");
        await ActivatePreset(active);
        store.DeletePreset(id);
        pipeline.Update(original);
        store.Save(original);
    }
}
