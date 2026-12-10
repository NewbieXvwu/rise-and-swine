# Agent Note: 名称检查自测分进程运行，复用语法树，并只绑定可能出结果的代码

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

**一个用例只跑一遍检查。** 用例改动之后，原来先由 `WriteLevelInitReads` 单独建一次 `CodeModel`、跑 `ObjectDataCheck` 和 `LevelInitReads` 重写 fixture 的 `level-init-reads.txt`，再由 `CheckAll` 把这三步原样重做一遍、和刚写的快照比较。同一份代码算两遍、比较的又是刚由它写出的快照，这个比较不可能报出问题。现在 `CheckAll(..., regenerateLevelInitReads: true)` 只对这一个快照按 `--update-snapshots` 的方式写出、不比较，其余检查照常；基线、`CheckClean` 和不针对初始化读取的 `Check` 都这样调用，针对它的 `Check`（期望消息里有 `level-init-reads:`）仍然比较已提交的快照，和以前一样。快照只有 `LevelInitReads` 读，它在 `CheckAll` 里排在 `CodeModel`、`ObjectDataCheck` 之后，所以写的时机提前到同一遍里不影响别的检查。

**`LegacyAnimationChecks` 只绑定拼出 `Animation` 的文件。** 这项检查对每个文件的每个 `TypeSyntax`（包括表达式里的每个标识符）调用 `GetTypeInfo`，要绑定全部方法体，一次约 1.3 秒，是单个用例里最贵的一项；而全部 670 个游戏文件里只有十来个出现 `Animation` 这个标识符。一个名字的类型是 `UnityEngine.Animation`，只有两条来路：本文件里拼出 `Animation` 的类型引用（别名的目标也要拼出它），或者声明类型涉及它的符号。C# 里字段、属性、参数、返回值、基类的类型都写在声明里，没有推断，所以只要方法体（块、表达式体、初始化器）以外的每个 `Animation` 都不指向 `UnityEngine.Animation`，别的文件能叫出名字的符号就都不涉及这个类型，不拼出 `Animation` 的文件里也就没有这个类型的名字。`FilesToBind` 在这个前提下只绑定拼出它的文件。是否拼出按每个文件每个标识符 token 的 `ValueText` 判断，不按文件文本预筛：`\U00000041nimation`、`@Animation` 也是这个名字（GPT 复审时用 `\U` 转义的全局别名举出了文本预筛漏掉的反例）；方法体以外的 `Animation`，声明出来的名字（`SpriteAnimation` 里的嵌套类 `Animation`、名为 `Animation` 的属性）跳过，其余的单独绑定那一个名字（只绑签名，不绑方法体），指向 `UnityEngine.Animation` 或者绑定不出来时，退回到绑定全部文件，和原来一样。别名由此覆盖：using 别名（全局的或本文件的）的目标总在方法体以外，任何文件里有一个指向这个类型的别名，就绑定全部文件。`GetComponent("Animation")` 的字符串计数是纯语法遍历，仍然每个文件都做。

**`SymbolSets` 按文本缓存。** `PhysicsQueryChecks.SymbolSets(text)` 为了找出 `#if` 用到的符号，每次都把文件不带缓存地重新解析一遍；物理、音频、玩家构建宏、反射、modding API、PartType 各项检查都对同一批文件调用它，一次 `CheckAll` 里同一个文件被这样解析好几次。现在按文件文本记住结果，同一文本只解析一次，自测的每个用例只重新算它改过的文件。

**工作进程不用后台 GC。** `NameCheck.csproj` 设 `ConcurrentGarbageCollection=false`。Roslyn 分配很多，4 个工作进程各占一个核时，后台 GC 线程要和别的工作进程抢核；关掉后同一份检查跑 6 遍，CPU 少约一成（本机反复测，墙钟噪声大，CPU 时间稳定）。对输出没有影响。

**`AudioOutputChecks` 只绑定可能出结果的成员访问。** `Collect` 的三个分支都要求成员名在 `SourceMembers` 或 `ListenerMembers` 里，所以名字不在其中的成员访问先跳过，不再调用 `GetSymbolInfo`。名字检查也挪到了 `exempt` 判断之前（两者都只决定是否跳过，没有副作用）。结果不变，自测里这一项检查从约 1.4 秒降到约 0.5 秒。

