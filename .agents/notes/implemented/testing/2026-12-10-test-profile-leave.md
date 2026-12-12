# Agent Note: 测试存档用 TestProfile.Leave 收尾，先停自动存档再还原目录

Status: implemented

## Problem

Play 模式测试共用一次 Play 会话。驱动（`Assets/Scripts/Game/TestSupport/`）在 `Begin` 里用 `TestProfile.Use` 把 `GameProgress` 绑到临时存档目录，`End` 里把 `WPFPrefs.TestProfilePath` 还原。测试结束后游戏照常运行，`GameProgress` 手里仍是测试存档的数据，`EnableAutoSave` 仍为 true，`Update` 一看到改动就写回去。`SettingsData` 的文件路径在绑定时就定了，所以这些写入只会落在测试目录：目录被测试删掉后写入失败，`m_lastSaveOk` 变成 false 后不再重试。按现在的代码，日常存档不会因此被写：重新绑定只发生在 `ChangePlayer`，调它的只有 `GameProgress.Awake`（单例在一次 Play 会话里只启动一次）和 `TestProfile.Use`（指向下一个测试目录）。但测试结束后游戏不该再写任何进度：现在要靠写入“恰好失败”兜底，哪天有代码在路径还原成空以后重新绑定，写的就是 `ModLoaderBootstrap.ResolveSessionSaveDirectory()`，也就是维护者日常用的存档目录；而且九个启动游戏的驱动里两个收尾和其余不一样，新驱动照抄哪一个全凭运气。

审计 `TestProfile.Use` 的全部调用（#489 修复时发现 GoalArea 这一处）：

| 驱动 | 收尾时停自动存档 |
|---|---|
| `PlayModeSmokeTestSupport`、`CutoverScreenSmokeTestSupport`、`Batch1CrateTestSupport` | 停（各自用反射写 `EnableAutoSave`，找不到属性时静默跳过） |
| `AutoBuildSampleTestSupport`、`BalloonSandbagSampleTestSupport`、`BuildUiSampleTestSupport`、`ContraptionSampleTestSupport` | 停，再把之前的 `m_data`、`m_currentPlayer` 和自动存档开关一起还原 |
| `GoalAreaTestSupport`、`WheelTraceTestSupport` | **不停**，只还原路径 |
| `ModLoaderTestSupport.SaveContraptionIntoDirectory` | 只为写一个蓝图临时换目录；调用时游戏没在运行（空场景），`Use` 的重新绑定用不上 |

`SaveCompatTestSupport` 和 `PartSampleTestSupport` 只直接改 `TestProfilePath`，不调 `Use`，也不启动游戏，不在此列。

审查 #530 时又发现：`Use` 只重新绑定 `Progress.dat`。游戏会写的持久数据全部列在下面（12-11 审计）：

| 存储 | 路径怎么定 | 测试能不能碰到 |
|---|---|---|
| `Progress.dat`（`GameProgress`） | `ChangePlayer` 时按 `PersistentDataPath` 定 | 能；`Use` 已重新绑定 |
| `Settings.xml`（`UserSettings`） | `Awake` 时定一次，之后每个 setter 立即保存，退出 Play 模式时再存一次 | **能**：进关卡（`GameManager` 记页码）、选章节、皮肤按钮（`CustomizationManager.SetLastUsedPartIndex`）都会写。游戏启动后它一直指向第一个启动游戏的测试目录；游戏若在没有测试目录时启动，就是 Editor 的日常 `Settings.xml`。`BuildUiSampleTestSupport` 的 `RestoreSettings` 还会主动把记下的旧对象存回去 |
| 蓝图（`WPFPrefs.SaveContraptionDataset`） | 每次保存时读 `PersistentDataPath` | 能，但测试期间落在测试目录 |
| `PlayerPrefs` | Unity 的 Editor 偏好 | 游戏只写一个键：原版会话下离线登录（`HatchManager.InitPlayer` → `InstallId.GetOrCreate`）在没有 `hatch_install_id` 时创建它。所有驱动都跳过在线登录，但跳过的路径仍会调 `InitPlayer(false)`；单独跑一个没有 `PrebuildSetup` 的测试类（如 `BuildUiSampleTests`）时会话是原版，就会写 Editor 的 `PlayerPrefs`。作弊菜单的“清空 PlayerPrefs”和截图构建的 `DeleteSaveData` 测试碰不到 |
| Mod 目录（`active.json`、`loading.marker`、`profiles/.blocked`） | `SaveRoot` | 自动化会话不写；Mod 加载测试用自己的临时根目录 |

