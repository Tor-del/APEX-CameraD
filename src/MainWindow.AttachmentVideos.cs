using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class MainWindow
{
    sealed class AttachmentVideo(string id, string path)
    {
        public string Id = id, Path = path;
        public MediaPlayer Player = new()
        {
            IsMuted = true,
            Volume = 0
        };
        public bool Active = true;
    }

    readonly Dictionary<string, AttachmentVideo> attachmentVideos = [];

    AttachmentMedia VideoMedia(string id) => id == VideoPipeline.PresenceMediaId ? pipeline.PresenceMedia : pipeline.AttachmentMedia;

    void SyncAttachmentVideos()
    {
        var settings = pipeline.Settings;
        mediaTimer.Interval = TimeSpan.FromMilliseconds(1000d / Math.Clamp(settings.OutputFps, 1, 30));
        var active = settings.Attachments.Where(a => a.Enabled && AttachmentMedia.IsVideo(a.Media) && pipeline.CameraState == "running" && (a.Module == "face" ? settings.Models.Face : a.Module == "hands" ? settings.Models.Hands : settings.Models.Pose))
            .ToDictionary(a => a.Id);
        if (pipeline.AwayOutputNeeded && settings.Obs.AwayEnabled && settings.Obs.AwayMode == "video" && settings.Obs.Media != "" && pipeline.CameraState == "running")
            active[VideoPipeline.PresenceMediaId] = new()
            {
                Id = VideoPipeline.PresenceMediaId,
                Media = settings.Obs.Media
            };
        foreach (var id in attachmentVideos.Keys.Where(id => !active.TryGetValue(id, out var a) || a.Media != attachmentVideos[id].Path).ToArray())
        {
            var item = attachmentVideos[id];
            item.Active = false;
            item.Player.Close();
            VideoMedia(id).SetVideo(id, item.Path, null);
            attachmentVideos.Remove(id);
        }

        foreach (var attachment in active.Values)
        {
            if (attachmentVideos.ContainsKey(attachment.Id))
                continue;
            if (!File.Exists(attachment.Media))
            {
                VideoMedia(attachment.Id).Errors[attachment.Id] = T("Видеофайл недоступен", "Video file unavailable");
                continue;
            }

            var item = new AttachmentVideo(attachment.Id, attachment.Media);
            attachmentVideos[item.Id] = item;
            VideoMedia(item.Id).Errors.TryRemove(item.Id, out _);
            item.Player.MediaEnded += (_, _) =>
            {
                if (item.Active)
                {
                    item.Player.Position = TimeSpan.Zero;
                    item.Player.Play();
                }
            };
            item.Player.MediaFailed += (_, e) =>
            {
                if (!item.Active)
                    return;
                item.Active = false;
                VideoMedia(item.Id).SetVideo(item.Id, item.Path, null);
                VideoMedia(item.Id).Errors[item.Id] = e.ErrorException.Message;
            };
            try
            {
                item.Player.Open(new Uri(item.Path));
                item.Player.Play();
            }
            catch (Exception e)
            {
                item.Active = false;
                VideoMedia(item.Id).Errors[item.Id] = e.Message;
            }
        }

        bool backgroundNeeded = pipeline.CameraState == "running" && settings.Background.Mode == "video" && settings.Background.Media != "";
        if (attachmentVideos.Values.Any(v => v.Active) || backgroundNeeded)
            mediaTimer.Start();
        else
            mediaTimer.Stop();
    }

    void AttachmentVideoTick()
    {
        foreach (var item in attachmentVideos.Values)
            try
            {
                if (!item.Active)
                    continue;
                var frame = CaptureAttachmentVideo(item.Player);
                if (frame != null)
                    VideoMedia(item.Id).SetVideo(item.Id, item.Path, frame);
            }
            catch (Exception e)
            {
                VideoMedia(item.Id).SetVideo(item.Id, item.Path, null);
                VideoMedia(item.Id).Errors[item.Id] = e.Message;
            }
    }

    static RawFrame? CaptureAttachmentVideo(MediaPlayer player)
    {
        if (player.NaturalVideoWidth <= 0 || player.NaturalVideoHeight <= 0)
            return null;
        double scale = Math.Min(1, 1920d / Math.Max(player.NaturalVideoWidth, player.NaturalVideoHeight));
        int w = Math.Max(1, (int)(player.NaturalVideoWidth * scale)), h = Math.Max(1, (int)(player.NaturalVideoHeight * scale));
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawVideo(player, new System.Windows.Rect(0, 0, w, h));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        var straight = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        straight.Freeze();
        var bytes = new byte[w * h * 4];
        straight.CopyPixels(bytes, w * 4, 0);
        return new(0, Clock.Ms, DateTimeOffset.UtcNow, w, h, bytes);
    }

    void CloseAttachmentVideos()
    {
        foreach (var item in attachmentVideos.Values)
        {
            item.Active = false;
            item.Player.Close();
            VideoMedia(item.Id).SetVideo(item.Id, item.Path, null);
        }

        attachmentVideos.Clear();
    }
}
