# Agent Note: 本机 Unity 检查按改动选测试：只在 IL 证明相同时不跑运行时测试

Status: implemented

## Problem

合并队列仍是瓶颈。12-09 00:24 到 12-10 10:27 之间真正跑了 Unity 的 60 次本机检查（`~/rs-logs/local-check-*.log` 的 `Timing:` 行），测试阶段一共用了 67536 秒（18.8 小时）：

| 阶段 | 60 次合计 | 平均每次（跑了时） |
|---|---|---|
| Edit Mode 快测试（`Uncategorized`） | 15661 秒（23%） | 约 260 秒 |
| Play Mode 测试（三个程序集） | 11749 秒（17%） | 约 195 秒 |
| `PhysicsReplay` 回放（`SimHostInvariance` 约 85 秒） | 6760 秒（10%） | 约 112 秒 |
| parity 覆盖的回放（parity 不跑时） | 3590 秒（5%） | 约 171 秒 |
| 全量重烘 | 3124 秒（5%） | 约 80 秒 |
| 全量 parity | 26652 秒（39%） | 约 683 秒 |

不带 parity 的 21 次平均 730 秒，带 parity 的 39 次平均 1339 秒。只要 PR 改了一个 Unity 会读的文件，这些阶段就全部要跑。目标是：PR 可证明影响不到的测试组不跑，同时检查能发现的问题一项也不能少。

## Decision

本机检查只认一条选择规则：**被测 tree 跑起来的东西和 main 完全相同时，不跑测试"运行时"的那几组。** 条件全部满足才算：

1. 被测 tree（单个 PR 是它和 main 的合并，批量是整批的合并）相对检查开始时的 `origin/main`（`base_commit`），在 Unity 会读的文件里（`affected.py` 的 `unity` 规则）只改了 `Assets/` 下已有 C# 文件的内容：`git diff --no-renames --name-status` 每一行都是 `M`、`.cs`。新增、删除、改名、改类型的 C# 文件，`.meta`、资产、`.asmdef`、`csc.rsp`、项目设置、包、`.gitignore`、回放基线、检查脚本，只要出现一个就不符合（`affected.py` 的 `same_runtime_candidate`）。
2. IL 证明用到的工具和 main 的一样：`tools/format/`、`tools/ci/game_assembly.py`、`tools/ci/unity_audio.py`、`tools/analysis/unity_yaml.py`，以及任何位置的 `Directory.Build.*`、`global.json`、`nuget.config` 都没改。证明跑的是被测 tree 里的那份 `compare_il.py` 和 SourceProof，所以必须是 main 已经审过的那份。
3. 用 main 这棵树的编译输入快照（按 `base_commit` 的 Assets、Packages、ProjectSettings 三棵树命名，`snapshot_inputs.py` 的 `key_of`，必须正好是这一份，`~/rs-logs/snapshot-main.sh` 在每轮合并后做），`tools/format/compare_il.py --base <main> --head <被测提交>` 编译两边全部第一方程序集（Editor 配置，目前 28 个），结果是 `N assemblies compared, 0 different.`，且这 N 个程序集每个都有一行 `identical`。

满足时，本次检查不跑：Play Mode 测试（全部程序集，也不列出），Edit Mode 的 `PhysicsReplay` 和 `PhysicsReplayCoveredByParity` 两个 category（`unity_test_plan.py --same-runtime`，计划里写成 skip 行，`--verify` 也按这份计划核对），全量重烘，全量 parity。照跑的有：编译，asset bundle 暂存，Edit Mode 的其余全部测试（`Uncategorized`，`Assets/Tests/NameGuards` 在内，不认识的 category 也照跑），以及冒烟（启动画面 → 主菜单 → 1-1）。不满足、证明失败、超时（20 分钟）或者读不到答案，都跑全部。`LOCAL_UNITY_CHECK_FORCE=1` 根本不做证明，跑全部。

**怎么接进检查。** 合并完成、`worktree_silence` 之后，`local-unity-check.sh` 在后台启动 `affected.py runtime-tests <worktree> <base> <head> <scratch> --log Logs/local-unity-check/il-proof.txt`，然后照常重置 Editor、编译、暂存 bundle。决定重烘和 parity 之后、规划 Edit Mode 请求之前读它的答案。不是候选的改动不到一秒就答完（只跑一次 `git diff`）；候选的证明约 45–85 秒（12-10 实测，CPU 约 165%），通常在 Editor 编译完之前就结束，不用等。日志多两行：`Test selection: ...`（选了什么、为什么）和 `Timing: IL proof ...`（证明用了多久、其中等了多久）。证明的临时目录是 `$TMPDIR/rs-il-proof-<worktree 名>`（约 300 MB），证明前后都删，检查中途退出时由 `cleanup` 删。按 worktree 命名，以后两个集成 Editor 并行时也不会撞。

