# Agent Note: H5 第 4 步：Game 程序集的公开面收窄与 Game API 快照

Status: proposed

## Problem

[I4 公开模组 API](2026-12-06-modding-public-api.md) 把 API 分成两层：`RiseAndSwine.Modding` 是按 SemVer 管理的稳定 API，其余"用 Harmony 自负风险"；同时它决定**不收窄** Game 的 `public`，理由是"Harmony 的 `AccessTools` 按反射找成员，不看可见性，收窄只会产生大量改动，模组作者什么也得不到"。[H5 计划](../../../../docs/plans/phase-h5.md)第 4 步要求另写一篇笔记取代这一点，并回答它的理由。维护者 2026-12 的立场：项目现在零用户，这是改公开 API 的最后窗口，模组兼容不是拒绝改名或收窄的理由。

按今天的代码（`origin/main` `6f7c5773`，[`docs/reports/game-api-inventory.md`](../../../../docs/reports/game-api-inventory.md)，由本篇新增的 `tools/analysis/GameApi` 生成）：

- `Assets/Scripts/Game/` 里对外可见的类型 938 个（顶层 699 个，其中 505 个是按脚本 GUID 绑定的 MonoBehaviour/ScriptableObject），public 和 protected 成员 5148 个（protected 348 个）。这些全部是反编译时留下的可见性，不是谁挑出来的 API。
- 按用处的远近：只在自己的顶层类型里用 943 个，只在同一子系统目录里用 1084 个，跨 Game 目录用 1457 个，代码里没人用 465 个；Game 以外（H4d S 和 2a 之后不在 `RiseAndSwine.Game` 里的代码）用到的 1199 个，其中 212 个只是因为它重写或实现的成员被外面用到。
- Game 以外的使用者：Desktop（`ScreenshotCapture`）100 个类型、175 个成员；Editor 程序集 31、71；2a 要搬走的 Replay 59、124，TestSupport 182、533，SpineBake 1、1；测试程序集按字符串找到的 70、670（另见下条）。
- **测试程序集今天一个也引用不了 `Assembly-CSharp`**（asmdef 不能引用预定义程序集，快照里 20 多个测试程序集的响应文件证实了这一点），只能用 `Type.GetType("…, Assembly-CSharp")` 和 `GetMethod("…")` 之类的字符串找游戏代码。H4d S 之后 Game 有了 asmdef，测试才能直接编译引用它。
- 被数据或字符串按名字绑定的面：Unity 序列化字段 967 个；Unity 消息方法 133 个；重写或实现 Game 之外声明的成员 47 个；关卡数据按名字赋值 28 个、关卡数据点名的组件类 22 个；动画事件或曲线 2 个；XML 序列化器写的成员 8 个（全在 `ContraptionDataset`）；namecheck 在 prefab/scene/asset YAML 里找到的名字 152 个；反射调用里有同名常量字符串的 548 个（按名字匹配，是上界）。
- 风格欠账：MonoBehaviour/ScriptableObject 上的 public 字段 775 个（CLAUDE.md：一个也不应有；其中 404 个序列化字段只在自己的类型里用）；无参的 `Is`/`Has`/`Get`/`Can`/`NumOf`/`Should`/`Was` 查询方法 209 个（94 个在重写链上），能和这样的 getter 配对的 `Set…` 21 个。

失败条件：收窄或改形让游戏行为变了（物理、随机序列、存档、关卡数据、资源绑定任何一处）；收窄后 Unity 找不到组件类、动画事件接收者或关卡数据成员，而检查没有报；公开面在没人决定的情况下又长回来；模组作者照着一个没有承诺的公开面写代码，发行后一次改名就 `MissingMethodException`。

## Proposal

### 结论

