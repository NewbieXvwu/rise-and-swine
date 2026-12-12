# Agent Note: 把 Assembly-CSharp 拆成 Game、Desktop 和两个第三方程序集（H4d）

Status: proposed

## Problem

[modding 架构](2026-11-29-modding-architecture.md) 的 I4 要把 `Assets/Scripts/Assembly-CSharp` 拆成 `RiseAndSwine.Game`、`RiseAndSwine.Desktop`、`RiseAndSwine.ThirdParty.E2d`、`RiseAndSwine.ThirdParty.MentalTools` 四个 asmdef（H4f：两个第三方程序集只读），与已有的 `RiseAndSwine.Messages`、`RiseAndSwine.Modding` 并列。[目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md) 的 pass 已经把文件放进将来的 asmdef 目录，但明确不处理拆分前必须切断的循环依赖。拆分有三类风险：

- **编译期**：asmdef 之间不能有环。哪些边会成环，以前只有 `docs/plans/phase-h.md`"Assembly dependency cuts"表里人读代码列出的几处行号，没有完整清单，也没法在 Unity 编译新程序集之前验证。`compile-check.py` 在 Unity 编译过一次新程序集之前看不到它。
- **运行期，不报编译错误**：代码和数据里有按程序集名或"同一个程序集"找类型的地方：`Type.GetType("X, Assembly-CSharp")`、`typeof(X).Assembly`、`AppDomain.GetAssemblies()` 的顺序、AssetBundle 里 MonoScript 记录的程序集名、资源里的 `m_EditorClassIdentifier`、`link.xml`。拆分后这些会静默变化。
- **工具链**：拆分后 Unity 不再编译 `Assembly-CSharp`（`Assets/Scripts` 外没有别的运行时脚本），而 `compile-check.py`、`compare_il.py`、`snapshot_inputs.py`、`NamespacePass` 的 `Workspace`、namecheck 的 `GameCode` 都以 `Assembly-CSharp` 为锚点。其中 `GameCode` 把"所在目录有 `.asmdef`"的文件排除在游戏代码之外，拆分后范围会变成空集，按游戏代码做的检查全部悄悄失效。

拆分本身不允许改变行为：不动 `UnityEngine.Random` 的调用、物理代码、`Update`/`FixedUpdate` 归属和执行顺序。

## Proposal

### 依赖图的度量

`tools/analysis/AssemblySplit`（Roslyn 控制台工具，按 `tools/namecheck` 的做法建项目，复用 `NamespacePass` 的 `Workspace`/`Layout` 和 `SourceProof` 的 `CompileInputs`）用 Unity 自己的编译输入（compile-input snapshot `501ce14d`）在三个配置（Editor、macOS IL2CPP、iOS IL2CPP）里编译 `Assembly-CSharp`，把每个名字绑定到的类型或成员的声明文件映射到计划中的程序集：pass 之前按 `layout.json`（`RiseAndSwine.Desktop` 的 4 个文件进 Desktop，其余 namespace 进 Game），pass 之后按目录（`Assets/Scripts/Game/`、`Assets/Scripts/Desktop/`），`MentalTools/` 和根目录 `e2d*.cs` 进两个第三方程序集。所以图在 pass 前后相同（pass 只移动和加 namespace，`compare_il.py --namespace-map` 证明 IL 相同）。三个子命令：

- `graph`：每条跨程序集的边，计划不允许的边逐行给出 `file:line`；跨边使用的 `internal` 成员；跨程序集的 partial 类型；每个程序集碰到的包程序集，含所用类型的基类和接口所在的程序集。这份清单是上界（例如会列出只经接口出现的 `Unity.RenderPipelines.GPUDriven.Runtime`），只作起点。
- `compile`：把每个计划程序集单独编译，引用**恰好**是 asmdef 的 `references` 列表：`tools/analysis/AssemblySplit/plan.json` 里写的，或者在 asmdef 文件已被跟踪之后（S 的分支上）读文件本身，与 plan.json 不同时打印出来。Unity 从 asmdef 编出的程序集（rsp 里的 `.ref.dll`）只在列出时给；引擎模块、类库和自动引用的预编译 DLL（`Newtonsoft.Json`）照 Unity 的规则总是给；不允许 unsafe。所以 asmdef 漏写一个包引用，这里就报错：从 Desktop 去掉 `Unity.TextMeshPro`，`ScreenshotCapture.cs:1956` 起报 CS0246。这是 asmdef PR 之前的编译门槛。它不模拟 `overrideReferences`/`precompiledReferences`（计划里没有），也不能代替合并后 Unity 的真实编译。
- `runtime`：所有 Unity 编译的程序集里的 `Type.GetType`/`Assembly.GetType`（常量名解析到计划程序集）、`Type.Assembly`、`GetAssemblies`，所有含 `Assembly-CSharp` 的字符串，以及 `ComponentHelper` 会遇到的组件短名冲突。

`--place FILE.cs=ASSEMBLY` 在动手前试算一个移动，`--define DEVELOPMENT_BUILD`/`RS_PLAYER_REPLAY` 覆盖截图构建和回放播放器的配置。用法见 [tools/analysis/README.md](../../../../tools/analysis/README.md)。

### 实测结果（`main` `bcbff652`）

文件数：Game 577、Desktop 4、E2d 26、MentalTools 7，未归属 0，跨程序集 partial 类型 0。"直接"指名字绑定到对方的类型或成员；"仅签名"指只出现在所用成员的签名或表达式类型里（编译器同样需要对方程序集，CS0012）。

| 边 | 直接 | 仅签名 | 文件 | 目标类型 | 计划 |
|---|---|---|---|---|---|
| Desktop → Game | 1575 | 794 | 4 | 122 | 允许 |
| Desktop → Modding | 3 | 3 | 1 | 1 | 允许 |
| **Game → Desktop** | **121** | **19** | **17** | **4** | **成环，必须切断** |
| Game → Messages | 67 | 17 | 24 | 11 | 允许 |
| Game → Modding | 297 | 466 | 44 | 5 | 允许 |
| Game → E2d | 56 | 47 | 3 | 4 | 允许（`LevelLoader`、`BakedLevelLoader`、`TerrainColliderCooking`） |
| Game → MentalTools | 3 | 3 | 1 | 2 | 允许（`LevelLoader`） |

E2d 和 MentalTools 不引用任何一方程序集，各自单独编译 0 错误；这两个已先行拆出（H4f，见[第三方程序集](../../implemented/architecture/2026-12-07-third-party-assemblies.md)），下文只剩 Game 和 Desktop。唯一的环是 Game → Desktop，共 64 行，指向 4 个类型（行号是 `main` 上的路径；Editor 里 `compile` 报 Game 62 个错误、Desktop 21 个错误，两个玩家配置各 57 和 0 个）：

| 目标 | 行 / 文件 | 调用方（`file:line`） |
|---|---|---|
| `TrackpadInput`（静态类） | 41 / 13 | `IngameCamera.cs:771–845`（13 行）、`ScrollList.cs:262,273,280`、`ExtendedScrollList.cs:268,279,286`、`PartListing.cs:839–859`、`Ui/RuntimeUi.cs:355,368,371`、`PageScroller.cs:147,149`、`PageSelector.cs:409`、`LevelSelector.cs:130`、`CompactEpisodeSelector.cs:556,560`、`KeyListener.cs:109`、`InputManager.cs:16`、`Desktop/ScrollPager.cs:27–47`、`Desktop/DisplayMetrics.cs:17` |
| `TrackpadSwipe` | 12 / 3 | `LevelSelector.cs:577,590,600,949`、`PageScroller.cs:117,136,145,157`、`PageSelector.cs:125,138,148,490` |
| `DesktopSettingsPanel` | 10 / 4 | `GuiManager.cs:368,370,376`、`KeyListener.cs:69`、`Desktop/DesktopGraphicsPipeline.cs:60`（`AddComponent<DesktopSettingsPanel>`）`,133`、`TestSupport/CutoverScreenSmokeTestSupport.cs:97,277,279,280`（仅 Editor） |
| `ScreenshotCapture` | 1 / 1 | `GameTime.cs:88` 读 `PinRealtime`（`#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR`） |

`ScrollPager`、`DisplayMetrics`、`DesktopGraphicsPipeline` 现在在 `Desktop/` 目录里，但 layout 已经把它们放进 Game（滚动翻页、显示度量、URP 引导移动端也用），所以它们对 `TrackpadInput`、`DesktopSettingsPanel` 的引用也算 Game → Desktop。反方向 Desktop 用到的 Game `internal` 成员有 19 处（`ScreenshotCapture.cs`：`HatchManager.SkipOnlineLoginForTests`/`InstallIdKey`、`NetworkManager.SkipNetworkChecksForTests`、`GameTime.CaptureRealtimeFrozen`、`CakeRaceMenu` 的 6 个状态属性、`WPFPrefs.PersistentDataPath`），另有 2 处写 `GameTime.CaptureRealtime` 的 `internal` setter（CS0272）。

### 每条环边的切法

按 layout 自己定的规则切："Desktop 只放真正的桌面代码……也被移动端用到，放进 Game"。按这条规则，有 3 个文件 layout 放错了：

- **`TrackpadInput` → Game（`RiseAndSwine.Core`，和 `InputManager` 一起）**。它是所有平台的滚动输入：在 macOS IL2CPP 播放器上读原生桥，其他平台退回 `InputManager.MouseScroll`；Game 的滚动列表、相机、翻页在移动端也每帧调用它。原生轮询只是一个 `#if UNITY_STANDALONE_OSX && !UNITY_EDITOR && ENABLE_IL2CPP` 里的 `DllImport("__Internal")`，放在 Game 里没有问题。phase-h 表里"把原生轮询隔到输入接缝后面"对拆分不是必需的，留给以后真有桌面专用输入时再做。
- **`TrackpadSwipe` → Game（`RiseAndSwine.Ui`，和 `ScrollPager` 一起）**。它是三个翻页界面共用的翻页逻辑，只读 `TrackpadInput`、`InputManager`、`GuiManager` 和设置面板是否打开。
- **`DesktopSettingsPanel` → Game（`RiseAndSwine.Menus`，和 `SettingsPopup` 一起）**。它是所有平台的设置界面：类注释写明触屏设备从游戏自己的 Settings 弹窗底部的按钮进入，`GuiManager.OverlayCapturesPointer` 专门处理触点。它只依赖 Game（`SettingsPopup`、`RuntimeUi`、`Localizer`、`GraphicsOptions`）。

