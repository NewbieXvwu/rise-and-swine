# Agent Note: 动画切换的隔离副本与 hard cases

Status: implemented

## Problem

动画批次遇到两类不能随普通 owner 一起翻新的情况：

1. 剪辑还有未迁移的 owner，已迁移的 owner 只能播放隔离副本；等所有 owner 迁移后，副本必须并回原剪辑，否则两份剪辑会漂移。
2. 剪辑曲线绑定到 Playables 适配器不支持的类型（目前是 `Animation.m_Enabled`）；直接转换会让曲线永远不生效。

## Isolated copies to merge back

| Copy | Converted owners | Remaining legacy owners / blocker |
|---|---|---|
| `Assets/AnimationClip/Playback/PigMechanic_Playback.anim` | B10: Shop, InGameBuildMenu, CreditsMenu, InGameMechanicGiftScreen (8 owners) | `InGameLevelCompleteMenu` 的 20 个 PigMechanic/Wrench owner 要等 #193 落地后一起转 |
| `Assets/AnimationClip/Playback/PigMechanicWrench_Playback.anim` | 同上 | 同上 |
| `Assets/AnimationClip/Playback/LevelCompleteLockAnimation_Playback.anim` | B9 (#193): LevelComplete 屏幕的 lock owners | `LevelCompleteLockAnimation` 还有 LevelComplete 屏幕之外的 owner |
| `Assets/AnimationClip/Playback/LevelCompleteShadowAnimation_Playback.anim` | B9 (#193) | `LevelCompleteShadowAnimation` 还有其它 owner |
| `Assets/AnimationClip/Playback/LevelCompleteUnlockPartAnimation_Playback.anim` | B9 (#193) | `LevelCompleteUnlockPartAnimation` 还有其它 owner |
| `Assets/AnimationClip/Playback/PigLevelCompleteAnimation_Playback.anim` | B9 (#193) | 其它 owner；与 PigMechanic 批次一起并回 |

B5/B6 的 `LoadingIndicatorRoll`、`ButtonPulse` 副本已在后续批次清理；当前工作树只剩上表。

## Unsupported bindings

| Clip | Binding | Current handling | Hard-case plan |
|---|---|---|---|
| `Assets/AnimationClip/EpisodeThreeStarStamp.anim` | `Animation.m_Enabled` | 保留 `EpisodeThreeStarStamp` 的 legacy `Animation`，不转换；LevelComplete 代码有 legacy fallback | 加一个 typed `PlaybackCurveBinding { clip, path, property, curve }`，`property` 为 `m_Enabled`，target 是 `AnimationPlayback` 自己；在 `Sample` 后按曲线阈值设置 `playback.enabled`。转换器把 `Animation.m_Enabled` 写进这个列表，不再走 Material 曲线；hard-case 测试在关键帧断言 enabled 与 legacy 一致。 |

## Alternatives considered

- **把副本改名成永久资源**：会让原剪辑和副本长期分叉，后续 owner 迁移时无法判断该用哪一份；所以副本只作过渡，批次结束必须并回。
- **为 `m_Enabled` 直接跳过曲线**：stamp 的 legacy 行为会丢失；hard-case 用 typed binding 而不是静默跳过。
- **把 stamp 永久留 legacy**：namecheck 最终要禁 `UnityEngine.Animation`，不能有永久例外。

## Decision

- 隔离副本的原始剪辑保持 legacy；副本继续使用原 state name，代码仍按名字播放，所以 owner 不需要知道副本路径。
- 不允许把 unsupported binding 永久留在 legacy：hard-case 批次要补 typed binding 和测试，再转换 stamp 并删除最后一条 `Animation` owner。
- 每个批次在完成时更新上表；PR 合并后删除对应副本并在本表标记。

## Consequences

- B10 后 `PigMechanic`/`PigMechanicWrench` 仍 legacy，但 8 个非 LevelComplete owner 已在副本上运行；等 #193 合并后补 LevelComplete 的 20 个 owner，再删两个副本。
- stamp 的 legacy fallback 是过渡方案，不是永久例外。

## E6

`tools/screenshots` 的 `level/Episode1LevelSelection/01`（1920x1080）before/after 完全相同（mean 0.000，0% over threshold）；覆盖 InGameBuildMenu 的 PigMechanic。

## Testing

- B10: `PartTutorialCutoverTests` 断言 17 个 owner 已转换、LevelComplete 的 20 个 PigMechanic 仍 legacy、副本存在、代码无 `Animation` 字段（4/4）。
- 完整 PlayMode 52/52；完整 EditMode 130/130（fresh session）；strict 1/1；`tools/check.py` 通过。
