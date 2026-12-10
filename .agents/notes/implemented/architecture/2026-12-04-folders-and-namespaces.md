# Agent Note: 一方代码的目录与 namespace（H3 第 3 步）

Status: implemented

## Problem

[H3 统一命名](../../implemented/process/2026-12-03-h3-uniform-naming.md) 定下顺序：收尾进行中的迁移后，先做一次串行的机械性改动，把一方代码放进最终目录和 namespace，之后的子系统批次都在最终结构上进行。动手前的现状是：

- `Assets/Scripts/Assembly-CSharp/` 根目录 500 多个反编译文件全在全局 namespace；`CakeRace/` 8 个文件用 `CakeRace`，`Modding/` 已是 `RiseAndSwine.Modding`，`Messages/` 没有 namespace。一方代码和第三方代码（Spine、SharpJson、MentalTools、e2d）混在同一个目录树里。
- [modding 架构](../../proposed/architecture/2026-11-29-modding-architecture.md) I4 要拆成 `RiseAndSwine.Game`、`.Desktop`、`.Modding`、`.ThirdParty.*` 几个 asmdef。asmdef 按目录划分，目录不先分开，拆 asmdef 时还要再移一次文件。
- Unity 6.7 只有 C# 9：没有 file-scoped namespace，也没有 global using。加 namespace 要把整个文件缩进一层，每个文件都要补 `using`。
- 游戏的类型名和 Unity、.NET 的重名：`Sprite`、`GridLayout`、`Button`、`InputEvent`、`Tuple`。动手前全局类型优先于 `using` 导入的类型，所以不冲突；放进 namespace 后同时 `using` 两边就二义。
- 很多名字存在数据里（`AGENTS.md` "Names are data"）。namespace 和文件路径会不会被数据读到，必须逐项查清，不能凭印象。

## Decision

一方代码已经一次性放进最终目录和 namespace，之后的子系统批次都在这个结构上进行。`tools/format/namespaces/layout.json` 是这次改动唯一手写的输入，逐个列出 593 个 `Assets/Scripts/**/*.cs` 的 namespace 和目录；`NamespacePass` 用它把 593 个文件放进 21 个 namespace，移动其中 583 个，600 个类型换全名，改写 632 个文件。PR #299 以 merge commit `4bc23312f1cefabbbd368b0cb3d193f860cb6464` 合并，三个提交保持原哈希：

- 移动 `5bff5947bf5768f3983119fa45685574fd68a3ac`（1187 个文件：583 个脚本连 `.meta` 共 1166 个 100% 改名、20 个新目录 `.meta`、删 7 个空目录 `.meta`；git 把其中 6 对目录 `.meta` 认成改名，所以是 1187 而不是 1193）。这一步单独提交，`git log --follow` 和 `git blame` 能跟过改名。
- 改写 `546b550a21874f0ae275f3c757067c964296b587`（1045 个文件：632 个 C#、406 个资源，加风格基线、`tools/ci/local-unity-check.sh` 和 5 个带路径的工具输入）。
- `.git-blame-ignore-revs` `a17f834ff7cb935c9fa93629e177b77c7003f0d9` 把改写提交排除出 blame。

同一个 PR 里随后的 `6a725a32ffbc4421b6d8af8a33706844d996fddd` 修正了重烘报告对字符串的计数，见 Consequences。

## 目录与 namespace

pass 之后的布局：21 个 namespace、593 个文件，其中 583 个移动，10 个 pass 前已在最终位置。

