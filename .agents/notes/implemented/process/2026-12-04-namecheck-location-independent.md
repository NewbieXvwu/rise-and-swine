# Agent Note: namecheck 不依赖目录和 namespace

Status: implemented

## Problem

PR #237（目录与 namespace 提案）的 dry run 把 572 个脚本移进 `Assets/Scripts/Game/...` 并加上 namespace 后，`tools/check.py` 报 465 个问题，没有一个来自游戏本身，都来自 namecheck 对位置的假设：

- 检查范围写成 `Assets/Scripts/Assembly-CSharp/`：`AudioOutputChecks`、`PhysicsQueryChecks`、`LegacyAnimationChecks` 在文件移走后不再检查它们，而且不报错，悄悄失效。豁免也按路径写（`Desktop/AudioOutput.cs`、`GamePhysics.cs`、`PhysicsReplay.cs`、`TestSupport/`）。
- 按全局元数据名找类型：`GetTypeByMetadataName("LevelDataNameAttribute")` 找不到后，104 个关卡的 `m_targetTime` 别名全部失效；`BasePart.PartType` 找不到，零件编号快照不再检查；`YamlChecks` 里 `CakeRaceMenu` 的特例匹配不到。
- 快照、白名单、消息写类型全名：`expected/gameprogress.txt` 等写 `{BasePart.PartType}`，移动后变成 `{RiseAndSwine.Parts.BasePart.PartType}`；`known-unresolved.txt` 按全名匹配 `RcasRendererFeature`；`reflection-sites.txt` 的成员名带 namespace；`known-legacy-animation-code.txt` 按路径。
- 自测 fixture 用固定路径找文件、写探针，文本替换依赖原有缩进。

## Decision

- **范围按程序集定**：`GameCode.Files` 列出 Assembly-CSharp 在 `Assets/Scripts` 下编译的文件（所在目录及以上没有 `.asmdef`，路径上没有 `Editor` 目录）；第三方代码取根目录 `.editorconfig` 里 `generated_code = true` 的段，和 `tools/format/first_party_files.py` 同一份清单。物理查询和旧 Animation 检查包含第三方代码，与原来一样；音频检查不含。
- **豁免按声明的类型定**：声明 `AudioOutput`、`SilentAudioWatcher`、`GamePhysics`、`PhysicsReplay` 的文件豁免，任何预处理分支里声明都算（`PhysicsReplay` 整个文件在 `#if UNITY_EDITOR` 里）。测试支撑代码按目录名 `TestSupport` 豁免，移动保留这个目录名。
- **键和消息不带 namespace**：`ModelType.NameWithoutNamespace`（`BasePart+PartType`）用于快照、`known-unresolved.txt` 的匹配和所有消息；`reflection-sites.txt` 的成员只写外层类型链；`LevelDataNameAttribute` 和 `BasePart.PartType` 按这个名字在任何 namespace 里找，找到多个就报错。存档键模板里本来只有成员名，namespace 不进键，快照只是去掉了噪音。
- **`known-legacy-animation-code.txt` 按文件名**：移动不改文件名；两个游戏文件同名时报错。
- **自测与目录无关**：fixture 按文件名找脚本，探针写到 `Assets/Scripts/NameCheckProbes/`，对已有文件的替换同时尝试多缩进一层的写法；已在 namespace 里的类型改为换 namespace 而不是再包一层；行号和 `global::` 前缀从 fixture 现场读。

### 验证

- 未移动的 `main`（`91ac6ecf`）：`tools/check.py` 通过；namecheck 自测通过，69 个故意破坏全部被发现，17 个无害改动全部接受，与改动前相同。
- dry run（同一 `main` 上套用命名空间工具，再模拟 P2：`InputManager.cs` 转 LF、删 `.gitattributes` 那一行）：`tools/check.py` 从 465 个问题降到 0，白名单条目数不变（`known-legacy-animation-code.txt` 15 条，`reflection-sites.txt` 52 条，`expected/` 不变）；自测同样 69/17。
- 在 dry run 中给移动后的 `Game/Levels/GoalBox.cs` 加探针：`AudioSource.Play`、`Physics.Raycast` 和多一次 `Animation` 使用都被报出，说明范围没有失效。
- `RenameMembers --self-test` 通过（它编译 namecheck 的源码）。

## Alternatives considered

- **由命名空间工具在机械性提交里重写这些路径和名字** — 不用改 namecheck。但检查逻辑里的路径常量和 `GetTypeByMetadataName` 是代码，不能由机械性提交顺带改；而且下一次移动或改 namespace 还会再坏一次。名字和位置本来就不是这些检查要守的东西。
- **范围按目录 `Assets/Scripts/` 整体，不看 asmdef** — 更简单。但会把 `Modding`、`Messages` 两个独立程序集也算进来，改变现在的检查范围。
- **测试支撑按 namespace `RiseAndSwine.TestSupport` 豁免** — 更"语义"。但正式执行前它们还在全局 namespace，规则必须在移动前后都成立；目录名两边都一样。
- **消息继续写全名** — 信息更完整。但自测要按消息文本匹配，全名让自测随 namespace 变化；消息里已经有文件路径，不需要 namespace 来定位。

## Consequences

- 收益：命名空间工具的正式执行不再需要同时改 namecheck；以后再移动文件或拆 asmdef，检查范围跟着程序集走，不会悄悄失效。
- 代价：两个 namespace 里同名的一方类型在快照和白名单里无法区分；`ByNameWithoutNamespace` 遇到重名会找不到，`LevelDataNameAttribute` 重名会直接报错。仓库现在没有这种重名，命名空间工具的审计也会列出重名的组件短名。
- 测试支撑代码的豁免仍靠目录名 `TestSupport`。
