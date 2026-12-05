# Agent Note: 把 Assembly-CSharp 拆成 Game、Desktop 和两个第三方程序集（H4d）

Status: proposed

## Problem

[modding 架构](2026-11-29-modding-architecture.md) 的 I4 要把 `Assets/Scripts/Assembly-CSharp` 拆成 `RiseAndSwine.Game`、`RiseAndSwine.Desktop`、`RiseAndSwine.ThirdParty.E2d`、`RiseAndSwine.ThirdParty.MentalTools` 四个 asmdef（H4f：两个第三方程序集只读），与已有的 `RiseAndSwine.Messages`、`RiseAndSwine.Modding` 并列。[目录与 namespace](2026-12-04-folders-and-namespaces.md) 的 pass 已经把文件放进将来的 asmdef 目录，但明确不处理拆分前必须切断的循环依赖。拆分有三类风险：

- **编译期**：asmdef 之间不能有环。哪些边会成环，以前只有 `docs/plans/phase-h.md`"Assembly dependency cuts"表里人读代码列出的几处行号，没有完整清单，也没法在 Unity 编译新程序集之前验证。`compile-check.py` 在 Unity 编译过一次新程序集之前看不到它。
- **运行期，不报编译错误**：代码和数据里有按程序集名或"同一个程序集"找类型的地方：`Type.GetType("X, Assembly-CSharp")`、`typeof(X).Assembly`、`AppDomain.GetAssemblies()` 的顺序、AssetBundle 里 MonoScript 记录的程序集名、资源里的 `m_EditorClassIdentifier`、`link.xml`。拆分后这些会静默变化。
- **工具链**：拆分后 Unity 不再编译 `Assembly-CSharp`（`Assets/Scripts` 外没有别的运行时脚本），而 `compile-check.py`、`compare_il.py`、`snapshot_inputs.py`、`NamespacePass` 的 `Workspace`、namecheck 的 `GameCode` 都以 `Assembly-CSharp` 为锚点。其中 `GameCode` 把"所在目录有 `.asmdef`"的文件排除在游戏代码之外，拆分后范围会变成空集，按游戏代码做的检查全部悄悄失效。

拆分本身不允许改变行为：不动 `UnityEngine.Random` 的调用、物理代码、`Update`/`FixedUpdate` 归属和执行顺序。

## Proposal

### 依赖图的度量

`tools/analysis/AssemblySplit`（Roslyn 控制台工具，按 `tools/namecheck` 的做法建项目，复用 `NamespacePass` 的 `Workspace`/`Layout` 和 `SourceProof` 的 `CompileInputs`）用 Unity 自己的编译输入（compile-input snapshot `501ce14d`）在三个配置（Editor、macOS IL2CPP、iOS IL2CPP）里编译 `Assembly-CSharp`，把每个名字绑定到的类型或成员的声明文件映射到计划中的程序集：pass 之前按 `layout.json`（`RiseAndSwine.Desktop` 的 4 个文件进 Desktop，其余 namespace 进 Game），pass 之后按目录（`Assets/Scripts/Game/`、`Assets/Scripts/Desktop/`），`MentalTools/` 和根目录 `e2d*.cs` 进两个第三方程序集。所以图在 pass 前后相同（pass 只移动和加 namespace，`compare_il.py --namespace-map` 证明 IL 相同）。三个子命令：

- `graph`：每条跨程序集的边，计划不允许的边逐行给出 `file:line`；跨边使用的 `internal` 成员；跨程序集的 partial 类型；每个程序集用到的包程序集（即 asmdef 的 `references`）。
- `compile`：把每个计划程序集单独编译，只给计划允许的一方引用、不允许 unsafe，报告错误。这是 asmdef PR 之前的编译门槛。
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

E2d 和 MentalTools 不引用任何一方程序集，各自单独编译 0 错误。唯一的环是 Game → Desktop，共 64 行，指向 4 个类型（行号是 `main` 上的路径；Editor 里 `compile` 报 Game 62 个错误、Desktop 21 个错误，两个玩家配置各 57 和 0 个）：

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