| namespace | 目录 | 文件数 | 内容 |
|---|---|---|---|
| `RiseAndSwine.Core` | `Assets/Scripts/Game/Core` | 59 | 启动、全局管理器、事件、工具类、`GamePhysics`、`PhysicsReplay`、`PhysicsTrace`、`LevelDataNameAttribute`、触控板输入（原 `Desktop/TrackpadInput.cs`） |
| `RiseAndSwine.Audio` | `Game/Audio` | 13 | 音频，含原 `Desktop/AudioOutput.cs`、`SilentAudioWatcher.cs` |
| `RiseAndSwine.Cameras` | `Game/Cameras` | 6 | 相机 |
| `RiseAndSwine.CakeRace` | `Game/CakeRace` | 24 | 蛋糕赛，含原 `CakeRace` namespace |
| `RiseAndSwine.Construction` | `Game/Construction` | 21 | 搭建界面、`Contraption` |
| `RiseAndSwine.Parts` | `Game/Parts` | 57 | `BasePart` 及全部零件 |
| `RiseAndSwine.Levels` | `Game/Levels` | 65 | 关卡加载（`ObjectDeserializer`、`LevelLoader`、`BakedLevel`、`BakedLevelLoader`）、模式、挑战、关卡物件 |
| `RiseAndSwine.Saves` | `Game/Saves` | 10 | 存档与设置 |
| `RiseAndSwine.Rewards` | `Game/Rewards` | 49 | 宝箱、转盘、每日挑战、奖励 |
| `RiseAndSwine.Store` | `Game/Store` | 27 | 商店、定制、货币 |
| `RiseAndSwine.Menus` | `Game/Menus` | 72 | 菜单、选关、教程、HUD 页面、桌面设置面板（原 `Desktop/DesktopSettingsPanel.cs`，和 `SettingsPopup` 一起） |
| `RiseAndSwine.Ui` | `Game/Ui` | 67 | 通用控件、布局、精灵与文字系统，含 `Ui/`、`WorldText/`、手势翻页（原 `Desktop/TrackpadSwipe.cs`，和 `ScrollPager` 一起） |
| `RiseAndSwine.Localization` | `Game/Localization` | 8 | 本地化 |
| `RiseAndSwine.Online` | `Game/Online` | 18 | PlayFab、排行榜、网络 |
| `RiseAndSwine.Presentation` | `Game/Presentation` | 50 | 灯光、云和视差、粒子、动画辅助、URP 引导和 RCAS（原 `Desktop/` 里的渲染文件） |
| `RiseAndSwine.SpineBake` | `Game/SpineBake` | 13 | 烘焙后的 Spine 播放 |
| `RiseAndSwine.TestSupport` | `Game/TestSupport` | 13 | 编进 Assembly-CSharp 的测试支撑 |
| `RiseAndSwine.Replay` | `Game/Replay` | 10 | SimHost、回放夹具与关卡场景快照（`Replay/`，已在这个 namespace） |
| `RiseAndSwine.Desktop` | `Assets/Scripts/Desktop` | 1 | 截图（`ScreenshotCapture.cs`） |
| `RiseAndSwine.Messages` | `Assets/Scripts/Messages`（pass 前已在最终位置） | 3 | 已有 asmdef |
| `RiseAndSwine.Modding` | `Assets/Scripts/Modding`（pass 前已在最终位置） | 7 | 已有 asmdef 和 namespace |

- **与 I4 对齐**：`Assets/Scripts/Game/` 将来加 `RiseAndSwine.Game.asmdef`，`Assets/Scripts/Desktop/` 加 `RiseAndSwine.Desktop.asmdef`；`Messages`、`Modding` 已有。第三方代码原地不动，仍在 `Assets/Scripts/Assembly-CSharp/`，届时在 `Spine/`（SharpJson 用 `.asmref` 并入）、`MentalTools/` 和根目录（e2d）各加一个 asmdef。拆分本身只增加 `.asmdef`/`.asmref`，不再移文件。拆分前仍要先切断 phase-h "Assembly dependency cuts" 里的循环依赖；这一步只改了 `layout.json` 的放置，没有动 asmdef。环边的完整清单和切法见[程序集拆分](../../proposed/architecture/2026-12-05-assembly-split.md)。
- **Desktop 只放真正的桌面代码**：按 phase-h 依赖切分表，滚动翻页、显示度量、图形设置、URP 引导和 RCAS 也被移动端用到，放进 Game。H4d 的 assembly-split 设计（#291）又确认 `TrackpadInput`、`TrackpadSwipe` 和 `DesktopSettingsPanel` 每个平台都用：`TrackpadInput` 进 `Core`（和 `InputManager` 一起）、`TrackpadSwipe` 进 `Ui`（和 `ScrollPager` 一起）、`DesktopSettingsPanel` 进 `Menus`（和 `SettingsPopup` 一起），`layout.json` 已按此放置。pass 之后 `Game` 不再引用 `Desktop`：`GameTime` 自己持有 `CapturePinRealtime`，由 `ScreenshotCapture` 写（#292）。
- **namespace 段名不能和可见类型同名**：在 `RiseAndSwine.*` 里，简单名先找到同名 namespace，再找 `using` 导入的类型。所以用 `Cameras`（不是 `Camera`）、`Store`（游戏有 `Shop` 类）、`Saves`（`UnityEditor.Progress` 存在）。工具检查每个段名。
- **`internal` 不在这一步动**，与 asmdef 拆分和 Modding API 一起定。
- **`Replay/` 保持 `RiseAndSwine.Replay`，目录 `Game/Replay`**：SimHost 的 8 个文件（#179）在风格检查之后才合并，风格基线不给新文件 `global-type` 额度，所以 #270 先把它们放进这个 namespace，调用方补了 `using`，测试按 `"RiseAndSwine.Replay.ReplayFixture, Assembly-CSharp"` 找类型；#278/#280 之后加的 `LevelSceneSnapshot.cs` 和 `ReplayJobWorkers.cs` 也声明了这个 namespace，pass 只移目录，共 10 个文件。它是一个独立的子系统（Editor 回放、离线 Linux 包里的播放器都启动它），不是只给测试用的支撑，放进 `TestSupport` 不合适；段名 `Replay` 不和任何可见类型同名（工具检查过）。保持原 namespace，pass 不改它的类型全名，#270 写下的字符串和 using 都不用再动。`PhysicsReplay`、`PhysicsTrace` 是 Editor 里驱动回放的入口，按原审阅留在 `Core`。

## 重名类型

