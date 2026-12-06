# Agent Note: 一方代码的目录与 namespace（H3 第 3 步）

Status: proposed

## Problem

[H3 统一命名](../../implemented/process/2026-12-03-h3-uniform-naming.md)定下顺序：收尾进行中的迁移后，先做一次串行的机械性改动，把一方代码放进最终目录和 namespace，之后的子系统批次都在最终结构上进行。现状是：

- `Assets/Scripts/Assembly-CSharp/` 根目录 500 多个反编译文件全在全局 namespace；`CakeRace/` 8 个文件用 `CakeRace`，`Modding/` 已是 `RiseAndSwine.Modding`，`Messages/` 没有 namespace。一方代码和第三方代码（Spine、SharpJson、MentalTools、e2d）混在同一个目录树里。
- [modding 架构](2026-11-29-modding-architecture.md) I4 要拆成 `RiseAndSwine.Game`、`.Desktop`、`.Modding`、`.ThirdParty.*` 几个 asmdef。asmdef 按目录划分，目录不先分开，拆 asmdef 时还要再移一次文件。
- Unity 6.7 只有 C# 9：没有 file-scoped namespace，也没有 global using。加 namespace 要把整个文件缩进一层，每个文件都要补 `using`。
- 游戏的类型名和 Unity、.NET 的重名：`Sprite`、`GridLayout`、`Button`、`InputEvent`、`Tuple`。今天全局类型优先于 `using` 导入的类型，所以不冲突；放进 namespace 后同时 `using` 两边就二义。
- 很多名字存在数据里（`AGENTS.md` "Names are data"）。namespace 和文件路径会不会被数据读到，要逐项查清，不能凭印象。

## Proposal

### 目录与 namespace

全部由 `tools/format/namespaces/layout.json` 决定（逐个文件列出，591 个），这是这一步唯一手写的输入：

| namespace | 目录 | 文件数 | 内容 |
|---|---|---|---|
| `RiseAndSwine.Core` | `Assets/Scripts/Game/Core` | 59 | 启动、全局管理器、事件、工具类、`GamePhysics`、`PhysicsReplay`、`PhysicsTrace`、`LevelDataNameAttribute`、触控板输入（原 `Desktop/TrackpadInput.cs`） |
| `RiseAndSwine.Audio` | `Game/Audio` | 13 | 音频，含 `Desktop/AudioOutput.cs`、`SilentAudioWatcher.cs` |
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
| `RiseAndSwine.Replay` | `Game/Replay` | 8 | SimHost 和回放夹具（`Replay/`，已在这个 namespace） |
| `RiseAndSwine.Desktop` | `Assets/Scripts/Desktop` | 1 | 截图（`ScreenshotCapture.cs`） |
| `RiseAndSwine.Messages` | `Assets/Scripts/Messages`（不动） | 3 | 已有 asmdef |
| `RiseAndSwine.Modding` | `Assets/Scripts/Modding`（不动） | 7 | 已有 asmdef 和 namespace |

- **与 I4 对齐**：`Assets/Scripts/Game/` 将来加 `RiseAndSwine.Game.asmdef`，`Assets/Scripts/Desktop/` 加 `RiseAndSwine.Desktop.asmdef`；`Messages`、`Modding` 已有。第三方代码原地不动，仍在 `Assets/Scripts/Assembly-CSharp/`，届时在 `Spine/`（SharpJson 用 `.asmref` 并入）、`MentalTools/` 和根目录（e2d）各加一个 asmdef。拆分本身只增加 `.asmdef`/`.asmref`，不再移文件。拆分前仍要先切断 phase-h "Assembly dependency cuts" 里的循环依赖；本步只改 `layout.json` 的放置（见下），不动 asmdef。环边的完整清单和切法见[程序集拆分](2026-12-05-assembly-split.md)。
- **Desktop 只放真正的桌面代码**：按 phase-h 依赖切分表，滚动翻页、显示度量、图形设置、URP 引导和 RCAS 也被移动端用到，放进 Game。H4d 的 assembly-split 设计（#291）又确认 `TrackpadInput`、`TrackpadSwipe` 和 `DesktopSettingsPanel` 每个平台都用：`TrackpadInput` 进 `Core`（和 `InputManager` 一起）、`TrackpadSwipe` 进 `Ui`（和 `ScrollPager` 一起）、`DesktopSettingsPanel` 进 `Menus`（和 `SettingsPopup` 一起），`layout.json` 已按此放置；之后 Game → Desktop 只剩 `ScreenshotCapture.PinRealtime` 一处。
- **namespace 段名不能和可见类型同名**：在 `RiseAndSwine.*` 里，简单名先找到同名 namespace，再找 `using` 导入的类型。所以用 `Cameras`（不是 `Camera`）、`Store`（游戏有 `Shop` 类）、`Saves`（`UnityEditor.Progress` 存在）。工具检查每个段名。
- **`internal` 不在这一步动**，与 asmdef 拆分和 Modding API 一起定。
- **`Replay/` 保持 `RiseAndSwine.Replay`，目录 `Game/Replay`**：SimHost 的 8 个文件（#179）在风格检查之后才合并，`known-style-debt.txt` 不给新文件 `global-type` 额度，所以 #270 先把它们放进这个 namespace，调用方补了 `using`，测试按 `"RiseAndSwine.Replay.ReplayFixture, Assembly-CSharp"` 找类型。它是一个独立的子系统（Editor 回放、离线 Linux 包里的播放器都启动它），不是只给测试用的支撑，放进 `TestSupport` 不合适；段名 `Replay` 不和任何可见类型同名（工具检查过）。保持原 namespace，pass 只移目录，不改它的类型全名，#270 写下的字符串和 using 都不用再动。`PhysicsReplay`、`PhysicsTrace` 是 Editor 里驱动回放的入口，按原审阅留在 `Core`。

### 重名类型怎么处理