三个都是纯移动：文件连 `.meta` 一起 `git mv`（GUID 不变；三者都没有资源按 GUID 引用，`DesktopSettingsPanel` 只在运行时 `AddComponent`），只改 namespace 和 `using`。`layout.json` 里这 3 个条目的修改已交给 namespace pass 的 runbook PR，pass 直接把它们放进 Game；只有 pass 在这项修改之前执行，才需要下面的 C1。`--place` 试算这三个移动之后剩下：

- **`GameTime` → `ScreenshotCapture.PinRealtime`**：把这个开关搬进 `GameTime`，与已有的 `CaptureRealtime`、`CaptureRealtimeFrozen` 并列，同样放在 `#if DEVELOPMENT_BUILD || UNITY_EDITOR` 里，`ScreenshotCapture` 在原来写 `PinRealtime` 的两处（`ScreenshotCapture.cs:165` 设置、`:299` 清除）改写 `GameTime` 的开关。读写的时刻和值不变；发行播放器的 IL 不变。
- **19 处 `internal` 成员加 2 处 `internal` setter**：Game 加一行 `[assembly: InternalsVisibleTo("RiseAndSwine.Desktop")]`（新文件 `Assets/Scripts/Game/Core/AssemblyInfo.cs`）。这些是只给测试和截图用的钩子，改成 `public` 会把它们变成模组作者看得到的 API；`InternalsVisibleTo` 只影响编译期可见性。拆分前它指向一个不存在的程序集，没有任何作用，所以可以和上一条同批落地。

切完之后 Desktop 只剩 `ScreenshotCapture.cs`（3256 行，只在 Editor 和 Development Build 里编译，发行播放器里是空程序集）。Desktop 引用 Game、Modding（`AnimationPlayback`）、URP Runtime、TextMeshPro、`UnityEngine.UI`，不需要 E2d、MentalTools、Messages。

### 拆分时必须跟着改的

**脚本身份与资源。** prefab、场景、`.anim` 里的 `m_Script: {fileID: 11500000, guid: <脚本 GUID>, type: 3}` 指向 `.cs` 文件的 MonoScript 资产；MonoScript 的类名、namespace、程序集名是导入时从脚本所在程序集算出来的，存在 `Library` 里，不在 Git 里。asmdef PR 不移动任何文件，GUID 不变，所有 prefab 和场景照常绑定。会变的是：

- **`m_EditorClassIdentifier`**：Unity 6 每次保存都写成 `<程序集>::<全名>`（例如已有的 `RiseAndSwine.Modding::RiseAndSwine.Modding.AnimationPlayback`）。今天仓库里 402 个文件 3658 处 `Assembly-CSharp::`，全是 Game 的类型（`SpineBakedRenderer` 1664、`WorldTextLayout` 1235、`BakedLevel` 277、`CameraPreview` 277、`SpineCompactPlayback` 126、`SpineCompactSpecialBone` 69、`SpineCompactBoneOverride` 5、`SpineCompactLootCrate` 4、`RcasRendererFeature` 1）；E2d 的 3 个组件（22 个 prefab）和 MentalTools 的 `BezierCurve`/`BezierMesh` 的标识是空串，Desktop 的类型没有资源。加载不读这个字段，但 `LevelBaker.BakeAll()` 写的是新程序集名，277 个烘焙关卡逐字节检查会失败。asmdef PR 在同一提交里把这 3658 处的程序集部分改成 `RiseAndSwine.Game`，复用 `namespace_pass.py` 的结构化改写（只改 MonoBehaviour 文档里 `m_Script` 正是该类型脚本的那一处，先核对该行恰好是解析出的键值），程序集名作参数。
- **`m_parameters` 的 `typeName`** 存 `Type.FullName`，不含程序集，不受影响。一方代码没有 `[SerializeReference]`（YAML 里 49 处都是包的类型），不需要 `[MovedFrom]`。
- **AssetBundle 和播放器数据**：构建时 Unity 把每个用到的 MonoScript 序列化进 bundle（类名、namespace、程序集名，`Assembly-CSharp.dll`），运行时按这三项找类型，不按 GUID。身份不匹配的 bundle 加载后物件缺脚本（missing script）。发行构建每次都由 `ReleaseBuildSteps.StageAssetBundles` 重建，Linux CI 每次 `stage-bundles`，`MacReplayBuild` 也自己暂存，这些安全。不安全的是本地 Unity 检查，见下一节。

### 本地检查里暂存的 bundle（namespace pass 之前就要解决）

Editor Play 模式（物理回放、PlayMode 冒烟）读 `Assets/StreamingAssets/AssetBundles` 里暂存的 bundle，这个目录被 Git 忽略（`.gitignore` 的 `/[Aa]ssets/[Ss]treaming[Aa]ssets/AssetBundles/*`）。`local-unity-check.sh` 先检出 `origin/main` 再合并 PR（`:152–161`），在合并后的树上重编译并跑测试（`:235–266`），退出时 trap 回到 `origin/main`（`:60–65`），但从不重建、也不还原暂存的 bundle。于是两个方向都会出错：改了脚本身份的 PR 用旧身份的 bundle 测试（找不到脚本，看起来像物理回归）；它跑完之后，下一次 `main` 或无关 PR 的检查又用上了为新身份构建的 bundle。**namespace pass 有同样的问题**：它改变 602 个类型的 namespace，而 namespace 也是 bundle 里脚本身份的一部分；pass 在拆分之前执行，所以这一步必须在 pass 之前落地（下表的 T0），S 直接沿用。

T0 改 `local-unity-check.sh`，按身份键在每次运行里重建，而不是在退出时还原：

- 在合并后的树重编译成功之后、任何测试进入 Play 模式之前，由常驻 Editor 计算键：`MonoImporter.GetAllRuntimeMonoScripts()` 里每个脚本 `GetClass()` 的程序集名和全名排序后，加上 bundle 内容的依赖哈希（`AssetDatabase.GetAllAssetBundleNames()` 的每个资产及其递归依赖的 `AssetDatabase.GetAssetDependencyHash`），整体取哈希。全部走 Unity API，不解析文本。
- 键与暂存目录旁记录的键（`Library/rs-staged-bundles.key`）不同就重新暂存：常驻 Editor 执行 `ReleaseBuildSteps.StageAssetBundles(EditorUserBuildSettings.activeBuildTarget, Library/AssetBundles/<target>)`，即 `Assets/Build AssetBundles` 菜单做的事，然后写入新键。暂存失败就让检查失败，不带着旧 bundle 继续。
- 最近两个键的暂存结果留在 `Library/rs-bundle-cache/<key>/`，命中时直接拷回，`main` 和改身份的 PR 交替运行时不必每次重建。
- 选择"每次运行按键重建"而不是"退出时还原 main 的 bundle"：SIGKILL 会跳过 trap（脚本开头已经为此补救 merge），而按键检查不依赖上一次运行是否正常退出；它也顺带补上 PR 改了 bundle 内容却不重建的老漏洞。

**按程序集名找类型的代码**（`runtime` 的结果）：

- 79 处 `Type.GetType("X, Assembly-CSharp")` 常量（Editor 2 处、测试 77 处，加上 namespace pass 之后的 `local-unity-check.sh` 的 `EVAL_SITES`），指向的全是 Game 的类型。asmdef PR 用同一个语义改写把程序集部分改成 `RiseAndSwine.Game`，必须与 asmdef 在同一提交，因为类型就在这一刻换程序集。之后测试程序集可以直接引用 `RiseAndSwine.Game`，可另开 PR 把这些字符串换成 `typeof`。
- `Assets/Tests/AnimationEditor/GameTypeByName.cs:20` 按名字 `"Assembly-CSharp"` 找程序集：改成 `RiseAndSwine.Game`，同上。
- `Replay/SimWorld.cs` 的 describe 已随 H4f 改成只描述 Game、E2d、MentalTools 三个程序集之一的组件（[第三方程序集](../../implemented/architecture/2026-12-07-third-party-assemblies.md)）；Game 不能引用 Desktop，而 Desktop 唯一的组件 `ScreenshotCapture` 只在 `-rs-capture` 时创建，不会和 SimHost 同时出现。
- `Replay/SimAttempt.cs:541` 遍历 `typeof(EventManager).Assembly.GetTypes()` 订阅事件：事件类型全在 Game（E2d、MentalTools 看不到 `EventManager`，`ScreenshotCapture` 不定义事件），集合不变。Game 内类型的相对顺序也不变，而且记录按发送顺序，与订阅顺序无关。
- `LevelDataNameTests.AttributeType.Assembly.GetTypes()`：只看带 `[LevelDataName]` 的成员，第三方代码没有，结果不变。
- `ComponentHelper.GetComponentTypeByName` 按 `AppDomain.GetAssemblies()` 的顺序取第一个同名组件。拆分会改变 Game 在程序集列表里的位置。与 Game 组件短名相同的只有 `Button`（`UnityEngine.UI.Button`）、`GridLayout`（`UnityEngine.GridLayout`）和 6 个 TestSupport 的嵌套 `Runner`（都在 Game 里）；277 个关卡数据文件里的 4270 个组件条目只用到 31 个短名，不含这三个。MentalTools 的 `BezierCurve`、`BezierMesh` 各被关卡数据引用 15 次，`GetComponent(string)` 和 `ComponentHelper` 都能跨程序集找到：NameGuards 的 `ComponentLookupTests` 用的探针本来就在另一个 asmdef 里。

