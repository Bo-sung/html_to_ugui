using System.Collections.Generic;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// DTOs mirroring the converter's IR (`{Page}.ir.json`) and asset manifest
    /// (`{Page}.assetManifest.json`). Deserialized with Newtonsoft.Json. Keep in
    /// sync with converter/src/ir/types.ts.
    /// </summary>
    public class IrColor
    {
        public float r, g, b, a = 1f;
        public Color ToColor() => new Color(r, g, b, a);
    }

    public class Bounds
    {
        public float x, y, width, height;
    }

    public class CornerRadius
    {
        public float topLeft, topRight, bottomRight, bottomLeft;
        public bool IsZero => topLeft == 0 && topRight == 0 && bottomRight == 0 && bottomLeft == 0;
    }

    public class IrStyle
    {
        public IrColor color;
        public IrColor backgroundColor;
        public float opacity = 1f;
        public CornerRadius borderRadius;
        public float borderWidth;
        public IrColor borderColor;
        public string fontFamily;
        public float fontSize = 16f;
        public int fontWeight = 400;
        public string fontStyle = "normal";
        public float? lineHeight;
        public string textAlign = "left";
        public int zIndex;
        public string overflow;
        public string boxShadow;
    }

    public class AssetRefs
    {
        public string backgroundImage;
        public string font;
        public string sprite;
    }

    public class TextData
    {
        public string text;
        public float? lineHeight;
        public float letterSpacing;
    }

    public class ImageData
    {
        public bool preserveAspect;
        public string backgroundSize;
        public string backgroundPosition;
        public IrColor tintColor;
        public bool isSvg;
        public bool isTintable;
    }

    public class ButtonData
    {
        public IrColor normalColor;
        public IrColor hoverColor;
        public IrColor pressedColor;
        public IrColor disabledColor;
        public string onClickHandlerName;
    }

    public class InputData
    {
        public bool multiline;
        public string placeholder;
        public string inputType;
        public string value;
    }

    public class ScrollData
    {
        public bool horizontal;
        public bool vertical;
        public Bounds contentSize;
    }

    public class IrNode
    {
        public string id;
        public string name;
        public string tag;
        public string type;
        public List<string> classList = new List<string>();
        public Bounds bounds;
        public IrStyle style;
        public AssetRefs assetRefs;
        public bool clickable;

        public TextData text;
        public ImageData image;
        public ButtonData button;
        public InputData input;
        public ScrollData scroll;

        /// <summary>Set on a repeated-subtree root: the reusable component this instances.</summary>
        public string componentId;

        public List<IrNode> children = new List<IrNode>();
    }

    public class Viewport
    {
        public float width, height, dpr = 1f;
    }

    public class ComponentRef
    {
        public string id;
        public string name;
        public string templateNodeId;
    }

    public class IrDocument
    {
        public int schemaVersion;
        public string pageName;
        public string sourceUrl;
        public Viewport viewport;
        public string generatedAt;
        public IrNode root;
        public List<ComponentRef> components;
    }

    // --- manifest ---

    public class ManifestAsset
    {
        public string id;
        public string type;          // image | svg-icon | font
        public string source;
        public string output;        // relative POSIX path under the page folder
        public string unityType;     // Sprite | Texture | TMP_FontAsset
        public int? width;
        public int? height;
        public bool tintable;
        public string color;         // hex for tintable svg-icon
        public string fontFamily;
        public int fontWeight;
        public string fontStyle;
        public bool missing;
        public string note;
    }

    public class AssetManifest
    {
        public int schemaVersion;
        public string pageName;
        public List<ManifestAsset> assets = new List<ManifestAsset>();
        public Dictionary<string, string> colors = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> fonts = new Dictionary<string, Dictionary<string, string>>();
    }
}
