# Agent Note: 删掉只为一次迁移写的 Unity 测试，其余逐个说明为什么留

Status: implemented

## Problem

本机合并队列太慢。一次完整的本机 Unity 检查里，测试本身约 410 秒：快的 Edit Mode 测试（`Uncategorized`）约 127 秒，`PhysicsReplay` 约 110 秒，Play Mode 约 180 秒（其中 `PlayModeSmokeTests` 程序集 178 秒），另外还有全量重烘和 parity（不在本篇范围）。很多测试是为某次迁移、切换或排查写的：迁移做完、被比较的旧路径删掉以后，它们每次检查照跑，却不再守住任何东西。不清点，检查只会越来越慢；清点得太狠，又会丢掉守行为、守"名字是数据"、守存档和物理的测试。

## Decision

逐个清点 `Assets/Tests/**` 的每个测试类（Edit Mode、Play Mode，含 `[Explicit]`），时长取集成 worktree 最近一次检查（12-10 10:28，批 #486 #456）的 `Logs/local-unity-check/editor.json`、`playmode.json`，和 `~/rs-logs/local-check-batch-*.log` 的 `Timing:` 行；用途来自测试注释、`git log --follow` 和 `.agents/notes`。分三类：

- **删（DELETE）**：被测对象已经没了、被比较的旧路径已经删了、与另一项检查完全重复，或是一次性排查。
- **缩（SHRINK）**：守的东西不变，工作量可以更少。这次只列出，不改（都要改测试支撑或别人正在改的文件）。
- **留（KEEP）**：仍然守着东西。拿不准就留，并写明为什么。

### 本次删除

| 删除 | 时长 | 理由 |
|---|---:|---|
| `AnimationPlaybackConverterParityTests`（5 个） | 14.31 s | 主要测 `AnimationPlaybackConverter` 这个一次性迁移工具。A2 已经把所有 owner 转完：`tools/namecheck/known-legacy-animation-code.txt` 和 `known-legacy-animation-assets.txt` 都是空的；namecheck 拒绝 `Assets/Scripts` 下游戏代码里新的 `UnityEngine.Animation` 用法，并扫描 `Assets/` 下全部 prefab 和场景，拒绝 `--- !u!111` 组件（实测 0 个），没有东西可转。其中一处测的是运行时行为：`AnimationPlayback.Sample()` 按 `m_PlaybackCurves` 里的自身 `m_Enabled` 曲线开关自己，权重为 0 的状态不生效（`InGameLevelCompleteMenu.prefab` 的 `EpisodeThreeStarStamp` 在用）。这三条断言搬进 `AnimationPlaybackParityFixTests.SelfEnabledCurveFollowsOnlyAWeightedState`，直接在组件上写曲线，不经过转换器 |
| `Assets/Editor/AnimationPlaybackConverter.cs`（1941 行，非测试） | — | 上面那个工具本身。除这几处测试外没有调用方；不删就是一份没有测试、会慢慢烂掉的死代码。连同它的 style-debt 基线删除；只为转换器测试存在的 `TestSupport/LegacyAnimationReferenceProbe.cs` 也一起删除 |
| `AuthoredAnimationAssetTests.ConverterDoesNotExposeABatchSingleAssetEntry` | <0.01 s | 测转换器的公开 API；同时删掉 `tools/format/RenameMembers/reflection-sites.txt` 里它那一行 |
| `LegacyBatch2CutoverTests.StandaloneConversionStaysInsideTheClipFolder` | <0.01 s | 测转换器的 `ConvertStandaloneClips` |
| `ClipLessAnimationCleanupTests`（3 个） | 0.02 s | 前两个断言 7 个 amazon 奖励 prefab 和 `MainMenu.unity` 里没有 `Animation` 组件，与 namecheck 对 prefab 和场景里 class ID 111 的扫描完全重复；第三个断言已删的 `VideoAdButtonShow.anim` 还是删的，是一次性清理的验收。它顺带证明了这 7 个 prefab 存在，而游戏按路径加载它们（`Reward.cs`、`RewardDialog.cs` 的 `Resources.Load("UI/Amazon/...")`）；这一点改由新的 `NameGuards/AmazonRewardResourceTests` 守住：按代码里的路径加载，并确认根上有代码要取的 `Reward`/`RewardIcon` |

