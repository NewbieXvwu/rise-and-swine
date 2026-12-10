# Agent Note: AnimationPlayback 行为对齐修复

Status: implemented

## Problem

A2 前三批转换后，GPT 对 `AnimationPlayback` 做了一次回顾审查，发现的问题会在下一批（`GoalVanishing`）变成真实回归：`GoalBox.OnGoalEnter()` 仍按 `GetComponent<Animation>().Play()` 取组件，转换后这里会抛异常，`NotifyGoalReached()` / `DisableGoal()` 不再执行。除此之外，Once 末尾、同步采样、反向事件顺序、事件参数、转换器的 `m_Enabled`、材质实例所有权、Renderer 曲线和每帧分配都需要和旧版逐项对齐。

这些问题不转换任何新资产，但必须在继续下一批之前修完，否则后面每一批都会继承同样的错误。

## Decision

- **代码路径先于资产**：`GoalBox` 的 `OnGoalEnter` 改成 typed `AnimationPlayback` 优先、`Animation` 回退，仍保留原来的调用位置。转换器现在先扫描全项目 `.prefab`/`.unity`/`.asset` 的 YAML 文本，按 `{fileID}`（同文件）和 `{fileID, guid}`（跨文件，含 prefab override）统计每个 `Animation` 组件的引用；只要还有任何序列化字段指向它，就拒绝转换并记录。转换器不做自动 rebind：批次必须在自己的 PR 里把消费字段改成 `AnimationPlayback` 并在数据里接好，然后才运行转换。`LegacyAnimationConsumers` 只保留为同对象运行时 `GetComponent<Animation>` 的第二层拒绝。
- **Once 末尾**：旧版从 0.9 s 用 0.2 s 跨过 1 s 末尾时采样精确末尾；`timeScale=0`（真实 delta 0）停在 0.99 s 时不完成。实现只在 `delta != 0` 时允许 `1e-6` 的浮点补偿，`delta == 0` 必须 `time` 真正到达末尾。
- **首次采样**：实测旧版 `Play()` 返回时姿势仍是上一帧，下一动画阶段才出现首帧；`AnimationPlayback.Play/CrossFade/Blend` 不再同步 `EvaluateNow()`，`Sample()` 仍是显式同步接口。停用再启用的第一帧也按旧版重播，测试覆盖。
- **事件**：反向跨过多个事件时按时间降序派发；一个回调禁用组件后，后续待派发事件停止，和旧版一致。接收者不是无参、`AnimationEvent` 或 `PlaybackEvent` 时，记录错误并指出事件名和接收者，而不是静默跳过。
- **共享剪辑**：只有全项目所有 owner 都在本批转换时，原剪辑才翻成非 legacy；否则原剪辑保持 legacy 并记录，转换后的 owner 使用隔离副本，副本再按自己的全项目引用检查决定是否翻转。重跑会从 `m_Clips` 和 `m_Clip` 收集已有 playback 剪辑，但不预填 `clip -> clip` 映射，仍走同一个全项目检查。`AlreadyConvertedClips` 不放宽 `IsOwned`。
- **转换器**：旧组件的 `enabled` 直接复制到 `AnimationPlayback.enabled`（组件禁用即不注册、不自动播放），不再维护同名序列化 bool。失败时记录已经保存的资产并提示 `git checkout -- ...`。
- **材质**：实测旧版 `Material._Color` 曲线会通过 `renderer.material` 建实例，原始共享材质不变，`MaterialPropertyBlock` 为空。适配器做同样的事，并且**从不销毁**实例；生命周期交给拥有者和场景卸载。`GoalBox.Start()` 缓存的实例因此不会被误删。
- **Renderer 曲线**：转换器接受 `typeof(Renderer).IsAssignableFrom(binding.type)` 的 `m_Enabled` 和 `material.*` 绑定，运行时按同一时钟把 `m_Enabled` 转成 `renderer.enabled`，`_Color` 通道写材质。
- **状态变化重新注册**：`state.Enabled/Weight/Time/Speed` 改变时按 `HasWork` 重新注册或移除，Once 完成被 PlayerLoop 摘掉后，再次 `Enabled = true` 仍会继续推进。
- **分配**：PlayerLoop 用 `s_Installed` 标志避免每帧 `GetCurrentPlayerLoop()`；`Update` 只在未安装时查询，状态回调走 `Register` 时也直接返回已安装路径。快照数组复用并在 `finally` 清空；`Tick` 复用状态/事件/命中列表；稳态测试用真实 PlayerLoop 驱动三个组件。
- **回归测试**：`AnimationPlaybackParityFixTests`（Once 跨末尾、0.9999 暂停、同步、停用重启用、反向事件、同帧禁用后停止派发、空闲重注册、事件参数、材质实例、Renderer 阈值、真实 PlayerLoop 稳态 GC）和 `AnimationPlaybackConverterParityTests`（禁用状态、YAML 引用拒绝、rerun 共享剪辑、MeshRenderer 曲线）。

