# Changelog

All notable changes to this package are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/).

## [1.1.0] - 2026-06-22

### Added
- **Reusable components**: repeated structures detected by the converter are now
  extracted as nested prefabs. The importer builds one `Components/{Name}.prefab`
  per component and places each occurrence as a prefab instance with per-instance
  overrides (root position/size, TMP text, `Image` sprite + tint, colors). Editing
  the component prefab updates every instance.
- `IrNode.componentId` and `IrDocument.components` in the IR model;
  `UguiPrefabBuilder` now takes the output directory to write component prefabs.

## [1.0.0] - 2026-06-20

### Added
- Initial release. Imports html-to-ugui IR + asset manifest into a UGUI prefab.
- RectTransform hierarchy (top-left mapping), Image / `RoundedImage` / `CoverImage`
  fills, `TextMeshProUGUI` text with resolved TMP fonts, `Button` + ColorBlock +
  onClick wiring, `TMP_InputField`, `ScrollRect`.
- Sprite import settings, TMP font asset creation, `HtmlToUguiStyleMap` generation.
- Menu items (`Tools ▸ HtmlToUgui ▸ Import Page…`, `Assets ▸ HtmlToUgui ▸ Import
  This Page Folder`) and batchmode entry points (`ImportTmpEssentials`,
  `ImportFromCommandLine`, `PrefabPreviewRenderer.Render`).
- Self-declared dependencies on `com.unity.ugui` and `com.unity.nuget.newtonsoft-json`.
