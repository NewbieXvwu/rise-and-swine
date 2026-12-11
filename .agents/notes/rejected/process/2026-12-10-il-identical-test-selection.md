# Agent Note: 本机 Unity 检查在 IL 证明相同时跳过运行时测试

Status: rejected — 最近 60 次检查只有 1 次能用上（省 983 秒）。三轮审查每轮都在"证明编译的就是 Unity 编译的"这一环找到新的漏洞，要补齐就得把 Unity 编译器的全部输入原样复现一遍，复杂度远超收益

## Problem

本机合并队列是瓶颈。12-09 00:24 到 12-10 10:27 之间真正跑了 Unity 的 60 次检查，测试阶段一共 67536 秒：Edit Mode 快测试 23%、Play Mode 17%、`PhysicsReplay` 回放 10%、parity 覆盖的回放 5%、全量重烘 5%、全量 parity 39%。只要 PR 改了一个 Unity 会读的文件，这些都要跑。想法是：PR 可证明影响不到的测试组，就不跑。

## Proposal

#502 试过的唯一规则：被测 tree（PR 和 main 的合并，或整批的合并）相对 main 只改了 `Assets/` 下已有 C# 文件的内容，而且 `tools/format/compare_il.py` 在 main 那份编译输入快照下比较两边，全部程序集 IL 相同时，不跑 Play Mode 测试、`PhysicsReplay` 和 `PhysicsReplayCoveredByParity` 两组回放、全量重烘和 parity；Edit Mode 的其余测试（NameGuards 在内）和冒烟照跑。证明在后台和 Editor 编译并行，约 45–85 秒。

#502 同时量过、当场否决的几条更窄的规则：
- **按 `.asmdef` 图判断只改了 Editor 代码或测试，就不跑 Play Mode 和回放**：`Assembly-CSharp-Editor` 里的 `CaptureInEditor` 是 `[InitializeOnLoad]`，订阅了 `playModeStateChanged`；`LocalCheckBundles` 构建 Play 模式要加载的 bundle，`LevelBaker` 写出回放要加载的关卡；测试通过 `Type.GetType("…, Assembly-CSharp")` 反射找游戏代码，asmdef 图上一条边都没有。60 次里也只有 1 次能用（437 秒）。
- **只改测试程序集时，只跑改了的那些**：测试共用一个 Editor，留在磁盘、`PlayerPrefs`、`EditorPrefs` 里的状态会跨过 domain reload；60 次里一次也没有。
- **`SimHostInvariance` 只在回放或物理代码改动时跑**：60 次里能省 50 次、共 75 分钟，但它在真实关卡上验证暂停和倒带不改变轨迹，游戏任何地方都可能破坏这一点（selftest 自己举的例子是音效重复限制器读实时时钟）。"相关路径"的清单只能靠猜。

## 三轮审查找到的漏洞

审查者是 GPT-6.2-Astra，审的是 #502 的 dc721bf80、b27155238、3ae17f59e 三个版本。每条都复现过；前两轮的已经在 #502 里修了，第三轮的没有修。

第一轮：
- **证明没比较的程序集**：`compare_il.py` 跳过没有第一方源码的程序集，快照有 30 个程序集，证明只比 28 个。改 `e2dConstants.cs` 里的碰撞深度（`LevelLoader` 会读）会改变物理，证明却说相同。修法是要求每个改动的文件都编进一个被比较过的程序集。（2026-12-10 起 `compare_il.py` 编译并比较快照里所有编译 `Assets` 下文件的程序集，第三方的两个也在内，这个洞已补，见[格式化改写的范围与证明](../../implemented/process/2026-12-01-formatter-passes.md)。）
- **SourceProof 把特性的具名参数先列字段、再列属性**：交换一个字段和一个属性的顺序会被当成相同，可是属性的 setter 可能读那个字段（Mono 下结果从 6 变成 0）。这个漏洞影响项目里所有格式化和改名的 IL 证明，单独留下修复：`fix/sourceproof-attribute-order`。
- **快照的 key 不含编译配置**：快照只按三棵树命名。Editor 换了构建目标或 define，`#if` 下编译的代码就不同。
- **复用**：少跑测试的通过写进了通用的 `passed-trees.txt`，查找时不看覆盖了哪些测试；"main 在同样条件下通过过这些测试"只是假设，没有记录可查。
- **进程**：证明在自己的进程组里，检查收到 TERM 时编译器会活下来，并且用的是固定的临时目录，可能写进下一次运行的目录。
- 小问题：缺少 `.why` 文件时，在 `set -euo pipefail` 下脚本会退出；`LOCAL_UNITY_CHECK_FORCE` 的语义没写清。

