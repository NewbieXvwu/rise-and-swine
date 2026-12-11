# Agent Note: 关卡数据成员改名用 [LevelDataName] 保留旧名

Status: implemented

## Problem

关卡数据（`Assets/BundledAssets/**/*_data.bytes`）是 Rovio 的私有格式，里面以文本存了约 80 个字段/属性名（`m_targetTime`、`m_constructionGridRows`……），`ObjectDeserializer` 用 `GetField`/`GetProperty` 按名字赋值。阶段 H 要把这些成员改成可读的 .NET 名字，但改名后数据里的旧名就找不到成员：值被丢掉，只剩一条运行时错误日志（namecheck 会在提交前拦下）。`[FormerlySerializedAs]` 只对 Unity 的 YAML 序列化生效，对这条路径没用。不解决，这批成员在关卡格式被替换之前都不能改名。

## Decision

2026-12-10 起，`[LevelDataName]` 随二进制关卡数据和 `ObjectDeserializer` 一起删除（[删掉二进制关卡路径](2026-12-10-delete-binary-level-path.md)）；烘焙关卡里的关卡值按序列化字段名存，改名只用 `[FormerlySerializedAs]`。下文按删除前的样子记录。

- 游戏程序集新增密封的 `LevelDataNameAttribute(string name)`（`AttributeTargets.Field | AttributeTargets.Property`，`AllowMultiple = true`，`Inherited = false`，只读 `Name`）。特性里的字面量是旧名的唯一来源，按序数、区分大小写匹配。
- `ObjectDeserializer` 先按原有 CLR 规则直接解析，失败后才查别名：
  - 标量（Integer、Float、String、Boolean、Enum、Bounds、ObjectReference）：直接字段 → 直接属性 → 别名字段 → 别名属性（须有 setter），然后才是原有的引擎分支（`Behaviour.m_Enabled`、`Camera` 的 `orthographic size`、`Keyframe` 的 `inSlope`/`outSlope`）、忽略名单和 `ReportMissing`。`Keyframe` 的 `time` 与 `Rigidbody` 的 `m_IsKinematic` 改写照旧发生在原来的位置。
  - Generic/结构体块、数组、`AnimationCurve` 只认字段：直接字段 → 别名字段，然后才是 `Camera`/`BoxCollider`/`Transform`/`HingeJoint` 分支。数组元素和结构体内部的读取都经 `ReadGeneric` → `ReadComponent` 走同一套规则，结构体写回用的是同一个 `FieldInfo`。
  - 别名表按类型缓存：某类型第一次有名字直接解析失败时，用 `GetFields`/`GetProperties(Instance|Public|NonPublic)`（与 `GetField`/`GetProperty` 可见范围相同：自身全部成员加基类的非私有成员）读一次特性，之后每次未命中只多一次字典查找。只用当前名字的关卡从不读特性。同一类型上重复的别名、或挂在不可写属性上的别名，建表时 `Debug.LogError`。
