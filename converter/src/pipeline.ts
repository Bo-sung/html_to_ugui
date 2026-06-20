import { rm, mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { BrowserRenderer } from './browser/BrowserRenderer.js';
import { ResourceCollector } from './resources/ResourceCollector.js';
import { parseFontFaces, mergeFontFaces } from './resources/FontCollector.js';
import { ImageConverter } from './resources/ImageConverter.js';
import { SvgConverter } from './resources/SvgConverter.js';
import { FontConverter } from './resources/FontConverter.js';
import { writeEventStubs } from './resources/EventStubGenerator.js';
import { IRBuilder } from './ir/IRBuilder.js';
import { writeIR, writeManifest, writeDebugReports } from './ir/writers.js';
import { WarningReporter } from './util/WarningReporter.js';
import { OUT_DIRS } from './util/paths.js';
import type { ConverterContext } from './resources/ConverterContext.js';
import type { ManifestAsset } from './ir/types.js';
import type { WaitUntil } from './browser/BrowserRenderer.js';

export interface ConvertOptions {
  input: string;
  output: string;
  pageName: string;
  viewport: { width: number; height: number };
  dpr?: number;
  waitUntil?: WaitUntil;
  settleMs?: number;
  baseUrl?: string;
  includeAssets?: boolean;
  rasterizeSvg?: boolean;
  convertFonts?: boolean;
  clean?: boolean;
  debug?: boolean;
  screenshot?: boolean;
  fallbackFont?: string;
}

export interface ConvertResult {
  irPath: string;
  manifestPath: string;
  assetCount: number;
  warningCount: number;
}

/** End-to-end: render -> extract -> collect -> convert -> emit IR + manifest. */
export async function convert(opts: ConvertOptions, log: (msg: string) => void = console.log): Promise<ConvertResult> {
  const warnings = new WarningReporter();
  const outDir = opts.output;

  if (opts.clean) {
    log(`Cleaning ${outDir}`);
    await rm(outDir, { recursive: true, force: true });
  }
  await mkdir(outDir, { recursive: true });

  const renderer = new BrowserRenderer();
  try {
    log(`Rendering ${opts.input} @ ${opts.viewport.width}x${opts.viewport.height} (wait: ${opts.waitUntil ?? 'networkidle'})`);
    await renderer.open({
      input: opts.input,
      viewport: opts.viewport,
      dpr: opts.dpr,
      waitUntil: opts.waitUntil,
      settleMs: opts.settleMs,
      baseUrl: opts.baseUrl,
    });

    if (opts.screenshot || opts.debug) {
      const shot = join(outDir, OUT_DIRS.debug, 'source.png');
      await mkdir(join(outDir, OUT_DIRS.debug), { recursive: true });
      await renderer.screenshot(shot);
      log(`  debug: saved source screenshot`);
    }

    log('Extracting DOM snapshot...');
    const snapshot = await renderer.snapshot();

    // Recover @font-face from cross-origin stylesheets (e.g. Google Fonts) that
    // the in-page CSSOM read could not access.
    if (snapshot.externalStylesheets.length > 0 && opts.convertFonts !== false) {
      for (const href of snapshot.externalStylesheets) {
        const bytes = await renderer.fetch(href);
        if (!bytes) {
          warnings.warn('cors', `Could not fetch external stylesheet: ${href}`);
          continue;
        }
        const faces = parseFontFaces(bytes.toString('utf8'), href);
        if (faces.length) snapshot.fontFaces = mergeFontFaces(snapshot.fontFaces, faces);
      }
    }
    log(`  nodes captured; ${snapshot.fontFaces.length} @font-face, ${Object.keys(snapshot.cssVariables).length} CSS vars`);

    const collector = new ResourceCollector();
    const collected = collector.collect(snapshot);
    log(`  resources: ${collected.images.length} image(s), ${collected.svgs.length} svg(s), ${collected.fonts.length} font(s)`);

    const ctx: ConverterContext = {
      outDir,
      fetch: (url) => renderer.fetch(url),
      warnings,
      log,
    };

    const assets: ManifestAsset[] = [];
    if (opts.includeAssets !== false) {
      const imageConv = new ImageConverter(ctx);
      for (const img of collected.images) assets.push(await imageConv.convert(img));

      if (opts.rasterizeSvg !== false) {
        const svgConv = new SvgConverter(ctx);
        for (const svg of collected.svgs) assets.push(await svgConv.convert(svg));
      }

      if (opts.convertFonts !== false) {
        const fontConv = new FontConverter(ctx);
        const globalCps = new Set<number>();
        for (const set of collected.usedCodepointsByFamily.values()) for (const cp of set) globalCps.add(cp);
        for (const font of collected.fonts) {
          const usedCps = collected.usedCodepointsByFamily.get(font.family) ?? new Set<number>();
          assets.push(await fontConv.convert(font, usedCps, globalCps));
        }
      }
    }

    log('Building IR...');
    const builder = new IRBuilder(collected, warnings);
    const doc = builder.build(snapshot, opts.pageName);

    const irPath = await writeIR(outDir, doc);
    const { path: manifestPath } = await writeManifest(
      outDir,
      opts.pageName,
      assets,
      collected.colorTokens,
      collected.fontIndex,
    );

    const stubPath = await writeEventStubs(outDir, doc);
    if (stubPath) log(`  generated event stubs`);

    await writeDebugReports(outDir, warnings.toFiles());

    warnings.printSummary((m) => log(m));
    log(`\nDone:`);
    log(`  IR:       ${irPath}`);
    log(`  Manifest: ${manifestPath}`);
    log(`  Assets:   ${assets.length} (${assets.filter((a) => a.missing).length} missing)`);

    return { irPath, manifestPath, assetCount: assets.length, warningCount: warnings.count };
  } finally {
    await renderer.close();
  }
}
