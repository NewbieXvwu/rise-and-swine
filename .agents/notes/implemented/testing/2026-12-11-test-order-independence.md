# Agent Note: 启动游戏的 Play Mode 测试只能放在冒烟程序集

Status: implemented

## Problem

本地 Unity 检查（`tools/ci/local-unity-check.sh`）每个 Play Mode 测试程序集单独发一次请求，所以各自一个 Play 会话；同一程序集里的测试共享这个会话，按全名排序执行。启动真实游戏的测试结束时让游戏继续跑，`GameManager` 等单例留在 DontDestroyOnLoad 里。冒烟程序集 `RiseAndSwine.PlayModeSmokeTests` 的测试就是按这个前提写的（来历见 [Play 模式冒烟测试](2026-12-01-playmode-smoke-test.md)）；其他 Play Mode 程序集（动画、消息）的测试假定世界是空的。

PR #489 里，`GoalAreaPlaybackTests` 还在 `RiseAndSwine.AnimationTests`，namespace 一改排序，它排到了 `AuthoredEventPlaybackTests` 前面，后者的 StarLevelTransition 测试真的加载了 `LevelStub`，在离原因很远的地方失败（经过见 [文件夹与 namespace](../architecture/2026-12-04-folders-and-namespaces.md) 的“测试顺序”）。#489 把 GoalArea 移进冒烟程序集、给 StarLevel 测试加了“没有 `GameManager`”的断言，这只修了那一处：下一个启动游戏的测试放错程序集，仍然要等排序变了才会在别的测试里暴露。

## Decision

- **名字检查 29（`tools/namecheck/TestSessions.cs`）**：冒烟程序集以外的 Play Mode 测试程序集里，任何顶层类型都不能“启动游戏”，违反就在 `tools/check.py` 里报出，指明是哪个类型、经过哪个类型、哪一行调用。
  - “启动游戏”：代码里加载场景（`SceneManager.LoadScene`/`LoadSceneAsync`、`EditorSceneManager.LoadScene(Async)InPlayMode`）或调用 `DontDestroyOnLoad`，或者点名了这样的类型：同程序集或 `Assets/Tests` 下的标识符（不算限定名左边的 namespace 段），或者字符串里的类型全名（测试经 `Type.GetType` 找 Assembly-CSharp 的 TestSupport 类型就是这样）。只读 `Assets/Tests` 和游戏 `TestSupport` 文件夹的顶层类型，不追游戏代码本身：游戏里几乎每个类型都能几步走到 `LoadScene`，追下去会把 StarLevelTransition 这种“在空世界里调用真实 API 然后失败”的测试也判成启动游戏。
  - 测试程序集：`Assets/Tests` 下引用测试框架（`TestAssemblies` 或 `nunit.framework.dll`）的 asmdef；`includePlatforms` 只有 Editor 的是 Edit Mode，其余是 Play Mode。
  - 自保：没有名为 `RiseAndSwine.PlayModeSmokeTests` 的 Play Mode 测试程序集，或其中没有一个测试被认出在启动游戏，检查报“失去跟踪”，不会因为认不出启动方式而静默通过。
- **GoalArea 的移动**：本 PR 原样带上 #489 对 `GoalAreaPlaybackTests` 的移动（新文件、`.meta` 和删掉的 style-debt 文件与 #489 逐字节相同，两边先后合并都不冲突），否则检查 29 在 main 上就报它。
- **修掉的泄漏**：`LegacyBatch2SamplingTests` 每轮新建的 `RuntimeSpriteDatabase`（Awake 里 `DontDestroyOnLoad`）从不销毁，`ConvertedGraphSamplesLikeLegacy` 一次留下 7 个；`ToolboxReopensOnThePlaybackStopFrame` 改了静态的 `GameProgress.m_data` 没有还原，临时设置文件也没删。这些都会被同会话里排在后面的测试看到（`Singleton<T>.Instance` 用 `FindAnyObjectByType` 找，DontDestroyOnLoad 里的对象也找得到）。现在每个测试销毁自己的精灵库，还原 `m_data`，删除临时文件。排在它后面的动画测试（LegacyBatch3/4、Mask、MaterialCurve、PartTutorial、PlaybackEnableOrder、SandboxToggleParity、ToonsEyes）都不读精灵库和进度，或者自己建，所以没有测试依赖过这份泄漏。
- **本地检查的冒烟收尾**：冒烟测试打开 SplashScreen 进 Play，停下后 Editor 一直停在这个场景。现在停下后打开一个新的空场景。测试运行本身不受这个场景影响：测试框架（1.9）进 Play 前用 `CreateBootstrapSceneTask` 新建一个空场景（`NewSceneSetup.EmptyScene`，Single 模式），放进测试控制器，以它为活动场景进 Play；项目也没有设 `playModeStartScene`。Play 会话如果从别的场景开始，测试控制器不在场，一个测试都不会跑，本地检查的 `--verify` 会因此失败。这一步只是不让下一个使用 Editor 的人按 Play 就在日常存档上启动游戏。

