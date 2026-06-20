using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter
{
    /// <summary>
    /// Small CSS value parsers used by the IR builder. We only need the subset of
    /// CSS that survives a <c>getComputedStyle</c> read — already normalized by the
    /// browser (lengths in px, colors as rgb()/rgba()) — so these stay simple.
    /// </summary>
    public static class CssUtil
    {
        private static readonly Regex PxRe = new Regex(@"^(-?[\d.]+)px$", RegexOptions.Compiled);

        // rgb()/rgba() with optional alpha (comma or slash separated, alpha may be a percentage).
        private static readonly Regex RgbRe = new Regex(
            @"^rgba?\(\s*([\d.]+)\s*[, ]\s*([\d.]+)\s*[, ]\s*([\d.]+)\s*(?:[,/]\s*([\d.%]+)\s*)?\)$",
            RegexOptions.Compiled);

        private static readonly Regex HexRe = new Regex(@"^#([0-9a-f]{3,8})$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Dictionary<int, string> WeightNames = new Dictionary<int, string>
        {
            { 100, "Thin" },
            { 200, "ExtraLight" },
            { 300, "Light" },
            { 400, "Regular" },
            { 500, "Medium" },
            { 600, "SemiBold" },
            { 700, "Bold" },
            { 800, "ExtraBold" },
            { 900, "Black" },
        };

        /// <summary>Parse a computed length like "16px" / "0px" / "" -> number (px).</summary>
        public static float Px(string value, float fallback = 0f)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            var m = PxRe.Match(value.Trim());
            if (m.Success) return ParseFloatInvariant(m.Groups[1].Value);
            // JS parseFloat: parses a leading number, ignoring trailing junk.
            if (TryParseLeadingFloat(value, out var n)) return n;
            return fallback;
        }

        /// <summary>Parse computed line-height: "normal" -> null, "24px" -> 24, "1.5" -> ratio*fontSize.</summary>
        public static float? LineHeight(string value, float fontSize)
        {
            if (string.IsNullOrEmpty(value) || value == "normal") return null;
            var m = PxRe.Match(value.Trim());
            if (m.Success) return ParseFloatInvariant(m.Groups[1].Value);
            if (TryParseLeadingFloat(value, out var n)) return n * fontSize;
            return null;
        }

        /// <summary>
        /// Parse a computed color string. Handles rgb()/rgba(), #hex, and named
        /// "transparent". Computed styles almost always come back as rgb()/rgba().
        /// Returns null for "none"/"transparent"/unparseable (caller decides default).
        /// </summary>
        public static RgbaColor? Color(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var v = value.Trim().ToLowerInvariant();
            if (v == "transparent" || v == "none" || v == "currentcolor") return null;

            var rgb = RgbRe.Match(v);
            if (rgb.Success)
            {
                float a;
                if (!rgb.Groups[4].Success)
                {
                    a = 1f;
                }
                else
                {
                    var alphaStr = rgb.Groups[4].Value;
                    a = alphaStr.EndsWith("%")
                        ? ParseFloatInvariant(alphaStr.Substring(0, alphaStr.Length - 1)) / 100f
                        : ParseFloatInvariant(alphaStr);
                }

                return new RgbaColor
                {
                    r = Round4(ParseFloatInvariant(rgb.Groups[1].Value) / 255f),
                    g = Round4(ParseFloatInvariant(rgb.Groups[2].Value) / 255f),
                    b = Round4(ParseFloatInvariant(rgb.Groups[3].Value) / 255f),
                    a = a,
                };
            }

            var hex = ParseHex(v);
            if (hex.HasValue) return hex;
            return null;
        }

        public static RgbaColor? ParseHex(string v)
        {
            if (v == null) return null;
            var m = HexRe.Match(v.Trim());
            if (!m.Success) return null;
            var h = m.Groups[1].Value;
            if (h.Length == 3 || h.Length == 4)
            {
                var sb = new System.Text.StringBuilder(h.Length * 2);
                foreach (var c in h) { sb.Append(c); sb.Append(c); }
                h = sb.ToString();
            }
            if (h.Length != 6 && h.Length != 8) return null;
            var r = HexByte(h, 0) / 255f;
            var g = HexByte(h, 2) / 255f;
            var b = HexByte(h, 4) / 255f;
            var a = h.Length == 8 ? HexByte(h, 6) / 255f : 1f;
            return new RgbaColor { r = Round4(r), g = Round4(g), b = Round4(b), a = Round4(a) };
        }

        /// <summary>IrColor -> "#rrggbb" or "#rrggbbaa".</summary>
        public static string ColorToHex(RgbaColor c)
        {
            string H(float n)
            {
                var clamped = Math.Max(0f, Math.Min(1f, n));
                var i = (int)Math.Round(clamped * 255.0, MidpointRounding.AwayFromZero);
                return i.ToString("x2", CultureInfo.InvariantCulture);
            }

            var baseHex = "#" + H(c.r) + H(c.g) + H(c.b);
            return c.a >= 1f ? baseHex : baseHex + H(c.a);
        }

        /// <summary>Normalize any CSS color string straight to hex (for color tokens). null if unparseable.</summary>
        public static string CssColorToHex(string value)
        {
            var c = Color(value);
            return c.HasValue ? ColorToHex(c.Value) : null;
        }

        /// <summary>Map CSS font-weight (named or numeric) to a numeric weight.</summary>
        public static int FontWeight(string value)
        {
            if (string.IsNullOrEmpty(value)) return 400;
            var v = value.Trim().ToLowerInvariant();
            if (v == "normal") return 400;
            if (v == "bold") return 700;
            if (v == "lighter") return 300;
            if (v == "bolder") return 700;
            // JS parseInt(v, 10): leading integer, ignores trailing junk.
            if (TryParseLeadingInt(v, out var n)) return n;
            return 400;
        }

        /// <summary>Primary family from a font-family list, unquoted.</summary>
        public static string PrimaryFontFamily(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var parts = value.Split(',');
            var first = parts.Length > 0 ? parts[0].Trim() : null;
            if (string.IsNullOrEmpty(first)) return null;
            return StripQuotes(first);
        }

        /// <summary>All families in a font-family list (the CSS fallback chain), unquoted.</summary>
        public static List<string> AllFontFamilies(string value)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(value)) return result;
            foreach (var f in value.Split(','))
            {
                var trimmed = StripQuotes(f.Trim());
                if (trimmed.Length > 0) result.Add(trimmed);
            }
            return result;
        }

        public static string WeightName(int weight)
        {
            // Snap to nearest defined 100-step.
            var snapped = Math.Max(100, Math.Min(900, (int)Math.Round(weight / 100.0, MidpointRounding.AwayFromZero) * 100));
            return WeightNames.TryGetValue(snapped, out var name) ? name : "Regular";
        }

        /// <summary>Normalize CSS text-align to one of "left" | "center" | "right" | "justify".</summary>
        public static string TextAlign(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "center":
                    return "center";
                case "right":
                case "end":
                    return "right";
                case "justify":
                    return "justify";
                default:
                    return "left";
            }
        }

        // --- helpers ---

        // Mirrors JS `+(x).toFixed(4)`: round to 4 decimals (half away from zero, like toFixed).
        private static float Round4(float n)
        {
            return (float)Math.Round((double)n, 4, MidpointRounding.AwayFromZero);
        }

        private static int HexByte(string h, int start)
        {
            return int.Parse(h.Substring(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        // Strip a single leading and/or trailing quote (matches JS /^['"]|['"]$/g replace).
        private static string StripQuotes(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            int start = 0;
            int end = s.Length;
            if (s[0] == '\'' || s[0] == '"') start = 1;
            if (end > start && (s[end - 1] == '\'' || s[end - 1] == '"')) end -= 1;
            return s.Substring(start, end - start);
        }

        private static float ParseFloatInvariant(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // Emulates JS parseFloat: skip leading whitespace, take an optional sign,
        // digits, optional decimal point and fraction (and exponent), ignore the rest.
        private static bool TryParseLeadingFloat(string value, out float result)
        {
            result = 0f;
            if (value == null) return false;
            var s = value.TrimStart();
            var m = Regex.Match(s, @"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?");
            if (!m.Success) return false;
            return float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        }

        // Emulates JS parseInt(v, 10): leading optional sign + digits, ignore the rest.
        private static bool TryParseLeadingInt(string value, out int result)
        {
            result = 0;
            if (value == null) return false;
            var s = value.TrimStart();
            var m = Regex.Match(s, @"^[+-]?\d+");
            if (!m.Success) return false;
            return int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }
    }
}