三个都是纯移动：文件连 `.meta` 一起 `git mv`（GUID 不变；三者都没有资源按 GUID 引用，`DesktopSettingsPanel` 只在运行时 `AddComponent`），只改 namespace 和 `using`。如果 namespace pass 还没执行，直接改 `layout.json` 的这 3 个条目，省掉下面的 C1；已经执行了就做 C1。`--place` 试算这三个移动之后剩下：

- **`GameTime` → `ScreenshotCapture.PinRealtime`**：把这个开关搬进 `GameTime`，与已有的 `CaptureRealtime`、`CaptureRealtimeFrozen` 并列，同样放在 `#if DEVELOPMENT_BUILD || UNITY_EDITOR` 里，`ScreenshotCapture` 在原来写 `PinRealtime` 的两处（`ScreenshotCapture.cs:165` 设置、`:299` 清除）改写 `GameTime` 的开关。读写的时刻和值不变；发行播放器的 IL 不变。
- **19 处 `internal` 成员加 2 处 `internal` setter**：Game 加一行 `[assembly: InternalsVisibleTo("RiseAndSwine.Desktop")]`（新文件 `Assets/Scripts/Game/Core/AssemblyInfo.cs`）。这些是只给测试和截图用的钩子，改成 `public` 会把它们变成模组作者看得到的 API；`InternalsVisibleTo` 只影响编译期可见性。拆分前它指向一个不存在的程序集，没有任何作用，所以可以和上一条同批落地。

切完之后 Desktop 只剩 `ScreenshotCapture.cs`（3256 行，只在 Editor 和 Development Build 里编译，发行播放器里是空程序集）。Desktop 引用 Game、Modding（`AnimationPlayback`）、URP Runtime、TextMeshPro，不需要 E2d、MentalTools、Messages。

### 拆分时必须跟着改的

**脚本身份与资源。** prefab、场景、`.anim` 里的 `m_Script: {fileID: 11500000, guid: <脚本 GUID>, type: 3}` 指向 `.cs` 文件的 MonoScript 资产；MonoScript 的类名、namespace、程序集名是导入时从脚本所在程序集算出来的，存在 `Library` 里，不在 Git 里。asmdef PR 不移动任何文件，GUID 不变，所有 prefab 和场景照常绑定。会变的是：

- **`m_EditorClassIdentifier`**：Unity 6 每次保存都写成 `<程序集>::<全名>`（例如已有的 `RiseAndSwine.Modding::RiseAndSwine.Modding.AnimationPlayback`）。今天仓库里 402 个文件 3658 处 `Assembly-CSharp::`，全是 Game 的类型（`SpineBakedRenderer` 1664、`WorldTextLayout` 1235、`BakedLevel` 277、`CameraPreview` 277、`SpineCompactPlayback` 126、`SpineCompactSpecialBone` 69、`SpineCompactBoneOverride` 5、`SpineCompactLootCrate` 4、`RcasRendererFeature` 1）；E2d 的 3 个组件（22 个 prefab）和 MentalTools 的 `BezierCurve`/`BezierMesh` 的标识是空串，Desktop 的类型没有资源。加载不读这个字段，但 `LevelBaker.BakeAll()` 写的是新程序集名，277 个烘焙关卡逐字节检查会失败。asmdef PR 在同一提交里把这 3658 处的程序集部分改成 `RiseAndSwine.Game`，复用 `namespace_pass.py` 的结构化改写（只改 MonoBehaviour 文档里 `m_Script` 正是该类型脚本的那一处，先核对该行恰好是解析出的键值），程序集名作参数。
- **`m_parameters` 的 `typeName`** 存 `Type.FullName`，不含程序集，不受影响。一方代码没有 `[SerializeReference]`（YAML 里 49 处都是包的类型），不需要 `[MovedFrom]`。
- **AssetBundle 和播放器数据**：构建时 Unity 把每个用到的 MonoScript 序列化进 bundle（类名、namespace、程序集名，`Assembly-CSharp.dll`），运行时按这三项找类型，不按 GUID。拆分前构建的 bundle 在拆分后的播放器和 Editor 里都找不到脚本（missing script）。发行构建每次都由 `ReleaseBuildSteps.StageAssetBundles` 重建，Linux CI 也每次 `stage-bundles`，所以安全；但 Editor Play 模式（物理回放、PlayMode 冒烟）读的是 `Assets/StreamingAssets/AssetBundles` 里本地暂存的 bundle，`local-unity-check.sh` 不重建它们。asmdef PR 的本地 Unity 检查之前必须在集成 worktree 里重新暂存 bundle（`CreateAssetBundles` 的 `Assets/Build AssetBundles`，batchmode `-executeMethod`），合并后再暂存一次。namespace pass 也有同样的问题，应该一起解决：`affected.py` 对改变脚本身份的改动（`.asmdef`、类名或 namespace）要求检查脚本先暂存 bundle。