一律不改类型名：类型短名本身是数据（关卡 `.bytes` 和 `MethodCaller` 按短名找组件，`ComponentHelper` 按 `Type.Name` 建表）。工具编译改写结果，对每个绑定变了的名字按顺序补救：

- **非泛型类型 → 文件头加 using 别名**：`using Sprite = RiseAndSwine.Ui.Sprite;`（16 个文件）、`GridLayout`（7）、`InputEvent`（1）、`Button`（1）。别名只加在真的二义的文件里。
- **泛型类型 → 在使用处写出 namespace**：`Tuple<,>` 与 `System.Tuple<,>` 二义，别名不能指向开放泛型，写成 `RiseAndSwine.Core.Tuple<...>`（2 个文件 44 处）。
- **`global::Sprite`** 写成 `global::RiseAndSwine.Ui.Sprite`（3 个文件 4 处）。
- 外层 namespace 遮住了 `using` 导入的类型时，文件头的别名救不回来，工具拒绝，只能换 namespace 或手工改。这次没有遇到。

### 工具和证明

`tools/format/NamespacePass`（`apply`、`audit`、`--self-test`），沿用其他 format 工具的做法：

- 从 compile-input snapshot 读 Unity 的编译输入，在 Editor、macOS IL2CPP、iOS IL2CPP 三个配置里各编译一次。按语义模型补 `using`（类型简单名、扩展方法、attribute、cref）；三个配置都不编译的 `#if` 分支按标识符保守补。
- 包 namespace 时只给非空行加一层缩进，跳过多行字符串内部的行和第 0 列的预处理指令；文件整体包在 `#if UNITY_EDITOR` 里时，namespace 放在 `#if` 里面。BOM、行尾原样保留。
- `TextProof` 独立核对每个文件：token 序列除了新增的 using、namespace 外壳、改名的 namespace 和插入的限定外完全不变，注释、指令和非活动代码只允许行首空白变化，行尾不变。
- 编译后要求：三个配置都没有错误；每个文件每类警告不增加；所有程序集所有文件里的每个简单名，在改写前后绑定到同一个实体（旧名按映射换成新名后比较）。第三方文件需要改动时拒绝。
- 测试程序集不能引用 Assembly-CSharp，只能用 `Type.GetType("PhysicsReplay, Assembly-CSharp")` 这类字符串找类型。工具把这种形式、且指向被移动类型的字符串字面量改成新全名（35 个文件 74 处）。
- `--write --commit-moves` 先单独提交纯 `git mv`（含 `.meta`、新目录的 `.meta`、删空目录的 `.meta`），Git 记为无改动的重命名，`git log --follow` 和 `git blame` 能跟过去；改写是下一个提交，记入 `.git-blame-ignore-revs`。
- `compare_il.py --namespace-map`：head 用移动后的路径编译，按 Unity 的规则排序源文件；`SourceProof il --namespace-map` 把 base 的被移动类型按新全名比较（签名、操作数、attribute、`typeof`、显式接口实现的成员名、`StubBodyIfTypeNotInstantiated` 的类型名字符串、`"Type, Assembly"` 字符串）。Unity 生成的两张表解码后比较：MonoScript 表（源文件路径和每个文件的类型）和 6.7 的 `TypeManagerV2` 工厂注册表（`*__SFR`，方法名是类型全名的哈希，注册按类型定义顺序分块调用）。为工厂和注册方法按"做什么、对哪个类型"命名，注册调用合成一个排序列表比较。顶层类型、assembly 引用按名字排序比较。传给 `[CallerFilePath]`/`[CallerLineNumber]` 的常量不比较，只计数（URP RenderGraph 的调试信息，这次 4 处）。

### 名字即数据审计

`NamespacePass audit` 用语义模型扫代码，用 namecheck 的 Unity YAML 和关卡数据读取器扫数据，用 XML 解析 UXML 和 link.xml，在其他文本文件里找移动文件的确切路径。结论：

