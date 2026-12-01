# Agent Note: 动画切换第三批：飞行面具

Status: implemented

## Problem

A2 第三批选 `HalloweenMaskFlyAway`。它只被六个纯视觉预制体使用：`DemonMask`、`DraculaMask`、`IndyHat`、`JasonMask`、`LecterMask`、`MummyMask`。猪移动超过阈值后，`PigMask` / `PigHat` 把面具从猪身上摘下来并播放这个剪辑；没有物理、没有 gameplay 数值。旧代码在 `PigMask.FlyAway` 和 `PigHat.Detaching` 里写死 `GetComponent<Animation>().Play()`，所以这一批同时要改这两个缓存路径。

剪辑除了移动根部，还有 `Visualization` 材质上的 `_Color.r/g/b/a` 曲线（面具淡出）。Playables 的 `AnimationClipPlayable` 不评估这种旧版 `Material` 绑定：实测转换后颜色一直停在 `1.0`；把绑定改写成 `Renderer.material._Color` 也不行。直接把材质淡出丢掉会造成可见回归。

## Decision

- 六个预制体全部转换，原剪辑翻成非 legacy；没有共享 owner，也没有隔离副本。
- `AnimationPlayback` 增加序列化的 `m_MaterialCurves`：每个条目记录剪辑名、路径、属性（如 `_Color.a`）和 `AnimationCurve`。转换器在转换组件时用 `AnimationUtility` 把旧版 `Material` 绑定（以及 `Renderer.material.*`）复制进去。运行时在 Playables 求值之后按同一时钟求值这些曲线，写到目标 `Renderer.material` 的 `_Color`。这样材质淡出和根部位移继续同步。
- 材质通道不做跨状态混合：只有恰好一个活动剪辑带材质曲线时才应用；两个活动剪辑都带材质曲线时记录一次错误并保持当前颜色。`renderer.material` 创建的实例在 `AnimationPlayback` 销毁时一并销毁，图、Animator 和材质不会泄漏。
- 读取曲线会让 Unity 把 `m_EditorCurves` 这个编辑器镜像写进 `.anim`。转换器在翻转剪辑后清空 `m_EditorCurves` / `m_EulerEditorCurves`，所以 `HalloweenMaskFlyAway.anim` 的 diff 只有 legacy、`stopTime` 和根变换标记。
- `PigMask.cs` 和 `PigHat.cs` 从 `GetComponent<Animation>()` 改成 `GetComponent<AnimationPlayback>()`，保留原来的调用位置、延迟和销毁顺序。
- 新 PlayMode `MaskSampleTests` 在五个旧版采样时刻比较六张预制体的根部位置、旋转和 `_Color`；期望值来自转换前的旧版 `Animation` 采样。另一个测试固定“只剩 `AnimationPlayback`、剪辑非 legacy”。

## Alternatives considered

- **依赖 Animator 原生材质曲线**：实测六张面具的颜色在 0.2916667 秒仍是 `(1,1,1,1)`，而旧版是 `(0.972655, 0.973726, 0.970989, 0.971636)`；Playables 不处理旧版 `Material` 绑定。
- **把 `Material` 曲线改写成 `Renderer.material.*`**：同样不生效，颜色仍为 `1.0`；问题不是绑定类型，而是 Playables 不采样这类属性。
- **放弃材质淡出**：面具会从透明淡出变成突然消失，属于可见回归，不能接受。
- **运行时用 `AnimationClip.SampleAnimation` 采样材质**：它会覆盖整条姿势，无法和 Playables 的混合、层和队列共存；只适合单状态特例。
- **把曲线直接放进组件但不做运行时应用**：数据在但画面不变，等于没修。

## Consequences

- **收益**：面具的位置、旋转和材质淡出与旧版逐采样一致；`PigMask` / `PigHat` 的公开行为不变；运行时材质曲线支持以后也能用于同类特效。
- **代价与边界**：目前只应用 `_Color` 的 r/g/b/a 通道，其它材质浮点属性不处理；每个转换组件都会重复保存一份剪辑曲线，六个面具各四条，体积很小。`m_EditorCurves` 被清空后，Animation 窗口再次打开剪辑会按需重建，不影响运行时。
- **批次边界**：面具在关卡里由猪触发，E6 的固定目标不覆盖飞行瞬间；本批用 `MaskSampleTests` 的旧版采样基线代替 E6。严格回放和完整 PlayMode 套件用于无回归证据。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- PlayMode `MaskSampleTests`：2/2 通过（六张面具 × 五个时刻的位置、旋转、颜色）。
- PlayMode `MaskPlaybackTests`：1/1 通过；`PigHat.Detaching` 走正常的 PlayerLoop 自动播放，越过剪辑末尾后检查最终颜色/位置、根对象在 1.2 秒后被销毁、`renderer.material` 创建的实例也随组件销毁。
- 完整 PlayMode 套件：32/32 通过（15.41 秒）。
- `AnimationNameTests`：8/8 通过（曲线和事件接收者仍能解析）。
- 严格物理回放 `PhysicsReplayTests.Strict`：rebase 后新进程 1/1 通过（120 步，113.63 秒）。
- 打包 macOS capture player：`ui/main_menu` 和 `ui/level_selection/Episode1LevelSelection`，`failed` 为空、无超时。
- rebase 到含 #142 的 main 后，全树旧组件 298 → 292；旧剪辑 53 → 52。
