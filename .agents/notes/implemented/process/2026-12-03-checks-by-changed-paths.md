# Agent Note: 按改动路径选择检查

Status: implemented

## Problem

每个 PR 合并前要等两道检查，密集开发时它们拖慢节奏：

- GitHub 的 `Repository checks` 每次约 10 分钟。其中 `namecheck` 自测占 555 秒，其余各步合计不到 1 分钟（`tools/check.py` 37 秒，四个格式工具自测各 3–8 秒，actionlint 不到 1 秒）。在维护者的 Mac 上，这个自测也要 386 秒，而且只用一个核：69 个故意破坏和 17 个无害改动，每个都在同一份夹具上完整跑一遍 `CheckAll`。
- 本机的 Unity 检查（[`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)）每次 8–15 分钟，而且只有一个集成 Editor，PR 要排队。

但许多 PR 碰不到这些检查的对象。只改笔记和文档的 PR（例如 #226）要么白等，要么跳过检查直接合并。后一种做法如果没有规则，就会滑到确实需要检查的 PR 上。

## Decision

由 [`tools/ci/affected.py`](../../../../tools/ci/affected.py) 根据改动的文件，决定哪些慢检查必须跑。规则只写"哪些路径不可能影响这项检查"，其他路径一律要跑：

- `unity`（本机 Unity 检查）：只有 `.agents/`、`.claude/`、`.github/`、`docs/`、`tools/`、根目录的 `*.md`、`LICENSE`、`.git-blame-ignore-revs` 时跳过。例外：`tools/physics-replay/`（`PhysicsReplay.cs` 读其中的基线）和 `local-unity-check.sh` 本身要跑。`Assets/`、`Packages/`、`ProjectSettings/`、`.gitattributes` 和任何未知路径都要跑。
- `namecheck-selftest`：`tools/namecheck/` 或 `tools/format/first_party_files.py`（`GameCodeParity` 拿它和检查器里的移植版对比）有改动时跑，但不算风格基线 `tools/namecheck/style-debt/` 和 `tools/namecheck/README.md`（`RULE_UNREAD`，12-09）：自测的 fixture 由 `Assets/Scripts`、一份固定的资产清单和名称检查器的其他清单拼成（`SelfTest.BuildFixture`），风格用例自己写基线，这两处它都不读。12-07 到 12-09 合并的 PR 里有 38 个跑了这个自测（CI 上 13–23 分钟），其中 12 个在 `tools/namecheck/` 下只改了风格基线（H2/H3 的改名 PR 每个都删几行），这些 PR 现在不跑它。`expected/`、`static-state.txt`、`known-*.txt`、`migrated-press-actions.txt` 都被复制进 fixture，改它们照样要跑。`format-selftests` 的规则不收窄：`NamespacePass` 的审计读仓库里的文本文件，没有逐项核对。
- **自测按文件名读取或改写的文件变了也跑（2026-12-12）。** 自测用 `Script(fixture, "<文件名>")` 在 `Assets/Scripts` 里找脚本，再按原文替换它们；#579 把 `Button.cs` 里的 `1.2f` 换成常量、#583 把 `GameManager.LoadLevel` 移到 `GameManager.LevelFlow.cs`，都让夹具里的原文找不到了，而这两个 PR 没有改任何 `tools/namecheck/` 文件。现在 `affected.py` 用 `tools/analysis/csharp_index.py` 的注释/字符串感知分词器读 `SelfTest.cs` 的字符串字面量：`Assets/Scripts` 下同名的脚本、它们所属 `partial` 类型的全部文件（`CodeIndex.partial_groups`）、这些脚本的 `.meta`，以及 `SelfTest.cs` 里以字面路径点名的现有资产（`PartButton.prefab`、`PhysicsReplayTests.cs` 等）都算自测的输入。名字在树里找不到时仍按 basename 匹配，所以重命名和删除也会选中；`Script` 经 `Case(...)`、`Guid(...)` 等辅助函数传进来的名字也是字面量，一并覆盖。最近 50 个合并 PR 里这条规则新增 10 个自测运行（只按 `Assets/Scripts/` 全选会新增 19 个）。
- `format-selftests`：`tools/format/` 或 `tools/namecheck/` 有改动时跑（`RenameMembers` 把 `tools/namecheck/*.cs` 编译进自己）。
- `actionlint`：`.github/` 有改动时跑。
- 改动 `affected.py` 或 `.github/workflows/checks.yml` 时，GitHub 上的所有自测和 actionlint 都跑；Unity 不读这两个文件，所以不因此跑 Unity。文件列表为空或读不到时，所有检查都跑。
- `any`：只有上面每一项都能跳过时才输出 `no`。

用法：

- `checks.yml`：PR 用合并提交（`fetch-depth: 2`，`HEAD^1` 是基线）取改动的文件，按结果给各自测步骤加 `if`。`tools/check.py` 每次都跑。推送到 `main` 和手动触发时全部都跑。
- `local-unity-check.sh`：用 `gh pr diff --name-only` 取文件。`unity` 为 `no` 时，直接把 `local-unity-tests` 写成 success，说明是跳过，不检出、也不碰 Editor。`LOCAL_UNITY_CHECK_FORCE=1` 可以强制运行。传入多个 PR 时，每个 PR 先各自过这道闸，跳过的立即发 success，其余在集成 worktree 里按顺序合并到 `origin/main` 后只跑一次；冲突和失败的处理见[本机 Unity 检查的批量模式](2026-12-04-local-unity-check-batch.md)。
- 合并规则（`AGENTS.md`）：`any` 为 `no` 时，GitHub 上的运行和本地 `python3 -I tools/check.py` 做的事完全一样，本地跑过就可以合并，不等 GitHub。其他 PR 等它选中的检查通过。

## Alternatives considered

- **用 `paths-ignore` 让整个工作流不触发** — GitHub 原生支持，写法最短。但被跳过的工作流不会报告状态，以后如果把它设成必需检查，PR 会一直挂起；而且它只能整个跳过，`tools/check.py` 里的笔记校验、`.meta` 和空白检查对文档 PR 仍然有用。
- **文档 PR 凭判断直接合并，不改工具** — 不需要任何改动。但"这算不算文档"每次由人或代理临时判断，`tools/` 和 `.gitattributes` 这种边界情况迟早判错；写成有测试的规则，判断才一致。
- **把 `namecheck` 自测改成多核并行** — 本机 15 核，理论上能从 386 秒降到一分钟内。但它的 86 个用例共用一份夹具，依次修改再还原，并行要给每个工作线程复制夹具，并把 1090 行的用例注册改成可以重复执行。工作量和风险都比按路径跳过大，而按路径跳过之后，大多数 PR 本来就不跑它。留作以后需要时再做。
- **自测在 `Assets/Scripts` 改动时全部跑** — 规则最简单，肯定不漏。但最近 50 个合并 PR 里这条规则会新增 19 个自测运行，精确集合只新增 10 个；多出来的 9 个改的脚本自测根本不按名字读。CI 上每次自测是 4 个并行 job、每个 13–23 分钟，这 9 个约多花 470–830 runner-minutes，而夹具真正过时只在 `main` 上多暴露一次同样的运行。所以选精确集合。
- **让 `namecheck` 用 Roslyn 输出 `Script` 文件清单，`affected.py` 调用它** — 最权威：字符串常量、辅助函数和 `partial` 都由编译器解析。但 `plan` job 只装 Python，不装 .NET；为一条选择规则加 `setup-dotnet`、还原 NuGet 并编译名字检查器，比现在用 `csharp_index` 的分词器（本机约 2 秒，见 Verification）慢一个数量级。`csharp_index` 本来就是给没有 .NET SDK 的检查用的结构读取器，这里再用一次，不引入第二套语义；真正的 C# 规则仍由 Roslyn 检查器负责。

## Consequences

- **收益**：不碰 `tools/namecheck/` 和 `tools/format/` 的 PR，GitHub 检查从约 10 分钟降到约 1 分钟。笔记、文档、工作流和大部分工具 PR 不再占用集成 Editor。纯文档 PR 本地跑过 `tools/check.py` 就能合并。
- **代价与已知上限**：规则判错时，PR 会漏掉它需要的检查。`main` 上的完整运行和每晚的 Linux Unity 任务会在合并后发现问题，但那时已经在主线上，需要修复提交。自测只覆盖 `SelfTest.cs` 里的字面路径和 `Script` 名字；没有以字面量出现的夹具依赖（例如通过常量或辅助方法拿到的目录）仍只在 `main` 上暴露。Unity 开始读仓库里的新路径（像 `tools/physics-replay/` 那样）时，必须同时更新 `UNITY_AFFECTED_PREFIXES`，否则改那个路径的 PR 会跳过 Unity 检查。

## Verification

- `python3 -I tools/check.py` 运行 `tools/ci/test_affected.py`：文档和工具路径跳过 Unity，`Assets/`、`Packages/`、`ProjectSettings/`、`tools/physics-replay/`、`.gitattributes`、未知路径和 `Assets/` 下的 `*.md` 要跑；空列表时所有检查都跑，改动 `affected.py` 或 `checks.yml` 时 GitHub 上的检查都跑而 Unity 不跑；`any` 对纯文档为 `no`。自测那条规则：`Assets/Scripts/Game/Ui/Button.cs`、`Assets/Scripts/Game/Core/GameManager.LevelFlow.cs` 和 `Assets/Prefab/PartButton.prefab` 选中自测，`Assets/Scripts/Game/Ui/ButtonAnimation.cs` 和纯文档不选中；`tools/analysis/test_structural_readers.py` 证明 `partial` 分组跨文件、同名异命名空间不合并。
- 用 `origin/main` 上最近合并的 PR 核对：#226（笔记、`AGENTS.md`、`docs/`）的 `any` 为 `no`；#213（只有 `Assets/`）要跑 Unity，不跑自测。2026-12-12 用 `origin/main` 的 `ae7d26d4` 往前 50 个合并提交的第一个父提交 diff 统计：旧规则选中 21 个，新规则 31 个（新增 10 个，含 #579、#583）；改成对任何 `Assets/Scripts/` 改动都跑会新增 19 个（合计 40 个）。`affected.py namecheck-selftest` 在本机约 2 秒（`csharp_index` 分词 + `CodeIndex` 的 `partial` 分组）。