**`link.xml`**：E2d、MentalTools 的两行 `preserve="all"` 已随 H4f 加上；S 把 `<assembly fullname="Assembly-CSharp" preserve="all"/>` 换成 Game、Desktop 各一行 `preserve="all"`（`MethodCaller`、`ObjectDeserializer` 的反射，MentalTools 的组件由关卡数据按名字加上并按字段名赋值）。不保留 `Assembly-CSharp` 那一行：拆分后不存在这个程序集，UnityLinker 对 link.xml 里解析不到的程序集是否报错没有验证过，不要留下这个问题。IL2CPP 的 `stripEngineCode: 1` 和默认托管裁剪级别不变；iOS、macOS 都编译全部四个程序集（不设平台限制，和今天一样）。

**asmdef 内容**：

| 程序集 | 位置 | references |
|---|---|---|
| `RiseAndSwine.ThirdParty.MentalTools` | `Assets/Scripts/Assembly-CSharp/MentalTools/`（已落地，H4f） | 无 |
| `RiseAndSwine.ThirdParty.E2d` | `Assets/Scripts/Assembly-CSharp/`（嵌套的 MentalTools asmdef 优先；已落地，H4f） | 无 |
| `RiseAndSwine.Game` | `Assets/Scripts/Game/` | Messages、Modding、ModLoader、E2d、MentalTools、`Unity.InputSystem`、`Unity.RenderPipelines.Core.Runtime`、`Unity.RenderPipelines.Universal.Runtime`、`Unity.TextMeshPro`、`UnityEngine.UI` |
| `RiseAndSwine.Desktop` | `Assets/Scripts/Desktop/` | Game、Modding、`Unity.RenderPipelines.Universal.Runtime`、`Unity.TextMeshPro`、`UnityEngine.UI` |

这张表就是 `plan.json`，S 照它写 asmdef。`UnityEngine.UI` 是收紧后的 `compile` 查出来的：`TMP_Text` 继承 `UnityEngine.UI` 的 `MaskableGraphic`，少了它 Game 报 136 个错误（CS0012 等）。

全部 `autoReferenced: true`（`Assembly-CSharp-Editor` 自动引用它们，Editor 代码不用改）、`allowUnsafeCode: false`（今天没有 unsafe 代码，`compile` 按 false 编译通过）、无平台限制、无 `defineConstraints`/`versionDefines`；按名字引用，和仓库已有的 asmdef 一致。`Newtonsoft.Json` 是自动引用的预编译 DLL，不用写。asmdef 和 Assembly-CSharp 用同一组全局宏（快照里的 rsp 逐项相同），所以 `#if` 分支不变。

**工具**（都以 `Assembly-CSharp` 为锚点）：

- namecheck 的 `GameCode`：H4f 已让它按 `ScriptAssemblies`（最近的 `.asmdef`/`.asmref` 决定程序集）判定，带 vendored 时包含两个第三方程序集；T1 把范围改成"`ScriptAssemblies` 算出是 `GameCode.Assemblies`（Assembly-CSharp、`RiseAndSwine.Game`、`RiseAndSwine.Desktop`）之一的"`Assets/Scripts` 一方文件，拆分前后集合相同（今天两者正好是没有 asmdef 的一方文件）；`GameCode.CheckScope` 不允许它悄悄变小：`Assets/Scripts` 下的一方脚本，所在程序集既不是游戏的、也不在 `GameCode.OtherAssemblies`（Messages、Modding、ModLoader）、不是第三方也不是 Editor 程序集，就报问题（一个名字不对的 asmdef 盖住 `Desktop/` 或 `Game/` 下任何一个子目录都会被发现，只锚一个文件做不到）；游戏代码里没有 `BasePart.cs` 也报问题。自测两条：在 fixture 的 `Game/`、`Desktop/` 放上这两个名字的 asmdef，文件列表与之前逐项相同且整套检查无问题；`Game/`、`Desktop/`、`Game/Ui/` 各放一个别的名字的 asmdef，都报这条问题。[namecheck 不依赖位置](../../implemented/process/2026-12-04-namecheck-location-independent.md)说"拆 asmdef 时检查范围跟着程序集走"，T1 之前的写法会让范围变成空集。
- `compile-check.py`（`find_dags`、`plan_player` 以 `Assembly-CSharp.rsp` 找 DAG 和作模板）、`snapshot_inputs.py`（只保存玩家的 `Assembly-CSharp.rsp`）、`compare_il.py`（玩家宏取自同一文件）、`NamespacePass/Workspace.cs`（`Players`、`InPlayer`）：T1 改成以"游戏程序集"的 rsp 为锚点（`tools/ci/game_assembly.py`，C# 的 `Workspace` 照同一规则）。不是简单的"`Assembly-CSharp.rsp` 不存在时用 `RiseAndSwine.Game.rsp`"：Bee 的 DAG 目录会留着 Unity 已不再编译的程序集的 rsp，集成 worktree 又在拆分前后的树之间来回检出，所以两个名字都有文件时按该 DAG 的 `Library/Bee/<dag>-inputdata.json`（Unity 每次规划 DAG 都重写，列出当前编译的程序集）取；不按修改时间：Bee 只在 rsp 文本变化时才重写它，worktree 回到编译过的树时，当前的 rsp 反而可能更旧（审阅时在集成 worktree 上看到各 rsp 的修改时间各不相同）。快照没有 inputdata，但只留当前程序集的 rsp，那里取较新的；inputdata 存在却读不出时报错，不猜；`dag.json` 只列当前编译的程序集，`compare_il.py` 的 `--paths` 和宏表按其中的游戏程序集名取。`compile-check.py` 的玩家模板优先取与 Editor 模板同名的玩家 rsp，玩家 DAG 还停在拆分前时退回旧名字的那个（全局宏相同；多出的包引用只会让玩家配置更宽松，不会误报）。拆分前对同一份输入输出不变：`compile-check.py --verbose` 新旧脚本的结果逐行相同（排序后），`compare_il.py` 对同一快照 base=head 的结果相同。拆分后集成 Editor 编译过一次新程序集，再刷新快照，`compile-check.py` 才能检查它们。
- `affected.py`：`Assets/Scripts` 下任何 `.asmdef`、`.asmref` 的改动都触发整关重烘焙（它决定烘焙输入脚本的程序集名），已随 H4f 落地。
- IL 证明（T2）。现在的 `compare_il.py` 用一份编译输入（一个 DAG 的 `jobs`，`:358–372`）编译两边，拆分前后程序集集合和每个程序集的 rsp 都不同，这样做不成立。T2 要：
  - **每边自己的编译输入**：`--base-inputs`、`--head-inputs` 各指一个 compile-input 快照，分别取自已编译过该树的 Editor。基线就是 `main` 的快照；头部快照只能在 Unity 编译过拆分后的树之后得到，所以 T0 同时给 `local-unity-check.sh` 加一个选项：重编译成功之后、测试改动 `Assets` 之前，按合并树的 key 调 `snapshot_inputs.py create`（它本来就要求 worktree 正处在该树且无本地改动）。S 的本地检查先跑一次拿到头部快照，再跑 IL 证明，最后才合并；不是合并后才刷新快照。
  - **拆分模式**：基线的 `Assembly-CSharp` 和头部四个程序集的并集按类型全名比较，类型引用的程序集作用域按映射规范化，Unity 生成的 MonoScript 表和 `TypeManagerV2` 注册表按类型取并集比较；其余程序集（Editor、测试）按名字一一比较，各用自己那边的 rsp。
  - **字符串迁移白名单**：S 有意改 `ldstr` 操作数和常量字段值：79 处 `"…, Assembly-CSharp"` → `"…, RiseAndSwine.Game"`，`GameTypeByName.Find` 里的 `"Assembly-CSharp"` → `"RiseAndSwine.Game"`（`GameTypeByName.cs:20`）。改写工具在改写时写出白名单（程序集、方法或字段、旧值、新值），证明要求每一条恰好出现一次，任何不在单子上的字符串差异、方法体差异、类型集合差异都拒绝。自测覆盖：只换作用域的接受，白名单里的迁移接受，同一方法里另一个字符串被改就拒绝。
  - **T2 的实现**（`SourceProof il --split-names`，`tools/format/SourceProof/IlSplit.cs`；`compare_il.py --split FROM=TO,... --base-inputs --head-inputs --strings`）：两边所有程序集里，对拆分涉及的程序集（基线的 Assembly-CSharp、头部的 Game、Desktop）的类型引用一律写成作用域 `<split>`，对它们的程序集引用合成一行；各部分的类型全名不许重叠，所以 `<split>` 仍唯一确定一个类型。被拆的程序集与各部分的并集比较：程序集级的特性、安全声明、程序集引用按集合比（每个部分的都必须是基线的，合起来等于基线的）；顶层类型按名字排序，每个类型只能在一个部分里，例外是编译器和 Unity 的每程序集辅助类型（`<Module>`、`<PrivateImplementationDetails>`、嵌入的特性、MonoScript 表类、注册类及其模块初始化器），它们的成员取各部分并集后排序比较；MonoScript 表解码后取并集，各表的 `TotalFiles`/`TotalTypes` 先对照解码结果核对再屏蔽；注册类改名为 `<split>__SFR`，键（`Assembly_CSharp____X`，带点的程序集名写成 `RiseAndSwine__Game____X`）和 `"X, Assembly-CSharp"` 写成 `<split>`，分块方法和对它们的调用去掉，注册列表跨部分合并排序（类型少的程序集生成器不分块、直接在 `Register` 里调用，同样计入）。白名单条目是（基线程序集，类型或 `类型::成员`，旧值，新值），在基线上先改写；编辑器配置要求恰好出现条目数那么多次，玩家配置至多（`#if` 可能编掉）。白名单只管基线改写成什么；头部还要单独查：头部任何程序集里仍写着被拆程序集名的字符串（`ldstr` 或常量，`"X, Assembly-CSharp"` 或 `"Assembly-CSharp"`）都算差异，因为改写漏掉的字符串两边转储相同、证明看不出，拆分后却查不到类型；`"X, 部分"` 必须是该部分定义的类型，否则就是改写写错了部分（白名单由同一个工具写出，对照不出来）。演练不改字符串，`compare_il.py --synthesize-split` 因此给 SourceProof 加 `--keep-old-names`。`--split-names` 第一个名字是被拆的程序集。合并比较的辅助类型只认编译器的（尖括号名字、带 `EmbeddedAttribute` 的）和 Unity 的 MonoScript 表类、注册类、`__UnityModuleInitialization`，不认任意 `[CompilerGenerated]` 类型（否则两个部分里同名的游戏类型会被并成一个）。`--synthesize-split PLAN` 是演练：头部用基线的编译输入，按 `plan.json` 的目录切分 Assembly-CSharp 的源文件、按各 asmdef 的引用过滤引用（Unity 就是这样从 Assembly-CSharp 的命令行派生 asmdef 的命令行），引用过 Assembly-CSharp 的程序集（Assembly-CSharp-Editor）改为引用每个部分。
  - **对当前 `main` 的演练**（`9a763303`，加上 C2 的两行 `InternalsVisibleTo`）：`compare_il.py --split Assembly-CSharp=RiseAndSwine.Game,RiseAndSwine.Desktop --synthesize-split plan.json --player-dag 200000P` 在 editor、macos-il2cpp、ios-il2cpp 三个配置里 36 个程序集全部相同（editor 里 671 个顶层类型、639 个 MonoScript 文件、546 个注册）。演练先后查出四件事，都已处理：`plan.json` 的 Game 少了 `RiseAndSwine.ModLoader`（ModLoader 的 asmdef 晚于这份计划）；ModLoader 只对 `Assembly-CSharp` 开了 `InternalsVisibleTo`，Game 用到它的 internal 成员，C2 的 PR 加了 `RiseAndSwine.Game` 那一行（`Assembly-CSharp` 那一行在 S 之后的跟进里删，否则 S 的证明会看到 ModLoader 的特性变化）；注册键里程序集名的点写成双下划线；只有一个注册的程序集不分块。

