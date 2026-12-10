# Agent Note: 动画播放试点（AnimationPlayback）

Status: implemented

## Problem

旧版 `UnityEngine.Animation` 组件仍是游戏里唯一的动画播放路径，但项目要在 Unity 6.7/7.0 上把动画迁移到 Playables。A1 试点必须先证明新后端能覆盖普通剪辑、游戏里唯一的交叉淡化、手动 UI 采样、两个内置剪辑事件、运行时动态完成事件和三只鸟 prefab，同时不改变物理、事件接收者名字和现有数据。A2 才会做批量切换，所以试点不能改动未迁移的 owner。

## Decision

- 新增 `RiseAndSwine.Modding` 程序集，`AnimationPlayback`、`PlaybackState`、`PlaybackEvent` 和项目自有的枚举放在这里。当前仓库还没有 Modding 的完整 asmdef 拆分和 `PublicAPI.txt` 快照；本试点只建立程序集与命名空间。`PublicAPI.txt` 和 SemVer 检查属于 I4，任何公开 API 发布前必须补上，A2 前也要补版本号。
- `AnimationPlayback` 在第一次求值时创建私有 `PlayableGraph` 和一个没有 controller/avatar 的 `Animator`，根运动和 IK 关闭。图从不 `Play()`；每次求值把每个状态的原始游标写入 `AnimationClipPlayable.SetTime`，设置层内归一化权重，再 `Evaluate(0f)`。普通时钟的自动推进由插入到 `PreLateUpdate.LegacyAnimationUpdate` 后面的 PlayerLoop 系统驱动，和旧 `Animation` 在同一阶段、在所有 `Update` 之后运行；`Fixed` 时钟仍在 `FixedUpdate`，`Sample()` 保持同步。这样关闭动画的事件不会抢在本帧输入之前触发（例如 `DismissDialog` 和 `MainMenu` 的 Esc 处理），图也不会和原生播放时钟双重推进。
- `AnimationClipPlayable` 不接受 legacy 剪辑：实测会抛 `ArgumentException: Legacy clips cannot be used in Playables`。转换器在改 `AnimationClip.legacy` 之前把每个剪辑的 `wrapMode` 记进组件的 `m_ClipWrapModes`；如果剪辑还被未迁移的 `Animation` 引用，先复制成 `Assets/AnimationClip/Playback/*_Playback.anim`，只把副本改成非 legacy。
- 状态游标保留原始有符号时间，wrap 只在求值时应用。`Default` 的有效 wrap 优先级用旧组件实测确定：状态显式值 > 剪辑记录值 > 组件值 > `Once`。这比计划正文写的“状态 > 组件 > 剪辑”更具体；旧引擎在剪辑自身有非 Default wrap 时会忽略组件 wrap，只有剪辑是 Default 时才用组件值。
- 事件不依赖 Animator 原生派发。适配器用自己的事件游标，在游标前进的方向上按位置排序；每个 tick 先收集到待派发列表，遍历固定快照，等所有状态推进完再派发，订阅者调用 `AddClip`/`Stop` 不会改动正在遍历的列表。先按名字调用同一 GameObject 上的接收者（支持无参数、`AnimationEvent` 和 `PlaybackEvent` 三种签名），再触发 `EventFired`。同时间事件按资产顺序倒序，循环边界先剪辑末尾再时间 0，与旧引擎实测一致。`Sample()` 只写姿态，不推进也不派发事件。
- 层内活动状态的权重先求和再归一化，和旧引擎的逐曲线归一化一致；交叉淡化从当前权重开始，目标权重比源晚一个 tick 开始变化，匹配旧引擎 `AnimationState.weight` 的轨迹。淡出到 0 的状态停用并回到游标 0；`Stop()` 保留当前权重，自动完成把权重归零。
- Editor 转换器先扫描批次里的全部 owner，决定哪些组件会跳过；被跳过 owner 共享的剪辑先复制成隔离副本，绝不为转换中的 owner 翻转原剪辑的 `legacy`。每个剪辑的 `wrapMode` 和曲线长度在翻转前记录。转换器保留剪辑顺序和空槽、把 `playback` 字段写进 `AnimationHandler`，并在销毁旧组件前检查遗漏的序列化引用。`AnimationHandler` 暂时同时保留旧 `animation` 字段和新 `playback` 字段；未迁移的 owner 继续走旧路径，A2 再删旧字段。
- 试点只转换三只鸟 prefab 的 Visualization 和根组件、`CrossPromotionOverlay.prefab` 和 `StarLevelTransition.unity`。`Bird.JumpToSlingshot` 改成同步 `Sample()`，调用顺序、`FixedUpdate` 位置和位置计算顺序不变。`CrossPromotionOverlay.CloseDialog` 改用新组件；`DisableAfterAnimation` 和手动 UI 采样脚本不改，用 PlayMode 对照测试覆盖它们的序列。
- 事件接收者名字保持 `DismissDialog`、`LoadLevel`、`OnAnimFinished` 不变。转换器只改组件类型和序列化字段，不碰剪辑事件表。
- H0 名称守卫把 `AnimationPlayback` 当作旧 `Animation`：`tools/namecheck/AnimationChecks.cs` 从 prefab/scene YAML 读取 `m_Clip`/`m_Clips` 并要求事件接收者；`Assets/Tests/NameGuards/AnimationNameTests.cs` 通过 `SerializedObject` 读取同一列表，不实例化 prefab、不打开场景、不跑游戏代码。两边只接受适配器真正会调用的签名（无参数、`AnimationEvent`、`PlaybackEvent`），并各有 self-test 覆盖“重命名接收者”“加上适配器无法传入的参数”和“重命名字段”的失败路径。
- PlayerLoop 系统被 replay 恢复快照移除后可以重装：启用的组件在 `Update` 里每帧做一次很便宜的 `EnsureInstalled` 检查，`Play` 也会重新 `Register`；求值本身仍然只在 `PreLateUpdate.LegacyAnimationUpdate` 之后。反向播放一个 tick 跨多个循环时会遍历端点之间的所有 loop；事件订阅者在最后一帧重播状态时，`Activate` 会清掉上一轮的 `PendingComplete`，避免刚重播就被旧完成标志停掉。

