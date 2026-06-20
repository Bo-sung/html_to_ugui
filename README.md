# html-to-ugui

Convert a rendered HTML/CSS/JS web frontend into a Unity UGUI Prefab plus all
referenced assets (textures, sprites, fonts, TMP font assets, materials, style
map, script stubs).

This is **not** an HTML→C# compiler. The pipeline renders the page in a headless
browser, snapshots the final DOM (after JS/React/Vue/Svelte have run), extracts
layout + computed style + resources, and emits an intermediate representation
(IR) that a Unity Editor importer turns into a Prefab.

```
HTML/CSS/JS
   │  (Playwright headless render)
   ▼
DOM + computed style + layout + resources
   │  (converter, this repo: ./converter)
   ▼
{Page}.ir.json + {Page}.assetManifest.json + converted assets
   │  (Unity Editor importer: ./unity)
   ▼
{Page}.prefab  (+ Textures/Sprites/Fonts/Materials/Styles/Scripts)
```

## Layout

| Path         | What                                                              |
|--------------|------------------------------------------------------------------|
| `converter/` | Node.js + TypeScript converter (browser render → IR + manifest)  |
| `unity/`     | Unity Editor C# importer (IR + manifest → Prefab)                |
| `examples/`  | Sample HTML pages used for development/testing                    |

## Status

Phase 1–2 of the converter (render, extract, resource collection, IR + manifest
emit) is the current focus. See `converter/README.md` for the build/run details
and the spec's section 27 for the full phase plan.
