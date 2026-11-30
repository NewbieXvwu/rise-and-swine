# Agent Note: 把 Spine 动画烘焙成 Unity 原生动画并移除 Spine 运行时

Status: proposed

## Problem

42 个 prefab 用 Spine 3.4.02 做角色动画，仓库里放着反编译出来的 Spine 运行时源码（`Assets/Scripts/Assembly-CSharp/Spine/`、`SharpJson/`）。它的许可证（Spine Runtimes License v2.5）只允许"个人或内部使用"，公开分发源码供人修改需要 Esoteric 书面许可或修改者自备编辑器许可。这份源码是之前的作者反编译时一起带进来的，现任所有者接手时并不知情。旧版运行时也没有官方的 URP / Unity 7 支持。

## Proposal

项目所有者倾向彻底去掉 Spine：

1. 写一个编辑器工具，用现有运行时按固定帧率采样每段动画，生成骨骼层级、`SkinnedMeshRenderer` 和 `AnimationClip`，由计划中的动画转接头（见 `docs/plans/animation-and-text.md`）播放；Spine 事件转成 `AnimationEvent` 或转接头回调。
2. URP 迁移合并后先试点最难的四个：主菜单奖励转盘、蛋糕赛计时器、工坊、一个普通章节图块，每个做逐帧对比通过后再推广。
3. 最后删除运行时、`SharpJson` 和 `SpineSkeleton.shader`。
4. 这也是许可证上的决定（2026-11-30 项目所有者）：Spine 3.4.02 的许可默认只允许个人或内部使用，所以目标是让发布的游戏里不再包含 Spine 运行时；文档里如实写明这些动画是在编辑器里用 Spine 3.4.02 运行时采样原版动画得到的。见 `docs/research/licences.md`。

调研报告：`docs/research/spine-baking.md`。

## 试点结果（2026-11-30）

- 只在 `Assets/SpineBaked/` 下生成副本，原 `EpisodeButtonMM.prefab`、`MainMenu.unity` 和已转换对象之外的 Spine 组件都没有改动；Spine 运行时仍留在本 PR 中。
- 烘焙器是 Editor-only 的 `Assets/Editor/SpineBake/`。这些剪辑是在 Editor 里用仓库中的 Spine 3.4.02 运行时采样原动画得到的，不是运行时路径，也没有把 Spine 运行时打进新的资源；文档和提交说明如实写明这一点。
- 表示方式：骨骼层级加每个附件的原生 `MeshRenderer`。Spine 骨骼的 2×2 仿射矩阵可能带继承或 `inheritScale=false` 产生的剪切，Unity Transform 的 TRS 无法表示，因此把解算出的矩阵直接写进附件上的 `SpineBakedRenderer`，由非 legacy 的 `AnimationClip` 播放。附件切换用 stepped `m_Enabled`，槽颜色用 `m_Color` 曲线，事件写成剪辑事件。线性关键帧和 Douglas-Peucker 约减都以 60 Hz 采样为基线，并在维护者的 0.5 px / 0.1 px / 1/255 预算内删键。
- 校验：`ElPorkado_Idle` 在 1,127 个采样点、117,608 个顶点上最坏 0.209 px、RMS 0.0280 px；`Wheel_Parent` 的两个剪辑在 1,376 个顶点上最坏 0.0861 px、RMS 0.0108 px。颜色按 1/255 逐通道细化，并在所有非步进采样点与参考比对；Spine 标为 stepped 的段改用 Constant tangent，Shock 槽 4.8666 s 步进在前后各 0.00005 s 通过。离散附件、事件顺序（`Unlock` 1 个事件）和 wheel 的 122 个 transform、4 个 Collider、运动学 Rigidbody 都逐项比对通过。
- E6：`tools/screenshots/compare.py` 比较 8 张前后截图，0 失败；中位平均差 0.000，最坏 0.034（`wheel_PopUp` 起始帧 0.135% 像素超阈值，最大差 28），tile 三帧完全一致。
- 严格回放：`PhysicsReplayTests.Strict` 在完整 EditMode 套件（41/41）里通过，84.4 s；单独运行为 89.1 s。
- 实测 StandaloneOSX 的 LZ4 包：ElPorkado 纯数据（剪辑 + 网格）114,320 B，对照原 `ElPorkado.bytes` 7,312 B（15.6×）；整组 898,896 B（123×）。wheel 纯数据 11,088 B，对照原 `Wheel_Parent.bytes` 1,840 B（6.0×）；整组 10,189,040 B（5,538×，含未转换的 prize 子骨架和贴图依赖）。2× 目标还没有达到，必须先做下面的体积计划；这张表是在最后的颜色键细化之前测的，新增的键很少，不影响比值和结论。
- 已知边界：6.7 秒的 tile 剪辑约 6.3 MB（60 Hz、21 根骨、36 个附件；保留步进边界两侧的键后变大），批量转换前还要继续约减和复用；重新烘焙会重新分配 prefab 内部的序列化 fileID，稳定资产 ID 和就地覆盖还没做。试点副本没有接回真实 prefab/scene 的消费者，`TextDialog`、`AnimatedButton`、`LootWheel` 的切换留到下一 PR。加权网格、FFD、draw order 和过渡混合仍未验证。

