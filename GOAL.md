# Rise and Swine 现代化改造：主代理任务书

你是这次改造的**主代理**，在我的 Mac 上通过 T3 Code 运行，仓库是 `NewbieXvwu/rise-and-swine`。你的职责是拆分任务、派活、验收、做关键决策；只有在其他模型额度用完、或审查发现问题时，才亲自写大段代码。

下面的事实来自一次全仓库扫描（基线提交 `7388c54a`）。数字是静态分析得出的，**动手前请用仓库现状再核对一次**，有出入以仓库为准，并告诉我。

---

## 0. 背景与目标

- 这是 Bad Piggies 2.3.6 的反编译 fork，目前在 Unity `6000.6.11f1`、BiRP、IL2CPP 上，发布 Apple Silicon 的 macOS 版和未签名的 iOS 版。
- **目标**：同时服务原版玩家和 mod 玩家。
  1. **原版手感绝对不能变**（物理行为是这个游戏的核心）。
  2. 代码可读性尽量高，依赖和写法现代化、符合最佳实践。mod 作者要能像读 Minecraft 源码一样读懂原版代码。
  3. 给 modder 尽可能大的自由：数据 mod 加上 Harmony 级别的代码 mod（类似 Minecraft 的 Mixin）。iOS 不支持 mod，加载 mod 时直接提示即可。
  4. 主线在 Unity 6.7 LTS 上，同时保证代码能在 Unity 7.0 上编译。
- 这是开源爱好项目，没有生产级的稳定性要求，成本和时间都不是问题，但**行为回归是问题**。

## 1. 工作方式

### 1.1 环境
- 本机已经通过 Unity Hub 装好了 Unity，命令行直接输入 `unity` 就能调用。**先确认装的是 6.7 beta（`6000.7.0bXX`）**，并告诉我具体版本号。
- 同一个工程目录同时只能开一个 Unity。每个 worktree 都有自己的 `Library`，首次导入要十几分钟、占十几 GB。磁盘预算大约 150GB。
- 子代理默认**只改代码、不打开 Unity**。编译和测试统一在一个"集成 worktree"里跑，或者交给 CI。需要的话可以搭一个本地 Unity Accelerator 来共享导入缓存。
- **Unity 许可证同一时间只能激活一台机器**，GitHub 上的 macOS runner 也很紧缺。CI 怎么分工见 §5.1：每个 PR 的 Unity 编译和测试主要在本机跑。

### 1.2 派活规则（用 `delegate_task`，默认 `isolation:"worktree"`）

| 执行者 | 推理强度 | 适合的任务 |
|---|---|---|
| **工具（不用模型）** | — | 机械性重写：去掉多余的 `this.`、把 `Delegate.Combine/Remove` 改成 `+=`/`-=`、统一格式。用 Rider Code Cleanup 或 `dotnet format`。资产重序列化和 API Updater 交给 Unity 自己做。 |
| **DeepSeek Harness：DeepSeek V4.1 Flash** | Max | 大部分实现工作。任务边界清晰、有测试兜底的都可以交给它：重命名、API 替换、删死代码、写检查脚本、清理 CI、给别人的 PR 做初审。它的水平只比前沿模型落后一两代，别把它当低端模型用。 |
| **Codex：GPT-6.2 Sol** | High（一旦定下就很难改的设计用 Ultra） | 真正难的问题：URP 相机叠加和 RCAS、关卡烘焙、物理回放测试框架、`goto` 满天飞的反编译代码重构、零件注册表和存档迁移、在 Unity CoreCLR 上验证 Harmony。 |
| **Antigravity：Gemini 4 Hydrogen** | xHigh | **只当审阅者，不写代码。** 它的幻觉率偏高，而且爱说好话。给它的指令里要写明：只列出具体缺陷，每条都要给出 `文件:行号` 和理由，不要总结和夸奖。它报出的问题只当线索，你要自己去核实。 |
| **你（Claude）** | — | 架构决策；所有动到"隐形约定"（§3）的改动；最终验收；其他模型额度用完时亲自上。 |

- **交叉审查**：高风险改动必须由另一家的模型审查，不能自己写自己审。例如 DeepSeek 写的交给 GPT 或 Gemini 审，GPT 写的关键改动由你审。
- **结构化汇报**：要求子代理交回"改了哪些文件 / 跑了哪些测试、结果如何 / 风险点和不确定的地方"。你只在看到风险点时才去读具体 diff，别让上下文被 diff 塞满。
- **全仓库范围的机械性改动**（格式化、重序列化）必须单独、串行地做，不能和其他任务并行，否则一定冲突。
- 第一步先写好 `AGENTS.md`，再软链接一份成 `CLAUDE.md`，把 §3 的隐形约定、代码风格、"提交前必须跑检查脚本"等规则写进去，所有代理共用这一份规范。

