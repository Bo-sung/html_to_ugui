import type { RawFontFace } from '../extract/types.js';

/**
 * Parses @font-face rules out of raw CSS text (spec "FontCollector"). Used for
 * cross-origin stylesheets (e.g. Google Fonts) that the in-page extractor cannot
 * read via the CSSOM. URLs are resolved against the stylesheet's own URL.
 */
export function parseFontFaces(css: string, baseUrl: string): RawFontFace[] {
  const faces: RawFontFace[] = [];
  const blockRe = /@font-face\s*\{([^}]*)\}/gi;
  let block: RegExpExecArray | null;
  while ((block = blockRe.exec(css)) !== null) {
    const body = block[1];
    const family = decl(body, 'font-family');
    if (!family) continue;
    const weight = decl(body, 'font-weight') || '400';
    const style = decl(body, 'font-style') || 'normal';
    const srcRaw = declRaw(body, 'src');
    if (!srcRaw) continue;

    const sources: { url: string; format: string | null }[] = [];
    const srcRe = /url\(\s*(['"]?)([^'")]+)\1\s*\)(?:\s*format\(\s*(['"]?)([^'")]+)\3\s*\))?/gi;
    let m: RegExpExecArray | null;
    while ((m = srcRe.exec(srcRaw)) !== null) {
      sources.push({ url: absolute(m[2], baseUrl), format: m[4] ? m[4].toLowerCase() : null });
    }
    if (sources.length) {
      faces.push({
        fontFamily: unquote(family),
        fontWeight: weight.trim(),
        fontStyle: style.trim(),
        sources,
        unicodeRange: decl(body, 'unicode-range'),
      });
    }
  }
  return faces;
}

/**
 * Merge newly-parsed faces into an existing list. Each subset block is kept (a
 * family+weight may have many unicode-range subsets — FontConverter picks the
 * ones the page actually uses and merges them). Only exact duplicate blocks
 * (same variant + range + first source url) are dropped.
 */
export function mergeFontFaces(existing: RawFontFace[], incoming: RawFontFace[]): RawFontFace[] {
  const key = (f: RawFontFace) =>
    `${f.fontFamily.toLowerCase()}|${f.fontWeight}|${f.fontStyle}|${f.unicodeRange ?? ''}|${f.sources[0]?.url ?? ''}`;
  const seen = new Set(existing.map(key));
  const out = [...existing];
  for (const f of incoming) {
    const k = key(f);
    if (!seen.has(k)) {
      seen.add(k);
      out.push(f);
    }
  }
  return out;
}

function decl(body: string, prop: string): string | null {
  const v = declRaw(body, prop);
  return v ? v.trim() : null;
}

function declRaw(body: string, prop: string): string | null {
  const re = new RegExp(`(?:^|;)\\s*${prop}\\s*:\\s*([^;]+)`, 'i');
  const m = re.exec(body);
  return m ? m[1] : null;
}

function unquote(s: string): string {
  return s.trim().replace(/^['"]|['"]$/g, '').split(',')[0].trim().replace(/^['"]|['"]$/g, '');
}

function absolute(url: string, base: string): string {
  try {
    return new URL(url, base).href;
  } catch {
    return url;
  }
}