一律不改类型名：类型短名本身是数据（关卡 `.bytes` 和 `MethodCaller` 按短名找组件，`ComponentHelper` 按 `Type.Name` 建表）。工具编译改写结果，对每个绑定变了的名字按顺序补救：

- **非泛型类型 → 文件头加 using 别名**：`using Sprite = RiseAndSwine.Ui.Sprite;`（15 个文件）、`GridLayout`（7）、`InputEvent`（1）、`Button`（1）。别名只加在真的二义的文件里。
- **泛型类型 → 在使用处写出 namespace**：`Tuple<,>` 与 `System.Tuple<,>` 二义，别名不能指向开放泛型，写成 `RiseAndSwine.Core.Tuple<...>`（2 个文件 44 处）。
- **`global::Sprite`** 写成 `global::RiseAndSwine.Ui.Sprite`（3 个文件 4 处）。
- 外层 namespace 遮住了 `using` 导入的类型时，文件头的别名救不回来，工具拒绝，只能换 namespace 或手工改。这次没有遇到。

## 工具与证明

`tools/format/NamespacePass`（`apply`、`audit`、`--self-test`），沿用其他 format 工具的做法：

- 从 compile-input snapshot 读 Unity 的编译输入，在 Editor、macOS IL2CPP、iOS IL2CPP 三个配置里各编译一次。按语义模型补 `using`（类型简单名、扩展方法、attribute、cref）；三个配置都不编译的 `#if` 分支按标识符保守补。
- 包 namespace 时只给非空行加一层缩进，跳过多行字符串内部的行和第 0 列的预处理指令；文件整体包在 `#if UNITY_EDITOR` 里时，namespace 放在 `#if` 里面。BOM、行尾原样保留。
- `TextProof` 独立核对每个文件：token 序列除了新增的 using、namespace 外壳、改名的 namespace 和插入的限定外完全不变，注释、指令和非活动代码只允许行首空白变化，行尾不变。
- 编译后要求：三个配置都没有错误；每个文件每类警告不增加；所有程序集所有文件里的每个简单名，在改写前后绑定到同一个实体（旧名按映射换成新名后比较）。第三方文件需要改动时拒绝。
- 测试程序集不能引用 Assembly-CSharp，只能用 `Type.GetType("PhysicsReplay, Assembly-CSharp")` 这类字符串找类型。工具把这种形式、且指向被移动类型的字符串字面量改成新全名。
- `--write --commit-moves` 先单独提交纯 `git mv`（含 `.meta`、新目录的 `.meta`、删空目录的 `.meta`），Git 记为无改动的重命名，`git log --follow` 和 `git blame` 能跟过去；改写是下一个提交，记入 `.git-blame-ignore-revs`。
- `compare_il.py --namespace-map`：head 用移动后的路径编译，按 Unity 的规则排序源文件；`SourceProof il --namespace-map` 把 base 的被移动类型按新全名比较（签名、操作数、attribute、`typeof`、显式接口实现的成员名、`StubBodyIfTypeNotInstantiated` 的类型名字符串、`"Type, Assembly"` 字符串）。Unity 生成的两张表解码后比较：MonoScript 表（源文件路径和每个文件的类型）和 6.7 的 `TypeManagerV2` 工厂注册表（`*__SFR`，方法名是类型全名的哈希，注册按类型定义顺序分块调用）。为工厂和注册方法按"做什么、对哪个类型"命名，注册调用合成一个排序列表比较。顶层类型、assembly 引用按名字排序比较。传给 `[CallerFilePath]`/`[CallerLineNumber]` 的常量不比较，只计数（URP RenderGraph 的调试信息，这次 4 处）。

资源里的类型名由 `namespace_pass.py` 结构化改写：用 `tools/analysis/unity_yaml.py` 解析每个含 `Assembly-CSharp::`、`typeName:` 或 `asm: ` 的 YAML 资源，只改 MonoBehaviour 文档里 (1) 顶层 `m_EditorClassIdentifier` 是被移动类型旧全名、且 `m_Script` 的 GUID 正是那个类型被移动后的脚本的；(2) `m_parameters` 列表项里的 `typeName` 是被移动类型（含嵌套类型 `A+B`）的。每处先核对该行恰好是解析出的 `键: 值` 再替换值，其余字节（BOM、行尾）不动；遇到 `asm:` 是一方程序集的 managed reference 则拒绝。正式执行改了 406 个文件 3658 个标识符和 65 个 `typeName`，核对阶段再解析一遍，要求旧名一处不剩。

`tools/format/namespace_pass.py` 是这一整套的入口：预检、找或建 snapshot、构建工具、做三个提交，然后核对风格基线、旧路径和旧名、MethodCaller 清单、`compile-check.py`、`check.py`、6 个 C# 工具自测和 IL 证明；最后一行是 `The pass is committed and verified.`。`methodcaller_inventory.py --strict --summary` 在 pass 前后各跑一次，一方类型按 C# 索引解析到同一个声明再比（`same_type`），其余仍按规范化文本，除移动的路径外必须完全相同。它不支持在失败的分支上继续：失败时 `git reset --hard <base>`（第一行打印 Base），修好再跑，不要在半成品上重跑。