### 1.3 Git 与汇报
- 一个任务一个分支、一个 PR，不要直接推到 main。机械性的大提交要单独成提交，并登记到 `.git-blame-ignore-revs`。
- **多汇报**：每开始一个阶段、每派出或收回一个子任务、每遇到意外，都在对话里用一两句话告诉我进展。这些说明要写在聊天里，别只写在文件里。
- §5 记录了我已经做好的决定，照着执行。新出现的、需要我拍板的问题，先停下来问我，同时可以并行推进其他不受影响的任务。

## 2. 推荐顺序

1. 删除 M5 构建 → 2. 升级到 6.7 → 3. 一次性机械迁移 → 4. 删死代码，同时改造成只读联机 → 5. 搭测试网 → 6. 替换废弃 API → 7. 迁 URP，并开启 7.0 金丝雀任务 → 8. 可读性重写 → 9. 可 mod 化架构 → 10. 切换桌面后端，开放 mod

对应 §4 的阶段：A → B1 → B2–B5 → C、D → E → F → G → H → I1–I5 → I6。J 可以穿插在任何时候做。

大规模重命名（第 8 步）**必须在对外宣布支持 mod 之前完成**。Harmony 是按方法名打补丁的，开放 mod 之后再改名会弄坏一批 mod。

---

## 3. 隐形约定：名字本身就是数据（改名前必读）

下面这些地方，改了成员名编译照样通过，游戏却会悄悄坏掉：

1. **关卡数据 `.bytes`**（`Assets/BundledAssets/**/*_data.bytes`，共 278 个）。这是 Rovio 的私有二进制格式，里面直接存了约 80 个**字段名**，比如 `m_constructionGridRows`、`m_partTypeCounts`、`m_targetTime`、`m_pressureID`、`targetForce`、`m_darkLevel`、`m_oneStarContraption`、`m_threeStarContraption`。`ObjectDeserializer` 用反射 `GetField` 和 `GetProperty` 按名字赋值，找不到就**静默跳过**。`[FormerlySerializedAs]` 对这条路径无效。代码里已经有几处手写的别名补丁：`"time"` 对应 `m_Time`、`m_IsKinematic` 对应 `isKinematic`、`"orthographic size"`。
2. **`MethodCaller`**：prefab 里存了 105 个不同的方法名和 81 个组件名，运行时分别用 `GetComponent(string)` 和 `GetMethod` 查找。`PullButton.methodToCall` 同理。
3. **`EventProperty`**：用 `Type.GetType(m_eventTypeName)` 按类名找类型，所以一旦加上 namespace 就会失效。全项目 551 个实例里，502 个是 `None`，48 个是 `UIEvent`，1 个是 `TimeBombExplodeEvent`。
4. **`SendMessage`/`BroadcastMessage`**：游戏代码里约 16 处调用，大约 7 种消息：`Lit`、`TextUpdated`、`OnDataLoaded`、`VerticalScrollButtonActivate`，以及 `On{Show,Hide,Enable,Disable}Button`。都带着 `DontRequireReceiver`，找不到接收者也不会报错。
5. **存档里的键名**：`GameProgress`（`Progress.dat`，AES 加密加 SHA1 校验）、`Settings.xml`、`Achievements.xml`、`PlayerPrefs` 里的字符串键，以及 `WPFPrefs` 存的装置 XML（`partType` 存的是**枚举的整数值**）。
6. **Unity YAML 里的序列化字段名**：2191 个 prefab 和 33 个场景。改名要加 `[FormerlySerializedAs]`。

**治理原则**：能在代码里写死的就别用字符串（用接口、枚举或 `nameof`）；必须数据驱动的就加检查；任何"找不到"都必须报错。

---

## 4. 任务清单

### 阶段 A：先做的小事
- [ ] **A1 删除 M5 构建。** 涉及：`Assets/Editor/MacReleaseBuild.cs` 的两次构建和 `-mcpu=apple-m1/m5` 参数切换，改回只构建一次；删掉整个 `.github/scripts/setup-macos-llvm.sh`（它存在的唯一原因是让 clang 认识 `apple-m5`）以及工作流里装 LLVM 的步骤；`macos-release.yml` 的 artifact 拆分、`check-macos-release.yml` 的下载规则、`benchmark-macos-cache.yml` 的缓存键（工作流里共约 16 处 M5 相关内容）；README 里相关的发布说明。`unity-macos.sh` 里的 `patch_llabs_header` 同时服务 iOS，先保留，升级 6.7 后再评估要不要。这个任务**适合当第一次派活的试金石**：交给 DeepSeek Max 改，CI 验收。

