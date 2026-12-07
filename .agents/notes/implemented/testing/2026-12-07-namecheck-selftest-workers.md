# Agent Note: 名称检查自测分进程运行，并复用语法树

Status: implemented

## Problem

GitHub `Checks` 工作流里的 `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 涨到 21–28 分钟，`Repository checks` 多数撞上 30 分钟的 job 超时（#336 先把超时放到 60 分钟顶着）。本机实测（机器上同时有别的代理在跑）一次 22.8 分钟、CPU 1269 秒。

时间花在哪里：fixture 是全部游戏脚本加几个资产的拷贝，`SelfTest.Check` / `CheckClean` 每改一处就重新跑一次 `WriteLevelInitReads` 和整套 `Program.CheckAll`，约 163 个这样的用例，每个约 8 秒。逐项计时，一次 `CheckAll` 里最贵的是 `AudioOutputChecks`（约 1.7 秒，对全部游戏代码的每个成员访问做 `GetSymbolInfo`）、`LegacyAnimationChecks`（约 1.3 秒，绑定每个 `TypeSyntax`）、`StringChecks`（约 0.8 秒），其余十几项检查各自把同样约 650 个文件再解析一遍（一遍约 150 毫秒，加上首次遍历）。拷贝 fixture 只要 0.3 秒，不是瓶颈。163 个用例里 139 个改的是 `.cs` 文件，所以按"输入没变就复用某项检查的结果"缓存只能省下少数用例，而且要逐项检查证明它读了哪些文件，不划算。

## Decision

三处改动，用例一个不少，断言的消息一字不改。

**fixture 用例分到多个工作进程。** `--self-test`（不带分片）先在本进程里跑 parity 和风格用例，和以前一样，失败就直接退出；然后 `SelfTestShards.Run` 用同一个可执行文件（`dotnet NameCheck.dll` 时加上程序集路径）起 N 个 `--self-test-shard i/N` 工作进程。N 默认是处理器数，最多 8；`--self-test-workers <n>` 可以指定，1 就是原来的单进程。每个工作进程建自己的 fixture（各自的临时目录和 Git 仓库），先确认未改动的 fixture 通过，再按顺序执行 `Run` 的全部代码：用例之间的准备代码每个进程都跑，`Check` / `CheckClean` 开头的 `Mine()` 给用例按出现顺序编号，编号模 N 等于 i 的才由本进程改文件、跑检查、断言。基于 Git 基线的两组用例（`CheckPartTypeUsesAgainstBase` 和 `CheckModdingApi` 后半段的 SemVer 规则）互相依赖（后者要前者的提交）又很快，不编号，整组只在第一个工作进程里跑（`FirstWorker(group)`）。

工作进程在开始每个用例前写一行 `namecheck self-test shard started: <用例名>`；通过时为跑完的每个整组写一行 `namecheck self-test shard group: <组名>`，最后写 `namecheck self-test shard: <编号总数> <本进程跑的数> <破坏数> <无害改动数>`；其余输出原样转给父进程。父进程边跑边读两个管道（`BeginOutputReadLine` / `BeginErrorReadLine`），管道不会写满。它要求每个进程都退出码 0、各进程数到的编号总数相同、各进程跑的数加起来正好等于这个总数、`SelfTest.FirstWorkerGroups` 列出的每一组正好报告过一次（单进程运行也检查这些组），否则失败；通过时打印的那一行和以前完全一样（195 个破坏、50 个无害改动，数是各进程相加）。整组是在组的末尾才登记的，组被删掉、提前返回或没轮到时都会被发现。编号总数本身只说明各进程分到的用例加起来是全部，删掉一个 `Check` 调用它发现不了；这一点和改动前一样，要靠评审看差异。

所有工作进程共用一个期限，默认 35 分钟（原为 15 分钟；12-07 CI 上一个工作进程涨到 9–14 分钟，#361 两次被 15 分钟的期限停下却没有失败的用例，期限只用来抓挂住的进程，不能比正常但变慢的运行先到；35 分钟仍在 job 的 60 分钟之内），`--self-test-timeout <分钟>` 可以改。到期还没结束的进程被连同子进程一起杀掉，父进程报出它的分片和它最后开始的用例，并删掉它的 fixture（父进程给每个工作进程指定 fixture 目录，`NAMECHECK_SELFTEST_FIXTURE`）。`--self-test-shard` 只在父进程设置的环境变量 `NAMECHECK_SELFTEST_WORKER=1` 下才运行，手动单跑一个分片会以退出码 2 拒绝：只跑一部分用例就报通过的情况不会出现。

这样分的前提是每个用例都把 fixture 还原成用例之前的样子：一个进程跳过的用例不会影响它后面的用例。逐个用例对比 fixture 内容确认过这一点（每个用例在改动时只有它自己的文件和它自己重写的 `level-init-reads.txt` 与基线不同）。`Restorer` 原来用 `ReadAllText` / `WriteAllText`，还原后会丢掉 UTF-8 BOM；现在按字节保存和写回，每个用例看到的都是与基线逐字节相同的 fixture，不再取决于前面跑过哪些用例。

**解析过的语法树复用。** `Sources.Parse(text, options, path)` 按（路径，解析选项）记住最后一次的文本和树，文本相同就返回同一棵树。语法树不可变、不属于任何编译，同一棵树可以进多个编译；`ReplaceSyntaxTree(t, t)` 返回原编译，`CSharpParseOptions.Equals` 比较预处理符号，这两点在 Roslyn 4.12 上实测过。除 `StyleChecks`（单独运行，不在 `CheckAll` 里）和不带路径的存根之外，各项检查都改用它，所以一次 `CheckAll` 里同一个文件只解析一次，自测的每个用例只重新解析它改过的文件。

**`AudioOutputChecks` 只绑定可能出结果的成员访问。** `Collect` 的三个分支都要求成员名在 `SourceMembers` 或 `ListenerMembers` 里，所以名字不在其中的成员访问先跳过，不再调用 `GetSymbolInfo`。名字检查也挪到了 `exempt` 判断之前（两者都只决定是否跳过，没有副作用）。结果不变，自测里这一项检查从约 1.4 秒降到约 0.5 秒。

## Alternatives considered

- **按检查的输入文件缓存每项检查的结果** — 用例只改资产时，C# 检查一项都不用重跑。但 163 个用例里只有 24 个不改 `.cs`，而每项检查读哪些文件要逐项证明，漏一个就成了静默跳过的断言。
- **同一进程里用多线程并行跑用例** — 省掉每个工作进程的 JIT 和基线检查（约 10 秒）。但每个用例要有自己的 fixture，十几项检查里的静态状态（`Sources.Overlay`、计数器、缓存）都要审一遍线程安全；进程之间什么都不共享，正确性只靠"用例还原 fixture"这一条，而这一条已经验证过。
- **在各项检查内部按文件并行绑定** — 也能让真正的 `tools/check.py` 变快。但 CI 只有 4 个 vCPU，用例已经按进程并行，再在检查内部并行没有额外收益，还要改每项检查的结果收集顺序。
- **让 `CheckAll` 复用 `WriteLevelInitReads` 刚建好的 `CodeModel`** — 每个用例省约 0.3–0.5 秒。但 `CodeModel` 上有 `Check`、`Lookups` 和语义模型缓存，`ObjectDataCheck` / `LevelInitReads` 跑过之后它是否还和新建的一样，需要逐项论证；省下的不到一成，没有做。

## Consequences

- **收益**：本机（15 核 Apple Silicon，同时有别的代理负载，load average 6–12）同一份用例：改动前单进程 1370 秒（22.8 分钟，用户态 CPU 1269 秒）；改动后 `--self-test-workers 1` 838 秒（CPU 762 秒），4 个工作进程 256–276 秒（约 4.5 分钟，CPU 933–1022 秒），默认 8 个 171 秒（2.8 分钟）。GitHub 的公开仓库 `ubuntu-latest` 有 4 个 vCPU，默认就是 4 个工作进程；改动前 CI 上 21–28 分钟，与本机单进程相当，按 4 进程的比例估计 CI 上约 4–6 分钟。语法树复用和音频检查的过滤也让真正的名称检查从 CPU 33.6 秒降到 27.7 秒，输出逐字节不变。
- **代价与已知上限**：每个工作进程要几百 MB 内存，并各自付一次 JIT 和基线 `CheckAll`（约 10 秒墙钟）。工作进程失败时，父进程先打印各进程的错误再打印 `worker k of N (--self-test-shard i/N) failed`，失败消息按进程分组，不再是用例的原顺序。新加的用例如果不还原 fixture，在单进程里可能依旧通过、分进程后才失败，或者反过来；加用例时要在 cleanup 里还原它改过的一切。新加一组只能整体运行、依赖 Git 历史的用例时，像现有两组一样放进 `FirstWorker(group)` 判断，在组末尾登记，并加进 `FirstWorkerGroups`。
- 剩下的大头是 `LegacyAnimationChecks`（绑定全部游戏代码的每个类型位置，`var` 和别名使文本预筛选不安全）和 `StringChecks`。单个用例还要更快时从这两项入手。

## Verification

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 输出 `Namecheck self-test passed (195 deliberate breakages detected, 50 harmless changes accepted).`；`--self-test-workers 1` 和 `--self-test-workers 4` 结果相同。
- 临时删掉 `AudioOutputChecks.SourceMembers` 里的 `Play`、`PhysicsQueryChecks` 里的 `CheckSphere`，让 `PartTypeUses` 不报"may only shrink"，改掉 `ModdingApiChecks` 的版本消息：4 个工作进程的自测在对应的用例上全部失败（包括只在第一个工作进程里跑的两组）。
- 删掉 modding API 组末尾的登记后，4 个工作进程的自测失败：`modding API versions against a Git base ran 0 time(s), not once`。`--self-test-timeout 0.75` 时 4 个工作进程都被停下，各自报出分片和最后开始的用例，没有留下进程和 fixture。不经父进程直接运行 `--self-test-shard 0/4` 以退出码 2 拒绝。
- 改动前后的名称检查在仓库上（`tools/check.py` 的完整输出）和在加了一个触发音频、物理、旧动画、TextMesh、SendMessage、PlayerPrefs、存档目录各项问题的探针文件后，输出都逐字节相同。
