# Agent Note: 魔法数字用 Roslyn 基线只许减少

Status: implemented

## Problem

H4 要把有领域含义的数字命名成常量，但仓库没有度量。H3 的[风格基线](../../../../tools/namecheck/README.md#h3-style-ratchet)只数名字和行为规则，不数数字；[phase-h](../../../../docs/plans/phase-h.md) 只估计过约 1,250 个未命名浮点字面量，实际总数和分布都不知道。没有基线时，改动一个文件顺手加 `3.5f` 不会被任何检查拦住。`AGENTS.md` 又明确禁止对源码写逐行正则，C# 规则必须走 Roslyn。

## Decision

- 在 `tools/namecheck/StyleChecks.cs` 的语法树遍历中收集 `SyntaxKind.NumericLiteralExpression`，类别为 `magic-number`，每个字面量一条，按文件计数写进现有的风格基线（现为 `tools/namecheck/style-debt/` 下一源文件一份，见[基线按源文件拆分](2026-12-07-style-debt-per-file.md)），复用精确匹配、只许减少、`git diff -M` 迁移名额和 `--write-style-baseline` 的流程。
- 允许值为 0、1、-1、2、0.5。负号是数值的一部分：-1 放行，-2 不算。100 故意不放行，因为它常是百分比、分数或缩放这类领域值，无法从语法判断是否“只是百分比”。
- 豁免：`const` 声明（含局部 const）、`static readonly` 字段初始化器（里面的 lambda 体属于运行时逻辑，不豁免）、attribute 实参、枚举成员值、纯字面量数组/集合初始化器。纯表的判据是每个元素都是字面量、正负号、括号、cast，或另一张纯表；只要有一个计算元素，整张表就按运行时表达式计数。编辑器与测试代码本来就在 H3 风格检查的范围内，所以照常统计；vendored 和 generated 文件照旧跳过。
- 基线记住所有债务类别（原为基线头的 `# categories:` 行，现为 `style-debt/categories.txt`）。新类别第一次出现时，writer 用实测行播种；之后即使最后一行被删掉，类别名仍在头里，不能借“新类别”重新长回来。初始行用现有的 first-setup 路径生成：`--write-style-baseline --style-base <基线出现前的提交>`。
- 自测覆盖允许值、每一种豁免、非纯表和编辑器/测试范围；正例必须报出 `file:line`。

## Alternatives considered

- **逐行正则数数字** — 最快，但会匹配注释、字符串和预处理分支，也会漏掉跨行写法；`AGENTS.md` 已因 URP 误报禁止这种做法，C# 规则必须用 Roslyn。
- **把 100 当百分比放行** — 基线会小很多，但 100 也常是分数、缩放和物理阈值；语法上看不出用途，统一放行会把真正的领域值藏起来，所以宁可基线大。
- **豁免所有数组/集合初始化器** — 实现简单，但 `new[] { 4, Compute() }` 里的 4 会漏掉；纯表定义只放过数据表，计算表达式仍计数。
- **单独建 `known-magic-number-debt.txt`** — 文件移动、writer 和“清空不能回来”都要各维护一套；放进现有基线后直接复用路径迁移和 base 对比。
- **把默认参数、属性初始化器、实例字段初始化器也豁免** — 它们也是声明点，但不在任务给出的豁免清单里；先不扩，确实吵的时候再按数据决定。

## Consequences

- 首次实测 3,494 条、327 个文件：`Assets/Scripts/Assembly-CSharp/` 3,025 条（根目录文件 2,282、`Desktop/` 228、`TestSupport/` 184、`SpineBake/` 164、`Ui/` 80、`CakeRace/` 42、`Replay/` 35、`WorldText/` 10），`Assets/Scripts/Modding/` 3 条，`Assets/Editor/` 74 条，`Assets/Tests/` 392 条。
- 收益：改动文件里新增一个字面量会带行号失败；常量清理删行并重跑 writer 即可，基线不会因为重构、路径迁移或新增文件悄悄变大。
- 代价：基线一次多 327 行，review 只能看规则和豁免，不可能逐条核对存量；`TestSupport/`、`Assets/Tests/` 和 `Assets/Editor/` 共 650 条也被锁住，如果以后认为它们不该计数，要先整体移除类别，而不是只删行。
- 没有豁免默认参数、属性初始化器和实例字段初始化器，它们会照常计数；这类位置的 `3` 或 `100` 需要命名常量，或者以后按新数据再讨论。
- 基线头第一次写入时，旧基线还没有类别行，三个已经清空的行为类别由 `s_debtCategories` 写回头里；本次没有给它们新增行，合并后它们仍然是封死的。以后新增规则时要把名字加进这个列表，否则零存量的规则不会进类别头。