## 名字即数据审计

`NamespacePass audit` 用语义模型扫代码，用 namecheck 的 Unity YAML 和关卡数据读取器扫数据，用 XML 解析 UXML 和 link.xml，在其他文本文件里找移动文件的确切路径。审计结论：

| 位置 | 风险 | 处理 |
|---|---|---|
| 关卡 `.bytes`：存组件类名，有的带 namespace 前缀 | `ObjectDeserializer` 去掉最后一个 `.` 之前的部分，用 `GetComponent(string)`，找不到再用 `ComponentHelper`（按 `Type.Name`） | 安全；P4（#239 的 `ComponentLookupTests`）在 Unity 里证明 `GetComponent(string)` 只比类名。不存类型全名和程序集 |
| `MethodCaller.m_targetComponent` 等 YAML 里的组件名（83 组） | 同样走 `GetComponent(string)` | 同上，P4 |
| `MethodCaller`、`EventSender` 参数的 `typeName`（`m_parameters` 里 65 处：`UIEvent+Type` 56、`URLManager+LinkType` 6、`LevelManager+GameState` 2、`LootCrateType` 1） | 存 `Type.FullName`，运行时只写不读（`GetParameters` 用反射结果覆盖） | 读不到，但为了和代码写出的值一致，pass 改成新全名；不加 `[MovedFrom]` |
| 脚本绑定（MonoScript） | prefab、场景、资产按 GUID 引用脚本 | 工具连 `.meta` 一起 `git mv`；类名与文件名不变，安全 |
| `.anim` 曲线 | 3 个 MonoBehaviour 曲线绑定都按脚本 GUID | 安全；字段路径不变 |
| `m_EditorClassIdentifier`（一方类型 3658 处，406 个文件：`SpineBakedRenderer` 1664、`WorldTextLayout` 1235、`BakedLevel` 277、`CameraPreview` 277、`SpineCompactPlayback` 126、`SpineCompactSpecialBone` 69、`SpineCompactBoneOverride` 5、`SpineCompactLootCrate` 4、`RcasRendererFeature` 1；其余约 1.3 万处是空串） | 文本是 `Assembly::Namespace.Class`；脚本按 GUID 绑定，加载不读它，但 Unity 6 每次保存都按当前全名重写，重新烘焙关卡会写出新全名，按字节比较的烘焙检查就会失败 | pass 结构化改写成新全名（见"工具与证明"）；不加 `[MovedFrom]`，它只管 managed reference。重烘 277 关 prefab 逐字节不变；报告的计数由 `6a725a32f` 改成字符串整体比较 |
| `SerializeReference`（YAML 49 处） | 全是包里的类型，代码里没有一方 `[SerializeReference]` | 安全；`namespace_pass.py` 若发现 `asm:` 是一方程序集的 managed reference 就拒绝，那时要先给类型加 `[MovedFrom]` |
| AssetBundle、播放器数据 | 构建时写入 MonoScript 的类名、namespace、程序集 | 每次构建都重建，安全；本地旧 bundle 必须重建 |
| 存档 | `XmlSerializer`（3 处）只写 `Type.Name` 或 `[XmlRoot]` 名；没有 `BinaryFormatter`；存档键用枚举成员名和常量 | 安全 |
| link.xml | 只有 `Assembly-CSharp preserve="all"` | 安全；asmdef 拆分时要加新程序集 |
| UXML | 只有 UnityEngine.UIElements 元素 | 安全 |
| `Type.GetType("X, Assembly-CSharp")` 字面量（38 个文件 78 处） | 改 namespace 后运行时返回 null | 工具改写字面量，IL 证明按映射核对 |
| `Type.GetType(name + ", Assembly-CSharp")`（2 处测试） | 名字运行时拼出，工具改不了 | P5（#239）已改成按短名找类型 |
| `Type.FullName`/`ToString()` 读取（15 处） | 日志、测试消息、`WorldTextConverter` 的转换记录 | 安全或随迁移收尾 |
| `[RuntimeInitializeOnLoadMethod]`（12 个） | 同一加载阶段的执行顺序 Unity 不保证，可能随类名或类型顺序变 | P6 已核对 12 个（加 #179 的 2 个），没有同一加载类型内的依赖 |
| `ComponentHelper` 遍历 `GetTypes()` | 同一短名先到先得；只有测试支撑里的嵌套 `Runner` 重名，关卡数据不用 | 安全 |
| namecheck | 按路径限定范围、按全局元数据名找 attribute 和枚举、快照和白名单写类型全名 | P1（#240）已改成按类型或 `first_party_files.py` 找，`LevelDataNameAttribute`、`BasePart.PartType`、`BakedLevel.EngineMember` 等按不带 namespace 的名字找；pass 之后 `check.py` 仍通过 |
| 文档、notes、`tools/format/renames/*.json` 里的路径 | 链接过期 | 历史记录，不改（本 note 的入站链接在迁移时已改到新路径） |

