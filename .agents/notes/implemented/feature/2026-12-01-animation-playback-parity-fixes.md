# Agent Note: AnimationPlayback 行为对齐修复

Status: implemented

## Problem

A2 前三批转换后，GPT 对 `AnimationPlayback` 做了一次回顾审查，发现的问题会在下一批（`GoalVanishing`）变成真实回归：`GoalBox.OnGoalEnter()` 仍按 `GetComponent<Animation>().Play()` 取组件，转换后这里会抛异常，`NotifyGoalReached()` / `DisableGoal()` 不再执行。除此之外，Once 末尾、同步采样、反向事件顺序、事件参数、转换器的 `m_Enabled`、材质实例所有权、Renderer 曲线和每帧分配都需要和旧版逐项对齐。

这些问题不转换任何新资产，但必须在继续下一批之前修完，否则后面每一批都会继承同样的错误。

## Decision

- **代码路径先于资产**：`GoalBox` 的 `OnGoalEnter` 改成 typed `AnimationPlayback` 优先、`Animation` 回退，仍保留原来的调用位置。转换器增加 `LegacyAnimationConsumers` 保护名单；owner 自己或祖先上还有 `ButtonPulse`、`DisableAfterAnimation`、`LevelComplete` 这类已知仍在调用 `Animation` 的组件时，转换器拒绝转换并记录 skipped，不翻剪辑。`GoalBox` 已移植，所以不在名单里。
- **Once 末尾**：旧版在真正跨过末尾时采样精确末尾；暂停在 `0.9999` 时不会完成。实现只在 `delta != 0` 时允许 `1e-6` 的浮点补偿，`delta == 0` 必须 `time` 真正到达末尾。这样既保留逐帧累计的旧版帧号，也不会让暂停状态误触发 end event。
- **首次采样**：实测旧版 `Play()` 返回时姿势仍是上一帧，下一动画阶段才出现首帧；`AnimationPlayback.Play/CrossFade/Blend` 不再同步 `EvaluateNow()`，`Sample()` 仍是显式同步接口。停用再启用的第一帧也按旧版重播，测试覆盖。
- **事件**：反向跨过多个事件时按时间降序派发；接收者不是无参、`AnimationEvent` 或 `PlaybackEvent` 时，记录错误并指出事件名和接收者，而不是静默跳过。
- **转换器**：复制旧组件的 `m_Enabled` 到 `m_AnimationEnabled`（不能叫 `m_Enabled`，会与 `MonoBehaviour` 基类字段冲突）。失败时记录已经保存的资产并提示 `git checkout -- ...`。重新运行时把已有 `AnimationPlayback` 的剪辑收进 `AlreadyConvertedClips`，避免把已经转换的 owner 当成外部引用。
- **材质**：实测旧版 `Material._Color` 曲线会通过 `renderer.material` 建实例，`sharedMaterial` 改变，`MaterialPropertyBlock` 为空。适配器沿用同一实例；只有 `renderer.material` 确实新建了实例（调用前 `sharedMaterial` 与返回实例不同）才在销毁时清理。`GoalBox.Start()` 缓存的实例因此不会被误删。
- **Renderer 曲线**：转换器接受 `typeof(Renderer).IsAssignableFrom(binding.type)` 的 `m_Enabled` 和 `material.*` 绑定，运行时按同一时钟把 `m_Enabled` 转成 `renderer.enabled`，`_Color` 通道写材质。
- **分配**：PlayerLoop 复用快照数组；`Tick` 复用状态/事件/命中列表；材质绑定缓存目标 Renderer、属性名和通道；无活跃状态的组件不再注册/遍历。
- **回归测试**：新增 `AnimationPlaybackParityFixTests`（Once、同步、停用重启用、反向事件、事件参数、材质所有权、Renderer 曲线、稳态 GC）和 `AnimationPlaybackConverterParityTests`（`toonsbutton_cn` 的 `m_Enabled`、MeshRenderer 曲线、保护名单）。

## Alternatives considered

- **保留 `1e-4` 末尾容差**：暂停的 Once 状态也会完成并触发 end event，和旧版不一致；不能接受。
- **继续在 `Play()` 里同步采样**：调用方在 `Play()` 后立刻停用对象时会先写一帧姿势，旧版不会；测试能直接看出差异。
- **把材质实例一律当作适配器所有**：`GoalBox.Start()` 先缓存同一实例，适配器销毁会把仍在滚动纹理的材质删掉；必须区分“调用前已有实例”和“本次新建”。
- **用 MaterialPropertyBlock**：旧版实测不是 property block，使用它会改变 `sharedMaterial` 的可见性和 `GoalBox` 的缓存行为。
- **对所有 `Animation` 代码路径做静态扫描**：转换器是 Editor 工具，运行时没有完整调用图；先用已知消费者名单做保守保护，下一批移植一个就从名单删一个。

## Consequences

- **收益**：Once 末尾、首帧时序、停用重启用、反向事件和材质/Renderer 曲线都有旧版对照测试；下一批 `GoalVanishing` 的 `GoalBox` 路径已经能走 `AnimationPlayback`，转换器也会在仍有已知旧代码时拒绝转换。
- **代价与边界**：`LegacyAnimationConsumers` 是保守名单，不是完整调用图；新增旧代码路径时要同步加入。材质曲线仍只支持 `_Color` 四个通道；`m_Enabled` 曲线用 `> 0.5` 判定，和旧版布尔曲线的实测一致。
- **A2 收尾**：全部批次完成后还要加 namecheck 规则，禁止游戏代码直接使用 `UnityEngine.Animation`；本 PR 只做运行时和转换器的行为对齐，不提前启用会命中现有 292 个旧组件的检查。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- PlayMode `AnimationPlaybackParityFixTests`：7/7 通过。
- PlayMode `AnimationPlaybackParityTests`：10/10 通过。
- EditMode `AnimationPlaybackConverterParityTests`：3/3 通过。
- 完整 PlayMode：39/39 通过（15.99 秒）。
- 完整 EditMode：101 个测试，100 通过、1 skipped、0 失败。
- `MaskSampleTests` / `MaskPlaybackTests` 在首帧时序修改后仍通过。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（195.41 秒）。
- 打包 macOS capture player：`ui/main_menu` 和 `ui/level_selection/Episode1LevelSelection`，`failed` 为空、无超时。
