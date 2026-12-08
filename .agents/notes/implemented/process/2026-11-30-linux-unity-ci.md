# Agent Note: 合并到 main 时的 Linux + Unity CI

Status: implemented

## Problem

GOAL.md §5.1 要求合并到 main（改动涉及代码或资产时）和手动触发时，跑完整测试、构建 Windows/Linux/Android/Web，并跑一个只报告的 Unity 7.0 金丝雀任务。macOS runner 稀缺，Unity Personal 许可证同一时间最多两台设备：所有者的 Mac 一台，CI 一台。

## 更新（2026-12-02）：每天一次 + 手动，iOS 暂停

下面 Decision 里"push 到 main 时运行"已被这一节取代，其余（许可证组、两层并发组、任务内容）不变。

- 原因：CI 里所有 Unity 任务共用一个许可证名额，每次合并到 main 都要串行跑 Linux Unity（约 1 小时，加金丝雀）、macOS Release 和 iOS Release，合计占用名额 3–4 小时。合并一密，手动触发的任务就要排几个小时。PR 的编译、EditMode、PlayMode 和严格回放已经由所有者 Mac 上的本机检查（`local-unity-tests`）逐个把关，合并后的 CI 每次再跑一遍，主要是延迟，不是额外把关。
- **Linux Unity** 和 **macOS Release** 改为每天 17:23 UTC 定时运行，加手动触发；去掉 push 触发。定时运行先由 `changes` 任务调用 `.github/scripts/unity-inputs-changed.sh`：它找这个工作流在 main 上最近一次结束（成功或失败）的运行，比较那次提交到当前 main 之间 Unity 输入路径有没有改动，没有改动就跳过所有 Unity 任务（不激活许可证）。被跳过的运行也算"结束"，因为那次提交的 Unity 输入和再前一次真正构建时相同。手动运行总是执行。
- **iOS Release** 暂停：只保留手动触发，去掉跟在 macOS Release 后面的 `workflow_run` 触发。所有者目前没有在用 iOS 版本，等开发任务都做完、开始调试移动端适配时，把文件顶部注释里的触发器加回来即可，发布逻辑原样保留。
- 代价：发布包最多比 main 落后一天；Linux 基线、其他平台构建和 Unity 7.0 金丝雀最多一天验证一次。急需时手动触发。
- 未采用：只把发布改为每天、Linux Unity 仍随合并运行——排队大约只减一半；只在打 tag 时运行——Linux 基线和金丝雀可能好几天不验证。

## 更新（2026-12-02）：手动运行只做需要的部分

定时运行没有 `inputs`，仍执行全部任务。`workflow_dispatch` 新增三个输入，手动运行只做需要的部分，避免为了验证一个小改动占用共享的 Unity 许可证一小时以上：

- `tests`（布尔，默认 `true`）：运行 Edit Mode、Play Mode 和严格物理回放；`false` 时跳过这三步。
- `players`（字符串，默认 `all`）：要构建的播放器，逗号分隔的 `linux`、`windows`、`android`、`web`，或 `none`。工作流里现有的播放器只有这四个；`none` 不构建任何播放器。
- `canary`（布尔，手动默认 `false`）：运行 Unity 7.0 金丝雀。定时运行没有输入，条件用 `github.event_name != 'workflow_dispatch'` 回退为运行。

```sh
gh workflow run linux-unity.yml --ref <branch> -f tests=false -f players=web -f canary=false
```

实现只用任务/步骤的 `if:` 条件：`tests` 为假时跳过 Edit Mode、Play Mode 和严格回放；`players` 在四个构建步骤上按 `contains` 匹配；只构建非 Linux 播放器时，“导入并打包 Linux 资源包”也跳过（每个播放器构建自己会打包资源包）；`players=none` 且 `tests=false` 时整个 6.7 任务跳过，不激活许可证。金丝雀任务的 `needs` 仍指向 6.7 任务，`!cancelled()` 让它在 6.7 任务被跳过时也能单独运行。归还步骤的 `if: always()` 不变：只要任务运行过，激活之后无论跳过多少步都会归还；任务整体跳过时没有激活，也不需要归还。

## Decision