### 阶段 B：升级引擎和一次性机械迁移
- [ ] **B1 升级到 6.7 beta。** 在独立分支里做。CI 的 `unity-macos.sh` 从 `ProjectVersion.txt` 读取版本和 changeset，确认它装得上 beta 版。
- [ ] **B2 一次性迁移，每一步都单独提交。**
  - 在本地接受 API Updater 的改写。CI 目前每次都带着 `-accept-apiupdate` 临时改写一遍，但结果从不回到仓库。它会顺带处理 `Rigidbody.velocity/drag/angularDrag` 这类 API。
  - Reserialize All，用来取代每次 CI 都要跑的 `ReleaseBuildSteps.UpgradeLegacyAssets`。现在的 prefab 还是 2018.3 之前的旧格式，`PhysicMaterial` 资产也是旧格式。
  - 在编辑器里重新保存一次 Project Settings。`ProjectSettings.asset` 还是 serializedVersion 18，里面残留着 Xbox One、Lumin、Metro、Daydream、Facebook SDK 7.9.4、UNet 的配置；`EditorSettings` 里有 Collab 设置和 Sprite Packer V1 模式；`NetworkManager.asset`（UNet）和 `ClusterInputManager.asset` 对应的功能都已经被移除。
  - 清理相机上的 **46 个 `GUILayer`**（这个类在 2019.3 已删除）和 **47 个 `FlareLayer`**（全项目没有任何 LensFlare）。修复 `CoinSalePopup.prefab` 和 `CrateCrazePopup.prefab` 里引用不存在脚本 GUID `41d4b6198544da9b45c711b8668e1d34` 的 Missing Script，那个组件有个 `allowOnClick` 字段。
  - 提交 `Packages/packages-lock.json`。
  - 完成后删掉 `UpgradeLegacyAssets` 和 CI 里的 `-accept-apiupdate`。
- [ ] **B3 清理 `Packages/manifest.json`。** 资产和代码都确认没用到的模块：`ai`、`cloth`、`director`、`screencapture`、`terrain`、`terrainphysics`、`tilemap`、`umbra`、`vehicles`、`video`、`wind`、`xr`、`unityanalytics`（已按 YAML class ID 核对过，资产里没有对应组件）。等阶段 C 删掉 PlayFab 后再删 `unitywebrequestwww`；删掉 Spine 的 `SkeletonGraphic` 后再删 `com.unity.ugui`（它是全项目唯一引用 `UnityEngine.UI` 的文件）。
- [ ] **B4 物理设置。** `DynamicsManager` 里的 `m_ReuseCollisionCallbacks` 改为 1。已查过，没有任何代码把 `Collision` 对象存到回调之外，所以是安全的。`m_AutoSyncTransforms: 1` 先别动，等有了测试再评估。
- [ ] **B5 跑一遍 Project Auditor**（6.4 起已内置），拿到权威的废弃 API 和静态状态问题清单，用来核对本任务书里的数字。

### 阶段 C：只读联机，同时断掉 Rovio 的网络依赖
已核实的现状：
- `NetworkManager` 对 `cloud.rovio.com` 做 DNS 解析和 ICMP Ping，DNS 能解析就认为"在线"；里面还用到了 `Thread.Abort`。
- `HatchManager.Start` 会调用 `CheckAccess`，然后用 `LoginWithCustomID` 登录 PlayFab 正式服 `27DC`（开发服是 `7988`，由 `gameconfig.bytes` 里的 `SkynestBackend` 决定），走的是旧的 `WWW`。
- `CustomId` 写死成 `"HatchID"`，并且 `CreateAccount=true`，所以所有 fork 玩家共用同一个账号。这个账号（显示名 `guest-Hat|HatchCustomerID`）已经冲到了正式服 `CakeRaceWins`、`CakeRaceCupA`、`CakeRaceCupA2` 三个榜的第一名。
- 2026-11-29 实测，服务器完全在运行：云脚本 Revision 10，第 512 赛季，当天还有官方版玩家上传回放。

