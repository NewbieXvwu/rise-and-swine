# Migrate legacy animation and world-space text

Land both migrations after URP. Capture their reference results from the same post-URP player before changing either subsystem. Keep the animation and text cutovers in separate PRs so rendering and gameplay differences can be attributed to a single change. The inventories below use `main` at `5f10a66f` and Unity `6000.7.0b11`. Refresh affected locations after Phase H renames. [ProjectVersion.txt:1](../../ProjectSettings/ProjectVersion.txt#L1) · [Phase H](phase-h.md) · [Modding architecture](../architecture/modding.md#principles)

## Animation inventory

The [code inventory](animation-and-text/animation-code-locations.md) groups bound C# symbols and links every source position found by a temporary Roslyn pass using Unity's installed managed assemblies and Editor, macOS, iOS, Android and WebGL defines. It distinguishes Unity's types from Spine, `SpriteAnimation` and `AnimationHandler.AnimationState`. The 535 occurrences cover 252 distinct source lines in 45 files. The total includes type references, component lookups and multiple operations on the same line. Commands, queries and clip operations include the following.

| API | Occurrences |
|---|---|
| `Play()` / `Play(string)` | 36 / 38 |
| `CrossFade(string, float)` / `IsPlaying(string)` / `isPlaying` | 1 / 2 / 19 |
| `GetClip(string)` / `clip` / `this[string]` | 3 / 13 / 23 |
| `Sample()` / `Stop()` / `Rewind()` | 8 / 11 / 2 |
| `AddClip(AnimationClip, string)` / `playAutomatically` / `wrapMode` | 3 / 1 / 10 |
| `AnimationState.enabled` / `time` / `normalizedTime` / `speed` | 5 / 16 / 3 / 5 |
| `AnimationState.weight` / `length` / `clip` | 1 / 4 / 1 |
| `AnimationClip.length` / `name` / `AddEvent` | 10 / 13 / 1 |

There are zero gameplay calls to `Blend`, either queue method or state layer setters. Those operations are part of the requested modding API. `LevelManager`, `PartBox` and `RaceLevelButton` add clips at runtime. `ButtonAnimation` and `SliderButton` declare `[RequireComponent(typeof(Animation))]`. The writable `WPFMonoBehaviour.animation` property caches `GetComponent<Animation>()` and retries when the cached object compares equal to Unity null. `Effector` uses it after applying rigidbody velocity. Convert the cached field, getter and setter together, using the Phase H cache name if it has landed. [LevelManager.cs:1228](../../Assets/Scripts/Assembly-CSharp/LevelManager.cs#L1228) · [PartBox.cs:38](../../Assets/Scripts/Assembly-CSharp/PartBox.cs#L38) · [RaceLevelButton.cs:36](../../Assets/Scripts/Assembly-CSharp/RaceLevelButton.cs#L36) · [WPFMonoBehaviour.cs:7](../../Assets/Scripts/Assembly-CSharp/WPFMonoBehaviour.cs#L7) · [Effector.cs:113](../../Assets/Scripts/Assembly-CSharp/Effector.cs#L113)

The [component inventory](animation-and-text/animations.tsv) records owner paths, object IDs, default clips, ordered clip lists and serialized flags. It counts declarations in source assets. Instantiating a prefab can produce multiple live components.

| Serialized animation data | Inventory |
|---|---|
| Components | 285 in 129 prefabs and 69 in 15 scenes |
| Autoplay | 177 on and 177 off. 19 autoplay components have null default clips. |
| Enabled | 353 enabled and one disabled |
| Culling, update and physics | All 354 use `AlwaysAnimate`, normal update and `animatePhysics = false`. |
| Default clip and clip lists | 23 null defaults. 329 one-slot and 25 two-slot lists, with 20 null slots and 59 distinct non-null clip references. |
| Component object references | 26 references across eight assets, excluding GameObject component-list entries |
| Clips | 61 legacy and two already nonlegacy. Legacy clip wrap modes total 41 default, six once, 13 loop and one ping-pong. |

All components use the default serialized component wrap mode. The ping-pong clip is `CrossLinkPromoPulse`. A scan of 1,795 length-prefixed level payloads found no serialized `Animation` or `TextMesh` component declarations. Keep the component conversion focused on prefab and scene assets, and rerun the inventory when landing it. [CrossLinkPromoPulse.anim:56](../../Assets/AnimationClip/CrossLinkPromoPulse.anim#L56) · [ObjectData.cs:133](../../tools/namecheck/ObjectData.cs#L133) · [ObjectDeserializer.cs:30](../../Assets/Scripts/Assembly-CSharp/ObjectDeserializer.cs#L30)

There are two authored clip events, both with `RequireReceiver` and empty payloads. `CrossPromotionOverlayFadeOut` calls `DismissDialog` at 0.25 seconds. `StarLevelMapTransition` calls `LoadLevel` at 5.016667 seconds. `DisableAfterAnimation` adds `OnAnimFinished` at the clip's length on enable, modifying a potentially shared clip. Compare repeated enables and the callback's deactivation behavior before moving it to a per-instance completion registration. [CrossPromotionOverlayFadeOut.anim:89](../../Assets/AnimationClip/CrossPromotionOverlayFadeOut.anim#L89) · [StarLevelMapTransition.anim:463](../../Assets/AnimationClip/StarLevelMapTransition.anim#L463) · [DisableAfterAnimation.cs:5](../../Assets/Scripts/Assembly-CSharp/DisableAfterAnimation.cs#L5)

## Playback component

Publish `AnimationPlayback : MonoBehaviour` and a reference-type `PlaybackState` in `RiseAndSwine.Modding`. Keep clips as `UnityEngine.AnimationClip`. Use project-owned enums for stop scope, queue policy, wrap, clock and culling so the public signatures survive Unity's animation changes. Include the component and state in the existing SemVer API snapshot. The following declarations describe the public surface. [Modding architecture](../architecture/modding.md#i4-public-api-and-assemblies)

```csharp
// AnimationPlayback : MonoBehaviour
public AnimationClip? Clip { get; set; }
public bool PlayAutomatically { get; set; }
public PlaybackWrapMode WrapMode { get; set; }
public PlaybackClock Clock { get; set; }
public PlaybackCulling Culling { get; set; }
public bool AnimatePhysics { get; set; }
public bool IsPlaying { get; }
public PlaybackState? this[string name] { get; }
public AnimationClip? GetClip(string name);
public void AddClip(AnimationClip clip, string name,
    PlaybackWrapMode clipWrap = PlaybackWrapMode.Default);
public bool Play(PlaybackStopMode mode = PlaybackStopMode.SameLayer);
public bool Play(string name, PlaybackStopMode mode = PlaybackStopMode.SameLayer);
public bool IsPlayingClip(string name);
public void CrossFade(string name, float fadeLength = 0.3f,
    PlaybackStopMode mode = PlaybackStopMode.SameLayer);
public void Blend(string name, float targetWeight = 1f, float fadeLength = 0.3f);
public PlaybackState? PlayQueued(string name,
    PlaybackQueueMode queue = PlaybackQueueMode.CompleteOthers,
    PlaybackStopMode mode = PlaybackStopMode.SameLayer);
public PlaybackState? CrossFadeQueued(string name, float fadeLength = 0.3f,
    PlaybackQueueMode queue = PlaybackQueueMode.CompleteOthers,
    PlaybackStopMode mode = PlaybackStopMode.SameLayer);
public void Stop();
public void Stop(string name);
public void Rewind();
public void Rewind(string name);
public void Sample();
public event Action<PlaybackState, PlaybackEvent> EventFired;

// PlaybackState
public AnimationClip Clip { get; }
public string Name { get; }
public float Length { get; }
public float Time { get; set; }
public float NormalizedTime { get; set; }
public float Speed { get; set; }
public bool Enabled { get; set; }
public float Weight { get; set; }
public int Layer { get; set; }
public PlaybackWrapMode WrapMode { get; set; }

// PlaybackEvent, read-only clip event data
public string FunctionName { get; }
public float Time { get; }
public string StringParameter { get; }
public float FloatParameter { get; }
public int IntParameter { get; }
public UnityEngine.Object? ObjectParameter { get; }
```

`PlaybackStopMode` covers `SameLayer` and `All`. `PlaybackQueueMode` covers `CompleteOthers` and `PlayNow`. `PlaybackWrapMode` covers `Default`, `Once`, `Loop`, `PingPong` and `ClampForever`. `PlaybackClock` selects `Normal` or `Fixed`. `PlaybackCulling` covers `AlwaysAnimate` and `BasedOnRenderers`. Keep ordinary `MonoBehaviour.enabled` and the state-level `Enabled` distinct.

At first evaluation, bind a private `PlayableGraph` to a controller-free `Animator` on the converted owner through `AnimationPlayableOutput`. Disable root motion and IK. A clip uses `AnimationClipPlayable`, active inputs blend in `AnimationMixerPlayable`, and multiple active layers can use `AnimationLayerMixerPlayable`. Use `SetTime` and mixer input weights followed by `Evaluate(0f)` for synchronous sampling. For automatically advancing states, give one owner to the clock and avoid advancing the native playable a second time when the adapter controls its cursor. Keep the graph private and dispose of it with the owner. During conversion, detect existing or overlapping Animator ownership and qualify those bindings before sharing the hierarchy. Avoid writing a rest pose as a side effect of graph creation, rebuild or idle evaluation. [AnimationClipPlayable](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animations.AnimationClipPlayable.html) · [AnimationMixerPlayable.Create](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animations.AnimationMixerPlayable.Create.html) · [AnimationLayerMixerPlayable](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animations.AnimationLayerMixerPlayable.html) · [AnimationPlayableOutput.Create](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animations.AnimationPlayableOutput.Create.html)

| Legacy behavior | Adapter behavior and parity probe |
|---|---|
| Default clip, named play and queries | Store case-sensitive clip aliases, default, explicit per-clip wrap and one persistent state per alias. Keep serialized list ordering and preserve slots with no clip during conversion. `Play` resolves the requested state, applies the requested stop scope and keeps an already-playing cursor. A failed lookup returns failure and logs the missing name where appropriate. Queries read adapter state, including zero-speed states and clips finishing on the current tick. Compare autoplay and both inactive cases, including play earlier in the same frame as deactivation. |
| State time, speed and enable | Store a raw signed cursor and apply wrap only to its evaluated time. Expose normalized time based on duration. Negative speed supports a seek to the final frame before playing backwards. Zero speed and disabled states stop cursor advancement. Keep a paused, enabled state distinct from a disabled state, and use `Weight` to control its contribution. `UnscaledAnimation` reads a cursor beyond the clip end. |
| Wrap modes | Resolve `Default` using legacy state, component and recorded clip values, including component changes after `Play`. Confirm default precedence in the pilot. For `Once`, apply the terminal pose and events, then stop and rewind at the native boundary. Use modulo for `Loop`, reflected modulo for `PingPong`, and the terminal pose with active state for `ClampForever`. Measure both endpoint samples and ensure the underlying playable does not independently wrap a clamped endpoint. |
| Cross-fade, blend and layers | Start a fade from the current weights and advance it in the playback clock. `CrossFade` fades out clips in the selected scope. `Blend` changes only its target's weight. Handle zero duration and interrupted fades. Compare the only game fade in `AnimationHandler`, plus overlapping and partial clip curves. The legacy engine distributes weights per curve by layer, so mixer weights alone cannot guarantee identical output for arbitrary layer combinations and unbound curves. |
| Queues | Use a separate state instance for each request, including requests for the same named clip. `PlayNow` starts immediately. `CompleteOthers` waits on active playback. Probe overlap of queued cross-fades, looping and paused blockers, cancellation by stop scope, and lifetime of the returned handle. Document when a transient handle ceases to be valid. |
| Stop, rewind and sample | Stop deactivates and resets the cursor. Rewind changes time to zero without enabling playback. Sample synchronously evaluates the requested times, enabled states and weights at zero delta, preserving the sampled pose for immediate callers. Probe event advancement separately and keep a sampled, stopped button's pose. `ButtonAnimation`, `CompactEpisodeSelector` and `TutorialBook` exercise these sequences. |
| Events | Use one event source. Qualify native Animator delivery first if playback can advance the graph with native interval semantics. If manually seeking with `SetTime` changes delivery, disable native firing and dispatch from a cursor over ordered clip events. Compare ordering, exact boundary keys, reverse and loop crossings, discrete seeks, fade weights and reentrant handlers. Preserve the existing receiver names until their asset bindings migrate with them. Route the shipped callbacks explicitly and expose the typed event to mods. The native `isFiredByLegacy` flag and `AnimationState` identity cannot be reproduced. |
| Culling and physics | Shipped components use `AlwaysAnimate`. For renderer-based culling, measure legacy visibility and resume behavior before mapping to Animator culling or a visibility gate. Fixed evaluation and `animatePhysics` are separate controls. Fixed evaluation selects the phase, while physics synchronization also affects contact velocities with kinematic bodies. Qualify those combinations with a moving-body fixture and preserve vanilla's exact phase. Native culling and support for arbitrary mod-authored physics rigs have to be documented based on those results. |

[Animation.Play](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animation.Play.html) · [CrossFade](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animation.CrossFade.html) · [Blend](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animation.Blend.html) · [CrossFadeQueued](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animation.CrossFadeQueued.html) · [State weights](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationState-weight.html) · [WrapMode](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/WrapMode.html) · [SetTime](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Playables.PlayableExtensions.SetTime.html) · [Graph evaluation](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Playables.PlayableGraph.Evaluate.html) · [AnimationEvent](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationEvent.html) · [Animator physics sync](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Animator-animatePhysics.html)

### Physics-sensitive sampling and animation bindings

`Bird.FixedUpdate` calls `JumpToSlingshot`, which enables the named state, sets its time and weight, samples the root position, disables the state, then reads and rewrites the position for the level's slingshot. The clip moves three bird rigidbodies and four associated colliders across the blue, red and yellow prefabs. Preserve the synchronous write, the call phase and the exact math order. An idle graph evaluation must leave the retargeted position intact. Record the root bits immediately after sample, the resulting pose before physics, the `Aim` transition tick and the subsequent strict rigidbody hash. If Playables differs at this particular sample boundary, test the documented single-clip `AnimationClip.SampleAnimation` path as an internal candidate and adopt it only if the same comparison passes. UI colliders attached to animated buttons and book pages also need a hit-region smoke test. [Bird.cs:167](../../Assets/Scripts/Assembly-CSharp/Bird.cs#L167) · [Bird.cs:283](../../Assets/Scripts/Assembly-CSharp/Bird.cs#L283) · [JumpToSlingshot.anim:17](../../Assets/AnimationClip/JumpToSlingshot.anim#L17) · [Bird_Blue.prefab:5624](../../Assets/Prefab/Bird_Blue.prefab#L5624) · [Bird_Red.prefab:8085](../../Assets/Prefab/Bird_Red.prefab#L8085) · [Bird_Yellow.prefab:5198](../../Assets/Prefab/Bird_Yellow.prefab#L5198) · [AnimationClip.SampleAnimation](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationClip.SampleAnimation.html)

`EpisodeThreeStarStamp` has a float curve bound to `UnityEngine.Animation.m_Enabled` at the root. Capture it before reimport, rebind to `AnimationPlayback.m_Enabled` at the same path and evaluate the clip. If the Animator pathway cannot write that property, reproduce the enable at the measured sample boundary. Include script fields such as `ScreenPlacement.relativePosition` and `AnimateColor.color.a`, material colors and renderer enable curves in the same binding comparison. Use `AnimationUtility` to compare paths, binding types, keys and events and check that each resolves on the converted owner. Store legacy clip wrap before setting `AnimationClip.legacy = false`, because `AnimationClip.wrapMode` is a legacy-only setting. [EpisodeThreeStarStamp.anim:44](../../Assets/AnimationClip/EpisodeThreeStarStamp.anim#L44) · [AnimationUtility.GetCurveBindings](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationUtility.GetCurveBindings.html) · [AnimationUtility.GetAnimationEvents](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationUtility.GetAnimationEvents.html) · [AnimationClip.wrapMode](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AnimationClip-wrapMode.html)

## World-space text

The [TextMesh code inventory](animation-and-text/text-code-locations.md) contains 697 occurrences on 479 distinct lines across 86 files. The [component inventory](animation-and-text/texts.tsv) contains 1,332 declarations, including 1,212 in 95 prefabs and 120 in eight scenes. Every component has one MeshRenderer material and a CC Battle Cry font reference. The main `Assets/Font` font accounts for 1,184 and the localization copy for 148. Both import at 64 points, and every serialized `fontSize` inherits the imported size. The material counts are 874 `Font Material`, 258 `FontBlack`, 146 `ccbattlecryregular`, 16 `LeaderboardFontWhite`, 14 `LeaderboardFontShadow`, 12 `LeaderboardFontDarkYellow`, four `FontGreen`, three each for `PartCounterText` and `LeaderboardFontYellow`, and two `ccbattlecryregular_0`. There are 171 serialized references to TextMesh across 38 assets, excluding GameObject component-list entries. Rebind all 171 source edges that survive the post-URP inventory refresh. The clip scan found zero direct TextMesh curves. [Font importer:6](../../Assets/Font/CCBattleCryRegular.otf.meta#L6) · [PartCounterText.mat:19](../../Assets/Material/PartCounterText.mat#L19)

The TSV text column escapes backslashes, tabs and line breaks so each component occupies one line.

### Renderer and generator

Use three-dimensional `TMPro.TextMeshPro` in uGUI 2.7 with the standard TMP generator. It renders through `MeshRenderer`, participates in the game's sprite sorting, carries sorting values to generated fallback submeshes and supports static SDF atlases. Unity 6.7's Advanced Text Generator is an experimental generator available on the same component. It adds shaping and bidirectional layout, requires dynamic font assets and has incomplete TMP feature coverage. Vanilla's eight locales fit the standard generator. Selecting it preserves the static atlas path and reduces variables in the E6 comparison. Keep ATG available for a separate future qualification through its per-component setting. The game already has a UI Toolkit font path for newer screens. [Packages/manifest.json:4](../../Packages/manifest.json#L4) · [RuntimeUi.cs:4](../../Assets/Scripts/Assembly-CSharp/Ui/RuntimeUi.cs#L4) · [TMP settings](https://docs.unity3d.com/Packages/com.unity.ugui@2.7/manual/TextMeshPro/Settings.html) · [ATG font requirements](https://docs.unity3d.com/Packages/com.unity.ugui@2.7/manual/TextMeshPro/FontAssetsMigration.html)

### Editor conversion

1. Capture source component IDs and inbound property references while the old C# field types still load. Include arrays, cross-asset references and prefab overrides. Record each owner path, transform, existing renderer, font, component and material color, depth offset, anchor, alignment, line spacing, and sorting. Resolve assets with stable editor IDs. Process base prefabs before variants, instances and scenes.
2. Replace the component on the same owner where possible and preserve the renderer and transform references that consumers or curves use. TMP needs a `RectTransform` and mesh geometry. If Unity changes a Transform ID during conversion, rebind any references to it as well. Restore layer, local transforms and active state, plus renderer settings, depth test and render queue. Use TMP's sorting properties so text and sprite submeshes inherit `Default` or `Popup` and the original sorting order, including exceptional orders like 101 and 102. Preserve `offsetZ` through equivalent text geometry or an isolated render offset without moving dependent children. [TagManager.asset:70](../../ProjectSettings/TagManager.asset#L70) · [PrefabUtility.LoadPrefabContents](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/PrefabUtility.LoadPrefabContents.html) · [RectTransform](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/RectTransform.html)
3. Derive the initial world size from `effectiveLegacyFontSize * characterSize`. For each face, calibrate the TMP conversion coefficient against visible glyph heights and advances at a fixed font size. TMP 3D scales face metrics by `fontSize / face.pointSize * face.scale` and an orthographic factor of `1` or `0.1`. Measure local bounds and baseline positions with `ForceMeshUpdate` and exclude SDF padding from the visible fit. Convert legacy line spacing from measured baseline advances. Keep the nine-way block anchor separate from per-line alignment, and preserve manual wrapping and line breaks with auto-fit and automatic wrapping disabled initially. Carry the locale size and line spacing multipliers forward, including the existing notification order. [TextSharpener.cs:4](../../Assets/Scripts/Assembly-CSharp/Desktop/TextSharpener.cs#L4) · [TextMeshLocale.cs:20](../../Assets/Scripts/Assembly-CSharp/TextMeshLocale.cs#L20) · [TextMeshHelper.cs:38](../../Assets/Scripts/Assembly-CSharp/TextMeshHelper.cs#L38) · [RefreshLocalizer.cs:55](../../Assets/Scripts/Assembly-CSharp/RefreshLocalizer.cs#L55)
4. Map the effective tint, alpha and depth behavior to URP-compatible SDF material presets. Convert runtime `[snout]` and other icon tags and their atlas regions to named TMP sprite tags, matching size, advance, baseline and tint. Initially retain explicit shadow children and their runtime text updates. Move compatible pairs to SDF outline or underlay after confirming draw order, offsets and the code that names each child. Apply new typed references through `SerializedObject` and save changes through the Editor. Compare the captured reference map to the saved objects, and report each unresolved property or override with its source. [TextMeshLocaleShader.cs:5](../../Assets/Scripts/Assembly-CSharp/TextMeshLocaleShader.cs#L5) · [TextMeshSpriteIcons.cs:42](../../Assets/Scripts/Assembly-CSharp/TextMeshSpriteIcons.cs#L42) · [CreditsCluster.cs:26](../../Assets/Scripts/Assembly-CSharp/CreditsCluster.cs#L26) · [LevelComplete.cs:866](../../Assets/Scripts/Assembly-CSharp/LevelComplete.cs#L866) · [TMP sprite tags](https://docs.unity3d.com/Packages/com.unity.ugui@2.7/manual/TextMeshPro/RichTextSprite.html)

### Font assets

Use CC Battle Cry for English and the two Chinese locales, and Angry Birds for French, Italian, German, Spanish and Japanese, following `localization_data.bytes`. Each CJK locale gets its own first fallback to preserve regional Han forms. Use ZCOOL KuaiLe for Simplified Chinese, LXGW Marker Gothic for Traditional Chinese, and Mochiy Pop P One for Japanese. The corresponding font character maps cover all 685, 695 and 465 distinct non-whitespace code points above U+00FF in their respective vanilla translation entries. Include English fallback entries, preset labels, punctuation, casing, numeric formatting and language names when generating the actual display glyph sets. [localization_data.bytes:30](../../Assets/Resources/localization/localization_data.bytes#L30) · [Localizer.cs:218](../../Assets/Scripts/Assembly-CSharp/Localizer.cs#L218) · [CjkFontFallback.cs:16](../../Assets/Scripts/Assembly-CSharp/CjkFontFallback.cs#L16)

Bake static SDF atlases for shipped strings. Start with 1024×1024 Latin pages and 2048×2048 CJK pages at 40–48 sample points, choosing padding from the largest required outline or underlay. Confirm packing and readable stroke detail in the mobile captures. One 2048×2048 Alpha8 page is about 4 MiB before mipmaps. Record imported texture formats and actual resident memory before growing or splitting pages. Load fallbacks by active locale. For player names and mod text, use a bounded dynamic fallback from the appropriate bundled source, followed by existing locale-specific OS fallbacks where needed. Keep that dynamic coverage separate from the vanilla screenshot baseline so OS glyph choices cannot change a shipped translation's appearance. [TMP font fallback](https://docs.unity3d.com/Packages/com.unity.ugui@2.7/manual/TextMeshPro/FontAssetsFallback.html) · [Dynamic font assets](https://docs.unity3d.com/Packages/com.unity.ugui@2.7/manual/TextMeshPro/FontAssetsDynamicFonts.html)

## Implementation PRs and acceptance

| PR | Scope | Evidence for merge |
|---|---|---|
| A1. Playback pilot | Add the component, Playables backend and minimal Editor converter. Cover a normal clip, the game cross-fade, manual UI sampling, the two authored events, the dynamic completion case and all three bird variants. Use isolated test copies where a clip is shared with unmigrated owners. | Old and new playback traces for state and timing, event ordering and interruption. Exact bird sample and strict replay hashes. E6 captures at matching frame boundaries. |
| A2. Animation cutover | Convert components and all users of each shared clip together. Update cached lookups, serialized fields and runtime additions. Apply the bulk legacy flag change, rebind curves, preserve callback names and rebuild bundles. Keep existing nonlegacy clips on their current playback path. | Compare clip and component inventories, run the established strict replay and the focused bird replay, and inspect E6 coverage for selectors, menus, map transitions and rewards. Smoke-test rebuilt bundles in the packaged macOS player and compile the iOS target. |
| T1. Text pilot | Add the font presets and converter. Migrate sample main-menu text, in-game counters, CJK tooltips, a depth-tested leaderboard label and a currency icon. | E6 pairs show anchor, baseline, tint, clipping, sorting, depth and hit-region parity. Check all eight locales and both ordinary and high-density captures. Approve intended SDF glyph-edge differences explicitly. |
| T2. Text cutover | Convert remaining components and references. Keep runtime wrap, tag translation and locale refresh. Retire `TextSharpener`, its bootstrap and settings UI once every shipped TextMesh is migrated. Treat the previous `rs_gfx_sharp_text` save key as obsolete while preserving existing settings loading. | E6 screenshot diffs include CJK variants, long runtime names, multiline text, overlays, icon placement and shadows. Verify no missing mapped references and smoke-test resolution changes, locale switches and a packaged player with rebuilt bundles. |

Use `python3 -I tools/check.py` and the existing maintainer Unity integration checks for implementation PRs. The checked-in strict replay compares exact rigidbody bits, step counts and outcomes on the same Unity version and architecture. Its current reference covers 142 levels and 314 blueprints across episodes 1–3, with 120 steps by default and known divergence beyond that subset. Capture a focused deterministic scenario long enough to reach `JumpToSlingshot` before the cutover and use the same player loop, timestep, backend, bundle data and seed for both sides. Diagnose the first divergent sample before comparing longer runs. E6 tooling is absent at this revision. Run screenshot acceptance against its post-URP baseline once available, with matching camera, input state, resolution, locale and capture tick. [Physics replay contract](../../tools/physics-replay/README.md#replay-contract) · [Known replay divergence](../../tools/physics-replay/README.md#what-caused-the-first-strict-mismatch) · [Local Unity checks](../../tools/ci/local-unity-check.sh) · [TextSharpener registration](../../Assets/Scripts/Assembly-CSharp/Desktop/DesktopGraphicsPipeline.cs#L57) · [Graphics option](../../Assets/Scripts/Assembly-CSharp/Desktop/GraphicsOptions.cs#L205)
