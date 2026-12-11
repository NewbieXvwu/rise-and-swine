# Agent Note: 风格基线按源文件拆成一文件一份

Status: implemented

## Problem

[H3 风格基线](../../../../tools/namecheck/README.md#h3-style-ratchet)原来是一个文件 `tools/namecheck/known-style-debt.txt`，约 1,950 行，每行 `路径|类别|计数`，按路径排序。H2/H3 的改名 PR 几乎都要删改其中几行；两个 PR 改的是不同源文件，但它们的行在排序后常常相邻，Git 按行三方合并时就会冲突。结果是：本地 Unity 合并队列（`tools/ci/local-unity-check.sh 238 239 …`）里的批次被冲突拆开，PR 退回单独跑（每次约 45 分钟），作者还要手动合并 main 再重新生成基线。基线是冲突热点第一名。

## Decision

- 基线改成目录 `tools/namecheck/style-debt/`：每个有债务的源文件一份 `style-debt/<源文件路径>.txt`（例如 `style-debt/Assets/Scripts/Game/Levels/LevelLoader.cs.txt`），内容是按类别排序的 `类别|计数` 行，路径由文件名表达。原来的 `# categories:` 头移到 `style-debt/categories.txt`，一行一个类别。
- 两个 PR 只有改到同一个源文件时才会改到同一个基线文件，而那种情况源文件本身也会冲突。新增类别才改 `categories.txt`，很少见。
- 约束一条不少：精确计数（多了报带行号的增长，少了要求重新生成）、相对 Git 基准只许减少（`git diff -M` 和 `.cs.meta` 的移动照旧把名额带到新路径）、封死的类别不能回来。新增的格式约束：每个文件必须与 writer 写出的字节完全相同（排序、无注释、`categories.txt` 也要完整）；空文件、`style-debt/Assets/` 以外的文件（`categories.txt` 除外）、不以 `.txt` 结尾的文件都报错；源文件删除或移动后留在旧路径的基线文件按过期或增长报错。
- `--write-style-baseline` 写出新布局：删掉没有债务的源文件对应的基线文件和因此变空的目录，只重写字节变化的文件。源文件只改了大小写时，writer 用 `git mv -f` 改基线文件名：在大小写不敏感的 macOS 文件系统上，删了重写或 `git add` 都改不了 Git 记录的大小写，Linux CI 上就会对不上。Git 基准上的基线用一次 `git ls-tree` 加一次 `git cat-file --batch` 读出，不按文件起进程。
- 工作区的基线文件带 UTF-8 BOM 时报错；读 Git 基准时去掉 BOM，免得第一行的类别名多一个 BOM、同样的行被当成增长。
- 给了 `--style-base` 就一定比较：基准上没有新布局时读旧单文件 `known-style-debt.txt`（按 writer 会写的文件换算），两样都没有就报错，不再静默跳过。旧格式的读取只为 #332 之前分出的分支保留（`check.py` 用 merge-base 作基准），没有这样的分支后删掉。
- 迁移是单独一个机械提交：脚本把旧文件逐行拆开；在迁移前的 main 上用 writer 重新生成，结果与拆出的 678 个文件加 `categories.txt` 逐字节相同。
- `tools/format/namespace_pass.py` 改为读这个目录（工作区走文件系统，基准走 `git cat-file --batch`），它的路径改写跳过整个目录。

## Alternatives considered

- **按目录拆（一个目录一份）** — 文件数少（几十个），但 H2/H3 的改名 PR 正好集中在同一个目录里（`Game/Core/`、`Game/Levels/` 这类大目录有上百个脚本），相邻行冲突照旧，只是范围变小。
- **保留单文件，加 `merge=union` 合并驱动** — 零迁移成本。但 union 对计数行是错的：两边都把 `X|field-name|5` 改成不同的值时，union 会保留两行，得到重复条目，而不是正确的合并结果；那时检查只能报“重复条目”，作者照样要手动重新生成。仓库里现有的 union 驱动只用于 `.git-blame-ignore-revs` 这种只追加的文件，基线不适用。
- **不入库，CI 从 main 现算** — 没有冲突，但“只许减少”需要一份基准，按 PR 现算会让基准随 main 漂移，审查也看不到 PR 清掉了多少债务。
- **单文件但每行之间留空行，降低相邻冲突** — Git 的冲突判断以修改块为单位，空行只能减少一部分相邻冲突，排序插入新文件时仍会冲突，治标不治本。

## Consequences

- 收益：改不同源文件的 PR 在基线上不再冲突，合并队列的批次不再因此拆开。PR 的 diff 直接显示改了哪个源文件的债务。
- 代价：`tools/namecheck/style-debt/` 下有约 680 个小文件，目录树镜像 `Assets/`；源文件移动时基线文件也跟着移动（writer 会做）。在 Finder 或编辑器里浏览基线不如一个文件方便，统计总数要用 `cat`/脚本。
- 审查发现初版在基准没有新布局时跳过比较：`--style-base c14b2f48d` 下把计数从 2 改成 3 也能通过，而 #332 之前分出的每个分支本地都会走到这条路。现在读旧单文件，同样的改动报 `baseline grew … (2 → 3)`。
- 进行中的 H2/H3 PR 在它合并后要合并一次 main：旧文件的冲突直接取 main 的版本（已删除），然后运行 `--write-style-baseline` 重新生成。
- `PartTypeUses` 的 `known-part-type-uses.txt` 也是按文件计数的只减清单，但很少改动，这次不拆。
- 声明同一个 `partial` 类型的文件共享额度：组内总数不超过基准时，额度可以在这些文件之间转移，供 H3g 拆文件把债务带到新文件（`PartialGroups.cs`，[partial 拆文件证明](2026-12-08-partial-split-proof.md)）。`known-part-type-uses.txt` 对基准的检查同样按组。
