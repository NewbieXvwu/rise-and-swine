# Agent Note: 关卡环境音从场景探测改为关卡定义里的数据

Status: implemented

## Problem

原版在 `LevelManager.OnDataLoaded` 里靠探测场景选环境音：依次 `GameObject.Find("Background_Jungle_01_SET")`、`"Background_Plateau_01_SET"`，然后是 `m_darkLevel || Find("Background_Cave_01_SET 1")`，再是 Night、Forest（放 `AmbientMorning`）、Halloween、`"Background_MM_01_SET"`、`"Background_MM_Temple_01_SET_01"`，全都找不到就不放环境音。名字里带着 Unity 复制对象留下的后缀（`" 1"`），`GameObject.Find` 还跳过未激活对象，所以这是"名字是数据"的又一处：改一个背景记录的名字就会悄悄换掉或丢掉一关的环境音，没有任何检查。环境音本来就是关卡自己的属性，数据模组也会想改它。[Phase H5](../../../../docs/plans/phase-h5.md) 第 2b 步把它列为 I3 的一部分。

## Decision

- `RiseAndSwine.Modding` 新增 `LevelAmbient` 枚举（`None = 0`、`Jungle = 1`、`Plateau`、`Cave`、`Night`、`Morning`、`Halloween`、`Maya = 7`），`LevelDefinition` 新增序列化字段 `m_ambient` 和只读属性 `Ambient`，7 参数的 `Create` 多一个 `ambient` 参数。定义资产存的是数字：只能在末尾追加成员，不能重排或改号。改了公开 API 的签名，`ModdingApi.Version` 升到 0.3.0。
- `LevelManager.OnDataLoaded` 在原来那串探测的位置改成一句 `LevelAmbients.LoopOf(Singleton<GameManager>.Instance.CurrentLevelId)`：按当前关卡 ID 从 `LevelRegistry.Levels` 取定义，把 `Ambient` 映射到 `commonAudioCollection` 的同一个属性（`Morning` 对 `AmbientMorning`，两个 Maya 探测都对 `AmbientMaya`）。只读取选中那一个属性（每个属性都会从包里 `LoadValue`，原版也只读选中的那个）；`None` 返回 null，后面 `SpawnLoopingEffect` 的条件和调用不变，前后语句的顺序不变，不碰 `UnityEngine.Random`。
- 关卡 ID 取自 `GameManager.CurrentLevelId`。经 `LevelStub` 进关时它由入口写下（D1）；没有 `LevelStub` 时（回放、直接打开关卡场景），`OnDataLoaded` 开头的 `InitializeTestLevelState` 按场景里 loader 的 `SceneName`（或活动场景名，回放建的场景就以它命名）写下，在探测之前。所以回放仍按被加载的那一关取环境音。
- 查不到定义（ID 为空或没注册）记错误、不放环境音；`Ambient` 不是枚举里的值也记错误。`None` 是数据里明确写着的"这一关没有环境音"，不记错误。
- 277 关的结果（2026-12-10，在集成 Editor 里用原规则对每关的关卡数据求值）：Jungle 41、Plateau 41、Cave 55（其中 16 关是没有探测名字的暗关：第 6 章 15 关和第 6 章暗沙盒）、Night 39、Morning 38、Halloween 30、Maya 1（`rs:sandbox/mmsandbox`）、None 32。None 的 32 关是第 6 章的 30 个非暗关和冰、塔两个第 6 章沙盒：它们的背景记录叫 `BackgroundObject`（一个 `PositionSerializer`，运行时才从背景 prefab 复制子对象，副本都叫 `<名字>(Clone)`），原版的两个 Maya 探测在第 6 章从来找不到东西，这些关一直没有环境音。这是原版行为，照存不修。没有一关同时是暗关又有 Jungle/Plateau 背景，所以"Jungle、Plateau 先于暗关"的先后在现有数据里不起作用，但规则照原样保留。

### 原规则作为判据

- `Assets/Editor/LevelAmbientData.cs`（`RiseAndSwine.EditorTools`）保留原规则 `OriginalRule`，逐字对应原来的分支顺序。`Evaluate` 对每个 `LevelDefinition` 资产：取 `Content` 指向的 loader，用游戏自己的读取器 `LevelLoader.ReadForBake` 在编辑模式下读它的 `.bytes`（和关卡烘焙器同一条路），模板副本先放进未激活的容器、记下模板的激活状态再设为未激活（和烘焙器一样，不让编辑模式脚本醒来），然后按"自身和所有父级在游戏里都激活"收集对象名，判断探测名字是否存在，暗关标志取读出来的 `LevelManager.IsDarkLevel`。`Write` 经 `SerializedObject` 写入定义并保存，`CheckStored` 逐关比较。
- 为什么编辑模式读出来的场景等于游戏里探测时的场景：`GameObject.Find` 匹配任何已加载场景里激活且同名的对象；探测时加载着的是关卡记录、`LevelStub`（回放里没有）和单例。全项目只有关卡选择场景和主菜单里有这些名字的对象，进关时它们已被卸载；没有代码把对象命名成这些名字；关卡代码在探测前造出来的对象（例如 `PositionSerializer` 的副本）都叫 `<名字>(Clone)`；关卡数据不设 GameObject 的激活状态（`ObjectDeserializer` 只处理 `Behaviour.m_Enabled`），所以记录的激活状态就是模板的。
- `Assets/Tests/LevelData/LevelAmbientTests.cs`（EditMode，每次 Unity 检查都跑）通过反射调用 `CheckStored`，任何一关的存值与原规则不同就失败。277 关全读一遍约 3.3 秒。它在活动场景是无标题场景时（批处理 Editor、测试运行器）直接读进去、只销毁新加的根对象；活动场景是已保存场景时另开一个附加的临时场景。不能用 `NewSceneMode.Single`：它会卸载没人引用的资产，刚加载的定义会变成假 null（第一次写入就因此失败）。
- `tools/namecheck` 的 `expected/level-definitions.txt` 每行多一列 `ambient=`，不开 Unity 也能看出谁改了环境音。
- 判据读的是 `.bytes`，所以烘焙笔记的第 (d) 步删 `.bytes` 时连同 `LevelAmbientData` 和这条测试一起删，此后定义就是唯一来源，由上面的快照守着。

