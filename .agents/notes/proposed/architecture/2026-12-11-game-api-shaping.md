# Agent Note: H5 第 4 步：Game API 的形状与快照（Game 保持 public）

Status: proposed

## Problem

[I4 公开模组 API](2026-12-06-modding-public-api.md) 把 API 分成两层：`RiseAndSwine.Modding` 是按 SemVer 管理的稳定 API，其余"用 Harmony 自负风险"；它决定**不收窄** Game 的 `public`，理由是"Harmony 的 `AccessTools` 按反射找成员，不看可见性，收窄只会产生大量改动，模组作者什么也得不到"。[H5 计划](../../../../docs/plans/phase-h5.md)第 4 步要求另写一篇笔记重新审视这一点。维护者 2026-12 的立场：项目现在零用户，这是改公开 API 的最后窗口，模组兼容不是拒绝改名或改形的理由。

本篇的第一稿（PR #547）提议在 2a 之后把 Game 的类型一级改成 `internal`，让模组只能对 Modding 编译。DeepSeek 的评审建议"改后采纳"，编排者复核后否掉了类型一级的 `internal`（理由见"Alternatives considered"第一条），采纳其余部分。本篇是改过的版本。

按今天的代码（`6f7c5773` 的 Assets，[`docs/reports/game-api-inventory.md`](../../../../docs/reports/game-api-inventory.md)，由本篇新增的 `tools/analysis/GameApi` 生成）：

- `Assets/Scripts/Game/` 里对外可见的类型 938 个（顶层 699 个，其中 505 个是文件名与类名相同的 MonoBehaviour/ScriptableObject 类：资源按脚本 GUID 绑定其中被用到的那些，129 个在代码里没有别人用），public 和 protected 成员 5148 个（protected 成员 343 个，另有 5 个 protected 嵌套类型）。这些全部是反编译时留下的可见性，不是谁挑出来的 API。
- 按用处的远近：只在自己的顶层类型里用 943 个，只在同一子系统目录里用 1087 个，跨 Game 目录用 1457 个，代码里没人用 465 个；Game 以外（H4d S 和 2a 之后不在 `RiseAndSwine.Game` 里的代码）用到的 1196 个，其中 212 个只是因为它重写或实现的成员被外面用到。2a 单独搬走的文件（`Core/PhysicsReplay.cs`）对本目录的使用算作外面的使用。
- Game 以外的使用者（类型、成员）：Desktop（`ScreenshotCapture`）100、175；Editor 程序集 31、71；2a 要搬走的 Replay 60、125，TestSupport 182、533，SpineBake 1、1；测试程序集按字符串找到的 70、250，合计 320 条 `test-string`。这 1196 个全部是本仓库自己的代码，不是模组的用法：今天没有模组。
- **测试程序集今天一个也引用不了 `Assembly-CSharp`**（asmdef 不能引用预定义程序集，快照里 20 多个测试程序集的响应文件证实了这一点），只能用 `Type.GetType("…, Assembly-CSharp")` 和 `GetMethod("…")` 之类的字符串找游戏代码。H4d S 之后 Game 有了 asmdef，测试才能直接编译引用它。
- 被数据或字符串按名字绑定的面：Unity 序列化字段 967 个；Unity 消息方法 133 个；重写或实现 Game 之外声明的成员 47 个；关卡数据按名字赋值 28 个、关卡数据点名的组件类 22 个；动画事件或曲线 2 个；XML 序列化器写的成员 8 个（全在 `ContraptionDataset`）；namecheck 在 prefab/scene/asset YAML 里找到的名字 152 个；反射调用里有同名常量字符串的 549 项（548 个成员加 1 个类型；按名字匹配，是上界）。
- 风格欠账：MonoBehaviour/ScriptableObject 上的 public 字段 775 个（CLAUDE.md：一个也不应有）；序列化字段里只在自己的类型里用的 349 个，其中 308 个是 Unity 对象上的 public 字段，另有 54 个代码里没人用；无参的 `Is`/`Has`/`Get`/`Can`/`NumOf`/`Should`/`Was` 查询方法 209 个（94 个在重写链上），能和这样的 getter 配对的 `Set…` 21 个。

失败条件：改形让游戏行为变了（物理、随机序列、存档、关卡数据、资源绑定任何一处）；改名或改可见性后 Unity 找不到组件类、动画事件接收者或关卡数据成员，而检查没有报；Game 的公开面在没人看见的情况下改了；代码模组写不出类型化的 Harmony 补丁，只能退回字符串（名字又变成数据）；发行后一次改名让模组 `MissingMethodException`，而发行说明里没有写。

## Proposal

### 结论