| 位置 | 风险 | 处理 |
|---|---|---|
| 关卡 `.bytes`：存组件类名，有的带 namespace 前缀 | `ObjectDeserializer` 去掉最后一个 `.` 之前的部分，用 `GetComponent(string)`，找不到再用 `ComponentHelper`（按 `Type.Name`）| 安全，前提是 Unity 的 `GetComponent(string)` 只比类名（P4 验证）。不存类型全名和程序集 |
| `MethodCaller.m_targetComponent` 等 YAML 里的组件名（83 组）| 同样走 `GetComponent(string)` | 同上，P4 |
| `MethodCaller`、`EventSender` 参数的 `typeName`（`m_parameters` 里 65 处：`UIEvent+Type` 56、`URLManager+LinkType` 6、`LevelManager+GameState` 2、`LootCrateType` 1）| 存 `Type.FullName`，运行时只写不读（`GetParameters` 用反射结果覆盖）| 读不到，但为了和代码写出的值一致，pass 改成新全名 |
| 脚本绑定（MonoScript）| prefab、场景、资产按 GUID 引用脚本 | 工具连 `.meta` 一起 `git mv`；类名与文件名不变，安全 |
| `.anim` 曲线 | 3 个 MonoBehaviour 曲线绑定都按脚本 GUID | 安全；字段路径不变 |
| `m_EditorClassIdentifier`（一方类型 3658 处，406 个文件：`SpineBakedRenderer` 1664、`WorldTextLayout` 1235、`BakedLevel` 277、`CameraPreview` 277、`SpineCompactPlayback` 126、`SpineCompactSpecialBone` 69、`SpineCompactBoneOverride` 5、`SpineCompactLootCrate` 4、`RcasRendererFeature` 1；其余约 1.3 万处是空串）| 文本是 `Assembly::Namespace.Class`；脚本按 GUID 绑定，加载不读它，但 Unity 6 每次保存都按当前全名重写，重新烘焙关卡会写出新全名，按字节比较的烘焙检查就会失败 | pass 结构化改写成新全名（见"准备阶段补上的"）；不加 `[MovedFrom]`，它只管 managed reference |
| `SerializeReference`（YAML 49 处）| 全是包里的类型，代码里没有一方 `[SerializeReference]` | 安全；`namespace_pass.py` 若发现 `asm:` 是一方程序集的 managed reference 就拒绝，那时要先给类型加 `[MovedFrom]` |
| AssetBundle、播放器数据 | 构建时写入 MonoScript 的类名、namespace、程序集 | 每次构建都重建，安全；本地旧 bundle 必须重建 |
| 存档 | `XmlSerializer`（3 处）只写 `Type.Name` 或 `[XmlRoot]` 名；没有 `BinaryFormatter`；存档键用枚举成员名和常量 | 安全 |
| link.xml | 只有 `Assembly-CSharp preserve="all"` | 安全，asmdef 拆分时要加新程序集 |
| UXML | 只有 UnityEngine.UIElements 元素 | 安全 |
| `Type.GetType("X, Assembly-CSharp")` 字面量（72 处）| 改 namespace 后运行时返回 null | 工具改写字面量，IL 证明按映射核对 |
| `Type.GetType(name + ", Assembly-CSharp")`（2 处测试）| 名字运行时拼出，工具改不了 | 先改代码（P5）|
| `Type.FullName`/`ToString()` 读取（15 处）| 日志、测试消息、`WorldTextConverter` 的转换记录 | 安全或随迁移收尾；见审计输出 |
| `[RuntimeInitializeOnLoadMethod]`（12 个）| 同一加载阶段的执行顺序 Unity 不保证，可能随类名或类型顺序变 | P6 已核对 12 个，没有同一加载类型内的依赖 |
| `ComponentHelper` 遍历 `GetTypes()` | 同一短名先到先得；只有测试支撑里的嵌套 `Runner` 重名，关卡数据不用 | 安全 |
| namecheck | 按路径限定范围（`AudioOutputChecks`、`PhysicsQueryChecks`、`LegacyAnimationChecks`）、按全局元数据名找 `LevelDataNameAttribute` 和 `BasePart.PartType`、快照和白名单写类型全名 | 先改代码（P1）；否则移动后有的检查报错，有的悄悄失效 |
| `.gitattributes` 按路径给 `InputManager.cs` 设 `cr-at-eol` | 移动后 `git diff --check` 报 58 行 | 先改（P2）|
| Spine `AtlasAsset.GenerateSprite` 的 `Sprite` 绑定到游戏的 `Sprite` | 需要给第三方文件加 using | 等 Spine 运行时删除（P3）|
| 文档、notes、`tools/format/renames/*.json` 里的路径 | 链接过期 | 历史记录，不改 |

### 正式执行前的前置任务

- **P1**（#240）namecheck 不依赖目录和 namespace：路径范围改成按类型或按 `first_party_files.py`；`LevelDataNameAttribute`、`BasePart.PartType` 按源码里的类型找；`expected/*.txt`、`reflection-sites.txt`、`known-unresolved.txt` 写不带 namespace 的名字；`known-legacy-animation-code.txt` 按类型而不是路径；namecheck 自测 fixture 按类型找文件。
- **P2**（#239）`InputManager.cs` 转成 LF（全仓唯一的 CRLF 一方文件），删掉 `.gitattributes` 里按路径的那一行。
- **P3**（#235）Spine 运行时已删除；pass 不再需要 `--allow-third-party`。
- **P4**（#239）EditMode 测试（NameGuards Probes）证明 `GetComponent("ShortName")` 能找到带 namespace 的组件。
- **P5**（#239）两个 cutover 测试改为不拼程序集限定名（同一测试程序集里加按短名找类型的辅助）。
- **P6** 12 个 `[RuntimeInitializeOnLoadMethod]`（加上 #179 的 2 个，见下）已逐个核对，没有同一加载类型内的执行顺序依赖，不需要合并入口，也没有代码改动：
  - `SubsystemRegistration` 1 个：`AnimationPlaybackPlayerLoop.ResetStatics`。
  - `BeforeSceneLoad` 8 个：`TerrainColliderCooking.RegisterSceneHook`、`InputManager.EnableTouchInput`、`DesktopGraphicsPipeline.ConfigureLogging`、`SilentAudioWatcher.InstallIfSilent`、`WorldTextFontFallbacks.Install`、`ScreenshotCapture.Bootstrap`（只在 Editor/Development Build 编译）、`GuiManager.RegisterSceneCounter`、`CjkFontFallback.RegisterSceneHook`。
  - `AfterSceneLoad` 3 个：`DesktopGraphicsPipeline.Bootstrap`、`WorldTextFontFallbacks.ApplyCurrentLocale`、`OverlayCameraStacking.Initialize`。
  同一加载类型里的方法之间没有读写同一个状态：`sceneLoaded` 的处理器（`TerrainColliderCooking`、`CjkFontFallback`、`GuiManager`、`SilentAudioWatcher`）互不依赖，`GuiManager.s_sceneLoadCount` 只在之后读取；`DesktopGraphicsPipeline.ConfigureLogging` 的日志过滤只影响日志，不影响其它方法的行为。仅有的两处跨加载类型依赖是 `WorldTextFontFallbacks.Install`→`ApplyCurrentLocale` 和 `DesktopGraphicsPipeline.ConfigureLogging`→`Bootstrap`，Unity 按加载类型固定顺序执行，已满足。
  #179 加的 `SimHostBootstrap.PrepareHost`（`BeforeSceneLoad`）写 `AudioOutput.SilentMode = true`，同一阶段的 `SilentAudioWatcher.InstallIfSilent` 读它：两者谁先都一样，因为 `SilentMode` 的 setter 自己调用幂等的 `SilentAudioWatcher.EnsureInstalled()`。`PrepareHost` 写的 `Time.timeScale` 同阶段没人读。`SimHostBootstrap.Start`（`AfterSceneLoad`）只停 `SplashPlayer`、建自己的物体，与同阶段另三个方法不相干。`SimAttempt.Subscribe` 按 `GetTypes()` 顺序给每个事件类型各订阅一次，事件按发送顺序记录，与订阅顺序无关。
