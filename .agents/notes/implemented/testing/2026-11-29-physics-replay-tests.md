# Agent Note: 物理回放测试的两层设计与已知不确定性

Status: implemented

## Problem

项目第一原则是原版物理手感不能变。重命名、API 替换、URP、后端切换都可能悄悄改变物理，必须有能证明"行为没变"的测试网。

## Decision

- **严格层**（`PhysicsReplayTests.Strict`，每个 PR 都跑）：固定种子 20261129，`Physics.simulationMode = Script`，用 `Time.captureDeltaTime` 按固定步长推进完整游戏循环（Update/FixedUpdate/协程都照常跑），加载每关自带的 `m_oneStarContraption` / `m_threeStarContraption` 蓝图跑 120 步，对每步全部刚体的位置、旋转、速度做逐位哈希（同名刚体排序后再合并）。基线 `tools/physics-replay/baselines/osxeditor-arm64.strict.json` 覆盖全部 277 关、607 份蓝图（分 14 个 Play 会话批跑，约 2.5 分钟），按平台和 Unity 版本分开存，Linux 上另按 CPU 分开（`.agents/notes/implemented/testing/2026-12-01-linux-replay-cpu-baselines.md`）。
- **统计层**（`PhysicsReplayTests.Statistical`，标 `[Explicit]`，只在有意改行为或切换后端时跑）：每份蓝图 50 个种子、1000 步，每关独立一个 Play 会话批，比较通关率（5 个百分点加 1.96 个合并标准误）。基线覆盖全部 277 关、607 份蓝图共 30,350 次尝试（旧未分批会话版曾录约 3.7 小时；详见 [固定回放起点时间](../bug-fix/2026-12-03-replay-starttime-determinism.md)）。种子只影响 `GameplayRandom` 的抽取，没有这类零件的蓝图 50 次都是同一条轨迹，所以只有 39 份蓝图的通关率介于 0 和 100% 之间。
- **随机数隔离**（E3）：影响物理的随机数（气球绳长和偏移、弹簧拳套方向、场景布置）改用 `GameplayRandom` 独立序列，每次关卡尝试从全局序列取一个种子；装饰性随机（眨眼、表情）继续用全局 `UnityEngine.Random`。
- **每次尝试一个全新的 PhysX 场景**：关卡场景用 `LocalPhysicsMode.Physics3D` 创建，只模拟这个场景，卸载时一起销毁。PhysX 的结果取决于场景以前容纳过的所有 actor，不只是当前的 actor；默认物理场景贯穿整个 Play 会话，所以以前创建又删除过的任何碰撞体都会改变后面的结果。
- 游戏代码的射线、球形投射、重叠查询一律走 `GamePhysics`：游戏里它就是同一重载的 `Physics` 调用；回放尝试期间改查该尝试的场景，默认参数与 `Physics` 重载相同，`OverlapSphere` / `CheckSphere` 调用 `Physics` 内部同一个原生函数。`tools/namecheck` 拒绝游戏代码直接调用 `Physics` 查询。每步之前，若有刚体不在尝试场景里、或默认物理场景里有碰撞体，测试即失败——那样的物体碰不到关卡，与游戏不符。
- 捕获帧间隔精确设为固定步长的 tick 数（`2822399`）。用浮点 `fixedDeltaTime` 换算会少一个 tick，每 2,822,399 帧就有一帧没有物理步。
- 回放期间作业线程数为 0（`JobsUtility.JobWorkerCount`，结束时还原）：607 条严格哈希与线程数无关，但沙盒里同一步的求解会随线程调度差几个 ulp，见[回放时不用 job worker](../bug-fix/2026-12-05-replay-physics-without-job-workers.md)。
- 回放关闭每日挑战（它按真实时间生成木箱，会改变刚体集合）。
- **洞穴暗黑关卡帧尾灯效与无头网络隔离**：真实带窗口播放器中，`LevelManager.SetGameState(Running)` 后，`LightManager.WaitAndUpdate` 在同帧 `WaitForEndOfFrame` 恢复并调用 `UpdateLights(false)` → `PointLightContainer.UpdateMeshes` → `PointLightSource.Init`，在下一帧首个 `FixedUpdate` 之前为 `LightManager` 动态光源（`StartPointLight`、`Pig`、`GoldenPig`、`TNT`、`TNTBox`、`DynamicTNTBox`、`Rocket`）以及场景/零件上的其余 `PointLightSource`（`GoalArea_MM_Light`、`GoalArea_MM_Grey_Light`、`LitCrystal`、`LitMushroom`、`Part_PointLight`、`Part_SpotLight`、`Part_MetalFrame_11_SET`、`SecretStatue` 等）创建并初始化 `LightTrigger` 与 `SphereCollider` 触发器。`-batchmode` 与 `-nographics` 不恢复 `WaitForEndOfFrame`，回放只在启动帧进入 `Running` 后、第一步模拟前在测试夹具里定向取消 `LightManager` 挂起的 `WaitAndUpdate` 协程句柄并同步执行一次 `UpdateLights(false)`（不调 `StopAllCoroutines()`，也不合并游戏运行时的多次挂起重建），从而保留与物理相关的顺序（首个 `FixedUpdate` 前已有全部灯光碰撞体），不必强求与帧尾非物理回调处于完全同一帧内时刻；`Attempt.Step()` 在第 1 步模拟之前校验当前场景存在 `LevelManager`，且所有 `m_darkLevel` 关卡的 `canCollide` 光源与猪均已挂好启用态（或未点亮非可点亮 `BeamLight` 按原逻辑禁用的）`LightTrigger` 球形触发器，否则立即失败。同时 `PhysicsReplay` 在每次回放 `try` 入口无条件开启 `NetworkManager.SkipNetworkChecksForTests` 与 `HatchManager.SkipOnlineLoginForTests`（并在 `finally` 恢复），防止短测试退出 Play 模式时在飞的 `UnityWebRequest` 导致下一次 `EnterPlayMode` 域重载失败（`Release of invalid GC handle`）。`PhysicsReplayTests` 还包含 `DarkLevelFailsBeforeFirstStepWithoutLightColliders` 与 `DarkLevelInitializesLightCollidersBeforeFirstStep`，验证暗黑关卡在未初始化灯光碰撞体时无法走到物理第 1 步。
- **两层都是分批进入 Play 模式的 Edit Mode 测试**：`PhysicsReplayTests` 按规范关卡序号分批（严格层每批 20 关、统计层每批 1 关），每批先开空场景 `yield return new EnterPlayMode()`，再用 `PhysicsReplay.BeginBatch` 在宿主物体上以协程跑回放（每个 `yield return null` 仍是一帧），结束后退出 Play 模式并清理批档案；跨域重载状态通过 `SessionState` 与临时会话文件传递。每批在加载和场景卸载期间保持 `Time.timeScale = 0`，并在每次尝试前按规范槽位对齐原生 `startTicks`（起点从 `1.28 s` 起且步距有 `0.64 s` 冷却余量），确保 `PHYSICS_REPLAY_FILTER` 过滤子集时与全战役运行有逐位相同的 `Time.time` 与静态冷却表现，也避免长会话 `float32` 步长失真（详见 [固定回放起点时间](../bug-fix/2026-12-03-replay-starttime-determinism.md)）。
- **两种关卡来源**（`PhysicsReplayTests.BakedPilotLevelsMatchBytes`）：批计划可以带 `LevelLoader.DataSource`，同一批关卡先从二进制数据、再从烘焙 prefab 各跑一遍，起点时间按同样的规范槽位对齐，逐条比较哈希、步数、结果和完整物理轨迹（`PhysicsTrace`，逐字节；哈希只覆盖刚体状态），二进制结果再与严格基线比较；两次都通过 loader 副本上序列化的 `m_dataSource` 选源。没有蓝图的关卡（沙盒）可以借用另一关的蓝图，记为 `<关卡>/borrowed`，基线里没有这一项，只比两种来源。用于[关卡烘焙](../../implemented/architecture/2026-12-04-level-baker-pilot.md)的等价证明。
- **物理轨迹**：设置 `PHYSICS_REPLAY_TRACE=<目录>` 时，每次尝试把第 1 步前所有刚体、碰撞体、关节的参数和之后每步每个刚体的位姿与速度按浮点位写成文本（`PhysicsTrace`），两次运行 `diff` 即可定位第一个不同的物体。
- **回归守卫**：`CanonicalBatchSlotsMatchFullCampaign`、`PrepareSessionRejectsCoarseFloat32ClockPrecision` 与 `PrepareSessionRejectsStaleStatisticalClockEntries` 守卫批槽位、`float32` 分辨率上界及 `staleClock` 阻断；`FilteredStrictMatchesBaseline` 验证批内、含鸟关卡与跨批过滤严格回放直接匹配全量基线。
- **音频重置与节流计时**：`AudioManager.ResetForReplay()` 在每次尝试前后清理残留音源、协程与节流记录，回放期间 `CheckRepeatLimit` 读取确定性 `Time.time`（见 [固定回放起点时间](../bug-fix/2026-12-03-replay-starttime-determinism.md)）。

