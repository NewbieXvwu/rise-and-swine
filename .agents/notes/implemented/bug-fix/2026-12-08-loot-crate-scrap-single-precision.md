# Agent Note: 战利品箱废料奖励在 Editor 里按单精度取整

Status: implemented

## Problem

`LootCrateRewards.Slot.GetRewards` 的废料奖励是 `Mathf.RoundToInt((float)scrap * (1f + variation / 100f))`。Unity 6.7 Editor 跑 Mono，嵌入时关闭了 `float32` 优化，float 的中间结果按双精度保留，只在传给 `float` 参数时收窄；发行的 IL2CPP 播放器和 Unity 7.0 的 CoreCLR 每一步都舍入成 float。75 个废料、+6 % 时：

| 步骤 | 单精度（IL2CPP、CoreCLR） | 双精度（Mono） |
| --- | --- | --- |
| `6f / 100f` | 0.059999999 (`3d75c28f`) | 0.06 |
| `1f + …` | 1.0599999 (`3f87ae14`) | 1.06 |
| `75f * …` | 79.49999 (`429effff`) | 79.5 |
| `RoundToInt`（四舍六入五成双） | 79 | 80 |

奖励配置里能出现的 7 种废料数（5、10、12、16、20、35、75）与 `Random.Range(-20, 20)` 的 40 种浮动组成 280 对，只有 2 对两边不同：75 在 +6 %（79 对 80）和 +18 %（89 对 88），都只出现在第 7 槽。