要做的事：
- [ ] **C1 改成每次安装一个随机 ID。** 不再用 `"HatchID"`，改为首次运行时生成一个随机 ID 存到本地，显示名的生成逻辑也一起改。
- [ ] **C2 删掉所有写操作**，让联机变成严格只读：`CakeRaceMode` 上传 `replay_track_{i}` 回放（`UpdateUserData`，权限 Public）、`CakeRaceWins` 胜场（`AddScore`）、`ReportCupScore`；`CakeRaceMenu.cs:873` 的 `UpdateUserData`；`PlayFabManager` 里的 `SetDisplayName`。
- [ ] **C3 删掉"服务器数据覆盖本地"的逻辑**：登录成功后把服务器的 `PlayerStatistics` 写进本地 `GameProgress`，以及 `CakeRaceWins<=0` 时调用 `ResetCakeRacePersonalBests`。另外，`HatchManager.PlayerIsReady` 会调用 `GameProgress.ChangePlayer("")`，从磁盘重新加载存档，可能丢掉启动后还没保存的进度。修掉这个问题。
- [ ] **C4 只保留这些读操作**：`GetLeaderboard`、`GetLeaderboardAroundPlayer`、`GetPlayerStatistics`、`GetUserData`，以及调用云脚本 `fetchOpponentReplay(trackIndex, playerLevel, handicap)` 和 `fetchCakeRaceWeek`。对手回放的格式其实只是一张"吃到每块蛋糕的时间表"，`collectTimes` 里的 `-1` 键对应终点。
- [ ] **C5 用一个精简的 REST 客户端替换整个 PlayFab SDK。** 现在的 SDK 是 2018 年的 2.39 版，525 个文件，散落在 `Assembly-CSharp` 和 `Assembly-CSharp-firstpass` 两个目录里。新客户端用 `UnityWebRequest` 实现上面几个接口，大约一两百行。之后删掉 SDK、Ionic（29 个文件，只被 PlayFab 用到）、PlayFab 自带的 JSON 库、`playfabsharedsettings.asset`。
- [ ] **C6 改造 `NetworkManager`**：不再依赖 Rovio 的 DNS，删掉线程和 `Thread.Abort`。下面这些功能都靠 `CheckAccess` 判断联网，改完后逐个确认还能用：`HatchManager`、`CakeRaceMenu`、`AdReward`、`SnoutCoinAdRewardDialog`、`DoubleRewardButton`、`DailyChallengeButton`、`DailyChallengeLoader`、`FreeLootCrate`、`DailyChallengeRevealAd`，以及 `VisibilityConditionManager` 的 `check[38]`。
- [ ] **C7 加一句界面提示**："你的游戏成绩不会上传到服务器"。按 Apple 的中文文案风格写，8 种语言都要有。
- [ ] **C8 外链**：`URLManager` 指向 `http://cloud.rovio.com/link/redirect/...`，主菜单里还有 Rovio 的 YouTube 链接。删掉或者换成项目自己的链接。
- [ ] **C9 离线蛋糕赛（已确定要做）**：服务器不可用或没联网时，按赛道基准时间加随机扰动生成对手的"吃蛋糕时间表"。界面上要明确告诉玩家当前是离线模式。

### 阶段 D：删死代码
我会另外附上一个可达性分析脚本 `reach.py`，请把它放到 `tools/analysis/` 下，运行方式：`python3 -I reach.py <仓库根目录> out.json`。它从 Build 场景、Resources 和所有 AssetBundle 资产出发，沿 GUID 引用确定哪些脚本被资产挂载，再沿类型名引用往下传播。结论偏保守：同名冲突会让本该判死的代码"活着"。

- [ ] **D1 删除 1342 个脚本里的 230 个不可达文件**：游戏自身 53 个（约 2700 行，比如 `EpisodeSelector`、`InfiniteEpisodeSelector`、`CartoonFrameSprite`、`SocialButtons`/`SocialSimulator`、`Leadboards`、`WebViewManager`、`Terrain*` 三件套、`MeshCombiner`（真正在用的是 `MeshCombine`）、`HelperArrow`、`Scissor`、`CloudSaveIcon`……）、Spine 34 个（包括 `SkeletonGraphic`、`SkeletonRagdoll/2D`、`SkeletonGhost`）、PlayFab 135 个、Ionic 6 个、MentalTools 2 个（`BezierFollower`、`LineHelper`）。
  - ⚠️ **MentalTools 的 `BezierCurve` 和 `BezierMesh` 在用**：`LitArea.prefab` 挂着它们，第 6 章有 9 个暗关引用了这个 prefab。
  - ⚠️ **Spine 整体在用**：有 42 个 prefab 用了 `SkeletonAnimation`。
- [ ] **D2 `DeviceInfo.ActiveDeviceFamily` 写死返回 `Android`**（反编译时 `#if` 被折叠成了常量）。有大约 25 个 `== Ios/Pc/Osx/BB10/WP8` 分支永远不会执行。**按现在的实际行为（即 Android）把这些分支常量折叠掉**，然后删掉这个枚举和 `DeviceDependency` 组件。千万别去"修好"它，那会激活一堆半截代码。顺带处理 `SingletonSpawner` 的平台单例列表：`GameCenterManager`、`AppRater`、`pc/appupvalidator`、`pc/updater` 永远不会被创建，可以连同 `SocialGameManager` 和 `UnityEngine.Social` 的调用一起删掉。
- [ ] **D3 运行时永远不执行的部分**：
  - 拍照整条链：`SnapshotEffect`、`Photoshot Effect.shader`（AssetRipper 没还原出着色器程序的空壳）、`IngameCamera.TakeSnapshot`、`snapshotButton`。
  - `GuiManager` 里的 `Pc` 分辨率分支。
  - `ServerTime`（成功回调路径是空的）、`NotificationManager`（3 行的空类）。
  - 脚本被剥光、只剩空 GameObject 的 prefab：`FacebookManager`、`FlurryManager`、`HockeyAppSpawner`、`RovioShelfManager`。它们在每个场景里都会被实例化。
  - 中国版 splash 序列（`BuildTypeChina=false`）、`renrenbutton` 和 `weibosbutton`。
