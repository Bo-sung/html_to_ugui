import sharp from 'sharp';
import { OUT_DIRS } from '../util/paths.js';
import type { ManifestAsset } from '../ir/types.js';
import type { PendingSvg } from './ResourceCollector.js';
import { writeAsset, type ConverterContext } from './ConverterContext.js';

/** Minimum rasterization size so small icons stay crisp. */
const MIN_RASTER = 48;
const RASTER_SCALE = 2;

/**
 * Rasterizes an inline SVG to PNG and classifies it as single-color (tintable)
 * vs. multi-color (spec section 9) from the *rendered pixels* — robust against
 * SVGs whose paint comes from CSS classes / currentColor (the extractor inlines
 * computed styles, so the render is faithful). Tintable icons are written as a
 * white silhouette so Unity's Image.color (a multiply) can recolor them.
 */
export class SvgConverter {
  constructor(private readonly ctx: ConverterContext) {}

  async convert(asset: PendingSvg): Promise<ManifestAsset> {
    const { width, height } = intrinsicSize(asset.markup);
    const rasterW = Math.max(MIN_RASTER, Math.round(width * RASTER_SCALE));
    const rasterH = Math.max(MIN_RASTER, Math.round(height * RASTER_SCALE));
    const output = `${OUT_DIRS.sprites}/${asset.id}.png`;

    const base: ManifestAsset = {
      id: asset.id,
      type: 'svg-icon',
      source: asset.source,
      output,
      unityType: 'Sprite',
    };

    try {
      const { data, info } = await sharp(Buffer.from(asset.markup), { density: 96 * RASTER_SCALE })
        .resize(rasterW, rasterH, { fit: 'contain', background: { r: 0, g: 0, b: 0, alpha: 0 } })
        .ensureAlpha()
        .raw()
        .toBuffer({ resolveWithObject: true });

      const cls = classifyPixels(data, info.channels);
      const tintable = cls.mono;

      if (tintable) {
        // Keep the alpha mask, force RGB white so Image.color can tint it.
        for (let i = 0; i < data.length; i += info.channels) {
          data[i] = 255;
          data[i + 1] = 255;
          data[i + 2] = 255;
        }
      }

      const png = await sharp(data, { raw: { width: info.width, height: info.height, channels: info.channels } })
        .png()
        .toBuffer();
      await writeAsset(this.ctx, output, png);

      return {
        ...base,
        width: rasterW,
        height: rasterH,
        tintable,
        color: tintable ? (cls.hex ?? asset.currentColorHex) : null,
      };
    } catch (err) {
      this.ctx.warnings.warn('unsupported-svg', `SVG rasterize failed: ${(err as Error).message}`, asset.source);
      return { ...base, tintable: false, color: null, missing: true };
    }
  }
}

/**
 * Decide mono vs multi-color from rendered pixels. A single-color icon has all
 * its opaque pixels sharing one RGB (alpha may vary); anti-aliasing keeps the
 * same RGB at lower alpha, so quantized RGB buckets cluster to one.
 */
function classifyPixels(data: Buffer, channels: number): { mono: boolean; hex: string | null } {
  const buckets = new Map<number, { count: number; r: number; g: number; b: number }>();
  let opaque = 0;
  for (let i = 0; i + channels - 1 < data.length; i += channels) {
    const a = data[i + 3];
    if (a < 40) continue;
    opaque++;
    const r = data[i], g = data[i + 1], b = data[i + 2];
    const key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
    const e = buckets.get(key);
    if (e) {
      e.count++; e.r += r; e.g += g; e.b += b;
    } else {
      buckets.set(key, { count: 1, r, g, b });
    }
  }
  if (opaque === 0) return { mono: false, hex: null };

  const threshold = Math.max(4, opaque * 0.02);
  const significant = [...buckets.values()]
    .filter((e) => e.count >= threshold)
    .map((e) => ({ count: e.count, r: e.r / e.count, g: e.g / e.count, b: e.b / e.count }))
    .sort((a, b) => b.count - a.count);
  const top = significant[0] ?? (() => {
    const e = [...buckets.values()].sort((a, b) => b.count - a.count)[0];
    return { count: e.count, r: e.r / e.count, g: e.g / e.count, b: e.b / e.count };
  })();
  const hex = rgbToHex(Math.round(top.r), Math.round(top.g), Math.round(top.b));

  // Mono if every significant color is close to the dominant one — adjacent
  // quantization buckets of the same hue (e.g. blue 207 vs 209) shouldn't count
  // as separate colors. ~48 in RGB distance separates shades from real colors.
  const MONO_DIST = 48;
  const mono = significant.every((e) => Math.hypot(e.r - top.r, e.g - top.g, e.b - top.b) < MONO_DIST);
  return { mono, hex };
}

function rgbToHex(r: number, g: number, b: number): string {
  const h = (n: number) => Math.max(0, Math.min(255, n)).toString(16).padStart(2, '0');
  return `#${h(r)}${h(g)}${h(b)}`;
}

/** Parse width/height (or viewBox) from svg markup; defaults to 24x24. */
function intrinsicSize(markup: string): { width: number; height: number } {
  const w = /\bwidth\s*=\s*["']?([\d.]+)/i.exec(markup);
  const h = /\bheight\s*=\s*["']?([\d.]+)/i.exec(markup);
  if (w && h) return { width: parseFloat(w[1]), height: parseFloat(h[1]) };
  const vb = /viewBox\s*=\s*["']\s*[\d.-]+\s+[\d.-]+\s+([\d.]+)\s+([\d.]+)/i.exec(markup);
  if (vb) return { width: parseFloat(vb[1]), height: parseFloat(vb[2]) };
  return { width: 24, height: 24 };
}

/** Distinct explicit colors used in fill/stroke (excluding none/currentColor). */
function distinctColors(markup: string): Set<string> {
  const colors = new Set<string>();
  const re = /(?:fill|stroke)\s*[:=]\s*["']?\s*([^"';\s>)]+)/gi;
  let m: RegExpExecArray | null;
  while ((m = re.exec(markup)) !== null) {
    const v = m[1].toLowerCase();
    if (v === 'none' || v === 'currentcolor' || v === 'transparent' || v === 'inherit') continue;
    if (v.startsWith('url(') || v.startsWith('rgb(0,0,0') || v === '#000' || v === '#000000' || v === 'black') continue;
    colors.add(v);
  }
  return colors;
}

/**
 * Markup-level tintability guess (used by the IR builder for an informational
 * flag; the manifest's authoritative value comes from {@link classifyPixels}).
 */
export function isTintable(markup: string): boolean {
  if (/<(lineargradient|radialgradient|filter|mask|image|pattern)\b/i.test(markup)) return false;
  return distinctColors(markup).size <= 1;
}
