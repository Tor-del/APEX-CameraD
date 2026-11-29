using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ApexCamera;

// Editor geometry uses normalized coordinates in the untransformed source image.
public sealed class CropEditorSurface : FrameworkElement
{
    public ImageSource? Frame
    {
        get; set;
    }
    public int SourceWidth
    {
        get; set;
    }
    public int SourceHeight
    {
        get; set;
    }
    public string EmptyMessage { get; set; } = "";

    Rect selection = new(0, 0, 1, 1);

    public event Action? SelectionChanged;

    public Rect Selection
    {
        get => selection;
        set
        {
            var bounded = CropMagnet.Constrain(value);
            if (selection == bounded)
                return;
            selection = bounded;
            InvalidateVisual();
            SelectionChanged?.Invoke();
        }
    }

    public event Action? DragCompleted;

    public bool Guides { get; set; } = true;
    public bool StandardGuides
    {
        get; set;
    }
    public bool Magnetic
    {
        get; set;
    }
    public bool Uniform
    {
        get; set;
    }

    Rect imageRect, start;
    Point origin;
    int handle = -1;
    static readonly SolidColorBrush guideBrush = FrozenBrush(Color.FromArgb(220, 220, 225, 230)), labelBrush = FrozenBrush(Color.FromArgb(210, 25, 29, 35)), shadeBrush = FrozenBrush(Color.FromArgb(150, 0, 0, 0));
    static readonly Pen guidePen = FrozenPen(guideBrush, 1.3, true), selectionPen = FrozenPen(Brushes.DeepSkyBlue, 2), handlePen = FrozenPen(Brushes.DeepSkyBlue, 1);
    readonly Dictionary<(int, int, double), FormattedText> labels = [];

    static SolidColorBrush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    static Pen FrozenPen(Brush brush, double width, bool dashed = false)
    {
        var pen = new Pen(brush, width);
        if (dashed)
            pen.DashStyle = DashStyles.Dash;
        pen.Freeze();
        return pen;
    }

    Point[] Corners(Rect r) => [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft];
    Rect Display(Rect r) => new(imageRect.X + r.X * imageRect.Width, imageRect.Y + r.Y * imageRect.Height, r.Width * imageRect.Width, r.Height * imageRect.Height);

