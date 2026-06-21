using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HtmlToUgui.Converter
{
    /// <summary>
    /// JSON writers for the IR document, asset manifest, and debug reports. Output
    /// must match the existing files byte-for-shape (camelCase keys, 2-space indent,
    /// JS-style number formatting) since the Unity importer reads them.
    /// </summary>
    public static class Writers
    {
        /// <summary>Shared serializer options matching the TS JSON.stringify(value, null, 2) shape.</summary>
        public static readonly JsonSerializerOptions Options = BuildOptions();

        private static JsonSerializerOptions BuildOptions()
        {
            var o = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never,
                WriteIndented = true,
                // Match Node's JSON.stringify which does not escape non-ASCII (e.g. Korean text).
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            };
            // System.Text.Json already writes float in shortest round-trip form
            // (0.9529, 20.7, 1280), matching JS Number formatting — no converter needed.
            return o;
        }

        /// <summary>Write {Page}.ir.json under Metadata/. Returns the absolute path.</summary>
        public static string WriteIR(string outDir, IrDocument doc)
        {
            var path = Path.Combine(outDir, OutDirs.Metadata, $"{doc.PageName}.ir.json");
            WriteJson(path, doc);
            return path;
        }

        /// <summary>Assemble + write {Page}.assetManifest.json under Metadata/.</summary>
        public static (string Path, AssetManifest Manifest) WriteManifest(
            string outDir,
            string pageName,
            List<ManifestAsset> assets,
            Dictionary<string, string> colors,
            Dictionary<string, Dictionary<string, string>> fonts)
        {
            var manifest = new AssetManifest
            {
                SchemaVersion = IrSchema.Version,
                PageName = pageName,
                Assets = assets,
                Colors = colors,
                Fonts = fonts,
            };
            var path = Path.Combine(outDir, OutDirs.Metadata, $"{pageName}.assetManifest.json");
            WriteJson(path, manifest);
            return (path, manifest);
        }

        /// <summary>Write the reusable-component detection report under Debug/.</summary>
        public static void WriteComponents(string outDir, object report)
            => WriteJson(Path.Combine(outDir, OutDirs.Debug, "components.json"), report);

        /// <summary>Write the debug JSON reports (warnings / missing / unsupported).</summary>
        public static void WriteDebugReports(string outDir, object warnings, object missing, object unsupported)
        {
            WriteJson(Path.Combine(outDir, OutDirs.Debug, "warnings.json"), warnings);
            WriteJson(Path.Combine(outDir, OutDirs.Debug, "missing-assets.json"), missing);
            WriteJson(Path.Combine(outDir, OutDirs.Debug, "unsupported-css.json"), unsupported);
        }

        private static void WriteJson(string absPath, object value)
        {
            var dir = Path.GetDirectoryName(absPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(value, value.GetType(), Options);
            File.WriteAllText(absPath, json, new System.Text.UTF8Encoding(false));
        }
    }
}
