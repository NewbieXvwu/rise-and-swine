# Agent Note: 回放夹具的覆盖缺口修复

Status: implemented

## Problem

GPT 的确定性审计（`replay-determinism-audit.md`）发现现有严格/统计回放夹具与真实游玩有几处不同：夹具直接设置 `Running`，跳过了 `UIEvent.Play`，于是场景风扇、动态星星/零件箱和 `RigidbodyFreezer` 不按真实路径启动；声音重复限制读真实时钟，鸟的噪声受帧耗时影响；声音列表和重复时间表在两次尝试之间不清空；整个运行共用一个临时存档，关内收集写入会带到下一次尝试。这些差异让回放覆盖不到真实路径，也让 `episode_4/scenario_56/one-star` 出现两个哈希。

## Decision

- 夹具在搭好装置后发送 `UIEvent.Play`，与玩家按 Play 按钮相同；仍保留第 1 tick 的 ActivateEngines / ActivateRockets / 拳套输入。
- 每次尝试把 `ReplayFixture.RealTime` 重置为 1000，并按固定步长每帧递增；`AudioManager.CheckRepeatLimit`、`GameTime` 的真实增量和静音音频时钟都读它。
- 每次尝试前调用 `AudioManager.ResetForAttempt`：停掉并销毁遗留的 2D/3D/循环音源，清空重复时间表、组合循环缓存和清理计数器。
- 每次尝试使用 `<fixture>/attempt` 存档目录：删除、重建，并调用 `GameProgress.ReloadForReplay` 重新加载内存进度，使关内收集和雕像写入不跨尝试。该重载不发送 `PlayerChangedEvent`：几万次尝试会把订阅者累积起来并重复进入只该在换玩家时运行的代码。常驻的 `PlayerProgress` 通过 `ReloadForReplay` 重读等级、经验和待结算经验；另外检查了 `GameProgress`、`AudioManager`、已禁用的 `HatchManager`、每日挑战和成就数据，只有 `PlayerProgress` 缓存这些进度值。
- 审计第 2 项（帧尾重建光照）不替代：`LightManager.UpdateLights(true)` 在 `WaitForEndOfFrame` 后重建网格并创建球形触发器/运动学刚体；批处理 Editor 不运行该阶段，提前调用会改变下一物理步。缺口保留在 `tools/physics-replay/README.md`。
- 这些是有意的行为变化，严格哈希与统计通过率都会变；macOS 严格基线已重录，统计基线和 Linux 各 CPU 基线必须重录。

## Alternatives considered

- **只改 SimHost、不改夹具** — 主机路径会覆盖真实启动，但严格/统计层仍测不到风扇、动态箱子和 `RigidbodyFreezer`；审计指出的覆盖缺口仍在。
- **在夹具里手动逐个触发 Fan / OneTimeCollectable / RigidbodyFreezer** — 能覆盖这些类，但会复制真实 Play 事件的分发顺序，漏掉未来新订阅者；发送真实 `UIEvent.Play` 更接近玩家。
- **继续用真实时钟** — 声音重复限制和鸟噪声会受墙钟影响，回放不可重复。
- **每次尝试保留声音列表，只在卸载场景时清理** — 音源挂在持久 `AudioManager` 下，会活过场景卸载；必须在尝试边界显式清理。
- **每次尝试复用同一个存档目录但覆盖文件** — 内存里的 `GameProgress` 仍是旧数据；必须重新加载。
- **批处理里直接调用 `UpdateLights(false)` 代替 `WaitForEndOfFrame`** — 会提前创建触发器，改变下一物理步；审计允许只记录缺口。

## Consequences

- 严格基线：最初的实现只有 4 行变化（`episode_6_level_24` 一星/三星、`episode_6_level_ix` 一星/三星）；改成在输入阶段（`GuiManager.Update`）发 Play 之后重录，698 行里有 128 行变化，通关数仍为 2。
- 统计基线重录：30,350 次尝试，38 份蓝图的通关率变化；总通关数 7,773 → 7,814。最大变化是 `episode_2/course_04/one-star` 9/50 → 48/50、`episode_6/episode_6_level_30/one-star` 45/50 → 6/50。
- Linux 按 CPU 的严格基线由 CI 重录；旧报告对新夹具无效。
- 每次尝试多了存档目录重建、`GameProgress` 重载和音频清理，统计全量会更慢，但换来可重复的声音和存档状态。
- 帧尾光照重建仍是已知缺口；涉及光照触发、雕像或夜间视力的关卡在批处理回放中覆盖不足。

## Verification

`PhysicsReplayTests.Strict` 用新基线通过；`PhysicsReplayTests.Statistical` 以 50 种子重录并通过（4 小时 39 分）；全量 EditMode/PlayMode 套件；`python3 -I tools/check.py`。

## 补回批量夹具（2026-12-09）

上面的决定是在 #177 自己的（批处理之前的）夹具上落地的。#179 的批量夹具（`PhysicsReplay` 的 `PrepareSession`、`BeginBatch`、`CompleteSession`）合并时丢了其中两项：Editor 和回放播放器里的严格层、统计层直接设 `Running`，不发 `UIEvent.Play`；同一批的尝试共用一个存档目录。计时和音频两项还在，换成了批量夹具自己的做法（`AudioManager.ReplayDeterministicAudioClock`、`ResetForReplay`）。SimHost（`SimAttempt`）四项都有。

#266 的 `a57e12a63` 补回这两项，原计划等 Unity 7.0 主线决定时一起重录，那个决定是暂不迁移，所以当时没有落地。现在移植到当前的 `PhysicsReplay.cs`：