1. **Game 保持 public。** 类型和成员的可见性不为"收窄 API"而改。CLAUDE.md 的第 3 个目标是 Harmony 级的代码模组：补丁写 `[HarmonyPatch(typeof(Contraption), nameof(Contraption.IsBroken))]`、参数写类型化的 `Contraption __instance`，靠的就是 Game 的类型对模组可见。同类游戏的做法一致：RimWorld、Valheim（BepInEx）、KSP 都让游戏程序集保持 public，Minecraft 在去掉混淆以方便模组。
2. **受 SemVer 承诺的只有 `RiseAndSwine.Modding`。** Game 仍是 I4 的"自负风险"层：public 只是反编译留下的可见性，不代表承诺。模组要问的游戏状态，推荐走 Modding 的服务和事件拿值类型拷贝：装置和零件走[只读装置查询服务](../feature/2026-12-09-mod-contraption-query.md)，关卡阶段走 I4 的 `LevelPhaseChanged`，游戏时间以后按同样的方式加一个只读查询（需要时另写）。H5 计划第 4 步原先写的"Contraption、零件、关卡状态、游戏时间在 Game 里保持 public 作为模组 API"不做：Game 全部 public，但没有哪一块被单独挑出来承诺。
3. **Game API 快照 `tools/namecheck/expected/game-api.txt`，namecheck 第 33 项检查。** 记录 `RiseAndSwine.Game` 的全部公开面（public，以及可派生类里的 protected），复用第 19 项（`ModdingApiChecks`）的行格式。任何改动公开面的 PR 都必须同时改快照，评审在差异里看得见。它是记录，不是承诺：没有版本号，发行前随便改；发行后对补丁目标的承诺由 `harmony-targets.txt` 和转发桩承担（见第 6 条）。
4. **零用户窗口用在名字和形状上（4d）。** 查询方法改属性、getter/setter 配对改属性、MonoBehaviour/ScriptableObject 上的 public 字段改 `[SerializeField] private` 加属性、非 PascalCase 的成员改名，都按 CLAUDE.md 的风格分子系统做，现在就放手改，不为兼容留桩。它们要在第一份 `harmony-targets.txt` 之前做完，因为 `IsBroken()` 变成 `get_IsBroken` 对补丁来说就是改名。
5. **成员一级的收窄允许，不要求。** 盘点显示只在自己类型或目录里用到的成员，可以在 4d 里顺手改窄（`private`、`internal`），条件是安全：Unity 序列化的字段改 `private` 时加 `[SerializeField]`；拒绝已知按 `BindingFlags.Public` 找成员的反射点（回放的 `SimAttempt.cs:568` 遍历事件字段、`SimWorld.cs:589,675` 读引擎属性、测试里不带标志的 `GetMethod`）走到的成员；拒绝关卡数据按名字赋值、改窄后会变成基类私有字段的成员（`GetField` 找不到基类的私有字段，namecheck 第 1 项已按这条规则检查）；拒绝 `XmlSerializer` 写的成员（只处理 public 成员）；重写和实现跟着被重写的成员走。收窄是风格整理，不是 API 决定，所以不做全仓的机械收窄。
6. **`harmony-targets.txt` 提前发第一份。** 它列出 Game 里每个非编译器生成的方法签名（不论可见性，见 [modding.md](../../../../docs/architecture/modding.md)）。第一份在 4d 之后、名字稳定时就生成并提交，不等里程碑 10；之后每次改动都在差异里可见。按版本公布差异、发行说明列出删改的目标、改名留一个次版本的转发桩，仍从里程碑 10 开始。
7. **类型化的示例 Harmony 模组是里程碑 10（SDK）的验收项。** 它用 `typeof`/`nameof` 定位补丁目标、用类型化的 `__instance`，对剥离方法体的 Game 引用程序集编译，并在桌面播放器里加载运行。它证明第 1 条不是一句空话，任何以后让它编译不过的改动都会被看见。
8. **`InternalsVisibleTo` 只给本仓库的程序集，绝不给模组。** 今天只有 `RiseAndSwine.Desktop`（`Game/Core/AssemblyInfo.cs`，H4d 的 19 个测试和截图钩子）。Game 保持 public，测试和 Editor 程序集在 S 之后直接引用它就能用 public 的部分；只有确实要调 `internal` 钩子的程序集再加进名单。

### 对 I4 理由的复核

- **"Harmony 不看可见性，收窄对模组作者没用"**：成立，而且说轻了。`AccessTools` 确实能找到 `internal` 成员，但类型化的补丁写法（`typeof`、`nameof`、类型化的 `__instance` 和 `__result`、在补丁里直接调用游戏方法）在编译期就要求类型可见。收窄不只是"没用"，而是把补丁推回字符串，或者让每个模组作者在每次更新后重跑 publicizer。
- **"收窄只会产生大量改动"**：类型一级的收窄改动其实不大（约 630 个声明上的一个词）；否掉它的理由不是改动量，而是第 3 个目标。
- **I4 反对中间层（"一个没有检查的承诺"）**：本篇的快照正好相反，是有检查、没有承诺的记录。两层仍是两层：Modding（SemVer）和 Game（自负风险，快照让变化可见）。

### 检查（namecheck 第 33 项"Game API"）

namecheck 不装 Unity 也要能跑（`tools/check.py`、GitHub 检查），所以和第 19 项一样用 Roslyn 加 Unity 类型存根绑定，不用编译输入快照：

1. **快照**：`RiseAndSwine.Game` 的公开面（按 `GameCode` 的程序集判定找文件，不按目录），格式与 `modding-api.txt` 相同；各个 `#if` 分支的公开面必须相同（与第 19 项一致）。Game 的公开签名用到的 Unity 类型远多于 Modding，存根要补齐它们；4a 先用盘点工具（编译输入快照能全部绑定）列出清单。第 19 项对存根缺类型报错的规则照搬：快照里不能出现绑定失败的类型名，否则签名从 `UnityEngine.Object` 变成 `System.Object` 这类改动会看不见。
2. **序列化字段**：与第 19 项一样，快照写出 Unity 序列化字段的名字和类型（包括 `[SerializeField] private` 的），因为数据模组和资源按这些名字绑定（"名字即数据"第 6 条）。4d 把 public 字段改成私有字段加属性时，快照里看得出序列化名没变。
3. **自测**：加一个 public 方法不改快照（报错）；同时改快照（不报错）；`#if` 里多一个公开方法（报错）；签名里用一个存根没有的 Unity 类型（报错）；把一个序列化字段从 public 改成 `[SerializeField] private`，序列化行不变、成员行变化（按快照报或不报）。

快照在 2a 之后落地：Replay、TestSupport、SpineBake 搬走之前，Game 的公开面里还有这些基础设施，先上线只会让 2a 的 PR 改几百行快照。它有六千多行，按类型排序，两个改不同类型的 PR 一般不会在快照上冲突。

### 顺序（在 H4d S 和 2a 之后）

| 步 | 内容 | 前置 | 证明 |
|---|---|---|---|
| 4.0 | 本篇随附：盘点工具 `tools/analysis/GameApi` 和报告 | 无 | 自测 |
| 4a | namecheck 第 33 项和初始 `game-api.txt`；存根补齐 Game 公开签名用到的 Unity 类型 | 2a | 自测、`check.py` |
| 4b | 测试改用编译期引用：测试程序集引用 `RiseAndSwine.Game`，按字符串找游戏代码的地方（320 条 `test-string`）能改成直接调用的就改，留下的是有意按名字检查数据的测试 | S、2a | 测试本身 |
| 4c | 工具 PR：`compare_il.py --member-renames` 支持方法改属性、public 字段改私有字段加属性的映射，`RenameMembers apply` 直接写出这些改动；`--allow-access` 把只在自己类型里用的字段改成 private（Unity 序列化的加 `[SerializeField]`），每个字段是映射里的一条 `"private"`，由 IL 证明只差可见性位和特性（只做了字段，方法等其他成员的收窄没做）；RenameMembers 的拒绝规则覆盖第 5 条，包括列入 `reflection-sites.txt` 的、按可见性列成员的反射（见下"4c 的证明"，已实现） | 无（可以先做） | 自测 |
| 4d | Game 的风格整理：查询方法和配对的 setter 改属性（动画事件接收者不动）；只在自己类型里用的 349 个序列化字段直接改 `[SerializeField] private`（`--allow-access` 的 `"private"` 条目，IL 只差可见性位和一个特性）；其余 public 字段改私有字段加属性；改动由 `RenameMembers apply` 写出，它拒绝的少数手改；回放按名字列出的字段（Assembly-CSharp 及其引用的程序集里的实例字段，见下"回放的字段名"）照常改名，PR 正文附上 `check-accessors`/`apply` 列出的"回放里改变的键"；其余 PascalCase 改名（RenameMembers `--allow-public`，带 `[FormerlySerializedAs]`/`[LevelDataName]`）；可选的成员级收窄（第 5 条）。按子系统，尽量随第 3 步同一子系统的 PR 一起做；每个 PR 同时改 `game-api.txt` | 4a、4c | 每批：IL 证明（改名映射、可见性）、严格回放、NameGuards；关卡数据成员改名时全量重烘焙 |
| 4e | 第一份 `harmony-targets.txt`：复用第 33 项的生成器，换成所有非编译器生成的方法；作为快照提交，改动在差异里可见 | 4d 的名字稳定 | `check.py` |