## 前置条件

pass 是串行的机械改动，只有在下面这些都成立后才能一次跑完。它们都已落地：

- **namecheck 不依赖位置（P1，#240）**：路径范围按类型或 `first_party_files.py` 找，`LevelDataNameAttribute`、`BasePart.PartType`、`BakedLevel.EngineMember` 等按源码里的类型找，`expected/*.txt`、`reflection-sites.txt`、`known-unresolved.txt` 写不带 namespace 的名字，`known-legacy-animation-code.txt` 按类型而不是路径；自测 fixture 按类型找文件。
- **`InputManager.cs` 转 LF（P2，#239）**：删掉 `.gitattributes` 里按路径设 `cr-at-eol` 的那一行，移动后 `git diff --check` 才不会报 58 行。
- **Spine 运行时删除（P3，#235）**：pass 不再需要 `--allow-third-party`。
- **`GetComponent(string)` 只比类名（P4，#239）**：`NameGuards` 的探针在 Unity 里证明带 namespace 的组件仍能被短名找到；关卡数据和 `MethodCaller` 依赖这一点。
- **cutover 测试不再拼程序集限定名（P5，#239）**：两个测试改成在同一个测试程序集里按短名找类型。
- **`[RuntimeInitializeOnLoadMethod]` 的顺序审过（P6）**：12 个一方方法加 #179 的 2 个逐个核对，没有同一加载阶段内的依赖，不需要合并入口。
- **compile-input snapshot（P7）**：pass 先用 HEAD 自己的，或第一父历史里包、设置、asmdef 和 C# 文件列表都相同的那个；再没有就从集成 worktree 只读地建一个。正式执行用的是 `79d16f0b`（rev `51153ab9`，22 个程序集，含 player DAG）。
- **风格基线随路径迁移（P8，#230）**：NameCheck 的基线棘轮按 `git diff -M` 的改名（内容改动太大时按 `.cs.meta` 的改名）把 base 的基线搬到新路径；pass 用 `--write-style-baseline --style-base <base>` 重新生成，只许写 base 已允许的数。

另外两项在准备阶段确认：`layout.json` 补上 #278/#280 新加的两个 `Replay/` 文件（提交 `16b8e7a6`，593 个条目）；#292（C2）必须先合并，否则 `GameTime` 对 `ScreenshotCapture.PinRealtime` 的引用会让 pass 在发行播放器里引用一个只在 Editor/Development Build 存在的 namespace，pass 拒绝。这个顺序是 dry run 发现的。

## 正式执行与验证

2026-12-06 在 `chore/namespace-pass`（从 `origin/main` `51153ab99`，#280 的合并）上执行，没有打开 Unity：

- **准备**：`origin/main` 上 `check.py` 通过。`layout.json` 与跟踪的脚本逐一对比：626 个 `Assets/Scripts/**/*.cs` 里只缺 `LevelSceneSnapshot.cs` 和 `Replay/ReplayJobWorkers.cs`，其余 33 个是不放置的 MentalTools/e2d 第三方文件；两个文件加进 `RiseAndSwine.Replay`（提交 `16b8e7a6`，现在 593 个条目）。compile-input snapshot `79d16f0b`（rev `51153ab9`，22 个程序集，含 player DAG）。
- **NamespacePass**：593 个文件放进 21 个 namespace，移动 583 个，600 个类型换全名，改写 632 个文件；1283 个 using、24 个别名（`Sprite` 15、`GridLayout` 7、`Button` 1、`InputEvent` 1，后两个都在 `ScreenshotCapture.cs`）、48 处限定（第 1 轮共加 72 处别名或限定）、38 个文件里 78 个 `"Type, Assembly-CSharp"` 字面量；三个配置 37 秒，0 个问题，不需要 `--allow-third-party`。
- **三个提交**：移动 `5bff5947`（1187 个文件：583 个脚本连 `.meta` 共 1166 个 100% 改名，20 个新目录 `.meta`，删 7 个空目录 `.meta`；git 把其中 6 对目录 `.meta` 认成 77% 相似的改名，GUID 不同）；改写 `546b550a`（1045 个文件：632 个 C#，406 个资源里 3658 个 `m_EditorClassIdentifier` 和 65 个 `typeName`，加风格基线、`local-unity-check.sh` 和 5 个带路径的工具输入：`methodcaller-inventory.txt`、`affected.py`、`level-bake-inputs.txt`、`test_affected.py`、`rs_sim.py`）；`.git-blame-ignore-revs` `a17f834f`。
- **风格基线**：`global-type` 1014 → 126（剩下的都在 `Assets/Editor` 和 `Assets/Tests`，layout 只放置 `Assets/Scripts`），其余（`decompiler-local` 702、`event-name` 20、`field-name` 3600、`magic-number` 3484、`method-name` 14、`missing-summary` 880、`property-name` 34、`public-unity-field` 994、`type-name` 13）不变；逐文件逐类别核对通过。
- **证明**：`compile-check.py` 无错误（25/25）；`check.py` 通过；6 个 C# 工具自测通过（NameCheck 120 处故意破坏全部发现）；IL 证明 28 个程序集（Editor 22 个，macOS、iOS IL2CPP 各 3 个）全部相同，`Assembly-CSharp` 在 Editor 里 589 个、IL2CPP 里 574 个类型按新名比较。最后一行 `The pass is committed and verified.`。
- **本机 Unity 检查**：没有在分支上手动跑 `local-unity-check.sh`，而是把 `<pr> own` 加进合并队列，让队列在编辑器锁内用这个 PR 自己的 `tools/ci` 脚本跑（`EVAL_SITES` 和 `affected.py` 要用新路径的那份）；`needs-review` 标签让它跑完也不合并。
- **重烘**：277 个烘焙 prefab 逐字节不变；277 份 `.bake.md` 报告都多了 41 个属性，因为 `BakedLevel` 和 `CameraPreview` 的 `m_EditorClassIdentifier` 分别长了 `RiseAndSwine.Levels.`（20 个字符）和 `RiseAndSwine.Cameras.`（21 个）。`6a725a32f` 不再进入字符串的每个字符，改按 `stringValue` 整体比较，计数不再跟类型全名走，所有报告的计数一次性改小并重新提交；没有直接接受 +41，因为下一次改名会让重烘检查再次失败。

