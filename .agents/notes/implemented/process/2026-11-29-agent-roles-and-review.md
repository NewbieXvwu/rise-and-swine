# Agent Note: 多模型分工、交叉审查与合并流程

Status: implemented

## Problem

这个仓库由一个主代理（Claude）调度多个模型并行改造。各模型能力和毛病不同，额度和渠道也会变。不把分工和审查规则写下来，新会话会把检查脚本交给写代码习惯差的模型、在没有交叉审查时合并高风险改动，或者改用项目所有者明确禁止的渠道。

## Decision

- **主代理（Claude）**：拆任务、派活、验收、做架构决策；凡是动到 [AGENTS.md](../../../../AGENTS.md) 里"名字即数据"六类约定的改动，由主代理做或批准。项目所有者已授权主代理自行合并任何 PR、删除它认为没用的代码、提前取消结论已明确的 CI。
- **GPT（Codex，两个账号：`codex` 与 `codex_b3b2cb12-…` Plus）**：只用于**代码审查**和**调研分析**。它全局视野差、爱重复造轮子，所以不写要长期维护的代码、工具和检查脚本；调研里随写随扔的实验代码可以。额度（每账号 5 小时）用完时任务会中途失败，额度恢复后用 `t3_thread_send` 让原线程接着做，不浪费进度。
- **DeepSeek**：只用 DeepSeek Harness 的 opencode-go 渠道 `["opencode-go","deepseek-v4.1-flash"]`，推理强度 max；**不用官方渠道**。负责边界清晰、有测试兜底的实现。渠道不可见时暂停并告知所有者，不切换渠道。
- **Gemini 4 Hydrogen**：只当审阅者，指令里要求"只列具体缺陷、每条给 `文件:行号`"，结论当线索自行核实。
- **交叉审查**：高风险改动必须由另一家提供商的模型审查（DeepSeek 写的给 GPT 或 Gemini，GPT 写的给 Claude 或 Gemini，Claude 写的给 GPT）。
- **每个 PR 的合并门槛**：Linux CI（`tools/check.py`，含 Roslyn 名字检查器和自测）通过，加上主代理在集成 worktree 跑 [`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)（编译、EditMode/PlayMode 测试含严格物理回放、开屏→主菜单→1-1 冒烟），结果写成 `local-unity-tests` 状态。哪些检查需要等，按改动的文件决定，见[按改动路径选择检查](2026-12-03-checks-by-changed-paths.md)。
- **集成编辑器**：`../rise-and-swine-int` 里常驻一个 batch 模式 Editor；`~/rs-logs/run-check.sh` 只用 `-batchmode -projectPath … -logFile …` 启动它，不带 `-job-worker-count 0`。回放与 SimHost 的确定性在进程内取得：`PhysicsReplay.RunBatch` 和 `SimHost.Run` 在把 `Physics.simulationMode` 设为 `Script` 时调 `ReplayJobWorkers.RunOnMainThread()` 把 `JobsUtility.JobWorkerCount` 设为 0，结束时用 `ReplayJobWorkers.Restore()` 还原；原值存在 `SessionState`，`ExitingPlayMode` 与脚本重载前后也会还原，常驻 Editor 不会一直少 worker。见 [PR #280](https://github.com/NewbieXvwu/rise-and-swine/pull/280)。子代理默认不开 Unity，推送 C# 改动前用 [不开 Unity 的编译检查](2026-12-04-compile-check-without-unity.md) 自查；需要 Unity 的任务（URP、Input System、F3）在自己的 worktree 里开 batch Editor，并且永远不驱动别人的 Editor。

## Alternatives considered

- **让 GPT 写实现（最初的 GOAL.md 分工）** — 它推理强、做难题快；但实际产出的代码常是勉强能跑、重复造轮子的写法，所有者因此改为只让它审查和调研。
- **DeepSeek 官方渠道** — 在 opencode-go 渠道暂时不可见时它是唯一可选项；所有者明确叫停并要求只用 opencode-go。

## Consequences

- **收益**：每个 PR 都有另一家模型的审查和本机 Unity 实测，这一轮已拦下多个真实缺陷（漏删的首个宝箱判断、迁移菜单会抹掉旧数据、PlayFab 解析的区域设置问题等）。
- **代价与已知上限**：GPT 额度紧，调研可能中途失败；集成 Editor 是单点，长时间运行后曾出现严格回放结果漂移，必要时重启它。