每次本机检查的 `Uncategorized` 请求少约 14.3 秒（约 11%）；`Assembly-CSharp-Editor` 少编译 1941 行。转换器测试会建、存、删临时 `.anim`、`.prefab` 和场景，带来的导入开销不在 NUnit 时长里，没有单独测，所以实际省下的不少于 14.3 秒。

### 列为 SHRINK，本次不改

| 测试 | 时长 | 怎么缩 | 为什么这次不做 |
|---|---:|---|---|
| `Batch1CrateTests.PopupCrateClosesWithItsButton` / `PopupCrateClosesWithEscape` | 17.7 + 16.7 s | 两次运行都从开屏启动、开同一种金箱、等同样的跳起和拆解，只有关闭那一步不同。一次启动里开两个箱子，先用按钮关、再用 Esc 关，断言不变，估计省 12 秒左右 | 要改 `TestSupport/Batch1CrateTestSupport.cs` 的流程，不是删测试 |
| `PhysicsReplayTests.SimHostInvariance` | 90 s | `selftest --pause 2` 共 20 次 2 秒暂停，约 40 秒在等真实时间。暂停只要长过 `GameTime.RealTimeDelta` 的每帧 1 秒上限，就还能证明真实时钟漏不进轨迹；改成略大于 1 秒约省 16 秒 | 文件正被 #499/#500 修改；2 秒是否另有原因需要回放工具的维护者确认 |
| 两个空清单断言：`LevelCompleteCutoverTests.ExactlyTheExpectedOwnersRemainLegacy`、`PartTutorialCutoverTests.ExactlyTheExpectedB10AndLevelCompleteOwnersRemainLegacy` | <0.01 s | 期望清单已是 `Array.Empty`，与 namecheck 的零清单重复，可以删 | 不省时间，改动要碰辅助方法，留到下次改这两个文件时顺手删 |

### 全部测试类的清点

时长是该类全部测试的 NUnit 时长之和（秒），`[Explicit]` 和被 parity 覆盖而跳过的回放不计。

**Edit Mode**