- `.github/workflows/linux-unity.yml` 在 push 到 main 且改动 `Assets/`、`Packages/`、`ProjectSettings/`、`.github/` 时运行，也可手动触发；不设定时任务。用 GitHub 托管的 `ubuntu-24.04` runner，脚本是 `.github/scripts/unity-linux.sh`。
- 激活和归还沿用 `unity-macos.sh` 的做法（同一组 secrets，账号 + 密码走 `Unity.Licensing.Client --activate-all --include-personal`，归还走 `--return-ulf`，找不到 ulf 时 `--deactivate-all`）。两个脚本都在激活**之前**写下激活方式，所有工作流的归还步骤都是 `if: always()`：激活中途失败、任务被取消或超时，归还都会执行；没尝试过激活时归还直接退出。归还没有得到 Unity 确认时，归还步骤失败（任务变红），提示到 id.unity.com 手动归还名额。不做跨运行的状态记录：Unity 服务器自己执行名额上限，名额被占住时下一次激活会失败，而不是超额。
- **一个任务做完 6.7 的全部工作**：安装 Editor 和 `linux-il2cpp windows-mono android webgl` 模块 → 激活 → 导入并为 Linux 打包资源包 → EditMode → PlayMode（除物理回放外）→ 严格物理回放 → Linux、Windows、Android、Web 四个播放器 → 归还 → 打包上传产物。定时运行激活成功后每一步都跑（`!cancelled()`），一个测试或平台失败不会挡住其余平台；手动运行按下面的输入跳过步骤。各步有自己的 `timeout-minutes`，任务总超时 330 分钟，低于 GitHub 的 6 小时上限，这样超时也能执行归还。
- **金丝雀是第二个任务**，`needs` 第一个任务、`if: !cancelled()`（手动运行时默认关闭，见下面的更新）、`continue-on-error: true`：在新 runner 上用 Unity CLI 找最新的 7.0 beta（没有就 alpha），只装 Editor，自己激活和归还；把 `git archive HEAD` 解到 runner 临时目录里的副本上打开、编译、用 7.0 打包 Linux 资源包放进 `StreamingAssets`（同 6.7 任务的 `stage-bundles`，进 Play 模式启动游戏的测试要读启动资源包）、跑除物理回放外的 Edit Mode 测试（严格基线按 Unity 版本分开，7.0 没有），上传日志。副本随 runner 销毁，7.0 写出的东西不可能回到仓库。
- **两层并发组**：
  - **许可证组**：每个用到 Unity 的任务（macOS Release 和 iOS Release 的构建任务、Linux Unity 的两个任务）在任务级别加入 `unity-license`，`queue: max`、`cancel-in-progress: false`。所有 Unity 任务严格串行，CI 任何时刻最多占一台设备。
  - **工作流组** `${{ github.workflow }}-${{ github.ref }}`，三个工作流都用 `cancel-in-progress: false` 和默认的单个等待位：main 上新的 push 只替换同一工作流还在等待的运行，中间提交不单独发布或测试；正在跑的运行从不被取消，合并再密也能出结果。手动取消的构建靠 `if: always()` 归还许可证。
  - iOS Release 的工作流组按上游结果区分：上游 macOS Release 没有成功时（这次运行什么都不构建），组名带上运行编号，自成一组，不会替换一个等待中、会构建的 iOS 运行。

## 并发组的排队语义

- GitHub 默认（`queue: single`）一个组里只保留一个等待中的运行或任务，新来的会把它取消，而且不分来自哪个工作流。三个工作流共用许可证组时，这会让例如 Linux 任务顶掉一个等待中的 macOS 发布。
- `queue: max`（GitHub 2026 年 5 月起支持，任务级别也可用）让最多 100 个任务按**到达顺序**等待，超出的才被取消。许可证组必须排队、不能互相替换；"新提交替换旧的等待运行"恰好是默认单等待位的语义，所以放在另一层（工作流组）。
- 工作流组和许可证组名字不同，不会出现子任务等父工作流持有的锁。
- 一次 push 同时触发 macOS Release 和 Linux Unity，iOS Release 要等 macOS Release 结束后才到达，所以 iOS 会排在 Linux 后面（多等约一小时）。
- macOS 发布运行没有成功时，它触发的 iOS 运行的构建任务按条件跳过；它的工作流组是 `iOS Release-not-built-<run_id>`，不碰其他 iOS 运行。
- 并发组只在 CI 内部串行。所有者本机的 Editor 是第二台设备；如果本机同时开着两个 Editor 会话、或者 CI 归还失败，名额会被占满。本 PR 合并之前，main 上的发布工作流还不在许可证组里，分支上的测试运行可能和它们重叠（试运行时发生过：首次运行和 main 的 macOS/iOS 发布重叠时激活照样成功，Unity 当时没有拒绝）。合并时 main 上不能有正在跑或排队的 macOS/iOS 发布：旧版本的运行不在新组里。
- 仓库固定的 actionlint 1.7.12 还不认识 `queue`（rhysd/actionlint#657），`checks.yml` 只忽略这一条诊断。

