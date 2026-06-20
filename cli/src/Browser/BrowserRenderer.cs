using System.Reflection;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace HtmlToUgui.Converter;

public sealed class RenderOptions
{
    public required string Input;          // file path or URL
    public int Width = 1920;
    public int Height = 1080;
    public double Dpr = 1;
    public string WaitUntil = "networkidle"; // load | domcontentloaded | networkidle | commit
    public int SettleMs = 0;
    public string? BaseUrl;
    public bool Headless = true;
}

/// <summary>
/// Owns the headless Chromium lifecycle via PuppeteerSharp (no Node). Renders the
/// page (running its JS), snapshots the final DOM, fetches resource bytes, and
/// rasterizes SVG / transcodes images using the browser itself (replacing sharp).
/// </summary>
public sealed class BrowserRenderer : IAsyncDisposable
{
    private IBrowser? _browser;
    private IPage? _page;
    private LocalServer? _server;
    private readonly HttpClient _http = new();
    private static readonly string ExtractJs = LoadExtractJs();

    public BrowserRenderer()
    {
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120 Safari/537.36");
    }

    public static string InputToUrl(string input)
    {
        if (input.StartsWith("http://") || input.StartsWith("https://") || input.StartsWith("file://")) return input;
        var abs = Path.GetFullPath(input);
        if (!File.Exists(abs)) throw new FileNotFoundException($"Input file not found: {abs}");
        return new Uri(abs).AbsoluteUri;
    }

    /// <summary>
    /// Resolve the URL to navigate. Remote URLs and an explicit base are used as-is;
    /// a LOCAL file is served over a loopback HTTP server (not file://) so pages that
    /// fetch relative resources — e.g. React/Babel loading .jsx — actually render.
    /// </summary>
    private string ResolveNavigationUrl(RenderOptions opts, Action<string> log)
    {
        if (opts.BaseUrl != null) return opts.BaseUrl;
        var input = opts.Input;
        if (input.StartsWith("http://") || input.StartsWith("https://") || input.StartsWith("file://")) return input;

        var abs = Path.GetFullPath(input);
        if (!File.Exists(abs)) throw new FileNotFoundException($"Input file not found: {abs}");
        _server = new LocalServer(Path.GetDirectoryName(abs)!);
        var url = _server.Url(Path.GetFileName(abs));
        log($"  serving {Path.GetDirectoryName(abs)} at http://127.0.0.1:{_server.Port}");
        return url;
    }

    public async Task OpenAsync(RenderOptions opts, Action<string> log)
    {
        var exe = await ResolveBrowserAsync(log);
        log($"  chromium: {exe}");

        _browser = await Puppeteer.LaunchAsync(new LaunchOptions
        {
            Headless = opts.Headless,
            ExecutablePath = exe,
            DefaultViewport = new ViewPortOptions { Width = opts.Width, Height = opts.Height, DeviceScaleFactor = opts.Dpr },
        });
        _page = await _browser.NewPageAsync();

        var url = ResolveNavigationUrl(opts, log);
        await _page.GoToAsync(url, new NavigationOptions { WaitUntil = new[] { MapWait(opts.WaitUntil) }, Timeout = 60000 });
        if (opts.SettleMs > 0) await Task.Delay(opts.SettleMs);
        // best-effort: wait for web fonts to finish loading
        try { await _page.EvaluateExpressionAsync("document.fonts && document.fonts.ready"); } catch { /* ignore */ }
    }

