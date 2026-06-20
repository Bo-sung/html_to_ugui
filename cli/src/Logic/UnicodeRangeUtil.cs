using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter
{
    /// <summary>A single inclusive codepoint range from a CSS <c>unicode-range</c> value.</summary>
    public struct CodeRange
    {
        public int lo;
        public int hi;
    }

    /// <summary>
    /// Parser for CSS <c>unicode-range</c> values, used to pick the @font-face
    /// subsets a page actually needs (so CJK fonts get the right glyphs instead of
    /// just the first Latin subset Google Fonts happens to list).
    /// </summary>
    public static class UnicodeRangeUtil
    {
        private static readonly Regex UPlusPrefix = new Regex(@"^u\+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Parse "U+0000-00FF, U+0131, U+4??" into ranges. Empty/absent => [] (covers all).</summary>
        public static List<CodeRange> ParseUnicodeRange(string value)
        {
            var ranges = new List<CodeRange>();
            if (string.IsNullOrEmpty(value)) return ranges;

            foreach (var partRaw in value.Split(','))
            {
                var part = UPlusPrefix.Replace(partRaw.Trim(), string.Empty);
                if (part.Length == 0) continue;

                if (part.Contains("-"))
                {
                    var ab = part.Split('-');
                    if (TryParseHex(ab[0], out var lo) && TryParseHex(ab.Length > 1 ? ab[1] : string.Empty, out var hi))
                        ranges.Add(new CodeRange { lo = lo, hi = hi });
                }
                else if (part.Contains("?"))
                {
                    if (TryParseHex(part.Replace("?", "0"), out var lo) && TryParseHex(part.Replace("?", "F"), out var hi))
                        ranges.Add(new CodeRange { lo = lo, hi = hi });
                }
                else
                {
                    if (TryParseHex(part, out var cp))
                        ranges.Add(new CodeRange { lo = cp, hi = cp });
                }
            }
            return ranges;
        }

        /// <summary>True if any codepoint in <paramref name="used"/> falls inside <paramref name="ranges"/>. Empty ranges => true.</summary>
        public static bool RangeCoversAny(List<CodeRange> ranges, ISet<int> used)
        {
            if (ranges == null || ranges.Count == 0) return true; // no range declared => covers everything
            foreach (var cp in used)
            {
                foreach (var r in ranges)
                {
                    if (cp >= r.lo && cp <= r.hi) return true;
                }
            }
            return false;
        }

        /// <summary>Collect the distinct codepoints used in a string (iterating by Unicode code points, not chars).</summary>
        public static void CodepointsOf(string text, ISet<int> into)
        {
            if (string.IsNullOrEmpty(text)) return;
            for (var i = 0; i < text.Length;)
            {
                int cp = char.ConvertToUtf32(text, i);
                into.Add(cp);
                i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
            }
        }

        // Emulates JS parseInt(s, 16): leading hex digits, ignore trailing junk; NaN => false.
        // unicode-range values are always unsigned, so we only need to read leading hex digits.
        private static bool TryParseHex(string s, out int value)
        {
            value = 0;
            if (s == null) return false;
            var m = Regex.Match(s.Trim(), @"^[0-9a-fA-F]+");
            if (!m.Success) return false;
            // Parse via long to tolerate up to U+10FFFF without overflow, then narrow.
            if (long.TryParse(m.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var l))
            {
                value = unchecked((int)l);
                return true;
            }
            return false;
        }
    }
}