## 工具拒绝的情况

工具不改写的就拒绝。规则是：

- 三个配置都不编译的 `#if` 分支（Android、WebGL 等）里以任何形式提到被移动的类型或改名的 namespace：简单名、省略 `Attribute` 的 attribute 写法、`global::` 后、改名 namespace 加点之后、`"Type, Assembly"` 字符串。没有编译器看这些代码，改写无法证明。点号后的成员（`string.Empty`）不算。
- `using static` 或别名的目标是被移动的类型或改名的 namespace。
- `"Type, Assembly"` 字符串除了 `Type.GetType`/`Assembly.GetType` 的名字参数（直接，或经只在那里使用的常量）之外还有别的用途，或者含转义。`GetType` 读的不带程序集的 `"Type"` 也一起改写。
- 移动全有或全无：先确认每个文件和 `.meta` 都已跟踪、目标和目标 `.meta` 都不存在，任何一步失败就逆序撤销；`--commit-moves` 只提交移动涉及的路径，暂存区有别的改动时拒绝开始。`#define`/`#undef` 保持在文件最前。

正式执行时这些拒绝没有触发。准备阶段触发过一次：#274 在 `PhysicsReplay.BeginBatch` 加过一个只在 `RS_PLAYER_REPLAY` 下编译的 `#if !UNITY_EDITOR` 块，块里调用了之后随 `Desktop/` 移动的 `SilentAudioWatcher`；pass 检查的三个配置都不定义 `RS_PLAYER_REPLAY`，看不到这段代码，于是按上面第一条拒绝（#290 删掉了这个多余的调用）。遇到拒绝时先看 `file:line` 和提到的名字，确认包含它的 `#if` 在哪个配置下真正编译（例如 `RS_PLAYER_REPLAY` 的严格回放 player），在那个配置下编译并证明行为不变，再把分支改成不引用被移动的类型。不要为了让 pass 通过而放宽拒绝规则或加白名单。

## 12-09 补：Tests 和 Editor 剩下的全局类型

H3f 只覆盖 `Assets/Scripts`，`Assets/Tests` 和 `Assets/Editor` 留下 126 个 `global-type`（96 个文件）。这次用同一个工具补上其中能做的部分。

