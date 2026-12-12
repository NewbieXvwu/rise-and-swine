# Agent Note: 本机 Unity 检查的批量模式

Status: implemented

## Problem

维护者只有一个集成 Editor（`../rise-and-swine-int`），[`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh) 一次只检查一个 PR，编译、EditMode、PlayMode 和冒烟合计约 10 分钟。密集开发时 8–10 个 PR 要排 1.5 小时以上。

排队时间里大部分是 Unity 在跑，git 检出只占几秒。多数 PR 彼此独立；把它们逐个跑完，并不能多发现什么，只是让后一个 PR 一直等前一个的 Unity 会话。

## Decision

2026-12-10 起，下文的重烘焙一项随烘焙器删除（[删掉二进制关卡路径](../architecture/2026-12-10-delete-binary-level-path.md)）：合并树的 `affected.py` 不再认识 `level-bake`，旧版脚本按"不需要"处理。

`local-unity-check.sh` 接受一个或多个 PR 号，最后可以跟一个 worktree 路径（非数字参数）。只有一个 PR 时也不再只检出 head，而是把它合并到 detached `origin/main` 上再测（2026-12-04 补充，见下）；和 main 冲突就直接失败，状态里写明冲突的文件，提示先把 main 合进分支；合并因冲突以外的原因跑不起来时，失败状态里是 git 自己的报错（2026-12-05 补充，见下）。

重置和合并放在 [`tools/ci/local-unity-check-worktree.sh`](../../../../tools/ci/local-unity-check-worktree.sh)，由主脚本 `source`，由 [`test_local_unity_check.py`](../../../../tools/ci/test_local_unity_check.py) 在临时 git 仓库里测试（不需要 Unity 和 GitHub）：

- `worktree_reset`：有合并进行中就 `git merge --abort`；Editor 改写了合并已经自动合好的文件时 abort 会报 `not uptodate` 并拒绝，这时改用 `git reset --hard`。然后 `git checkout --force --detach origin/main`，再 `git clean -f -d`（不带 `-x`，并用 `-e` 额外保留 `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`AgentScripts/`）。最后确认没有 `MERGE_HEAD`、HEAD 就是 `origin/main`，否则返回失败，不让下一次运行卡在同一步。被 Editor 改写的已跟踪文件（不只是 `Assets/`，还有 `ProjectSettings/`、`Packages/`）恢复原样，未跟踪也未忽略的文件和空目录被删掉；被忽略的文件保留，git 合并时本来就会直接覆盖它们。
- **静音在合并之后设置**：集成 Editor 靠 `ProjectSettings/AudioManager.asset` 的 `m_DisableAudio: 1`（Disable Unity Audio）才不打开音频设备，正式工程保持 0。重置让每个已跟踪文件都和 git 完全一致，这个文件也不例外，所以合并看到的是干净文件，改这个文件的 PR 也能合并。`worktree_reset` 顺带用 `git update-index --no-skip-worktree` 清掉旧做法留下的 skip-worktree 标记，没有标记时什么也不做。所有合并结束后，`worktree_silence` 调 [`unity_audio.py`](../../../../tools/ci/unity_audio.py) 把这一个键改成 1，然后脚本才第一次调用 Editor（`unity status`、`set_auto_tick`、`Resolve`、`recompile`）。它用 [`unity_yaml.py`](../../../../tools/analysis/unity_yaml.py) 找到 `AudioManager` 文档下这个顶层键所在的行，只改这一行的值，其余字节原样写回；找不到键、键重复或不是标量时报错退出，脚本随之失败，不会让 Editor 带着声音跑下去。已经是 1 时不写文件。退出时 `trap` 先 `worktree_reset` 再 `worktree_silence`，所以两次运行之间 worktree 停在 `origin/main`，只多这一处改动；在这里重启的 Editor 一启动就是静音的。批量里从重置到静音之间只跑本地 git 命令：取 PR 提交放到重置之前，和 main 冲突的 failure 状态放到静音之后再贴。batch 模式的 Editor 不会自己发现磁盘上的改动（脚本为此显式调 `Resolve` 和 `recompile`），所以这段时间里它读不到音频打开的设置。任何时刻被杀都能修复：下一次运行或 trap 都从强制重置开始，再设静音。
- **compile-input snapshot 放过这一处改动**（2026-12-06 补充）：两次运行之间集成 worktree 总带着 `m_DisableAudio: 1`，而 `snapshot_inputs.py create`/`refresh` 要求 `Assets`、`Packages`、`ProjectSettings` 下没有本地改动，于是 #283 之后在集成 worktree 上永远建不了快照（namespace pass 准备时发现）。现在 `local_changes` 只在 `AudioManager.asset` 恰好等于 HEAD 版本经 `unity_audio.disabled_text` 改出来的内容时放过它，其余改动（包括同一文件里的别的键）照旧拒绝；这个键不进编译器的输入。不选“建快照前临时还原文件再改回”：那段时间 Editor 可能读到音频打开的设置，也只是绕开工具。
- **暂存的 bundle 按键重建**（2026-12-05 补充，见下）：重编译成功后、任何测试之前，常驻 Editor 执行 [`LocalCheckBundles.Key()`](../../../../Assets/Editor/LocalCheckBundles.cs)，算出被测树的 bundle 键；[`staged_bundles.py`](../../../../tools/ci/staged_bundles.py) `prepare` 拿它和 `Library/rs-staged-bundles.key` 比较，回答 `current`（不动）、`restored`（从 `Library/rs-bundle-cache/<键>/` 拷回）或 `build`（暂存目录已清空，Editor 执行 `LocalCheckBundles.Rebuild()` 后 `record`）。建不出来就让检查失败。
- `merge_head`：先用 `git merge-tree --write-tree --name-only` 在内存里合并，和 `git merge` 同一个 ort 策略，不碰 worktree；有冲突就返回 1 并列出文件。没有冲突才真正 `git merge`，这时失败说明是环境问题（挡路的未跟踪文件、被杀的 git 留下的锁、找不到的提交），返回 2，`merge_error` 是 git 输出的前三行，完整输出打印到调用者的日志。失败后 worktree 回到合并前的提交。

多个 PR 时：

- **先过滤**：每个 PR 仍用 [`affected.py`](../../../../tools/ci/affected.py) 的 `unity` 规则检查改动文件。不改 Unity 读的文件的 PR 立即发 `local-unity-tests` success，并从批量中移除；其余进入合并。
- **临时合并**：在集成 worktree 里 `git fetch origin main`，切到 detached `origin/main`，按命令行给出的顺序对每个 head 执行 `git merge --no-ff --no-edit`。合并提交使用一次性的 `-c user.name=local-unity-check -c user.email=local-unity-check@localhost -c commit.gpgsign=false`，不建分支、不推送。顺序就是调用者给的顺序，脚本不重排。
- **冲突**：该次 merge 失败后撤销这次合并，把这个 PR 排除出批量，继续合并下一个。已经合并的 PR 保留。冲突时再用 `merge-tree` 单独和 `origin/main` 合一次：和 main 本身就冲突的，直接在它的 head 上贴 failure（`Conflicts with main, merge main into the branch: <文件>`），打印 `#<pr> conflicts with main in <文件>: merge main into the branch`，并从“run alone”名单里去掉：它单独跑也只会以同样的冲突失败，再跑一次没有意义（贴状态失败时它留在名单里，由单独运行来贴）；只和前面的成员冲突的，打印 `#<pr> conflicts with the batch in <文件>, run alone`。冲突以外的合并失败打印 `#<pr> could not be merged (not a conflict): <git 的报错>; run alone`。
- **只跑一次**：在最终的合并树上按原顺序执行现有的编译、EditMode、PlayMode 和冒烟步骤。
- **重烘焙**：合并树的 `affected.py` 支持 `level-bake` 时，用每个已合并成员的改动文件问一次；任何一个回答 `yes`，就在合并树上跑一次 `LevelBakeTests.RebakingEveryLevelChangesNoFile`，不按 PR 重复跑。
- **成功**：给每个已合并 PR 的 head SHA 发 `local-unity-tests` success，描述是 `passed in batch with #…`（列出同批的其他 PR，不含自己），能塞进 140 字符时追加测试摘要。
- **失败**：除了上面和 main 冲突的 failure，批量不贴任何状态。退出码 2，最后一行是 `BATCH FAILED, run alone: #…`，列出这次没有拿到状态的 PR（含被冲突排除的），由调用者逐个重跑。全部因冲突被排除时退出码 3，最后一行是 `BATCH EMPTY, run alone: #…`。Editor 在检查中途退出时（单个 PR 和批量都一样）不贴状态、退出码 4，最后一行是 `Unity Editor exited during <步骤> (see <日志>)`，由调用者按原样重跑一次（[集成 Editor 的锁](2026-12-05-integration-editor-flock.md)的"Editor 中途退出"一节）。
- **不贴 pending**：批量如果失败本来就不贴状态，先贴 pending 会留下永远不更新的状态。
- **收尾**：`trap` 在退出时执行 `worktree_reset` 和 `worktree_silence`，让下一次运行从已知状态开始；每次运行在合并前也先 `worktree_reset`，清掉被 SIGKILL 杀掉的上一次运行留下的合并和 Editor 写下的文件。单 PR 运行现在也在结束时回到 `origin/main`；改动前它停在 PR head。

为什么是“合并一次、测一次”：

- Unity 的编译和测试以“次”计费，git merge 以毫秒计费。N 个 PR 合并的额外成本可以忽略，测试成本从 N×10 分钟降到约 10 分钟。
- 合并提交比单个 PR head 更接近 GitHub 的合并结果，能发现只在组合后出现的编译错误、测试装配冲突和语义交互；单个 head 测过并不等于两个都测过。
- 状态仍贴在每个 PR 的 head 上，GitHub 的分支保护能看到，而不是贴在一个没人引用的临时提交上。

为什么单个 PR 也测合并结果（2026-12-04 补充）：只测 head 时，两个各自通过的 PR 合在一起可能让 main 挂掉。#242 删掉了 `AnimationHandler.AnimationInfo.animation`，#243 的测试 `AnimationReferenceNullGuardTests.AnimationTypedFieldsAreNotNull` 还在读它；两个 PR 的 head 各自通过，先后合入后 main 上这个测试抛 NullReferenceException，从新 main 分出的 #250 因此连续两次失败（修复见 `fix/animation-guard-playback-only`）。同一天 #241 的 GitHub 检查也在与 #240 的组合上失败，而它的本机检查只测了 head。合并队列用 GitHub 的合并提交落地，`origin/main` + head 正是将要落到 main 上的树，测它才对得上；与 main 冲突也在检查时就暴露，不再等到合并那一步。

为什么区分冲突和其他合并失败（2026-12-05 补充）：原来的脚本把 `git merge` 的输出全部丢进 `/dev/null`，任何失败都报成 `Conflicts with main: merge main into the branch`。12-05 晚上 #272、#274、#246、#269、#278、#280 先后这样失败，大多是批量里被排除后紧接着单独跑；作者在失败后几分钟内把 main 合进分支，之后再用 `git merge-tree` 看，新 head 都和 main 干净合并，于是怀疑是集成 worktree 里的残留文件挡住了合并。拿失败时的旧 head 和当时的 `origin/main` 复查，六个都是真冲突：#272 冲突在 `tools/check.py`、`rs_sim.py` 等，#274 和 #246 在 `NetworkManager.cs`，#269 在 `rs_sim.py`，#278 和 #280 在 level baker 的笔记和 `linux-unity.yml`。集成 worktree 当时也没有未跟踪、未忽略的文件。原来的结论是对的，但报告里没有文件名，也分不出真冲突和环境问题，只能靠人重新查一遍。现在状态里有冲突文件；真正因为环境失败时，状态里是 git 的原话。重置时顺带 `clean`，因为 Unity 会给检出后变空的目录写 `.meta`、给新目录写文件，这类未跟踪文件会让下一次合并直接拒绝执行，没理由等它真的发生。

为什么按键重新暂存 bundle（2026-12-05 补充）：Editor 的 Play 模式（物理回放、PlayMode 冒烟）读 `Assets/StreamingAssets/AssetBundles` 里暂存的 bundle，这个目录被 Git 忽略，重置和合并都不碰它，脚本以前也从不重建。bundle 里的 MonoScript 按程序集名、namespace 和类名绑定脚本，不按 GUID，所以改脚本身份的 PR（即将到来的 namespace pass 改 602 个类型的 namespace，之后的 H4d 程序集拆分改程序集名）会拿旧 bundle 测试，关卡物件缺脚本，看起来像物理回归；下一个无关的 PR 又会用上为另一棵树构建的 bundle。改 `Assets/BundledAssets` 的 PR 同样不会触发重建。12-05 查看时，集成 worktree 里暂存的 bundle 是 2026-11-29 23:24 构建的（23 MB），早于 12-01 改用 LZ4 的那次（[LZ4 bundle](../architecture/2026-12-01-lz4-asset-bundles.md)）和 `cae08be40` 压缩漫画纹理；关卡数据此后没有变，所以这一周的回放结果不受影响，但本机检查一直测的不是 main 的 bundle。GitHub 上的 Linux 工作流每次 `stage-bundles`、发行构建每次在构建步骤里暂存，没有这个问题。

键由 Editor 用 Unity 自己的 API 算（与 H4d 程序集拆分笔记 `2026-12-05-assembly-split.md` 里的 T0 设计一致，那篇在 PR #291 里），不解析文本：格式版本、Unity 版本、当前构建目标；`MonoImporter.GetAllRuntimeMonoScripts()` 里每个脚本的程序集名和类型全名（排序去重）；每个 bundle 的资产清单，以及这些资产递归依赖（`AssetDatabase.GetDependencies`）的 `GetAssetDependencyHash`；`CreateAssetBundles.cs`、`ReleaseBuildSteps.cs` 的内容。只改方法体的 PR 键不变，不用重建；改 bundle 资产、它们依赖的脚本文件、任何运行时脚本的身份、Unity 版本或构建代码时才重建。`staged_bundles.py` 只管记录和缓存：先删键文件再动暂存目录，目录完整后才写键文件，所以任何时刻被杀，留下的要么是真的记录，要么没有记录（下一次重建）。键文件里还有暂存文件内容的哈希，手工暂存（菜单 `Assets > Build AssetBundles`、`tools/physics-replay/README.md` 的命令）会被认出来，不会被当成记录的那一套。缓存保留最近用过的两个键，`main` 和改身份的 PR 交替运行时只拷文件。

重建清空 `Library/AssetBundles/<目标>` 后再调 `ReleaseBuildSteps.StageAssetBundles`，也就是菜单在全新 `Library` 上做的事，不用增量构建：H4d 笔记写的是菜单的增量目录，但旧版构建管线的增量判断会不会因为脚本只换了程序集或 namespace 而重建 bundle，没有验证过，而这正是要防的情况；全量构建便宜，GitHub Linux runner 上全新 `Library` 的一次全量构建（run 47503245649，`BuildAssetBundles` 开始到最后一个 bundle 导入）用了 17 秒。键只在上面那些输入变化时才变，所以多数运行是 `current`。

退出时不还原 `main` 的 bundle，而是每次运行开头按键检查：SIGKILL 会跳过 trap，按键检查不依赖上一次运行是否正常退出。代价是两次运行之间，暂存目录里可能是上一次被测树的 bundle，`Library/rs-staged-bundles.key` 说明是哪个键；在集成 worktree 里绕过检查脚本跑 Play 模式的人要自己重新暂存。

为什么不自动二分：二分要把一次 10 分钟的测试放大成多次，而且失败可能来自两个 PR 的组合，二分最后会把“单个 PR 能过”误报成“引入问题的 PR”。脚本只回答“这一批的合并树是否通过”，调用者手里有 PR 列表，可以按需要逐个跑；是拆分批次、回退其中一个，还是接受组合结果，都属于人工判断，不该由脚本替调用者决定。

## Alternatives considered

- **维持逐个排队** — 最诚实，每个状态都对应一个明确跑过的 head，不需要新代码。但密集开发时 1.5 小时的等待是真实成本，而多数 PR 并不冲突；批量只在失败时才把成本退回来。
- **并行多个 Editor / worktree** — 能线性缩短时间。但 AGENTS.md 规定同一时间只有一个 Editor 打开一个工程，Unity 座位、内存和每个 worktree 超过 10 GB 的 `Library` 都不允许；批量是在这个约束下能做到的最大并行度。
- **不合并，逐个 head 连续测** — 省掉 merge，不会冲突。但 Unity 的运行次数不变，时间仍是 N×10 分钟；还测不到 PR 之间的组合效果。
- **失败后在脚本里二分** — 见上，测试次数放大，且会把交互失败错误归因到单个 PR。调用者逐个重跑时同样能定位，而且只在失败时才付这笔钱。
- **把状态贴到临时合并提交上** — 合并提交不推送、不属于任何 PR，状态没有消费者，也不能阻止某个 PR 合并。
- **交给 GitHub 的合并队列 / CI 跑 Unity** — 本机集成 Editor 是目前唯一的 Unity 门禁，GitHub runner 没有可用的 Unity 座位；在拿到第二个座位前，这个方案不可行。
- **把每个 PR rebase 成一条链，每个都测** — 历史更线性，但仍然是 N 次测试，还要改写每个 PR 的分支；收益和合并测试相同，成本更高。
- **静音设置用 skip-worktree 藏成本地改动（2026-12-01 到 12-05 的做法）** — 简单，`git status` 也干净。但 main 改了这个文件时连 `checkout --force` 也拒绝（`not uptodate`），改这个文件的 PR 合并时报 “local changes would be overwritten”，队列会停在旧提交上。
- **重置时先存本地副本，检出后用 `git merge-file --ours` 把本地改动三方合并回去，再设回 skip-worktree（#283 的第二版）** — 不认键名，任何本地设置都适用。评审发现三个问题：冲突块里 `--ours` 会连 main 的其他改动一起丢掉（重放 `a798b5ecf` 会丢 `m_EnableOutputSuspension: 1`）；在清掉标记之后被 SIGKILL，下一次重置会写回 `m_DisableAudio: 0`；改这个文件的 PR 仍然合并不了。现在的做法让文件始终和 git 一致，只在合并之后改一个键。

- **暂存 bundle 的键用 Git 树算（本 PR 的第一版设想）** — 不需要 Editor，可以在 Python 里完整测试：取 `Assets/`（除 `Tests/`）、`Packages/`、`ProjectSettings/` 的树 id。但几乎每个 PR 都改 `Assets/Scripts`，键每次都变，等于每次重建；它也说不出哪些脚本真的进了 bundle。Editor 的依赖和脚本身份才是 Unity 构建时用的东西。
- **退出时把暂存目录清空或还原成 `main` 的** — 任务原文的设想。还原需要 Editor 先编译 `main`，在 trap 里做太重；清空则让每次运行都重建。被 SIGKILL 时两者都不会发生，最终还是要靠开头的键检查，所以只做键检查。
- **用增量构建（菜单的 `Library/AssetBundles/<目标>`）** — 内容不变时更快。见上，没验证它能发现只改身份的脚本，全量也只要十几秒。
- **键文件放在暂存目录里** — 离 bundle 最近。但发行构建会把 `StreamingAssets` 原样带进播放器，放在 `Library/` 里不用想这个问题；暂存文件的内容哈希已经把记录和目录绑在一起。

## Consequences

- **收益**：8–10 个不冲突的 PR 从 1.5 小时降到约 10 分钟；成功状态仍覆盖每个 PR 的 head；冲突 PR 不会被误测，也不会被误发状态。
- **代价与已知上限**：批量失败时没有逐 PR 归因，调用者要把列表里的 PR 逐个重跑（每个最多 10 分钟）；这是有意的，因为归因需要人的判断，也需要额外测试。合并顺序会影响冲突结果：后面的 PR 可能只是和前面的 PR 冲突，报告只说“单独跑”，不自动换顺序重试。运行期间被 force-push 的 PR，状态仍贴在开始时测过的旧 head 上；新 head 没有状态，需要重跑。
- **单 PR 也测合并树**：状态贴在 head 上，但测的是 `origin/main` + head；检查之后 main 又前进时，合并前不会重测（与批量相同）。通过的合并树记在 `Logs/local-unity-check/passed-trees.txt`，同样内容的新 head 直接沿用结果（[本机 Unity 检查提速](2026-12-07-local-check-speed.md)，那里也写了测试顺序、每次检查前换 Editor 和 parity 覆盖的回放）。和 main 冲突的 PR 得到 failure 状态，要先把 main 合进分支。运行结束时 worktree 回到 detached `origin/main`。失败详情（失败的测试、编译错误、控制台错误）打印到调用者的日志，因为 `Logs/local-unity-check/` 会被下一次运行覆盖。
- **改动文件列表在本地算**：`gh pr diff` 对超过 300 个文件的 PR 返回 406（#241），以前会退回“全部重跑”并让 level-bake 探测失效；现在 fetch `refs/pull/<pr>/head` 后用 `git diff origin/main...head`。所有 `script eval` 走 `editor_eval`，超时 300 秒：CLI 默认 30 秒，Editor 在导入大检出时会超时（#241 的单独运行因此失败一次）。
- **对 level-bake 的前向依赖**：当前 main 的 `affected.py` 还没有 `level-bake`；在它出现之前，探测会以非零退出，脚本把 stderr 丢掉并按“不需要”处理。level baker 的 PR 把该检查合入后，这段代码会自动生效；如果那个检查改名或改语义，这里要同步。
- **重置会删掉集成 worktree 里未跟踪、未忽略的文件**：这个 worktree 只给检查用，不放手写的东西。要保留的未跟踪目录写在 `worktree_keep` 里；新加一个 Editor 或 CLI 需要跨运行保留、又没有被忽略的目录时，要加到那里。
- **批量里和 main 冲突的 PR 也贴 failure**：这个结论只属于那一个 PR，与同批的其他成员无关，也不依赖之后的 Unity 结果，所以在 Unity 运行前就贴，且不再列进 `BATCH FAILED` / `BATCH EMPTY` 的名单。`~/rs-logs/queue.sh` 目前把批量里没拿到 success 的 PR 都放回队首单独跑，这样的 PR 会在合并这一步、Unity 启动前就再失败一次；要省掉这一步得改队列脚本，它不在仓库里。AGENTS.md 的 Git 一节按这个行为写。
- **`merge-tree` 需要 git 2.38 以上**：本机是 2.55。`merge-tree` 在“不能合并”（例如找不到提交）时也以 1 退出，只输出报错；脚本看第一行是不是树 id 来区分。
- **暂存 bundle 的键覆盖不到的输入**：键只包含 Unity 报告的依赖和运行时脚本身份。只改了 bundle 里某个脚本的基类文件（字段布局变了，但脚本文件和身份都没变）、Project Settings（色彩空间、图形 API）或包里没有被依赖到的代码时不重建；bundle 带 type tree，字段布局的差异在加载时按 type tree 转换。怀疑回放差异来自 bundle 时，先看这次运行打印的是 `current`、`restored` 还是 `building`；改了键覆盖的规则或构建方式，就加大 `LocalCheckBundles.Format`。缓存最多两套 bundle（LZ4 约 31 MB 一套），在集成 worktree 的 `Library/` 里。
- **合并提交只存在于 detached HEAD**：脚本不建分支也不推送，进程被强杀时合并提交会留在 worktree 的 reflog/对象库中，靠退出清理和下一次运行覆盖；集成 worktree 不是交付物，这些对象可以随时被 gc。

## Verification

- `/private/tmp/rs-batch-test` 里的 scratch clone 用 stub 替换 `gh`、`unity` 和 `sleep`，覆盖：两个干净 PR 的合并与双成功状态；中间 PR 冲突后被排除、后续 PR 继续合并；测试失败不发状态、退出 2、最后一行列出 PR；纯文档 PR 先发 success；单 PR 检出 head 且不是合并提交（这是补充前的行为；补充后单 PR 也走合并，未再用 stub 复测，由真实队列运行验证）；`level-bake` 为 `yes` 时只跑一次；编译失败退出 2；全部冲突退出 3。每个场景后检查 worktree 回到 `origin/main`、detached、无未提交改动、没有新建本地分支。
- `shellcheck tools/ci/local-unity-check.sh` 通过（0.11.0）。
- 2026-12-05 补充：`test_local_unity_check.py` 在临时仓库里覆盖重置（删掉改写的已跟踪文件、残留的 `.meta`、空目录，保留 `Library/`、`Logs/`、`Temp/`、`UserSettings/`、`AgentScripts/`，中止进行中的合并，停在 detached `origin/main`）、干净合并（两个父提交、一次性身份）、冲突（列出文件、worktree 复原）、挡路的未跟踪 `.meta`（返回 2，带 git 原话，重置后同一合并成功）、找不到的提交，以及“和批量冲突但和 main 不冲突”。评审后补充：abort 被 Editor 改写的文件挡住时重置仍然成功、不留 `MERGE_HEAD`。静音改成合并后设置以后，测试覆盖：清掉旧的 skip-worktree 标记；main 改了这个文件的其他行（像 `a798b5ecf` 那样，连 `m_EnableOutputSuspension` 一起改）时这些改动保留、只有 `m_DisableAudio` 是 1；旧标记还在时 main 改了这个文件也能检出；改这个文件的 PR 能合并；在清掉标记后、检出后、合并中被杀，下一次都能修好；合并成功、冲突、合并出错、退出 trap 之后音频都是关的。`unity_audio.py` 的测试覆盖只改这一个值（CRLF 和 BOM 原样保留）、已经是 1 时不写文件、缺少键时报错且不改文件、嵌套映射里的同名键不算数。用 `merge_conflicts_with` 回放 12-05 六个失败 PR 的旧 head，结果都是冲突，文件与上文一致。`shellcheck -x` 两个脚本通过。主脚本在真实 Editor 上没有运行，交给队列用这个 PR 自己的脚本跑一次。
- 2026-12-06 补充：`test_local_unity_check.py` 在临时仓库里覆盖快照的本地改动检查：只有静音这一处改动时为空；另有 C# 改动时只报那个文件；同一文件还改了别的键（`m_Volume`）时报这个文件。
- `python3 -I tools/check.py` 通过。
- 2026-12-05 暂存 bundle：`test_staged_bundles.py` 覆盖首次运行重建、同键不动；新键清空暂存目录（包括 `.meta`）且在 `record` 之前没有键文件；两个键交替时从缓存拷回；缓存只留最近用过的两个键；手工改过、删掉或多出的 bundle 不算记录过的；Unity 之后写的 `.meta` 不算；重建中被杀后下一次仍重建或从缓存恢复；没完成或被改过的缓存不用并在淘汰时删除；空目录不能记录；命令行对非键输入（eval 的报错）以 1 退出。`LocalCheckBundles.cs` 用 `compile-check.py` 编译。脚本在真实 Editor 上没有运行（子代理不打开 Unity），本 PR 自己的本机检查是第一次实战：集成 worktree 里没有键文件，它会 `building`。
- Unity 部分没有运行：子代理不打开 Unity，集成 worktree 正被维护者的队列使用；脚本在真实 Editor 上的行为未验证。
