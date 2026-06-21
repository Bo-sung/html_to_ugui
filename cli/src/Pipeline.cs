using System.Text;

namespace HtmlToUgui.Converter;

/// <summary>End-to-end: render -&gt; extract -&gt; collect -&gt; convert -&gt; emit IR + manifest.</summary>
public static class Pipeline
{
    public static async Task<int> ConvertAsync(ConvertOptions opts, Action<string> log)
    {
        var warnings = new WarningReporter();
        var outDir = Path.GetFullPath(opts.Output);

        if (opts.Clean && Directory.Exists(outDir))
        {
            log($"Cleaning {outDir}");
            Directory.Delete(outDir, true);
        }
        Directory.CreateDirectory(outDir);

        await using var renderer = new BrowserRenderer();
        log($"Rendering {opts.Input} @ {opts.Width}x{opts.Height} (wait: {opts.WaitUntil})");
        await renderer.OpenAsync(new RenderOptions
        {
            Input = opts.Input, Width = opts.Width, Height = opts.Height, Dpr = opts.Dpr,
            WaitUntil = opts.WaitUntil, SettleMs = opts.SettleMs, BaseUrl = opts.BaseUrl,
        }, log);

        if (opts.Screenshot || opts.Debug)
        {
            var shot = Path.Combine(outDir, OutDirs.Debug, "source.png");
            Directory.CreateDirectory(Path.GetDirectoryName(shot)!);
            await renderer.ScreenshotAsync(shot);
            log("  debug: saved source screenshot");
        }

        log("Extracting DOM snapshot...");
        var snapshot = await renderer.SnapshotAsync();

        // Recover @font-face from cross-origin stylesheets (e.g. Google Fonts).
        if (opts.ConvertFonts && snapshot.externalStylesheets is { Count: > 0 })
        {
            foreach (var href in snapshot.externalStylesheets)
            {
                var bytes = await renderer.FetchAsync(href);
                if (bytes == null) { warnings.Warn(WarningCategory.Cors, $"Could not fetch external stylesheet: {href}"); continue; }
                var faces = FontCollector.ParseFontFaces(Encoding.UTF8.GetString(bytes), href);
                if (faces.Count > 0) snapshot.fontFaces = FontCollector.MergeFontFaces(snapshot.fontFaces ?? new(), faces);
            }
        }
        log($"  nodes captured; {snapshot.fontFaces?.Count ?? 0} @font-face, {snapshot.cssVariables?.Count ?? 0} CSS vars");

        var collected = new ResourceCollector().Collect(snapshot);
        log($"  resources: {collected.Images.Count} image(s), {collected.Svgs.Count} svg(s), {collected.Fonts.Count} font(s)");

        var ctx = new ConverterContext { OutDir = outDir, Renderer = renderer, Warnings = warnings, Log = log };
        var assets = new List<ManifestAsset>();
        if (opts.IncludeAssets)
        {
            var imageConv = new ImageConverter(ctx);
            foreach (var img in collected.Images) assets.Add(await imageConv.ConvertAsync(img));

            if (opts.RasterizeSvg)
            {
                var svgConv = new SvgConverter(ctx);
                foreach (var svg in collected.Svgs) assets.Add(await svgConv.ConvertAsync(svg));
            }

            if (opts.ConvertFonts)
            {
                var fontConv = new FontConverter(ctx);
                var globalCps = new HashSet<int>();
                foreach (var set in collected.UsedCodepointsByFamily.Values)
                    foreach (var cp in set) globalCps.Add(cp);
                foreach (var font in collected.Fonts)
                {
                    collected.UsedCodepointsByFamily.TryGetValue(font.Family, out var used);
                    assets.Add(await fontConv.ConvertAsync(font, used ?? new HashSet<int>(), globalCps));
                }
            }
        }

        log("Building IR...");
        var doc = new IRBuilder(collected, warnings).Build(snapshot, opts.PageName);

        // Detect reusable component groups and tag the IR (componentId + components).
        List<DetectedComponent>? components = null;
        if (opts.DetectComponents)
        {
            components = ComponentDetector.Detect(doc, opts.ComponentThreshold, opts.ComponentMinSize);
            ComponentDetector.TagIr(doc, components);
        }

        var irPath = Writers.WriteIR(outDir, doc);
        var (manifestPath, _) = Writers.WriteManifest(outDir, opts.PageName, assets, collected.ColorTokens, collected.FontIndex);

        var stub = EventStubGenerator.WriteEventStubs(outDir, doc);
        if (stub != null) log("  generated event stubs");

        if (components != null)
        {
            var groups = components.Select(c => c.Report).ToList();
            Writers.WriteComponents(outDir, new
            {
                schemaVersion = IrSchema.Version,
                pageName = opts.PageName,
                threshold = opts.ComponentThreshold,
                minDescendants = opts.ComponentMinSize,
                groupCount = groups.Count,
                extracted = groups.Count(g => g.extracted),
                groups,
            });
            var top = groups.Where(g => g.extracted).OrderByDescending(g => g.count).Take(6).ToList();
            log($"  components: {groups.Count(g => g.extracted)} extracted / {groups.Count} group(s)" +
                (top.Count > 0 ? " — " + string.Join(", ", top.Select(g => $"{g.name}×{g.count}")) : ""));
        }

        var rf = warnings.ToFiles();
        Writers.WriteDebugReports(outDir,
            new { count = rf.WarningsCount, entries = rf.Warnings },
            new { count = rf.MissingCount, entries = rf.Missing },
            new { properties = rf.UnsupportedProperties });

        warnings.PrintSummary(log);
        int missing = assets.Count(x => x.Missing == true);
        log("\nDone:");
        log($"  IR:       {irPath}");
        log($"  Manifest: {manifestPath}");
        log($"  Assets:   {assets.Count} ({missing} missing)");
        return 0;
    }
}