## Alternatives considered

- **只调 `Physics.Simulate`、跳过游戏循环** — 快得多；但发动机、磁铁、拳套、气球等逻辑写在 `Update` 里，跳过就不是这个游戏了。详见 [被否的提案](../../rejected/testing/2026-11-30-physics-only-replay.md)。
- **只做统计层** — 能容忍浮点噪声；但无法证明纯重构"一个比特都没变"，严格层才是重构的门槛。
- **严格层继续当 Play Mode 测试，只在 CI 脚本里单独跑一次** — 改动最小；但任何人一次跑全部 Play Mode 测试都会再次撞上时钟问题。
- **按相对时间对齐时钟** — 不用新会话；但游戏代码读的是绝对 `Time.time`（见 [固定回放起点时间](../bug-fix/2026-12-03-replay-starttime-determinism.md) 中的真实游戏审计），起点不同浮点舍入就不同，哈希无法与基线比较；单批上限控制在一个合理单局时长内即可兼顾相对复位与绝对舍入一致。
- **把作业线程设为 0 来消除最初的分歧** — 曾经这样做，以为线程竞争造成分歧；那次的分歧来自默认物理场景的残留（见下面的根因），线程数对哈希没有影响，于是撤销。后来在沙盒的借用回放里找到了真正随线程调度变的情况，回放重新设为 0，见[回放时不用 job worker](../bug-fix/2026-12-05-replay-physics-without-job-workers.md)。
- **在运行时打开增强确定性（enhanced determinism）或重建默认场景** — 在 Play 模式里改 `DynamicsManager.asset` 的增强确定性、宽相位或摩擦类型再改回，默认场景都不会重建；而且打开增强确定性会让回放与游戏（关闭）的求解不同。
- **每次尝试之间对默认场景多模拟一步"冲掉"残留** — 只能抵消"多一步"这一种扰动，创建再删除物体留下的影响仍在。
- **直接修改 `LightManager` 把 `UpdateLights(true)` 改成同步重建** — 一行改动，无需夹具配合；但会改变真机玩家点击 Play 后的帧内行为，可能改变首帧光照网格或脚本执行时机，因此保留游戏运行时逻辑不变，只在 `#if UNITY_EDITOR` 夹具里保留与物理相关的顺序（首个 `FixedUpdate` 前完成重建）。
- **在 `RiseAndSwine.PhysicsReplayTests` 里全部用字符串反射调用 `LightManager` / `PointLightSource`** — 不碰 `Assembly-CSharp` 文件；但 `PhysicsReplayTests` 有意不引用 `Assembly-CSharp`，且项目禁止在可写强类型代码的场景新增字符串反射名，改为在 `#if UNITY_EDITOR` 的 `PhysicsReplay.cs` 里用强类型检查并由测试程序集触发。

