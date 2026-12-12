# Agent Note: partial 拆文件与成员搬家的 IL 证明和工具

Status: implemented

## Problem

H3g 拆类计划（PR #391 里的 H3g 拆类笔记，评审中）要先把 `Contraption`、`LevelManager`、`BasePart` 这类大类按 `partial` 拆成多个文件，再按需把成员搬到别的类型（G2 把 `WPFMonoBehaviour` 的静态访问器搬进 `SceneObjects`，X 切片把私有状态搬进新类）。现有的 `compare_il.py` 证明不了这两种改动：

- 编译器按读到声明的顺序发出类型的成员，Unity 按路径排序编译源文件，拆出的 `Contraption.Grid.cs` 排在 `Contraption.cs` 前面，方法、属性、事件、嵌套类型的元数据顺序全变；lambda、迭代器、闭包类和 `<>c` 的 lambda 缓存字段（`<>9__12_0`）按方法在类型里的位置编号，也全变。逐行比较到处是差异。
- 新文件不在快照的响应文件里，`compare_il.py` 认为快照过期，直接退出。
- Unity 的 MonoScript 表多了"新文件 → 已有类型"一行，`TotalFiles`、`TotalTypes` 两个常量跟着变。
- 按文件记账的棘轮（`style-debt/`、`known-part-type-uses.txt`）只许每个文件减少，被搬走的成员把债务带到新文件，新文件"从 0 增长"就失败。
- 拆文件要手工剪贴上千行；人手搬字段、自动属性或嵌套类型会悄悄改变字段顺序或 MonoScript 表。

## Decision

- **`SourceProof il --partial-split`（`IlLayout`）**：每个类型的方法、属性、事件按签名和全部内容当集合比较，嵌套类型按名字排序；字段逐项按顺序比较（字段顺序就是类型布局和 Unity 序列化的顺序），只有编译器生成类型的字段当集合；顶层类型按定义顺序比较，新文件排在别的类型文件前面、把被拆类型挪到前面时失败；生成名按 `--generated-names` 配对，并新增 `<>c` 的 lambda 缓存字段跟随它缓存的 lambda；程序集引用排序、工厂注册排序比较、调用方文件和行号只计数，与命名空间证明相同（调用方信息的范围见下文"审查补上的四条"）；两边的 MonoScript 表解码后比较：基线的每个文件在新版本里列出完全相同的类型，新文件只能列基线已有的类型；类型的标志不变，唯一的例外是生成器给声明在多个文件里的类型设的 `01000000`（端到端运行时发现：拆分后主文件那一项也从 `00000000` 变成 `01000000`；今天 Editor 构建的 Assembly-CSharp 里 864 项全是 `00000000`，唯一的 partial 类型 `AnimationPlayback` 两个文件都是 `01000000`；播放器构建没有这张表），所以被拆类型的每一项都必须带这一位，其余位不变；`TotalFiles`、`TotalTypes` 与解码出的表核对后从转储里拿掉。方法体逐条指令必须相同。
- **`SourceProof il --member-moves 计划`（`IlMoves`）**：计划是 JSON，写明主人类型、辅助类型及其文件、主人持有它的字段、搬走的字段、方法（签名、是否留转发、追加的主人状态）、嵌套类型，以及需要审查的按名字查找（`lookups`）和留在主人上、允许改非公开访问级别供现场读的字段（`ownerFields`）。追加字段的读取只在"从方法入口到这次读取的任何路径上都没有可能运行别的代码或存储的指令"时才当参数读，否则追加 `this`、在原位置现场读。原来的映射式证明（文档注释 ID 的 `old`/`new` 对）已由 #554 的 `ci/compare-il-member-moves` 换成计划式；计划格式、证明规则和拒绝清单见 `tools/format/README.md` 的 "Moving members into helpers (H5)"，设计和落地时定下的细节见 [Contraption 拆成三个自有对象](../../proposed/architecture/2026-12-11-contraption-composition.md)。证明在内存里把基线改写成 head 应该有的样子，再按 `--partial-split` 的规则比较。
- **`compare_il.py --partial-split | --member-moves`**：新版本新增的 C# 文件编进 Unity 会把它编进的程序集：上方最近的 `.asmdef` 决定，没有 `.asmdef` 时按 Unity 的目录规则（`Assembly-CSharp`，`Editor` 目录下加 `-Editor`，`Assets/Plugins` 等目录下加 `-firstpass`），按路径排进源文件列表；删除 C# 文件的新版本直接拒绝。这套推断与 #403 的 `--added PATH=ASSEMBLY` 共用一份实现：`--added` 只是断言，与推断不一致就报错（合并 main 时统一，取代本分支原先"同目录文件所在程序集"的推断和 `--added` 的无条件信任）。
- **`tools/format/SplitPartial`**：按成员名（或名字加参数类型）把声明逐字节移进同目录的新 `partial` 文件，带注释和特性；新文件沿用原文件的 using、命名空间和类型嵌套及其缩进、编码标记和换行，带新随机 GUID 的 `.meta`；缺 `partial` 的类型补上。只移方法、有方法体的属性、有访问器的事件、索引器和运算符。拒绝字段、字段式事件、自动属性（后备字段是字段）、嵌套类型（MonoScript 表按文件列出嵌套类型）、构造函数和终结器、`#if` 里的成员、前面有预处理指令的成员（指令和被 `#if` 排除的代码会被一起带走）、自身文本里 `#if`/`#region` 不配对的成员、有 `#define` 的文件、声明在 `#if` 里的类型、其他目录的目标、不叫 `<外层类型>.<部分>.cs` 的目标、已存在的目标。类型自身的声明从不移动，所以 MonoBehaviour 始终声明在以它命名的文件里。
- **按文件记账的棘轮**（`tools/namecheck/PartialGroups.cs`）：声明同一个 `partial` 类型的各部分的文件组成一组（共享任何一个 partial 类型就并成一组），组内文件之间可以转移额度，只要组内总数（按类别）不超过基准。风格基线的 writer 和对基准的检查、`known-part-type-uses.txt` 对基准的检查都按组判断；组外的增长照旧失败。

