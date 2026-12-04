# Agent Note: H3 全仓统一命名，过渡特性限期删除

Status: proposed

## Problem

H3 原来的规则有两条：字段向本类多数风格靠拢，序列化字段尽量不改。按这两条做完，仓库仍然会像反编译产物。`origin/main`（`b7cbbcf3`）上用 Roslyn 统计（不含 Spine、PlayFab、Ionic、SharpJson、MentalTools 和 e2d 地形代码）：

- 617 个有实例字段的类里，104 个类自己就混用 `m_` 和无前缀两种写法。整个仓库里，实例字段 `m_` 有 1768 个，`camelCase` 有 2579 个。按类取多数，混用会在类与类之间永远保留下来。
- 不改序列化字段，`[SerializeField]` 字段（876 个 `camelCase`，249 个 `m_`）和 1357 个 public 字段就永远不变。
- 反编译最明显的痕迹其实不在成员名上。成员名是 Rovio 原始源码里的名字，反编译只丢了局部变量名。`Assembly-CSharp/` 根目录 518 个文件、约 9.2 万行里只有 692 行注释（约 0.75%），本 fork 新写的 `Desktop/` 约 10%；这 518 个文件都没有 namespace；`num`/`flag` 局部变量还有约 2600 处引用；`get { return ... }` 529 处，`=>` 只有 183 处；`string.Format` 187 处，`$""` 只有 77 处；匿名 `delegate` 207 处；没有命名的浮点字面量约 1250 个。

[H3 改名工具](../../implemented/process/2026-12-01-h3-member-rename-guards.md)会插入 `[FormerlySerializedAs]`，但从不删除它；[关卡字段别名](../../implemented/architecture/2026-12-01-level-data-name-aliases.md)要等关卡格式被替换才能删。如果不定删除时机，这两种过渡特性会永远留在源码里。

## Proposal

目标：H 结束时，一方代码里没有一个文件读起来像反编译产物，而且这一点由检查度量，不靠印象。

- **唯一规范**：私有和受保护的实例字段用 `m_camelCase`，私有静态字段用 `s_camelCase`，类型、常量和其他所有成员用 `PascalCase`，局部变量和参数用 `camelCase`。MonoBehaviour 和 ScriptableObject 不要 public 字段：Inspector 数据写成 `[SerializeField] private` 加只读属性，被其他类修改的运行时状态改成属性或方法。纯数据 struct 和 DTO 可以保留 `PascalCase` public 字段。规则写进 `AGENTS.md` 和 `docs/plans/phase-h.md`。
- **可度量的完成标准**：`tools/namecheck` 加一个风格检查，统计不合规范的字段名、`num`/`flag` 类局部变量、没有 namespace 的类型、MonoBehaviour 和 ScriptableObject 上的 public 可变字段、没有摘要注释的 public 类型，以及剩余的 `[FormerlySerializedAs]` 和 `[LevelDataName]`。当前的违规项写进白名单，`tools/check.py` 只允许白名单变短。白名单清空，H3 才算完成。
- **序列化字段也改名**：改名工具照常插入 `[FormerlySerializedAs]`。所有序列化字段改完后，在 6.7 集成 Editor 里串行跑一次 Reserialize All 并重建 AssetBundle；检查确认 prefab、场景和资产里都没有旧键（包括 prefab 覆盖项的 `propertyPath`）；然后单独一个提交删掉全部 `[FormerlySerializedAs]`。`.anim` 曲线不认这个特性，字段被曲线绑定时，曲线路径要在同一个 PR 里改写。
- **`[LevelDataName]` 随 `ObjectDeserializer` 一起删**：关卡烘焙器写出的 prefab 直接用新字段名，所以改名不必等烘焙，两者可以并行。
- **减少名字即数据**：`MethodCaller` 和 `PullButton.methodToCall` 改成接口，或每种动作一个小组件，加编辑器迁移脚本。存档只经过 DTO 读写，键名和 XML 标签显式写在 DTO 上。`BasePart.PartType` 这类成员名会进存档键的枚举，等 I2 改成字符串 ID 时再动。
- **按子系统一次做完**：每个子系统依次做局部变量、成员、序列化字段、可以证明 IL 不变的语法现代化、常量命名、类型和重要方法的摘要注释，然后从白名单里删掉。
- **顺序**：规则和检查 → 收尾进行中的迁移（10 个文件里 13 个旧 Animation 组件、2 个文件里的 TextMesh、19 个 prefab 用的 Spine 运行时），不给马上要删的代码改名 → 目录和 namespace 作为一次串行的机械性改动 → 按子系统清理，同时并行做关卡烘焙和 `MethodCaller` 强类型化 → Reserialize All，删除 `[FormerlySerializedAs]` → 拆巨型类，按 I1 架构收拢全局状态。
- **namespace 放在大批改名之前**：6.7 只支持 C# 9，没有 file-scoped namespace，加 namespace 等于整个文件多缩进一层。先做完，之后的改名 PR 都在最终结构上进行，不会和它冲突。目录、namespace 映射和工具见[目录与 namespace](../architecture/2026-12-04-folders-and-namespaces.md)。`internal` 收紧留到拆 asmdef 时和 Modding API 一起定：只有一个程序集时，`internal` 和 `public` 没有区别。

