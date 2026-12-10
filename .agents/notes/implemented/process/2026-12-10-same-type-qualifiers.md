# Agent Note: 同类型限定符的删除工具：逐配置重新编译比对绑定，不用 IDE0002

Status: implemented

## Problem

反编译代码在类型内部用类型名访问自己的成员和嵌套类型：`BasePart` 里写 `BasePart.Direction`、`BasePart.RotationTo(...)`，`EventManager` 里写 `EventManager.EventTypeManager<T>.handler`。[H5 计划](../../../../docs/plans/phase-h5.md)第 1a 步要把这类多余限定符去掉，文本粗数约 3,100 处、161 个文件。这是仓库级机械改写，必须证明 IL 不变；同时有些限定符删不得：局部变量、参数、嵌套作用域或基类的成员、嵌套类型、类型参数都可能截获缩短后的名字，`#if` 分支在不同配置下看到的代码也不同。

## Decision

- **工具 `tools/format/SameTypeQualifiers/`**，沿用 [格式化轮次](2026-12-01-formatter-passes.md) 的输入与证明方式：语义模型来自编译输入快照，配置和 `NamespacePass` 共用 `Workspace.cs`（Editor、macOS 与 iOS IL2CPP 播放器），再加上 `tools/namecheck/expected/player-defines.txt` 里每组额外 define 的 macOS 播放器（`RS_PLAYER_REPLAY`，`DEVELOPMENT_BUILD`+`RS_CAPTURE`）。
- **站点**：成员访问 `T.M` 或限定名 `T.N`，限定符是名字或名字链（不含 `this`、`base`、预定义类型），并且绑定到包含站点的类型或某个外层类型（`SymbolEqualityComparer.Default`，所以 `G<T>` 里的 `G<int>.X` 不算）。
- **判定靠改完重新编译，不靠预判**：每轮把候选全部删掉，在每个编译该站点的配置里重新编译，逐站点检查三件事：
  - 改后的程序集编译无错（错误落在站点所在行就留下该站点，其他位置的错误拒绝整轮）；
  - 文件解析成同一棵树（只比较节点种类、子节点数和 token 文本，不比较 trivia）；
  - 缩短后的名字和它外面一层表达式绑定到原来的符号。
  不过的站点留下并写明原因，再跑一轮，最多五轮。
- **直接留下的**：特性里、`nameof` 里、限定符跨行或中间有注释/指令的站点；第三方目录 `Assets/Scripts/Assembly-CSharp/` 直接拒绝。哪个配置都不编译的代码不碰。
- **嵌套限定符**：`B` 内部的 `A.B.X` 删整段 `A.B.`，里面的 `A.` 随之消失；长的那段留下时，短的下一轮单独再试。
- **证明**：`compare_il.py` 新增 `--player-define-sets`，按同一份 define 组额外编译 macOS 播放器；`--proof-rsps` 为每个配置写出 rsp，token 证明逐配置跑。只在播放器里启用的站点，对 Editor 来说是未启用区域，会被报为逐字节差异，所以 token 证明的标准是：每个配置只报未启用区域，且每个被报的区域在另一个配置里是启用的、不报。
- 本 PR 只有工具。真正的改写等合并队列短的时候单独一个 PR，一次提交，再加 blame-ignore 提交。

## Alternatives considered

- **IDE0002（`dotnet format`）** — 现成、IDE 同款。但它还会删别的限定符和可推断的类型实参，H1.3 只能用 `--allow-prefix` 再改回去；这里要删的前缀是一百多个类型名，逐个列白名单不现实，而且它不按我们的配置集检查 `#if`。
- **只用 `GetSpeculativeSymbolInfo` 预判** — 计划原文的写法，便宜，不用重新编译。但方法组的推测绑定拿不到重载决议结果（调用里的 `M` 要连调用一起推测），也看不到明确赋值这类流分析错误（`CakeRaceMode` 里 `CakeRaceInfo? cakeRaceInfo = CakeRaceMode.cakeRaceInfo;` 删掉后变成读未赋值的局部变量）。重新编译整程序集一轮约 30 秒，比预判再兜底简单，结论也更强。
- **用 Roslyn 的 `SyntaxFactory.AreEquivalent` 比树** — 第一版这样做，实测在整个 `ScreenshotCapture` 上报出几百处"不等价"，而逐个子节点比较都相同，原因没查清。改成自己递归比较种类、子节点数和 token 文本后误报消失，自测里有 `switch` 嵌套枚举的例子。

## Consequences

- **收益**：干跑（`origin/main` `dd653b58`）删 3,341 处、173 个文件，另有 15 处短限定符随长的一起删；留下 16 处，全在 `CakeRaceMode`，原因是同名局部变量。五个配置 `compare_il.py` 44 个程序集 0 处不同；在父提交上重跑 `--write` 与输出逐字节一致。
- **代价与已知上限**：每次运行要按全部配置编译两到三遍（约 35 秒）。asmdef 若将来用 `RS_PLAYER_REPLAY` 这类符号做 `defineConstraints`，额外 define 组的配置需要自己的程序集取舍，现在两边都没有处理。token 证明的跨配置核对仍是人工看清单。

## Verification

- `dotnet run --project tools/format/SameTypeQualifiers/SameTypeQualifiers.csproj -c Release -- --self-test`：覆盖每类改写和每个留下原因（局部变量、参数、嵌套类型成员、嵌套类型继承的成员、同名嵌套类型、类型参数、实例重载、只在一个配置里截获、`nameof`、特性、注释、跨行、第三方、未编译的 `#if` 分支），CI 的格式化自测组运行它。
- 干跑与证明命令见 `tools/format/README.md` 的 "Same-type qualifiers (H5)"。