**批量。** 一批测的是一棵合并后的 tree，证明比较的就是这棵 tree 和 main，所以批量的选择天然是各成员的并集：只要有一个成员改了别的东西，整批跑全部。

**状态和记录。** 选了这条规则时，状态以 `IL same as main: no runtime tests, ...` 开头（GitHub 只留 140 个字符，放在最前面）。通过的 tree 照常记进 `passed-trees.txt`，说明里加 `(runtime tests left out: IL same as main)`，之后同样文件的 head 沿用这条记录时，状态里也能看到这一点。`passed-level-inputs.txt` 只记真正跑过的重烘和 parity，这次两项都没跑，所以什么也不记，不会让以后的检查误以为这组 Unity 输入跑过 parity。

## 为什么 IL 相同就够

Play Mode 测试、物理回放、重烘和 parity 的结果取决于：Editor 里加载的全部程序集（运行时代码、Editor 代码里的 `[InitializeOnLoad]` 之类挂钩、测试程序集），Unity 读的资产和设置，编译输入，以及检查脚本和回放基线。条件 1 让后三类一字节不变；条件 3 比较的是全部 28 个第一方程序集，不只是运行时的：`SourceProof il` 用 Mono.Cecil 比较声明、特性、常量、封送和方法体，不比较模块 ID 和调试信息（`tools/format/README.md`）。所以：

- 成员名、类型名、命名空间、字符串常量都在比较之内：MethodCaller 字符串、关卡数据字段名、序列化字段名、存档键这些"名字即数据"的东西，IL 相同就不会变。何况这些守卫在 Edit Mode 里，照跑。
- Unity 的 MonoScript 源生成器把每个源文件路径和它声明的类型编进程序集。两边导出到同一个目录编译，这张表也在比较之内，所以"哪个文件里是哪个类"不变，脚本 GUID 绑定也不变。
- `[CallerLineNumber]`、`[CallerFilePath]` 的实参是 IL 里的常量，会被比较。唯一不比较的调试信息只影响异常堆栈里的行号。冒烟只数 console 错误的条数，不看行号。
- 编译输入取自 main 那棵树的快照。候选只改 C# 文本，不动文件列表、asmdef、设置和包，所以这份快照也就是被测 tree 的编译输入。不用"文件列表恰好吻合"的旧快照：引用的程序集不同，同样的源码可能绑定到不同的重载。
- 只比较 Editor 配置：本机检查的测试都在 Editor 里跑，玩家版里才编译的代码（`#if !UNITY_EDITOR`）它本来就测不到。

这条规则成立有一个前提：main 本身通过这些测试。它和已有的两条捷径是同一个前提：PR 不改 Unity 读的文件时直接贴成功，以及沿用已通过的 tree。所以一次少跑了运行时测试的通过，和一次完整通过记成同一种记录，复用时也同样成立：被测 tree 的结果只取决于 tree 本身和 checks key，而证明说的是"这棵 tree 跑起来和当时的 main 一样"。这在当时就是这棵 tree 的事实，后来谁检查到同一棵 tree，这个事实都不变。

## 测量：最近 60 次检查里各条规则能缩短多少

数据：60 次检查各阶段的 `Timing:` 行；每个成员 PR 改了哪些文件，从合并提交（`M^1...M^2`）或 `origin/main...head` 读，状态按 `git diff -M`；IL 是否相同，取 PR 描述里的 `compare_il.py` 结果（#324 #394 #397 #480 #488 #494 是普通模式 0 different，#475 用了 `--local-names`）。12-10 对 #494 实际重跑了一次 Editor 配置的证明（28 个程序集，0 different，84 秒）。

| 规则 | 结论 | 60 次里能缩短的 | 省下的时间 |
|---|---|---|---|
| IL 相同时不跑运行时测试（本篇） | 实现 | 1 次：#397 单独跑（12-09 03:58） | 983 秒（Play Mode 202、`PhysicsReplay` 107、重烘 82、parity 592） |
| 同上，但接受 `--local-names` | 不做 | 再加 1 次：#475（12-10 06:28） | 946 秒 |
| 改的 C# 只在 Editor 或测试程序集里（按 asmdef 图） | 否决 | 1 次：#492 | 437 秒 |
| 只改测试程序集，只跑改了的那些 | 否决 | 0 次 | 0 |
| `SimHostInvariance` 只在回放、模拟、物理代码改动时跑 | 否决 | 50 次 | 4519 秒 |

"只改了 C# 内容"的候选一共 15 次（成员全是候选），其中只有 #397 那次 IL 相同。其余 14 次里，有 H3 改名和 H4a 命名常量这类真改了 IL 的 PR，也有 IL 相同的 PR（#324 #394 #480 #488 #494）和别的 PR 排在同一批，或者因为叠在 #483 上带着它的 `.gitignore` 改动。这 6 个 IL 相同的 PR，单独跑或者和同类排一批时，每个都能省 8–18 分钟。