## 审查补上的四条（GPT 审 #406）

- 布局证明拒绝改动或删除已有脚本的 `.meta`：GUID 是 prefab 和场景绑定组件的依据，`executionOrder` 决定执行顺序（`LevelManager.cs.meta` 是 -190），IL 里都看不到（`compare_il.py` 的 `layout_refusals`，`tools/format/test_compare_il.py`）。新加的脚本 `.meta` 必须是 `executionOrder: 0`：拆分文件的 MonoScript 表里也列出这个类型，Unity 会不会读它的执行顺序没有核实，所以直接拒绝。
- Unity 把只在一个文件里的 MonoBehaviour/ScriptableObject 绑到那个文件，不管它叫什么；声明在多个文件里时只绑到与类同名的文件。所以 SplitPartial 只从 `<外层类型>.cs` 拆，或者旁边有声明该类型的 `<外层类型>.cs` 时才拆；证明里，新版本声明在多个文件中的 Unity 对象类型必须有一个文件叫 `<类型名>.cs`（读不出基类链的类型按 Unity 对象处理，规则更严），而且绑定的文件必须和基线相同：基线只有 `Widget.Legacy.cs` 时新加一个 `Widget.cs`，绑定会换到新 GUID（复审发现的绕过）。
- 旧的映射式 `--member-moves` 拒绝从带静态构造函数（显式的，或有静态字段初始化器）的类型搬出、或搬进这样的类型的静态成员：使用这个成员原来会触发旧类型的初始化器，搬家后触发新类型的或者什么都不触发（审查者复现：基线打印 1，新版本打印 0）。这条随映射一起由 #554 的计划式证明取代；计划拒绝静态字段，也不搬访问器，G2 的静态访问器搬家要在用到时另加规则（见 [H3g 拆类](../../proposed/architecture/2026-12-08-h3g-class-split.md)）。`WPFMonoBehaviour` 没有静态初始化器，H3g-2 不受这条静态构造函数规则影响，只要 `SceneObjects` 也没有。
- 调用方信息只在调用 Unity 的方法（程序集名以 `Unity` 开头）、并且传给 `[CallerFilePath]` 的是指向 `Assets` 下 C# 文件的绝对路径时才替换为占位符；IL 分不出省略的参数和写出来的参数，其他情况（包括写出来的 `Read("before")`）按原样比较。代价：被搬的方法若调用带 `[CallerLineNumber]` 的第一方方法，证明会报差异。命名空间证明保留"任何被调用方"，但同样要求路径形状。

