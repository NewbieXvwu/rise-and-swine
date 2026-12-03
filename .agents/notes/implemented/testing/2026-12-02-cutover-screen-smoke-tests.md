# Agent Note: 组件切换界面的 PlayMode 冒烟测试

Status: implemented

## Problem

本机的 Unity 检查只跑 EditMode、PlayMode 和一条从 splash 到主菜单、1-1 的冒烟路径。最近的 Spine 烘焙、`Animation` → `AnimationPlayback`、`TextMesh` → `TextMeshPro` 切换覆盖了很多只有真实玩家才会打开的界面：商店和购买确认框、战利品箱、赛季结算、蛋糕赛菜单和结算、普通/沙盒选关、King Pig 喂食、设置、制作人员名单、通关结算。Workshop 在 main 上坏了一天，就是因为没有一条测试打开它；同类问题在其它界面还会悄悄出现：序列化字段变成 null、组件被删掉、`Awake` 抛异常，而编译和已有测试都看不出来。

## Decision

`Assets/Tests/PlayModeSmoke/CutoverScreenSmokeTests.cs` 新增一条 `EveryCutoverScreenRuns`，驱动代码在 `Assets/Scripts/Assembly-CSharp/TestSupport/CutoverScreenSmokeTestSupport.cs`（只在 `UNITY_EDITOR` 下编译，测试程序集通过反射启动并轮询 `Finished` / `Failure`）。一次运行按真实流程打开：

- 主菜单的设置弹窗和桌面设置面板、制作人员名单；
- 商店的全部页面和两个购买确认框；
- 选关的普通 episode 按钮和旋转后的 sandbox 按钮，以及 `Episode1LevelSelection`；
- King Pig 喂食；
- 蛋糕赛菜单和用 `None` 奖励显示的赛季结算框（显示被切换过的 BarrelPig）；
- 真实的战利品箱对话框，点开后的奖励揭示；
- R-1 的蛋糕赛结算界面（真实建车、开跑、超时）；
- 1-1 通关后的 `LevelComplete`。

每个界面在它自己的就绪条件满足后检查：

- 活跃的 `SpineCompactPlayback` 有 clip、已初始化、有 `State`、有 `MeshRenderer`；
- 活跃的 `AnimationPlayback` 有 clip，`m_Clips` 和 curve 里没有 null，名称/循环数组长度匹配；
- 活跃的 `TextMeshPro` 有 font 和 material，`TextMesh` 有 font 和 material；
- 活跃的 `SpineBakedRenderer` 有 material，活跃的 `SkeletonAnimation` 有 `SkeletonDataAsset` 和 `state`；
- 每种切换组件在界面上的数量达到该界面应有的下限，并把 present/active 数量写进报告；
- 整个运行期间没有 `Error` / `Exception` / `Assert` 日志；失败信息带上出错的 stage。

关键取舍：

