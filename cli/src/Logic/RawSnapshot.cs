using System.Collections.Generic;

namespace HtmlToUgui.Converter
{
    // Types for the *raw* snapshot produced inside the browser page context by the
    // in-page extractor. These are intentionally close to the DOM/CSSOM; the Node
    // side (IRBuilder) reshapes them into the clean IR consumed by Unity.
    //
    // NOTE: populated by deserializing the in-page extraction JSON (System.Text.Json,
    // via PuppeteerSharp). Must be PROPERTIES (System.Text.Json ignores public fields
    // by default). Names match the camelCase JSON keys exactly.

    /// <summary>A border-box rectangle relative to the document, in CSS pixels.</summary>
    public class RawRect
    {
        public float x { get; set; }
        public float y { get; set; }
        public float width { get; set; }
        public float height { get; set; }
    }

    /// <summary>The subset of getComputedStyle values captured per element (raw CSS strings).</summary>
    public class RawComputedStyle
    {
        public string display { get; set; }
        public string position { get; set; }
        public string overflow { get; set; }
        public string overflowX { get; set; }
        public string overflowY { get; set; }
        public string zIndex { get; set; }
        public string opacity { get; set; }

        public string color { get; set; }
        public string backgroundColor { get; set; }
        public string backgroundImage { get; set; }
        public string backgroundSize { get; set; }
        public string backgroundPosition { get; set; }
        public string backgroundRepeat { get; set; }

        public string fontFamily { get; set; }
        public string fontSize { get; set; }
        public string fontWeight { get; set; }
        public string fontStyle { get; set; }
        public string lineHeight { get; set; }
        public string textAlign { get; set; }
        public string letterSpacing { get; set; }
        public string whiteSpace { get; set; }
        public string textTransform { get; set; }

        public string borderTopLeftRadius { get; set; }
        public string borderTopRightRadius { get; set; }
        public string borderBottomLeftRadius { get; set; }
        public string borderBottomRightRadius { get; set; }
        public string borderTopWidth { get; set; }
        public string borderTopColor { get; set; }
        public string borderStyle { get; set; }

        public string paddingTop { get; set; }
        public string paddingRight { get; set; }
        public string paddingBottom { get; set; }
        public string paddingLeft { get; set; }
        public string marginTop { get; set; }
        public string marginRight { get; set; }
        public string marginBottom { get; set; }
        public string marginLeft { get; set; }

        public string boxShadow { get; set; }
        public string transform { get; set; }
        public string visibility { get; set; }

        /// <summary>SVG presentation attributes (only meaningful on svg subtrees).</summary>
        public string fill { get; set; }
        public string stroke { get; set; }
    }

    /// <summary>A single DOM node captured from the page, with its computed style and children.</summary>
    public class RawNode
    {
        public int nodeId { get; set; }
        public string tag { get; set; } // lowercased tagName, or "#text" for text nodes
        public string id { get; set; }
        public List<string> classList { get; set; } = new List<string>();
        /// <summary>Direct text content for text-bearing leaf elements; null for containers.</summary>
        public string text { get; set; }
        public Dictionary<string, string> attributes { get; set; } = new Dictionary<string, string>();
        public RawRect rect { get; set; }
        /// <summary>Computed style subset.</summary>
        public RawComputedStyle style { get; set; }

        public string src { get; set; }
        public string href { get; set; }
        public string backgroundImageUrl { get; set; }

        /// <summary>For &lt;svg&gt;: serialized outerHTML so the Node side can rasterize it.</summary>
        public string svgMarkup { get; set; }

        public bool clickable { get; set; }
        public bool scrollable { get; set; }
        /// <summary>True when the element renders no box (display:none / visibility:hidden / 0-size).</summary>
        public bool hidden { get; set; }

        public List<RawNode> children { get; set; } = new List<RawNode>();
    }

    /// <summary>One declared source URL of a @font-face, with its optional format hint.</summary>
    public class RawFontSource
    {
        public string url { get; set; }
        public string format { get; set; }
    }

    /// <summary>A parsed @font-face declaration.</summary>
    public class RawFontFace
    {
        public string fontFamily { get; set; }
        public string fontWeight { get; set; }
        public string fontStyle { get; set; }
        /// <summary>Candidate source URLs in declared order, resolved to absolute.</summary>
        public List<RawFontSource> sources { get; set; } = new List<RawFontSource>();
        /// <summary>The @font-face unicode-range, if declared. null = covers all codepoints.</summary>
        public string unicodeRange { get; set; }
    }

    /// <summary>Page viewport dimensions and device pixel ratio.</summary>
    public class RawViewport
    {
        public float width { get; set; }
        public float height { get; set; }
        public float dpr { get; set; }
    }

    /// <summary>Document scroll size — used for full-page sizing.</summary>
    public class RawScrollSize
    {
        public float width { get; set; }
        public float height { get; set; }
    }

    /// <summary>The top-level raw snapshot of a page as produced inside the browser context.</summary>
    public class RawSnapshot
    {
        public string url { get; set; }
        public RawViewport viewport { get; set; }
        public RawScrollSize scrollSize { get; set; }
        public RawNode root { get; set; }
        public List<RawFontFace> fontFaces { get; set; } = new List<RawFontFace>();
        /// <summary>URLs of cross-origin stylesheets (e.g. Google Fonts) parsed Node-side.</summary>
        public List<string> externalStylesheets { get; set; } = new List<string>();
        /// <summary>CSS custom properties read off :root (var name -> value).</summary>
        public Dictionary<string, string> cssVariables { get; set; } = new Dictionary<string, string>();
    }
}
