/**
 * Small CSS value parsers used by the IR builder. We only need the subset of
 * CSS that survives a `getComputedStyle` read — which is already normalized by
 * the browser (lengths in px, colors as rgb()/rgba()), so these stay simple.
 */
import type { IrColor } from '../ir/types.js';

/** Parse a computed length like "16px" / "0px" / "" -> number (px). */
export function px(value: string | undefined | null, fallback = 0): number {
  if (!value) return fallback;
  const m = /^(-?[\d.]+)px$/.exec(value.trim());
  if (m) return parseFloat(m[1]);
  const n = parseFloat(value);
  return Number.isFinite(n) ? n : fallback;
}

/** Parse computed line-height: "normal" -> null, "24px" -> 24, "1.5" -> ratio*fontSize. */
export function lineHeight(value: string | undefined | null, fontSize: number): number | null {
  if (!value || value === 'normal') return null;
  const m = /^(-?[\d.]+)px$/.exec(value.trim());
  if (m) return parseFloat(m[1]);
  const n = parseFloat(value);
  if (Number.isFinite(n)) return n * fontSize;
  return null;
}

/**
 * Parse a computed color string. Handles rgb()/rgba(), #hex, and named
 * "transparent". Computed styles almost always come back as rgb()/rgba().
 * Returns null for "none"/"transparent"/unparseable (caller decides default).
 */
export function color(value: string | undefined | null): IrColor | null {
  if (!value) return null;
  const v = value.trim().toLowerCase();
  if (v === 'transparent' || v === 'none' || v === 'currentcolor') return null;

  const rgb = /^rgba?\(\s*([\d.]+)\s*[, ]\s*([\d.]+)\s*[, ]\s*([\d.]+)\s*(?:[,/]\s*([\d.%]+)\s*)?\)$/.exec(v);
  if (rgb) {
    const a = rgb[4] === undefined ? 1 : rgb[4].endsWith('%') ? parseFloat(rgb[4]) / 100 : parseFloat(rgb[4]);
    return { r: +(+rgb[1] / 255).toFixed(4), g: +(+rgb[2] / 255).toFixed(4), b: +(+rgb[3] / 255).toFixed(4), a };
  }

  const hex = parseHex(v);
  if (hex) return hex;
  return null;
}

export function parseHex(v: string): IrColor | null {
  const m = /^#([0-9a-f]{3,8})$/i.exec(v.trim());
  if (!m) return null;
  let h = m[1];
  if (h.length === 3 || h.length === 4) h = h.split('').map((c) => c + c).join('');
  if (h.length !== 6 && h.length !== 8) return null;
  const r = parseInt(h.slice(0, 2), 16) / 255;
  const g = parseInt(h.slice(2, 4), 16) / 255;
  const b = parseInt(h.slice(4, 6), 16) / 255;
  const a = h.length === 8 ? parseInt(h.slice(6, 8), 16) / 255 : 1;
  return { r: +r.toFixed(4), g: +g.toFixed(4), b: +b.toFixed(4), a };
}

/** IrColor -> "#rrggbb" or "#rrggbbaa". */
export function colorToHex(c: IrColor): string {
  const h = (n: number) => Math.round(Math.max(0, Math.min(1, n)) * 255).toString(16).padStart(2, '0');
  const base = `#${h(c.r)}${h(c.g)}${h(c.b)}`;
  return c.a >= 1 ? base : base + h(c.a);
}

/** Normalize any CSS color string straight to hex (for color tokens). null if unparseable. */
export function cssColorToHex(value: string | undefined | null): string | null {
  const c = color(value);
  return c ? colorToHex(c) : null;
}

/** Map CSS font-weight (named or numeric) to a numeric weight. */
export function fontWeight(value: string | undefined | null): number {
  if (!value) return 400;
  const v = value.trim().toLowerCase();
  if (v === 'normal') return 400;
  if (v === 'bold') return 700;
  if (v === 'lighter') return 300;
  if (v === 'bolder') return 700;
  const n = parseInt(v, 10);
  return Number.isFinite(n) ? n : 400;
}

/** Primary family from a font-family list, unquoted. */
export function primaryFontFamily(value: string | undefined | null): string | null {
  if (!value) return null;
  const first = value.split(',')[0]?.trim();
  if (!first) return null;
  return first.replace(/^['"]|['"]$/g, '');
}

/** All families in a font-family list (the CSS fallback chain), unquoted. */
export function allFontFamilies(value: string | undefined | null): string[] {
  if (!value) return [];
  return value
    .split(',')
    .map((f) => f.trim().replace(/^['"]|['"]$/g, ''))
    .filter((f) => f.length > 0);
}

const WEIGHT_NAMES: Record<number, string> = {
  100: 'Thin',
  200: 'ExtraLight',
  300: 'Light',
  400: 'Regular',
  500: 'Medium',
  600: 'SemiBold',
  700: 'Bold',
  800: 'ExtraBold',
  900: 'Black',
};

export function weightName(weight: number): string {
  // Snap to nearest defined 100-step.
  const snapped = Math.max(100, Math.min(900, Math.round(weight / 100) * 100));
  return WEIGHT_NAMES[snapped] ?? 'Regular';
}

export function textAlign(value: string | undefined | null): 'left' | 'center' | 'right' | 'justify' {
  switch ((value || '').trim().toLowerCase()) {
    case 'center':
      return 'center';
    case 'right':
    case 'end':
      return 'right';
    case 'justify':
      return 'justify';
    default:
      return 'left';
  }
}
