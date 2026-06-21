# Plan: Reusable Component Prefab Extraction

Status: **planning** (feature/reusable-prefabs). Not yet implemented.

## Goal

When converting a page, detect repeated UI structures (e.g. the Deck Builder's
~54 pilot cards, preset rows, deck slots) and emit each as a **reusable nested
prefab**: one template prefab + N instances that carry only their per-instance
differences as prefab overrides. Editing the template updates every instance.

Without this, the page prefab is one flat hierarchy where each card is a separate,
unlinked copy — tedious to edit and bloated.

## Key insight (simplifies everything)

Group instances by a **structural signature** (tag + classes + child structure,
*excluding* text/asset/values). Then **every instance in a group has identical
structure by construction** → differences are value-only (position, text, sprite,
color) → clean prefab **overrides, no Prefab Variants needed** in v1. Structural
variation naturally falls into *different* groups (→ different prefabs).

---

## A. Detection (converter / .NET CLI)

A pass over the IR tree after `IRBuilder`:

1. **Signature** per node (post-order):
   `sig(n) = hash(n.tag + "|" + sorted(n.classList) + "|" + n.type + "|[" + join(children.map(sig)) + "]")`
   — excludes `text`, `assetRefs`, `style` values, `bounds`. Pure structure.
2. **Candidate filter**: a node is a component candidate only if its subtree has
   `≥ minDescendants` (default 3) — avoids grouping every `<span>`/leaf.
3. **Group** candidate nodes by signature. A group with `count ≥ threshold`
   (default 3) becomes a reusable component.
4. **Outermost wins**: if a candidate is contained within another extracted
   component instance, skip it (don't double-extract). Inner repeats that *also*
   occur outside can be extracted recursively (v2; v1 = outermost only).
5. **Name**: from the dominant CSS class (`.pilot-card` → `PilotCard`), else
   `tag_<n>`; de-duplicated. PascalCase.
6. **Determinism**: signatures are content-independent + DOM-order stable → same
   input ⇒ same groups, names, template choice.

Config flags: `--components <bool>` (default on), `--component-threshold <n>`,
`--component-min-size <n>`.

## B. Template + overrides

- The **template** for a group = the first instance (DOM order).
- Per-instance overrides are computed by walking template vs instance subtrees in
  **lockstep** (identical structure ⇒ 1:1 node map). Override sources:
  - **root RectTransform**: `anchoredPosition` (always differs), `sizeDelta` (rare).
    Internal child layout is relative → usually identical across instances.
  - **text**: each TMP node's string.
  - **sprite**: each Image's sprite id (e.g. per-pilot sigil) + tint color.
  - **active**: a child shown/hidden in some instances.
  - **button**: differing onClick handler name / color (v2 for params).
- **Where the diff runs**: in the **importer** (Unity), not the converter. The
  converter only tags structure; the importer compares instance-vs-template IR at
  build time and writes the deltas as prefab instance modifications. Keeps the IR
  change tiny and the diff logic next to the Unity APIs that consume it.

## C. IR schema additions (minimal)

```jsonc
// IrDocument
"components": [ { "id": "cmp_pilotcard", "name": "PilotCard", "templateNodeId": "node_42" } ]

// IrNode (only on the repeated-subtree ROOT of each instance)
"componentId": "cmp_pilotcard"
```

Instances keep their full IR subtree (unchanged) — the importer diffs against the
template subtree. No other IR changes.

## D. Importer changes (Unity)

1. **Build template prefabs first**: for each component, run the existing
   `UguiPrefabBuilder` on `templateNode`'s subtree → save
   `Assets/Generated/{Page}/Components/{Name}.prefab`.
2. **During hierarchy build**, when a node has `componentId`:
   - `PrefabUtility.InstantiatePrefab(template, parent)` instead of building children.
   - Diff instance subtree vs template subtree (lockstep by child index) and apply:
     - root `RectTransform` (anchoredPosition/sizeDelta) from instance bounds,
     - `TextMeshProUGUI.text`, `Image.sprite`/`color`, `GameObject.SetActive`,
       `Button` wiring — per mapped child.
   - Overrides are captured automatically by `SaveAsPrefabAsset` of the root, or
     explicitly via `PrefabUtility.RecordPrefabInstancePropertyModifications`.
3. Save the page prefab (references the component prefabs).
4. Backup/clean for `Components/`. Re-import is idempotent.

New module: `ComponentPrefabBuilder.cs`. `UguiPrefabBuilder` grows a hook to
delegate `componentId` nodes.

## E. Variation & edge cases

- **Structural variation** → handled free (different signature ⇒ different group ⇒
  different prefab). No variants in v1.
- **Near-identical groups** sharing a base (optional v3): Prefab Variants.
- **Nested components** (stat-bar inside card): v1 extracts outermost only; v2
  recursive.
- **Cross-page reuse**: out of scope (per-page).
- **Per-instance handler params** (card N → select(N)): v1 wires the same method;
  param passing deferred.
- **Asset refs**: shared frame sprite lives in the template; per-instance sprite
  (sigil) is an override.
- **Threshold tuning**: too low → false groups; too high → misses. Defaults
  threshold=3, minDescendants=3; expose flags.

## F. Milestones (low-risk first)

1. **Detection + report only** (CLI): signature grouping → `Debug/components.json`
   `{ groups:[{id,name,count,signature,sampleNodeIds}] }`. No prefab change.
   Validate quality on Deck Builder (expect PilotCard×~54, PresetRow×4, …).
2. **IR tagging**: emit `components` + `componentId`.
3. **Importer**: template prefabs + value-override instances. Visual validation.
4. **Polish**: naming, config flags, nested/recursive, handler params, variants.

## G. Testing

- Deck Builder: pilot pool cards, preset rows, deck slots.
- Assert: 1 `PilotCard.prefab` + ~54 instances; edit template → all update;
  per-instance name/sigil/position correct; re-import deterministic.
- Battle HUD: secondary check (fewer repeats).

## Risks

- Detection precision (false/missed groups) → mitigate with thresholds + the
  report-only milestone to tune before building prefabs.
- Override completeness (a missed override field → instance looks like template).
- Importer complexity vs current flat build (contained in ComponentPrefabBuilder).