- **一次运行而不是每个界面一条测试**：PlayMode 会话和 splash 启动是固定成本，一次启动约 10 秒；拆成十条会把新增运行时间推高。界面按场景切换顺序排列，失败时 `stage` 直接指出停在哪个界面。
- **复用真实流程，不直接实例化预制件**：只有真实按钮/场景才会执行 `Awake`、`OnEnable`、`MethodCaller`、资源加载和存档逻辑，直接 `Instantiate` 会漏掉这些。只有赛季结算和设置弹窗按游戏自己的入口打开。
- **离线 fresh-save**：沿用 `TestProfile.Use` 的临时存档目录、`HatchManager.SkipOnlineLoginForTests` 和静音；另外把 `NetworkManager` 的 `lastCheck` 设成未来时间、`connected` 设成 false，让 `CheckAccess` 同步返回离线，而不是发 `UnityWebRequest`。这样 `CakeRaceMenu`、`FreeLootCrate`、每日挑战和 Hatch 都不会碰网络。
- **战利品箱的 `EpisodeLootCrate`**：它由 `CompactEpisodeSelector` 作为 `m_preButtons` 实例化，普通和 sandbox 模式都会检查到；真实的箱子对话框另走 `LootCrate.SpawnLootCrateOpeningDialog` 并用 GuiManager 的 raycast 点开。
- **战利品箱的就绪信号**：对话框打开后 `closeButton` 和它的文字先被隐藏，`LootCrateButton` 的介绍动画结束后才可点，开箱后 `closeButton` / `closeButtonGfx` 才重新显示。测试先等 `LootCrateOpenDialog.DialogOpen`、`LootCrateButton.canBeHit`、`crateOpened` 加两个 close 对象的 `activeSelf`，再等活跃 `TMP_Text` 大于零；每一步都是 20 秒超时，超时就带 stage 失败。此前固定等 24 帧后就要求箱内 TMP≥1，介绍动画偶尔还没走完，于是偶发 0；现在不再用帧数猜时机。
- **制作人员名单的 TMP 切换还没有合进 main**：测试按 `TextMesh` 和 `TextMeshPro` 的总数断言（≥400），两种代际都覆盖；清单的实际数量写进报告。切换合入后同一断言继续成立，不需要改测试。
- **结算界面的播放组件**：#193 把 `LevelComplete` 的动画切换完成后，通关结算有 27 个活跃的 `AnimationPlayback` 和 30 个 present；测试断言至少 20 个活跃、30 个 present，并逐个检查 clip 和 material curve。蛋糕赛结算的三个 compact 玩家全部断言 active。

## Alternatives considered

- **每个界面一条 `[UnityTest]`** — 失败隔离更好；但每条都要从 splash 启动，固定成本会把新增时间推高到几分钟，违背“新增运行控制在 90 秒内”的要求。
- **直接实例化预制件或调用 `GameManager.Load...` 跳过 UI** — 最短、最稳；但正是这些入口和 `Awake`/`OnEnable` 路径在切换后出问题，跳过 UI 就测不到 Workshop 那种回归。
- **把 `Debug.LogError` 全部加 allowlist** — 能让测试在 main 上变绿；但会掩盖真实的空引用和字段丢失，任务明确要求不要这么做。
- **只在 EditMode 读 YAML 断言组件引用** — 不启动游戏、更快；但看不到运行时的 `Awake`、`State`、`font`、`Material` 和异常日志，正好漏掉这次发现的两处问题。
- **把测试塞进现有 `PlayModeSmokeTests`** — 复用启动；但现有测试已经被 PR #192 改动，且它关注主菜单→存档，混在一起会让失败定位和评审都更难。

## Consequences

- **收益**：每次本机 PlayMode 检查多约 33 秒，覆盖 13 个之前没有测试打开的界面；两类真实问题已经被它抓到并修复：`SeasonEndDialog` 的 `AnimationLoop` 还指向被删掉的 `SkeletonAnimation`（见 [赛季结算的 AnimationLoop 修复](../bug-fix/2026-12-02-season-end-dialog-animation-loop.md)），以及 `SandboxLevelButton` 在正常的“未解锁 S-M”路径上打 `LogError`。
- **代价与已知上限**：测试依赖 `Assets/StreamingAssets/AssetBundles` 里的 staged bundle，和游戏本身一样；没有 bundle 会在主菜单或选关前超时。部分切换组件在该存档状态下是隐藏的（商店的免费木箱、选关的两个 playback），测试只断言 present 和活跃的同类组件。制作人员名单的 TMP 切换合入前，文本断言同时接受旧 `TextMesh`。界面数量是当前数据的事实，新增/删除界面时要同步更新。
- **没有行为变化**：临时存档、离线网络缓存、静音和 Hatch 跳过都只在测试期间设置并在 `End()` 恢复；正式游戏路径不变。

## Verification

```sh
python3 -I tools/check.py
Unity -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode -testFilter CutoverScreenSmokeTests -testResults /tmp/cutover.xml
```

本机结果：`EveryCutoverScreenRuns` 单次约 32 秒通过；修复就绪信号后连续 10 次 `-batchmode` 运行全部通过（31.99–33.46 秒）；每个界面的 present/active 数量见测试日志里的 `Cutover screen smoke:` 报告。