| 程序集 | 类 | 个数 | 时长 | 结论 | 守什么 |
|---|---|---:|---:|---|---|
| AnimationEditorTests | AnimationPlaybackConverterParityTests | 5 | 14.31 | 删（运行时断言搬走） | 见上 |
| AnimationEditorTests | AuthoredAnimationAssetTests | 3 | 0.13 | 留 2，删 1 | `CrossPromotionOverlay.DismissDialog`、`StarLevelTransition.LoadLevel` 两个动画事件接收者（名字是数据第 7 条） |
| AnimationEditorTests | ButtonPulseCutoverTests | 4 | 0.17 | 留 | 转换后的状态名 `ButtonPulse`、`PlayerProgressBar` 字段、代码不再缓存 `Animation` |
| AnimationEditorTests | ButtonShakeCutoverTests | 5 | 0.08 | 留 | 空名 `OnEnable` 的默认状态、排行榜路径、剪辑合并、消费者没有 `Animation` 字段 |
| AnimationEditorTests | ClipLessAnimationCleanupTests | 3 | 0.02 | 删 | 见上 |
| AnimationEditorTests | GoalAreaCutoverTests | 3 | 0.00 | 留 | 终点旗的材质曲线、剪辑非 legacy |
| AnimationEditorTests | LegacyBatch1CutoverTests | 3 | 0.00 | 留 | 播放组件有剪辑、无隔离副本、沙盒开关一个组件两个剪辑 |
| AnimationEditorTests | LegacyBatch2CutoverTests | 5 | 0.07 | 留 4，删 1 | `AddClip` 拒绝 legacy 剪辑且不改它、运行时 `AddClip` 的来源非 legacy |
| AnimationEditorTests | LegacyBatch3CutoverTests | 2 | 0.00 | 留 | 鸟和 pigduo 有播放组件、剪辑非 legacy（"无旧组件"一半与 namecheck 重复，另一半不重复） |
| AnimationEditorTests | LegacyBatch4CutoverTests | 1 | 0.02 | 留 | KingPig、第 5 章过场的场景接线、`PingPong` 循环模式 |
| AnimationEditorTests | LevelCompleteCutoverTests | 7 | 0.00 | 留（1 个列为可删） | 结算界面每个 owner 的剪辑和状态名、锁的解锁姿势、三星印章的 `m_Enabled` 曲线 |
| AnimationEditorTests | LoadingIndicatorCutoverTests | 3 | 0.00 | 留 | 加载转圈指回原剪辑、副本已合并 |
| AnimationEditorTests | MainMenuAnimationCutoverTests | 4 | 0.01 | 留 | 主菜单齿轮字段不为空、消费者字段已重绑 |
| AnimationEditorTests | NeatLayoutEditModeTests | 1 | 0.00 | 留 | `NeatLayout` 不在编辑模式里移动主菜单（防止场景被悄悄改写） |
| AnimationEditorTests | OceanAnimationCutoverTests | 2 | 0.00 | 留 | 海浪剪辑的曲线 |
| AnimationEditorTests | PartTutorialCutoverTests | 6 | 0.05 | 留（1 个列为可删） | 教程书 `PageTurnLeft` 的旧循环模式、零件与教程脚本没有 `Animation` 字段 |
| AnimationEditorTests | VisualLoopCutoverTests | 4 | 0.01 | 留 | Toons 的渲染器曲线、禁用的按钮保持禁用 |
| AppConfigTests | AppConfigTests | 7 | 0.03 | 留 | 配置读出的值、随机奖励序列、废料的单精度舍入（黄金样本，旧 MiniJSON 已删但样本仍是行为基线） |
| AppConfigTests | MonoOrderedTableTests | 1 | 0.03 | 留 | Mono `Hashtable` 的遍历顺序 |
| AudioTests | AudioOutputTests | 19 | 0.01 | 留 | 静音模式不改播放状态 |
| BuildConfigurationTests | BuildConfigurationTests | 4 | 0.00 | 留 | 构建配置读出的值（黄金样本） |
| CakeRaceReplayTests | CakeRaceReplayTests | 6 | 0.17 | 留 | 蛋糕赛回放和个人最好成绩的读写（存档兼容） |
| LevelBakeTests | LevelBakeTests | 5 | 9.51 | 留 | 重烘试点关卡逐字节不变（全量重烘是 `[Explicit]`，单独一步） |
| LevelDataTests | LevelDataNameTests | 4 | 0.21 | 留 | `[LevelDataName]` 别名（名字是数据第 1 条） |
| LevelDataTests | TerrainColliderCookingTests | 2 | 0.00 | 留 | 运行时加的地形碰撞体去掉 `UseFastMidphase`（物理） |
| ModLoader.EditorTests | ModLoaderSessionPlayTests | 7 | 20.21 | 留 | 模组会话、档案、崩溃标记，原版存档字节不变 |
| ModLoader.EditorTests | ModLocalizationPlayTests | 2 | 6.61 | 留 | 数据模组的本地化表 |
| ModLoader.EditorTests | ModWorkspaceTests | 4 | 0.27 | 留 | 模组工作区 |
| ModLoaderTests | ModDiscoveryAndResolutionTests 等 7 类 | 154 | 0.51 | 留 | 模组加载器的解析、依赖、档案、Mods 页 |
| ModdingTests | RegistryTests、ResourceIdTests、ResourceIdSerializationTests | 43 | 0.01 | 留 | 公开 API 的资源 ID 和注册表 |
| PartTests | PartEventTests、PartRegistryTests | 9 | 0.26 | 留 | 零件事件和注册表（I2） |
| PhysicsReplayTests | LightPoolOrderTests | 3 | 0.01 | 留 | 暗关灯池的原版顺序（物理） |
| PhysicsReplayTests | PhysicsReplayTests | 17（5 个 `[Explicit]`） | 109.74 | 留（`SimHostInvariance` 列为可缩） | 严格回放、SimHost 不变量、暗关灯碰撞体；本篇不改此文件 |
| PlayModeSmoke.EditorTests | PlayModeObjectLeakTests | 1 | 4.49 | 留 | Play 模式结束后运行时对象能卸载 |
| PlayModeSmoke.EditorTests | StaticStateResetTests | 1 | 2.33 | 留 | 不重载脚本域的第二次 Play 会话从头开始（[静态状态](../architecture/2026-12-07-static-state-without-domain-reload.md)） |
| PlayModeSmoke.EditorTests | WheelTeardownTests | 1 | 7.22 | 留 | [转盘关闭时不复活已销毁的服务](../bug-fix/2026-12-04-loot-wheel-shutdown.md)的回归 |
| SampleTests | PartSampleTests | 6 | 0.64 | 留 | I2 的逐值对照、抽奖、蓝图、宝箱槽位样本（[资源 ID](../../proposed/architecture/2026-12-05-resource-ids.md)要求到 I2-6 都不变） |
| SaveCompatTests | 5 类 | 40 | 0.29 | 留 | 存档兼容（名字是数据第 5 条） |
| Tests.NameGuards | AmazonRewardResourceTests（本次新增） | 1 | — | 新增 | 每日奖励的 7 个 prefab 能按代码里的 `Resources.Load` 路径加载，根上有 `Reward`/`RewardIcon`（接替被删的清理测试顺带守的部分） |
| Tests.NameGuards | AnimationBindingConsistencyTests | 1 | 7.00 | 留 | 播放组件的默认剪辑在 `m_Clips` 里、状态名不变（legacy 一半已无对象，但扫的是同一遍 YAML，不省时间） |
| Tests.NameGuards | AnimationNameTests | 8 | 5.25 | 留 | 动画事件接收者、曲线绑定 |
| Tests.NameGuards | AnimationReferenceNullGuardTests | 1 | 2.40 | 留 | 序列化的动画字段不为空 |
| Tests.NameGuards | BakedLevelReferenceTests | 4 | 9.40 | 留 | 烘焙关卡只引用 loader 留下的东西 |
| Tests.NameGuards | ComponentLookupTests | 2 | 0.33 | 留 | 关卡数据按短类名找组件（`ObjectDeserializer` 的 `GetComponent(string)` 和 `ComponentHelper`），带命名空间的类型仍找得到（名字是数据第 1 条） |
| Tests.NameGuards | GameDataPartsTests、LegacyPartIdsTests | 8 | 0.14 | 留 | 零件身份和冻结的整数表（I2 进行中） |
| Tests.NameGuards | MeshColliderCookingOptionsTests | 2 | 0.11 | 留 | prefab 的 `MeshCollider` 是 BVH33 选项（物理，改了会动 239 个严格回放哈希） |
| Tests.NameGuards | PressActionTests | 10 | 1.35 | 留 | 按钮的 `PressAction` 绑定、迁移工具对已迁批次仍可重跑；MethodCaller 迁移还在进行（`known-methodcallers.txt` 还剩 10 条），迁移收尾时再看 |
| Tests.NameGuards | ScriptBindingTests | 3 | 0.56 | 留 | 脚本 GUID 绑定（名字是数据第 7 条） |
| Tests.NameGuards | SpineCompactReferencesTests | 1 | 1.05 | 留 | 烘焙 Spine 的引用接线 |
| Tests.Rendering | ShaderPipelineTests | 4 | 0.01 | 留 | 不引入 Built-in 管线的着色器 |
| Tests.WorldText | WorldTextLayoutTests | 19 | 19.13 | 留 | 转成 TextMeshPro 的世界文字不移位、不变色（`TextMeshMatchesTheLayoutModel` 14 秒，是布局模型和原版 `TextMesh` 之间唯一的连接；[资产扫描提速](2026-12-09-faster-asset-scan-tests.md)已否决减少用例）。其中三个转换器测试（`ConverterLeavesTheEditedSceneClean`、`ConverterKeepsPrefabInstanceReferences`、`IconTagsConvertOnce`）不到 1 秒，`WorldTextConverter` 还在，留到决定删转换器时一起删 |