    public CropEditorSurface()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.Cross;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
        if (Frame == null)
        {
            var text = new FormattedText(
                EmptyMessage,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),
                14,
                Brushes.LightGray,
                VisualTreeHelper.GetDpi(this).PixelsPerDip
            )
            {
                MaxTextWidth = Math.Max(1, ActualWidth - 48),
                TextAlignment = TextAlignment.Center
            };
            dc.DrawText(text, new Point(24, Math.Max(16, (ActualHeight - text.Height) / 2)));
            return;
        }

        double scale = Math.Min(ActualWidth / Frame.Width, ActualHeight / Frame.Height);
        imageRect = new((ActualWidth - Frame.Width * scale) / 2, (ActualHeight - Frame.Height * scale) / 2, Frame.Width * scale, Frame.Height * scale);
        dc.DrawImage(Frame, imageRect);
        double sourceWidth = SourceWidth > 0 ? SourceWidth : Frame.Width, sourceHeight = SourceHeight > 0 ? SourceHeight : Frame.Height;
        if (Guides)
        {
            if (StandardGuides)
            {
                var placedLabels = new List<Rect>();
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                foreach (var size in SourceCropOptions.StandardSizes.Where(s => s.Width <= sourceWidth && s.Height <= sourceHeight))
                {
                    var guide = Display(CropMagnet.Guide(Selection, size.Width / sourceWidth, size.Height / sourceHeight));
                    dc.DrawRectangle(null, guidePen, guide);
                    var key = (size.Width, size.Height, dpi);
                    if (!labels.TryGetValue(key, out var label))
                        labels[key] = label = new FormattedText(
                            $"{size.Width} × {size.Height}",
                            System.Globalization.CultureInfo.CurrentUICulture,
                            FlowDirection.LeftToRight,
                            new Typeface("Segoe UI Semibold"),
                            11,
                            guideBrush,
                            dpi
                        );
                    double labelX = guide.X + 2, labelY = guide.Y + 2;
                    var labelBounds = new Rect(labelX, labelY, label.Width + 10, label.Height + 4);
                    if (!placedLabels.Any(r => r.IntersectsWith(labelBounds)))
                    {
                        placedLabels.Add(labelBounds);
                        dc.DrawRectangle(labelBrush, null, labelBounds);
                        dc.DrawText(label, new Point(labelX + 5, labelY + 2));
                    }
                }
            }
            else
                foreach (var ratio in new[] {
                    1d,
                    4d / 3,
                    16d / 9
                }

                )
                {
                    double w = Math.Min(imageRect.Width, imageRect.Height * ratio), h = w / ratio;
                    dc.DrawRectangle(null, guidePen, new Rect(imageRect.X + (imageRect.Width - w) / 2, imageRect.Y + (imageRect.Height - h) / 2, w, h));
                }
        }

        var selected = Display(Selection);
        dc.DrawRectangle(shadeBrush, null, new Rect(imageRect.Left, imageRect.Top, imageRect.Width, Math.Max(0, selected.Top - imageRect.Top)));
        dc.DrawRectangle(shadeBrush, null, new Rect(imageRect.Left, selected.Bottom, imageRect.Width, Math.Max(0, imageRect.Bottom - selected.Bottom)));
        dc.DrawRectangle(shadeBrush, null, new Rect(imageRect.Left, selected.Top, Math.Max(0, selected.Left - imageRect.Left), selected.Height));
        dc.DrawRectangle(shadeBrush, null, new Rect(selected.Right, selected.Top, Math.Max(0, imageRect.Right - selected.Right), selected.Height));
        dc.DrawRectangle(null, selectionPen, selected);
        foreach (var corner in Corners(selected))
            dc.DrawRectangle(Brushes.White, handlePen, new Rect(corner.X - 6, corner.Y - 6, 12, 12));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Frame == null || imageRect.Width <= 0)
            return;
        var p = e.GetPosition(this);
        var corners = Corners(Display(Selection));
        handle = Array.FindIndex(corners, c => (c - p).Length <= 16);
        if (handle < 0 && !Display(Selection).Contains(p))
            return;
        origin = p;
        start = Selection;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured)
            return;
        var p = e.GetPosition(this);
        double dx = (p.X - origin.X) / imageRect.Width, dy = (p.Y - origin.Y) / imageRect.Height;
        if (handle < 0)
            Selection = CropMagnet.Move(start, dx, dy);
        else
        {
            bool left = handle is 0 or 3, top = handle is 0 or 1;
            double ax = left ? start.Right : start.Left, ay = top ? start.Bottom : start.Top;
            double maxW = left ? ax : 1 - ax, maxH = top ? ay : 1 - ay, minW = Uniform ? .25 : 2 / (SourceWidth > 0 ? SourceWidth : Frame?.Width ?? 200), minH = Uniform ? .25 : 2 / (SourceHeight > 0 ? SourceHeight : Frame?.Height ?? 200);
            double w = Math.Clamp(start.Width + (left ? -dx : dx), Math.Min(minW, maxW), maxW), h = Math.Clamp(start.Height + (top ? -dy : dy), Math.Min(minH, maxH), maxH);
            if (Uniform)
            {
                w = h = Math.Min(Math.Min(w, h), Math.Min(left ? ax : 1 - ax, top ? ay : 1 - ay));
                w = h = Math.Max(.25, w);
            }

            Selection = new(left ? ax - w : ax, top ? ay - h : ay, w, h);
        }

        if (handle >= 0 && Magnetic && Guides && StandardGuides && Frame != null)
            Selection = CropMagnet.Snap(
                Selection,
                SourceWidth > 0 ? SourceWidth : Frame.Width,
                SourceHeight > 0 ? SourceHeight : Frame.Height,
                imageRect.Width,
                imageRect.Height,
                handle
            );
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            DragCompleted?.Invoke();
            e.Handled = true;
        }
    }
}

public static class CropMagnet
{
    public static Rect Constrain(Rect r)
    {
        if (r.IsEmpty || !double.IsFinite(r.X) || !double.IsFinite(r.Y) || !double.IsFinite(r.Width) || !double.IsFinite(r.Height))
            return new(0, 0, 1, 1);
        double w = Math.Clamp(r.Width, .000001, 1), h = Math.Clamp(r.Height, .000001, 1);
        return new(Math.Clamp(r.X, 0, 1 - w), Math.Clamp(r.Y, 0, 1 - h), w, h);
    }

    public static Rect Move(Rect start, double dx, double dy)
    {
        var r = Constrain(start);
        return new(Math.Clamp(r.X + dx, 0, 1 - r.Width), Math.Clamp(r.Y + dy, 0, 1 - r.Height), r.Width, r.Height);
    }

    public static Rect Guide(Rect selection, double width, double height) => Constrain(new Rect(selection.X + selection.Width / 2 - width / 2, selection.Y + selection.Height / 2 - height / 2, width, height));

    public static Rect Snap(Rect r, double width, double height, double displayWidth, double displayHeight, int handle)
    {
        // The guides move with the selection, so moving a region must never snap its position.
        if (handle < 0)
            return r;
        double tolerance = 10;
        Rect best = r;
        double distance = double.MaxValue;
        foreach (var size in SourceCropOptions.StandardSizes.Where(s => s.Width <= width && s.Height <= height))
        {
            double w = size.Width / width, h = size.Height / height;
            if (handle >= 0)
            {
                double delta = Math.Abs(w - r.Width) * displayWidth + Math.Abs(h - r.Height) * displayHeight;
                if (delta > tolerance * 2 || delta >= distance)
                    continue;
                bool left = handle is 0 or 3, top = handle is 0 or 1;
                double x = left ? r.Right - w : r.X, y = top ? r.Bottom - h : r.Y;
                if (x < 0 || y < 0 || x + w > 1 || y + h > 1)
                    continue;
                best = new(x, y, w, h);
                distance = delta;
            }
        }

        return best;
    }
}
