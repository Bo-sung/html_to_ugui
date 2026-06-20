import { spawnSync } from 'node:child_process';
import { mkdtempSync, writeFileSync, readFileSync, rmSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { OUT_DIRS, slug } from '../util/paths.js';
import { weightName } from '../util/css.js';
import { parseUnicodeRange, rangeCoversAny } from '../util/unicodeRange.js';
import type { ManifestAsset } from '../ir/types.js';
import type { PendingFont, FontSubset } from './ResourceCollector.js';
import { writeAsset, type ConverterContext } from './ConverterContext.js';

type FontKind = 'ttf' | 'otf' | 'woff' | 'woff2' | 'unknown';

/** Safety cap so a CJK family never triggers hundreds of downloads/merges. */
const MAX_SUBSETS = 80;

/**
 * Resolves an @font-face variant to a single Unity-loadable ttf. Google Fonts
 * split families (esp. CJK) into many unicode-range subsets; this selects only
 * the subsets whose ranges cover codepoints actually used on the page, then
 * decompresses (woff/woff2 -> ttf via Python fontTools) and merges them into one
 * font (spec section 10). Falls back gracefully when tooling is unavailable.
 */
export class FontConverter {
  private pythonChecked = false;
  private pythonCmd: string | null = null;

  constructor(private readonly ctx: ConverterContext) {}

  async convert(asset: PendingFont, usedCps: Set<number>, globalCps?: Set<number>): Promise<ManifestAsset> {
    // A CJK-capable font (its @font-face subsets cover the Hangul block) is the
    // page's designated fallback for Korean, so give it every CJK codepoint used
    // anywhere — even in elements whose primary family lacks Korean.
    if (globalCps && this.isCjkCapable(asset)) {
      usedCps = new Set(usedCps);
      for (const cp of globalCps) if (isCjkCodepoint(cp)) usedCps.add(cp);
    }
    const fileBase = `${slug(asset.family, 'Font')}-${weightName(asset.weight)}${asset.style === 'italic' ? 'Italic' : ''}`;
    const base: ManifestAsset = {
      id: asset.id,
      type: 'font',
      source: asset.subsets[0]?.url ?? '(none)',
      output: `${OUT_DIRS.fonts}/${fileBase}.ttf`,
      unityType: 'TMP_FontAsset',
      fontFamily: asset.family,
      fontWeight: asset.weight,
      fontStyle: asset.style,
    };

    // Preferred path for Google Fonts: re-request the CSS scoped to the exact
    // characters used, yielding ONE woff2 with full coverage (no subset merge).
    if (this.isGoogleFont(asset) && usedCps.size > 0) {
      const ttf = await this.googleTextTtf(asset, usedCps);
      if (ttf) {
        const output = `${OUT_DIRS.fonts}/${fileBase}.ttf`;
        await writeAsset(this.ctx, output, ttf);
        this.ctx.log(`  font: ${asset.family} ${asset.weight} (google &text -> ttf, ${usedCps.size} glyphs)`);
        return { ...base, output, note: 'google text-subset' };
      }
      // else fall through to the generic subset-merge path
    }

    const selected = this.selectSubsets(asset.subsets, usedCps);
    if (selected.length === 0) {
      this.ctx.warnings.warn('font', `No usable source for ${asset.family} ${asset.weight}`, asset.id);
      return { ...base, missing: true, note: 'no source url; use fallback font' };
    }

    // Download + decompress each selected subset to a temp ttf.
    const dir = mkdtempSync(join(tmpdir(), 'h2u-font-'));
    try {
      const ttfPaths: string[] = [];
      for (let i = 0; i < selected.length; i++) {
        const bytes = await this.ctx.fetch(selected[i].url);
        if (!bytes || bytes.length === 0) continue;
        const kind = sniffFont(bytes);
        const ttf = kind === 'ttf' || kind === 'otf' ? bytes : this.decompressToTtf(bytes, kind);
        if (!ttf) continue;
        const p = join(dir, `sub${i}.ttf`);
        writeFileSync(p, ttf);
        ttfPaths.push(p);
      }

      if (ttfPaths.length === 0) {
        this.ctx.warnings.warn(
          'font',
          `Could not obtain/convert font ${asset.family} ${asset.weight}; install Python 'fonttools'+'brotli'. Using fallback.`,
          asset.id,
        );
        return { ...base, missing: true, note: 'conversion unavailable; use fallback font' };
      }

      let finalTtf: Buffer | null;
      if (ttfPaths.length === 1) {
        finalTtf = readFileSync(ttfPaths[0]);
      } else {
        finalTtf = this.mergeTtfs(ttfPaths, dir);
        if (!finalTtf) {
          // Merge failed — use the largest subset as a best effort.
          finalTtf = ttfPaths
            .map((p) => readFileSync(p))
            .sort((a, b) => b.length - a.length)[0];
          this.ctx.warnings.warn('font', `Font subset merge failed for ${asset.family} ${asset.weight}; used largest subset.`, asset.id);
        }
      }

      const output = `${OUT_DIRS.fonts}/${fileBase}.ttf`;
      await writeAsset(this.ctx, output, finalTtf);
      const note = ttfPaths.length > 1 ? `merged ${ttfPaths.length} subsets` : undefined;
      this.ctx.log(`  font: ${asset.family} ${asset.weight} (${ttfPaths.length} subset${ttfPaths.length > 1 ? 's' : ''} -> ttf)`);
      return { ...base, source: selected[0].url, output, note };
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  }

  private isGoogleFont(asset: PendingFont): boolean {
    return asset.subsets.some((s) => /fonts\.gstatic\.com|fonts\.googleapis\.com/i.test(s.url));
  }

  /** True if any @font-face subset range covers the Hangul-syllables block. */
  private isCjkCapable(asset: PendingFont): boolean {
    return asset.subsets.some((s) => {
      for (const r of parseUnicodeRange(s.unicodeRange)) {
        if (r.lo <= 0xd7a3 && r.hi >= 0xac00) return true;
      }
      return false;
    });
  }

  /**
   * Ask Google Fonts for a single woff2 containing exactly the page's glyphs via
   * the `&text=` parameter, then decompress to ttf. Returns null on any failure
   * so the caller can fall back to subset merging.
   */
  private async googleTextTtf(asset: PendingFont, usedCps: Set<number>): Promise<Buffer | null> {
    const family = asset.family.replace(/\s+/g, '+');
    const text = String.fromCodePoint(...Array.from(usedCps).sort((a, b) => a - b));
    const axis = asset.style === 'italic' ? `ital,wght@1,${asset.weight}` : `wght@${asset.weight}`;
    const cssUrl = `https://fonts.googleapis.com/css2?family=${family}:${axis}&text=${encodeURIComponent(text)}`;

    const cssBytes = await this.ctx.fetch(cssUrl);
    if (!cssBytes) return null;
    const m = /url\(\s*(['"]?)([^'")]+)\1\s*\)/i.exec(cssBytes.toString('utf8'));
    if (!m) return null;

    const fontBytes = await this.ctx.fetch(m[2]);
    if (!fontBytes || fontBytes.length === 0) return null;
    const kind = sniffFont(fontBytes);
    return kind === 'ttf' || kind === 'otf' ? fontBytes : this.decompressToTtf(fontBytes, kind);
  }

  /** Choose subsets whose unicode-range intersects the used codepoints. */
  private selectSubsets(subsets: FontSubset[], usedCps: Set<number>): FontSubset[] {
    if (subsets.length <= 1) return subsets;
    let hits = subsets.filter((s) => rangeCoversAny(parseUnicodeRange(s.unicodeRange), usedCps));
    if (hits.length === 0) hits = [subsets[0]]; // nothing matched — keep one
    return hits.slice(0, MAX_SUBSETS);
  }

  private resolvePython(): string | null {
    if (this.pythonChecked) return this.pythonCmd;
    this.pythonChecked = true;
    for (const cmd of ['python', 'python3', 'py']) {
      const r = spawnSync(cmd, ['-c', 'import fontTools'], { encoding: 'utf8' });
      if (r.status === 0) {
        this.pythonCmd = cmd;
        return cmd;
      }
    }
    return null;
  }

  private decompressToTtf(bytes: Buffer, kind: FontKind): Buffer | null {
    const python = this.resolvePython();
    if (!python) return null;
    const dir = mkdtempSync(join(tmpdir(), 'h2u-dec-'));
    const inPath = join(dir, `in.${kind}`);
    const outPath = join(dir, 'out.ttf');
    try {
      writeFileSync(inPath, bytes);
      // Drop variation data: these "static" webfont subsets carry ItemVariation
      // stores (HVAR/MVAR/GDEF VarStore/...) that crash fontTools.merge
      // (VarStore.mergeMap) and are useless for static Unity fonts.
      const script = [
        'import sys',
        'from fontTools.ttLib import TTFont',
        'f = TTFont(sys.argv[1])',
        'f.flavor = None',
        "for t in ('fvar','gvar','avar','cvar','HVAR','VVAR','MVAR','STAT','BASE'):",
        '    if t in f: del f[t]',
        "if 'GDEF' in f:",
        '    gdef = f["GDEF"].table',
        "    if getattr(gdef, 'VarStore', None) is not None: gdef.VarStore = None",
        'f.save(sys.argv[2])',
      ].join('\n');
      const r = spawnSync(python, ['-c', script, inPath, outPath], { encoding: 'utf8' });
      return r.status === 0 && existsSync(outPath) ? readFileSync(outPath) : null;
    } catch {
      return null;
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  }

  private mergeTtfs(ttfPaths: string[], dir: string): Buffer | null {
    const python = this.resolvePython();
    if (!python) return null;
    const outPath = join(dir, 'merged.ttf');
    try {
      const r = spawnSync(python, ['-m', 'fontTools.merge', `--output-file=${outPath}`, ...ttfPaths], {
        encoding: 'utf8',
        maxBuffer: 64 * 1024 * 1024,
      });
      if (r.status === 0 && existsSync(outPath)) return readFileSync(outPath);
      const detail = (r.stderr || r.error?.message || '').trim().split('\n').slice(-2).join(' ');
      if (detail) this.ctx.log(`  font: merge error: ${detail}`);
      return null;
    } catch (err) {
      this.ctx.log(`  font: merge threw: ${(err as Error).message}`);
      return null;
    }
  }
}

/** Codepoint in a CJK block we care about (Hangul, Jamo, CJK, Kana). */
function isCjkCodepoint(cp: number): boolean {
  return (
    (cp >= 0xac00 && cp <= 0xd7a3) || // Hangul syllables
    (cp >= 0x1100 && cp <= 0x11ff) || // Hangul Jamo
    (cp >= 0x3130 && cp <= 0x318f) || // Hangul compatibility Jamo
    (cp >= 0x3040 && cp <= 0x30ff) || // Hiragana + Katakana
    (cp >= 0x4e00 && cp <= 0x9fff) // CJK unified ideographs
  );
}

function sniffFont(b: Buffer): FontKind {
  if (b.length < 4) return 'unknown';
  const tag = b.toString('ascii', 0, 4);
  if (tag === 'wOFF') return 'woff';
  if (tag === 'wOF2') return 'woff2';
  if (tag === 'OTTO') return 'otf';
  if (tag === 'true' || tag === 'ttcf') return 'ttf';
  if (b[0] === 0x00 && b[1] === 0x01 && b[2] === 0x00 && b[3] === 0x00) return 'ttf';
  return 'unknown';
}