- **工具**：`NamespacePass apply --partial`：layout 只放它列出的文件，其余文件原地不动（只在需要时加 using），不再要求 layout 覆盖 `Assets/Scripts` 的全部文件。另一处放宽：layout 不放置、只需要加 using 的文件，即使同时有 namespace 内外的类型（`GoalAreaPlaybackTests`、`PhysicsReplayTests`）也可以加；需要包进 namespace 的文件仍然拒绝。using 对两部分都生效，绑定证明照常覆盖。三个配置都不编译的分支提到被移动类型时仍然拒绝，没有放宽。
- **namespace**：目录里已有文件用的 namespace 就沿用（`RiseAndSwine.AnimationTests`、`RiseAndSwine.Tests.NameGuards`(.Probes)、`RiseAndSwine.Tests.PlayModeSmoke`、`RiseAndSwine.SaveCompatTests`）；其余用 asmdef 名（`RiseAndSwine.AnimationEditorTests`、`RiseAndSwine.LevelDataTests`、`RiseAndSwine.MessageTests`、`RiseAndSwine.Tests.Rendering`）。asmdef 名的最后一段恰好是类名（`AppConfigTests`、`BuildConfigurationTests`、`CakeRaceReplayTests`、`LevelBakeTests`），`Tests.WorldText` 的 `WorldText` 又是 `RiseAndSwine.Ui.WorldText`，工具按“段名不能是可见类型名”拒绝，这几个放进 `RiseAndSwine.Tests`。Editor 代码统一放进已有的 `RiseAndSwine.EditorTools`。layout 记在 `tools/format/namespaces/layout-tests-editor.json`。
- **这次不做的 30 行**：开着的 PR 改的 16 个文件；被开着 PR 的文件按名字引用的类型（`LevelBakeReport`、`StableFileIds`、`WorldTextSettings`、`GameTypeByName`、`SaveCompatFixture`，以及 `CutoverScreenSmokeTestSupport` 用 `Type.GetType` 字符串找的 `SpineCompactReferencesTests`），否则那些文件要加 using 或改字符串；整个文件包在 `#if UNITY_ANDROID/IOS/STANDALONE_LINUX/WEBGL/STANDALONE_WIN` 里的五个平台构建脚本，以及它们未编译代码里引用的 `ReleaseBuildSteps`（三个配置都看不到这些文件，无法证明）；namespace 内外都有类型的 `GoalAreaPlaybackTests`、`PhysicsReplayTests`（`GoalAreaPlaybackTests` 后来移进了冒烟程序集，见下面“测试顺序”）。等开着的 PR 合并后可以用同一个 layout 方式补。
- **名字即数据审计**：按每个被移动类型的短名搜全仓非 C# 文件和 C# 字符串，需要改的只有这些：`.github/scripts/unity-macos.sh` 的 `-executeMethod MacReleaseBuild.Build`（改成全名）；`tools/ci/local-unity-check.sh` 按全名过滤和比对的 `LevelBakeTests.RebakingEveryLevelChangesNoFile`（`named_test_passed` 比较 `fullName`，带 namespace）；`tools/screenshots/capture.py` 发给 Editor 的 `CaptureInEditor.Start`，README 里的 `CaptureBuild.BuildTo`，以及几个源码注释里的 `script eval`/`-executeMethod` 示例。没有资产引用被移动的脚本（GUID 和 `m_EditorClassIdentifier` 都查过），Linux CI 的 `-executeMethod`（`LinuxPlayerBuild`、`WindowsPlayerBuild`、`AndroidPlayerBuild`、`WebPlayerBuild`）和 `MacReplayBuild` 都没动。`Type.GetType` 字符串由工具改写。`tools/namecheck/expected/player-defines.txt` 和 `reflection-sites.txt` 按短名记录，不变。
- **证明工具的三个缺口**：H3f 只动了 `Assembly-CSharp(-Editor)`，测试程序集暴露了 `--namespace-map` 没覆盖的生成代码：注册键里程序集名的 `.` 写成 `__`（`RiseAndSwine__MessageTests____…`），之前只换了 `-`；类型少的程序集由 `Register` 直接按类型全名顺序调用注册，namespace 一改顺序就变；MonoScript 表超过 127 字节时数组长度从 `ldc.i4.s` 变成 `ldc.i4`，后面的偏移整体后移。三处都按“只是生成代码的记账”规范化（前缀映射、`Register` 里的注册调用原地按名字排序、清空长度后重算偏移），各有自测，且确认去掉修正后自测失败。GPT 审阅（#489）找到三个过宽之处，已收紧并各加反例自测：注册调用只在是一段直线代码（中间没有分支目标或异常边界）时才排序，否则按原顺序比较；数组分配长度必须等于数据长度才清空，否则报问题；注册键只在恰好是该方法注册的类型的键、且该类型确实移动时才改写，不再按前缀匹配（`Probe__Child` 不是 `Probe` 的嵌套类型）。复查又补了一处：只改写实际作为键参数传给 `RegisterFactory`/`RegisterType` 的那个字符串（沿求值栈追到它的 `ldstr`），注册方法里存进字段的同形字符串按原样比较。第三轮：只认 Unity 生成器实际调用的两个签名 `RegisterFactory(RuntimeTypeHandle, string, IntPtr, int)` 和 `RegisterType(RuntimeTypeHandle, string, int)` 的第 2 个参数，且这个 `ldstr` 除了键参数没有别的去处（`dup` 给字段赋值也算别的去处）时才改写；其他重载和多处使用的字符串都按原样比较，不再继续建模。
- **验证**：`NamespacePass --self-test`（新增 `--partial` 的两例）、`SourceProof self-test`（新增三例）、`compile-check.py`（48/48）、`check.py`；`compare_il.py --player-dag 200000P --namespace-map` 对改写前（叠在 #482 的摘要之上，`852c2b87`）→ 改写提交，36 个程序集在 editor、macos-il2cpp、ios-il2cpp 下全部相同。
- **测试顺序（12-10）**：Test Runner 按全名排序执行测试，加 namespace 会改变同一程序集里测试的先后。`AuthoredEventPlaybackTests` 进了 `RiseAndSwine.AnimationTests` 之后，排到了仍是全局类型的 `GoalAreaPlaybackTests` 后面。后者从开屏启动真实游戏，结束时按冒烟测试的惯例让游戏继续运行，`GameManager` 留在 DontDestroyOnLoad 里。`StarLevelTransitionLoadLevelFiresAtTheAuthoredTime` 直接调用真实的 `LoadLevel` 来确认它会设置 `m_loading`，原本靠“没有 `GameManager`、调用抛异常”收场；这时它真的加载了 `LevelStub`，测试对象随场景切换被销毁，片段事件没有触发（main 上它排在 GoalArea 前面，所以一直通过）。修法：把 `GoalAreaPlaybackTests` 移进 `RiseAndSwine.PlayModeSmokeTests` 程序集（namespace `RiseAndSwine.Tests.PlayModeSmoke`，改用共用的 `PlayModeSmokeAutomationSetup`，删掉它自己的 `GoalAreaAutomationSetup`）。那个程序集的测试本来就共享一个跑着游戏的 Play 会话，动画程序集里只剩不启动游戏的隔离测试。StarLevel 测试开头断言场景里没有 `GameManager`，以后再有启动游戏的测试排到它前面，失败信息会直接说明原因。不选的做法：GoalArea 收尾时拆掉整个游戏，要销毁 DontDestroyOnLoad 里的各个单例，游戏代码的 `OnDestroy` 没按这种情况写，风险大，也无法在不开 Unity 的情况下验证；固定测试顺序，或者把 GoalArea 也包进 namespace 让它重新排到后面，顺序依赖仍然在，只是又被藏起来了。

