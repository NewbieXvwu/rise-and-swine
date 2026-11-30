# Agent Note: 关卡数据成员改名用 [LevelDataName] 保留旧名

Status: implemented

## Problem

关卡数据（`Assets/BundledAssets/**/*_data.bytes`）是 Rovio 的私有格式，里面以文本存了约 80 个字段/属性名（`m_targetTime`、`m_constructionGridRows`……），`ObjectDeserializer` 用 `GetField`/`GetProperty` 按名字赋值。阶段 H 要把这些成员改成可读的 .NET 名字，但改名后数据里的旧名就找不到成员：值被丢掉，只剩一条运行时错误日志（namecheck 会在提交前拦下）。`[FormerlySerializedAs]` 只对 Unity 的 YAML 序列化生效，对这条路径没用。不解决，这批成员在关卡格式被替换之前都不能改名。

## Decision

- 游戏程序集新增密封的 `LevelDataNameAttribute(string name)`（`AttributeTargets.Field | AttributeTargets.Property`，`AllowMultiple = true`，`Inherited = false`，只读 `Name`）。特性里的字面量是旧名的唯一来源，按序数、区分大小写匹配。
- `ObjectDeserializer` 先按原有 CLR 规则直接解析，失败后才查别名：
  - 标量（Integer、Float、String、Boolean、Enum、Bounds、ObjectReference）：直接字段 → 直接属性 → 别名字段 → 别名属性（须有 setter），然后才是原有的引擎分支（`Behaviour.m_Enabled`、`Camera` 的 `orthographic size`、`Keyframe` 的 `inSlope`/`outSlope`）、忽略名单和 `ReportMissing`。`Keyframe` 的 `time` 与 `Rigidbody` 的 `m_IsKinematic` 改写照旧发生在原来的位置。
  - Generic/结构体块、数组、`AnimationCurve` 只认字段：直接字段 → 别名字段，然后才是 `Camera`/`BoxCollider`/`Transform`/`HingeJoint` 分支。数组元素和结构体内部的读取都经 `ReadGeneric` → `ReadComponent` 走同一套规则，结构体写回用的是同一个 `FieldInfo`。
  - 别名表按类型缓存：某类型第一次有名字直接解析失败时，用 `GetFields`/`GetProperties(Instance|Public|NonPublic)`（与 `GetField`/`GetProperty` 可见范围相同：自身全部成员加基类的非私有成员）读一次特性，之后每次未命中只多一次字典查找。只用当前名字的关卡从不读特性。同一类型上重复的别名、或挂在不可写属性上的别名，建表时 `Debug.LogError`。
- Unity 自己的成员不能挂这个特性，它们的旧名改写继续留在各引擎分支里；`known-unresolved.txt` 里的五个关卡名仍被忽略。
- namecheck（`tools/namecheck/LevelDataNames.cs`）从同一份 Roslyn 语法模型读特性，只把别名交给关卡数据检查（`ObjectData.cs`，顺序同上），Unity YAML 检查仍只认 `[FormerlySerializedAs]`。拒绝：非字符串字面量、`[field: ...]` 指向属性的后备字段、空名、同一成员重复、等于成员自身名字、静态或 `const` 成员、索引器、没有 `set`/`init` 的属性、反序列化器自己处理的名字（忽略名单与 `m_Enabled`：这些名字在数据里到处都是，别名会先于原有分支拿到它们的值）、`known-unresolved.txt` 里游戏一直丢弃的名字。冲突按每个类和结构体的有效继承类型检查：在该类型上可见的成员里，别名被另一个成员的当前名字遮蔽（当前名字先被找到，别名永远用不上），或两个成员共用一个别名（歧义），都算错误。
- Unity 声明的成员（`Component.name`、`Behaviour.enabled`……）不在语法模型里，由 EditMode 测试 `Assets/Tests/LevelData/LevelDataNameTests.cs` 用真实反射检查。该测试运行游戏代码（`ObjectDeserializer`），违反名字守卫"不运行游戏代码"的规则，所以放在自己的程序集 `RiseAndSwine.LevelDataTests`，不放进 `NameGuards`；它不打开场景，只在隐藏、不保存的物体上反序列化并立即销毁（`TimeChallenge` 不在 Edit 模式下运行，静态挑战列表不受影响），`TearDown` 断言没有留下物体。入口是仅 Editor 编译的 `TestSupport/LevelDataTestSupport.cs`。
- 试点：`TimeChallenge.m_targetTime` 改名为 `TargetTime`，同时带 `[LevelDataName("m_targetTime")]` 和 `[FormerlySerializedAs("m_targetTime")]`（`TimeChallenge.prefab` 仍存旧键，等 Unity 重新序列化）。改名规则写进 `AGENTS.md` 的"Names are data"第 1 条。
- 组件类名（`Component TimeChallenge`）不在本次范围：按计划，组件别名要单独一个 PR，同时处理已挂组件和 `AddComponent` 两条路径。