- Unity 自己的成员不能挂这个特性，它们的旧名改写继续留在各引擎分支里；`known-unresolved.txt` 里的五个关卡名仍被忽略。
- namecheck（`tools/namecheck/LevelDataNames.cs`）从同一份 Roslyn 语法模型读特性，按绑定到的符号认特性：只引用 corlib 的脚本编译就足以让特性名像编译器那样经命名空间、`using` 和别名绑定，所以 `[global::LevelDataName]`、`using` 别名算数，绑定到别的类型的 `[Other.LevelDataName]` 不算。只把别名交给关卡数据检查（`ObjectData.cs`，顺序同上），Unity YAML 检查仍只认 `[FormerlySerializedAs]`。拒绝：非字符串字面量、`[field: ...]` 指向属性的后备字段、空名、同一成员重复、等于成员自身名字、静态或 `const` 成员、索引器、没有 `set`/`init` 的属性、反序列化器自己处理的名字（忽略名单与 `m_Enabled`：这些名字在数据里到处都是，别名会先于原有分支拿到它们的值）、`known-unresolved.txt` 里游戏一直丢弃的名字（按组件短名匹配，和 `ObjectDeserializer.KnownUnresolved` 用 `Type.Name` 一致，挪进命名空间也逃不掉）。冲突按每个类和结构体的有效继承类型检查，可见成员照反射的规则算：自身全部成员加基类里不是 `private` 的（`private protected` 也返回），`const` 是静态的；属性只取最派生的声明，`override` 或同名同类型的重新声明会把基类声明连同其特性一起隐藏（特性 `Inherited = false`，而且 `PropertyInfo` 的特性按声明算）；类型按编译器绑定到的符号比较（`System.Single`、`using` 别名都是 `float`），绑定不到的 Unity 类型只有在同一作用域（相同的 `using` 和命名空间）里写法相同、或都从 `global::` 写起时才算同一类型，判断不了某个带别名的重新声明是否隐藏基类属性时（`UnityEngine.UI.Image` 与 `UnityEngine.UIElements.Image`，或不同 `using` 下的 `Image`）直接报错，宁可多报；照 Unity 的 Mono（`mono/metadata/icall.c` 的 `property_equal` 比较访问器签名），与基类属性没有同类访问器的重新声明只凭名字就隐藏它。只声明 `get` 的 override 在派生类上没有 setter；基类属性的 `private set` 从派生类反射时不返回，属性在派生类上只读。在该类型上，别名被另一个成员的当前名字遮蔽（当前名字先被找到，别名永远用不上）、两个成员共用一个别名（歧义）、基类属性的别名被不重复它的 override 隐藏（在该类型上丢失），都算错误；override 重复同一别名则正常。
- Unity 声明的成员（`Component.name`、`Behaviour.enabled`……）不在语法模型里，由 EditMode 测试 `Assets/Tests/LevelData/LevelDataNameTests.cs` 用真实反射检查；它还对每个写出来的别名（`DeclaredOnly`）检查声明类型和每个派生类型上 `GetFields`/`GetProperties` 仍能找到它、属性仍可写，这样语法模型和反射对 override 等规则的理解一旦不一致，Unity 里会失败。该测试运行游戏代码（`ObjectDeserializer`），违反名字守卫"不运行游戏代码"的规则，所以放在自己的程序集 `RiseAndSwine.LevelDataTests`，不放进 `NameGuards`；它不打开场景，只在隐藏、不保存的物体上反序列化并立即销毁（`TimeChallenge` 不在 Edit 模式下运行，静态挑战列表不受影响），`TearDown` 断言没有留下物体。入口是仅 Editor 编译的 `TestSupport/LevelDataTestSupport.cs`。
- 试点：`TimeChallenge.m_targetTime` 改名为 `TargetTime`，同时带 `[LevelDataName("m_targetTime")]` 和 `[FormerlySerializedAs("m_targetTime")]`（`TimeChallenge.prefab` 仍存旧键，等 Unity 重新序列化）。改名规则写进 `AGENTS.md` 的"Names are data"第 1 条。
- 组件类名（`Component TimeChallenge`）不在本次范围：按计划，组件别名要单独一个 PR，同时处理已挂组件和 `AddComponent` 两条路径。

## Alternatives considered

