import { basename } from 'node:path';

/** kebab/clean a string into a safe file stem. */
export function slug(input: string, fallback = 'asset'): string {
  const s = input
    .normalize('NFKD')
    .replace(/[^\w.-]+/g, '_')
    .replace(/_{2,}/g, '_')
    .replace(/^_+|_+$/g, '')
    .toLowerCase();
  return s.length ? s : fallback;
}

/** Derive a reasonable file stem from a URL or data-uri source. */
export function stemFromSource(source: string, fallback: string): string {
  if (source.startsWith('data:') || source.startsWith('inline-svg:')) return fallback;
  try {
    const u = new URL(source);
    const b = basename(u.pathname);
    const dot = b.lastIndexOf('.');
    const name = dot > 0 ? b.slice(0, dot) : b;
    return slug(name, fallback);
  } catch {
    return fallback;
  }
}

/** Output folder layout under the generated page directory (spec section 1). */
export const OUT_DIRS = {
  prefabs: 'Prefabs',
  textures: 'Textures',
  sprites: 'Sprites',
  fonts: 'Fonts',
  materials: 'Materials',
  styles: 'Styles',
  scripts: 'Scripts',
  metadata: 'Metadata',
  debug: 'Debug',
} as const;
