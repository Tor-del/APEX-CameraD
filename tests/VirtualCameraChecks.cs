using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using ApexCamera;

static class VirtualCameraChecks
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SourceCheck();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int ChannelCheck([Out] byte[] output, uint bytes, bool nv12);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FrameCheck(byte[] input, uint inputBytes, [Out] byte[] output, uint outputBytes);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CacheCheck(byte[] packet, uint bytes);

    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static async Task Run(string root, bool ci)
    {
        Check(typeof(AppInfo).Assembly.GetName().Name == "APEX CameraD", "product and assembly are named APEX CameraD");
        Check(
            VideoPipeline.RequiredRenderRate(false, false, 1, 30) == 30 && VideoPipeline.RequiredRenderRate(false, false, 60, 0) == 0 && VideoPipeline.RequiredRenderRate(false, true, 12, 30) == 30,
            "native output rate is independent of browser FPS and unused outputs do not request rendering"
        );
        nint native = NativeLibrary.Load(VirtualCameraDevice.BundledDll);
        try
        {
            var source = Marshal.GetDelegateForFunctionPointer<SourceCheck>(NativeLibrary.GetExport(native, "ApexVcamTestSource"));
            Marshal.ThrowExceptionForHR(await Task.Run(() => source()));
            Check(true, "native virtual camera source activates and exposes two media formats without registration");
            var generate = Marshal.GetDelegateForFunctionPointer<ChannelCheck>(NativeLibrary.GetExport(native, "ApexVcamTestChannel"));
            var rgb = new byte[1280 * 720 * 4];
            var nv12 = new byte[1280 * 720 * 3 / 2];
            Marshal.ThrowExceptionForHR(await Task.Run(() => generate(rgb, (uint)rgb.Length, false)));
            Marshal.ThrowExceptionForHR(await Task.Run(() => generate(nv12, (uint)nv12.Length, true)));
            Check(
                rgb.All(b => b == 0) && nv12.Take(1280 * 720).All(b => b == 16) && nv12.Skip(1280 * 720).All(b => b == 128),
                "native virtual camera returns black RGB32/NV12 when no frame is available"
            );
        }
        finally
        {
        }

        var folder = Path.Combine(root, "frame-channel");
        Directory.CreateDirectory(folder);
        string path;
        using (var channel = new VirtualFrameChannel(folder))
        {
            path = channel.Path;
            var frame = new OutputFrame(1, Clock.Ms, 2, 1, [0, 0, 255, 255, 0, 255, 0, 128]);
            Check(!channel.ConsumersActive && !channel.Publish(frame), "virtual camera does not copy video without a consumer");
            using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            using (var mapping = MemoryMappedFile.CreateFromFile(file, null, VirtualFrameChannel.Capacity, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, true))
            using (var view = mapping.CreateViewAccessor())
            {
                view.Write(32, Environment.TickCount64);
                Check(channel.ConsumersActive && channel.Publish(frame), "consumer heartbeat enables virtual-camera frame delivery");
                var pixels = new byte[8];
                view.ReadArray(64, pixels, 0, pixels.Length);
                Check(
                    view.ReadInt32(8) == 2 && view.ReadInt32(12) == 1 && view.ReadInt32(16) == 8 && pixels.SequenceEqual(frame.Bgra),
                    "frame channel publishes bounded BGRA dimensions and pixels"
                );
                var packet = new byte[72];
                view.ReadArray(0, packet, 0, packet.Length);
                var convert = Marshal.GetDelegateForFunctionPointer<FrameCheck>(NativeLibrary.GetExport(native, "ApexVcamTestFrame"));
                var output = new byte[32];
                Check(
                    convert(packet, (uint)packet.Length, output, (uint)output.Length) == 0 && output[2] == 255 && output[9] == 128 && output[11] == 255,
                    "native source scales delivered BGRA and composites alpha over black"
                );
                var cache = Marshal.GetDelegateForFunctionPointer<CacheCheck>(NativeLibrary.GetExport(native, "ApexVcamTestCache"));
                Check(cache(packet, (uint)packet.Length) == 0, "busy virtual-camera readers repeat the last good frame and explicit clear removes it");
                BitConverter.GetBytes(Environment.TickCount64 - 2000).CopyTo(packet, 24);
                Check(
                    convert(packet, (uint)packet.Length, output, (uint)output.Length) == 1 && output.All(b => b == 0),
                    "native source replaces stale frames with black"
                );
                channel.Clear();
                Check(view.ReadInt64(24) == 0, "stopping capture clears the virtual-camera frame timestamp");
                view.Write(32, Environment.TickCount64 - 2000);
                Check(!channel.ConsumersActive && !channel.Publish(frame), "stale consumers stop virtual-camera frame copies");
            }
        }

        Check(!File.Exists(path), "closing the virtual-camera channel removes its temporary file");
        NativeLibrary.Free(native);
        await using var pipeline = new VideoPipeline(new()
        {
            Obs = new(AwayEnabled: true)
        }, ci);
        await using var server = new LocalServer(pipeline, new SettingsStore(Path.Combine(root, "idle-obs")), 17484);
        await server.Start();
        pipeline.NeedsPreview = () => false;
        pipeline.OutputsChanged();
        await Task.Delay(100);
        Check(
            pipeline.Tracking.Segmentation.State == "disabled" && pipeline.LatestPng == null,
            "presence segmentation and PNG output remain idle without any consumer"
        );
        pipeline.NativeOutputRate = () => 30;
        pipeline.OutputsChanged();
        for (int i = 0; i < 100 && pipeline.Tracking.Segmentation.State == "disabled"; i++)
            await Task.Delay(50);
        Check(pipeline.Tracking.Segmentation.State != "disabled", "presence segmentation remains enabled for a virtual camera consumer without OBS");
    }
}