**`[RuntimeInitializeOnLoadMethod]`**：拆分后同一加载阶段内不同程序集的方法顺序 Unity 不保证。[目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md) 的 P6 已逐个核对，同一加载阶段内没有依赖；Desktop 里只剩 `ScreenshotCapture.Bootstrap`，它在 P6 的清单里。上面的切法不新增这样的方法。

### PR 顺序（T0 在 namespace pass 之前，其余在它合并之后）

每个 PR 只做一件事，前一个合并后再开下一个。所有改 C# 的 PR 推送前跑 `compile-check.py`（必须 `no errors`）和 `tools/check.py`。

| PR | 内容 | 怎么证明中立 |
|---|---|---|
| T0 `ci/staged-bundle-identity`（namespace pass **之前**） | `local-unity-check.sh` 按身份键重建和缓存暂存 bundle；可选地在重编译后捕获 compile-input 快照（已落地，`tools/ci/staged_bundles.py`） | 在集成 worktree 上连续跑：`main`、一个只改 namespace 的试验分支、再 `main`，第二次和第三次都重新暂存（或命中缓存）且回放严格哈希与 `main` 相同；键不变时不重建 |
| C1 `refactor/shared-input-in-game`（只在 pass 先于 layout 修改执行时需要） | `TrackpadInput`、`TrackpadSwipe`、`DesktopSettingsPanel` 连 `.meta` 移进 Game 的 Core、Ui、Menus，改 namespace，删掉 Game 文件里不再需要的 `using RiseAndSwine.Desktop;`（拆分后 Game 看不到这个 namespace，留着就是 CS0246；同一程序集里 `compile-check.py` 发现不了，`AssemblySplit compile` 能）。pass 前改了 layout 就不需要这个 PR（实际如此：三个类型随 namespace pass 进了 Game，没有单独的 C1） | `compare_il.py --namespace-map`（3 个类型的映射）全部相同；`AssemblySplit graph` 只剩 `GameTime → ScreenshotCapture`；本地 Unity 检查；设置面板和翻页界面的 `tools/screenshots` 截图对比 |
| C2 `refactor/capture-pin-in-gametime` | `PinRealtime` 搬进 `GameTime`（已落地，`GameTime.CapturePinRealtime`）；Game 加 `InternalsVisibleTo("RiseAndSwine.Desktop")`（另开小 PR，必须在 S 之前，S 的 IL 证明才不必接受新的程序集特性）（`SimWorld` 的程序集判断已随 H4f 落地） | `compare_il.py`：IL 有意改变，差异只能出现在 `GameTime.Update`、新属性、`ScreenshotCapture` 写开关的两个方法和新的程序集特性上，其余全部相同（发行播放器配置里 `GameTime`、`ScreenshotCapture` 在 `#if` 外的部分不变）；改变的方法附 `SourceProof paths` 输出给审阅者；`AssemblySplit compile --define DEVELOPMENT_BUILD` 无错误；Editor 截图采集（`capture.py --editor`）结果不变；本地 Unity 检查 |
| T1 `ci/assembly-split-tools` | `GameCode` 范围和空集自测、四个工具的 rsp 锚点（`affected.py` 的 asmdef 触发已随 H4f 落地）。已开 PR，叠在 H4f 上 | 工具自测；拆分前对同一快照输出不变（`GameCode` 文件列表、`compile-check.py`、`compare_il.py` 结果逐项相同） |
| T2 `ci/split-il-proof` | `compare_il.py --base-inputs/--head-inputs`、`SourceProof il` 拆分模式和字符串迁移白名单（已开 PR；对 `main` 的演练见上） | 自测覆盖：只换作用域的接受；白名单内的迁移接受；白名单外的字符串、方法体或类型集合差异都拒绝；两边用同一快照时结果与现在的 `compare_il.py` 相同 |
| S `refactor/assembly-split` | 由 `tools/format/assembly_split.py` 一条命令生成（见下面的 runbook）：Game、Desktop 两个 `.asmdef`（新的随机 GUID `.meta`；E2d、MentalTools 已随 H4f 落地）、`link.xml`、79 处字符串和 `GameTypeByName`、`EVAL_SITES`、3658 处 `m_EditorClassIdentifier`。不移动文件，不改任何方法体 | 推送前在 S 的分支上 `AssemblySplit compile` 无错误（读真实的 asmdef 文件，含 `DEVELOPMENT_BUILD`、`RS_PLAYER_REPLAY`）；`check.py`；本地 Unity 检查（T0 按新身份重新暂存 bundle，并捕获头部快照）；用两边各自的快照跑拆分 IL 证明和白名单；本地 Unity 检查本身（编译、EditMode 含 NameGuards、PlayMode 冒烟、物理回放严格哈希、整关重烘焙无差异）；CI 的 Linux（全新 bundle）、iOS 构建和 macOS IL2CPP 回放播放器严格哈希；另一家模型审阅 |
| 收尾 | 本 note 移到 `implemented/`；之后第一次本地检查由 T0 自动按 `main` 的身份重新暂存 | `compile-check.py` 能看到四个新程序集 |

### S 的 runbook

S 改所有 prefab、场景和测试里的程序集名，几乎每个开着的 PR 都会和它冲突（12-09 的 36 个开着的 PR 里有 14 个新增了写着 `Assembly-CSharp` 的行：PressAction 批次的 prefab 标识、测试里的 `Type.GetType` 字符串），所以 S 一次做完，做的时候队列先清空或暂停。改写由 `tools/format/assembly_split.py` 一条命令完成（工具 PR：`chore/h4d-split-tool`），步骤如下：

1. 前置都已合并：T1、T2、C2（两行 `InternalsVisibleTo`）、本工具 PR。在最新的 `main` 上重跑演练，必须全部相同、无错误；演练不过就先修计划或代码，不开 S：
   ```sh
   # bash：zsh 不按空格拆 ${d:+--define $d}，DEVELOPMENT_BUILD 那两轮会只打印用法
   python3 -I tools/format/compare_il.py --player-dag 200000P --player-define-sets \
       --split Assembly-CSharp=RiseAndSwine.Game,RiseAndSwine.Desktop \
       --synthesize-split tools/analysis/AssemblySplit/plan.json \
       --base origin/main --head origin/main --work /private/tmp/rs-h4d-dry
   for d in "" DEVELOPMENT_BUILD RS_PLAYER_REPLAY; do
     dotnet run --project tools/analysis/AssemblySplit -c Release -- compile --root . --player-dag 200000P ${d:+--define $d}
   done
   dotnet run --project tools/analysis/AssemblySplit -c Release -- runtime --root .   # 有新的按程序集查找就补进下面的表再决定
   ```
2. **一条命令做出 S**：从刚拉取的 `origin/main` 建分支 `refactor/assembly-split`，运行
   ```sh
   python3 -I tools/format/assembly_split.py --work /private/tmp/rs-assembly-split
   ```
   它做三个提交：(1) 拆分本身：按 `plan.json` 写 Game、Desktop 两个 asmdef（新的随机 GUID `.meta`），`link.xml` 的 `Assembly-CSharp` 一行换成两行，`AssemblySplit sites` 用编译器找出的每个写着 `Assembly-CSharp` 的 C# 字面量（`"T, Assembly-CSharp"` 写定义 `T` 的那个部分，裸的 `"Assembly-CSharp"` 和拼接用的 `", Assembly-CSharp"` 写 Game，`InternalsVisibleTo` 不动，其余文本不动并列出），`local-unity-check.sh` 送进 Editor 的类型名，以及资源里 `m_Script` 正是该类型脚本的每个 `m_EditorClassIdentifier`，并删掉 namecheck 第 32 条的清单 `known-assembly-csharp-strings.txt`（开拆前先核对它与要改写的字面量逐文件相等，不等就停）；(2) 手工决定的跟进（`FOLLOW_UPS`）：`StaticStateResetTests` 的程序集表加上 Desktop，`GameTypeByName` 的两条错误信息改成 Game，`local-unity-check.sh` 加 `RS_CAPTURE_INPUTS=1` 选项（重编译成功后、测试改动 `Assets` 之前，用被测树自己的 `snapshot_inputs.py create` 保存编译输入）；(3) 第 1 个提交进 `.git-blame-ignore-revs`。白名单写到 `<work>/strings.json`。随后自动检查：除保留项外再无 `Assembly-CSharp`（资源标识、C# 字面量、仓库文本），`check.py`，用真实 asmdef 的 `AssemblySplit compile`（含 `DEVELOPMENT_BUILD`、`RS_PLAYER_REPLAY`），工具自测，以及第 1 个提交的证明演练：`compare_il.py --synthesize-split ... --strings <白名单>`。带 `--strings` 时演练不再放过旧名字（见下文 12-09 的演练），所以它和真正的证明一样检查改写后的字符串和白名单，只是头部的编译输入是从基线的命令行按 asmdef 推出来的。`compile-check.py` 不跑：Unity 编译出两个新程序集之前，它编不了引用它们的 `Assembly-CSharp-Editor`，演练会编。输出最后一行是 `The split is committed and verified.` 才推送并开 PR（`needs-review`）。
