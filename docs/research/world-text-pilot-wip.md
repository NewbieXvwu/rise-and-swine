# World-space text pilot — WIP evidence

This branch is a **prototype**, not the T1 converter described in
`docs/plans/animation-and-text.md`. It validates TMP font presets and a
render-overlay path, but it does **not** meet the T1 acceptance bar.

## What exists

- Eight locale presets under `Assets/TextMesh Pro/Resources/WorldText/`.
- TMP font assets built from the fonts the game already ships:
  CC Battle Cry (English, Simplified Chinese, Traditional Chinese), Angry Birds
  (French, Italian, German, Spanish, Japanese), with ZCOOL KuaiLe, LXGW Marker
  Gothic and Mochiy Pop P One as the CJK fallbacks.
- A sample converter and a TMP overlay bridge for the main-menu title, the
  `PartButton` counter, the tooltip, the `LeaderboardEntry` rank label and the
  `InGameLevelCompleteMenu` currency label, with their shadows.
- Eight-locale × two-resolution capture evidence in `Builds/text-pilot`.

## Why it is not T1

- The patch keeps the legacy `TextMesh` component as the script-facing
  surface and renders through a child `TextMeshPro`. The plan requires
  replacing the renderer/component and rebinding the serialized reference
  edges. The overlay is the bridge architecture that `TextSharpener`'s comment
  records as rejected.
- Font assets are dynamic. T1 requires static SDF atlases for the shipped
  strings, measured padding and resident-memory numbers.
- Shadow children are converted as separate overlays; the currency pair still
  produces a visibly larger/blurrier TMP shadow than the legacy pair.
- Symbol `[snout]`/`<quad>` tags and `TextMeshSpriteIcons` are not converted to
  TMP sprite tags.
- SDF glyph edges, advances and some anchors differ. The capture comparison is
  not parity: per-locale mean absolute differences range from 0.9 to 31.3,
  with up to 26 % of pixels over the 24-level threshold. These are not merely
  edge antialiasing.
- Runtime wrap/tag/locale refresh was probed only through the mirror; the
  shared scripts (`TextMeshLocale`, `TextMeshHelper`, `Tooltip`,
  `PartCounter`, `LeaderboardEntry`) were not migrated to TMP.

## Evidence paths

Images are local and are not committed (the repository has no LFS). Root:
`Builds/text-pilot/<locale>/<sample>/{before,after}_{1920x1080,3840x2160}.png`.

Representative pairs:

- `Builds/text-pilot/en-EN/main-menu/before_1920x1080.png`
- `Builds/text-pilot/en-EN/main-menu/after_1920x1080.png`
- `Builds/text-pilot/zh-CN/tooltip/before_1920x1080.png`
- `Builds/text-pilot/zh-CN/tooltip/after_1920x1080.png`
- `Builds/text-pilot/ja-JP/leaderboard-depth/before_1920x1080.png`
- `Builds/text-pilot/ja-JP/leaderboard-depth/after_1920x1080.png`
- `Builds/text-pilot/en-EN/currency/before_1920x1080.png`
- `Builds/text-pilot/en-EN/currency/after_1920x1080.png`

## Intended SDF differences (not the whole diff)

If this route is continued, the only acceptable edge differences are:

- SDF antialiasing halos on glyph boundaries instead of TextMesh's bitmap
  filter; visible as a one-pixel soft edge at 1× and two pixels at 2×.
- Small stroke-weight changes inside bowls, stems and joins because the SDF
  generator uses a different rasterization and padding from the 64 px dynamic
  TextMesh font.
- Small advance/kerning changes between adjacent Latin pairs and around
  punctuation; CJK advances should not change.

The captures above also contain baseline, scale and shadow differences that
are **not** SDF-edge differences and must be fixed before approval.

## Current code

- `Assets/Scripts/Assembly-CSharp/Desktop/TextPilot/WorldTextFontPreset.cs`
- `Assets/Scripts/Assembly-CSharp/Desktop/TextPilot/WorldTextFontCatalog.cs`
- `Assets/Scripts/Assembly-CSharp/Desktop/TextPilot/TextMeshProBridge.cs`
- `Assets/Editor/TextPilot/WorldTextFontBuilder.cs`
- `Assets/Editor/TextPilot/WorldTextConverter.cs`
- `Assets/Editor/TextPilot/TextPilotCapture.cs`
- `Assets/Tests/TextPilot/TextPilotTests.cs`
