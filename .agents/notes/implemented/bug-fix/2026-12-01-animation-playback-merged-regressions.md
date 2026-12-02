# Agent Note: 修复已合并动画批次的三个回归

Status: implemented

## Problem

GPT 在 `f138d6ed` 上发现三处已合并批次的问题：

1. `StarLevelTransition` 的 Hat 色变黑失效：`StarLevelMapTransition` 的 `_Color.r/g/b` 曲线没有被写进 Hat 的 `m_MaterialCurves`，Playables 不采样 Material binding。
2. Editor 物理回放恢复 player loop 后，自动播放可能停住：回放期间安装的系统被 `PlayerLoop.SetPlayerLoop(priorLoop)` 丢掉，但 `s_Installed` 仍为 true。
3. MainMenu 的 `gearButtonAnimation` 被转换流程留成 null，`OpenShop()` 不再在齿轮动画期间拦截。

## Decision

- **材质曲线**：给 `StarLevelTransition` 的 Hat playback 补上三条 `_Color` 曲线；新增 `AnimationPlaybackConverter.RepairMaterialCurves()` 做同样的修复。转换器现在用 `ValidateMaterialCurves` 校验每个 Material/Renderer binding 都有对应 `m_MaterialCurves` 条目，缺失就抛错而不是静默保存。`AuthoredAnimationAssetTests` 固定场景组件有 3 条曲线；新的 PlayMode `MaterialCurvePlaybackTests` 用真实 Hat material/clip 断言 t=0 / t=2 的颜色为 legacy 曲线值 `(1,1,1)` / `(0.863745, 0.9474021, 0.9172696)`。
- **Player loop**：新增 `AnimationPlayback.RefreshPlayerLoopInstallation()` / `AnimationPlaybackPlayerLoop.RefreshInstallation()`，从实际 `PlayerLoop.GetCurrentPlayerLoop()` 重读安装状态。`PhysicsReplay` 在设置 replay loop 和恢复 prior loop 时都调用它；`PlayMode` 测试不再反射改 `s_Installed`，而是调用真实的 `PhysicsReplay.RestorePlayerLoop(without)`。
- **MainMenu gear**：把 `gearButtonAnimation` 恢复到 GearButton 的 playback fileID；`MainMenuAnimationCutoverTests` 固定字段非 null。转换器的 rebind 现在找不到 MainMenu/Gear 或 PartSecret playback 时记录 error，而不是静默。
- 新增 EditMode `AnimationReferenceNullGuardTests`：遍历全部 prefab/scene YAML，按脚本类型找出声明为 `Animation` 或 `AnimationPlayback` 的字段，任何 `fileID: 0` 都失败。对照 pre-A2 `f24cde47` 后当前没有合法的 null 字段，allowlist 为空。已扫描 `gearButtonAnimation`/`pulseAnimation`/`onTapAnimation`，除已修的 gear 外没有其它 null。

## Alternatives considered

- **让 Playables 直接采样 Material binding**：Unity 的 `AnimationClipPlayable` 本来就不写 Material；保留 `m_MaterialCurves` 是既有适配器设计。
- **每帧查询 PlayerLoop**：会重新引入每帧分配，违背之前 512 字节测试；改为回放恢复边界刷新，且刷新本身读真实 loop。
- **继续用 s_Installed 反射测试**：掩盖真实回放路径；测试现在走 `PhysicsReplay.RestorePlayerLoop`。

## Consequences

- 旧 Hat 色变黑恢复；转换器以后遇到缺失 Material 曲线会拒绝保存。
- 物理回放后自动播放会重新安装；每帧稳态仍不查询 player loop。
- MainMenu gear 拦截恢复；转换器对缺失重绑会报错。

## Testing

- PlayMode `MaterialCurvePlaybackTests`：1/1。
- PlayMode `AnimationPlaybackParityTests.PlayerLoopRestoreReinstallsAutomaticPlayback`：1/1。
- EditMode `AuthoredAnimationAssetTests.StarLevelTransitionKeepsItsLoadLevelEvent`：1/1。
- EditMode `MainMenuAnimationCutoverTests`：4/4。
- EditMode `AnimationReferenceNullGuardTests`：1/1（当前 0 个 null 字段）。
- 完整 PlayMode：52/52 通过（80.30 秒）。
- 完整 EditMode：124/124 通过（362.54 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（148.49 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