## Alternatives considered

- **保留 `1e-4` 末尾容差**：暂停的 Once 状态也会完成并触发 end event，和旧版不一致；不能接受。
- **继续在 `Play()` 里同步采样**：调用方在 `Play()` 后立刻停用对象时会先写一帧姿势，旧版不会；测试能直接看出差异。
- **把材质实例一律当作适配器所有**：旧版从不销毁 `renderer.material` 实例；适配器也不销毁，避免删掉 `GoalBox.Start()` 缓存的同一实例。
- **用 MaterialPropertyBlock**：旧版实测不是 property block，使用它会改变 `sharedMaterial` 的可见性和 `GoalBox` 的缓存行为。
- **只靠手写消费者名单**：会漏掉 `PlayerProgressBar.pulseAnimation` 这类跨对象序列化字段；结构性引用扫描是主守卫，名单只处理无法解析的运行时 lookup。

## Consequences

- **收益**：Once 末尾、首帧时序、停用重启用、反向事件、事件中断、空闲重注册和材质/Renderer 曲线都有旧版对照测试；下一批 `GoalVanishing` 的 `GoalBox` 路径已经能走 `AnimationPlayback`，转换器会拒绝仍有 `Animation` 序列化字段的 owner。
- **代价与边界**：YAML 引用扫描和 `AnimationIds` 映射在 batch 开始时遍历所有 prefab/场景，batch 工具会慢几秒；任何残留引用都会拒绝，不会自动接数据。材质曲线仍只支持 `_Color` 四个通道；`m_Enabled` 曲线用 `> 0.5` 判定，和旧版布尔曲线的实测一致。
- **A2 收尾**：全部批次完成后还要加 namecheck 规则，禁止游戏代码直接使用 `UnityEngine.Animation`；本 PR 只做运行时和转换器的行为对齐，不提前启用会命中现有 292 个旧组件的检查。
- **转换器已删除**：12-10 A2 全部完成后，`AnimationPlaybackConverter` 和 `AnimationPlaybackConverterParityTests` 已删除，其中自身 `m_Enabled` 曲线的运行时断言搬进 `AnimationPlaybackParityFixTests`（[删掉只为一次迁移写的测试](../testing/2026-12-10-prune-temporary-tests.md)）。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- PlayMode `AnimationPlaybackParityFixTests`：10/10 通过。
- PlayMode `AnimationPlaybackParityTests`：10/10 通过。
- EditMode `AnimationPlaybackConverterParityTests`：5/5 通过。
- 完整 PlayMode：42/42 通过（17.38 秒）。
- 完整 EditMode：102 个测试，99 通过、3 inconclusive、0 失败（438.19 秒）。
- `MaskSampleTests` / `MaskPlaybackTests` 在首帧时序和材质生命周期修改后仍通过。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（199.20 秒）。
- 打包 player 未在本地重跑；转换器/运行时改动由完整 EditMode、PlayMode 和 strict 覆盖。
