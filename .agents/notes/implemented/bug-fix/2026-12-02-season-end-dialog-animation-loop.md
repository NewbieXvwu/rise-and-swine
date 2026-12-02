# Agent Note: 修掉组件切换冒烟测试抓到的两处报错

Status: implemented

## Problem

新的界面冒烟测试（见 [组件切换界面的 PlayMode 冒烟测试](../testing/2026-12-02-cutover-screen-smoke-tests.md)）在 main 上第一次打开两个界面就失败了：

- **赛季结算**：`SeasonEndDialog` 的 BarrelPig 已经从 `SkeletonAnimation` 切换到 `SpineCompactPlayback`，但 `AnimationLoop` 仍然只有一个 `SkeletonAnimation skeletonAnimation` 字段，预制件里的这个引用是 `fileID: 0`。`AnimationLoop.Start` 和 `Update` 直接访问 `skeletonAnimation.state`，于是打开对话框后每帧抛 `NullReferenceException`。
- **选关**：全新存档里 S-M 沙盒是锁定的，`SandboxLevelButton.Start` 走正常的解锁对话框分支，却在这里调用 `Debug.LogError("SandboxLevelButton S-M")`。这不是错误状态，是一条会污染日志、让“界面不能打 error”的冒烟断言失败的遗留调试输出。

## Decision

- `AnimationLoop` 增加 `[SerializeField] private SpineCompactPlayback compactAnimation;`，优先使用它；没有它时回退到旧 `SkeletonAnimation`，两者都没有才报一次错。`Start`、`Update`、`End` 回调和 `OnDestroy` 都走同一个选择，事件订阅前先退订，避免重复。
- `SeasonEndDialog.prefab` 里 `AnimationLoop.compactAnimation` 指向同一 GameObject 上的 `SpineCompactPlayback`（`&3953231904693000026`），旧 `skeletonAnimation` 保持 null。
- 删除 `SandboxLevelButton.Start` 里那条 `Debug.LogError`，保留它下面的解锁对话框逻辑；注释说明锁定是正常状态。

## Alternatives considered

- **只让测试接受这两条错误** — 能让 PR 在 main 上变绿，但会把一个每帧抛出的空引用和一条正常路径的 error 永久留在日志里，正是任务要求不要做的 paper over。
- **把 `AnimationLoop` 整个改成只支持 `SpineCompactPlayback`** — 代码更短；但 `AnimationLoop` 是通用组件，未切换的预制件还需要旧路径，直接删掉会让以后的数据切换失去回退。
- **给 `AnimationLoop` 加一个抽象接口** — 两套 AnimationState 的类型和事件签名不同，引入接口会牵动 Spine 运行时；本 PR 只需要让这个唯一的使用者同时支持两代。
- **只修 `AnimationLoop`，把 S-M 的 `LogError` 留给另一个 PR** — 测试在全新存档里仍会失败；这条日志是同一轮冒烟发现的独立小问题，顺手修掉可以让新测试在 main 上保持绿色。

## Consequences

- 赛季结算的 BarrelPig 重新开始播放 `BarrelIdle` 并在结束后按 `interval` 循环；打开结算框不再刷异常。
- 全新存档的 S-M 按钮只显示解锁对话框，不再写错误日志；正式玩家的日志里少一条噪音。
- `AnimationLoop` 如果两个播放器都没绑定，会报一次明确错误并停在那里，不会每帧重复。
- 没有玩法、物理或存档变化；两处修改都只影响日志和已经坏掉的界面动画。

## Verification

```sh
python3 -I tools/check.py
Unity -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode -testFilter CutoverScreenSmokeTests -testResults /tmp/cutover.xml
```

本机结果：`EveryCutoverScreenRuns` 32.73 秒通过，赛季结算和选关两个 stage 都没有 error/exception。
