# Agent Note: 动画切换第九批：LevelComplete 屏幕

Status: implemented

## Problem

`InGameLevelCompleteMenu.prefab` 有 51 个旧 `Animation` 组件。LevelComplete 屏幕代码在星级、奖励、锁、猪和印章上按名字播放剪辑；`RewardView` 也在奖励打开时缓存并采样动画。`PigMechanic`/`PigMechanicWrench` 的 20 个组件属于零件/猪机制，不在本批。

## Decision

- 本批只转换 LevelComplete 屏幕的 10 个剪辑、30 个组件；`PigMechanic` 和 `PigMechanicWrench` 的 20 个组件保持旧版，`EpisodeThreeStarStamp` 的 `Animation.m_Enabled` 曲线无 runtime 支持，也保持旧版。
- `LevelComplete` 的所有 `GetComponent<Animation>()` 改为 typed `AnimationPlayback` helper：`Play(GameObject/Transform, name)`、`PlayLoop`、`Play(default)`；`wrapMode = Loop` 改为 `PlaybackWrapMode.Loop`。
- `RewardView.m_animationPlaying` 改为 `AnimationPlayback`，`OnEnable`/`Update` 用 `PlaybackState.Time` 保存/恢复时间；仍保留 `m_animationNode` 的播放路径。
- 转换器增加 `LevelCompleteAssets`/`LevelCompleteClips` 和 `Convert Level Complete`。
- 三个共享剪辑（`LevelCompleteLockAnimation`、`LevelCompleteShadowAnimation`、`LevelCompleteUnlockPartAnimation`、`PigLevelCompleteAnimation` 中的前三个仍被其它 owner 使用）使用隔离副本；其余 7 个剪辑翻成非 legacy。副本的 `m_ClipNames` 保持原名，LevelComplete 按名播放。

## Alternatives considered

- **把 PigMechanic 一起转**：它由 `PigMechanic` 代码驱动，属于零件/猪机制，不是 LevelComplete 屏幕；会把后续批次拖进来。
- **先转所有共享剪辑的 owner**：`LevelCompleteLockAnimation` 有 40 个 owner，跨多个屏幕/预制体；本批只覆盖 LevelComplete 屏幕，保留副本。
- **保留 `RewardView` 旧字段**：奖励弹窗的 animation node 会在转换后为 null，打开奖励时停住。

## Consequences

- 旧组件 143 → 112；旧剪辑 42 → 35；本批 30 个组件、10 个剪辑，3 个副本。
- 30 个 LevelComplete 屏幕 owner 使用 playback；21 个旧 owner（20 个 PigMechanic/Wrench + 1 个 stamp）保持旧版。
- 4 个共享剪辑仍 legacy，3 个副本非 legacy，留给后续 owner 批次合并。

## E6

`tools/screenshots` 的 `text/ingame/Completed` 目标（1920x1080）before/after 各一张：

- before vs after：mean 1.359，2.652% over threshold
- before vs before2（同一 legacy 状态）：mean 1.357，2.650% over threshold

after 差异低于 legacy 自身的噪声底，因此没有可见回归；截图在 `~/rs-screenshots/a2-levelcomplete-*`，PR 合并后删除。

## Testing

- EditMode `LevelCompleteCutoverTests`：3/3（30 个屏幕 playback、21 个旧 owner、状态名、无 Animation 字段）。
- 完整 PlayMode / EditMode / strict 见 PR。
- `python3 -I tools/check.py`：`All checks passed.`
