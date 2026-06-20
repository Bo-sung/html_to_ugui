using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter
{
    /// <summary>
    /// Parses @font-face rules out of raw CSS text (spec "FontCollector"). Used for
    /// cross-origin stylesheets (e.g. Google Fonts) that the in-page extractor cannot
    /// read via the CSSOM. URLs are resolved against the stylesheet's own URL.
    /// </summary>
    public static class FontCollector
    {
        private static readonly Regex BlockRe = new Regex(@"@font-face\s*\{([^}]*)\}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // url( <opt-quote> <chars> <same-quote> ) optionally followed by format( ... ).
        private static readonly Regex SrcRe = new Regex(
            @"url\(\s*(['""]?)([^'"")]+)\1\s*\)(?:\s*format\(\s*(['""]?)([^'"")]+)\3\s*\))?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex EdgeQuoteRe = new Regex(@"^['""]|['""]$", RegexOptions.Compiled);

        public static List<RawFontFace> ParseFontFaces(string css, string baseUrl)
        {
            var faces = new List<RawFontFace>();
            if (string.IsNullOrEmpty(css)) return faces;

            foreach (Match block in BlockRe.Matches(css))
            {
                var body = block.Groups[1].Value;
                var family = Decl(body, "font-family");
                if (family == null) continue;
                var weight = Decl(body, "font-weight") ?? "400";
                var style = Decl(body, "font-style") ?? "normal";
                var srcRaw = DeclRaw(body, "src");
                if (srcRaw == null) continue;

                var sources = new List<RawFontSource>();
                foreach (Match m in SrcRe.Matches(srcRaw))
                {
                    var fmt = m.Groups[4].Success && m.Groups[4].Value.Length > 0
                        ? m.Groups[4].Value.ToLowerInvariant()
                        : null;
                    sources.Add(new RawFontSource { url = Absolute(m.Groups[2].Value, baseUrl), format = fmt });
                }

                if (sources.Count > 0)
                {
                    faces.Add(new RawFontFace
                    {
                        fontFamily = Unquote(family),
                        fontWeight = weight.Trim(),
                        fontStyle = style.Trim(),
                        sources = sources,
                        unicodeRange = Decl(body, "unicode-range"),
                    });
                }
            }
            return faces;
        }

        /// <summary>
        /// Merge newly-parsed faces into an existing list. Each subset block is kept
        /// (a family+weight may have many unicode-range subsets). Only exact duplicate
        /// blocks (same variant + range + first source url) are dropped.
        /// </summary>
        public static List<RawFontFace> MergeFontFaces(List<RawFontFace> existing, List<RawFontFace> incoming)
        {
            string Key(RawFontFace f)
            {
                var firstUrl = f.sources != null && f.sources.Count > 0 ? f.sources[0].url ?? string.Empty : string.Empty;
                var range = f.unicodeRange ?? string.Empty;
                return $"{f.fontFamily.ToLowerInvariant()}|{f.fontWeight}|{f.fontStyle}|{range}|{firstUrl}";
            }

            var seen = new HashSet<string>();
            var existingList = existing ?? new List<RawFontFace>();
            foreach (var f in existingList) seen.Add(Key(f));

            var output = new List<RawFontFace>(existingList);
            if (incoming != null)
            {
                foreach (var f in incoming)
                {
                    var k = Key(f);
                    if (!seen.Contains(k))
                    {
                        seen.Add(k);
                        output.Add(f);
                    }
                }
            }
            return output;
        }

        private static string Decl(string body, string prop)
        {
            var v = DeclRaw(body, prop);
            return v != null ? v.Trim() : null;
        }

        private static string DeclRaw(string body, string prop)
        {
            // (?:^|;)\s*<prop>\s*:\s*([^;]+) , case-insensitive.
            var re = new Regex($@"(?:^|;)\s*{Regex.Escape(prop)}\s*:\s*([^;]+)", RegexOptions.IgnoreCase);
            var m = re.Match(body);
            return m.Success ? m.Groups[1].Value : null;
        }

        // Mirrors JS: trim, strip edge quotes, take first comma-separated entry, trim, strip edge quotes again.
        private static string Unquote(string s)
        {
            var step1 = EdgeQuoteRe.Replace(s.Trim(), string.Empty);
            var first = step1.Split(',')[0].Trim();
            return EdgeQuoteRe.Replace(first, string.Empty);
        }

        private static string Absolute(string url, string baseUrl)
        {
            try
            {
                if (Uri.TryCreate(new Uri(baseUrl), url, out var resolved))
                    return resolved.AbsoluteUri;
                return url;
            }
            catch
            {
                return url;
            }
        }
    }
}
