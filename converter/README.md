# html-to-ugui — converter

Node.js + TypeScript pipeline that renders a web page headlessly and emits the
IR + asset manifest the Unity importer consumes.

## Install

```bash
cd converter
npm install
npx playwright install chromium
npm run build
```

Optional (for woff/woff2 → ttf font conversion, spec section 10):

```bash
pip install fonttools brotli
```

Without `fonttools`, woff/woff2 fonts are flagged in the manifest and the Unity
side substitutes the fallback font.

## Run

```bash
node ./dist/index.js convert \
  --input ../examples/login.html \
  --output ../examples/out/LoginPage \
  --page-name LoginPage \
  --viewport 1280x800 \
  --clean --debug
```

Point `--output` directly at a Unity folder (e.g.
`../UnityProject/Assets/Generated/LoginPage`) to skip a copy step.

### Options (spec section 21)

| Flag | Default | Notes |
|------|---------|-------|
| `--input` | — | HTML file path or URL (required) |
| `--output` | — | Output folder (required) |
| `--page-name` | — | Page/prefab name (required) |
| `--viewport WxH` | `1920x1080` | Render viewport |
| `--dpr n` | `1` | Device pixel ratio |
| `--wait-until` | `networkidle` | `load`/`domcontentloaded`/`networkidle`/`commit` |
| `--settle-ms n` | `0` | Extra wait after navigation |
| `--base-url` | — | Override base URL |
| `--include-assets` | `true` | Fetch & convert assets |
| `--rasterize-svg` | `true` | Rasterize SVG to PNG sprites |
| `--convert-fonts` | `true` | Collect/convert fonts |
| `--fallback-font` | — | Recorded for unresolved fonts |
| `--clean` | off | Wipe output folder first |
| `--debug` | off | Source screenshot + debug reports |
| `--screenshot` | off | Source screenshot only |

## Output layout

```
{output}/
  Textures/   converted raster images (png/jpg)
  Sprites/    rasterized SVG icons (png)
  Fonts/      ttf/otf font files
  Scripts/    {Page}Handlers.cs   (event stubs)
  Styles/     (StyleMap is generated on the Unity side)
  Metadata/   {Page}.ir.json, {Page}.assetManifest.json
  Debug/      source.png, warnings.json, missing-assets.json, unsupported-css.json
```

## Module map (spec section 28)

| Spec module | File |
|-------------|------|
| BrowserRenderer | `src/browser/BrowserRenderer.ts` |
| DomExtractor / StyleExtractor | `src/browser/extract.browser.ts` |
| ResourceCollector | `src/resources/ResourceCollector.ts` |
| ImageConverter | `src/resources/ImageConverter.ts` |
| SvgConverter | `src/resources/SvgConverter.ts` |
| FontCollector / FontConverter | `src/resources/FontConverter.ts` (+ collector in ResourceCollector) |
| ColorTokenExtractor | `src/resources/ResourceCollector.ts` (`collectColorTokens`) |
| IRWriter / AssetManifestWriter | `src/ir/writers.ts` |
| EventStubGenerator | `src/resources/EventStubGenerator.ts` |
| WarningReporter | `src/util/WarningReporter.ts` |

IRBuilder (`src/ir/IRBuilder.ts`) reshapes the raw snapshot into the IR tree.