- [ ] **D4 新代码里的残留**：`DesktopGraphicsPipeline` 顶部注释里的 "IMGUI (settings panel, cheats)" 已经过时，现在是 UI Toolkit；`TextSharpener.LateUpdate` 里的 `float num = 1f;` 和 `m_renderScale` 是删除 SSAA 后的残留。

### 阶段 E：测试网（大规模重构之前必须完成）
- [ ] **E1 名字引用检查脚本，接入 CI**：从关卡 `.bytes`、prefab 和场景里提取所有被引用的字段名、方法名（`MethodCaller` 和 `PullButton`）、组件名、事件类型名，逐个确认代码里存在、参数签名对得上。再把 `SendMessage` 里的字符串和存档键做成固定清单，一起检查。
- [ ] **E2 让 `ObjectDeserializer` 在找不到字段时报错**，而不是静默跳过。只需改一行。
- [ ] **E3 先隔离随机数，再建物理测试框架。** 影响物理的随机数有：
  - `Balloon` 绳长乘以 `Random.Range(0.8,1.2)`，水平位置偏移 ±0.5；
  - `SpringBoxingGlove` 左右偏转方向用随机数抛硬币决定；
  - `Pig`、`PigMechanic` 等的眨眼、表情在 `Update` 里不停消耗**同一个全局随机数序列**，所以帧率会通过随机数间接影响物理；
  - `CakeRaceKingsFavorite` 和 `DailyRewardBundle` 会用 `InitState` 重置全局随机数。
  
  影响玩法的随机数要改用独立的生成器，装饰性的随机继续用全局的。随机扰动是原作手感的一部分，**保留，只是让它变得可控**。另外，`SuperMagnet`、`SpringBoxingGlove`、`PartSecret` 等在 `Update` 里改力或速度。
- [ ] **E4 物理回放测试，分两层**：
  1. 严格回放：固定种子，`Physics.simulationMode = Script`，`Update` 逻辑也按固定频率步进。把每关自带的 `m_oneStarContraption` 和 `m_threeStarContraption` 放上去跑，比较轨迹的哈希值。用来验证纯重构没有改变任何行为。
  2. 统计测试：每关参考解法用 N（比如 50）个种子各跑一遍，记录通关率。在**有意**改动行为、切换脚本后端之后跑。
- [ ] **E5 存档兼容测试**：读入一份原版存档，确认往返之后内容一致（`CryptoUtility` + `SettingsData`）。
- [ ] **E6 每关截图比对**，给 URP 迁移做验收用。
- [ ] **E7 几条 PlayMode 冒烟测试**：主菜单 → 选关 → 进关 → 通关 → 存档。

### 阶段 F：替换废弃 API
- [ ] `ParticleSystem` 的旧属性改用 `main` 模块访问，共 6 处：`BasePart:694`、`LootWheelRewardingRoutine:188`、`ObjectDeserializer:200,206`、`PartListing:1337`。
- [ ] `LineRenderer.SetVertexCount/SetWidth/SetColors`，8 个文件 21 处（`HelperArrow` 本身是死代码）。
- [ ] `Collision.contacts`，10 个文件 18 处，每次访问都会分配数组，改用 `GetContact` 和 `contactCount`。
- [ ] `CryptoUtility`：`AesManaged` 换成 `Aes.Create()`，`SHA1CryptoServiceProvider` 换成 `SHA1.Create()`，`Rfc2898DeriveBytes(key, salt)` 换成 `Rfc2898DeriveBytes(key, salt, 1000, HashAlgorithmName.SHA1)`。**加密结果逐字节不变**，旧存档照样能读，用 E5 验证。
- [ ] **⚠️ 不要给 `FindObjectsByType` 补 `FindObjectsSortMode` 参数**。这个枚举从 6.5 起已被废弃，现在不带参数的写法就是对的。
- [ ] `SendMessage` 改成接口调用，比如 `ILightReceiver.Lit()`。`EventProperty` 改成枚举（`None`/`UI`/`TimeBombExplode`），配一个编辑器迁移脚本，`EventSender` 里的反射代码整段删掉。`MethodCaller` 保留数据驱动的方式，靠 E1 的检查兜底；迁到 UnityEvent 是可选的，它只是带来更好的编辑器工具，改名照样会出问题。
- [ ] `IngameCamera:276` 用字符串启动的协程；`Hashtable`/`ArrayList` 共 86 处，换成带类型的集合。
- [ ] JSON 库统一成一个：现在有 MiniJSON、`Pathfinding.JsonFx`（只有 `BuildCustomizationLoader` 和 `IapManager` 在用，删掉）、SharpJson（只有 Spine 在用）、PlayFab 自带的（阶段 C 会删掉）。`WPFPrefs` 用的 `XmlSerializer` 要保证存档格式兼容。
- [ ] **输入系统：现在就迁到 Input System**。它在 6.7 变成了核心包，API 没有变。`Assets/Plugins/macOS/RSTrackpad.mm` 这个桥接**要保留**：Input System 不提供 macOS 触控板的捏合手势和惯性滚动阶段。
- [ ] IMGUI 只剩两个用户：`FPSCounter`（改为默认关闭、设置里可开）和 `GUITextureAspectFix`（给 `HUD` 用的蓝图显示），改用 UI Toolkit 或普通的四边形面片实现。
- [ ] **不用做（收益太低）**：`Camera.main`（2020.2 起已经有缓存）、`new WaitForSeconds`、`OverlapSphereNonAlloc`。

