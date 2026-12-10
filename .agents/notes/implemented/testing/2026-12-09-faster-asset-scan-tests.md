# Agent Note: 三个最慢的 Edit Mode 资产扫描测试提速，断言不变

Status: implemented

## Problem

本机 Unity 检查里快的 Edit Mode 测试（`Uncategorized`）平均每次 288 秒（12-08 08:06 到 12-09 07:17 的 24 次检查，215–420 秒）。按集成 worktree 最近一次运行的逐测试时长（`Logs/local-unity-check/editor.json`），四个测试占了 446 个测试 262 秒里的 167 秒：`WorldTextLayoutTests.TextMeshMatchesTheLayoutModel` 99 秒，`AnimationNameTests.AnimationCurvesResolve` 25 秒、`AnimationEventsHaveReceivers` 22 秒，`BakedLevelReferenceTests.BakedLevelsReferOnlyToWhatTheirLoadersKeep` 20 秒。Play Mode 的慢测试（`Batch1CrateTests` 三个共 63 秒、`BuildUiSampleTests` 40 秒、`CutoverScreenSmokeTests` 32 秒）是真实场景里按游戏时间走完的端到端流程，缩短它们就要改游戏时间或流程，这里不动。

## Decision

三处改动，被检查的东西和断言都不变：

- **`WorldTextParity.ValidateLegacyModel` 的像素比较不再分配内存。** 原来每个像素调用 `Mathf.Max(caseWorst, r, g, b)`，四个参数的重载是 `params int[]`，每个像素分配一个数组；每个用例渲染两张最宽 4096 像素的图，约 500 个用例。改成 `LargestChannelDifference` 里逐通道比较，结果是同一个最大值。
- **`NameGuardAssets.ForEachPrefabUsing` 按依赖图反向找用到目标的 prefab。** 原来对 2,455 个 prefab 各调一次 `AssetDatabase.GetDependencies(path, true)`，共享的材质、贴图、字体被反复遍历。现在从全部 prefab 出发，每个资产只读一次直接依赖（`GetDependencies(path, false)`，共 4,425 个资产），建反向边，再从目标资产反向广度遍历。递归依赖本来就是直接依赖的传递闭包，结果是同一组 prefab。
- **`BakedLevelsReferOnlyToWhatTheirLoadersKeep` 按模板记住递归依赖。** 原来每个 loader 对它的全部模板和引用调一次 `GetDependencies(paths[], true)`；277 个 loader 共用大部分模板。几个资产一起问的结果就是各自结果的并集，所以按路径缓存单个资产的递归依赖再取并集。缓存只在这一个测试里有效，测试之间不共享（别的测试会改资产）。

## Alternatives considered

- **按输入缓存这些测试的结果**（只在相关资产变了时才跑） — 已在[本机 Unity 检查提速](../process/2026-12-07-local-check-speed.md)里否决：这类测试读遍 prefab、字体和代码，输入没法由已有规则准确列出。这里只让测试本身变快，每次照跑。
- **降低 `ValidateLegacyModel` 的渲染分辨率或减少用例** — 会更快，但比较的就不是同样的像素了，削弱测试。
- **在多个测试之间共享依赖图** — `AnimationEventsHaveReceivers` 和 `AnimationCurvesResolve` 能再省约 1 秒。但两次调用之间可能有测试改过资产，共享的图会过时；每次调用重建只要 1 秒。
- **Play Mode 端到端测试提速** — 见 Problem：要改游戏时间或流程，等于改了它们测的东西。

## Consequences

- 12-09 同一个 Editor、同一个会话里各跑一次（先 origin/main a61aa6758，再本分支）：`TextMeshMatchesTheLayoutModel` 89.7 → 14.6 秒，`AnimationCurvesResolve` 25.4 → 4.0 秒，`AnimationEventsHaveReceivers` 22.1 → 1.2 秒，`BakedLevelsReferOnlyToWhatTheirLoadersKeep` 20.4 → 10.0 秒，合计 157.6 → 29.8 秒，每次本机检查少约 2 分钟。四个测试改动前后都通过。
- 等价性实测（同一会话，在 origin/main 上用 `script eval` 并排跑两种算法）：以全部 75 个 `.anim` 为目标，递归依赖找到 713 个 prefab，用时 20.6 秒，依赖图找到同样的 713 个，1.2 秒；以 2 个带事件的动画为目标，两种都是同 1 个 prefab；277 个 loader 的模板依赖，整组调用与逐个缓存取并集得到的集合没有一个不同（8.9 秒对 0.1 秒）。
- 代价：`ForEachPrefabUsing` 依赖"递归依赖等于直接依赖的传递闭包"这一点。Unity 改变 `GetDependencies` 的语义时要重新确认；上面的等价性 eval 可以照着重跑。
