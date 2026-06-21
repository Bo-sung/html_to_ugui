using System.Text;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter;

/// <summary>
/// Fetches a raster/vector image source and produces a Unity-importable PNG/JPG
/// under Textures/. Non-PNG rasters and SVGs are transcoded/rasterized via the
/// browser (replacing sharp). Spec section 8.
/// </summary>
public sealed class ImageConverter
{
    private readonly ConverterContext _ctx;
    public ImageConverter(ConverterContext ctx) => _ctx = ctx;

    public async Task<ManifestAsset> ConvertAsync(PendingImage asset)
    {
        var stem = PathUtil.StemFromSource(asset.Source, asset.Id);
        var a = new ManifestAsset { Id = asset.Id, Type = "image", Source = asset.Source, Output = "", UnityType = "Sprite" };

        var bytes = asset.Source.StartsWith("data:") ? BrowserRenderer.DataUriToBytes(asset.Source) : await _ctx.Renderer.FetchAsync(asset.Source);
        if (bytes == null || bytes.Length == 0)
        {
            _ctx.Warnings.MissingAsset(asset.Id, asset.Source, "download failed or empty");
            a.Output = $"{OutDirs.Textures}/{stem}.png"; a.Missing = true; return a;
        }

        try
        {
            var kind = Sniff(bytes);
            if (kind is "png")
            {
                var (w, h) = PngSize(bytes);
                a.Output = $"{OutDirs.Textures}/{stem}.png";
                await _ctx.WriteAssetAsync(a.Output, bytes);
                a.Width = w; a.Height = h; return a;
            }
            if (kind is "svg")
            {
                var markup = Encoding.UTF8.GetString(bytes);
                var (sw, sh) = SvgSize(markup);
                int rw = Math.Max(1, (int)Math.Round(sw)), rh = Math.Max(1, (int)Math.Round(sh));
                var r = await _ctx.Renderer.RasterizeSvgClassifiedAsync(markup, rw, rh);
                if (r == null) { _ctx.Warnings.MissingAsset(asset.Id, asset.Source, "svg rasterize failed"); a.Output = $"{OutDirs.Textures}/{stem}.png"; a.Missing = true; return a; }
                a.Output = $"{OutDirs.Textures}/{stem}.png";
                await _ctx.WriteAssetAsync(a.Output, r.Value.png);
                a.Width = rw; a.Height = rh; return a;
            }

            // webp/avif/gif/bmp/... -> transcode to PNG via the browser.
            var res = await _ctx.Renderer.TranscodeToPngAsync(bytes, MimeFor(kind));
            if (res == null) { _ctx.Warnings.MissingAsset(asset.Id, asset.Source, $"decode failed ({kind})"); a.Output = $"{OutDirs.Textures}/{stem}.png"; a.Missing = true; return a; }
            a.Output = $"{OutDirs.Textures}/{stem}.png";
            await _ctx.WriteAssetAsync(a.Output, res.Value.png);
            a.Width = res.Value.width; a.Height = res.Value.height;
            _ctx.Log($"  image: transcoded {kind} -> png ({stem})");
            return a;
        }
        catch (Exception e)
        {
            _ctx.Warnings.MissingAsset(asset.Id, asset.Source, $"decode failed: {e.Message}");
            a.Output = $"{OutDirs.Textures}/{stem}.png"; a.Missing = true; return a;
        }
    }

    private static string Sniff(byte[] b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "png";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (b.Length >= 4 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F') return "gif";
        if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F' && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P') return "webp";
        if (b.Length >= 12 && b[4] == (byte)'f' && b[5] == (byte)'t' && b[6] == (byte)'y' && b[7] == (byte)'p' && b[8] == (byte)'a' && b[9] == (byte)'v') return "avif";
        if (b.Length >= 2 && b[0] == (byte)'B' && b[1] == (byte)'M') return "bmp";
        // SVG / XML text
        var head = Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 256));
        if (head.Contains("<svg", StringComparison.OrdinalIgnoreCase)) return "svg";
        return "unknown";
    }

    private static string MimeFor(string kind) => kind switch
    {
        "jpg" => "image/jpeg",
        "gif" => "image/gif",
        "webp" => "image/webp",
        "avif" => "image/avif",
        "bmp" => "image/bmp",
        _ => "image/png",
    };

    private static (int w, int h) PngSize(byte[] b)
    {
        int w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
        int h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
        return (w, h);
    }

    internal static (double w, double h) SvgSize(string markup)
    {
        var w = Regex.Match(markup, @"\bwidth\s*=\s*[""']?([\d.]+)", RegexOptions.IgnoreCase);
        var h = Regex.Match(markup, @"\bheight\s*=\s*[""']?([\d.]+)", RegexOptions.IgnoreCase);
        if (w.Success && h.Success) return (double.Parse(w.Groups[1].Value), double.Parse(h.Groups[1].Value));
        var vb = Regex.Match(markup, @"viewBox\s*=\s*[""']\s*[\d.\-]+\s+[\d.\-]+\s+([\d.]+)\s+([\d.]+)", RegexOptions.IgnoreCase);
        if (vb.Success) return (double.Parse(vb.Groups[1].Value), double.Parse(vb.Groups[2].Value));
        return (24, 24);
    }
}
