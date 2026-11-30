# Agent Note: H3 成员改名的名字守卫与插入特性

Status: implemented

## Problem

H3 要把私有和内部成员改成可读的名字，主要交给 DeepSeek 按子系统分批做。H4 的 WPF 缓存迁移（#97）已经带来了 `tools/format/RenameMembers` 和按映射比较 IL 的证明，但那个工具"不知道数据"：`AGENTS.md` 里"名字即数据"的七类名字（关卡数据字段、`MethodCaller`/`PullButton` 目标、Unity 序列化字段、动画曲线与事件、存档键、序列化器写出的成员、按字符串反射的成员）改了照样编译通过，游戏却静默出错。#97 由 Claude 逐项人工核对；分批交给 DeepSeek 时，这个判断必须在工具里，而且要能在不改名字的前提下保住旧数据（`[FormerlySerializedAs]`、`[LevelDataName]`）。

## Decision

- 在 #97 的工具上加，不另写一个：映射格式沿用 `assembly`、`member`（文档注释 ID）、`new`，新增可选的 `formerlySerializedAs`、`levelDataName`；我先写的另一版（按文件定位）里更好的部分合并进来，其余丢掉，见下面的取舍。
- 数据里的名字从 namecheck 本身取，不复制它的规则：`RenameMembers` 链接 `tools/namecheck` 的源文件，运行前先跑一遍 `CheckAll`（必须通过），期间 `CodeModel` 记下每个检查按什么类型查了哪个成员名（`Lookups`，按检查分为 level data、prefab/scene/asset YAML、string names and save keys、SetMethod calls、animation clips）。旧名在该类型、基类或派生类型上被查到：关卡数据要求 `levelDataName`，YAML 对字段要求 `formerlySerializedAs`，动画曲线和事件、方法目标（`MethodCaller`/`PullButton`/动画事件接收者）以及其余检查一律拒绝；新名在这些类型上被查到也拒绝（数据会从此找到这个成员）。改完后把新文本交给 namecheck 再跑一遍（`Sources.Overlay`，不写盘），多出任何问题就整份不写。
- namecheck 看不到、而语义模型能看到的，由 `NameGuards` 直接拒绝：没有 `--allow-public` 时的 public/protected 成员；枚举成员；编译器声明的、`extern`、partial 或非普通方法；Unity 按名字调用的消息方法（`Awake`、`Update`、`OnTriggerEnter`……，改成这些名字同样拒绝）；Unity 序列化的字段没要 `formerlySerializedAs`（或给不序列化的字段要了、或一条声明里有多个字段）；`[field: SerializeField]` 的属性；序列化器（`JsonUtility`、`XmlSerializer`、`JsonConvert` 等）调用可达的类型的成员，或带序列化特性的成员；任何程序集里与旧名相同的字符串字面量（反射、`Invoke`、`SendMessage`、测试都这样找私有成员），以及作为按名字查找调用或特性参数的新名字符串。`MemberRenamer` 本身另外拒绝：拼写可被观察（推断的匿名类型成员名或元组元素名、`[CallerArgumentExpression]` 捕获、表达式树）、成员把自己的名字传给 `[CallerMemberName]`、通过任何程序集里的派生类型实现接口成员（`B` 用 `new` 隐藏 `A.Run`、`D : B, I` 时，改 `B.Run` 会让 `I.Run` 在 `D` 上落到 `A.Run`）、新名与类型名或类型参数相同、新名出现在未启用的 `#if` 分支里。
- 插入特性：要求时在声明首行上方单独插一行 `[FormerlySerializedAs("旧名")]` 或 `[LevelDataName("旧名")]`，缩进和行尾随该行；文件缺 `using UnityEngine.Serialization;` 时按序数顺序插进顶层 using。插入后检查特性确实绑定到这两个类型；绑定比较和"新警告"比较都跳过插入的行。顺带修正 #97 的一处位置换算：去掉 `new` 时用的是改名前的位置，插入或前面的改名改变长度后会找错声明，现在按变更换算到改名后的位置。
- 证明：`SourceProof tokens --allow-member-renames` 允许标识符（包括文档注释 `cref` 里的）从映射的旧名变成新名，并从改动一侧去掉恰好是所要求特性的整行和基线缺少的那行 using，其余逐 token、逐行比较。`il --member-renames` 换成在 Cecil 里改基线模块：按文档注释 ID 找成员（自己按编译器规则生成 ID，Cecil 自带的 `DocCommentId` 把嵌套在泛型类型里的类型的泛型实参放错位置），所以能只改一个重载；改定义、本程序集内的所有引用（含泛型实例上的成员引用）、属性和事件的访问器与后备字段，以及以方法名开头的编译器生成名（lambda、局部函数、迭代器/async 状态机，`<Old>b__3_0`、`<Old>d__3`），生成名只在改动一侧有新名且没有旧名时才改，这样不必猜编译器的方法序号也能区分重载；其他程序集按 ID 改引用。改动一侧照原样输出，只略去所要求的特性，且它们必须存在。`compare_il.py` 现在按引用顺序编译各程序集，依赖本仓库其他程序集的，引用的是同一修订、同一配置刚编译出的那份，而不是快照里的旧引用程序集：否则一个程序集里的改名让另一个程序集的调用改绑（例如扩展方法 `b.Read()` 变成改名后的实例方法）时，两侧都对着快照编译，差异就看不见。播放器构建里没有的成员（只在 Editor 编译的）在两侧都不存在时跳过。
- 试点：Audio 子系统 13 个私有成员（`AudioManager` 9 个、`MusicManager` 3 个、`CommonAudio` 的一个重载），其中 `MusicManager.commonAudio` 是序列化字段，改为 `m_commonAudio` 并插入 `[FormerlySerializedAs("commonAudio")]`。映射、工具输出、blame 三个提交，同 H2。