### 4c 的证明：方法和字段改属性

方法改属性、字段改属性、字段改私有都不是改名：声明和用法的形状都变了，token 证明不接受。改前用 `RenameMembers check-accessors` 检查，`RenameMembers apply` 写出改动，改后用 IL 证明（说明在 `tools/format/README.md` 的"Methods and fields that become properties (H5)"）：

- **映射格式**：成员改名映射加 `"becomes"`。`"getter"` 把无参、有返回值的方法变成属性 `new` 的 get 访问器（名字可以不变，`IsBroken()` → `IsBroken`）；`"setter"` 把只有一个按值参数的 void 方法变成 set 访问器，同一类型必须有映射到同一属性的 getter；`"property"` 让字段留作新属性 `new` 的私有支持字段，可用 `"field"` 同时改字段名（这时 `formerlySerializedAs`、`levelDataName` 的规则与字段改名相同，属性也可以沿用字段的旧名：PascalCase 的 `Height` 改成字段 `m_height` 加属性 `Height`）；`"private"`（要 `--allow-access`）只把字段改成 private，不加属性，`new` 是字段之后的名字（可以不变）。一个映射文件只放改名或只放这类条目，映射读取时拒绝混放：两种改动分开提交、分开证明。
- **IL 证明**（`SourceProof/IlAccessors.cs`）：getter/setter 在 base 一侧把方法改名为 `get_X`/`set_X`，加 `specialname` 和访问器语义，setter 的参数改叫 `value`，并补上属性 `X`；head 必须正好如此，方法体、特性和每处调用指令都照原样比较。字段改属性时，head 的属性必须是平凡的：不带参数、特性、`virtual`，getter 正好是 `ldarg.0; ldfld F; ret`（静态 `ldsfld F; ret`），setter 正好是 `ldarg.0; ldarg.1; stfld F; ret`（静态 `ldarg.0; stsfld F; ret`），F 私有且与属性同类型，getter 的可见性等于字段原来的可见性、setter 等于它或是 private（属性不能把 API 放宽），否则拒绝。这样的访问器调用与它执行的字段访问等价（指令长度、栈效果、空引用异常都相同：`callvirt` 在调用方检查接收者，和 `ldfld` 一样在调用方的栈帧抛出；只有对 null 用 `call` 调访问器才会深一帧抛出，而 C# 不会对可能为 null 的接收者生成 `call`），所以所有程序集 head 里的 `call`/`callvirt` 都按 `ldfld`/`stfld` 读，属性和访问器不进 head 的转储；类型内部的用法可以保留字段访问。读结构体字段的字段（`ldflda F; ldfld G`）两侧都按 `ldfld F; ldfld G` 读；其余对 F 地址的使用（在副本上调用结构体方法、`ref`）通过属性做不到，留作差异。`"property"` 和 `"private"` 都把 base 的字段改为 private（结构体的字段只允许 `"private"`）；Unity 原来序列化它（public、实例、非 readonly、非 `[NonSerialized]`、不是委托，所在类型派生自 UnityEngine.Object 或是 `[Serializable]`）时，head 必须正好加上 `[SerializeField]`，序列化名不变；字段改名时还必须有映射要求的 `[FormerlySerializedAs]`/`[LevelDataName]`。属性给类型增加成员，后面成员的编译器生成名会重新编号，所以这类映射按 `--generated-names` 的规则配对生成名，但只配对得到属性的那些类型的生成名，其余类型和程序集的生成名必须原样相同（`--generated-names` 和 `--member-renames` 也可以同时用，那时全部配对）；被改类型的方法和属性在"非映射成员相对顺序不变"时按 head 的顺序比较。映射里的每个成员必须在它所在程序集的 Editor 构建里（RenameMembers 是从 Editor 编译里读出映射的，找不到就是映射写错了；`compare_il.py` 也拒绝映射里有它不构建的程序集）；播放器构建可以没有它（只在 Editor 里编译的成员），`compare_il.py` 对播放器配置传 `SourceProof il --player`。
- **源码检查**（`RenameMembers/AccessorChecks.cs`，`check-accessors`）：拒绝非普通方法、泛型、extern、partial、扩展方法和显式接口实现；带参数或返回 void、按引用返回的 getter；参数不是一个、按引用、有默认值或有返回值的 setter，以及与 getter 类型、`static`/`virtual`/`abstract`/`override`/`sealed` 不一致或比 getter 更公开的 setter；重写链或接口实现链上有一个成员不在游戏源码里、或没有映射成同一属性的同种访问器（所以虚方法和所有重写一起改）；属性名、`get_X`/`set_X`、字段新名在类型、基类或派生类上已被占用（条目改名的那个字段本身只在它自己的旧名上除外），或是这些类型实现的接口的成员名（新成员可能在重新实现该接口的类型上变成它的隐式实现）；方法除调用以外的用法（方法组、委托、`nameof`、表达式树），不是语句的 setter 调用，经 `?.` 的 setter 调用（C# 9 没有 `?.` 赋值），以及丢弃返回值的 getter 调用（作为语句，或作为不返回值的 lambda、成员的方法体：属性读取不能单独成句）；常量、volatile、定长缓冲区和结构体的字段，以及类型外按 `ref`/`out`/`in` 传（包括不写 `in` 关键字传给 `in` 参数）、取地址的字段；类型可能是结构体（结构体，或没有约束为 class 的类型参数）时，类型外除了读它或读它的子字段以外的用法（方法调用、写入、索引器、`?.`、`foreach`、`using`、`fixed`、`await` 对字段是原地操作，通过属性会作用在副本上）；`"private"` 的字段在自己类型（和嵌套类型）以外有用法、已是 private、或没有 `--allow-access`；旧名、新名、`get_X`/`set_X` 出现在非活动 `#if` 分支里，或出现在 `dynamic` 值的成员访问里（运行时按名字绑定）。还有 `NameGuards.CheckAccessor` 拒绝的：
  - 方法按"改名为属性名"走现有的名字即数据、字符串、Unity 消息、反射和范围检查；方法所在类型能被序列化器写到时也拒绝（XmlSerializer、Newtonsoft、System.Text.Json 写 public 属性，新属性会被写进去，例如 `ContraptionDataset`），名字合乎序列化器约定（`ShouldSerializeX`、`XSpecified`）时也拒绝。
  - 字段按序列化器、同名字符串（按 `BindingFlags.Public` 找的反射会找不到私有字段）、关卡数据在派生类型上按名字找（`GetField` 找不到基类的私有字段，第 5 条）检查，字段改名时再走字段改名的全部规则。
  - 两者都查数据和常量字符串是否用到属性名、`get_X`、`set_X`。序列化器拿到的不是 `typeof(X)` 的 `Type`，或者是 `object` 类型的值（按类型构造的 `XmlSerializer` 的 `Serialize` 参数除外）时，它可能写任何类型，所有条目都拒绝；`System.Text.Json` 和 `JToken.FromObject`/`ToObject` 也算序列化器，`JsonConvert.ToString` 只格式化一个值，不算。
  - 按可见性筛选的列成员反射（只有 `Public` 或只有 `NonPublic`、不给标志、标志不是常量）能找到该类型时，即使已列入 `reflection-sites.txt` 也拒绝：列字段的，拒绝 public 字段改 private（它会少列或多列这个字段）；列属性的，拒绝给类型加一个它看得见的属性。回放的事件转储（`SimAttempt.EventData` 用 `GetFields(Instance | Public)` 列每个事件的字段）就是这种调用：它的 `object` 参数会追到调用方（最多三层，方法不能是 public、虚方法或被当成委托用），调用方传的是约束为事件接口的类型参数，所以事件类型的 public 字段保持 public。理由以 `[shape-neutral]` 开头的列表行说明它看不到这两种变化，可以豁免（`SimWorld.EngineProperties` 遇到第一个游戏类型就停）。按名字找单个成员的已列调用仍按列表行说明的名字来源处理：常量字符串由上面的规则拒绝，关卡数据同时搜索 public 和非 public 成员。`[FormerlySerializedAs("x")]` 的参数只是 Unity 序列化器给它所在字段的旧键，不算按名字找成员的字符串。
  - **回放的字段名**（`[field-names]`，第二轮审查的 P1，第三轮改了做法）：回放把关卡对象的每个实例字段按名字写成 JSON 键（`SimIds.Fields`：describe 里组件、挑战和相机范围的 `fields`，以及 `get` 的输出），`get` 的路径段按这个名字找字段（`SimWorld.Member`），事件日志按名字写事件的每个 public 字段（`SimAttempt.EventData`）。`reflection-sites.txt` 里这两行的理由以 `[field-names]` 开头。这些名字是跟着代码走的诊断输出，不是存下来的数据，所以改名照常放行（普通改名、`"property"` 的 `"field"`、改了名的 `"private"`）；`check-accessors` 和 `apply`（改名也一样）在最后列出"replay keys that change"：每个被接受、改了这类调用能列到的字段名的条目一行，写明调用点，Editor 和每个播放器配置都查。类型说不清的调用（`SimIds.InstanceFields` 的 `Type` 来自运行时）按它所在程序集和它引用的程序集里的所有类型算。按可见性列字段的规则不变：`EventData` 只列 public 字段，事件类型的 public 字段仍不许改 private。自动属性也算：调用列到的是它的编译器生成支持字段，`SimIds.FieldName` 把它写成属性名，所以改属性名也改键（有方法体的属性没有支持字段，不改键）；没有拒绝、也就是会写出改动时才打印这份列表。取舍见下"回放字段名的取舍"。
  - 序列化器补齐：`JObject`、`JArray` 的 `FromObject`/`ToObject` 也算；把序列化方法当方法组转成委托（`Func<object, string> f = JsonConvert.SerializeObject;`）时，委托拿到什么由调用方决定，只有类型实参和参数类型能限定它写的类型，参数是 `object` 或 `Type` 就按"类型说不清"拒绝全部条目。
  - 反射补齐：`TypeInfo` 的 `DeclaredFields`、`DeclaredProperties`、`DeclaredMethods`、`DeclaredMembers`、`DeclaredEvents`、`DeclaredNestedTypes` 是属性不是调用，原来看不见，现在和 `GetFields()` 一样算列成员的调用点（namecheck 也要求它们列进 `reflection-sites.txt`，键写成 `type.GetTypeInfo().DeclaredFields`）；`TypeDescriptor.GetProperties`/`GetEvents` 列 public 实例属性和事件，按它拿到的 `Type` 或对象的运行时类型算可达类型。
  - 播放器配置：原来只读 Editor 的编译，`#if !UNITY_EDITOR` 之类只在播放器里编译的代码对序列化器和反射规则是不可见的。现在 `NameGuards` 的这些规则（序列化器、反射、字符串、回放字段名）还在 `compare_il.py --player-dag 200000P --player-define-sets` 证明的每个播放器配置上各跑一遍：`tools/format/player_projects.py` 直接调用 `compare_il.py` 的函数给出配置、宏和包含的程序集，RenameMembers 用这些宏重新解析对应的 Editor 项目，在播放器里按文档 ID 找到同一成员再查。快照没有播放器 DAG 时工具停下，`--editor-only` 明确跳过并打印提示。名字本身出现在某个配置不编译的代码里，仍由"非活动 `#if` 分支"规则拒绝，所以 AccessorChecks 逐个用法的规则不必在播放器上重跑。
  它同时列出哪些字段要加 `[SerializeField]`（Unity 不序列化委托，`Action` 字段不用加；已经带 `[SerializeField]` 的 public 字段不再加第二个，原来会写出重复的特性，`DailyReward.cs:10`、`PositionAnimator.cs:85` 就是这种字段）、哪些属性因为类型外有写入而需要 setter。没有拒绝时，`check-accessors` 还会做一遍 `apply` 的改写并在结果上跑 namecheck，和 `apply` 一样，所以它通过的映射 `apply` 也通过。
