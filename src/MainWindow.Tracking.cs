using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    TextBlock? trackingSummary;
    TextBlock? faceSummary;
    TextBlock? handSummary;

    void RecognitionPage(string module)
    {
        var m = pipeline.Settings.Models;
        var execution = m.Processing(module);
        var title = module switch
        {
            "face" => T("Распознавание лица", "Face recognition"),
            "hands" => T("Распознавание жестов", "Hand gestures"),
            _ => T("Положение тела", "Body landmarks")
        };
        body.Children.Add(Heading(title));
        bool enabled = module switch
        {
            "face" => m.Face,
            "hands" => m.Hands,
            _ => m.Pose
        };
        bool show = module switch
        {
            "face" => pipeline.Settings.Ui.ShowFaceLandmarks,
            "hands" => pipeline.Settings.Ui.ShowHandLandmarks,
            _ => pipeline.Settings.Ui.ShowSkeleton
        };
        body.Children.Add(Toggle(
                T("Включить распознавание", "Enable recognition"),
                enabled,
                v => Apply(s => s with
                {
                    Models = module switch
                    {
                        "face" => s.Models with { Face = v },
                        "hands" => s.Models with { Hands = v },
                        _ => s.Models with { Pose = v }
                    }
                })
            ));
        body.Children.Add(Toggle(
                T("Показывать предпросмотр", "Show preview"),
                show,
                v => Apply(s => s with
                {
                    Ui = module switch
                    {
                        "face" => s.Ui with { ShowFaceLandmarks = v },
                        "hands" => s.Ui with { ShowHandLandmarks = v },
                        _ => s.Ui with { ShowSkeleton = v }
                    }
                })
            ));
        void SetExecution(RecognitionOptions value) => Apply(s => s with
        {
            Models = module switch
            {
                "face" => s.Models with { FaceProcessing = value },
                "hands" => s.Models with { HandsProcessing = value },
                _ => s.Models with { PoseProcessing = value }
            }
        });
        var advanced = new StackPanel
        {
            Margin = new Thickness(12, 0, 12, 12)
        };
        advanced.Children.Add(Choice(
                T("Где выполнять модель", "Model backend"),
                ["Auto", "CPU", "GPU"],
                execution.Backend,
                v => SetExecution(pipeline.Settings.Models.Processing(module) with { Backend = v }),
                [T("Автоматически", "Automatic"), "CPU", "GPU · DirectML"]
            ));
        advanced.Children.Add(Range(
                T("Результатов в секунду", "Results per second"),
                execution.Hz,
                1,
                30,
                1,
                v => SetExecution(pipeline.Settings.Models.Processing(module) with { Hz = (int)v })
            ));
        advanced.Children.Add(Range(
                T("Порог уверенности модели", "Model confidence threshold"),
                execution.Confidence,
                .1,
                .95,
                .05,
                v => SetExecution(pipeline.Settings.Models.Processing(module) with { Confidence = (float)v })
            ));
        if (module == "face")
            advanced.Children.Add(Range(
                    T("Сглаживание точек лица", "Face landmark smoothing"),
                    m.FaceSmoothing,
                    0,
                    .9,
                    .05,
                    v => Apply(s => s with { Models = s.Models with { FaceSmoothing = (float)v } })
                ));
        advanced.Children.Add(Btn(
                T("Восстановить параметры обработки", "Reset processing defaults"),
                () =>
                {
                    SetExecution(new(Confidence: module == "hands" ? .65f : module == "face" ? .6f : .5f));
                    if (module == "face")
                        Apply(s => s with { Models = s.Models with { FaceSmoothing = .35f } });
                    BuildPage();
                }
            ));
        advanced.Children.Add(modelStatus);
        body.Children.Add(new Expander { Name = "RecognitionAdvanced", Header = T("Расширенные настройки", "Advanced settings"), Content = advanced, Foreground = foreground, Margin = new Thickness(0, 6, 0, 16) });
        AddRecognitionRules(module);
        AddAttachments(module);
        var summary = Paragraph("");
        summary.Name = "RecognitionSummary";
        summary.Margin = new Thickness(0);
        var footer = new StackPanel();
        var footerHeading = Heading(
            module == "face" ? T("Лицо сейчас", "Face now") : module == "hands" ? T("Жесты сейчас", "Gestures now") : T("Положение сейчас", "Pose now"),
            16
        );
        footerHeading.Margin = new Thickness(0, 0, 0, 5);
        footer.Children.Add(footerHeading);
        footer.Children.Add(summary);
        if (module == "face")
            faceSummary = summary;
        else if (module == "hands")
            handSummary = summary;
        else
            trackingSummary = summary;
        if (recognitionFooter != null)
        {
            recognitionFooter.Child = footer;
            recognitionFooter.Visibility = Visibility.Visible;
        }

        UpdateTrackingSummary();
    }

    void UpdateTrackingSummary()
    {
        UpdateFaceSummary();
        UpdateHandSummary();
        if (trackingSummary == null)
            return;
        if (!pipeline.Settings.Models.Pose)
        {
            trackingSummary.Text = T("Распознавание выключено", "Recognition is off");
            return;
        }

        if (pipeline.Tracking.Pose.State == "error")
        {
            trackingSummary.Text = T("Ошибка модели. Подробности в расширенных настройках.", "Model error. See advanced settings.");
            return;
        }

        if (pipeline.CameraState != "running")
        {
            trackingSummary.Text = T("Ожидание камеры. Запустите её кнопкой слева.", "Waiting for the camera. Start it with the button on the left.");
            return;
        }

        var latest = pipeline.Tracking.Latest;
        if (latest == null || Clock.Ms - latest.CapturedMs > 500)
        {
            trackingSummary.Text = T("Ожидание результата модели.", "Waiting for model results.");
            return;
        }

        if (latest.State != "present")
        {
            trackingSummary.Text = T("Положение не определено. Покажите голову, плечи и руки.", "Pose not detected. Keep your head, shoulders and arms visible.");
            return;
        }

        var threshold = pipeline.Settings.Models.Processing("pose").Confidence;
        int visible = latest.Points.Count(p => p.Confidence >= threshold);
        string Arm(string side)
        {
            var wrist = latest.Points.FirstOrDefault(p => p.Name == side + "_wrist");
            var shoulder = latest.Points.FirstOrDefault(p => p.Name == side + "_shoulder");
            return wrist == null || shoulder == null || wrist.Confidence < threshold || shoulder.Confidence < threshold ? T("не видна уверенно", "not tracked confidently") : PoseGeometry.ArmRaised(latest, side, threshold) ? T("поднята", "raised") : T("не поднята", "not raised");
        }

        trackingSummary.Text = T("Человек обнаружен", "Person detected") + $" · {visible}/17 · " + T("Левая рука: ", "Left arm: ") + Arm("left") + " · " + T("Правая: ", "Right: ") + Arm("right");
    }

    string GestureName(string gesture) => gesture switch
    {
        "thumbs_up" => T("Большой палец вверх", "Thumbs up"),
        "open_palm" => T("Открытая ладонь", "Open palm"),
        "fist" => T("Кулак", "Fist"),
        "victory" => "V",
        _ => T("Жест не определён", "Unknown gesture")
    };

    void UpdateHandSummary()
    {
        if (handSummary == null)
            return;
        if (!pipeline.Settings.Models.Hands)
        {
            handSummary.Text = T("Распознавание выключено", "Recognition is off");
            return;
        }

        if (pipeline.Tracking.Hands.State == "error")
        {
            handSummary.Text = T("Ошибка модели. Подробности в расширенных настройках.", "Model error. See advanced settings.");
            return;
        }

        var r = pipeline.Tracking.LatestHands;
        if (r == null || Clock.Ms - r.CapturedMs > 500)
        {
            handSummary.Text = T("Ожидание свежего изображения кистей. Запустите камеру слева.", "Waiting for fresh hand frames. Start the camera on the left.");
            return;
        }

        handSummary.Text = r.Hands.Length == 0 ? T("Кисти не найдены. Покажите ладонь целиком, не закрывая пальцы.", "No hands found. Show the entire hand with fingers visible.") : string.Join(
            "\n",
            r.Hands.Select((h, i) => T("Кисть ", "Hand ") + (i + 1) + " · " + GestureName(h.Gesture) + $" · {h.Confidence:P0} · 21 " + T("точка", "landmarks"))
        );
    }

    void UpdateFaceSummary()
    {
        if (faceSummary == null)
            return;
        if (!pipeline.Settings.Models.Face)
        {
            faceSummary.Text = T("Распознавание выключено", "Recognition is off");
            return;
        }

        if (pipeline.Tracking.Face.State == "error")
        {
            faceSummary.Text = T("Ошибка модели. Подробности в расширенных настройках.", "Model error. See advanced settings.");
            return;
        }

        if (pipeline.CameraState != "running")
        {
            faceSummary.Text = T("Ожидание камеры. Запустите её кнопкой слева.", "Waiting for the camera. Start it on the left.");
            return;
        }

        var result = pipeline.Tracking.LatestFace;
        if (result == null || Clock.Ms - result.CapturedMs > 500)
        {
            faceSummary.Text = T("Ожидание свежих результатов лица…", "Waiting for fresh face results…");
            return;
        }

        if (result.State != "present")
        {
            faceSummary.Text = T(
                "Лицо пока не найдено. Посмотрите в камеру; глаза и рот должны быть видны и достаточно освещены.",
                "Face not found. Face the camera with your eyes and mouth visible and adequately lit."
            );
            return;
        }

        string location = "";
        if (result.Bounds is { } bounds)
        {
            var center = PoseGeometry.ToOutput(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2, pipeline.Settings.Image);
            location = (center.X < .4 ? T("слева", "left") : center.X > .6 ? T("справа", "right") : T("по центру", "center")) + ", " + (center.Y < .4 ? T("сверху", "upper") : center.Y > .6 ? T("снизу", "lower") : T("по вертикали в центре", "vertically centered"));
        }

        faceSummary.Text = T("Лицо найдено", "Face detected") + $" · {result.Confidence:P0} · " + location + "\n" + T("Наклон: ", "Roll: ") + $"{result.Measurements?.RollDegrees:0.0}° · " + T("Улыбка: ", "Smile: ") + $"{result.Measurements?.SmileScore:0.00}";
    }
}
