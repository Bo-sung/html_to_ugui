using System.Text;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter;

/// <summary>
/// Resolves an @font-face variant to a Unity-loadable ttf without Node/Python.
/// For Google Fonts it re-requests the CSS scoped to the exact glyphs used (the
/// `&amp;text=` API) with a legacy User-Agent so Google returns a single TTF
/// (avoiding woff2 decoding entirely). CJK-capable fonts also pull every CJK
/// codepoint used anywhere so they work as a complete TMP fallback. Spec 10.
/// </summary>
public sealed class FontConverter
{
    // Google Fonts serves raw TTF (not woff2) to legacy UAs like this one.
    private const string LegacyUa = "Mozilla/5.0 (Macintosh; U; Intel Mac OS X 10_6_8; en-us)";

    private readonly ConverterContext _ctx;
    public FontConverter(ConverterContext ctx) => _ctx = ctx;

    public async Task<ManifestAsset> ConvertAsync(PendingFont asset, HashSet<int> usedCps, HashSet<int>? globalCps)
    {
        var fileBase = $"{PathUtil.Slug(asset.Family, "Font")}-{CssUtil.WeightName(asset.Weight)}{(asset.Style == "italic" ? "Italic" : "")}";
        var a = new ManifestAsset
        {
            Id = asset.Id,
            Type = "font",
            Source = asset.Subsets.Count > 0 ? asset.Subsets[0].Url : "(none)",
            Output = $"{OutDirs.Fonts}/{fileBase}.ttf",
            UnityType = "TMP_FontAsset",
            FontFamily = asset.Family,
            FontWeight = asset.Weight,
            FontStyle = asset.Style,
        };

        // A CJK-capable font is the page's Korean/CJK fallback: give it every CJK
        // codepoint used anywhere, not just those whose primary family is this one.
        if (globalCps != null && IsCjkCapable(asset))
        {
            usedCps = new HashSet<int>(usedCps);
            foreach (var cp in globalCps) if (IsCjk(cp)) usedCps.Add(cp);
        }

        if (IsGoogle(asset) && usedCps.Count > 0)
        {
            var ttf = await GoogleTextTtfAsync(asset, usedCps);
            if (ttf != null)
            {
                await _ctx.WriteAssetAsync(a.Output, ttf);
                _ctx.Log($"  font: {asset.Family} {asset.Weight} (google &text -> ttf, {usedCps.Count} glyphs)");
                a.Note = "google text-subset";
                return a;
            }
        }

        // Fallback: a directly-usable ttf/otf subset, if any.
        var first = asset.Subsets.FirstOrDefault();
        if (first != null)
        {
            var bytes = await _ctx.Renderer.FetchAsync(first.Url);
            if (bytes is { Length: > 0 })
            {
                var kind = SniffFont(bytes);
                if (kind is "ttf" or "otf")
                {
                    a.Source = first.Url;
                    a.Output = $"{OutDirs.Fonts}/{fileBase}.{(kind == "otf" ? "otf" : "ttf")}";
                    await _ctx.WriteAssetAsync(a.Output, bytes);
                    return a;
                }
            }
        }

        _ctx.Warnings.Warn(WarningCategory.Font,
            $"Could not obtain a TTF for {asset.Family} {asset.Weight} (woff/woff2 self-hosted fonts aren't decoded). Using fallback.", asset.Id);
        a.Missing = true; a.Note = "no ttf source; use fallback font";
        return a;
    }

    private async Task<byte[]?> GoogleTextTtfAsync(PendingFont asset, HashSet<int> usedCps)
    {
        var family = asset.Family.Replace(" ", "+");
        var sb = new StringBuilder();
        foreach (var cp in usedCps.OrderBy(c => c)) sb.Append(char.ConvertFromUtf32(cp));
        var axis = asset.Style == "italic" ? $"ital,wght@1,{asset.Weight}" : $"wght@{asset.Weight}";
        var cssUrl = $"https://fonts.googleapis.com/css2?family={family}:{axis}&text={Uri.EscapeDataString(sb.ToString())}";

        var css = await _ctx.Renderer.FetchTextWithUaAsync(cssUrl, LegacyUa);
        if (string.IsNullOrEmpty(css)) return null;
        var m = Regex.Match(css, @"url\(\s*(['""]?)([^'"")]+)\1\s*\)", RegexOptions.IgnoreCase);
        if (!m.Success) return null;

        var bytes = await _ctx.Renderer.FetchAsync(m.Groups[2].Value);
        if (bytes is not { Length: > 0 }) return null;
        var kind = SniffFont(bytes);
        return kind is "ttf" or "otf" ? bytes : null;
    }

    private static bool IsGoogle(PendingFont asset) =>
        asset.Subsets.Any(s => s.Url.Contains("fonts.gstatic.com", StringComparison.OrdinalIgnoreCase)
                            || s.Url.Contains("fonts.googleapis.com", StringComparison.OrdinalIgnoreCase));

    private static bool IsCjkCapable(PendingFont asset) =>
        asset.Subsets.Any(s => UnicodeRangeUtil.ParseUnicodeRange(s.UnicodeRange).Any(r => r.lo <= 0xD7A3 && r.hi >= 0xAC00));

    private static bool IsCjk(int cp) =>
        (cp >= 0xAC00 && cp <= 0xD7A3) || (cp >= 0x1100 && cp <= 0x11FF) || (cp >= 0x3130 && cp <= 0x318F) ||
        (cp >= 0x3040 && cp <= 0x30FF) || (cp >= 0x4E00 && cp <= 0x9FFF);

    private static string SniffFont(byte[] b)
    {
        if (b.Length < 4) return "unknown";
        var tag = Encoding.ASCII.GetString(b, 0, 4);
        if (tag == "wOFF") return "woff";
        if (tag == "wOF2") return "woff2";
        if (tag == "OTTO") return "otf";
        if (tag == "true" || tag == "ttcf") return "ttf";
        if (b[0] == 0x00 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00) return "ttf";
        return "unknown";
    }
}