**Play Mode**

| 程序集 | 类 | 个数 | 时长 | 结论 | 守什么 |
|---|---|---:|---:|---|---|
| AnimationTests | AnimationPlaybackApiSemanticsTests、AnimationPlaybackParityTests、AnimationPlaybackParityFixTests、LegacyAnimationPlaybackParityTests、AnimationPlaybackLazyInitializationTests、PlaybackEnableOrderTests | 34 | 0.65 | 留（`AnimationPlaybackParityFixTests` 新增 1 个，见上） | `AnimationPlayback` 与 Unity 自带的 legacy `Animation` 逐项对照（状态、事件、淡入淡出、时钟）。legacy `Animation` 仍在引擎里，`AnimationPlayback` 仍是活代码，这是"手感不变"的守护 |
| AnimationTests | LegacyBatch2/3/4SamplingTests、SandboxToggleParityTests、BirdSampleTests、MaskSampleTests | 13 | 1.05 | 留 | 转换后的剪辑用 `AnimationPlayback` 采样与原剪辑（`LegacyBatch*Originals`、`BirdSampleBaseline`）用 legacy `Animation` 采样逐位一致；原剪辑副本在仓库里，对照仍然成立 |
| AnimationTests | GoalAreaPlaybackTests | 1 | 7.30 | 留 | 终点触发后过关并播放两个剪辑（游戏流程） |
| AnimationTests | DisableAfterAnimationTests、AuthoredEventPlaybackTests、MaskPlaybackTests、MaterialCurvePlaybackTests、PartTutorialPlaybackTests、ToonsEyesPlaybackTests | 8 | 1.11 | 留 | 已修过的回归：共享剪辑不被改写、事件接收者、材质曲线 |
| MessageTests | MessageDispatchTests | 11 | 0.02 | 留 | 接收者及其顺序与 `SendMessage` 时一样（名字是数据第 4 条） |
| PlayModeSmokeTests | Batch1CrateTests | 3 | 60.55 | 留（列为可缩） | 宝箱的真实流程：重复零件跳起后拆成废料、按钮和 Esc 关闭、关卡内停住时间开箱。Spine 运行时已删，但测的不是与 Spine 的对照，而是宝箱本身的行为；`CutoverScreenSmokeTests` 只开箱看揭示，不覆盖这些 |
| PlayModeSmokeTests | BuildUiSampleTests | 1 | 39.51 | 留 | 搭建界面与枚举旧代码录下的样本逐字相同。I2-5c 已完成，但 I2-5g、I2-6、I2-7（`GadgetButton`、`PartCounter` 的序列化字段换成 ID）还会动搭建界面，资源 ID 笔记要求样本到那时都不变；I2-7 合并后再审 |
| PlayModeSmokeTests | ContraptionSampleTests、AutoBuildSampleTests、BalloonSandbagSampleTests | 3 | 23.24 | 留 | I2 的装置、自动搭建顺序和多气球/沙袋样本；I2-5f、I2-7 还没做，`BalloonSandbag` 还是不变量 2 的长期缓解 |
| PlayModeSmokeTests | CutoverScreenSmokeTests | 1 | 31.86 | 留 | 13 个只有玩家才会打开的界面能打开、无错误日志（[笔记](2026-12-02-cutover-screen-smoke-tests.md)）；已抓到过两次真实回归 |
| PlayModeSmokeTests | PlayModeSmokeTests | 3 | 13.22 | 留 | 主菜单到 1-1 通关并存档、Workshop、选关按钮 |
| PlayModeSmokeTests | WheelTraceTests、SpineCompactPlaybackBatchTests、WorldTextLocaleTests | 7 | 1.46 | 留 | 转盘奖励的随机序列、烘焙 Spine 播放器的时钟与绘制、换语言后的世界文字 |