## 平台与测试细节

- Windows 用 **Mono**：Linux 主机的 6.7 没有 Windows IL2CPP 模块，Windows IL2CPP 需要 Windows 主机和 Visual Studio 编译器。Linux x64、Android arm64（调试签名 APK，`com.newbiexvwu.riseandswine`）、Web 用 IL2CPP。Web 打开 `decompressionFallback`，产物在普通静态文件服务器上也能跑。
- 构建脚本在 `Assets/Editor/`：`LinuxPlayerBuild`、`WindowsPlayerBuild`、`AndroidPlayerBuild`、`WebPlayerBuild`，和 Mac/iOS 一样只在自己的构建目标激活时编译（`#if UNITY_STANDALONE_LINUX` 等），共用 `ReleaseBuildSteps.StageAssetBundles` 和新增的 `ReleaseBuildSteps.BuildPlayer`。这些脚本只在 CI 的临时检出里改 PlayerSettings，不还原。
- 严格物理回放（`PhysicsReplayTests.Strict`，一个自己进入 Play 模式的 Edit Mode 测试）在 Linux 上按 `<平台>-<架构>.<cpu>.strict.json` 选基线（`PhysicsReplay.cs`），例如 `tools/physics-replay/baselines/linuxeditor-x64.intel-xeon-6975p-c.strict.json`，有基线的 CPU 和 macOS 一样强制比较，Unity 版本不同也让任务失败；runner 的 CPU 没有自己的基线时，报告要和某一份 Linux 基线完全一致才通过，否则失败并上传候选报告（见 `.agents/notes/implemented/testing/2026-12-01-linux-replay-cpu-baselines.md`）。Intel 基线来自两次独立的 CI 录制（运行 46415839048 和 46432843369，全战役 698 条），两次结果逐条相同（只有耗时不同）。每次运行都把自己的报告作为 `physics-replay-linuxeditor-x64` 产物上传，升级 Unity 或有意改变物理后，审核这份报告再提交为新基线。
- 测试按程序集选，不用 `-testFilter` 排除：Test Framework 的正则只要祖先节点（程序集、fixture）匹配就选中整棵子树，负向前瞻排除不了。脚本从 asmdef 解析测试程序集：`includePlatforms` 只有 `Editor` 的是 Edit Mode（除物理回放外一次跑完），其余是 Play Mode，每个程序集单独一次 Editor 运行、单独一个 Play 会话，和 `tools/ci/local-unity-check.sh` 一致；物理回放单独一步。
- 导入缓存只存 Linux 目标，在 Linux 播放器构建后、切换到其他目标前保存，范围和 macOS 发布一样。

## Alternatives considered

- **自托管的常驻 Linux runner** — 一次登录永久激活，最稳；但所有者没有现成机器，托管 runner 上逐次激活/归还在 macOS 发布上已经稳定运行。
- **全部留在本机跑** — 不占 CI；但其他平台构建和 7.0 金丝雀需要在本机装更多模块和 7.0 alpha，还会占住所有者的 Editor。
- **每个平台一个任务** — 每个任务磁盘和时间都独立；但每个任务都要重新装约 26 GB 的 Editor、重新导入、多一次激活/归还。实测托管 runner 根分区有 88 GB 可用，整个 6.7 任务约 52 分钟（安装 7、导入 3、测试 4、Linux 9、Windows 2、Android 12、Web 11），一个任务足够。
- **保持默认队列，用 `workflow_run` 把 Linux 接在 iOS 后面** — 能避免同组互相替换；但两次连续 push 时，第二次 push 的 macOS 运行仍会被第一次的 iOS 运行顶掉，而且 Linux 拿不到自己的 paths 过滤。`queue: max` 直接解决。
- **只用一个组（工作流级别的 `unity-license`）** — 最简单；但许可证组要 `queue: max` 让所有任务排队，而"新提交替换旧的等待运行"要的是单等待位，两种语义不能放在同一个组里。所以分成两层。
- **发布工作流用 `cancel-in-progress: true`** — 新 push 连正在跑的旧发布也取消，最省 runner；但合并频繁时发布可能一直被取消、一个都出不来，所以只替换等待中的运行。
- **借第二个人的 Unity Personal 账号并行跑 CI** — 所有者提出过；没采用，Unity 账号和 Personal 许可证属于个人，只能用一个许可证、两台设备。

