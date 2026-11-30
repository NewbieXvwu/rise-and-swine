# Agent Note: Linux 严格回放基线按 CPU 分开

Status: implemented

## Problem

Linux CI 的严格物理回放原来只按 `<平台>-<架构>` 选基线，即 `tools/physics-replay/baselines/linuxeditor-x64.strict.json`。这份基线是在两台 Intel Xeon 6975P-C 的 runner 上录的（运行 46415839048、46432843369）。之后 GitHub 两次把任务分到 AMD EPYC 7763 上（运行 46472192679、46497878879），两次严格回放都失败。

失败不是代码回归：

- 两次 AMD 运行的提交相差 38 个（fbdbce43 与 dcc7f11d，中间 `Assets/` 改了 512 个文件），两份报告除 `seconds` 外逐字节相同。
- AMD 报告和 Intel 基线有 202 条（共 607 份可回放蓝图）哈希不同，步数和通关结果一条都没变。
- Intel 上的运行在四个不同提交上都通过；macOS 的严格回放在每个 PR 上本地通过。最后一次 Intel 通过（0715e8c9）到第一次 AMD 失败（fbdbce43）之间只删了 `GhostPlayer.cs`、改了 `WPFPrefs` 写 XML 的命名空间顺序，都不碰物理。
- 任务日志里的错误注解只显示前三行，看上去像只有三条不同；完整的 202 条在 `PhysicsReplayStrict.xml` 里。

所以这是 CPU 相关的浮点差异（PhysX 和 libm 按 CPU 走不同代码路径）。托管 runner 的 CPU 不能指定：同一天的 runner 池里还见过 AMD EPYC 9V45（金丝雀任务）。不改的话，main 上的 Linux 任务会随 runner 型号随机变红。

## Decision

- Linux 的严格报告和基线文件名带上 CPU：`<平台>-<架构>.<cpu>.strict.json`。`<cpu>` 由 `SystemInfo.processorType` 转小写、去掉 `(r)` 和 `(tm)`、把其余连续的非字母数字字符换成一个 `-` 得到（`PhysicsReplay.CpuSlug`）。只有 `Application.platform == LinuxEditor` 且是严格层时这样做；macOS 和统计层的文件名不变。
- 现有两份基线：`linuxeditor-x64.intel-xeon-6975p-c.strict.json`（原文件改名，内容不变）和 `linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json`（运行 46472192679 上传的报告，原样提交）。
- 没有当前 CPU 的基线时（且没用 `PHYSICS_REPLAY_BASELINE` 指定基线），`PhysicsReplay` 按录制模式跑完全战役，写出报告，设置 `MissingBaseline`；测试最后 `Assert.Inconclusive`。不失败，也不算通过。macOS 和指定了基线的运行，基线缺失仍然失败。
- `unity-linux.sh physics-replay` 发现报告文件名在 `baselines/` 里没有对应文件时，打一条 `::warning::`，在任务摘要里写明严格回放被跳过，并输出 `candidate=<cpu>`；工作流再把报告上传为 `physics-replay-candidate-<cpu>` 产物。原来每次都上传的 `physics-replay-linuxeditor-x64` 产物照旧。
- 新 CPU 的基线要人来加：拿这个 CPU 上两次运行（最好是不同提交）的候选报告，确认除 `seconds` 外完全相同，再按原文件名提交（`tools/physics-replay/README.md`）。已有基线的 CPU 上哈希变了，仍然按回归处理，不能这样重录。

## Alternatives considered

- **只换成 AMD 的基线** — 一行改动；但分到 Intel 时又会失败，问题只是换了方向。
- **固定 runner 的 CPU 型号** — 一份基线就够；但 GitHub 托管 runner 不能选 CPU 型号，同一天就出现了三种。自托管 runner 在 `2026-11-30-linux-unity-ci.md` 里已经因为没有机器被否。
- **让严格回放跨 CPU 一致（打开 enhanced determinism 等）** — 一份基线覆盖所有机器；但游戏发布时没开它，打开后回放和游戏解算不同（`tools/physics-replay/README.md`），而且 PhysX 也不保证跨 CPU 逐位一致。
- **Linux 严格回放改成只报告（`continue-on-error`）** — 最简单；但这样 main 上就没有任何 CI 在比较严格哈希，Linux 这条浮点路径也没人管了。按 CPU 分基线后，已知 CPU 上的比较仍然强制。
- **没有基线时失败** — 最保守；但 GitHub 每换一种硬件 main 就变红，而且这个红和代码无关，会被习惯性忽略。
- **没有基线时静默录制并通过** — 不打扰人；但通过的运行实际什么都没比较，就是"静默通过"。
- **在 shell 里用 `lscpu` 算 CPU 名，通过 `PHYSICS_REPLAY_BASELINE` 传给测试** — C# 不用改，型号字符串在日志里看得到；但报告文件名不带 CPU，候选报告要人改名，而且 Linux 上本地跑时选不到基线。选基线本来就是 `PhysicsReplay` 的职责，放在一处。

## Consequences

- **收益**：Intel 和 AMD EPYC 7763 的 runner 都做严格比较；出现新 CPU 时任务不变红，也不会悄悄通过，摘要和注解里写明跳过了，候选报告直接可用。
- **代价与已知上限**：
  - `SystemInfo.processorType` 在 Linux Editor 上的原始字符串没有在 CI 上直接核对过，文件名是按"它读的是 `/proc/cpuinfo` 的 `model name`，和 `lscpu` 的 `Model name` 相同"这一假设定的。如果实际字符串不同，两种已知 CPU 都会走"没有基线"的分支：任务不失败，但会警告并在候选产物名里给出真实的 CPU 名，把两份基线改成那个名字即可。
  - 每种 CPU 一份基线，升级 Unity 或有意改变物理后，每种 CPU 都要各录两次再更新；没重录的 CPU 会失败，直到更新为止。
  - 一个 CPU 型号内也可能有微码或虚拟化层的差异。如果同一型号上出现不同的哈希，要先查清原因，不能直接重录。

## Verification

- `python3 -I tools/check.py`。
- 新 CPU 的处理路径在下一次分到 EPYC 9V45 之类 runner 的运行上验证：严格回放一步应显示 1 skipped、摘要写明跳过，并有 `physics-replay-candidate-<cpu>` 产物。
- 相关笔记：`.agents/notes/implemented/process/2026-11-30-linux-unity-ci.md`（Linux CI 本身）、`.agents/notes/implemented/testing/2026-11-29-physics-replay-tests.md`（回放测试）。
