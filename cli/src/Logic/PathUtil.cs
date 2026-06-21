using System;
using System.Text;
using System.Text.RegularExpressions;

namespace HtmlToUgui.Converter
{
    /// <summary>Output folder layout under the generated page directory (spec section 1).</summary>
    public static class OutDirs
    {
        public const string Prefabs = "Prefabs";
        public const string Textures = "Textures";
        public const string Sprites = "Sprites";
        public const string Fonts = "Fonts";
        public const string Materials = "Materials";
        public const string Styles = "Styles";
        public const string Scripts = "Scripts";
        public const string Metadata = "Metadata";
        public const string Debug = "Debug";
    }

    /// <summary>
    /// Path / file-stem helpers: slugify strings into safe file stems and derive a
    /// stem from a URL or data-uri source.
    /// </summary>
    public static class PathUtil
    {
        // JS \w == [A-Za-z0-9_]; keep ASCII-only semantics rather than .NET's Unicode \w.
        private static readonly Regex NonWordRe = new Regex(@"[^A-Za-z0-9_.-]+", RegexOptions.Compiled);
        private static readonly Regex MultiUnderscoreRe = new Regex(@"_{2,}", RegexOptions.Compiled);
        private static readonly Regex EdgeUnderscoreRe = new Regex(@"^_+|_+$", RegexOptions.Compiled);

        /// <summary>kebab/clean a string into a safe file stem.</summary>
        public static string Slug(string input, string fallback = "asset")
        {
            if (input == null) input = string.Empty;
            var s = input.Normalize(NormalizationForm.FormKD);
            s = NonWordRe.Replace(s, "_");
            s = MultiUnderscoreRe.Replace(s, "_");
            s = EdgeUnderscoreRe.Replace(s, string.Empty);
            s = s.ToLowerInvariant();
            return s.Length > 0 ? s : fallback;
        }

        /// <summary>Derive a reasonable file stem from a URL or data-uri source.</summary>
        public static string StemFromSource(string source, string fallback)
        {
            if (source == null) return fallback;
            if (source.StartsWith("data:") || source.StartsWith("inline-svg:")) return fallback;
            try
            {
                var u = new Uri(source);
                // Basename of the URL path.
                var path = u.AbsolutePath;
                var b = Basename(path);
                var dot = b.LastIndexOf('.');
                var name = dot > 0 ? b.Substring(0, dot) : b;
                return Slug(name, fallback);
            }
            catch
            {
                return fallback;
            }
        }

        // POSIX-style basename of a URL pathname (URLs always use '/').
        private static string Basename(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            // Trim a single trailing slash like node:path basename does for "a/b/".
            var trimmed = path.Length > 1 && path.EndsWith("/") ? path.Substring(0, path.Length - 1) : path;
            var idx = trimmed.LastIndexOf('/');
            return idx >= 0 ? trimmed.Substring(idx + 1) : trimmed;
        }
    }
}
