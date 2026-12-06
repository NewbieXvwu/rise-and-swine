# Agent Note: 提交前检查读取未跟踪文件

Status: implemented

## Problem

`AGENTS.md` 要求在每次提交前运行 `python3 -I tools/check.py`，而实际工作流里这经常发生在 `git add` 之前。PR #305 的两份新测试文件因此漏检：本地 `tools/check.py` 打印 `All checks passed.`，提交后 GitHub 的 `Repository checks` 却报出 20 条 H3 style ratchet 问题（`missing-summary`、`magic-number`、`global-type`、`field-name`）。

根因是各检查各自枚举文件，语义并不一致：

- `tools/check.py` 的 `project_files()` 已经使用 `git ls-files --cached --others --exclude-standard`，并过滤工作区里已删除的跟踪文件；`check_meta_files`、`check_duplicate_guids` 等 Python 检查因此能看见未跟踪文件。
- `tools/namecheck` 的大多数检查用 `Directory.EnumerateFiles`，本来就能看见工作区；但 `StyleChecks.Run` 单独用 `git ls-files --cached -- Assets/`，只看索引，未 `git add` 的 C# 文件完全不在扫描范围内。
- `check_whitespace` 只看 `base...HEAD` 的提交和暂存区，未跟踪文件不会经过 `git diff --check`，提交后才在 CI 里暴露。

只要这三个入口对“哪些文件算项目文件”回答不同，本地检查就会与提交后的检查不一致。

## Decision

所有不依赖 Unity 的提交前检查把“项目文件”定义为：Git 跟踪的文件，加上 `git ls-files --others --exclude-standard` 列出、即未被 `.gitignore` 忽略的未跟踪文件；跟踪但已从工作区删除的文件没有内容可查，排除。

- `tools/check.py` 的 `project_files()` 保持这一实现，并补上测试与文档；它是 Python 检查唯一使用的文件集合。
- `tools/namecheck/GameCode.ProjectFiles` 是 C# 侧唯一的 Git 文件枚举，改为 `internal`，供 `StyleChecks.Run` 复用。`StyleChecks` 不再自己调用 `git ls-files --cached`，因此未跟踪的 C# 文件与已跟踪文件走同一套 vendored/generated 排除和基线比较。
- `check_whitespace` 在原有 `git diff --check`（`base...HEAD` 与暂存区）之外，对每个未跟踪的手写文本文件运行 `git diff --no-index --check -- /dev/null <path>`，把空文件当作比较对象，从而复用 Git 自己的行尾空格、缩进和冲突标记规则。退出码 1 只表示文件有差异，0/1 都算无问题；3 表示发现空白错误；其他退出码报告为检查本身失败。
- 忽略文件和已删除的跟踪文件在所有入口中一致排除；干净工作区上的文件集合与修改前完全相同。

## Alternatives considered

- **只修 `StyleChecks`，不动空白检查** — 改动最小，也能覆盖 PR #305 的 20 条 style ratchet。但未跟踪文件的行尾空格仍会在提交后才被 CI 发现，属于同一类“add 前与提交后不一致”，修一半留一半会让人误以为本地检查已经可信。因此一并处理。
- **由 `tools/check.py` 把文件列表通过新参数传给 namecheck** — 可以让 Python 和 C# 共享唯一一份列表。但 namecheck 自测和 `tools/format/RenameMembers` 的自测都直接调用 `Program.CheckAll(root)`，没有文件列表参数，需要再加一条回退路径和新的接口测试；而 `GameCode.ProjectFiles` 本来就是 namecheck 所有源码检查共用的正确语义。两份实现都很短，且两边各有测试，新增参数收益不足。
- **检查前对所有未跟踪文件执行 `git add -N`，检查后恢复索引** — 不改任何枚举代码就能让现有 `git diff` 看到新文件。但 `tools/check.py` 会在检查期间改写使用者的暂存区，进程被中断或与并行操作重叠时可能留下意图之外的索引状态，风险高于收益。
- **`StyleChecks` 改用 `Directory.EnumerateFiles`，与其他源码检查一致** — 改动更少，但会把 `Assets/` 下被 `.gitignore` 忽略的生成文件也计入 style 债务，检查对象不再是“这次提交会包含的文件”，基线会随本地生成物漂移。

## Consequences

- **收益**：在 `git add` 之前运行 `tools/check.py` 得到的 style 结果与提交后 GitHub 上的结果一致；PR #305 这类漏检不再依赖作者记得先 add。未跟踪文件的行尾空格和冲突标记也会在本地被拦下。
- **代价与已知上限**：每次检查多一次 `git ls-files`；每个未跟踪的手写文本文件多一个 `git diff --no-index` 进程。正常 PR 的未跟踪文件很少，代价可以忽略；如果工作区长期留有大量未跟踪文件，检查会相应变慢。被 `.gitignore` 忽略的文件仍不检查，因为它们通常不会被提交。
- 非 `.cs` 的 namecheck YAML/bytes 检查原本就扫描整个 `Assets/`，这次没有改变；本次统一的是源码文件的枚举。

## Verification

- `tools/test_check.py` 在临时 Git 仓库里断言：`project_files()` 等于已跟踪文件加未跟踪未忽略文件，排除被忽略文件和已删除的跟踪文件；干净树上与 `git ls-files` 相同；未跟踪文件的 trailing whitespace 被报告，干净文件不报告。
- `tools/namecheck/SelfTest.cs` 的 `CheckStyleMove` 在 fixture 里保留一个未跟踪的违规 C# 文件，断言它进入 style 基线；同时放入被忽略的文件和已从工作区删除的跟踪文件，断言两者都不在基线里。`CheckStyleUntracked` 另外在一个空基线的小仓库里放一个未跟踪的违规文件，直接断言 `field-name` 被报告。
- 手工复现：在 `Assets/Scripts/Desktop/` 新建未跟踪的 `UntrackedProbe.cs`（`private int badName = 42;`）后运行 `python3 -I tools/check.py`，修复前打印 `All checks passed.`；修复后报告 `field-name`、`magic-number`，文件另带行尾空格时还报告 `trailing whitespace`。
- `python3 -I tools/check.py` 与 namecheck `--self-test` 在本分支通过。