**CI 上分四个 job 并行（12-09）。** 4 个工作进程之后，`Repository checks` 仍要 19–28 分钟（12-09 的 8 次运行：自测这一步 13.0–22.8 分钟，`tools/check.py` 3.7–4.7 分钟，其余不到 1 分钟），合并队列要等它。GitHub 的 runner 只有 4 个 vCPU，同一个 job 里再加工作进程没有用，所以把工作进程分到四个 job：`--self-test --self-test-part k/4 --self-test-workers 4 --self-test-report <文件>` 只启动 16 个工作进程里编号模 4 等于 k 的那 4 个（`SelfTestShards.RunPart`），本进程里跑的 parity、风格用例只在第 0 部分跑。每个部分在它的工作进程全部通过后写一份报告：`part k 4 16`、本进程的破坏数和无害改动数、每个工作进程的 `worker <编号> <用例总数> <跑了几个> <破坏> <无害>`、跑过的整组。最后一个 job（名字是合并队列等的 `Repository checks`）下载四份报告，`--self-test-combine` 做的检查和单机 `Run` 对它的工作进程做的一样，只是从报告里读（两者共用 `SelfTestShards.Verify`）：每个部分正好一份、拆法和工作进程总数一致，16 个工作进程每个正好报告一次，用例总数都相同且跑过的加起来正好是总数，`FirstWorkerGroups` 的每组正好一次。工具检查（`tools/check.py`、格式工具自测、actionlint）在另一个 job 里同时跑；先由一个小 job 用 `affected.py` 选出要跑的检查，四个部分在不需要自测时整个跳过。最后的 job 只有在工具 job 成功、自测要么不需要（四个部分都是 skipped）要么全部成功且报告对得上时才成功。报告以固定的名字上传、`overwrite: true`：重跑某个部分（失败或取消之后）替换它上一次的报告，没重跑的部分的报告来自同一个提交（DeepSeek 审 #479 时指出，不覆盖的话"重跑全部"会因为同名工件失败）。`--self-test-part` 必须同时给 `--self-test-workers`：各部分按同一个工作进程总数分用例，不能各自按 runner 的处理器数决定。自测里新加了 12 个用例（`CheckPartReports`，第 0 部分和单机运行都跑）：完整的一组报告通过、合计数正确；少一个部分、同一部分两份、拆法不同、工作进程总数不同、少一个或多一个工作进程、少跑一个用例、用例总数不一致、少一组或一组两次、多一行不认识的、头两行顺序不对，都被拒绝。

## Alternatives considered

- **按检查的输入文件缓存每项检查的结果** — 用例只改资产时，C# 检查一项都不用重跑。但 163 个用例里只有 24 个不改 `.cs`，而每项检查读哪些文件要逐项证明，漏一个就成了静默跳过的断言。
- **同一进程里用多线程并行跑用例** — 省掉每个工作进程的 JIT 和基线检查（约 10 秒）。但每个用例要有自己的 fixture，十几项检查里的静态状态（`Sources.Overlay`、计数器、缓存）都要审一遍线程安全；进程之间什么都不共享，正确性只靠"用例还原 fixture"这一条，而这一条已经验证过。
- **用 `Compilation.ReplaceSyntaxTree` 在用例之间复用基线编译** — 只换掉改动的树，省掉重建编译。但语法树已经由 `Sources.Parse` 跨用例复用，重建一个编译本身很便宜；贵的是绑定方法体，而绑定结果挂在语义模型上，换了树就是新编译，每个方法体都要重新绑定。基准里同一份 fixture 反复跑、树全部命中缓存，`LegacyAnimationChecks` 每遍仍要约 1.3 秒，说明省不下来。
- **按实测成本给工作进程分用例** — 用例按编号轮流分，12-07 逐用例计时，4 个工作进程的用例总时间相差不到 2%（改动前 207–211 秒，改动后 131–134 秒），没有可省的。
- **在 `LegacyAnimationChecks` 里按语法跳过不可能是 `Animation` 的节点**（比如被调用的方法名） — 每个节点的 `GetTypeInfo` 也有开销。但在只有几个 Unity 存根类型的编译里，错误恢复时一个被"调用"的名字可能绑定到同名字段，它的类型是什么要看 Roslyn 的实现，证明不了不变；按文件跳过的论证只用到 C# 的声明规则。
- **再调别的运行时参数**（`GCgen0size`、关分层编译、关 PGO） — 本机测不出稳定差别，只保留关后台 GC。
- **在各项检查内部按文件并行绑定** — 也能让真正的 `tools/check.py` 变快。但 CI 只有 4 个 vCPU，用例已经按进程并行，再在检查内部并行没有额外收益，还要改每项检查的结果收集顺序。
- **让 `CheckAll` 复用 `WriteLevelInitReads` 刚建好的 `CodeModel`** — 每个用例省约 0.3–0.5 秒。但 `CodeModel` 上有 `Check`、`Lookups` 和语义模型缓存，`ObjectDataCheck` / `LevelInitReads` 跑过之后它是否还和新建的一样，需要逐项论证；省下的不到一成，没有做。

