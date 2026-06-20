import type { RawSnapshot, RawNode, RawFontFace } from '../extract/types.js';
import { stemFromSource, slug } from '../util/paths.js';
import { primaryFontFamily, allFontFamilies, fontWeight as parseWeight, cssColorToHex } from '../util/css.js';
import { codepointsOf } from '../util/unicodeRange.js';

/** A resource discovered in the snapshot, pending fetch/convert (no IO yet). */
export type PendingImage = { kind: 'image'; id: string; source: string };
export type PendingSvg = { kind: 'svg'; id: string; source: string; markup: string; currentColorHex: string | null };
/** One @font-face subset source (a unicode-range chunk for Google Fonts). */
export type FontSubset = { url: string; format: string | null; unicodeRange: string | null };
export type PendingFont = {
  kind: 'font';
  id: string;
  family: string;
  weight: number;
  style: 'normal' | 'italic';
  /** All subset sources for this variant; FontConverter selects + merges. */
  subsets: FontSubset[];
};

export interface NodeAssetRefs {
  sprite?: string;
  backgroundImage?: string;
  font?: string;
}

export interface CollectResult {
  images: PendingImage[];
  svgs: PendingSvg[];
  fonts: PendingFont[];
  /** nodeId -> resolved asset ids. */
  nodeRefs: Map<number, NodeAssetRefs>;
  /** CSS variable name -> hex (color tokens only). */
  colorTokens: Record<string, string>;
  /** family -> weight(string) -> font asset id. */
  fontIndex: Record<string, Record<string, string>>;
  /** font family -> set of codepoints actually used on the page. */
  usedCodepointsByFamily: Map<string, Set<number>>;
}

/**
 * Implements the spec's ResourceCollector responsibilities: collect <img> srcs,
 * background-images, inline/external SVG, @font-face fonts, CSS color variables,
 * and wire each DOM node to the asset ids it references. Deterministic: ids are
 * derived from source + DOM-order counters.
 */
export class ResourceCollector {
  private readonly images = new Map<string, PendingImage>(); // source -> asset
  private readonly svgs: PendingSvg[] = [];
  private readonly fonts: PendingFont[] = [];
  private readonly nodeRefs = new Map<number, NodeAssetRefs>();
  private readonly fontsById = new Map<string, PendingFont>();
  private readonly usedCps = new Map<string, Set<number>>();
  private imgCounter = 0;
  private svgCounter = 0;

  collect(snapshot: RawSnapshot): CollectResult {
    const fontIndex = this.indexFonts(snapshot.fontFaces);
    this.walk(snapshot.root, fontIndex);
    return {
      images: Array.from(this.images.values()),
      svgs: this.svgs,
      fonts: this.fonts,
      nodeRefs: this.nodeRefs,
      colorTokens: this.collectColorTokens(snapshot.cssVariables),
      fontIndex,
      usedCodepointsByFamily: this.usedCps,
    };
  }

  // --- fonts ---------------------------------------------------------------

  private indexFonts(faces: RawFontFace[]): Record<string, Record<string, string>> {
    const index: Record<string, Record<string, string>> = {};
    for (const face of faces) {
      const family = face.fontFamily;
      const weight = parseWeight(face.fontWeight);
      const style = face.fontStyle.includes('italic') ? 'italic' : 'normal';
      const id = `font_${slug(family)}_${weight}${style === 'italic' ? '_italic' : ''}`;

      let pending = this.fontsById.get(id);
      if (!pending) {
        pending = { kind: 'font', id, family, weight, style, subsets: [] };
        this.fontsById.set(id, pending);
        this.fonts.push(pending);
      }
      // Pick the best single source from this block and tag it with its range.
      const best = pickBestSource(face.sources);
      if (best && !pending.subsets.some((s) => s.url === best.url)) {
        pending.subsets.push({ url: best.url, format: best.format, unicodeRange: face.unicodeRange ?? null });
      }
      (index[family] ??= {})[String(weight)] = id;
    }
    return index;
  }

