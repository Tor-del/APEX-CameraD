namespace ApexCamera;

public static class CameraModes
{
    public static CameraMode[] Usable(IEnumerable<CameraMode> modes) => modes.Where(mode => mode.Width > 0 && mode.Height > 0 && mode.Fps is > 0 and <= 60).Distinct().OrderBy(mode => mode.Width)
        .ThenBy(mode => mode.Height)
        .ThenBy(mode => mode.Fps)
        .ThenBy(mode => mode.Subtype)
        .ToArray();
    public static int FormatRank(string subtype) => subtype.ToUpperInvariant() switch
    {
        "NV12" => 0,
        "YUY2" => 1,
        "MJPG" or "MJPEG" => 2,
        _ => 3
    };

    public static CameraMode? Select(IEnumerable<CameraMode> modes, CameraOptions requested)
    {
        var availableModes = modes.ToArray();
        var matchingFormatModes = availableModes.Where(mode => string.Equals(mode.Subtype, requested.Subtype, StringComparison.OrdinalIgnoreCase)).ToArray();
        return (matchingFormatModes.Length > 0 ? matchingFormatModes : availableModes).OrderBy(mode => Math.Abs(mode.Width - requested.Width) + Math.Abs(mode.Height - requested.Height) + 20 * Math.Abs(mode.Fps - requested.Fps))
            .ThenBy(mode => FormatRank(mode.Subtype))
            .FirstOrDefault();
    }

    public static string ResolutionLabel(int width, int height)
    {
        var name = (width, height) switch
        {
            (1280, 720) => "HD",
            (1920, 1080) => "Full HD",
            (2560, 1440) => "QHD",
            (3840, 2160) => "4K UHD",
            _ => ""
        };
        return $"{width} × {height}" + (name == "" ? "" : " · " + name);
    }

    public static string FormatLabel(string subtype, bool en = false) => subtype.ToUpperInvariant() switch
    {
        "" => en ? "Automatic" : "Автоматически",
        "MJPG" or "MJPEG" => "M-JPEG · " + (en ? "compressed" : "сжатый"),
        "NV12" => "NV12 · " + (en ? "uncompressed YUV 4:2:0" : "несжатый YUV 4:2:0"),
        "YUY2" => "YUY2 · " + (en ? "uncompressed YUV 4:2:2" : "несжатый YUV 4:2:2"),
        _ => subtype
    };
    public static string FormatHelp(string subtype, bool en = false) => subtype.ToUpperInvariant() switch
    {
        "MJPG" or "MJPEG" => en ? "Each frame is JPEG-compressed: less USB bandwidth, but decoding and compression artifacts are possible. Useful when high resolutions or FPS are unavailable in uncompressed formats." : "Каждый кадр сжимается как JPEG: меньше нагрузка на USB, но нужны декодирование и возможны артефакты сжатия. Полезно, если высокие разрешение или FPS недоступны в несжатом формате.",
        "NV12" => en ? "Uncompressed video with reduced color detail (4:2:0). No JPEG artifacts; more USB bandwidth than M-JPEG. A reasonable starting point when the camera supports your resolution and FPS." : "Несжатое видео с уменьшенной цветовой детализацией (4:2:0). Нет JPEG-артефактов; требуется больше пропускной способности USB, чем для M-JPEG. Хорошая отправная точка, если камера поддерживает нужные разрешение и FPS.",
        "YUY2" => en ? "Uncompressed 4:2:2 video: more color detail than NV12, but higher USB bandwidth. Large resolutions and FPS may be limited." : "Несжатое видео 4:2:2: больше цветовых деталей, чем у NV12, но выше нагрузка на USB. Высокие разрешение и FPS могут быть ограничены.",
        "" => en ? "Chooses the closest supported mode; NV12 is preferred when resolution and FPS match. There is no universally best format: compare image quality and stability on your camera." : "Выбирается ближайший доступный режим; при одинаковых разрешении и FPS предпочтение отдаётся NV12. Универсально лучшего формата нет: сравните качество и стабильность на своей камере.",
        _ => en ? "Format reported by the camera driver. Available combinations depend on the device. The actual mode is shown below." : "Формат, который сообщает драйвер камеры. Доступные сочетания зависят от устройства. Фактический режим показан ниже."
    };
}