## Alternatives considered

- **把 Play Mode 里的 I2 样本（`BuildUiSampleTests` 等，共约 63 秒）当作"旧路径已删的切换样本"删掉** — 最强的理由：样本是旧枚举代码录的，旧代码已经不在了，而它们是 Play Mode 里最贵的一批。否掉：[资源 ID](../../proposed/architecture/2026-12-05-resource-ids.md) 的 I2-5g、I2-6、I2-7 还会改这些路径，笔记要求每一步样本都不变；样本本身是行为基线，不需要旧代码在场。I2-7 合并后再审。
- **把 `Batch1CrateTests` 当作 Spine 批次 1 的切换测试删掉** — 最强的理由：名字和来历都是 Spine 烘焙批次 1，Spine 运行时已经删了，60 秒是单个最贵的类。否掉：它断言的是宝箱自己的行为（拆解、关闭、停住时间），不和 Spine 比；没有别的测试守这些。可以缩，不能删。
- **只删测试，留下 `AnimationPlaybackConverter`** — 最强的理由：改动只碰测试，范围最小。否掉：没有东西可转（两张清单都是空的，namecheck 不许 prefab 和场景再出现旧组件，也不许游戏代码再用 `UnityEngine.Animation`），留下来就是 1941 行没有测试的死代码；要再转换可以从 git 历史取回。
- **顺手删掉各个 `*CutoverTests` 里与 namecheck 重复的"没有旧组件"断言** — 最强的理由：它们确实重复。否掉：这些断言和同一测试里不重复的断言写在一起，总共不到 0.1 秒，拆开只增加改动和评审量，不省时间；完全重复且可以整条删的两个已列为可删。

