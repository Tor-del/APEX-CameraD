using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task PresenceSmoke(Func<FrameworkElement, string, Task> capture)
    {
        var original = pipeline.Settings;
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement e)
                yield return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        try
        {
            foreach (var language in new[] {
                "ru",
                "en"
            }

            )
            {
                pipeline.Update(original with
                {
                    Ui = original.Ui with
                    {
                        Language = language
                    },
                    Obs = new(
                        AwayEnabled: true,
                        AwayMode: "camera",
                        AwayEffects: [EffectOptions.Create("vhs") with { VhsShift = 20 }, EffectOptions.Create("disintegrate") with { ParticleAmount = 70 }],
                        AwayDuration: 1500,
                        ReturnDuration: 800,
                        ReturnAssembly: new(true)
                    ),
                    Effects = [EffectOptions.Create("vhs") with { VhsShift = 9 }],
                    VirtualOutput = new(true, "#00FF00")
                });
                expandedEffects.Add("away:vhs");
                page = "presence";
                BuildShell();
                UpdateLayout();
                var group = Elements(body).Single(e => e.Name == "AwayEffectGroup");
                if (!Elements(group).Any(e => e.Name == "AddAwayEffect") || ((Expander)Elements(body).Single(e => e.Name == "ReturnAssemblySettings")).IsExpanded)
                    throw new InvalidOperationException("Away list must be enclosed and return settings initially collapsed");
                var header = Elements(body).OfType<Button>().Single(b => b.Name == "EffectHeader" && b.Tag as string == "away:vhs");
                var card = (FrameworkElement)((FrameworkElement)header.Parent).Parent;
                var sliders = Elements(card).OfType<Slider>().ToArray();
                sliders[1].Value = 22;
                if (pipeline.Settings.Obs.AwayEffects!.Single(e => e.Id == "vhs").VhsShift != 22 || pipeline.Settings.Effects.Single().VhsShift != 9)
                    throw new InvalidOperationException("Away controls modified ordinary effects or failed to save");
                var eye = Elements(card).OfType<Button>().Single(b => b.Name == "EffectEye");
                eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (pipeline.Settings.Obs.AwayEffects!.Single(e => e.Id == "vhs").Enabled || !pipeline.Settings.Effects.Single().Enabled)
                    throw new InvalidOperationException("Away eye affects ordinary effects");
                eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pageScroll!.ScrollToHome();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await capture(this, "presence-" + language);
                pageScroll.ScrollToEnd();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await capture(this, "presence-transitions-" + language);
                page = "obs";
                BuildPage();
                if (Elements(body).Any(e => e.Name == "ObsAwayColor"))
                    throw new InvalidOperationException("Presence controls remain on OBS page");
                page = "vcam";
                BuildPage();
                UpdateLayout();
                var chroma = Elements(body).OfType<CheckBox>().Single(e => e.Name == "VirtualChromaKeyEnabled");
                if (chroma.IsChecked != true)
                    throw new InvalidOperationException("Virtual chroma toggle lost settings");
                await capture(this, "virtual-chroma-" + language);
                page = "camera";
                pipeline.Update(pipeline.Settings with
                {
                    Image = original.Image
                });
                expandedCameraBlocks.Clear();
                BuildPage();
                UpdateLayout();
                if (Elements(body).Any(e => e.Name is "FramingContent" or "SourceCropContent" or "SourceCropLeft" or "SourceCropResolution"))
                    throw new InvalidOperationException("Detailed camera editors must live in dialogs");
                if (!Elements(body).Any(e => e.Name == "EditSourceCrop") || !Elements(body).Any(e => e.Name == "EditFraming"))
                    throw new InvalidOperationException("Camera editor launch actions are missing");
                Apply(s => s with { SourceCrop = s.SourceCrop with { Left = 160 }, Image = s.Image with { Rotation = 90 } });
                var cropToggle = (CheckBox)Elements(body).Single(e => e.Name == "SourceCropEnabled");
                cropToggle.IsChecked = false;
                if (pipeline.Settings.SourceCrop.Enabled || pipeline.Settings.SourceCrop.Left != 160)
                    throw new InvalidOperationException("Disabling crop lost its stored margins");
                cropToggle.IsChecked = true;
                var framingToggle = (CheckBox)Elements(body).Single(e => e.Name == "FramingEnabled");
                framingToggle.IsChecked = false;
                if (pipeline.Settings.ActiveImage.Rotation != 0 || pipeline.Settings.Image.Rotation != 90)
                    throw new InvalidOperationException("Framing toggle lost saved parameters");
                pageScroll!.ScrollToEnd();
                await capture(this, "camera-editors-" + language);
                pipeline.Update(pipeline.Settings with
                {
                    SourceCrop = new()
                });
            }
        }
        finally
        {
            pipeline.Update(original);
            BuildShell();
        }
    }
}
