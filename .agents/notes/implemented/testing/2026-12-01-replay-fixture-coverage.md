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

## 现状（2026-12-09）

上面的决定是在 #177 自己的（批处理之前的）夹具上落地的。#179 的批量夹具（`PhysicsReplay` 的 `PrepareSession`、`BeginBatch`、`CompleteSession`）合并时丢了其中两项：Editor 的严格层和统计层现在仍直接设 `Running`，不发 `UIEvent.Play`；同一批的尝试共用一个存档目录，不在每次尝试前重载 `GameProgress`。计时和音频两项还在，只是换成批量夹具自己的做法：`AudioManager.ReplayDeterministicAudioClock` 读捕获的 `Time.time`，`ResetForReplay` 清音频。SimHost 和回放播放器（`SimAttempt`）四项都有。

补回这两项的提交是已关闭的 #266 的 `a57e12a63`。它有意改变全部严格哈希和统计通过率，所以必须和 Editor 严格、统计基线的全量重录一起合并；#266 原计划等 Unity 7.0 主线决定时一起重录，而那个决定是暂不迁移（[Unity 7.0 主线](../../proposed/architecture/2026-12-05-unity7-mainline.md)），所以它没有落地。重新做时从那个提交移植到当前的 `PhysicsReplay.cs`（文件已从 `Assembly-CSharp/` 移到 `Game/Core/`），再按 `tools/physics-replay/README.md` 重录基线。上面"Consequences"里的数字属于 #177 的树，不是现在的基线。