## Alternatives considered

- **只改了 Editor 代码或测试的 PR 不跑 Play Mode 和回放，按 `.asmdef` 图判断哪些测试程序集引用了改动** — 最直观，任务原本也是这样设想的：Editor 代码不进玩家版，似乎碰不到运行时。但在 Editor 里跑的 Play Mode 测试和回放，恰恰会执行 Editor 代码。`Assets/Editor` 没有 asmdef，整个编进 `Assembly-CSharp-Editor`；里面 `CaptureInEditor` 带 `[InitializeOnLoad]`，订阅了 `EditorApplication.playModeStateChanged`，每次进出 Play 模式都会跑；`LocalCheckBundles` 构建 Play 模式要加载的 asset bundle；`LevelBaker` 写出回放加载的烘焙关卡。按程序集算，任何 Editor 改动都可能影响 Play 模式；要细到文件，就得做调用图分析，还要处理反射、虚调用和 Unity 的回调约定。另外，测试程序集的 asmdef 根本不引用游戏代码：59 个测试文件通过 `Type.GetType("…, Assembly-CSharp")` 用反射找它，asmdef 图上一条边也没有，按图选测试会把真正依赖改动的测试漏掉。60 次里也只有 #492 一次能用上（437 秒）。IL 证明覆盖了这条规则里站得住的部分：改动不影响任何程序集的 IL 时，Editor 代码也就没有变。
- **只改测试程序集时，只跑改了的那些测试程序集，外加 NameGuards** — 测试都在同一个 Editor 里跑，一个测试留下的东西（磁盘上的资产、`PlayerPrefs`、`EditorPrefs`、项目设置）会跨过 Play 模式的 domain reload，影响后面的 Play Mode 测试；测试程序集还可以有 `[InitializeOnLoad]`、程序集级的 `TestRunCallback` 这类在别人的测试里也会执行的入口。现在后面的测试会把这类问题暴露在引入它的 PR 上；少跑了，它会落到下一个不相关的 PR 头上。60 次里一次也没有只改测试的检查。
- **`SimHostInvariance`（约 85 秒）只在模拟宿主、回放 harness、物理代码改动时跑** — 60 次里能省 50 次、共 75 分钟，是能拿到的最大一块。但它测的是暂停、断点、截图和倒带不改变轨迹哈希：真实关卡、真实游戏代码，用的是 `rs_sim.py selftest`。会破坏这个不变量的代码可以在游戏的任何地方，比如 selftest 自己点名的例子：音效的重复限制器读实时时钟，暂停时墙钟走了，鸟醒来的帧就会变。它的输入是整个运行时，"回放相关路径"的清单只能靠猜，而猜的清单正是这次要避免的。它在 `PhysicsReplay` category 里，IL 相同时随这一组一起不跑，这是它唯一有根据的跳过。12-07 的[提速笔记](2026-12-07-local-check-speed.md)没有给它单独的跳过理由，这里也不给。
- **接受 `compare_il.py --local-names`（H2 局部变量改名）** — 被闭包或迭代器捕获的局部变量，改名会改变编译器生成的字段名；`--local-names` 把这种差别当作相同。这些字段只有对编译器生成的类型做反射时才看得到，大概率无害，但这已经是"推断安全"，不是"逐字节相同"。H2 只剩最后一批（#475），省不了几次，不值得为它放宽。
- **证明里加上玩家配置（`--player-dag 200000P`）** — 更严，但本机检查只在 Editor 里跑，玩家配置相同与否不影响它的任何结果；每次多花约三分之一的时间，而且快照里没有玩家 DAG 时会直接失败。
- **允许 `.gitignore` 一起改** — #483、#488、#494 那几次就是被它挡住的。Unity 不读 `.gitignore`，但 `worktree_reset` 的 `git clean` 会保留被忽略的文件：一条新的忽略规则可能让上次检查留下的未跟踪文件留在 `Assets/` 里，Unity 会读到它们。叠在 #483 上的 PR，等 #483 合进 main 以后就不再带这个改动。
- **少跑了测试的通过不进 `passed-trees.txt`，只复用完整的通过** — 最保守。但上面已经说明，这样的通过是 tree 本身的事实，和完整通过依赖同一个前提。不记录的话，"PR 通过后合了 main，文件没变"那种情况每次都要再测一遍。现在记录照记，说明里写明这次是怎么通过的。
- **用 Unity 刚编出的 `Library/ScriptAssemblies` 和 main 的 DLL 比较，省掉证明自己的编译** — main 的 DLL 没有保存在任何地方，要存就得每轮合并后再备份一套；而且那些 DLL 是 Unity 编的，带着当时 Editor 的状态。`compare_il.py` 已经能用 Unity 自己的命令行编译两边，在后台跑也不占检查的时间。