## Alternatives considered

- **在 RenameMembers 里重写一份"数据里有哪些名字"的读取** — 不依赖 namecheck 的内部结构；但那等于两份关卡格式、YAML、动画的解析器，规则一旦不同步，工具会放过 namecheck 才能发现的改名。记录 namecheck 的查找、再让它检查改名后的源码，规则只有一份。
- **只靠改名后再跑一遍 namecheck** — 最省事；但 namecheck 只验证"数据里的名字还能找到"，看不到新名开始匹配数据（例如改成 `known-unresolved.txt` 里一直被丢弃的名字，或改成另一个组件上 `PullButton` 调用的方法名），报错信息也不告诉 DeepSeek 该要哪个特性。先按查找记录拒绝，再用改名后的检查兜底。
- **按文件和语法成员键写映射**（我先写的版本）— 与 H2 一致；但 IL 那边要把语法键对到元数据成员很麻烦，#97 已经用文档注释 ID，编译器和 Cecil 都能算出来，所以统一用 ID。
- **#97 的 IL 证明：在输出文本时按"类型+名字"改名** — 简单，跨程序集引用也自然覆盖；但同名重载会一起改，lambda、迭代器等生成名和自动属性的后备字段不改，含这些的方法一改名证明就失败，也无法接受插入的特性。改成在 Cecil 里按 ID 改名后再输出，保留它的跨程序集覆盖。
- **拒绝所有序列化字段，不插入特性** — 工具更简单；但 H3 计划明确要求用 `[FormerlySerializedAs]` 保住旧键，否则大量 `[SerializeField]` 私有字段永远不能改名。
- **任何程序集里的旧名字符串都放行，只看反射调用的参数** — 误拒更少；但测试和 TestSupport 常把字段名放在变量里再传给 `GetField`，只看调用参数会漏掉，宁可误拒让该条目留给人工。

## Consequences

- **收益**：DeepSeek 可以按 `tools/format/README.md` 的"Renaming members"流程分批改私有成员，名字即数据的判断在工具里，拒绝信息说明该要哪个特性或为何不能改；IL 证明能处理重载、迭代器和 lambda，并精确接受所要求的特性。
- **代价与已知上限**：`apply` 要跑两遍 namecheck（各约 8 秒）并编译所有程序集两到三次，试点一次约 30 秒。旧名字符串检查会误拒与某个字符串恰好同名的成员。namecheck 只建模 `Assets/Scripts`；原生插件按名字回调 C#（`UnitySendMessage`）目前仓库里没有，工具也不检查。插入的 `[FormerlySerializedAs]` 要等 Unity 重新序列化资源后才可以考虑删除，本流程从不删除它。改名后 Harmony 模组按旧名打的补丁会失效（项目只有一个用户，不为此保留旧名）。`--allow-public` 的改名仍需审阅者对照调用方。

## Verification

- `RenameMembers --self-test`：36 个用例，#97 的 8 个、通过派生类型实现接口 3 个（含跨程序集和 `new` 隐藏的情形）、H3 的 24 个（每条拒绝规则一个反例，接受的用例比对输出全文：私有字段和含 lambda 的方法、带 using 和 `[FormerlySerializedAs]` 的序列化字段、同时带两种特性的关卡字段），以及 namecheck 确实读取交给它的改名后文本。`SourceProof self-test`：99 个用例，含成员改名的 token 用例（cref 改名、插入行的各种不合格写法）、IL 用例（字段/事件/自动属性/含 lambda 和局部函数的方法、一对重载只改一个、映射只写一个重载却改了两个、迭代器、泛型类型的成员、两种特性按要求插入或缺失或多出、跨程序集引用按 ID 改一个重载、#97 的 4 个用例），以及编译器与 Cecil 对 15 种成员 ID 的写法一致。namecheck 自测（本分支基线上 58 个故意破坏、12 个无害改动）全部按预期。
- 试点：`RenameMembers apply` 13 个改名、3 个文件、0 个问题（改名后 namecheck 无新增问题）。`SourceProof tokens --allow-member-renames`：3 个文件，125 个改名标识符、1 行插入的特性、1 行插入的 using，其余无差异；不带该参数时报行数变化。`compare_il.py --player-dag 200000P --member-renames`：24 个程序集全部相同，`Assembly-CSharp` 在三个配置下各改 15 个名字（13 个成员和两个迭代器状态机类型）、接受 1 个要求的特性；不带映射时第一处差异就是改名的字段，映射里去掉 `formerlySerializedAs` 时报出多出的特性。
- 用新的 IL 证明重新比较 #97 的输出提交（`1cd5a5bb` → `04caa0f9`，`h4-wpf-cached-components.json`）：24 个程序集全部相同。
- 编译输入用 `41f5ba89` 的快照：这条分支基于 #97（已重新基于 `main` 的 `64cd131d`），其间没有增删 C# 文件，快照的 DAG 正好编译本分支跟踪的文件；Unity 内的编译和测试由本机 PR 检查执行，`Assets/Prefab/MusicManager.prefab` 存的是 `commonAudio` 键，它经 `[FormerlySerializedAs]` 读入 `m_commonAudio`，需要在 Unity 里确认（namecheck 的 YAML 检查已按该特性通过）。