- **P7** compile-input snapshot：`namespace_pass.py` 先找 HEAD 自己的；没有就用第一父历史上最近的、且 HEAD 的包、设置、asmdef 和 C# 文件列表都没变的那个（快照不含源码内容）；再没有就从集成 worktree 只读地 `create`（要求它正处在同一组 tree，本地 Unity 检查刚跑完最后一个合并的 PR 时就是这样）。都不行才需要维护者 `refresh`。**不要在 runbook 里写死某个快照哈希**：正式执行前，等最后一个改 C# 的 PR 合并且本地 Unity 检查跑完，把集成 worktree 切到那个 `main` 提交（干净），运行 `python3 -I tools/format/snapshot_inputs.py refresh --rev <commit>`；它用 batchmode 重建 Bee DAG，`namespace_pass.py` 随后会自己找到这个快照。快照按 Assets、Packages、ProjectSettings 的 tree 命名，源码内容不在里面，所以本分支自己的 C# 改动不会让它失效；但 PR 新增或删除 `.cs`、`.asmdef`、包或设置就必须重新 refresh。
- **P8**（#230 已合并）风格基线随路径迁移：NameCheck 的基线棘轮本来就把 base 的基线按 `git diff -M` 的改名（内容改动太大时按 `.cs.meta` 的改名）搬到新路径再比，所以改写提交里用 `NameCheck --write-style-baseline --style-base <base>` 重新生成即可，它只许写 base 已允许的数。`namespace_pass.py` 再严格核对一遍：按 `--map` 的文件映射把 base 的基线换成新路径后，除了被放进 namespace 的文件 `global-type` 归零，每个文件每个类别都必须相等；并打印各类别总数的前后对比，放进 PR 描述。

### 准备阶段补上的（2026-12-05）

在 `main`+#270 上重跑 dry run 和审计，找到 #237 之后合并的代码里还依赖旧位置的地方，一并改掉或交给 `namespace_pass.py`：

- `layout.json` 补上之后加的文件：`BakedLevel`、`BakedLevelLoader`（Levels）、`PhysicsTrace`（Core）、`SpineCompactMath`（SpineBake）、`LegacyAnimationReferenceProbe`（TestSupport）、`Replay/` 8 个文件（新条目 `RiseAndSwine.Replay`），去掉已删除的 `RealtimeSkeletonAnimation`、`SpineCutoverReferenceProbe`。
- namecheck 的 `baked-level-enums`（#241 加的，晚于 P1）按全局元数据名 `BakedLevel.EngineMember`、`LevelLoader.DataType`/`DataSource` 找枚举，移动后报 19 个问题；改成和 `BasePart.PartType` 一样按不带 namespace 的名字找。
- namecheck 自测里 4 处写死 `Assets/Scripts/Assembly-CSharp/…` 的 fixture 路径改用按文件名找的 `Script()`；移动后自测会直接抛 `FileNotFoundException`。
- `LegacyBatch4CutoverTests` 用 `AssetPathToGUID("Assets/Scripts/Assembly-CSharp/RandomAnimPlay.cs")` 取 GUID：移动后返回空串，`"guid: "` 会匹配任何引用，测试悄悄变成永远通过。改成按类找 `MonoScript` 再取 GUID。
- `tools/ci/local-unity-check.sh` 发给 Editor 的 C#（`AudioOutput.SilentMode`、`Type.GetType("AudioOutput, Assembly-CSharp")`、`Singleton<GameManager>`、`FindAnyObjectByType<LevelManager>`）编译器看不到，移动后静音会悄悄跳过，冒烟测试编译失败。`namespace_pass.py` 的 `EVAL_SITES` 在改写提交里把这几处换成新全名，每处必须恰好出现一次。`-executeMethod` 的目标（`MacReleaseBuild.Build` 等）都在 `Assets/Editor`，不移动。
- 资源里的类型名（GPT 审阅 #275 发现）：277 个烘焙关卡 prefab 里 `BakedLevel` 和 `CameraPreview` 的 `m_EditorClassIdentifier: Assembly-CSharp::BakedLevel`。脚本按 GUID 绑定，加载不受影响；但 `LevelBaker.BakeAll()` 每次新建根物体再 `SaveAsPrefabAsset`，Unity 写的是带 namespace 的全名（`Bird_Red.prefab` 上的 `RiseAndSwine.Modding::RiseAndSwine.Modding.AnimationPlayback` 就是这个格式），而 pass 的 diff 会让 `affected.py level-bake` 判为要整关重烘焙，按字节比较必然失败。`namespace_pass.py` 现在在改写提交里结构化地改资源：用 `tools/analysis/unity_yaml.py` 解析每个含 `Assembly-CSharp::`、`typeName:` 或 `asm: ` 的 YAML 资源，只改 MonoBehaviour 文档里 (1) 顶层 `m_EditorClassIdentifier` 是被移动类型旧全名、且 `m_Script` 的 GUID 正是那个类型被移动后的脚本（文件名等于类名）的；(2) `m_parameters` 列表项里的 `typeName` 是被移动类型（含嵌套类型 `A+B`）的。每处先核对该行恰好是解析出的 `键: 值` 再替换值，其余字节（BOM、行尾）不动；遇到 `asm:` 是一方程序集的 managed reference 则拒绝。dry run 改了 406 个文件 3658 个标识符和 65 个 `typeName`，diff 里只有这些行；核对阶段再解析一遍，要求旧名一处不剩。是否和 Unity 自己写的逐字节一致只有 Unity 能证明，见 runbook 第 5 步。
- `methodcaller_inventory.py --strict`（GPT 复审 #275 发现）：它拿资源里的 `typeName`（pass 之后是带 namespace 的 `Type.FullName`）和源码里写的短名逐字比较，pass 之后多报 6 个 `CrossPromotionOverlay.OpenUrl` 参数类型不符。现在一方类型按 C# 索引解析到同一个声明再比（`same_type`），其余仍按规范化文本；`namespace_pass.py` 在 pass 前后各跑一次 `--strict --summary`，除移动的路径外必须完全相同。
- `path_pattern` 原来只要求路径后不跟字母数字，会把 `X.cs.bak`、`X.cs-backup` 也改掉（审阅 P3）；现在只匹配完整路径和它的 `.meta`，前后都不能接路径字符（`X.cs..bak`、`X.cs.meta/backup` 也不算，复审补的），句末的句号除外；`namespace_pass.py --self-test` 覆盖这些情况，CI 的 format 自测步骤运行它。
- 工具输入里的旧路径：`tools/ci/affected.py`、`test_affected.py`、`level-bake-inputs.txt`（按 `LevelBaker.WriteInputs` 的序数顺序重排）、`methodcaller-inventory.txt`、`rs_sim.py`。`namespace_pass.py` 在所有跟踪的文本文件里替换移动过的完整路径，只跳过历史：`docs/`、`.agents/`、`*.md`、`tools/format/`（rename 映射、layout 和自测里的示例路径）。`level-bake-inputs.txt` 不改的话，`affected.py` 会对移动后的脚本漏判整关重烘焙。