### 阶段 G：迁 URP（兼容 7.0 的前提）
Unity 7.0 已经删除 BiRP：BiRP 项目在 7.0 里会全黑，Surface Shader 和固定管线语法也不再支持。官方建议先在 6.7 迁到 URP，再用 7.0 打开。

这个游戏迁 URP 很容易：没有任何 Light 组件，没有 GrabPass，着色器都没写 LightMode 标签，所以那些不打光的简单 CG 着色器大多可以直接在 URP 里渲染。主要工作：
- [ ] 相机叠加：每个场景一般两台相机，共有 15 台只清深度的叠加相机，改成"基础相机 + 叠加相机"的结构。
- [ ] 把 `DesktopGraphicsPipeline` 的 RCAS（现在是 Camera + `CommandBuffer` 挂在 `CameraEvent.AfterEverything` 上，这是 BiRP 专用接口）改写成 URP 的 Renderer Feature。
- [ ] 删掉 10 个着色器里的 `Fog { Mode Off }`。`curve.shader` 里的 `TEXTCOORD1` 只是拼写错误，顺手改掉。
- [ ] 用 E6 的截图比对验收。
- [ ] **CI 加一个 7.0 金丝雀任务**：把项目复制一份，用 7.0 alpha 打开、编译、跑测试。**这个任务失败只报告，不阻止合并，也绝不提交它产生的任何文件**，因为被 7.0 序列化过的资产退不回 6.7。本地如果要用 7.0，必须用单独的 `git worktree`，绝不能用它打开主工作目录。7.0 进入 beta 或正式版后再考虑切换主线。已知 7.0 去掉了 Mono 桌面播放器；`Environment.Exit` 会抛异常；不再定义 `DEVELOPMENT_BUILD` 和 `UNITY_64`（游戏里都没用到）。

### 阶段 H：可读性重写（分层进行，每层单独提交）
不算第三方库和我们自己新写的代码，游戏代码有 639 个文件、约 10.4 万行。反编译痕迹的量级：
- `this.` 23305 处，`base.` 2696 处；
- `num`、`flag`、`array2` 这类自动生成的变量名约 4600 处；
- 没解释的浮点字面量约 4700 处；
- `Delegate.Combine/Remove` 192 处；
- `UnityEngine.Object.` 全限定名 590 处；
- `goto`/`IL_xx` 标签 31 处（在 `CakeRaceComplete`、`WPFMonoBehaviour`、`DailyChallengeLoader`、`LevelManager`、`AncestorPig`、`ConstructionUI`、`CoroutineRunner` 里）；
- 缩进不统一：596 个文件用 Tab，43 个用空格。

分层做：
- [ ] **H1 工具清理**：配好 `.editorconfig`，用工具跑一遍，不改变任何语义，用 E4 的严格回放验证。
- [ ] **H2 局部变量改名**（局部变量不会出现在任何数据文件里），按子系统拆成小 PR，主要交给 DeepSeek。
- [ ] **H3 成员和类型改名**，必须通过 E1 的检查。改关卡数据里出现的字段名，要用正式的别名特性（比如 `[LevelDataName("m_targetTime")]`）来代替现在散落的手写补丁。
- [ ] **H4 结构性改动**：给魔法数字命名；重构 `goto`；整理 `WPFMonoBehaviour` 里那几个遮蔽旧属性的缓存属性（`animation`、`collider`、`renderer`、`rigidbody`）；拆分 asmdef（第三方库、Game、Desktop、Modding 各一个）；加 namespace（必须先完成 `EventProperty` 改造）。
- [ ] **第三方代码**：Spine 换回同版本的官方 spine-unity 源码（先确认版本和许可证）；e2dTerrain 放进独立的 asmdef，只读不改。
- 游戏自定义的 `Sprite` 类遮蔽了 `UnityEngine.Sprite`（整套界面是 2012 年那种自研的 MeshRenderer 精灵系统），另外 `GridLayout`、`Button` 也和 Unity 的类型重名。加 namespace 时注意这些冲突。