## Alternatives considered

- **维持"向本类多数风格靠拢"** — 改动最少，每个类内部一致，也不碰序列化数据。但类与类之间仍然混用，104 个混用类按多数取舍后，整个仓库依然是两种风格；而且它不处理注释、namespace、局部变量和旧语法，这些才是最明显的反编译痕迹。
- **私有字段统一用 `_camelCase`** — 这是 .NET 运行时仓库和许多 Unity 项目的写法，与局部变量一眼可分。没选：Unity 自己的 C# 源码用 `m_` 和 `s_`，本 fork 新写的 `Desktop/`、`Modding/`、`SpineBake/` 也用 `m_`，现有 1768 个字段已经是 `m_`；Harmony 按参数名注入私有字段时要在字段名前加三个下划线，`_speed` 会变成 `____speed`，`m_speed` 是 `___m_speed`，前者难读也容易写错。维护者在 2026-12-03 选定 `m_`。
- **`MethodCaller` 改成 `UnityEvent`** — Inspector 支持好，Unity 原生。但 UnityEvent 在 YAML 里同样用字符串存方法名（`m_MethodName`），改名照样静默失效，名字即数据的问题没有消失。
- **先烘焙关卡，再改名** — 这样改名时不必再考虑 `.bytes`。但烘焙后关卡变成 prefab，改名又要给这些 prefab 加一轮 `[FormerlySerializedAs]`；先改名，烘焙器直接写新名字，只需要一次过渡。
- **`[FormerlySerializedAs]` 永久保留** — 最安全，资产永远能读旧键。但源码里会永远留着上千条只为历史存在的特性，与"看起来不像反编译"的目标相反；Reserialize All 之后它们已经没有用处，留下只会误导读者。

## Acceptance criteria

- `AGENTS.md` 的 Code style 一节和 `docs/plans/phase-h.md` 的 H3 一节写的是唯一规范，不再有"本类多数风格"。
- `tools/namecheck` 的风格检查和白名单已入库，`python3 -I tools/check.py` 在白名单变长时失败。
- 白名单清空：一方代码里没有不合规范的字段名、`num`/`flag` 局部变量、没有 namespace 的类型、MonoBehaviour 上的 public 可变字段，也没有 `[FormerlySerializedAs]` 和 `[LevelDataName]`。
- Reserialize All 之后，检查确认资产里没有旧键；删除 `[FormerlySerializedAs]` 的提交单独存在并记入 `.git-blame-ignore-revs`。
- 每个改名批次照常通过 token 证明、`compare_il.py --member-renames`、物理回放和 SaveCompat。

## Risks

- **改写后能编译但行为变化**：对 `UnityEngine.Object` 用 `?.`、`??`、`is null` 会绕过 Unity 的已销毁判断；public 字段改成 struct 类型的属性后，`Bounds.Encapsulate`、`Vector3.Normalize()`、`Set(...)` 只改副本；物理常量写成 `static readonly` 会改变 IL。风格检查必须拒绝前两种，常量一律用 `const`。
- **漏掉旧键**：Reserialize All 不会改写 Unity 没加载到的资产，也不改 `.anim` 曲线。删除 `[FormerlySerializedAs]` 之前必须有覆盖 prefab 覆盖项和曲线的检查，否则数据会静默丢失。
- **进行中的分支**：`refactor/h3-construction`、`refactor/h3-parts` 等分支按旧规则开工，需要按新规范调整，或者合并后由后续批次补齐。
- **Harmony 模组**：改名会让按旧名打的补丁失效。项目只有一个用户，不为此保留旧名。
- **工作量**：这比原来的 H3 大得多，序列化字段和 namespace 都要碰数据或全文件；靠按子系统分批和串行的机械性提交控制冲突。