1. **受支持的模组编译面只有 `RiseAndSwine.Modding`。** 模组要问的游戏状态（装置和零件、关卡阶段、游戏时间）一律经 Modding 的服务和事件拿到值类型拷贝：装置和零件走[只读装置查询服务](../feature/2026-12-09-mod-contraption-query.md)，关卡阶段走 I4 的 `LevelPhaseChanged`，游戏时间以后按同样的方式加一个只读查询（需要时另写）。H5 计划第 4 步原先写的"Contraption、零件、关卡状态、游戏时间在 Game 里保持 public"不做：装置查询那篇已经定了模组拿不到活的 `BasePart`/`GameObject`，在 Game 里再留一份公开面会给同一件事开两个入口。
2. **Game 默认 `internal`，在类型一级收窄。** 每个对外可见的 Game 顶层类型（2a 搬走之后约 630 个）改成 `internal`；它里面的成员和嵌套类型保持原来的修饰符。`internal` 类型里的 `public` 成员在程序集外本来就看不见，C# 的惯例也是这样写，所以不必逐个改 5148 个成员。好处有三：改动只落在类型声明的一个词上；IL 差异只在 TypeDef 的可见性位；按 `BindingFlags.Public` 找成员的反射（回放的 `SimAttempt.cs:568` 遍历事件字段、`SimWorld.cs:589,675` 读引擎属性、测试里不带标志的 `GetMethod`）照样找得到，因为 `BindingFlags.Public` 看的是成员的可见性，不是类型的。
3. **必须公开的只留下被外部要求的那几个**：`XmlSerializer` 只处理公开类型，`ContraptionDataset` 和它的嵌套类型 `ContraptionDatasetUnit`（`WPFPrefs` 的装置 XML，CLAUDE.md"名字即数据"第 5 条）保持 `public`；它们对外露出 Game 内部类型的成员（`AddPart(…, BasePart.GridRotation, …)`）在成员一级改成 `internal`，编译器的 CS0050–CS0061 保证不漏。将来真要给模组开一个 Game 类型（例如让代码模组继承 `BasePart` 写新零件），是一次进快照、经评审的新增，不是默认。
4. **`InternalsVisibleTo` 只给我们自己的程序集**：`RiseAndSwine.Desktop`（已有，H4d C2）、`Assembly-CSharp-Editor`（关卡烘焙、构建脚本、编辑器工具，71 个成员）、2a 搬出去的 Replay 和 TestSupport 程序集、引用 `RiseAndSwine.Game` 的每个测试程序集。绝不给模组。名单写在已有的 `Assets/Scripts/Game/Core/AssemblyInfo.cs` 里（今天只有 `RiseAndSwine.Desktop` 一行），由检查对照 asmdef 算出的应有名单（见"检查"）。
5. **Game API 快照 `tools/namecheck/expected/game-api.txt`，namecheck 第 33 项检查。** 复用第 19 项（`ModdingApiChecks`）的行格式和公开面写法，对象换成 `RiseAndSwine.Game`。收窄之后它只有 `ContraptionDataset` 那几行，作用是让公开面不再悄悄长回来：任何 PR 把一个 Game 类型或成员改成对外可见，都必须同时改快照，评审在差异里看得见。发行前（里程碑 10 之前）快照可以随便改，不带版本号；从发行起，快照里删除或改签名按 H5 计划"为什么现在做"那条处理（转发桩保留一个次版本）。
6. **名字和形状的整理在 `internal` 代码里照做，但不再是 API 问题**：查询方法改属性、getter/setter 配对改属性、MonoBehaviour 上的 public 字段改 `[SerializeField] private` 加属性、非 PascalCase 的成员改名，都按 CLAUDE.md 的风格分子系统做。它们仍然要在里程碑 10 之前做完，因为 `harmony-targets.txt`（[modding.md](../../../../docs/architecture/modding.md)：`RiseAndSwine.Game` 里每个非编译器生成的方法签名，不论可见性）从那时起冻结补丁目标的名字，`IsBroken()` 变成 `get_IsBroken` 就是改名。

### 回答 I4 的理由

- **"Harmony 不看可见性，收窄对模组作者没用"**：对打补丁的模组是这样，收窄也不妨碍它们（Harmony 用字符串或 `AccessTools.TypeByName` 定位目标，`__instance` 写成 `object` 或用 publicizer）。但代码模组不只是打补丁，还会直接调用游戏代码，而它们按编译时看到的公开面绑定；发行之后每个 public 成员都是一处改名就会 `MissingMethodException` 的绑定。把公开面收到 Modding，等于把"自负风险"从约定变成编译器的默认：想直接调内部代码的作者要显式用 publicizer，知道自己在用什么。
- **"收窄只会产生大量改动"**：在类型一级收窄是约 630 个声明上的一个词，用工具一次提交，IL 只差可见性位，可以证明（见"顺序"）。现在没有用户，代价只有我们自己的一次合并窗口。
- **I4 反对中间层（"一个没有检查的承诺"）**：本篇没有中间层。只有两层：Modding（SemVer）和 Game（`internal`，快照把守"没有别的公开面"）。

