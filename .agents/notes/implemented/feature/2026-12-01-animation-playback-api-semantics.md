# Agent Note: AnimationPlayback 的懒初始化与 legacy state 语义

Status: implemented

## Problem

GPT 的 #197/#215 review 发现共享适配器的三处与 legacy `Animation` 不一致：

1. states 只在 `Awake` 建立；父物体的 `Awake`/`OnEnable` 先调用 `Play(name)` 时，子物体 states 还不存在，播放失败并卡在初始 pose。
2. 字符串 indexer 对空/未知名字回退到默认 clip；legacy `animation[""]` 返回 null，导致 `ButtonAnimation.OnEnable` 在 `ActivateAnimationName` 还没设置时把正在播放的按钮动画 reset/stop。
3. 新 state 默认 weight 0，手动 `enabled=true` + `Sample()` 不写 pose；legacy 手动 state 默认 weight 1。
4. `GetState(clip)` 会按 asset name 回退匹配，两个同名 clip 会拿错 state。

## Decision

- `Play`、`GetState`、字符串 indexer、`AddClip`、`Sample`、`IsPlaying`、`Rewind` 及其他按名访问的入口都调用 `EnsureStates()`；调用顺序不再依赖 `Awake`。
- 字符串 indexer 只按 state name 查找，空/未知名字返回 null；新增显式 `DefaultState` 返回默认 clip 的 state。
- 不猜默认 weight：实测 legacy `AnimationState` 新建时 weight 为 0，`enabled=true; Sample()` 不写 pose；`Play()` 才设 weight 1。保持这一行为，不把 `Enabled=true` 强行改成 weight 1。
- `StateForClip` 只比较 clip 引用，不再按 asset name 回退；`GetState` 找不到时 log error 并返回 null。
- 图只在 `Awake` 且 `OnEnable` 后创建，唯一例外是玩家版在已激活对象上于 `Awake` 前采样非 legacy clip：主菜单开始按钮的 `ButtonAnimation.OnEnable` 先于同物体动画组件的 `Awake` 采样，玩家版的 `AnimationClip.SampleAnimation` 对非 legacy clip 只报错不写 pose，必须经 Animator。该对象随后必定收到 `Awake` 和 `OnDestroy`，图不会泄漏。legacy clip、Editor 和未激活对象仍用 `AnimationClip.SampleAnimation`，不添加 Animator；`Play` 在未激活对象上只建 managed state，不注册 player loop。
- 曾让所有已激活且启用的组件在 `Awake` 前都走动画图（#198 初版），被否决：24 个按钮预制体的 `ButtonAnimation.OnEnable` 都先于 `Awake` 采样再立即停止，每个按钮都会多出 Animator 和图；而组件在预制体中被禁用时，`enabled` 判断还会让 `Awake` 后的采样退回直接采样器，改变原有语义。
- 同名 `AddClip` 保留已有 state（legacy 行为）；默认 clip 不在 `m_Clips` 时 `Play` 报错并返回 false，不静默改默认引用。
- `EnsureStates` 用 `m_StatesBuilt` 快路径，只有 `Clip`/`AddClip` 变化才失效。

## Alternatives considered

- **保留 indexer 的默认 clip 回退**：能兼容旧调用，但会让空字符串静默 reset 正在播放的动画；legacy 语义明确是 null，不能用兼容性换行为。
- **构造 state 时默认 weight 1**：会破坏 `CrossFade` 的 fade-in，因为 crossfade 依赖新 state 从 0 开始；改为在 `Enabled=true` 时补 1。
- **只在 `Awake` 前手动初始化**：父/子组件的 Awake 顺序不可控，必须在每次入口懒建。

## Consequences

- 父 `Awake`/`OnEnable` 可以安全地先 `Play(name)`、设置 state time，再由子 `Awake`/`OnEnable` 接管。
- 空 `activateAnimationName` 不再影响默认 clip；`ButtonAnimation.ResetAnimation` 对空名字 no-op。
- 手动 `state.Enabled=true; state.Time=...; playback.Sample()` 会写出 pose。
- 同名 clip 不再混淆；调用者必须传实际 state 使用的 clip 引用。

## Testing

- `AnimationPlaybackApiSemanticsTests`：4/4，覆盖空/未知 indexer、显式 DefaultState、同名 clip、父 Awake 先于子 Awake 的 Play 和 time restore。
- `LegacyAnimationPlaybackParityTests`：5/5，用真实 legacy `Animation` 对照手动 enable/Sample、weight=0、Play、CrossFade、同名 AddClip、未激活对象和 GetState 首访问；另测未激活对象不创建 Animator/graph。
- 完整 PlayMode/EditMode 与 `tools/check.py` 见 PR。
