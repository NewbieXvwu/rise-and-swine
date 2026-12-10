# Agent Note: 动画切换第一批：菜单背景海浪

Status: implemented

## Problem

A2 要把剩余的旧版 `UnityEngine.Animation` 组件逐批切到 `AnimationPlayback`，并且每批必须把共享同一个剪辑的所有 owner 一起转换：只要还留下一个旧 owner，剪辑就不能取消 legacy，否则要么旧 owner 坏掉，要么只能复制剪辑，等 A2 结束再合并。第一批要求纯视觉、不碰鸟和物理。菜单背景的海浪是两个剪辑 `OceanAnimation` 和 `OceanFoamAnimation`，owner 只有三张资源预制体和六张菜单/选关场景里的烘焙副本，没有任何 C# 读取这两个组件；它覆盖主菜单和全部选关页，正好是 E6 的验收目标。

## Decision

- 转换器增加“批次拥有剪辑”的概念：`AnimationPlaybackConverter.ConvertBatch(label, assets, clipNames)` 只转换默认剪辑和剪辑列表都在 `clipNames` 里的组件。场景里同属一个资产的其它旧组件（`ButtonPulse`、`LoadingIndicatorRoll`、`LevelCompleteLockAnimation` 等）保持原样，留给后续批次。
- 第一批清单固定为三张背景预制体 `background_jungle_01_set.prefab`、`background_forest_01_set 1.prefab`、`background_mm_01_set.prefab`，以及 `MainMenu.unity`、`Episode1/2/6LevelSelection.unity`、`RaceLevelSelection.unity`、`SandboxLevelSelection.unity` 五张场景。共 18 个组件，正好是两个剪辑的全部 owner。
- 两个剪辑在转换前记录 legacy `wrapMode = Loop` 和 `length = 6`，然后才置 `legacy = false`；组件里的 `m_ClipWrapModes` 保存 `Loop`，`PlayAutomatically`、`AlwaysAnimate`、`Normal` 时钟和 `animatePhysics = false` 原样带过。`OceanAnimRoot` 和 `FoamAnimRoot` 的根路径不变，因此三条 `Transform.m_LocalPosition` 曲线不需要重绑。
- 预制体和场景都由 Unity 的 `PrefabUtility` / `EditorSceneManager` 写回。转换分两步：先把批次里的每个 owner 都转换并保存，检查 `SaveAsPrefabAsset` / `SaveScene` 的结果；只有全部保存成功后才调用 `ApplyClipChanges` 翻转剪辑的 legacy 标记。任何一次保存失败都会抛错并停止，原剪辑保持 legacy，旧组件不会引用非 legacy 剪辑。
- `MainMenu.unity` 的 `TwitterButton`、`FacebookButton`、`FilmButton` 之前被 `NeatLayout` 的 `[ExecuteInEditMode]` + `OnEnable` 在打开场景时各移动了 +1.5 本地 X。修复是去掉 `NeatLayout` 的 `[ExecuteInEditMode]`，它只在运行时布局；三个位置恢复成主线的 `-1.5 / -4.5 / 1.5`。`NeatLayoutEditModeTests` 固定“编辑模式不运行、位置不变”，打开 `MainMenu` 的只读检查也确认三个位置不再变化。`MainMenu.unity` 的剩余差异只有 `Baked_bg_bg` 的块重排，内容未变。
- 增加 EditMode 测试 `OceanAnimationCutoverTests`：三张预制体只能有 `AnimationPlayback`，两个剪辑非 legacy、长度 6、三条位置曲线和 0 个事件；并用 `SerializedObject` 确认记录的 `Loop` 还在。
- 转换器报告“0 remaining”，没有生成 `Assets/AnimationClip/Playback/*` 隔离副本，因为这一批已经覆盖两个剪辑的全部 owner。

## Alternatives considered

- **按资产整张转换**：`MainMenu.unity` 有 12 个旧组件，其中 `ButtonPulse` 等剪辑还有几十个其它 owner。整张转换会把大批未迁移 owner 拖进来，或者被迫复制剪辑，违背“小批、可回滚”的初衷。
- **只转三张预制体**：场景里还有六份烘焙副本，不一起转会留下旧 owner，两个剪辑只能保持 legacy 或复制，A2 结束后还要再合并。
- **手改 YAML 只替换组件块**：差异会更小，但 Unity 的组件 ID、序列化字段和场景对象顺序都要自己维护；这个仓库要求优先让 Unity 写 prefab/scene，因此采用转换器。
- **顺手把 `LoadingIndicatorRoll` 等纯 UI 剪辑一起转**：它们分布在更多菜单和弹窗里，属于后续批次；先让第一批只覆盖一个完整剪辑组，便于独立验收。

