# Agent Note: 动画切换第十一批：ButtonShake

Status: implemented

## Problem

`ButtonShake` 是 `ButtonAnimation.ActivateAnimationName` 使用的按钮抖动剪辑。它出现在 14 个预制体和 1 个场景的 `Animation` 组件上；`DailyChallengeDialog` 的 `UnscaledAnimation` 直接序列化引用其中的 `Animation`，`DailyChallengeButton` 和 `RaceLevelButton` 还在运行时创建/播放旧组件。

## Decision

- 转换 14 个 prefab owner 和 `CakeRaceMenu/RightButtons/Leaderboard` 的 1 个 scene owner；`ButtonShake` 本身翻成非 legacy，没有隔离副本。
- `UnscaledAnimation.animation` 改成 `AnimationPlayback`。批次在转换前清空该序列化引用，转换后按同一 GameObject 上的 playback 重绑；找不到时 log error。
- `DailyChallengeButton` 的 `noConnAnim` 和 `RaceLevelButton` 的运行时按钮动画改用 `AnimationPlayback`；`ButtonShake` 全部 owner 都在本批，因此不再需要副本。
- `ButtonShakeCutoverTests` 固定 14 个 prefab owner 的路径/默认 clip/state/wrap，断言场景中没有 legacy ButtonShake，并检查 `UnscaledAnimation` 重绑。
- 场景中存在 7 个 `LevelCompleteLockAnimation` 的旧 `Animation`（RaceLevelButton 的锁），它们不属于 ButtonShake 批次，保持原样。

## Alternatives considered

- **给 ButtonShake 建副本**：所有 owner 都在本批，副本只会让按钮代码和场景引用分叉。
- **让 `UnscaledAnimation` 保留旧字段**：转换后旧 `Animation` 被删除，按钮抖动在暂停时恢复会静默失效。
- **把 RaceLevelSelection 的锁一起转**：那是 LevelCompleteLockAnimation 的后续 owner，不属于 ButtonShake。

## Consequences

- ButtonShake 的 15 个 owner 全部走 playback；没有 `ButtonShake_Playback` 副本。
- `UnscaledAnimation` 的序列化字段仍是 `animation`，类型改成 `AnimationPlayback`，场景/prefab 已重绑。
- `RaceLevelSelection` 的 7 个 LevelCompleteLockAnimation 旧组件仍待后续批次。

## E6

`tools/screenshots` 目标 `ui/level_selection/Episode1LevelSelection`（1920x1080）before/after 完全相同（mean 0.000，0% over threshold）。按钮抖动只在输入时播放，静态截图用于确认转换未改变按钮外观。

## Testing

- `ButtonShakeCutoverTests`：4/4。
- 完整 PlayMode/EditMode 与 `tools/check.py` 见 PR。
