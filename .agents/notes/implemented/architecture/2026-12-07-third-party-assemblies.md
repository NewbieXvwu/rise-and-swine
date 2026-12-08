# Agent Note: e2d 地形和 MentalTools 各自一个只读程序集（H4f）

Status: implemented

## Problem

[程序集拆分](../../proposed/architecture/2026-12-05-assembly-split.md)（H4d）要把 `Assembly-CSharp` 拆成 Game、Desktop 和两个第三方程序集。e2d 地形（26 个 `e2d*.cs`）和 MentalTools（7 个文件）是只读的第三方代码，Game 引用它们，它们不引用 Game，没有环，不需要等 Game ↔ Desktop 的切环（C1、C2）和拆分 IL 证明（T2）。地形就是物理：`e2dTerrain` 生成碰撞网格，关卡数据按名字加上 `BezierCurve`、`BezierMesh`。MonoBehaviour 换程序集会改变它的程序集限定身份，任何按程序集存身份的地方都会静默断开（缺脚本、反射找不到类型），表面看像物理回归。所以先单独拆这两个，单独验证。

## Decision

两个 `.asmdef`，文件不动，每个脚本的 `.meta` GUID 不变：

| 程序集 | 文件 | references |
|---|---|---|
| `RiseAndSwine.ThirdParty.E2d` | `Assets/Scripts/Assembly-CSharp/RiseAndSwine.ThirdParty.E2d.asmdef`，编译该目录的 26 个 `e2d*.cs` | 无 |
| `RiseAndSwine.ThirdParty.MentalTools` | `Assets/Scripts/Assembly-CSharp/MentalTools/RiseAndSwine.ThirdParty.MentalTools.asmdef`（嵌套的 asmdef 优先于上一级） | 无 |

两者 `autoReferenced: true`（`Assembly-CSharp`、`Assembly-CSharp-Editor` 自动引用，Game 和 `LevelBaker` 的代码不用改）、无平台限制、无宏约束、`allowUnsafeCode: false`。`.meta` 是新的随机 GUID。第三方文件一字未改。

### 程序集身份存在哪里（逐项核对过的）

- **prefab 和场景**：按脚本 GUID 绑定，GUID 不变。`e2dTerrain`、`e2dTerrainGenerator`、`e2dMeshObject` 出现在 `Assets/Prefab/` 的 21 个 `e2dTerrain*.prefab` 和 `MainMenu.unity`，`BezierCurve`、`BezierMesh` 只在 `LitArea.prefab`；这些组件的 `m_EditorClassIdentifier` 全是空串，没有写着 `Assembly-CSharp::` 的地方要改。`Assets/LevelBaked/` 不引用这 33 个脚本的任何 GUID：烘焙关卡通过模板 prefab 引用地形，`LevelBaker` 用类型 `e2dTerrain` 读模板，不写这些组件。
- **关卡数据 `.bytes`**：277 个文件里的 `e2dTerrain…` 都是模板 prefab 名（`e2dTerrainBase_MM_rock` 等），不是类型名。存类型名的只有 `BezierCurve`、`BezierMesh`（11 个文件），由 `ComponentHelper.GetComponentTypeByName` 按短名在 `AppDomain` 的全部程序集里找，不看程序集名。顺序只在两个程序集有同短名的 Component 时才有影响，见 Verification。
- **反射与字符串**：没有 `Type.GetType` 字符串、`GameTypeByName` 或 `local-unity-check.sh` 的 `EVAL_SITES` 指向这两组类型。一方代码没有 `[SerializeReference]`。两组代码只 `using System`、`System.Collections.Generic`、`System.Diagnostics`、`UnityEngine`，互不引用，所有顶层类型都是 `public`，没有 `internal` 成员，没有 `[RuntimeInitializeOnLoadMethod]`。
- **AssetBundle**：bundle 里的 MonoScript 记着程序集名。本地检查的暂存 bundle 键（T0，`LocalCheckBundles.Key`）包含每个运行时脚本 `GetClass()` 的程序集名，所以第一次检查会按新身份重建；发行构建、Linux CI 和 `MacReplayBuild` 每次都重新暂存。
- **`link.xml`**：加两行 `preserve="all"`。之前它们随 `Assembly-CSharp` 整体保留；MentalTools 的组件由关卡数据按类名加上、按字段名赋值，裁掉任何成员都是静默错误。`Assembly-CSharp` 那一行留着，Game 仍在里面。
- **`SimWorld` 的 describe**：只描述 `typeof(SimWorld).Assembly` 的组件，拆开后 `e2dTerrain` 和 Bezier 组件会从 SimHost 的输出里消失。现在比较 Game、E2d、MentalTools 三个程序集之一；拆分前三者相同，结果不变。

### 守卫

namecheck 的 `ThirdPartyAssemblies`（[`tools/namecheck/ThirdPartyAssemblies.cs`](../../../../tools/namecheck/ThirdPartyAssemblies.cs)），每次 `tools/check.py` 都跑：

- 每个名字恰好一个 `.asmdef`；
- 它的 `references` 不能解析到一方程序集：`Assets` 下其他 `.asmdef` 定义的程序集，或任何 `Assembly-CSharp*`，按名字或 `GUID:` 都算。包和 Unity 的程序集（`Unity.TextMeshPro`，或 `Assets` 下没有对应 `.asmdef` 的 GUID）允许；
- 它编译的 `.cs` 恰好是 `tools/namecheck/expected/third-party-files.txt` 为它列出的文件（`程序集|路径`，`--update-snapshots` 重写）。清单之外的文件一律失败，不管它叫 `e2d*.cs`、放在 `MentalTools/` 的子目录、在 `Editor` 目录里，还是被 `.asmref` 拉进来；
- 对着 Git 基线（`tools/check.py` 默认 `origin/main`），清单只能变短：基线没有的行（文件移动时按旧路径对照）失败。往第三方程序集加文件就得改这条检查，重新生成清单不够。

