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

本机检查只认一条选择规则：**被测 tree 跑起来的东西和 main 完全相同，而且 main 在同样的检查条件下完整通过过这些测试时，不跑测试"运行时"的那几组。** 条件全部满足才算：

1. 被测 tree（单个 PR 是它和 main 的合并，批量是整批的合并）相对检查开始时的 `origin/main`（`base_commit`），在 Unity 会读的文件里（`affected.py` 的 `unity` 规则）只改了 `Assets/` 下已有 C# 文件的内容：`git diff --no-renames --name-status` 每一行都是 `M`、`.cs`。新增、删除、改名、改类型的 C# 文件，`.meta`、资产、`.asmdef`、`csc.rsp`、项目设置、包、`.gitignore`、回放基线、检查脚本，只要出现一个就不符合（`affected.py` 的 `same_runtime_candidate`；`affected.py il-candidate` 只做这一步，是给队列用的初筛）。
2. IL 证明用到的工具和 main 的一样：`tools/format/`、`tools/ci/game_assembly.py`、`tools/ci/unity_audio.py`、`tools/analysis/unity_yaml.py`，以及任何位置的 `Directory.Build.*`、`global.json`、`nuget.config` 都没改。证明跑的是被测 tree 里的那份 `compare_il.py` 和 SourceProof，所以必须是 main 已经审过的那份。
3. 用 main 这棵树的编译输入快照（按 `base_commit` 的 Assets、Packages、ProjectSettings 三棵树命名，`snapshot_inputs.py` 的 `key_of`，必须正好是这一份，`~/rs-logs/snapshot-main.sh` 在每轮合并后做），`tools/format/compare_il.py --base <main> --head <被测提交>` 编译两边的第一方程序集（Editor 配置），结果是 `N assemblies compared, 0 different.`，且这 N 个程序集每个都有一行 `identical`。
4. 每个改动的文件，在快照的响应文件（`Library/Bee/artifacts/200b0aE.dag/*.rsp`）里编进的每个程序集，都在证明说 `identical` 的那些程序集之中。`compare_il.py` 不比较没有第一方源码的程序集：快照有 30 个程序集，证明只比 28 个，第三方的 `RiseAndSwine.ThirdParty.E2d` 和 `MentalTools` 不在其中。改 `e2dConstants.cs` 里的碰撞深度（`LevelLoader` 会读）会改变物理，证明却说相同（GPT-6.2-Astra 审 #502 时发现），所以只看"N 个程序集都相同"不够，要逐个文件对上。
5. 本次检查的 Editor 重新编译完之后，它编译每个程序集用的编译器调用和快照里的完全一样（`affected.py same-compile-config`）：Bee 节点的 action 原样比较，包括编译器可执行文件、参数和它传入的每个响应文件（`.rsp` 和 `.rsp2`）；环境变量原样比较；每个响应文件的参数列表逐项、按原顺序比较。唯一的换算是快照把 `.rsp` 里的路径改写成了它自己的副本（`<快照>/files/abs/...`、`<快照>/files/project/...`），比较前换回原路径，这正是 `snapshot_inputs.py create` 改写的反向。快照是 macOS Editor 的；Editor 切到 iOS，或者 define 变了（不管加在哪个响应文件里），`#if` 下编进去的代码就不同，在别的配置下证明出来的"相同"不算数。第一版只读 `.rsp`，而且把参数排序、把路径缩成文件名，Astra 只在 `.rsp2` 里加一个 define 就绕过了它：证明说 0 different，Mono 跑出来的结果却从 1 变成 2。
6. main 的 Unity 输入（`affected.py unity-inputs-key <worktree> <base_commit>`）在 `passed-level-inputs.txt` 里有一条 `runtime` 记录，它的 key 是 `<checks key>-config-<编译配置 key>`：checks key 相同（检查脚本、Editor、macOS、存档基线），编译配置也相同（`affected.py compile-config-key`：每个程序集的 action、环境变量和各响应文件里除源文件以外的参数，原样取哈希）。少跑的测试跑的是和 main 一样的东西，只有 main 在同样的条件、同样的编译配置下完整跑过它们，"这次也会通过"才有根据。只有完整跑过运行时测试的检查才记 `runtime`。

