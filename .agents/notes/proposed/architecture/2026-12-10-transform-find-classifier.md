# Agent Note: transform.Find 改序列化引用之前，先用离线分类器证明哪些调用点可以自动迁移

Status: proposed

## Problem

H5 第 3a 步（[计划](../../../../docs/plans/phase-h5.md)）要把游戏代码里按名字找子物体的调用（`Transform.Find`、`GameObject.Find`）逐个换成 `[SerializeField] private` 字段，由迁移工具让 Unity 在每个用到该脚本的预制体和场景里写好字段。计划把调用点分成两类：

- **Auto**：目标在编辑期就存在，并且同脚本处在**同一个**预制体里；**每一个**用到这个脚本的预制体和场景都满足这一点；路径唯一（`Transform.Find` 遇到同名兄弟只取第一个，序列化引用不能依赖这个顺序）；如果是 `GameObject.Find`，目标和它的所有祖先都处于激活状态；查找之前没有代码改名、改父节点、销毁或重新实例化目标。
- **Manual**：其余情况，包括运行时生成的目标、跨预制体或跨场景的查找、不同用户之间目标不一致、"找不到是正常情况"的调用点（[#443](https://github.com/NewbieXvwu/rise-and-swine/pull/443) 的 (b) 类）。

这些条件一半在代码里（接收者是不是脚本自己的 `transform`、路径是不是常量、有没有 `AddComponent` 这个脚本、类型会不会在运行时改层级），一半在资源里（脚本挂在哪些预制体和场景上、路径在每个用户里能否唯一解析）。#443 对自己改的 44 处做过一次人工核对：按脚本 `.cs.meta` 的 GUID 找出所有用户，再逐个看子物体在不在。这种核对没留下工具，换一批调用点就要重来；四百多处靠人工核对，也很难做到保守。分批之前需要一份可复现的分类，并且每条 Manual 都要写明具体原因。

失败条件：分类器把不该自动迁移的调用点判成 Auto。迁移之后，原来运行时 `Find` 得到 `null`（或者得到另一个物体）的地方，会变成拿到编辑期写死的引用，行为就悄悄变了。所以分类器只在每一个条件都被证明时才给 Auto，证明不了的一律算 Manual。"运行时没有代码改动目标"也在被证明的条件之内，而且要对**全部**代码证明，不只是包含调用的类型：同一预制体上的其他脚本、关卡加载器、菜单都可能改名、移走或销毁目标（#520 的 DeepSeek 审查 P2-1）。

## Proposal

本 PR 只落地分类器和它的报告，不迁移任何调用点。

### 工具形态

`tools/analysis/FindClassifier/` 是一个 .NET 8 控制台程序，不需要 Unity：

- `classify --root . --out docs/reports/find-classification.md`：在本机约 12 秒读完全部代码和 2455 个预制体、33 个场景，写出报告。
- `self-test`：在临时目录里搭一个夹具仓库，跑分类器。每个 `Find` 调用所在行都带一个 `// expect:` 注释，写着按列顺序排列的期望类别或第一条原因；分类结果必须逐条吻合，不能多也不能少。CI 中它属于 `format-selftests`（`tools/ci/affected.py`），改动 `tools/analysis/FindClassifier/` 或 `tools/namecheck/` 时运行。

报告是计划用的快照，不进 `tools/check.py` 的过期检查。每一批迁移开始前重新生成，PR 描述里贴这一批对应的行。

### 代码侧（Roslyn）

- 编译 `Assets/Scripts` 下除 Editor 文件夹以外的全部脚本，加上名字检查器的 Unity 桩（`tools/namecheck/StyleUnityApi.cs`，链接编译进来）。调用点要绑定到 `UnityEngine.Transform.Find` 或静态的 `UnityEngine.GameObject.Find`，所以 `List<T>.Find` 和游戏自己的 `Find` 不会混进来。接收者类型桩里没有的时候，只有 `.transform` 成员或名为 `Transform` 的错误类型才算 `Transform.Find`。
- 代码分别按无宏定义（玩家视角）和 `UNITY_EDITOR` 各解析一遍，取并集；只在 Editor 下编译的调用点记为 Manual。
- 接收者要**绑定**到 `Component.transform`/`gameObject`，才算脚本自己的 transform。反编译代码里大量局部变量就叫 `gameObject`、`transform`，只看语法会把它们误认成自己。链式调用（`transform.Find("a").transform.Find("b")`）按完整路径 `a/b` 解析；链上任一节不是常量，整条链都算非常量。常量（`const`、常量拼接）按字面量处理。
- 用户集合 = 包含 `Find` 的类型及其所有非抽象子类，经与文件同名的类映射到脚本 GUID。全代码里被 `AddComponent<T>()` 或 `AddComponent(typeof(T))` 添加过的类型，记为"运行时添加"，因为这类用户不在任何资源里。
- 运行时取名：全代码里 `new GameObject(常量)`、`x.name = 常量` 给出的名字，以及 `"Slot" + i`、`string.Format("Step{0}", n)`、插值字符串的常量前缀。路径的任一节与之重名即算 Manual。这样会把"找不到就创建"一类调用点挑出来，代价是偶尔误伤：`PartListing` 给新建的标签取名 `KingsFavorite`，`CakeRaceReplayEntry` 的同名查找就被判成了 Manual。
- 运行时添加的脚本：`AddComponent<T>()`、`AddComponent(typeof(T))`；泛型方法里的 `AddComponent<T>()` 按 `T` 的约束展开成所有满足约束的游戏类型（`Button.ActionOf<T> where T : PressAction` 加的是全部 `PressAction` 子类，测试支持代码 `where T : BasePart` 加的是全部零件）。类型只在运行时才知道的调用（`ObjectDeserializer` 按名字加组件、`ComponentHelper`、约束只到 `Component` 的泛型）列在报告末尾，见 Risks。
- 层级改动（`Code.CollectMutations`）：扫描**全部**运行时代码（玩家和 `UNITY_EDITOR` 两种编译都扫，任何类型，不止组件），收集六种改动：`SetParent`/给 `.parent` 赋值（改父节点）、`DetachChildren`、改 `.name`（**包括改成常量**：旧名字消失，审查 P2-3）、`Destroy`/`DestroyImmediate`（销毁非 Transform 的组件不改层级，不算）、`SetSiblingIndex`/`SetAsFirstSibling`、`SetActive`（非常量 `true` 时）。对象初始化器里的 `new X { name = ... }` 是给新对象取名，不算改名。网格、贴图、材质等资源对象不在层级里，也不算。
- 被改的对象能是哪些，用两种界各自独立地证明，任一种证明够不着就不算：
  - **携带的组件**：被改对象的静态类型是某个游戏组件 `C`（字段、`GetComponent<C>()`、`FindAnyObjectByType<C>()` 的结果，或者脚本自己的对象），那它一定挂着 `C`（或子类）；`transform.GetChild(i)`、`foreach (Transform t in x.transform)` 得到的是"父节点挂着 `C` 的对象"。`C` 或其子类被运行时添加时，这个界不成立。
  - **来源（`Origins.cs`）**：沿局部变量、字段、序列化字段、集合（`Add`/`Insert`/`[i] =`）、参数（取全部调用点的实参）和返回值追踪对象从哪来。新建的对象（`Instantiate`、`new GameObject`、只存过这类值的私有非序列化字段、只返回这类值的方法）直接放过：它们被追加到父节点子列表**末尾**，排在编辑期子物体之后，`Transform.Find` 仍先返回编辑期那个对象。脚本自己的对象、序列化字段（Unity 只会填入同一预制体或场景里的对象，或资源）指向的对象，以及它们往下**一层**的子物体，只可能在挂着该脚本的预制体或场景里：运行时加到它们下面的子物体是实例化出来的预制体根节点，不会是另一个预制体内部的对象。再往下、跨对象的导航、Unity 消息的参数、虚方法和委托能调用的方法的参数、静态查找等，都算"任何地方"。递归的值按"任何地方"处理，不缓存。
- 判定：对每个用户里查找经过的对象（路径上的每一节，以及与它们同级、改名后可能抢先匹配的对象），只要有一条改动按两种界都可能碰到，就是 Manual。按改动所在类型分三种原因：包含调用的类型自身（或其基类、子类）→ `type changes the hierarchy at run time`；其他类型、且至少一种界有效 → `another type can change the target`；两种界都无效 → `an object of any type is changed at run time`。最后这种对每个调用点都成立，报告只在 "Changes the classifier cannot bound" 一节列一次。`Transform.Find` 不管激活状态，所以不看 `SetActive`；`GameObject.Find` 不管兄弟顺序，所以不看重排。

### 资源侧（Unity YAML，无 Unity）

- 用名字检查器的 YAML 读取器（`tools/namecheck/UnityYaml.cs`，链接编译进来）读每个 `.prefab` 和 `.unity`，按 `m_Children` 的顺序重建 GameObject 层级。名字按 YAML 规则去引号（单引号里的 `''`，双引号里的 `\xE4` 等转义）。名字如果折到下一行，读取器拼不起来，就记为"未知"，凡是经过它的路径都不算证明。
- 嵌套预制体实例只出现在 `Assets/LevelBaked/` 的 277 个烘焙关卡里，而且只有一层。分类器从源预制体克隆出实例，再套用实例的 `m_Name`/`m_IsActive` 覆盖、`m_RemovedGameObjects`、`m_RemovedComponents`，挂上新增的子物体和组件。源预制体本身如果又嵌套实例，或者覆盖指向无法定位的对象，整棵子树就记为"未解析"：其中源预制体带的每个脚本都算一个结果未知的用户。今天的仓库里没有这种节点（报告头部写着计数）。
- 二进制关卡路径（`*_data.bytes` 经 `ObjectDeserializer`）只对已有子物体用 `transform.Find` 设置属性，不创建也不改名；烘焙关卡与它的对等由 level-parity 检查保证。所以读烘焙关卡就覆盖了关卡数据对子物体的覆盖。

### 分类规则

按下表的顺序检查，全部原因都保留在报告里，计数用第一条：

| 条件 | 不满足时的 Manual 原因 |
|---|---|
| 不在 `TestSupport/`，不只在 Editor 下编译 | test support code / Editor-only code |
| 路径是常量 | non-literal path |
| 包含类型是 Unity 组件，且是实例方法（`GameObject.Find` 在静态成员里没有实例能放字段） | not in a component / static context |
| 脚本不被 `AddComponent` | script added at run time |
| `Transform.Find`：接收者是自己的 transform，或另一个满足条件的 Find 的结果 | receiver is not the script's own transform / lookup under a GameObject.Find result |
| `Transform.Find`：路径没有空节、`.`、`..` | unusual path |
| `Transform.Find`：至少有一个用户；每个用户里每一节都恰好匹配一个子物体 | no prefab or scene uses the script / asset hierarchy not resolved / target missing in every user / target missing in some users / ambiguous: duplicate sibling names |
| `GameObject.Find`：名字里没有 `/`；所有用户都在场景里；全部预制体和场景里恰好一个同名物体（预制体根也算，因为代码常把实例改回预制体名）；它和脚本在同一场景；它和所有祖先都激活 | GameObject.Find with a path / script on a prefab: the searched scene is not known / no object of that name… / name not unique… / target not in the script's scene / target or an ancestor is inactive |
| 路径各节都不是运行时取的名字 | name given at run time |
| 没有代码能在运行时改动查找经过的对象（见上；`GameObject.Find` 也查） | type changes the hierarchy at run time / another type can change the target / an object of any type is changed at run time |

### 2026-12-10 的结果

合并 main 之后共 486 个调用点：`Transform.Find` 426 个，`GameObject.Find` 60 个，**没有一个 Auto**。第一条原因的分布（报告 "Manual sites by first reason"）：接收者不是自己的 transform 132，脚本被运行时添加 102，任意对象被改动 67，其他类型能改动目标 35，非常量路径 32，`GameObject.Find` 的脚本在预制体上 32，包含类型自身改层级 21，测试支持代码 20，部分用户缺目标 18。完整数字和逐条清单见 [报告](../../../../docs/reports/find-classification.md)。

旧版只查包含调用的类型，得到 130 个 Auto，这 130 个现在全部是 Manual：63 个只差"任意对象被改动"，35 个另外还有可归因的改动（例如 `ObjectiveSlot` 把同一预制体里的 `snoutReward` 移到上一级，`Bridge` 销毁、移动同一关卡里的绳索节点，`PageSelector` 给同一预制体里的页点改名后销毁），30 个另外还有运行时添加脚本（旧版漏掉了泛型 `AddComponent<T>()`），2 个是自身类型的改动。报告里 "Changes the classifier cannot bound" 一节列了 117 条（不算只影响 `GameObject.Find` 的停用）界定不了的改动，分布在 55 个类型里，例如 `TutorialBook` 用 `transform.Find("PagePivot")` 再 `Find("Page")` 拿到编辑期的 `Page` 后移走、销毁它，`AudioManager` 改名、移走作为参数传进来的音源对象，`PartListing` 清空某个容器的子物体。只要还有一条，所有 `Transform.Find` 调用点都是 Manual。所以第一批迁移之前，要先把这些改动界定下来：要么让分析跟得更远（两层以上的常量路径 `Find`、`AddComponent` 的接收者、`GetChild` 之后的再导航），要么改代码，让改动作用于有类型的引用或新建的对象。

更正：PR 描述和本笔记旧版写的第一原因计数"`GameObject.Find` 的脚本在预制体上 45，部分用户缺目标 28，运行时 `AddComponent` 17"有误：45 和 28 是"每条原因计一次"的计数，旧报告里对应的第一原因计数是 33、27、31（审查 P2-2）。本版的数字都从重新生成的报告里抄。

### 与迁移工具的分工

分类器给出候选清单，迁移工具（Unity Editor 内）只接 Auto 清单，写字段之前用 Unity 自己的预制体 API 再核对一遍。每一批的 NameGuards 测试断言字段在每个用户资源里都已赋值，并且指向旧路径找到的那个物体。分类器判错时，这一层会拦下来；分类器负责把需要人看的调用点提前、并带着原因挑出来。落地工具（源码改写 `rewrite`、Editor 写资源、守护测试）的设计见 [迁移工具笔记](2026-12-10-transform-find-migration-tool.md)。

## Alternatives considered

- **做成 Unity Editor 菜单工具，直接用 Unity 的预制体 API 解析层级。** 最强的理由：嵌套预制体、覆盖、变体都由 Unity 自己解析，不会和引擎有偏差。没选的原因：它要占用集成 Editor 的锁，子代理不能开 Unity，CI 也没法几秒钟跑一次自测；而这个仓库的嵌套只有烘焙关卡里的一层，覆盖种类也有限，离线解析能完整覆盖，覆盖不了的就记为"未解析"。Unity 侧的核对留给迁移工具和 NameGuards 测试，那一步本来就要开 Unity。
- **Roslyn 输出 JSON，资源侧和分类用 Python（`tools/analysis/unity_yaml.py`）。** `unity_yaml.py` 本身就支持带引号的多行标量和流式映射。没选的原因：两种语言加一层 JSON 接口，自测也要拆成两份，CI 和 `affected.py` 都得接两处。名字检查器的 C# 读取器只缺去引号这一步，补在分类器里就够了；名字折行的情况按"未知"保守处理，仓库里实测为 0。
- **放进名字检查器（`tools/namecheck`）。** 名字检查器的自测要跑 13 到 23 分钟，分四片并行，加一个场景就要多跑一遍全量。分类器也不是一条必须通过的检查，而是给计划用的报告。所以做成独立工具，只链接它的 YAML 读取器和 Unity 桩。
- **类型里只要出现 `SetParent`/`.parent =`/`Destroy` 就判 Manual。** 第一版就是这么做的：这一条成了 100 个调用点的第一原因，62 个调用点因为 `BasePart` 把刚 `Instantiate` 的粒子效果挂到自己身上而中招。新建对象追加在子列表末尾，不改变 `Transform.Find` 对编辑期目标的结果，于是把规则收窄到"既不是自己、也不是刚创建的对象"。收窄后这一条的第一原因降到 47 个。
- **只查包含调用的类型（及其基类）会不会改层级。** 这是第一次提交的做法，130 个 Auto 就是这么来的。DeepSeek 审查指出，同一预制体上的其他脚本、`BakedLevelLoader`、`PageSelector`、`AudioManager`、`Shop` 这类类型也能改动目标，而报告却说 Auto 的每个条件都已证明。现在的做法对全部代码证明，并用组件和来源两种界把"能碰到"收窄，否则任何一个按参数改对象的工具方法都会把全部调用点打成 Manual。
- **把界定不了的改动当作已知残余风险，照旧给 Auto，靠 NameGuards 测试和 Play 模式冒烟兜底。** 第一次提交就是这么写的。没选：NameGuards 只能核对编辑期的引用，运行时被移走、改名的目标它看不到；冒烟测试也只覆盖走到的路径。对 Auto 的承诺是"证明了"，那么证明不了的就只能是 Manual，由报告列出这些改动，留给后续逐条界定。
- **完整的全程序指针分析。** 能把界定不了的改动降到真正的全局来源（`GetRootGameObjects`、物理回调、Unity 消息参数），但实现量和出错面都远超一个分析工具该有的规模。现在的来源分析只做了最常见的几种数据流，剩下的在报告里逐条列出，方便按需补分析或改代码。
- **在 `tools/check.py` 里检查报告是否过期。** 报告会随每个改动预制体或脚本的 PR 变化，而它只在规划和审查迁移批次时有用。每次 `check.py` 都多编译一个项目、多跑 12 秒，换来的只是逼人重新生成一份暂时没人看的报告。

## Acceptance criteria

- `dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test` 通过；CI 在 `format-selftests` 选中时运行它。
- `docs/reports/find-classification.md` 与本 PR 的代码和资源一致（用上面的命令重新生成时没有差异）。
- 第一批迁移 PR 只迁移报告里的 Auto 调用点，PR 描述贴出这一批的分类行，NameGuards 测试通过。

## Risks

- 以下几处没有证明，Auto 不覆盖它们：
  - 类型只在运行时才知道的 `AddComponent`（`ObjectDeserializer` 按关卡数据里的名字加组件，`ComponentHelper.AddComponent(go, name)`，约束只到 `Component` 的泛型帮助方法），报告末尾逐条列出。它们理论上能给任何对象加任何脚本，使"没有脚本被运行时添加"不成立。`ObjectDeserializer` 预计会在 I3 第 (d) 步随二进制关卡路径一起删除。
  - `Assets/Scripts` 以外的代码（包、Editor 脚本）。
  - 反射：`ObjectDeserializer` 按关卡数据设置字段和属性。二进制关卡与烘焙关卡的对等由 level-parity 检查保证，分类器读的是烘焙关卡。
- 两种界和来源分析都偏保守，会把实际安全的调用点判成 Manual：例如 `ObjectiveSlot` 移动的是自己子树里的物体，但来源分析只知道"挂着 `ObjectiveSlot` 的预制体里的某个物体"，于是同一预制体里所有查找都被算进去。全局取名规则、"非自己的接收者一律 Manual"也属于这一类。这个方向的错误是安全的，代价只是少迁一些；要收窄，就加分析或改代码，并在自测里加夹具。
- 报告是快照。PR 改了预制体或脚本，分类就可能变；迁移批次必须用当时重新生成的报告。`classify` 读不了某个预制体或场景时以 1 退出（那里可能藏着用户或目标）。
