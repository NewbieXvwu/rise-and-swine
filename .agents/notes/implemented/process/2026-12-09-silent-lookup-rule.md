# Agent Note: 按名字和键查找、找不到却不出声的地方进 namecheck 的棘轮

Status: implemented

## Problem

`AGENTS.md` 规定"找不到的查找要记错误，不能静默跳过"。#408、#413、#416 逐个补了比赛和沙盒关卡的查找，但同类写法散在全部游戏代码里：`Resources.Load` 结果判空后直接 `return`，`transform.Find("子物体")` 找不到就跳过，`TryGetValue` 没找到就给个默认值。数据（预制体、资源路径、配置）一改名，这些地方不报错，界面或玩法悄悄少一块。没有检查，新代码会继续这样写。逐个用 grep 找既漏又误报（注释、字符串、跨行的写法），也说不清哪些是"找不到本来就正常"。

## Decision

namecheck 的 H3 风格棘轮加一个债务类别 `silent-lookup`（`tools/namecheck/SilentLookups.cs`，说明在 `tools/namecheck/README.md` 的"Silent lookups"一节），用 Roslyn 读语法树和语义模型：

- **查找**：`Resources.Load`、`AssetBundle.LoadAsset`、`GameObject.Find`、`Transform.Find`、`Shader.Find`（按名字），`TryGetValue`、注册表的 `TryGet`（按键）。只看游戏自己的脚本（`Assets/Scripts`，不含 `TestSupport`）；Editor 工具和测试在找不到时停下，调用方看得到。
- **算静默**：结果经 `?.` 或不抛异常的 `??` 使用；`TryGetValue` 的返回值被丢掉；第一个检验它的 `if`/`?:`（直接检验，或检验存放它的局部变量）让"找不到"走进一个既不记日志（`Debug.Log*`、`Debug.Assert`）、也不抛异常、也没有注释说明为什么正常的分支，缺 `else` 也算；`if (找到) { ...; return; }` 之后直到下一个离开代码块的语句，算"找不到"走的路。
- **不算**：结果没检验就用（找不到会抛异常）；读不懂的检验（返回、传走、`switch`）；找到时记错误的重复检查；"找不到"分支往同一个字典里写的缓存或计数。`GetComponent` 不算：预制体是否必须有某个组件不在代码里，判空多半是可选组件。
- **Try 模式（12-10）**：名字是 `Try` 加大写字母、返回 `bool` 的方法或局部函数里，"找不到"那条路返回 `false` 的不算：方法的约定就是把找不到交给调用方决定（`LegacyLevelIds.TryFromSceneName`、`ModSessionCoordinator.TryFindFirstEnabledModFailure`）。中间隔着 lambda 的不算进来；返回 `true` 或不叫 `Try…` 的照旧计数。没有选择把这类点记进基线：它们不是债，以后新写的 Try 方法也不该每个都进基线。
- **承认"正常"**：在 `if` 上、"找不到"分支里，或在带 `?.` 的语句、表达式体成员上写一句注释。规则只看有没有注释，写什么由审阅把关。
- **基线**：现有 161 处按文件记在 `style-debt/`，只减不增。本 PR 按"找不到是否是缺陷"逐个看了不在其他开放 PR 里的文件中、除 `Transform.Find` 以外的 37 处（排除缓存和重复检查之后）：4 处是缺陷，补了 `Debug.LogError`（返回值、异常、`Random` 次序都不变）；29 处加了说明为什么正常的注释；4 处要核对宝箱和商品配置或 Spine 烘焙数据才能判断，留在基线里。`Transform.Find` 的 53 处在第二个 PR（`fix/silent-lookups-b`）：先按脚本的 GUID 找出用它的全部预制体和场景，看要找的子物体名字在不在每一个里面（一次性的核对，不是检查）。所有用户都有的子物体算预制体必有，找不到就是缺陷，补 `Debug.LogError`（25 处：比赛回放条目、比赛蛋糕计量、赛季结束对话框、宝箱"立即解锁"时间、文字对话框、提示框、工坊零件列表、目标格的猪鼻奖励、沙盒解锁的星星、救猪奖励弹窗、看广告按钮、蓝图槽、三种轮子的 SupportCollider、翅膀）；"找到就复用、找不到就新建"或"有就删掉"、只有部分物品或页面才有的子物体、返回问题文字给调用方的、和 Unity 动画一样忽略不存在的路径的，加注释（19 处）。DeepSeek 审 #443 时查到 `Shop` 的 `HideIfPurchased` 在任何预制体和场景里都没有，这个查找从来找不到，连同它的 `if` 一起删掉（`Transform.Find` 没有副作用，行为不变）；`SchematicButton` 外层按名字找 `SlotNN`（`FindChildRecursively`，不在规则的查找种类里）三个槽都在，找不到也改为记错误。剩下 9 处留在基线：`LeaderboardPlayerInfo` 的 8 处（没有任何预制体或场景用这个脚本），`OneTimeCollectable` 的 1 处（同样没有用户，无从核对）。
- **余量（12-11）**：规则加入时 161 处、72 个文件（#437）。#443 的 `Transform.Find` 批次见上，合并进 main 时余量是 115 处、46 个文件。#564 批次在它自己的基线上从 159 处、71 个文件降到 124 处、56 个文件。本批次（`fix/silent-lookups-d`，叠在 #565 上）从 159 处、71 个文件降到 148 处、69 个文件：`LeaderboardCupInfo` 的 3 处、`LeaderboardPlayerInfo` 的 8 处都补了 `Debug.LogError`。两个脚本都没有预制体直接引用它们的 GUID：`LeaderboardDialog.Init` 在 `PlayerInfoContainer` 和 `CupInfoContainer` 上调用 `AddComponent`，而 `LeaderboardDialog.prefab` 里这两个容器下有全部要找的子物体（`CupGrid/Cup1` 到 `Cup6` 也都有 `Shine`、`BarYou` 和 `CupIcon`），所以找不到就是预制体坏了。
- **余量（12-12）**：本批次（`fix/silent-lookups-e`）从 57 处、34 个文件降到 38 处、21 个文件。逐处看了不在开放 PR 改到的文件里、也不是 Replay/PhysicsReplay 的 19 处（13 个文件）：`LeaderboardDialog` 的 4 处（唯一的 `LeaderboardDialog.prefab` 里 `Title/Label`、`ListContainer/SingleRankGrid`、`ListContainer/Top50Grid`、`PlayerInfoContainer/ReplayGrid` 都在）、`LootCrateRewards` 和 `VirtualProductInfo` 的各 1 处（`rawAppConfig.bytes` 的 11 个宝箱槽和 53 个商品都写了这些字段）、`SpineCompactSkeleton` 的 2 处（30 个 compact 动画文件的 setup 路径在所有用它的预制体和场景里都有 Transform）、`RuntimeSpriteDatabase` 和 `SpriteIconData` 的各 1 处都补了 `Debug.LogError`；`EpisodeButton` 的 3 处（FOD 沙盒按钮没有 Background；只有主线和比赛按钮有 StarText；不是每个沙盒按钮都有 EpisodeAnimation）、`LegacyPartIds` 的 1 处（模组零件没有行，false 交给调用方）、`TextMeshSpriteIcons` 的 1 处（只有本组件替换过的图标有 quad UV）、`CompactEpisodeSelector` 的 1 处（缺 toggle 时下面的 playback 检查会报错）、`LevelLoader` 的 1 处（没有碰撞体的地形没有碰撞网格要删）、`Bundle` 的 1 处（卸载是尽力而为）、`GameConfigurationManager` 的 1 处（可选配置由 HasConfig 先检查）加了说明注释。剩下 38 处、21 个文件都在 #606 改到的 18 个文件（H3g-2 的静态访问器重写）和 Replay/PhysicsReplay（测试基础设施，另行决定）里，留给它们合并后的下一批。

