# Agent Note: 删除私有方法时按位置比较编译器生成的类型名

Status: implemented

## Problem

删除一个没有调用者的私有方法是"只看定义"的改动：它的方法体、引用和以它命名的生成代码都消失，其余 IL 应当完全不变。但 C# 编译器按方法在类型里的顺序给迭代器、lambda、局部函数和闭包类编号：删掉 `CakeRaceHUD.GetPlayerName` 后，后面的 `<PlayOpponentReplay>d__5` 变成 `d__4`，`<CakeBarIntroSequence>d__8` 变成 `d__7`；删掉 `DessertSelector.GetKingPigTotalText` 后，`<>c__DisplayClass12_0` 变成 `11_0`。`compare_il.py` 的逐行 IL 比较把这些编号当成差异，删除 PR 就无法用"只有被删成员不同"来证明。

## Decision

- `SourceProof il` 新增 `--generated-names`（`compare_il.py --generated-names`）：先把基线和改动两侧的编译器生成类型/方法按 `(所属方法, 种类, 稳定的 lambda/局部函数序号, 签名, 方法体指纹)` 配对，再在转出类型名和方法引用时用配对后的规范名。`d__` 的方法序号、`b__`/`c__DisplayClass`/`g__` 的**方法**序号不参与键；`b__`/`g__` 的 lambda/局部函数序号参与键，所以 `<M>b__0` 与 `<M>b__1` 仍是两个成员。
- 只在 `IlProof.Name(TypeReference)` 和 `Name(MethodReference)` 里替换名字，绝不逐行替换文本：`ldstr` 的字符串按原样比较，`return "<M>d__5"` 和 `"<M>d__4"` 仍然是差异。
- `<>c` 类里缓存无捕获 lambda 的静态字段（`<>9__12_0`，名字带 lambda 的序号）跟随它缓存的 lambda 的配对，用 `<>9__` 加 lambda 的规范名（[partial 拆文件证明](2026-12-08-partial-split-proof.md)补上，之前这类字段改号会被报为差异）。
- 同一组键下有多项时按签名和方法体指纹精确配对；指纹相同、无法唯一配对就报错，不合并。只有一侧存在的生成成员（被删方法自己的状态机等）保留原名，它们的消失仍是差异。
- 自测加四例：删除普通方法后迭代器改号仍只报被删方法；字符串字面量改变必须报错；同一方法里的两个 lambda 不能被合并（重定向 `ldftn` 必须报错）；同一份源码通过配对后仍然相同。

## Alternatives considered

- **删除方法时不做 IL 证明，只靠 IDE0051 和人工审查** — 最省事；但方法体可能调用 `Random`、静态构造函数或事件，删除后无法用 IL 证明其余方法没变。
- **完全不比较生成类型名** — 能过删除 PR；但会把"删掉一个方法、又把另一个方法的 lambda 挪到它的生成类里"当成相同，证明太弱。
- **让编译器不按方法顺序编号** — 不可控，换 Roslyn 版本或改方法顺序都会变。
- **在基线里删掉被删成员再比较（像 `--member-renames` 那样）** — 结论最直接；但要在 Cecil 里安全删掉方法、它的生成类型、闭包字段和所有引用，改动面比一个名字规范化大得多。

## Consequences

- **收益**：删除私有方法的 PR 可以继续用逐行 IL 比较，结论是"只有被删的方法、属性访问器和它们自己的生成类型不同"；编号变化不再产生噪声。
- **代价与已知上限**：配对依赖方法名前缀、稳定序号、签名和方法体指纹；同名重载的生成成员若签名和指纹都相同就无法唯一配对，工具报错而不是合并。字符串字面量、`ldstr` 和其他文本从不改写。只有一侧存在的生成成员保留原名，因此被删方法自己的状态机仍以原编号出现。`--generated-names` 与 `--member-renames` 是两种证明，不能同时使用。

## Verification

`SourceProof self-test` 新增的四例通过：删除普通方法后迭代器改号只报被删方法；字符串字面量改变必须报错；同一方法里的两个 lambda 不能被合并（重定向 `ldftn` 必须报错）；同一份源码通过配对后仍然相同。在删掉 18 个私有方法/属性的 PR 上，`compare_il.py --generated-names --player-dag 200000P` 比较 27 个程序集，只有 `Assembly-CSharp` 在三个配置下不同；其 dump 差异是 18 个被删成员、两个迭代器状态机和它们的 12 个生成方法，新增行数为 0。不带 `--generated-names` 时，同一改动会先报出 `CakeRaceHUD` 的 `d__5`/`d__4`。
