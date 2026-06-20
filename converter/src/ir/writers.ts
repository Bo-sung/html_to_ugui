import { mkdir, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { OUT_DIRS } from '../util/paths.js';
import { IR_SCHEMA_VERSION } from './types.js';
import type { IrDocument, AssetManifest, ManifestAsset } from './types.js';

async function writeJson(absPath: string, value: unknown): Promise<void> {
  await mkdir(dirname(absPath), { recursive: true });
  await writeFile(absPath, JSON.stringify(value, null, 2), 'utf8');
}

/** Write {Page}.ir.json under Metadata/. */
export async function writeIR(outDir: string, doc: IrDocument): Promise<string> {
  const path = join(outDir, OUT_DIRS.metadata, `${doc.pageName}.ir.json`);
  await writeJson(path, doc);
  return path;
}

/** Assemble + write {Page}.assetManifest.json under Metadata/. */
export async function writeManifest(
  outDir: string,
  pageName: string,
  assets: ManifestAsset[],
  colors: Record<string, string>,
  fonts: Record<string, Record<string, string>>,
): Promise<{ path: string; manifest: AssetManifest }> {
  const manifest: AssetManifest = { schemaVersion: IR_SCHEMA_VERSION, pageName, assets, colors, fonts };
  const path = join(outDir, OUT_DIRS.metadata, `${pageName}.assetManifest.json`);
  await writeJson(path, manifest);
  return { path, manifest };
}

/** Write the debug JSON files (warnings / missing / unsupported). */
export async function writeDebugReports(
  outDir: string,
  reports: { warnings: unknown; missing: unknown; unsupported: unknown },
): Promise<void> {
  await writeJson(join(outDir, OUT_DIRS.debug, 'warnings.json'), reports.warnings);
  await writeJson(join(outDir, OUT_DIRS.debug, 'missing-assets.json'), reports.missing);
  await writeJson(join(outDir, OUT_DIRS.debug, 'unsupported-css.json'), reports.unsupported);
}
