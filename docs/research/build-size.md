# Build size research

## Measured baseline

Sizes are MiB (1,048,576 bytes). The installed arm64 app at `/Applications/Rise and Swine.app` matches the saved Build 49 asset inventory byte for byte. Its bundles report Unity 6000.6.11f1. The IPA attached to release tag `macos-46407009172` uses 6000.7.0b11 bundles. Its own build number is 40, and its Info.plist requires iOS 16.0. The published macOS ZIP is 99.76 MiB and contains a different binary from the installed copy. [Build 49 release](https://github.com/NewbieXvwu/rise-and-swine/releases/tag/macos-46407009172)

| Physical files | Installed macOS app | Unpacked iOS app | iOS ZIP entries |
| --- | ---: | ---: | ---: |
| Native code, frameworks and launcher | 60.71 | 124.13 | 39.19 |
| IL2CPP metadata and support | 7.60 | 11.15 | 3.73 |
| Player data outside bundles | 245.20 | 163.09 | 43.49 |
| Nine level and cutscene bundles | 16.46 | 30.56 | 27.75 |
| SFX collection bundle | 3.52 | 3.68 | 3.62 |
| Music collection bundle | 2.61 | 2.65 | 2.62 |
| OS assets and app packaging | 0.76 | 1.25 | 1.21 |
| **Total including archive overhead where applicable** | **336.86** | **336.49** | **121.63** |

Of the non-bundle player data, macOS has 204.18 MiB of textures, 2.79 MiB of audio and 10.18 MiB of embedded font files. iOS has 121.12, 2.79 and 10.18 MiB respectively. The remaining ~28–29 MiB is Unity serialization, scenes, meshes, shaders and other player data. Bundles contain another 23.27 MiB of texture payload on macOS and 55.02 MiB on iOS, all comics, plus 8.94 MiB of audio on each. These object payloads are counted before file compression and overlap the physical bundle rows. UnityFS uses LZMA blocks in the measured macOS bundles and primarily LZ4 in the iOS bundles. The IPA ZIP compresses each entire file, so exact class-level ZIP attribution is unavailable.

## Texture settings and payload budget

The estimate sums complete blocks for each mip of each serialized `Texture2D`, including duplicate objects across bundles. Classes follow references, Spine page lists and names. macOS mainly uses BC3 (144.90 MiB) and BC1 (20.67 MiB). iOS uses ASTC 6×6 (110.71 MiB) and RGBA32 (62.92 MiB). Figures assume the proposed settings pass the quality gate below.

| Class | macOS / Windows / Linux | iOS / Android | Web | Mips | Installed macOS → target | iOS → target |
| --- | --- | --- | --- | --- | ---: | ---: |
| UI atlases, wheel and panels | BC7, 2048. `MenuAtlas` and `MenuAtlas2` at 4096 | ASTC 4×4, 2048. `MenuAtlas` at 4096 on iOS | BC / ASTC 4×4 / ETC2, ≤2048 | Off for fixed HUD and panels. Keep on `Wheel` with ASTC | 36.01 → 41.54 | 17.04 → 29.83 |
| Comics and cutscenes | BC7 for four RGB24 comics. Keep the 13 existing Crunch pages. 2048 | ASTC 6×6 at 2048. Try 4×4 for thin lines or gradients that fail | BC / ASTC 6×6 / ETC2, ≤2048 | Off on re-encoded pages. Check narrow windows and cutscene motion | 45.00 → 13.84 | 84.00 → 26.06 |
| World sprites and mixed gameplay atlases | BC7, 2048 | ASTC 5×5, 2048 | BC / ASTC 5×5 / ETC2, ≤2048 | On | 33.44 → 33.44 | 14.94 → 21.47 |
| Backgrounds and sky | BC7 for alpha, keep existing BC1 for opaque, ≤2048 | ASTC 8×8 for broad fills, 6×6 for sharp edges or failed checks, ≤2048 | BC / ASTC 8×8 or 6×6 / ETC2, ≤2048 | On for scrolling or zoomed layers | 77.58 → 77.58 | 35.96 → 20.13 |
| Fonts | Dynamic fonts from TTF/OTF. Sprite glyphs inherit their UI atlas | Same, with ASTC 4×4 for sprite glyphs | Same, with selected Web format for sprite glyphs | Off for fixed glyphs | 0 serialized atlas payload | 0 serialized atlas payload |
| Spine atlas pages | BC7, 2048 | ASTC 4×4, 2048 | BC / ASTC 4×4 / ETC2, ≤2048 | Off for packaged UI pages. On for any page demonstrated to minify in world space | 17.03 → 12.77 | 7.63 → 12.77 |
| Terrain fill tiles | Keep opaque BC1. BC7 if alpha is needed. 1024 typical, 2048 for large cave fills | ASTC 6×6, same caps | BC / ASTC 6×6 / ETC2, same caps | On | 15.50 → 15.50 | 13.87 → 13.87 |
| Terrain curve and border tiles | BC7 for alpha, keep existing BC1 for opaque. Preserve native sizes (usually 32, up to 512) | ASTC 4×4, native sizes | BC / ASTC 4×4 / ETC2, native sizes | On for repetitive strips | 0.18 → 0.18 | 0.16 → 0.35 |
| Engine textures, cursor and gradient | Preserve | Preserve | Preserve platform defaults | As shipped | 2.70 → 2.70 | 2.53 → 2.53 |

The four uncompressed comics are `Comic_CakeRace`, `Comic_DailyChallenge` and the Maya intro and mid pages. They alone account for 41.56 MiB of macOS RGB24 and 55.41 MiB of iOS RGBA32, including mips. Group the wheel and the coin and purple coin panels in the same first pass. Leave the 4096 `IngameAtlas*`, title splash and throne-room sources at the 2048 import cap for this budget. The three gameplay atlases are candidates for a measured close-up win. Each promoted 4096 BC7 page adds about 16 MiB with a full mip chain. Each promoted menu page adds 12 MiB over its own 2048 setting with mips off.

| Target | Before → after, texture MiB | Basis |
| --- | ---: | --- |
| macOS arm64 | 227.45 → 197.56 | Installed inventory and two 4096 menu pages |
| Windows / Linux | 227.45 → 197.56 | macOS inventory proxy, same BC policy and caps |
| iOS | 176.14 → 127.02 | IPA inventory and one 4096 menu page |
| Android ASTC | 176.14 → 115.02 | iOS inventory proxy, 2048 cap |
| Android ETC2 compatibility | 227.45 → 188.92 | Desktop inventory proxy, 2048 cap, ETC2 RGB or RGBA as needed |
| Web BC / ASTC / ETC2 | 227.45 → 173.56 / 176.14 → 115.02 / 227.45 → 188.92 | Desktop inventory for BC and ETC2, iOS inventory for ASTC, 2048 cap |

The modeled non-bundle texture cuts are 15.02 MiB on macOS and 17.72 MiB on iOS. Holding stored bundle sizes fixed gives about 321.8 MiB for the Mac app and 318.8 MiB for the unpacked iOS app after texture changes alone. Bundle recompression and ZIP/Brotli sizes require a target build. The remaining platforms use texture-only estimates.

- **Platform support.** BC7 is the desktop default for re-encoded art. Verify native support on minimum GPUs and preserve BC1/Crunch where the existing opaque assets meet the quality and size goals. Build Android ASTC and ETC2 variants if non-ASTC devices are supported, using Play texture compression targeting for AAB delivery and matching formats for explicit game bundles. On Web, Unity's DXT preset is S3TC, so use explicit BC7 overrides only for WebGPU with `texture-compression-bc` or WebGL 2 with BPTC. Use BC1/BC3 for S3TC-only desktop browsers. Use the ASTC variant when WebGPU reports `texture-compression-astc` or WebGL 2 exposes `WEBGL_compressed_texture_astc`, and ETC2 when the corresponding feature or extension is available. Choose before loading the player data and its matching bundles. [Unity GPU formats](https://docs.unity.com/en-us/engine/6000.7/manual/materials-and-shaders/textures/textures-getting-started/texture-compression-formats/texture-formats-reference) · [Unity Web texture variants](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/webgl/develop/texture-compression) · [WebGPU features](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/webgpudevicefeature) · [Android delivery](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/android/building-and-delivering/distribution/google-play)
- **Minification.** The orthographic gameplay camera starts at a half-height of 7 world units (7.7 or 8.4 in HD) and can zoom out to 20, subject to level bounds. Sprites can shrink to about 35% of their close-up size. Keep world and terrain mips and check atlas gutters at far zoom. Preserve aspect, UVs, pivots, wrap and color space. Inspect the built format and dimensions of the non-power-of-two comics and wheel. Unity's explicit compressor restricts mipmapped non-power-of-two textures to a few formats including ASTC and Crunch. Test the BC7 wheel with mips off and try Crunch BC3 if rotation visibly aliases. [IngameCamera](../../Assets/Scripts/Assembly-CSharp/IngameCamera.cs#L31) · [Unity texture compression API](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/editorutility/compresstexture)
- **CPU access.** The scan found no pixel reads of imported art. Disable `isReadable` on the four currently readable art assets (`RewardVideoButton`, `RewardVideoButtonRetry`, `Ingame_Characters_Sheet_01`, `Ingame_Sheet_04)) after a smoke check. Preserve the 32×32 readable cursor for `Cursor.SetCursor` and leave Unity's built-in particle texture alone. Screenshot capture reads and encodes its own runtime texture. The terrain curve control maps are created and written in code, outside the importer policy. [Desktop cursor](../../Assets/Scripts/Assembly-CSharp/Desktop/DesktopGraphicsPipeline.cs#L205) · [Unity cursor API](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/cursor/setcursor) · [Screenshot capture](../../Assets/Scripts/Assembly-CSharp/Desktop/ScreenshotCapture.cs#L477) · [Terrain control maps](../../Assets/Scripts/Assembly-CSharp/e2dTerrainCurveMesh.cs#L325)

## Per-texture quality gate

1. Use the pre-upscale image as reference. Before the rewrite, `git show 8491484132ce7c981fe80413848a0dfae0e5cb41:<asset-path>` retrieves the parent of the 2× upscale. After the rewrite, resolve that parent by the subject `Upscale game textures to 2x and preserve sprite layout`. For the 11 removed blobs, use `~/rs-logs/history-rewrite/original-textures/` and match the full relative path with slashes replaced by double underscores, followed by `.<old-blob-id>.png` (for example `Assets__Texture2D__MenuAtlas.png.16f60eb0.png`). Use the existing source for assets untouched by the upscale.
2. Decode the matching retail 2.3.6 texture from a local retail package. Record platform, bundle and object identity since names can repeat across episodes. If the pre-upscale PNG is identical to this decode, the threshold is SSIM 1 and infinite PSNR at original resolution. A failed texture can then use a lossless import of the retail pixels. An absent retail match leaves the candidate unqualified. [Retail package provenance](retail-trace.md#packages-and-runners)
3. Decode mip 0 from the actual candidate build. Align orientation and resize to the reference dimensions with a fixed alpha-aware filter in linear light. Use the same color and premultiplied-alpha treatment for the retail baseline. Require both candidate SSIM and PSNR against the reference to meet or exceed the retail scores on alpha and on RGB composited over light and dark backgrounds. Score atlas tiles as well as whole sheets to catch glyph damage or bleed. Cache the retail scores and check only changed textures.
4. Review the cheapest rendering checks that the pixel test misses. Compare HUD and comic framing at 1× and Retina, foreground/terrain at both camera endpoints, and Spine edges in motion. Reuse the E6 screenshots for the gameplay sample. [Screenshot comparison](../../tools/screenshots/README.md)

## Audio

Both builds contain 336 Vorbis clips totaling 11.73 MiB. Of these, 327 load compressed in memory and nine decompress on load. The source defaults use quality 1.0 across all clips. The libsndfile/libvorbis probe preserves source sample rates and channels. Treat its size estimates as provisional because Unity uses a different quality scale and container overhead.

| Class | Count / MiB | Vorbis quality and load policy | Size estimate |
| --- | --- | --- | --- |
| Music and long ambience | 15 / 5.27 | Keep current encoding. Trial 0.70–0.80 on a few tracks. Stream long tracks natively if startup, seeking and looping pass | 0 banked. All 15 were already smaller in the player than the sample encoder's 0.40 output |
| Short SFX, under 1 s | 140 / 0.86 | Preserve encoding and load modes. Trial 0.50 only for a clip with measured savings. Keep hot one-shots that already decompress on load | 0 banked. In the 12-clip sample, even 0.40 was larger than the player payload |
| Other SFX and loops | 177 / 4.60 | Trial 0.60, compressed in memory. Preserve existing decompression and loop behavior for hot engine and wheel clips | ~0.77 MiB if the 12-clip sample's 17% saving holds in Unity |
| Long cutscene audio | 4 / 1.00 | Trial 0.70, compressed in memory | ~0.09 MiB on the four-clip probe |

Run a packed A/B for the native clips and listen to loop seams, fast UI feedback and cutscene sync. Preserve imported sample rate, channels, exact sample count and the exact `AudioClip.length` per clip. Compare these values in built players before and after, including source files already encoded as Ogg. `AudioManager` schedules the destruction of 2D and 3D one-shots with `WaitForSeconds(clip.length)`, and the 3D pool is limited to 20 active voices. Rocket sequencing and other timers also use clip length. Streaming changes memory use, not codec size by itself. On Web use Unity's AAC playback path and supported in-memory modes, and verify length and seams there separately. [AudioManager](../../Assets/Scripts/Assembly-CSharp/AudioManager.cs#L98) · [Rocket](../../Assets/Scripts/Assembly-CSharp/Rocket.cs#L225) · [Unity native audio settings](https://docs.unity.com/en-us/engine/6000.7/manual/audio/reference/class-audio-clip) · [Unity Web audio](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/webgl/develop/audio)

## Code, fonts and packages

| Area | Evidence and treatment |
| --- | --- |
| macOS Frameworks | Installed `GameAssembly.dylib` is 31.29 MiB (IL2CPP game and managed libraries) and `UnityPlayer.dylib` is 29.38 MiB (native player). The downloaded Build 49 `GameAssembly.dylib` is 53.41 MiB and its size was unchanged by `strip -x`. |
| iOS Frameworks | `UnityFramework` combines the player and IL2CPP and is 124.06 MiB, including 52.87 MiB of file-backed `__LINKEDIT`. It has 547,585 local symbols. On a copy of the unsigned binary, `xcrun strip -x` reduced 124.06 → 71.80 MiB with the same UUID and defined external symbol list. Like-for-like ZIP deflate saves about 15 MiB and projects the IPA from 121.63 to about 106.5 MiB with other entries fixed. Apply stripping at Xcode release packaging and retain the matching dSYM separately. |
| Managed IL2CPP | Both release entry points use Minimal stripping and OptimizeSpeed. Engine stripping is enabled in project settings. After native symbol stripping, measure Medium and OptimizeSize in separate builds. Preserve `Assets/link.xml` and bundle manifest input for string-bound members and asset-only types. Smoke test named events, deserialized levels, save/load and mods, and measure gameplay performance before selecting OptimizeSize. Estimate 0 until measured. |
| CJK fonts | LXGW Marker Gothic, Mochiy Pop P One and ZCOOL KuaiLe account for 9.82 MiB of the 10.18 MiB raw font payload. Subsetting to the current localization corpus plus Latin and CJK punctuation reduced the three files to 0.80 MiB in a FontTools probe. The 9.02 MiB saving is conditional on a tested fallback for arbitrary names and mod text. Preserve full coverage until that fallback works across all targets. Deduplicating identical Latin faces is a separate small win, up to ~0.24 MiB raw, if all asset references and localized lookup aliases still resolve. |
| Packages | First candidates are `com.unity.modules.physics2d`, `unitywebrequestaudio`, `unitywebrequesttexture` and `unitywebrequestwww`. The source scan found no direct calls to their main APIs. Check the package dependency graph and serialized references, then compare player build reports. Keep 3D physics, Input System, URP, UI Toolkit, Newtonsoft JSON and the bundle web request module used by runtime code. Keep the test framework for test builds. Estimate 0 shipped MiB until a build shows otherwise. |

[Mac release settings](../../Assets/Editor/MacReleaseBuild.cs#L13) · [iOS release settings](../../Assets/Editor/IosReleaseBuild.cs#L46) · [Xcode packaging](../../.github/scripts/unity-macos.sh#L94) · [Linker preservation](../../Assets/link.xml) · [Runtime font lookup](../../Assets/Scripts/Assembly-CSharp/Ui/RuntimeUi.cs#L103) · [Package manifest](../../Packages/manifest.json) · [Bundle web loading](../../Assets/Scripts/Assembly-CSharp/Bundle.cs#L135) · [Unity IL2CPP options](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/build/il2cppcodegeneration)

## Implementation order

| Step | Estimated incremental saving | Acceptance |
| --- | --- | --- |
| 1. Strip iOS local symbols | 52.26 MiB unpacked, ~15 MiB IPA (measured on a copy) | Match UUID, dSYM and external symbols. Sideload a release build and load a level and its bundles. |
| 2. Re-encode the four large comics and uncompressed UI at current caps | 44.84 MiB Mac and 56.39 MiB iOS texture payload | Read back actual texture formats, dimensions and mip counts. Pass the per-texture gate and check cutscenes and wheel motion. |
| 3. Apply the remaining class-specific mip and format choices | 9.05 MiB Mac and 4.73 MiB iOS texture payload, net | Check alpha edges and gutters, both gameplay zoom endpoints, and target-native format support. Rebuild bundles with the player. |
| 4. Ship selected 4096 menu pages | Costs 24.00 MiB Mac and 12.00 MiB iOS over step 3 | Close-up HUD A/B at small and Retina sizes. Keep the 4096 override only when the page shows a visible benefit. |
| 5. Tune audio | ~0.86 MiB native payload, provisional | Pack the same clips with Unity. Compare sample counts, exact clip lengths, loop seams and one-shot expiry. |
| 6. Subset fonts with working fallback | Up to 9.02 MiB raw, conditional | Exercise all eight locales plus unseen CJK names and mod text. Compare embedded font bytes and a cold startup. |
| 7. Measure IL2CPP and package candidates | 0 MiB banked | One release build per candidate. Compare code and metadata, run named-binding and representative gameplay checks, and keep only measured wins. |
