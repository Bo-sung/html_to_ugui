import { mkdir, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import type { WarningReporter } from '../util/WarningReporter.js';

/** Shared services handed to each converter. */
export interface ConverterContext {
  /** Absolute path of the generated page output folder. */
  outDir: string;
  /** Fetch resource bytes (shares the page's origin/cookies). */
  fetch: (url: string) => Promise<Buffer | null>;
  warnings: WarningReporter;
  log: (msg: string) => void;
}

/** Write a buffer to `outDir/relPath` (POSIX relPath), creating dirs. */
export async function writeAsset(ctx: ConverterContext, relPath: string, data: Buffer): Promise<void> {
  const abs = join(ctx.outDir, relPath);
  await mkdir(dirname(abs), { recursive: true });
  await writeFile(abs, data);
}