**按程序集名找类型的代码**（`runtime` 的结果）：

- 79 处 `Type.GetType("X, Assembly-CSharp")` 常量（Editor 2 处、测试 77 处，加上 namespace pass 之后的 `local-unity-check.sh` 的 `EVAL_SITES`），指向的全是 Game 的类型。asmdef PR 用同一个语义改写把程序集部分改成 `RiseAndSwine.Game`，必须与 asmdef 在同一提交，因为类型就在这一刻换程序集。之后测试程序集可以直接引用 `RiseAndSwine.Game`，可另开 PR 把这些字符串换成 `typeof`。
- `Assets/Tests/AnimationEditor/GameTypeByName.cs:20` 按名字 `"Assembly-CSharp"` 找程序集：改成 `RiseAndSwine.Game`，同上。
- `Replay/SimWorld.cs:386` 只描述 `behaviour.GetType().Assembly == typeof(SimWorld).Assembly` 的组件。拆分后 E2d 的 `e2dTerrain` 等和 MentalTools 的组件会从 SimHost 的 describe 输出里消失。改成与 `typeof(SimWorld).Assembly`、`typeof(e2dTerrain).Assembly`、`typeof(BezierCurve).Assembly` 之一相等：拆分前三者是同一个程序集，结果不变，可以先落地；Game 不能引用 Desktop，而 Desktop 唯一的组件 `ScreenshotCapture` 只在 `-rs-capture` 时创建，不会和 SimHost 同时出现。
- `Replay/SimAttempt.cs:541` 遍历 `typeof(EventManager).Assembly.GetTypes()` 订阅事件：事件类型全在 Game（E2d、MentalTools 看不到 `EventManager`，`ScreenshotCapture` 不定义事件），集合不变。Game 内类型的相对顺序也不变，而且记录按发送顺序，与订阅顺序无关。
- `LevelDataNameTests.AttributeType.Assembly.GetTypes()`：只看带 `[LevelDataName]` 的成员，第三方代码没有，结果不变。
- `ComponentHelper.GetComponentTypeByName` 按 `AppDomain.GetAssemblies()` 的顺序取第一个同名组件。拆分会改变 Game 在程序集列表里的位置。与 Game 组件短名相同的只有 `Button`（`UnityEngine.UI.Button`）、`GridLayout`（`UnityEngine.GridLayout`）和 6 个 TestSupport 的嵌套 `Runner`（都在 Game 里）；277 个关卡数据文件里的 4270 个组件条目只用到 31 个短名，不含这三个。MentalTools 的 `BezierCurve`、`BezierMesh` 各被关卡数据引用 15 次，`GetComponent(string)` 和 `ComponentHelper` 都能跨程序集找到：NameGuards 的 `ComponentLookupTests` 用的探针本来就在另一个 asmdef 里。

**`link.xml`**：把 `<assembly fullname="Assembly-CSharp" preserve="all"/>` 换成四个新程序集各一行 `preserve="all"`（`MethodCaller`、`ObjectDeserializer` 的反射，MentalTools 的组件由关卡数据按名字加上并按字段名赋值）。不保留 `Assembly-CSharp` 那一行：拆分后不存在这个程序集，UnityLinker 对 link.xml 里解析不到的程序集是否报错没有验证过，不要留下这个问题。IL2CPP 的 `stripEngineCode: 1` 和默认托管裁剪级别不变；iOS、macOS 都编译全部四个程序集（不设平台限制，和今天一样）。