### 阶段 I：可 mod 化架构（必须在 H 完成之后）
- [ ] **I1 先写目标架构文档**：让你和 GPT-6.2 Sol（Ultra）各自独立出一份方案，交给我对比后拍板。之后把它放进仓库，作为贡献者的规范。
- [ ] **I2 开放的注册表**：`BasePart.PartType` 是一个封闭枚举（50 多个值，在 38 个文件里被硬编码引用 154 次），而且存档的装置 XML 和关卡的 `m_partTypeCounts` 存的都是它的整数值。改成字符串 ID（比如 `rs:balloon`），并提供一张"整数值到 ID"的兼容映射。关卡、章节、成就、本地化文本同理。
- [ ] **I3 内容即数据**：零件定义改成 ScriptableObject；把 278 个关卡"烘焙"成 Unity 原生的 prefab 或场景，之后删掉 `ObjectDeserializer`。这样关卡第一次可以直接在编辑器里编辑。用 E4 和 E6 验收。
- [ ] **I4 公开 API**：建一个 `RiseAndSwine.Modding` 程序集，按语义化版本号管理；以 `EventManager` 的强类型事件为核心，再加一个服务注册表，让 mod 可以查询或替换系统。约定分两层：公开 API 保证稳定；其余内部代码"随便用 Harmony 打补丁，后果自负"。
- [ ] **I5 mod 加载器**：扫描 mods 文件夹，读取清单（ID、版本、依赖、加载顺序）；提供一个 modding SDK 工程模板，让 modder 打出兼容的资源包；mod 内容的存档和原版存档分开存。
- [ ] **I6 切换脚本后端**：IL2CPP 是预先编译的，运行时加载不了 C# 代码。桌面版在 6.7 上改用 **Mono**（Harmony 可用）。在 6.7 的实验性 CoreCLR 播放器或 7.0 alpha 上**验证 Harmony 能不能在 Unity 的 CoreCLR 上工作**，因为 7.0 只剩 CoreCLR 这一种 JIT 后端。换后端后要跑 E4 的统计测试，因为 IL2CPP（经 clang 编译）和 JIT 下的浮点运算可能有细微差异。iOS 继续用 IL2CPP，加载 mod 时提示不支持。换成 JIT 后，macOS 那套 IL2CPP 原生编译缓存也可以从 CI 里删掉。

### 阶段 J：身份、配置、平台与文档
- [ ] 把 `productName` 和 `companyName` 改成 Rise and Swine，并实现存档自动迁移（见 §5 第 5 条）。**这会改变 `persistentDataPath`，迁移逻辑必须和改名在同一个 PR 里**，并用 E5 验证。
- [ ] Android：包名从 `com.rovio.BadPiggiesHD` 改成 `com.newbiexvwu.riseandswine`，`AndroidMinSdkVersion` 从 16 提到 26。
- [ ] 按 §5.1 给 Windows、Linux、Android、Web 加上每晚构建。Web 版先保留现有的 `#if UNITY_WEBGL` 分支；迁完 URP 后启用 WebGPU，并保留 WebGL 2 作为后备。
- [ ] 去掉商店、内购和广告（`IapManager`、`NullIAP`、`AdvertisementHandler`、`AdReward`、`SnoutCoinAdRewardDialog`、`DailyChallengeRevealAd` 等），先出一份游戏内经济的调整方案给我看。
- [ ] FPS 计数器改为默认关闭，在设置面板加开关。
- [ ] 动画转接头 + Playables（§5 第 7 条），以及 TextMesh 迁移（§5 第 6 条），都排在阶段 G（URP）之后。
- [ ] 离线蛋糕赛（C9）不再是可选项，按 §5 第 8 条做，并加上"离线模式"的界面提示。
- [ ] 重写 README：Building 部分还是旧的上游地址和手动拷贝 AssetBundle 的流程；支持平台写的是 Android/WebGL，没写 iOS。
- [ ] 清理 `gameconfig.bytes` 里的 `EnableCheats`、`EnableAds`、`EnableFlurry`、`CustomerId: GooglePlay`、`SkynestBackend`。

