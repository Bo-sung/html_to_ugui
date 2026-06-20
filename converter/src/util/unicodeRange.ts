/**
 * Parser for CSS `unicode-range` values, used to pick the @font-face subsets a
 * page actually needs (so CJK fonts get the right glyphs instead of just the
 * first Latin subset Google Fonts happens to list).
 */
export interface CodeRange {
  lo: number;
  hi: number;
}

/** Parse "U+0000-00FF, U+0131, U+4??" into ranges. Empty/absent => [] (covers all). */
export function parseUnicodeRange(value: string | null | undefined): CodeRange[] {
  if (!value) return [];
  const ranges: CodeRange[] = [];
  for (const partRaw of value.split(',')) {
    const part = partRaw.trim().replace(/^u\+/i, '');
    if (!part) continue;
    if (part.includes('-')) {
      const [a, b] = part.split('-');
      const lo = parseInt(a, 16);
      const hi = parseInt(b, 16);
      if (Number.isFinite(lo) && Number.isFinite(hi)) ranges.push({ lo, hi });
    } else if (part.includes('?')) {
      const lo = parseInt(part.replace(/\?/g, '0'), 16);
      const hi = parseInt(part.replace(/\?/g, 'F'), 16);
      if (Number.isFinite(lo) && Number.isFinite(hi)) ranges.push({ lo, hi });
    } else {
      const cp = parseInt(part, 16);
      if (Number.isFinite(cp)) ranges.push({ lo: cp, hi: cp });
    }
  }
  return ranges;
}

/** True if any codepoint in `used` falls inside `ranges`. Empty ranges => true. */
export function rangeCoversAny(ranges: CodeRange[], used: Set<number>): boolean {
  if (ranges.length === 0) return true; // no range declared => covers everything
  for (const cp of used) {
    for (const r of ranges) {
      if (cp >= r.lo && cp <= r.hi) return true;
    }
  }
  return false;
}

/** Collect the distinct codepoints used in a string. */
export function codepointsOf(text: string, into: Set<number>): void {
  for (const ch of text) {
    const cp = ch.codePointAt(0);
    if (cp !== undefined) into.add(cp);
  }
}