### 正式执行（runbook）

前提：#270 之类改 C# 的 PR 都已合并或暂停，合并队列里没有改 `Assets/**/*.cs` 的 PR；#290（main 的风格基线）和 #292（C2，`GameTime` 不再引用 `ScreenshotCapture`）已合并。

1. `git fetch origin && git switch -c chore/namespace-pass origin/main`（工作区干净，不在 main 上）。
2. 先在 main 上做准备检查，确认 pass 可以在干净的基础上跑：
   - 在 `origin/main` 上跑 `python3 -I tools/check.py`，必须 `All checks passed.` 合并可能让 main 自己过不了风格棘轮（#274 给 `PhysicsReplay.cs` 加的 `+ 30` 就超过了 #276 的 magic-number 基线），而 pass 只能保持或降低基线、不能替 main 补基线。遇到这种失败先开 PR 修 main（#290 就是这样），不要用 pass 的分支绕过。
   - 看 pass 会不会因非活动 `#if` 分支拒绝：三个配置都不编译的代码里提到被移动的类型，pass 无法证明改写，会拒绝。`RS_PLAYER_REPLAY` 就是一个：#274 在 `PhysicsReplay.BeginBatch` 的 `#if !UNITY_EDITOR` 块里调用了之后要被移动的 `SilentAudioWatcher`，pass 拒绝，直到 #290 删掉这个多余的调用。遇到拒绝先看 `file:line` 和名字，确认包含它的 `#if` 在哪个配置下真正编译（例如严格回放的 player 构建），在那个配置下编译并证明行为不变，再把分支改成不引用被移动的类型。不要放宽 pass 的检查，也不要用 `--allow-third-party` 放过一方代码。
   - **#292（H4d C2）必须在 pass 之前合并**：三个共享类型移进 Game 后，`RiseAndSwine.Desktop` 在发行播放器里只剩 `ScreenshotCapture.cs`，而它整个文件（连同 namespace）都在 `#if DEVELOPMENT_BUILD || UNITY_EDITOR` 里。`GameTime.cs` 在同一个 `#if` 里读 `ScreenshotCapture.PinRealtime`，pass 会在 `GameTime.cs` 文件头加 `using RiseAndSwine.Desktop;`；macOS/iOS IL2CPP 配置没有这个 namespace，编译失败，pass 拒绝。`#292` 把开关搬进 `GameTime.CapturePinRealtime`，Game 里就没有对 Desktop 的引用（#292 的说明也写明它要先于 namespace pass）。还没合并就先合 #292，不要手改 `GameTime.cs` 绕过。
   - 重新核对 `layout.json` 覆盖每个 PR 新加的一方 `Assets/Scripts/**/*.cs`：`git diff --name-status <上次 dry run 的 base>..origin/main -- Assets/Scripts` 里每个新增的一方文件都要有条目。截至 #290 的 main 是 591 个条目对应 591 个脚本，另有 33 个 `Assets/Scripts/Assembly-CSharp/` 下的 MentalTools/e2d 第三方文件不放置。如果 #278/#280 已合并，把 `Assets/Scripts/Assembly-CSharp/LevelSceneSnapshot.cs` 和 `Assets/Scripts/Assembly-CSharp/Replay/ReplayJobWorkers.cs` 加进 `RiseAndSwine.Replay` 的 `files`（两者已经声明 `namespace RiseAndSwine.Replay`）。
   - 在这个 checkout 里独占跑 pass：不要同时跑 git、Unity 或别的工具，它要 `git mv`、提交并读取整个工作树。
