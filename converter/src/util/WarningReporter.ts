/**
 * Collects warnings / missing-asset / unsupported-css entries during a run and
 * serializes them to the debug JSON files described in spec sections 22–23.
 * The pipeline keeps going on warnings; only fatal errors throw.
 */
export type WarningCategory =
  | 'font'
  | 'asset'
  | 'cors'
  | 'unsupported-css'
  | 'unsupported-svg'
  | 'canvas'
  | 'video'
  | 'animation'
  | 'layout'
  | 'general';

export interface WarningEntry {
  category: WarningCategory;
  message: string;
  /** Optional node id / asset id / css property for context. */
  ref?: string;
}

export class WarningReporter {
  private readonly warnings: WarningEntry[] = [];
  private readonly missingAssets: { id: string; source: string; reason: string }[] = [];
  private readonly unsupportedCss = new Map<string, number>();

  warn(category: WarningCategory, message: string, ref?: string): void {
    this.warnings.push({ category, message, ref });
  }

  missingAsset(id: string, source: string, reason: string): void {
    this.missingAssets.push({ id, source, reason });
    this.warn('asset', `Missing asset ${id}: ${reason}`, source);
  }

  unsupported(property: string, ref?: string): void {
    this.unsupportedCss.set(property, (this.unsupportedCss.get(property) ?? 0) + 1);
    if (ref) this.warn('unsupported-css', `Unsupported CSS: ${property}`, ref);
  }

  get count(): number {
    return this.warnings.length;
  }

  toFiles(): { warnings: unknown; missing: unknown; unsupported: unknown } {
    return {
      warnings: { count: this.warnings.length, entries: this.warnings },
      missing: { count: this.missingAssets.length, entries: this.missingAssets },
      unsupported: {
        properties: Array.from(this.unsupportedCss.entries()).map(([property, count]) => ({
          property,
          count,
        })),
      },
    };
  }

  printSummary(log: (msg: string) => void): void {
    if (this.warnings.length === 0) {
      log('No warnings.');
      return;
    }
    const byCat = new Map<string, number>();
    for (const w of this.warnings) byCat.set(w.category, (byCat.get(w.category) ?? 0) + 1);
    log(`${this.warnings.length} warning(s):`);
    for (const [cat, n] of byCat) log(`  - ${cat}: ${n}`);
  }
}
