# Agent Note: transform.Find 调用点清单：给手工迁移列出每处的隐患

Status: proposed

## Problem

H5 第 3a 步（[计划](../../../../docs/plans/phase-h5.md)）要把游戏代码里按名字找物体的调用（`Transform.Find`、`GameObject.Find`）换成 `[SerializeField] private` 字段。换之前要知道每一处会不会因此改变行为：目标在编辑期是否存在、是否在同一个预制体里、每个用到脚本的预制体和场景里是否都唯一、运行时有没有代码改名、移走、销毁、重排目标，或者造出一个同名物体抢先被找到。

这些条件一半在代码里，一半在资源里。#443 对自己改的 44 处做过一次人工核对：按脚本 `.cs.meta` 的 GUID 找出所有用户，再逐个看子物体在不在。这种核对没留下工具，换一批调用点就要重来。

本笔记最初的方案是让工具**证明**哪些调用点可以自动迁移（Auto），再由迁移工具批量改写。这条路已经否掉：做到可靠以后没有一个调用点是 Auto，要同时可靠又有用就得做完整的数据流分析。证据和重提条件见 [被否的静态证明方案](../../rejected/architecture/2026-12-11-static-find-auto-migration.md)。现在的做法是：哪个子系统在第 3 步的重构里被动到，就顺手把它的 `Find` 手工改成序列化引用，每一处都带证据审查（和"为什么"注释随重构走是同一条规矩）。工具的角色随之改成**清单**：逐个调用点列出它找到的隐患，告诉迁移的人先看哪里。

失败条件：有人把清单里"没有隐患"读成"可以放心迁移"。工具只跟踪常见的数据流，看不见的东西在报告开头逐条写明；空的隐患列表不是证明，迁移仍然逐处审查。

## Proposal

### 工具形态

`tools/analysis/FindClassifier/` 是一个 .NET 8 控制台程序，不需要 Unity。目录名沿用分类器时期的名字，CI 和 `affected.py` 都按这个路径接线：

- `inventory --root . --out docs/reports/find-inventory.md`：在本机约 20 秒读完全部代码和 2447 个预制体、33 个场景，写出清单。
- `self-test`：在临时目录里搭一个夹具仓库并跑一遍。每个 `Find` 调用所在行都带一个 `// expect:` 注释，按列顺序写着期望的第一条隐患或 `none`；结果必须逐条吻合，不能多也不能少。报告本身也要满足几条断言（写明"空列表不是证明"、列出反射写入、无界改动按文件夹列出、带类型的改动不进无界列表）。CI 中它属于 `format-selftests`（`tools/ci/affected.py`），改动 `tools/analysis/FindClassifier/` 或 `tools/namecheck/` 时运行。

清单是快照，不进 `tools/check.py` 的过期检查。迁移某个子系统之前重新生成，PR 描述里贴这个子系统对应的行。

### 代码侧（Roslyn）

- 编译 `Assets/Scripts` 下除 Editor 文件夹以外的全部脚本，加上名字检查器的 Unity 桩（`tools/namecheck/StyleUnityApi.cs`，链接编译进来）和工具自己的一小段包类型桩（UI Toolkit 元素、渲染图的 `TextureDesc`、UI Toolkit 的 `FontAsset`：它们的 `name` 不是物体名，字体资源也不是层级里的对象）。调用点要绑定到 `UnityEngine.Transform.Find` 或静态的 `UnityEngine.GameObject.Find`，所以 `List<T>.Find` 和游戏自己的 `Find` 不会混进来。
- 代码分别按无宏定义（玩家视角）和 `UNITY_EDITOR` 各解析一遍，取并集；只在 Editor 下编译的调用点带 `Editor-only code`。
- 接收者要**绑定**到 `Component.transform`/`gameObject`，才算脚本自己的 transform。反编译代码里大量局部变量就叫 `gameObject`、`transform`，只看语法会认错。链式调用（`transform.Find("a").transform.Find("b")`）按完整路径 `a/b` 解析，报告把内外两节互相标出；链上任一节不是常量，整条链都算非常量。
- 用户集合 = 包含 `Find` 的类型及其所有非抽象子类，经与文件同名的类映射到脚本 GUID。被 `AddComponent<T>()`、`AddComponent(typeof(T))` 或泛型方法里按约束展开的 `AddComponent<T>()` 添加的类型，带 `script added at run time`。
- 运行时取名：`new GameObject(常量)`、`x.name = 常量`，以及 `"Slot" + i`、`string.Format("Step{0}", n)`、插值字符串的常量前缀。路径的任一节与之重名，带 `name given at run time`。
- 层级改动（`Code.CollectMutations`）：扫描全部运行时代码，收集 `SetParent`/给 `.parent` 赋值、`DetachChildren`、改 `.name`（包括改成常量）、`Destroy`/`DestroyImmediate`（销毁 Transform 以外的组件不算）、`SetSiblingIndex`/`SetAsFirstSibling`/`SetAsLastSibling`、`SetActive`（非常量 `true` 时）。网格、贴图、材质等资源对象不在层级里，不算；桩里没有的成员如果挂在包里的资源类型上（TextMeshPro 字体资源的 `material`），也按资源处理。
- 刚创建的对象（`Instantiate`、`new GameObject`、只存过这类值的私有非序列化字段、只返回这类值的方法）被追加到父节点子列表末尾，移动、销毁、停用它们不改变编辑期目标的查找结果，所以跳过。两种例外保留，并且算作无界（一旦挂到父节点下，新对象可以在任何地方）：把它挪到兄弟前面（可能抢在编辑期同名物体之前被 `Transform.Find` 找到），以及给它一个运行时才知道的名字（可能成为 `GameObject.Find` 的结果；常量名已由"运行时取名"覆盖）。
- 被改的对象能是哪些，用两种界估计：
  - **携带的组件**：被改对象的静态类型是某个游戏组件 `C`（字段、`GetComponent<C>()`、`FindAnyObjectByType<C>()` 的结果、遍历 `C` 集合的循环变量，或者脚本自己的对象），那它挂着 `C`；`GetChild(i)`、`foreach (Transform t in x.transform)` 得到的是"父节点挂着 `C` 的对象"，判定时按父节点核对（路径第一节的父节点就是用户本身）。`C` 或其子类被运行时添加时，这个界作废。
  - **来源（`Origins.cs`）**：沿局部变量、字段、序列化字段、集合（`Add`/`Insert`/`[i] =`，以及复制构造 `new List<T>(other)` 带过来的元素）、参数（取全部调用点的实参）和返回值追踪对象从哪来。脚本自己的对象、序列化字段指向的对象，以及它们往下一层的子物体，只可能在挂着该脚本的预制体或场景里；再往下、Unity 消息的参数、虚方法和委托能调用的方法的参数、静态查找等，都算"任何地方"。