3. 头部快照：S 改了 `local-unity-check.sh`，按脚本开头的规定要用 S 自己的副本跑一次本地检查，就在这一次带上 `RS_CAPTURE_INPUTS=1`：在 S 分支的 worktree 里，持编辑器锁，`RS_CAPTURE_INPUTS=1 tools/ci/local-unity-check.sh <S 的 PR 号> <集成 worktree>`。它在编译通过后把合并树的编译输入存成快照（`snapshot_inputs.py list` 里 rev 为合并提交的那一条）。
4. 证明：`compare_il.py --player-dag 200000P --split Assembly-CSharp=RiseAndSwine.Game,RiseAndSwine.Desktop --base-inputs <main 的快照> --head-inputs <第 3 步的快照> --strings <白名单> --base <S 的父提交> --head <S 的拆分提交> --work /private/tmp/rs-assembly-split/il`，必须全部相同、白名单每条都用上（编辑器配置恰好、玩家配置至多）。本地检查本身（编译、NameGuards、PlayMode 冒烟、回放严格哈希、整关重烘焙无差异）、CI 的 iOS 构建和 IL2CPP 回放播放器、另一家模型审阅都过了才合并。
   拆分证明只接受拆分本身带来的编译输入变化：base 和 head 之间除了新增的 `.asmdef` 以外，任何编译输入（改动的 asmdef、`.asmref`、插件 DLL、`csc.rsp`、`Packages`、ProjectSettings 里的宏）不同都拒绝；每个 head 程序集的编译参数与它在 base 里的对应程序集（零件对应 FROM）比较，除源文件、输出和拆分程序集之间的引用外，选项、宏、读取的插件/引擎/包程序集和分析器（按内容比较）都必须相同。这是 GPT 复审 #406/#444 合并时用反例找到的：之前两边各自的快照只和自己的修订比较，改宏、换插件 DLL 都会被当成拆分的一部分，报 0 处不同；main 上 #421 原本的 `--split` 同样有这个缺口。每侧的源文件清单也改为对照该侧修订的文件树，而不是检出目录。GPT 复查又补了三处：`ProjectVersion.txt` 也算编译输入；Unity 每个程序集各有一个以程序集命名的 `<程序集>.UnityAdditionalFile.txt`，拆分后改名是正常的，按角色和内容比较；Bee 节点的 Action（csc 的命令行本身，加上 `.rsp`、`.rsp2`）也要一致，其他 `@` 文件一律拒绝。`--synthesize-split` 用 FROM 的参数合成零件，所以 head 新增的 asmdef 必须正好是计划里的样子（每个零件一个、在计划的目录、引用按名字与计划相同、只有 name/rootNamespace/references 和空的 includePlatforms），带 versionDefines、defineConstraints 之类会改参数的键就拒绝；一个 asmdef 都没加的 head 是 runbook 第 1 步那种拆分前的演练，照常接受。第三轮：拆分工具（#490）会把 Unity 的默认值全部写出（autoReferenced 等），取默认值的键照常接受，非默认值才拒绝；同名的引用文件按路径区分；`.rsp2` 原样传给编译器、在导出的源码树里读，其中的相对路径按该侧修订里的文件比较；SourceProof 的拆分比较也按内容比较嵌入资源。
5. 合并后：namecheck 加一条规则，资源标识里不许再出现 `Assembly-CSharp::`（C# 字符串那一半在 S 之前就有了：namecheck 第 32 条，见下文 12-11 的"拆分前的字符串守卫"；S 的拆分提交删掉它的清单，之后它不许任何这类字符串）；删掉 ModLoader 的 `InternalsVisibleTo("Assembly-CSharp")`；本 note 移到 `implemented/`。

**12-09 在最新 `main`（`d0e87ec1`，`Assets` 与 `a61aa675` 相同）上的演练与试跑**（工具 PR 里做，未应用）：

- 第 1 步：证明演练 36 个程序集全部相同（editor 673 个顶层类型、642 个 MonoScript 文件、547 个注册；macOS IL2CPP 643/527、iOS IL2CPP 641/525）；`AssemblySplit compile` 三种宏组合都是 `no errors`；`graph` 一开始报了一条 `NOT ALLOWED`：`Game → (unplaced)`，是 ModLoader 的 26 个类型。`Groups` 认得 Messages、Modding，不认得后来才有的 ModLoader，补上之后没有不允许的边（`plan.json` 早已给 Game 列了 ModLoader，所以 `compile` 一直是对的，只有 `graph` 的归属错了）。
- 第 2 步在一个丢弃的分支上从头跑了三遍，第三遍全部通过、`36 assemblies compared as a split, 0 different`：102 个字面量（55 个文件），113 条 IL 字符串变化，`m_EditorClassIdentifier` 3795 处（409 个文件、37 个类型，全在 Game；Desktop 的类型没有资源），保留 3 处（`GameTypeByName` 的两条信息由跟进提交改，ModLoader 的 `InternalsVisibleTo`）。拆分提交 470 个文件。前两遍查出并修好四件事：
  - **ModLoader 的 `InternalsVisibleTo("Assembly-CSharp")` 会被 T2 的头部检查拦下**：T2 把头部任何程序集里等于 `"Assembly-CSharp"` 的字符串都当成漏改，属性参数也算；而这一行按上文要留到 S 之后再删（删了，ModLoader 的程序集特性就变了，证明同样不过）。现在头部检查跳过程序集级 `InternalsVisibleTo` 里正好是被拆程序集名的参数：它只影响编译期可见性，没人按它找类型。自测加了两条（放过这个特性；类型上的其他属性照样拦）。
  - **白名单的类型级条目和成员级条目重叠**：`WorldTextLayoutTests` 里同一个字符串一处在静态字段初始化器（类型级条目），一处在普通方法（成员级条目）；类型级条目先把两处都改了，成员级条目就找不到。`sites` 现在把与类型级条目同文本的成员条目也放宽到类型级。
  - **const 字段的条目写错了新值**（写成了程序集名而不是改写后的整串），已改。
  - **namecheck 在 linked worktree 里认错了游戏代码**：`SaveDirectoryChecks` 用 `Directory.Exists(".git")` 判断是不是仓库，worktree 里 `.git` 是文件，于是退回"`Assets/Scripts` 下不在任何 asmdef 目录里的脚本"这个给自测用的近似；拆分以后 Game、Desktop 都有 asmdef，近似变成空集，存档目录和 PlayerPrefs 检查报"游戏代码不声明 `WPFPrefs`"等 5 条。改成 `.git` 是文件或目录都算仓库，于是走 `GameCode.Files`（按 `ScriptAssemblies`，拆分前后文件相同）。拆分前在 worktree 里结果不变（`Namecheck passed`）。
  - 审阅（GPT）又查出两处，已改：(1) CLR 也接受逗号后没有空格或有多个空格的 `"T,Assembly-CSharp"`，T2 的头部检查和工具的 Editor 调用正则原来只认 `", "`，这样写的类型名在播放器里会悄悄查不到；现在都按 `,\s*` 认，SourceProof 自测加了两条。另外 `sites` 只用 Editor 的宏绑定字符串，只在播放器分支里的字符串（`#if !UNITY_EDITOR`）它看不见、改写也漏掉；现在扫描每个文件在 Editor 解析下被关掉的 `#if` 分支，里面有写着 `Assembly-CSharp` 的字符串就报问题（白名单表达不了只在播放器里出现的条目，只能先手工改掉）。今天没有这样的字符串。(2) `Widen` 原来按条目顺序放宽，`T/N`、`T/N::F`、`T` 这样的顺序会留下重叠的范围；现在每条都放宽到包含它的最外层类型级条目。新加 `AssemblySplit self-test`，CI 在 `format-selftests` 里跑。
  - 复审（GPT）又举出几种写法：带完整身份的 `Assembly.Load("Assembly-CSharp, Version=…")`、按裸名字加载后再按名字找 Desktop 的类型、Editor 脚本里带版本号的限定名、关掉的 `#if` 分支里的注释。不去为每个 API 建模（只有维护者一个用户），改成**拿不准就拒绝**：工具只改写三种它能确定的形式（`"T, Assembly-CSharp"`，空格随意、后面不跟任何限定；拼接用的 `", Assembly-CSharp"`；裸名字 `"Assembly-CSharp"` 只在逐个文件、按个数定下来的地方，即 `GameTypeByName` 1 处和 `StaticStateResetTests` 2 处，`Sites.s_bareSites`），其余任何写着 `Assembly-CSharp` 的字符串（完整身份、泛型名、别处的裸名字、文字说明）都报问题，工具停下，要先手工改掉；`GameTypeByName` 的两条错误信息单独列出（`s_messages`），留给跟进提交改。Editor 调用脚本里的任何其他提法、关掉的 `#if` 分支里的任何提法（注释也算，未解析的文本分不出注释和代码，拒绝的代价只是一次手改）同样拒绝。证明这一侧对应收紧：头部里在开头或逗号之后出现被拆程序集名（裸名字、完整身份、限定名、泛型里的限定名）都算漏改，白名单也不再接受带版本、文化、公钥的条目。SourceProof、`AssemblySplit`、`assembly_split.py` 的自测各加了对应用例。今天 `main` 上没有任何被拒绝的写法（`sites`：102 个字面量、0 个问题，保留 3 处）。
  - 另外：`compile-check.py` 在拆分后的树上报 68 个错误，全是 `Assembly-CSharp-Editor` 找不到游戏类型，原因见第 2 步，所以工具不跑它。