- **写出改动**（`RenameMembers/AccessorRewriter.cs`，`apply`）：`check-accessors` 没有拒绝时才写。getter 的 `{ return e; }` 写成 `=> e`（namecheck 的 `block-getter` 规则；Unity 用 `/optimize+` 编译，两者 IL 相同），更长的方法体写成 `get { ... }` 并缩进一级，抽象或接口方法写成 `{ get; }`；setter 的方法体移进属性成为 `set`（单个表达式写成 `set => e;`），参数改叫 `value`，注释跟着移过去，可见性更窄时保留；调用 `x.GetX()` 改成 `x.X`，`x.SetX(v);` 改成 `x.X = v;`，`x.SetX(x.GetX() + 1)` 改成 `x.X = x.X + 1`（不写 `+=`，`dup` 会是差异）。`"property"` 的字段改成 `[SerializeField] private`（只在 Unity 序列化它时加；改名时 `[FormerlySerializedAs]` 在前），下一行是原可见性的 `public T Name => field;`，类型外有写入时是 `{ get => field; set => field = value; }`；类型外的用法改用属性，类型内的改用字段新名。`"private"` 同样改字段，不加属性。它拒绝、要手改的：带特性的方法、上方有文档注释的 setter、缩进不同的 getter 和 setter、大括号不在行首或有跨行字符串的方法体、要删掉的文本里有注释、一个声明里有多个字段、getter 或 setter 的方法体里有非活动 `#if` 分支的文本（编译器不检查它，参数改名和 caller-info 检查都看不见，播放器里它可能是活动代码）、新名字在裸调用处会指向局部变量或别的成员（映射到同一属性的方法不算别的成员：原来 `SetEnabled(x)` 旁边的 `IsEnabled()` 会被当成冲突）、setter 的方法体已经用到 `value` 或拼写了参数名（`nameof(v)`、`new { v }`、`(v, 1)`、`[CallerArgumentExpression]` 捕获的实参，改名后会拼成 `value`）、getter 或 setter 的方法体把 `[CallerMemberName]`/`[CallerFilePath]`/`[CallerLineNumber]` 实参留给编译器（方法名和行号会变）、被改的文件里有任何把 `[CallerLineNumber]` 留给编译器的调用（行会移动），以及改完后有新错误或新警告的结果。改完后还像改名那样比较绑定：改写文本以外、名字是条目相关名字（旧名、新名、字段名、`get_X`、`set_X`）的标识符，必须绑定到原来的符号，映射成员的用法必须绑定到它变成的属性或字段（例如新属性在派生类里先于外层类型的同名成员被找到，这里就会报出来）；改写文本里面的标识符就是改动本身，移进属性的 setter 方法体交给 IL 证明。写之前和改名一样再跑一次 namecheck。
- **后续修正**：字段改名后，`this.` 在简单名不会被同名的局部变量、参数、范围变量或局部函数遮住时去掉（`MemberRenamer` 和 `AccessorRewriter` 共用一个检查；AGENTS.md 的"除非必要不用 `this.`"），只在需要时保留。`SerializedObject.FindProperty`、`SerializedProperty.FindPropertyRelative` 的常量路径不再当成普通字符串：按目标对象的类型推算（复用 namecheck 第 23 项的 `new SerializedObject(x)`、`GetComponent<T>()`、`GetComponent(typeof(T))`、`GetComponent("T")`、自定义 Editor 的 `serializedObject`、强转、只赋值一次的局部变量；另外跟随 `AddComponent(Type.GetType("…"))`），只有目标类型是成员的声明类型或它的派生类型时才拒绝，类型说不清时仍然拒绝；其他同样的字符串仍按原规则保守处理。Ui 试点映射加上 `ButtonPulse.m_animationName` 后 `check-accessors --allow-public --allow-access` 是 22 条 0 拒绝；自测加了两个 `this.` 用例、三个 `FindProperty` 用例、两个 `FindPropertyRelative` 用例和 `AddComponent(Type.GetType)` 的用例。
- **验证**：`SourceProof self-test` 和 `RenameMembers --self-test` 覆盖接受与拒绝的情形（重写链、移动位置的 setter、重新编号的 lambda 和迭代器、跨程序集和泛型类型的调用、复合赋值的 `dup`、改了函数体的访问器、缺失或多余的 `[SerializeField]`、结构体副本、常量、放宽可见性的属性、委托字段、`"private"` 条目、沿用字段旧名的属性、混放的映射；序列化器类型上的 getter、按 `Type` 变量构造的序列化器、`ShouldSerializeX`、经 `object` 参数追到的只列 public 字段的已列反射、`[shape-neutral]`、`get_X` 字符串、`dynamic`、隐式 `in`、`?.` setter、`[FormerlySerializedAs]` 字符串；`apply` 写出的文本）。第二轮审查后加的用例：`[field-names]` 下的改名（普通改名、`"field"`、改名的 `"private"`；第三轮起都放行）和不改名、`JObject`/`JArray.FromObject`、方法组形式的序列化器、`TypeInfo.DeclaredFields`、`TypeDescriptor.GetProperties`（未列和已列）、只在播放器配置里编译的序列化器、已有 `[SerializeField]` 的字段、类型参数和 `foreach` 的结构体副本、派生类型接口里的同名成员、丢弃返回值的 getter 调用、setter 参数的 `nameof`、`[CallerMemberName]`/`[CallerLineNumber]`、新属性截走外层成员名的绑定变化、同一属性的 getter 不算冲突；IL 一侧有结构体字段改 private、两个构建都没有的映射成员（Editor 构建报错，播放器构建放行）；namecheck 自测加了 `DeclaredFields` 必须列入 `reflection-sites.txt`。每条新规则都做过变异检查：在临时副本里关掉这条规则，它的用例就失败（第二轮 17 条规则全部如此）。在 `eaa18f41` 上手改 `Contraption.IsBroken()`、`Balloon.m_popped`、`BasePart.m_powerConsumption` 三项试跑：`check-accessors` 无拒绝，`compare_il.py --player-dag 200000P` 在 Editor、macOS IL2CPP、iOS IL2CPP 三个配置下 36 个程序集全部相同；去掉 `Balloon.m_popped` 一项则在 `SimWorld` 的 `callvirt get_Popped()` 处报差异。2026-12-11 在 `da98154f` 上用 `apply` 写出 15 条（3 个 getter、3 对 getter/setter、`ButtonGrid.horizontalCount` 改属性、7 个 `"private"` 字段，改了 15 个文件），`compare_il.py --player-dag 200000P --player-define-sets` 比较 44 个程序集，0 个不同。
- **全仓试跑**（2026-12-11，`da98154f`，名字由盘点 `--members` 生成，与 #558 的 Ui 试点相同的方法；第二轮审查修正后重跑，`check-accessors` 现在也做 `apply` 的改写并跑 namecheck，所以"接受"就是 `apply` 能写出：每轮去掉被拒的条目再跑，直到没有拒绝）：查询方法和 setter 229 条中接受 197 条（第三轮重跑相同）（上一轮报 202 条，但其中 5 条 `apply` 写不出：`GetShop` 的属性名 `Shop` 在调用处是类型名，`SetTimerIds` 的参数带 `[SaveKey]` 特性，`LevelLoader.IsLoadingLevel` 改属性后 namecheck 的关卡初始化读取快照变了，`GetIndentation` 的返回值被丢弃，现在由检查直接拒绝；另有 9 个 `SetEnabled` 原来会被改写误判为名字冲突，已修）。类型外有用法的 public 字段 371 条：按 `m_` 风格改字段名时接受 305 条（第一轮 309 条，第二轮按 (b) 拒绝回放字段名后 111 条；第三轮改成 (c) 后重跑，同样的快照和映射：检查拒绝 62 条，`apply` 才发现的 4 条是 `RcasRendererFeature` 的 `[CallerLineNumber]` 和 `PositionSerializer` 的关卡初始化读取快照；接受的条目里 194 条列在"replay keys that change"里）；字段保留原名时 324 条（47 个 PascalCase 字段要加同名属性就必须改名，不在其中）接受 274 条。只在自己类型里用或没人用的字段用 `--allow-access` 改 private：按 `m_` 风格改名 374 条接受 343 条（第一轮 361 条，第二轮 188 条；第三轮检查拒绝 13 条，`apply` 才发现的 18 条多数是改 private 后出现 CS0414"赋值但从未使用"的新警告；154 条列在"replay keys that change"里）；保留原名 373 条（去掉一个叫 `not` 的字段，映射读取拒绝这个名字）接受 340 条。其中 4 个已带 `[SerializeField]` 的 public 字段原来会被加第二个特性，现在不再重复。剩下的拒绝大多是与字段同名的字符串、`nameof`、结构体副本和已被占用的名字。从接受的条目里取 42 条（`BasePart.IsEnabled()`/`SetEnabled` 和它 15 个重写组成的属性链、6 个其他 getter、6 个保留原名的 `"property"`、6 个保留原名的 `"private"`）用 `apply --write` 写出 44 个文件，`compare_il.py --player-dag 200000P --player-define-sets` 比较 44 个程序集，0 个不同（Assembly-CSharp 在 5 个配置下都是 28 个属性、11 个要求的特性）。