- **CI 上用更大的 runner** — 不改代码。但公开仓库的免费 runner 只有 4 个 vCPU，更大的 runner 要付费。
- **四个部分各自判断，不汇总** — 少一个 job、不用传报告。但"每个用例正好跑一次"只有把所有工作进程的数加在一起才能证明：一个部分的工作进程编号或用例总数和别的部分不一致时，各部分自己都看不出来。
- **在汇总 job 里用 Python 重写汇总逻辑** — 省掉汇总 job 里约一分钟的构建。但同一套判断就有了两份实现，单机的 `Run` 和 CI 的汇总可能慢慢不一致。

## Consequences

- **收益**：本机（15 核 Apple Silicon，同时有别的代理负载，load average 6–12）同一份用例：改动前单进程 1370 秒（22.8 分钟，用户态 CPU 1269 秒）；改动后 `--self-test-workers 1` 838 秒（CPU 762 秒），4 个工作进程 256–276 秒（约 4.5 分钟，CPU 933–1022 秒），默认 8 个 171 秒（2.8 分钟）。GitHub 的公开仓库 `ubuntu-latest` 有 4 个 vCPU，默认就是 4 个工作进程；改动前 CI 上 21–28 分钟，与本机单进程相当，按 4 进程的比例估计 CI 上约 4–6 分钟，实际是 7.7–14.4 分钟（同一份代码在不同 runner 上差近一倍，没有随提交变慢的趋势），12-07 的 #361 因此两次撞上当时 15 分钟的期限。语法树复用和音频检查的过滤也让真正的名称检查从 CPU 33.6 秒降到 27.7 秒，输出逐字节不变。
- **代价与已知上限**：每个工作进程要几百 MB 内存，并各自付一次 JIT 和基线 `CheckAll`（约 10 秒墙钟）。工作进程失败时，父进程先打印各进程的错误再打印 `worker k of N (--self-test-shard i/N) failed`，失败消息按进程分组，不再是用例的原顺序。新加的用例如果不还原 fixture，在单进程里可能依旧通过、分进程后才失败，或者反过来；加用例时要在 cleanup 里还原它改过的一切。新加一组只能整体运行、依赖 Git 历史的用例时，像现有两组一样放进 `FirstWorker(group)` 判断，在组末尾登记，并加进 `FirstWorkerGroups`。
- **12-07 的第二轮收益**：一遍 `CheckAll` 加原来的快照重写从约 4.6 秒降到约 1.8–2.9 秒。本机 4 个工作进程跑完整自测，改动前 223 秒（CPU 877 秒），改动后 114 秒（CPU 434 秒）；按 CI 改动前 8–14 分钟的比例，CI 上约 4–7 分钟。真正的名称检查（`tools/check.py` 里那一遍）在仓库上从 21.4 秒降到 17.0 秒，输出逐字节不变。
- `LegacyAnimationChecks` 的快路径依赖"方法体以外没有指向 `UnityEngine.Animation` 的 `Animation`"。哪天游戏代码又在字段、签名、基类或别名里用到它，这项检查就退回到绑定全部文件，每个用例多约 1 秒，结果不变。它的论证依赖 C# 声明类型都写出来这一条；如果以后的 C# 版本允许推断字段或返回类型，要重新审视。新加的五个用例守住它：只在方法体里用到的仍被数到；另一个文件的字段和全局别名把类型带进一个不拼出 `Animation` 的文件，那个文件仍被数到；用 `\U` 转义拼出的全局别名和本文件别名（两个文件的文本里都没有 `Animation` 和 `\u`）仍被数到。去掉退回逻辑时字段和全局别名两个用例失败，让快路径什么都不绑定时第一个失败，换回按文本预筛时两个转义用例失败；main 的全绑定实现五个都通过。
- 剩下的大头是 `StringChecks`（约 0.4 秒，主要在存档键的绑定：主循环和包装方法的调用）、`CodeModel.Load`、`LevelInitReads`、`YamlChecks`，各 0.2 秒左右。单个用例还要更快时从 `StringChecks` 入手。