## 叠放切片

H3g 的 P 切片一个叠一个（#434 → #436 → #440），后一个的父提交已经有前一个拆出的部分文件，而快照的 DAG 没有它们。原来只能从快照能编译的最后一个提交（`main` 加 #406）一次证明所有叠放切片。现在布局证明接受基线上 DAG 没有的文件，条件是它是部分文件：`<类型>.<部分>.cs`，旁边有 DAG 编译的 `<类型>.cs`，并且它的顶层类型全是那个文件声明为 partial 的类型（`SourceProof partials` 用 Roslyn 读两边，`#if` 的两个分支都看；GPT 审 #444 时发现只看文件名会把同名的无关类当成部分文件）。它在两边都编进 DAG 里主文件所在的程序集：partial 类型只能在一个程序集里，而按目录重新推断会出错（Unity 6.7 把 `Assets/Plugins/Editor` 编进 Editor firstpass，即使 `Assets/Plugins` 有 `.asmdef`）。同样的道理，新版本新增的文件也先看 DAG 里同目录文件的程序集，没有同目录文件才推断；第一方程序集的集合按被比较的两个修订分类，不按检出（检出缺文件时会漏掉整个程序集）。DAG 没有的其他文件、或基线缺少 DAG 列出的文件，说明快照来自另一个修订，照旧拒绝。DAG 的文件清单现在对照被比较的两个修订检查，不再对照当前检出，所以证明可以在任何分支上运行。端到端：两个叠放的不提交拆分，后一个对前一个证明，36 个程序集全部相同。

**后来（#525）：** 叠放切片的特例被 #525 的通用规则取代：每一边编译它自己的修订里有的 C# 文件，每个文件都放进 Unity 的规则（`tools/ci/unity_assemblies.py`，与 `compile-check.py` 共用）在该修订给它的程序集；修订里没有的 DAG 文件直接去掉。所以"只接受部分文件"的条件、`SourceProof partials` 和按修订分类第一方程序集的做法都删了：部分文件和主文件在同一目录，规则本来就把它们放进同一个程序集，内容是不是 partial 不影响它编进哪里；vendored 程序集现在也比较。布局证明仍然拒绝新版本删 C# 文件、改或删脚本 `.meta`；新脚本 `.meta` 没有 `executionOrder` 一行时按 0 算（Unity 就这样读），非 0 照旧拒绝。

