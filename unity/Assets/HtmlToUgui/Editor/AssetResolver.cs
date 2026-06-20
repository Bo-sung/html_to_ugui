using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Resolves manifest asset ids to imported Unity objects (Sprite, TMP font),
    /// importing each with the correct settings on first use. Falls back to the
    /// TMP default font when a font asset is missing (spec sections 18, 23).
    /// </summary>
    public class AssetResolver
    {
        private readonly string pageFolder;        // "Assets/Generated/LoginPage"
        private readonly AssetManifest manifest;
        private readonly Dictionary<string, ManifestAsset> byId = new Dictionary<string, ManifestAsset>();
        private readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        private readonly Dictionary<string, TMP_FontAsset> fontCache = new Dictionary<string, TMP_FontAsset>();
        private TMP_FontAsset fallbackFont;

        public AssetResolver(string pageFolder, AssetManifest manifest, TMP_FontAsset fallbackFont)
        {
            this.pageFolder = pageFolder.TrimEnd('/');
            this.manifest = manifest;
            this.fallbackFont = fallbackFont != null ? fallbackFont : SafeDefaultFont();
            if (manifest?.assets != null)
            {
                foreach (var a in manifest.assets)
                {
                    if (!string.IsNullOrEmpty(a.id)) byId[a.id] = a;
                }
            }
        }

        /// <summary>
        /// TMP_Settings.defaultFontAsset throws if TMP Essentials hasn't been
        /// imported. Page fonts come from the manifest, so a null fallback is fine.
        /// </summary>
        private static TMP_FontAsset SafeDefaultFont()
        {
            try { return TMP_Settings.defaultFontAsset; }
            catch { return null; }
        }

        public bool TryGetAsset(string id, out ManifestAsset asset) => byId.TryGetValue(id, out asset);

        private string FullPath(ManifestAsset a) => $"{pageFolder}/{a.output}";

        public Sprite GetSprite(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (spriteCache.TryGetValue(id, out var cached)) return cached;
            if (!byId.TryGetValue(id, out var a) || a.missing)
            {
                spriteCache[id] = null;
                return null;
            }
            string path = FullPath(a);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null && AssetDatabase.LoadAssetAtPath<Sprite>(path) == null)
            {
                Debug.LogWarning($"[HtmlToUgui] Sprite asset missing on disk: {path}");
                spriteCache[id] = null;
                return null;
            }
            var sprite = TextureImporterUtility.ImportAsSprite(path);
            spriteCache[id] = sprite;
            return sprite;
        }

        public TMP_FontAsset GetFont(string id)
        {
            if (string.IsNullOrEmpty(id)) return fallbackFont;
            if (fontCache.TryGetValue(id, out var cached)) return cached;
            if (!byId.TryGetValue(id, out var a) || a.missing)
            {
                fontCache[id] = fallbackFont;
                return fallbackFont;
            }
            string path = FullPath(a);
            var font = TmpFontAssetCreator.CreateOrLoad(path) ?? fallbackFont;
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