## Alternatives considered

- **只加 namespace，不移目录** — 改动小，目录结构维持现状。但 I4 拆 asmdef 必须按目录分开，到时还要移一次 583 个文件，再和所有进行中的分支冲突一次；一次做完，以后的批次都在最终位置上。
- **按子系统分批加 namespace（H4 表里原来的写法）** — 每批 PR 小，可以和其他工作并行。但每批都要给全仓引用它的文件补 using、处理别名，一个文件会被几批反复改；H3 统一命名已决定做成一次串行的机械性改动，改写由工具产出、由 IL 证明核对，审阅成本不随文件数增长。
- **给重名类型改名（`Sprite` → `GameSprite`）** — 根除二义，不需要别名。但类型短名是数据：关卡数据、`MethodCaller`、`ComponentHelper` 按短名找组件，改名要同时迁移 `.bytes` 和 prefab；这属于数据迁移，不属于机械性改动。以后可以在关卡烘焙之后单独做。
- **处处写全名，不用别名** — 规则更简单。但 `Sprite` 在 15 个文件里出现几百次，写全名严重损害可读性；别名一行就让文件里的写法保持原样。泛型类型做不了别名，才退到写全名。
- **namespace 用 `RiseAndSwine.Game.Parts` 这类三段式** — 和程序集名一致。但 modding 架构已经写定 `RiseAndSwine.Parts`、`.Levels`、`.Ui`，模组作者看到的名字更短；程序集和 namespace 不必一一对应。
- **第三方代码一起移到 `Assets/Scripts/ThirdParty/`** — 目录名更准确，`Assembly-CSharp/` 这个名字不再误导。但要求是第三方代码不动；纯移动可以等 asmdef 拆分时再单独决定，不影响这一步。
- **把 using 放进 namespace 里面** — 一些代码风格这样写。Unity 和本仓库现有文件都放在文件头；放进去还会改变名字查找顺序，增加二义的情况。

## Consequences

- **收益**：一方代码全部在最终目录和 namespace；`global-type` 1014 → 126，其余风格类别不变；asmdef 拆分只增加 `.asmdef`/`.asmref`，不再移动文件。25/25 编译、`check.py`、6 个工具自测和 28 个程序集的 IL 证明都通过，277 个烘焙 prefab 逐字节不变，说明这次机械改动没有改变行为。
- **代价**：改写提交碰了 1045 个文件，所有还在改 C# 的分支必须先暂停，合并后各自在新结构上 rebase；`git blame` 依赖 `a17f834f` 才能跳过改写提交。docs 和 notes 里旧的源码路径按历史保留，只有本 note 的入站链接在迁移时改成了新路径。
- **已知上限：类型定义顺序**：IL 证明不比较工厂注册的调用顺序、`[CallerFilePath]`/`[CallerLineNumber]` 常量和类型定义顺序；后两项在证明输出里计数，`[RuntimeInitializeOnLoadMethod]` 的顺序由 P6 核对（12 个加 #179 的 2 个，没有同一加载阶段内的依赖）。以后依赖 `GetTypes()` 顺序的代码要先核对这个前提。
- **报告曾随类型名漂移**：277 份烘焙报告每关多 41 个属性（`m_EditorClassIdentifier` 变长），`6a725a32f` 把字符串按整体比较后修好，报告计数不再跟类型全名走；直接接受 +41 会让下一次改名再次失败。
- **`layout.json` 是这次 pass 的输入和记录**，不是新文件的常驻清单：pass 之后新增的一方文件按目录规则放置，不再需要（也没有检查要求）加进 `layout.json`。
