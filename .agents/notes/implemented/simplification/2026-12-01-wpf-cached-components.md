# Agent Note: WPFMonoBehaviour 的组件缓存改名为 Cached*

Status: implemented

## Problem

`WPFMonoBehaviour` 用 `public new Animation animation`、`collider`、`renderer`、`rigidbody` 四个属性沿用了 Unity `Component` 早年同名属性的名字（Unity 6000.7 已把 `Component.animation`、`collider`、`renderer`、`rigidbody` 彻底删除，`new` 实际上不再隐藏任何成员）。读代码的人看到 `rigidbody.mass` 会以为是 Unity 的成员，实际是游戏自己的懒加载缓存：第一次读取时 `GetComponent`，结果为空（包括 Unity 已销毁对象的"假 null"）时下次再查；`renderer` 查的是 `MeshRenderer` 而不是任意 `Renderer`；四个属性都可写，`Pig`、`Wings` 等的 `EnsureRigidbody` 先 `AddComponent<Rigidbody>()` 写回缓存再设置刚体参数。H4 计划把它们改成显式名字并去掉隐藏（`docs/plans/phase-h.md` H4 表 "WPF cache migration"）。

## Decision

- 四个属性改名为 `CachedAnimation`、`CachedCollider`、`CachedRenderer`、`CachedRigidbody`，属性体一个字符都不改，`new` 修饰符随之去掉（Unity 已没有这些成员，改名后更不会隐藏任何东西）。名字沿用计划的 `Cached*`：说明它们是缓存而不是 Unity 的组件访问器，PascalCase 符合 .NET 命名。私有字段 `cachedAnimation` 等保持原名：只差大小写，但改它们会让这次改名超出"四个成员"的范围，也不影响反射（它们不是序列化字段，数据里没有）。
- 改名由 `tools/format/RenameMembers` 按映射 `tools/format/renames/h4-wpf-cached-components.json` 执行（工具与证明见 [仓库级格式化改写的范围与证明](../process/2026-12-01-formatter-passes.md)）：38 个文件、213 个标识符（`animation` 3、`collider` 22、`renderer` 13、`rigidbody` 175，含声明），工具输出单独一个提交，哈希记入 `.git-blame-ignore-revs`。
- 保持不变的行为由"IL 只差名字"证明：懒加载与重试（`== null` 走 Unity 的重载，已销毁对象也会重查）、默认 `MeshRenderer` 查找、可写的缓存槽、`EnsureRigidbody` 里 `AddComponent` → 写缓存 → 依次设置 constraints、mass、阻尼、碰撞检测、插值的顺序，都在同一份 IL 里，只是访问器名字变了。Unity 6000.7 的 `Component` 上已没有这四个属性，任何漏改的 `x.rigidbody` 都找不到成员而编译失败，不存在悄悄退回到 Unity 成员的可能。
- 名字即数据：四个名字和 `cached*` 字段都不在关卡数据载荷、`MethodCaller`/`PullButton` 数据、动画曲线或事件、预制体/场景的序列化键里，代码中也没有按字符串反射它们（检查方式见 Verification）。`GetActiveComponents<T>` 的循环整理不在本次范围。

## Alternatives considered

- **保留 `new` 隐藏，只加 `Cached*` 别名属性** — 改动最小、外部模组的旧调用不坏；但两套名字并存，读者仍会把 `rigidbody` 当成 Unity 的成员，计划要求去掉隐藏。项目只有一个用户，不为假想的模组保留旧名。
- **直接删掉缓存，改用 `GetComponent<T>()` 或 Unity 的 `TryGetComponent`** — 代码更"现代"；但会改变查找次数和时机（每次调用都查），`renderer` 还会从 `MeshRenderer` 变成任意 `Renderer`，写回缓存的 `EnsureRigidbody` 也要改写，属于行为改动，物理路径上风险最大。
- **一并把私有字段改名为 `m_cachedRigidbody` 等** — 消除只差大小写的两个名字；但扩大了改名范围，留给之后需要时单独做。

## Consequences

- **收益**：读代码时一眼能看出这是游戏自己的缓存；代码不再借用 Unity 已删除的成员名。
- **代价与已知上限**：基于旧名的 Harmony 补丁或外部代码需要改用新名。属性名与私有字段只差大小写。若将来要改缓存语义（例如改用 `TryGetComponent`），必须另开 PR 并跑严格物理回放。

## Verification

- `RenameMembers apply`：4 个改名、38 个文件、0 个问题，所有程序集改名后编译通过、无新增警告、每个标识符绑定不变；`git diff --word-diff` 只有这四对名字和 4 个 `new`。
- `compare_il.py --player-dag 200000P --member-renames tools/format/renames/h4-wpf-cached-components.json`：Editor 的 18 个程序集加 `macos-il2cpp`、`ios-il2cpp` 下的 `Assembly-CSharp`、`Messages`、`Modding`，共 24 个全部相同；不带映射时 `Assembly-CSharp` 只有这些访问器的定义和调用不同。当时最新的编译输入快照是 `68285fda` 的，`main`（`30a66a0d`）删了 `MiniJSON.cs`、加了两个 `TestSupport` 文件和 `RiseAndSwine.CakeRaceReplayTests` 程序集，所以证明用的是按这些差异手工派生的快照（同一份输入编译基线和改动两侧，`main` 自身比较为全部相同）。
- 名字即数据：关卡 `.bytes` 载荷里没有这些成员名；预制体和场景的 `m_methodToInvoke`、`methodToCall`、序列化键，以及动画剪辑的 `attribute:` 里都没有；代码里没有这些名字的字符串（只有无关的 Spine 参数名和 `DoubleRewardButton` 自己的 `[FormerlySerializedAs("animation")]` 字段）。
- Unity 内的编译、EditMode/PlayMode 测试（含严格物理回放）和冒烟测试由本机 PR 检查执行。
