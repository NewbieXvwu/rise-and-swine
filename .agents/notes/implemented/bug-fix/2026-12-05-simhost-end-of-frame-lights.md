# Agent Note: SimHost 在每帧末尾运行暗关的灯光更新

Status: implemented

## Problem

沙箱吞吐的 bench（运行 47466962032，主线 47450843176 的播放器）同时跑两个配置完全相同的 `full` 播放器，连续加载全部 607 个蓝图，有 7 个哈希不同：`episode_6_level_20/one-star`、`level_30/one-star`、`level_30/three-star`、`level_31/three-star`、`level_31/three-star-2`、`level_32/three-star-2`、`level_32/three-star-3`，全是第 6 章的暗关，发射时刻（`launchTicks`）、按下的按钮都相同。同一构建、同一机器上的结果不可重复，意味着沙箱里的并行作业和 CI 验收在暗关上会因 CPU 负载不同而得出不同结论。

原因：`LightManager` 在进入 Running（以及回到 Building、TNT/火箭等加灯）时调用 `UpdateLights(true)`，它用 `WaitForEndOfFrame` 协程等到帧末再 `UpdateMeshes()`，建出灯光的球形触发器，有时还有运动学刚体，都进入本局的 PhysX 场景。逐帧绘制的玩家在发起请求的那一帧末尾就建好，下一次物理步之前。SimHost 为了速度只在千帧里画一帧（`OnDemandRendering.renderFrameInterval = 1000`），而 Unity 只在画出的帧上运行帧末阶段（OnDemandRendering 文档：“End of frame sections don't occur during frames that Unity doesn't render”）。于是灯光碰撞体出现在下一次画帧时，那一帧的帧号取决于主机等控制器时空转了多少帧——这是墙钟决定的，CPU 越忙差异越大。PhysX 对场景里加入 actor 的时刻很敏感，后续轨迹就分叉。

## Decision

- `SimHost.Run` 在主机 PlayerLoop 的 `PostLateUpdate` 末尾追加 `SimHost.EndOfFrame`，每帧调用 `LightManager.RunPendingLightUpdates()`：按顺序取出每个挂起的更新，停掉它的协程，执行一次 `UpdateLights(false)`。效果等同于逐帧绘制的玩家在同一帧末尾恢复每个协程；N 个挂起更新执行 N 次，不合并（`UpdateMeshes` 每次都销毁并重建碰撞体，合并会改变 PhysX 看到的增删次序）。
- `LightManager` 原来只在 Editor 里记录挂起的协程（`PendingLightUpdate`，供严格回放 `FlushPendingLightUpdates` 用），现在所有构建都记录。正式游戏里协程照常启动、照常在帧末执行，只多了一次列表增删，行为不变。
- Editor 的严格回放不变：它仍在发射后、第 1 步之前 `FlushPendingLightUpdates()`，基线不受影响。SimHost 在 Editor 里也走同一个帧末钩子，与播放器一致。
- 其他 `WaitForEndOfFrame` 使用者不处理：`AudioVolumeFader` 只改音量（鸟的噪声按 `NoiseLevel.Level` 计，不看音量），`InGameFlightMenu` 醒来后排一次左侧按钮，只影响点在这些按钮上的触摸。

## Alternatives considered

- **每帧都画（`renderFrameInterval = 1`）** — 最接近真实玩家，所有帧末逻辑都会跑；但在 llvmpipe 上每帧渲染 1920x1080 的代价远超物理本身（bench 里不画时也只有约 350 帧/s），会把吞吐压回去。只补物理相关的帧末逻辑更便宜。
- **在发射后照搬 Editor 的 `FlushPendingLightUpdates`** — 改动更小，能修好发射时的那次重建；但回到 Building、夜视切换、TNT/火箭加灯等中途的更新仍要等画帧，暗关在中途仍会分叉。而且它把多个挂起更新合并成一次，和真实玩家不同。
- **把画帧固定到每局的某一帧** — 确定性有了，但灯光仍在错误的帧出现，和真实玩家、和 Editor 严格回放都对不上。
- **当作 PhysX 内部的不确定性写进文档** — 不成立：差异只出现在暗关，发射时刻和输入都相同，且有明确的墙钟依赖路径。

## Consequences

- **收益**：暗关在 SimHost 里的结果不再依赖主机等待了多久，并行作业、CI 验收和作者会话看到同一条轨迹；灯光碰撞体出现的帧与逐帧绘制的玩家一致。
- **代价与已知上限**：SimHost 上暗关的哈希会变（Editor 的严格基线不变，SimHost 没有已提交的暗关基线）。只修了灯光；以后若有别的帧末逻辑会碰物理，必须同样挂到 `SimHost.EndOfFrame`。PR #270 会把 `Replay/*.cs` 移进命名空间，钩子跟着走即可。

## Verification

- `sandbox/bench.py`（`linux-simhost-smoke.yml` 的 `bench: true`）同时跑两个 `full` 播放器并在之后单独再跑一次 `full`，连续加载全部蓝图；任一对照与第一次不同就失败。修复前 47466962032 有 7 处不同；修复后的运行号记在 [沙箱吞吐](../process/2026-12-05-sandbox-throughput.md)。
- `python3 -I tools/ci/compile-check.py` 在 Editor 和 macOS IL2CPP 播放器两种编译下无错误。
