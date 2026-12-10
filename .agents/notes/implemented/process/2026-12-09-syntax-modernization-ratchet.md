# Agent Note: 旧语法计数单独一套基线，改写只做 IL 证明不变的

Status: implemented

## Problem

GOAL 和 [H3 统一命名](2026-12-03-h3-uniform-naming.md)要求每个子系统做"可以证明 IL 不变的语法现代化"，但这一步没有计数，也就没有终点：`get { return ...; }`、匿名 `delegate`、`string.Format` 做到哪了、还剩多少，没人说得清，也挡不住新代码再写旧形式。12-09 的待办审计（第 10 条）给的估数是约 1,715、163、166。`style-debt/` 的 per-file 基线又正被约 600 个文件、十几个开着的 PR 改着，往里加新类别会让每个 PR 的基线文件冲突。还有一个前提没验证过：这三种改写哪些真的 IL 不变。

## Decision

- **三个 namecheck 类别**（`tools/namecheck/StyleChecks.cs`，同一遍 Roslyn 扫描）：
  - `block-getter`：`get` 访问器的块体只有一条 `return expr;`，属性和索引器都算。
  - `anonymous-delegate`：匿名方法表达式。
  - `string-format`：绑定到 `string.Format` 且格式参数是字符串字面量、参数逐个写出的调用。从数据或常量读的格式、带 `IFormatProvider` 的重载、整个传进去的 `object[]` 不算，因为插值字符串写不出它们。
  - 12-09 在 `origin/main` 上的实数是 590、213、159（180、55、60 个文件）。审计的 1,715 是别的口径；文本粗扫 `get { return` 是 584，和 590 对得上。
- **单独的基线目录 `tools/namecheck/style-syntax/`**：布局和规则都和 `style-debt/` 一样，包括每个源文件一个 `.txt`、`categories.txt`、只减不增、类别清零后封存、跟随文件改名。`StyleChecks` 抽出 `Ledger`（目录、类别、表头），两个目录走同一套代码。
  - 合并基点没有 `style-syntax/` 时按空基线算，于是写入器从实测行播种这三个类别。只有引入目录的这次提交，和还没合入它的分支，会走这条路。
  - `--write-style-baseline` 两个目录一起写，任何一个有问题就都不写。
- **改写工具 `tools/format/ModernizeSyntax/`**：用快照里 Unity 的编译输入建语义模型，按文本编辑改写，站点以外的字节不动。写盘前要过三项检查：
  - 改后的程序集编译无错；
  - 每个 lambda 转换到的委托类型与原匿名方法相同；
  - 接收改写结果的调用绑定到同一重载（匿名方法转不成表达式树，lambda 能，所以重载可能变；自测里有这个例子）。
- **只做 compare_il 证明 IL 不变的改写**。12-09 对全部第一方文件按形式各做一次改写，用 `compare_il.py` 比较 36 个程序集，结果如下：
  - **getter**：582 处改写，0 个程序集不同。`get => x;` 和整个属性写成 `int X => x;`（只有 getter、没有特性和修饰符时）都一样。剩下 2 处有注释，工具留着。
  - **`string.Format` → 插值**：122 处，0 个不同。C# 9 把插值字符串降级成同一个 `string.Format` 调用，格式文本也相同。留下的有两类：
    - 参数全是字符串、又没有对齐和格式说明的 28 处：插值会编成 `string.Concat`，IL 不同。
    - 插值写不出原样的 12 处：参数带引号或花括号，或占位符带空格（`{0, 4}` 会被规范成 `{0,4}`）。
    - 参数乱序、重复使用会改变求值顺序，工具也留着。
  - **匿名方法 → lambda**：全改时 213 处里有 3 个程序集不同（编辑器、macOS 和 iOS 播放器的 Assembly-CSharp）。
    - 原因：lambda 体内再创建的委托，编译器会缓存在闭包类的 `<>9__N` 字段里，匿名方法体内的不会。差异出在 `LootWheel`、`CheatsUtility`、`PartSelector`、`SandboxLevelButton`、`TextDialog` 等处，共 6 个新字段，都在外层被改写的闭包里，与内层是 lambda 还是匿名方法无关。
    - 先试过"留下嵌套在别的匿名函数里的那个"，仍然不同。改成"留下体内还会创建匿名函数的那个"后：202 处改写，11 处留下，0 个不同。
- 每批的证明是不带任何选项的 `compare_il.py`，必须 0 个不同；工具自己的检查只是第一道关。

## Alternatives considered

