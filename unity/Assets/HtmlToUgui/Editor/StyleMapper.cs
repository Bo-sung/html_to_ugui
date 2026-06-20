using System.IO;
using HtmlToUgui.Runtime;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Builds the page's <see cref="HtmlToUguiStyleMap"/> from the manifest color
    /// tokens, resolved fonts, and icon sprites (spec section 11).
    /// </summary>
    public static class StyleMapper
    {
        public static HtmlToUguiStyleMap Generate(string pageFolder, string pageName, AssetManifest manifest, AssetResolver resolver)
        {
            var map = ScriptableObject.CreateInstance<HtmlToUguiStyleMap>();

            if (manifest.colors != null)
            {
                foreach (var kv in manifest.colors)
                {
                    if (AssetManifestLoader.TryParseHex(kv.Value, out var c))
                    {
                        map.colors.Add(new GeneratedColorToken { name = kv.Key, color = c });
                    }
                }
            }

            if (manifest.assets != null)
            {
                foreach (var a in manifest.assets)
                {
                    if (a.type == "font" && !a.missing)
                    {
                        var font = resolver.GetFont(a.id);
                        if (font != null)
                        {
                            map.fonts.Add(new GeneratedFontEntry
                            {
                                family = a.fontFamily,
                                weight = a.fontWeight,
                                italic = a.fontStyle == "italic",
                                font = font,
                            });
                        }
                    }
                    else if (a.type == "svg-icon" && !a.missing)
                    {
                        var sprite = resolver.GetSprite(a.id);
                        if (sprite != null)
                        {
                            map.icons.Add(new GeneratedIconEntry { id = a.id, sprite = sprite, tintable = a.tintable });
                        }
                    }
                }
            }

            string dir = $"{pageFolder}/Styles";
            Directory.CreateDirectory(dir);
            string path = $"{dir}/{pageName}StyleMap.asset";
            AssetDatabase.CreateAsset(map, path);
            EditorUtility.SetDirty(map);
            return map;
        }
    }
}
