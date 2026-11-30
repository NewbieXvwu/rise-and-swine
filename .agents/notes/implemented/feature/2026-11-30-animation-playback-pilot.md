# Agent Note: 动画播放试点（AnimationPlayback）

Status: implemented

## Problem

旧版 `UnityEngine.Animation` 组件仍是游戏里唯一的动画播放路径，但项目要在 Unity 6.7/7.0 上把动画迁移到 Playables。A1 试点必须先证明新后端能覆盖普通剪辑、游戏里唯一的交叉淡化、手动 UI 采样、两个内置剪辑事件、运行时动态完成事件和三只鸟 prefab，同时不改变物理、事件接收者名字和现有数据。A2 才会做批量切换，所以试点不能改动未迁移的 owner。

## Decision

- 新增 `RiseAndSwine.Modding` 程序集，`AnimationPlayback`、`PlaybackState`、`PlaybackEvent` 和项目自有的枚举放在这里。当前仓库还没有 Modding 的完整 asmdef 拆分和 `PublicAPI.txt` 快照；A2 前要补上快照和版本号，本试点只建立程序集与命名空间。
- `AnimationPlayback` 在第一次求值时创建私有 `PlayableGraph` 和一个没有 controller/avatar 的 `Animator`，根运动和 IK 关闭。图从不 `Play()`；每帧把每个状态的原始游标写入 `AnimationClipPlayable.SetTime`，设置层内归一化权重，再 `Evaluate(0f)`。这样同步采样、暂停和手动 seek 都由适配器控制，不会和原生播放时钟双重推进。
- `AnimationClipPlayable` 不接受 legacy 剪辑：实测会抛 `ArgumentException: Legacy clips cannot be used in Playables`。转换器在改 `AnimationClip.legacy` 之前把每个剪辑的 `wrapMode` 记进组件的 `m_ClipWrapModes`；如果剪辑还被未迁移的 `Animation` 引用，先复制成 `Assets/AnimationClip/Playback/*_Playback.anim`，只把副本改成非 legacy。
- 状态游标保留原始有符号时间，wrap 只在求值时应用。`Default` 的有效 wrap 优先级用旧组件实测确定：状态显式值 > 剪辑记录值 > 组件值 > `Once`。这比计划正文写的“状态 > 组件 > 剪辑”更具体；旧引擎在剪辑自身有非 Default wrap 时会忽略组件 wrap，只有剪辑是 Default 时才用组件值。
- 事件不依赖 Animator 原生派发。适配器用自己的事件游标，在游标前进的方向上按位置排序并派发；先按名字调用同一 GameObject 上的接收者（支持无参数、`AnimationEvent` 和 `PlaybackEvent` 三种签名），再触发 `EventFired`。同时间事件按资产顺序倒序，循环边界先剪辑末尾再时间 0，与旧引擎实测一致。`Sample()` 只写姿态，不推进也不派发事件。
- 层内活动状态的权重先求和再归一化，和旧引擎的逐曲线归一化一致；交叉淡化从当前权重开始，目标权重比源晚一个 tick 开始变化，匹配旧引擎 `AnimationState.weight` 的轨迹。淡出到 0 的状态停用并回到游标 0；`Stop()` 保留当前权重，自动完成把权重归零。
- Editor 转换器替换 `Animation`、保留剪辑顺序和空槽、把 `playback` 字段写进 `AnimationHandler`，并在销毁旧组件前检查遗漏的序列化引用。`AnimationHandler` 暂时同时保留旧 `animation` 字段和新 `playback` 字段；未迁移的 owner 继续走旧路径，A2 再删旧字段。
- 试点只转换三只鸟 prefab 的 Visualization 和根组件、`CrossPromotionOverlay.prefab` 和 `StarLevelTransition.unity`。`Bird.JumpToSlingshot` 改成同步 `Sample()`，调用顺序、`FixedUpdate` 位置和位置计算顺序不变。`CrossPromotionOverlay.CloseDialog` 改用新组件；`DisableAfterAnimation` 和手动 UI 采样脚本不改，用 PlayMode 对照测试覆盖它们的序列。
- 事件接收者名字保持 `DismissDialog`、`LoadLevel`、`OnAnimFinished` 不变。转换器只改组件类型和序列化字段，不碰剪辑事件表。

## Alternatives considered

- **继续用旧 `Animation`，只在外面包一层**：不能证明 Playables 的位级采样、事件时序和交叉淡化，A2 没有可用的后端。
- **用 AnimatorController 和状态机**：需要新增控制器资产、重绑曲线、改事件路径和状态机语义，改动面远大于试点，而且会改变现有 owner 的播放方式。
- **只用 `AnimationClip.SampleAnimation`**：鸟的同步采样能过，但没有混合、层、队列和统一的时钟，不能作为 A2 的后端。
- **让 `graph.Play()` 自己推进**：会和手动游标双重推进，原生事件派发也不可控；因此适配器从不启动图的原生播放。
- **保持 legacy 剪辑不变**：`AnimationClipPlayable.Create` 直接拒绝 legacy 剪辑，方案不可行。

## Consequences

- **收益**：三只鸟的根位置采样与旧组件逐位一致；strict physics replay 通过；事件顺序、交叉淡化权重和手动采样由 PlayMode 对照测试固定下来。转换器和隔离副本规则可以直接复用到 A2。
- **代价与已知边界**：自动播放的时钟在 `Update`/`FixedUpdate`，旧 `Animation` 在动画更新阶段；事件在跨边界时可能差一帧，交叉淡化的目标权重也晚一个 tick。`PlaybackCulling.BasedOnRenderers`、多层叠加语义、瞬时队列句柄的生命周期和 `animatePhysics` 尚未在真实内容上验证。转换器目前只处理试点资产，`RiseAndSwine.Modding` 还没有 SemVer 快照；这些都在 A2 前补齐。
- **未迁移的共享剪辑**：转换器会复制成隔离副本，所以旧 owner 继续看到 legacy 剪辑；代价是剪辑资产会出现两份，A2 完成所有 owner 后要合并。
- **测试资产**：鸟的旧采样位模式来自转换前的 legacy 组件，保存在 `Assets/Tests/Animation/BirdSampleBaseline.cs`；它不是运行时数据，只用于试点回归。

## Testing

- `python3 -I tools/check.py`：通过（提交前运行）。
- PlayMode `AnimationPlaybackParityTests`：7 个用例对照旧组件和新组件的状态、时间、事件顺序、交叉淡化、手动采样、反向播放、打断和运行时完成事件，全部通过。
- PlayMode `BirdSampleTests`：三只鸟在 0–4 秒的 41 个采样点上根位置逐位一致；`AnimationHandler` 的 Sleep/Normal 交叉淡化权重达到预期。
- PlayMode `PhysicsReplayTests.Strict`（rebase 到含每关独立物理场景的 main 后，全新 batch 进程）：277 关、607 次尝试、133.00 秒，与签入基线一致。
- `tools/screenshots`：转换前后同尺寸、同过滤器（`^level/Episode1LevelSelection/01`）的截图对比，构造画面和 `/run` 画面都是 2 张、0 失败、平均绝对差 0.000、超阈值像素 0.000%、最大差 0；说明鸟的运行时姿态在截图边界上逐像素一致。其他目标在 batch Editor 里会等待超时，未作为验收依据。
