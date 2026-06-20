using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Creates a dynamic <see cref="TMP_FontAsset"/> from an imported ttf/otf
    /// (spec section 10). The atlas is populated dynamically so glyph coverage is
    /// not limited at import time.
    /// </summary>
    public static class TmpFontAssetCreator
    {
        public static TMP_FontAsset CreateOrLoad(string fontFilePath)
        {
            string dir = Path.GetDirectoryName(fontFilePath);
            string stem = Path.GetFileNameWithoutExtension(fontFilePath);
            string tmpPath = $"{dir}/{stem}.asset".Replace('\\', '/');

            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(tmpPath);
            if (existing != null) return existing;

            var sourceFont = AssetDatabase.LoadAssetAtPath<Font>(fontFilePath);
            if (sourceFont == null)
            {
                Debug.LogWarning($"[HtmlToUgui] Could not load source font: {fontFilePath}");
                return null;
            }

            TMP_FontAsset fontAsset;
            try
            {
                fontAsset = TMP_FontAsset.CreateFontAsset(
                    sourceFont,
                    90, 9,
                    UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    1024, 1024,
                    AtlasPopulationMode.Dynamic,
                    enableMultiAtlasSupport: true);
            }
            catch (System.Exception e)
            {
                // CreateFontAsset NREs when TMP Essential Resources aren't imported.
                Debug.LogWarning($"[HtmlToUgui] TMP_FontAsset.CreateFontAsset failed for {stem} " +
                                 $"(import TMP Essential Resources: Window ▸ TextMeshPro). Using fallback. {e.GetType().Name}");
                return null;
            }

            if (fontAsset == null)
            {
                Debug.LogWarning($"[HtmlToUgui] TMP_FontAsset.CreateFontAsset returned null for {fontFilePath}");
                return null;
            }

            fontAsset.name = stem;
            AssetDatabase.CreateAsset(fontAsset, tmpPath);

            // Persist the generated material + atlas texture as sub-assets so the
            // reference survives a domain reload / project reopen.
            if (fontAsset.material != null)
            {
                fontAsset.material.name = stem + " Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }
            if (fontAsset.atlasTextures != null && fontAsset.atlasTextures.Length > 0 && fontAsset.atlasTextures[0] != null)
            {
                fontAsset.atlasTextures[0].name = stem + " Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return fontAsset;
        }
    }
}
