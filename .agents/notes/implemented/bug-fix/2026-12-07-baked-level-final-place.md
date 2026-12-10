# Agent Note: 烘焙关卡不再记终态位姿

Status: implemented

## Problem

GitHub Linux 定时运行（Unity 6.7，x64）的 `LevelBakeTests.RebakingEveryLevelChangesNoFile` 在 12-05 和 12-06 两个不同的 main 提交上都失败，失败的是同样的 6 个关卡：`episode_3_cave/level_36`、`episode_4_cave/track_05`、`episode_6/episode_6_level_1`、`episode_6_level_21`、`episode_6_level_25`、`episode_6_level_5`。两次之间这 6 个 prefab 在 macOS 上重烘过，所以不是没重烘，而是 Linux 烘出来的字节和 macOS（Apple Silicon）不同。同一次运行里的 Unity 7.0 金丝雀（也是 Linux x64）只失败其中 3 个（`episode_6_level_5/21/25`）。

这个测试把文件放回原样，失败信息原来只列文件名。加上逐行差异之后（见下），12-07 在 main 加诊断的分支上跑出来，每个文件的第一处差异都在 `BakedLevel.Override.FinalRotation` 上，只差最后一位，例如 `w: -0.70718586` 对 `w: -0.7071859`，`y: -0.022756599` 对 `y: -0.0227566`。

`FinalPosition/Rotation/Scale` 是每条带覆盖的记录在二进制读取器放好并设完引擎值之后的局部位姿，`BakedLevelLoader` 加载时要求自己的副本逐位等于它，否则抛异常并停止加载（[关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)里"放置代码与烘焙时不一致"一项）。旋转来自 `Quaternion.Euler` 和 `Transform` 的原生数学，末位在 Apple Silicon 和 x64 Linux 上不同（推测是原生代码里 FMA 收缩和三角函数实现的差别，没有单独验证）。所以烘焙产物的字节随烘焙机器而变；而且 Linux Editor 或 x64 player 选烘焙数据时，会在这 6 关上抛异常停在半路，二进制路径在同一台机器上没有问题。后一点是从代码推出来的，没有在 Linux 上实际加载过。

## Decision

- `BakedLevel.Override` 去掉 `FinalPosition`、`FinalRotation`、`FinalScale`，烘焙器不再记录，`BakedLevelLoader` 不再在设完引擎值后比较位姿。烘焙关卡里只剩来自关卡数据、模板序列化值和烘焙器自身的数；对现在出货的关卡数据，和机器无关。有一处例外要说清（GPT 审 #355）：`Transform` 只给出部分分量的覆盖，`ObjectDeserializer` 先从活的 `Transform` 取出 `m_LocalRotation`，再只改数据里给出的分量，烘焙器把合起来的值存进 `EngineValue.Value`，所以没给出的分量来自原生代码。现在唯一这样的记录是 `MMSandbox` 的 `DynamicPartBox_003`，只给 z 和 w，放置时欧拉角为零，存下的 x、y 是带符号的零，Linux 重烘结果相同。若以后有关卡在旋转过的记录上只给部分旋转，原生的末位差别就会进入烘焙产物；要堵上，得让烘焙器只存数据里给出的分量，那会改变烘焙格式，等真出现这种数据时再做。
- 放置代码与烘焙时是否一致，交给在同一台机器上加载两遍的两源对比：`PhysicsReplayTests.BakedPilotLevelsMatchBytes` 每次 Unity 检查都跑试点关卡，`BakedLevelsMatchBytes` 在 `tools/ci/affected.py level-parity` 选中时跑全部关卡。它们比较整个场景（每个对象的 `Transform` 都在快照里），比只看带覆盖记录的位姿更全。
- `LevelBaker.CheckRebake` 失败时列出每个文件前几处不同的行（按行号配对）和不同行的总数，二进制文件（地形数据）则列出前几处不同的字节偏移和不同字节的总数（按文本解码时，两个不同的非法字节都成了替换字符，差别会看不见；GPT 审 #355），CI 上看不到烘焙产物时也能知道差在哪里。

## Alternatives considered

- **只让 Linux 不跑全量重烘测试，以 macOS 烘出的字节为准。** 改动最小，main 上的定时运行马上变绿。但加载时的逐位比较仍然在 x64 上让这 6 关停在半路，问题只是被藏起来；烘焙关卡进 bundle 之后 Windows、Linux player 会直接碰到。
- **加载时改成容差比较（差几个 ULP 算相同）。** 能保留加载时的守护，挡住放置代码真正的改动。但参照值仍要写进烘焙产物，字节照样随烘焙机器而变，重烘测试在 Linux 上照样失败；把参照值截短到较少位数，也总有值落在截断边界两侧。
- **只为设过位姿类引擎值的记录保存终态位姿。** 记录少了，但这 6 关的差异正落在旋转上，保存下来的仍是原生数学算出的数，问题不变。

## Consequences

- **收益**：烘焙产物不再取决于在哪台机器上烘，GitHub Linux 定时运行可以跑全量重烘测试；烘焙关卡在 x64 的 Editor 和 player 上不会因为末位差异停止加载。每条带覆盖的记录在 prefab 里少三行。
- **代价**：加载时不再自查位姿，放置代码与烘焙不一致只能由两源对比测试发现，而全量关卡的那项只在改动可能影响烘焙时跑。格式变了，全部带覆盖记录的关卡要用 `LevelBaker.BakeAll()` 重烘一遍。
- 7.0 金丝雀只失败 6 关中的 3 个，说明 7.0 的原生数学在另外 3 关上与 macOS 6.7 碰巧一致；去掉终态位姿后，这一差别不再进入烘焙产物。

## Verification

- 诊断：加诊断后的分支在 GitHub Linux 运行 47781970656 上复现，6 个文件的第一处差异都是 `FinalRotation` 的末位，`.bake.md` 报告和地形段都不变。
- 去掉终态位姿后，`python3 -I tools/ci/compile-check.py` 无错误；重烘之后 macOS 的本机 Unity 检查与 Linux 运行上的全量重烘测试都要通过（见 PR）。
