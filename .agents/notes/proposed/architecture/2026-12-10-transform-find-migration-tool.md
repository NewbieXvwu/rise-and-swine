# Agent Note: transform.Find 迁移的落地工具：源码改写、Editor 写资源、NameGuards 守护，三者靠 [FormerFindPath] 对接

Status: proposed

## Problem

[分类器](2026-12-10-transform-find-classifier.md) 给出了 Auto 清单，H5 第 3a 步（[计划](../../../../docs/plans/phase-h5.md)）还需要真正把调用点换成序列化引用。一次迁移分三步，分别在三个地方完成：

1. 源码：给脚本加 `[SerializeField] private` 字段，把 `transform.Find(path)` 换成这个字段。这一步不需要 Unity，子代理就能做。
2. 资源：在每个用到该脚本的预制体里，把字段写成旧路径找到的那个物体。这一步只能在 Unity 里做，由编排者在集成 Editor 上持锁运行。
3. 守护：一个 NameGuards EditMode 测试，每次 Unity 检查都断言字段已赋值，并且等于旧路径现在找到的物体。

失败条件有两种。一是引用指向的物体和旧代码 `Find` 到的不是同一个（同名兄弟、嵌套实例里被改名、变体多了子物体），行为就悄悄变了。二是只做了一半：源码改了，预制体没写，运行时字段为空，直接空引用。三步之间需要一个不靠字符串表的对接方式，同时要让第二步可以重复运行、出错时什么都不写。

## Proposal

### 对接点：`[FormerFindPath(path)]`

`RiseAndSwine.Core.FormerFindPathAttribute`（`Assets/Scripts/Game/Core/`）标在迁移出来的字段上，参数是旧路径。它带 `[Conditional("UNITY_EDITOR")]`，玩家构建里不会生成这个特性。三个工具都只认这个特性：

- 改写工具生成字段时，把它和 `[SerializeField]` 一起写上。
- Editor 工具用 `TypeCache.GetFieldsWithAttribute<FormerFindPathAttribute>()` 找到全部字段，用 `FieldInfo.Name` 取序列化路径。整条链上没有字段名字面量，所以字段改名时这些信息会跟着走（`reflection-sites.txt` 登记了这一处 `FindProperty`）。
- 守护测试调用同一个 Editor 类的检查方法。

旧路径因此留在字段上，迁移的来历可以追溯，不需要再另写注释。

另有一份清单 `Assets/Tests/NameGuards/FindMigrations.txt`，每行 `类型全名<TAB>字段名<TAB>路径`（类型全名与 `Type.FullName` 一致，嵌套类型用 `+`）。它不是第二个数据源，而是把"现在应该有哪些迁移字段"钉死：`rewrite` 加字段时同时加行，守护测试和 `check-migrations` 都要求代码里带特性的字段与清单逐行相等。这样"一个字段都没找到"不会被当成通过：清单为空时才允许没有字段，清单里有一行而代码里没有对应字段就失败。本 PR 撤回了 Online 批，清单目前为空。

### 源码改写：`FindClassifier rewrite`

`tools/analysis/FindClassifier/Rewrite.cs` 和分类器在同一个进程里运行，先完整分类一遍，再按选择器挑选调用点：

- 选择器可以是报告里的坐标（`Online/LeaderboardEntry.cs:19:41`），这时这个点必须是 Auto，否则拒绝。也可以是 `Assets/Scripts/Game/` 下的路径前缀（`Online/`），这时只取其中的 Auto 点。
- 暂不处理的情况一律拒绝，整批不写任何文件：`GameObject.Find`（字段会变成场景引用）、链式 `Find`、结果又被当作 `Find` 接收者的调用、只在 Editor 下编译的代码、有场景用到的脚本（见下文"资源"一节）。"接收者"按分类器的链接判断，不只看紧跟的成员访问：`transform.Find("A").gameObject.transform.Find("B")` 里内层调用的用途记作 GameObject，但它仍是外层 `Find` 的接收者，同样拒绝。
- 每个（类型, 路径）对应一个字段。只有当这一路径在该类型里所有被选中的调用都接 `.gameObject` 时，字段才是 `GameObject`，并把 `.gameObject` 一起替换掉；其他情况一律用 `Transform`，后面的 `GetComponent`、`.gameObject` 等原样保留。这满足计划里"字段持有旧代码查找之后用的类型"。
- 字段名依次尝试三种：`m_` 加最后一节的 camelCase；`m_` 加整条路径；整条路径再加 `Transform`/`Object` 后缀。下列名字都算冲突：本类型、基类、子类的任何成员名（Unity 把整条继承链放在同一组名字下序列化）；这些类型里的 `[FormerlySerializedAs]` 旧名；同一批已经选用的名字；在每个被替换的调用点用 `LookupSymbols` 能查到的任何符号（局部变量、参数）。
- 修改量最小：只替换调用本身的文本；新字段插在类型最后一个字段之后，没有字段时插在右花括号之前；缺 `using` 时才补；保留 BOM 和换行风格。
- 写盘之前，用分类器的 Unity 桩把改写前后的文件各编译一遍。改写后只要多出一条错误诊断，就拒绝写入。
- 写盘时把新字段的行加进清单（排序，保留文件头注释）；清单文件不存在就整批拒绝。
- `self-test` 新增一个改写夹具，逐字比对改写结果和写出的清单，并覆盖五种拒绝：Manual 点、链式调用、经 `.gameObject.transform` 接到另一个 `Find` 的调用、场景用到的脚本、空选择。