3. `python3 -I tools/format/namespace_pass.py`。它不开 Unity，大约 15 分钟（IL 证明占大半）；自己找或生成 compile-input snapshot（见 P7），构建 NamespacePass 和 NameCheck，然后做三个提交：
   - `Move the first-party scripts to their namespace folders`：只有 `git mv`（脚本连 `.meta`、GUID 不变；新目录的 `.meta` 用新的随机 GUID；删掉空目录的 `.meta`）；
   - `Put the first-party scripts in their namespaces`：namespace、using、别名、限定、`"Type, Assembly-CSharp"` 字面量、重新生成的风格基线、工具输入里的路径、`EVAL_SITES`、资源里的 `m_EditorClassIdentifier` 和 `typeName`；提交说明里有基线各类别总数的前后对比；
   - `Ignore the namespace pass in git blame`：把改写提交的哈希加进 `.git-blame-ignore-revs`。

   然后核对：风格基线逐文件逐类别（见 P8）、跟踪文本里没有旧路径和旧的 `"Name, Assembly-CSharp"`、资源里没有旧类型名、MethodCaller 清单 `--strict` 与 pass 前相同、`compile-check.py`、`check.py`、6 个 C# 工具自测、`compare_il.py --player-dag 200000P --namespace-map`。最后一行是 `The pass is committed and verified.` 才算通过；失败时 `git reset --hard <base>`（第一行打印的 Base）后修好再跑，不要在半成品上重跑。
4. 推送，开 PR，把命令输出里的计数、别名列表和基线总数贴进描述。PR 用 merge commit 合并（仓库的惯例），三个提交的哈希保持不变，`.git-blame-ignore-revs` 才有效。
5. 本地 Unity 检查要用 **PR 分支上的脚本**跑：在 pass 分支的 worktree 里执行 `tools/ci/local-unity-check.sh <pr> ~/rise-and-swine-int`（`EVAL_SITES` 改了它，`main` 上的旧脚本发的 C# 在 pass 之后编译不过；它旁边的 `affected.py` 也要用新路径的那份）。`affected.py` 会因为 `LevelLoader.cs` 等移动而要求整关重烘焙（`LevelBakeTests.RebakingEveryLevelChangesNoFile`），结果必须没有差异：烘焙产物按 GUID 引用脚本，`m_EditorClassIdentifier` 已由 pass 改成 Unity 会写的新全名。如果仍有差异：在集成 Editor 里跑 `LevelBaker.BakeAll()`，看 `git diff`；只允许是 Unity 对类型名的写法和 pass 的不同（例如嵌套类型、程序集名），那就修 `namespace_pass.py` 的改写规则、从 base 重跑 pass，而不是把重烘焙结果另行提交；出现任何别的差异（记录、数值、引用）就停下，pass 改变了烘焙行为，查清原因再继续。再加物理回放。
6. 另一家模型审阅（见 PR 描述的清单），合并后在集成 Editor 里重建 AssetBundle，开着的 PR 各自合并 `main`（git 能跟随改名，但改写提交给每个文件加了一层缩进，冲突要按新结构手工解）。
7. 合并后把本 note 移到 `implemented/`，写上最终的提交哈希。

### 工具拒绝的情况

审阅（DeepSeek）后补上：工具不改写的就拒绝，正式执行时不能遇到。

- 三个配置都不编译的 `#if` 分支（Android、WebGL 等）里以任何形式提到被移动的类型或改名的 namespace：简单名、省略 `Attribute` 的 attribute 写法、`global::` 后、改名 namespace 加点之后、`"Type, Assembly"` 字符串。没有编译器看这些代码，改写无法证明。点号后的成员（`string.Empty`）不算。
- `using static` 或别名的目标是被移动的类型或改名的 namespace。
- `"Type, Assembly"` 字符串除了 `Type.GetType`/`Assembly.GetType` 的名字参数（直接，或经只在那里使用的常量）之外还有别的用途，或者含转义。`GetType` 读的不带程序集的 `"Type"` 也一起改写。
- 移动全有或全无：先确认每个文件和 `.meta` 都已跟踪、目标和目标 `.meta` 都不存在，任何一步失败就逆序撤销；`--commit-moves` 只提交移动涉及的路径，暂存区有别的改动时拒绝开始。`#define`/`#undef` 保持在文件最前。

现有仓库上这些拒绝会触发，不能假设一条都没有。#274 在 `PhysicsReplay.BeginBatch` 加过一个只在 `RS_PLAYER_REPLAY` 下编译的 `#if !UNITY_EDITOR` 块，块里调用了之后随 `Desktop/` 移动的 `SilentAudioWatcher`；pass 检查的三个配置都不定义 `RS_PLAYER_REPLAY`，看不到这段代码，于是按上面第一条拒绝（#290 删掉了这个多余的调用）。正式执行时按新加的准备步骤逐条看拒绝：pass 会打印 `file:line` 和提到的名字；先确认包含它的 `#if` 在哪个配置下真正编译（例如 `RS_PLAYER_REPLAY` 的严格回放 player），在那个配置下编译并证明行为不变，再把分支改成不引用被移动的类型。不要为了让 pass 通过而放宽拒绝规则或加白名单。

### Dry run（2026-12-05，`main` `f3fd8591` + 本准备分支；历史）

以下计数是当时分支的历史记录，保留用于对照，不要再拿来和当前分支比较。

在 `/private/tmp/rs-ns-prep/scratch` 的临时工作树里执行 `python3 -I tools/format/namespace_pass.py`，没有打开 Unity，snapshot `b0412d8b`：

- NamespacePass：593 个文件放进 21 个 namespace，移动 583 个，602 个类型换了全名，改写 633 个文件；1296 个 using、24 个别名（`Sprite` 16、`GridLayout` 7、`Button` 1、`InputEvent` 1，`ScreenshotCapture.cs` 有两个）、48 处限定（`Tuple<,>` 44 处，`global::Sprite` 等 4 处）、38 个文件里 80 个 `"Type, Assembly-CSharp"` 字面量；0 个拒绝，不需要 `--allow-third-party`。
- 移动提交 1187 个文件（583 个脚本连 `.meta` 纯改名，加新目录的 `.meta`，删空目录的 `.meta`）；改写提交 1046 个文件（633 个 C#，406 个资源里 3658 个 `m_EditorClassIdentifier` 和 65 个 `typeName`，加风格基线、`local-unity-check.sh` 和 5 个带路径的工具输入）；资源的 diff 只有这两种行。
- 风格基线各类别总数：`global-type` 1017 → 126（剩下的都在 `Assets/Editor` 和 `Assets/Tests`，layout 只放置 `Assets/Scripts`），其余类别全部不变；逐文件逐类别核对通过。
- `compile-check.py` 无错误；`check.py` 通过；6 个 C# 工具自测通过；IL 证明 28 个程序集（Editor 22 个，macOS、iOS IL2CPP 各 3 个）全部相同。
- 第一遍还替换了 `tools/format/` 自测和注释里当示例用的路径，并报出两条注释里的 `"PhysicsReplay, Assembly-CSharp"`；于是把 `tools/format/` 整个算作历史，不改也不查。审阅后加上资源类型名和完整路径匹配，再从干净的工作树重跑（一次因 `test_affected.py` 字符串里 `\n` 后的路径没被替换而失败，已修），最后一行 `The pass is committed and verified.`。