- 归到调用点上的隐患：对每个用户里查找经过的对象（路径上的每一节，以及改名后可能抢先匹配的同级对象），改动按两种界都可能碰到时，包含调用的类型自身（或其基类、子类）做的改动 → `type changes the hierarchy at run time`；其他类型、且至少一种界有效 → `another type can change the target`。两种界都无效的其他类型改动**不再摊到每个调用点上**，报告按文件夹和类型在 "Changes the tool cannot bound" 一节列出，迁移一个子系统时读它自己文件夹的那几条，以及会操作它的对象的代码。`Transform.Find` 不管激活状态，所以不看停用；`GameObject.Find` 不管兄弟顺序，所以不看重排。
- 只列出、不落到调用点上的全局隐患：类型只在运行时才知道的 `AddComponent`（`ObjectDeserializer` 按名字加组件等），以及经 `FieldInfo`/`PropertyInfo.SetValue` 用反射写字段的调用（这样写过的字段可以指向任何对象，"序列化字段只指向本预制体或场景里的对象"这条界对它们不成立）。

### 资源侧（Unity YAML，无 Unity）

- 用名字检查器的 YAML 读取器（`tools/namecheck/UnityYaml.cs`，链接编译进来）读每个 `.prefab` 和 `.unity`，按 `m_Children` 的顺序重建 GameObject 层级。名字按 YAML 规则去引号。名字如果折到下一行，读取器拼不起来，就记为"未知"，经过它的路径带 `asset hierarchy not resolved`。
- 嵌套预制体实例只出现在 `Assets/LevelBaked/` 的 277 个烘焙关卡里，而且只有一层。工具从源预制体克隆出实例，再套用实例的 `m_Name`/`m_IsActive` 覆盖、`m_RemovedGameObjects`、`m_RemovedComponents`，挂上新增的子物体和组件。解析不了的整棵子树记为"未解析"。今天的仓库里没有这种节点（报告头部写着计数）。
- 二进制关卡路径（`*_data.bytes` 经 `ObjectDeserializer`）只对已有子物体用 `transform.Find` 设置属性；烘焙关卡与它的对等由 level-parity 检查保证，所以读烘焙关卡就覆盖了关卡数据对子物体的覆盖。

### 隐患

全部隐患都按固定顺序检查并保留在报告里：

| 隐患 | 含义 |
|---|---|
| test support code / Editor-only code | 不是玩家会跑的游戏代码 |
| non-literal path | 路径不是常量 |
| not in a component / static context | 包含类型不是 Unity 组件，或在静态成员里，没有实例能放字段 |
| script added at run time | 这类用户不在任何资源里 |
| receiver is not the script's own transform / lookup under a GameObject.Find result | 起点不是脚本自己的 transform |
| unusual path | 路径有空节、`.`、`..` |
| no prefab or scene uses the script / asset hierarchy not resolved / target missing in every user / target missing in some users / ambiguous: duplicate sibling names | `Transform.Find` 在各用户里解析不到、解析不全或有同名兄弟（`Transform.Find` 只取第一个，序列化引用不能依赖这个顺序） |
| GameObject.Find with a path / script on a prefab: the searched scene is not known / no object of that name… / name not unique… / target not in the script's scene / target or an ancestor is inactive | `GameObject.Find` 的目标不唯一、不在同一场景或不激活 |
| name given at run time | 路径某一节与运行时取的名字重名 |
| type changes the hierarchy at run time / another type can change the target | 见上文"归到调用点上的隐患" |

