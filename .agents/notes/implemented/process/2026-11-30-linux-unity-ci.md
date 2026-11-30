# Agent Note: 合并到 main 时的 Linux + Unity CI

Status: implemented

## Problem

GOAL.md §5.1 要求合并到 main（改动涉及代码或资产时）和手动触发时，跑完整测试、构建 Windows/Linux/Android/Web，并跑一个只报告的 Unity 7.0 金丝雀任务。macOS runner 稀缺，Unity Personal 许可证同一时间最多两台设备：所有者的 Mac 一台，CI 一台。

## Decision

- `.github/workflows/linux-unity.yml` 在 push 到 main 且改动 `Assets/`、`Packages/`、`ProjectSettings/`、`.github/` 时运行，也可手动触发；不设定时任务。用 GitHub 托管的 `ubuntu-24.04` runner，脚本是 `.github/scripts/unity-linux.sh`。
- 激活和归还沿用 `unity-macos.sh` 的做法（同一组 secrets，账号 + 密码走 `Unity.Licensing.Client --activate-all --include-personal`，归还走 `--return-ulf`，找不到 ulf 时 `--deactivate-all`）。唯一区别：激活**之前**就写下激活方式，所以激活中途失败时，`if: always()` 的归还步骤也会尝试归还。
- **一个任务做完 6.7 的全部工作**：安装 Editor 和 `linux-il2cpp windows-mono android webgl` 模块 → 激活 → 导入并为 Linux 打包资源包 → EditMode → PlayMode（除物理回放外）→ 严格物理回放 → Linux、Windows、Android、Web 四个播放器 → 归还 → 打包上传产物。激活成功后每一步都跑（`!cancelled()`），一个测试或平台失败不会挡住其余平台。各步有自己的 `timeout-minutes`，任务总超时 330 分钟，低于 GitHub 的 6 小时上限，这样超时也能执行归还。
- **金丝雀是第二个任务**，`needs` 第一个任务、`if: !cancelled()`、`continue-on-error: true`：在新 runner 上用 Unity CLI 找最新的 7.0 beta（没有就 alpha），只装 Editor，自己激活和归还；把 `git archive HEAD` 解到 runner 临时目录里的副本上打开、编译、跑 EditMode，上传日志。副本随 runner 销毁，7.0 写出的东西不可能回到仓库。
- **所有 Unity 工作流共用一个并发组** `unity-license`，`queue: max`、`cancel-in-progress: false`，写在工作流级别：macOS Release、iOS Release、Linux Unity。工作流内的两个任务靠 `needs` 先后执行，所以 CI 任何时刻最多占一台设备。

## 并发组的排队语义

- GitHub 默认（`queue: single`）一个组里只保留一个等待中的运行，新来的会把它取消，而且不分来自哪个工作流。三个工作流共用一个组时，这会让例如 Linux 运行顶掉一个等待中的 macOS 发布。
- `queue: max`（GitHub 2026 年 5 月起支持）让最多 100 个运行按**到达顺序**等待，超出的才被取消；它不能和 `cancel-in-progress: true` 一起用。顺序按到达时间，不按提交顺序。
- 一次 push 同时触发 macOS Release 和 Linux Unity，iOS Release 要等 macOS Release 结束后才到达，所以 iOS 会排在 Linux 后面（多等约一小时）。
- 并发组只在 CI 内部串行。所有者本机的 Editor 是第二台设备；如果本机同时开着两个 Editor 会话、或者 CI 归还失败，名额会被占满。
- 仓库固定的 actionlint 1.7.12 还不认识 `queue`（rhysd/actionlint#657），`checks.yml` 只忽略这一条诊断。

## 平台与测试细节

