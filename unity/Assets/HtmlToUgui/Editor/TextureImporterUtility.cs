using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Applies the sprite import settings from spec section 8 to generated
    /// textures so they import as UGUI-ready single sprites.
    /// </summary>
    public static class TextureImporterUtility
    {
        public static Sprite ImportAsSprite(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[HtmlToUgui] No TextureImporter at {assetPath}");
                return null;
            }

            bool dirty = false;
            void Set<T>(T current, T desired, System.Action<T> apply)
            {
                if (!Equals(current, desired)) { apply(desired); dirty = true; }
            }

            Set(importer.textureType, TextureImporterType.Sprite, v => importer.textureType = v);
            Set(importer.spriteImportMode, SpriteImportMode.Single, v => importer.spriteImportMode = v);
            Set(importer.alphaIsTransparency, true, v => importer.alphaIsTransparency = v);
            Set(importer.mipmapEnabled, false, v => importer.mipmapEnabled = v);
            Set(importer.sRGBTexture, true, v => importer.sRGBTexture = v);
            Set(importer.wrapMode, TextureWrapMode.Clamp, v => importer.wrapMode = v);

            // Allow non-power-of-two UI sprites at full resolution.
            var s = importer.GetDefaultPlatformTextureSettings();
            if (s.textureCompression != TextureImporterCompression.Uncompressed)
            {
                s.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SetPlatformTextureSettings(s);
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}
