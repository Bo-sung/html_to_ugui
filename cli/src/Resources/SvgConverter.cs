namespace HtmlToUgui.Converter;

/// <summary>
/// Rasterizes an inline SVG to PNG and classifies it as single-color (tintable)
/// vs multi-color from the rendered pixels (spec section 9). Done in the browser
/// (canvas) — no sharp. Tintable icons are written as a white silhouette with the
/// detected tint color recorded in the manifest.
/// </summary>
public sealed class SvgConverter
{
    private const int MinRaster = 48;
    private const int RasterScale = 2;
    private readonly ConverterContext _ctx;
    public SvgConverter(ConverterContext ctx) => _ctx = ctx;

    public async Task<ManifestAsset> ConvertAsync(PendingSvg asset)
    {
        var (w, h) = ImageConverter.SvgSize(asset.Markup);
        int rw = Math.Max(MinRaster, (int)Math.Round(w * RasterScale));
        int rh = Math.Max(MinRaster, (int)Math.Round(h * RasterScale));
        var output = $"{OutDirs.Sprites}/{asset.Id}.png";
        var a = new ManifestAsset { Id = asset.Id, Type = "svg-icon", Source = asset.Source, Output = output, UnityType = "Sprite" };

        var r = await _ctx.Renderer.RasterizeSvgClassifiedAsync(asset.Markup, rw, rh);
        if (r == null)
        {
            _ctx.Warnings.Warn(WarningCategory.UnsupportedSvg, "SVG rasterize failed", asset.Source);
            a.Tintable = false; a.Color = null; a.Missing = true; return a;
        }

        await _ctx.WriteAssetAsync(output, r.Value.png);
        a.Width = rw; a.Height = rh;
        a.Tintable = r.Value.tintable;
        a.Color = r.Value.tintable ? (r.Value.color ?? asset.CurrentColorHex) : null;
        return a;
    }
}
