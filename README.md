# html-to-ugui

> 한국어 문서: **[README.ko.md](README.ko.md)**

Convert a rendered HTML/CSS/JS design into a **Unity UGUI prefab** — with its
sprites, TMP fonts, colors, and (optionally) **reusable nested prefabs** for the
repeated parts. Built for turning HTML/“design-tool” HUD mockups into editable
UGUI hierarchies, not for translating arbitrary websites pixel-perfectly.

It is **not** an HTML→C# compiler. A headless Chromium renders the page (running
its JS, so React/Vue/Svelte output is captured), the final DOM + computed styles +
resources are snapshotted into an intermediate representation (IR), and a Unity
Editor importer turns that IR into a prefab.

|  Source page (browser render) | Generated Unity prefab |
|:---:|:---:|
| ![source](docs/images/hud-source.png) | ![prefab](docs/images/hud-prefab.png) |

*(`examples/hud-demo.html` → `HudDemo.prefab`. The 12 cards are imported as
instances of one auto-extracted `Unit` prefab.)*

---

## Contents
- [How it works](#how-it-works)
- [Features](#features)
- [Requirements](#requirements)
- [Quick start](#quick-start)
- [Usage](#usage)
- [Reusable components](#reusable-components)
- [Output layout](#output-layout)
- [Supported / not supported](#supported--not-supported)
- [Troubleshooting](#troubleshooting)
- [Repo layout & building](#repo-layout--building)

## How it works

```
HTML / URL
   │   .NET CLI  (PuppeteerSharp → headless Chromium)        ./cli
   ▼
{Page}.ir.json + {Page}.assetManifest.json + converted assets   ("page folder")
   │   Unity Editor importer (C#)                ./unity/com.htmltougui.importer
   ▼
{Page}.prefab  (+ Sprites/ Fonts/ Styles/ Components/ Scripts/)
```

Two halves, joined by a file-based contract (the *page folder*):

- **`cli/`** — a standalone **.NET 8 CLI** that does everything *not* requiring
  Unity: render, extract, convert images/SVG/fonts. No Node, no Python, no native
  image libs — images/SVG are rasterized in the browser, fonts come from Google’s
  `&text` API as TTF.
- **`unity/com.htmltougui.importer/`** — a **Unity UPM package** that reads a page
  folder and creates the prefab + assets. It can also call the CLI for you
  (one-click “Convert & Import from HTML/URL”).

## Features

- Final-DOM capture after JS runs (React/Vue/Svelte, local `.jsx`, etc.)
- `div/span/p/h1–h6/img/svg/button/input/textarea/select` → UGUI components
- Absolute `RectTransform` layout (anchor/pivot `(0,1)`, `pos (x,-y)`, `size (w,h)`)
- Colors, `border-radius` (RoundedImage), backgrounds, `<img>` / background-image
- Inline & external **SVG**: single-color icons become tintable white silhouettes
  (recolored via `Image.color`); multi-color icons keep their colors
- **Fonts** incl. Google Fonts and **CJK** (`&text` subset, no Python)
- CSS color tokens → a generated `StyleMap` asset
- `onclick` → C# handler stubs; `overflow: scroll` → `ScrollRect`
- **Reusable components**: repeated structures are auto-detected and extracted as
  nested prefabs with per-instance overrides
- Local HTML is auto-served over loopback HTTP, so React/Babel pages that fetch
  `.jsx` work without a manual server

## Requirements

- **.NET 8 SDK** (or runtime) — to build/run the CLI
- **Chrome or Edge** installed (the CLI uses it). If neither is found it downloads
  Chromium automatically. Override with the `H2U_CHROMIUM` env var.
- **Unity 6 (6000.x)** with:
  - `com.unity.ugui` (UGUI + TextMeshPro) and `com.unity.nuget.newtonsoft-json` —
    the package declares these, so they install automatically
  - **TMP Essential Resources** imported once per project

> Currently developed/tested on **Windows**. The CLI is cross-platform .NET but
> the system-browser paths and the bundled `.exe` are Windows-oriented.

## Quick start

This walks through converting the included `examples/hud-demo.html`.

### 1. Build the CLI (once)

```bash
dotnet publish cli -c Release -o unity/com.htmltougui.importer/Tools~/cli
```

This produces `html-to-ugui.exe` and bundles it inside the Unity package so the
one-click flow can find it. (You can also `dotnet run --project cli -- …` directly.)

### 2. Install the package into your Unity project

Window ▸ Package Manager ▸ **＋ ▸ Add package from disk** → select
`unity/com.htmltougui.importer/package.json`. (Or add the folder under your
project’s `Packages/`, or use a git URL — see [Usage](#usage).)

### 3. Check dependencies

Open **Tools ▸ HtmlToUgui ▸ Setup & Dependency Check**. It verifies UGUI,
Newtonsoft, TMP Essentials, the .NET runtime and the CLI, with a **Fix** button per
missing item (install package / import TMP / build CLI).

### 4. Convert & import

**Tools ▸ HtmlToUgui ▸ Convert & Import from HTML or URL…**, set:

- *HTML file or URL* → `examples/hud-demo.html` (use the **File…** button)
- *Page Name* → `HudDemo`
- *Viewport* → `1280 × 800`

Click **Convert & Import**. You get `Assets/Generated/HudDemo/` containing the
prefab, sprites, fonts, a StyleMap, and `Components/Unit.prefab` /
`Components/Stat.prefab`. Drag `Prefabs/HudDemo.prefab` under a **Canvas** to view it.

> Local React/`.jsx` pages work too — the CLI auto-serves the file’s folder over
> HTTP so the page’s scripts run.

## Usage

### A. One-click (Unity → CLI)

As in Quick Start: **Tools ▸ HtmlToUgui ▸ Convert & Import from HTML or URL…**.
Unity runs the bundled CLI, then imports the result. The CLI path auto-resolves
from `Tools~/cli`; override it in the window if needed.

### B. CLI, then import a folder

Run the converter yourself; the output folder can live **anywhere**:

```bash
dotnet run --project cli -c Release -- convert \
  --input examples/hud-demo.html \
  --output out/HudDemo \
  --page-name HudDemo \
  --viewport 1280x800 --clean
```

In Unity: **Tools ▸ HtmlToUgui ▸ Import Page…** → pick `out/HudDemo`. Only the
generated assets are written under `Assets/Generated/HudDemo/` (the IR/Debug stay
external).

Common CLI options (`dotnet run --project cli -- --help` for all):

| Flag | Default | Meaning |
|------|---------|---------|
| `--input` | — | HTML file path or URL (required) |
| `--output` | — | Output folder (required) |
| `--page-name` | — | Page / prefab name (required) |
| `--viewport WxH` | `1920x1080` | Render size |
| `--wait-until` | `networkidle` | `load`/`domcontentloaded`/`networkidle`/`commit` |
| `--settle-ms n` | `0` | Extra wait after navigation |
| `--clean` | off | Wipe the output folder first |
| `--debug` | off | Source screenshot + reports under `Debug/` |
| `--components` | `true` | Detect reusable components |
| `--component-threshold n` | `3` | Min repeats to form a component |

### C. CI / batch mode

```bash
# Convert + import (Unity runs the CLI)
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.ConvertFromWeb.ConvertFromCommandLine \
  -input <file|url> -pageName <Name> -outputBase Assets/Generated

# Import an already-produced page folder
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine \
  -sourceFolder <path> -outputBase Assets/Generated
```

> Wire the generated `Button.onClick` to `Generated.{Page}Handlers`: the handler
> stub script is created on the first import, so **import a second time** (after it
> compiles) to connect them.

## Reusable components

Repeated UI (rows, cards, list items) is detected by hashing each node’s
**structure** (tag + classes + child shape, ignoring text/values). Groups that
repeat ≥ `--component-threshold` times become components.

For each component the importer builds **one** prefab
(`Components/{Name}.prefab`) from a representative instance, then places every
occurrence as a **nested-prefab instance** whose differences (position, text,
sprite, color) are stored as prefab overrides.

| The extracted `Unit` component | …reused 12× with per-card overrides |
|:---:|:---:|
| ![unit](docs/images/hud-component.png) | (see the squad grid above) |

Edit `Unit.prefab` once and all 12 instances update. The detection report is
written to `Debug/components.json`.

*Notes (current scope):* structurally different variants become separate prefabs
(e.g. `Unit`, `Unit2`); nested components are kept inline in their parent;
`onClick` inside a component isn’t wired yet.

## Output layout

```
Assets/Generated/{Page}/
  Prefabs/    {Page}.prefab
  Components/ {Name}.prefab          (reusable components)
  Sprites/    rasterized SVG icons (png)
  Textures/   converted raster images
  Fonts/      ttf + generated TMP_FontAsset
  Styles/     {Page}StyleMap.asset
  Scripts/    {Page}Handlers.cs      (onClick stubs)
```

The source page folder also has `Metadata/` (IR + manifest JSON) and, with
`--debug`, `Debug/` (source screenshot, warnings, `components.json`).

## Supported / not supported

**Supported:** the element set above, absolute layout, color/background/
border-radius, `<img>` & background-image, inline/external SVG (tintable vs
multi-color), `@font-face` incl. Google + CJK, color tokens → StyleMap,
`z-index` → sibling order, `onclick` → C# stub, `overflow: scroll` → ScrollRect,
reusable components.

**Not supported / approximated (MVP):** `box-shadow`, gradients, `filter`,
`transform`, animations (logged & skipped); border strokes aren’t drawn; a `<div>`
that mixes direct text **and** element children drops the direct text; full
`TMP_Dropdown`; flexbox→LayoutGroup; responsive/anchor inference; pixel-exact
typography (TMP metrics differ slightly from the browser).

## Troubleshooting

| Symptom | Fix |
|---------|-----|
| `UnityEngine.UI` / `TMPro` not found | `com.unity.ugui` missing — install it (Setup window) |
| `Newtonsoft` not found | add `com.unity.nuget.newtonsoft-json` |
| NRE creating a TMP font on import | TMP Essentials not imported — Setup window ▸ Import |
| Local React page converts nearly empty | use a recent CLI (auto-serves local files); make sure JS isn’t CORS-blocked |
| SVG icons look like black blobs | re-convert with a current CLI (computed styles are inlined) |
| Korean/CJK glyphs missing | nothing extra needed; the CLI fetches a CJK subset TTF |
| `Convert & Import` says CLI not found | build it: `dotnet publish cli -c Release -o <pkg>/Tools~/cli` (or Setup ▸ Build) |

## Repo layout & building

| Path | What |
|------|------|
| `cli/` | .NET 8 CLI converter (PuppeteerSharp) |
| `unity/com.htmltougui.importer/` | Unity importer UPM package |
| `examples/` | `hud-demo.html`, `login.html` |
| `docs/` | plans + images |

Build the CLI: `dotnet build cli` (or `dotnet publish …` as above). The published
`Tools~/cli` binaries are git-ignored — rebuild after cloning.
