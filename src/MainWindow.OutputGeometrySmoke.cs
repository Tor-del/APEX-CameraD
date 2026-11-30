using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task OutputGeometrySmoke(Func<FrameworkElement, string, Task> capture)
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
                foreach (var id in new[] {
                    "crop",
                    "transform"
                }

                )
                {
                    var effect = id == "crop" ? EffectOptions.Create(id) with
                    {
                        CropLeft = 12,
                        CropRight = 8,
                        CropTop = 15,
                        CropBottom = 5
                    } : EffectOptions.Create(id) with
                    {
                        TransformScaleX = 75,
                        TransformScaleY = 75,
                        TransformX = 6,
                        TransformRotation = 15,
                        TransformRotationX = 25,
                        TransformRotationY = -30,
                        TransformZ = 20,
                        TransformFlipX = true
                    };
                    pipeline.Update(original with
                    {
                        Ui = original.Ui with
                        {
                            Language = language
                        },
                        Effects = [effect]
                    });
                    expandedEffects.Add(id);
                    page = "effects";
                    BuildShell();
                    UpdateLayout();
                    var sliders = Elements(body).OfType<Slider>().ToArray();
                    if (sliders.Length != (id == "crop" ? 5 : 9) || Elements(body).OfType<ComboBox>().Any())
                        throw new InvalidOperationException("Output geometry controls are incomplete or show a person scope");
                    sliders[0].Value = id == "crop" ? 30 : 80;
                    if (id == "transform")
                    {
                        sliders[4].Value = 40;
                        sliders[5].Value = -25;
                        sliders[6].Value = 50;
                        sliders[7].Value = 30;
                    }
                    var stored = pipeline.Settings.Effects.Single();
                    if ((id == "crop" ? stored.CropLeft != 30 : stored.TransformScaleX != 80) || pipeline.Settings.Image != original.Image)
                        throw new InvalidOperationException("Post geometry changed source transforms or failed to save");
                    if (id == "transform" && (stored.TransformZ != 40 || stored.TransformRotationX != -25 || stored.TransformRotationY != 50 || stored.TransformRotation != 30))
                        throw new InvalidOperationException("3D axis controls do not update their corresponding parameters");
                    pageScroll!.ScrollToHome();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    await capture(this, "geometry-" + id + "-" + language);
                    pageScroll.ScrollToEnd();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    await capture(this, "geometry-" + id + "-bottom-" + language);
                    string reset = id == "crop" ? T("Сбросить обрезку", "Reset crop") : T("Сбросить трансформацию", "Reset transform");
                    Elements(body).OfType<Button>().Single(b => b.Content as string == reset).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (pipeline.Settings.Effects.Single() != EffectOptions.Create(id))
                        throw new InvalidOperationException("Output geometry reset did not restore defaults");
                }
        }
        finally
        {
            pipeline.Update(original);
            BuildShell();
        }
    }
}