- 计数比上文（`9a763303`）多：字面量 79 → 102，标识 3658/402 → 3795/409（PressAction 批次的组件）。都由工具按当时的树算，不手数。

**12-11 就绪检查（`main` `a5c07fc9`，快照 `759064f5` = `4debf371`；其后只改了两个 Game 文件的内容，文件列表不变）**：

- 计划仍然有效。`plan.json` 按目录归属，没有失效的文件：Game 702 个文件、Desktop 1 个（只剩 `ScreenshotCapture.cs`），未归属 0。`graph` 没有 `NOT ALLOWED` 的边；跨边的 `internal` 成员 56 处，都已由 `InternalsVisibleTo` 覆盖（Desktop → Game 42 处由 Game 的 `InternalsVisibleTo("RiseAndSwine.Desktop")` 覆盖；Game → ModLoader 14 处由 ModLoader 已列出的 `RiseAndSwine.Game` 覆盖）。`compile` 在无宏、`DEVELOPMENT_BUILD`、`RS_PLAYER_REPLAY` 下都是 `no errors`。
- 证明演练（第 1 步，加 `--player-define-sets`）：44 个程序集全部相同（editor 726 个顶层类型、695 个 MonoScript 文件；macOS IL2CPP 684、iOS IL2CPP 682、回放播放器 687、截图构建 685），约 2.5 分钟。
- `sites` 报了 1 个问题，挡住了第 2 步：`PartFieldSampleTestSupport.cs:121` 的裸名字 `"Assembly-CSharp"`（I2-7 的零件字段样本，12-10 新增）。它是 `GetName().Name` 比较，拆分后指 Game，而同一行的 `RiseAndSwine.` 前缀判断已经包含 Game 和 Desktop。处理：加进 `Sites.s_bareSites`（拆分提交把它改成 Game，IL 证明照常核对这条字符串迁移），`FOLLOW_UPS` 再删掉多余的比较和过时的注释；不在拆分之前改 Game 代码。之后 `sites`：103 个字面量（57 个文件）、114 条 IL 字符串变化、保留 3 处、0 个问题。
- `assembly_split.py` 的证明演练原来不带 `--player-define-sets`，回放播放器（`RS_PLAYER_REPLAY`）和截图构建的配置没有比；现在带上。
- 第 2 步在丢弃的分支上完整跑了一遍（约 7 分钟），最后一行 `The split is committed and verified.`：拆分提交 490 个文件（2 个 asmdef 及其 `.meta`、`link.xml`、57 个 C# 文件、`local-unity-check.sh`、396 个 prefab、30 个场景、1 个 asset），`m_EditorClassIdentifier` 3880 处、78 个类型，全在 Game；改写后 `sites --after-split` 只剩保留的 ModLoader `InternalsVisibleTo`；`check.py`、三种宏组合的 `compile`、各工具自测、44 个程序集的证明演练都通过。
- **叠在 #532（删除二进制关卡路径）上**：#532 和 `main` 有冲突，在一个合并了 `main` 的临时树上量（冲突取 #532 的一侧）。#532 删 11 个 C# 文件，`main` 的快照列着它们，`AssemblySplit` 和 `compare_il.py --split` 都要求快照的文件列表与树相同，所以用从 `main` 的快照删掉这 11 个文件的临时快照（只用于度量）。结果：Game 697 个文件；`graph` 没有不允许的边；`compile` 三种宏组合 `no errors`；证明演练 44 个程序集全部相同；`sites` 98 个字面量、109 条 IL 字符串变化，问题仍只有上面那一条（本 PR 已解决）；运行期查找 127 → 117，`ComponentHelper` 的 `GetAssemblies` 和 `LevelDataNameTests` 两条决定随文件一起消失，`link.xml` 的理由少了 `ObjectDeserializer`。S 本身几乎不变小：它不移动文件，#532 删掉的东西本来就不在 S 的改写里。缩小的是 2a 的移动：Replay 从 10 个文件变成 9 个（`LevelSceneSnapshot` 删除），`PhysicsReplay.cs` 从 2214 行变成 1785 行，Editor 里的 `LevelBaker` 和平价检查整体消失，不再需要搬。
- **2a 的移动**（S 之后，一次一个，`plan-2a.json`，见 [tools/analysis/README.md](../../../../tools/analysis/README.md)）：`graph --plan plan-2a.json --place PhysicsReplay.cs=RiseAndSwine.Replay --place ReplayFixture.cs=RiseAndSwine.Game` 只报三条要先切的边，#532 前后相同：Game → `PhysicsReplay`（`BundleDataObject.cs:62,65`、`Contraption.cs:577`、`WPFPrefs.cs:61`，都只在 Editor）、`PhysicsReplay` → `TestTimeout`（TestSupport，`:972–992`）、`SpineCompactPlayback.cs:186` → `GameTime.RealTimeDelta`。`compile` 其余的错误全是 CS0122（以及由它引起的 CS0311），即 Game 的 `internal` 成员：Replay 用到 26 个、TestSupport 62 个，TestSupport 还用到 ModLoader 的 1 个；各自的 `InternalsVisibleTo` 能解决。Game 不引用 TestSupport。`AssemblySplit` 只读 `Assembly-CSharp`，S 合并后就量不了这些移动；第一个移动 PR 先给 `graph`/`compile` 加源程序集参数（`RiseAndSwine.Game`），用 S 的头部快照验证。
- **2a 的三条前置切边（12-11，`refactor/h5-2a-prep-cuts`，叠在本 note 的就绪检查 PR 上）**：三个提交，各自单独做 IL 证明（`compare_il.py --player-dag 200000P --player-define-sets`）。
  1. Game → `PhysicsReplay`：`Contraption.StartContraption` 只读 `ReplayFixture.AttemptSeed`，`PhysicsReplay` 不再有自己的 `AttemptSeed`，改写 `ReplayFixture.AttemptSeed`（新的 `SetAttemptSeed` 先 `Require` 它为 null）。旧代码是 `ReplayFixture.AttemptSeed ?? PhysicsReplay.AttemptSeed`，两者都有值时 fixture 的种子悄悄胜出；回放批次里只有 `PhysicsReplay` 写它（另外两个写者 `SimAttempt` 和样本测试的支持代码各在自己的 Play 会话里，离开时清空，`BeginBatch`/`StartSession` 都要求 `!SingletonSpawner.SpawnDone`），所以取到的种子不变。改成报错是有意的设计：两者同时有值只能是另一个写者漏清，悄悄选哪一个都会让回放用错种子，所以把"不可能"变成会报错；报错信息写出回放的哪个调用点（某次尝试的启动，或灯光池检查进入 Running）、已有的种子和新种子，并点名另一方只可能是 `SimAttempt` 或样本测试的支持代码。`WPFPrefs.PersistentDataPath` 只读 `TestProfilePath ?? ReplayFixture.ProfilePath`：`PhysicsReplay.ProfilePath` 的每次赋值（`PrepareAttempt`、`RunBatch` 两处（批次开始时，和每次卸载回放场景后恢复成批次的目录）、`CleanupSession`、`ResetStatics`）都与 `ReplayFixture.ProfilePath` 成对写同一个值，中间不跑游戏代码，原表达式里它非空时两者相等。`BundleDataObject.LoadValue` 改问 `ReplayFixture.EpisodeAsset`（`Func<string, string, Type, Object>`，只在 Editor），由 `PhysicsReplay` 在每次 Editor 加载域时（`[InitializeOnLoadMethod]`）设成它自己的 `EpisodeAsset`：条件和求值顺序原样搬过去，`AssetDatabase.LoadAssetAtPath<T>` 就是 `(T)LoadAssetAtPath(path, typeof(T))`；不处理时返回 null，处理时要么非空要么 `Require` 抛出。条件只读 `PhysicsReplay` 的静态量，加载域时它们都是默认值，所以注册早于任何可能为真的调用。它不是会话状态，在 `static-state.txt` 记为 `cache`。IL：macOS、iOS 发行播放器和截图构建全部相同；Editor 的 `Assembly-CSharp` 只在 `Contraption.StartContraption`、`BundleDataObject.LoadValue`、`WPFPrefs.get_PersistentDataPath`、`ReplayFixture`（新属性）和 `PhysicsReplay` 不同；回放播放器（`RS_PLAYER_REPLAY`）只在 `Contraption.StartContraption` 和 `PhysicsReplay`（种子）不同。
  2. `PhysicsReplay` → `TestTimeout`：`TestTimeout.cs` 连 `.meta` 移到 `Game/Core/`，namespace 改成 `RiseAndSwine.Core`，`#if UNITY_EDITOR || RS_PLAYER_REPLAY` 不变。放进 Game 而不是 Replay：TestSupport 的 7 个文件也用它，plan-2a 里 TestSupport 不引用 Replay，不为一个类加这条边。它不是 MonoBehaviour/ScriptableObject，没有资源按 GUID 找它；测试里没有按名字反射它。用只映射这一个类型和文件的 `--namespace-map` 证明：44 个程序集全部相同。**#417**（`ci/wall-clock-test-rule`）的 `WallClockTestChecks.ImplementationPath` 和自测里写死了 `Assets/Scripts/Game/TestSupport/TestTimeout.cs` 和 `RiseAndSwine.TestSupport.TestTimeout`，两边谁后合并谁改成新路径和 namespace；新路径不在 `TestSupport` 文件夹里，不再算测试代码，所以 `WallClockTestChecks.Run` 选文件时还要把 `ImplementationPath` 本身加进去，否则检查报这个文件不存在，自测"第二个类型"那一条也找不到它。逐条改法写在本 PR 的说明和 #417 的评论里。
  3. `SpineCompactPlayback` → `GameTime.RealTimeDelta`：SpineBake 不能引用 Game，所以反过来由 Game 交给它：`SpineCompactPlayback.RealTimeDelta`（`internal static Func<float>`）由 `GameTime.ProvideSpineRealTime` 在每次 subsystem registration 设成 `() => GameTime.RealTimeDelta`，早于任何 `Update`；`Update` 在同一时刻读到同一个值（Edit 模式下 `Update` 先判 `Application.isPlaying`，不读它）。若某个上下文没跑这个注册（将来的测试运行器、工具或新播放器），`Update` 调 `(RealTimeDelta ?? MissingRealTimeDelta)()`：只报一次 `Debug.LogError` 说明原因，之后返回 0 让实时播放停住，不退回别的时钟（那会以游戏从没有过的速度播放）；正常路径只多一次空判断（`dup`/`brtrue`）。这条和第 1 条的报错信息一起的 IL（`compare_il.py --player-dag 200000P --player-define-sets`，相对本 PR 的基准）：macOS、iOS 发行播放器和截图构建只有 `SpineCompactPlayback` 不同（新静态字段、它的 `ResetStatics`、`Update`、`MissingRealTimeDelta`）；Editor 和回放播放器另外只有 `PhysicsReplay` 的 `SetAttemptSeed` 和它的两个调用点不同。`PlayModeSmoke` 的 `SpineCompactPlaybackBatchTests` 仍按反射写 `GameTime.m_realTimeDelta`，照样生效。`static-state.txt` 记为 `cleared`。这一条**必然改变发行播放器的 IL**：所有配置里差异只在 `SpineCompactPlayback`（新属性、`Update`）和 `GameTime`（`ProvideSpineRealTime` 和 lambda 的缓存类 `<>c`），其余 43 个程序集和这两个类型以外的代码全部相同。2a 移动 SpineBake 时，它的 asmdef 要加 `InternalsVisibleTo("RiseAndSwine.Game")`（或把这个属性公开）。
  之后的 `graph --plan plan-2a.json --place PhysicsReplay.cs=RiseAndSwine.Replay --place ReplayFixture.cs=RiseAndSwine.Game`（无宏、`RS_PLAYER_REPLAY`、`DEVELOPMENT_BUILD`）没有 `NOT ALLOWED` 的边：Game → Replay、Game → TestSupport 为 0，SpineBake → Game 为 0；只剩允许方向的 Game → SpineBake（23 个文件）。跨边的 `internal` 成员 383 → 390：Replay 新用到 `ReplayFixture.AttemptSeed`（5 处）和 `EpisodeAsset`（1 处），Game 新用到 SpineBake 的 `SpineCompactPlayback.RealTimeDelta`（1 处）。`compile --define RS_PLAYER_REPLAY` 的错误仍只有 CS0122（463）及由它引起的 CS0311（5），由各自的 `InternalsVisibleTo` 解决。`graph` 读的快照文件列表要与树相同，所以度量用从 `main` 快照把 `TestSupport/TestTimeout.cs` 改成 `Core/TestTimeout.cs` 的临时快照（只用于度量）。