- **新类别直接放进 `style-debt/`** — 少一个目录、少一层抽象。但这次要给 180 多个文件加行，而这些文件正被十几个 PR 改着，个个都会冲突，又是一次全仓库机械改动，得等所有 PR 合完才能做。单独的目录今天就能合。
- **namecheck 只数工具能安全改写的站点** — 计数可以真正归零。但"能不能 IL 不变"取决于编译器的降级细节（`Concat`、委托缓存），把它写进计数规则，等于让检查跟着编译器版本漂移。所以计数数"旧形式"本身，留下的站点和原因记在这篇笔记和工具输出里；以后要清零，可以按人工审过的 IL 变化处理，或者让这几类永远留在基线里。
- **用 `dotnet format` 的 IDE0025/IDE0027/IDE0039 等代码修复** — 现成。但它不知道哪些改写会让 IL 变（`Concat`、委托缓存），也不会在写盘前检查重载和委托类型；而且要先按 Unity 的响应文件搭 SDK 项目（`run_format.py` 的做法），对三种窄改写来说不划算。Roslyn 文本编辑只碰站点本身。
- **匿名方法一律改写，IL 差异逐个人工审** — 多出来的只是委托缓存，运行结果看上去一样。但缓存改变了委托实例的身份和分配次数；本项目要求重构可证明行为不变，这 11 处不值得为此破例。

## Consequences

- **收益**：
  - 旧语法有了计数和终点：新代码再写这三种形式，`tools/check.py` 会失败。
  - 批次改写由工具完成，每批都有 IL 证明，可以按子系统或按"没有开着的 PR 碰过的文件"推进。
  - 待办审计里的 1,715 是口径问题，实数 590。
- **代价与已知上限**：
  - 有 28 + 12 处 `string-format`、11 处 `anonymous-delegate`、2 处 `block-getter`，工具永远不会改，会一直留在基线里，除非有人手工改写并接受、审查 IL 变化。
  - 存档键目录（`ProgressKeys` 等，12-10 合入 main 后 22 处）里用 `string.Format` 拼键文本，`SaveKeySources` 的 `save-key-catalogue` 检查只认 `string.Format`、`+` 和字面量，不认插值字符串；改写后它会报错（#488 因此留下了 `LootCrateSlotValues.cs`）。`SaveKeyFamilyTests` 的 27 处故意照着存档键格式写，被测的就是格式串本身。这些都只记进基线，不为它们加豁免：等 `SaveKeySources` 认插值以后再决定改不改。
  - namecheck 按多组预处理符号扫描，工具只看编辑器的符号，两边计数略有出入（getter 590 对 584，`string.Format` 159 对 162）；只在播放器分支里出现的站点，工具看不到。
  - `ModernizeSyntax` 的检查只覆盖 C# 9 和 Unity 当前的 Roslyn。升级编译器后，要重新跑一次全量改写加 `compare_il.py`，再相信这里的结论。
- 关联：
  - [style-debt 按文件拆分](2026-12-07-style-debt-per-file.md)：本篇沿用它的布局，抽成 `Ledger`。
  - [H3 统一命名](2026-12-03-h3-uniform-naming.md)：子系统顺序里的"语法现代化"一步，具体做法以本篇为准。
  - [格式化 pass](2026-12-01-formatter-passes.md)：同样是"一次 pass 一个提交，进 `.git-blame-ignore-revs`"。

## Verification

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 通过。
  - 样例里的三种形式各有命中，也有不该命中的：两条语句的 getter、`=>` 的 getter 和 setter、非字面量格式、`IFormatProvider` 和整个 `object[]` 的 `string.Format`、lambda、插值字符串。
  - 新增 `style syntax` 一组：基点没有 `style-syntax/` 时只播种新目录，不写进 `style-debt/`；对基点增长报 "baseline grew"；`style-debt/` 失败时 `style-syntax/` 不写；缺 `categories.txt` 报 "missing baseline"。
- `dotnet run --project tools/format/ModernizeSyntax/ModernizeSyntax.csproj -c Release -- --self-test` 通过，29 例。覆盖：多行属性、索引器、带修饰符的访问器、注释、跨行表达式、无参数列表的两种委托、`async`、强转要加括号、内层留外层、会换重载的 lambda、混合参数、对齐和格式、转义花括号、逐字字符串、条件表达式加括号、全字符串、乱序、重复、未用参数、无参数、带空格的占位符、带引号的参数、嵌套站点。
- 全量实验（12-09，快照 `0be27db16349`）：getter、匿名方法、`string.Format` 各自一个提交，用 `python3 -I tools/format/compare_il.py --player-dag 200000P --base <前一个> --head <这一个>` 比较。结果依次为：
  - getter：0 个不同；
  - 匿名方法全改：3 个不同；
  - 留下内含匿名函数的外层后：0 个不同；
  - `string.Format`：0 个不同。
- `python3 -I tools/check.py` 通过。新目录由写入器生成：`anonymous-delegate` 213、`block-getter` 590、`string-format` 159。
