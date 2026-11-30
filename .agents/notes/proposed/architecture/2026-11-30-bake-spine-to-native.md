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
- 表示方式：骨骼层级加每个附件的原生 `MeshRenderer`。Spine 骨骼的 2×2 仿射矩阵可能带继承或 `inheritScale=false` 产生的剪切，Unity Transform 的 TRS 无法表示，因此把解算出的矩阵直接写进附件上的 `SpineBakedRenderer`，由非 legacy 的 `AnimationClip` 播放。附件切换用 stepped `m_Enabled`，槽颜色用 `m_Color` 曲线，事件写成剪辑事件。线性关键帧和 Douglas-Peucker 约减都以 60 Hz 采样为基线，只在 0.25 px 目标内删键。
- 校验：`ElPorkado_Idle` 在 1,125 个采样点、117,400 个顶点上最坏 0.143 px、RMS 0.019 px；`Wheel_Parent` 的两个剪辑在 1,360 个顶点上最坏 0.058 px、RMS 0.0076 px。离散附件、事件顺序（`Unlock` 1 个事件）和 wheel 的 122 个 transform、4 个 Collider、运动学 Rigidbody 都逐项比对通过。
- E6：`tools/screenshots/compare.py` 比较 8 张前后截图，0 失败；中位平均差 0.000，最坏 0.034（`wheel_PopUp` 起始帧 0.135% 像素超阈值，最大差 28），tile 0.5 s 平均差 0.007。
- 严格回放：`PhysicsReplayTests.Strict` 通过，86.9 s。
- 已知边界：6.7 秒的 tile 剪辑约 4.5 MB（60 Hz、21 根骨、36 个附件），批量转换前还要继续约减和复用；重新烘焙会重新分配 prefab 内部的序列化 fileID，稳定资产 ID 和就地覆盖还没做。试点副本没有接回真实 prefab/scene 的消费者，`TextDialog`、`AnimatedButton`、`LootWheel` 的切换留到下一 PR。加权网格、FFD、draw order 和过渡混合仍未验证。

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