- **在 `ObjectDeserializer` 里写一张"类型.旧名 → 新名"的表**，像现有的 `"time"` → `m_Time` — 所有别名集中一处，不需要读特性。但改名要同时改两个文件，别名离成员很远，namecheck 还得去解析字典初始化器；特性挂在成员上，改名和旧名在同一处，语法模型直接能读。
- **复用 `[FormerlySerializedAs]` 当关卡别名** — 一个特性管两条路径，最省事。但它只能挂字段，而标量路径也写属性；更要紧的是两条路径的生命周期不同：Unity 重新序列化预制体后，`[FormerlySerializedAs]` 看起来可以删，删了却会让关卡静默丢值。两个特性分开，各自的检查各管各的。
- **把发布的 `.bytes` 改写成新名字** — 运行时不需要任何别名。但要改写 277 个 Rovio 二进制文件里的文本块，玩家手里或模组带来的旧关卡仍是旧名，而且改数据比改代码更难证明行为不变。
- **启动时扫描整个程序集建别名表** — 实现最直接。但每次启动都要对所有类型读特性，而绝大多数关卡名能直接命中；按类型懒建表，只在第一次未命中时付出代价。
- **长期：把关卡烘焙成预制体并删掉 `ObjectDeserializer`**（[模组架构提案](../../proposed/architecture/2026-11-29-modding-architecture.md)）— 那之后这些名字就是普通序列化字段。但那要等全部关卡的回放哈希和截图都一致，阶段 H 的改名等不了。[关卡烘焙试点](2026-12-04-level-baker-pilot.md) 证实烘焙器把别名写成当前字段名（`m_targetTime` → `TargetTime` 的 prefab override），两件事可以并行。

## Consequences

- **收益**：关卡数据成员可以改成可读名字，旧关卡照常读取；别名错误在 `tools/check.py`（namecheck）或本机 PR 检查的 EditMode 测试里失败，不会悄悄改变哪个值被赋上。未改名的成员走的代码路径不变。
- **代价与已知上限**：每个改名的关卡成员要带两个特性。别名不能用反序列化器自己处理的名字，也不能让 `known-unresolved.txt` 里一直被丢弃的值生效（见 [被否的补字段提案](../../rejected/bug-fix/2026-11-30-restore-dropped-level-fields.md)）。namecheck 看不到 Unity 声明的成员，这部分只在 Unity 里检查。namecheck 自测多了 29 个用例（20 个故意破坏、9 个应通过的改动），自测时间相应变长；为绑定特性建的编译只在遇到可能是该特性的名字时才取语义模型，对整次检查耗时几乎没有影响。若关卡格式被替换（见上面的模组架构提案），这个特性和它的检查一并删除。相关的守卫背景见 [阶段 H 改名前的名字守卫](../process/2026-11-30-name-guards-before-phase-h.md)。
- **第一批整批改名（2026-12-06）**：`LevelManager.m_DessertsCount`、`m_SuperGlueAllowed`、`m_SuperMagnetAllowed`、`m_TurboChargeAllowed`，`CameraLimits.topLeft`/`size`（→ `TopLeft`/`Size`），`PartCount.type`/`count`（→ `PartType`/`Count`），`AncestorPig.childPrefab`/`childObject`（→ `m_childPrefab`/`m_childObject`），每个都带 `[LevelDataName]` 和 `[FormerlySerializedAs]`。这批改名之后必须用 `LevelBaker.BakeAll()` 全部重烘：554 个文件只变两类内容。一是 prefab 覆盖项的 `propertyPath` 换成新字段名。改名后 Unity 写出的覆盖项顺序也有少数变化，但这个顺序不是按路径排序的：比如 `level_05` 里 `m_turboChargeAllowed` 从 `m_oneStarContraption` 之前挪到了之后，仍排在 `m_cameraLimits.Size.x` 前面，所以只按多重集合比较覆盖项。二是报告里这些名字的 "Applied as" 列变成 `[LevelDataName] field`。值、记录和引用都没有变化，核对方法是把新名字映射回旧名后，按覆盖项多重集合逐文件比较。改名工具因为三类原因拒绝了 4 个名字，这 4 个在手工提交里改：`size`、`type`、`count` 与别处的 JSON 键字面量同名；`m_DessertsCount` 改名会让 `level-init-reads` 快照里的一行变化。另外，namespace 迁移把特性挪进了 `RiseAndSwine.Core`，`RenameMembers` 和 IL 证明之前仍按全局命名空间的全名去认它，所以拒绝了每一个自己插入的 `[LevelDataName]`。这次修正后两者改为认 `RiseAndSwine.Core.LevelDataNameAttribute`。
- **关卡物理对象批（2026-12-09）**：`LevelRigidbody.lockPosition`/`breakOnlyByBird`/`breakOnlyByGoldenPig`、`LevelBalloon.useTargetAltitude`、`WindArea.windDirectionHandle` 改成 `m_` 名，带 `[LevelDataName]` 和 `[FormerlySerializedAs]`；`WindArea.m_windPowerFactor`/`m_calculateParticleValues` 只改可见性。`LevelRigidbody` 的序列化字段改为 `protected` 而不是 `private`：`BridgeStep` 继承它并读取其中两个，而 `ObjectDeserializer` 在记录自身的类型上用 `GetField` 解析关卡名，看不到基类的 private 字段（与相机批的 `ExportAction.m_forceEnd` 同理）。全量重烘 277 个关卡、0 失败，只变名字：prefab 覆盖项路径（如 87 条 `lockPosition`、36 条 `breakOnlyByBird`）和报告里对应行的 "Applied as"。
- **相机批（2026-12-09）**：`CameraPreview.CameraControlPoint.position`/`zoom`/`easing`（→ `Position`/`Zoom`/`Easing`，可序列化数据类的公共字段用 PascalCase）和 `ExportAction.forceEnd`（→ `m_forceEnd`）带 `[LevelDataName]` 和 `[FormerlySerializedAs]`；`position` 因与 `SimWorld` 的 JSON 键同名被工具拒绝，在手工提交里改。`CameraControlPoint` 是数组元素里的字段，所以别名挂在字段上。把 `m_forceEnd` 改成非公共时不能用 `private`：关卡数据把它写在 `Bridge`、`PositionSerializer`、`CameraExportAction` 这些派生类型上，`GetField` 在派生类型上看不到基类的 private 字段，namecheck 立刻报出这 4 个关卡的 `forceEnd resolves to nothing`；改为 `protected` 后通过。全量重烘 277 个关卡、0 失败，554 个文件只变名字：每个关卡的 `m_controlPoints` 元素键（共 3,036 行）、2 条 `forceEnd` 覆盖项路径，以及报告里对应行的 "Applied as" 变为 `[LevelDataName] field`；按文件把旧名映射到新名后，删除行与新增行的多重集合完全一致。