被测 tree 选中的全量重烘和 parity 照常要跑，除非 main 的那条 `runtime` 记录里也有 `bake` 或 `parity`，即那次完整通过真的跑过这一项。完整通过的记录形如 `runtime,bake,parity`，跑了哪几项就记哪几项。比如 main 最后一次完整通过的 PR 没有选中 parity，而这次的 PR 改了 `LevelLoader.cs`，那么这次 parity 照跑，只省 Play Mode 和回放（Astra 复查时指出，第一版不分情况一律不跑）。

满足时，本次检查不跑：Play Mode 测试（全部程序集，也不列出），Edit Mode 的 `PhysicsReplay` 和 `PhysicsReplayCoveredByParity` 两个 category（`unity_test_plan.py --same-runtime`，计划里写成 skip 行，`--verify` 也按这份计划核对），以及按上一段可以省掉的全量重烘和 parity。照跑的有：编译，asset bundle 暂存，Edit Mode 的其余全部测试（`Uncategorized`，`Assets/Tests/NameGuards` 在内，不认识的 category 也照跑），以及冒烟（启动画面 → 主菜单 → 1-1）。任一条件不满足、证明失败、超时（20 分钟）或者读不到答案，都跑全部，日志写明是哪一条。

`LOCAL_UNITY_CHECK_FORCE=1` 的含义保持原样，这里写准确：它关掉所有捷径（不改 Unity 文件时直接贴成功、沿用已通过的 tree、沿用相同 Unity 输入的重烘和 parity，以及这里的 IL 证明），然后跑按 PR 的文件选中的各项。PR 的文件没有选中全量重烘和 parity 时，它不会额外加上这两项：这两项一共要 10–25 分钟，要跑就单独请求。日志的 `Test selection:` 行写明实际跑了哪些。

**怎么接进检查。** 合并完成、`worktree_silence` 之后，`local-unity-check.sh` 用 `mktemp -d` 建一个这次运行自己的临时目录，在后台启动 `affected.py runtime-tests <worktree> <base> <head> <临时目录> --log Logs/local-unity-check/il-proof.txt`，然后照常重置 Editor、编译、暂存 bundle。决定重烘和 parity 之后、规划 Edit Mode 请求之前，读它的答案，再查条件 5 和 6。不是候选的改动不到一秒就答完（只跑一次 `git diff`）；候选的证明约 45–85 秒（12-10 实测，CPU 约 165%），通常在 Editor 编译完之前就结束，不用等。日志多两行：`Test selection: ...`（选了什么、为什么）和 `Timing: IL proof ...`（证明用了多久、其中等了多久）。临时目录约 300 MB，读完答案就删；检查中途退出时由 `cleanup` 删，而且只删这次自己建的那个。证明跑在自己的进程组里（超时时能连编译器一起结束），所以 `runtime-tests` 收到 TERM、INT、HUP 时，会先杀掉整个组再退出，编译器不会比检查活得长。信号处理在启动证明之前就装好；信号要是在进程刚建好、还没记下它时到达，会先记下来，拿到进程后马上处理（Astra 复查时指出的窗口）。就算有漏网的，每次运行的目录也不同，碰不到下一次的。`il_work` 在脚本最开头就清空，退出处理只删这次运行自己建的目录，不会删环境变量带进来的路径。

**批量。** 一批测的是一棵合并后的 tree，证明比较的就是这棵 tree 和 main，所以批量的选择天然是各成员的并集：只要有一个成员改了别的东西，整批跑全部。

**状态和记录。** 选了这条规则时，状态以 `IL same as main: no runtime tests, ...` 开头（GitHub 只留 140 个字符，放在最前面）。这样的通过写进 `passed-trees.txt` 时，用的是 `<checks key>-without-runtime-tests` 这个单独的 key，说明里加 `(runtime tests left out: IL same as main)`。没有任何查找会用这个 key，所以少跑的通过永远不会被当成完整通过：同一个 head 再查时不会沿用它，它也不会成为下一次证明所需的"main 的完整通过"（条件 6）。完整的检查照旧记 `passed-trees.txt`，另外在 `passed-level-inputs.txt` 记一条 `runtime`，key 是这个脚本自己算的 Unity 输入 key。少跑的检查不记 `runtime`，重烘和 parity 也没跑，所以 `passed-level-inputs.txt` 里不会多出它的记录。