"哪个程序集编译这个脚本"由 `ScriptAssemblies` 按 Unity 的规则算：最近的含 `.asmdef` 或 `.asmref` 的上级目录决定，`.asmref` 按名字或 GUID 解析；asmdef 之下的 `Editor` 目录不特殊，照样编进这个程序集，连播放器也有。都没有时是 Unity 的预定义程序集：`Assembly-CSharp`，路径上有 `Editor` 目录时加 `-Editor`，在 `Assets/Plugins` 或 Standard Assets 目录下加 `-firstpass`。`GameCode` 改用它：不带 vendored 时范围不变；带 vendored 时（物理查询、旧 `Animation` 检查）继续包含这两个第三方程序集，以前它们在 `Assembly-CSharp` 里，范围也就不变。

`tools/ci/affected.py`：`Assets/Scripts/` 下任何 `.asmdef`、`.asmref` 的改动都选中整关重烘焙和烘焙关卡一致性检查，因为它决定烘焙输入脚本的程序集，而 Unity 把程序集写进组件的 `m_EditorClassIdentifier`。

## Alternatives considered

- **等 H4d 的 S 一次拆四个程序集** — 计划原本如此，身份迁移只发生一次。但第三方没有环，不依赖 C1、C2、T2；单独拆可以在只有这一个变量时用回放严格哈希和整关重烘焙验证地形物理，S 到时少一半身份变化。
- **顺便把文件移到 `Assets/Scripts/ThirdParty/`** — 拆完后 `Assets/Scripts/Assembly-CSharp/` 这个目录名已经名不副实。但移动会改 `level-bake-inputs.txt` 里的脚本路径和若干工具自测里的路径，和程序集身份变化混在同一个 PR 里，任何差异都说不清来自哪一个。纯移动（连 `.meta`）以后单独做；`.editorconfig` 按文件名模式识别第三方代码，不受影响。
- **按路径判断"是第三方代码"（`.editorconfig` 的 `generated_code` 段，第一版就是这样）** — 不用维护清单。但这些段按文件名和目录名匹配（`**/e2d*.cs`、`**/MentalTools/**.cs`），游戏文件只要叫 `e2d…`、放在 `MentalTools/` 下就能过；文件清单不看名字，只能变短，第三方代码本来就不该增加文件。
- **用 EditMode 测试做守卫（`CompilationPipeline.GetAssemblies()`）** — 读的是 Unity 真实的归属。但规则只需要 asmdef 的 JSON 和文件清单，namecheck 不开 Unity，提交前的 `tools/check.py` 就能拦住，而 EditMode 测试要等本地 Unity 检查；归属规则由 `ScriptAssemblies` 按 Unity 的写法实现，自测覆盖 `.asmref` 和 GUID 引用。

## Consequences

- **收益**：第三方代码在编译期就不能碰游戏类型（它们看不到 `Assembly-CSharp`）；游戏代码也不能悄悄放进第三方目录。H4d 的 S 只剩 Game 和 Desktop 的身份迁移。
- **代价**：`compile-check.py` 在集成 Editor 编译过这两个程序集之前报 NOT CHECKED，而且旧的 `Assembly-CSharp` 命令行引用不到它们，对 `LevelLoader`、`TerrainColliderCooking` 报 `CS0246 e2dTerrain`；本 PR 合并、集成 Editor 编译一次之后恢复正常。
- **已知上限**：IL2CPP 按程序集生成 C++，跨程序集调用的内联可能不同。arm64 没有扩展精度，clang 只在单个表达式内收缩 FMA，方法体不变时不会引入新的收缩；以 macOS IL2CPP 回放播放器的严格哈希为准。若以后关卡数据用到与某个 Unity 或包组件同短名的类型，`ComponentHelper` 的结果会取决于程序集加载顺序，届时要给关卡数据的组件名加唯一性检查。

## Verification

- `python3 -I tools/check.py`：namecheck 的 `ThirdPartyAssemblies` 规则通过；`--self-test` 覆盖：放进第三方程序集的游戏文件、`e2d*.cs` 文件、`MentalTools` 子目录里的文件和 `Editor` 目录里的文件；用 `.asmref` 从游戏目录和 `MentalTools` 子目录拉入；按名字和按 GUID 引用 `RiseAndSwine.Messages`（引用 `Unity.TextMeshPro` 和 `Assets` 外的 GUID 通过）；删除 asmdef；对着基线往清单加一行（移动文件后保留原行通过）；清单里的 vendored 文件仍在物理查询检查范围内。
- `tools/ci/local-unity-check.sh <pr>`：Unity 编译、按新身份重建暂存 bundle、EditMode（含 NameGuards、`TerrainColliderCookingTests`、`LevelDataNameTests`）、PlayMode 冒烟、物理回放严格哈希、整关重烘焙无差异、烘焙关卡与 `.bytes` 一致。
- 在集成 Editor 里，`AppDomain` 中短名为 `BezierCurve`、`BezierMesh` 的 Component 各只有一个（MentalTools 的）。