## Decision

- `TestProfile.Leave(previousProfile)` 是结束测试存档的唯一出口：先调 `GameProgress.StopAutoSaveForTests()`（仅 Editor，替代各处按名字反射 `EnableAutoSave`），再还原 `TestProfilePath`。下一个测试的 `Use`（或下一次启动的 `GameProgress.Awake`）会重新打开自动存档。
- 九个启动游戏的驱动的 `End` 都改调 `Leave`。四个样本驱动先 `Leave`，再还原之前的进度对象和自动存档开关；同一次调用里改了先后，中间不跑帧，最终状态不变。`ModLoaderTestSupport` 写蓝图改成和 `SaveCompatTestSupport` 一样只临时改路径，不再调 `Use`；`EndVanillaMainMenuCheck` 直接调 `StopAutoSaveForTests`。
- namecheck 第 26 项（`tools/namecheck/TestProfileChecks.cs`）：游戏代码里调了 `TestProfile.Use` 的类型（顶层类型连同嵌套类型，partial 各部分合在一起，读所有 `#if` 分支）必须也调 `TestProfile.Leave`，并且不能自己给 `TestProfilePath` 赋值。self-test 第 32 项给出两种违规和一个 partial 跨文件的合规写法。
- `Use` 把游戏会写的存档全部转到测试目录（只在 Editor 编译，播放器 IL 不变）：
  - `Settings.xml`：`UserSettings.RebindForTests()` 照 `Awake` 的做法在当前存档目录（即测试目录）新建并加载 `SettingsData`，所以测试目录和 `Progress.dat` 一样从空设置开始；游戏还没启动时不用做，`Awake` 自己会读测试目录。它在 `GameProgress` 之前执行，因为新进度的格式迁移会写一个设置。`Leave` 不把设置换回去：游戏继续拿着测试的设置，退出 Play 模式时的那次保存也只落到测试目录。
  - `PlayerPrefs`：`Use` 用已有的 `InstallId.OverrideVanillaPrefsForTests` 装一份内存副本，里面预先放入 Editor 现有的安装 ID（只读），所以游戏看到的 ID 不变，没有 ID 时只在副本里新建；`Leave` 撤掉。测试超时没跑到 `Leave` 时副本留着，下一个测试的 `Use` 沿用它，不再叠一层。
  - 蓝图本来就每次保存时读路径，不用改。
- `BuildUiSampleTestSupport` 删掉 `IsolateSettings`/`RestoreSettings`：它的设置文件现在就是测试目录里那份，开始时没有 `LastUsed_` 键（样本记录时也是这样），结束时没有要还原的东西。
- 第 26 项再加一条：调了 `Use` 的类型除 `GameProgress` 外不对任何对象调 `Save`（`x.Save()` 和 `x?.Save()` 都算）。`PlayerPrefs` 不用另加：游戏代码在 `InstallId` 和作弊菜单之外直接用它，已有的检查就会报错。存档交给游戏写，游戏写进 `Use` 绑定的目录；驱动自己存的对象可能是 `Use` 之前拿到的，`RestoreSettings` 就是这样写到日常文件的。self-test 第 32 项加一个违规例子，合规例子里加上 `GameProgress.Save()`。

## Alternatives considered