### 回放字段名的取舍

第二轮审查（DeepSeek）指出：`BasePart.customPartIndex` → `m_customPartIndex` 这样的字段改名会改变回放的 JSON 并让按名字的 `get` 路径失效，而三道检查都放行。查了现状：

- `SimIds.FieldName` 直接返回 `FieldInfo.Name`（只把编译器生成的 `<X>k__BackingField` 还原成 `X`），`SimWorld.Member` 按同一个名字比较；两者都不读 `[FormerlySerializedAs]`。`Member` 找不到时抛 `InvalidOperationException`（"`<类型> has no field <名字>`"），SimHost 回 `ok: false`，`rs_sim.py` 抛 `SimError`，命令以 1 退出；不会返回空值或跳过。
- 已接受的指南（`tools/physics-replay/guides`）在 `guide_api.py` 的沙箱里运行，`GuideSim` 没有 `get` 和 `describe`（调用就是 `AttributeError`，`guide_header.py` 还静态拒绝 `.describe`）；它们看到的状态记录的键都是 `SimWorld` 手写的。唯一的缺口是事件：`guide_events` 原来只去掉 harness 事件的 data，EventManager 事件的 data（`EventData` 按字段名作键）会交给指南。没有一个指南读事件的 data（已接受和未接受的都查过）。`rs_sim.py selftest` 自己的冒烟用 `get(..., "m_interactiveRadius")`。回放基线（`tools/physics-replay/baselines`）每个目标只存轨迹哈希，回放测试比较哈希，不比较 JSON 键。
- `Assets/Scripts` 里已有 644 个 `[FormerlySerializedAs]`，其中很多在回放今天就按新名字列出的字段上（例如 `FaceRotation.TargetInfo.IgnoreX` 带 `[FormerlySerializedAs("ignoreX")]`，describe 里写的是 `IgnoreX`）。

