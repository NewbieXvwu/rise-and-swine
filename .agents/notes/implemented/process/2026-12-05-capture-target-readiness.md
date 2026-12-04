# Agent Note: 截图目标的就绪条件：工具提示与蛋糕赛

Status: implemented

## Problem

`text/tooltip` 和 `text/ingame/CakeRace` 两个截图目标在 main 上一直失败：前者在 `Load()` 里等不到场景，后者在 `Capture()` 里等不到目标就绪。

- `text/tooltip` 等的是 `SandboxLevelSelection` 场景。但 `GameManager.LoadSandboxLevelSelection()`（`Assets/Scripts/Assembly-CSharp/GameManager.cs:609`）打开的是翻到沙盒页的 `EpisodeSelection`，所以等待永远超时，报 "scene did not finish loading"。这个条件是写这个目标时（f9f44f80）就写错的，不是后来的回归。
- `text/ingame/CakeRace` 走 R-1 的自动驾驶构建。蛋糕赛的建造 UI 只放该赛道自己的零件，`BuildPart` 会在第一个缺少的零件上每帧抛异常，构建永远完不成，于是报 "target did not become ready"。

两个都不是 #247/#254/#255 的回归：失败最早出现在 909f48c3，早于 #254 和 #255 合并。

## Decision

- 工具提示目标改为等 `EpisodeSelection`（仍然等 `Loader.isLoadingLevel` 结束），失败信息改成 "no TooltipInfo on the sandbox page of the episode selection"。
- 蛋糕赛目标不再从只有 Editor 才有的资产路径读 R-1 蓝图，而是从关卡自己的数据构建：`BuildCakeRaceBlueprint` 按一星蓝图逐个零件放到蛋糕赛的网格上，和蛋糕赛结束界面的预置车一致；`PinCakeRaceTrack` 先把赛道固定成 R-1 的第一条，免得只读最后一次选中的赛道；目标退出时把被替换的 contraption 和国王最爱的零件恢复原样。
- `capture.py` 的启动 `script eval` 给 300 秒，和本机 Unity 检查一致：编辑器第一次导入时 30 秒不够。

## Alternatives considered

- 保留 Editor 资产路径（`Assets/TextAsset/Level_Race_01_contraption.bytes`）：只能在有 Editor 的路径上用，把截图工具绑在 Assets 的目录结构上，而且旁边就得复制一份 `#if UNITY_EDITOR` 里的零件构建逻辑。
- 让自动驾驶构建失败后继续：构建是逐帧抛异常的，继续只会把半辆车交给比赛，截出来的不是真实的结束界面。
- 只改等待条件、不动赛道：`CakeRaceKingsFavorite` 的预置零件和赛道选择都依赖菜单流程，强制开赛时两者都不存在，构建仍然会缺件。

## Consequences

- 两个目标都靠关卡数据和 UI 自己的路径就绪，不再依赖 Editor 专用资产；代价是蛋糕赛目标要自己构建零件，逻辑比原来长，集中在新加的 `BuildCakeRaceBlueprint` 里。
- 证据：`/private/tmp/rs-capture-fix/fix-only.txt` 里两个目标都成功截图；`fix_text_cakerace_Complete.png` 与 `main_text_cakerace_Complete.png` 对照过。
- 这两张截图和临时目录在 PR 合并后删除，`~/rs-logs/downloads.md` 里有记录。
