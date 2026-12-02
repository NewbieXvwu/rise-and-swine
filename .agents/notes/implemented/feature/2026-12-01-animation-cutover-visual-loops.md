# Agent Note: 动画切换第五批：旋转光效、加载指示和 Toon 眼睛

Status: implemented

## Problem

三个纯视觉循环还剩 30 个旧 `Animation` owner：

- `RotatingGlow` 25 个：奖励盒、蛋糕、GoalArea 的 Glow 子物体。
- `LoadingIndicatorRoll` 5 个：`DailyChallengeDialog` 三个 DailyPicture 和 `MainMenu` 两个 LoadingIndicator。
- `ToonsEyes` 3 个：`toons`、`toonsbutton`、`toonsbutton_cn`。

这些组件没有 C# 消费者，也没有 gameplay 数据。`ToonsEyes` 还有三条 `m_Enabled` 曲线，必须走材质的 renderer 启用路径。

## Decision

- 三个剪辑一起转换，30 个组件、33 个 clip owner 条目；三个剪辑的所有 owner 都在本批，因此原剪辑直接翻成非 legacy。
- `toonsbutton_cn` 的旧组件 `enabled: 0`，转换后 `AnimationPlayback.enabled` 仍为 0；`playAutomatically` 保留。
- `ToonsEyes` 三条 `m_Enabled` 曲线复制到 `m_MaterialCurves`，运行时在 1.99/2.0/2.26 秒关闭/重新打开 PupilLeft、PupilRight、White。
- 转换器新增 `VisualLoopAssets`/`VisualLoopClips` 和 `Convert Visual Loops` 菜单。
- 结构引用扫描的 fileID 映射从“按 `GetComponentsInChildren` 顺序猜”改成解析源 YAML 的 GameObject/Transform 父亲链，得到组件的真实 fileID。`PrefabUtility` 克隆上的 `TryGetGUIDAndLocalFileIdentifier` 在嵌套 prefab 上返回 0，旧顺序映射会把 `DailyPicture_1` 和 `MainMenu/LockScreen/Loader` 误判成有引用。
- `GoalAreaTestSupport` 的实机 goal 测试改为物理触发：把猪的 kinematic rigidbody 放进 GoalArea_01 的 trigger collider，要求 `m_goalAchievement` 存在、地图 playback 的 localScale 实际缩小，并检查触发帧不采样、下一次 animation phase 才出现 alpha 变化，纹理滚动和 alpha 每帧推进。帧序采样改用 `DefaultExecutionOrder(10000)` 的 `LateUpdate` probe，不再依赖 coroutine 和 `GoalBox.Update` 的相对顺序。

## Alternatives considered

- **保留按层级顺序的 ID 映射**：嵌套 prefab 的 YAML 顺序和克隆顺序不一致，会误拒合法 owner；路径解析没有这个假设。
- **跳过 `DailyPicture_1` 和 `MainMenu/LockScreen`**：它们只是被误判，YAML 里只有 `m_Component` 的自我引用；跳过会让 `RotatingGlow`/`LoadingIndicatorRoll` 的 owner 不完整。
- **把 Toons 的 `m_Enabled` 当 transform 曲线**：不会作用到 renderer；必须保留 `m_MaterialCurves`。

## Consequences

- 旧组件 256 → 226，旧剪辑 49 → 46。
- 旋转光效、加载指示和 Toon 眼睛继续按原来的 autoplay/wrap 播放；无 gameplay 数值变化。
- `LoadingIndicatorRoll` 之前 batch 2 的已转换 owner 使用 `LoadingIndicatorRoll_Playback` 副本；后续 cleanup 已把 owner 改回原剪辑并删除副本，状态名保留。
- YAML 路径映射让结构扫描多遍历一次块，但只在转换时运行，不在运行时。

## Testing

- EditMode `VisualLoopCutoverTests`：4/4（owner 数、非 legacy、`m_Enabled` 曲线、禁用按钮、MainMenu 的 YAML 计数）。
- PlayMode `ToonsEyesPlaybackTests`：1/1（真实 prefab 的 1.99/2.0/2.26 秒 renderer 状态）。
- PlayMode `GoalAreaPlaybackTests`：1/1（物理 trigger、地图缩放、帧序）。
- 完整 PlayMode：51/51 通过（84.02 秒）。
- 完整 EditMode：111/111 通过（272.87 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（120.66 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
