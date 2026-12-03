# Agent Note: Linux 严格回放基线按 CPU 分开

Status: implemented

## Problem

Linux CI 的严格物理回放原来只按 `<平台>-<架构>` 选基线，即 `tools/physics-replay/baselines/linuxeditor-x64.strict.json`。这份基线是在两台 Intel Xeon 6975P-C 的 runner 上录的（运行 46415839048、46432843369）。之后 GitHub 两次把任务分到 AMD EPYC 7763 上（运行 46472192679、46497878879），两次严格回放都失败。

失败不是代码回归：

- 两次 AMD 运行的提交相差 38 个（fbdbce43 与 dcc7f11d，中间 `Assets/` 改了 512 个文件），两份报告除 `seconds` 外逐字节相同。
- AMD 报告和 Intel 基线有 202 条（共 607 份可回放蓝图）哈希不同，步数和通关结果一条都没变。
- Intel 上的运行在四个不同提交上都通过；macOS 的严格回放在每个 PR 上本地通过。最后一次 Intel 通过（0715e8c9）到第一次 AMD 失败（fbdbce43）之间只删了 `GhostPlayer.cs`、改了 `WPFPrefs` 写 XML 的命名空间顺序，都不碰物理。
- 任务日志里的错误注解只显示前三行，看上去像只有三条不同；完整的 202 条在 `PhysicsReplayStrict.xml` 里。

所以这是 CPU 相关的浮点差异（PhysX 和 libm 按 CPU 走不同代码路径）。托管 runner 的 CPU 不能指定：同一天的 runner 池里还见过 AMD EPYC 9V45 和 9V74。不改的话，main 上的 Linux 任务会随 runner 型号随机变红。

后来的证据表明结果按 CPU 厂商分组，而不是按具体型号：EPYC 9V45（LZ4 分支的运行 46533909650）和 EPYC 9V74（#110 之前 main 的运行 46518461667）的报告，698 条都和 EPYC 7763 的基线完全相同。

## Decision

- Linux 的严格报告和基线文件名带上 CPU：`<平台>-<架构>.<cpu>.strict.json`。`<cpu>` 由 `SystemInfo.processorType` 转小写、去掉 `(r)` 和 `(tm)`、把其余连续的非字母数字字符换成一个 `-` 得到（`PhysicsReplay.CpuSlug`）。只有 `Application.platform == LinuxEditor` 且是严格层时这样做；macOS 和统计层的文件名不变。
- 当前基线：`linuxeditor-x64.intel-xeon-6975p-c.strict.json`（原文件改名，内容不变）和 `linuxeditor-x64.amd-epyc-9v45-96-core-processor.strict.json`（运行 47018813162 上传的报告，原样提交；这是 #220 变基后 CI 实际抽到的 AMD 型号）。旧的 `linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json` 随 #220 的烘焙修改删除：它不再匹配新代码，而 CI 现在抽到的是 9V45/9V74，不再为 7763 维护文件。栈上的 #223 又改变了 `startTicks`，因此它只保留实际抽到的 `linuxeditor-x64.amd-epyc-9v74-80-core-processor.strict.json`，并删除 #220 留下的 9V45 文件。
- 没有当前 CPU 型号的基线时（且没用 `PHYSICS_REPLAY_BASELINE` 指定基线），`PhysicsReplay` 跳过比较、按录制模式跑完全战役，写出报告并打一条警告；测试本身因此通过。macOS 和指定了基线的运行，基线缺失仍然失败。AMD 基线只保留 CI 实际抽到的型号，不为没再出现的型号补文件。
- 这时由 `unity-linux.sh physics-replay` 把关：报告文件名在 `baselines/` 里没有对应文件时，运行 `tools/physics-replay/match_baseline.py`，把报告和同平台的每一份严格基线比较。规则和 `PhysicsReplay.Compare` 对严格层的一样：Unity 版本、步数、步长、关卡选择相同，蓝图条目相同，每条的 missing、哈希、模拟步数、通关结果都相同（`seconds`、`startTicks` 不比）。和某一份完全一致就通过，在注解和任务摘要里写明匹配的是哪份；一份都不匹配就让这一步失败，摘要里列出和每份基线的差异条数和前几条，输出 `candidate=<cpu>`，工作流把报告上传为 `physics-replay-candidate-<cpu>` 产物。原来每次都上传的 `physics-replay-linuxeditor-x64` 产物照旧。
- `match_baseline.py` 的单元测试在 `tools/physics-replay/test_match_baseline.py`，由 `tools/check.py` 运行，不需要 Unity。
- AMD 型号的基线按 CI 实际抽到的型号保留：本 PR 是 EPYC 9V45，栈上的 #223 是 EPYC 9V74。新模型只有工作流实际抽到并上传报告时才按文件名提交，同厂商型号已证明逐条相同，一份报告即可，不需要为某个型号反复派发。已有基线的型号上哈希变了，仍然按回归处理，不能这样重录。工作流抽到没有自己文件的型号时，报告和已有同厂商基线比较；一份都不匹配才失败并上传候选报告。