- **和开着的 PR**（12-11 的 44 个）：对每个 PR 做 `git merge-tree`，比较它和 `main`、和 S 的冲突文件。S 新增的文本冲突只有两个：#532（`link.xml`、`LevelDataNameTests.cs`、`ComponentLookupTests.cs`、`PhysicsReplayTests.cs`）和 #489（测试与 Editor 脚本的 namespace，27 个测试文件，正是 S 改字符串的那些行）。不冲突但会在 S 之后失效的：新增 `"T, Assembly-CSharp"` 字符串的 PR，#517 及叠在它上面的 #521–#524、#527、#528（`OwnedEventTestSupport`），#497、#469、#415、#398、#384（`LegacyPartIds`、`LevelPartSampleTestSupport`、`SimNameTestSupport`），#489（62 处）。`throwOnError: true` 的会在本地 Unity 检查里失败，不抛的会悄悄返回 null，所以 C# 字符串的 namecheck 规则不能等到 S 之后，已经提前做了（下一条）。
- **拆分前的字符串守卫**（namecheck 第 32 条，`AssemblyNameStrings`）：按文件数 C# 字符串里把 `Assembly-CSharp` 当程序集名的地方（整串、程序集限定类型名或程序集标识里逗号分开的一段，`[[...]]` 里的也算；字面量属于更大的常量时按整个常量判断），和 `tools/namecheck/known-assembly-csharp-strings.txt` 比，清单只许变小。12-11 合并当前 `main` 后 108 处、60 个文件（合并带进来的 `LevelPartSampleTests.cs` 新增一处，已记入清单），和 `sites` 要改写的字面量逐文件相等。新加一处就过不了 `check.py`，开着的 PR 一旦和 `main` 合并重跑检查就会被拦下，不会等到 S 之后才悄悄返回 null。判断字符串含义的规则（`AssemblyNameText.cs`）放在 namecheck 里，`AssemblySplit` 链接同一个文件，自测核对"守卫数到的每一处都是拆分会改写或拒绝的"；`assembly_split.py` 开拆前核对清单和它要改写的字面量逐文件相等，不等就停，相等就在拆分提交里删掉清单。有 `RiseAndSwine.Game` 的 asmdef 以后，清单必须不存在，任何这类字符串都算问题，规则从棘轮变成硬性禁止。
  不算的：注释、只是提到程序集名的消息（`GameTypeByName` 的两条，跟进提交改措辞）、`Assembly-CSharp-Editor`、在别处声明的常量的使用（拆分在常量写出的地方改，新的使用跟着变）、`InternalsVisibleTo` 的参数（编译器读它，过期了是编译错误，不是查找落空；ModLoader 那一行按第 5 步删）和 `MovedFrom` 的参数（有意保留旧程序集名）。

**在安静的队列上执行 H4d S 的顺序**（替代上面第 1 步前的"前置都已合并"）：

1. 窗口之前：合并本 PR；#532 先合（它和 S 冲突、又删掉两条运行期决定），合并后等 `main` 的本地检查留下 `main` 的快照（`~/rs-logs/snapshot-main.sh`，`snapshot_inputs.py list` 里 rev 为新 `main`），否则第 2 步的 `namespace_pass.snapshot()` 找不到文件列表相同的快照。#489 要么在 S 之前合并（S 会顺带改它的 62 处字符串），要么在 S 之后重做。上面那批新增 `"T, Assembly-CSharp"` 的 PR，快合的放到 S 之前，其余的在 S 之后各自把字符串改成 `RiseAndSwine.Game`。
2. 暂停合并队列（`~/rs-logs/queue.sh` 不再启动新的一批），`python3 -I tools/ci/editor_lock.py --status` 没有持有者。
3. 在最新的 `origin/main` 上跑第 1 步的演练（bash），全部相同、`no errors`，`runtime` 没有表外的新地方。
4. 第 2 步：`git switch -c refactor/assembly-split origin/main`，`python3 -I tools/format/assembly_split.py --work /private/tmp/rs-assembly-split`，最后一行必须是 `The split is committed and verified.`，推送、开 PR（`needs-review`）。
5. 第 3 步：持编辑器锁、在 S 的 worktree 里 `RS_CAPTURE_INPUTS=1 tools/ci/local-unity-check.sh <S> <集成 worktree>`。预期：编译、EditMode（含 NameGuards）、PlayMode 冒烟、物理回放严格哈希；T0 按新的脚本身份重新暂存 bundle；`affected.py level-bake` 为 yes（`Assets/LevelBaked/` 的标识变了），整关重烘焙必须与改写后的标识逐字节相同。
6. 第 4 步：两边各用自己的快照、带白名单和 `--player-define-sets` 跑拆分 IL 证明。
7. GitHub：`Checks`；`Linux Unity`（全新 bundle、各平台播放器）；`iOS Release`；`macOS Release` 带 `strict_replay`（Editor 与 IL2CPP、Mono、CoreCLR 回放播放器，和合并基点上的 `strict_replay` 运行比）。另一家模型审阅。
8. 合并后（第 5 步）：资源标识的 namecheck 规则、删 ModLoader 的 `InternalsVisibleTo("Assembly-CSharp")`、本 note 移到 `implemented/`，恢复队列；开着的 PR 里还写着 `Assembly-CSharp` 的，和 `main` 合并后第 32 条就会报出来，各自改成 `RiseAndSwine.Game`（或 `typeof`）。

IL 证明看不到的、S 必须逐处决定的事（#421 审阅的 P3）：

- **按"类型在哪个程序集"做的反射**：IL 证明把 Game 和 Desktop 当成同一个 `<split>`，所以 `typeof(X).Assembly`、`Assembly.GetTypes()`/`GetType(string)`、`AppDomain.GetAssemblies()` 的扫描范围在拆分后变窄，它看不出来。`AssemblySplit runtime`（`main` `9a763303`）列出的全部这类地方和决定：
  | 位置 | 拆分后 | 决定 |
  |---|---|---|
  | `Game/Replay/SimAttempt.cs:549` `typeof(EventManager).Assembly.GetTypes()` 订阅事件 | 只看 Game | 不改：事件类型全在 Game，Desktop 不定义事件；S 的 PR 里写明 |
  | `Game/Replay/SimWorld.cs:36,398` describe 的组件程序集 | Game、E2d、MentalTools | 已随 H4f 改好；Desktop 的 `ScreenshotCapture` 不和 SimHost 同时出现 |
  | `Game/Core/ComponentHelper.cs:21` `AppDomain.GetAssemblies()` 取第一个同名组件 | 程序集顺序变 | 不改：同名的只有 `Button`、`GridLayout`、`Runner`，关卡数据不用（见上文）。#532 删掉整个文件 |
  | `Editor/LocalCheckBundles.cs:47` bundle 键里的程序集名 | 变成 Game/Desktop | 不改：就是要它变，T0 按新键重新暂存 |
  | `Tests/PlayModeSmoke/Editor/StaticStateResetTests.cs:45` `s_assemblies = { "Assembly-CSharp", … }` | **Desktop 的静态字段会悄悄掉出测试** | S 改成 `RiseAndSwine.Game`、`RiseAndSwine.Desktop` 两个；`:207` 的 `Single(… "Assembly-CSharp")` 改成 Game（`Singleton<T>`、`EventManager` 都在 Game） |
  | `Tests/AnimationEditor/GameTypeByName.cs:20` 按名字找程序集 | 找不到 | 改成 Game（上文已列） |
  | `Tests/LevelData/LevelDataNameTests.cs:104,148` `AttributeType.Assembly.GetTypes()` | 只看 Game | 不改：`[LevelDataName]` 只在 Game 的类型上。#532 删掉整个文件 |
  | `Game/TestSupport/PartFieldSampleTestSupport.cs:120` `FirstParty` 比较 `type.Assembly.GetName().Name == "Assembly-CSharp"`（12-11 新增） | 裸名字改成 Game；Desktop 由同一行的 `RiseAndSwine.` 前缀覆盖 | 加进 `Sites.s_bareSites`（1 处）；跟进提交删掉多余的 `== "RiseAndSwine.Game"`（前缀判断已包含），注释随之改 |
  | `Tests/SaveCompat/SaveKeyFamilyTests.cs:37`、`SaveNameTableTests.cs:57` 拼出来的 `"… , Assembly-CSharp"` | 找不到 | 改写工具改 `", Assembly-CSharp"` 那个字面量（白名单写类型级条目） |

  S 之前重跑一次 `AssemblySplit runtime`，有新的地方就补进这张表再决定。
