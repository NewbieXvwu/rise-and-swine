# Agent Note: 联机严格只读，用精简 REST 客户端替换 PlayFab SDK

Status: implemented

## Problem

原版通过 PlayFab 正式服（title `27DC`）联机。反编译后 `CustomId` 被写死成 `"HatchID"` 且 `CreateAccount=true`，所有 fork 玩家共用同一个账号，这个账号已冲上蛋糕赛排行榜第一，并且每次登录都会用服务器统计覆盖本地进度。服务器至今仍在运行，还有官方版玩家在用，所以 fork 不能往上面写任何东西。

## Decision

- 每次安装生成一个随机 ID（`PlayerPrefs["hatch_install_id"]`），以 `CreateAccount: true` 登录——这是唯一允许的"写入"，按设计接受。这个键在 Windows / Linux 改名时会被迁移，见 [改名与存档迁移](2026-11-30-product-name-and-save-migration.md)。
- 只保留读取：`GetLeaderboard`、`GetLeaderboardAroundPlayer`、`GetPlayerStatistics`、`GetUserData`、云脚本 `fetchOpponentReplay` / `fetchCakeRaceWeek`，另加 `GetTitleData`（读猪王最爱零件的种子，不读会改变蛋糕赛计分）。所有上传、写统计、改显示名的调用已删除。
- 服务器数据不再写入本地 `GameProgress`；`HatchManager.PlayerIsReady` 不再从磁盘重新加载存档。
- 525 个文件的 PlayFab SDK、Ionic 和 PlayFab 自带 JSON 库被 `PlayFabRest.cs`（`UnityWebRequest` + Newtonsoft `JObject`，按不变区域设置解析数字）取代；任何解析或云脚本错误都恰好回调一次 `onError`。
- `NetworkManager` 不再解析 Rovio 的 DNS，改为对 title 端点发 HEAD 请求并缓存 10 秒；首次检查前缓存视为无效（曾因 `lastCheck = -1` 在启动后 9 秒内误报离线）。
- 蛋糕赛菜单等待登录完成；关闭后迟到的回调被丢弃；同一赛季只结算一次（`cake_race_rewarded_week`）。
- 界面提示"你的成绩不会上传到服务器。"（8 种语言），居中在开始按钮上方。
- Rovio 外链删除或改指向本仓库。

## Alternatives considered

- **保留 SDK、只删写调用** — 改动最小；但 SDK 有 525 个文件、依赖旧 `WWW` 和 Ionic，写接口仍在构建里，随时可能被误用。
- **完全断开联机** — 最安全；但会失去仍在运行的蛋糕赛对手和排行榜，所以选择只读，并另做了 [离线蛋糕赛](2026-11-29-offline-cake-race.md) 兜底。

## Consequences

- **收益**：fork 不再污染官方服务器，也不会覆盖玩家本地进度；网络层只剩约 300 行。
- **代价与已知上限**：玩家不上传成绩，所以永远没有服务器名次，原来按名次发的赛季奖励失效（经济调整里改为按本周本地胜场发放）。PlayFab 云脚本源码看不到，只能从调用方式推断它是只读的。不要用游戏本身去测联机的写路径。