## 清点（12-11，main 加上 #489）

- **Play Mode**：启动游戏的测试全在冒烟程序集（AutoBuild、BalloonSandbag、Batch1Crate、BuildUi、Contraption、CutoverScreen、GoalArea、PlayModeSmoke、WheelTrace）；同程序集的 `SpineCompactPlaybackBatchTests`、`WorldTextLocaleTests`（以及 #517 的 `OwnedEventTests`）不启动游戏，在有无游戏时都成立。动画、消息程序集的测试自建自毁对象；`Time.captureDeltaTime` 在多数测试正常结束时归零，只有失败时才会漏给后面的测试，不算顺序依赖，没改。
- **Edit Mode**：所有 Edit Mode 程序集在一个请求里跑，共享一个域。自己进 Play 的测试（`PhysicsReplayTests`、`ModLoaderSessionPlayTests`、`ModLocalizationPlayTests`、`PlayModeObjectLeakTests`、`StaticStateResetTests`、`WheelTeardownTests`）都新建场景，在 `[UnityTearDown]`/finally 里退出 Play、还原 SessionState、环境变量和 Editor 设置；进 Play 会重载域，游戏启动时还会按检查 21 重置静态状态。调用游戏代码的 Edit Mode 支持类（`PartSampleTestSupport`、`SaveCompatTestSupport` 等）各自先保存再还原它们改的静态状态。退出 Play 后，Play 会话里的静态值会留在 Edit Mode 域里，直到下次重载；目前没有 Edit Mode 测试读到它们，这一点没有结构化检查，见 Consequences。

## Alternatives considered

- **每个“干净”程序集加一个程序集级断言（`ITestAction`/`[SetUpFixture]`），测试前确认没有 `GameManager`** — 能抓到静态检查看不到的启动方式（实例化带 SingletonSpawner 的 prefab 之类），还能顺带说出上一个测试是谁。但它只在受害测试那一侧报错，泄漏的测试排在最后时什么也不报；UTF 1.9 里程序集级 `ITestAction` 运行在 `[SetUp]` 之后、`[TearDown]` 之前（`TestCommandBuilder`），在动作里判断“测试留下了什么”会把还没清理的对象算进去；每个程序集要各放一份；而且这里不能开 Unity 验证误报。#489 给 StarLevel 测试加的单点断言已经覆盖了实际出过事的路径；结构性的保证放在 PR 阶段就能拒绝的静态检查上。
- **冒烟程序集开头断言游戏未运行（针对 #535 审查提到的 SplashScreen）** — 测试框架总是从自建的空场景进 Play，否则测试根本不会运行，这个断言只能检查一件不会发生的事，不加。
- **每个测试的 TearDown 统一还原 `Time`、`EventManager`** — 只解决失败时的连锁失败；正常通过的运行里没有发现靠它们才通过的测试。#517 已在 `OwnedEventTests` 自己的 TearDown 里清 `EventManager`，那是它改了什么就还原什么，不需要一个全局的。
- **固定执行顺序，或让 GoalArea 换个名字排回后面** — 顺序依赖还在，只是又藏起来了（#489 的笔记已否定）。

## Consequences

- **收益**：再有人在动画或消息程序集（或新的 Play Mode 程序集）里启动游戏，`tools/check.py` 当场失败并说出原因和改法，不再等到排序变化才在别的测试里出现难懂的失败。检查不需要 Unity，几秒内完成。
- **代价与已知上限**：只认得列出的几种启动方式；在测试里实例化带单例生成器的 prefab、或经游戏 API 间接加载场景的测试不会被认出，出事时靠受害测试（如 StarLevel 的断言）报错。按简单名匹配标识符可能多报，多报时改名或把类型移进冒烟程序集即可。Edit Mode 一侧没有对应的结构化检查：将来出现读 Play 会话残留静态值的 Edit Mode 测试，需要重访这个决定。冒烟程序集里不启动游戏的测试必须在有无游戏时都成立，这是约定，检查不了。

## Verification

- `python3 -I tools/check.py`：不带 GoalArea 的移动时只报 `Assets/Tests/Animation/GoalAreaPlaybackTests.cs`；带上移动后、以及 main 合并 #489 后都无报错。
- 名字检查自测四例：在干净程序集里经 TestSupport 全名字符串（带 `+Runner` 嵌套和程序集后缀）、直接 `LoadSceneAsync`、经调用 `DontDestroyOnLoad` 的同程序集类型启动游戏都被报出；只在冒烟程序集和 Edit Mode 里启动游戏、引用冒烟 namespace（其中有同名类）和同名局部变量不报；改名冒烟程序集、冒烟测试都不启动游戏时报“失去跟踪”。