- **在 Play 模式冒烟的公共收尾里断言自动存档已关、日常存档没被改** —— 能直接看到结果，也能覆盖“`Leave` 写了却没在收尾里跑”的情况。但驱动分散在多个测试程序集（冒烟、动画、Mod 加载），没有共用的 setup；要在每个测试后比对日常存档目录，就得先在测试里解析出日常目录再做快照，这本身就要碰那个目录。namecheck 不用 Unity、每次 `tools/check.py` 都跑，能拦住最常见的错法：照抄驱动时漏掉停自动存档。所以选静态检查。
- **只给 GoalArea 和 WheelTrace 各补三行反射** —— 改动最小。但停自动存档的反射已经抄了七份（三个冒烟驱动、四个样本驱动），再抄只会再漏；反射找不到属性时静默跳过，也违反“查找失败必须报错”的规矩。
- **把 `EnableAutoSave` 改成 internal，驱动直接赋值** —— 不用新方法。但游戏代码里任何地方都能打开或关闭自动存档；只开放一个 Editor 下的“停止”入口，测试能做的事就只有这一件。
- **`Settings.xml` 用当前设置的内存副本，只把文件名改到测试目录** —— 测试读到的设置和改动前完全一样。但改动前测试读到的本来就是“第一个启动游戏的测试的空设置 + 之前各测试写进去的值”，依赖执行顺序；副本还会把维护者的日常设置带进测试。从空设置开始与游戏在测试期间才启动的情况一致，也和 `PartSampleTestSupport` 自己建的设置一致，`BuildUi` 的样本也正是从空设置记录的。
- **`Leave` 把 `UserSettings` 换回 `Use` 之前的对象** —— 之后的非驱动测试会读到原来的设置。但那个对象可能就是日常文件，换回去以后退出 Play 模式的保存又落到日常文件上，而且超时没跑到 `Leave` 时状态会和正常结束不同。不换回去，正常结束和超时的结果一样。
- **在存档层加运行时守卫：自动化会话里存档路径不在测试目录就报错** —— 能拦住根本没调 `Use` 的新驱动。但 Editor 截图（`CaptureInEditor`）也用自动化会话，Mod 加载测试故意在自己的临时根目录下跑原版会话，守卫要为它们开例外；静态检查拦住的是这次真正出过的错法（驱动自己存档）。

## Consequences

- **收益**：任何调 `TestProfile.Use` 的测试结束后游戏都不再定时自动存档（四个样本驱动把会话原来的进度和自动存档开关原样恢复，是有意的例外）；暂停、退出时的保存和显式的 `GameProgress.Save()` 不受这个开关管，但 `SettingsData` 的路径在构造时就定了，它们写的仍是测试自己的文件夹。`Settings.xml` 和 `PlayerPrefs` 也随 `TestProfile` 切换（12-11 补上）：测试期间游戏写的设置只落到测试目录，即使测试超时没跑到 `Leave` 也一样，不再写维护者的日常 `Settings.xml` 和 Editor `PlayerPrefs`。新驱动漏写 `Leave` 或自己存档时 `tools/check.py` 当场失败（碰 `PlayerPrefs` 本来就会失败）。
- **代价与已知上限**：检查只按语法认 `TestProfile.Use(...)` / `TestProfile.Leave(...)`，经 `using static` 或别名的调用看不见；它也只确认类型里调了 `Leave`，不确认 `Leave` 真的在收尾时运行。蓝图在 `Leave` 还原路径后照常落到原来的目录，与改动前相同（游戏在测试之后由玩家操作才会存蓝图）。测试改用空设置后，依赖前一个测试留下的设置（章节、页码）的测试会变；这种依赖本来就随执行顺序变。根本不调 `Use` 就启动游戏的新驱动，检查看不见。

## Verification

- `python3 -I tools/check.py`（含 namecheck 第 26 项）和 `tools/namecheck` 的 `--self-test`（第 32 项）。
- 把 `GoalAreaTestSupport.End` 里的 `TestProfile.Leave` 换回直接赋值，namecheck 报出该文件的两条问题。
- 12-11：`python3 -I tools/ci/compile-check.py`（Editor 和各播放器配置）无错误，`tools/check.py` 和 namecheck `--self-test` 通过。Play 模式测试（`BuildUiSampleTests` 等）由合并前的本地 Unity 检查跑。
