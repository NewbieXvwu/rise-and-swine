# Agent Note: 删除无剪辑 Animation 组件和 VideoAdButtonShow

Status: implemented

## Problem

遗留动画清单里有 17 个 `UnityEngine.Animation` 组件只有空剪辑槽和空默认剪辑，还有 `VideoAdButtonShow.anim` 没有任何序列化引用或运行时调用者。它们不播放任何内容，却会出现在以后的 A2 计数、转换器和 namecheck 里，让“还剩多少旧组件”失真。

## Decision

- 删除 7 个 Amazon 奖励预制体里的 13 个空 `Animation`：`dailyreward` 1 个、`rewardbundle`/`rewardnightvision`/`rewardsuperglue`/`rewardsupermagnet`/`rewardsupermechanic`/`rewardturbocharger` 各 2 个。
- `MainMenu.unity` 的 4 个空组件先不动；该文件由 #140 修改，等它合并后单独处理，避免冲突。
- 删除 `Assets/AnimationClip/VideoAdButtonShow.anim` 及其 `.meta`。全树没有 GUID 引用，清单里也是 0 个 owner。
- `RewardDialog.ClaimRewardSequence` 仍然按 `GetComponentInChildren<Animation>()` 取组件；删除后返回 null，走现有的 `if (rewardAnim != null)` 分支，行为与空剪辑的 `Play()` 等价。

## Alternatives considered

- **保留空组件**：没有运行时效果，只会让旧组件统计和后续转换器继续处理死数据。
- **把空组件改成 `AnimationPlayback`**：仍然没有剪辑，没有意义，还会增加一个运行时组件。
- **本 PR 一并处理 MainMenu**：会和 #140 的同一场景文件冲突；按批次纪律推迟。

## Consequences

- Amazon 奖励预制体少 13 个旧组件；旧组件总数下降 13。
- `VideoAdButtonShow.anim` 删除后，A2 旧剪辑从 52 降到 51；没有脚本、预制体或场景引用。
- 新增 EditMode 测试锁定这 7 个预制体没有 `Animation`，并确认剪辑不再能被 `AssetDatabase` 找到。

## Testing

- `python3 -I tools/check.py`：`All checks passed.`
- EditMode `ClipLessAnimationCleanupTests`：2/2。
- 完整 PlayMode：32/32 通过（16.26 秒）。
- 完整 EditMode：99 个测试，96 通过、3 inconclusive、0 失败（374.22 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（193.29 秒）。
- 打包 player 未重跑：删除的是无剪辑组件和一个无引用剪辑，没有场景或渲染变化；PlayMode 套件覆盖奖励弹窗代码路径。
