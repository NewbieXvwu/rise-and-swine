# Agent Note: SendMessage 改类型化接口，EventProperty 改枚举

Status: implemented

## Problem

反编译代码靠字符串在运行时找方法和类型：约 16 处 `SendMessage`/`BroadcastMessage`（全带 `DontRequireReceiver`，找不到接收者也不报错），`EventProperty` 用 `Type.GetType(类名)` 找事件类型。改个方法名或给类加命名空间，编译照样通过，游戏却悄悄失效，阶段 H 的重命名和命名空间无法安全进行。

## Decision

- 7 种消息（`Lit`、`TextUpdated`、`OnDataLoaded`、`VerticalScrollButtonActivate`、`On{Show,Hide,Enable,Disable}Button`）改为 `Assets/Scripts/Messages/`（`RiseAndSwine.Messages` 程序集）里的接口，用 `MessageDispatch` 发送，规则与 Unity 的 `SendMessage` 一致：按组件顺序、禁用组件也收、未激活对象跳过、单个接收者异常只记日志。`MessageDispatchTests` 让 Unity 原生 `SendMessage` 和新实现各跑一次，要求接收者和顺序完全相同。
- 方法名保持不变，因为 `MethodCaller` / `PullButton` 数据可能按名字引用。`PullButton.methodToCall` 是唯一保留的字符串消息。
- 第三方 `MentalTools.BezierCurve` 不能改（不实现接口），由 `LevelLoader` 按原组件顺序显式调用 `BezierMesh.CreateMesh()`。
- `LevelRigidbody.OnDataLoaded` 改为 `virtual`，`BridgeStep` 覆盖且不调用 base，复现 Unity 只调用最派生同名方法的行为。
- `EventProperty` 改为枚举 `EventType { None = 0, UI = 1, TimeBombExplode = 2 }`，`EventSender` 的反射删除。128 个 prefab/场景里的 546 个值已迁移（机械提交登记在 `.git-blame-ignore-revs`），一次性迁移脚本已删除。
- `tools/namecheck/expected/event-enums.txt` 给 `EventProperty.EventType` 和 `UIEvent.Type` 的名字↔数值建快照，任何重新编号都会让检查失败。

## Alternatives considered

- **`MethodCaller` 迁到 UnityEvent** — 编辑器工具更好；但改名照样会出问题，收益不抵迁移量，保留数据驱动并由 namecheck 兜底。
- **修改 MentalTools 让它实现接口** — 改动很小；但 AGENTS.md 规定第三方代码只删除或换上游，不编辑。

## Consequences

- **收益**：改名变成编译错误；`UIEvent` 等事件类可以放进命名空间。
- **代价与已知上限**：依赖旧消息名的代码模组需要改为实现接口；枚举的数值从此冻结，只能追加。