    /// <summary>
    /// Resolve a Chromium executable: explicit override (env H2U_CHROMIUM) →
    /// installed system Chrome/Edge → PuppeteerSharp download (last resort).
    /// </summary>
    private static async Task<string> ResolveBrowserAsync(Action<string> log)
    {
        var env = Environment.GetEnvironmentVariable("H2U_CHROMIUM");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;

        foreach (var p in SystemBrowserCandidates())
            if (File.Exists(p)) return p;

        log("  no system Chrome/Edge found; downloading Chromium…");
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "html-to-ugui", "chromium");
        Directory.CreateDirectory(cacheDir);
        var fetcher = new BrowserFetcher(new BrowserFetcherOptions { Path = cacheDir });
        var installed = await fetcher.DownloadAsync();
        return installed.GetExecutablePath();
    }

    private static IEnumerable<string> SystemBrowserCandidates()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var root in new[] { pf, pfx86, local })
        {
            if (string.IsNullOrEmpty(root)) continue;
            yield return Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe");
            yield return Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe");
        }
        // Linux/mac best-effort (when run cross-platform).
        foreach (var p in new[] { "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" })
            yield return p;
    }

    public async Task<RawSnapshot> SnapshotAsync()
    {
        if (_page == null) throw new InvalidOperationException("OpenAsync first");
        return await _page.EvaluateFunctionAsync<RawSnapshot>(ExtractJs);
    }

    public async Task ScreenshotAsync(string path)
    {
        if (_page == null) throw new InvalidOperationException("OpenAsync first");
        await _page.ScreenshotAsync(path, new ScreenshotOptions { FullPage = true });
    }

    /// <summary>Fetch resource bytes. data: decoded locally; http(s) via HttpClient. Null on failure.</summary>
    public async Task<byte[]?> FetchAsync(string url)
    {
        if (url.StartsWith("data:")) return DataUriToBytes(url);
        try
        {
            using var res = await _http.GetAsync(url);
            if (!res.IsSuccessStatusCode) return null;
            return await res.Content.ReadAsByteArrayAsync();
        }
        catch { return null; }
    }

    /// <summary>
    /// Rasterize SVG markup to a PNG of the given pixel size on a transparent
    /// background, using a scratch browser page (replaces sharp's SVG rasterizer).
    /// </summary>
    public async Task<byte[]> RasterizeSvgAsync(string svgMarkup, int width, int height)
    {
        if (_browser == null) throw new InvalidOperationException("OpenAsync first");
        var page = await _browser.NewPageAsync();
        try
        {
            await page.SetViewportAsync(new ViewPortOptions { Width = width, Height = height });
            string html =
                "<!doctype html><html><head><style>html,body{margin:0;padding:0;background:transparent}" +
                $"svg{{display:block;width:{width}px;height:{height}px}}</style></head><body>{svgMarkup}</body></html>";
            await page.SetContentAsync(html, new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle0 } });
            return await page.ScreenshotDataAsync(new ScreenshotOptions { OmitBackground = true, Type = ScreenshotType.Png });
        }
        finally { await page.CloseAsync(); }
    }

    /// <summary>
    /// Decode arbitrary image bytes (webp/avif/gif/png/jpg) in the browser and
    /// re-encode to PNG, returning bytes + pixel size (replaces sharp transcode).
    /// </summary>
    public async Task<(byte[] png, int width, int height)?> TranscodeToPngAsync(byte[] bytes, string mime)
    {
        if (_browser == null) throw new InvalidOperationException("OpenAsync first");
        var page = await _browser.NewPageAsync();
        try
        {
            string dataUri = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            await page.SetContentAsync("<!doctype html><body></body>");
            var result = await page.EvaluateFunctionAsync<string?>(
                @"async (src) => {
                    const img = new Image();
                    img.decoding = 'sync';
                    const ok = await new Promise(res => { img.onload = () => res(true); img.onerror = () => res(false); img.src = src; });
                    if (!ok || !img.naturalWidth) return null;
                    const c = document.createElement('canvas');
                    c.width = img.naturalWidth; c.height = img.naturalHeight;
                    c.getContext('2d').drawImage(img, 0, 0);
                    return c.toDataURL('image/png');
                }", dataUri);
            if (string.IsNullOrEmpty(result)) return null;
            var comma = result.IndexOf(',');
            var png = Convert.FromBase64String(result[(comma + 1)..]);
            // dimensions: read back quickly from the PNG IHDR
            int w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            int h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            return (png, w, h);
        }
        catch { return null; }
        finally { await page.CloseAsync(); }
    }

    /// <summary>Fetch text with a specific User-Agent (Google Fonts returns ttf to legacy UAs).</summary>
    public async Task<string?> FetchTextWithUaAsync(string url, string userAgent)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            return await res.Content.ReadAsStringAsync();
        }
        catch { return null; }
    }

    public sealed class SvgRaster { public string png { get; set; } = ""; public bool tintable { get; set; } public string? color { get; set; } }

    /// <summary>
    /// Rasterize SVG markup to PNG at the given size AND classify mono vs
    /// multicolor from the rendered pixels (replaces sharp). Single-color icons
    /// are returned as a white silhouette (alpha preserved) so Unity Image.color
    /// can tint them; the detected dominant color is returned for the manifest.
    /// </summary>
    public async Task<(byte[] png, bool tintable, string? color)?> RasterizeSvgClassifiedAsync(string markup, int width, int height)
    {
        if (_browser == null) throw new InvalidOperationException("OpenAsync first");
        var page = await _browser.NewPageAsync();
        try
        {
            await page.SetContentAsync("<!doctype html><body></body>");
            var r = await page.EvaluateFunctionAsync<SvgRaster>(
                @"async (markup, w, h) => {
                    const svg64 = btoa(unescape(encodeURIComponent(markup)));
                    const img = new Image();
                    const ok = await new Promise(res => { img.onload = () => res(true); img.onerror = () => res(false); img.src = 'data:image/svg+xml;base64,' + svg64; });
                    if (!ok) return null;
                    const c = document.createElement('canvas'); c.width = w; c.height = h;
                    const ctx = c.getContext('2d'); ctx.drawImage(img, 0, 0, w, h);
                    let data;
                    try { data = ctx.getImageData(0, 0, w, h).data; }
                    catch (e) { return { png: c.toDataURL('image/png'), tintable: false, color: null }; }
                    const buckets = new Map(); let opaque = 0;
                    for (let i = 0; i < data.length; i += 4) {
                        if (data[i+3] < 40) continue; opaque++;
                        const r = data[i], g = data[i+1], b = data[i+2];
                        const key = ((r>>4)<<8)|((g>>4)<<4)|(b>>4);
                        const e = buckets.get(key) || {c:0,r:0,g:0,b:0}; e.c++; e.r+=r; e.g+=g; e.b+=b; buckets.set(key,e);
                    }
                    let tintable = false, color = null;
                    if (opaque > 0) {
                        const thr = Math.max(4, opaque*0.02);
                        const sig = [...buckets.values()].filter(e=>e.c>=thr).map(e=>({c:e.c,r:e.r/e.c,g:e.g/e.c,b:e.b/e.c})).sort((a,b)=>b.c-a.c);
                        let top = sig[0] || (() => { const e=[...buckets.values()].sort((a,b)=>b.c-a.c)[0]; return {r:e.r/e.c,g:e.g/e.c,b:e.b/e.c}; })();
                        const hx = n => Math.max(0,Math.min(255,Math.round(n))).toString(16).padStart(2,'0');
                        const hex = '#'+hx(top.r)+hx(top.g)+hx(top.b);
                        tintable = sig.every(e => Math.hypot(e.r-top.r,e.g-top.g,e.b-top.b) < 48);
                        if (tintable) { for (let i=0;i<data.length;i+=4){ if(data[i+3]>0){data[i]=255;data[i+1]=255;data[i+2]=255;} } ctx.putImageData(new ImageData(data,w,h),0,0); }
                        color = tintable ? hex : null;
                    }
                    return { png: c.toDataURL('image/png'), tintable, color };
                }", markup, width, height);
            if (r == null || string.IsNullOrEmpty(r.png)) return null;
            var comma = r.png.IndexOf(',');
            var bytes = Convert.FromBase64String(r.png[(comma + 1)..]);
            return (bytes, r.tintable, r.color);
        }
        catch { return null; }
        finally { await page.CloseAsync(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_page != null) try { await _page.CloseAsync(); } catch { }
        if (_browser != null) try { await _browser.CloseAsync(); } catch { }
        _server?.Dispose();
        _http.Dispose();
    }

    private static WaitUntilNavigation MapWait(string w) => w switch
    {
        "load" => WaitUntilNavigation.Load,
        "domcontentloaded" => WaitUntilNavigation.DOMContentLoaded,
        "commit" => WaitUntilNavigation.Load,
        _ => WaitUntilNavigation.Networkidle0,
    };

    public static byte[]? DataUriToBytes(string uri)
    {
        var m = System.Text.RegularExpressions.Regex.Match(uri, @"^data:([^;,]*)?(;base64)?,(.*)$",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        if (!m.Success) return null;
        var data = m.Groups[3].Value;
        try
        {
            return m.Groups[2].Success ? Convert.FromBase64String(data) : System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(data));
        }
        catch { return null; }
    }

    private static string LoadExtractJs()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("extract.js"))
                   ?? throw new InvalidOperationException("embedded extract.js not found");
        using var s = asm.GetManifestResourceStream(name)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
