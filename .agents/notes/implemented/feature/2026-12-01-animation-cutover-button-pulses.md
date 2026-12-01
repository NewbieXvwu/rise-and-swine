# Agent Note: 动画切换第六批：ButtonPulse

Status: implemented

## Problem

`ButtonPulse` 是真正的按钮行为，不只是视觉：`ButtonPulse.cs` 自己缓存 `Animation`，`LevelSelector` 在生成箱子时 `GetComponent<Animation>().Play()`，`LeaderboardCupInfo` 在杯图标出现/消失时播放/停止，`PlayerProgressBar` 通过序列化字段 `pulseAnimation` 控制进度条脉冲。共享剪辑 `ButtonPulse` 在 37 个资产里有 61 个 owner（另有 `MainMenu` 1 个），必须先改代码路径，再删旧组件。

## Decision

- `ButtonPulse` 改为优先 `AnimationPlayback`，不再 `RequireComponent(AnimationPlayback)`；转换器负责加组件，属性会让 Unity 在加载 prefab 时提前加一个空 playback，反而让转换器把 owner 当成已转换。
- 保留同 `GoalBox` 的过渡 fallback：没有 playback 时用旧的 `Animation` 播放/停止。`EpisodeSelection` 的 KingPigFeedButton 仍是旧 owner，B7 转换最后一批后删除 fallback。
- `LevelSelector`、`LeaderboardCupInfo`、`PlayerProgressBar` 都改为 typed playback；`PlayerProgressBar` 的序列化字段先清空、转换后重新指向新 playback。字段仍叫 `pulseAnimation`，运行时对 null 做保护。
- 批次排除 `MainMenu`，并留下 3 个已知 owner：`InGameLevelCompleteMenu`（祖先 `LevelComplete` 仍用旧 API）和 `EpisodeSelection` 两个（祖先 `CompactEpisodeSelector` 仍用旧 API）。原剪辑因此保持 legacy，已转换的 58 个 owner 使用 `Assets/AnimationClip/Playback/ButtonPulse_Playback.anim`。
- 修复转换器：`m_ClipNames` 必须写原剪辑名，不能写隔离副本名。否则 `ButtonPulse.Pulse()` 按 `"ButtonPulse"` 播放时会找不到状态。
- 转换器新增 `ButtonPulseAssets`/`ButtonPulseClips`、`Convert Button Pulses` 和 ResourceBar 的准备/重绑步骤。

## Alternatives considered

- **把 MainMenu、LevelComplete、CompactEpisodeSelector 一起转**：会把 MainMenu 的其它剪辑、LevelComplete 的星级/猪/奖励和 CompactEpisodeSelector 的 `Sandbox_Toggle` 拖进本批，超出 ButtonPulse 范围；这些留给各自批次。
- **保留 `RequireComponent(typeof(AnimationPlayback))`**：Unity 在 `LoadPrefabContents` 时自动加空 playback，`IsSkipped` 直接跳过旧组件，导致 7 个 owner 静默不转换；属性移除后由转换器显式添加。
- **保留副本名作为状态名**：运行时代码按 `"ButtonPulse"` 播放，副本名会是 `"ButtonPulse_Playback"`，所有按钮脉冲都会失效。

## Consequences

- 旧组件 226 → 168（58 个转换；`MainMenu`、`InGameLevelCompleteMenu`、`EpisodeSelection` 的 4 个仍为旧版）。
- 原 `ButtonPulse` clip 仍 legacy；`ButtonPulse_Playback` 非 legacy，58 个 owner 使用它。
- 后续 `MainMenu` / `LevelComplete` / `CompactEpisodeSelector` 批次需要把剩余 owner 转换，并最终删除副本。
- `PlayerProgressBar` 的 `pulseAnimation` 现在指向 `AnimationPlayback`，序列化数据已重绑。

## Testing

- EditMode `ButtonPulseCutoverTests`：4/4（58 个 owner、状态名、原剪辑 legacy、副本非 legacy、ResourceBar 字段、无缓存 `Animation` 字段）。
- PlayMode `ButtonPulseLegacyFallbackTests`：1/1（旧 owner 的 `Pulse()` 仍启动 `Animation`）。
- 完整 PlayMode：52/52 通过（89.77 秒）。
- 完整 EditMode：115/115 通过（350.82 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（172.30 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