## 验收上限（维护者）

这些上限只写在一处：`Assets/Editor/SpineBake/SpineBakeAcceptance.cs`；`SpineBakeParityTests` 断言常量，parity 检查执行这些上限。

- **像素换算**：菜单由 `HUDCamera`（正交尺寸 10）绘制，2560×1600 屏幕上 1 个骨架单位 = `1600 / (2 × 10) = 80` 屏幕像素。episode tile 的 `EpisodeAnimation` 本地缩放是 2.5，所以 tile 的 1 个骨架单位 = 200 像素；wheel 的缩放是 1，所以是 80 像素。
- **纯视觉动画**：顶点位置 worst ≤ 0.5 px、RMS ≤ 0.1 px（上述屏幕像素），这同时约束帧间抖动。离散变化（附件切换、draw order、stepped 颜色、事件）必须在与 Spine 参考相同的 60 Hz 帧上；stepped 通道保持步进，不能变成斜坡。这两个试点没有 `DrawOrderTimeline`，检查遇到它会直接失败而不是悄悄压平；真正使用 draw order 的资产要先补曲线才能通过。颜色和 alpha 在步进边界之外 ≤ 1/255 每通道。循环接缝（0、duration 和前后采样）也满足同样的顶点/颜色上限，不能有 pop。E6 截图平均绝对差 ≤ 0.5（0–255），超过 `compare.py` 阈值的像素 ≤ 0.5%；任何超限帧都要人工看过后才能接受。
- **游戏性、输入和物理：精确**。Collider、Rigidbody、用于点击区域的跟随骨、转盘 spinner 读取的 transform、触发游戏逻辑或声音的事件顺序，都必须和原版同值、同更新相位、同顺序；`PhysicsReplayTests.Strict` 必须原样通过。试点用 wheel manifest 精确比对 transform、4 个 Collider 和运动学 Rigidbody，parity 在 60 Hz 渲染边界检查跟随骨。
- **当前差距**：试点跟随骨仍由 `PreLateUpdate` 播放系统写，原版是 `SkeletonAnimation.Update`；移到原 `Update` 相位是下面的切换门槛。
- **体积预算**：后续减键和曲线共享花的就是这份视觉预算；约减容差从 0.5 px / 0.1 px / 1/255 推导，不能单独拍；步进边界永远保留。

## 切换前必须完成（评审遗留）

- **层和外部排序**：烘焙附件现在没有继承源 `Renderer` 的 layer；UI 源在 layer 10，烘焙器写的是 0，接入真实摄像机栈后会落到背景摄像机。切换时附件必须继承源渲染器的 layer，并保留它在原层级里的外部排序位置，不能只在烘焙根上加一个 `SortingGroup`。
- **跟随骨的更新相位**：原版 `SkeletonAnimation.Update` 在同一帧的 `Update` 里写跟随骨；烘焙版由 `PreLateUpdate` 的播放系统写，`GuiManager.Update` 的射线检测会读到上一帧的姿态。切换时把跟随骨改到原 `Update` 相位，并在真实菜单里验证点击区域和固定步长的转盘轨迹。
- **刷新开销**：`SpineBakedRenderer` 现在每帧刷新所有附件，包括隐藏的。切换前改成每帧只刷新一次，跳过隐藏或未变化的附件，并在重新显示时立即应用当前姿态。
- **事件**：把 marker 接到强类型回调；MainMenu 现在订阅 Spine 事件，切换后要验证 `Unlock` 和 `Unlock2` 各只播放一次声音。
- **就地重烘**：正式引用出现前，重烘必须就地更新资产，保持 GUID 和内部 file ID 稳定；当前重烘会重新分配 prefab 内部 ID。
- **体积**：评审给出的方向是去重相同曲线并让共享骨只驱动一份（216 条仿射曲线 / 8,350 个键降到 86 / 3,379），删除 flattened 分支上不再读取的骨骼曲线（约 0.74 MB），按投影后的顶点误差而不是逐系数容差联合减键，并保留步进边界；刚性部件用原生骨，只有真正有剪切的部件才用仿射。

## Alternatives considered

- **维持现状并注明许可条款** — 工作量最小；但许可问题和 Unity 7 兼容问题都还在。
- **换成同版本官方 spine-unity 源码** — 代码更干净；许可问题与现状相同。
- **换成最新 spine-unity 4.3** — 有 URP 支持；但 4.3 读不了 3.4 的导出，需要原始 `.spine` 工程重新导出，而我们没有。

## Acceptance criteria

- 转盘的运动学刚体逐帧轨迹、奖励结果和点击区域与烘焙前完全一致。
- 蛋糕赛计时器的多轨叠加、工坊的运行时骨骼覆盖、宝箱网格变形逐帧对比通过。
- E6 截图比对和严格物理回放通过。

## Risks

- 转盘（运动学刚体）和 75 个界面碰撞体跟着骨骼动，严格回放不覆盖它们，必须单独追踪。
- 分别烘焙的两段动画之间做过渡时，首尾正确但中间姿态可能不同。
- 资源体积和内存会变大；模组作者不能再直接导入 Spine 文件。
- 烘焙出来的资源能否公开分发，许可条款没有直接说明；从最新代码删除后 git 历史仍可下载旧版本。