## 为什么 IL 相同就够

Play Mode 测试、物理回放、重烘和 parity 的结果取决于：Editor 里加载的全部程序集（运行时代码、Editor 代码里的 `[InitializeOnLoad]` 之类挂钩、测试程序集），Unity 读的资产和设置，编译输入，以及检查脚本和回放基线。条件 1 让后三类一字节不变。条件 3、4 让每个改了的文件所在的程序集都被比较过，而没改的程序集从同样的源码和同样的选项编出（条件 5）。`SourceProof il` 用 Mono.Cecil 比较声明、特性、常量、封送和方法体，不比较模块 ID 和调试信息（`tools/format/README.md`）。所以：

- 成员名、类型名、命名空间、字符串常量都在比较之内：MethodCaller 字符串、关卡数据字段名、序列化字段名、存档键这些"名字即数据"的东西，IL 相同就不会变。何况这些守卫在 Edit Mode 里，照跑。
- 特性的具名参数按 blob 里的顺序比较。原来 SourceProof 先列全部字段、再列全部属性，交换一个字段和一个属性的顺序会被当成相同；可运行时是按 blob 顺序赋值的，属性的 setter 可能读那个字段，结果会变（Astra 用项目的编译器编了两个 DLL，Mono 下跑出 6 和 0，SourceProof 却说相同）。现在按 blob 顺序输出；blob 读不出预期的结构时，把它的字节原样写进 dump，这只可能多出差异，不会漏掉。这个漏洞也影响项目里所有格式化和改名的 IL 证明，`SourceProof self-test` 加了对应的用例。
- Unity 的 MonoScript 源生成器把每个源文件路径和它声明的类型编进程序集。两边导出到同一个目录编译，这张表也在比较之内，所以"哪个文件里是哪个类"不变，脚本 GUID 绑定也不变。
- `[CallerLineNumber]`、`[CallerFilePath]` 的实参是 IL 里的常量，会被比较。唯一不比较的调试信息只影响异常堆栈里的行号。冒烟只数 console 错误的条数，不看行号。
- 编译输入取自 main 那棵树的快照。候选只改 C# 文本，不动文件列表、asmdef、设置和包，所以这份快照也就是被测 tree 的编译输入。不用"文件列表恰好吻合"的旧快照：引用的程序集不同，同样的源码可能绑定到不同的重载。
- 只比较 Editor 配置。玩家版才编译的代码（比如 `WPFPrefs.cs` 里 `#if !UNITY_EDITOR` 的分支）不在证明之内，但被跳过的测试和完整检查一样，只在 Editor 里跑，从来不执行这些代码：玩家版的差异，完整检查也发现不了，跳过并不让检查少发现什么。这条规则说的是"这次检查的结果不会变"，不是"玩家版的行为不会变"；后者要靠 `compare_il.py --player-dag` 或者玩家版构建。

条件 6 把原来的隐含前提（main 本身通过这些测试）变成了一条查得到的记录。只有在同样的检查条件下完整跑过 main 的 Unity 输入，才会跳过。

