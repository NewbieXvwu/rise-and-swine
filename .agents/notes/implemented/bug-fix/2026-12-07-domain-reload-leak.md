# Agent Note: 域重载越来越慢：Unity 自身的泄漏和游戏留下的运行时对象

Status: implemented

## Problem

集成 Editor（6000.7.0b11，批处理模式）每次进 Play 模式都重载脚本域（见 [Unity 6.7 下进入 Play 模式必须重载脚本域](2026-11-29-unity67-domain-reload.md)），一次本地检查约 125 次。同一个 Editor 里域重载越来越慢：12-06 20:23 启动的 Editor 每 100 次重载分别用了 1.7、3.1、6.4、13.3、25.1 分钟，单次重载从约 0.95 s 涨到第 500 次的约 19 s；Unity 日志里的内存占用（`Memory consumption went from …`）每次重载涨约 40–60 MB，从不回落，第 500 次时约 20 GB。Editor 越老检查越慢，同类检查有时 24 分钟、有时 104 分钟。

## Decision

### 主因在 Unity，不在项目

- 空工程能复现：6000.7.0b11 新建空工程，只加一个 `[InitializeOnLoad]` 脚本，用 `SessionState` 计数并反复调用 `EditorUtility.RequestScriptReload()`。实测每次重载 Unity 跟踪的已分配内存（`Profiler.GetTotalAllocatedMemoryLong`）涨约 14 MB；加上本项目的包（URP、Input System、Test Framework、Pipeline、Newtonsoft）约 18 MB；托管堆不涨（`GetMonoHeapSizeLong` 稳定在 14–26 MB）。重载耗时同样越来越长：150 次内从 640 ms 涨到 970 ms，另一次 400 次内从 1.45 s 涨到 9.3 s，已分配内存涨到 7.5 GB。
- 变慢的是 Unity 的重载工作本身，不是重载后的托管代码。同一个空工程里，第 20 次和第 200 次重载序列化的字节数相同（写约 0.95 MB），写入耗时从 13 ms 涨到 103 ms；新域里 `GC.Collect()`、分配 200 万个小数组、枚举全部类型的耗时在 200 次重载里都不变。集成 Editor 里各阶段（`BeginReloadAssembly`、`LoadAllAssembliesAndSetupDomain`、`ProcessInitializeOnLoadAttributes`、序列化）一起变慢（第 20 次和第 500 次相比 5–34 倍），也是同样的样子。
- 关掉搜索索引（`UserSettings/Search.settings` 的 `indexOnEditorStartup = false`、删掉 `UserSettings/Search.index`）后，空工程每次仍涨约 18 MB。6000.7.0b11 的已知问题 UUM-161715（SearchDatabase 在域重载时泄漏，标注 6000.7.0f1 修复）至少不是全部原因。
- 集成工程直接测：一个新 Editor 里 30 次普通重载每次涨约 33 MB，30 次进出 Play 模式每次涨约 39 MB；空工程（由 Pipeline 驱动）分别约 29 MB 和 22 MB。差额随工程的代码量和资源走，空工程里加 4000 个 `MonoBehaviour` 类型每次多涨约 3 MB。

项目改不了 Unity，所以对策是换 Editor：PR #328 的 `editor_reset.py --fresh-after-reloads 100` 在 Editor 重载满 100 次后换一个新的（换一次不到 1 分钟）。用 12-06 两个集成 Editor 日志里每次重载的实测耗时、按 60 s 的重启成本算，每 N 次换一次时平均每次重载的额外开销在 N ≈ 125 时最小（0.62–0.66 s），N = 100 时 0.67–0.68 s，N = 200 时 0.79–0.97 s，N = 500 时 5.1–6.2 s。

### 游戏自己留下的对象

Play 模式里游戏用代码建、并用 `HideFlags.DontSave` / `HideAndDontSave` 标记的对象带着 `DontUnloadUnusedAsset`，`UnloadUnusedAssets` 永远不会卸掉它们，而 Editor 里没有别的东西会销毁它们：

- `RuntimeUi.CreateDocument` 的 `PanelSettings`：文档的宿主随 Play 模式结束销毁，`PanelSettings` 留下。集成 Editor 里每次进出 Play 模式稳定多 3 个对象：1 个 `PanelSettings`，加 2 张无名纹理（Unity 自己的，见下文）；空工程里不用 UI Toolkit 时是 0 个。
- `RuntimeUi` 静态缓存里的 TextCore `FontAsset`，`WorldText.LocaleMaterial` 静态缓存里的 TextMeshPro 材质：下一次域重载清空缓存后，这些对象再也没人引用，也卸不掉。

这些对象现在只带 `DontSaveInEditor | DontSaveInBuild`（`WorldText` 的材质另带 `HideInHierarchy | NotEditable`），照样不会被保存，但没人引用时可以被卸掉。还在用的（`UIDocument` 引用的设置、静态缓存里的字体和材质）照样留在内存里：`UnloadUnusedAssets` 会沿场景对象、组件和静态字段找引用。Player 里的行为不变。

`PlayModeObjectLeakTests.RuntimeObjectsDoNotOutlivePlayMode`（`Assets/Tests/PlayModeSmoke/Editor/`）跑两次 Play 模式。第一次用 `RuntimeObjectLeakTestSupport.MakeRuntimeObjects` 经游戏代码建这三类对象（一个文档、四种语言的字体及其后备字体、一个世界文字材质），用 `EditorUtility.CollectDependencies` 连同它们用到的非资产对象（图集纹理、材质）按 `EntityId` 记进 `SessionState`。第二次什么也不做，只为了它的域重载清空静态缓存。之后 `EditorUtility.UnloadUnusedAssetsImmediate()`，记下的对象只要还有一个存在，测试就失败并列出类型、名字和 hide flags。

