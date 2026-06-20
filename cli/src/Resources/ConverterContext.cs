namespace HtmlToUgui.Converter;

/// <summary>Shared services handed to each converter (image/svg/font).</summary>
public sealed class ConverterContext
{
    public required string OutDir;                 // absolute page output folder
    public required BrowserRenderer Renderer;      // fetch + browser rasterize/transcode
    public required WarningReporter Warnings;
    public required Action<string> Log;

    public async Task WriteAssetAsync(string relPath, byte[] data)
    {
        var abs = Path.Combine(OutDir, relPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
        await File.WriteAllBytesAsync(abs, data);
    }
}
