# Agent Note: 不开 Unity 的秒级编译检查

Status: implemented

## Problem

子代理不能开 Unity（见 [多模型分工](2026-11-29-agent-roles-and-review.md)），它们改的 C# 第一次见到编译器，是本机队列里的 [`local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)（约 10 分钟）或 Linux CI（约 30 分钟）。2026-12-04 有一个只差一个标识符的编译错误（`CS0103 'Ids'`，在 `#if !UNITY_EDITOR` 的玩家构建分支里）白白耗掉一整轮 CI。需要一个子代理一分钟内就能自己跑、不用 Unity 的编译检查。

## Decision

[`tools/ci/compile-check.py`](../../../../tools/ci/compile-check.py) 复用常驻集成 Editor 已经算好的编译命令行。Unity 每次编译都把每个程序集的 csc 参数写成 `Library/Bee/artifacts/<dag>/<程序集>.rsp`（引用、宏、语言版本、分析器和源生成器、源文件列表）。脚本：

- 用 `git worktree list` 找名为 `rise-and-swine-int` 的 worktree（`--project` 可覆盖），取最新的 Editor 配置 rsp（含 `-define:UNITY_EDITOR`）；源文件在 `Assets/` 下的程序集就是第一方程序集。没有 rsp 时退出码 2。
- 按 Unity 的规则重新给调用者的检出分配源文件：最近的 `.asmdef`/`.asmref` 目录优先，否则 `Assets/` 顶层的 `Plugins`、`Standard Assets`、`Pro Standard Assets` 归 firstpass，路径里有 `Editor` 文件夹归 `-Editor`；跳过 `.` 开头、`~` 结尾和 `cvs`。在集成 worktree 上，这套规则算出的 22 个程序集源文件列表与 Unity 的 rsp 逐个文件一致。
- 第一方程序集之间的引用取自调用者检出的 `.asmdef`（按 JSON 解析）：`references` 里的程序集名和 `GUID:<guid>` 两种写法都认，GUID 经同目录的 `.meta` 解析；旧 rsp 里少的第一方引用也补上。2026-12-06 [#326](https://github.com/NewbieXvwu/rise-and-swine/pull/326) 给四个测试 asmdef 加 `RiseAndSwine.ModLoader` 引用后，旧命令行缺它，报了 4 个假 `CS0234`。第一方引用改指本次运行的输出，按依赖顺序编译，互不依赖的并行；依赖失败的程序集跳过并说明，**never** 拿集成 worktree 的旧 DLL 顶上（那样报的错不真实）。其余相对路径（`Library/PackageCache`、`Library/Bee`）从集成 worktree 读，`Assets/` 路径指调用者的检出。Unity 的 `UnityAdditionalFile.txt`（项目根路径）复制到临时目录并改成调用者的根。
- 用该 rsp 里 Unity.app 自带的 `DotNetSdk/dotnet exec …/Roslyn/bincore/csc.dll /nostdlib /noconfig`，与 Bee 的命令一致；不加 `/shared`，不留编译服务器进程。输出写到 `/private/tmp/rs-compile-check-<pid>/`，结束即删。集成 worktree 只读，**never** 写。
- 第二遍编 macOS IL2CPP 玩家配置。Unity 只在构建玩家时写玩家 rsp，集成 Library 里那份（`200000P.dag`，Mono，11-30）已经过时，没有 `RiseAndSwine.Modding`。所以玩家 rsp 从新鲜的 Editor rsp 推出：拿 Assembly-CSharp 的 Editor 与玩家 rsp 之差（宏、引擎引用、分析器、包程序集换成玩家编译的那份）套到每个运行时程序集上，再把 `ENABLE_MONO` 换成 `ENABLE_IL2CPP`、`Variations/mono/Managed` 换成 `Variations/il2cpp/Managed`。哪些程序集进玩家，按 asmdef 的 `includePlatforms`/`excludePlatforms`（`macOSStandalone`）和 `defineConstraints` 判，测试程序集因此不进。没有玩家 rsp 时跳过这一遍并提示。
- 玩家再按构建脚本加的每组宏各编一遍，配置名如 `player+RS_PLAYER_REPLAY`。2026-12-06 [#278](https://github.com/NewbieXvwu/rise-and-swine/pull/278) 让 `PhysicsReplay.cs`（`#if UNITY_EDITOR || RS_PLAYER_REPLAY`）引用了只在 Editor 编译的 `LevelSourceComparison`，回放玩家（`MacReplayBuild`，`extraScriptingDefines = { "RS_PLAYER_REPLAY" }`）从此编不过；默认的检查只编不带这个宏的玩家，`--define` 要人记得加，所以没发现。现在宏组来自 `tools/namecheck/expected/player-defines.txt`：名字检查器（`PlayerBuildDefines.cs`，Roslyn，读 `Assets` 下每个 `new BuildPlayerOptions { ... }` 的所有 `#if` 分支）记下每个构建的 `extraScriptingDefines`，`options` 含 `BuildOptions.Development` 时加 `DEVELOPMENT_BUILD`；读不出来的写法（宏是变量、在初始化器外赋值、`options` 不是 `BuildOptions` 成员用 `|` 连起来、调 `PlayerSettings.SetScriptingDefineSymbols`）都报问题。`tools/check.py` 保证快照与构建脚本一致，`compile-check.py` 只读快照，不用自己解析 C#。`--define` 改为再加一个玩家配置。
- 只打印错误（`路径:行:列: error CSxxxx: 消息 (程序集, 配置)`，路径相对调用者的检出，两种配置都报的同一错误合并成一行），`--warnings` 才打印警告；有错误退出码 1。

- **Editor rsp 取自 main 的编译输入快照（2026-12-09）**：集成 worktree 并不总在 main 上。持编辑器锁的会话可能把它切到自己的分支，比如 I3 作者停在 `ca028efda`（早于 #348），那里 Unity 还没编过 `RiseAndSwine.ThirdParty.E2d` 和 `MentalTools`，所有子代理的检查都报 `e2dTerrain` 找不到。现在 Editor rsp 先取 `tools/format/snapshot_inputs.py` 的快照：HEAD 第一父历史上第一个 Assets、Packages、ProjectSettings 三棵树有快照的提交（通常是 `~/rs-logs/snapshot-main.sh` 给 origin/main 做的那份），引用和分析器都是快照里的副本，编译器用 manifest 记下的那个 Unity。没有快照、快照缺调用者检出里的某个第一方程序集，或者给了 `--project` 时，才读活的集成 worktree。第一行打印用的是哪一份。快照只留玩家 rsp 的宏，所以玩家配置的模板仍是活 worktree 里完整的玩家 rsp；它只贡献引擎层面的差别（玩家宏、引擎和包的引用、分析器），第一方程序集仍来自快照的 Editor rsp 和调用者的 `.asmdef`，不受活 worktree 停在哪个提交影响。快照 rsp 里 Bee 输出是绝对路径的副本（`files/project/Library/Bee/...`），也按第一方程序集换成本次的输出；分析器的附加文件里写的项目根换成调用者的检出。

AGENTS.md 要求子代理在每次推送 C# 改动前跑它。它不进 `tools/check.py`：`check.py` 必须在没装 Unity 的 Linux CI 上照跑。

## Alternatives considered

- **子代理自己开 batch Editor 编译** — 结果最权威；但每个 worktree 的 `Library` 超过 10 GB、首次导入十几分钟，AGENTS.md 也禁止子代理随意开 Unity。
- **手写一个 `.csproj` 用 `dotnet build`** — 不依赖 Bee 的内部文件布局；但要自己维护上百个引用、宏和分析器清单，Unity 升级或包变动就悄悄漂移。rsp 是 Unity 自己生成的，每次集成检查都会刷新。
- **直接用集成 Library 里的玩家 rsp** — 最省事；但它只在构建玩家时更新，现在那份缺 `RiseAndSwine.Modding`，Assembly-CSharp 会编不过。从 Editor rsp 推导只依赖"Editor 与玩家差在哪"，这部分只随 Unity 版本和平台设置变。
- **在 `compile-check.py` 旁手写一份宏清单** — 最简单；但构建脚本改了宏没人记得改清单，和 `--define` 一样靠人记。
- **`compile-check.py` 自己用正则读构建脚本** — 不用经过名字检查器；但正则会匹配注释和字符串、看不懂 `#if`，违反 AGENTS.md 的检查要按结构解析。
- **始终读活的集成 worktree，等它回到 main** — 不用碰快照；但谁在持锁、切到哪个提交不由子代理控制，一个长会话（I3）停在旧提交上就让所有人的检查报假错，子代理只能等或误修。
- **把玩家 rsp 也做进快照** — 快照就完全不依赖活 worktree 了；但 `snapshot_inputs.py` 的格式由 `compare_il.py` 和开着的 #406 共用，那里只读玩家宏，而 Unity 只在构建玩家时写玩家 rsp。玩家模板只提供随 Unity 版本和平台设置变化的部分，和集成 worktree 停在哪个提交无关，所以先不改快照格式。
- **依赖失败时拿集成 worktree 的旧输出继续编下游** — 一次能多报几个程序集的错；但下游对着旧接口编译，报出的错可能根本不存在，子代理会去修假问题。

## Consequences

- **收益**：在 main 上一次完整检查（Editor 22 个程序集 + 玩家 3 个）约 4–5 秒。用临时 worktree 验证过：玩家分支里的 `Ids` 只在 player 配置报 `CS0103`；新建文件、`Editor/` 文件夹下的新文件、`RiseAndSwine.Messages` 里的错误都能报出，下游被跳过并说明。
- **代价与已知上限**：沿用集成 worktree 的包引用、asmdef 约束、ProjectSettings 宏和 `csc.rsp`，改这些的 PR 在这里按旧设置编译（第一方程序集之间的引用例外，见上）；新程序集在 Unity 编译过一次之前只打印 `NOT CHECKED`；不覆盖 iOS 专属代码（`UNITY_IOS`）；Mono 后端的玩家（截图用的 `CaptureBuild`、回放的 Mono2x/CoreCLR）和 Linux 玩家（SimHost）也按 macOS IL2CPP 编，第一方代码里没有只在它们下才编的分支（没有 `UNITY_STANDALONE_LINUX`，`ENABLE_IL2CPP` 只出现在 `&&` 条件里）、IL 后处理（ILPP）和 Unity 在导入时生成的代码；集成 worktree 正在检查别的 PR 时，rsp 反映的是那次合并的状态。Unity 版本升级或 Bee 的 rsp 格式变了，要重访这个脚本。这些都由每个 PR 仍然要过的 `local-unity-tests` 兜底。

## Verification

`python3 -I tools/ci/compile-check.py --verbose` 在 main 上打印 `no errors; 25 of 25 assembly compiles (editor, player)`（2026-12-06 起 `31 of 31 ... (editor, player, player+DEVELOPMENT_BUILD, player+RS_PLAYER_REPLAY)`；把 `PhysicsReplay.cs` 换回修复前的版本，不加参数就报 `CS0246 'LevelSourceComparison' (Assembly-CSharp, player+RS_PLAYER_REPLAY)`）；`--project` 指向没有 `Library/Bee` 的目录时退出码 2。在 #326 的 head 上，修复前那份脚本报 4 个 `CS0234`，修复后打印 `no errors`。
