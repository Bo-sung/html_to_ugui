using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace HtmlToUgui.Converter
{
    /// <summary>
    /// Intermediate Representation (IR) DTOs emitted by the converter and consumed by
    /// the Unity Editor importer. Two files are produced per page:
    ///   {Page}.ir.json            — the UI node tree (<see cref="IrDocument"/>)
    ///   {Page}.assetManifest.json — assets + color tokens (<see cref="AssetManifest"/>)
    ///
    /// Property names are PascalCase but serialize as camelCase (see Writers). String
    /// unions from the TS source (`type`, `textAlign`, `fontStyle`, `unityType`,
    /// asset `type`) are modeled as plain strings to match byte-for-shape. Optional
    /// node-data blocks are omitted when null (mirrors TS `undefined` omission).
    /// </summary>
    public static class IrSchema
    {
        public const int Version = 1;
    }

    public class Bounds
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    /// <summary>RGBA color, components 0..1, matching UnityEngine.Color.</summary>
    public class IrColor
    {
        public float R { get; set; }
        public float G { get; set; }
        public float B { get; set; }
        public float A { get; set; }

        /// <summary>Build an IrColor from a RgbaColor, or null if the source is null.</summary>
        public static IrColor? From(RgbaColor? c)
        {
            if (!c.HasValue) return null;
            var v = c.Value;
            return new IrColor { R = v.r, G = v.g, B = v.b, A = v.a };
        }
    }

    public class CornerRadius
    {
        public float TopLeft { get; set; }
        public float TopRight { get; set; }
        public float BottomRight { get; set; }
        public float BottomLeft { get; set; }
    }

    public class IrStyle
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? Color { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? BackgroundColor { get; set; }

        public float Opacity { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public CornerRadius? BorderRadius { get; set; }

        public float BorderWidth { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? BorderColor { get; set; }

        public string? FontFamily { get; set; }
        public float FontSize { get; set; }
        public int FontWeight { get; set; }

        /// <summary>"normal" | "italic".</summary>
        public string FontStyle { get; set; } = "normal";

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public float? LineHeight { get; set; }

        /// <summary>"left" | "center" | "right" | "justify".</summary>
        public string TextAlign { get; set; } = "left";

        public int ZIndex { get; set; }
        public string? Overflow { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? BoxShadow { get; set; }
    }

    public class AssetRefs
    {
        /// <summary>Manifest asset id for an &lt;img&gt;/&lt;svg&gt; sprite, if any.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Sprite { get; set; }

        /// <summary>Manifest asset id for a background-image, if any.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? BackgroundImage { get; set; }

        /// <summary>Manifest asset id for the font matching family+weight, if resolved.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Font { get; set; }
    }

    public class TextData
    {
        public string Text { get; set; } = string.Empty;

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public float? LineHeight { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? LetterSpacing { get; set; }
    }

    public class ImageData
    {
        public bool PreserveAspect { get; set; }

        /// <summary>"contain" | "cover" | "auto" | explicit. Drives Unity fit behavior.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? BackgroundSize { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? BackgroundPosition { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? TintColor { get; set; }

        public bool IsSvg { get; set; }

        /// <summary>True for single-color svg icons that should be tinted via Image.color.</summary>
        public bool IsTintable { get; set; }
    }

    public class ButtonData
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? NormalColor { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? HoverColor { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? PressedColor { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public IrColor? DisabledColor { get; set; }

        /// <summary>Generated C# handler method name, or null if no handler detected.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? OnClickHandlerName { get; set; }
    }

    public class InputData
    {
        public bool Multiline { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Placeholder { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? InputType { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Value { get; set; }
    }

    public class ContentSize
    {
        public float Width { get; set; }
        public float Height { get; set; }
    }

    public class ScrollData
    {
        public bool Horizontal { get; set; }
        public bool Vertical { get; set; }
        public ContentSize ContentSize { get; set; } = new ContentSize();
    }

    public class IrNode
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;

        /// <summary>"container"|"text"|"image"|"svg"|"button"|"input"|"textarea"|"dropdown"|"scroll".</summary>
        public string Type { get; set; } = "container";

        public List<string> ClassList { get; set; } = new List<string>();
        public Bounds Bounds { get; set; } = new Bounds();
        public IrStyle Style { get; set; } = new IrStyle();
        public AssetRefs AssetRefs { get; set; } = new AssetRefs();
        public bool Clickable { get; set; }

        /// <summary>Set on a repeated-subtree ROOT: the reusable component this is an instance of.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ComponentId { get; set; }

        public List<IrNode> Children { get; set; } = new List<IrNode>();

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public TextData? Text { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ImageData? Image { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ButtonData? Button { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public InputData? Input { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ScrollData? Scroll { get; set; }
    }

    public class IrViewport
    {
        public float Width { get; set; }
        public float Height { get; set; }
        public float Dpr { get; set; }
    }

    public class IrDocument
    {
        public int SchemaVersion { get; set; }
        public string PageName { get; set; } = string.Empty;
        public string SourceUrl { get; set; } = string.Empty;
        public IrViewport Viewport { get; set; } = new IrViewport();
        public string GeneratedAt { get; set; } = string.Empty;
        public IrNode Root { get; set; } = new IrNode();

        /// <summary>Reusable component templates (repeated subtrees). Null when none detected.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<ComponentRef>? Components { get; set; }
    }

    /// <summary>A reusable component: the structure shared by its instances.</summary>
    public class ComponentRef
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        /// <summary>Node id of the representative instance the prefab is built from.</summary>
        public string TemplateNodeId { get; set; } = string.Empty;
    }

    // -----------------------------------------------------------------------
    // Asset manifest
    // -----------------------------------------------------------------------

    public class ManifestAsset
    {
        public string Id { get; set; } = string.Empty;

        /// <summary>"image" | "svg-icon" | "font".</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>Original source: absolute URL, "inline-svg:node-N", or "data-uri".</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Output path relative to the generated page folder, POSIX separators.</summary>
        public string Output { get; set; } = string.Empty;

        /// <summary>"Sprite" | "Texture" | "TMP_FontAsset".</summary>
        public string UnityType { get; set; } = string.Empty;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Width { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Height { get; set; }

        /// <summary>svg-icon: single-color and tintable via Image.color.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Tintable { get; set; }

        /// <summary>svg-icon resolved color (hex).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Color { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? FontFamily { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? FontWeight { get; set; }

        /// <summary>"normal" | "italic".</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? FontStyle { get; set; }

        /// <summary>True when the source could not be obtained/converted (broken ref).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Missing { get; set; }

        /// <summary>Free-form note (e.g. "woff2-&gt;ttf conversion failed, using fallback").</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Note { get; set; }
    }

    public class AssetManifest
    {
        public int SchemaVersion { get; set; }
        public string PageName { get; set; } = string.Empty;
        public List<ManifestAsset> Assets { get; set; } = new List<ManifestAsset>();

        /// <summary>Color tokens: CSS var name (incl. leading --) -&gt; hex.</summary>
        public Dictionary<string, string> Colors { get; set; } = new Dictionary<string, string>();

        /// <summary>Font family -&gt; weight -&gt; manifest asset id.</summary>
        public Dictionary<string, Dictionary<string, string>> Fonts { get; set; }
            = new Dictionary<string, Dictionary<string, string>>();
    }
}
