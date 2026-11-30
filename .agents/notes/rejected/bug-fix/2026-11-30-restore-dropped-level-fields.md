# Agent Note: 补上被反序列化器丢弃的关卡字段

Status: rejected — 原版读取器同样丢弃这些字段，补上反而会改变手感

## Problem

名字检查器发现关卡数据里有 5 个名字在运行时找不到对应成员、被 `ObjectDeserializer` 静默跳过：`HingeJoint.m_ConnectedAnchor` / `m_Axis` / `m_AutoConfigureConnectedAnchor`（涉及 22 个关卡）、`MeshRenderer.m_Enabled`、`LevelManager.m_currentContraptionIndex`。看起来像反编译后的 bug。

## Proposal

在 `ObjectDeserializer` 里加别名，把这些值映射到 Unity 的 `connectedAnchor`、`axis`、`autoConfigureConnectedAnchor`、`enabled` 等成员上。

## Alternatives considered

- **保持跳过，只把它们登记为已知项** — 被采纳。物理调研（`docs/research/physics-vs-original.md`）确认 Rovio 发布的原版（Unity 2017.4.26f1 + PhysX 3.3.3）使用同样的读取逻辑，这些字段在原版里也没有生效；`ObjectDeserializer` 里还专门写了跳过 `HingeJoint` 的空分支。它们登记在 `tools/namecheck/known-unresolved.txt`，运行时对这 5 个名字不报错（`ObjectDeserializer.KnownUnresolved`），其他找不到的名字会报错。

## Risks

若有人重提：先证明原版确实应用过这些值；否则补上它们会改变 22 个关卡里铰链的锚点和轴，违反"原版手感不能变"。