三条路：

- (a) 让 `FieldName` 返回最早的 `[FormerlySerializedAs]` 名、`Member` 新旧名都认，给回放一个稳定的名字。否掉：它会把 `IgnoreX` 这类今天按新名输出的键改回旧名，改变现有输出；而且只有 Unity 序列化的字段才带这个特性，其余字段改名照样没有稳定名。
- (b) 让 NameGuards 拒绝改回放能列出的字段的名字（第二轮的做法）。否掉：类型说不清的调用覆盖 Assembly-CSharp 和它引用的程序集的全部实例字段，约 350 个字段因此不能改成 `m_` 风格、PascalCase 字段也加不了同名属性，4d 的接受数从 309/371、361/374 掉到 111/371、188/374（(c) 下重跑是 305/371、343/374）；保护的却是没有任何存下来的东西依赖的输出。
- (c) **选这条**：这些名字是诊断输出，跟着当前的字段名走，就像调试器显示的字段名，不是"名字即数据"清单里存下来的数据。改名照常放行；`check-accessors` 和 `apply` 列出"replay keys that change"，PR 作者把它贴进正文，评审看得到。真正依赖字段名的地方都要响亮地失败：`get` 的旧路径已经报错（见上）；`selftest` 因此以 1 退出，`PhysicsReplayTests.SimHostInvariance` 跟着失败；指南的缺口补上，`guide_events` 只给回放自己命名键的事件（`OBSERVER_EVENTS`：`End`、`PartEnabled`、`PartDetached`、`JointBroken`、`Collected`、`PartInGoal`）带 data，其余事件只有类型和帧，`test_rs_sim.py` 检查 EventManager 事件到指南时没有 data、`sim.get` 是 `AttributeError`。这样已接受的指南看到的东西里没有一个键是游戏字段名，改名不会悄悄改变验收结果。Pro 收集指南的格式不在仓库里（`sandbox/PRO_TASK.md` 只引用本仓库的指南格式），同样受 `guide_api.py` 约束。