## Alternatives considered

- **把 `GetComponent` 的判空也算进来** — 任务清单里有它，覆盖面最大（游戏代码里约 280 处）；但哪些组件是预制体必有的，代码里看不出来，绝大多数是可选组件的正常判空，进棘轮只会让每个作者都去写注释。要查"预制体必有的组件"，得读预制体，属于 EditMode 测试或 YAML 检查的范围。
- **只做一次性盘点，不加规则** — 改动最小；但新代码照样会写出静默的查找，下一次盘点又从头来。
- **用一份"已知正常"的清单（文件、行、理由）代替注释** — 不碰源文件；但行号一变就失效，理由也离代码太远。注释和代码在一起，改代码的人看得到。
- **找不到时一律记错误** — 最简单；但很多查找本来就允许找不到（缓存、可选子物体、只在某些场景存在的对象），全记错误会让冒烟测试（要求零错误）失败，也会掩盖真正的缺陷。

## Consequences

- **收益**：新写的按名字和键查找，要么在找不到时出声，要么写明为什么正常，否则 `tools/check.py` 失败；基线里剩下的是还没审过的地方。
- **代价与已知上限**：规则看语法，不追踪跨方法的数据流：把查找结果返回给调用方、在调用方判空，不算。注释只要存在就算承认。规则只看第一个检验，之后的检验不看。基线文件按源文件存放，开放 PR 改到同一个源文件时要重写它的基线行。
- 补的 4 处日志只在资源真的缺失时触发：`Resources/Utility/AtlasMaterials`、`Resources/UI/BackgroundMask`、`GUISystem/Ref*Atlas*` 五个材质、`localization/fonts` 的三个 CJK 字体，仓库里都在。

## Verification

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`：样例覆盖每一种静默写法（缺 `else`、静默分支、`?.`、`??`、丢掉返回值、`if` 之后、`?:`），以及记日志、抛异常、注释、缓存、重复检查、不检验就用、`Assets/Editor` 下的同一份代码都不算。
- `python3 -I tools/check.py` 通过；`python3 -I tools/ci/compile-check.py` 输出 `no errors`。
- 相关：[阶段 H 改名前补齐名字即数据的守卫](2026-11-30-name-guards-before-phase-h.md)（"查找失败要出声"一条）、[H3 统一命名](2026-12-03-h3-uniform-naming.md)（风格棘轮）。