  /** Find the font asset id for a family at the requested weight (nearest). */
  private resolveFont(
    family: string | null,
    weight: number,
    index: Record<string, Record<string, string>>,
  ): string | undefined {
    if (!family) return undefined;
    const byWeight = index[family];
    if (!byWeight) return undefined;
    if (byWeight[String(weight)]) return byWeight[String(weight)];
    const weights = Object.keys(byWeight).map(Number).sort((a, b) => Math.abs(a - weight) - Math.abs(b - weight));
    return weights.length ? byWeight[String(weights[0])] : undefined;
  }

  // --- tree walk -----------------------------------------------------------

  private walk(node: RawNode, fontIndex: Record<string, Record<string, string>>): void {
    if (!node.hidden) {
      const refs: NodeAssetRefs = {};

      if (node.tag === 'img' && node.src) {
        refs.sprite = this.registerImage(node.src);
      } else if (node.tag === 'svg' && node.svgMarkup) {
        refs.sprite = this.registerSvg(node);
      }

      if (node.backgroundImageUrl) {
        // background-image may itself be an svg url; treat as image (rasterized in converter).
        refs.backgroundImage = this.registerImage(node.backgroundImageUrl);
      }

      if (node.text) {
        const family = primaryFontFamily(node.style.fontFamily);
        const weight = parseWeight(node.style.fontWeight);
        const fontId = this.resolveFont(family, weight, fontIndex);
        if (fontId) refs.font = fontId;
        // Attribute codepoints to every family in the fallback chain: the browser
        // may render a node's Korean glyphs via a later family (e.g. Noto Sans KR)
        // even though the primary family (e.g. Chakra Petch) lacks them.
        for (const fam of allFontFamilies(node.style.fontFamily)) {
          let set = this.usedCps.get(fam);
          if (!set) this.usedCps.set(fam, (set = new Set<number>()));
          codepointsOf(node.text, set);
        }
      }

      if (refs.sprite || refs.backgroundImage || refs.font) {
        this.nodeRefs.set(node.nodeId, refs);
      }
    }
    for (const child of node.children) this.walk(child, fontIndex);
  }

  private registerImage(source: string): string {
    const existing = this.images.get(source);
    if (existing) return existing.id;
    const stem = stemFromSource(source, `img_${this.imgCounter}`);
    const id = `img_${stem}_${String(this.imgCounter).padStart(3, '0')}`;
    this.imgCounter++;
    const asset: PendingImage = { kind: 'image', id, source };
    this.images.set(source, asset);
    return id;
  }

  private registerSvg(node: RawNode): string {
    const source = `inline-svg:node-${node.nodeId}`;
    const id = `icon_${String(this.svgCounter).padStart(3, '0')}`;
    this.svgCounter++;
    // currentColor resolves to the element's computed text color.
    const currentColorHex = cssColorToHex(node.style.color);
    this.svgs.push({ kind: 'svg', id, source, markup: node.svgMarkup!, currentColorHex });
    return id;
  }

  // --- color tokens --------------------------------------------------------

  // (helper hoisted below)

  private collectColorTokens(cssVariables: Record<string, string>): Record<string, string> {
    const tokens: Record<string, string> = {};
    for (const [name, value] of Object.entries(cssVariables)) {
      const hex = cssColorToHex(value);
      if (hex) tokens[name] = hex;
    }
    return tokens;
  }
}

/** Prefer ttf/otf > woff2 > woff > other when choosing a subset's source. */
function pickBestSource(sources: { url: string; format: string | null }[]): { url: string; format: string | null } | null {
  const score = (s: { url: string; format: string | null }): number => {
    const f = (s.format || '').toLowerCase();
    const u = s.url.toLowerCase();
    if (f.includes('truetype') || u.endsWith('.ttf')) return 0;
    if (f.includes('opentype') || u.endsWith('.otf')) return 1;
    if (f.includes('woff2') || u.endsWith('.woff2')) return 2;
    if (f.includes('woff') || u.endsWith('.woff')) return 3;
    return 4;
  };
  const sorted = [...sources].sort((a, b) => score(a) - score(b));
  return sorted[0] ?? null;
}