队列里一个已有的、不属于本 PR 的问题，记在这里备查：`~/rs-logs/queue.sh` 遇到单个 PR 时，只要它的 head 上有成功状态就认为"已检查"，哪怕之后 main 动过。现在补这个洞的是 `merge-h2.sh` 合并前的 merge check（在和当前 main 的合并上跑 `tools/check.py`，并要求 `origin/main` 没动），它不跑 Unity。这次没有改队列脚本。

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
- **少跑了测试的通过和完整通过记成同一种记录** — 第一版就是这样做的，理由是"这棵 tree 跑起来和当时的 main 一样"是这棵 tree 自己的事实。GPT-6.2-Astra 指出它在复用时不成立：换了 Editor 之后，一个只改注释的 PR 跳过回放，就会为新环境记下一条完整通过，而这个环境从来没跑过回放。现在少跑的通过用单独的 key 记录，只留作日志；"能否跳过"改由条件 6 判断，它只认完整通过。
- **用 Unity 刚编出的 `Library/ScriptAssemblies` 和 main 的 DLL 比较，省掉证明自己的编译** — main 的 DLL 没有保存在任何地方，要存就得每轮合并后再备份一套；而且那些 DLL 是 Unity 编的，带着当时 Editor 的状态。`compare_il.py` 已经能用 Unity 自己的命令行编译两边，在后台跑也不占检查的时间。

## Consequences

- **收益，按 PR 类型**（用上面 60 次的各阶段平均）：
  - IL 相同、又改了关卡输入脚本（语法现代化批次、注释和 summary 批次、改到关卡组件的 H2）：原来要跑 parity，现在少跑 Play Mode 199、回放 117、重烘 80、parity 683 秒，约 18 分钟。一次检查从约 25 分钟降到约 7 分钟。
  - IL 相同、不改关卡输入：少跑 Play Mode 190、回放 105、parity 覆盖的回放 171 秒，约 8 分钟。从约 13 分钟降到约 5 分钟。
  - 其余 PR（H3 改名、H4a 命名常量、资产和烘焙 PR、检查脚本 PR）：不变。
- **现在的收益受批量限制**：60 次里只有 1 次（983 秒）能缩短，因为 IL 相同的 PR 大多和别的 PR 排在一批。接下来的语法现代化批次，和剩下约 592 处 `missing-summary` 的注释批次，都是这类 PR。`affected.py il-candidate` 只看 PR 改了哪些文件就能告诉合并队列谁是候选（不跑证明）。队列脚本在仓库外，归另一个任务管，这里不改；把候选单独成批，或者和同类成批，收益才拿得到。
- **代价**：候选（60 次里 15 次）多跑一次约 45–85 秒的证明，和 Editor 编译抢 CPU；读答案前要等的时间通常是 0，日志里的 `Timing: IL proof` 行写明实际等了多少。临时目录约 300 MB，用完即删；只有检查被 SIGKILL 时，`$TMPDIR/rs-il-proof.*` 才会留下来。要有 main 那棵树的编译输入快照；`snapshot-main.sh` 没跑或失败时，证明找不到快照，检查跑全部，不会误跳过。
- **条件 6 会让一部分本可跳过的检查照跑**：main 的 Unity 输入要先在同样的 checks key 下完整通过过。批次成员逐个合进 main 时，中间状态没有单独测过；换 Editor、改检查脚本、换 macOS 之后，所有记录都不算；main 的最后一次合并是一次少跑的通过时，也没有记录。下一次完整检查会补上记录，所以这只是少省一次时间，不会误跳过。上面那张表没有算这一点，实际能省的次数会比表里少。
- **少跑之后不再产生的东西**：这次检查不更新 `Library/PhysicsReplay` 下的报告，也不产出 Play Mode 的结果文件；要看的人单独跑。
- **要留意的信号**：在 Edit Mode 里新加一组跑游戏运行时的慢测试，如果要它随 IL 证明一起跳过，就把它的 category 加进 `unity_test_plan.py` 的 `LAST`；不加，它照跑，不会被误跳过。证明工具（`compare_il.py`、SourceProof）一旦放宽了"相同"的定义，这里的跳过也会跟着放宽：改它们时要同时看这篇笔记。如果某次检查在 IL 相同的情况下发现过回归（出现了这条规则漏掉的输入），就要回头补条件 1。
- **和其他笔记的关系**：这篇只决定"不跑哪些组"，[本机检查提速](2026-12-07-local-check-speed.md) 那篇决定"组怎么分、按什么顺序跑、哪些结果可以复用"，两篇互相链接。parity 按关卡缩小的提案已被否决，见[按关卡重烘和比对 parity](../../rejected/process/2026-12-09-per-level-rebake-parity.md)；这篇没有重提它。