4b、4d 不是一次性的全仓重写，可以和别的工作交错；没有需要单独排期的全仓机械改写。里程碑 10 时再冻结 `harmony-targets.txt` 的发行基线，并交付第 7 条的示例模组。

### 涉及的"名字即数据"清单

| 清单 | 改形和改名（4d） | 保护 |
|---|---|---|
| 1 关卡数据 | 改名要 `[LevelDataName]`；把基类的字段改成 `private` 会让派生类上找不到 | namecheck 第 1 项（含基类私有字段规则）；RenameMembers 拒绝缺属性的改名；全量重烘焙 |
| 2 按钮动作 | 不改 `Kind` 的成员 | `press-actions` 快照 |
| 3 事件枚举 | 不改枚举成员 | `event-enums`、`baked-level-enums` 快照 |
| 4 消息接口 | 不改接口方法名；隐式实现保持 `public` | 编译器；`MessageDispatchTests` |
| 5 存档 | 键名在目录类里，不动；`PartType` 等枚举成员不改名；`ContraptionDataset` 的成员保持 public（`XmlSerializer`） | `NameGuards.Serialization`；namecheck 第 5 项、`save-enum-names` 快照；`SaveCompat` 测试 |
| 6 序列化字段 | 只改可见性不改名时加 `[SerializeField]`；改名要 `[FormerlySerializedAs]`，按路径读字段的编辑器代码和测试跟着改 | RenameMembers；namecheck 第 6、23 项；`game-api.txt` 的序列化行 |
| 7 资源绑定 | 2 个动画事件接收者保持方法和名字；类不改名、不换文件 | NameGuards EditMode 测试；namecheck 第 10 项 |

数据模组依赖 Game 组件的序列化字段名（[模组加载器](2026-12-05-mod-loader.md)的风险一节）；`game-api.txt` 的序列化行让它们的变化可见，但承诺仍只在 Modding。

### 盘点工具（本篇随附）

`tools/analysis/GameApi`（说明在 `tools/analysis/README.md`）用编译输入快照绑定每个程序集（与 `AssemblySplit`、`RenameMembers` 相同的读法），列出 Game 的每个 public/protected 类型和成员：所在目录、用到它的最远处（自己的类型、本目录、其他 Game 目录、Game 以外的哪个使用者）、名字被什么绑定（直接调用 RenameMembers 的 `NameGuards` 和 namecheck 的查找记录，不复制它们的规则）、只在 Editor 编译的、可改属性的候选。"本目录"按 2a 之后的归属算：2a 整组搬走的文件之间互相使用算本组内，单独搬走的文件（`Core/PhysicsReplay.cs`）对原目录的使用算外面。为了让它能逐项取用，`NameGuards` 的 `Unity`、`Serialization`、`Family` 改成 `public`，`Data` 的查找拆出 `DataChecks`；`ReflectionUses` 多记一份只来自调用（不含特性参数）的常量名 `CallLookups`。这些改动不改变 RenameMembers 的判断，它的自测照常通过。报告是快照，每一步开工前重新生成；编译输入快照的版本与检出的 HEAD 不同时工具会警告；`--members` 写出逐项的表（含"Unity 对象上的 public 字段"一列）供执行的 PR 使用。

## 其他笔记的审计

按 `InternalsVisibleTo`、`harmony-targets`、`publicizer`、`AccessTools`、`公开面`、`收窄` 检索活跃笔记：

- [I4 公开模组 API](2026-12-06-modding-public-api.md)：一致，本篇细化它。"Game 的 public 不收窄"一点经本篇复核维持；本篇增加 Game 快照（第 33 项），并把第一份 `harmony-targets.txt` 提前到 4d 之后。那篇的相关段落、"明确不做"、A6 和 H4d 审计行已加指向本篇的链接。
- [只读装置查询服务](../feature/2026-12-09-mod-contraption-query.md)：一致。模组要的装置和零件状态推荐由它提供（值类型拷贝）；Game 保持 public 不改变它的设计。
- [程序集拆分](2026-12-05-assembly-split.md)：前置。S 之后测试才能直接引用 Game（4b）；它的 C2 在 `Game/Core/AssemblyInfo.cs` 给了 Desktop 一行 `InternalsVisibleTo`，本篇不扩大这个名单，除非某个程序集确实要调 `internal` 钩子。
- [模组加载器](2026-12-05-mod-loader.md)：相关。代码模组以 7.0 CoreCLR 为目标；Game 保持 public 后，类型化补丁和直接调用都不需要 publicizer，CoreCLR 的成员访问检查只在模组调用 `internal` 成员时出现。数据模组依赖序列化字段名的风险留在那篇。
- [H3g 拆类](2026-12-08-h3g-class-split.md)：一致。改签名的工作都要在第一份 `harmony-targets.txt` 之前；4d 的属性化同样受这个期限约束。
- [docs/architecture/modding.md](../../../../docs/architecture/modding.md)：已同步。"Stability policy"写明 Game 保持 public、快照是记录不是承诺、`harmony-targets.txt` 的时间。

## Alternatives considered

- **Game 默认 `internal`，在类型一级收窄（本篇第一稿）** — 最强的理由：模组只对 Modding 编译，发行后 Game 的任何重构都不会让模组在编译期绑定的成员 `MissingMethodException`；改动只是约 630 个类型声明上的一个词，IL 只差 TypeDef 的可见性位，按 `BindingFlags.Public` 找成员的反射照样工作，`XmlSerializer` 要的 `ContraptionDataset` 单独保留 public 即可。否掉，因为它在实践中破坏第 3 个目标（Harmony 级的代码模组）。类型化的补丁编译不过，模组只能退回字符串和 `AccessTools`：

  ```csharp
  // Game public：补丁目标和参数都是类型，改名在编译期报错
  [HarmonyPatch(typeof(Contraption), nameof(Contraption.IsBroken))]
  static class KeepIntact
  {
      static void Postfix(Contraption __instance, ref bool __result)
      {
          if (__instance.NumOfIntegralParts() > 3)
              __result = false;
      }
  }

  // Game internal：目标是字符串，实例是 object，调用游戏方法要反射
  [HarmonyPatch("RiseAndSwine.Construction.Contraption", "IsBroken")]
  static class KeepIntact
  {
      static void Postfix(object __instance, ref bool __result)
      {
          var parts = (int)AccessTools.Method(__instance.GetType(), "NumOfIntegralParts").Invoke(__instance, null);
          if (parts > 3)
              __result = false;
      }
  }
  ```

  后一种写法让名字重新变成数据，违背 CLAUDE.md"能用代码写的就不用字符串"的规则，改名后要到运行时才失败；另一条路是每个模组作者在每次游戏更新后重跑 publicizer，在 CoreCLR 上还要 `IgnoresAccessChecksToAttribute`。同类游戏都让游戏程序集保持 public（RimWorld、Valheim/BepInEx、KSP），Minecraft 在去掉混淆以方便模组。它的好处（维护者重构的自由）不在四个目标里，而零用户窗口里的改名和改形（4d）照样能做。盘点里 Game 以外的 1196 个使用者全是本仓库自己的代码，不说明模组会怎么用。