- **`link.xml`**：`<assembly fullname="Assembly-CSharp" preserve="all"/>` 换成 Game 和 Desktop 各一行，两个部分都要保留（`MethodCaller`、`ObjectDeserializer` 的反射对两边的类型都可能发生）；IL 证明不看 `link.xml`，iOS 和 macOS 的 CI 构建是唯一的检验。
- **白名单粒度**：`Type::Member` 条目只匹配该类型里名字正好是 Member 的方法和字段；写在 lambda、局部函数、迭代器和 async 方法里的字符串编译进编译器生成的嵌套类型和 `<Member>b__0_0` 一类的方法，这种条目匹配不到。S 的改写工具对这些位置写类型级条目（`Type`，覆盖该类型及其嵌套类型），对普通方法体才写 `Type::Member`。
- **`compare_il.py --added PATH=ASSEMBLY`**（C2 加的）不核对 ASSEMBLY 是否就是离 PATH 最近的 asmdef 所定的程序集。写错时，新文件被编进头部的另一个程序集，而 Unity 把它编进的那个程序集两边都没有它，证明可能照样全部相同，差异就被放过了（#403 的审阅指出）。2026-12-10 起 `compare_il.py` 自己按 Unity 的规则（`tools/ci/unity_assemblies.py`）给快照外的文件定程序集，`--added` 只剩核对，写错就报错（见 [格式化改写的范围与证明](../../implemented/process/2026-12-01-formatter-passes.md)）。
- **拆分证明比的是"并集"，不是"划分"**：它确认 Game 与 Desktop 合起来等于原来的 Assembly-CSharp、类型不重叠，但不检查每个类型是否落在计划的那个部分。这由 `plan.json` 和 `AssemblySplit compile`（每个部分只用自己 asmdef 的引用单独编译，放错部分的类型会编译失败）把关；S 的 PR 里两者都要过。
- **资源里的 `m_EditorClassIdentifier`**（`Assembly-CSharp::…`）不在 IL 里，IL 证明看不到。由改写工具改、`git grep "Assembly-CSharp::"` 在资源里为 0、以及第 5 步合并后加的资源标识规则把关（C# 字符串由第 32 条把关）。
可选的后续：测试程序集直接引用 `RiseAndSwine.Game`，79 处字符串换成 `typeof`；`internal` 的取舍随 Modding API（I4）定；`Assets/Scripts/Assembly-CSharp/` 只剩第三方代码，可以单独纯移动到 `Assets/Scripts/ThirdParty/`（`.editorconfig` 和 `first_party_files.py` 按文件名模式识别第三方代码，不受影响）。

## Alternatives considered

- **按 docs/architecture/modding.md 和 phase-h 的写法，给设置面板做接缝（`IOverlayInput` 接口或 Game 里的静态开关加委托），面板留在 Desktop** — 好处是 Game 不知道面板的 UI 实现，Desktop 程序集里有实际内容。但面板在触屏设备上也用，不是桌面专用代码；接缝要拆开 `IsOpen`/`Open`/`Close`/`CapturesPointer`、面板实例的 `m_dirty` 和入口按钮的命中测试，还要把 `DesktopGraphicsPipeline.Bootstrap` 里的 `AddComponent<DesktopSettingsPanel>()` 换成注册的类型（Desktop 要在 `AfterSceneLoad` 之前注册，否则组件顺序和 `Awake` 时刻会变）。多出来的注册时序就是新的出错点，换来的只是目录名。移动是零代码改动。
- **`TrackpadInput` 留在 Desktop，Game 通过接口读滚动** — 能把 macOS 原生轮询隔离在 Desktop。但 Game 有 13 个文件 41 行每帧读它，接口要在第一帧之前注册，没注册时的默认值又是一种新行为；原生轮询本来就被 `#if` 限定在 macOS IL2CPP 播放器里，放进 Game 没有代价。
- **把 `ScreenshotCapture` 也放进 Game（`TestSupport`），不建 Desktop 程序集** — 不需要 `InternalsVisibleTo`，少一个程序集。但它是只在 macOS 和 Editor 用的截图工具，3256 行、只在开发构建编译，正是 Desktop 该放的东西；layout 已把它放进 Desktop，`InternalsVisibleTo` 一行就够，也给以后的桌面专用代码留了位置。
- **把 19 个 `internal` 成员改成 `public`** — 不需要 `InternalsVisibleTo`。但这些是 `ForTests` 一类的钩子，公开后会进入模组作者看到的 API 面，以后再收回就是破坏性改动。
- **一个 PR 同时切环和加 asmdef** — 少开几个 PR。但切环改 C#、拆分改程序集身份和资源，两类证明不同（`--namespace-map` 的 IL 证明与拆分 IL 证明、截图与回放），混在一起时任何一个差异都说不清来自哪里。
- **字符串守卫等到 S 之后再加（原来的第 5 步）** — 规则从第一天起就是硬性禁止，不用清单。但 S 之前合并、S 之后才重跑检查的 PR 照样能带进新的 `"T, Assembly-CSharp"`，报出来时 S 已经合并，`throwOnError: false` 的那些已经悄悄返回 null。
- **守卫把常量的每一次使用也算一处** — 看起来更严。但拆分在常量写出的地方改写，新的使用跟着就对了，数进来只会把无害的改动拦下。
- **清单按行号记** — 能指出具体哪一行是旧的。但行号随无关改动漂移，开着的 PR 之间会互相冲突；按文件计数、只许变小（和 `known-part-type-uses.txt` 一样）就够把新增的拦下。
- **不改 `m_EditorClassIdentifier`，让下次重烘焙自然写出新名字** — 改动更小。但 `affected.py` 会因 `Assets/LevelBaked/` 以外的改动而不触发整关重烘焙，`main` 上会留下与 Unity 写法不一致的 277 个文件，直到某个无关 PR 的重烘焙失败。

## Acceptance criteria

- `AssemblySplit compile --player-dag 200000P` 在 S 的父提交上打印 `no errors`，加 `--define DEVELOPMENT_BUILD` 和 `--define RS_PLAYER_REPLAY` 也一样；`graph` 没有 `NOT ALLOWED` 的边。
- S 合并后 Unity 不再编译 `Assembly-CSharp`；Editor、macOS、iOS 构建无错误；`git grep "Assembly-CSharp::"` 在资源里为 0；`runtime` 列出的 79 处字符串都指向 `RiseAndSwine.Game`。
- C1 的 IL 证明全部相同；C2 只在列出的方法和特性上不同；S 的拆分 IL 证明（两边各用自己的快照）只有程序集作用域的差异和白名单里的字符串迁移，每条恰好一次。
- T0 落地后，本地检查在脚本身份变化时重新暂存 bundle，并且不会把为别的身份构建的 bundle 留给下一次运行使用；namespace pass 的本地检查就是第一次实战。
- 物理回放严格哈希在 Editor 和 macOS IL2CPP 回放播放器上都不变；PlayMode 冒烟、NameGuards、SaveCompat 通过；整关重烘焙无差异；namecheck 的游戏代码范围拆分前后文件列表相同。

## Risks

- **bundle 身份**：T0 之前，本地暂存的 bundle 与被测树的脚本身份不一致时，症状是 Play 模式里关卡物件缺组件，看起来像物理回归。T0 的键只覆盖运行时脚本身份和 bundle 资产的依赖哈希；若某个 bundle 输入不在 Unity 报告的依赖里，仍可能漏重建，任何回放差异先看本次运行是否重新暂存。
- **跨程序集 IL2CPP 代码生成**：方法体不变，但跨程序集调用改由不同的 C++ 翻译单元生成，内联可能不同。目标平台 arm64 没有扩展精度，而 clang 默认 `-ffp-contract=on` 只在单个表达式内收缩成 FMA，跨语句内联不会引入新的收缩；最终以 IL2CPP 回放播放器的严格哈希为准。
- **`ComponentHelper` 顺序**：已不存在，`ComponentHelper` 随 `ObjectDeserializer` 在 I3 第 (d) 步删掉（[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)），上文与它有关的几处只剩历史意义。
- **未覆盖的配置**：`AssemblySplit` 只看三个配置的活动代码；Android、WebGL 等分支不编译，namespace pass 已拒绝其中任何对一方类型的提及。截图采集构建（Development、Mono）和回放播放器用 `--define` 近似，最终以 CI 构建为准。
- **UnityLinker 与 link.xml**：删除 `Assembly-CSharp` 那一行是基于"拆分后不存在该程序集"；若 Unity 仍生成空的 `Assembly-CSharp`，保留一行也无害，iOS 和 macOS 的 CI 构建会显示。
