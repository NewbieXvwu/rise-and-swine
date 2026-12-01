# Agent Note: 合并动画隔离副本

Status: implemented

## Problem

A2 的批次在没有覆盖剪辑全部 owner 时使用了两个隔离副本：

- `ButtonPulse_Playback.anim`：B6 给 58 个已转换 owner 使用，原 `ButtonPulse.anim` 留给 B7 的 4 个 owner。
- `LoadingIndicatorRoll_Playback.anim`：B2 给 7 个已转换 owner 使用，原剪辑留给 `DailyChallengeDialog`/`MainMenu`。

B7 之后两个原剪辑都已是非 legacy，且没有 legacy owner；副本只是重复数据，会让后续 namecheck、clip 计数和资源审计继续看到两个“临时”剪辑。

## Decision

- 把所有 `m_Clip`/`m_Clips` 中指向副本的 GUID 改成原剪辑 GUID；不改 `m_ClipNames`，所以运行时的状态名保持 `ButtonPulse` / `LoadingIndicatorRoll_Playback` 不变。
- 删除两个副本、它们的 `.meta`，以及空的 `Assets/AnimationClip/Playback` 文件夹和 `.meta`。
- 更新测试：
  - `ButtonPulseCutoverTests` 不再加载/断言副本，改为断言副本已删除。
  - `LoadingIndicatorCutoverTests` 按 owner 的状态名 `LoadingIndicatorRoll_Playback` 查找，但 `Clip.name` 现在是 `LoadingIndicatorRoll`；原剪辑保留长度/曲线/事件断言，副本路径断言改为已删除。

## Alternatives considered

- **保留副本直到 A2 结束**：两个剪辑都已完全转换，副本没有存在理由；继续保留只会让“还剩多少剪辑”失真。
- **重命名副本为原剪辑**：会覆盖原剪辑的 GUID/引用，风险高于逐引用改 GUID。
- **改 `m_ClipNames`**：`LoadingIndicatorRoll_Playback` 是 B2 转换时写入的状态名，没有代码按名字读取它；改名字没有收益，还会多一次行为变化。

## Consequences

- 旧剪辑 45 → 43（删除两个非 legacy 副本）。
- 65 个 owner 资产（35 个 ButtonPulse + 6 个 LoadingIndicator 资产，含重叠）改为引用原剪辑；`m_ClipNames` 未变。
- `Assets/AnimationClip/Playback/` 目录消失。
- `LoadingIndicatorRoll` 的状态名仍是 `LoadingIndicatorRoll_Playback`，这是当前 shader/动画数据的一部分，不是剪辑名。

## Testing

- EditMode `ButtonPulseCutoverTests`：4/4。
- EditMode `LoadingIndicatorCutoverTests`：3/3。
- 完整 PlayMode：51/51 通过（84.61 秒）。
- 完整 EditMode：118/118 通过。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（115.85 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
