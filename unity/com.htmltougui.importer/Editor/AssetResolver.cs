using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Resolves manifest asset ids to imported Unity objects (Sprite, TMP font).
    ///
    /// The converter output (the "source folder") may live anywhere on disk —
    /// even outside the project. This resolver READS source bytes from there and
    /// only the generated Unity assets (sprites/fonts) are copied into the
    /// project's <c>outputAssetDir</c> (under Assets/) and imported, since a saved
    /// prefab can only reference assets that live in the AssetDatabase.
    /// Falls back to the TMP default font when a font asset is missing.
    /// </summary>
    public class AssetResolver
    {
        private readonly string sourceFolder;     // absolute OS path (external ok)
        private readonly string outputAssetDir;   // "Assets/Generated/<Page>"
        private readonly string projectRoot;      // parent of Application.dataPath
        private readonly Dictionary<string, ManifestAsset> byId = new Dictionary<string, ManifestAsset>();
        private readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        private readonly Dictionary<string, TMP_FontAsset> fontCache = new Dictionary<string, TMP_FontAsset>();
        private readonly TMP_FontAsset fallbackFont;

        public AssetResolver(string sourceFolder, string outputAssetDir, AssetManifest manifest, TMP_FontAsset fallbackFont)
        {
            this.sourceFolder = sourceFolder.Replace('\\', '/').TrimEnd('/');
            this.outputAssetDir = outputAssetDir.Replace('\\', '/').TrimEnd('/');
            this.projectRoot = Directory.GetParent(Application.dataPath).FullName;
            this.fallbackFont = fallbackFont != null ? fallbackFont : SafeDefaultFont();
            if (manifest?.assets != null)
            {
                foreach (var a in manifest.assets)
                {
                    if (!string.IsNullOrEmpty(a.id)) byId[a.id] = a;
                }
            }
        }

        public string OutputAssetDir => outputAssetDir;

        private static TMP_FontAsset SafeDefaultFont()
        {
            // Throws if TMP Essentials hasn't been imported; page fonts come from
            // the manifest, so a null fallback is acceptable.
            try { return TMP_Settings.defaultFontAsset; }
            catch { return null; }
        }

        public bool TryGetAsset(string id, out ManifestAsset asset) => byId.TryGetValue(id, out asset);

        /// <summary>
        /// Copy a manifest asset's file from the source folder into the project's
        /// output dir and import it. Returns the Assets-relative path, or null if
        /// the source file is missing.
        /// </summary>
        private string EnsureImported(ManifestAsset a)
        {
            if (a.missing || string.IsNullOrEmpty(a.output)) return null;
            string srcOs = Path.Combine(sourceFolder, a.output);
            string destAssetPath = $"{outputAssetDir}/{a.output}";
            string destOs = Path.Combine(projectRoot, destAssetPath);

            if (!File.Exists(srcOs))
            {
                Debug.LogWarning($"[HtmlToUgui] Source asset missing: {srcOs}");
                return null;
            }
            // Only copy when source and destination differ (source may already be
            // inside Assets at the output location).
            if (Path.GetFullPath(srcOs) != Path.GetFullPath(destOs))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destOs));
                File.Copy(srcOs, destOs, true);
                AssetDatabase.ImportAsset(destAssetPath, ImportAssetOptions.ForceUpdate);
            }
            return destAssetPath;
        }

        public Sprite GetSprite(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (spriteCache.TryGetValue(id, out var cached)) return cached;
            Sprite sprite = null;
            if (byId.TryGetValue(id, out var a))
            {
                var path = EnsureImported(a);
                if (path != null) sprite = TextureImporterUtility.ImportAsSprite(path);
            }
            spriteCache[id] = sprite;
            return sprite;
        }

        public TMP_FontAsset GetFont(string id)
        {
            if (string.IsNullOrEmpty(id)) return fallbackFont;
            if (fontCache.TryGetValue(id, out var cached)) return cached;
            TMP_FontAsset font = fallbackFont;
            if (byId.TryGetValue(id, out var a) && !a.missing)
            {
                var path = EnsureImported(a);
                if (path != null) font = TmpFontAssetCreator.CreateOrLoad(path) ?? fallbackFont;
            }
            fontCache[id] = font;
            return font;
        }

        public TMP_FontAsset FallbackFont => fallbackFont;

        /// <summary>True when the asset is a single-color svg icon meant to be tinted.</summary>
        public bool IsTintableIcon(string id, out Color tint)
        {
            tint = Color.white;
            if (byId.TryGetValue(id, out var a) && a.type == "svg-icon" && a.tintable)
            {
                if (!string.IsNullOrEmpty(a.color)) AssetManifestLoader.TryParseHex(a.color, out tint);
                return true;
            }
            return false;
        }
    }
}
