# Agent Note: 动画切换的隔离副本与 hard cases

Status: implemented

## Problem

动画批次遇到两类不能随普通 owner 一起翻新的情况：

1. 剪辑还有未迁移的 owner，已迁移的 owner 只能播放隔离副本；等所有 owner 迁移后，副本必须并回原剪辑，否则两份剪辑会漂移。
2. 剪辑曲线绑定到 Playables 适配器不支持的类型（目前是 `Animation.m_Enabled`）；直接转换会让曲线永远不生效。

## Isolated copies to merge back

| Copy | Converted owners | Remaining legacy owners / blocker |
|---|---|---|
| `LevelCompleteLockAnimation_Playback` | LevelComplete 屏幕 + EpisodeButton/PartButtonLock + Race/Sandbox 选关 | 已全部转换并删除副本 |
| `LevelCompleteShadowAnimation_Playback` | InGameLevelCompleteMenu + CreditsMenu | 已全部转换并删除副本 |
| `LevelCompleteUnlockPartAnimation_Playback` | InGameLevelCompleteMenu + KingPigFeed + Reward | 已全部转换并删除副本 |
| `PigLevelCompleteAnimation_Playback` | InGameLevelCompleteMenu + CreditsMenu | 已全部转换并删除副本 |

四个剪辑的剩余 owner 在 hard-case 批次一起转换：`PartButtonLock`、9 个 `EpisodeButton*Sandbox`、`CreditsMenu`、`KingPigFeed`、`Reward`、`RaceLevelSelection`、`SandboxLevelSelection`。原剪辑全部非 legacy，副本已删除。

## Unsupported bindings

| Clip | Binding | Handling |
|---|---|---|
| `EpisodeThreeStarStamp.anim` | `Animation.m_Enabled` | 已转换：`PlaybackCurveBinding { clip, path, property, curve }` 存于 `m_PlaybackCurves`，`Sample` 后按曲线阈值设置 `AnimationPlayback.enabled`。`LevelComplete.PlayStamp` 的 legacy fallback 已删除。 |

## Alternatives considered

- **把副本改名成永久资源**：会让原剪辑和副本长期分叉，后续 owner 迁移时无法判断该用哪一份；所以副本只作过渡，批次结束必须并回。
- **为 `m_Enabled` 直接跳过曲线**：stamp 的 legacy 行为会丢失；hard-case 用 typed binding 而不是静默跳过。
- **把 stamp 永久留 legacy**：namecheck 最终要禁 `UnityEngine.Animation`，不能有永久例外。

## Decision

- 隔离副本的原始剪辑保持 legacy；副本继续使用原 state name，代码仍按名字播放，所以 owner 不需要知道副本路径。
- `Animation.m_Enabled` 不再永久留在 legacy：hard-case 批次补 typed binding，转换 stamp，并删除最后一条 LevelComplete `Animation` owner。
- 每个批次在完成时更新上表；PR 合并后删除对应副本并在本表标记。

## Consequences

- B10 后 `PigMechanic`/`PigMechanicWrench` 已全部非 legacy，副本已删除。
- stamp 的 legacy fallback 已删除；`m_Enabled` 由 `m_PlaybackCurves` 驱动，非根路径在转换时直接报错，零 weight state 不应用曲线。
- `DisableAfterAnimation` 不再给共享剪辑 `AddEvent`；改订 `AnimationPlayback.StateCompleted`，按 state name 关闭 target，避免重复 enable 累积事件。
- 剩余 `UnityEngine.Animation` owner 只在 bird/physics/cutscene/flight/tooltip 等后续批次；namecheck 用显式 allowlist 作 ratchet，不再允许新增文件或 owner。

## E6

`tools/screenshots` 的 `level/Episode1LevelSelection/01`（1920x1080）before/after 完全相同（mean 0.000，0% over threshold）；覆盖 InGameBuildMenu 的 PigMechanic。

## B10 review checks

- 37 个转换 owner 按 asset+路径固定；B10 自身 6 个 legacy owner 按路径固定；LevelComplete 只剩 stamp 1 个 legacy owner，全部路径显式写出，不用计数跳过。
- `TutorialBook` 和 `PigMechanic` 已无 legacy fallback；`AnimationStateRestore`/`UnavailablePartButton` 缺组件时 log error；`CreditsScroller` 仅为仍 legacy 的 PigJumping/Shadow 保留 fallback，两者都不存在时 log error。
- `AnimationStateRestore` 已改用 `GetState(Clip)`，并补 `PartTutorialPlaybackTests` 的 OnEnable 恢复测试。
- `AnimationPlayback` 的 Play/GetState/indexer/AddClip 等入口现在懒建 states；新增父 Awake 先于子 Awake 的 Play(string) 与 AnimationStateRestore 顺序测试。
- `TutorialBook.PageTurnLeft` 在不存在的 playback 上先返回，不再设置 turning 状态；两本书的 PagePivot state/wrap 固定。
- `PigMechanic.SetTime` 与 `Play` 都使用默认 clip 的 state；`UnavailablePartButton` 逐个子物体检查并报错。

