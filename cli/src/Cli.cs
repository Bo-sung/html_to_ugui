namespace HtmlToUgui.Converter;

/// <summary>Options for one conversion run (mirrors the former Node CLI).</summary>
public sealed class ConvertOptions
{
    public required string Input;
    public required string Output;
    public required string PageName;
    public int Width = 1920;
    public int Height = 1080;
    public double Dpr = 1;
    public string WaitUntil = "networkidle";
    public int SettleMs = 0;
    public string? BaseUrl;
    public bool IncludeAssets = true;
    public bool RasterizeSvg = true;
    public bool ConvertFonts = true;
    public bool Clean = false;
    public bool Debug = false;
    public bool Screenshot = false;
    public string? FallbackFont;
    public bool DetectComponents = true;
    public int ComponentThreshold = 3;
    public int ComponentMinSize = 3;
}

public static class Cli
{
    public const string Help =
@"html-to-ugui — convert a rendered web page into a Unity UGUI IR + asset manifest

Usage:
  html-to-ugui convert --input <file|url> --output <dir> --page-name <Name> [options]

Required:
  --input <path|url>       HTML file or URL to render
  --output <dir>           Output folder (the converter ""page folder"")
  --page-name <Name>       Page/prefab name

Options:
  --viewport <WxH>         Viewport size (default 1920x1080)
  --dpr <n>                Device pixel ratio (default 1)
  --wait-until <state>     load | domcontentloaded | networkidle | commit (default networkidle)
  --settle-ms <n>          Extra wait after navigation in ms (default 0)
  --base-url <url>         Base URL for resolving relative refs
  --include-assets <bool>  Fetch & convert assets (default true)
  --rasterize-svg <bool>   Rasterize SVG to PNG sprites (default true)
  --convert-fonts <bool>   Collect/convert fonts (default true)
  --fallback-font <name>   Fallback font name recorded for unresolved fonts
  --components <bool>      Detect reusable component groups -> Debug/components.json (default true)
  --component-threshold <n>  Min repeats to count as a component (default 3)
  --component-min-size <n>   Min subtree size to be a candidate (default 3)
  --clean                  Remove the output folder before generating
  --debug                  Emit debug screenshot + reports
  --screenshot             Emit source screenshot only
  -h, --help               Show this help
";

    public static ConvertOptions Parse(string[] argv)
    {
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bare = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < argv.Length; i++) // argv[0] = command
        {
            var a = argv[i];
            if (!a.StartsWith("--")) continue;
            var key = a[2..];
            if (i + 1 < argv.Length && !argv[i + 1].StartsWith("--")) { flags[key] = argv[++i]; }
            else bare.Add(key);
        }

        string Req(string k) => flags.TryGetValue(k, out var v) ? v : throw new ArgumentException($"Missing required --{k}");
        bool Bool(string k, bool d) => flags.TryGetValue(k, out var v) ? !System.Text.RegularExpressions.Regex.IsMatch(v.Trim(), "^(false|0|no|off)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) : d;

        var (w, h) = ParseViewport(flags.GetValueOrDefault("viewport"));
        return new ConvertOptions
        {
            Input = Req("input"),
            Output = Req("output"),
            PageName = Req("page-name"),
            Width = w,
            Height = h,
            Dpr = flags.TryGetValue("dpr", out var dpr) ? double.Parse(dpr) : 1,
            WaitUntil = flags.GetValueOrDefault("wait-until") ?? "networkidle",
            SettleMs = flags.TryGetValue("settle-ms", out var sm) ? int.Parse(sm) : 0,
            BaseUrl = flags.GetValueOrDefault("base-url"),
            IncludeAssets = Bool("include-assets", true),
            RasterizeSvg = Bool("rasterize-svg", true),
            ConvertFonts = Bool("convert-fonts", true),
            FallbackFont = flags.GetValueOrDefault("fallback-font"),
            Clean = bare.Contains("clean"),
            Debug = bare.Contains("debug"),
            Screenshot = bare.Contains("screenshot"),
            DetectComponents = Bool("components", true),
            ComponentThreshold = flags.TryGetValue("component-threshold", out var ct) ? int.Parse(ct) : 3,
            ComponentMinSize = flags.TryGetValue("component-min-size", out var cm) ? int.Parse(cm) : 3,
        };
    }

    private static (int, int) ParseViewport(string? v)
    {
        if (string.IsNullOrEmpty(v)) return (1920, 1080);
        var m = System.Text.RegularExpressions.Regex.Match(v.Trim(), @"^(\d+)\s*[x×]\s*(\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success) throw new ArgumentException($"Invalid --viewport \"{v}\" (expected e.g. 1920x1080)");
        return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
    }
}
