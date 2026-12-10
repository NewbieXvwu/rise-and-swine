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

- [`unity-test-run.sh`](../../../../tools/ci/unity-test-run.sh) 的 `run_tests` 和 `run_named_test` 都经 `with_one_reload_retry` 运行：请求前记下 Editor 日志（`RS_EDITOR_LOG`，默认 `~/rs-logs/int-editor.log`）的字节数，请求结束后把最终状态和这段日志交给 [`reload_flake.py`](../../../../tools/ci/reload_flake.py)。它说可以，就在 stderr 打一行 `RETRY: <原因>`，列出第一次失败的测试，再发一次完全相同的请求；第二次的状态就是结果，没有第三次。它说不可以、但有测试失败于这条信息时，打一行 `Domain reload failure not retried: <原因>`，让日志里看得出这次不是已知的那一种。
- `reload_flake.py` 只在两条都成立时放行：运行 `completed`，失败的测试全部、且恰好以 `Errors occurred during domain reload.` 失败；这段日志里，"只有 `com.unity.pipeline` 记了托管错误、别处一条也没有"的域重载至少和这样失败的测试一样多（一次重载最多害一个测试）。
- 日志按 batchmode Editor 日志的格式读：一次重载从 `Reloading assemblies…` / `Begin MonoManager ReloadAssembly` 开始，到 Pipeline 打出 `[PipelineTestRunner] Reattaching result collector after domain reload` 为止（测试状态在那之前已经恢复）；没有这一行就到下一次重载或日志末尾。一条日志以 `(Filename: <文件> Line: <行>)` 结束，堆栈里有 `UnityEngine.Debug:LogError`、`LogException`、`LogAssertion`、`DebugLogHandler:Internal_LogException` 或 `StackTraceUtility:ExtractStringFromExceptionInternal` 的才算错误，文件路径含 `/com.unity.pipeline@` 的算 Pipeline 的。
- 别的重载里有游戏的错误不妨碍重跑：ModLoader 的 Play 测试故意让游戏在进 Play 模式时记错误，并为此设了 `ignoreFailingMessages`；日志不说哪次重载属于哪个测试，所以只要求"给失败测试记账的那几次重载"是干净的。
- 检查的摘要（也就是贴到 PR 上的状态描述）在 Play Mode 测试数之后写明 `<n> request(s) run twice after Unity's pipeline reload error (<测试名>)`，放在前面，免得被 140 字符截掉。
- `reload_flake.py` 和其它检查脚本一样算进 `affected.py` 的 `unity`、`level-parity` 规则和 `checks_key`；改它的 PR 要用自己的副本跑一次检查（`local-unity-check.sh` 开头的说明）。

## Alternatives considered

- **修 Pipeline 包**（把包嵌进 `Packages/`，让 `HandleRequests` 和 `HandleExecRequest` 在服务器停止时把 `ThreadAbortException`、`ObjectDisposedException` 当正常退出）——这才是根治，改动只有几行。但这是 Unity 的第三方包，AGENTS.md 不许改第三方代码；嵌入之后每次包更新都要手工合并，忘了就悄悄退回原样。应该报给 Unity，修好的版本出来后升级并删掉这里的重跑。
- **在项目里抢在 Pipeline 之前停服务器**（Editor 代码挂 `AssemblyReloadEvents.beforeAssemblyReload`，用反射关掉 `BasePipelineServer` 的 `HttpListener` 并等 accept 循环结束）——能让竞态不再发生。但要靠包的私有字段名和两个回调的先后顺序，包一更新就可能悄悄失效，而且这正是 AGENTS.md 要避免的"名字即数据"；只为测试工具的竞态往游戏工程里加这种代码不值得。
- **不经 HTTP 轮询，直接读 `Temp/pipeline_test_status.json`**——检查每 10 秒问一次 `test status`，读文件就不会有请求在重载时还没回答完。但它只能消掉 2699/869 那一种；12-11 这次是第 697 行，关监听器时 accept 回调被中止，和有没有请求无关。CLI 还会对状态文件做解析和字段改名（`StatusFileReader.Parse`、`CamelCaseResults`），自己读就要复制这段逻辑，而不开 Unity 验证不了。
- **测试里设 `LogAssert.ignoreFailingMessages`**——所有测试都不再因重载里的错误失败，包括游戏自己真的出错的时候。等于关掉这项检查。
- **只要信息是 `Errors occurred during domain reload.` 就重跑**——最简单，不用读日志。但这条信息也会来自游戏自己的错误：12-07 那次至少当时找到的原因是测试留下的 HEAD 请求，那是真问题，偶发的真问题重跑一次多半会过，就被掩盖了。按日志认出 Pipeline 的错误，才能只放过这一种。
- **整轮检查重跑**（合并队列像对退出码 4 那样把 PR 放回队首）——不用改检查脚本。但一轮检查要 20 分钟以上，带平行检查时更久；而且队列看不到失败的原因，同样会放过别的失败。

## Consequences

- **收益**：Pipeline 在重载时记的错误不再让整轮检查作废，只多跑一个分组（Edit Mode 分组几分钟，平行检查约 10 分钟）。重跑会在检查日志和状态描述里写明，不是悄悄发生。
- **代价与已知上限**：
  - 重跑时第一次的结果不再计入（只在 stderr 里打出失败的测试），平行检查一类的长测试重跑一次就多 10 分钟。
  - 原生错误（如 `Release of invalid GC handle`）在日志里没有托管堆栈，`reload_flake.py` 看不见：它和 Pipeline 的错误落在同一次重载里时会被放过一次；落在别的重载里时，只有 Pipeline 错误的重载数仍不少于失败测试数才放行。这种巧合要求同一次运行里 Pipeline 也正好出错，概率很低；确定性的真问题第二次照样失败。
  - 判断依赖 Editor 日志的格式和 Pipeline 打出的 `Reattaching` 那一行。Unity 或 Pipeline 改了这些文字，`reload_flake.py` 就认不出，退回"不重跑"，检查照旧失败，不会误放。
  - 检查之外（维护者自己在 Editor 里跑测试、GitHub 上的 Linux 工作流）没有这层重跑，照样会偶尔碰到。
  - 升级 `com.unity.pipeline` 后，看它是否还在 `HandleRequests` 等处对停止时的异常 `Debug.LogError`；修好了就删掉 `with_one_reload_retry` 和 `reload_flake.py`。

## Verification

- `python3 -I -m unittest discover -s tools/ci -p test_reload_flake.py`：日志片段取自 12-11 的 `int-editor.log`，覆盖放行（12-11 的情形、多个失败各有一次重载）和每一种不放行（同一次重载里还有游戏的错误、请求之前的 Pipeline 错误、Pipeline 只记了普通日志、错误在重载结束之后、别的失败信息、运行没完成、日志比偏移短、命令行参数和缺文件）。
- `python3 -I -m unittest discover -s tools/ci -p test_unity_test_run.py`：用替身 `unity` 跑 `run_named_test` 和 `run_tests`，验证放行时恰好请求两次、同一个请求、第二次的结果是最终结果，第二次再失败也不跑第三次，不放行时只请求一次。
- 对真实日志：`python3 -I tools/ci/reload_flake.py ~/rs-logs/int-editor.log <第 26444 行开头的字节偏移> <12-11 的失败状态>` 退出 0，指出 `BasePipelineServer.cs:697 (log line 34078)`（日志轮换后就没有这份了）。