### 检查（namecheck 第 33 项"Game API"）

namecheck 不装 Unity 也要能跑（`tools/check.py`、GitHub 检查），所以和第 19 项一样用 Roslyn 加 Unity 类型存根绑定，不用编译输入快照：

1. **快照**：`RiseAndSwine.Game` 的公开面（按 `GameCode` 的程序集判定找文件，不按目录），格式与 `modding-api.txt` 相同；签名里用到存根没有的 Unity 类型就报错。公开面小，存根只需要那几行用到的类型。各个 `#if` 分支的公开面必须相同（与第 19 项一致）。
2. **`InternalsVisibleTo` 名单**：Game 的程序集特性里的名字必须正好是 `RiseAndSwine.Desktop`、`Assembly-CSharp-Editor`、2a 的程序集，加上每个在 `references` 里写了 `RiseAndSwine.Game` 的测试 asmdef（读 asmdef 的 JSON，不是正则）；多一个少一个都报错；名单里只能出现本仓库的 asmdef 名和 `Assembly-CSharp-Editor`。
3. **自测**：把一个 Game 类型改回 `public` 而不改快照（报错）；同时改快照（不报错）；`#if` 里多一个公开方法（报错）；`InternalsVisibleTo` 多一个模组名（报错）；新加一个引用 Game 的测试 asmdef 却没加进名单（报错）。

这项检查在收窄的那次提交合并之后立刻落地（同一个窗口），不提前：今天 Game 的公开面有六千多行，提前上线会让几乎每个开着的 PR 都要改快照。

### 收窄工具与证明

- **`tools/format/NarrowAccess`（新）**：读一份保留清单（第 33 项的快照就是它），把 Game 里其余对外可见的顶层类型改成 `internal`（`partial` 类型的每个部分都改），对保留类型里露出内部类型的成员改 `internal`，然后用编译输入快照重新编译每个配置（Editor、macOS 和 iOS IL2CPP，加上 `RS_PLAYER_REPLAY`、`DEVELOPMENT_BUILD` 等构建脚本的定义组合），有错就拒绝。拒绝的情况沿用 RenameMembers 的 `NameGuards` 和 `ReflectionUses`：被 `XmlSerializer` 等序列化器走到的类型；被 `Assembly.GetExportedTypes()`、`Type.IsPublic`/`IsVisible` 一类只看公开类型的调用可能走到的类型。成员一级的收窄（只在保留类型里）另外拒绝：按名字被反射找、且绑定标志是只含 `Public` 的常量的成员（`SimAttempt`、`SimWorld`、测试）；被关卡数据按名字赋值、收窄后会变成基类私有字段的成员（`GetField` 找不到基类的私有字段，namecheck 第 1 项已经按这条规则检查）。
- **`SourceProof il --allow-access`（`compare_il.py` 的新选项）**：比较 IL 时屏蔽 TypeDef、MethodDef、FieldDef 的可见性位，并接受新增或改动的 `InternalsVisibleTo` 程序集特性，其余必须逐字节相同；同时列出每一处变化，只允许变窄，且必须和工具的计划一致。没有这个选项，今天的比较会把可见性位的变化当成差异。
- **行为证明**：IL 除可见性外相同；严格回放相同；PlayMode 冒烟；NameGuards 的 EditMode 测试（资源绑定的每个脚本 GUID 仍能解析到类、`MonoScript.GetClass()` 不为空）；macOS 发行播放器在 CI 上构建并跑冒烟，确认 IL2CPP 播放器里 `internal` 组件照常创建。不需要重新烘焙关卡：可见性不进资源，`m_EditorClassIdentifier` 只写程序集和 namespace。

### 顺序（在 H4d S 和 2a 之后）