## Alternatives considered

- **在 `ObjectDeserializer` 里写一张"类型.旧名 → 新名"的表**，像现有的 `"time"` → `m_Time` — 所有别名集中一处，不需要读特性。但改名要同时改两个文件，别名离成员很远，namecheck 还得去解析字典初始化器；特性挂在成员上，改名和旧名在同一处，语法模型直接能读。
- **复用 `[FormerlySerializedAs]` 当关卡别名** — 一个特性管两条路径，最省事。但它只能挂字段，而标量路径也写属性；更要紧的是两条路径的生命周期不同：Unity 重新序列化预制体后，`[FormerlySerializedAs]` 看起来可以删，删了却会让关卡静默丢值。两个特性分开，各自的检查各管各的。
- **把发布的 `.bytes` 改写成新名字** — 运行时不需要任何别名。但要改写 277 个 Rovio 二进制文件里的文本块，玩家手里或模组带来的旧关卡仍是旧名，而且改数据比改代码更难证明行为不变。
- **启动时扫描整个程序集建别名表** — 实现最直接。但每次启动都要对所有类型读特性，而绝大多数关卡名能直接命中；按类型懒建表，只在第一次未命中时付出代价。
- **长期：把关卡烘焙成预制体并删掉 `ObjectDeserializer`**（[模组架构提案](../../proposed/architecture/2026-11-29-modding-architecture.md)）— 那之后这些名字就是普通序列化字段。但那要等全部关卡的回放哈希和截图都一致，阶段 H 的改名等不了。

## Consequences

- **收益**：关卡数据成员可以改成可读名字，旧关卡照常读取；别名错误在 `tools/check.py`（namecheck）或本机 PR 检查的 EditMode 测试里失败，不会悄悄改变哪个值被赋上。未改名的成员走的代码路径不变。
- **代价与已知上限**：每个改名的关卡成员要带两个特性。别名不能用反序列化器自己处理的名字，也不能让 `known-unresolved.txt` 里一直被丢弃的值生效（见 [被否的补字段提案](../../rejected/bug-fix/2026-11-30-restore-dropped-level-fields.md)）。namecheck 看不到 Unity 声明的成员，这部分只在 Unity 里检查。namecheck 自测多了 13 个用例（10 个故意破坏、3 个应通过的改动），自测时间相应变长。若关卡格式被替换（见上面的模组架构提案），这个特性和它的检查一并删除。相关的守卫背景见 [阶段 H 改名前的名字守卫](../process/2026-11-30-name-guards-before-phase-h.md)。

## Verification

- `python3 -I tools/check.py`；`dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`：去掉 `TargetTime` 的特性时 `Level_05` 的 `TimeChallenge.m_targetTime` 报错；`m_constructionGridRows` 改名后不加特性失败、加特性通过、改成属性失败（数组只进字段）；每条拒绝规则各有一个用例；基类私有字段的名字可以作别名（`GetField` 看不到它）。
- EditMode `LevelDataNameTests`：对全部发布关卡里的 112 个 `TimeChallenge` 数据块（104 个关卡文件）运行 `ObjectDeserializer`，断言限时等于数据里的值；去掉特性会报错且值为 0。`TimeChallenge.prefab` 通过 `[FormerlySerializedAs]` 读出 30。别名不被 Unity 成员遮蔽、不重复。
