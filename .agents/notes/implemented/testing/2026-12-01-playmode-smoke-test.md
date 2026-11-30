# Agent Note: 主菜单到存档的 PlayMode 冒烟测试

Status: implemented

## Problem

E7 要证明"主菜单 → 选关 → 进关 → 通关 → 存档"这条真实玩家路径没有断。已有的物理回放测试从空场景直接创建关卡，跳过菜单和存档；`tools/ci/local-unity-check.sh` 的冒烟只从 splash 走到 1-1 的建造界面，而且用 `GameManager.LoadLevelSelectionAndLevel` 直接进关，既没有按 UI 走，也没有通关和存档断言。

## Decision

`Assets/Tests/PlayModeSmoke/` 里有一个 PlayMode 测试 `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave`，约 13 秒：

- 从真实的 `SplashScreen` 场景开始，等它自己进 `MainMenu`。
- 按组件数据找按钮，不按子物体下标：主菜单找 `MethodCaller` 指向 `MainMenu.OpenLevelMenu` 的 `Button`，选关找 `EpisodeButton.Index == 0`，关卡找 `MethodCaller` 指向 `LevelSelector.LoadLevel` 且参数为 `"0"` 的 `Button`。
- 打开 1-1 后，用关卡自带的 `m_oneStarContraption` 建造（见下），再按 `EventSender.UIEventType == UIEvent.Type.Play` 的按钮开跑，并像引擎/火箭按钮那样发送 `UIEvent.Type.ActivateEngines` / `ActivateRockets`。
- 等 `LevelManager.HasCompleted` 和 `GameState.Completed`，再等结果界面把 `_stars` 写进 `GameProgress`，然后按结果界面的 `UIEvent.Type.NextLevel` 按钮继续。
- 最后 `GameProgress.Save()`，用 `SettingsData` 从临时目录重新读 `Progress.dat`，断言 `Level_21_completed == 1`、`Level_21_stars == 3`。

测试驱动代码在 `Assets/Scripts/Assembly-CSharp/TestSupport/PlayModeSmokeTestSupport.cs`，只在 `UNITY_EDITOR` 下编译。测试程序集不能引用预定义的 `Assembly-CSharp`，所以测试通过反射调用这个驱动并轮询 `Finished` / `Failure`。

几个关键取舍：

- **临时存档只改 `WPFPrefs.PersistentDataPath`**。新增 editor-only 的 `WPFPrefs.TestProfilePath`，优先级高于 `PhysicsReplay.ProfilePath`。不能直接用 `PhysicsReplay.ProfilePath`：它还会让 `BundleDataObject` 从 AssetDatabase 读所有 `Episode_*` 资源，真实 UI 要的漫画贴图 `Comic_Episode_Intro_01` 不在该路径下，流程当场报错。回放的 `ProfilePath` 保持原语义，严格回放不受影响。
- **HatchManager 启动时会先 HEAD PlayFab 并自动登录**。测试在 `Begin` 里设置 editor-only 的 `HatchManager.SkipOnlineLoginForTests`，让 `Start` 直接走 `OnLoginError()` 的离线分支；默认 false，正式游戏仍走原来的网络检查。整个运行不登录、不访问网络。
- 临时目录在 `Library/PlayModeSmoke/<guid>`，测试 teardown 删除；`End()` 关闭 `GameProgress` 自动存档后再恢复路径，避免会话收尾时写回真实存档。
- **首次存档的 1-1 按钮会先走开场漫画**。漫画的 Continue 按钮要等滚动结束才启用，批处理 Editor 里会超过 30 秒。测试把该按钮当成"已看过开场漫画的回归玩家"：写入 `LevelSelector.OpeningCutscene + "_played"`，再用同一个 `MethodCaller.SetMethod` 把它接回 `LoadLevel`，然后按同一个按钮。漫画本身不在本测试范围内。
- **1-1 没有三星期蓝图**。严格回放基线 `episode_1/level_21/three-star` 明确记为 missing；`m_threeStarContraption` 里只有一星解。这个一星解仍能完成全部三个目标，结果界面确实记 3 星，所以测试用它并断言 3 星。以后关卡数据补上三星解时，应改用三星解并保留同一断言。
- **PlayMode 测试程序集不能被标成 Editor-only**。`RiseAndSwine.PlayModeSmokeTests.asmdef` 不写 `includePlatforms: ["Editor"]`，否则 Unity 会把 `[UnityTest]` 归到 EditMode。物理回放测试相反，它们是自己进 Play 模式的 EditMode 测试。

## Alternatives considered

- **沿用 `PhysicsReplay.ProfilePath`** — 与回放完全同一条存档隔离路径，最少新代码；但真实菜单会加载 episode bundle 里的漫画贴图，`BundleDataObject` 的 AssetDatabase 分支只认识 `Resources` 下的关卡资源，流程在选关后的漫画处直接失败。
- **调用 `GameManager.LoadLevelSelectionAndLevel` 或直接 `SetGameState` 进关** — 最短、最稳定；但绕过了主菜单和选关按钮，正是任务要求不要做的事。现有 CI 冒烟已经覆盖了这条捷径。
- **等开场漫画自己滚完再按 Continue** — 最忠实；实测 30 秒内不会启用按钮，会把整个测试推到两分钟上限之外，而且漫画滚动本身不属于"主菜单到存档"的断言。
- **改测 1-2 或其他有三星解的关卡** — 有三星蓝图；但任务指定 1-1，而且 1-2 在全新存档里没解锁，还得先伪造通关，反而多一层不可信状态。
- **把测试放进现有的 `RiseAndSwine.PhysicsReplayTests`** — 不用新程序集；但 PlayMode 与 EditMode 的分类由程序集决定，混在一起会让严格回放的时钟假设和测试会话管理更难说清。

## Consequences

- **收益**：每次本机 PlayMode 检查都会用约 13 秒验证真实按钮路径、通关和落盘；任何菜单事件、`MethodCaller` 数据、关卡蓝图或 `Progress.dat` 键的破坏都会在这里报出具体阶段。
- **代价与已知上限**：测试依赖 `Assets/StreamingAssets/AssetBundles` 里已 stage 的启动包，和游戏本身一样；没有包时会在主菜单前超时并给出阶段名。`WPFPrefs.TestProfilePath` 是 editor-only 的测试钩子，正式玩家代码路径不变。开场漫画、每日挑战和结果界面的动画细节不在断言范围内；1-1 的三星断言依赖"一星解完成全部目标"这一当前数据事实，关卡数据改动时需要重看。
- **没有行为变化**：`TestProfilePath` 默认为空，取值链退化为原来的 `PhysicsReplay.ProfilePath ?? Application.persistentDataPath`；`SkipOnlineLoginForTests` 默认 false；`Begin`/`End` 只在测试期间设置和恢复。

## Verification

```sh
python3 -I tools/check.py
unity command test run --mode playmode --filter PlayModeSmokeTests.MainMenuToLevelCompleteAndSave --async-tests true --project-path "$PWD"
```

本机结果：测试 12.37 秒通过，`Progress.dat` 记录 `Level_21_completed = 1`、`Level_21_stars = 3`。