## Verification

- `python3 -I tools/check.py`；`dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`：去掉 `TargetTime` 的特性时 `Level_05` 的 `TimeChallenge.m_targetTime` 报错；`m_constructionGridRows` 改名后不加特性失败、加特性通过、改成属性失败（数组只进字段）；每条拒绝规则各有一个用例；基类私有字段的名字可以作别名（`GetField` 看不到它）。审阅发现的四处与反射不一致都有用例，且在修正前的检查器上失败：override 不重复别名时关卡值丢失并报错、重复时通过；`[Other.LevelDataName]` 不算、`[global::LevelDataName]` 算；`const` 不当实例字段、基类 `private protected` 字段的别名在派生类可见；`LevelManager` 挪进命名空间后仍拒绝 `m_currentContraptionIndex`。复查又发现两处属性情形（当时唯一的别名在字段上，没有实际影响），同样先在旧检查器上失败：用 `System.Single` 或 `using` 别名重新声明 `float` 属性而不重复别名时报丢失、重复时通过；基类属性 `private set` 时派生类上报不可写，`protected set` 时通过。反射规则（override 与同类型 `new` 隐藏基类属性、只声明 `get` 的 override 的 `CanWrite` 为 false、基类 `private set` 的属性从派生类反射时 `CanWrite` 为 false 而 `protected set` 为 true、派生类 `GetFields` 返回基类 `private protected` 字段）在 .NET 8 上用小程序核对过；Unity 的 Mono 以 EditMode 测试为准。
- EditMode `LevelDataNameTests`：对全部发布关卡里的 112 个 `TimeChallenge` 数据块（104 个关卡文件）运行 `ObjectDeserializer`，断言限时等于数据里的值；去掉特性会报错且值为 0。`TimeChallenge.prefab` 通过 `[FormerlySerializedAs]` 读出 30。别名不被 Unity 成员遮蔽、不重复，并在声明类型及其所有派生类型上仍能找到且可写。
