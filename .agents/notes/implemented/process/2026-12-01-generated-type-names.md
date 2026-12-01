# Agent Note: 删除私有方法时按位置比较编译器生成的类型名

Status: implemented

## Problem

删除一个没有调用者的私有方法是"只看定义"的改动：它的方法体、引用和以它命名的生成代码都消失，其余 IL 应当完全不变。但 C# 编译器按方法在类型里的顺序给迭代器、lambda、局部函数和闭包类编号：删掉 `CakeRaceHUD.GetPlayerName` 后，后面的 `<PlayOpponentReplay>d__5` 变成 `d__4`，`<CakeBarIntroSequence>d__8` 变成 `d__7`；删掉 `DessertSelector.GetKingPigTotalText` 后，`<>c__DisplayClass12_0` 变成 `11_0`。`compare_il.py` 的逐行 IL 比较把这些编号当成差异，删除 PR 就无法用"只有被删成员不同"来证明。

## Decision

- `SourceProof il` 新增 `--generated-names`（`compare_il.py --generated-names`）：在把程序集转成比较文本后，编译器生成类型名里的方法序号写成 `#`，保留方法名前缀、生成种类和 lambda/局部函数序号，例如 `<M>d__5`、`<M>d__4` 都写成 `<M>d__#`，`<M>b__5_0` 写成 `<M>b__#_0`，`<>c__DisplayClass12_0` 写成 `<>c__DisplayClass#_0`。
- 只忽略编译器的方法序号；生成类型的方法名前缀、种类、字段、特性、顺序和每个方法体仍然逐条比较。删除方法自己的迭代器状态机（`<DelayedPlay>d__3`、`<TimeoutCheck>d__4`）在基线里有、改动侧没有，仍会作为被删类型报出来。
- 这不是放宽到"所有生成名都不比较"：`<M>` 与 `<N>` 仍是不同名字，`b__#_0` 与 `b__#_1` 仍是不同重载序号。重载同名方法共用前缀时，忽略方法序号会少一层区分；这类方法不进删除 PR，或由审查者按方法体逐条核对。
- 自测在 `SourceProof self-test` 里加三例：默认保留序号、`--generated-names` 去掉迭代器序号、去掉闭包类序号，并保留方法名前缀。

## Alternatives considered

- **删除方法时不做 IL 证明，只靠 IDE0051 和人工审查** — 最省事；但方法体可能调用 `Random`、静态构造函数或事件，删除后无法用 IL 证明其余方法没变。
- **完全不比较生成类型名** — 能过删除 PR；但会把"删掉一个方法、又把另一个方法的 lambda 挪到它的生成类里"当成相同，证明太弱。
- **让编译器不按方法顺序编号** — 不可控，换 Roslyn 版本或改方法顺序都会变。
- **在基线里删掉被删成员再比较（像 `--member-renames` 那样）** — 结论最直接；但要在 Cecil 里安全删掉方法、它的生成类型、闭包字段和所有引用，改动面比一个名字规范化大得多。

## Consequences

- **收益**：删除私有方法的 PR 可以继续用逐行 IL 比较，结论是"只有被删的方法、属性访问器和它们自己的生成类型不同"；编号变化不再产生噪声。
- **代价与已知上限**：`#` 只抹掉方法序号，不抹掉方法名；同名重载共享前缀时，生成类型的归属要靠方法体区分。`--generated-names` 与 `--member-renames` 是两种证明，不能同时使用。

## Verification

`SourceProof self-test` 新增的三例通过；在删掉 18 个私有方法/属性的 PR 上，`compare_il.py --generated-names --player-dag 200000P` 比较 27 个程序集，只有 `Assembly-CSharp` 在三个配置下不同；其 dump 差异是 18 个被删成员、两个迭代器状态机和它们的 12 个生成方法，新增行数为 0。不带 `--generated-names` 时，同一改动会先报出 `CakeRaceHUD` 的 `d__5`/`d__4`。