## Consequences

- **收益，按 PR 类型**（用上面 60 次的各阶段平均）：
  - IL 相同、又改了关卡输入脚本（语法现代化批次、注释和 summary 批次、改到关卡组件的 H2）：原来要跑 parity，现在少跑 Play Mode 199、回放 117、重烘 80、parity 683 秒，约 18 分钟。一次检查从约 25 分钟降到约 7 分钟。
  - IL 相同、不改关卡输入：少跑 Play Mode 190、回放 105、parity 覆盖的回放 171 秒，约 8 分钟。从约 13 分钟降到约 5 分钟。
  - 其余 PR（H3 改名、H4a 命名常量、资产和烘焙 PR、检查脚本 PR）：不变。
- **现在的收益受批量限制**：60 次里只有 1 次（983 秒）能缩短，因为 IL 相同的 PR 大多和别的 PR 排在一批。接下来的语法现代化批次，和剩下约 592 处 `missing-summary` 的注释批次，都是这类 PR。`affected.py il-candidate` 只看 PR 改了哪些文件就能告诉合并队列谁是候选（不跑证明）。队列脚本在仓库外，归另一个任务管，这里不改；把候选单独成批，或者和同类成批，收益才拿得到。
- **代价**：候选（60 次里 15 次）多跑一次约 45–85 秒的证明，和 Editor 编译抢 CPU；读答案前要等的时间通常是 0，日志里的 `Timing: IL proof` 行写明实际等了多少。临时目录约 300 MB，用完即删。要有 main 那棵树的编译输入快照；`snapshot-main.sh` 没跑或失败时，证明找不到快照，检查跑全部，不会误跳过。
- **少跑之后不再产生的东西**：这次检查不更新 `Library/PhysicsReplay` 下的报告，也不产出 Play Mode 的结果文件；要看的人单独跑。
- **要留意的信号**：在 Edit Mode 里新加一组跑游戏运行时的慢测试，如果要它随 IL 证明一起跳过，就把它的 category 加进 `unity_test_plan.py` 的 `LAST`；不加，它照跑，不会被误跳过。证明工具（`compare_il.py`、SourceProof）一旦放宽了"相同"的定义，这里的跳过也会跟着放宽：改它们时要同时看这篇笔记。如果某次检查在 IL 相同的情况下发现过回归（出现了这条规则漏掉的输入），就要回头补条件 1。
- **和其他笔记的关系**：这篇只决定"不跑哪些组"，[本机检查提速](2026-12-07-local-check-speed.md) 那篇决定"组怎么分、按什么顺序跑、哪些结果可以复用"，两篇互相链接。parity 按关卡缩小的提案已被否决，见[按关卡重烘和比对 parity](../../rejected/process/2026-12-09-per-level-rebake-parity.md)；这篇没有重提它。

## Verification

- `tools/ci/test_affected.py`：候选判断（C# 原地修改算；增删、改类型、`.meta`、资产、asmdef、包、设置、`.gitignore`、基线、检查脚本、`csc.rsp`、`Assets/` 外的 C# 都不算；证明工具和 dotnet 构建文件不算；空列表和读不懂的行不算）；`runtime_tests` 用假的 `snapshot_inputs.py` 和 `compare_il.py` 端到端验证：相同时不跑，并且传给证明的是 main 那份快照；有差异、证明崩溃、某个程序集没说 `identical` 时都跑全部；超时会结束证明的整个进程组；没有快照、新增文件、证明工具被改时根本不启动证明；临时目录每次都删干净。
- `tools/ci/test_unity_test_plan.py`：`--same-runtime` 跳过两个回放 category，保留 `Uncategorized` 和不认识的 category；计划退回成单个请求时不跳过任何测试；`--verify` 不期望回放出现，回放跑了反而报错；命令行输出。
- `tools/ci/test_local_unity_check_editor_exit.py`：用假的 Editor、`gh` 和证明工具跑完整检查：IL 相同时没有任何 Play Mode 请求，冒烟照跑，状态以 `IL same as main` 开头，已通过 tree 的记录带说明，临时目录不留；IL 不同、`LOCAL_UNITY_CHECK_FORCE=1`、PR 新增文件时都跑全部，日志写明原因。
- 手工跑真的证明：在 12-10 的 main 上只加一行注释，28 个程序集 0 different，44 秒，`runtime-tests` 答 `no`；把一个 `0.0` 改成 `0.5`，答 `yes`，原因里带着 `Assembly-CSharp.dll` 的第一处差异（`ldc.r8`）。
- 没有在真的集成 Editor 上跑过：子代理不开 Unity。本 PR 改了检查脚本，按惯例由队列用它自己的脚本检查一次（`<pr> own`）。