| 步 | 内容 | 前置 | 证明 |
|---|---|---|---|
| 4.0 | 工具 PR：`NarrowAccess`、`compare_il.py --allow-access`、两者的自测；重新生成本盘点 | 无（可以先做） | 自测 |
| 4a | 试点：`Game/Core/AssemblyInfo.cs` 补全 `InternalsVisibleTo` 名单；`Cameras` 目录（9 个类型，含 2 个关卡组件）收窄 | S、2a | `--allow-access`、严格回放、PlayMode 冒烟、NameGuards、CI 上的 macOS 发行播放器冒烟 |
| 4b | 全量收窄，一个工具输出提交，随后一个 blame-ignore 提交 | 4a 合并；队列短 | 同 4a |
| 4c | namecheck 第 33 项和初始 `game-api.txt` | 紧跟 4b | 自测、`check.py` |
| 4d | `internal` 代码的风格整理：查询方法和配对的 setter 改属性（`compare_il.py --member-renames`，`X()` → `get_X`，重写链一起改，动画事件接收者不动）；只在自己类型里用的 404 个 public 序列化字段直接改 `[SerializeField] private`（IL 只差可见性位和一个特性）；其余 public 字段改私有字段加属性；PascalCase 改名（RenameMembers `--allow-public`，带 `[FormerlySerializedAs]`/`[LevelDataName]`）。按子系统，尽量随第 3 步同一子系统的 PR 一起做 | 4b | 每批：IL 证明（改名映射）、严格回放、NameGuards；关卡数据成员改名时全量重烘焙 |
| 4e | 测试改用编译期引用：测试程序集引用 `RiseAndSwine.Game`，按字符串找游戏代码的地方（盘点里 320 个 `test-string`）能改成直接调用的就改，留下的是有意按名字检查数据的测试 | 2a、4a | 测试本身 |

4d 和 4e 不是一次性的全仓重写，可以和别的工作交错；4b 是全仓机械改写，按 CLAUDE.md 单独排期，不和其他全仓改写并行。

### 涉及的"名字即数据"清单

| 清单 | 收窄（4a/4b） | 改形和改名（4d） | 保护 |
|---|---|---|---|
| 1 关卡数据 | 不影响：`ObjectDeserializer` 用 `Instance\|Public\|NonPublic` 找成员，类型可见性无关；组件类按短名找，不看可见性 | 改名要 `[LevelDataName]`；把基类的字段改成 `private` 会让派生类上找不到 | namecheck 第 1 项（含基类私有字段规则）；RenameMembers 拒绝缺属性的改名；全量重烘焙 |
| 2 按钮动作 | 不影响（类型化的 `PressAction`，枚举存数值） | 不改 `Kind` 的成员 | `press-actions` 快照 |
| 3 事件枚举 | 不影响 | 不改枚举成员 | `event-enums`、`baked-level-enums` 快照 |
| 4 消息接口 | 实现类型可以是 `internal`，接口成员的隐式实现仍是 `public` | 不改接口方法名 | 编译器；`MessageDispatchTests` |
| 5 存档 | `ContraptionDataset` 必须保持 `public`（`XmlSerializer`）；`GameProgress` 等改 `internal` 无影响 | 键名在目录类里，不动；`PartType` 等枚举成员不改名 | `NameGuards.Serialization`；namecheck 第 5 项、`save-enum-names` 快照；`SaveCompat` 测试 |
| 6 序列化字段 | 不影响 | 只改可见性不改名不需要属性；改名要 `[FormerlySerializedAs]`，按路径读字段的编辑器代码和测试跟着改 | RenameMembers；namecheck 第 6、23 项 |
| 7 资源绑定 | 要验证 Unity 接受 `internal` 的 MonoBehaviour/ScriptableObject（4a 试点）；动画事件接收者按名字找，`AnimationPlayback.InvokeReceiver` 用 `Instance\|Public\|NonPublic`（`AnimationPlayback.cs:947`），可见性无关 | 2 个动画事件接收者保持方法和名字 | NameGuards EditMode 测试；namecheck 第 10 项 |