## Namecheck ban

`tools/namecheck/LegacyAnimationChecks.cs` 用 Roslyn 语义模型解析每个 type syntax，并检查 `GetComponent("Animation")` 字符串重载。它拒绝新的 `UnityEngine.Animation` C# 使用和新的 prefab/scene legacy owner。两个 allowlist 记录精确计数/组件 fileID：

- `known-legacy-animation-code.txt`：`path|use count`，计数变化或文件归零未删都会失败；
- `known-legacy-animation-assets.txt`：`path|fileID,...`，组件集合变化或归零未删都会失败。

当前仍有 5 个 legacy 资产。Batch 4 已完成 `Episode5_Mid.unity`（CrossLinkPromoPulse）和 `KingPigFeed.unity`（ChiefPigSpying/ChefPigSpying），场景 allowlist 清空；两个 `RandomAnimPlay`/`PlayOnEnable` 脚本在本批移植。Batch 2 已完成：`PartBox.prefab`、`InGameBuildMenu.prefab`、`RewardPopup.prefab` 已转换，`LevelManager`/`PartBox`/`ToolboxButton`/`SchematicButton`/`RewardPigRescuePopup` 已改用 playback，`SliderButton` 不再要求 legacy `Animation`；`PlayOnEnable`/`RandomAnimPlay` 留给 Batch 4，避免单独合并 Batch 2 时 KingPigFeed 断裂。Batch 2 的 `PartAppear`/`PartboxCollect` 也在转换阶段改为非 legacy，`AddClip` 拒绝 legacy clip 并报错。Batch 2 测试见 `LegacyBatch2CutoverTests` 4/4 和 `LegacyBatch2SamplingTests` 3/3（active Playables graph、原始 clip 对照、反向播放、IsPlaying 下降沿）。

剩余 10 个资产按以下批次清零：

1. **建造菜单批**：`PartBox.prefab`、`InGameBuildMenu.prefab`、`RewardPopup.prefab`，Port `LevelManager`/`RewardPigRescuePopup`；E6 覆盖建造菜单。
2. **鸟与物理邻接批**：四个 `Bird_*_01.prefab` 和 `pigduo.prefab`；先跑 strict physics replay，不改变任何 `Update`/`FixedUpdate` 顺序或物理字段，再转换视觉剪辑。
3. **过场/KingPig 批**：`Episode5_Mid.unity`、`KingPigFeed.unity`；只转换非 gameplay 曲线，跑 cutscene smoke 与 E6。

每批必须删除对应 allowlist 行，不让任何 entry 变成 stale；namecheck 与 strict replay 都通过后才算完成。

## Testing

- Batch 2: `LegacyBatch2SamplingTests` 使用 active Playables graph 与原始 clip 对照，覆盖正向、反向和 `IsPlaying` 下降沿；`LegacyBatch2CutoverTests` 验证无 legacy owner、运行时 AddClip 来源非 legacy，并拒绝 legacy AddClip。
- Batch 1: `LegacyBatch1CutoverTests` 3/3（四 owner 无 legacy、六个 clip 非 legacy、Sandbox_Toggle 双 clip）；`Tooltip`/`CompactEpisodeSelector` 源码无 `UnityEngine.Animation`。`SandboxToggleParityTests` 1/1：真实 prefab 在 0.25/0.5/0.75 与 legacy 逐帧比较两个 material alpha 和 transform。`AnimateColor` 的 `color.a` 曲线转成 `m_PlaybackCurves`，通过 Modding 的 `IPlaybackColorTarget.PlaybackColor` 契约写入，避免 `AnimateColor.Update` 覆盖；`AnimateColor.Awake` 在 EditMode 提前返回，防止 prefab load/save 把组件禁用。E6 证据：`~/rs-screenshots/a2-batch1-toggle/1920x1080/hardcases/episode_selection_mid_toggle.png`。
- Hard-case: `LevelCompleteCutoverTests` 7/7（含 typed curve、四副本、lock 的 genericBindings 与 0.25/0.5/0.6667 采样）；`DisableAfterAnimationTests` 2/2（重复 enable 不污染共享剪辑、ButtonLock OnDisable 顺序）；`AnimationPlaybackConverterParityTests` 5/5（typed `Animation.m_Enabled` sample 开关）；`PartTutorialCutoverTests` 6/6；`tools/check.py` 通过。
- B10: `PartTutorialCutoverTests` 6/6（37 个 owner、6 个 B10 legacy path、stamp 1 个 LevelComplete path、两本书的 PageTurn/PageTurnLeft state 与 legacy wrap、无 `Animation` 字段）。
- B10 PlayMode `PartTutorialPlaybackTests` 1/1、`AnimationPlaybackLazyInitializationTests` 2/2；完整 PlayMode 58/58；完整 EditMode 136/136；strict 通过。
- `tools/check.py` 通过。