**asmdef 内容**：

| 程序集 | 位置 | references |
|---|---|---|
| `RiseAndSwine.ThirdParty.MentalTools` | `Assets/Scripts/Assembly-CSharp/MentalTools/` | 无 |
| `RiseAndSwine.ThirdParty.E2d` | `Assets/Scripts/Assembly-CSharp/`（嵌套的 MentalTools asmdef 优先） | 无 |
| `RiseAndSwine.Game` | `Assets/Scripts/Game/` | Messages、Modding、E2d、MentalTools、`Unity.InputSystem`、`Unity.RenderPipelines.Core.Runtime`、`Unity.RenderPipelines.Universal.Runtime`、`Unity.TextMeshPro` |
| `RiseAndSwine.Desktop` | `Assets/Scripts/Desktop/` | Game、Modding、`Unity.RenderPipelines.Universal.Runtime`、`Unity.TextMeshPro` |

全部 `autoReferenced: true`（`Assembly-CSharp-Editor` 自动引用它们，Editor 代码不用改）、`allowUnsafeCode: false`（今天没有 unsafe 代码，`compile` 按 false 编译通过）、无平台限制、无 `defineConstraints`/`versionDefines`；按名字引用，和仓库已有的 asmdef 一致。`Newtonsoft.Json` 是自动引用的预编译 DLL，不用写。asmdef 和 Assembly-CSharp 用同一组全局宏（快照里的 rsp 逐项相同），所以 `#if` 分支不变。

**工具**（都以 `Assembly-CSharp` 为锚点）：

- namecheck 的 `GameCode`：范围改成"Assembly-CSharp 编译的，或名为 `RiseAndSwine.Game`/`RiseAndSwine.Desktop` 的 asmdef 编译的"`Assets/Scripts` 一方文件。拆分前后集合相同（今天两者正好是没有 asmdef 的一方文件），并加自测：集合为空或不含 `BasePart.cs` 时报错，不允许悄悄变空。[namecheck 不依赖位置](../../implemented/process/2026-12-04-namecheck-location-independent.md)说"拆 asmdef 时检查范围跟着程序集走"，按现在的写法范围会变成空集。
- `compile-check.py`（`find_dags`、`plan_player` 以 `Assembly-CSharp.rsp` 找 DAG 和作模板）、`snapshot_inputs.py`（只保存玩家的 `Assembly-CSharp.rsp`）、`compare_il.py`（玩家宏取自同一文件）、`NamespacePass/Workspace.cs`（`Players`、`InPlayer`）：改成在 `Assembly-CSharp.rsp` 不存在时用 `RiseAndSwine.Game.rsp`，拆分前后都能用。拆分后集成 Editor 编译过一次新程序集，再刷新快照，`compile-check.py` 才能检查它们。
- `affected.py`：`Assets/Scripts` 下任何 `.asmdef` 的改动都触发整关重烘焙（它决定烘焙输入脚本的程序集名）。
- IL 证明：`SourceProof il` 加一个拆分模式，把基线的 `Assembly-CSharp` 和头部四个程序集的并集按类型全名比较，类型引用的程序集作用域按映射规范化，Unity 生成的 MonoScript 表和 `TypeManagerV2` 注册表按类型取并集比较；`compare_il.py --split-map`。没有它，asmdef PR 只能靠回放和冒烟测试证明中立。

**`[RuntimeInitializeOnLoadMethod]`**：拆分后同一加载阶段内不同程序集的方法顺序 Unity 不保证。[目录与 namespace](2026-12-04-folders-and-namespaces.md) 的 P6 已逐个核对，同一加载阶段内没有依赖；Desktop 里只剩 `ScreenshotCapture.Bootstrap`，它在 P6 的清单里。上面的切法不新增这样的方法。

### PR 顺序（namespace pass 合并之后）

每个 PR 只做一件事，前一个合并后再开下一个。所有改 C# 的 PR 推送前跑 `compile-check.py`（必须 `no errors`）和 `tools/check.py`。