### 资源：`FindMigration.Apply`（`Assets/Editor/FindMigration.cs`）

- 用户集合：所有预制体和场景，经 `GetDependencies(path, false)` 建立反向依赖图，从脚本出发反查，和 `NameGuardAssets.Users` 的算法相同。脚本包括声明字段的类型及其所有子类。
- 写入方式：对预制体资产上的组件直接用 `SerializedObject` 修改，和 Inspector 改预制体资产的方式一样，不实例化，也不运行游戏代码。
- 继承来的组件（嵌套实例、变体的基础预制体）不在这里写，而是在它最初所在的预制体里写，实例自动继承。但 Apply 要先证明继承到的值是对的，否则报错，什么都不写：
  - 沿 `GetCorrespondingObjectFromSource` 一级级往源头走，经过的每个预制体都必须在本次读取的集合里。源头在 `Assets/` 之外或在测试夹具目录里时，那里的字段既不会被写，也不会被检查，所以算错误。以前只要数到了组件就不报"没有预制体用到这个脚本"，这个漏洞就是从这里来的。
  - 这个实例不能覆盖该字段（`prefabOverride`），除非覆盖的值恰好就是目标。
  - 从这个组件出发 `Find` 到的目标，往源头退同样的级数，必须正好是源头字段要写的那个对象。变体或嵌套它的预制体如果改名、删除、新增或移动了路径上的物体，`Find` 会落到别的对象上，这一步就会发现。
- 字段契约：`[FormerFindPath]` 只能标在 MonoBehaviour 的 `[SerializeField] private` 实例字段上，类型是 Transform 或 GameObject，不能是 static、const、readonly，路径不能有空段。其他情况一律报错，不会被静默跳过。
- 解析：从组件自身的 transform 出发逐节查找，每一节必须恰好有一个同名子物体；最后再用 Unity 自己的 `Transform.Find(path)` 核对，结果必须是同一个对象。
- 两阶段：先把所有字段核对一遍，有任何问题（找不到、有歧义、字段已经指向别的物体、Unity 不把它序列化成对象引用、有场景用到这个脚本、没有任何预制体用到这个脚本、上面继承检查的任何一条）就全部报错，一个都不写。全部通过后才写入并 `SaveAssets`；没有需要写的字段时连 `SaveAssets` 也不调用。字段已经等于目标的跳过，所以重复运行不会有任何改动。已经指向别处的字段只报错，绝不覆盖。
- 入口：`FindMigration.Apply()` 返回 null 或错误文本，适合在已运行的 Editor 里调用；`ApplyFromCommandLine()` 供 `-batchmode -quit -executeMethod` 使用，有错误时退出码为 1；另有菜单项 `Tools/Rise and Swine/H5/Apply Find Migrations`。每条问题都用 `Debug.LogError` 记下。
- 场景暂不支持。Apply 和 NameGuards 都不能打开场景（原因见 `NameGuardAssets`）。只看依赖关系，分不清"场景里有这个预制体的实例"和"场景只是用字段引用这个预制体、运行时再实例化"：本批的 `MainMenu.unity` 就是用 `m_crossPromotionOverlay` 字段引用 `CrossPromotionOverlay.prefab`，`LeaderboardDialog.prefab` 也是用 `entryPrefab`/`singleEntryPrefab` 引用两个条目预制体，这些都不是用户。所以 Editor 这一侧只把直接依赖脚本的场景（场景物体上挂着这个脚本）判为错误。场景里的预制体实例交给读 YAML 的 FindClassifier：迁移时 `rewrite` 只要发现任何场景用户就拒绝改写；迁移之后有人把预制体实例放进场景，由下文的 `check-migrations` 在每次 `tools/check.py` 时检查。等到哪一批真正需要在场景里写字段时，再另行设计。

### 守护：`FindMigrationTests`