## Consequences

- **收益**：两个共享剪辑第一次在没有隔离副本的情况下取消 legacy，证明 A2 的“整组 owner + 剪辑翻转”路径可行；18 个组件全部落在纯视觉菜单/选关背景上，物理回放和鸟采样不受影响。
- **代价与边界**：`AnimationPlayback` 首次求值会在每个 owner 上创建私有 `Animator` 和 `PlayableGraph`；它们不写回资产，但会出现在运行时的组件列表里。`MainMenu.unity` 等场景被 Unity 重写，diff 比组件数大。E6 的主菜单在转换前后都会因 cross-promotion 异步加载而超时，不能作为逐像素证据；海浪所在的底部条带在 E6 中逐像素相同。
- **E6 噪声**：`ui/episode_selection` 左侧宝箱/奖励图标是逐帧动画，两次独立的 legacy 基线之间也会出现同样的差异：`before` vs `before-b` 平均差 2.5746、超阈值 2.2644%，bbox `(362,278)-(671,940)`；`before` vs `after` 是 2.5743、2.2644%，bbox 完全相同。`before` vs `before-c` 则是 1.6081、1.1867%。因此该图不是本批造成的回归，噪声底就是这个量级；`RaceLevelSelection` 和 `SandboxLevelSelection` 在两次基线之间也有 1.867 / 1.547% 的差异。
- **后续批次**：继续用 `ConvertBatch` 指定剪辑集合；在转换某个剪辑的最后一个 owner 之前不要翻转它的 legacy。`ButtonPulse`、`LoadingIndicatorRoll` 这类多 owner 剪辑会需要单独的批次和代码路径改动。
- **转换器已删除**：12-10 A2 全部完成后，`AnimationPlaybackConverter` 和它的测试已删除（[删掉只为一次迁移写的测试](../testing/2026-12-10-prune-temporary-tests.md)）；本篇的 `ConvertBatch` 是当时的做法。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- EditMode `OceanAnimationCutoverTests`：2/2 通过；`NeatLayoutEditModeTests`：1/1 通过；`RiseAndSwine.AnimationEditorTests` 6/6 通过。
- 打开 `MainMenu.unity` 的只读检查：`TwitterButton (-1.5, -1.5, 0)`、`FacebookButton (-4.5, -1.5, 0)`、`FilmButton (1.5, -1.5, 0)`，与主线一致。
- 资产清单：全局旧组件 323 → 305，旧剪辑 55 → 53；本批资产内 57 → 39 个旧组件、18 个新 `AnimationPlayback`，非本批组件未动。
- E6 1920×1080：九张菜单/选关图里八个差异为 0.000–0.005；`ui/episode_selection` 平均差 0.967、超阈值 1.187%，`RaceLevelSelection`/`SandboxLevelSelection` 1.867 / 1.547%，都等于两次 legacy 基线之间的噪声（`before`/`before-c` 的 episode 是 0.967 / 1.187%）；海浪底部 80 px 条带平均差 0.000、0 个超阈值像素。Editor 的 `ui/main_menu` 前后都因 cross-promotion 超时；打包后的 capture player 里主菜单和 `Episode1LevelSelection` 都正常截到，海浪条带同样 0.000。
- 严格物理回放 `PhysicsReplayTests.Strict`：修复后在新的 `unity test` 进程里 1/1 通过（120 步，123.80 秒）。bundle 先删除 `Library/AssetBundles/StandaloneOSX` 和 `Assets/StreamingAssets/AssetBundles` 再从零重建；常驻 Editor 的旧 bundle 会出现随机哈希差异，不作为证据。
- 完整 PlayMode 套件：29/29 通过（19.58 秒），包含 E7 `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave`。
- 鸟采样 `BirdSampleTests`：3/3 通过（本批不碰鸟，作为无回归证据）。
- `tools/screenshots` 的 capture player（Mono 开发版，重建 bundle）：`ui/main_menu` 和 `ui/level_selection/Episode1LevelSelection` 各 1 张，`failed` 为空、`timedOut` 全为 false。
- iOS 目标未在本批编译；A2 计划里它属于切换后的完整验收，放在后续批次或维护者集成检查。
