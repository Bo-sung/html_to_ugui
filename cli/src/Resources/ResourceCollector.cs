using System;
using System.Collections.Generic;
using System.Linq;

namespace HtmlToUgui.Converter
{
    /// <summary>A discovered raster image pending fetch/convert (no IO yet).</summary>
    public class PendingImage
    {
        public string Kind { get; set; } = "image";
        public string Id { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>A discovered inline SVG pending rasterization.</summary>
    public class PendingSvg
    {
        public string Kind { get; set; } = "svg";
        public string Id { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string Markup { get; set; } = string.Empty;
        public string? CurrentColorHex { get; set; }
    }

    /// <summary>One @font-face subset source (a unicode-range chunk for Google Fonts).</summary>
    public class FontSubset
    {
        public string Url { get; set; } = string.Empty;
        public string? Format { get; set; }
        public string? UnicodeRange { get; set; }
    }

    /// <summary>A font variant pending download/convert; FontConverter selects + merges subsets.</summary>
    public class PendingFont
    {
        public string Kind { get; set; } = "font";
        public string Id { get; set; } = string.Empty;
        public string Family { get; set; } = string.Empty;
        public int Weight { get; set; }

        /// <summary>"normal" | "italic".</summary>
        public string Style { get; set; } = "normal";

        public List<FontSubset> Subsets { get; set; } = new List<FontSubset>();
    }

    /// <summary>Resolved manifest asset ids referenced by a single DOM node.</summary>
    public class NodeAssetRefs
    {
        public string? Sprite { get; set; }
        public string? BackgroundImage { get; set; }
        public string? Font { get; set; }
    }

    /// <summary>The full output of a ResourceCollector pass over a snapshot.</summary>
    public class CollectResult
    {
        public List<PendingImage> Images { get; set; } = new List<PendingImage>();
        public List<PendingSvg> Svgs { get; set; } = new List<PendingSvg>();
        public List<PendingFont> Fonts { get; set; } = new List<PendingFont>();

        /// <summary>nodeId -&gt; resolved asset ids.</summary>
        public Dictionary<int, NodeAssetRefs> NodeRefs { get; set; } = new Dictionary<int, NodeAssetRefs>();

        /// <summary>CSS variable name -&gt; hex (color tokens only).</summary>
        public Dictionary<string, string> ColorTokens { get; set; } = new Dictionary<string, string>();

        /// <summary>family -&gt; weight(string) -&gt; font asset id.</summary>
        public Dictionary<string, Dictionary<string, string>> FontIndex { get; set; }
            = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>font family -&gt; set of codepoints actually used on the page.</summary>
        public Dictionary<string, HashSet<int>> UsedCodepointsByFamily { get; set; }
            = new Dictionary<string, HashSet<int>>();
    }

    /// <summary>
    /// Collects &lt;img&gt; srcs, background-images, inline/external SVG, @font-face
    /// fonts, CSS color variables, and wires each DOM node to the asset ids it
    /// references. Deterministic: ids are derived from source + DOM-order counters.
    /// </summary>
    public class ResourceCollector
    {
        private readonly Dictionary<string, PendingImage> images = new Dictionary<string, PendingImage>(); // source -> asset
        private readonly List<PendingSvg> svgs = new List<PendingSvg>();
        private readonly List<PendingFont> fonts = new List<PendingFont>();
        private readonly Dictionary<int, NodeAssetRefs> nodeRefs = new Dictionary<int, NodeAssetRefs>();
        private readonly Dictionary<string, PendingFont> fontsById = new Dictionary<string, PendingFont>();
        private readonly Dictionary<string, HashSet<int>> usedCps = new Dictionary<string, HashSet<int>>();
        private int imgCounter;
        private int svgCounter;

        public CollectResult Collect(RawSnapshot snapshot)
        {
            var fontIndex = IndexFonts(snapshot.fontFaces);
            Walk(snapshot.root, fontIndex);
            return new CollectResult
            {
                Images = images.Values.ToList(),
                Svgs = svgs,
                Fonts = fonts,
                NodeRefs = nodeRefs,
                ColorTokens = CollectColorTokens(snapshot.cssVariables),
                FontIndex = fontIndex,
                UsedCodepointsByFamily = usedCps,
            };
        }

        // --- fonts ---------------------------------------------------------------

        private Dictionary<string, Dictionary<string, string>> IndexFonts(List<RawFontFace> faces)
        {
            var index = new Dictionary<string, Dictionary<string, string>>();
            if (faces == null) return index;

            foreach (var face in faces)
            {
                var family = face.fontFamily;
                var weight = CssUtil.FontWeight(face.fontWeight);
                var style = (face.fontStyle ?? string.Empty).Contains("italic") ? "italic" : "normal";
                var id = $"font_{PathUtil.Slug(family)}_{weight}{(style == "italic" ? "_italic" : string.Empty)}";

                if (!fontsById.TryGetValue(id, out var pending))
                {
                    pending = new PendingFont { Kind = "font", Id = id, Family = family, Weight = weight, Style = style, Subsets = new List<FontSubset>() };
                    fontsById[id] = pending;
                    fonts.Add(pending);
                }

                // Pick the best single source from this block and tag it with its range.
                var best = PickBestSource(face.sources);
                if (best != null && !pending.Subsets.Any(s => s.Url == best.url))
                {
                    pending.Subsets.Add(new FontSubset { Url = best.url, Format = best.format, UnicodeRange = face.unicodeRange });
                }

                if (!index.TryGetValue(family, out var byWeight))
                {
                    byWeight = new Dictionary<string, string>();
                    index[family] = byWeight;
                }
                byWeight[weight.ToString(System.Globalization.CultureInfo.InvariantCulture)] = id;
            }
            return index;
        }

        /// <summary>Find the font asset id for a family at the requested weight (nearest).</summary>
        private string? ResolveFont(string? family, int weight, Dictionary<string, Dictionary<string, string>> index)
        {
            if (string.IsNullOrEmpty(family)) return null;
            if (!index.TryGetValue(family, out var byWeight)) return null;

            var key = weight.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (byWeight.TryGetValue(key, out var exact)) return exact;

            // Stable nearest-weight selection mirroring JS Array.sort on |a-weight| - |b-weight|.
            var weights = byWeight.Keys
                .Select(k => int.Parse(k, System.Globalization.CultureInfo.InvariantCulture))
                .ToList();
            if (weights.Count == 0) return null;
            StableSort(weights, (a, b) => Math.Abs(a - weight) - Math.Abs(b - weight));
            return byWeight[weights[0].ToString(System.Globalization.CultureInfo.InvariantCulture)];
        }

        // --- tree walk -----------------------------------------------------------

        private void Walk(RawNode node, Dictionary<string, Dictionary<string, string>> fontIndex)
        {
            if (!node.hidden)
            {
                var refs = new NodeAssetRefs();

                if (node.tag == "img" && !string.IsNullOrEmpty(node.src))
                {
                    refs.Sprite = RegisterImage(node.src);
                }
                else if (node.tag == "svg" && !string.IsNullOrEmpty(node.svgMarkup))
                {
                    refs.Sprite = RegisterSvg(node);
                }

                if (!string.IsNullOrEmpty(node.backgroundImageUrl))
                {
                    // background-image may itself be an svg url; treat as image (rasterized in converter).
                    refs.BackgroundImage = RegisterImage(node.backgroundImageUrl);
                }

                if (!string.IsNullOrEmpty(node.text))
                {
                    var family = CssUtil.PrimaryFontFamily(node.style.fontFamily);
                    var weight = CssUtil.FontWeight(node.style.fontWeight);
                    var fontId = ResolveFont(family, weight, fontIndex);
                    if (fontId != null) refs.Font = fontId;

                    // Attribute codepoints to every family in the fallback chain: the browser
                    // may render a node's Korean glyphs via a later family (e.g. Noto Sans KR)
                    // even though the primary family (e.g. Chakra Petch) lacks them.
                    foreach (var fam in CssUtil.AllFontFamilies(node.style.fontFamily))
                    {
                        if (!usedCps.TryGetValue(fam, out var set))
                        {
                            set = new HashSet<int>();
                            usedCps[fam] = set;
                        }
                        UnicodeRangeUtil.CodepointsOf(node.text, set);
                    }
                }

                if (refs.Sprite != null || refs.BackgroundImage != null || refs.Font != null)
                {
                    nodeRefs[node.nodeId] = refs;
                }
            }

            foreach (var child in node.children) Walk(child, fontIndex);
        }

        private string RegisterImage(string source)
        {
            if (images.TryGetValue(source, out var existing)) return existing.Id;
            var stem = PathUtil.StemFromSource(source, $"img_{imgCounter}");
            var id = $"img_{stem}_{imgCounter.ToString().PadLeft(3, '0')}";
            imgCounter++;
            var asset = new PendingImage { Kind = "image", Id = id, Source = source };
            images[source] = asset;
            return id;
        }

        private string RegisterSvg(RawNode node)
        {
            var source = $"inline-svg:node-{node.nodeId}";
            var id = $"icon_{svgCounter.ToString().PadLeft(3, '0')}";
            svgCounter++;
            // currentColor resolves to the element's computed text color.
            var currentColorHex = CssUtil.CssColorToHex(node.style.color);
            svgs.Add(new PendingSvg { Kind = "svg", Id = id, Source = source, Markup = node.svgMarkup!, CurrentColorHex = currentColorHex });
            return id;
        }

        // --- color tokens --------------------------------------------------------

        private Dictionary<string, string> CollectColorTokens(Dictionary<string, string> cssVariables)
        {
            var tokens = new Dictionary<string, string>();
            if (cssVariables == null) return tokens;
            foreach (var kv in cssVariables)
            {
                var hex = CssUtil.CssColorToHex(kv.Value);
                if (hex != null) tokens[kv.Key] = hex;
            }
            return tokens;
        }

        /// <summary>Prefer ttf/otf &gt; woff2 &gt; woff &gt; other when choosing a subset's source.</summary>
        private static RawFontSource? PickBestSource(List<RawFontSource> sources)
        {
            if (sources == null || sources.Count == 0) return null;

            int Score(RawFontSource s)
            {
                var f = (s.format ?? string.Empty).ToLowerInvariant();
                var u = (s.url ?? string.Empty).ToLowerInvariant();
                if (f.Contains("truetype") || u.EndsWith(".ttf")) return 0;
                if (f.Contains("opentype") || u.EndsWith(".otf")) return 1;
                if (f.Contains("woff2") || u.EndsWith(".woff2")) return 2;
                if (f.Contains("woff") || u.EndsWith(".woff")) return 3;
                return 4;
            }

            var sorted = sources.ToList();
            StableSort(sorted, (a, b) => Score(a) - Score(b));
            return sorted.Count > 0 ? sorted[0] : null;
        }

        // Stable sort matching JS Array.prototype.sort semantics (V8 is stable).
        private static void StableSort<T>(List<T> list, Comparison<T> cmp)
        {
            var indexed = list.Select((item, idx) => (item, idx)).ToList();
            indexed.Sort((a, b) =>
            {
                var c = cmp(a.item, b.item);
                return c != 0 ? c : a.idx - b.idx;
            });
            for (var i = 0; i < list.Count; i++) list[i] = indexed[i].item;
        }
    }
}