合并 main 时曾加过"同目录的文件看 DAG"的规则，专门绕开 Unity 6.7 把 `Assets/Plugins/Editor` 编进 Editor firstpass 的特例（即使 `Assets/Plugins` 有 `.asmdef`），并顺手删掉了"DAG 列出的文件在该修订属于另一个程序集就拒绝"的核对。DeepSeek 审查发现两处问题：快照过期（或 `--unity-project` 的 DAG 与修订的 asmdef 不一致）时，Unity 会编进新 asmdef（define 不同）的文件仍按旧程序集编译，证明报 0 different，端到端复现过；而且这个特例只在同目录已有 DAG 文件时才对，`Assets/Plugins/Editor/New/Tool.cs` 或全新的 `Assets/Plugins/Editor` 仍会按规则算错。现在特例写进 `unity_assemblies.assign`：firstpass 文件夹（`Plugins`、`Standard Assets` 等）下 `Editor` 文件夹里的文件，最近的 `.asmdef`/`.asmref` 在 firstpass 文件夹本身或更上层时，归 `Assembly-CSharp-Editor-firstpass`；firstpass 文件夹以下（包括 `Editor` 文件夹里面）的 asmdef 仍然优先。规则成了唯一的来源，同目录规则删掉，核对恢复（`--split` 的严格模式也核对；`--synthesize-split` 的头部把各部分当 FROM 看，因为干跑按计划从 FROM 的清单分出各部分）。在 `main`（`d9e5144f`）的快照上，规则给 Editor DAG 列出的 923 个文件定的程序集与 DAG 全部一致，没有未列出的文件。`.asmref` 没有 `reference`、为空、或 `GUID:` 找不到对应 asmdef 时报错，不再悄悄落到预定义程序集。

**再后来（复审）：** 规则只在没有自定义 asmdef 与 Unity 的预定义程序集交错时才是简单的。`Assets` 下直接的 `.asmdef` 会关掉全部预定义程序集；firstpass 文件夹（`Plugins`、`Standard Assets` 等）里或以下的 `.asmdef`/`.asmref` 会让自定义程序集与 Standard Assets 的 firstpass 引用交错，而 `Editor` 目录的转换只作用于预定义条目；把这些都建模就等于重写 Unity 的 `AssemblyGraphBuilder`。所以 `assign` 遇到这些布局直接抛 `ValueError`，指出是哪个 asmdef 并说明没有建模；没有 asmdef 时 `Assets/Plugins/Editor` 仍按 Unity 6.7 的特例归 Editor firstpass。同一轮复审还收紧了四处：player define 集合从 `--base` 和 `--head` 的 `tools/namecheck/expected/player-defines.txt` 读（取并集），不再读检出；`#if` 的覆盖按程序集判定，一个程序集的回放配置不再掩盖另一个程序集未编译的分支（例如 asmdef 的 `defineConstraints: ["!RS_PLAYER_REPLAY"]` 把它挡在回放播放器外）；`-define:` 的 `;` 分隔值会拆开，遇到未展开的 `@` 响应文件直接报错；`.asmref` 引用不存在的程序集名也报错，GUID 找不到时说明包内 asmdef 没有建模。

## 已知上限

- 匿名类型 `<>f__AnonymousType0` 按首次使用的位置编号，拆文件可能让它们改号；证明会报差异（不放宽），遇到时手工处理。
- 新文件排在其他类型的文件之前会改变顶层类型的定义顺序，证明直接失败。命名为 `<外层类型>.<部分>.cs` 时，排在它和主文件之间的只有同一类型的其他部分。
- `global-type`、`type-name` 这类按声明计数的规则，每多一个 `partial` 声明就多一次命中，组内总数会增长。先修掉这类债务再拆。
- MonoScript 表的数组长度和计数常量若一边小于 128、一边不小于（`ldc.i4.s` 与 `ldc.i4`），编码长度不同；`Get` 里这些常量统一改成 `ldc.i4` 后重算偏移，方法体大小按转储的代码计算，所以不会因此误报。

## Alternatives considered