上一次 dry run（`b492ac85`，#237）在 P1、P2 之前，`check.py` 报 465 个问题；这次的计数差异来自之后合并的文件。

### Dry run（2026-12-05，本分支 + #292 C2）

在 `/private/tmp/rs-namespace-pass-runbook/apply2` 的临时 worktree 里，以本分支（基于 `origin/fix/replay-bundle-timeout-const` `4f96fc64d`）加 #292 的 C2 提交为 base，执行 `python3 -I tools/format/namespace_pass.py`，没有打开 Unity，snapshot `501ce14d`（rev `956a33c`；HEAD 只改了 `PhysicsReplay.cs`、`GameTime.cs`、`ScreenshotCapture.cs` 的 C# 内容）：

- NamespacePass：591 个文件放进 21 个 namespace，移动 581 个，600 个类型换了全名，改写 631 个文件；1278 个 using、24 个别名（`Sprite` 16、`GridLayout` 7、`Button` 1、`InputEvent` 1，`ScreenshotCapture.cs` 有两个）、48 处限定（`Tuple<,>` 44 处，`global::Sprite` 等 4 处）、38 个文件里 77 个 `"Type, Assembly-CSharp"` 字面量；0 个拒绝，不需要 `--allow-third-party`。
- 移动提交 1183 个文件（581 个脚本连 `.meta` 纯改名，加新目录的 `.meta`，删空目录的 `.meta`）；改写提交 1044 个文件（631 个 C#，406 个资源里 3658 个 `m_EditorClassIdentifier` 和 65 个 `typeName`，加风格基线、`local-unity-check.sh` 和 5 个带路径的工具输入）；资源的 diff 只有这两种行。
- 风格基线各类别总数：`global-type` 1014 → 126（剩下的都在 `Assets/Editor` 和 `Assets/Tests`，layout 只放置 `Assets/Scripts`），其余类别全部不变；逐文件逐类别核对通过。
- `compile-check.py` 无错误（25/25 个编译）；`check.py` 通过；6 个 C# 工具自测通过；IL 证明 28 个程序集（Editor 22 个，macOS、iOS IL2CPP 各 3 个）全部相同。最后一行 `The pass is committed and verified.`。

这个 dry run 还发现：三个共享类型移出 Desktop 后，#292（C2）必须先合并——否则 `GameTime` 对 `ScreenshotCapture.PinRealtime` 的引用会让 pass 在发行播放器里引用一个只在 Editor/Development Build 存在的 namespace，pass 拒绝。该检查已写进上面的准备步骤。

### 正式执行（2026-12-06，`main` `51153ab9` + layout 提交 `16b8e7a6`）

在 `chore/namespace-pass`（从 `origin/main` `51153ab99`，#280 的合并）上按上面的 runbook 执行，没有打开 Unity：

- 准备检查：`origin/main` 上 `check.py` 通过。`layout.json` 与跟踪的脚本逐一对比：626 个 `Assets/Scripts/**/*.cs` 里只缺 `LevelSceneSnapshot.cs` 和 `Replay/ReplayJobWorkers.cs`（#278/#280 加的，已经声明 `namespace RiseAndSwine.Replay`），其余 33 个是不放置的 MentalTools/e2d 第三方文件；两个文件加进 `RiseAndSwine.Replay`，作为普通提交 `16b8e7a6` 先提交，现在 593 个条目。pass 没有报非活动 `#if` 的拒绝。
- compile-input snapshot：最新的 `501ce14d` 早于这两个新文件，pass 用不上；而 #283 之后集成 worktree 两次运行之间总带着 `m_DisableAudio: 1`，`snapshot_inputs.py create` 把它当本地改动拒绝。工具缺陷单独在 #298 修（只放过恰好这一个键的改动），用 #298 的脚本在编辑器锁内建快照：`editor_reset.py` 之后把集成 worktree 强制切到 detached `origin/main`、重新静音、`Resolve` 和 `recompile`（`up_to_date`，无错误），再只读地 `create --rev origin/main`，得到 `79d16f0b`（rev `51153ab9`，22 个程序集，含 player DAG）。结束后集成 worktree 停在 detached `origin/main`，只有静音这一处改动。pass 按 tree 找到了这个快照。
- NamespacePass：593 个文件放进 21 个 namespace，移动 583 个，600 个类型换了全名，改写 632 个文件；1283 个 using、24 个别名（`Sprite` 15、`GridLayout` 7、`Button` 1、`InputEvent` 1，后两个都在 `ScreenshotCapture.cs`）、48 处限定（第 1 轮共加 72 处别名或限定）、38 个文件里 78 个 `"Type, Assembly-CSharp"` 字面量；3 个配置 37 秒，0 个问题，不需要 `--allow-third-party`。
- 三个提交：移动 `5bff5947`（1187 个文件：583 个脚本连 `.meta` 共 1166 个 100% 改名，20 个新目录 `.meta`，删 7 个空目录 `.meta`；git 把其中 6 对目录 `.meta` 认成 77% 相似的改名，GUID 不同）；改写 `546b550a`（1045 个文件：632 个 C#，406 个资源里 3658 个 `m_EditorClassIdentifier`（`SpineBakedRenderer` 1664、`WorldTextLayout` 1235、`BakedLevel` 277、`CameraPreview` 277、`SpineCompactPlayback` 126、`SpineCompactSpecialBone` 69、`SpineCompactBoneOverride` 5、`SpineCompactLootCrate` 4、`RcasRendererFeature` 1）和 65 个 `typeName`（`UIEvent+Type` 56、`URLManager+LinkType` 6、`LevelManager+GameState` 2、`LootCrateType` 1），加风格基线、`local-unity-check.sh` 和 5 个带路径的工具输入：`methodcaller-inventory.txt`、`affected.py`、`level-bake-inputs.txt`、`test_affected.py`、`rs_sim.py`）；`.git-blame-ignore-revs` `a17f834f`。
- 风格基线各类别总数：`global-type` 1014 → 126，其余（`decompiler-local` 702、`event-name` 20、`field-name` 3600、`magic-number` 3484、`method-name` 14、`missing-summary` 880、`property-name` 34、`public-unity-field` 994、`type-name` 13）不变；逐文件逐类别核对通过。
- `compile-check.py` 无错误（25/25）；`check.py` 通过；6 个 C# 工具自测通过（NameCheck 120 处故意破坏全部发现）；IL 证明 28 个程序集（Editor 22 个，macOS、iOS IL2CPP 各 3 个）全部相同，`Assembly-CSharp` 在 Editor 里 589 个、IL2CPP 里 574 个类型按新名比较。最后一行 `The pass is committed and verified.`。
- 第 5 步没有在本分支手动跑 `local-unity-check.sh`，而是把 `<pr> own` 加进合并队列：队列在编辑器锁内用这个 PR 自己的 `tools/ci` 脚本跑（满足 `EVAL_SITES` 和 `affected.py` 要用新路径的要求），`needs-review` 标签让它跑完也不合并。

