using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed class AttachmentMedia
{
    readonly ConcurrentDictionary<string, (string Path, RawFrame Frame)> videos = [];
    readonly Dictionary<string, (string Path, RawFrame Frame)> images = []; // render worker only

    public ConcurrentDictionary<string, string> Errors { get; } = [];

    public static bool IsVideo(string path) => new[] {
        ".mp4",
        ".webm",
        ".wmv",
        ".avi",
        ".mov",
        ".m4v"
    }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsImage(string path) => new[] {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp"
    }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public void SetVideo(string id, string path, RawFrame? frame)
    {
        if (frame == null)
            videos.TryRemove(id, out _);
        else
        {
            videos[id] = (path, frame);
            Errors.TryRemove(id, out _);
        }
    }

    public RawFrame? Get(MediaAttachment attachment)
    {
        if (IsVideo(attachment.Media))
            return videos.TryGetValue(attachment.Id, out var video) && video.Path == attachment.Media ? video.Frame : null;
        if (!IsImage(attachment.Media))
            throw new InvalidDataException("Unsupported attachment media format");
        if (images.TryGetValue(attachment.Id, out var cached) && cached.Path == attachment.Media)
            return cached.Frame;
        if (!File.Exists(attachment.Media))
            throw new FileNotFoundException("Attachment image missing", attachment.Media);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(attachment.Media);
        bitmap.EndInit();
        bitmap.Freeze();
        BitmapSource image = bitmap;
        double reduction = Math.Min(1, 2048d / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight));
        if (reduction < 1)
        {
            image = new TransformedBitmap(bitmap, new ScaleTransform(reduction, reduction));
            image.Freeze();
        }

        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        var bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(bytes, converted.PixelWidth * 4, 0);
        var frame = new RawFrame(0, 0, DateTimeOffset.UtcNow, converted.PixelWidth, converted.PixelHeight, bytes);
        images[attachment.Id] = (attachment.Media, frame);
        Errors.TryRemove(attachment.Id, out _);
        return frame;
    }

    public void SettingsChanged(MediaAttachment[] previous, MediaAttachment[] next)
    {
        var paths = next.Where(a => a.Enabled && a.Media != "").ToDictionary(a => a.Id, a => a.Media);
        foreach (var a in previous)
            if (!paths.TryGetValue(a.Id, out var path) || path != a.Media)
            {
                Errors.TryRemove(a.Id, out _);
                videos.TryRemove(a.Id, out _);
            }
    }

    public void Prune(MediaAttachment[] attachments)
    {
        var active = attachments.Where(a => a.Enabled && a.Media != "").ToDictionary(a => a.Id, a => a.Media);
        var keys = active.Keys.ToHashSet();
        foreach (var key in images.Keys.Where(k => !active.TryGetValue(k, out var path) || path != images[k].Path).ToArray())
            images.Remove(key);
        foreach (var key in videos.Keys.Where(k => !keys.Contains(k)))
            videos.TryRemove(key, out _);
        foreach (var key in Errors.Keys.Where(k => !keys.Contains(k)))
            Errors.TryRemove(key, out _);
    }
}