- **Game 里留一个精选的公开面（`Contraption`、`BasePart` 的查询、`LevelManager` 状态、`GameTime` 保持 `public`，其余 `internal`）**（H5 计划第 4 步原文） — 最强的理由：模组能直接用熟悉的游戏类型，其余部分不受约束。否掉：补丁的目标不限于精选的那几个类型，精选面以外的类型照样写不出类型化补丁；精选面上的类型也正是第 3 步要重组的 `Contraption`。
- **类型保持 `public`、成员全部改 `internal`** — 最强的理由：`typeof(Contraption)` 还能写，公开面小。否掉：`nameof`、类型化的 `__result` 和在补丁里直接调用游戏方法照样不行；要逐个改五千多个成员；按 `BindingFlags.Public` 找成员的反射（回放、测试）会失效。
- **逐个成员收窄到最小可见性，作为必做项** — 最强的理由：最精确，读代码的人一眼看出成员的作用域。否掉作为必做项：收益只是风格，和只看公开成员的反射冲突，改动量大；作为可选项保留在 4d（第 5 条）。
- **不做 Game 快照，只靠 `harmony-targets.txt`** — 最强的理由：少一个六千多行的文件，补丁目标本来就由 `harmony-targets.txt` 记录。否掉：`harmony-targets.txt` 只列方法，看不到字段、属性、类型和序列化字段名的变化，而直接调用 Game 的代码模组和数据模组依赖这些；它还要等到 4d 之后才有。
- **回放沿用最早的 `[FormerlySerializedAs]` 名，新旧名都能查**（第二轮审查给的 (a)） — 最强的理由：4d 的字段可以照常改成 `m_` 风格，回放的 JSON 和 `get` 路径不受影响。否掉：今天已经有大量带 `[FormerlySerializedAs]` 的字段按新名字写进回放 JSON（`FaceRotation.TargetInfo.IgnoreX` 等），换成旧名就改变了现有输出；不序列化的字段也没有这个特性；见"回放字段名的取舍"。
- **拒绝改回放能列出的字段的名字**（第二轮的 (b)） — 最强的理由：回放输出和 `get` 路径永远不变，不用评审去看键的变化。否掉：没有存下来的东西依赖这些键（基线只存哈希，指南看不到它们），却让约 350 个字段改不了 `m_` 风格；依赖它们的脚本在旧名上已经会报错，不会悄悄出错；见"回放字段名的取舍"。
- **用 `[ModApi]` 一类的特性标出公开面** — I4 已否掉（多一套要维护的标记）；这里快照就是清单。
- **用 Microsoft 的 PublicApiAnalyzers 做 Game 快照** — I4 已否掉（只在 Unity 编译里跑，`check.py` 跑不到，看不到序列化字段）。
- **盘点工具做成 namecheck 的子命令** — 最强的理由：namecheck 已经读了关卡数据和资源，能直接拿到名字绑定，不用编译输入快照。否掉：namecheck 用存根绑定，测试和编辑器代码里大量 UnityEditor、NUnit 调用绑不上，"Game 以外用到"会漏；而且 namecheck 是每次 `check.py` 都跑的检查，盘点只在动手前跑一次。盘点用编译输入快照，名字绑定直接调用 namecheck 和 RenameMembers 的代码。

## Acceptance criteria

1. 本篇随附：`tools/analysis/GameApi` 的自测通过（含单独搬走的文件按外面计算的用例），`docs/reports/game-api-inventory.md` 由它生成，`RenameMembers --self-test` 和 `check.py` 通过。
2. 4a 之后：改动 Game 公开面而不改 `game-api.txt`，`check.py` 报错；快照里没有绑定失败的类型名。
3. 4e 之后：`harmony-targets.txt` 存在并由检查保持最新。
4. 第一份 `harmony-targets.txt` 之前：4d 的查询方法和配对 setter 都已是属性（动画事件接收者和有意保留的除外，各写原因），MonoBehaviour/ScriptableObject 上没有 public 字段，盘点里的风格列为零或每项有原因。
5. 里程碑 10：类型化的示例 Harmony 模组（第 7 条）对 Game 引用程序集编译并在桌面播放器里运行。

## Risks

- **快照的存根**：Game 的公开签名用到几百个 Unity 类型，存根要跟着补；补漏了第 33 项就报错，所以风险是工作量而不是漏报。如果存根膨胀到难以维护，退路是在 `check.py` 之外（本机检查、编译输入快照）生成快照，但那样 GitHub 检查就看不到，要另写笔记。
- **快照的冲突**：4d 期间几乎每个 PR 都改快照；按类型排序可以把冲突限制在同一类型上，真冲突时重新生成即可。
- **按 `BindingFlags.Public` 的反射**：可选的成员级收窄要经过第 5 条的拒绝规则；新加的反射点要进 `reflection-sites.txt`（namecheck 已有的规则）。
- **公开面不是承诺这一点需要说清**：Game 全部 public，模组作者可能把它当成 API。`modding.md` 和 SDK 模板要写明只有 Modding 受 SemVer 约束，`harmony-targets.txt` 的差异和发行说明是唯一的变更通知。
- **盘点是上界也是下界**：名字绑定按名字匹配，偏多；Roslyn 不绑定的用法（`foreach` 的 `GetEnumerator`、解构、隐式转换、集合初始化的 `Add`）和运行时拼出名字的反射看不到，偏少。报告开头写明了；它决定的是先后和规模，每一步的正确性由编译、IL 证明和检查保证。