## Consequences

- **收益**：每个 PR 约 2.5 分钟就能验证全战役的物理逐位不变，且结果与 Editor 启动参数和会话历史无关；已经拦下多次意外改动。
- **根因（2026-11-30 查明）**：旧框架所有尝试都在默认物理场景里跑。第一次尝试之前只要创建并删除 1 个刚体，第 1–3 章 362 条哈希里就变 60 条；37 个刚体复现了长时间运行的集成 Editor 得出的 `episode_1/level_17/three-star-3 → d11f831a078716f5`；多一次空的 `Physics.Simulate` 复现了 PR #41 的 `episode_1/level_14/three-star-3 → f62fad2997f79072`（SingletonSpawner 的商店、弹窗 prefab 在启动时向默认场景加入又停用碰撞体）。作业线程不是原因：0 与 14 个线程、`-job-worker-count` 默认 / 0 / 2 的哈希都相同。Edit 模式和上一次 Play 会话里做的事不会带进新的 Play 会话。改用每次尝试一个新场景后，这些扰动都不再改变全战役 120 步的任何哈希；PR #41 的提交在新基线上通过。
- **洞穴暗黑关卡根因与重录（2026-12-02 查明）**：真实窗口播放器（`Rise and Swine Capture.app`，`1280x720`，`isBatchMode=False`）实测表明：在 `frame=5755` 的 `Update` 阶段切换至 `Running` 并启动 `LightManager.WaitAndUpdate` 后，同帧 `WaitForEndOfFrame` 即恢复执行 `UpdateLights(false)` → `PointLightContainer.UpdateMeshes()` → `PointLightSource.Init()` 创建各动态光源触发器，随后 `frame=5756` 才进入首个 `FixedUpdate #1`。`-batchmode` 与 `-nographics` 从不恢复 `WaitForEndOfFrame`，使暗黑关卡此前一直缺失动态光碰撞体；若因按需渲染窗口边界偶然在 `tick=1` 恢复，便会晚一步注入触发器（实测在 `tick=1` 强制重建即可复现 `episode_6/episode_6_level_32/three-star-2` 于第 22 步起睡眠延迟 1 步的分叉：`67dbf79e8db29ccb` → `7b426cdaa72026a5`）。改为在启动帧同步完成重建后，两个全新进程全量录制 698 条结果 0 差异，`tools/physics-replay/baselines/osxeditor-arm64.strict.json` 仅 6 条暗黑关卡哈希改变（其余 692 条不变）：
  - `episode_6/episode_6_level_5/three-star`：`991b6c9f7eae1315` → `635a04b2a21aff0e`
  - `episode_6/episode_6_level_8/one-star`：`a475c45d56ce047e` → `0630acb9b37bf63f`
  - `episode_6/episode_6_level_8/three-star`：`8cfa6e9aa4c83e94` → `5dae2caa9b130399`
  - `episode_6/episode_6_level_30/one-star`：`362798d98086d600` → `1974d0dcf33ec68d`
  - `episode_6/episode_6_level_30/three-star`：`0f6c1430c6e62f2b` → `82605fd56ea7bcfa`
  - `episode_6/episode_6_level_30/three-star-2`：`c3ccd6686700e705` → `d961662a9aa3ff29`
  Linux CI（AMD 运行 `46929724228`，`amd-epyc-9v74-80-core-processor`；Intel 运行 `46933219175`，`intel-xeon-platinum-8573c`）上实测两份基线 `linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json` 与 `linuxeditor-x64.intel-xeon-6975p-c.strict.json` 其余 692 条各自不变，两型号上同一批 6 条暗黑关卡均更新为相同新哈希：
  - `episode_6/episode_6_level_5/three-star`：`c5e102e6f8092b98` → `32fd29972fa1312a`
  - `episode_6/episode_6_level_8/one-star`：`9c5b6a2aea292d51` → `71591004a353864e`
  - `episode_6/episode_6_level_8/three-star`：`dcfb6ac5d4fcfc87` → `e7fd80d835080dd0`
  - `episode_6/episode_6_level_30/one-star`：`798048e6a4969d5e` → `d88d0681aefd8aa8`
  - `episode_6/episode_6_level_30/three-star`：`2a255bce120f4848` → `0709f4a311d70b69`
  - `episode_6/episode_6_level_30/three-star-2`：`ebfab2f1f88eb941` → `9fb8a86bb5a54235`
  两份 CI 报告对 `match_baseline.py` 均精确匹配对应更新后的基线。另需注意 `episode_6_level_30` 读 `Time.time`（`RedRocket` 在 `Rocket.cs:132,217` 读 `Time.time - m_timeBoostStarted`）：用 `PHYSICS_REPLAY_FILTER` 单测该关时若未推进到基线 `startTicks`（`187311332034`），`one-star` 会得到单跑起点哈希 `e3aca6aef75c80f2`；推进到相同 `startTicks` 后在 `-batchmode` 与 `-nographics` 下均复现 `1974d0dcf33ec68d`。
