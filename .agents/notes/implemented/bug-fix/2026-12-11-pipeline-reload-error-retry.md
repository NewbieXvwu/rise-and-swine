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

12-11 那次的 Editor 日志还在（`~/rs-logs/int-editor.log`，第 26444 行 `Run started` 到第 34226 行 `Run finished: 1 total, 0 passed, 1 failed`）。平行检查进出 Play 模式 20 次，最后一次重载里（第 34043 行起）只有一条错误：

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

是 Unity 自己的 `com.unity.pipeline` 1.0.1（`unity` CLI 连的那个 HTTP 服务器，注册表包，不在仓库里）。每次域重载它先停服务器；关掉 `HttpListener` 时，挂着的 `GetContextAsync` 在线程池线程上完成，这条线程正好被域卸载中止时，`ThreadAbortException` 落进 `HandleRequests` 的 `catch (Exception ex) { Debug.LogError(ex); }`。这个循环只把 `ObjectDisposedException` 和 `HttpListenerException` 当成正常停止。同一个包里还有一种：重载开始时有 `/api/exec` 请求还在回答，响应对象被释放，`HandleExecRequest`（第 2699 行）和 `ProcessRequest`（第 869 行）各记一条错误；两份日志里各有一次，都在检查开头的重编译里，不在测试中。

频率：12-11 的两份日志（`int-editor.log`、`int-editor.prev.log`）共有约 200 次 `Pipeline Server stopped`，第 697 行的错误出现一次。一次检查进出 Play 模式 70 到 125 次，所以大约每几次检查就有一次轮到某个测试的重载。哪个测试中招是随机的，前两次落在 ModLoader 的 Play 测试上，只是因为它们是 Edit Mode 分组里进 Play 模式的测试。

12-07 和 12-09 的 Editor 日志已经被后来的检查轮换掉，看不到当时记的错误。12-07 那次当时归因于游戏自己的 HEAD 请求（`6a8d35385`：`MainMenu` 的网络检查在下一个测试的重载里完成，Unity 记了 `Release of invalid GC handle`），修了之后 12-09 在同一个测试程序集里又出现，所以那两次至少有一部分也可能是 Pipeline 的这个错误，没有证据确认。

### 只对这一种失败重跑一次

项目改不了 Pipeline 包（见下面的备选），所以由检查认出这一种失败，再跑一次同一个请求：

- [`unity-test-run.sh`](../../../../tools/ci/unity-test-run.sh) 的 `run_tests` 和 `run_named_test` 都经 `with_one_reload_retry` 运行：请求前用 `reload_flake.py mark` 给 Editor 日志（`RS_EDITOR_LOG`，默认 `~/rs-logs/int-editor.log`）记一个标记（设备号、inode、字节数、开头 4 KB 的 SHA1），请求结束后把最终状态、日志和标记交给 [`reload_flake.py judge`](../../../../tools/ci/reload_flake.py)。它说可以，就在 stderr 打一行 `RETRY: <原因>`，列出第一次失败的测试，再发一次完全相同的请求；第二次的状态就是结果，没有第三次。它说不可以、但有测试失败于这条信息时，打一行 `Domain reload failure not retried: <原因>`，让日志里看得出这次不是已知的那一种。
- `reload_flake.py` 只在下面全部成立时放行：
  - 运行 `completed`，恰好一个测试失败，且失败信息恰好是 `Errors occurred during domain reload.`。两个测试都这样失败时不放行：日志说不清哪次重载是谁的。
  - 日志还是标记时那个文件（inode 相同、不比标记短、开头 4 KB 没变；`editor_reset.py` 换 Editor 时把旧日志改名为 `.prev.log`，新日志的头里有新的启动时间），而且标记之后能找到这次运行自己的 `[TestResultCollector] Run started` 和其后的 `Run finished`。只读这两行之间：标记在请求之前，上一个请求收尾时的重载可能还记在标记之后，不能算进来。
  - 失败测试的重载能确定是哪几次。日志里没有"现在在跑哪个测试"的记号：Pipeline 的 `TestStarted` 什么也不记，结果里只有时长没有起止时刻，批处理日志的行也没有时间戳。所以只认两种确定的情形：这次请求只跑了这一个测试（`Skipped` 的不算），它的重载就是全部重载；或者整个请求只重载过一次域，那只能是失败的测试进 Play 模式那一次。其余情形（多个测试、多次重载）一律不放行，不猜。
  - 这些重载里 `BasePipelineServer.cs` 记过错误，此外没有任何像错误的东西：没有别的托管错误（堆栈里有 `UnityEngine.Debug:LogError`、`LogException`、`LogAssertion`、`Debug:Assert`、`Logger:LogError`、`DebugLogHandler:Internal_LogException` 或 `StackTraceUtility:ExtractStringFromExceptionInternal`），也没有别的行含 error、exception、assert、fail、fatal、crash、abort、invalid、panic、corrupt、leak、SIGSEGV、SIGABRT 之类的词（不分大小写）。原生错误（如 `Release of invalid GC handle`、`Curl error`）在日志里没有托管堆栈，只能靠这些词认出来；宁可错拦。只放过两种固定的行：域重载的分项耗时（`\t\t\tLogAssemblyErrors (12ms)`）和 Test Framework 的 `IgnoreFailingMessages:true/false`。Pipeline 那条错误本身只算到它的异常文本为止：紧挨在前面的一行原生错误不会被当成它的一部分。
