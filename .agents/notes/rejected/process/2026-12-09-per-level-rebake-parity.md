# Agent Note: 本机 Unity 检查按关卡重烘和比对 parity

Status: rejected — 12-04 以来 58 次选中 parity 的合并没有一次只改了个别关卡的输入，能按关缩小的只有两次改鸟 prefab 的 PR；省下的时间抵不上每关输入清单、全项目反向引用图和批内隔离论证的成本，漏一条引用就是悄悄跳过一关

## Problem

[#442](../../implemented/process/2026-12-07-local-check-speed.md) 之后，Unity 的全部输入逐字节相同时才沿用已通过的重烘和 parity。剩下最大的一块是“只动了部分关卡输入”的 PR：全量 parity 591–1468 秒、全量重烘 82–147 秒（12-08 夜里的 `Timing:` 行），而一个只改了一关 `_data.bytes` 或一个 episode 模板的 PR，理论上只需要重烘、比对受影响的那些关，其余沿用已通过的结果。

## Proposal

评估过的方案：

1. `LevelBaker` 为每关写一份输入清单（关卡的 `*_data.bytes`、loader prefab、烘焙 prefab 和地形段、`m_prefabs` 模板与它们按 GUID 的传递依赖、`m_references` 里的 prefab、地形纹理和蓝图），不需要 Unity 的 `affected.py` 读它。
2. 被测 tree 和某个已通过的 tree 相比，变了的 Unity 输入如果全都能归到具体关卡，就只重烘、只比对这些关（`LevelBaker` 收一个关卡列表，`BakedLevelsMatchBytes` 用 `PHYSICS_REPLAY_FILTER`）；其余关卡沿用通过记录。有任何一个文件归不到关卡（代码、`.asmdef`、包、`ProjectSettings/`、检查脚本、测试程序集、烘焙器、共享 prefab），就全量跑。
3. 只比对部分关卡时，parity 不再覆盖 `Strict` 和试点 parity（`unity_test_plan.py` 的 `COVERED_BY_PARITY` 依赖“全部关卡都比过”），这两个回放要照常跑（146–177 秒）。

## 要安全，它还需要什么

- **全局 key。** GPT 审 #442 时证明，关卡的结果依赖几乎整个游戏（回放测试程序集、借用的沙盒蓝图、`SingletonSpawner.prefab`、地形工具、`DynamicsManager.asset`、`TagManager.asset`）。所以“归不到关卡”的集合必须是 Unity 全部输入减去能证明只属于某几关的文件，而不是反过来列举共享文件。
- **“只属于这几关”要全项目证明。** 444 个关卡模板 prefab 里有 72 个也被关卡以外的内容引用（`TutorialBook.prefab` 的教程页、`GameData.asset` 的零件、`ConstructionUI` 的 `GridCell`，见[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md)），背景在 `Resources/` 里还能按名字加载。要把一个文件归给几关，得有包括 GUID 引用、`Resources.Load` 和 bundle 按名查找在内的全项目反向引用图；“名字就是数据”那几张表说明按字符串的查找不止一处。漏一条边，结果就是一关真的变了却被跳过，正是项目禁止的悄悄跳过。
- **批内隔离。** parity 每批一个 Play 会话、按规范 `startTicks` 回放；一关留下的静态状态、全局 `Random` 序列和灯池（[灯池创建顺序](../../implemented/bug-fix/2026-12-06-light-pool-creation-order.md)）会影响同批后面的关。`FilteredStrictMatchesBaseline` 只对三关证明了过滤运行等于全量运行。按关沿用要求对全部 277 关都成立，或者把同批的关一起重跑（那就退化成按批）。

## 测量：为什么不值得

用今天的 `affected.py` 规则和 `level-bake-inputs.txt`，对 `origin/main` 上每个 first-parent 合并提交的 diff（`git diff <merge>^1 <merge>`）分类，看 `level-parity` 选不选中、选中它的文件属于哪一类。“单关文件”指 `Assets/BundledAssets/*/*_data.bytes`、`Assets/LevelBaked/<episode>/*`、`Assets/Resources/levels/<episode>/*_loader.prefab` 及其 `.meta`。

| 时间段 | 合并数 | 选中 parity | 代码（`.cs`、`.asmdef`） | 检查脚本 | 包、Unity 版本 | 只有共享 prefab | 只有单关文件 |
|---|---|---|---|---|---|---|---|
| 12-04 起（parity 存在以后） | 152 | 58 | 44 | 11 | 1 | 2 | **0** |
| 11-25 起 | 364 | 93 | 60 | 18 | 6 | 9 | **0** |

（#246 的合并相对第一个父提交没有 diff，`affected.py` 对空列表一律选中，不计入。）

- 11-25 以来改过单关文件的 9 次合并，每次都同时改了代码，而且多数一次改几百关（命名空间、H3 关卡数据名的重烘各 554 个文件，E1 切换 45 个 loader 加烘焙器）。
- 12-04 以后只有共享 prefab 的两次是 #232、#242（鸟的 prefab）：按 GUID，`Bird_Red` 只被 15 个 loader 引用、`Bird_Red_01` 只被 4 个，关卡以外没有引用。这两次按关比对能省约 7–20 分钟，五天里合计不到 40 分钟。
- 接下来改单关文件的是 E2–E5、竞速、E6、沙盒的切换（约 6 个 PR，各改一个 episode 的 loader）。但切换名单写在 `LevelBaker.BakedFolders`（`LevelBaker.cs`）里，烘焙器代码一改就是全量；而且这几个 PR 的证据本来就要这一组的 parity。把名单移到数据文件，全部切换加起来能省 1–2 小时，只发生一次。

而 #442 实测的同一组 Unity 输入重复跑，一夜就是约 27 分钟。时间主要花在改代码的 PR 上（12-04 以来 58 次里 44 次），按关缩小对它们一分钟也省不下。

## Alternatives considered

- **按关卡缩小（本篇）** — 最强的理由是改一关数据时 parity 能从 10–20 分钟降到一两分钟，而且 `PHYSICS_REPLAY_FILTER` 和规范 `startTicks` 已经有了。否决：见上面的测量，58 次里一次也用不上。
- **按 episode（按 loader 文件夹）缩小** — 归属更粗、更容易证明（文件夹就是单位，loader 和 `LevelBaked/<episode>/` 一一对应），批内隔离也更接近现有的批次。否决：同样的测量下，除了 episode 切换没有一次只改了一个 episode，而切换会改烘焙器。
- **保持现状（#442 的整组 Unity 输入沿用）** — 采用。它不需要任何归属证明：输入逐字节相同就是结果相同。

## Acceptance criteria

如果有人重提，先满足这些再动手：

- 用上面的方法重新测一遍，“只有单关文件”或“只有能归到少数关卡的 prefab”的 PR 在选中 parity 的合并里占到明显比例（例如仓库里开始编辑关卡、或者数据 mod 的关卡进了仓库）。
- 有一份全项目反向引用图（GUID、`Resources.Load`、bundle 按名查找），由检查保证没有漏边，而不是靠清单约定。
- 证明按关沿用时同批其他关不受影响，或者按批而不是按关沿用。

## Risks

- 归属错一个文件，parity 就跳过真的变了的关，而检查显示通过。这是这个项目最不能接受的失败方式（物理行为回归），比慢更糟。
- 只比对部分关卡时 `Strict` 要单独跑，`COVERED_BY_PARITY` 的覆盖关系变成有条件的，`unity_test_plan.py` 的跳过规则要跟着分两种情况。
- 下一个真正的提速点在改代码的 PR 上（58 次里 44 次）：哪些代码改动不可能让烘焙和二进制两侧不同。这里没有研究，重提时应先看那边。
