# Agent Note: 删除无剪辑 Animation 组件和 VideoAdButtonShow

Status: implemented

## Problem

遗留动画清单里有 17 个 `UnityEngine.Animation` 组件只有空剪辑槽和空默认剪辑，还有 `VideoAdButtonShow.anim` 没有任何序列化引用或运行时调用者。它们不播放任何内容，却会出现在以后的 A2 计数、转换器和 namecheck 里，让“还剩多少旧组件”失真。

## Decision

- 删除 7 个 Amazon 奖励预制体里的 13 个空 `Animation`：`dailyreward` 1 个、`rewardbundle`/`rewardnightvision`/`rewardsuperglue`/`rewardsupermagnet`/`rewardsupermechanic`/`rewardturbocharger` 各 2 个。
- `MainMenu.unity` 的 4 个空组件（`DailyRewardDayCenter`、`DailyRewardDayNext`、`DailyRewardDayPrev`、`RewardDialog`）在 #140/#164 合并后单独删除；只删空的 `Animation` 块和 GameObject 的 `m_Component` 引用，不重存整个场景。
- 删除 `Assets/AnimationClip/VideoAdButtonShow.anim` 及其 `.meta`。全树没有 GUID 引用，清单里也是 0 个 owner。
- `RewardDialog.ClaimRewardSequence` 仍然按 `GetComponentInChildren<Animation>()` 取组件；删除后返回 null，走现有的 `if (rewardAnim != null)` 分支，行为与空剪辑的 `Play()` 等价。

## Alternatives considered

- **保留空组件**：没有运行时效果，只会让旧组件统计和后续转换器继续处理死数据。
- **把空组件改成 `AnimationPlayback`**：仍然没有剪辑，没有意义，还会增加一个运行时组件。
- **本 PR 一并处理 MainMenu**：会和 #140 的同一场景文件冲突；按批次纪律推迟，后续 cleanup PR 处理。

## Consequences

- Amazon 奖励预制体少 13 个旧组件；旧组件总数下降 13。
- `VideoAdButtonShow.anim` 删除后，A2 旧剪辑从 52 降到 51；没有脚本、预制体或场景引用。
- 新增 EditMode 测试锁定这 7 个预制体没有 `Animation`、`MainMenu` 的四个旧 fileID 不再出现，并确认剪辑不再能被 `AssetDatabase` 找到。
- 12-10 起 `ClipLessAnimationCleanupTests` 已删除：namecheck 扫描全部 prefab 和场景、不许出现旧 `Animation` 组件，覆盖了它的前两个断言；7 个 prefab 能按路径加载改由 `AmazonRewardResourceTests` 守住（[删掉只为一次迁移写的测试](../testing/2026-12-10-prune-temporary-tests.md)）。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- EditMode `ClipLessAnimationCleanupTests`：3/3。
- 完整 PlayMode：51/51 通过（83.91 秒）。
- 完整 EditMode：112/112 通过。
- 严格物理回放 `PhysicsReplayTests.Strict`：上一批 1/1 通过；本次只删空组件，未改物理路径。
- 打包 player 未重跑：删除的是无剪辑组件和一个无引用剪辑，没有场景或渲染变化；PlayMode 套件覆盖奖励弹窗代码路径。