- 一次重载的范围：从上一次重载结束（或这次运行开始）起，到 Pipeline 打出 `[PipelineTestRunner] Reattaching result collector after domain reload` 为止。起点往前放，是因为 Test Framework 在测试 yield `EnterPlayMode` 时就记下错误数（`SaveContext`），比 Unity 打出 `Reloading assemblies for play mode.` 早；终点取 `Reattaching`，是认为测试状态在那之前已经恢复（`RestoreContext`），这一点没有在源码里确认先后，只是 12-11 那次 Pipeline 的错误落在这之前。一次重载开始了（`Begin MonoManager ReloadAssembly`）却没等到 `Reattaching` 就开始了下一次，或者到运行结束也没等到，就不放行，而且它的范围止于下一次重载开始，不会吞掉后面的错误。
- 检查的摘要（也就是贴到 PR 上的状态描述）在最前面写 `<n> request(s) retried once after Unity's pipeline reload error`，测试名放在最后（`retried: <测试名>`），免得被 140 字符截掉。批量检查里 `passed in batch with #… : <摘要>` 放不下时，状态描述改成 `<重跑说明>; passed in batch with #…`（`batch_description`）。重跑过的请求第二次仍失败时，贴出的失败描述以 `Failed again after one retry for Unity's pipeline reload error:` 开头（`retried_failure`）。
- `reload_flake.py` 和其它检查脚本一样算进 `affected.py` 的 `unity`、`level-parity` 规则和 `checks_key`；改它的 PR 要用自己的副本跑一次检查（`local-unity-check.sh` 开头的说明）。

## Alternatives considered

- **修 Pipeline 包**（把包嵌进 `Packages/`，让 `HandleRequests` 和 `HandleExecRequest` 在服务器停止时把 `ThreadAbortException`、`ObjectDisposedException` 当正常退出）——这才是根治，改动只有几行。但这是 Unity 的第三方包，AGENTS.md 不许改第三方代码；嵌入之后每次包更新都要手工合并，忘了就悄悄退回原样。应该报给 Unity，修好的版本出来后升级并删掉这里的重跑。
- **在项目里抢在 Pipeline 之前停服务器**（Editor 代码挂 `AssemblyReloadEvents.beforeAssemblyReload`，用反射关掉 `BasePipelineServer` 的 `HttpListener` 并等 accept 循环结束）——能让竞态不再发生。但要靠包的私有字段名和两个回调的先后顺序，包一更新就可能悄悄失效，而且这正是 AGENTS.md 要避免的"名字即数据"；只为测试工具的竞态往游戏工程里加这种代码不值得。
- **不经 HTTP 轮询，直接读 `Temp/pipeline_test_status.json`**——检查每 10 秒问一次 `test status`，读文件就不会有请求在重载时还没回答完。但它只能消掉 2699/869 那一种；12-11 这次是第 697 行，关监听器时 accept 回调被中止，和有没有请求无关。CLI 还会对状态文件做解析和字段改名（`StatusFileReader.Parse`、`CamelCaseResults`），自己读就要复制这段逻辑，而不开 Unity 验证不了。
- **测试里设 `LogAssert.ignoreFailingMessages`**——所有测试都不再因重载里的错误失败，包括游戏自己真的出错的时候。等于关掉这项检查。
- **只要信息是 `Errors occurred during domain reload.` 就重跑**——最简单，不用读日志。但这条信息也会来自游戏自己的错误：12-07 那次至少当时找到的原因是测试留下的 HEAD 请求，那是真问题，偶发的真问题重跑一次多半会过，就被掩盖了。按日志认出 Pipeline 的错误，才能只放过这一种。
- **数重载：只要"只有 Pipeline 错误的重载"不少于失败的测试就放行**（本 PR 第一版）——不用知道哪次重载是谁的。但 DeepSeek 审查时用构造的日志指出会放过真问题：测试 A 自己的重载里游戏记了错误，A 失败；同一请求里测试 B 的重载只有 Pipeline 的错误，B 设了 `ignoreFailingMessages` 照样通过；计数够了就重跑，A 的错误若是偶发，检查就变绿。按测试归属重载才对，日志给不出归属时只能不放行。
- **让测试自己在日志里打记号**（测试程序集里加 `[assembly: TestRunCallback]`，`TestStarted` 时 `Debug.Log` 测试全名）——这样就能把每次重载归到测试上，Edit Mode 分组里 ModLoader 那几个 Play 测试的偶发失败也能重跑。但要改 Unity 侧代码、在 Unity 里验证，每个测试多一条带堆栈的日志；先用只认确定情形的规则，等 Edit Mode 分组真的再因为这个失败再加。
- **整轮检查重跑**（合并队列像对退出码 4 那样把 PR 放回队首）——不用改检查脚本。但一轮检查要 20 分钟以上，带平行检查时更久；而且队列看不到失败的原因，同样会放过别的失败。