## Alternatives considered

- **继续用旧 `Animation`，只在外面包一层**：不能证明 Playables 的位级采样、事件时序和交叉淡化，A2 没有可用的后端。
- **用 AnimatorController 和状态机**：需要新增控制器资产、重绑曲线、改事件路径和状态机语义，改动面远大于试点，而且会改变现有 owner 的播放方式。
- **只用 `AnimationClip.SampleAnimation`**：鸟的同步采样能过，但没有混合、层、队列和统一的时钟，不能作为 A2 的后端。
- **让 `graph.Play()` 自己推进**：会和手动游标双重推进，原生事件派发也不可控；因此适配器从不启动图的原生播放。
- **保持 legacy 剪辑不变**：`AnimationClipPlayable.Create` 直接拒绝 legacy 剪辑，方案不可行。

## Consequences

- **收益**：三只鸟的根位置采样与旧组件逐位一致；strict physics replay 通过；事件顺序、交叉淡化权重和手动采样由 PlayMode 对照测试固定下来。转换器和隔离副本规则可以直接复用到 A2。
- **代价与已知边界**：普通时钟的相位已对齐旧 `Animation`；`Fixed` 时钟仍走 `FixedUpdate`。`PlaybackCulling.BasedOnRenderers`、多层叠加语义、瞬时队列句柄的生命周期和 `animatePhysics` 尚未在真实内容上验证。转换器目前只处理试点资产，`RiseAndSwine.Modding` 还没有 SemVer 快照；这些都在 A2 前补齐。
- **未迁移的共享剪辑**：转换器会复制成隔离副本，所以旧 owner 继续看到 legacy 剪辑；代价是剪辑资产会出现两份，A2 完成所有 owner 后要合并。
- **转换器已删除**：A2 转完全部 owner 后，namecheck 的两张旧 `Animation` 清单都是空的，`Assets/Editor/AnimationPlaybackConverter.cs` 和它的测试随之删除（[删掉只为一次迁移写的测试](../testing/2026-12-10-prune-temporary-tests.md)）。各批次笔记里写的转换器行为是当时的做法，要再转换得从 git 历史里取回。
- **测试资产**：鸟的旧采样位模式来自转换前的 legacy 组件，保存在 `Assets/Tests/Animation/BirdSampleBaseline.cs`；它不是运行时数据，只用于试点回归。

## Testing

- `python3 -I tools/check.py`：通过（提交前运行）。
- 名称检查：`dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 通过（37 个故意破坏、3 个无害改动）；EditMode 38/38（新增 `DismissDialog(int)` 拒绝、播放 owner 曲线/接收者 self-test、转换器 API 检查）。
- PlayMode `AnimationPlaybackParityTests`：10 个用例对照旧组件和新组件的状态、时间、事件顺序、交叉淡化、手动采样、反向播放、打断、运行时完成事件、PlayerLoop 快照恢复、反跨多循环和最后一帧重播，全部通过。
- PlayMode `BirdSampleTests`：三只鸟在 0–4 秒的 41 个采样点上根位置逐位一致；`AnimationHandler` 的 Sleep/Normal 交叉淡化权重达到预期。
- PlayMode `PhysicsReplayTests.Strict`（rebase 到含每关独立物理场景的 main 后，全新 batch 进程）：277 关、607 次尝试、126.34 秒，与签入基线一致。
- `episode_4/scenario_41` 的录制回放确认：120 步窗口内 `Bird_Red(Clone)` 进入 `JumpToSlingshot`（约 5.18 秒，位置 `(14.2157478, 15.4002438, -0.2)`）并进入 `Aim`（约 5.70 秒），所以 strict 基线覆盖了鸟的跳跃路径。
- PlayMode `AuthoredEventPlaybackTests`：真实 `CrossPromotionOverlay` 在 0.25 秒由 `DismissDialog` 关闭；`StarLevelTransition` 的真实 `LoadLevel` 接收者在 5.016667 秒被调用并触发 `EventFired`。
- `tools/screenshots`：转换前后同尺寸、同过滤器（`^level/Episode1LevelSelection/01`）的截图对比，2 张、0 失败；构造画面平均绝对差 0.000，`/run` 画面平均绝对差 0.203、超阈值像素 0.013%、最大差 159，仍在 compare.py 的通过阈值内。其他目标在 batch Editor 里会等待超时，未作为验收依据。
