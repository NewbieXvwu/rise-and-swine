# Agent Note: 本机 Unity 检查里的"Errors occurred during domain reload."：Pipeline 服务器在重载时报错

Status: implemented

## Problem

12-07 到 12-11，本机 Unity 检查（[`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)）有五次因为一个测试失败而整轮作废，失败信息都只有 `Errors occurred during domain reload.`，没有堆栈：

- `~/rs-logs/local-check-batch-320-336-326.log`、`local-check-326.log`（12-07）：`ModLoaderSessionPlayTests.VanillaBootWithoutActiveJsonLeavesNoLoaderFoldersAndMockedInstallIdWorks`，2.4 秒。
- `local-check-batch-390-405-384.log`、`local-check-384.log`（12-09）：`ModLocalizationPlayTests.SliceTextsShowInItsProfileAndVanillaTextsOutsideIt`，批量里还有 `StaticStateResetTests.SecondPlaySessionWithoutDomainReloadStartsFresh`。
- `local-check-518.log`（12-11 02:36）：`PhysicsReplayTests.BakedLevelsMatchBytes`，跑了 609 秒后失败。

每次都要多排一整轮队列，批量里的 PR 被拆出去单独重跑。

这条信息来自 Unity Test Framework（`EnumerableTestMethodCommand.ExecuteEnumerableAndRecordExceptions`）：测试进 Play 模式前 `TestRunnerStateSerializer.SaveContext` 记下控制台的错误条数（`LogEntries.GetCountsByType`），域重载之后 `RestoreContext` 再数一次，多了就把正在跑的测试判为失败，除非测试设了 `LogAssert.ignoreFailingMessages`。重载期间无论谁记了一条错误，都算在这个测试头上。

## Decision

### 原因

12-11 那次失败时的 Editor 日志（`~/rs-logs/int-editor.log`，当时第 26444 行 `Run started` 到第 34226 行 `Run finished: 1 total, 0 passed, 1 failed`）现在已被后来的检查轮换掉，下面的摘录写这篇时抄自原文（测试里的 `PIPELINE_ACCEPT_ERROR` 也是它）。平行检查进出 Play 模式 20 次，最后一次重载里（第 34043 行起）只有一条错误：

```
Begin MonoManager ReloadAssembly
Pipeline Server stopped
System.Threading.ThreadAbortException: Thread was being aborted.
  at System.Threading.Tasks.TaskFactory`1[TResult].FromAsyncCoreLogic (...)
  ...
  at Unity.Pipeline.BasePipelineServer.HandleRequests () ... BasePipelineServer.cs:675
UnityEngine.Debug:LogError (object)
...
(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs Line: 697)
```

是 Unity 自己的 `com.unity.pipeline` 1.0.1（`unity` CLI 连的那个 HTTP 服务器，注册表包，不在仓库里）。每次域重载它先停服务器；关掉 `HttpListener` 时，挂着的 `GetContextAsync` 在线程池线程上完成，这条线程正好被域卸载中止时，`ThreadAbortException` 落进 `HandleRequests` 的 `catch (Exception ex) { Debug.LogError(ex); }`。这个循环只把 `ObjectDisposedException` 和 `HttpListenerException` 当成正常停止。同一个包里还有一种：重载开始时有 `/api/exec` 请求还在回答，响应对象被释放，`HandleExecRequest`（第 2699 行）和 `ProcessRequest`（第 869 行）各记一条错误；`int2-editor.log` 里有五对，都在脚本重编译的重载里，不在测试中。

频率：12-11 的两份日志（`int-editor.log`、`int-editor.prev.log`）共有约 200 次 `Pipeline Server stopped`，第 697 行的错误出现一次。一次检查进出 Play 模式 70 到 125 次，所以大约每几次检查就有一次轮到某个测试的重载。哪个测试中招是随机的，前两次落在 ModLoader 的 Play 测试上，只是因为它们是 Edit Mode 分组里进 Play 模式的测试。

12-07 和 12-09 的 Editor 日志已经被后来的检查轮换掉，看不到当时记的错误。12-07 那次当时归因于游戏自己的 HEAD 请求（`6a8d35385`：`MainMenu` 的网络检查在下一个测试的重载里完成，Unity 记了 `Release of invalid GC handle`），修了之后 12-09 在同一个测试程序集里又出现，所以那两次至少有一部分也可能是 Pipeline 的这个错误，没有证据确认。

### 只对这一种失败重跑一次

项目改不了 Pipeline 包（见下面的备选），所以由检查认出这一种失败，再跑一次同一个请求：

- [`unity-test-run.sh`](../../../../tools/ci/unity-test-run.sh) 的 `run_tests` 和 `run_named_test` 都经 `with_one_reload_retry` 运行：请求前用 `reload_flake.py mark` 给 Editor 日志（`RS_EDITOR_LOG`，默认 `~/rs-logs/int-editor.log`）记一个标记（设备号、inode、字节数、开头至多 4 KB 且不超过所记字节数的 SHA1），请求结束后把最终状态、日志和标记交给 [`reload_flake.py judge`](../../../../tools/ci/reload_flake.py)。它说可以，就在 stderr 打一行 `RETRY: <原因>`，列出第一次失败的测试，再发一次完全相同的请求；第二次的状态就是结果，没有第三次。它说不可以、但有测试失败于这条信息时，打一行 `Domain reload failure not retried: <原因>`，让日志里看得出这次不是已知的那一种。
- 规则是白名单：窗口里只要有一行认不出，就不重跑。`reload_flake.py` 只在下面全部成立时放行：
  - 运行 `completed`；恰好一个测试 `Failed`，信息恰好是 `Errors occurred during domain reload.`；其余结果只能是 `Passed` 或 `Skipped`（`Inconclusive`、没有状态的、别的失败都不放行）。
  - 日志还是标记时那个文件（inode 相同、不比标记短、开头没变；`editor_reset.py` 换 Editor 时把旧日志改名为 `.prev.log`，新日志的头里有新的启动时间），而且标记之后能找到这次运行自己的 `[TestResultCollector] Run started` 和其后的 `Run finished`。只读这两行之间。
  - 让测试失败的那次重载能确定。Test Framework 在每次 `RestoreContext` 里设 `HasErrorsInDomainReload`，测试体的下一步（`EnumerableTestMethodCommand.ExecuteEnumerableAndRecordExceptions` 循环开头）就判失败并结束，不会再进 Play 模式；所以这次请求只跑了这一个测试（`Skipped` 不算）时，它就是运行的最后一次重载。多个测试时日志说不清哪次重载属于谁，只有整个运行只重载一次才算确定。这次重载还必须是进 Play 模式的（紧挨在 `Begin MonoManager ReloadAssembly` 前有 `Reloading assemblies for play mode.`）。
  - 这次重载的窗口里每一行都在白名单里，并且至少有一条 Pipeline 停服务器的错误。
- 窗口按 Test Framework 源码（`com.unity.test-framework`，`Library/PackageCache` 里的那份）界定。错误数在两处取、比，两处都不打日志：测试 yield `EnterPlayMode` 时 `EditModeRunner.InvokeDelegator` → `PrepareForDomainReload` → `TestRunnerStateSerializer.SaveContext` 记下 `LogEntries.GetCountsByType` 的错误数，这在 `EnterPlayMode.Perform` 把 `isPlaying` 设为 true 之前；重载后 `TestJobRunner` 经 `EditorApplication.update` 恢复运行，遇到 `RestoreTestContextAfterDomainReload` 时 `RestoreContext` 再数一次。所以窗口取能确定包住这两点的最小范围：
  - 起点：前一次重载之后最后一行 `Serialization during ExitPlayMode:`，即上一段 Play 模式退出的末尾。`ExitPlayMode.Perform` 要等 `isPlaying` 变回 false 才往下走，`EnterPlayMode.Perform` 在还在播放时直接抛异常，所以测试 yield `EnterPlayMode`（取错误数）一定在这行之后。运行里第一次重载则从 `Run started` 起。两次重载之间找不到这行，就不放行。
  - 终点：`Run finished`。`RestoreContext` 没有自己的日志行；Pipeline 的 `[PipelineTestRunner] Reattaching result collector after domain reload` 是 `EditorApplication.delayCall` 打的，而 Editor 不在前台时 `TestJobRunner.ExecuteCallback` 先冲掉 delayCall 再执行测试步骤，它可能早于 `RestoreContext`，不能当终点。`Run finished` 一定在测试失败之后。
  - 代价：起点到 yield 之间、`RestoreContext` 到 `Run finished` 之间的行不计入 Test Framework 的错误数，但日志说不清它们的先后，一样要在白名单里。
- 白名单（`BENIGN_LINES` 等，全部整行匹配）取自 12-11 的 `int-editor.log` 里平行检查的重载窗口：
  - 重载本身打的行：`Reloading assemblies …`、`Begin MonoManager ReloadAssembly`、`Pipeline Server stopped`、`Symbol file LoadedFromMemory …`、`[MODES] …`、授权信息、`Native extension for … not found`、`Start HTTP server: port:…`、`Pipeline: Descriptor written to …`、`Scripting: successfully reloaded assembly`、`Domain Reload Profiling` 及其分项耗时、`Asset Pipeline Refresh` 及其摘要；
  - Play 模式进出：载入场景备份 `Temp/__Backupscenes/*.backup` 及其耗时、`Serialization during Enter/ExitPlayMode`、`SpriteAtlasPacking completed`；
  - 卸载无用资源的四行一组、Mono 的 `Thread 0x… may have been prematurely finalized`；
  - Test Framework 不带堆栈的 `IgnoreFailingMessages:true/false` 和 `Saving results to: …/TestResults.xml`；
  - Pipeline 的两条 `Debug.Log`（`Run started` 和 `Reattaching`），整条记录逐行核对：信息、`Debug.Log` 固定的几帧、调用处（`TestResultCollector.cs:58`、`PipelineTestRunner.cs:473`）、`(Filename: …)` 行。
- Pipeline 停服务器的错误只认三种，整条记录逐行核对，并且只在 `Pipeline Server stopped` 到 `Scripting: successfully reloaded assembly` 之间算数：
  - 第 697 行：`System.Threading.ThreadAbortException: Thread was being aborted.`，异常自身的堆栈（只许 `System.*` 和 `BasePipelineServer` 的帧），`Debug:LogError (object)` 的固定帧，`<HandleRequests>d__N:MoveNext` 调在 `BasePipelineServer.cs:697`，其后只有 `System.*` 和 `BasePipelineServer` 的帧，`(Filename: … Line: 697)`。
  - 第 2699 行：`Failed to handle /api/exec request: Cannot access a disposed object.` 加 `Object name: 'System.Net.HttpListenerResponse'.`，调在 `<HandleExecRequest>`。
  - 第 869 行：`Pipeline: unhandled error serving POST /api/exec: System.ObjectDisposedException: …` 加 `Object name` 行和异常堆栈，调在 `<ProcessRequest>`。
  - 同一个文件的别的行（如第 1906 行 `HandleTestStatusRequest failed`）、别的异常类型、出现在停服务器阶段之外的，都只是认不出的行。
- 检查的摘要（也就是贴到 PR 上的状态描述）在最前面写 `<n> request(s) retried once after Unity's pipeline reload error`，测试名放在最后（`retried: <测试名>`），免得被 140 字符截掉。批量检查里 `passed in batch with #… : <摘要>` 放不下时，状态描述改成 `<重跑说明>; passed in batch with #…`（`batch_description`）。重跑过的请求第二次仍失败时，贴出的失败描述以 `Failed again after one retry for Unity's pipeline reload error:` 开头；第二次请求没有跑完（`not started`、`timed out` 或 Editor 退出）时以 `The retry for Unity's pipeline reload error did not finish:` 开头（`retried_failure`）。
- 第二个集成 worktree（#518 的 `LOCAL_UNITY_CHECK_PARTNER`，慢的物理回放和平行检查在那里跑）跑的是同一个 `local-unity-check.sh --part`，同样 source `unity-test-run.sh`，所以它的每个请求也经过 `with_one_reload_retry`，判断读它自己 Editor 的日志：`start_partner` 把 `RS_EDITOR_LOG` 设成 `editor_reset.editor_log(<第二个 worktree>)`，即 `int2-editor.log`。那一半通过时，结果行（`passed`）末尾多两列：重跑的请求数和测试名；主检查的 `join_partner` 把它们加进自己的 `reload_retries`、`reload_retried`，状态描述照样以重跑说明开头。不加这两列，那边的重跑在贴出的状态里就看不见了。那一半失败时，失败信息在那边已经过 `test_failed`（带 `Failed again after one retry …` 或 `The retry … did not finish:` 前缀），主检查贴出时只在后面加 `(in the second worktree)`。第二次请求没跑完不算测试失败（`test_failure` 只在测试真的跑完并失败时设），那一半按 #518 的规则回到这边再跑。
- `reload_flake.py` 和其它检查脚本一样算进 `affected.py` 的 `unity`、`level-parity` 规则和 `checks_key`；改它的 PR 要用自己的副本跑一次检查（`local-unity-check.sh` 开头的说明）。

## Alternatives considered

- **修 Pipeline 包**（把包嵌进 `Packages/`，让 `HandleRequests` 和 `HandleExecRequest` 在服务器停止时把 `ThreadAbortException`、`ObjectDisposedException` 当正常退出）——这才是根治，改动只有几行。但这是 Unity 的第三方包，AGENTS.md 不许改第三方代码；嵌入之后每次包更新都要手工合并，忘了就悄悄退回原样。应该报给 Unity，修好的版本出来后升级并删掉这里的重跑。
- **在项目里抢在 Pipeline 之前停服务器**（Editor 代码挂 `AssemblyReloadEvents.beforeAssemblyReload`，用反射关掉 `BasePipelineServer` 的 `HttpListener` 并等 accept 循环结束）——能让竞态不再发生。但要靠包的私有字段名和两个回调的先后顺序，包一更新就可能悄悄失效，而且这正是 AGENTS.md 要避免的"名字即数据"；只为测试工具的竞态往游戏工程里加这种代码不值得。
- **不经 HTTP 轮询，直接读 `Temp/pipeline_test_status.json`**——检查每 10 秒问一次 `test status`，读文件就不会有请求在重载时还没回答完。但它只能消掉 2699/869 那一种；12-11 这次是第 697 行，关监听器时 accept 回调被中止，和有没有请求无关。CLI 还会对状态文件做解析和字段改名（`StatusFileReader.Parse`、`CamelCaseResults`），自己读就要复制这段逻辑，而不开 Unity 验证不了。
- **测试里设 `LogAssert.ignoreFailingMessages`**——所有测试都不再因重载里的错误失败，包括游戏自己真的出错的时候。等于关掉这项检查。
- **只要信息是 `Errors occurred during domain reload.` 就重跑**——最简单，不用读日志。但这条信息也会来自游戏自己的错误：12-07 那次至少当时找到的原因是测试留下的 HEAD 请求，那是真问题，偶发的真问题重跑一次多半会过，就被掩盖了。按日志认出 Pipeline 的错误，才能只放过这一种。
- **数重载：只要"只有 Pipeline 错误的重载"不少于失败的测试就放行**（本 PR 第一版）——不用知道哪次重载是谁的。但 DeepSeek 审查时用构造的日志指出会放过真问题：测试 A 自己的重载里游戏记了错误，A 失败；同一请求里测试 B 的重载只有 Pipeline 的错误，B 设了 `ignoreFailingMessages` 照样通过；计数够了就重跑，A 的错误若是偶发，检查就变绿。按测试归属重载才对，日志给不出归属时只能不放行。
- **黑名单：认出错误才拦，其余当噪音**（本 PR 第二版）——托管错误看堆栈里有没有 `Debug:LogError`、`LogException` 等帧，原生错误看行里有没有 error、exception、assert、fail 之类的词；范围从上一次重载结束算到 `Reattaching`。DeepSeek 第二次审查用构造日志指出它漏的形状：`Debug.LogErrorFormat`、`Debug.LogFormat(LogType.Error, …)` 的帧不在列表里；`LogOption.NoStacktrace` 的错误只有一行信息；不含那些词的原生行（`Stack overflow.`、`Out of memory.`、`Unable to load DLL …`、`The referenced script on this Behaviour is missing!`）；只要来源是 `BasePipelineServer.cs` 就当成停服务器，第 1906 行 `HandleTestStatusRequest` 的空引用也算。黑名单补不完，每漏一种就会掩盖一次真问题，所以改成白名单。同一次审查还指出 `Reattaching` 未必晚于 `RestoreContext`，终点因此改成 `Run finished`。
- **把 `Curl error 35: Cert verify failed …` 列入白名单**——它是游戏网络检查在这台机器上的固定输出，平行检查里很常见，审查认为它在 `SaveContext` 之前，所以应该放过。但它紧跟在 Play 模式退出之后，正落在窗口起点和测试 yield 之间，日志里没有任何一行能证明它在取错误数之前；它也是游戏自己打的错误，放进白名单就等于同意游戏的错误可以被重跑掩盖。不放：代价是平行检查中招时，约三分之一的情形照样不重跑（见 Consequences）。
- **只诊断、不重跑**——白名单若几乎从不放行，重跑就只是摆设，留下诊断行（`Domain reload failure not retried: …`）即可。但对 12-11 日志的模拟里，平行检查约三分之二的重载窗口能放行，而它正是最贵的请求（约 10 分钟），所以保留重跑。
- **让测试自己在日志里打记号**（测试程序集里加 `[assembly: TestRunCallback]`，`TestStarted` 时 `Debug.Log` 测试全名）——这样就能把每次重载归到测试上，Edit Mode 分组里 ModLoader 那几个 Play 测试的偶发失败也能重跑。但要改 Unity 侧代码、在 Unity 里验证，每个测试多一条带堆栈的日志；先用只认确定情形的规则，等 Edit Mode 分组真的再因为这个失败再加。
- **整轮检查重跑**（合并队列像对退出码 4 那样把 PR 放回队首）——不用改检查脚本。但一轮检查要 20 分钟以上，带平行检查时更久；而且队列看不到失败的原因，同样会放过别的失败。

## Consequences

- **收益**：单测试请求（平行检查、重烘焙）里，Pipeline 在测试最后一次重载时记的错误，只要窗口里没有别的东西，就不再让整轮检查作废，只多跑这一个请求（平行检查约 10 分钟）。重跑会在检查日志和状态描述里写明，不是悄悄发生；重跑后仍失败、或重跑没发出去，也会在失败描述里写明。白名单的错误方向是安全的：Unity、Pipeline 或游戏多打了一行没见过的东西，只会让它不重跑，不会误放。
- **代价与已知上限**：
  - 对 12-11 日志的模拟：两份 `int-editor` 日志里单测试运行共有 28 次重载，把每次当成失败的最后一次重载、窗口算到它的 `Reattaching` 为止，18 次整窗都在白名单里，10 次被窗口里的 `Curl error 35`（紧跟在上一段 Play 模式退出之后）拦下。`Reattaching` 到 `Run finished` 那段尾巴在真失败时是什么样，没有日志可看（12-11 02:36 那份已轮换）；尾巴里若有白名单外的行，也会拦下。
  - Edit Mode 分组一次跑几百个测试、重载十几次，说不清哪次重载属于谁，一律不重跑；12-07、12-09 那两次（ModLoader 的 Play 测试）落在那里时照样整轮失败。多个测试只重载一次的请求理论上能放行，但窗口从 `Run started` 起，包住其它测试的全部输出，实际上几乎不会。
  - 重跑时第一次的结果不再计入（只在 stderr 里打出失败的测试），平行检查一类的长测试重跑一次就多 10 分钟。
  - 白名单和三种错误的写法绑定 Unity 6.7 的 Editor 日志格式和 `com.unity.pipeline` 1.0.1 的源码行号。升级任一方后格式变了，`reload_flake.py` 认不出，退回"不重跑"；需要时用新的日志重新取白名单。
  - 检查之外（维护者自己在 Editor 里跑测试、GitHub 上的 Linux 工作流）没有这层重跑，照样会偶尔碰到。
  - 升级 `com.unity.pipeline` 后，看它是否还在 `HandleRequests` 等处对停止时的异常 `Debug.LogError`；修好了就删掉 `with_one_reload_retry` 和 `reload_flake.py`。

## Verification

- `python3 -I -m unittest discover -s tools/ci -p test_reload_flake.py`：日志片段是 12-11 `int-editor.log` 里平行检查（第 33402 到 45594 行，那次通过）和 `int2-editor.log` 里 `/api/exec` 错误的原文，存在 [`test_reload_flake.log`](../../../../tools/ci/test_reload_flake.log)（只改了家目录和授权号），按平行检查的样子拼成 Play 会话；第 697 行那条用上面的摘录。放行：Pipeline 错误在最后一次重载、更早的会话退出后有 `Curl error`；`/api/exec` 的两条；只重载一次的运行；多个测试只重载一次；`Skipped` 不算测试。不放行：审查的四种形状（`LogErrorFormat`、NoStacktrace 的一行、五种原生行、第 1906 行的错误），各放在重载里 Pipeline 错误前后、退出与重载之间、重载之后到运行结束，都拦下；原生行紧挨在 Pipeline 异常前；最后一次退出后的 `Curl error`；游戏错误；别的异常类型或别的行号；停服务器阶段之外的 Pipeline 错误；Pipeline 错误只在更早的重载里；最后一次重载不是进 Play 模式；两次重载之间没有退出；没有重载；多个测试多次重载；旁边有 `Inconclusive`、没有状态或别的失败；两个测试同样失败；别的失败信息；运行没完成；没有 `Run started`/`Run finished`；上一个请求的日志；换过的日志（改名后新建、原地重写、变短、请求时没有日志）；标记只读到所记的字节数；命令行参数。
- `python3 -I -m unittest discover -s tools/ci -p test_unity_test_run.py`：用替身 `unity` 跑 `run_named_test` 和 `run_tests`，验证放行时恰好请求两次、同一个请求、第二次的结果是最终结果，第二次再失败也不跑第三次、失败描述以 `Failed again after one retry` 开头；第二次请求没跑完时以 `The retry … did not finish` 开头；不放行时只请求一次（包括审查指出的两测试两重载）。
- `python3 -I -m unittest discover -s tools/ci -p test_local_unity_check_editor_exit.py`：`test_a_request_the_second_worktree_retried_is_named_in_the_status` 让第二个 worktree 的物理回放请求第一次带着 Pipeline 的重载错误失败，第二次通过：那边请求了两次，这边一次没跑，贴出的成功状态以 `1 request(s) retried once after Unity's pipeline reload error` 开头（去掉 `join_partner` 的那几行，它就失败）。
- `python3 -I -m unittest discover -s tools/ci -p test_local_unity_check.py`：`batch_description` 在 140 字符内总留着重跑说明。
- 对真实日志的模拟（上面 Consequences 的 28 次重载）用的是 `reload_flake.failed_reload_window` 的起点规则和 `reload_flake.scan`，脚本不入库。12-11 02:36 那次失败的日志已经被轮换掉，没法对它整段判断。
- 第三轮审查补充：被跳过（`Skipped`）的测试也算进"跑了几个测试"——`[UnityTest]` 可以先进入 Play 模式再 `Assert.Ignore`，那次重载属于它而不是失败的测试，所以只要结果多于一个且重载多于一次就不重跑。仍未处理的已知边角：超时的测试在同一次重载里遇到 pipeline 报错时会报成重载错误（测试框架先查重载错误再查超时），会被重跑一次；以空行或与白名单逐字相同的无堆栈错误也无法区分。两者都要求 pipeline 报错恰好落在同一窗口，且重跑仍失败的会照样失败。