测试只看游戏自己建的对象，不统计 Editor 里的全部对象，因为 Unity 自己也会留下对象：空工程里，只要一次 Play 模式用过运行时 UI Toolkit 面板（不论几个），退出后就多 2 张无名的 256×4 RGBA32 `HideAndDontSave` 纹理，卸载也去不掉；不用面板时不多。每张 4 KB，不影响重载耗时，项目也管不到。

这三类对象不是变慢的主因。空工程里 300 个泄漏的 `PanelSettings`（各带过一个 `UIDocument`）对重载耗时没有可测的影响（10 次平均 1148 ms，之后 1102 ms）。修掉它们是为了不让 Editor 越用越占内存，并让上面的测试能抓到以后的同类泄漏。

### Unity 7.0：字体资源要显式销毁

7000.0.0a23 的金丝雀（定时运行 47716278739）里 `PlayModeObjectLeakTests` 失败，留下的正是 `RuntimeUi` 的 6 个 `FontAsset`（3 个字体各一个主资源、一个后备资源），`PanelSettings`、图集纹理和世界文字材质都卸掉了。7.0 进 Play 模式时照样做了代码重载（日志每次都有 `Reloading assemblies for play mode` 和 `Code Reload Profiling`），`s_chains`、`s_assets` 也已清空，可 `UnloadUnusedAssetsImmediate` 一个也没卸（`Unloading 0 unused Assets`）：重载之后还有东西引用这些字体资源。是谁没有查到；CoreCLR 的代码重载只换掉用户程序集的 AssemblyLoadContext，旧上下文要等 GC 才真正卸载，引擎程序集里 TextCore 的静态缓存也不再随重载清空，两者都可能。

所以 Editor 里 `RuntimeUi` 用 `[InitializeOnLoadMethod]` 挂 `playModeStateChanged`，在 `EnteredEditMode` 时清空两个缓存并 `DestroyImmediate` 其中的字体资源。此时用它们绘制的面板已经随 Play 模式销毁，下一次 Play 会话会重新建。6.7 和 7.0 都走这条路，不按版本分支；只在 Editor 里编译，Player 不变。金丝雀 run 47793300926 上测试通过。

## Alternatives considered

- **进 Play 模式时不重载域** — 重载次数会少一个数量级，Unity 6.7 对新工程默认就这么做。但游戏把状态放在静态字段里，第二次进 Play 模式会卡在开屏；这个决定和理由见 [Unity 6.7 下进入 Play 模式必须重载脚本域](2026-11-29-unity67-domain-reload.md)，这里不推翻。
- **关掉搜索索引** — UUM-161715 正是"SearchDatabase 在域重载时泄漏"，而集成工程的索引文件有 74 MB。但空工程关掉索引后每次仍涨约 18 MB；没有在集成工程里单独测关索引的效果，所以不为它改工程设置。
- **给文档宿主加一个组件，在 `OnDestroy` 里销毁 `PanelSettings` 和主题** — 释放时机确定，宿主一销毁就释放，不用等下一次卸载。但每个宿主多一个组件，`GetComponents` 的结果跟着变；字体和材质在静态缓存里，没有宿主可挂。只去掉 `DontUnloadUnusedAsset` 一处改动就在 6.7 上覆盖三类对象，测试也证明它们都能卸掉；7.0 上字体资源要另外在回到 Edit 模式时销毁（见上）。
- **namecheck 规则禁止运行时代码用 `DontSave` / `HideAndDontSave`** — 能在编译前拦住。但 `Panel`、`Sprite`（反编译代码）和 `SpineCompactSkeleton` 的网格也用 `DontSave`，它们由自己的 `OnDestroy` / `DestroyMesh` 显式销毁，并不泄漏；规则得带例外清单，而只看标志也看不出有没有销毁。按行为检查的测试不需要例外。

## Consequences

- **收益**：每次进出 Play 模式不再多留对象；以后有游戏代码建出卸不掉的对象，`PlayModeObjectLeakTests` 会在本地 Unity 检查里失败，并列出类型和名字。
- **代价与已知上限**：Unity 自己的泄漏还在，每次重载仍涨 30–40 MB、越来越慢；集成 Editor 靠每 100 次重载换一个新的来控制。维护者自己的 Editor 同样如此：每次改脚本编译、每次进 Play 模式都算一次重载；几百次之后进 Play 模式明显变慢、内存涨到数 GB，重启 Editor 就恢复。该测试每次多进出两次 Play 模式（几秒）。升级到 6000.7.0f1 或更新的 Unity 时要用上面的空工程办法重测；若不再泄漏，就重新考虑 100 次这个阈值。

## Verification

- `RiseAndSwine.Tests.PlayModeSmoke.PlayModeObjectLeakTests.RuntimeObjectsDoNotOutlivePlayMode` 在修复后通过；把 `RuntimeUi.cs`、`WorldText.cs` 换回 `DontSave` / `HideAndDontSave` 时失败，列出留下的 `PanelSettings`、`FontAsset` 和材质。
- 重测 Unity 泄漏：在 6000.7.0b11 空工程里放一个 `[InitializeOnLoad]` 脚本，每次加载时记录 `Profiler.GetTotalAllocatedMemoryLong()`，用 `SessionState` 计数后在 `EditorApplication.delayCall` 里调用 `EditorUtility.RequestScriptReload()`，到次数后调用 `EditorApplication.Exit(0)`；运行 `Unity -batchmode -projectPath <空工程>`，再从日志的 `Domain Reload Profiling` 行读耗时。
