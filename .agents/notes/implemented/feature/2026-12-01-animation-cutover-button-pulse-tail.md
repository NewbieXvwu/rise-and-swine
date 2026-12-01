# Agent Note: 动画切换第七批：ButtonPulse 收尾

Status: implemented

## Problem

B6 留下了四个旧 `ButtonPulse` owner：`MainMenu` 1 个、`InGameLevelCompleteMenu` 1 个、`EpisodeSelection` 2 个。它们的祖先还有 `MainMenu`、`LevelComplete`、`CompactEpisodeSelector` 的旧 `Animation` 代码，但这些代码分别操作根对象、奖励/星级/猪或 `Sandbox_Toggle`，不会查找这四个 ButtonPulse 组件。B6 的过渡 fallback 还让 `ButtonPulse` 在无 playback 时继续操作旧组件。

## Decision

- B7 只转换这四个 owner，剪辑仍为 `ButtonPulse`。转换器新增 `ButtonPulseTailAssets` 和 `ConvertButtonPulseTail()`。
- 给 `ConvertBatch` 增加显式的 `ignoredConsumers` 参数；B7 只对 `MainMenu`、`LevelComplete`、`CompactEpisodeSelector` 放行祖先消费者检查。YAML 序列化引用检查仍然生效，四个 owner 都是 0 reference。
- 转换后删除 `ButtonPulse` 的 `m_legacyAnimation` fallback；`ButtonPulse` 现在只接受 `AnimationPlayback`。
- 原 `ButtonPulse.anim` 翻成非 legacy；`ButtonPulse_Playback` 仍服务 B6 的 58 个 owner，后续 cleanup 已把 owner 改回原剪辑并删除副本。

## Alternatives considered

- **先整体移植 MainMenu/LevelComplete/CompactEpisodeSelector**：会把菜单、关卡完成星级/猪/奖励、Sandbox_Toggle 等大量剪辑拉进本批，超出四个 owner 的收尾范围。
- **继续保留 fallback**：四个 owner 转换后就再没有旧 owner，fallback 只会掩盖未来遗漏；B7 明确删除它。
- **直接手改四个组件**：绕过转换器的事务、共享剪辑和引用检查；用显式 ignored-consumers 参数仍保留这些保护。

## Consequences

- 旧组件 168 → 164，旧剪辑 46 → 45。
- 62 个 ButtonPulse owner 全部使用 `AnimationPlayback`；原剪辑非 legacy，B6 副本仍非 legacy。
- `MainMenu`、`LevelComplete`、`CompactEpisodeSelector` 的其它旧组件/剪辑保持不变，留给后续批次；它们的代码不能假设这四个 ButtonPulse owner 仍是旧组件。
- `ButtonPulse` 不再有旧版 fallback。

## Testing

- EditMode `ButtonPulseCutoverTests`：4/4（62 owner、原剪辑非 legacy、无旧引用、`ResourceBar` 字段、无 `m_animation`/`m_legacyAnimation` 字段）。
- 完整 PlayMode：51/51 通过（79.41 秒）。
- 完整 EditMode：116/116 通过（293.83 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（125.95 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