`Assets/Tests/NameGuards/FindMigrationTests.cs` 按 `PressActionTests` 的做法，通过反射调用 `FindMigration.CheckPrefabs(清单各行)`。它先比对清单和带特性的字段（`TypeCache`），两边任何一边多出一行都失败；再检查每个用户预制体里的每个组件（这里包括嵌套实例和变体，因为"每个用户"正是在这些地方可能和源预制体不一样），字段都已赋值，并且等于从该组件出发 `Transform.Find(path)` 得到的唯一目标。它只通过 AssetDatabase 读资产，不打开场景，不运行游戏代码。

### 场景与实例：`FindClassifier check-migrations`

Unity 这一侧看不到场景，`tools/check.py` 因此新增一步，构建并运行 `FindClassifier check-migrations --root .`（`tools/analysis/FindClassifier/Migrations.cs`）：

- 用 Roslyn 找出所有带 `[FormerFindPath]` 的字段，与清单逐行比对，并检查和 Editor 侧相同的字段契约。
- 用分类器已有的层级解析（name checker 的 YAML 读取器，嵌套实例会套用改名、删除、新增物体和组件）检查每个场景和预制体里每个挂着迁移脚本的物体：路径必须唯一地找到一个物体；场景里直接挂脚本的物体算错误；继承来的组件所在的实例，不能在 `m_Modifications` 里覆盖该字段的 `propertyPath`，并且找到的目标必须正是源预制体目标在这个实例里的对应物体，所以实例里改名、删除、新增同名物体都会报错。源预制体本身又嵌套实例的情况，分类器无法解析，什么都证明不了，也算错误。
- 没有任何带特性的字段、清单也为空时，它只解析一遍脚本语法，在本机耗时约 0.2 秒；有迁移字段时要编译并读取全部资产，约 6.5 秒，和 name checker 并行运行。
- `self-test` 在改写夹具上跑这个检查：改写后干净；再逐个加入场景，分别覆盖字段、给目标改名、删掉路径上的物体、新增同名物体、改名后再新增同名物体、场景物体直接挂脚本，每个场景都只能报出它对应的那条问题；另外还测清单漏行、清单多行、字段改成 public、字段类型不对、清单文件缺失。

### 第一批：`Online`（已撤回）

这一批原本是 15 个 Auto 调用点：`CrossPromotionOverlay` 8 个，`LeaderboardEntry` 7 个，共 10 个字段、3 个预制体（`CrossPromotionOverlay.prefab`、`LeaderboardEntry.prefab`、`SingleLeaderboardEntry.prefab`），没有场景用户，也没有放在关卡里的预制体。两个脚本都是纯界面：不涉及物理，不调用 `UnityEngine.Random`，`Find` 的结果只用于显隐、位置和文字。其他候选的情况：`Ui` 只有 8 个点，不够一批（10 到 25 个）；`Menus` 有 45 个，里面还夹着 `LevelComplete` 和 `GameObject.Find`；`Parts`、`Levels` 碰物理，计划规定要跑严格回放。

分类器按审查意见改为检查全部代码的运行时层级改动之后（见[分类器笔记](2026-12-10-transform-find-classifier.md)），这 15 个点都只因为"界定不了的改动"变成了 Manual，`rewrite` 也随之拒绝它们，所以本 PR 撤回了这两个脚本的改写，只保留工具。等报告里那些改动被界定下来、`Online` 重新出现 Auto 点之后，再用 `rewrite Online/` 重做这一批，上面的选批理由仍然适用。

### 顺序

1. 本 PR（草稿）：只有工具和测试。清单为空，代码里也没有迁移字段，`FindMigrationTests` 和 `check-migrations` 都应通过。
2. 之后每一批：重新生成报告，执行 `rewrite <选择器>`（同时写清单），编排者在集成 Editor 上持锁运行 `FindMigration.Apply` 并提交预制体改动，跑 Unity 检查（`FindMigrationTests` 变绿），做 Play 模式冒烟测试并截图。

### 生命周期

迁移期间，守护测试会把这些子物体的名字和路径锁住，这和 H 阶段"名字不能动"的现状一致。H5 第 3a 步全部结束后，删除 `[FormerFindPath]` 和守护测试，子物体从此可以随意改名，这正是 H5 的目的。

## Alternatives considered