## Verification

- 复查（b27155238 之后）补的回归测试：`same_compile_config` 只在 `.rsp2` 里多一个 define、参数换了顺序或目录、编译器或环境变量不同时都判不一致（复现 Astra 的 `.rsp2` 绕过）；`compile_config_key` 随选项变、不随源文件变；在 `Popen` 内部送 TERM，证明进程照样被结束；端到端：main 的完整通过是在别的 define 下做的就不算；main 的完整通过没跑重烘和 parity、而这次 PR 选中了它们时，这两项照跑；完整通过跑过的就省掉；`LOCAL_UNITY_CHECK_FORCE=1` 写明实际跑了哪些；环境变量 `il_work` 指向的目录在检查提前失败时不会被删。
- `tools/ci/test_affected.py`：候选判断（C# 原地修改算；增删、改类型、`.meta`、资产、asmdef、包、设置、`.gitignore`、基线、检查脚本、`csc.rsp`、`Assets/` 外的 C# 都不算；证明工具和 dotnet 构建文件不算；空列表和读不懂的行不算）；`runtime_tests` 用假的 `snapshot_inputs.py`、`compare_il.py` 和快照响应文件端到端验证：相同时不跑，并且传给证明的是 main 那份快照；有差异、证明崩溃、某个程序集没说 `identical` 时都跑全部；改动在证明不比较的程序集里（复现 Astra 的 `e2dConstants.cs`：证明说相同，结果仍是跑全部），或者不在任何程序集里，都跑全部；超时会结束证明的整个进程组；向 `runtime-tests` 发 TERM 时，证明的进程也随之结束；没有快照、新增文件、证明工具被改时根本不启动证明；临时目录每次都删干净。`same_compile_config`：路径不同、选项相同算一致；多一个 `UNITY_IOS` define、或者少一个程序集都不一致。`unity_inputs_key` 能算别的 revision 的 key。
- `tools/format/SourceProof`（`self-test`）：交换特性的一个具名字段和一个具名属性的顺序时，原来的代码说 `identical`（三个新用例在旧代码上都失败），现在报出差异，固定参数覆盖 `Type`、枚举、数组、装箱对象和 null 字符串；同样的源码编两次仍然相同；而且 dump 是按 blob 读出来的顺序，没有走写原始字节的退路。
- `tools/ci/test_unity_test_plan.py`：`--same-runtime` 跳过两个回放 category，保留 `Uncategorized` 和不认识的 category；计划退回成单个请求时不跳过任何测试；`--verify` 不期望回放出现，回放跑了反而报错；命令行输出。
- `tools/ci/test_local_unity_check_editor_exit.py`：用假的 Editor、`gh`、证明工具、快照和 Editor 响应文件跑完整检查。第一次 IL 相同，但 main 没有完整通过的记录，于是跑全部，并记下这棵 tree 的完整通过；把它合进 main 后，下一个 PR 只跑 Edit Mode 和冒烟，状态以 `IL same as main` 开头，不留临时目录；同一个 head 再查时不会沿用那次少跑的通过（Astra 指出的复用漏洞）；Editor 多了一个 `UNITY_IOS` define 时跑全部；IL 不同、`LOCAL_UNITY_CHECK_FORCE=1`、PR 新增文件时也都跑全部，日志写明原因。假 Editor 的命令行现在和真的一样，项目路径后面还有 `-logFile`，checks key 才能认出它。
- 手工跑真的证明：在 12-10 的 main 上只加一行注释，28 个程序集 0 different，44 秒，`runtime-tests` 答 `no`；把一个 `0.0` 改成 `0.5`，答 `yes`，原因里带着 `Assembly-CSharp.dll` 的第一处差异（`ldc.r8`）。集成 Editor 当时的 30 个编译器调用，和 main 的快照逐项完全一致（`same-compile-config` 答 `yes`）。
- 没有在真的集成 Editor 上跑过：子代理不开 Unity。本 PR 改了检查脚本，按惯例由队列用它自己的脚本检查一次（`<pr> own`）。