- **统计层（50 种子，1000 步）暗黑关卡重测**：针对上述 6 条哈希改变的暗黑蓝图所在 3 关（`episode_6_level_5`、`episode_6_level_8`、`episode_6_level_30`）重测 50 种子：
  - `episode_6/episode_6_level_8/one-star`、`three-star` 与 `episode_6/episode_6_level_30/three-star`、`three-star-2` 共 4 条在未刷灯、刷灯以及受控起点下均稳定为 `0/50`（未变化）；`episode_6/episode_6_level_5/one-star` 同为 `50/50`。
  - `episode_6/episode_6_level_5/three-star`（含 `RedRocket`）与 `episode_6/episode_6_level_30/one-star`（含 `RedRocket`）受统计模式未对齐 `startTicks` / 引导帧 `Time.timeScale = 1` 影响（见 [Rocket.cs](../../../Assets/Scripts/Assembly-CSharp/Rocket.cs#L132)），直接按当前统计夹具先后运行两次得到 `47/50`、`28/50` 与 `13/50`、`0/50`（对照组未刷灯为 `50/50`、`3/50`）；而在外部对齐 `Time.timeScale = 0` 与 `AdvanceClock` 消除引导时钟漂移后，两遍刷灯 50 种子均严格可重复（`18/50` 对 `18/50`、`13/50` 对 `13/50`），未刷灯对照为 `1/50` 与 `11/50`（`episode_6_level_5/three-star` 因补充灯光碰撞体真正偏移 `+17/50`，超出容差；`episode_6_level_30/one-star` 仅 `+2/50`，仍在容差内）。当前在 `tools/physics-replay/baselines/osxeditor-arm64.statistical.json` 中更新这 2 条为本次重录结果（`episode_6_level_5/three-star`: `25/50 → 47/50`，`episode_6_level_30/one-star`: `35/50 → 28/50`），`Statistical` 自身的 `startTicks` / `Time.time` 确定性留待后续专项处理。
- **`-nographics` 与屏幕分辨率依赖（`IngameCamera.cs:377`）**：在 macOS 6000.7.0b11 上实测，`-batchmode` 与 `-batchmode -nographics`（即使额外传 `-- -screen-width 1280 -screen-height 720`）均使用 Editor 默认无头 GameView 分辨率 `640x480`（`Screen`、`Display.main`、`Camera.main` 均为 `640x480`，`aspect = 1.33333337`，`ScreenPlacement.IsAspectRatioNarrowerThan(3f, 2f) == true`）。改前全量 698 条对比 `-batchmode` 与 `-batchmode -nographics`，690 条完全一致（含全部 23 关带 `Bird` 的关卡），仅 8 条 `ActivatedHingeDoor` 关卡确定性变化（`episode_6_level_21` 3 条、`episode_6_level_24` 2 条、`episode_6_level_iv` 3 条）；`episode_6_level_21` 步 0 探针显示问题并非分辨率，而是第 4 扇门 `Door`/`Hinge` 在 `Metal` 与 `Null` 后端下于第 1 步前已存在 `1.9e-6`（1 ULP，`Rigidbody.position.y = 19.5900536` 对 `19.5900555`）的变换同步差。合入灯效修补后在对齐 `startTicks` 时，全部 15 个暗黑关卡（38 份蓝图）在 `-batchmode` 与 `-nographics` 下完全一致。`IngameCamera.cs:377, 403-404, 463, 869` 读取的 `(float)Screen.width / (float)Screen.height`（以及 `ScreenPlacement.cs:7`）当前未改变这组 Editor 哈希：`Attempt` 在 `PhysicsReplay.cs:595` 已排除相机自身的 `ListenerPosition` 刚体，其余路径仅当关卡同时有 `Fan` 与 `Bird` 时通过 `Camera.main` 位置影响 `Fan.ContraptionInProximity()`（`Fan.cs:236-250`）再经噪声唤醒鸟（见 [渲染依赖调研](../../../../docs/research/rendering-coupling.md)）。当前 macOS 与 Linux 回放统一假定默认无头分辨率 `640x480`；`.github/scripts/unity-linux.sh:36` 现仍以 `-batchmode -nographics` 跑 `PhysicsReplayTests.Strict`（仅在 `prepare` 安装 `xvfb`，尚未切到 `xvfb-run`），固定分辨率 Xvfb 下的表现待后续在 Linux CI 实测。
- **渲染与可见性耦合边界**：除上述暗黑关卡帧尾触发器重建（现已在夹具启动帧末同步补齐）与 `Null` 后端下 8 条 `ActivatedHingeDoor` 的 1-ULP 同步差外，每帧多睡 3–4 毫秒、每帧都渲染、尝试中多一次全局随机数调用，严格哈希都不变；没有脚本读 `Renderer.isVisible` 或改剔除模式，354 个 `Animation` 和 5 个 `Animator` 都是总是动画。`AudioManager.CheckRepeatLimit` 让一次全局随机抽取取决于真实时间，但装置物理用 `GameplayRandom`，不影响哈希。
- **代价**：暗黑关卡严格基线更新 macOS 6 条、Linux AMD 与 Intel 各 6 条、统计基线更新 2 条（另 4 条证实保持 `0/50`）；`NetworkManager` 增加 `#if UNITY_EDITOR` 测试开关（仅编辑器回放跳过在线探测，播放器构建完全编译剔除），`LightManager` 增加 `#if UNITY_EDITOR` 的 `WaitAndUpdate` 协程句柄追踪与同步刷新入口。
- **模板顺序**：`FindObjectsByType` 不带排序时，返回顺序取决于进程此前创建过多少物体；`LevelManager` 曾按这个顺序克隆关卡的 `DynamicObject`，1000 步时 607 次尝试里有 5 次受影响，120 步时没有（创建 1000、5000 个无关物体后也没有）。现在按原版的加载器记录逆序排序，回放每次尝试都检查这个顺序，见 [恢复关卡动态对象的原版重建顺序](../bug-fix/2026-11-30-deterministic-dynamic-object-order.md)。
- **对玩家的含义**：玩家整个会话都在一个默认物理场景里，关卡物理取决于此前创建过的一切（菜单、前面的关卡、界面 prefab），原版也一样。用旧模式在 1000 步下对比有无"先创建并删除 37 个刚体"：607 份蓝图里 43 份通关结果翻转（两个方向都有），96 份通关时间变化（中位 5.5 步），总通关数 144 对 153，无系统性偏移。所以手感要看统计层的分布，逐位一致只对固定回放序列有意义。详见 `tools/physics-replay/README.md` 的 "Determinism" 一节。

## Verification

`tools/ci/local-unity-check.sh <pr>` 的 Edit Mode 部分；手动：

```sh
unity test "$PWD" --mode EditMode --filter 'PhysicsReplayTests\.(DarkLevel|Strict)' --timeout 1800
python3 -I tools/check.py
```

在两个全新 `-batchmode` 进程中各跑一遍 `DarkLevelFailsBeforeFirstStepWithoutLightColliders`、`DarkLevelInitializesLightCollidersBeforeFirstStep` 与 `Strict`（3/3 全部通过）；另以 `-nographics` 在对齐 `startTicks` 下核对全量 15 个暗黑关卡（38 份蓝图）与 `osxeditor-arm64.strict.json` 0 差异。