### 2026-12-11 的清单

486 个调用点（`Transform.Find` 426 个，`GameObject.Find` 60 个），419 个有隐患，67 个没找到隐患（不是证明）。无界改动 312 条：172 条停用（只影响 `GameObject.Find`），140 条其他改动分布在 62 个类型里，其中 35 条是给刚创建的对象重排或取运行时名字。完整数字和逐条清单见 [清单](../../../../docs/reports/find-inventory.md)。

更正：本笔记和 PR 描述的旧版写过"读了 2455 个预制体"和"117 条界定不了的改动"。实际是 2447 个预制体；旧报告 "Changes the classifier cannot bound" 一节共 290 行，其中 117 条是停用以外的改动（55 个类型），173 条是停用。

### 与手工迁移的关系

清单只告诉迁移的人先看哪里，不做迁移，也不替审查背书。按子系统迁移时：重新生成清单，贴出这个子系统的行；逐处核对隐患和无界改动，写下证据（为什么运行时不会改动目标、为什么每个用户里都唯一）；迁移工作里的每批 NameGuards 测试（断言字段在每个用户资源里都已赋值并指向旧路径找到的物体）和场景实例的 YAML 检查照常适用。

## Alternatives considered

- **用清单证明 Auto，再由工具批量迁移。** 这是本笔记的原方案，已否掉，见 [被否的静态证明方案](../../rejected/architecture/2026-12-11-static-find-auto-migration.md)。
- **删掉工具，迁移时人工核对。** 最强的理由：既然不再证明，工具的维护成本就要和它省下的人工比。没选：资源侧的核对（按 GUID 找全部用户、套用嵌套实例的覆盖、逐节核对同名兄弟）和代码侧的"谁在运行时动层级"都是机械活，#443 的人工核对就是因为没留下工具才每批重来；清单让迁移的人从隐患开始看，而不是从零开始找。
- **把无界改动照旧摊到每个调用点上。** 分类器时期这么做是为了证明：任何一条界定不了的改动都能让 Auto 不成立。改成清单以后，这样做会让每个 `Transform.Find` 调用点都带同一条长隐患，真正局部的隐患被淹没。现在按文件夹列一次，报告开头写明它们可能碰到任何调用点。
- **做成 Unity Editor 菜单工具，直接用 Unity 的预制体 API 解析层级。** 最强的理由：嵌套预制体、覆盖、变体都由 Unity 自己解析，不会和引擎有偏差。没选：它要占用集成 Editor 的锁，子代理不能开 Unity，CI 也没法几秒钟跑一次自测；这个仓库的嵌套只有烘焙关卡里的一层，离线解析能覆盖，覆盖不了的记为"未解析"。Unity 侧的核对留给迁移时的 NameGuards 测试。
- **Roslyn 输出 JSON，资源侧用 Python（`tools/analysis/unity_yaml.py`）。** 没选：两种语言加一层 JSON 接口，自测也要拆成两份，CI 和 `affected.py` 都得接两处。名字检查器的 C# 读取器只缺去引号这一步，补在工具里就够了。
- **放进名字检查器（`tools/namecheck`）。** 名字检查器的自测要跑 13 到 23 分钟；清单也不是必须通过的检查，而是给迁移用的报告。所以做成独立工具，只链接它的 YAML 读取器和 Unity 桩。
- **在 `tools/check.py` 里检查清单是否过期。** 清单会随每个改动预制体或脚本的 PR 变化，而它只在迁移某个子系统时有用。每次 `check.py` 多编译一个项目、多跑 20 秒，换来的只是逼人重新生成一份暂时没人看的报告。

## Acceptance criteria

- `dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test` 通过；CI 在 `format-selftests` 选中时运行它。
- `docs/reports/find-inventory.md` 与本 PR 的代码和资源一致（用 `inventory` 命令重新生成时没有差异）。
- 报告和本笔记都写明：空的隐患列表不是证明。
- 每个迁移 `Find` 的 PR 贴出这个子系统的清单行，逐处写明证据，NameGuards 测试通过。

## Risks

- 清单漏报：两种界和来源分析只跟踪常见的数据流（[被否的静态证明方案](../../rejected/architecture/2026-12-11-static-find-auto-migration.md) 里列出了已知的不完整处）；无界改动、运行时才知道类型的 `AddComponent`、反射写字段、`Assets/Scripts` 以外的代码（包、Editor 脚本）都不落到调用点上。缓解：报告开头逐条列出这些盲区，迁移逐处审查，NameGuards 测试和 Play 模式冒烟兜底。
- 清单误报：两种界都偏保守，例如 `ObjectiveSlot` 移动的是自己子树里的物体，但来源分析只知道"挂着 `ObjectiveSlot` 的预制体里的某个物体"，同一预制体里的查找都会带上这条隐患。代价只是多看几处。
- 清单是快照。PR 改了预制体或脚本，隐患就可能变；迁移前必须重新生成。`inventory` 读不了某个预制体或场景时以 1 退出（那里可能藏着用户或目标）。
