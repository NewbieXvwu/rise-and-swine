# Agent Note: 删死代码与按 Android 折叠平台分支

Status: implemented

## Problem

反编译代码里有大量永远不会执行的代码：资产和代码都不引用的脚本、已被剥空的单例 prefab，以及 `DeviceInfo.ActiveDeviceFamily` 被反编译折叠成常量 `Android` 后永远走不到的 iOS/PC/OSX 分支。它们干扰阅读，也会误导后续重命名和模组 API 设计。

## Decision

- 用 [`tools/analysis/reach.py`](../../../../tools/analysis/reach.py)（从构建场景、Resources、AssetBundle 出发沿 GUID 和类型名传播）找候选，再对每个候选人工核对字符串引用：关卡 `.bytes` 里的组件名、`MethodCaller` 的 `m_targetComponent`、`GetComponent(string)`、`Resources.Load` 路径、脚本 GUID。
- 平台分支一律**按现在的实际行为（Android）常量折叠**，然后删除 `DeviceFamily` 枚举、`DeviceDependency`、GameCenter/AppRater/PC 更新器单例和 `UnityEngine.Social`。**绝不"修好" `ActiveDeviceFamily` 让它返回真实平台**——那会激活一堆半截代码。`DeviceInfo.IsDesktop` 和 `UsesTouchInput` 是真实判断，保持不动。
- 被移除的组件在资产里改为它在 Android 上本来的结果（例如三个按钮直接设为未激活）。

## Alternatives considered

- **完全信任 reach.py 的结果** — 省时；但它只跟踪类型名，不跟踪扩展方法调用，曾误删 Spine 仍在用的 `SubmeshInstructionExtensions`，靠 Unity 编译才发现。
- **把 `ActiveDeviceFamily` 改成真实平台** — 看起来"更正确"；但会激活从没在这个构建里运行过的 iOS/PC 代码路径，改变行为。

## Consequences

- **收益**：死脚本从 230 个降到个位数，平台相关代码只剩真实判断。
- **代价与已知上限**：核对过程发现成就在这个 fork 里**从来不会推进**——唯一的上报路径依赖从未被创建的 `SocialGameManager`。这是现状，被保留未改；是否恢复本地成就要单独决定。`EpisodeSelection` 里有两个指向不存在方法的分页按钮（本身已未激活），也保留未改。