## Consequences

- **收益**：合并后约一小时内拿到四个平台的产物（Actions 产物，不发布 Release）、完整测试结果和 7.0 金丝雀报告；三个 Unity 工作流排队而不互相取消。
- **代价与已知上限**：
  - 某次归还失败（runner 崩溃、网络中断、GitHub 强杀超过 6 小时的任务）时名额会被占住，要到 id.unity.com 手动移除这台机器的激活；归还步骤能执行时会失败并提示，runner 直接消失时只能等下一次激活失败才发现。
  - 合并频繁时，一次正在跑的发布或测试会跑完，期间到达的 push 只保留最新一个；发布对应的提交可能落后 main 一两次合并。
  - iOS 发布会排在同一次 push 的 Linux 任务后面。
  - Windows 是 Mono 而不是 IL2CPP，浮点行为可能和其他平台不同；要 Windows IL2CPP 需加一个 Windows runner 任务进同一并发组。
  - Linux 基线的 698 条里只有 91 条和 macOS 哈希相同，符合"跨平台浮点不保证一致"的预期，所以两个平台各自比较。
  - 托管 runner 的 CPU 型号不固定（`prepare` 步骤会打印型号）。AMD EPYC 7763 上的严格哈希确实和 Intel Xeon 6975P-C 不同，查明是 CPU 相关的浮点差异后，Linux 基线改为按 CPU 分开（见 `.agents/notes/implemented/testing/2026-12-01-linux-replay-cpu-baselines.md`）。
  - 升级 Unity 时 Linux 严格回放会失败，直到用该次运行的报告更新基线，和 macOS 基线一样。
  - 7.0 金丝雀只跑编译和 EditMode；7.0 去掉了 Mono 桌面播放器、`Environment.Exit` 会抛异常（游戏和编辑器代码里都没用到）。7000.0.0a22 打开项目没有编译错误；当时 `SaveCompatContraptionTests` 写出的蓝图文件第 64 字节起和黄金文件不同，是 `XmlSerializer` 声明 `xsd`/`xsi` 的顺序不同，`WPFPrefs` 显式给出命名空间后已一致。
  - 7000.0.0a23（定时运行 47716278739）的 4 个 SaveCompat 蓝图测试失败（读回 0 个零件、写入时"找不到目录"）不是 CoreCLR 的问题，是连锁失败：金丝雀的副本没有打包资源包，`WheelTeardownTests` 因 `Audio_Collection.unity3d` 打不开的错误日志而失败，`WPFPrefs.TestProfilePath` 没有还原（蓝图既没写进 SaveCompat 的临时目录，也没从那里读到；`WheelTraceTestSupport.End()` 在测试的 `finally` 里，测试因错误日志中止时看来没有执行到）；`TestProfilePath` 在 `PersistentDataPath` 里排在 `PhysicsReplay.ProfilePath` 前面，而 SaveCompat 设的是后者，读写就落到了别的目录。现在金丝雀打包资源包，SaveCompat 自己设 `TestProfilePath`，不再受前一个测试的影响。同一次运行的其他失败见各自的笔记：[种子木箱奖励](../simplification/2026-12-01-app-config-newtonsoft.md)、[字体资源留存](../bug-fix/2026-12-07-domain-reload-leak.md)；`LevelBakeTests` 的 3 关是平台浮点差异，另行处理。

## Verification

调研：`docs/research/third-party-and-ci.md`。分支上临时加 push 触发器跑通后删掉：<https://github.com/NewbieXvwu/rise-and-swine/actions/runs/46415839048>（6.7 任务全部通过：Edit Mode 38、Play Mode 15 + 11、严格回放候选录制、四个平台产物；许可证激活和归还都确认；金丝雀按预期只报告）；第二次录制 <https://github.com/NewbieXvwu/rise-and-swine/actions/runs/46432843369>。
