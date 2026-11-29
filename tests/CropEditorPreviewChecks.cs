using ApexCamera;

static class CropEditorPreviewChecks
{
    public static async Task Run()
    {
        var raw = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 1920, 1080, new byte[1920 * 1080 * 4]);
        var frame = await Task.Run(() => CropEditorPreview.Build(raw));
        if (!frame.Bitmap.IsFrozen || frame.Bitmap.PixelWidth > 960 || frame.Bitmap.PixelHeight > 540 || frame.SourceWidth != 1920 || frame.SourceHeight != 1080)
            throw new Exception("Full HD editor preview did not retain logical source geometry with a bounded frozen bitmap");
        var cropped = await Task.Run(() => CropEditorPreview.Build(raw, new(160, 90, 160, 90)));
        if (cropped.SourceWidth != 1600 || cropped.SourceHeight != 900 || !cropped.Bitmap.IsFrozen || cropped.Bitmap.PixelWidth > 960)
            throw new Exception("Background framing preview lost cropped source dimensions");
        Console.WriteLine("PASS background editor previews bound bitmap size and preserve exact Full HD/cropped geometry");
    }
}
