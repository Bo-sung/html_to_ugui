using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace HtmlToUgui.Runtime
{
    [Serializable]
    public struct GeneratedColorToken
    {
        [Tooltip("CSS variable name, including leading --")]
        public string name;
        public Color color;
    }

    [Serializable]
    public struct GeneratedFontEntry
    {
        public string family;
        public int weight;
        public bool italic;
        public TMP_FontAsset font;
    }

    [Serializable]
    public struct GeneratedIconEntry
    {
        public string id;
        public Sprite sprite;
        public bool tintable;
    }

    /// <summary>
    /// Theme/token bundle generated alongside a page prefab (spec section 11).
    /// Holds the page's CSS color tokens, resolved TMP fonts, and icon sprites so
    /// they can be reused or re-themed without editing the prefab directly.
    /// </summary>
    [CreateAssetMenu(menuName = "HtmlToUgui/Style Map", fileName = "StyleMap")]
    public class HtmlToUguiStyleMap : ScriptableObject
    {
        public List<GeneratedColorToken> colors = new List<GeneratedColorToken>();
        public List<GeneratedFontEntry> fonts = new List<GeneratedFontEntry>();
        public List<GeneratedIconEntry> icons = new List<GeneratedIconEntry>();

        public bool TryGetColor(string tokenName, out Color color)
        {
            foreach (var c in colors)
            {
                if (c.name == tokenName) { color = c.color; return true; }
            }
            color = Color.magenta;
            return false;
        }
    }
}