- **拆文件后不做 IL 证明，只靠编译和严格回放** — 回放只覆盖回放跑到的路径；字段顺序变化影响序列化和 `Instantiate` 复制，回放看不出来。IL 证明对整个程序集成立，成本只是几分钟构建。
- **所有类型的字段也当集合比较** — 更宽松，能容忍误搬字段；但字段顺序正是这次要守住的东西（GPT 审查也用 csc 验证了自动属性的后备字段会随声明移动）。只对编译器生成类型放宽，因为 `<>c` 的缓存字段顺序取决于 lambda 的编译顺序，不可观察。
- **顶层类型像命名空间证明那样按名字排序比较** — 能容忍新文件排到别的类型前面；但 `Assembly.GetTypes()` 的顺序和 `[RuntimeInitializeOnLoadMethod]` 的执行顺序可能依赖它，命名空间证明为此专门做过审计。拆文件只需要把新文件命名成 `<类型>.<部分>.cs` 就不会碰到，没必要放宽。
- **成员搬家用 `--member-renames` 加"新类型整体忽略"** — 实现简单；但新类型里多出的成员、搬错的方法体都看不见。现造类型并逐个搬成员，计划外的任何差异仍会报出来。
- **棘轮按"整个仓库总数不增"放宽** — 最省事；但债务能在任意文件之间转移，逐文件棘轮就失去意义。只在同一 partial 类型的文件之间转移，正好覆盖拆文件。
- **SplitPartial 允许移动嵌套类型并在证明里放宽 MonoScript 表** — 嵌套枚举（`BasePart.PartType` 等）留在主文件读起来稍差；但 Unity 按文件记录嵌套类型，移动它就改变了编辑器和 bundle 看到的脚本表，这正是 H3g 想避免的风险，所以工具拒绝、证明报错。

## Consequences

- 收益：P 切片的作者用一条命令拆文件、一条命令证明，审查者只需看成员清单是否合理；证明覆盖 Editor 和两个 IL2CPP 配置的全部程序集。X 切片有了逐成员的方法体证明，计划外的改动会被报出；G2 的静态访问器搬家不在计划的形态里，要另加规则。
- 代价：`IlProof` 多了一套"集合比较"的转储路径；`compare_il.py` 多了新文件归属程序集的推断。`--generated-names` 现在也给 `<>9__` 缓存字段配对，删除方法的证明随之更严谨（原来这类字段改号会被报为差异）。
- 与 [生成类型名](2026-12-01-generated-type-names.md)、[风格基线按文件](2026-12-07-style-debt-per-file.md)、[格式化 pass 的证明](2026-12-01-formatter-passes.md) 部分重叠：前两篇已就地补充本篇引入的事实。没有被本篇完全吸收或过时的笔记。

## Verification

- `SourceProof self-test`：partial split 接受同一源码、把方法/事件/迭代器/lambda 移到排在主文件前面的部分文件、同一文件内成员换序；拒绝两个字段换序、字段移到部分文件、自动属性移到部分文件、方法体变化、部分文件声明新类型、类型离开以它命名的文件、被拆类型缺少多文件标志、只在一个文件里的类型带多文件标志、嵌套类型移到部分文件、部分文件把类型挪到另一个类型前面。member moves 的自测换成计划式：接受字段（可经辅助对象的属性访问）、方法（含转发和追加的主人状态）、静态方法、闭包、lambda、迭代器、嵌套类型，以及别的类型和别的程序集的使用；拒绝方法体或转发的任何变化、计划外的成员搬动、虚方法、写追加状态、静态字段、初始化器多做一点、未知的计划键等，完整清单见 `tools/format/README.md` 的 "Moving members into helpers (H5)"。
- `SplitPartial --self-test`：输出逐字节符合预期（usings、命名空间、partial、成员原文、CRLF、编码标记、`.meta` 与新 GUID），结果可编译；每一种拒绝各一例。
- NameCheck 自测：风格基线 writer 把债务搬到部分文件并通过检查，组内增长、搬到别的类型的文件都失败；`known-part-type-uses.txt` 同样三例。
- 端到端：在 `main` 上对一个 MonoBehaviour 做了不提交的拆分，`compare_il.py --partial-split --player-dag 200000P` 在全部程序集和三个配置下相同，结果写在 PR 描述里。