第二轮：
- **编译配置的比较不完整**：Bee 给编译器同时传 `.rsp` 和 `.rsp2`，实现只读了 `.rsp`，还把参数排序、把引用目录去掉。只在 `.rsp2` 里加一个 define，证明说 0 different，Mono 跑出来从 1 变成 2，配置检查却说一致。
- **"main 完整通过"的记录 key 不含编译配置**：在另一组 define 下做的完整通过也被拿来用了。
- **记录不区分做过哪些测试**：找到 main 的完整通过记录后，就把重烘和 parity 都跳过，即使这个 tree 选中了它们（比如改了 `LevelLoader.cs`），而 main 那次根本没跑这两项。
- **信号窗口**：在 `Popen` 和装好信号处理之间收到 TERM，新的进程组会活下来。
- **删错目录**：`cleanup` 可能在 `il_work` 初始化之前运行，删掉环境变量带进来的目录。

第三轮（3ae17f59e，未修，决定搁置）：
- **源文件可能出现在 `.rsp2` 里**：一个出现在另一个程序集 `.rsp2` 里的源文件，不会被映射到那个程序集，也不会被比较。
- **响应文件的解析丢了换行**：实现把整个文件按 shell 规则切词，`# comment -define:X` 和下一行单独写的 define 会被比成相等，而 csc 按行解析，注释只到行尾。
- **反向映射的范围过宽**：把快照路径换回原路径时，连快照从没改写过的选项（`/pathmap`）也改了。
- **只比较路径和名字，不比较内容**：同一路径下的引用 DLL 换了内容，或者从父进程继承来的环境变量（如 `LIB`）变了，都看不出来。
- **只有 Skipped 也算通过**：一组测试只返回 Skipped，就会写下一条完整通过的记录。这个洞检查本来就有，不是 #502 带来的，修在 `fix/local-check-require-passed`。

规律：证明要可信，"证明里编译的"就必须和"Unity 编译的"逐字节相同，可 Unity 编译器的输入（全部响应文件按 csc 自己的语法解析、引用 DLL 的内容、编译器二进制、继承的环境、源生成器）比快照留下来的多。补一轮，就露出下一层。再加上"main 在同样条件下完整通过过"这条推理链，每一环都要有记录支撑。

## 测量：为什么不值得

- 60 次里候选（成员只原地改了 C#）15 次；IL 真正相同的只有 1 次：#397 单独跑，省 983 秒（Play Mode 202、回放 107、重烘 82、parity 592）。其余 IL 相同的 PR（#324 #394 #480 #488 #494）和 IL 不同的 PR 排在同一批，或者带着 #483 的 `.gitignore` 改动。
- 第二轮加上的条件（main 要在同样的 checks key 和编译配置下完整通过过），会让命中率再降：批次成员逐个合并时的中间状态、换 Editor 或检查脚本后的第一次检查、紧跟在一次少跑之后的检查，都没有记录可用。
- 要拿到收益，队列还得把候选单独成批，又要改仓库外的队列脚本。
- 代价：`affected.py`、`local-unity-check.sh`、`unity_test_plan.py` 里约 600 行代码和测试，三轮审查，而且仍有第三轮的 P1 没修。

## Alternatives considered

- **继续补第三轮的漏洞**：每一条都能补，比如按 csc 的语法解析响应文件、给引用 DLL 取哈希、比较完整的环境变量。但前两轮已经说明这是在逐项复现 Unity 的编译输入，清单本身无法证明是完整的。收益最多是每 60 次省一次。
- **不自己编译，直接比较 Unity 编出的 DLL**：每次完整通过后，把 `Library/ScriptAssemblies` 下 Unity 自己编出的程序集按 tree 存一份；下次检查编译完后，拿 Editor 编出的 DLL 和 main 那份逐个用 SourceProof 比较。这样编译输入的问题都不存在了（比较的就是 Unity 编出来的东西），只剩"运行时还读了什么"的问题。没有在 #502 里试过。以后重提这个方向时，至少要回答：存档的大小和清理；DLL 中非确定的部分（MVID、PDB 路径），SourceProof 已经忽略；以及上面的复用和"main 完整通过"两条。
- **只在 IL 相同时跳过 parity**：parity 是最大的一块（39%）。但它的前提和整条规则一样，问题也一样多。

## Acceptance criteria

如果有人重提这个方向，至少要做到：
- 被比较的程序集必须就是 Unity 这次编出来的（或者能证明编译器的每一项输入都逐字节相同，包括按 csc 语法解析的全部响应文件、引用 DLL 的内容、编译器二进制和环境变量），而且每个改动的文件都在被比较的程序集里。
- 跳过的依据是 main 在同一 Editor、同一编译配置、同一检查脚本下完整通过过同一组测试的记录；少跑的通过永远不能当完整通过用。
- 每一组被跳过的测试，main 的那次通过都真的跑过并且 Passed（不是 Skipped）。
- 先拿最近 60 次检查量一下命中率，并说明队列怎样把候选排进同一批。

## Risks

- 不做的代价：语法现代化、补注释这类 IL 不变的批次，仍然每次跑完整检查（带 parity 约 25 分钟，不带约 13 分钟）。
- 从 #502 单独留下的两处修复，都不依赖这条规则：SourceProof 按 blob 顺序比较特性的具名参数（`fix/sourceproof-attribute-order`），以及计划里的测试必须真的 Passed（`fix/local-check-require-passed`）。
- 本机检查提速的其余决定，见[本机检查提速](../../implemented/process/2026-12-07-local-check-speed.md)。