- **12-09 分 job 之后**：本机（15 核，负载 10–28）两个部分各 3 个工作进程同时跑，482 和 511 秒；CI 上每个部分跑四分之一的用例，预计自测从 13–23 分钟降到约 5–7 分钟，加上汇总 job 约一分钟的构建，`Repository checks` 按最慢的部分算约 8–10 分钟（原来 19–28 分钟）。代价是每次需要自测的运行多用 5 个 runner（选检查、四个部分、汇总）。最后显示的破坏数和无害改动数随工作进程总数变：每个工作进程都跑的准备代码里有 2 个破坏和 1 个无害改动各自计数（6 个工作进程 307/66，8 个 311/68，单机 `--self-test-workers 6` 与两部分共 6 个工作进程的结果相同），这是原有的计数方式，不影响"每个编号用例正好跑一次"的检查；比较两次运行的数字时要用相同的工作进程总数。

## Verification

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 输出 `Namecheck self-test passed (195 deliberate breakages detected, 50 harmless changes accepted).`；`--self-test-workers 1` 和 `--self-test-workers 4` 结果相同。
- 临时删掉 `AudioOutputChecks.SourceMembers` 里的 `Play`、`PhysicsQueryChecks` 里的 `CheckSphere`，让 `PartTypeUses` 不报"may only shrink"，改掉 `ModdingApiChecks` 的版本消息：4 个工作进程的自测在对应的用例上全部失败（包括只在第一个工作进程里跑的两组）。
- 删掉 modding API 组末尾的登记后，4 个工作进程的自测失败：`modding API versions against a Git base ran 0 time(s), not once`。`--self-test-timeout 0.75` 时 4 个工作进程都被停下，各自报出分片和最后开始的用例，没有留下进程和 fixture。不经父进程直接运行 `--self-test-shard 0/4` 以退出码 2 拒绝。
- 第二轮：改动前后各跑一次完整自测（4 个工作进程），临时让每个用例把 `CheckAll` 返回的问题列表写到文件里：原有 182 个用例的问题列表逐行相同（只有 fixture 临时目录名不同），4 个基线都为空；新加的用例各自只报出期望的消息。改动后的自测输出 `Namecheck self-test passed (231 deliberate breakages detected, 55 harmless changes accepted).`（多出的 5 个是新用例）。复审修复只去掉了文本预筛，原先绑定的文件现在仍然绑定，所以原有用例的结论不变；这 231 个用例在修复后和换上 main 的 `LegacyAnimationChecks` 时都通过。
- 改动前后的名称检查在仓库上（`tools/check.py` 的完整输出）和在加了一个触发音频、物理、旧动画、TextMesh、SendMessage、PlayerPrefs、存档目录各项问题的探针文件后，输出都逐字节相同。
- 12-09 分部分：`--self-test-part 0/2` 和 `1/2`（各 `--self-test-workers 3`）同时跑都通过，`--self-test-combine` 两份报告输出 `Namecheck self-test passed (307 deliberate breakages detected, 66 harmless changes accepted).`，与单机 `--self-test --self-test-workers 6` 的输出相同；只给一份报告、删掉一个工作进程那一行、不给报告时都被拒绝（退出码 1、1、2）。