---

## 5. 我已经拍板的决定（2026-11-29）
1. **作弊/调试菜单：所有人都能进**，保持 `EnableCheats` 的效果。联机已经改为只读，作弊不会影响别人。
2. **FPS 计数器：默认关闭，设置面板里可以打开。** 用 UI Toolkit 重写，去掉 IMGUI 依赖。
3. **正式支持的平台**：macOS、iOS、**Windows、Linux、Android、Web**。Web 版在迁完 URP 后同时勾选 **WebGPU 和 WebGL 2** 两种图形接口，浏览器不支持 WebGPU 时退回 WebGL 2。注意：BiRP 不支持 WebGPU，URP 的支持目前还是实验状态。iOS、Android、Web 都只能用 IL2CPP，不支持 C# mod，加载时要提示；数据 mod 以后再考虑。Android 包名改成 `com.newbiexvwu.riseandswine`，最低 API 26。
4. **商店、内购、广告：去掉真钱购买和看广告的入口**，原本要付费或看广告才能拿的奖励改为直接获得（或者用游戏内货币兑换）。具体怎么调整游戏内经济，先出一份方案给我看。
5. **应用身份：改成 Rise and Swine**，并自动迁移存档：首次启动时把旧 `persistentDataPath` 里的内容复制到新目录，旧目录保留不删。macOS 的 bundle ID 已经是 `com.newbiexvwu.riseandswine`。
6. **文字：TextMesh 全部迁到最现代的方案。** 目前是 TextMeshPro（6.x 起已并入 uGUI 包），同时评估 6.7 新加的实验性 Advanced Text Generator（ATG）。写一个批量转换脚本，用截图比对验收。迁完后删掉 `TextSharpener`。
7. **动画：用"转接头 + Playables"。** 写一个跟旧版 `Animation` 用法对应的播放组件（播放、淡入切换、状态查询），游戏代码的 268 处调用统一改为调用它，底层用 Playables 实现。动画片段批量关掉 `m_Legacy`。Unity 的新动画系统会在 Unity 7 这一代分批上线，到时候只替换转接头内部。这个组件也属于 mod 的稳定 API。
8. **离线蛋糕赛：要做**，作为服务器不可用或没联网时的后备，并且**在界面上明确告诉玩家当前是离线模式**。
9. 还需要我决定的只剩 **I1 的架构方案**，到时候再问我。

## 5.1 CI 规划（macOS runner 很紧缺，Unity 许可证同一时间只能激活一台）
- **每个 PR，Linux，不装 Unity**：名字引用检查、`reach.py`、格式检查、脚本自身的测试。
- **每个 PR，本机**：由你在"集成 worktree"里跑 Unity 编译和全部测试，跑完用 `gh` 把结果作为一个提交状态（比如 `local-unity-tests`）连同摘要写回 PR。
- **合并到 main，macOS runner**：只做 macOS 和 iOS 的发布构建（保持现状，共用 `macos-release` 并发组）。
- **合并到 main（改动涉及代码或资产时）以及手动触发，Linux runner + Unity**：完整测试，Windows/Linux/Android/Web 构建，7.0 金丝雀任务（只报告，不阻止合并）。**不设定时任务**：我不是每天都在开发，没有改动时不要白跑。跟发布构建共用并发组，避免许可证冲突；需要的话加排队逻辑，不要让任务互相取消。
- Unity 许可证：每个激活名额最多同时激活两台机器，其中一台大概率被我本机占着，所以 CI 按"一次只跑一个 Unity 任务"来设计。不要为了并行去注册第二个账号。
- 物理回放测试的参考哈希按平台分开存（macOS ARM 和 Linux x86 的浮点结果不保证一致），只在同平台之间比较。
- GitHub Actions 每个仓库只有 10GB 缓存，新增缓存前先看占用情况。

## 6. 已经验证过、不要重复踩的坑
- PlayFab 云脚本的源码我们看不到。从 API 调用次数看，两个函数应该都是只读的，但无法 100% 保证。
- 不要直接用游戏本身去测联机：它会登进那个共用账号，用服务器数据覆盖本地统计。
- `Camera.main` 已经有缓存，`OnLevelWasLoaded()` 在这里只是 `IAPInterface` 自己的方法名（不是 Unity 的废弃回调），`TEXTCOORD1` 只是拼写错误：这几条都不是问题。
- `link.xml` 里的 `preserve="all"` 是有意的（为了 `MethodCaller`、`EventProperty` 和 `ObjectDeserializer` 的反射），只有拆分程序集或改成 JIT 后端后才能重新考虑。

开始吧。第一件事：确认 Unity 版本、写好 `AGENTS.md`，然后把 A1 派给 DeepSeek。每完成一步都告诉我一声。