## Alternatives considered

- **只加 namespace，不移目录** — 改动小，目录结构维持现状。但 I4 拆 asmdef 必须按目录分开，到时还要移一次 582 个文件，再和所有进行中的分支冲突一次；一次做完，以后的批次都在最终位置上。
- **按子系统分批加 namespace（H4 表里原来的写法）** — 每批 PR 小，可以和其他工作并行。但每批都要给全仓引用它的文件补 using、处理别名，一个文件会被几批反复改；H3 统一命名已决定做成一次串行的机械性改动，改写由工具产出、由 IL 证明核对，审阅成本不随文件数增长。
- **给重名类型改名（`Sprite` → `GameSprite`）** — 根除二义，不需要别名。但类型短名是数据：关卡数据、`MethodCaller`、`ComponentHelper` 按短名找组件，改名要同时迁移 `.bytes` 和 prefab；这属于数据迁移，不属于机械性改动。以后可以在关卡烘焙之后单独做。
- **处处写全名，不用别名** — 规则更简单。但 `Sprite` 在 16 个文件里出现几百次，写全名严重损害可读性；别名一行就让文件里的写法保持原样。泛型类型做不了别名，才退到写全名。
- **namespace 用 `RiseAndSwine.Game.Parts` 这类三段式** — 和程序集名一致。但 modding 架构已经写定 `RiseAndSwine.Parts`、`.Levels`、`.Ui`，模组作者看到的名字更短；程序集和 namespace 不必一一对应。
- **第三方代码一起移到 `Assets/Scripts/ThirdParty/`** — 目录名更准确，`Assembly-CSharp/` 这个名字不再误导。但要求是第三方代码不动；纯移动可以等 asmdef 拆分时再单独决定，不影响这一步。
- **把 using 放进 namespace 里面** — 一些代码风格这样写。Unity 和本仓库现有文件都放在文件头；放进去还会改变名字查找顺序，增加二义的情况。

## Acceptance criteria

- `layout.json` 经过审阅，21 个 `uncertain` 条目逐个确认或改放。
- P1–P8 全部合并（2026-12-05 已满足）。
- 正式执行时：`NamespacePass apply --player-dag 200000P` 无拒绝且不用 `--allow-third-party`；风格基线在同一提交里重新生成，基线核对显示每个文件每个类别都没有增加、`global-type` 对移动文件归零；`compare_il.py --player-dag 200000P --namespace-map` 全部相同；`tools/check.py` 通过；本地 Unity 检查（编译、EditMode、PlayMode 冒烟、物理回放）通过；改写提交记入 `.git-blame-ignore-revs`。
- AssetBundle 在集成 Editor 里重建，播放器构建能加载所有脚本（无 missing script）。

## Risks

- **`GetComponent(string)` 的匹配规则**：如果它比较带 namespace 的名字，关卡数据和 `MethodCaller` 会静默找不到组件。P4（#239 的 `ComponentLookupTests`）在 Unity 里证明它只比类名。
- **IL 证明里有几条按推理放行的差异**：工厂注册的调用顺序、`[CallerFilePath]`/`[CallerLineNumber]` 常量、类型定义顺序。前两项已在证明输出里计数；类型定义顺序变化会影响依赖 `GetTypes()` 顺序的代码；`[RuntimeInitializeOnLoadMethod]` 的顺序已由 P6 核对（12 个方法没有同一加载类型内的依赖）。物理回放和 PlayMode 冒烟做最后确认。
- **Unity 用自己的规则排序源文件**：dry run 按字节序排序，与 snapshot 里的 rsp 一致；正式执行用新 snapshot 复核。
- **进行中的分支冲突**：改写触及 1044 个文件，必须在其他源码工作全部暂停时执行，其他分支随后在新结构上 rebase。
- **文档里的源码链接全部过期**：docs 和 notes 引用旧路径，当作历史保留；需要时再单独批量改。
