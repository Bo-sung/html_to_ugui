using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter
{
    /// <summary>
    /// Reshapes the raw browser snapshot into the IR tree (spec section 7). Resolves
    /// node types, parses computed styles into typed values, links asset refs from
    /// the ResourceCollector, and orders children by z-index (spec section 13).
    /// </summary>
    public class IRBuilder
    {
        private readonly CollectResult collected;
        private readonly WarningReporter warnings;
        private int handlerSeq;

        public IRBuilder(CollectResult collected, WarningReporter warnings)
        {
            this.collected = collected;
            this.warnings = warnings;
        }

        public IrDocument Build(RawSnapshot snapshot, string pageName)
        {
            var root = BuildNode(snapshot.root, snapshot.root.rect.x, snapshot.root.rect.y);
            return new IrDocument
            {
                SchemaVersion = IrSchema.Version,
                PageName = pageName,
                SourceUrl = snapshot.url,
                Viewport = new IrViewport
                {
                    Width = snapshot.viewport.width,
                    Height = snapshot.viewport.height,
                    Dpr = snapshot.viewport.dpr,
                },
                GeneratedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                Root = root,
            };
        }

        private IrNode BuildNode(RawNode node, float parentX, float parentY)
        {
            var type = DecideType(node);
            var bounds = new Bounds
            {
                X = Round(node.rect.x - parentX),
                Y = Round(node.rect.y - parentY),
                Width = Round(node.rect.width),
                Height = Round(node.rect.height),
            };

            collected.NodeRefs.TryGetValue(node.nodeId, out var refs);
            var assetRefs = new AssetRefs
            {
                Sprite = refs?.Sprite,
                BackgroundImage = refs?.BackgroundImage,
                Font = refs?.Font,
            };

            var ir = new IrNode
            {
                Id = $"node_{node.nodeId}",
                Name = NameFor(node, type),
                Tag = node.tag,
                Type = type,
                ClassList = node.classList,
                Bounds = bounds,
                Style = BuildStyle(node),
                AssetRefs = assetRefs,
                Clickable = node.clickable,
                Children = new List<IrNode>(),
            };

            AttachTypeData(ir, node, type);

            // Recurse, then order by z-index (stable on DOM order).
            var childIr = node.children
                .Where(c => !c.hidden)
                .Select((c, i) => new ChildSort { Ir = BuildNode(c, node.rect.x, node.rect.y), Z = ParseZ(c), Order = i })
                .ToList();
            StableSort(childIr, (a, b) => (a.Z - b.Z) != 0 ? (a.Z - b.Z) : (a.Order - b.Order));
            ir.Children = childIr.Select(c => c.Ir).ToList();

            // Synthesize a text child for controls/containers whose label is direct text.
            if (type == "button" && !string.IsNullOrEmpty(node.text) && ir.Children.Count == 0)
            {
                ir.Children.Add(SyntheticText(node, bounds));
            }
            return ir;
        }

        private string DecideType(RawNode node)
        {
            var tag = node.tag;
            if (tag == "img") return "image";
            if (tag == "svg") return "svg";
            if (tag == "textarea") return "textarea";
            if (tag == "select") return "dropdown";
            if (tag == "input")
            {
                node.attributes.TryGetValue("type", out var tRaw);
                var t = (string.IsNullOrEmpty(tRaw) ? "text" : tRaw).ToLowerInvariant();
                if (t == "button" || t == "submit" || t == "reset") return "button";
                return "input";
            }
            if (tag == "button") return "button";
            if (tag == "a" && node.clickable) return "button";
            if (node.scrollable) return "scroll";
            if (!string.IsNullOrEmpty(node.text) && node.children.Count == 0) return "text";
            return "container";
        }

        private IrStyle BuildStyle(RawNode node)
        {
            var s = node.style;
            var fontSize = CssUtil.Px(s.fontSize, 16);
            var style = new IrStyle
            {
                Color = IrColor.From(CssUtil.Color(s.color)),
                BackgroundColor = IrColor.From(CssUtil.Color(s.backgroundColor)),
                Opacity = Clamp01(ParseOpacity(s.opacity)),
                BorderRadius = CornerRadiusOf(node),
                BorderWidth = CssUtil.Px(s.borderTopWidth),
                BorderColor = s.borderStyle != "none" ? IrColor.From(CssUtil.Color(s.borderTopColor)) : null,
                FontFamily = CssUtil.PrimaryFontFamily(s.fontFamily),
                FontSize = fontSize,
                FontWeight = CssUtil.FontWeight(s.fontWeight),
                FontStyle = (s.fontStyle ?? string.Empty).Contains("italic") ? "italic" : "normal",
                LineHeight = CssUtil.LineHeight(s.lineHeight, fontSize),
                TextAlign = CssUtil.TextAlign(s.textAlign),
                ZIndex = ParseZ(node),
                Overflow = s.overflow,
                BoxShadow = !string.IsNullOrEmpty(s.boxShadow) && s.boxShadow != "none" ? s.boxShadow : null,
            };
            if (style.BoxShadow != null) warnings.Unsupported("box-shadow (approximated)", $"node_{node.nodeId}");
            if ((s.backgroundImage ?? string.Empty).Contains("gradient")) warnings.Unsupported("gradient background", $"node_{node.nodeId}");
            if (!string.IsNullOrEmpty(s.transform) && s.transform != "none") warnings.Unsupported("transform", $"node_{node.nodeId}");
            return style;
        }

        private CornerRadius? CornerRadiusOf(RawNode node)
        {
            var s = node.style;
            var tl = CssUtil.Px(s.borderTopLeftRadius);
            var tr = CssUtil.Px(s.borderTopRightRadius);
            var br = CssUtil.Px(s.borderBottomRightRadius);
            var bl = CssUtil.Px(s.borderBottomLeftRadius);
            if (tl == 0 && tr == 0 && br == 0 && bl == 0) return null;
            return new CornerRadius { TopLeft = tl, TopRight = tr, BottomRight = br, BottomLeft = bl };
        }

        private void AttachTypeData(IrNode ir, RawNode node, string type)
        {
            if (type == "text")
            {
                ir.Text = new TextData
                {
                    Text = node.text ?? string.Empty,
                    LineHeight = ir.Style.LineHeight,
                    LetterSpacing = CssUtil.Px(node.style.letterSpacing),
                };
            }

            if ((type == "image" || type == "svg") && ir.AssetRefs.Sprite != null)
            {
                var isSvg = type == "svg";
                var tintable = isSvg && !string.IsNullOrEmpty(node.svgMarkup) && IsTintableMarkup(node.svgMarkup);
                node.attributes.TryGetValue("style", out var inlineStyle);
                ir.Image = new ImageData
                {
                    PreserveAspect = ObjectFitPreserves(inlineStyle ?? string.Empty, node.tag),
                    BackgroundSize = null,
                    BackgroundPosition = null,
                    TintColor = tintable ? ir.Style.Color : null,
                    IsSvg = isSvg,
                    IsTintable = tintable,
                };
            }

            // Background image on any node behaves like an image fill.
            if (ir.AssetRefs.BackgroundImage != null)
            {
                var existing = ir.Image;
                ir.Image = new ImageData
                {
                    IsSvg = existing?.IsSvg ?? false,
                    IsTintable = existing?.IsTintable ?? false,
                    TintColor = existing?.TintColor,
                    PreserveAspect = (node.style.backgroundSize ?? string.Empty).Contains("contain"),
                    BackgroundSize = node.style.backgroundSize,
                    BackgroundPosition = node.style.backgroundPosition,
                };
                if (!string.IsNullOrEmpty(node.style.backgroundRepeat) && !node.style.backgroundRepeat.StartsWith("no-repeat"))
                {
                    warnings.Unsupported("background-repeat", ir.Id);
                }
            }

            if (type == "button")
            {
                var normal = ir.Style.BackgroundColor;
                ir.Button = new ButtonData
                {
                    NormalColor = normal,
                    HoverColor = null,
                    PressedColor = null,
                    DisabledColor = null,
                    OnClickHandlerName = HandlerName(node),
                };
            }

            if (type == "input" || type == "textarea")
            {
                node.attributes.TryGetValue("placeholder", out var placeholder);
                node.attributes.TryGetValue("type", out var inputType);
                node.attributes.TryGetValue("value", out var value);
                ir.Input = new InputData
                {
                    Multiline = type == "textarea",
                    Placeholder = placeholder,
                    InputType = inputType ?? "text",
                    Value = value,
                };
            }

            if (type == "scroll")
            {
                ir.Scroll = new ScrollData
                {
                    Horizontal = node.style.overflowX == "scroll" || node.style.overflowX == "auto",
                    Vertical = node.style.overflowY == "scroll" || node.style.overflowY == "auto",
                    ContentSize = new ContentSize { Width = Round(node.rect.width), Height = Round(node.rect.height) },
                };
            }
        }

        private IrNode SyntheticText(RawNode node, Bounds parentBounds)
        {
            collected.NodeRefs.TryGetValue(node.nodeId, out var refs);
            return new IrNode
            {
                Id = $"node_{node.nodeId}_label",
                Name = "Label",
                Tag = "#text",
                Type = "text",
                ClassList = new List<string>(),
                Bounds = new Bounds { X = 0, Y = 0, Width = parentBounds.Width, Height = parentBounds.Height },
                Style = BuildStyle(node),
                AssetRefs = new AssetRefs { Font = refs?.Font, Sprite = null, BackgroundImage = null },
                Clickable = false,
                Text = new TextData
                {
                    Text = node.text ?? string.Empty,
                    LineHeight = CssUtil.LineHeight(node.style.lineHeight, CssUtil.Px(node.style.fontSize, 16)),
                },
                Children = new List<IrNode>(),
            };
        }

        private string? HandlerName(RawNode node)
        {
            node.attributes.TryGetValue("onclick", out var onclick);
            if (!string.IsNullOrEmpty(onclick))
            {
                var m = Regex.Match(onclick, @"([A-Za-z_$][\w$]*)\s*\(");
                if (m.Success) return Capitalize(m.Groups[1].Value);
            }
            if (node.clickable)
            {
                // Derive a stable-ish name from id/text, else a sequence.
                string hint;
                if (!string.IsNullOrEmpty(node.id)) hint = node.id;
                else if (!string.IsNullOrEmpty(node.text)) hint = node.text;
                else hint = $"Action{handlerSeq++}";
                var camel = Regex.Replace(PathUtil.Slug(hint), @"_(\w)", m => m.Groups[1].Value.ToUpperInvariant());
                camel = camel.Replace("_", string.Empty);
                return Capitalize(camel);
            }
            return null;
        }

        private string NameFor(RawNode node, string type)
        {
            if (!string.IsNullOrEmpty(node.id)) return node.id;
            if (node.classList.Count > 0) return $"{node.tag}.{node.classList[0]}";
            if (type == "text" && !string.IsNullOrEmpty(node.text)) return $"Text_{Slice16(node.text)}";
            return $"{node.tag}_{node.nodeId}";
        }

        // --- markup tintability (replicates SvgConverter.isTintable) -------------

        private static readonly Regex GradientEtcRe = new Regex(
            @"<(lineargradient|radialgradient|filter|mask|image|pattern)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex FillStrokeRe = new Regex(
            @"(?:fill|stroke)\s*[:=]\s*[""']?\s*([^""';\s>)]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Markup-level tintability guess (informational flag for the IR builder; the
        /// manifest's authoritative value comes from rasterized-pixel classification in
        /// the parent's SvgConverter). Mirrors <c>isTintable</c> from SvgConverter.ts.
        /// </summary>
        private static bool IsTintableMarkup(string markup)
        {
            if (GradientEtcRe.IsMatch(markup)) return false;
            return DistinctColors(markup).Count <= 1;
        }

        private static HashSet<string> DistinctColors(string markup)
        {
            var colors = new HashSet<string>();
            foreach (Match m in FillStrokeRe.Matches(markup))
            {
                var v = m.Groups[1].Value.ToLowerInvariant();
                if (v == "none" || v == "currentcolor" || v == "transparent" || v == "inherit") continue;
                if (v.StartsWith("url(") || v.StartsWith("rgb(0,0,0") || v == "#000" || v == "#000000" || v == "black") continue;
                colors.Add(v);
            }
            return colors;
        }

        // --- helpers -------------------------------------------------------------

        private sealed class ChildSort
        {
            public IrNode Ir = new IrNode();
            public int Z;
            public int Order;
        }

        private static int ParseZ(RawNode node)
        {
            // JS parseInt(zIndex, 10): leading integer; "auto"/"" => NaN => 0.
            var s = (node.style.zIndex ?? string.Empty).TrimStart();
            var m = Regex.Match(s, @"^[+-]?\d+");
            if (m.Success && int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var z))
                return z;
            return 0;
        }

        // Math.round(n*100)/100 — JS rounds .5 toward +Infinity.
        private static float Round(float n)
        {
            var scaled = n * 100.0;
            var rounded = Math.Floor(scaled + 0.5);
            return (float)(rounded / 100.0);
        }

        private static float Clamp01(float n) => Math.Max(0f, Math.Min(1f, n));

        // JS: parseFloat(s.opacity) || 1 — NaN or 0 falls back to 1.
        private static float ParseOpacity(string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                var s = value.TrimStart();
                var m = Regex.Match(s, @"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?");
                if (m.Success && float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n != 0f)
                    return n;
            }
            return 1f;
        }

        private static string Capitalize(string s)
            => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        // JS String.slice(0,16).trim() — slice by UTF-16 code units.
        private static string Slice16(string s)
        {
            var sliced = s.Length <= 16 ? s : s.Substring(0, 16);
            return sliced.Trim();
        }

        private static bool ObjectFitPreserves(string inlineStyle, string tag)
        {
            if (tag == "img")
            {
                if (Regex.IsMatch(inlineStyle, @"object-fit\s*:\s*contain", RegexOptions.IgnoreCase)) return true;
                if (Regex.IsMatch(inlineStyle, @"object-fit\s*:\s*cover", RegexOptions.IgnoreCase)) return false;
                return true; // <img> default keeps intrinsic ratio
            }
            return false;
        }

        // Stable sort matching JS Array.prototype.sort (V8 is stable).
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