| PR | 内容 | 怎么证明中立 |
|---|---|---|
| C1 `refactor/shared-input-in-game` | `TrackpadInput`、`TrackpadSwipe`、`DesktopSettingsPanel` 连 `.meta` 移进 Game 的 Core、Ui、Menus，改 namespace，删掉 Game 文件里不再需要的 `using RiseAndSwine.Desktop;`（拆分后 Game 看不到这个 namespace，留着就是 CS0246；同一程序集里 `compile-check.py` 发现不了，`AssemblySplit compile` 能）。pass 前改了 layout 就不需要这个 PR | `compare_il.py --namespace-map`（3 个类型的映射）全部相同；`AssemblySplit graph` 只剩 `GameTime → ScreenshotCapture`；本地 Unity 检查；设置面板和翻页界面的 `tools/screenshots` 截图对比 |
| C2 `refactor/capture-pin-in-gametime` | `PinRealtime` 搬进 `GameTime`；Game 加 `InternalsVisibleTo("RiseAndSwine.Desktop")`；`SimWorld` 的程序集判断改成三个程序集之一 | `compare_il.py`（发行播放器配置不变，Editor 配置只差这几处）；`AssemblySplit compile --define DEVELOPMENT_BUILD` 无错误；Editor 截图采集（`capture.py --editor`）结果不变；本地 Unity 检查 |
| T1 `ci/assembly-split-tools` | `GameCode` 范围和空集自测、四个工具的 rsp 锚点、`affected.py` 的 asmdef 触发 | 工具自测；拆分前对同一快照输出不变（`GameCode` 文件列表、`compile-check.py`、`compare_il.py` 结果逐项相同） |
| T2 `ci/split-il-proof` | `SourceProof il` 拆分模式和 `compare_il.py --split-map` | 自测覆盖：只换程序集作用域的接受，方法体或类型集合的任何差异都拒绝 |
| S `refactor/assembly-split` | 四个 `.asmdef`（新的随机 GUID `.meta`）、`link.xml`、79 处字符串和 `GameTypeByName`、`EVAL_SITES`、3658 处 `m_EditorClassIdentifier`。不移动文件，不改任何方法体 | 推送前在父提交上 `AssemblySplit compile` 无错误（含 `DEVELOPMENT_BUILD`、`RS_PLAYER_REPLAY`）；`check.py`；拆分 IL 证明；集成 worktree 重新暂存 bundle 后跑本地 Unity 检查（编译、EditMode 含 NameGuards、PlayMode 冒烟、物理回放严格哈希、整关重烘焙无差异）；CI 的 Linux（全新 bundle）、iOS 构建和 macOS IL2CPP 回放播放器严格哈希；另一家模型审阅 |
| 收尾 | 合并后刷新 compile-input 快照、集成 worktree 重新暂存 bundle；本 note 移到 `implemented/` | `compile-check.py` 能看到四个新程序集 |

可选的后续：测试程序集直接引用 `RiseAndSwine.Game`，79 处字符串换成 `typeof`；`internal` 的取舍随 Modding API（I4）定；`Assets/Scripts/Assembly-CSharp/` 只剩第三方代码，可以单独纯移动到 `Assets/Scripts/ThirdParty/`（`.editorconfig` 和 `first_party_files.py` 按文件名模式识别第三方代码，不受影响）。

## Alternatives considered

