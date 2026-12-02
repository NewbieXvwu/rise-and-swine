# Agent Note: 删死代码与按 Android 折叠平台分支

Status: implemented

## Problem

反编译代码里有大量永远不会执行的代码：资产和代码都不引用的脚本、已被剥空的单例 prefab，以及 `DeviceInfo.ActiveDeviceFamily` 被反编译折叠成常量 `Android` 后永远走不到的 iOS/PC/OSX 分支。它们干扰阅读，也会误导后续重命名和模组 API 设计。

## Decision

- 用 [`tools/analysis/reach.py`](../../../../tools/analysis/reach.py)（从构建场景、Resources、AssetBundle 出发沿 GUID 和类型名传播）找候选，再对每个候选人工核对字符串引用：关卡 `.bytes` 里的组件名、`MethodCaller` 的 `m_targetComponent`、`GetComponent(string)`、`Resources.Load` 路径、脚本 GUID。
- 平台分支一律**按现在的实际行为（Android）常量折叠**，然后删除 `DeviceFamily` 枚举、`DeviceDependency`、GameCenter/AppRater/PC 更新器单例和 `UnityEngine.Social`。**绝不"修好" `ActiveDeviceFamily` 让它返回真实平台**——那会激活一堆半截代码。`DeviceInfo.IsDesktop` 和 `UsesTouchInput` 是真实判断，保持不动。
- 被移除的组件在资产里改为它在 Android 上本来的结果（例如三个按钮直接设为未激活）。
- 收尾时删掉 `reach.py` 仍报死的 5 个游戏脚本：`AchievementData`、`AchievementPopup`、`Achievements`、`LeaderboardButton`、`EpisodeSelector`。`AchievementPopup.prefab` 没有任何资产引用，随脚本一起删除；它在编辑器迁移列表里的路径也一并去掉。
- `AchievementPopupEnter.anim`、`AchievementIcon.mat` 和 `Assets/Resources/achievements/` 下的 29 张 PNG（28 个图标 + 1 张图集）也只有这个 prefab 或已删除的 `AchievementPopup` 按名加载；按 GUID 核对（`HEAD^` 里 anim、材质和图集只被 prefab 引用，28 个图标连 prefab 都不引用）后连同 `.meta` 一起删除，`ArtScale` 里对应的 29 个尺寸项也删掉。
- 成就系统在这个 fork 里从来不会推进，`Achievements.xml` 只被死掉的 `AchievementData` 读写，所以成就的存档兼容测试和两个黄金样本一起删除，namecheck 的 `xml-names` 快照同步去掉这些名字。
- `EpisodeSelection.unity` 里两个未激活的分页按钮用 `m_targetComponent: EpisodeSelector` 指向一个不存在的组件（该 GameObject 上实际是 `CompactEpisodeSelector`），随脚本一起删掉这两个 `Button` 组件。`InGameFlightMenu.snapshotButton` 只为隐藏一直不可见的 iOS 截图按钮而存在，字段、隐藏调用和 prefab 里的 `SnapshotButton` 对象一起删除。

## Alternatives considered

- **完全信任 reach.py 的结果** — 省时；但它只跟踪类型名，不跟踪扩展方法调用，曾误删 Spine 仍在用的 `SubmeshInstructionExtensions`，靠 Unity 编译才发现。
- **把 `ActiveDeviceFamily` 改成真实平台** — 看起来"更正确"；但会激活从没在这个构建里运行过的 iOS/PC 代码路径，改变行为。

## Consequences

- **收益**：死脚本从 230 个降到个位数，平台相关代码只剩真实判断；`reach.py` 报死的游戏脚本从 5 个降到 0（剩下的是测试、测试支持，以及 `SubmeshInstructionExtensions`、`TextMeshLocaleShader` 这两个被编辑器反射调用的已知误报）。
- **代价与已知上限**：核对过程发现成就在这个 fork 里**从来不会推进**——唯一的上报路径依赖从未被创建的 `SocialGameManager`。收尾时把整套成就存档、弹窗和测试删除了，将来若恢复本地成就，要重新设计存档格式和测试，而不是从旧文件里找。`EpisodeSelection` 里两个指向 `EpisodeSelector` 的分页按钮本身已未激活，也随脚本删除；它们原本也从未能工作。
