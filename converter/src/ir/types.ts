/**
 * Intermediate Representation (IR) emitted by the converter and consumed by the
 * Unity Editor importer. Two files are produced per page:
 *   {Page}.ir.json            — the UI node tree (this file's `IrDocument`)
 *   {Page}.assetManifest.json — assets + color tokens (`AssetManifest`)
 *
 * Keep this file in sync with the C# DTOs on the Unity side. All coordinates are
 * in CSS pixels with a top-left origin (Unity importer flips Y).
 */

export const IR_SCHEMA_VERSION = 1;

export type NodeType =
  | 'container'
  | 'text'
  | 'image'
  | 'svg'
  | 'button'
  | 'input'
  | 'textarea'
  | 'dropdown'
  | 'scroll';

export interface Bounds {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** RGBA color, components 0..1, matching UnityEngine.Color. */
export interface IrColor {
  r: number;
  g: number;
  b: number;
  a: number;
}

export interface CornerRadius {
  topLeft: number;
  topRight: number;
  bottomRight: number;
  bottomLeft: number;
}

export interface IrStyle {
  color?: IrColor | null;
  backgroundColor?: IrColor | null;
  opacity: number;
  borderRadius?: CornerRadius | null;
  borderWidth?: number;
  borderColor?: IrColor | null;
  fontFamily?: string | null;
  fontSize?: number;
  fontWeight?: number;
  fontStyle?: 'normal' | 'italic';
  lineHeight?: number | null;
  textAlign?: 'left' | 'center' | 'right' | 'justify';
  zIndex: number;
  overflow?: string;
  /** Recorded but not necessarily honored in MVP (warnings logged). */
  boxShadow?: string | null;
}

export interface AssetRefs {
  /** Manifest asset id for a background-image, if any. */
  backgroundImage?: string | null;
  /** Manifest asset id for the font matching family+weight, if resolved. */
  font?: string | null;
  /** Manifest asset id for an <img>/<svg> sprite, if any. */
  sprite?: string | null;
}

export interface TextData {
  text: string;
  lineHeight?: number | null;
  letterSpacing?: number;
}

export interface ImageData {
  preserveAspect: boolean;
  /** "contain" | "cover" | "auto" | explicit. Drives Unity fit behavior. */
  backgroundSize?: string | null;
  backgroundPosition?: string | null;
  tintColor?: IrColor | null;
  isSvg: boolean;
  /** True for single-color svg icons that should be tinted via Image.color. */
  isTintable: boolean;
}

export interface ButtonData {
  normalColor?: IrColor | null;
  hoverColor?: IrColor | null;
  pressedColor?: IrColor | null;
  disabledColor?: IrColor | null;
  /** Generated C# handler method name, or null if no handler detected. */
  onClickHandlerName?: string | null;
}

export interface InputData {
  multiline: boolean;
  placeholder?: string | null;
  inputType?: string | null;
  value?: string | null;
}

export interface ScrollData {
  horizontal: boolean;
  vertical: boolean;
  contentSize: { width: number; height: number };
}

export interface IrNode {
  id: string;
  name: string;
  tag: string;
  type: NodeType;
  classList: string[];
  bounds: Bounds;
  style: IrStyle;
  assetRefs: AssetRefs;
  clickable: boolean;

  text?: TextData;
  image?: ImageData;
  button?: ButtonData;
  input?: InputData;
  scroll?: ScrollData;

  children: IrNode[];
}

export interface IrDocument {
  schemaVersion: number;
  pageName: string;
  sourceUrl: string;
  viewport: { width: number; height: number; dpr: number };
  generatedAt: string;
  root: IrNode;
}

// ---------------------------------------------------------------------------
// Asset manifest
// ---------------------------------------------------------------------------

export type AssetType = 'image' | 'svg-icon' | 'font';
export type UnityAssetType = 'Sprite' | 'Texture' | 'TMP_FontAsset';

export interface ManifestAsset {
  id: string;
  type: AssetType;
  /** Original source: absolute URL, "inline-svg:node-N", or "data-uri". */
  source: string;
  /** Output path relative to the generated page folder, POSIX separators. */
  output: string;
  unityType: UnityAssetType;
  width?: number;
  height?: number;
  /** svg-icon: single-color and tintable via Image.color. */
  tintable?: boolean;
  /** svg-icon resolved color (hex). */
  color?: string | null;
  /** font fields. */
  fontFamily?: string;
  fontWeight?: number;
  fontStyle?: 'normal' | 'italic';
  /** True when the source could not be obtained/converted (broken ref). */
  missing?: boolean;
  /** Free-form note (e.g. "woff2->ttf conversion failed, using fallback"). */
  note?: string;
}

export interface AssetManifest {
  schemaVersion: number;
  pageName: string;
  assets: ManifestAsset[];
  /** Color tokens: CSS var name (incl. leading --) -> hex. */
  colors: Record<string, string>;
  /** Font family -> weight -> manifest asset id. */
  fonts: Record<string, Record<string, string>>;
}
