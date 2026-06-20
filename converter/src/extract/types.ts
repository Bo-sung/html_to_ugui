/**
 * Types for the *raw* snapshot produced inside the browser page context by
 * `extract.browser.ts`. These are intentionally close to the DOM/CSSOM so the
 * in-page extractor stays simple; the Node side (IRBuilder) reshapes them into
 * the clean IR consumed by Unity.
 */

export interface RawRect {
  x: number;
  y: number;
  width: number;
  height: number;
}

/**
 * The subset of `getComputedStyle` values we capture per element. Kept as raw
 * CSS strings (e.g. "rgb(17, 24, 39)", "16px", "url(\"a.png\")") — parsing into
 * numbers/colors happens on the Node side so the browser payload stays small.
 */
export interface RawComputedStyle {
  display: string;
  position: string;
  overflow: string;
  overflowX: string;
  overflowY: string;
  zIndex: string;
  opacity: string;

  color: string;
  backgroundColor: string;
  backgroundImage: string;
  backgroundSize: string;
  backgroundPosition: string;
  backgroundRepeat: string;

  fontFamily: string;
  fontSize: string;
  fontWeight: string;
  fontStyle: string;
  lineHeight: string;
  textAlign: string;
  letterSpacing: string;
  whiteSpace: string;
  textTransform: string;

  borderTopLeftRadius: string;
  borderTopRightRadius: string;
  borderBottomLeftRadius: string;
  borderBottomRightRadius: string;
  borderTopWidth: string;
  borderTopColor: string;
  borderStyle: string;

  paddingTop: string;
  paddingRight: string;
  paddingBottom: string;
  paddingLeft: string;
  marginTop: string;
  marginRight: string;
  marginBottom: string;
  marginLeft: string;

  boxShadow: string;
  transform: string;
  visibility: string;

  /** SVG presentation attributes (only meaningful on svg subtrees). */
  fill: string;
  stroke: string;
}

export interface RawNode {
  nodeId: number;
  tag: string; // lowercased tagName, or "#text" for text nodes
  id: string;
  classList: string[];
  /** Direct text content for text-bearing leaf elements; null for containers. */
  text: string | null;
  attributes: Record<string, string>;
  rect: RawRect;
  /** Border-box rect relative to the document, in CSS pixels. */
  style: RawComputedStyle;

  /** Resolved resource hints (absolute URLs where applicable). */
  src: string | null; // <img>, <source>
  href: string | null; // <a>
  /** Raw `background-image` value already resolved to absolute url() if any. */
  backgroundImageUrl: string | null;

  /** For <svg>: serialized outerHTML so the Node side can rasterize it. */
  svgMarkup: string | null;

  clickable: boolean;
  scrollable: boolean;
  /** True when the element renders no box (display:none / visibility:hidden / 0-size). */
  hidden: boolean;

  children: RawNode[];
}

export interface RawFontFace {
  fontFamily: string;
  fontWeight: string;
  fontStyle: string;
  /** Candidate source URLs in declared order, resolved to absolute. */
  sources: { url: string; format: string | null }[];
  /**
   * The @font-face `unicode-range`, if declared (e.g. Google Fonts subsets).
   * null = covers all codepoints. Drives subset selection in FontConverter.
   */
  unicodeRange?: string | null;
}

export interface RawSnapshot {
  url: string;
  viewport: { width: number; height: number; dpr: number };
  /** Document scroll size — used for full-page sizing. */
  scrollSize: { width: number; height: number };
  root: RawNode;
  fontFaces: RawFontFace[];
  /**
   * URLs of stylesheets whose rules could not be read in-page (cross-origin,
   * e.g. Google Fonts). The Node side fetches + parses these for @font-face.
   */
  externalStylesheets: string[];
  /** CSS custom properties read off :root (var name -> value). */
  cssVariables: Record<string, string>;
}
