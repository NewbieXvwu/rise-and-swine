# Third-party code and Unity CI research

Repository snapshot [`bddebaa5`](https://github.com/NewbieXvwu/rise-and-swine/tree/bddebaa5). The Editor version is `6000.7.0b11` (`9a8d8be46479`), from `ProjectSettings/ProjectVersion.txt:1–2`. Release, licensing, and cache information was checked on 2026-11-30. The Unity Editor was never opened.

## Spine

This section records the original runtime and asset inventory from the snapshot above. The [completed bake](../../.agents/notes/implemented/architecture/2026-11-30-bake-spine-to-native.md) removed that runtime, SharpJson and the legacy import assets.

### Matching upstream release

Use upstream tag **`3.4.02`**, commit **`ef5013143178918ddfc7cabfbddeae7aec7cf84e`** (2016-10-13), as the source reference. The tag applies to both `spine-csharp` and `spine-unity`. A Roslyn comparison found an upstream match for all 101 surviving named types, including nested types, in the game's `Spine` and `Spine.Unity` source. Their declared method names and arities, constructor arities, and property names agreed after accounting for overloads declared in conditional branches. Two core types from the upstream snapshot, `SkeletonBounds` and its companion `Polygon`, are absent locally. This identifies the release family and the matching public tag. The original build has no surviving runtime revision stamp that pins a byte-for-byte source checkout. [Tag and commit](https://github.com/EsotericSoftware/spine-runtimes/tree/ef5013143178918ddfc7cabfbddeae7aec7cf84e) · [Unity integration](https://github.com/EsotericSoftware/spine-runtimes/tree/3.4.02/spine-unity/Assets/spine-unity)

- **Export evidence.** `Assets/TextAsset/` contained 34 JSON skeletons stored as `.bytes`. There are 31 at `3.4.02` (for example, `Cake.bytes:1` and `Loot_Box.bytes:1`), one at `3.3.07` (`Loot_Box_Scrap.bytes:1`), one at `3.1.03` (`EpicWow.bytes:1`), and one at `3.1.02` (`Hidden_Loot.bytes:1`). The version is at `skeleton.spine`. The 12 companion `*.atlas.bytes` files, for example `Loot_Box.atlas.bytes:1–6`, contain texture and region metadata. The atlas has its own text format and carries no Spine editor version. The audited snapshot had 37 files under `Assets/Prefab/` with the direct `SkeletonAnimation` script GUID (`Assets/Scripts/Assembly-CSharp/Spine/Unity/SkeletonAnimation.cs.meta:2`). `RealtimeSkeletonAnimation` also derives from that component and uses `GameTime.RealTimeDelta` (`Assets/Scripts/Assembly-CSharp/RealtimeSkeletonAnimation.cs:3–7`).
- **Runtime evidence.** Local `Assets/Scripts/Assembly-CSharp/Spine/SkeletonJson.cs:37–58,316–323,718–782` reads the export version as metadata, aliases `skinnedmesh` and `weightedmesh` to `mesh`, and parses linked meshes, path constraints and `deform` with the legacy layout. `SkeletonBinary.cs:38–61` reads the version from the binary header. The local JSON bridge and the tag both use SharpJson with `parseNumbersAsFloat = true`. A standalone .NET reader loaded all 34 exports with both versions of the core. The reported versions, bone/slot/skin/animation counts, and animation names and durations matched. The reader used a minimal attachment loader, so this comparison covered skeleton parsing and animation metadata. [Tagged SkeletonJson](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/spine-csharp/src/SkeletonJson.cs#L90) · [Tagged SkeletonBinary](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/spine-csharp/src/SkeletonBinary.cs#L106) · [Tagged SharpJson bridge](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/spine-csharp/src/Json.cs#L38)
- **Git history distinguishes the integration from an editor export label.** The tagged reader still descends from the June 2016 3.3 update. The Unity renderer includes the July mesh generator work, the July component interfaces, and the September submesh-cache layout. The subsequent 3.5 update changes bone transform inheritance, and its reader still recognizes some old aliases. Those aliases alone cannot distinguish the releases. [3.3 merge](https://github.com/EsotericSoftware/spine-runtimes/commit/1c1936532) · [Unity component interfaces](https://github.com/EsotericSoftware/spine-runtimes/commit/e23bec8dd) · [Submesh-cache change](https://github.com/EsotericSoftware/spine-runtimes/commit/9da5512b7) · [3.5 update](https://github.com/EsotericSoftware/spine-runtimes/commit/36000e3c5)

### Differences and replacement risk

The core comparison found no need for a Rovio-specific skeleton format. The local bridge places SharpJson in separate files, whereas the tag bundles it with `Spine.Json`. The Unity integration has observable differences. For example, the local `SkeletonDataAsset` requires an atlas and suppresses missing-data and parse-exception logs that the upstream version emits. The imported source already has those differences, so Git history cannot distinguish Rovio changes from platform compilation and decompilation. The fork's own changes are traceable. It changed the renderer's material identity comparisons to `GetEntityId()` for current Unity, removed unreachable runtime files, and kept the mesh-cache extension used by live code. Local anchors are `Assets/Scripts/Assembly-CSharp/Spine/Unity/SkeletonDataAsset.cs:23–93` and `SkeletonRenderer.cs:218,387` in that directory. [Upstream SkeletonDataAsset](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/spine-unity/Assets/spine-unity/Asset%20Types/SkeletonDataAsset.cs#L64) · [Unity API update](https://github.com/NewbieXvwu/rise-and-swine/commit/3938e6f4) · [Pruning](https://github.com/NewbieXvwu/rise-and-swine/commit/8ffaa705) · [Mesh extension](https://github.com/NewbieXvwu/rise-and-swine/commit/07f0b920)

A same-version import should carry forward the existing `.meta` GUIDs and the serialized field layouts of live components and assets. Keep the game-owned real-time subclass. Review the narrow Unity API and behaviour differences against the tag before replacing files. Verify the content that uses Spine, especially animated chapter entries, the loot box and the crafting screen, with their real atlas materials. The standalone parser comparison does not establish mesh generation, blend mode, timing, or rendering equivalence. The tag predates Unity 6 and may need a small compatibility patch. Preserve any patch as an explicit diff from the pinned source.

### Licensing

The tag ships **Spine Runtimes Software License v2.5** in the repository root and in both runtime subtrees. Its default grant is **“solely for personal or internal use”**, and it says **“Redistributions in binary or source form must include this license and terms.”** It also conditions adaptation and developing new applications on written permission and points to the editor agreement. The notice requirement by itself does not give the fork an open-source grant. [Tagged v2.5 license](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/LICENSE#L7-L16)

Esoteric's current runtime agreement, dated 2026-11-14, says **“each user of the Products obtains their own Spine Editor license”** and provides an exception for a licensed integrator who complies with the editor agreement's Section 2. That exception can cover players of a properly integrated game, subject to the notice, integration and product restrictions. Section 2.3 requires a downstream editor license where the recipient needs to integrate the runtime or modify a product containing it. The public source/modding fork therefore needs either licensing terms that cover downstream modifiers or written permission covering that distribution model. A licensed maintainer can have a path to distribute a game to ordinary players without individual player licenses. Keep third-party notices separate from any project-wide license grant, and resolve the grant that applies to the historical tag and this integration before vendoring it. [Current runtime agreement](https://esotericsoftware.com/spine-runtimes-license) · [Spine Editor Agreement §2](https://esotericsoftware.com/spine-editor-license#2-Spine-Runtimes)

### Modern runtime compatibility

Current spine-unity **4.3** requires 4.3 exports. Esoteric explicitly says it cannot read JSON or binary exports from 4.2 or earlier. A newer major/minor can also accept old JSON syntactically while changing transform, timeline or skin semantics. The supported bulk conversion route is to obtain the original `.spine` projects or import each exported skeleton into its matching Spine editor version, save a project, then open and re-export with the target version. Rebuild or validate atlas metadata and materials alongside that conversion. Importing exports without nonessential data can lose authoring information, and a version-string edit does not convert attachment or timeline layouts. [Version synchronization and recovery](https://esotericsoftware.com/spine-versioning#Synchronizing-versions) · [4.3 upgrade guidance](https://esotericsoftware.com/spine-unity-installation#Updating-the-spine-unity-Runtime)

A modern release provides current Unity APIs and tooling and a maintained URP shaders package for Spine materials, including dedicated lit and unlit options. That gives a supported rendering path and a candidate for the Unity 7 transition. The published spine-unity matrix currently lists 4.3 through **Unity 6000.4**, so compatibility with **6000.7.0b11 or 7000.0.0a22** still needs verification. In this project a narrow migration of `Assets/Shader/SpineSkeleton.shader:1` and its materials can deliver URP rendering while retaining the current animation runtime and exports. [Supported Unity versions and URP package](https://esotericsoftware.com/spine-unity-installation) · [URP rendering options](https://esotericsoftware.com/spine-unity-rendering#URP-Shaders-Extension-Package) · [Unity 7 render pipeline roadmap](https://unity.com/topics/the-path-to-a-single-render-pipeline-in-unity-7)

## E2D terrain and MentalTools

**E2D** comes from Ondřej Mocný (forum handle `hardwire`), whose 2011 Charles University thesis is *Tools for Generating and Editing 2D Terrain*. The author released the free tool as **E2D v1.0.0**, for Unity 3.4. The manual names `e2dTerrain` and `e2dTerrainGenerator` and describes the package as containing scripts. The thesis archive contains the author’s 2011 Unity package. Its `Assets/e2d/VERSION.txt` is `1.0.0`, and its source has the same terrain types and entry points. The 26 local `e2d*.cs` files are an adaptation of that lineage. For example, the archived `Assets/e2d/e2dTerrain.cs` creates and rebuilds a grass mesh, while the game snapshot uses a `NoCollider` flag and ships no grass mesh class. The exact revision or patch set imported into the game and the suggested Asset Store listing title remain unverified. Local `Assets/Scripts/Assembly-CSharp/e2dTerrain.cs:56–73,217` builds or rebuilds terrain meshes, and `Assets/Scripts/Assembly-CSharp/LevelLoader.cs:224,282,348` loads terrain meshes and computes fill UVs. [Thesis record](https://dspace.cuni.cz/handle/20.500.11956/49483) · [Author's original release](https://discussions.unity.com/t/e2d-free-2d-terrain-editor-and-generator/451920) · [Original manual, mirrored](https://manualzz.com/doc/6546382/e2d-v1.0.0-game-development-tool-user-manual)

The original author-hosted download returned HTTP 502. The Charles University archive download worked and includes source, `VERSION.txt`, and `Assets/e2d/LICENSE.txt`. The license matches SPDX `Zlib`, with Ondrej Mocny’s 2011 copyright. It permits commercial use, alteration and redistribution, requires marking altered source and retaining the notice, and prohibits misrepresenting origin. Bring the original notice along with the assembly move and mark the shipped sources as modified. Preserve the original source credits, including the triangulator’s attribution. [Download the original source package](https://dspace.cuni.cz/bitstream/handle/20.500.11956/49483/DPPR_0_0__0_282870_0_104790.unitypackage?sequence=4&isAllowed=y) · [SPDX Zlib text](https://spdx.org/licenses/Zlib.html) · [Author’s terms reply](https://discussions.unity.com/t/e2d-free-2d-terrain-editor-and-generator/451920/22)

Move the 26 source files and their existing `.meta` sidecars into one auto-referenced runtime asmdef beneath `Assets/Scripts/`. Keep namespace, types, serialized names, math, flags and assets intact. A Roslyn source scan found no references from those files to the rest of the game's C# source. `LevelLoader` is a direct consumer. Review any serialized type identities and the assembly entry in `Assets/link.xml` before lifting the Unity assembly boundary, then check representative loader meshes and colliders with the existing physics replay. Unity will continue to resolve MonoScripts by their existing GUIDs when the files move.

**MentalTools** has four Bézier-related types plus support code such as `MeshTool` and `MentalMath`. `LitArea.prefab:45,61` references the two components by GUID. `Assets/Scripts/Assembly-CSharp/MentalTools/BezierCurve.cs:34–40` and `BezierMesh.cs:8–41` in the same directory create the area mesh and optional border. The current level-load route invokes it from `LevelLoader.cs:203–218`. The initial import contains the namespace and component bodies without an author or a license notice. Searches of the exact namespace, method names, and Asset Store terminology did not produce an attributable upstream package or license. Its name alone does not establish a publisher or Rovio authorship. Keep this code read-only while its provenance is unresolved. [Repository origin](https://github.com/NewbieXvwu/rise-and-swine/tree/3e40d923/Assets/Scripts/Assembly-CSharp/MentalTools)

## JSON consolidation

A throwaway Roslyn program under `/tmp` parsed tracked project source, resolved symbols and candidate symbols, and excluded the libraries' own nodes, comments and using directives. The inventory below covers the checked-in source with its default preprocessing, including definitions available to the scanner even though Unity assemblies were not started. Paths in the table are relative to `Assets/Scripts/Assembly-CSharp/`.

| Library | External use sites |
| --- | --- |
| MiniJSON decode | `GameConfigurationManager.cs:32`, `SecureJsonManager.cs:15`, `DailyChallengeProgram.cs:115,139`, `LootCrateRewards.cs:47`, `VirtualCatalogManager.cs:29`, `CakeRace/CakeRaceReplay.cs:26` |
| MiniJSON encode | `SecureJsonManager.cs:21` |
| Pathfinding.JsonFx | `BuildCustomizationLoader.cs:106` reads the typed `BuildConfiguration`. `IapManager.cs:399–428` reads an array of product bundle items and expects actual strings for item type and count. |
| SharpJson | `Spine/Json.cs:8–13` constructs `JsonDecoder` with float parsing. The tagged upstream source carries the same bridge and parser. |

Newtonsoft is already a direct dependency at version `3.2.2` in `Packages/manifest.json:21` and `Packages/packages-lock.json:24–29`. `Assets/Scripts/Assembly-CSharp/PlayFabRest.cs:1–13` uses it directly. Use per-reader settings, including `DateParseHandling.None`, so date-looking strings keep their original type. [JsonTextReader](https://www.newtonsoft.com/json/help/html/T_Newtonsoft_Json_JsonTextReader.htm)

1. **MiniJSON.** At the compatibility boundary, build a default `new Hashtable()` and `ArrayList` recursively, and insert each property in input order via the indexer, including duplicate-key overwrites. MiniJSON uses that exact construction and boxes every numeric token as `double`. Its `double.Parse(string)` and `Convert.ToString(double)` use current culture. Newtonsoft's JSON-number tokenizer is invariant, and setting its `Culture` alone does not reproduce MiniJSON's use of raw numeric lexemes. Use a streaming reader to retain property events, including duplicates. If the supported inputs need current-culture number behaviour, capture the raw token text and pass it to the existing conversion at that boundary. Retain the legacy reader until parity is established, including permissive syntax that Newtonsoft may reject. For example, the current parser treats `1.25` as `125` under de-DE, while reading it as `1.25` under en-US. For the `SecureJsonManager` decode/re-encode path, also preserve the downstream document's types, enumeration order, numeric values and accepted shape. The legacy encoder escapes non-ASCII characters and formats numbers in the current culture. Test that end-to-end path with `rawAppConfig.bytes`, rather than treating ordinary string output as a proxy for its behaviour. See `Assets/Scripts/Assembly-CSharp-firstpass/MiniJSON.cs:67–147,256–264,380–401,500–549`.
2. **Loot and catalog ordering.** `LootCrateRewards.Slot.FromHashtable` walks `Hashtable.Keys` and accumulates thresholds. For a fixed random draw, changing the order can change the selected reward even when the probabilities are unchanged. `VirtualCatalogManager.GetProductRewardsAsBundleItems` enumerates the actual table, filters enum names, parses string counts and emits items in that order. Match the old and new ordered threshold lists and bundle arrays on the same Unity runtime and locale. A default Hashtable with the same hash comparer, growth policy and insertion sequence preserves that runtime's ordering. Its enumeration is an implementation detail, so do not bake a cross-runtime order or substitute a dictionary, sorted keys, or JSON input order at the consumer. See `LootCrateRewards.cs:336–365,380–415` and `VirtualCatalogManager.cs:145–172`.
3. **JsonFx.** Use a typed Newtonsoft read for `BuildConfiguration` and verify real field defaults, booleans, and any string coercions against `Assets/Resources/gameconfig.bytes`. Use an array plus explicit string-token checks for live IAP records if that path survives the planned IAP removal. JsonFx's untyped numbers are invariant and include `int`, `long` or `double` depending on token form and length, with special decimal handling for a typed destination. Avoid switching an `as string` to a conversion that silently starts accepting numbers. Delete JsonFx after both call sites are migrated or removed. See `Assets/Scripts/Pathfinding.JsonFx/JsonReader.cs:543–600`.
4. **SharpJson and XML.** Leave the licensed upstream Spine parser inside a same-version upstream import. This drops the fork's separate SharpJson copy without editing the vendor parser. If a supported parser swap is made later, its object shape is `Dictionary<string, object>` and `List<object>`, its numeric type is invariant `float`, and direct casts in `SkeletonJson` rely on it. Compare parsed pose/animation data before adopting a replacement. Preserve `WPFPrefs`'s independent `XmlSerializer` paths for ghosts, contraptions and blueprint TextAssets. Keep the XML element/attribute names, integer `partType`, UTF-8, filename hash and encryption envelope. Existing encrypted and plain fixtures cover the contraption read and write path. See `Assets/Scripts/Assembly-CSharp/SharpJson/Lexer.cs:162–181`, `WPFPrefs.cs:21–125`, `ContraptionDataset.cs:31–50` and `Assets/Tests/SaveCompat/SaveCompatContraptionTests.cs:19–76`.

## Continuous integration plan for GOAL §5.1

### Queue and machine allocation

Keep PR checks split as they are today. The hosted Linux `Checks` workflow runs `tools/check.py`, Roslyn's self-test, workflow lint and a reachability report without using Unity (`.github/workflows/checks.yml:3–59`). The Mac integration worktree remains the per-PR Unity gate and reports `local-unity-tests` (`tools/ci/local-unity-check.sh:7–17,43–86`). Trigger the new Linux workflow on a push to `main` that changes Unity inputs and by manual dispatch. It has no schedule and publishes build artifacts and test reports. Leave release publishing to the macOS and iOS workflows.

Use the existing repository-wide group **`macos-release`** with **`queue: max`** on all three workflow entry points. Today the macOS and iOS files share the group but use the default queue with a single pending run, so a new arrival can cancel a waiting release. GitHub.com added queueing in May 2026. The larger queue permits one running workflow and up to 100 pending workflows, runs in order of waiting for the group, and rejects overflow. It is compatible with `cancel-in-progress: false`; omitting the field also leaves running jobs alone. Order is based on queue arrival, not commit order. Keep the iOS workflow's successful macOS completion trigger and its checkout of the original `head_sha`. The new Linux job can wait behind releases, and vice versa. Use the group at one level per workflow to avoid a child waiting for a lock already held by its parent. See `.github/workflows/macos-release.yml:3–24` and `.github/workflows/ios-release.yml:3–34`. The repo's pinned actionlint 1.7.12 rejects the new field. Upgrade to a release that accepts it when available or ignore only the exact unknown-`queue` diagnostic. [GitHub concurrency semantics](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/control-workflow-concurrency) · [Actionlint issue](https://github.com/rhysd/actionlint/issues/657)

The November 2026 Unity Editor Software Terms §2.8 allow a primary and secondary installation for a single person, but limit a seat to **one computer in use at any given time**. The Actions group serializes CI only. With a single Personal seat, the maintainer's integration Editor, including a resident batch Editor, must be stopped while CI uses the seat. Use a protected environment with maintainer release of the seat where local use could overlap, or keep the local Editor closed by default and arrange explicit handoff. The licensing service may accept or reject a second activation depending on machine allocations and session state. Either way, a collision is an infrastructure failure, and licensing is not a scheduler. Unity's separate Build Server offering does not support Personal. [Current Unity Editor Software Terms §§2.5, 2.8](https://unity.com/legal/editor-terms-of-service/software) · [Unity's November clarification](https://discussions.unity.com/t/new-unity-editor-software-terms-changes-nov-17-2026/1742352)

### Linux Editor provisioning and Personal activation

Use the standalone **Unity CLI** to install the regular Linux x86-64 Editor, then launch its executable in batch mode. The official release API lists both prereleases and their Linux modules. On an Ubuntu 24.04 runner, install `unity-cli` from Unity's signed APT repository and pin the CLI version. For the primary Editor, read both version and changeset from `ProjectSettings/ProjectVersion.txt`; for the canary pin `7000.0.0a22` and `dbac4d68c4de` together. Example provisioning commands:

```sh
unity install 6000.7.0b11 --changeset 9a8d8be46479 --architecture x86_64 \
  --module linux-il2cpp windows-mono android webgl \
  --child-modules --accept-eula --non-interactive
unity install 7000.0.0a22 --changeset dbac4d68c4de --architecture x86_64 \
  --module linux-il2cpp --accept-eula --non-interactive
```

Use `unity install VERSION --list-modules` for the selected Editor when upgrading. Set the install root on the runner's large disk. The regular Editor supports both `-nographics` and a graphics-backed PlayMode test session under Xvfb. Run rendering-dependent tests with working Mesa software OpenGL or GPU support and the required display, audio and desktop libraries. The separate headless Editor distribution is unnecessary for this plan and would need its own test/module compatibility check. GameCI provides convenient stable-version containers, plus multi-module custom images, but the Docker Hub tag API returned **zero images** for both pinned prereleases. Direct installs also avoid pulling several copies of the editor across separate platform images. [Unity CLI install and modules](https://docs.unity.com/en-us/unity-cli/reference/editor-project-commands) · [CLI installation](https://docs.unity.com/en-us/unity-cli/use-unity-cli#Install-the-Unity-CLI) · [6.7 beta modules](https://unity.com/releases/editor/beta/6000.7.0b11) · [7.0 alpha modules](https://unity.com/releases/editor/alpha/7000.0.0a22) · [GameCI image policy](https://game.ci/docs/faq/) · [Image tag API](https://hub.docker.com/v2/repositories/unityci/editor/tags?name=6000.7.0b11)

A persistent, dedicated, x86-64 Linux runner with at least **80 GB free** is the practical starting point for Personal. A sufficiently large hosted runner is suitable once its licensing path is proven. Standard GitHub-hosted Linux advertises 14 GB SSD. The release API's installed sizes for the two Editors, selected beta modules, and Android children add up to about **35 GB** before project import, downloaded archives, temporary IL2CPP files, or outputs. The current repository's guidance reports one `Library` alone can exceed 10 GB (`AGENTS.md:75–78`). Persist Editor installations on disk and reserve room for two separate Libraries when running the canary after 6.7. Register the runner only for trusted jobs, with manual runs pinned to reviewed code. [GitHub runner sizes](https://docs.github.com/en/actions/reference/runners/github-hosted-runners#standard-github-hosted-runners-for-public-repositories) · [Unity editor release API](https://services.api.unity.com/unity/editor/release/v1/releases?limit=1&platform=LINUX&architecture=X86_64&version=6000.7.0b11)

For **Personal**, the documented activation path is to sign into Unity Hub on the runner as the maintainer and obtain Personal for that machine. Hub sign-out returns the Personal activation. Provision the persistent runner once and run jobs as its licensed OS user. The installed CLI 1.1.0 also advertises `unity license activate --personal --accept-eula` and `unity license return --yes` for an authenticated environment. Test activation and return on the actual Linux runner before relying on them. The CLI's noninteractive service-account sign-in is documented, but that documentation does not establish that a service account can acquire a Personal entitlement. An interactive sign-in persisted on a stable machine, with Hub as the documented return path, avoids that dependency. Personal does not support Unity's manual `.alf` to `.ulf` activation flow. GameCI documents a community workflow that sources a Hub-generated license and credentials, which is distinct from official Personal activation. [Unity Personal activation and return](https://docs.unity.com/en-us/engine/7000.0/manual/get-started/install-and-upgrade/licenses-and-activation/manual-license-activation/manual-activation-guide) · [Unity CLI account and license commands](https://docs.unity.com/en-us/unity-cli/reference/accounts-licenses-cloud-commands) · [GameCI activation](https://game.ci/docs/github/activation/)

**Deployment dependency.** The current macOS/iOS installer script supports the Editor with a serial, the bundled licensing client with account credentials and Personal enabled, or a supplied license file. It tries return or deactivation in cleanup and can finish with a warning when release is unconfirmed (`.github/scripts/unity-macos.sh:41–82,120–144`). Recent successful runs show that the release workflow works with its current setup, but public runs do not establish which entitlement or activation method it used. With the stipulated single Personal seat, a locally installed Mac, a persistent Linux host, and individually allocated hosted macOS VMs cannot all be treated as permanently activated. Before enabling Linux alongside hosted releases, verify a supported release-machine activation and return with Unity, or run Apple releases on the maintainer's licensed Mac and coordinate that machine with the Linux runner. The queue and workflow interfaces work in both cases. A licensed separate build offering is another way to make fully unattended hosted jobs possible, subject to its tier and terms. For a transient job with a supported return, put the return in a final `if: always()` step before the lease is released. If the VM disappears, check or remove the stale activation via Unity's account/Hub or support, as applicable, before retrying. Never add a second account to create apparent capacity. [Successful release run](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/46335992841)

### Tests and player builds

Run one Linux job with sequential Editor invocations. Start in the Linux standalone target, build/stage Linux bundles once, and reuse those bundles for Linux tests and the Linux player. Run the ordinary full EditMode and PlayMode suites separately. Release validation includes the strict physics fixture and excludes the deliberately explicit hours-long statistical suite from automatic merges. Run statistical comparisons deliberately when changing the scripting backend. The resident local script drives a running Editor, so the new job should use Unity Test Framework's batch entry point and save one XML and log per suite. A typical invocation is `"$editor" -batchmode -nographics -projectPath "$project" -buildTarget StandaloneLinux64 -runTests -testPlatform EditMode -testResults "$out/EditMode.xml" -logFile "$out/EditMode.log"`. For PlayMode, start the Editor under Xvfb, drop `-nographics` for tests requiring graphics and use `-job-worker-count 0` to follow the project's strict comparisons. Let the test runner exit, and report a missing or failed XML as a test failure. [Unity Test Framework command-line reference](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/test-framework-introduction/reference-command-line) · [Physics replay procedure](../../tools/physics-replay/README.md)

**Bring-up prerequisite.** The checked-in replay baselines are macOS arm64. The test fails if its baseline is missing, checks platform and timing, and checks the exact Editor version for strict comparisons. Record and review an approved `linuxeditor-x64` baseline at the main Editor version before making strict comparisons mandatory. Use the same level selection as the accepted strict set. During bring-up, run strict in recording mode as a labeled artifact, without treating the current run's output as an approved baseline. On 7.0 run the remaining suites and record the strict selection separately until an independent alpha baseline exists. `Assets/Scripts/Assembly-CSharp/PhysicsReplay.cs:55–98`, `Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:9–17`, and `tools/physics-replay/README.md:9–32` define these modes.

Use a small build entry point around `ReleaseBuildSteps.StageAssetBundles`, `EnabledScenes`, and `BuildPipeline.BuildPlayer`, following `Assets/Editor/MacReleaseBuild.cs:13–44`. Launch a new batch invocation with the platform selected at startup so the correct platform compilation symbols and supported modules are active. Generate platform-specific bundles and include the manifest in the build. Replace the staged bundle directory at a target change so the preceding target's files cannot ship in a later build. `Assets/Editor/ReleaseBuildSteps.cs:15–34` is the existing staging path. Propagate failed Unity exit codes or failed build reports, and retain per-target logs even on failure.

| Target | Linux module and output |
| --- | --- |
| Windows x64 | `windows-mono`, `BuildTarget.StandaloneWindows64`, Mono player `.exe` and data directory. The beta's Linux host has no Windows IL2CPP module. If Windows must use IL2CPP, add a Windows-host build behind the same seat queue. CoreCLR on 6.7 is an experimental, separate target. |
| Linux x64 | `linux-il2cpp`, `BuildTarget.StandaloneLinux64`, IL2CPP player with executable and data directory. Use the Linux native toolchain and module, and preserve executable bits by archiving the output. Use Mono instead when the desktop modding backend change lands and has its physics validation. |
| Android arm64 | `android` with child modules. Use the Editor's JDK 17, SDK build tools 36.0.0, SDK platform 36 or the explicitly selected target API, NDK r27c, platform tools and command-line tools from the release feed. Use IL2CPP and create a debug-signed APK for CI. A release AAB requires a separate signing configuration. The repository already sets `com.newbiexvwu.riseandswine`, min SDK 26 and Android IL2CPP (`ProjectSettings/ProjectSettings.asset:182–195,948–955`). |
| Web | `webgl`, `BuildTarget.WebGL`, IL2CPP/Wasm. Stage the Web bundles alongside the player. Keep the `UNITY_WEBGL` `UnityWebRequestAssetBundle` path (`Assets/Scripts/Assembly-CSharp/Bundle.cs:134–142)). |

[6.7 Linux host module list](https://unity.com/releases/editor/beta/6000.7.0b11) · [Unity Android dependencies](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/android/getting-started/sdksetup/supported-dependency-versions)

On the current Built-in Render Pipeline snapshot (`ProjectSettings/GraphicsSettings.asset:50`), build a WebGL 2 player first. After URP lands, select **Web** in Player settings, turn off **Auto Graphics API**, put **WebGPU** first, and leave **WebGL 2** second. Unity's loader tries the next listed API when the preferred API is unavailable. A WebGPU device filter can narrow the first attempt while preserving the fallback. WebGPU graduated from experimental in Unity 6.6. Check both graphics paths on the same deployed build, including a browser with WebGPU disabled, and serve files over HTTPS with the correct Wasm and compression headers. Avoid requiring WebGPU-only effects in a shared scene that must render under WebGL 2. [Unity 6.7 WebGPU settings and fallback](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/webgl/develop/graphics/web-gpu/enable) · [WebGPU support status](https://docs.unity.com/en-us/engine/6000.7/manual/whats-new/unity66) · [WebGPU limitations](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/webgl/develop/graphics/web-gpu/limitations)

### Cache and runtime budget

On 2026-11-30 the repository reported **34 active caches totaling 182.7 MB**. Recent macOS and iOS entries were roughly 4–5 MB compressed each. Start with **one** Actions import cache for the Linux test/default target, and measure its compressed size, restore time and import savings. Use the same approach as the existing releases: `Library/Artifacts`, `ArtifactDB`, `SourceAssetDB`, and `ShaderCache`. Key by cache schema, Linux distro/architecture, editor revision, active target, and Git tree IDs for `Packages`, `ProjectSettings` and `Assets`. A restore prefix omitting only the Assets tree hash can reuse unchanged imports. Save after the Linux tests and Linux build, before switching targets. Leave other platform caches on the dedicated runner's disk initially. Reserve roughly 3 GB of the repository's 10 GB for the new Linux cache generation(s), including old prefixes, and inspect actual usage before granting more. Avoid making a whole-project content hash by reading every asset on every run. Git tree IDs already identify the tracked content. See `.github/workflows/macos-release.yml:30–56` and `.github/workflows/ios-release.yml:41–66`. [Repository cache usage](https://api.github.com/repos/NewbieXvwu/rise-and-swine/actions/cache/usage) · [GitHub cache limits and eviction](https://docs.github.com/en/actions/reference/workflows-and-actions/dependency-caching#usage-limits-and-eviction-policy)

Keep IL2CPP/Bee/compiler intermediates on runner-local disk when useful, keyed by target, editor, scripting settings and toolchain. They compete directly with import caches for hosted quota and can be expensive to transfer. Keep canary intermediates local to the throwaway copy, with no shared Actions cache at launch. Keep editors, SDK archives, target-specific build outputs, credentials and user state outside Actions caches. Publish compressed player outputs and XML/logs as artifacts with a short retention period. If local persistent imports prove sufficient, the Linux Actions cache can be restore-only or omitted.

Initial wall-clock estimates on a dedicated Linux x64 runner with roughly 8 vCPU and SSD, excluding queue time:

| Stage | Cold | Warm |
| --- | ---: | ---: |
| Provision both Editors and modules | 20–45 min | 0–5 min |
| 6.7 import, Linux bundle staging and ordinary test suites | 20–50 min | 10–35 min |
| Four 6.7 players, including target switches and bundle builds | 35–90 min | 25–65 min |
| 7.0 copy, cold import and tests | 20–50 min | 20–50 min |
| Total | roughly **95–235 min** | roughly **55–155 min** |

These estimates are for planning. Five recent successful macOS release workflows took approximately 16–29 minutes each end to end. The 6.7 PlayMode strict fixture has a 30-minute timeout, and the explicit statistical suite has a 12-hour test timeout. Start with a long enough job limit, report per-phase durations, then tune from actual runs. [Recent macOS run history](https://github.com/NewbieXvwu/rise-and-swine/actions/workflows/macos-release.yml) · `Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:9–17`

### Unity 7 canary

Use the public Linux **`7000.0.0a22`** release. Copy the exact triggering commit into a new runner-temporary project directory, for example via `git archive "$GITHUB_SHA" | tar -x -C "$copy"`. Supply that directory to every alpha call. Use its own `Library`, output and staged bundles. Build the alpha's Linux test bundles with the alpha Editor, then run compile/import and both test modes against the copy. Collect logs and XML separately from the stable job. Use `-accept-apiupdate` only on the temporary alpha copy if necessary for migration. Capture code and package migration errors as part of the report. Unity's 7.0 roadmap removes the Built-in Render Pipeline, so this job can surface current rendering limitations before URP reaches main, and some rendering tests will only become meaningful after that merge. Discard the alpha tree after diagnostics have been captured. [Public 7.0 alpha release](https://unity.com/releases/editor/alpha/7000.0.0a22) · [Unity 7 render pipeline roadmap](https://unity.com/topics/the-path-to-a-single-render-pipeline-in-unity-7)

### Workflow sketches

These outlines show the intended sequencing and status boundaries. Script names in the sketches denote proposed implementation entry points. Keep the Linux workflow as one seat-holder, with individual scripts invoking Unity sequentially. Release builds remain separate workflows.

```yaml
name: Linux Unity checks and players
on:
  push:
    branches: [main]
    paths:
      - 'Assets/**'
      - 'Packages/**'
      - 'ProjectSettings/**'
      - 'tools/physics-replay/**'
      - '.github/scripts/unity-linux*'
      - '.github/workflows/unity-linux.yml'
  workflow_dispatch:

permissions:
  contents: read

concurrency:
  group: macos-release
  queue: max

jobs:
  linux:
    if: github.ref == 'refs/heads/main'
    runs-on: [self-hosted, linux, x64, unity]
    environment: unity-seat
    timeout-minutes: 255
    steps:
      - uses: actions/checkout@v7.0.1
        with:
          persist-credentials: false
      - run: .github/scripts/unity-linux.sh provision
      - run: .github/scripts/unity-linux.sh acquire
        id: acquire
        # Keep the gate/release policy consistent with the Apple jobs.
      # Restore stage uses the exact/prefix key described above.
      - run: .github/scripts/unity-linux.sh stage-linux-bundles
        id: stage
      - run: .github/scripts/unity-linux.sh test-editmode
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
      - run: .github/scripts/unity-linux.sh test-playmode
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' && steps.stage.outcome == 'success' }}
      - run: .github/scripts/unity-linux.sh build StandaloneLinux64
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
      # If using Actions import cache, save here before switching targets.
      - run: .github/scripts/unity-linux.sh build StandaloneWindows64
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
      - run: .github/scripts/unity-linux.sh build Android
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
      - run: .github/scripts/unity-linux.sh build WebGL
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
      - run: .github/scripts/unity-linux.sh canary 7000.0.0a22 dbac4d68c4de
        id: canary
        if: ${{ !cancelled() && steps.acquire.outcome == 'success' }}
        continue-on-error: true
      - name: Summarize canary outcome
        if: always()
        env:
          CANARY_OUTCOME: ${{ steps.canary.outcome }}
        run: printf 'Unity 7 canary - %s\n' "$CANARY_OUTCOME" >> "$GITHUB_STEP_SUMMARY"
      - run: .github/scripts/unity-linux.sh release
        if: always() && steps.acquire.outcome == 'success'
      - uses: actions/upload-artifact@v7.0.2
        if: always()
        with:
          name: linux-unity-results
          path: ci-output/
          retention-days: 7
```

For statistical runs beyond GitHub-hosted job limits, use a single explicitly selected reference set in CI, or run the full campaign on the integration machine under the same seat handoff. Keep ordinary 6.7 test and build failures visible. Each player and the report-only canary still run after a test or target failure once provisioning and licensing succeed.

```yaml
# Apply this same top-level block to macos-release.yml and ios-release.yml.
concurrency:
  group: macos-release
  queue: max

# Keep macOS push and dispatch triggers and the iOS workflow_run trigger.
# Keep checkout of github.event.workflow_run.head_sha in the iOS release.
# When seat handoff requires it, attach the same protected environment
# to each licensed build job.
```
