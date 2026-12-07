# Agent Note: 让 CoreCLR 的单精度数学函数与 IL2CPP 逐位相同

Status: implemented

## Problem

6.7 与 7.0 的 CoreCLR 播放器在统计层有 3 个蓝图超出 IL2CPP 发行版的容差（`episode_1_cave/level_33/three-star` 50/50 → 0/50，`episode_5_cave/scenario_97/one-star` 50/50 → 0/50，`episode_3/test10/three-star` 49/50 → 38/50）。严格层 607 行里有 21 行在 120 步内就不同，见 [#264](https://github.com/NewbieXvwu/rise-and-swine/pull/264) 的 Unity 7.0 主线笔记。代码模组要靠 CoreCLR（[桌面脚本后端](../../proposed/architecture/2026-12-05-desktop-scripting-backend.md)），这个差异不消除就发不了 CoreCLR 版。

原因在托管代码，不在 PhysX。6000.7.0b11 的 `Unity.IL2CPP.dll` 有一张内建函数表，把 `UnityEngine.Mathf::Sin/Cos/Tan/Asin/Acos/Atan/Atan2/Pow/Exp/Log/Log10`（以及 Sqrt/Abs/Ceil/Floor/Round）在调用处直接编成 C 的单精度函数 `sinf` … `powf`、`expf`。Mono 和 CoreCLR 执行 `Mathf` 自己的实现 `(float)Math.X((double)x)`，双精度算完再舍入，个别输入差最后一位。Sqrt、Abs、Floor、Ceil、Round 两种算法结果相同。#201 的浮点探针只测了加减乘，没有覆盖这些函数。

第二层原因：IL2CPP 生成的 C++ 由 clang 编译，参数是常量时 clang 会在调用处化简。`Pow(x, 0.5f)` 编成 `sqrtf`（Darwin 默认不设 errno），`Pow(x, 2f)` 编成 `x * x`，`Pow(x, 1f)` 编成 `x`，`Pow(2f, x)` 编成 `exp2f`，参数全是常量的调用在编译期按双精度算好。

## Decision

- `RiseAndSwine.Core.FloatMath` 提供 Sin、Cos、Tan、Asin、Acos、Atan、Atan2、Pow、Exp、Log、Log10。定义了 `ENABLE_CORECLR` 时调用 `System.MathF`，它在 CoreCLR 上调用的就是 IL2CPP 用的那批 C 单精度函数；其余情况调用 `Mathf`，IL2CPP 编出的仍是同一个 `powf(a, b)` 调用，Mono（6.7 Editor）不变，仓库里的 Editor 回放基线不用重录。这些方法不加 `AggressiveInlining`：内联后 clang 可能对常量参数另行化简，与实测时的普通调用不同。
- 第一方游戏代码里原来的 `Mathf` 超越函数调用全部改成 `FloatMath`（38 个文件里 100 处调用）。另有 6 处常量指数改写成 IL2CPP 实际编出的形式：`MotorWheel`、`StickyWheel` 的力衰减和 `Bird` 的 `Pow(x, 0.5f)` 改成 `Mathf.Sqrt(x)`，`Rope` 的 `Pow(x, 2f)` 改成 `x * x`，两个滚动列表的 `Pow(x, 1f)` 改成 `x`。这种改写不是机械等价：clang 把 `powf(x, 0.5f)` 编成 `fabsf(sqrtf(x))`，并把 -inf 修正成 +inf，所以 `Mathf.Sqrt(x)` 只在 x ≥ +0 时与它逐位相同（`Mathf.Sqrt(-0f)` 是 -0，-inf 得 NaN）；`x * x` 要求 x 没有副作用。这 6 处的参数都在这个范围内（力衰减是 `1 - |速度| / 最大速度`，`Bird` 是计时器乘 17，`Rope` 是链节距离）；以后的调用点不能照搬，要先确认定义域。
- `DesktopGraphicsPipeline` 的 `Pow(2f, -RcasStops)` 也改成 `FloatMath.Pow`：在 [-2, 0] 内全部 1,073,741,825 个 float 上，Apple libm 的 `exp2f(x)` 与 `powf(2, x)` 逐位相同（本机 C 程序穷举），IL2CPP 的结果不变。`BeamLightMask` 的 `Sin/Cos(0.7853982f)` 同理，`sinf`、`cosf` 与双精度舍入的结果都是 `3f3504f3`。
- `tools/namecheck/FloatMathChecks.cs` 把规则变成检查：第一方代码里，除 `FloatMath` 类内部外，不许出现 `Mathf` 或 `MathF` 的这些函数（调用、方法组、`using static` 和别名都算）；任何地方的 `FloatMath.Pow` 都不许用常量指数 0.5、1、2。`System.Math`（双精度）不在检查范围：IL2CPP 把它映射到 C 的双精度函数，CoreCLR 调用的也是它们，两边一致。
- 第三方代码（e2d、MentalTools）不改也不检查。e2d 只在 Editor 里生成地形；MentalTools 的 `Bezier` 在夜间关卡生成光照区网格时调用 `Mathf.Pow(x, 2f)` 和 `Mathf.Pow(x, 3f)`，后者理论上仍可能让 CoreCLR 差一位。验收的全量严格回放会暴露它，届时再决定替换 MentalTools 还是另加例外。

### 每个蓝图的首个分歧步

诊断分支 [#335](https://github.com/NewbieXvwu/rise-and-swine/pull/335) 的 `FloatMath` 会记录单双精度结果不同的调用。分歧步来自 run 47681957816（13 个蓝图 × 1000 步），每一行都正好有一处调用在那一步结果不同：

| 蓝图 | 首个分歧步 | 那一步的调用 |
| --- | --- | --- |
| `level_33/three-star` | 141 | `MotorWheel` 假轮摆动的 `Sin` |
| `test10/three-star`、`test10/three-star-3`、`level_33/one-star` | 63、56、647 | `CartWheel` 假轮摆动的 `Sin` |
| `scenario_97/one-star`、`episode_6_level_8/one-star` | 41、1 | `Rope` 拉伸的 `Pow(x, 0.75f)` |
| `episode_6_level_iii` 两个蓝图 | 第 1 步之前 | `Bridge.OnDataLoaded` 的 `Atan2` |

假轮摆动只改轮子刚体的子节点 `m_fakeWheelPivot.localRotation`，却会让刚体旋转差几个 ulp，所以它是发行版手感的一部分，修复要逐位复现它，不能删掉。

## Alternatives considered

- **所有调用都过包装，常量指数也一样** — 最省事，规则最简单。诊断分支 v1 就是这样（run 47694065632）：CoreCLR 与 IL2CPP 13 行全同，但 IL2CPP 自己在 `level_33/three-star` 第 127 步变了，因为包装让 clang 看不到常量指数 0.5，`powf` 得 `3f33c6a6`，发行版的开方是 `3f33c6a7`。违反"IL2CPP 发行版逐位不变"，否决。
- **在 CoreCLR 的游戏命名空间里另定义一个同名 `Mathf` 类遮住 `UnityEngine.Mathf`** — IL2CPP 编译看到的源码完全不变，不用逐处改调用。但同一行代码在不同后端绑定到不同类型，模组作者和读代码的人看不出来，违背可读性目标；常量指数的化简在 CoreCLR 上也照样要特殊处理。否决。
- **只改出问题的 4 处调用** — 改动最小。但其余约 100 处调用同样在单双精度上不一致，换一组关卡或模组就会重新出现，而且没有检查能防止新代码再写回 `Mathf.Sin`。否决。
- **Mono 也改用 `MathF`** — 能让 6.7 Editor 更接近发行版。但 Editor 从第 1 步起就因 Mono 的双精度中间值与 IL2CPP 不同，这一处改了也对不齐，反而要重录 `osxeditor-arm64` 严格基线。否决。

## Consequences

- **收益**：在诊断分支上，CoreCLR 与 IL2CPP 播放器在全量 698 行严格回放（120 步）中逐位相同（run 47697262135）；CoreCLR 统计层在 3 个超容差蓝图加 test16 共 14 个蓝图、700 次尝试上与 6.7 IL2CPP 基准都是 350/700 通关，0 个超容差（run 47697291985）。代码模组可以对准 CoreCLR 发布，手感门槛不再挡路。
- **代价与已知上限**：每次三角、幂、指数、对数调用多一层非内联的函数调用；IL2CPP 下常量参数不再在调用处折叠，所以这类调用要按检查改写。若以后 Unity 改了 IL2CPP 的内建函数表、改了 clang 化简规则，或 CoreCLR 的 `MathF` 不再调用系统 libm（例如换成托管实现），必须用全量严格回放重新验证。Unity 自己的 C# 里调用 `Mathf` 超越函数的地方同样会在后端之间不一致，`FloatMath` 管不到：`Slingshot` 每帧用 `Quaternion.RotateTowards` 转弹弓皮兜，它内部经 `Quaternion.Angle` 调用 `Mathf.Acos`。这只影响皮兜的显示旋转，不进物理；以后若有这类 Unity API 的结果进入物理，要单独处理。

## Verification

- 每次 `python3 -I tools/check.py` 都会运行 `tools/namecheck/FloatMathChecks.cs`；自测（`--self-test`）覆盖直接调用、`using static`、方法组、常量指数（字面量、const 局部变量、const 字段），以及 `FloatMath.cs` 里第二个类型不享受豁免。
- 验收：`macos-release.yml` 以 `strict_replay=true` 跑全量严格回放，IL2CPP 播放器的每步哈希要与 main 的对照 run 47716841745 逐行相同，CoreCLR 播放器要与 IL2CPP 播放器逐行相同。