- 搭好装置后，由 `ReplayFixture.HudInput` 在 `GuiManager.Update`（玩家按 Play 到达游戏的输入阶段）发 `UIEvent.Play`。钩子在同一帧只执行一次，并且要求它确实执行过；Play 没有启动装置就判这次尝试失败，不再像 `SimAttempt` 那样补设 `Running`（GPT 评审：游戏在 `ConstructionUI` 报告拖动时会拒绝 Play，补设会把这种回归藏起来，有 `RigidbodyFreezer` 的关卡还会在补设之前就读到空的装置）。严格层全量没有一行因此失败，说明录基线时这条补设从未执行；拖动状态与种子无关，统计层用的是同一批蓝图。
- 每次尝试前删掉并重建 `<fixture>/attempt`，`PhysicsReplay.ProfilePath` 和 `ReplayFixture.ProfilePath` 都指向它，重载 `GameProgress` 和 `PlayerProgress`；尝试的场景卸载后换回这一批的目录。`CleanupSession` 也清 `PhysicsReplay.ProfilePath`，原来它会活过会话，指向已删除的目录。
- 只改测试夹具，不改游戏代码；`UnityEngine.Random` 的调用顺序和次数不变（`PrepareAttempt` 在 `Random.InitState` 之前）。

**哈希为什么变，以及变化全部来自夹具。** 发 `UIEvent.Play` 让场景里的风扇、动态收集箱、`RigidbodyFreezer` 和摄像机按真实路径在启动那一帧收到事件，这些对象的状态进入每步的刚体哈希，所以严格哈希会变。每次尝试换新存档的影响不止关内收集和雕像写入：旧夹具同一批共用一个存档，上一次尝试保存了装置，下一次加载同一关时 `BaseGameMode`（`BaseGameMode.cs:71` 附近）先按存档重建这个装置，重建出的猪在 `Pig.Awake`（`Pig.cs:79-80`）里抽两次 `UnityEngine.Random`，而这发生在夹具播种之后，后面整次尝试用的随机序列因此偏移。新存档里没有上次的装置，这次重建和这两次抽取都没有了。发行代码没有改动，变的只是回放里的随机序列。证明都在同一个 main 提交 `8588b540c` 上做，新旧两侧只差夹具这一处改动：

| 对照 | 结果 |
| --- | --- |
| 旧夹具，本机集成 Editor，严格层全量 | 与仓库里的 `osxeditor-arm64` 严格基线 698 行逐位相同 |
| 旧夹具，macOS CI 的 Editor，严格层全量（run 48146863949） | 与本机旧夹具 698 行逐位相同，所以 CI 与本机 Editor 一致 |
| 新夹具，本机 Editor，严格层全量 | 142 / 698 行哈希改变，步数和通关结果 0 行改变，通关数仍为 2 |
| 新夹具，Linux CI，Intel Xeon 6975P-C（runs 48149646603、48149679809，两次相同）、6973P（48129584206）、AMD EPYC 7763（48149662848） | 每个 CPU 都与各自的旧基线恰好在同样的 142 行不同，步数和结果不变 |
| 统计层，IL2CPP 回放播放器全量（旧夹具 run 48219136331，新夹具 run 48219141986，50 种子、30,350 次尝试） | 607 个蓝图全部在容差内；通关 7,810 → 7,820；13 个蓝图的通过数有变化，最大的是 `episode_6/episode_6_level_36/three-star` 31 → 36、`episode_4/level_54/one-star` 32 → 36；完成时间中位变化 0 步 |

统计层按播放器对播放器判断，这是[无头播放器回放](../../proposed/testing/2026-11-30-headless-player-replay.md)定下的手感门槛：玩家拿到的是 IL2CPP，Editor 的 Mono 运行时没有发行版在用。严格基线（`osxeditor-arm64`、`linuxeditor-x64.intel-xeon-6975p-c`、AMD）由各平台的工具记录后原样提交；AMD 基线保留原来的文件名 `amd-epyc-9v74-80-core-processor`，内容是 EPYC 7763 的报告（AMD 各型号此前逐行一致）。文件名不能改：`TryPrepareFilteredStrictCheck` 按本机 CPU 找基线，改名后 9V74 runner 上的过滤严格检查会找不到它而跳过比较（GPT 评审）。

**Editor 统计基线。** 仓库里的 `osxeditor-arm64.statistical.json` 698 行里有 581 行还是批处理之前的时钟（`staleClock`），对比工具拒绝比较这些行，所以它早已不是可用的门槛。本次在本机集成 Editor 上分 47 段（每段 6 关，每段持锁 4 到 12 分钟）用新夹具重录，再用 `compare_statistical.py --merged` 合并成全量报告（698 行，按规范顺序，没有过期时钟的行；合并后 `selection` 记为 `.*`，这是唯一的手工改动）。新报告和旧基线比，有 27 个蓝图超出容差，但旧基线的这些行是旧时钟录的：在同一个 main 提交上用旧夹具重放这 23 关，和旧基线比有 26 个蓝图超差，和新夹具比 0 个超差、73 行里 70 行通过数完全相同（差别最大的 `episode_4/level_54/one-star` 26 → 31，在容差内）。所以这些变化来自时钟，不是夹具。较早在旧 main 提交上录的前 31 关（81 行）与新报告逐行相同。没有放到 CI：macOS runner 的 Editor 带图形时比本机慢约 6 倍（run 48146863949 的 97 关在 220 分钟内没跑完）；`-nographics` 速度与本机相当，统计行也一致，但第 6 章的 10 行暗关严格哈希与本机不同（run 48219131073），所以不能用来记录基线。

重新做时的顺序：先在同一个 main 提交上用旧夹具重放严格层，确认与仓库基线逐位相同；再用新夹具记录。