- Windows 用 **Mono**：Linux 主机的 6.7 没有 Windows IL2CPP 模块，Windows IL2CPP 需要 Windows 主机和 Visual Studio 编译器。Linux x64、Android arm64（调试签名 APK，`com.newbiexvwu.riseandswine`）、Web 用 IL2CPP。Web 打开 `decompressionFallback`，产物在普通静态文件服务器上也能跑。
- 构建脚本在 `Assets/Editor/`：`LinuxPlayerBuild`、`WindowsPlayerBuild`、`AndroidPlayerBuild`、`WebPlayerBuild`，和 Mac/iOS 一样只在自己的构建目标激活时编译（`#if UNITY_STANDALONE_LINUX` 等），共用 `ReleaseBuildSteps.StageAssetBundles` 和新增的 `ReleaseBuildSteps.BuildPlayer`。这些脚本只在 CI 的临时检出里改 PlayerSettings，不还原。
- 严格物理回放按 `<平台>-<架构>.strict.json` 选基线（`PhysicsReplay.Run`），Linux 上是 `linuxeditor-x64`。仓库里还没有这份基线时，脚本打出警告，用 `PHYSICS_REPLAY_RECORD=1` 和 macOS 严格基线的关卡选择录一份候选，作为 `physics-replay-candidate` 产物上传，结果不让任务失败；基线审核后提交到 `tools/physics-replay/baselines/`，同一步骤自动改为比较并强制通过。
- PlayMode 分两次进程：物理回放要独占一个新的 Play 模式会话。其余 PlayMode 测试用 `-assemblyNames` 选程序集（从 asmdef 解析），不用 `-testFilter`：Test Framework 的正则只要祖先节点（程序集、fixture）匹配就选中整棵子树，负向前瞻排除不了。
- 导入缓存只存 Linux 目标，在 Linux 播放器构建后、切换到其他目标前保存，范围和 macOS 发布一样。

## Alternatives considered

- **自托管的常驻 Linux runner** — 一次登录永久激活，最稳；但所有者没有现成机器，托管 runner 上逐次激活/归还在 macOS 发布上已经稳定运行。
- **全部留在本机跑** — 不占 CI；但其他平台构建和 7.0 金丝雀需要在本机装更多模块和 7.0 alpha，还会占住所有者的 Editor。
- **每个平台一个任务** — 每个任务磁盘和时间都独立；但每个任务都要重新装约 26 GB 的 Editor、重新导入、多一次激活/归还。实测托管 runner 根分区有 88 GB 可用，整个 6.7 任务约 50 分钟，一个任务足够。
- **保持默认队列，用 `workflow_run` 把 Linux 接在 iOS 后面** — 能避免同组互相替换；但两次连续 push 时，第二次 push 的 macOS 运行仍会被第一次的 iOS 运行顶掉，而且 Linux 拿不到自己的 paths 过滤。`queue: max` 直接解决。

## Consequences

- **收益**：合并后约一小时内拿到四个平台的产物（Actions 产物，不发布 Release）、完整测试结果和 7.0 金丝雀报告；三个 Unity 工作流排队而不互相取消。
- **代价与已知上限**：
  - 某次归还失败（runner 崩溃、网络中断、GitHub 强杀超过 6 小时的任务）时名额会被占住，要到 Unity 账号里手动移除这台机器的激活；脚本只能给警告。
  - iOS 发布会排在同一次 push 的 Linux 任务后面。
  - Windows 是 Mono 而不是 IL2CPP，浮点行为可能和其他平台不同；要 Windows IL2CPP 需加一个 Windows runner 任务进同一并发组。
  - Linux 严格物理回放在审核并提交 `linuxeditor-x64` 基线之前只报告。首次录制的 362 条结果里只有 49 条和 macOS 哈希相同，符合"跨平台浮点不保证一致"的预期。
  - 7.0 金丝雀只跑编译和 EditMode；7.0 去掉了 Mono 桌面播放器、`Environment.Exit` 会抛异常（游戏和编辑器代码里都没用到）。首次运行（7000.0.0a22）没有编译错误，EditMode 24 个通过 22 个：`SaveCompatContraptionTests` 的两个测试在 7.0 的 CoreCLR 上写出的蓝图文件第 64 字节起和黄金文件不同，待单独调查。

## Verification

调研：`docs/research/third-party-and-ci.md`。在分支上临时加 push 触发器跑通后删掉；运行记录见 PR。
