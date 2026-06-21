# html-to-ugui — CLI converter (.NET)

Renders a web page headlessly via **PuppeteerSharp** (Chromium) and emits the IR +
asset manifest + converted assets that the Unity importer consumes. Pure .NET — no
Node, no sharp, no Python.

## Build / run

```bash
dotnet run --project . -c Release -- convert \
  --input <file|url> --output <dir> --page-name <Name> [options]
```

Publish a self-contained-ish exe (bundled into the Unity package's `Tools~/cli`):

```bash
dotnet publish -c Release -o ../unity/com.htmltougui.importer/Tools~/cli
```

(Framework-dependent: requires the .NET 8 runtime. Add `-r win-x64 --self-contained`
for a runtime-independent build.)

## Browser resolution

Chromium is resolved in this order:
1. `H2U_CHROMIUM` env var (path to a `chrome.exe`/`msedge.exe`)
2. Installed system Chrome / Edge (common locations)
3. PuppeteerSharp download (last resort)

## Layout

| Path | What |
|------|------|
| `src/Browser/` | `BrowserRenderer` (PuppeteerSharp) + `extract.js` (embedded in-page extractor) |
| `src/Logic/` | css/units/color/unicode-range/paths/warnings + raw snapshot DTOs (ported from the old TS) |
| `src/Resources/` | `ResourceCollector`, `ImageConverter`, `SvgConverter`, `FontConverter` (browser-based; Google `&text` + legacy-UA ttf for fonts) |
| `src/Ir/` | `IRBuilder`, IR DTOs, JSON `Writers` (System.Text.Json) |
| `src/Pipeline.cs`, `src/Cli.cs`, `src/Program.cs` | orchestration + arg parsing |

Output folder layout: `Metadata/` (ir.json + assetManifest.json), `Sprites/`,
`Textures/`, `Fonts/`, `Scripts/`, `Debug/`.