## Consequences

- **收益**：每次本机检查的快 Edit Mode 请求少约 14.3 秒；少一个只为一次迁移存在的 Editor 工具。每个留下的测试类都写了它守什么，下次清点可以从这张表开始。
- **代价与已知上限**：大头（Play Mode 的 I2 样本和宝箱、`SimHostInvariance`、世界文字的布局模型）都留着，所以这次省得不多；真正的提速在 SHRINK 两项（约 28 秒）和 I2-7 之后对样本的重审。表里的时长是一次运行的值（`InLevelCrateOpensWithTimeStopped` 在最近几次批量检查里是 22–26 秒），省下的秒数按这一次算。
- **什么时候重访**：I2-7 合并后重审 `BuildUiSampleTests`、`ContraptionSampleTests`、`AutoBuildSampleTests`、`PartSampleTests`；MethodCaller 迁移收尾时重审 `PressActionTests` 里各批的 `CanBeMigrated`；决定删 `WorldTextConverter` 时连同它的三个测试一起删。

## Verification

- `rg -c -e '--- !u!111 ' -g '*.prefab' -g '*.unity' Assets` 没有输出；`tools/namecheck/known-legacy-animation-*.txt` 除注释外为空。
- `python3 -I tools/check.py` 输出 `All checks passed.`；`python3 -I tools/ci/compile-check.py` 输出 `no errors`。
- 删掉的测试以后不再出现在 `Logs/local-unity-check/editor-list.json`，`Uncategorized` 请求的 `Timing:` 行相应变短。