## Alternatives considered

- **在背景 prefab 上加一个声明环境音的组件。** 最强的理由是数据跟着背景走，换背景自动换环境音。否决：要给背景 prefab 加新的 MonoBehaviour，所有含背景的烘焙关卡都会变；暗关标志夹在中间、第 6 章的背景是运行时才复制的子对象，仍然要在场景里按优先级找组件，只是把字符串探测换成类型探测，没有去掉探测本身；数据模组要改一关的环境音还得改关卡内容。
- **保留探测作运行时回退（查不到定义时再走原来那串 `Find`）。** 最强的理由是直接打开一个未注册的关卡场景时还能有环境音。否决：原规则会一直留在运行时代码里，两条路的结果没人比对；这种场景本来就没有关卡 ID，`InitializeTestLevelState` 已经记了错误，再记一条、不放环境音即可，只影响开发路径。
- **在 Play 模式下真的加载每一关、在 `OnDataLoaded` 里求值。** 最强的理由是和游戏完全同一条路。否决：要么改游戏代码插钩子，要么借回放框架，一次要几分钟到二十分钟，不能放进每次都跑的测试；上面论证了编辑模式读出的激活对象名与探测时相同。
- **对第 6 章"找不到"的关记错误。** 任务原意是"找不到名字就记错误，不要悄悄回退"。否决运行时记错误：第 6 章 32 关每次进关都会报错，Unity 测试遇到未预期的错误日志会失败（回放里有第 6 章的关）。改为生成时把"没有环境音"作为明确的 `None` 写进数据，生成报告和这篇笔记列出这些关；运行时只对真正的查找失败（定义不存在、值不合法）记错误。

## Consequences

- **收益**：环境音变成每关一项可读、可改、可被模组覆盖的数据；`LevelManager` 少了 8 个按字符串找场景对象的调用；判据测试保证数据与原规则逐关一致，快照让改动在 PR 里可见。
- **代价与已知上限**：没有关卡 ID 的关卡场景（直接打开的、未注册的）不再有环境音，并多一条错误日志。这也包括直接打开的未注册暗关：原版靠 `m_darkLevel` 给它放洞穴环境音，现在它同样没有环境音（只影响开发路径，评审接受）。判据依赖上面"编辑模式读出的激活对象名等于探测时"的论证：以后若有代码在关卡加载后、探测前把对象改名为这些名字，或关卡数据开始设置激活状态，判据就不再可靠，需要重访。判据在整关读完之后才求值，而游戏里的探测发生在 `LevelManager` 收到 `OnDataLoaded` 的时刻，那时排在它后面的记录可能还没加载；现有 277 关的结果已逐关核对相等，但以后若有关卡把带探测名字的背景记录排在 `LevelManager` 之后，判据与原版可能不同，需要重访。第 6 章没有 Maya 环境音是原版行为；要"修"它属于改行为，需另开任务。

## Verification

- 集成 Editor（批处理，`editor_lock.py` 下，2026-12-10）：`LevelAmbientData.DryRun()` 277 关 0 个问题；`Write()` 后 `CheckStored()` 全部相等；Unity 写出的 245 个定义资产的差异只有新增的一行 `m_ambient: <n>`，其余 32 个值为 0 的资产 Unity 没有重写，手工补了同样的一行 `m_ambient: 0`（由 namecheck 快照与 `LevelAmbientTests` 兜住）。
- EditMode：写入数据后 `RiseAndSwine.LevelDataTests` 7/7（含 `LevelAmbientTests`）；写入数据前同一份代码上 `RiseAndSwine.PartTests` 13/13、`RiseAndSwine.Tests.NameGuards` 31/31、`RiseAndSwine.LevelBakeTests` 4/4（数据只多一个字段，这三组不读它）。
- 本地没跑：PlayMode 冒烟、回放和截图对比，由合并队列的本地 Unity 检查跑。

相关：[关卡与章节定义](../../proposed/architecture/2026-12-09-level-and-episode-definitions.md)（`LevelDefinition` 的字段）、[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md)（第 (d) 步删 `.bytes`）。