## Alternatives considered

- **只换成 AMD 的基线** — 一行改动；但分到 Intel 时又会失败，问题只是换了方向。
- **固定 runner 的 CPU 型号** — 一份基线就够；但 GitHub 托管 runner 不能选 CPU 型号，同一天就出现了三种。自托管 runner 在 `2026-11-30-linux-unity-ci.md` 里已经因为没有机器被否。
- **让严格回放跨 CPU 一致（打开 enhanced determinism 等）** — 一份基线覆盖所有机器；但游戏发布时没开它，打开后回放和游戏解算不同（`tools/physics-replay/README.md`），而且 PhysX 也不保证跨 CPU 逐位一致。
- **Linux 严格回放改成只报告（`continue-on-error`）** — 最简单；但这样 main 上就没有任何 CI 在比较严格哈希，Linux 这条浮点路径也没人管了。按 CPU 分基线后，已知 CPU 上的比较仍然强制。
- **没有基线时失败** — 最保守；但 GitHub 每换一种硬件 main 就变红，而且这个红和代码无关，会被习惯性忽略。同厂商的型号哈希相同，和已有基线比较就能把关。
- **没有基线时静默录制并通过** — 不打扰人；但通过的运行实际什么都没比较，就是"静默通过"。
- **没有基线时测试 inconclusive、这一步算跳过**（#110 的做法） — 不失败也不算通过；但 Unity 批处理测试运行器对 inconclusive 也以退出码 2（"One or more tests failed"）退出，运行 46533909650 的 9V45 因此失败，而且跳过意味着这种 runner 上什么都没比较。
- **把"和任一基线一致"的比较写进 `PhysicsReplay`（C#）** — 只有一份比较实现，Linux 上本地跑也把关；但只能在 Unity 里测试。放在 Python 里可以用单元测试和真实报告在没有 Unity 的地方验证，代价是严格比较规则在 C# 和 Python 各有一份，改 `Compare` 时要同步改 `match_baseline.py`。
- **只按厂商（`amd`/`intel`）命名基线** — 文件更少；但目前只有两个厂商各一份的证据，同厂商不同代的 CPU 将来可能不一样。保留按型号命名、按内容匹配，新证据出现时不用改名。
- **在 shell 里用 `lscpu` 算 CPU 名，通过 `PHYSICS_REPLAY_BASELINE` 传给测试** — C# 不用改，型号字符串在日志里看得到；但报告文件名不带 CPU，候选报告要人改名，而且 Linux 上本地跑时选不到基线。选基线本来就是 `PhysicsReplay` 的职责，放在一处。

## Consequences

- **收益**：每个 runner 都做严格比较。没有自己基线的 CPU 只要和某份基线逐条相同就通过，并写明匹配了哪份；和所有基线都不同就失败，候选报告直接可用。
- **代价与已知上限**：
  - `SystemInfo.processorType` 在 Linux Editor 上就是 `lscpu` 的 `Model name`（运行 46533909650 的日志里是 `AMD EPYC 9V45 96-Core Processor`），文件名规则成立。
  - 和其他基线比较时，代码回归只要恰好让报告等于另一份基线才会漏掉；不同厂商的基线有 202 条不同，这种巧合实际不会发生。
  - 严格比较规则在 `PhysicsReplay.Compare` 和 `match_baseline.py` 各有一份，改其中一处要同步另一处。
  - Linux 上本地跑、又没有当前 CPU 的基线时，测试只录制并警告、不会失败；把关只在 CI 这一步。
  - 每种实际抽到的 AMD/Intel 型号一份基线；升级 Unity 或有意改变物理后，用 CI 新上传的报告更新这些文件。没有自己文件的型号只录制并警告，由 CI 的 `match_baseline.py` 和同厂商基线比较，因此不必为每个型号都保留文件，也不会因为出现新型号就静默通过。
  - 一个 CPU 型号内也可能有微码或虚拟化层的差异。如果同一型号上出现不同的哈希，要先查清原因，不能直接重录。

## Verification

- `python3 -I tools/check.py`（含 `match_baseline.py` 的 7 个单元测试）。
- 真实报告：9V45（运行 47018813162，本 PR 的 `...9v45...` 基线）和 9V74（运行 47044421498，#223 的 `...9v74...` 基线）的 `missing`/`runs`/`passes`/`simulatedSteps`/`startTicks` 全部和对应 Intel 与 macOS 基线相同，只有哈希不同；`match_baseline.py` 对这两份报告按规则比较。
- CI：本分支的运行 46557252179 分到 Intel Xeon Platinum 8573C（没有自己的基线），报告和 `linuxeditor-x64.intel-xeon-6975p-c.strict.json` 完全一致，严格回放一步通过并给出 notice，整个 6.7 任务成功。
- 相关笔记：`.agents/notes/implemented/process/2026-11-30-linux-unity-ci.md`（Linux CI 本身）、`.agents/notes/implemented/testing/2026-11-29-physics-replay-tests.md`（回放测试）。