- **按 docs/architecture/modding.md 和 phase-h 的写法，给设置面板做接缝（`IOverlayInput` 接口或 Game 里的静态开关加委托），面板留在 Desktop** — 好处是 Game 不知道面板的 UI 实现，Desktop 程序集里有实际内容。但面板在触屏设备上也用，不是桌面专用代码；接缝要拆开 `IsOpen`/`Open`/`Close`/`CapturesPointer`、面板实例的 `m_dirty` 和入口按钮的命中测试，还要把 `DesktopGraphicsPipeline.Bootstrap` 里的 `AddComponent<DesktopSettingsPanel>()` 换成注册的类型（Desktop 要在 `AfterSceneLoad` 之前注册，否则组件顺序和 `Awake` 时刻会变）。多出来的注册时序就是新的出错点，换来的只是目录名。移动是零代码改动。
- **`TrackpadInput` 留在 Desktop，Game 通过接口读滚动** — 能把 macOS 原生轮询隔离在 Desktop。但 Game 有 13 个文件 41 行每帧读它，接口要在第一帧之前注册，没注册时的默认值又是一种新行为；原生轮询本来就被 `#if` 限定在 macOS IL2CPP 播放器里，放进 Game 没有代价。
- **把 `ScreenshotCapture` 也放进 Game（`TestSupport`），不建 Desktop 程序集** — 不需要 `InternalsVisibleTo`，少一个程序集。但它是只在 macOS 和 Editor 用的截图工具，3256 行、只在开发构建编译，正是 Desktop 该放的东西；layout 已把它放进 Desktop，`InternalsVisibleTo` 一行就够，也给以后的桌面专用代码留了位置。
- **把 19 个 `internal` 成员改成 `public`** — 不需要 `InternalsVisibleTo`。但这些是 `ForTests` 一类的钩子，公开后会进入模组作者看到的 API 面，以后再收回就是破坏性改动。
- **一个 PR 同时切环和加 asmdef** — 少开几个 PR。但切环改 C#、拆分改程序集身份和资源，两类证明不同（`--namespace-map` 的 IL 证明与拆分 IL 证明、截图与回放），混在一起时任何一个差异都说不清来自哪里。
- **不改 `m_EditorClassIdentifier`，让下次重烘焙自然写出新名字** — 改动更小。但 `affected.py` 会因 `Assets/LevelBaked/` 以外的改动而不触发整关重烘焙，`main` 上会留下与 Unity 写法不一致的 277 个文件，直到某个无关 PR 的重烘焙失败。

## Acceptance criteria

- `AssemblySplit compile --player-dag 200000P` 在 S 的父提交上打印 `no errors`，加 `--define DEVELOPMENT_BUILD` 和 `--define RS_PLAYER_REPLAY` 也一样；`graph` 没有 `NOT ALLOWED` 的边。
- S 合并后 Unity 不再编译 `Assembly-CSharp`；Editor、macOS、iOS 构建无错误；`git grep "Assembly-CSharp::"` 在资源里为 0；`runtime` 列出的 79 处字符串都指向 `RiseAndSwine.Game`。
- C1、C2 的 IL 证明全部相同；S 的拆分 IL 证明只有程序集作用域的差异。
- 物理回放严格哈希在 Editor 和 macOS IL2CPP 回放播放器上都不变；PlayMode 冒烟、NameGuards、SaveCompat 通过；整关重烘焙无差异；namecheck 的游戏代码范围拆分前后文件列表相同。

## Risks

- **bundle 身份**：本地暂存的旧 bundle 在拆分后找不到脚本，症状是 Play 模式里关卡物件缺组件，看起来像物理回归。任何回放差异先确认 bundle 是拆分后重新暂存的。
- **跨程序集 IL2CPP 代码生成**：方法体不变，但跨程序集调用改由不同的 C++ 翻译单元生成，内联可能不同。目标平台 arm64 没有扩展精度，而 clang 默认 `-ffp-contract=on` 只在单个表达式内收缩成 FMA，跨语句内联不会引入新的收缩；最终以 IL2CPP 回放播放器的严格哈希为准。
- **`ComponentHelper` 顺序**：今天的关卡数据不用 `Button`、`GridLayout`、`Runner`，但以后若有关卡数据名字和 Unity 组件同名，结果取决于程序集加载顺序。可在 namecheck 的关卡数据名字检查里加一条：关卡数据里的组件名必须只对应一个组件类型。
- **未覆盖的配置**：`AssemblySplit` 只看三个配置的活动代码；Android、WebGL 等分支不编译，namespace pass 已拒绝其中任何对一方类型的提及。截图采集构建（Development、Mono）和回放播放器用 `--define` 近似，最终以 CI 构建为准。
- **UnityLinker 与 link.xml**：删除 `Assembly-CSharp` 那一行是基于"拆分后不存在该程序集"；若 Unity 仍生成空的 `Assembly-CSharp`，保留一行也无害，iOS 和 macOS 的 CI 构建会显示。