数据模组还依赖 Game 组件的序列化字段名（[模组加载器](2026-12-05-mod-loader.md)的风险一节），这与 C# 可见性无关，不进 `game-api.txt`；它由第 6 条清单和 H3c 管，里程碑 10 时和 `harmony-targets.txt` 一起考虑是否需要一份序列化字段名的快照。

### 盘点工具（本篇随附）

`tools/analysis/GameApi`（说明在 `tools/analysis/README.md`）用编译输入快照绑定每个程序集（与 `AssemblySplit`、`RenameMembers` 相同的读法），列出 Game 的每个 public/protected 类型和成员：所在目录、用到它的最远处（自己的类型、本目录、其他 Game 目录、Game 以外的哪个使用者）、名字被什么绑定（直接调用 RenameMembers 的 `NameGuards` 和 namecheck 的查找记录，不复制它们的规则）、只在 Editor 编译的、可改属性的候选。为了让它能逐项取用，`NameGuards` 的 `Unity`、`Serialization`、`Family` 改成 `public`，`Data` 的查找拆出 `DataChecks`；`ReflectionUses` 多记一份只来自调用（不含特性参数）的常量名 `CallLookups`。这些改动不改变 RenameMembers 的判断，它的自测照常通过。报告是快照，每一步开工前重新生成；`--members` 写出逐项的表供执行的 PR 使用。

## 其他笔记的审计

按 `InternalsVisibleTo`、`harmony-targets`、`publicizer`、`AccessTools`、`公开面` 检索活跃笔记：

- [I4 公开模组 API](2026-12-06-modding-public-api.md)：部分取代。本篇取代它"Game 的 public 不收窄"一点（"两层的边界"一节），其余（两层、Modding 的快照与 SemVer、事件、服务表）不变；那一节已加指向本篇的链接。
- [只读装置查询服务](../feature/2026-12-09-mod-contraption-query.md)：一致，本篇依赖它。模组要的装置和零件状态由它提供，所以 Game 不留公开查询面。
- [程序集拆分](2026-12-05-assembly-split.md)：前置。S 之后 `internal` 才有意义；它的 C2 已经在 `Game/Core/AssemblyInfo.cs` 给了 Desktop 一行 `InternalsVisibleTo`，本篇在 4a 补全名单。
- [模组加载器](2026-12-05-mod-loader.md)：相关。代码模组以 7.0 CoreCLR 为目标，影响 publicizer 的可用性（见"Risks"）；数据模组依赖序列化字段名的风险留在那篇。
- [H3g 拆类](2026-12-08-h3g-class-split.md)：一致。改签名的工作都要在里程碑 10 的 `harmony-targets.txt` 基线之前；4d 的属性化同样受这个期限约束。

## Alternatives considered

- **维持 I4 的做法：Game 全部保持 `public`** — 最强的理由：零改动，Harmony 不受可见性影响，模组作者想调什么就调什么，也最接近"像读 Minecraft 那样读代码"的开放。否掉：反编译留下的五千多个 public 成员没有一个是挑过的，发行后它们全是会被编译期绑定的 API，H5 第 3 步和以后任何重构都要为它们留转发桩；"自负风险"只写在文档里，编译器不会提醒作者。现在零用户，收窄的代价最低。
- **Game 里留一个精选的查询面（`Contraption`、`BasePart` 的查询、`LevelManager` 状态、`GameTime` 保持 `public`）**（H5 计划第 4 步原文） — 最强的理由：模组能直接用熟悉的游戏类型，不用等 Modding 的服务。否掉：装置查询那篇已经定了模组只拿值类型拷贝、拿不到活对象，Game 里再公开一份等于两个入口，而且这些类型的签名会把 Unity 和 Game 的内部类型一并拖进 API；精选面上的类型也正是第 3 步要重组的 `Contraption`。
- **类型保持 `public`、成员改 `internal`，方便 Harmony 写 `typeof(Contraption)`** — 最强的理由：打补丁的模组可以用 `typeof` 和强类型的 `__instance`。否掉：要逐个改五千多个成员，按 `BindingFlags.Public` 找成员的反射（回放、测试）会失效；公开的类型身份本身就是一种绑定；Harmony 用字符串定位目标是常规写法。
- **逐个成员收窄到最小可见性（只在自己类型里用的改 `private`）** — 最强的理由：最精确，读代码的人一眼看出成员的作用域。否掉：作为 API 决定，类型 `internal` 已经足够；逐成员收窄改动大、和只看公开成员的反射冲突，收益只是风格。只在自己类型里用的序列化字段在 4d 里顺手改 `[SerializeField] private`，那是 CLAUDE.md 的风格规则，不是这里的决定。
- **用 `[ModApi]` 一类的特性标出公开面** — I4 已否掉（多一套要维护的标记）；这里快照就是清单。
- **用 Microsoft 的 PublicApiAnalyzers 做 Game 快照** — I4 已否掉（只在 Unity 编译里跑，`check.py` 跑不到，看不到序列化字段）。
- **盘点工具做成 namecheck 的子命令** — 最强的理由：namecheck 已经读了关卡数据和资源，能直接拿到名字绑定，不用编译输入快照。否掉：namecheck 用存根绑定，测试和编辑器代码里大量 UnityEditor、NUnit 调用绑不上，"Game 以外用到"会漏；而且 namecheck 是每次 `check.py` 都跑的检查，盘点只在动手前跑一次。盘点用编译输入快照，名字绑定直接调用 namecheck 和 RenameMembers 的代码。

