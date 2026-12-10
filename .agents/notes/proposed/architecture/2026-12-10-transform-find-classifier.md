# Agent Note: transform.Find 改序列化引用之前，先用离线分类器证明哪些调用点可以自动迁移

Status: proposed

## Problem

H5 第 3a 步（[计划](../../../../docs/plans/phase-h5.md)）要把游戏代码里按名字找子物体的调用（`Transform.Find`、`GameObject.Find`）逐个换成 `[SerializeField] private` 字段，由迁移工具让 Unity 在每个用到该脚本的预制体和场景里写好字段。计划把调用点分成两类：

- **Auto**：目标在编辑期就存在，并且同脚本处在**同一个**预制体里；**每一个**用到这个脚本的预制体和场景都满足这一点；路径唯一（`Transform.Find` 遇到同名兄弟只取第一个，序列化引用不能依赖这个顺序）；如果是 `GameObject.Find`，目标和它的所有祖先都处于激活状态；查找之前没有代码改名、改父节点、销毁或重新实例化目标。
- **Manual**：其余情况，包括运行时生成的目标、跨预制体或跨场景的查找、不同用户之间目标不一致、"找不到是正常情况"的调用点（[#443](https://github.com/NewbieXvwu/rise-and-swine/pull/443) 的 (b) 类）。

这些条件一半在代码里（接收者是不是脚本自己的 `transform`、路径是不是常量、有没有 `AddComponent` 这个脚本、类型会不会在运行时改层级），一半在资源里（脚本挂在哪些预制体和场景上、路径在每个用户里能否唯一解析）。#443 对自己改的 44 处做过一次人工核对：按脚本 `.cs.meta` 的 GUID 找出所有用户，再逐个看子物体在不在。这种核对没留下工具，换一批调用点就要重来；四百多处靠人工核对，也很难做到保守。分批之前需要一份可复现的分类，并且每条 Manual 都要写明具体原因。

失败条件：分类器把不该自动迁移的调用点判成 Auto。迁移之后，原来运行时 `Find` 得到 `null`（或者得到另一个物体）的地方，会变成拿到编辑期写死的引用，行为就悄悄变了。所以分类器只在每一个条件都被证明时才给 Auto，证明不了的一律算 Manual。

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
- 类型级层级改动：在包含该调用的类型（所有 partial 和游戏代码里的基类）中查找下面几种写法：对既不是自己、也不是本方法刚创建的对象做 `SetParent`、给 `.parent` 赋值、用非常量改 `.name`，或对它们 `Destroy`；另外还有 `SetSiblingIndex`/`SetAsFirstSibling`。"刚创建"指 `Instantiate`、`new GameObject`，以及只被这类值赋过的局部变量（可以穿过 `.transform`、`.gameObject`、`GetComponent`、类型转换和条件表达式）。销毁一个非 Transform 的组件不改层级。之所以放过新建对象：它们被追加到父节点子列表的**末尾**，排在编辑期子物体之后，`Transform.Find` 仍然先返回编辑期那个对象。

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
| 包含类型是 Unity 组件，且是实例方法 | not in a component |
| 脚本不被 `AddComponent` | script added at run time |
| `Transform.Find`：接收者是自己的 transform，或另一个满足条件的 Find 的结果 | receiver is not the script's own transform / lookup under a GameObject.Find result |
| `Transform.Find`：路径没有空节、`.`、`..` | unusual path |
| `Transform.Find`：至少有一个用户；每个用户里每一节都恰好匹配一个子物体 | no prefab or scene uses the script / asset hierarchy not resolved / target missing in every user / target missing in some users / ambiguous: duplicate sibling names |
| `GameObject.Find`：名字里没有 `/`；所有用户都在场景里；全部预制体和场景里恰好一个同名物体（预制体根也算，因为代码常把实例改回预制体名）；它和脚本在同一场景；它和所有祖先都激活 | GameObject.Find with a path / script on a prefab: the searched scene is not known / no object of that name… / name not unique… / target not in the script's scene / target or an ancestor is inactive |
| 路径各节都不是运行时取的名字 | name given at run time |
| 包含类型不改层级（见上） | type changes the hierarchy at run time |

### 2026-12-10 的结果

488 个调用点：`Transform.Find` 427 个，其中 127 个 Auto；`GameObject.Find` 61 个，其中 3 个 Auto；合计 130 个 Auto、358 个 Manual。第一条原因的分布：接收者不是自己的 transform 140，类型改层级 47，`GameObject.Find` 的脚本在预制体上 45，非常量路径 32，部分用户缺目标 28，测试支持代码 20，运行时 `AddComponent` 17。完整数字和逐条清单见 [报告](../../../../docs/reports/find-classification.md)。

### 与迁移工具的分工

分类器给出候选清单，迁移工具（Unity Editor 内）只接 Auto 清单，写字段之前用 Unity 自己的预制体 API 再核对一遍。每一批的 NameGuards 测试断言字段在每个用户资源里都已赋值，并且指向旧路径找到的那个物体。分类器判错时，这一层会拦下来；分类器负责把需要人看的调用点提前、并带着原因挑出来。落地工具（源码改写 `rewrite`、Editor 写资源、守护测试）的设计见 [迁移工具笔记](2026-12-10-transform-find-migration-tool.md)。

## Alternatives considered

- **做成 Unity Editor 菜单工具，直接用 Unity 的预制体 API 解析层级。** 最强的理由：嵌套预制体、覆盖、变体都由 Unity 自己解析，不会和引擎有偏差。没选的原因：它要占用集成 Editor 的锁，子代理不能开 Unity，CI 也没法几秒钟跑一次自测；而这个仓库的嵌套只有烘焙关卡里的一层，覆盖种类也有限，离线解析能完整覆盖，覆盖不了的就记为"未解析"。Unity 侧的核对留给迁移工具和 NameGuards 测试，那一步本来就要开 Unity。
- **Roslyn 输出 JSON，资源侧和分类用 Python（`tools/analysis/unity_yaml.py`）。** `unity_yaml.py` 本身就支持带引号的多行标量和流式映射。没选的原因：两种语言加一层 JSON 接口，自测也要拆成两份，CI 和 `affected.py` 都得接两处。名字检查器的 C# 读取器只缺去引号这一步，补在分类器里就够了；名字折行的情况按"未知"保守处理，仓库里实测为 0。
- **放进名字检查器（`tools/namecheck`）。** 名字检查器的自测要跑 13 到 23 分钟，分四片并行，加一个场景就要多跑一遍全量。分类器也不是一条必须通过的检查，而是给计划用的报告。所以做成独立工具，只链接它的 YAML 读取器和 Unity 桩。
- **类型里只要出现 `SetParent`/`.parent =`/`Destroy` 就判 Manual。** 第一版就是这么做的：这一条成了 100 个调用点的第一原因，62 个调用点因为 `BasePart` 把刚 `Instantiate` 的粒子效果挂到自己身上而中招。新建对象追加在子列表末尾，不改变 `Transform.Find` 对编辑期目标的结果，于是把规则收窄到"既不是自己、也不是刚创建的对象"。收窄后这一条的第一原因降到 47 个。
- **在 `tools/check.py` 里检查报告是否过期。** 报告会随每个改动预制体或脚本的 PR 变化，而它只在规划和审查迁移批次时有用。每次 `check.py` 都多编译一个项目、多跑 12 秒，换来的只是逼人重新生成一份暂时没人看的报告。

## Acceptance criteria

- `dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test` 通过；CI 在 `format-selftests` 选中时运行它。
- `docs/reports/find-classification.md` 与本 PR 的代码和资源一致（用上面的命令重新生成时没有差异）。
- 第一批迁移 PR 只迁移报告里的 Auto 调用点，PR 描述贴出这一批的分类行，NameGuards 测试通过。

## Risks

- 代码侧有几处证明不了的地方，现在按已知残余风险处理，没有判成 Manual：
  - 其他类型用运行时才知道的名字改名（例如 `LevelLoader` 用关卡数据里的名字给对象改名）。
  - 其他类型销毁或移走目标。
  - `GameObject.Find` 的目标在运行时被 `SetActive(false)`，旧代码因此得到 `null`。
  这些都要靠迁移 PR 的审查、NameGuards 测试和 Play 模式冒烟测试来兜底。3 个 `GameObject.Find` Auto（`MainMenu.IsUserInMainMenu` 的 `StartButton`、`WorkshopTutorial` 的 `AddScrap` 和 `CrankLever`）迁移前要人工确认目标不会被停用。
- 两个规则会误伤，把可以迁移的调用点判成 Manual：全局运行时取名规则，以及"非自己的接收者一律 Manual"（字段、局部变量指向自己子树的情况都算在内）。这个方向的错误是安全的，代价只是少迁一些。
- 报告是快照。PR 改了预制体或脚本，分类就可能变；迁移批次必须用当时重新生成的报告。