- **场景实例检查放进 name checker。** 最强的理由：`tools/check.py` 本来就跑它，又多是 Roslyn 加 YAML 的检查。没选的原因：要证明实例没有改动路径，需要把嵌套实例展开成层级再套用覆盖，这套解析只有 FindClassifier 有；name checker 的自测要十几分钟，放进去每次改都要跑一遍。FindClassifier 本来就编译 name checker 的 YAML 读取器，所以两边读资产的方式相同。
- **守护测试改为打开场景检查。** 最强的理由：由 Unity 自己解析实例，结果最可信。没选的原因：`NameGuardAssets` 记录过，Edit 模式下打开场景会让 `[ExecuteInEditMode]` 脚本运行并留下状态。
- **清单只记每个类型的字段数。** 最强的理由：更短，`rewrite` 也更好维护。没选的原因：数目相同但字段换了（改名、换了路径）就看不出来；逐行记下来也只多几行。
- **只在字段上写一行注释记旧路径，Editor 工具另读一份清单（JSON 或 C# 列表）。** 最强的理由：游戏代码里不会多出一个只给 Editor 用的特性，清单也可以随批次删除。没选的原因：清单里的字段名只能是字符串，因为字段是 private，`nameof` 在类外够不到，这又形成一条"名字即数据"的链，CLAUDE.md 第 6 条要求避免；清单和代码还可能各改各的。特性加 `Conditional` 后对玩家没有任何代价，并且随字段移动。
- **Apply 用 `PrefabUtility.LoadPrefabContents` 加 `SaveAsPrefabAsset`。** 最强的理由：这是 Unity 编辑预制体的标准做法，结构性改动也能做。没选的原因：它会把预制体加载进一个预览场景，`[ExecuteInEditMode]` 脚本可能运行并留下状态，`NameGuardAssets` 已记录过这类脚本让之后的严格回放结果改变。这里只是改一个属性，直接改资产就够了，而且什么游戏代码都不会运行。
- **整个迁移都做成 Unity 里的一个工具（源码也由 Editor 改写）。** 最强的理由：只有一个入口，Unity 自己解析层级。没选的原因：子代理不能开 Unity；用 Roslyn 改写可以离线自测、逐字比对，并且能用编译诊断确认改写后绑定不变。Unity 只负责它必须负责的那一步。
- **复用已有的私有字段**（例如 `SliderToggle` 的 `m_slider = transform.Find("Slider")`），直接把它变成序列化字段，删掉赋值。最强的理由：代码更干净，不会出现 `m_slider = m_sliderTransform` 这种中转。没选的原因：要证明这个字段没有其他写入点、`Awake` 之前没有人读它，规则会变复杂。这一版先做机械、可证明的替换，以后可以单独开一批做清理。
- **第一批选 `Ui` 或 `Menus` 的一部分。** 见上文"第一批"：`Ui` 不够 10 个点；`Menus` 要么超过 25 个，要么就得从一个子系统里人为挑一部分，分批边界也就讲不清了。

## Acceptance criteria

- `dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test` 通过，并且包含改写用例。
- `python3 -I tools/ci/compile-check.py` 输出 `no errors`；`python3 -I tools/check.py` 输出 `All checks passed.`。
- `rewrite` 拒绝任何不是 Auto 的点（自测里的拒绝用例，以及对当前仓库 `rewrite --dry-run Online/` 被拒绝）。
- `self-test` 覆盖 `check-migrations` 的各个场景用例；把覆盖检查、目标对应检查、`.gameObject.transform` 接收者检查各自去掉时，自测都会失败（本 PR 已手工验证）。
- 当前仓库 `check-migrations` 通过（清单为空，没有字段）；在清单里多加一行，它就报错。
- 第一批真正迁移时：在集成 Editor 上运行 `FindMigration.Apply` 后，只有这一批的预制体发生变化，每个只多出这几个字段；再运行一次没有任何改动；`FindMigrationTests` 通过；Play 模式冒烟测试通过，并附截图。
- `docs/reports/find-classification.md` 与本 PR 的代码和资源一致。

## Risks

- 重做 `Online` 批时：排行榜依赖的 PlayFab 已经删除，`LeaderboardEntry` 在冒烟测试里可能根本走不到，证明要靠守护测试（它逐个组件比对 `Transform.Find` 的结果）；`LeaderboardEntry.Awake` 里原有的 `if (transform != null)` 迁移后恒为真，Auto 保证目标在每个用户里都存在，所以行为不变。
- 分类器没有证明的几处（类型只在运行时才知道的 `AddComponent`、`Assets/Scripts` 以外的代码）原样带到这里，要靠审查和冒烟测试兜底。
- 守护测试看不到场景，场景这部分由 `check-migrations` 读 YAML 来管。它和 Unity 实际的解析之间可能有偏差（例如 YAML 里跨行的名字读不出来，这时它会报"子物体不全"而不是放过）；偏差只会让它更严，不会更松。源预制体本身又嵌套实例时它一律报错，以后真遇到这种情况，要么扩展解析，要么换批次。
- Apply 的继承检查依赖 `GetCorrespondingObjectFromSource` 一级一级地对应。如果 Unity 在某种结构下的对应关系和这里的假设不同，守护测试在写入后会再按每个组件比对一遍，问题会在合入前暴露。
- 直接改预制体资产这种写法，如果 Unity 没有把改动落盘，守护测试会失败，问题会在合入前暴露，不会悄悄漏过去。