## Consequences

- **收益**：在单测试请求（如 12-11 的平行检查）和只重载一次域的请求里，Pipeline 在重载时记的错误不再让整轮检查作废，只多跑这一个请求（平行检查约 10 分钟）。重跑会在检查日志和状态描述里写明，不是悄悄发生；重跑后仍失败也会在失败描述里写明。
- **代价与已知上限**：
  - 重跑时第一次的结果不再计入（只在 stderr 里打出失败的测试），平行检查一类的长测试重跑一次就多 10 分钟。
  - 只有单测试请求（重烘焙、平行检查）和只重载一次域的请求能重跑。Edit Mode 分组一次跑几百个测试、重载十几次，日志说不清哪次重载属于谁，所以 12-07、12-09 那两次（ModLoader 的 Play 测试）落在那里时照样整轮失败，和这个 PR 之前一样。
  - 认错误靠关键词，宁可错拦：12-11 的两份日志里，平行检查一类的请求在重载之间偶尔有 `Curl error 35: Cert verify failed`（游戏的网络检查）。它落在失败测试的某次重载范围里时就不重跑。原生错误若没有这些词、或者用 `LogOption.NoStacktrace` 记的错误，看不出来；这种情形还要正好和 Pipeline 的错误落在同一个测试的重载里才会被放过一次，确定性的真问题第二次照样失败。
  - 判断依赖 Editor 日志的格式、Pipeline 打出的 `Run started`、`Run finished` 和 `Reattaching` 这几行。Unity 或 Pipeline 改了这些文字，`reload_flake.py` 就认不出，退回"不重跑"，检查照旧失败，不会误放。
  - 检查之外（维护者自己在 Editor 里跑测试、GitHub 上的 Linux 工作流）没有这层重跑，照样会偶尔碰到。
  - 升级 `com.unity.pipeline` 后，看它是否还在 `HandleRequests` 等处对停止时的异常 `Debug.LogError`；修好了就删掉 `with_one_reload_retry` 和 `reload_flake.py`。

## Verification

- `python3 -I -m unittest discover -s tools/ci -p test_reload_flake.py`：日志片段取自 12-11 的 `int-editor.log`，覆盖放行（12-11 的情形、只重载一次的多测试请求、`Skipped` 不算测试、重载之后的测试错误、`IgnoreFailingMessages` 和分项耗时行）和每一种不放行：审查指出的两种情形（A 的重载有游戏错误、B 的重载只有 Pipeline 错误；上一个请求收尾的重载记在标记之后），同一次重载里的原生错误（单独一行，或紧挨在 Pipeline 的异常文本前），重载之前到上次重载结束之间的错误，没结束的重载，没有 `Run started`/`Run finished`，两个测试同样失败，换过的日志（改名后新建、原地重写、变短、请求时没有日志），以及别的失败信息、运行没完成、命令行参数。
- `python3 -I -m unittest discover -s tools/ci -p test_unity_test_run.py`：用替身 `unity` 跑 `run_named_test` 和 `run_tests`，验证放行时恰好请求两次、同一个请求、第二次的结果是最终结果，第二次再失败也不跑第三次、失败描述以 `Failed again after one retry` 开头；不放行时只请求一次（包括审查指出的两测试两重载）。
- `python3 -I -m unittest discover -s tools/ci -p test_local_unity_check.py`：`batch_description` 在 140 字符内总留着重跑说明。
- 对真实日志（`~/rs-logs/int-editor.prev.log`，12-11 03:27）：把第 29734 行那次 4 个测试、17 次重载的运行当作一个测试以这条信息失败来判断，单测试时因第 31041、31542 行的 `Curl error` 不放行，4 个测试时因说不清归属不放行。12-11 02:36 那次失败的日志已经被轮换掉，没法对它重跑判断。
