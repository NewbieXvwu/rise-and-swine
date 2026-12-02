# Agent Note: 动画切换第二批：加载指示器

Status: implemented

## Problem

A2 第二批选纯视觉的加载旋转图标 `LoadingIndicatorRoll`。计划里的组件清单已经过时：它列出的 `InGameInAppPurchaseMenuUnlockFullVersion`、`PageContentLimited`、`WatchSnoutCoinAd`、`dessertsbuybutton`、`pagelevelslocked` 等资产在当前树上已不存在。按剪辑 GUID 重新扫描，当前只有 8 个资产、12 个组件：`DailyChallengeDialog`（3）、`InGameLevelCompleteMenu`（1）、`LeaderboardDialog`（1）、`Loader`（1）、`SeasonEndDialog`（1）、`Shop`（2）、`CakeRaceMenu.unity`（1）和 `MainMenu.unity`（2）。没有代码按名字读取这些组件。`MainMenu.unity` 同时被并行进行的 T2 文本切换 PR #139 改写，本批不碰它，留给 T2 合并后的后续批次。

`DailyChallengeDialog` 的三个加载组件还同时播放 `RotatingGlow`。如果这一批把 `LoadingIndicatorRoll` 翻成非 legacy，这三个组件就不能再走旧路径；而把 `RotatingGlow` 一起转，会带进它在箱子、GoalArea、奖励等 19 个资产里的 25 个 owner，超出“纯菜单 UI”的范围。所以这一批先转换其余 7 个只播放 `LoadingIndicatorRoll` 的组件（`MainMenu` 的 2 个留给 T2 合并后的批次），并用隔离副本 `Assets/AnimationClip/Playback/LoadingIndicatorRoll_Playback.anim` 给它们；原剪辑继续 legacy，留给 `DailyChallengeDialog`。等 `RotatingGlow` 批次落地后，把这三个组件转过来并删掉副本。

## Decision

- `AnimationPlaybackConverter.ConvertBatch` 增加 `ConvertLoadingIndicators()`，只转换默认剪辑和剪辑列表都属于 `{ LoadingIndicatorRoll }` 的组件；`DailyChallengeDialog` 的三个混合剪辑组件被明确跳过。它和 batch 1 共用同一个事务入口：全部 owner 保存成功后才翻转剪辑的 legacy 标记。
- 转换 5 张预制体里的 6 个组件和 `CakeRaceMenu.unity` 1 个，共 7 个。`PlayAutomatically`、`AlwaysAnimate`、`Normal` 时钟、`animatePhysics = false` 原样保留，记录的 legacy wrap 为 `Loop`。
- 副本记录原剪辑的 `length = 1.45`、`wrapMode = Loop`、7 条曲线（4 条 `m_LocalRotation` 和 3 条 `m_LocalEulerAnglesHint`）和 0 个事件；原剪辑保持 legacy 且数据不变。
- 新 EditMode 测试 `LoadingIndicatorCutoverTests` 固定三件事：5 张预制体只剩 `LoadingIndicatorRoll_Playback` 的 `AnimationPlayback`（Shop 两个）、`DailyChallengeDialog` 仍有 3 个旧组件且没有该剪辑的 playback、副本非 legacy 且曲线/长度/事件不变。`CakeRaceMenu.unity` 由转换器报告和 E6 覆盖。
- 所有预制体和 `CakeRaceMenu.unity` 都由转换器通过 Unity 写回。

## Alternatives considered

- **把 `RotatingGlow` 一起转**：可以一次消掉副本，但会把箱子、GoalArea 和奖励的 25 个 owner 拉进来，批次不再是“纯菜单 UI”，而且和正在进行的 T2 文本切换更容易冲突。
- **先不动，等 `RotatingGlow` 批次**：这样本批没有可转换的组件，A2 会停在原地；先用隔离副本可以独立验证加载器路径。
- **手改 `DailyChallengeDialog` 的剪辑列表**：会改掉它同时播放两个剪辑的既有行为，不能做。
- **只转预制体、不转两张场景**：场景里的加载器会留下旧 owner，原剪辑仍然不能翻，且副本会更多。

## Consequences

- **收益**：7 个加载器切到 Playables，动画语义（循环、自动播放、始终更新）和旧组件一致；`DailyChallengeDialog` 完全未动，T2 需要改它时没有本批的冲突。
- **代价与边界**：多了一个临时剪辑副本，`LoadingIndicatorRoll` 原剪辑仍是 legacy，直到 `RotatingGlow` 批次。后续 cleanup 已把 owner 改回原剪辑并删除副本；测试里保留的“原剪辑保持 legacy”断言只描述 B2 当时状态。
- **E6 噪声**：`ui/cake_race_menu` 的加载遮罩会出现“暗/亮”两种稳定状态（`before-a` 平均亮度 29.9，`before-b`/`before-c` 为 135.3/135.8），暗态是加载遮罩还没消失，不能和亮态比。两次 legacy 亮态基线 `before-b`/`before-c` 的差异是 mean 1.416、超阈值 2.088%（main menu 5.121 / 9.682%）；`before-b` vs 最终 `after` 是 1.391 / 2.036%（main menu 5.125 / 9.687%），都在噪声底以内。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- EditMode `LoadingIndicatorCutoverTests`：3/3 通过。
- 全局旧组件 323 → 316；旧剪辑仍为 55（原 `LoadingIndicatorRoll` 仍 legacy），新增一个非 legacy 副本。
- 转换器报告本批 7 个组件、0 个遗留引用；`DailyChallengeDialog` 的 3 个混合剪辑组件和 `MainMenu` 的 2 个组件保持旧路径。
- `PhysicsReplayTests.Strict`：在最终状态上用新起的 `unity test` 进程跑，1/1 通过（120 步，109.68 秒）；bundle 先删除 `Library/AssetBundles/StandaloneOSX` 和 `Assets/StreamingAssets/AssetBundles` 再从零重建。常驻 Editor 在同一状态上出现过旧的 120 步随机哈希差异，新进程与 batch 1 一样是可靠入口。
- 完整 PlayMode 套件：29/29 通过（15.22 秒），包含 E7 `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave`。
- 打包 macOS capture player（重建 bundle）：`ui/main_menu` 和 `ui/cake_race_menu` 各 1 张，`failed` 为空、`timedOut` 全为 false。
- E6：两次 legacy 亮态基线 `before-b`/`before-c` 为 mean 1.416 / 2.088%（main menu 5.121 / 9.682%）；`before-b` vs 最终 `after` 为 1.391 / 2.036%（main menu 5.125 / 9.687%），低于或等于噪声底。`before-a` 是加载遮罩暗态，平均亮度 29.9，不能作为同状态基线。