## Acceptance criteria

1. 本篇随附：`tools/analysis/GameApi` 的自测通过，`docs/reports/game-api-inventory.md` 由它生成，`RenameMembers --self-test` 和 `check.py` 通过。
2. 4b 之后：Game 里对外可见的只有 `game-api.txt` 列出的项（初始只有 `ContraptionDataset` 一组）；`compare_il.py --allow-access` 在全部配置里只报告变窄的可见性和 `InternalsVisibleTo`；严格回放相同；PlayMode 冒烟、NameGuards 通过；CI 上的 macOS 发行播放器冒烟通过。
3. 4c 之后：把任何 Game 类型改回 `public` 而不改快照，`check.py` 报错；`InternalsVisibleTo` 名单与 asmdef 不符时报错。
4. 里程碑 10 之前：4d 的查询方法和配对 setter 都已是属性（动画事件接收者和有意保留的除外，各写原因），MonoBehaviour/ScriptableObject 上没有 public 字段，盘点里的风格列为零或每项有原因。

## Risks

- **Unity 对 `internal` 组件类的处理没有在本仓库验证过。** 运行时创建和序列化应该不受影响，但 Add Component 菜单、`[CustomEditor(typeof(X))]`、`[CreateAssetMenu]` 和 IL2CPP 播放器都要在 4a 的试点里各验一次；任何一处不行，就把受影响的类型保留为 `public`（进快照，写原因），而不是放弃整体方案。
- **代码模组的运行时要以 Unity 7.0 的 CoreCLR 为目标**（[模组加载器](2026-12-05-mod-loader.md)），CoreCLR 会检查成员访问：用 publicizer 编译、直接调用 `internal` 成员的模组在运行时会抛 `MethodAccessException`，除非程序集带 `IgnoresAccessChecksToAttribute`。这正是"自负风险"的含义，但 I6 的模组模板要写明，并验证 Harmony 补丁本身不受影响。
- **按 `BindingFlags.Public` 的反射**：类型一级收窄不受影响；4d 里任何成员级的收窄都要经过 `NarrowAccess` 的拒绝规则。
- **全仓机械改写与开着的 PR 冲突**：4b 改约 630 个文件的一行，按 CLAUDE.md 等队列短时单独跑，工具先列出会冲突的开放 PR。
- **盘点是上界也是下界**：名字绑定按名字匹配，偏多；Roslyn 不绑定的用法（`foreach` 的 `GetEnumerator`、解构、隐式转换、集合初始化的 `Add`）和运行时拼出名字的反射看不到，偏少。报告开头写明了；它决定的是先后和规模，每一步的正确性由编译、IL 证明和检查保证。
- **撤回条件**：4a 试点里 Unity 或 IL2CPP 拒绝 `internal` 组件且无法逐个保留，或者收窄让严格回放出现差异而找不到原因，就停在 4a，回退试点，本篇改为 `rejected` 并写明原因。
