import sharp from 'sharp';
import { OUT_DIRS, stemFromSource } from '../util/paths.js';
import type { ManifestAsset } from '../ir/types.js';
import type { PendingImage } from './ResourceCollector.js';
import { writeAsset, type ConverterContext } from './ConverterContext.js';
import { dataUriToBuffer } from '../browser/BrowserRenderer.js';

/** Formats Unity's TextureImporter handles natively — kept as-is. */
const UNITY_NATIVE = new Set(['png', 'jpg', 'jpeg']);

/**
 * Fetches a raster/vector image source and produces a Unity-importable file
 * under Textures/. WebP/AVIF/GIF/SVG (and anything Unity can't import cleanly)
 * are transcoded to PNG (spec section 8).
 */
export class ImageConverter {
  constructor(private readonly ctx: ConverterContext) {}

  async convert(asset: PendingImage): Promise<ManifestAsset> {
    const base: ManifestAsset = {
      id: asset.id,
      type: 'image',
      source: asset.source,
      output: '',
      unityType: 'Sprite',
    };

    const bytes = asset.source.startsWith('data:')
      ? dataUriToBuffer(asset.source)
      : await this.ctx.fetch(asset.source);

    if (!bytes || bytes.length === 0) {
      this.ctx.warnings.missingAsset(asset.id, asset.source, 'download failed or empty');
      return { ...base, output: `${OUT_DIRS.textures}/${stemFromSource(asset.source, asset.id)}.png`, missing: true };
    }

    try {
      const img = sharp(bytes, { animated: false });
      const meta = await img.metadata();
      const format = (meta.format ?? '').toLowerCase();
      const stem = stemFromSource(asset.source, asset.id);

      if (UNITY_NATIVE.has(format)) {
        const ext = format === 'jpeg' ? 'jpg' : format;
        const output = `${OUT_DIRS.textures}/${stem}.${ext}`;
        await writeAsset(this.ctx, output, bytes);
        return { ...base, output, width: meta.width, height: meta.height };
      }

      // Transcode everything else (webp/avif/gif/svg/tiff/...) to PNG.
      const png = await img.png().toBuffer();
      const pngMeta = await sharp(png).metadata();
      const output = `${OUT_DIRS.textures}/${stem}.png`;
      await writeAsset(this.ctx, output, png);
      if (format && format !== 'png') {
        this.ctx.log(`  image: transcoded ${format} -> png (${stem})`);
      }
      return { ...base, output, width: pngMeta.width, height: pngMeta.height };
    } catch (err) {
      this.ctx.warnings.missingAsset(asset.id, asset.source, `decode failed: ${(err as Error).message}`);
      return { ...base, output: `${OUT_DIRS.textures}/${stemFromSource(asset.source, asset.id)}.png`, missing: true };
    }
  }
}