发行版的值是 79：[#358](https://github.com/NewbieXvwu/rise-and-swine/pull/358) 为单精度运行时录的 `slot-rewards-single-precision.txt` 里，第 7 槽第 110 项是 79，与本篇的新夹具逐字节相同；6.7 Editor 录的 `slot-rewards.txt` 在同一项是 80，新旧夹具其余 2,199 项和每行的 `Random.state` 都相同。7.0 canary run [47793300926](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47793300926) 的 `AppConfigTests.SeededSlotRewardsMatchCapturedRandomState` 在索引 22058 报出的差异（期望 80）印证了同一项，但日志只打印期望值，79 本身来自 #358 的夹具。[桌面脚本后端](../../proposed/architecture/2026-12-05-desktop-scripting-backend.md)的浮点探针也测到 CoreCLR 与 IL2CPP 的加减乘逐位相同，Mono 不同。结果是 Editor 里的测试和试玩看到的奖励与玩家拿到的不同。

## Decision

- 这个表达式的每一步都显式转成 float：`Mathf.RoundToInt((float)((float)rewardValue * (float)(1f + (float)(variationPercent / percentScale))))`。运算顺序和常量不变。C# 规定对浮点表达式的显式 `(float)` 会把值舍入到 float，编译器为它生成 `conv.r4`，Mono 在这一步舍入，所以 Editor 得到与 IL2CPP 相同的 79 和 89。双精度有 53 位，满足双舍入定理的条件 53 ≥ 2 × 24 + 2：float 操作数先按双精度计算、再舍入成 float，与直接按 float 计算逐位相同，加、减、乘、除都是如此，所以每步加 `conv.r4` 后与单精度逐位相同，不只是这 280 对。
- IL2CPP 和 CoreCLR 的结果不变：两者的值本来就是 float，`conv.r4` 是恒等转换。
- 本文件里这是唯一一处由 float 运算得到整数的地方（其余 `Convert.ToInt32` 读的是配置整数），没有别的地方需要改。
- `Assets/Tests/AppConfig/Fixtures/slot-rewards.txt` 第 7 槽第 110 项从 80 改成 79，与 7.0 canary 的实测逐字节相同，所有运行时都对照这一份。`AppConfigTests.SeededScrapVariationRoundsInSinglePrecision` 单独断言这一项是 79，失败信息直接说明原因；`ScrapVariationAtPlusEighteenPercentRoundsInSinglePrecision` 用只出 75 废料的合成槽位找到种子序列从不抽到的 +18 %，直接调用 `GetRewards` 断言 89。[#358](https://github.com/NewbieXvwu/rise-and-swine/pull/358) 按运行时分两份夹具的做法由本篇取代。

## Alternatives considered

- **按运行时分两份夹具，游戏代码不动（#358）** — 不碰游戏代码，6.7 Editor 的行为一点不变，理由是物理代码里同样的 Mono 与 IL2CPP 差异已经按后端分别保留基线。否决：奖励不进物理回放，没有要保护的 Editor 基线；分夹具等于在测试里承认 Editor 给玩家拿不到的奖励，而 Editor 里试玩和测试的人看到的应是发行版的值。物理代码的情况不同：Mono 从第 1 步起就和 IL2CPP 不同（[CoreCLR 的单精度数学函数](2026-12-07-coreclr-float-math.md)），逐处加转换既改不完，又要重录 `osxeditor-arm64` 严格基线，那里的取舍不变。
- **把中间值存进 float 局部变量** — 可读性更好。否决：Mono 在关闭 `float32` 时是否在每次存入 float 局部变量时都舍入，取决于 JIT 是否把局部变量留在寄存器里，不如显式转换可靠；而且会改变 IL 的求值形态，IL2CPP 生成的 C++ 差异更大，不便证明不变。
- **提取成一个静态方法再单独测试** — 测试可以直接传 (75, 6)。否决：多一次调用会改变 IL2CPP 生成的代码结构，证明 IL2CPP 不变要比较的就不再只是三处恒等转换；夹具里已有这一项，测试从 seed 序列里取它就够了。

## Consequences

- **收益**：6.7 Editor、7.0 Editor 和 IL2CPP 播放器的废料奖励相同，种子奖励测试在所有运行时对照同一份夹具。
- **代价与已知上限**：6.7 Editor 里 75 废料在 +6 % 和 +18 % 时的奖励变了（80 → 79，88 → 89），这是有意的，玩家的发行版不变。原版 Android 跑 32 位 ARM 上的旧 Mono，它的 float 中间精度没有实测（见[桌面脚本后端](../../proposed/architecture/2026-12-05-desktop-scripting-backend.md)）；本篇以 iOS 原版和本 fork 发行版的 IL2CPP 为准。以后新写的 float 运算再取整，只要不进物理，也应按单精度写；奖励配置改了废料数或浮动范围，要重跑下面的枚举。

## Verification

- IL：`compile-check` 编出的播放器 `Assembly-CSharp.dll` 里，`Slot.GetRewards` 改前改后只差 `div`、`add`、`mul` 后各多一个 `conv.r4`，之后的分支偏移整体后移 3 字节。
- IL2CPP：用 6000.7.0b11 的 `il2cpp --convert-to-cpp` 转换改前改后的程序集（未打开 Unity），`Slot_GetRewards` 只多了三处 `il2cpp_codegen_conv<float,float,float,false,false>`，`libil2cpp/codegen/il2cpp-codegen.h` 里浮点到浮点的实现是 `return (TDest)srcValue;`。把改前改后的这几行连同 libil2cpp 的 `add`、`multiply`、`conv` 定义交给 clang 编成 arm64：`-O1`、`-O2`、`-O3`、`-Os` 以及加 `-ffp-contract=fast`、`-ffast-math` 时，两段机器码逐字节相同；`-O0` 时 `fdiv`、`fadd`、`fmul` 的顺序也相同，只多了恒等函数的调用。
- Mono：用 Editor 自带的 Mono 6.13（`unityjit-macos`）以 `-O=-float32` 运行改前改后的同一表达式，改前在 (75, +6)、(75, +18) 得 80、88（复现 Editor 夹具），改后得 79、89，其余 278 对不变；默认开启 `float32` 时两者都是 79、89。
- `AppConfigTests.SeededSlotRewardsMatchCapturedRandomState` 和 `SeededScrapVariationRoundsInSinglePrecision` 在 6.7（本地 Unity 检查）和 7.0（canary）上都对照 79。
