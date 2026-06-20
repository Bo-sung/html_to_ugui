# html-to-ugui — Unity importer

Editor tooling that turns a generated page folder (`{Page}.ir.json` +
`{Page}.assetManifest.json` + converted assets) into a UGUI prefab.

## Install into a Unity project

Copy `Assets/HtmlToUgui/` into your project's `Assets/` folder (or add this repo
as an embedded package). Requires:

- **Unity** 2021.3+ (URP/Built-in both fine — UGUI only)
- **TextMeshPro** (`com.unity.textmeshpro`, or built into recent Unity UGUI)
- **Newtonsoft Json** — add `com.unity.nuget.newtonsoft-json` via Package Manager
  (Add package by name) so the `Newtonsoft.Json` assembly is available.

The first time you use TextMeshPro, import **TMP Essentials**
(`Window ▸ TextMeshPro ▸ Import TMP Essential Resources`).

## Use

1. Run the converter with `--output` pointing at a folder under `Assets/`, e.g.
   `Assets/Generated/LoginPage`. (Or copy the generated folder in.)
2. In Unity, either:
   - **Tools ▸ HtmlToUgui ▸ Import Page…**, drag the page folder into the field,
     and click **Import**; or
   - select the page folder in the Project window →
     **Assets ▸ HtmlToUgui ▸ Import This Page Folder**.
3. The prefab is written to `{PageFolder}/Prefabs/{Page}.prefab`. Drag it under a
   `Canvas` (Screen Space) to view it.

### What the importer produces

- GameObject hierarchy with `RectTransform` layout
  (anchor/pivot `(0,1)`, `anchoredPosition = (x, -y)`, `sizeDelta = (w, h)`)
- `Image` / `RoundedImage` / `CoverImage` fills, sprites imported as UGUI sprites
- `TextMeshProUGUI` text with resolved fonts (or fallback)
- `Button` with a `ColorBlock` and `onClick` wired to `Generated.{Page}Handlers`
- `TMP_InputField` for inputs/textareas, `ScrollRect` for scroll regions
- `{Page}StyleMap.asset` (color tokens + fonts + icons)

### Event handlers

The converter emits `Scripts/{Page}Handlers.cs` (namespace `Generated`) with one
stub per detected click handler. Let Unity compile it **before** importing so the
importer can wire `Button.onClick` to the methods by name; re-run the import if
the handlers were added in the same refresh.

## Module map (spec section 18)

| Module | File |
|--------|------|
| HtmlToUguiImporter | `Editor/HtmlToUguiImporter.cs` |
| AssetManifestLoader | `Editor/AssetManifestLoader.cs` |
| AssetResolver | `Editor/AssetResolver.cs` |
| TextureImporterUtility | `Editor/TextureImporterUtility.cs` |
| TmpFontAssetCreator | `Editor/TmpFontAssetCreator.cs` |
| StyleMapper / StyleMapGenerator | `Editor/StyleMapper.cs` |
| UguiPrefabBuilder | `Editor/UguiPrefabBuilder.cs` |
| RoundedImage / CoverImage / HtmlToUguiStyleMap | `Runtime/` |

## Known MVP limitations

- Borders are recorded but not rendered as a separate stroke.
- `box-shadow`, gradients, filters, transforms, animations are logged as
  unsupported (see `Debug/unsupported-css.json`) and skipped.
- `TMP_Dropdown` renders a label surface only; wire the options/template manually.
- woff/woff2 fonts require `fonttools` on the converter side, else fallback font.
