# Agent Note: MethodCaller 与 PullButton 改成强类型动作

Status: proposed

## Problem

`MethodCaller` 和 `PullButton.methodToCall` 是 H3 "减少数据里的名字" 剩下的两条字符串调用链。[AGENTS.md](../../../../AGENTS.md) 的 "Names are data" 第 2 条和 [phase-h.md](../../../../docs/plans/phase-h.md) 的 H3 都要求把它们换成强类型调用，并配一个改写 Prefab/场景的 Editor 脚本。现在的形状是：

- `MethodCaller`（[MethodCaller.cs](../../../../Assets/Scripts/Assembly-CSharp/MethodCaller.cs)）序列化 `m_targetObject`（GameObject 引用）、`m_targetComponent`（组件类名）、`m_methodToInvoke`（方法名）和 `m_parameters`（类型名 + 字符串/整数/布尔值）。`PrepareCall` 用 `GetComponent(string)` 和 `Type.GetMethod(name)` 解析，`Call` 用 `MethodInfo.Invoke` 调用。
- `PullButton`（[PullButton.cs](../../../../Assets/Scripts/Assembly-CSharp/PullButton.cs)）序列化 `callObject` 和 `methodToCall`，`Activate` 用 `SendMessage(methodToCall, DontRequireReceiver)`。它是仓库里最后一条字符串消息。
- 代码还有 26 处 `MethodCaller.SetMethod(...)`，方法名虽然都写成了 `nameof`，但目标仍是运行时 `GetComponent(string)` + `GetMethod`。`Button`、`AnimatedButton`、`PullButton` 的测试和 `Desktop/ScreenshotCapture.cs` 也按 `TargetComponent` / `MethodToInvoke` 字符串找按钮。

Inventory（[methodcaller-inventory.txt](../../../../tools/analysis/methodcaller-inventory.txt)，由 `tools/analysis/methodcaller_inventory.py` 结构化解析生成）的基线：

| 项 | 数量 |
|---|---:|
| 扫描的 `.prefab` / `.unity` / `.asset` | 3188（`Assets/Tests/**/Fixtures/` 跳过） |
| 含 MethodCaller/PullButton 的资产 | 105 |
| 全部站点 | 483（481 MethodCaller + 2 PullButton） |
| 有调用目标的 active 站点 | 290（288 MethodCaller + 2 PullButton） |
| 空槽（target/component/method 全空） | 187，分布在 105 个资产中的 48 个；其中 25 个资产只有空槽 |
| 目标为 null 但仍存 component/method | 6 |
| 不同 `(component, method)` 调用对 | 136（134 MethodCaller + 2 PullButton） |
| 不同目标组件类型（family） | 68（35 个只有 1 个调用方法，33 个有 2–14 个） |
| 带有效参数的 active 站点 | 76（其余 214 个无参） |
| `known-methodcallers.txt` 里的陈旧参数站点 | 15（10 对） |
| 代码 `SetMethod` 调用点 / 方法名 | 26 / 27（一个条件表达式同时写 `LoadLevel` 和 `LoadStarLevel`） |
| `PullButton.methodToCall` 代码读取 | 2（`IsNullOrEmpty` 和 `SendMessage` 各一次） |

数据里最重的几对：`Shop.ConfirmPurchase` 24 个站点，`ComicPlayer.Continue` 15 个，`TextDialog.Close` 11 个，`ShopOpener.OpenShop` 9 个。参数类型只有 `string`、`int`、`bool` 和 `URLManager.LinkType`（唯一需要实际传值的枚举参数；`LootCrateType` 只出现在被 `PrepareCall` 丢掉的陈旧参数里）；最大参数数是 4（`Shop.ConfirmPurchase`）。`PullButton` 只有 `Workshop.unity` 里的 2 个，分别调 `WorkshopMenu.ChainPulled` 和 `WorkshopMenu.CraftSelectedPart`，两个 `callObject` 上都只有一个接收者。

问题不在于改名本身，而在于失败方式：改名、改命名空间、把方法移到基类，编译都通过，坏的却是玩家按按钮那一刻。`MethodCaller.PrepareCall` 只在“组件存在、方法不存在”时打一条 Error；target 为 null 时 `Call` 直接返回；`PullButton` 的 `DontRequireReceiver` 连这条日志都没有。H3 要把 68 个目标组件和 136 个方法名放进重命名批次，靠 namecheck 兜底不够，也不该让每次改名都先改一遍 Prefab。

## Proposal

选 **（c）混合方案：`IPressAction` 接口 + 每个目标组件 family 一个小的 `PressAction` MonoBehaviour**。不是每个方法一个组件，也不是让目标组件直接实现接口。

### 形状

```csharp
public interface IPressAction
{
    void Invoke();
}

public abstract class PressAction : MonoBehaviour, IPressAction
{
    public virtual void Prepare()
    {
    }

    public abstract void Invoke();
}

public sealed class ShopAction : PressAction
{
    public enum Kind
    {
        None = 0,
        Close,
        ChangeShopPage,
        ConfirmPurchase,
        ConfirmLootCratePurchase,
    }

    [SerializeField] private Shop m_target;
    [SerializeField] private Kind m_kind;
    [SerializeField] private string m_pageName;
    [SerializeField] private bool m_immediately;
    [SerializeField] private string m_productName;
    [SerializeField] private string m_spriteId;
    [SerializeField] private string m_effectId;
    [SerializeField] private int m_count;

    public override void Invoke()
    {
        switch (m_kind)
        {
            case Kind.Close:
                m_target.Close();
                break;
            case Kind.ChangeShopPage:
                m_target.ChangeShopPage(m_pageName, m_immediately);
                break;
            // ...
            default:
                Debug.LogError("ShopAction: no kind", this);
                break;
        }
    }
}
```

`Button` / `AnimatedButton` / `PullButton` 把 `MethodCaller` / `methodToCall` 字段换成：

```csharp
[SerializeField]
private PressAction m_action;

public PressAction Action => m_action;
```

`Button.Awake` 原来调用 `methodToCall.PrepareCall()`，迁移期间保留它，紧接着加 `if (m_action != null) m_action.Prepare();`（空槽没有动作组件）；`OnActivate` 原来先 `eventToSend.Send()` 再 `methodToCall.Call()`，改成先发事件，再在 `m_action != null` 且 `methodToCall.MethodToInvoke` 为空时调用 `m_action.Invoke()`，否则走原来的 `methodToCall.Call()`（规则见“时序与行为”的运行时改方法）。`PullButton.Activate` 在 `isDragging = false` 之后、`pullEndAudio.Play2dEffect()` 之前调用 `m_action.Invoke()`。调用的位置、栈和帧都不变。

一个 family 一个组件，而不是一个方法一个组件：68 个目标组件里 35 个只有一个调用方法，33 个有 2–14 个（`MainMenu` 14、`LevelSelector` 8、`Shop` 4）。`LevelSelector` 会在运行时把同一个按钮从 `LoadLevel` 切到 `LoadOpeningCutscene`/`LoadMidCutscene`，`PurchaseInfo` 会在 `Start` 后改参数；按 family 分组时这些切换只是改同一个组件的 `m_kind` 和字段，不需要 `AddComponent`/`RemoveComponent`，也不会改变组件顺序。按方法分组会变成 136 个类、290 个组件实例，而且每次运行时切换方法都要动组件列表。

单方法 family（35 个，例如 `ButtonCallback.OkButtonPressed` 这种）不设 `Kind`，`Invoke` 直接调用目标方法；多方法 family 的 `Kind` 从 `None = 0` 开始，新增动作只能追加在末尾。`Kind` 是数据里的数字，不是名字；和 `EventProperty.EventType` 一样由快照冻结。

### 数据与放置

- 动作组件放在 **按钮自己的 GameObject** 上，每个 active 站点一个实例；290 个实例。它持有目标组件的强类型引用 `m_target`，参数按字段类型保存。放在按钮上而不是目标上，是因为同一个目标组件（`LevelSelector`、`Shop`、`MainMenu`）会被多个按钮以不同参数使用；放在目标上会迫使一个目标组件实例有多个动作或共享可变参数。
- 空槽（187 个）不生成动作组件。目标为 null 的 6 个槽今天不会调用任何方法，迁移时清空，不生成动作。
- Prefab 数据里不再出现组件类名、方法名或方法名字符串；`m_action` 是 fileID 引用，动作组件的 script 由 GUID 指向新脚本。Unity 序列化的是 `UnityEngine.Object` 引用和枚举数字，不是 `[SerializeReference]` 的托管类型名；后者会在 YAML 里写 `type: {class: ..., asm: ...}`，又把类名带回数据。
- `PullButton.callObject` 一并删除；动作组件的 `m_target` 就是原来的 `callObject` 上的组件。这样 `PullButton` 不再需要 `SendMessage` 的多接收者语义；现有两个站点各自只有一个接收者，等价。

### 为什么是接口 + 每 family 一个组件

`IPressAction` 是按钮/拉杆看到的唯一调用面，mod 也可以实现它；`PressAction` 基类让 Unity 能序列化一个“任意子类”的组件引用。目标组件本身不实现接口，因为：

- Unity 不能把接口字段序列化成场景/Prefab 对象引用；字段必须是具体的 `UnityEngine.Object` 派生类型，运行时再转接口，转换点仍要知道是哪一个接口。
- 一个类型只能实现一次 `void Press()`；33 个 family 有 2 个以上动作，`MainMenu` 有 14 个，靠一个 `Press()` 无法表达。给每个动作定义一个接口、在按钮上放对应字段会变成按动作数量增长的字段表。
- 76 个站点要传参数；同一个 `Press()` 没有参数位。给目标组件加“当前参数”字段会把每按钮的数据搬到共享目标上，多个按钮会互相覆盖。

## 迁移脚本

新增 `Assets/Editor/MethodCallerMigration.cs`（一次性 Editor 脚本，最后一批后删除；在 `-batchmode` 下用 `-executeMethod MethodCallerMigration.RunFromCommandLine -pressActionBatch N [-pressActionApply]` 运行，或在集成 Editor 里用 `unity command script eval` 调 `MethodCallerMigration.Apply(N)`，不打开窗口）。它不是在 YAML 上做文本替换，而是通过 Unity 的序列化 API 改写。

1. **映射表**：脚本里放一张审阅过的 `(component, method) -> (actionType, kind, argumentFields)` 表，共 136 个调用对。表由 inventory 生成初稿，人工确认枚举名和字段名。未知的 pair、空 component 或空 method 直接抛异常，不跳过。
2. **读旧值**：对每个站点读 `MethodCaller` 的 `m_targetObject`、`m_targetComponent`、`m_methodToInvoke` 和 `m_parameters`；按 `MethodCaller.PrepareCall` 的规则算出**有效参数**（方法签名决定个数和类型，多余存储项忽略，缺项用默认值）。`GetParameters` 不比对存储的类型名，只把它改成参数的类型，再读那个类型的值字段；存储类型与参数类型不同的站点会传另一个值字段里的旧值，脚本和 `--verify` 都拒绝这种站点（目前没有），不去复刻。目标组件用与 `PrepareCall` 相同的 `GameObject.GetComponent(string)` 找：它也返回该类名的子类（批次 2 的 `GetMoreScrapPopup` 上名为 `TextDialog` 的是 `GetMoreScrapDialog`），所以不能按类名逐个比对组件。这一步不能直接用原始 `m_parameters`，因为 15 个已知陈旧站点里有被 `PrepareCall` 丢掉的额外参数。
3. **写新值**：
   - Prefab（试点已实现）：直接改 Prefab 资产，不实例化：`AssetDatabase.LoadAssetAtPath<GameObject>`，在按钮对象上 `AddComponent(actionType)`，用 `SerializedObject`/`FindProperty` 写 `m_target`、`m_kind` 和按钮的 `m_action`，把旧 `methodToCall` 清空，最后 `PrefabUtility.SavePrefabAsset(root, out saved)`。不用 `LoadPrefabContents`，因为它把 Prefab 放进预览场景，会运行 `[ExecuteInEditMode]` 脚本（Spine、Sprite 等），而 EditMode 测试不能跑游戏代码。按钮已有动作、按钮属于嵌套 Prefab 实例或 variant（包括在实例上新增的按钮 override），或调用目标落在嵌套实例/variant 里（否则会写成没有 `m_Script` 的 stripped 组件）时直接报错。
   - Prefab variant/嵌套实例（未实现，留给第一个需要它的批次）：给实例新增组件要写成 override，届时改用 `LoadPrefabContents`/`SaveAsPrefabAsset` 并对实例调用 `PrefabUtility.RecordPrefabInstancePropertyModifications`。
   - 场景（批次 3 已实现）：`EditorSceneManager.OpenScene(path, OpenSceneMode.Additive)`，不用 `Single`，这样不替换 Editor 当前的场景；遍历场景根 GameObject 的 `GetComponentsInChildren<MonoBehaviour>(true)`（含 inactive），同上写字段；`EditorSceneManager.MarkSceneDirty` + `SaveScene`，最后 `CloseScene` 关掉它（出错时不保存就关，丢掉内存修改）。场景如果已经在 Editor 里加载，不管有没有未保存修改都直接拒绝（`OpenSceneRefusal`）：脚本不能关别人打开的场景，写到一半失败时内存里的修改会留在那个场景里，之后谁一保存就写进与 manifest 不符的数据（#362 审查的 P2）。拒绝之后，脚本改的场景都是它自己打开的，失败时关掉即丢弃；EditMode 测试 `AnAlreadyOpenSceneIsRefused` 用当前活动场景（不打开任何场景）检查这条拒绝。目标必须在同一场景里；场景里的 prefab 实例按嵌套实例同样拒绝。owner 路径从场景根 GameObject 开始，与 inventory 一致。场景对象的 fileID 不能用 `AssetDatabase.TryGetGUIDAndLocalFileIdentifier` 取（场景对象不是资产），改用 `GlobalObjectId.targetObjectId`。打开场景会运行它的 Edit mode 脚本，所以 EditMode 测试不能打开：测试调 `CheckPrefabs(N)`（跳过场景），`CheckMigrateInMemory` 也跳过场景；场景由迁移前的 `Check(N)` 和迁移后 namecheck 的 YAML 检查覆盖。
   - `.asset`：`AssetDatabase.LoadAssetAtPath` + `SerializedObject`，`AssetDatabase.SaveAssets`。
4. **先校验后写**：只读的 `Check(N)` 是默认值，先遍历整批资产，检查每个旧站点都能映射、目标组件在目标 GameObject 上、方法签名与有效参数匹配、动作组件的 `m_target` 能放下该组件、`Kind` 成员与方法同名；任何一项失败就返回 `asset owner: reason` 列表（batchmode 下以非零码退出），**不写任何文件**。`-pressActionApply` / `Apply(N)` 才写；写每个资产前重新校验该资产，失败即停；一旦开始改写就把该资产记为写过（包括出错的那个），报告列出它们（标签是 "Written or changed before the failure"），并自动对出错资产 `AssetDatabase.ImportAsset(..., ForceUpdate)` 丢掉未保存的内存修改；migrated 清单和 manifest 的写入也在同一个 try 里，失败时同样报告已改资产。恢复用 `git checkout`。写完把资产追加到 `tools/namecheck/migrated-press-actions.txt`，manifest 写到 `tools/analysis/press-action-manifests/batch-N.json`。
5. **失败要响**：未知 pair、重复站点、目标为空但仍存名字、目标组件缺失、方法缺失/重载、参数类型不匹配、同一按钮已有不同动作、Prefab/场景加载或保存失败、`AssetDatabase` 返回空对象，都抛 `InvalidOperationException` 或 `Debug.LogError`，最后 `EditorApplication.Exit(1)`；不吞异常、不跳过资产。
6. **迁移后验证**：迁移脚本为每个站点写 manifest（`Asset`、按钮 fileID、owner path、旧 pair、存储/有效参数个数、`State`、新动作组件 fileID 与脚本 GUID、actionType、目标组件 fileID、`Kind`）。`methodcaller_inventory.py --verify <manifest.json> [--base <commit>]`（试点已实现）不把 manifest 当作期望值的来源：期望的动作和 kind 由 base 时 YAML 里存的旧 pair 和动作类的源码推出（`press_actions`/`expected_action`：`m_target` 能放下旧组件、且以 `Kind` 成员或唯一调用的方式调用旧方法的那个动作，kind 是与方法同名的成员的数字），prefab 和 manifest 都要等于它。它用 `git show <base>:<asset>` 读迁移前的 YAML，逐条断言按钮在 base 时确实存着 manifest 所说的 pair、现在旧 MethodCaller 已清空、`m_action` 与按钮同一 GameObject、`m_target` 正是 base 时旧 `m_targetObject` 上 `GetComponent(类名)` 会返回的那个组件（按组件顺序第一个类名相同或派生自它的脚本），期望的动作按这个组件的实际类型推出：能放下它的动作不止一个时取 `m_target` 类型离它最近的那个，方法若声明在比动作的 `m_target` 类型更下层（`new` 隐藏或 override）则拒绝；动作的参数字段（从 `Invoke` 源码里该方法调用的实参读出）等于 base 时的有效参数，manifest 的 `Arguments` 也要等于它；参数还要逐位置按身份对上，而不只是按值（批次 3 起）：`Invoke` 在第 i 位传的字段必须声明第 i 个参数的类型、必须是迁移在第 i 位写入的字段（manifest 的 `ArgumentFields`，来自迁移脚本的映射表，与 `Invoke` 源码互相独立），base 时第 i 个存储项的 `name`（`GetParameters` 存数据时按方法写入的参数名）必须是现在第 i 个参数的名字，这样两个同类型参数即使值相等被调换也能发现；base 时有目标或名字的每个站点都在 manifest 里；自 base 起丢了 MethodCaller 站点的资产、以及 `migrated-press-actions.txt` 新增的资产都必须在 manifest 里，manifest 里的资产都必须在清单里；迁移后资产里没有 MethodCaller 名字。Editor 侧写、Python 侧读，互相独立。

## 时序与行为

- **同帧、同顺序**：`Button.OnActivate` 仍是 `eventToSend.Send()` 之后、同一调用栈内动作；`AnimatedButton` 同样；`PullButton.Activate` 仍是 `isDragging = false` 之后、`pullEndAudio.Play2dEffect()` 之前。没有协程、延迟一帧、`SendMessage` 或额外监听器。
- **`Widget.Activate` 的父级转发**不变：父 Widget 先收到 `Activate`，再是子按钮自己的 `OnActivate`。
- **`Random`**：动作组件没有 `Awake`/`Update`/`Start`，不调用 `UnityEngine.Random`；调用点没有新增或减少随机数。迁移 PR 用 `git diff` 检查 `Random` 只出现在无关上下文。
- **运行时改方法**：迁移期间，按钮在 `m_action` 非空且 `methodToCall.MethodToInvoke` 为空时调用动作；只要代码在运行时 `SetMethod` 过（方法名非空），就走旧 `MethodCaller`，与没有动作时完全一样。因此还在用 `SetMethod` 的代码（`TooltipInfo`、`LevelSelector` 等）对已迁移按钮仍然生效，最后一次设置的调用胜出。`Reset()`、只调 `SetParameter(s)`/`GetParameter` 而不 `SetMethod` 的调用方（`CakeRaceMenu`、`PurchaseInfo`、`LevelComplete`、`LevelSelector` 的过场按钮）对已迁移按钮不再等价：它们必须与对应资产同一批改成操作动作组件。旧 `SetMethod(component, name)` 只改 component/method，`PrepareCall` 会保留旧 `m_parameters` 中同下标的有效值，补齐缺项，忽略多余项。新的 `SetAction`/`SetKind` 必须保持同样的“只改当前动作，不重置其他字段”语义。例如 `LevelSelector.UnlockLevel` 把 `LoadLevel` 设成 `LoadOpeningCutscene` 时，旧代码保留 `"0"` 这个 string 参数；新组件保留 `m_levelIndex`。`LoadOpeningCutscene`/`LoadEndingCutscene` 不读这个字符串，但为了参数签名一致仍然传入。
- **参数默认值**：`string` 空串、`int` 0、`bool` false；枚举如果没有存储值，旧代码 `Enum.Parse(type, "")` 会抛异常，迁移表只接受有存储值的站点（当前没有缺枚举值的 active 站点）。
- **失败语义**：旧代码 target 为 null 时 `Call` 返回，不调用；新代码 `m_action == null` 时同样跳过。旧代码 target 存在但组件/方法缺失时先 `LogError` 再 `NullReferenceException`；新代码动作组件的 `m_target` 为 null 时 `Invoke` 直接调用会抛 `NullReferenceException`，`Prepare` 在 Awake 记一条 Error（试点已定：记；迁移后的 null target 一定是数据错误）。多 kind 动作的 `m_kind` 是 `None` 或未定义值时，`Invoke` 的 `default` 记 Error、不调用。迁移脚本保证 active 站点都有目标，只有坏资产才会走到这里。
- **PullButton 多接收者**：`SendMessage` 会调用 `callObject` 上所有同名方法。盘点结果是 2 个站点各 1 个接收者；新代码只调用一个强类型目标。若未来 mod 在 `callObject` 上再加一个接收者，它不会再被调用；这是删掉最后一条字符串消息的明确代价，mod 应改为在按钮上挂 `PressAction`。

## 检查

迁移期间保留双路径：`m_action` 非空走新路径，否则走旧 `MethodCaller`/`methodToCall`；这样每个批次可以独立合并，未迁移资产的行为不变。namecheck 也分两态，用一份已迁移资产清单切换：

1. **旧检查暂时保留**：`tools/namecheck` 的 MethodCaller（第 2 项）、PullButton（第 3 项）和 `MethodCaller.SetMethod`（第 9 项）继续检查未迁移资产；`known-methodcallers.txt` 不动。每批把改过的资产路径追加到 `tools/namecheck/migrated-press-actions.txt`（迁移脚本 `Apply` 自动追加）；对清单内的资产，MethodCaller 的目标、组件名或方法名出现即失败。清单里的路径必须存在、不得重复。最后一批之后删除这份清单和旧检查。
2. **新检查 `tools/namecheck/PressActionChecks.cs`**（试点已实现，自检 15 个破坏用例 + 1 个无害用例）：用 Roslyn 找所有非抽象的 `PressAction` 子类。
   - 每个类声明序列化的 `m_target`，类型是游戏组件；`Target` 必须写成 `=> m_target`，保证 `Prepare` 检查的就是 `Invoke` 调用的字段。
   - 无 `Kind` 的类：`Invoke` 恰好是一条 `m_target.X(...)` 调用，且不能有 `m_kind`。有 `Kind` 的类：`Kind` 必须有 `None = 0`、数字不重复；有序列化的 `m_kind`；`Invoke` 恰好是一个 `switch (m_kind)`，每节只有一个 `case Kind.Member:`，内容是一条 `m_target.Member(...)` 加 `break`（kind 以所调方法命名），除 `None` 外每个成员恰好一个 case，`None` 没有 case，必须有 `Debug.LogError` 并 `break`、不触及动作任何序列化字段、参数里除 `nameof` 外不调用任何东西的 `default`（不能 `goto case` 派发，`Foo.LogError(...)` 也不算）。
   - 调用的方法必须是目标类型（含基类）的 public 或 internal 方法；参数只能是动作自己的序列化字段，按反射类型名逐个与某个重载的参数类型一致。
   - 动作类里不允许按名字查找：`ReflectionSites.NameCalls` 里的调用（`GetMethod`、`SendMessage`、`FindProperty` 等），以及带非 `typeof` 参数的 `GetComponent*`/`AddComponent`/`Invoke`/`StartCoroutine`。
   - 从 YAML 侧检查：任何类型为 `PressAction`（或子类）的序列化字段（即 `Button.m_action`）引用的都是同一文件里、同一 GameObject 上、脚本 GUID 映射到能赋给该字段的动作类的组件；每个动作组件恰好被一个这样的字段引用；`m_target` 指向同一文件里的脚本组件，且其类型能赋给动作类声明的 `m_target`；`m_kind` 是已定义且不是 `None` 的值。这直接替代旧的“组件名存在、方法存在”检查，并且能发现“组件名对但没挂在目标对象上”的旧检查盲区（`LootWheel_Baked.prefab` 就是这种）。Prefab 实例对这些字段的 override 暂不检查（试点资产没有嵌套实例），由第一个迁移嵌套实例的批次补上。
3. **枚举快照**：`tools/namecheck/expected/press-actions.txt` 记录每个多方法 family 的 `Type.Kind.Member = number`（约 33 个枚举）。重排、插入、改号都会让检查失败；新动作只能追加。单方法 family 没有 `Kind`，不写快照。批次 8 起，动作序列化的其他枚举字段（参数，目前只有 `CrossPromotionOverlayAction.m_linkType` 的 `URLManager.LinkType`）也按 `Type.field Enum Member = number` 写进同一份快照：Unity 把枚举字段存成数字。
4. **EditMode 测试 `Assets/Tests/NameGuards/PressActionTests.cs`**（试点已实现）：检查代码在 Editor 程序集里（`Assets/Editor/PressActionAssetChecks.cs`、`MethodCallerMigration.cs`），测试按 `LevelBakeTests` 的方式反射调用。
   - `PrefabActionsAreBound`：对每个依赖动作脚本的 prefab（读资产，不实例化），每个 `Button.m_action` 是本 prefab 的动作、在按钮的 GameObject 上，有动作的按钮没有 MethodCaller 调用；每个动作恰好属于一个按钮，`Target` 非空且在同一 prefab 里，`m_kind` 已定义且不是 `None`。
   - `PilotBatchCanBeMigrated`、`ShopBatchCanBeMigrated`：对批次 1、2 只读运行 `MethodCallerMigration.Check(N)`。迁移之后这批没有站点，检查自然通过；它们守的是迁移前的那次运行和以后改脚本时不把已迁移资产判成错。
   - `MigratingCopiesOfThePilotLeavesBoundActions`、`MigratingCopiesOfTheShopBatchLeavesBoundActions`：对批次 1（2）的每个 prefab，用 `new GameObject` 建一个未激活的 holder 并 `SceneManager.MoveGameObjectToScene` 移进预览场景（`finally` 里 `DestroyImmediate` 后再关闭预览场景），在其下 `Instantiate` 一份内存副本（未激活，所以任何游戏脚本的 Awake/OnEnable 都不运行；副本没有 prefab 连接，所以嵌套实例/variant 的拒绝只能由 `Check(1)` 覆盖），在副本上做与 `Apply` 相同的改写（`Rewrite`），断言改写数等于计划数、改写后不剩站点、`PressActionAssetChecks.CheckRoot` 通过，最后关闭预览场景，并断言当前活动场景的 dirty 标记前后不变。holder 不用 `ObjectFactory.CreateGameObject(preview, ...)`：#316 曾这样改，以为 `new GameObject` 先落在活动场景、再移出会弄脏它；集成 Editor 里逐步测量（每个变体前换一个新的空 untitled 场景，每步后读 `isDirty`）的结果正好相反：`ObjectFactory`（文档说它负责 Undo 注册）这一步就把活动场景标脏，而 `new GameObject` + 移动、`HideAndDontSave` + 移动、holder 留在活动场景里，以及之后的 `Instantiate`、`Plan`、`Rewrite`、`CheckRoot`、`DestroyImmediate`、关闭预览场景，全都不改 dirty 标记。不创建、不保存任何资产，所以不会在 Editor 会话里留下已删除资产占用的 GUID（早先“复制到 Fixtures 再删除”的做法会留下）。
   - 不调用 `Invoke()`，不触发任何 `Awake`/`Update`；测试结束不改变 Editor 状态。
   - 场景不在 EditMode 打开，场景里的同一组断言由 namecheck 的 YAML 检查完成。`AnimatedButton.m_action` 在批次 3 加入，绑定检查同样覆盖它；PullButton 的 `m_action` 在批次 9 加入，绑定检查（`PressActionAssetChecks.ActionOf`）和 namecheck 的 YAML 检查同样覆盖它。
   - 动画事件：`AnimationPlayback`（以及 Unity 自己的 `Animation`/`Animator`）按名字把动画事件调到同一 GameObject 的每个 MonoBehaviour 上（public 和非 public 方法都算），动作组件也会收到。批次 3 起，迁移脚本和 `PrefabActionsAreBound` 都检查：按钮 GameObject 上 `Animation`/`Animator` 的 clip 以及任何组件序列化引用的 clip（`AnimationPlayback` 的），其事件名不能是该动作类的任何方法名（`Invoke`、`Prepare` 等）。
5. **删除旧基础设施**：最后一批之后删 `MethodCaller`、`PullButton.methodToCall`/`callObject`、`SetMethod` 调用、`known-methodcallers.txt`、`reflection-sites.txt` 里 `PullButton.methodToCall` 行、`DraggableButton` 的两条字符串（如果到那时还在用；当前数据全空，可一并删），以及 `AGENTS.md` 第 2 条和 phase-h H3 里“待迁移”的措辞。namecheck 的旧 2/3/9 项同时删除，避免检查一个不存在的类型。

## 分批

每个 PR 一个子系统，约 1,500 行以内；每批都包含代码、动作组件、对应 Prefab/场景、迁移清单和 inventory 的 `--verify` 结果。站点数来自基线（active + 目标为 null 的 runtime 槽）。

| PR | 资产 | 站点 | 新增动作 family（示例） |
|---|---|---:|---|
| 1. 基础设施 + 试点 | `Assets/Resources/ui/notificationpopup.prefab`、`confirmationpopup.prefab`、`ContentNotAvailable.prefab`、`Resources/ui/aboutpage.prefab`、`tutorialpage.prefab`、`Resources/prefabs/assetloaderrortext.prefab` | 8 | NotificationPopupAction、ConfirmationPopupAction、TooltipInfoAction、LevelsUnlockDialogAction、ButtonCallbackAction |
| 2. Shop 与购买 | `Prefab/Shop.prefab`（40）、`PurchaseLootcrateConfirmation`（3）、`PurchaseProductConfirmation`（3）、`GetMoreScrapPopup`（3）、`NoFreeSlotsPopup`（3）、`ResourceBar`（3）、`LPASandboxUnlock`（3） | 58 | ShopAction、PurchaseInfoAction、FreeLootCrateAction、DialogAction、TextDialogAction |
| 3. 主菜单与选项 | `Scene/Scenes/UI/MainMenu.unity`（32）、`CreditsMenu`（3）、`Resources/optionbuttons/aboutbutton`（1 runtime）、`moregamesbutton`（1 runtime） | 37 | MainMenuAction、AudioButtonAction、SettingsPopupAction、RewardDialogAction |
| 4. 选关：章节 | 6 个 `LevelSelection/Episode*LevelSelection.unity`（38），以及 `LevelSelector` 运行时给关卡按钮的动作 | 38 | LevelSelectorAction、ShopOpenerAction |
| 5. 选关：沙盒、竞速与章节选择 | `SandboxLevelSelection`（4）、`RaceLevelSelection`（3）、`EpisodeSelection`（3）、7 个 `EpisodeButton*.prefab`（7），以及它们运行时 `SetMethod` 的调用方（`SandboxLevelButton`、`SandboxLevelSpecialButton`、`SandboxSkullLevelButton`、`RaceLevelButton`、`ContentLock`、`TooltipInfo`） | 17 | EpisodeButtonAction、SandboxSelectorAction、RaceLevelSelectorAction、PageSelectorAction |
| 6. 游戏内菜单 | `InGameLevelCompleteMenu`（10）、`InGameBuildMenu`（5）、`InGamePreviewMenu`（4）、`InGamePauseMenu`（3）、`InGameFlightMenu`（3）、`InGameCakeRaceCompleteMenu`（2 runtime）、`EpisodeLootCrate`（2） | 29 | LevelCompleteAction、CustomizePartWidgetAction、ExtendedScrollListAction、ScrollListAction、SchematicButtonAction、ToolboxButtonAction |
| 7. 蛋糕赛与每日挑战 | `CakeRaceMenu.unity`（5）、`CakeRaceLocked`/`CakeRaceUnlocked`/`CakeRaceTutorialBook`（10）、`KingsFavoritePopup`（3）、`LeaderboardDialog`（2）、`SeasonEndDialog`（2）、`DailyChallengeDialog`（17），以及 `CakeRaceMenu.OnEnable` 的运行时 `Reset` | 39 | CakeRaceMenuAction、CakeRace*DialogAction、LeaderboardDialogAction、DailyChallengeDialogAction |
| 8. 奖励、推广与过场 | `CrossPromotionOverlay`（7）、`TutorialBook`（4）、`UnlockLootCrateSlot`（4）、`LootCratePopup`（1）、`RewardPopup`（1）、16 个 `Cutscenes/*.unity`（20） | 37 | ComicPlayerAction、CutsceneAction、CrossPromotionOverlayAction、TutorialBookAction |
| 9. Workshop 与剩余 | `Workshop.unity`（7，含 2 个 PullButton）、`KingPigFeed.unity`（5）、`PartListing`（3）、`ScrapButton`（1）、`WorkshopIntroduction`（1）、`Slot`（1）、`UnlockRoadHogsPartsDialog`（3）、`RoadHogsUnlockDialog`（3）、`SandboxUnlock`（3）、`SpecialSandboxUnlock`（3） | 30 | WorkshopMenuAction、KingPigFeedLevelAction、PartListingAction、ScrollListAction、SandboxUnlockDialogAction、UnlockRoadHogsPartsAction、LootCrateSlotAction |
| 10. 收尾 | 10a：`SpineBaked/Wheel_Parent/LootWheel_Baked.prefab`（2 个 active 目标缺组件，1 个正常；删除）、代码里剩下的两处 `SetMethod`（`PartListingScrollbar.SetNewPartButton`、`CustomizePartUI.InitButtons`，见“批次 9”）；10b：删除 `MethodCaller`/`methodToCall`/旧检查/双路径；`[FormerlySerializedAs]` 无需新增（字段删除，不是改名） | 3 | 无（修复或删除这个未被引用的 bake 试点） |

表中用目录或通配写的行，完整资产集合就是 [methodcaller-inventory.txt](../../../../tools/analysis/methodcaller-inventory.txt) 的 Assets 表里该前缀下的全部资产；括号里的数字是该资产的 active + runtime 站点数。批次之间共享动作组件；一个 family 在它第一次出现的批次里新增。第 1 批先验证两类难点：`ConfirmationPopup`/`NotificationPopup` 是 Prefab，`ContentNotAvailable` 的目标是同一物体上的 `TooltipInfo` 组件；第 2 批验证 24 个同方法的 `Shop.ConfirmPurchase` 参数；第 3 批原计划验证运行时改 kind 和 `ScreenshotCapture`，实际两者都不在批次 3 的资产上（见“批次 3”），运行时改 kind 顺延到第 4 批；第 4 批验证 6 个场景和 `LevelSelector` 的参数复用；第 9 批验证 `PullButton`。原来的第 4 批（55 个站点）在实施时拆成第 4、5 两批（见“批次 4”），其后的批次号顺延一位。原来的第 7 批（76 个站点）同样拆成第 7、8 两批（见“批次 7”），其后的批次号再顺延一位。每批结束重跑 inventory：旧键为 0、动作数等于基线、`--strict` 无新增问题。

## 试点（批次 1）

试点 PR 落地了基础设施、批次 1 的迁移工具和批次 1 的迁移本身。资产由 `MethodCallerMigration.Apply(1)` 在集成 Editor 里改写（`editor_lock.py` 下，先 `editor_reset.py`，再把集成 worktree 分离检出到分支头），结果单独成一个提交；本笔记不允许手改 YAML，这批也没有手改。

已落地：

- 运行时：`IPressAction`、`PressAction`（`Target`、`Prepare`、`Invoke`），批次 1 的 5 个动作 `NotificationPopupAction`、`ConfirmationPopupAction`（`Kind`: `None = 0`、`DismissDialog = 1`、`ExitGame = 2`）、`TooltipInfoAction`、`LevelsUnlockDialogAction`、`ButtonCallbackAction`；`Button.m_action` 与双路径。动作放在目标类旁边（`Ui/`、`Menus/`），命名空间跟目标类一致。
- 迁移脚本 `Assets/Editor/MethodCallerMigration.cs`（命名空间 `RiseAndSwine.EditorTools`）：映射表用 `typeof`/`nameof` 和 `Kind` 枚举值写，改名会让它编译失败；只支持 prefab、只支持 `Button`、只支持无参方法（有效参数个数为 0；`notificationpopup` 的 OK 按钮和 `ContentNotAvailable` 各有 1 个被 `PrepareCall` 丢掉的陈旧参数，迁移后自然消失），其余情况报错。
- 检查：`PressActionChecks`（namecheck，含自检）、`expected/press-actions.txt` 快照、`migrated-press-actions.txt`、`PressActionAssetChecks` + `PressActionTests`（EditMode）、`methodcaller_inventory.py --verify`（含单元测试）。
- 迁移结果：6 个 prefab 的 8 个按钮各得到一个动作组件，旧 MethodCaller 清空；6 个资产写进 `migrated-press-actions.txt`；`tools/analysis/press-action-manifests/batch-1.json` 记录 8 个站点。重跑 inventory：active 站点 290 → 282，空槽 187 → 195（迁移后的按钮保留一个清空的 MethodCaller），已知陈旧参数 15 → 13。Unity 保存时把这几个 prefab 里空的 `m_Name:` 等写成带尾随空格，这是 Unity 自己的输出，仓库里大多数 prefab 本来就是这样，没有改回去。

试点证明了什么：

- 直接改 Prefab 资产（`AddComponent` + `SavePrefabAsset`，不进 prefab stage、不实例化）在 Unity 6.7 上可行，不需要退回 `LoadPrefabContents`。
- `PressActionTests` 三个测试在迁移前后都通过：`Check(1)` 只读校验、在预览场景的未激活内存副本上改写（不创建资产，不跑游戏脚本的 Awake/OnEnable）、以及对迁移后真实 prefab 的绑定检查。
- `methodcaller_inventory.py --verify tools/analysis/press-action-manifests/batch-1.json --base <迁移前提交>` 通过；把 `confirmationpopup` OK 按钮的 `m_kind` 临时改成 1 时它报 `m_kind is 1; ConfirmationPopup.ExitGame maps to 2`，说明期望值来自代码而不是 manifest。
- Play mode：在 MainMenu 打开关于页，按它迁移后的关闭按钮（`Button.Activate()`），调用的是 `LevelsUnlockDialogAction`，页面关闭，控制台 0 条错误。离屏 Editor 截图 `text/menus/AboutPage` 在 `origin/main` 和迁移后逐像素相同。
- namecheck 自检证明改名目标方法、kind 与方法不一致、新增 kind 无 case、重排 kind、按名字调用、指错组件、动作不在按钮上、孤儿动作、kind 为 `None` 或未定义、default 不记日志或 `goto case` 派发、在 default 里读动作字段或在 default 参数里调用方法、已迁移资产残留 MethodCaller 都会失败。

还剩什么：

1. 批次 2 起：带参数的动作（映射表加参数字段、`--verify` 比对参数值；批次 2 已做，见下）；`AnimatedButton.m_action`；运行时调用方（`Reset`/`SetParameter(s)`/`GetParameter`）与资产同批改写；测试支持代码和 `ScreenshotCapture` 按动作类型找按钮。
2. 批次 3 起：场景（迁移脚本目前拒绝 `.unity`）、嵌套 Prefab 实例与 variant（脚本已对按钮和目标显式拒绝，届时改用 `LoadPrefabContents`）；批次 9：`PullButton`。
3. 试点没有覆盖的按钮路径：确认弹窗的“退出游戏”、通知弹窗、资源加载错误提示和 `ContentNotAvailable` 的提示只在 EditMode 绑定检查和 `--verify` 里验证过，没有在 Play mode 里逐个按过。

## 批次 2（Shop 与购买）

7 个 prefab（`Shop` 40、`GetMoreScrapPopup`/`LPASandboxUnlock`/`NoFreeSlotsPopup`/`PurchaseLootcrateConfirmation`/`PurchaseProductConfirmation`/`ResourceBar` 各 3）的 58 个站点，由 `MethodCallerMigration.Apply(2)` 在集成 Editor 里改写（与试点同样的锁、reset、分离检出），结果单独成一个提交，没有手改 YAML。`Shop.prefab` 的 diff 约 4,500 行，大头是 Unity 保存时给空的 `m_Name:`、`m_EditorClassIdentifier:` 等加的尾随空格，与试点相同，没有改回。

新增动作（放在目标类旁边，命名空间跟目标类一致）：`ShopAction`（`Close = 1`、`ChangeShopPage = 2`、`ConfirmPurchase = 3`、`ConfirmLootCratePurchase = 4`，参数字段 `m_pageName`、`m_immediately`、`m_productName`、`m_spriteId`、`m_effectId`、`m_count`）、`TextDialogAction`（`Close`、`Confirm`）、`PurchaseProductConfirmDialogAction`（`Close`、`Confirm`）、`UnlockLootCrateSlotDialogAction`（`TryToUnlock`、`DiscardCrate`），以及单方法的 `DialogAction`、`PurchaseInfoAction`、`FreeLootCrateAction`、`PlayerProgressBarAction`、`ScrapButtonAction`。`Kind` 只列本批用到的方法，以后的批次在末尾追加。

这批验证并修正了什么：

- **参数**：映射表给带参数的方法写上动作的参数字段名（私有字段，只能写字符串；写之前用反射查字段存在、可序列化、类型等于参数类型）。脚本按 `GetParameters` 的规则算有效参数后写进字段，manifest 每个站点多一个 `Arguments`。`--verify` 不信这张表：它从动作 `Invoke` 源码里该方法调用的实参读出字段顺序，用 base 时存储的参数算出期望值，比对 prefab 字段和 manifest。把 `SuperGlue` 页签的 `m_pageName` 临时改成 `TurboCharge` 时它报 `m_pageName is 'TurboCharge'; ChangeShopPage's parameter 0 was 'SuperGlue' at base`。
- **24 个 `Shop.ConfirmPurchase` 和 1 个 `ConfirmLootCratePurchase`**：存储的参数全是空串和 0，真正的值是 `PurchaseInfo.UpdateParameters` 在 `Start` 和目录加载后写进按钮 MethodCaller 的。它原来按方法参数个数分支（4 个写全部、1 个只写商品名、0 个不写；2、3 个参数的分支没有按钮会走到）。迁移后 MethodCaller 已清空，旧代码会在 `GetParameters` 里对空的 `m_targetObject` 抛异常，所以同批改成：按钮的动作是 `ShopAction` 时调用 `SetPurchase` 写四个字段，否则（`PurchaseInfoAction`）什么都不写。`ConfirmLootCratePurchase` 只传商品名，另外三个字段写了也不会被读。`PurchaseInfo` 只出现在 `Shop.prefab`，30 个全在本批，没有留双路径。
- **`new` 隐藏**：`PurchaseProductConfirmDialog` 用 `public new void Close()`/`Confirm()` 隐藏 `TextDialog` 的同名方法。MethodCaller 在组件自己的类型上 `GetMethod`，调的是 `new` 的那个；通过 `TextDialog` 类型的 `m_target` 调用会落到基类方法（`Close` 是 virtual，但 `new` 开了新槽，不参与派发），少发 `ClosedPurchaseConfirmation` 事件。所以它有自己的动作，脚本检查“经 `m_target` 声明类型绑定的方法，在虚派发后等于 `PrepareCall` 找到的方法”（`GetBaseDefinition` 比对），`--verify` 在多个动作都能放下组件时取 `m_target` 类型最近的，方法声明在动作 `m_target` 类型之下时拒绝。
- **`GetComponent(string)` 返回子类**：`GetMoreScrapPopup` 的按钮存的是 `TextDialog`，根上挂的是 `GetMoreScrapDialog : TextDialog`；集成 Editor 里 `GetComponent("TextDialog")` 返回它。试点的“按类名逐个比对组件”在这里找不到组件，所以改成按类型找第一个该类型或子类的组件；`--verify` 也改成按 base 时 YAML 的组件顺序找第一个类名相同或派生自它的脚本，`m_target` 必须正是它，期望动作按它的实际类型推出。
- **Editor 与 player 解析名字不同**：`Shop/ConfirmationPopupRestore/CloseButton` 存的是 `Dialog.Close`。集成 Editor 里 `GetComponent("Dialog")` 返回 null，因为 Input System 包有一个仅 Editor 的 `UnityEngine.InputSystem.Editor.Dialog`（不是组件），名字先解析到它；`GetComponent<RiseAndSwine.Ui.Dialog>()` 能找到。player 里没有这个类型，按钮应当能用（推断，没有在 player 里测）。也就是说迁移前这个按钮在 Editor 的 Play mode 里会先记 Error 再抛 `NullReferenceException`，迁移后在 Editor 里也能关闭弹窗，这是只影响 Editor 的修正。脚本因此不再直接调 Editor 的 `GetComponent(string)`，而是在所有组件类型（`TypeCache.GetTypesDerivedFrom<Component>()`）里按名字找，必须恰好一个，再 `GetComponent(Type)`。
- 重跑 inventory：active 站点 282 → 224，空槽 195 → 253，已知陈旧参数 13 → 7（`FreeLootCrate.GiveReward` 1、`PurchaseInfo.Purchase` 4、`ConfirmLootCratePurchase` 1 个被丢掉的存储项随迁移消失），`--strict` 只剩迁移前就有的 6 个 null-target 和 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-2.json --base <迁移前提交>` 通过。
- **Unity 保存时按 `[FormerlySerializedAs]` 改写字段名**（#347 的审查要求记下）：`SavePrefabAsset` 写的是当前序列化布局，所以 prefab 里还用旧名字存的字段会以新名字写回，值不变。本批 `Shop.prefab` 里 `FreeLootCrate` 的 `crateType`/`crateID` 变成了 `m_crateType`/`m_crateId`。这不是迁移脚本改的，旧名字靠 `[FormerlySerializedAs]` 本来就能读；但它意味着迁移 diff 里会出现与按钮无关的字段改名，审查时按“改名前后值相同”核对。
- 测试：`ShopBatchCanBeMigrated`、`MigratingCopiesOfTheShopBatchLeavesBoundActions` 照试点的两个测试加上；`--verify` 的单元测试加了参数不符、参数字段缺失、manifest 参数不符、最近 `m_target` 类型、方法在 `m_target` 类型之下被隐藏、`GetComponent` 按名字找到子类。

还剩什么（在试点的清单之外）：

1. 枚举参数（`URLManager.LinkType`）：脚本和 `--verify` 目前只支持 `string`/`int`/`bool`，遇到别的类型报错。（批次 8 已支持，见“批次 8”。）
2. 本批按钮没有在 Play mode 里逐个按过；商店购买需要目录和货币，确认路径只由 `--verify`、EditMode 绑定检查和本地 Unity 检查的冒烟测试覆盖。

## 批次 3（主菜单与选项）

`Scene/Scenes/UI/MainMenu.unity`（30 个 active + 2 个目标为 null）、`Prefab/CreditsMenu.prefab`（3）、`Resources/optionbuttons/aboutbutton.prefab`、`moregamesbutton.prefab`（各 1 个目标为 null）的 37 个站点，由 `MethodCallerMigration.Apply(3)` 在集成 Editor 里改写（同样的锁、reset、分离检出到分支头），结果单独成一个提交，没有手改 YAML。33 个站点得到动作，4 个目标为 null 的槽清空、不生成动作（`MainMenu.SocialButtonpressed`、`OpenSandboxIAP`、`OpenRovioProductsOverlay`、`KingPigFeedLevel.ShowTutorialScreen`：没有代码在运行时给它们填目标，今天按下也不调用任何东西）。

新增动作（放在目标类旁边）：`MainMenuAction`（`OpenLevelMenu = 1` 到 `SetFullscreen = 11`，只列本批用到的 11 个方法；`CurrentKind` 给测试按 kind 找按钮）、`SettingsPopupAction`（`Close`、`Open`）、`RewardDialogAction`（`ClaimReward`、`Open`、`Close`），以及单方法的 `NotificationButtonAction`、`AudioButtonAction`、`FacebookLoginButtonAction`、`LootWheelAction`、`LootWheelRewardingRoutineAction`、`FreeCrateAdRewardAction`、`CreditsMenuAction`、`CreditsScrollerAction`、`DialogOpenAction`。复用已有的 `ConfirmationPopupAction`、`FreeLootCrateAction`、`DialogAction`、`TextDialogAction`。

这批验证并修正了什么：

- **场景**：迁移脚本支持 `.unity`（做法见“迁移脚本”第 3 步）。集成 Editor 里先 `Check(3)` 再 `Apply(3)`，都没有控制台 Error。保存后的 `MainMenu.unity` 与迁移前逐文档比较（按 fileID，结构化解析，不是文本 diff）：除了 30 个新增动作组件、按钮的 `m_action`/`methodToCall` 和 GameObject 组件列表末尾追加的一项之外，唯一的变化是 Unity 按 `[FormerlySerializedAs]` 把 5 个组件的 39 个旧字段名写成新名字，值全部相同：`LootWheel` 20 个（`popup` → `m_popup`、`spinVelocity` → `m_spinVelocity` 等）、`LootWheelRewardingRoutine` 11 个（`rewardAnimation`、`showTime` 等）、`LootWheelPopup` 5 个（`lootWheel`、`enabledSpinButton` 等）、`MenuLootCrateSlotIndicator` 2 个（`shine`、`slotCount`）、`FreeCrateAdReward` 1 个（`cratePosition`）；`CreditsMenu.prefab` 同样只有 `FreeLootCrate` 的 `crateType`/`crateID` 改名。打开场景时运行的 Edit mode 脚本没有改动任何已有对象。
- **AnimatedButton**：`AnimatedButton` 加了 `m_action`，双路径与 `Button` 相同（运行时 `SetMethod` 过的方法名非空时仍走 MethodCaller）。`StartLayout/CakeRaceButton` 是第一个迁移的 `AnimatedButton`。迁移脚本、`PressActionAssetChecks` 都按“`Button` 或 `AnimatedButton`”处理 owner；namecheck 的 YAML 检查本来就按字段类型（`PressAction`）找，不需要改。
- **`new` 隐藏又一例**：`SettingsPopup` 用 `public new void Open()`/`Close()` 隐藏 `TextDialog` 的同名虚方法，所以有自己的 `SettingsPopupAction`；`--verify` 的“最近 `m_target` 类型”规则选它而不是 `TextDialogAction`。`LootWheelPopup` 没有隐藏 `Close`，按 `TextDialogAction.Close` 迁移，它存的那个 bool 参数是被 `PrepareCall` 丢掉的陈旧项。
- **单方法 family 后来多了一个方法**：`Dialog` 在基线里有 `Close`（2）和 `Open`（1）两个方法，批次 2 只遇到 `Close`，按单方法做了没有 `Kind` 的 `DialogAction`。现在要给它加 `Kind`，`Shop.prefab` 里已迁移的那个 `DialogAction` 没有存 `m_kind`，读出来是 `None`，必须先改写已迁移的数据。所以 `Dialog.Open` 单独成 `DialogOpenAction`。以后的批次照此处理：已迁移的单方法动作不改成多方法，新方法另起一个单方法动作；还没迁移的 family 按基线 inventory 的方法数决定要不要 `Kind`。
- **运行时改 kind**：分批表原计划在第 3 批验证。实际按脚本 GUID 查过，`SetMethod`/`SetParameter(s)`/`GetParameter`/`Reset` 的调用方（`LevelSelector`、`LevelComplete`、`TooltipInfo`、`ContentLock` 等 10 个类）都不在批次 3 的资产里，主菜单代码也不改按钮。所以这批没有运行时改 kind，`SetKind` 等到第 4 批（`LevelSelector`）随资产一起加。
- **`ScreenshotCapture`**：它对主菜单直接调用 `MainMenu` 的方法，不按 `MethodToInvoke` 找批次 3 的按钮；按名字找按钮的两处（`LockedButton` 的 `OpenSandboxUnlockDialog`、`Opens<T>` 的 `TextDialog.Open`）是运行时 `SetMethod` 写的，属于第 4、7 批，双路径下仍然有效。本批用它做迁移前后的截图比较（结果见下）。按名字找批次 3 按钮的是测试支持代码：`PlayModeSmokeTestSupport` 找开始按钮（`MainMenu.OpenLevelMenu`），`WheelTraceTestSupport` 找转盘的 Spin 按钮，同批改成按 `MainMenuAction.CurrentKind` 和 `LootWheelAction` 找。
- **动画事件**：#347 的审查指出 `AnimationPlayback` 会遍历这些 UI 对象（见“未决问题”的更正）。本批有两个按钮的 GameObject 上挂着 `AnimationPlayback`：`StartLayout/StartButton`（`Button_MouseOver.anim`）和 `OptionsGearButton/GearButton`（`GearAnimation.anim`），所以动作组件确实会被它遍历；这两个 clip 都没有事件（仓库里仅有的两条动画事件不在本批资产上），迁移时的冲突检查也通过了；迁移脚本和 `PrefabActionsAreBound` 现在拒绝事件名与动作方法名冲突。
- **`--verify` 按位置比参数**（#347 的审查）：见“迁移脚本”第 6 步。本批没有带参数的站点，新规则由单元测试覆盖（两个同类型、值相等的参数被调换；字段类型不符；存储项的参数名对不上）。批次 2 的 manifest 没有 `ArgumentFields`，用现在的代码重跑它的 `--verify` 会报缺字段；它在自己的提交上已经验证过。
- 重跑 inventory：active 站点 224 → 191，空槽 253 → 290，目标为 null 6 → 2，已知陈旧参数 7 → 6（`LootWheelPopup.Close` 的 1 个），不同调用对 124 → 96；`--strict` 只剩迁移前就有的 2 个 null-target（`InGameCakeRaceCompleteMenu`，批次 6）和 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-3.json --base <迁移前提交>` 通过；把开始按钮的 `m_kind` 临时改成 3 时它报 `m_kind is 3; MainMenu.OpenLevelMenu maps to 1`。
- 测试：`MainMenuBatchCanBeMigrated`（`CheckPrefabs(3)`，不开场景）、`MigratingCopiesOfTheMainMenuBatchLeavesBoundActions`（只有 prefab）。

截图（离屏 Editor 截图，1920x1080，`--filter '^(ui/main_menu|ui/settings_panel|ui/credits|ui/loot_wheel|text/menus/|text/credits/)'`，28 张）：迁移前的提交和迁移后的提交比较，27 张逐像素相同；`text/menus/SettingsPopup` 只在支持 ID 那一行文字上不同（平均差 0.261），迁移前的两次运行之间同一处也不同（0.273），那是每次运行新生成的玩家客户 ID，不是迁移引起的。

还剩什么（在前两批的清单之外）：

1. 本批按钮没有在 Play mode 里逐个按过；开始按钮由 PlayMode 冒烟测试按（本地 Unity 检查），转盘 Spin 由 `WheelTraceTestSupport` 按，其余只由 `--verify`、namecheck 的 YAML 检查和截图覆盖。

## 批次 4（选关：章节）

6 个 `Scene/Scenes/UI/LevelSelection/Episode*LevelSelection.unity` 的 38 个站点（每个场景 `LevelSelector` 的开场/结尾过场、翻页、返回按钮，第 5、6 章还有中段过场，再加一个 `ShopOpener.OpenShop` 商店按钮），由 `MethodCallerMigration.Apply(4)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交），结果单独成一个提交，没有手改 YAML。原分批表的第 4 批有 55 个站点，超出一次审阅的量；沙盒、竞速、章节选择和 7 个章节按钮（17 个站点）各有自己的运行时 `SetMethod` 调用方，拆成第 5 批，其后批次号顺延。

新增动作：`LevelSelectorAction`（`LoadLevel = 1`、`LoadStarLevel = 2`、`LoadOpeningCutscene = 3`、`LoadMidCutscene = 4`、`LoadEndingCutscene = 5`、`NextPage = 6`、`PreviousPage = 7`、`GoToEpisodeSelection = 8`；基线 inventory 里 `LevelSelector` 有 6 个数据方法，加上运行时 `SetMethod` 的 `LoadLevel`、`LoadStarLevel` 共 8 个，一次列全），单方法的 `ShopOpenerAction`。

这批验证并修正了什么：

- **运行时改 kind**：`LevelSelector` 是第一个在运行时改按钮方法的调用方。关卡按钮由 `LevelButton.prefab`/`LevelJokerButton*.prefab` 实例化，它们的 MethodCaller 是空槽，`UnlockLevel` 以前 `SetMethod(selector, LoadLevel 或 LoadStarLevel, index)`，`CreateButtons` 再在开场过场没看过时把第 1 关改成 `LoadOpeningCutscene`、中段过场没看过时把第 16 关改成 `LoadMidCutscene`（只改方法，参数保留）。现在 `UnlockLevel` 在按钮上 `AddComponent<LevelSelectorAction>()`，`Set(selector, kind, index)` 后 `Button.SetAction`；`CreateButtons` 调 `SetKind`，只改 kind。动作在运行时加，而不是预先放在关卡按钮 prefab 上：`m_target` 是场景里的 `LevelSelector`，prefab 里放不下，而一个没有目标、kind 为 `None` 的动作会被绑定检查和 `Prepare` 当成坏数据。锁着的关卡以前没有 `SetMethod`，现在也没有动作，按下仍然什么都不调用。`AddComponent` 不调用 `Random`，动作没有 `Awake`/`Update`；关卡按钮的 clip 没有动画事件。
- **参数复用**：`SetMethod(component, name)` 保留旧 `m_parameters` 同下标的值，所以第 1 关的开场过场按钮把 `"0"` 传给 `LoadOpeningCutscene`，第 16 关把 `("15", false)` 传给 `LoadMidCutscene`；两个方法都不读这个字符串。`LevelSelectorAction` 因此只有一个字符串字段 `m_levelOrCutscene`，所有带字符串参数的 kind 都传它，`SetKind` 不动它；`m_isStartedFromLevelSelection` 只给 `LoadMidCutscene`，新加的动作是 false，与 `GetParameters` 补的默认值相同。场景里第 5、6 章的中段过场按钮存的是 `true`，迁移后照传。
- **运行时检查**：`TestSupport/LevelButtonActionCheck` 在 PlayMode 冒烟测试打开第 1 章选关后，对每个关卡按钮按 `CreateButtons`/`UnlockLevel` 的条件在一个自己的 `MethodCaller` 上重放旧的 `SetMethod` 调用，要求按钮的动作调用的方法（kind 名）和 `CreateParameterObjects()` 的实参与旧 MethodCaller 一致，锁着的按钮没有动作，按钮的 MethodCaller 仍为空。新用户存档下第 1 关走 `SetKind(LoadOpeningCutscene)`；`LoadStarLevel` 和中段过场的分支在这个存档下不出现，只由同一份比较的代码覆盖，没有在 Play mode 里跑到。它用旧 `MethodCaller` 做对照，所以会和 `MethodCaller` 一起在最后一批删除。它读“过场看过没有”的存档键用新加的键族 `ProgressKeys.CutscenePlayed`（`SaveKeyFamilyTests` 对照原表达式 `cutscene + "_played"`），游戏里拼这个键的老调用点（`LevelSelector`、`LevelComplete`、`Cutscene`、`ComicPlayer`）仍在 `save-key-source` 基线里，按存档 DTO 笔记的分批迁移。批次 5 起它不再比较 kind 名和自己抄的参数字段表，而是用 `PressActionDispatch` 从 `Invoke` 的已编译代码读出派发（见“批次 5”）。
- **`GetParameter` 读者**：`LevelSelector.OpeningCutscene`/`MidCutscene`/`EndingCutscene` 和 `CreateButtons` 末尾按过场按钮的第一个参数判断“看过没有”，以前读 MethodCaller 的 `GetParameter<string>(0)`，现在读按钮动作的 `LevelOrCutscene`。按钮没有 `LevelSelectorAction` 时以前抛异常，现在也抛（`InvalidCastException`/`NullReferenceException`）。`PlayModeSmokeTestSupport` 按动作找第 1 关按钮，跳过开场过场时用 `Set(selector, LoadLevel, "0")` 代替原来的 `SetMethod`。
- 本批的 6 个资产都是场景，`PressActionTests` 的 `CheckPrefabs`/内存副本测试对它们没有可做的事，没有加新测试；场景由迁移前的 `Check(4)` 和 namecheck 的 YAML 检查覆盖。
- **场景保存**：6 个场景与迁移前逐文档比较（按 fileID，结构化解析，不是文本 diff）：除了 38 个新增动作组件、38 个按钮的 `m_action`/`methodToCall` 和它们 GameObject 组件列表末尾追加的一项之外，只有两类变化：12 个未迁移的空槽按钮写出了默认的 `m_action: {fileID: 0}`，18 个 `AnimationPlayback` 写出了默认的 `m_PlaybackCurves: []`；两者都是代码里已有字段的默认值，Unity 保存时补上，读出来与缺省相同。
- 重跑 inventory：active 站点 191 → 153，空槽 290 → 328，不同调用对 96 → 90；代码里的 `SetMethod` 调用点 26 → 25（`LevelSelector` 的 3 个和冒烟测试的 1 个删掉，`LevelButtonActionCheck` 的 3 个是对照用的）；`--strict` 只剩迁移前就有的 2 个 null-target 和 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-4.json --base <迁移前提交>` 通过；把第 1 章开场过场按钮的 `m_kind` 临时改成 5 时它报 `m_kind is 5; LevelSelector.LoadOpeningCutscene maps to 3`。

截图（离屏 Editor 截图，1920x1080，`--filter '^ui/level_selection/Episode'`，6 张）：迁移前（批次 3 的提交）和迁移后比较，6 张都在阈值内，但没有一张逐像素相同：平均差第 6 章 0.029、第 5 章 0.005，其余四章 0.000，差异在背景上方几段动画弧线和按钮边缘。迁移前的提交自己跑两次，同样的位置差 0.076（第 6 章）、0.006（第 5 章），所以这是选关背景动画的采样噪声，不是迁移引起的。

还剩什么（在前几批的清单之外）：

1. 本批场景按钮没有在 Play mode 里逐个按过；第 1 关按钮由 PlayMode 冒烟测试按（本地 Unity 检查），其余只由 `--verify`、namecheck 的 YAML 检查、`LevelButtonActionCheck` 和截图覆盖。
2. `LoadStarLevel` 和中段过场的运行时分支没有在 Play mode 里走到（冒烟测试的新存档到不了）。

## 批次 5（选关：沙盒、竞速与章节选择）

`Scene/Scenes/UI/Prefabs/EpisodeSelection.unity`（3）、`LevelSelection/RaceLevelSelection.unity`（3）、`LevelSelection/SandboxLevelSelection.unity`（4）和 7 个 `Prefab/EpisodeButton{Forest,Halloween,Jungle,MM,Night,Plateau,Race}.prefab`（各 1）的 17 个站点，由 `MethodCallerMigration.Apply(5)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交），结果单独成一个提交，没有手改 YAML。章节按钮 prefab 排在场景前面：`EpisodeSelection.unity` 把它们作为 prefab 实例持有（没有对 `methodToCall` 的 override），先改 prefab，场景里的实例随之得到动作。

新增动作：`EpisodeButtonAction`（单方法，带一个字符串参数 `m_levelSelectionPage`；迁移脚本为“无 Kind 但带参数”的映射加了一个 `Mapping.Of` 重载）、`CompactEpisodeSelectorAction`（`GoToMainMenu = 1`、`ReleaseRotation = 2`）、`PageSelectorAction`（`NextPage = 1`、`PreviousPage = 2`）、`RaceLevelSelectorAction`（`GoToEpisodeSelection = 1`、`OpenLeaderboard = 2`、`LoadRaceLevel = 3`）、`SandboxSelectorAction`（`GoToEpisodeSelection = 1`、`LoadSandboxLevel = 2`、`OpenIapPopup = 3`），以及只在运行时出现的 `SandboxLevelButtonAction`（`OpenSandboxUnlockDialog = 1`、`OpenFieldOfDreamsShopPage = 2`）、`ContentLockAction`、`SpecialSandboxUnlockDialogAction`（`Close = 1`、`Confirm = 2`、`Open = 3`，按基线 inventory 的两个数据方法加运行时的 `Open` 一次列全）。`TextDialogAction.Kind` 末尾追加 `Open = 3`；`TooltipInfoAction`、`TextDialogAction` 加了运行时用的 `Set`。复用 `ShopOpenerAction`。

这批验证并修正了什么：

- **运行时调用方**：`SandboxLevelButton`（6 处）、`SandboxLevelSpecialButton`（2）、`SandboxSkullLevelButton`（3）、`RaceLevelButton`（3）、`ContentLock`（1）、`TooltipInfo`（1）共 16 处 `SetMethod` 改成 `button.SetAction(button.ActionOf<T>().Set(...))`。它们改的按钮除了章节按钮（`ContentLock` 接管）之外都是数据里的空槽，所以动作只能在运行时加，理由同批次 4。和批次 4 的 `AddComponent` 不同，`ActionOf` 先找按钮 GameObject 上已有的同类动作再复用，没有才 `AddComponent`：`SandboxLevelButton.OnEnable` 每次启用都会调用，`SandboxLevelSpecialButton` 在购买事件后再调一次，旧 `SetMethod` 只是反复改同一个 MethodCaller，按“每次加一个组件”做会在按钮上堆组件。复用同类动作也保留了调用方没有设置的参数，对应 `SetMethod(component, name)` 保留旧 `m_parameters` 的规则。类型不同时（例如 `RaceLevelButton` 先给按钮 `TextDialog.Open`、再改成 `LoadRaceLevel`；`ContentLock` 接管章节按钮的 `EpisodeButtonAction`），新动作成为 `m_action`，旧动作留在 GameObject 上但不再被按钮调用，和旧代码“最后一次 `SetMethod` 胜出”相同。
- **目标为空时不改按钮**：旧 `SetMethod` 第一行就读 `targetComponent.gameObject`，目标为 null 时在改 MethodCaller 之前抛 `NullReferenceException`，按钮保持原样。最初的写法（`UseAction<T>()` 先把动作设成 `m_action`，再 `Set`）在目标为 null 时不抛，留下一个按下才抛的空目标动作。运行时检查在 `SandboxLevelSelection.unity` 里发现了这种按钮：`SandboxLevelSpecialButton.Start` 在父级的父级上找不到 `SandboxSelector`。现在每个动作的 `Set` 先 `RequireTarget`，目标为 null 就在改任何字段之前抛同样的异常，按钮只在 `Set` 返回之后才通过 `SetAction` 拿到动作；`ActionOf` 可能已经加上的空组件不被任何按钮引用。批次 4 的 `LevelSelectorAction.Set` 目标总是 `GetComponent<LevelSelector>()` 的结果，没有改。
- **`new` 隐藏又一例**：`SpecialSandboxUnlockDialog` 用 `new` 隐藏 `TextDialog` 的 `Open`/`Close`/`Confirm`，`SetMethod` 按对话框自己的类型找方法，所以 `SandboxSkullLevelButton` 用 `SpecialSandboxUnlockDialogAction`；`LPASandboxUnlock` 和 `RoadHogsUnlockDialog` 根上就是 `TextDialog`，用 `TextDialogAction.Open`。
- **命名**：`SandboxSelector.OpenIAPPopup` 改名为 `OpenIapPopup`。kind 必须与方法同名（`PressActionChecks`），而三个字母的缩写违反命名规则，namecheck 的风格基线不允许新文件增加欠账。这个方法只有 `SandboxLevelSpecialButton` 的运行时 `SetMethod` 调用（`nameof`），任何数据都不存它的名字，所以直接改名，`SandboxSelector.cs` 的 method-name 欠账随之归零。
- **运行时检查证明派发本身**（#366 的审查）：批次 4 的 `LevelButtonActionCheck` 比较的是动作的 kind 名和它自己抄的一份“kind → 参数字段”表；`Invoke` 里 kind 派发错方法（例如星级关派发到普通关）时，这两份表互相一致，检查照样通过。现在 `TestSupport/PressActionDispatch` 从 `Invoke` 的已编译 IL（Editor 的 Mono，`GetMethodBody().GetILAsByteArray()`）读出派发：以动作当前的 `m_kind` 为常量，按 namecheck 允许的形状（`switch (m_kind)`，每个 case 一条 `m_target.X(字段...)`）执行到第一个 call，得到实际调用的方法、调用对象和传入的字段值；遇到形状之外的指令就报错。比较时取该方法在目标实际类型上的虚派发结果，与旧 `MethodCaller` 的 `GetComponent(name)` + `GetMethod(name)` 按元数据 token 比较，对象按引用比较，实参逐个比较。`LevelButtonActionCheck` 也改用它，删掉了自己的 kind 表。
- **运行时检查**：`TestSupport/SelectionButtonActionCheck` 对场景里每个活动的、由上述 6 个类改过的按钮，按旧代码的条件和 Awake → Start 的顺序在一个自己的 `MethodCaller` 上重放 `SetMethod`，再用 `PressActionDispatch` 比较；这些类没有改的按钮必须没有动作。重放里旧代码会抛异常的那一步（目标为 null、`m_Text` 为 null）让这个 `Start` 余下的调用不再发生。对话框由被测代码实例化，所以对话框实例取动作的目标，但要求它是旧代码实例化的那个 prefab 的克隆。`RaceLevelButton.Start` 在读完“是否解锁”之后才可能解锁下一关，所以“现在已解锁”对应两种历史，用它是否加了确认按钮区分。新的 PlayMode 测试 `SelectionButtonsMatchTheirOldSetMethodCalls` 用临时存档依次打开章节选择（章节面没有被这些类改过的按钮，所以和转过去的沙盒面合起来要求至少比较一个）、竞速选关和沙盒选关，本地检查里分别比较了 14、9、14 个按钮。`SandboxLevelSelection.unity` 已没有菜单能进入（`LoadSandboxLevelSelection` 打开的是章节选择的沙盒面），但场景仍在构建里，按截图工具的方式加载。这个场景在 Play mode 里本来就会抛三种异常，与本批无关：场景里的 `UnlockSandboxSequence` 在 `Awake` 里对章节选择的 `CompactEpisodeSelector` 启动协程，而这个场景没有它；骷髅/雕像按钮没有 `m_Text`；特殊沙盒按钮找不到 `SandboxSelector`（见上一条）。所以这个测试关掉 `LogAssert` 的失败日志，由测试支持代码自己收集 Error/Exception：只放过沙盒选关场景里、游戏代码第一帧是这三处的异常，其余任何一条都让测试失败。
- **截图工具**：`ScreenshotCapture` 找锁住的沙盒按钮和解锁对话框按钮，原来读 `MethodToInvoke`/`TargetObject`，改为按 `SandboxLevelButtonAction`、`TextDialogAction`/`SpecialSandboxUnlockDialogAction` 的 `Open` 和动作目标找。
- 测试：`SelectionBatchCanBeMigrated`（`CheckPrefabs(5)`）、`MigratingCopiesOfTheSelectionBatchLeavesBoundActions`（7 个 prefab）。namecheck 自检里“SetMethod 用字符串名”“SetMethod 目标不是 public”“nameof 限定错类”三个用例原来用 `TooltipInfo` 和 `SandboxLevelSpecialButton` 的 `SetMethod`，本批删掉了这两处，改用还在的 `PartListingScrollbar` 和 `LevelComplete`；`TooltipInfo.Show` 改成 private 仍由 `TooltipInfoAction` 的用例覆盖。

- **场景与 prefab 保存**：3 个场景和 7 个 prefab 与迁移前逐文档比较（按 fileID，结构化解析，忽略行尾空白）：除了 17 个新增动作组件、17 个按钮的 `m_action`/`methodToCall` 和它们 GameObject 组件列表末尾追加的一项之外，只有三类变化：27 个未迁移的空槽按钮写出了默认的 `m_action: {fileID: 0}`，`EpisodeSelection.unity` 的 2 个 `AnimationPlayback` 写出了默认的 `m_PlaybackCurves: []`，`SliderToggle` 按 `[FormerlySerializedAs]` 把 `episodeSelector`/`clickThreshold` 写成 `m_episodeSelector`/`m_clickThreshold`，值相同。竞速和沙盒选关场景的 diff 各一千多行，大头是 Unity 保存时给空的 `m_Name:` 等加的尾随空格，与批次 2 相同，没有改回。
- 重跑 inventory：active 站点 153 → 136，空槽 328 → 345，不同调用对 90 → 81；代码里的 `SetMethod` 调用点 25 → 24（6 个类的 16 处删掉，`SelectionButtonActionCheck` 的 15 处是对照用的）；`--strict` 只剩迁移前就有的 2 个 null-target 和 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-5.json --base <迁移前提交>` 通过；把章节选择返回按钮的 `m_kind` 临时改成 2 时它报 `m_kind is 2; CompactEpisodeSelector.GoToMainMenu maps to 1`。

截图（离屏 Editor 截图，1920x1080 和 1440x1080，`--filter` 取章节选择、竞速与沙盒选关、5 个解锁对话框，8 个目标）：迁移前（批次 4 的提交）和迁移后比较全部在阈值内，但 `text/levels/LPAUnlock`、`SandboxUnlock` 的平均差 0.3–0.5（对话框标题飘带两端和文字底板宽度不同）。把迁移前的提交再截一次，它和第一次截图之间正是同样的差异（0.369、0.315），而第二次的迁移前与迁移后 8 张平均差全是 0.000：差异来自 Editor reset 后的第一次截图，不是迁移引起的。

还剩什么（在前几批的清单之外）：

1. `SelectionButtonsMatchTheirOldSetMethodCalls` 用新存档，只走到新存档下的分支；Odyssey 构建的 `TooltipInfo.Show`、内容受限时的 `ContentLock`、竞速关在 `Start` 里被解锁的那种历史等只由同一份比较代码覆盖，没有在 Play mode 里跑到。
2. 本批场景按钮没有在 Play mode 里逐个按过。

## 批次 6（游戏内菜单）

`Prefab/InGameLevelCompleteMenu`（10）、`InGameBuildMenu`（5）、`InGamePreviewMenu`（4）、`InGamePauseMenu`（3）、`InGameFlightMenu`（3）、`InGameCakeRaceCompleteMenu`（2 个目标为 null）和 `EpisodeLootCrate`（2）共 7 个 prefab 的 29 个站点，由 `MethodCallerMigration.Apply(6)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交），结果单独成一个提交，没有手改 YAML。27 个站点得到动作；`InGameCakeRaceCompleteMenu` 的重试和下一关按钮存着 `RewardVideoButton.AddRewardOnRetryLevel` 但没有目标，清空、不生成动作（没有代码在运行时给它们填目标）。这些菜单都是普通 prefab：`InGameGUI.prefab` 和 `EpisodeSelection.unity` 只按引用持有它们（运行时 `Instantiate`），没有嵌套实例。

新增动作：`LevelCompleteAction`（`OpenObjectiveTutorial = 1`、`LoadEndingCutscene = 2`、`LoadMidCutscene = 3`、`LoadRaceLevel = 4`、`LoadSandboxLevelSelection = 5`、`LoadJokerLevel = 6`：基线 inventory 的 4 个数据方法加运行时 `SetMethod` 的 `LoadMidCutscene`、`LoadJokerLevel`，一次列全）、`DailyChallengeButtonAction`（`OnPress`、`CreateNewChallenge`）、`RewardVideoButtonAction`（`StartRewardVideo`、`AddRewardOnRetryLevel`）、`ExtendedScrollListAction`（`ScrollLeft`、`ScrollRight`）、`InGameFlightMenuAction`（`CompleteLevelWithOneStar`、`CompleteLevelWithThreeStars`，两个作弊按钮，方法体本来就是空的），以及单方法的 `PreviewMenuAction`（参数字段 `m_slot`）、`ToolboxButtonAction`、`SchematicButtonAction`、`CustomizePartWidgetAction`、`ExtraCoinsRewardButtonAction`、`DoubleRewardButtonAction`。复用 `AudioButtonAction`。分批表写的 `ScrollListAction` 不在本批：`ScrollList` 的站点都在 `KingPigFeed.unity`（批次 9），`ExtendedScrollList` 不是它的子类。`DoubleRewardButton` 在 `KingPigFeed.unity` 里还有一个同方法站点，到时复用单方法动作。

这批验证并修正了什么：

- **运行时调用方**：只有 `LevelComplete`。`ShowRewards` 给奖励里的按钮 `SetMethod`：三关全三星解锁隐藏关时，本章节那一份 `BonusLevelUnlock*/Open/JokerLevelButton` 设成 `LoadJokerLevel(sceneName)`；解锁沙盒时 `SandboxUnlock/Open/Sandbox` 设成 `LoadSandboxLevelSelection`（不传参数）。这两个按钮在数据里是空槽，改成 `button.SetAction(button.ActionOf<LevelCompleteAction>().Set(...))`，与批次 5 相同。`SetNextLevelButtons` 把过场按钮（数据里是 `LoadEndingCutscene`）按情况再设成 `LoadEndingCutscene` 或 `LoadMidCutscene`，`ActionOf` 找到的是迁移后已在按钮上的那个动作，`Set(this, kind)` 只改目标和 kind。`ShowUnlockedRaceLevelPart` 对竞速关按钮（数据里是 `LoadRaceLevel("")`）调 `SetParameter(identifier)`：迁移后 MethodCaller 已清空，旧代码会在 `GetParameters` 里对空目标抛异常，所以同批改成 `((LevelCompleteAction)button.Action).SetArgument(identifier)`；按钮没有这个动作时同样抛异常。
- **一个参数字段**：`LevelCompleteAction` 所有带字符串参数的 kind 共用 `m_argument`，理由同 `LevelSelectorAction`：旧 MethodCaller 只有一份参数表，`SetMethod(target, name)` 保留同下标的旧值，`SetParameter` 只改第 0 个，与方法无关。字段初值是空串：运行时新加的沙盒按钮动作没有被 `Set` 写参数，旧代码对空槽 `GetParameters` 补的是 `Parameter` 构造函数里的 `string.Empty`，`LoadSandboxLevelSelection` 不读它，但运行时检查逐个比较实参。
- **`BasePart.PartType` 用量不增加**：检查要知道 `ShowRewards` 走了哪一支，`LevelComplete` 新加的只读属性 `PartUnlocked`、`RaceLevelPartUnlocked` 各含一次 `PartType`；`ShowRewards` 和 `ResumeAnimations` 里原来的 4 处 `!= / == BasePart.PartType.Unknown` 改用这两个属性（同一个比较），文件的用量 12 → 10，`known-part-type-uses.txt` 随之收紧。
- **运行时检查**：新的 `TestSupport/LevelCompleteButtonActionCheck` 在 PlayMode 冒烟测试（`MainMenuToLevelCompleteAndSave`）的结算界面出现“继续”按钮之后、按下它之前运行。“prefab 存的是什么”取 `InGameGUI.levelCompleteMenuPrefab` 资产里对应按钮（按子物体下标和名字逐级对应）的动作，用 `PressActionDispatch` 从 `Invoke` 读出调用，目标换成界面上的对应组件；它由 `--verify` 对照旧数据验证过。`LevelComplete` 改过的按钮：在自己的 `MethodCaller` 上先按 prefab 存的调用 `SetMethod`（重放事先用 `nameof` 写明它期望 prefab 存的方法，两者不符即报错），再按旧代码的条件重放 `SetMethod`/`SetParameter`，用 `PressActionDispatch.Compare` 比较；竞速关按钮以奖励上关卡号文字是否已写入区分协程是否已运行（同一帧里先写文字再 `SetParameter`）。其余按钮要求与 prefab 对应按钮调用同一方法、同样实参、目标是界面上的对应组件，prefab 里没有动作的按钮必须没有动作。新存档下 1-1 首通不解锁隐藏关、竞速零件或沙盒，也没有过场，所以本地检查里改动分支一个都没有走到，比较的是结算界面上 18 个“没有改动”的按钮；四个改动分支只由同一份比较代码覆盖，没有在 Play mode 里跑到。
- **批次 5 测试支持的收紧**（GPT 对 #370 的 P3）：`PressActionDispatch.Compare` 原来把实参拼成字符串再比较，字符串 `"1"` 和整数 `1`、含分隔符的字符串都可能混过去，现在逐个比较类型和值（`SameArguments`）。`SelectionButtonActionCheck` 原来按克隆名（`<prefab>(Clone)`）认解锁对话框，另一个按钮的同 prefab 对话框也能通过；现在 `SandboxLevelButton`、`SandboxSkullLevelButton`、`RaceLevelButton` 把自己实例化的对话框记在新字段 `m_unlockDialog`（只读属性 `UnlockDialog`，不序列化），重放用这个对象本身，`Compare` 按引用要求动作的目标正是它。沙盒选关场景自带的三种异常原来按抛出的方法放行，同一方法里的别的异常也会被放过；现在按异常的完整文本（类型和消息）加抛出它的游戏方法逐条匹配，任何别的异常都让测试失败。三条的实际文本由本地检查得到：`UnlockSandboxSequence.Awake` 是对已销毁的 `CompactEpisodeSelector` 调 `StartCoroutine` 的 `MissingReferenceException`，`SandboxSkullLevelButton.Start` 是普通的 `NullReferenceException`，特殊沙盒按钮是 `RequireTarget` 的 `NullReferenceException`。
- **prefab 保存**：7 个 prefab 与迁移前逐文档比较（按 fileID，结构化解析）：除了 27 个新增动作组件、29 个按钮的 `m_action`/`methodToCall` 和 27 个 GameObject 组件列表末尾追加的一项之外，只有三类变化：108 个未迁移的空槽按钮（`InGameFlightMenu` 的 74 个零件按钮最多）写出了默认的 `m_action: {fileID: 0}`，2 个 `AnimationPlayback` 写出了默认的 `m_PlaybackCurves: []`，`InGameBuildMenu` 里 Unity 按 `[FormerlySerializedAs]` 把 `ExtendedScrollList` 的 10 个字段（`leftButton` → `m_leftButton` 等）和两个 `SliderButton` 的 `ButtonOrder` 写成新名字，值相同。`InGameFlightMenu` 和 `InGameLevelCompleteMenu` 的 diff 各一两千行，大头是 Unity 保存时给空的 `m_Name:` 等加的尾随空格，与批次 2 相同，没有改回。
- 重跑 inventory：active 站点 136 → 109，空槽 345 → 374，目标为 null 2 → 0，不同调用对 81 → 63，已知陈旧参数 6 → 4（`DailyChallengeButton.OnPress` 的 2 个被丢掉的存储项随迁移消失）；代码里的 `SetMethod` 调用点 24 → 26（`LevelComplete` 的 4 处删掉，`LevelCompleteButtonActionCheck` 的 6 处是对照用的）；`--strict` 只剩 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-6.json --base <迁移前提交>` 通过；把建造界面左滚按钮的 `m_kind` 临时改成 2 时它报 `m_kind is 2; ExtendedScrollList.ScrollLeft maps to 1`。
- 测试：`InGameMenuBatchCanBeMigrated`（`CheckPrefabs(6)`）、`MigratingCopiesOfTheInGameMenuBatchLeavesBoundActions`（7 个 prefab）。

截图（离屏 Editor 截图，1920x1080，`--filter` 取章节选择和 12 个游戏内界面，共 13 张）：迁移前（批次 5 的提交）截两次、迁移后截一次。迁移前的两次之间 `text/ingame/Completed`、`RaceResult`、`text/cakerace/Complete` 已经超出阈值（平均差 0.750、1.304、0.402），迁移前与迁移后正是这三张（1.017、1.273、0.407），第二次迁移前与迁移后只剩 `Completed`（1.537）。差异图里变化的全是菜单背后关卡场景的轮廓（整幅背景的亚像素位移），结算界面的按钮、星星和面板没有差异；其余 10 张（建造、预览、暂停、飞行、竞速、蛋糕赛、章节选择等）在三次之间都在阈值内，建造、预览、暂停、飞行逐像素相同或最大差不超过 4。所以这些差异是截图本身的噪声，不是迁移引起的。

还剩什么（在前几批的清单之外）：

1. `LevelComplete` 的四个运行时分支（隐藏关、沙盒、竞速零件、过场）没有在 Play mode 里跑到，只由同一份比较代码覆盖。
2. 本批按钮没有在 Play mode 里逐个按过；结算界面的“继续”由冒烟测试按（它不是 MethodCaller 按钮），其余只由 `--verify`、namecheck 的 YAML 检查、结算界面的运行时检查和截图覆盖。

## 批次 7（蛋糕赛与每日挑战）

`Prefab/DailyChallengeDialog`（17）、`CakeRaceTutorialBook`（4）、`CakeRaceLocked`（3）、`CakeRaceUnlocked`（3）、`KingsFavoritePopup`（3）、`LeaderboardDialog`（2）、`SeasonEndDialog`（2）这 7 个 prefab 和 `Scene/Scenes/UI/CakeRaceMenu.unity`（5）共 39 个站点，由 `MethodCallerMigration.Apply(7)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交，`Apply` 之前先跑 `Check(7)` 和 `CheckMigrateInMemory(7)`），结果单独成一个提交，没有手改 YAML。39 个站点都得到动作，没有目标为 null 的槽。分批表原来的第 7 批有 76 个站点，按子系统拆成蛋糕赛与每日挑战（本批）和奖励、转盘与过场（第 8 批），其后批次号顺延。

新增动作：`DailyChallengeDialogAction`（`Close = 1`、`OpenChallengeLevel = 2`、`ChangeDays = 3`、`ChangeLootCrate = 4`、`OpenLootCrateShop = 5`，`OpenChallengeLevel` 的 int 参数字段 `m_challengeIndex`）、`CakeRaceMenuAction`（`GoToMainMenu = 1`、`OpenLeaderboardDialog = 2`、`StartRace = 3`）、`CakeRaceTutorialBookAction`（`TurnPageLeft = 1`、`TurnPageRight = 2`）、`CakeRaceUnlockedDialogAction`（`Close = 1`、`TryNow = 2`）、`LeaderboardDialogAction`（`Close = 1`、`OpenCupView = 2`），以及单方法的 `CakeRaceLockedDialogAction`、`KingsFavoriteDialogAction`、`LeaderboardSeasonEndDialogAction`、`KingsFavoriteBubbleAction`、`DailyChallengeRevealAdAction`、`CheatsToggleAction`。复用 `FreeCrateAdRewardAction`。`Kind` 按基线 inventory 的方法数决定，只列这些 family 在基线里出现的方法。

这批验证并修正了什么：

- **存的是基类名、找到的是隐藏方法**：`CakeRaceLocked` 的 3 个按钮和 `KingsFavoritePopup` 的背景按钮存的是 `TextDialog.Close`，`GetComponent("TextDialog")` 找到的是 `CakeRaceLockedDialog`/`KingsFavoriteDialog`，两者都用 `public new void Close()` 隐藏了 `TextDialog.Close`，`PrepareCall` 在组件自己的类型上 `GetMethod`，调的是 `new` 的那个。迁移脚本的映射表原来按存储的 `(component, method)` 只允许一个映射，这里同一对要落到三个动作上（普通 `TextDialog` 仍是 `TextDialogAction`）。现在一对可以有多个映射，脚本在找到组件之后，从组件的实际类型往基类走，取 `m_target` 类型最近的那个映射，与 `--verify` 的 `expected_action` 选法相同；只有一个映射的对照旧，`CheckActionType` 仍然拒绝 `m_target` 放不下组件或调用到不了同一方法的映射。`CakeRaceTutorialBook` 用 `override` 改写 `TutorialBook` 的翻页方法，`--verify` 拒绝通过更上层的 `m_target` 去够声明在下层的方法，所以它有自己的动作；以后 `TutorialBook.prefab` 的批次另加 `TutorialBookAction`。
- **运行时调用方**：只有 `CakeRaceMenu.OnEnable`。蛋糕赛教程期间（`cake_race_total_wins` < 3）它对排行榜按钮调 `MethodCaller.Reset`，让按钮只抖动不打开排行榜。迁移后 MethodCaller 已空，`Reset` 不再起作用，所以同批改成 `SetAction(null)`：按钮不再调用动作，空 MethodCaller 的 `Call` 在目标为 null 时直接返回，与 `Reset` 后相同。动作组件仍留在按钮的 GameObject 上，只是不再被按钮引用。
- **运行时检查**：新的 `TestSupport/CakeRaceMenuButtonActionCheck` 把排行榜按钮 GameObject 上迁移写入的那个动作当作“场景存的是什么”（`--verify` 已对照旧数据验证过它），用 `PressActionDispatch` 读出调用，要求它就是菜单的 `OpenLeaderboardDialog`（方法名在检查里用 `nameof` 写明）；在自己的 `MethodCaller` 上照此 `SetMethod`，教程期间再 `Reset`，用 `PressActionDispatch.Compare` 与按钮当前的动作比较。新的 PlayMode 测试 `CakeRaceMenuButtonMatchesItsOldMethodCaller` 用新存档打开蛋糕赛菜单（教程中）检查一次，再把 `ProgressKeys.CakeRaceTotalWins`（新加的键常量，文本与原调用点相同）写成 3 后重新打开检查一次，两个分支都在 Play mode 里走到。CakeRaceMenu 新加了只读属性 `LeaderboardButton` 给检查用。
- **批次 5 测试支持的收紧**（GPT 对 #382 的 P3）：沙盒选关场景里 `SandboxSkullLevelButton.Start` 抛的 `NullReferenceException` 原来按“通用文本 + 抛出方法”放行，但同一方法里缺 `SandboxSelector`、缺星数文字也抛同样文本的异常。现在只放行第一帧正好是写数量文字那一行（`SandboxSkullLevelButton.cs:85`）的，并要求放行的次数等于场景里已启动、`CountText` 为 null 的骷髅/雕像按钮数。行号写死，改动那个文件时测试会失败并提示更新，宁可误报也不漏放。（#389 审查的 P3：批次 8 改成按专门方法的名字锚定，见“批次 8”。）
- **场景与 prefab 保存**：7 个 prefab 和 1 个场景与迁移前逐文档比较（按 fileID，结构化解析）：除了 39 个新增动作组件、39 个按钮的 `m_action`/`methodToCall` 和它们 GameObject 组件列表末尾追加的一项之外，只有三类变化：`CakeRaceTutorialBook` 的 1 个空槽按钮写出了默认的 `m_action: {fileID: 0}`，13 个 `AnimationPlayback` 写出了默认的 `m_PlaybackCurves: []`，Unity 按 `[FormerlySerializedAs]` 把 `CakeRaceMenu.unity` 里 `Pig`（5 个）、`KingPig`、`FaceRotation`（6 个）、`LootCrateSlots`、`FreeCrateAdReward`、`Sandbag` 和 `LeaderboardDialog` 里 `VerticalScroller`（2 个）的旧字段名写成新名字；逐个比较，改名前后的值按顺序完全相同。菜单里的 `Pig`/`KingPig`/`Sandbag` 是装饰用的物理对象，它们的数据没有变。
- 重跑 inventory：active 站点 109 → 70，空槽 374 → 413，不同调用对 63 → 43，已知陈旧参数 4 → 2（`DailyChallengeDialog.ChangeDays`、`LeaderboardDialog.OpenCupView` 各 1 个站点被 `PrepareCall` 丢掉的存储项随迁移消失）；代码里的 `SetMethod` 调用点 26 → 27（`CakeRaceMenuButtonActionCheck` 的 1 处是对照用的）；`--strict` 只剩 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-7.json --base <迁移前提交>` 通过；把蛋糕赛菜单开始按钮的 `m_kind` 临时改成 1 时它报 `m_kind is 1; CakeRaceMenu.StartRace maps to 3`。
- 测试：`CakeRaceBatchCanBeMigrated`（`CheckPrefabs(7)`）、`MigratingCopiesOfTheCakeRaceBatchLeavesBoundActions`（7 个 prefab）。

截图（离屏 Editor 截图，1920x1080，`--filter` 取蛋糕赛菜单、排行榜（含奖杯和玩家页）、赛季结束、蛋糕赛锁定/解锁、每日挑战和国王最爱弹窗，11 张）：迁移前（批次 6 的提交）截两次、迁移后截一次。迁移前的两次之间已有 4 张超出阈值：`text/cakerace/Leaderboard`（平均差 14.057，排行榜每次运行生成的访客名和分数不同）、`text/leaderboard_player`（0.971）、`text/cakerace/Menu`（0.441）、`text/leaderboard`（0.427）。迁移前与迁移后超出阈值的正是其中的 3 张（14.056、0.467、0.248），第二次迁移前与迁移后也是其中 3 张（0.964、0.561、0.478）。差异图里变化的是排行榜的行内容和蛋糕赛菜单里猪的表情和装饰动画，按钮、面板和文字没有差异；其余 7 张（每日挑战、国王最爱、赛季结束、锁定/解锁、奖杯页、`ui/cake_race_menu`）三次之间都在阈值内。所以这些差异是截图本身的噪声，不是迁移引起的。PlayMode 冒烟测试程序集（17 个测试，含新的 `CakeRaceMenuButtonMatchesItsOldMethodCaller` 和收紧过滤后的 `SelectionButtonsMatchTheirOldSetMethodCalls`，沙盒选关放行 4 条已知异常）在集成 Editor 里迁移后的提交上全部通过。

还剩什么（在前几批的清单之外）：

1. 本批按钮没有在 Play mode 里逐个按过；排行榜按钮由运行时检查在教程中和教程后比较，其余只由 `--verify`、namecheck 的 YAML 检查和截图覆盖。

## 批次 8（奖励、推广与过场）

`Prefab/CrossPromotionOverlay`（7）、`TutorialBook`（4）、`UnlockLootCrateSlot`（4）、`LootCratePopup`（1）、`RewardPopup`（1）这 5 个 prefab 和 16 个 `Scene/Scenes/Cutscenes/*.unity`（20）共 37 个站点，由 `MethodCallerMigration.Apply(8)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交，`Apply` 之前先跑 `Check(8)` 和 `CheckMigrateInMemory(8)`，都一次通过），结果单独成一个提交，没有手改 YAML。37 个站点都得到动作，没有目标为 null 的槽。过场场景里的继续按钮和 `ComicPlayer`/`Cutscene` 都是场景自己的对象，不在嵌套 prefab 实例里。分批表原来写的 `LootWheel*Action` 不在本批：转盘的站点只在 `LootWheel_Baked.prefab`（批次 10），`LootWheelAction` 等在批次 3 已经加了。

新增动作：`CrossPromotionOverlayAction`（`OpenUrl = 1`、`CloseDialog = 2`，`OpenUrl` 的参数字段 `m_linkType`，类型 `URLManager.LinkType`）、`TutorialBookAction`（`TurnPageLeft = 1`、`TurnPageRight = 2`）、`ComicPlayerAction`（`Continue = 1`、`ShowConfirmationPopup = 2`、`CrossPromoLink = 3`），以及单方法的 `CutsceneAction`（`Episode1_Start` 是 `Cutscene`，其余过场是 `ComicPlayer`）、`LootCrateOpenDialogAction`、`RewardPigRescuePopupAction`。`UnlockLootCrateSlotDialogAction` 追加 `Close = 3`、`StartUnlockingNow = 4`（批次 2 已有 1、2）；`Close` 是 `public new void Close()`，存的组件名就是 `UnlockLootCrateSlotDialog`，`m_target` 的声明类型也是它，调到的是同一个 `new` 方法。复用 `DialogAction`（`Episode5_Mid` 的 `MusicPromoPopup/CloseButton`，组件就是 `Dialog`）。`TutorialBook.prefab` 的组件就是 `TutorialBook`，`TurnPage*` 是 virtual，`CakeRaceTutorialBook` 的批次 7 动作不受影响：`--verify` 按最近的 `m_target` 类型分别选中两个动作。

这批验证并修正了什么：

- **第一个枚举参数**：`CrossPromotionOverlay.OpenUrl(URLManager.LinkType)` 的 6 个站点存的是 `stringValue: 18` 这样的数字文本，`CreateParameterObjects` 用 `Enum.Parse(type, stringValue)` 读，数字文本得到同号的值，成员名得到该成员的值，空串或不认识的名字抛异常。迁移脚本的 `EffectiveArguments` 照此支持枚举（底层类型必须是 int，`Enum.Parse` 拒绝的文本和缺失的存储项都报错、不迁移），按数字写进动作的枚举字段（Unity 把枚举字段存成数字），manifest 也写数字。`--verify` 独立地从源码读枚举成员和值（显式值只认字面数字，其他初始化表达式之后的成员不猜），按 `Enum.Parse` 的规则把 base 时存的文本换成数字，与动作 YAML 的数字和 manifest 比较；动作字段的类型现在也认 `Outer.Type` 这样的嵌套名。单元测试覆盖数字、成员名、显式值后的成员、不能猜的成员、动作数字不符、拒绝的文本和 manifest 不符。把星战按钮的 `m_linkType` 临时改成 17 时 `--verify` 报 `m_linkType is '17'; OpenUrl's parameter 0 was '18' at base`；把 `Episode5_Mid` 对话气泡的 `m_kind` 临时改成 1 时报 `m_kind is 1; ComicPlayer.ShowConfirmationPopup maps to 2`。
- **枚举参数的数字进快照**：`URLManager.LinkType` 以前就靠存储的数字文本工作，迁移后存成动作字段的数字，重排同样会改变意义。namecheck 的 press-actions 快照现在除了 `Kind`，也收录动作序列化的每个枚举字段的成员和值（`CrossPromotionOverlayAction.m_linkType URLManager.LinkType Member = n`，24 条），按 `Kind` 的规矩只能追加。没有放进 `frozen-enums`：那份清单按角色手列，这里是动作字段自动推出，以后的枚举参数不用再手加。
- **没有运行时调用方**：本批资产的按钮没有代码 `SetMethod`/`Reset`。代码里按字符串读这些按钮的只有 `Batch1CrateTestSupport`（宝箱开箱测试要求关闭按钮的 `MethodToInvoke` 是 `Close`），改成用 `PressActionDispatch.Resolve` 从动作的 IL 读出调用，要求目标就是对话框、方法是 `LootCrateOpenDialog.Close`。namecheck 自检里“改名 MethodCaller 方法”的用例原来用 `CrossPromotionOverlay.CloseDialog`，本批迁移后改用 `Workshop.unity`（批次 9）的 `WorkshopMenu.GoBack`。
- **只影响 Editor 的修正**：`MusicPromoPopup/CloseButton` 存的是 `Dialog.Close`，与批次 2 的 `Shop/ConfirmationPopupRestore` 一样，Editor 里 `GetComponent("Dialog")` 解析到 Input System 的 Editor 类型而找不到组件；迁移后在 Editor 的 Play mode 里也能关闭。player 里不变（推断）。
- **#389 审查的 P3**：批次 7 把沙盒选关场景 `SandboxSkullLevelButton.Start` 的数量文字异常按写死的行号 `SandboxSkullLevelButton.cs:85` 放行。现在那一行搬进专门的方法 `SandboxSkullLevelButton.ShowCollectedCount(iconTag, collectedCount)`（只有这一句赋值，`[MethodImpl(NoInlining)]` 保证栈里有这一帧），`TextUpdatedMessage.Send` 留在原处，顺序不变；`PlayModeSmokeTestSupport` 要求第一帧以 `typeof(SandboxSkullLevelButton).FullName + "." + nameof(ShowCollectedCount) + " ("` 开头，放行次数仍须等于没有数量文字的已启动按钮数。文件里的行怎么移动都不用改测试；这个方法里只有 `m_Text` 为 null 能抛 `NullReferenceException`，所以不会放过别的异常。这一改动没有在 Play mode 里跑：本地检查由合并队列执行。
- **场景与 prefab 保存**：5 个 prefab 和 16 个场景与迁移前逐文档比较（按 fileID，结构化解析）：除了 37 个新增动作组件、37 个按钮的 `m_action`/`methodToCall` 和它们 GameObject 组件列表末尾追加的一项之外，只有三类变化：`TutorialBook` 的 1 个空槽关闭按钮写出了默认的 `m_action: {fileID: 0}`，4 个 `AnimationPlayback`（推广浮层 1 个、教程书 3 个）写出了默认的空 `m_PlaybackCurves`（推广浮层的还有空 `m_MaterialCurves`），Unity 按 `[FormerlySerializedAs]` 把 `LootCratePopup` 里 `LootCrateOpenDialog` 的 5 个字段和 `UnlockLootCrateSlot` 里 `UnlockLootCrateSlotDialog` 的 13 个字段写成新名字；逐项比较，改名前后的值按顺序完全相同。16 个场景除了按钮和动作没有别的变化。
- 重跑 inventory：active 站点 70 → 33，空槽 413 → 450，不同调用对 43 → 29，带参数的 active 站点 8 → 2；代码里的 `SetMethod` 调用点不变（27）；`--strict` 只剩 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-8.json --base <迁移前提交>` 通过。
- 测试：`RewardsBatchCanBeMigrated`（`CheckPrefabs(8)`）、`MigratingCopiesOfTheRewardsBatchLeavesBoundActions`（5 个 prefab）。

截图（离屏 Editor 截图，1920x1080，`--filter` 取 16 个过场、开槽对话框 `text/shop/SlotUnlock` 和开箱对话框 `text/shop/LootCrateOpen`，18 张）：迁移前（代码提交）截两次、迁移后截一次。三两比较中 17 张逐像素相同；`SlotUnlock` 每一对都有极小差异（迁移前两次之间平均差 0.062，迁移前与迁移后 0.004 和 0.058），远低于阈值，是截图本身的噪声。推广浮层、教程书和救猪奖励弹窗没有截图目标，只由 `--verify`、namecheck 的 YAML 检查和 EditMode 绑定测试覆盖。

还剩什么（在前几批的清单之外）：

1. 本批按钮没有在 Play mode 里逐个按过。宝箱开箱测试按关闭按钮（读调用的那一步改了），其余只由 `--verify`、namecheck 的 YAML 检查和截图覆盖。
2. 这一批没有本地跑 `local-unity-check.sh`（集成 Editor 的锁拥堵时由合并队列跑），EditMode/PlayMode 测试的结果以合并队列为准。

## 批次 9（Workshop 与剩余）

`Scene/Scenes/UI/Workshop.unity`（7，其中 2 个是 `PullButton`）、`KingPigFeed.unity`（5）和 `Prefab/PartListing`（3）、`RoadHogsUnlockDialog`（3）、`SandboxUnlock`（3）、`SpecialSandboxUnlock`（3）、`UnlockRoadHogsPartsDialog`（3）、`ScrapButton`（1）、`Slot`（1）、`WorkshopIntroduction`（1）共 30 个站点，由 `MethodCallerMigration.Apply(9)` 在集成 Editor 里改写（同样的锁、reset、分离检出到代码提交，`Check(9)`、`CheckMigrateInMemory(9)` 一次通过），结果单独成一个提交，没有手改 YAML。30 个站点都得到动作，没有目标为 null 的槽。

新增动作：`WorkshopMenuAction`（`CollectReward = 1`、`OpenShop = 2`、`ResetScrap = 3`、`OpenPartList = 4`、`GoBack = 5`、`ChainPulled = 6`、`CraftSelectedPart = 7`；`CollectReward` 和 `ResetScrap` 的 bool 参数各有字段 `m_hideProgressBar`、`m_playAnimation`，不像 `LevelSelectorAction` 那样共用：这里没有运行时 `SetMethod` 换方法，两个按钮各自存值）、`KingPigFeedLevelAction`（`OpenShop`、`GoBack`）、`ScrollListAction`（`ScrollLeft`、`ScrollRight`）、`PartListingAction`（`Close`、`ToggleScope`、`OpenShop`）、`SandboxUnlockDialogAction`（`Close`、`Confirm`）、`UnlockRoadHogsPartsAction`（`Close`、`Confirm`），以及单方法的 `LootCrateSlotAction`。`SandboxUnlockDialog`、`UnlockRoadHogsParts` 和 `SpecialSandboxUnlockDialog` 都用 `new` 隐藏 `TextDialog` 的 `Close`/`Confirm`，存的组件名就是子类名，所以动作的 `m_target` 声明成子类；`SpecialSandboxUnlockDialogAction` 复用批次 5 的（`Close = 1`、`Confirm = 2` 已有）。`RoadHogsUnlockDialog` 和 `WorkshopIntroduction` 的组件就是 `TextDialog`，复用 `TextDialogAction`。复用 `ScrapButtonAction`、`DoubleRewardButtonAction`（批次 6 预告过的 `KingPigFeed` 站点）。

这批验证并修正了什么：

- **`PullButton` 接上动作**：`PullButton` 新增序列化字段 `m_action` 和只读属性 `Action`，`Awake` 里与 `Button` 一样 `Prepare()`；`Activate` 在 `isDragging = false` 之后、结束音效之前，`m_action` 非空且 `methodToCall` 为空时调 `Invoke()`，否则照旧 `SendMessage`（迁移期间的双路径，和 `Button` 相同）。同帧、同栈、同顺序。迁移脚本新增 `PlanPullSite`：`SendMessage(DontRequireReceiver)` 会调用 `callObject` 上每个有同名方法（任何访问级别，含基类）的 MonoBehaviour，所以要求恰好一个接收者，其方法 public、无参数、不重载，再按接收者的类名和方法名查映射（与 MethodCaller 同一张表）；改写时清空 `methodToCall` 和 `callObject`。有方法名但没有 `callObject` 的槽原来什么都不发，清空、不生成动作（本批没有）。manifest 新增字段 `Caller`（`PullButton` 或空）。`--verify` 对 `PullButton` 站点独立地从 base 时的 YAML 找接收者（`callObject` 上类里或基类里有该名方法的脚本组件，必须恰好一个），要求现在 `methodToCall`/`callObject` 为空、`m_action` 在拉杆的 GameObject 上、是接收者类和方法映射到的动作、`m_target` 正是那个接收者、kind 和映射一致、无参数。单元测试覆盖忠实迁移、方法名残留、kind 不符、目标不符和漏列的拉杆。namecheck 对清单里的资产也拒绝留下 `PullButton` 的 `methodToCall`/`callObject`，`PressActionAssetChecks` 的绑定检查把 `PullButton` 当按钮（有动作就不能再有方法名）。`PullButton` 的多接收者语义（“风险”里写过的代价）在两个站点上都只有 `WorkshopMenu` 一个接收者，等价。
- **存储的参数名过期**：Workshop 的“领取奖励”按钮调 `WorkshopMenu.CollectReward(bool hideProgressBar)`，存的 bool 却叫 `playAnimation`（`ResetScrap` 的参数名，最初导入时就是这样，大概是 Rovio 复制按钮留下的）。`GetParameters` 按下标取值、只改写名字，所以旧调用传的是存的 `true`，迁移后的 `m_hideProgressBar` 也是 `true`。`--verify` 原来要求存储项的参数名等于现在该位置的参数名，用来区分同类型参数交换；对只有一个该类型参数的方法，名字不可能区分位置，所以现在只在同类型参数多于一个时比较名字（单元测试覆盖这种过期名字和原来的交换用例）。
- **代码里剩下的两处 `SetMethod` 不在本批**：`PartListingScrollbar.SetNewPartButton`（给新零件标记按钮 `OnNewPartButtonPressed(buttonId)`）和 `CustomizePartUI.InitButtons`（给零件按钮 `CustomButtonPressed(i, customPartIndex)`）。它们的按钮在数据里是空槽，换成动作要像批次 4–7 那样配运行时检查，要在 Play mode 里驱动零件列表；分批表本来也没有把它们列进第 9 批，移到第 10 批，与删除 `MethodCaller` 一起做。namecheck 自检里用它们的 `SetMethod` 用例因此不动。
- **namecheck 自检**：“改名 MethodCaller 方法”的用例在批次 8 改用 `WorkshopMenu.GoBack`，本批迁移后 fixture 里没有未迁移的 MethodCaller 了，改成给不属于任何批次的 `GenericButton.prefab` 的空槽填一个不存在的方法（`Button.NoSuchMethod`），自检 fixture 因此多复制这个 prefab。“改名 PullButton 接收者”改成两个用例：在迁移后的 Workshop 场景里给碎片拉杆放回不存在的方法名（期望“没有接收者”和“已迁移资产里设置了 PullButton 方法名”两条），以及放回存在的 `ChainPulled`（只期望后一条）。
- **场景与 prefab 保存**：8 个 prefab 和 2 个场景与迁移前逐文档比较（按 fileID，结构化解析）：除了 30 个新增动作组件、28 个按钮的 `m_action`/`methodToCall`、2 个拉杆的 `m_action`/`methodToCall`/`callObject` 和它们 GameObject 组件列表末尾追加的一项之外，只有三类变化：5 个空槽按钮写出了默认的 `m_action: {fileID: 0}`，Workshop 的 2 个 `AnimationPlayback` 写出了默认的空 `m_PlaybackCurves`，Unity 按 `[FormerlySerializedAs]` 把 22 个文档里的旧字段名写成新名字（`KingPigFeed.unity` 里装饰用的 `Pig`、`KingPig`、`FaceRotation`、`DessertSelector`、`ScrollList`，以及 `PartListing`、`PartListingScrollbar`、`PartListingScrollbutton`、`LootCrateSlot` 等，共 551 个键，含嵌套结构里的 `ignoreX` → `IgnoreX`、`m_target` → `TargetObject`）。比较脚本从源码的 `[FormerlySerializedAs]` 读出旧名到新名的映射，逐键核对：每个旧键都映射到一个新键且值相同，没有映射不到的旧键，也没有多出来的新键（除上面的默认值）。`KingPigFeed` 里的猪是物理对象，但改名前后的数据完全相同。
- 重跑 inventory：active 站点 33 → 3（只剩 `LootWheel_Baked` 的 3 个），空槽 450 → 480，不同调用对 29 → 5，已知陈旧参数 2 → 1（`UnlockRoadHogsParts.Confirm` 被丢掉的存储项随迁移消失）；代码里的 `SetMethod` 调用点不变（27）；迁移后的拉杆不再被报成“没有接收者”（方法名为空时不找接收者）；`--strict` 只剩 2 个 `LootWheel_Baked`。`--verify tools/analysis/press-action-manifests/batch-9.json --base <迁移前提交>` 通过。负对照：把碎片拉杆的 `m_kind` 临时改成 7 时报 `m_kind is 7; WorkshopMenu.ChainPulled maps to 6`，把重置按钮的 `m_playAnimation` 改成 0 时报参数不符，给碎片拉杆放回 `methodToCall` 时报“方法名残留”。
- 测试：`WorkshopBatchCanBeMigrated`（`CheckPrefabs(9)`）、`MigratingCopiesOfTheWorkshopBatchLeavesBoundActions`（8 个 prefab）。

截图（离屏 Editor 截图，1920x1080，`--filter` 取 Workshop、Workshop 机器、零件列表、Road Hogs 零件、国王猪喂食和甜点、沙盒/骷髅/雕像/LPA/Road Hogs 解锁对话框和宝箱槽，12 张）：迁移前（代码提交）截两次、迁移后截一次。三两比较全部在阈值内，最大平均差 0.011（`RoadHogsParts`，迁移前两次之间也是 0.011）；迁移前与迁移后的差异和迁移前两次之间的差异同一量级（零星像素，最大值 6–68），是截图噪声。

还剩什么（在前几批的清单之外）：

1. 本批按钮和拉杆没有在 Play mode 里逐个按过，只由 `--verify`、namecheck 的 YAML 检查、EditMode 绑定测试和截图覆盖。拉杆的拖动和点击路径（`ActivateSequence`）没有自动化测试。
2. 同批次 8，没有本地跑 `local-unity-check.sh`，EditMode/PlayMode 测试的结果以合并队列为准。

## 批次 10a（最后的运行时调用方与转盘试点）

第 10 批按 PR 大小拆成两个：10a 把数据和代码里剩下的调用都换成动作，让 inventory 的 `--strict` 归零；10b（下一个 PR）再删 `MethodCaller`、`PullButton.methodToCall`、迁移期的双路径、迁移脚本和旧检查。拆开还有一个原因：10a 的运行时验证要用 `MethodCaller` 重放旧调用作对照，删掉之后就没有对照了。

- **`LootWheel_Baked.prefab` 删除**：分批表写的是“修复或删除这个未被引用的 bake 试点”。核对结果：没有任何 prefab、场景、asset 按 GUID 引用它，不在 Resources 下、没有 AssetBundle 名，代码里只有 `WorldTextConverter` 的待转换清单列着它的路径（一并删掉这一行）。它的 3 个 MethodCaller 里 2 个目标对象上没有所说的组件（按下会先记 Error 再抛 `NullReferenceException`），是从未生效的数据，按“废弃趁早删”删除，不修。`Wheel_Parent` 的共享烘焙（`Wheel_Parent.prefab`、剪辑、manifest）不动。
- **`PartListingScrollbar.SetNewPartButton`**：给新零件标记按钮 `SetMethod(this, OnNewPartButtonPressed, buttonId)`，改成 `component.SetAction(component.ActionOf<PartListingScrollbarAction>().Set(this, buttonId))`（单方法动作，int 字段 `m_buttonId`）。这个路径没有自动化测试，在集成 Editor 里做了一次性验证（`unity command script eval`，锁内）：把 `PartListing.prefab` 实例化到未激活的 holder 下（预览场景，不跑 Awake），对它的 `PartListingScrollbar` 真实调用 `SetNewPartButton` 三次，每个标记按钮的动作都与 `new MethodCaller().SetMethod(bar, nameof(OnNewPartButtonPressed), i)` 经 `PressActionDispatch.Compare` 一致，MethodCaller 为空，标记上只有一个动作；负对照（期望 id 加 1）每次都报 `PartListingScrollbarAction passes (Int32 i), SetMethod would pass (Int32 i+1)`。
- **`CustomizePartUI.InitButtons`**：给零件皮肤图标 `SetMethod(this, CustomButtonPressed, { row.Integer, customPartIndex })`，改成 `CustomizePartUIAction`（int 字段 `m_partTypeIndex`、`m_partIndex`，`Set` 一次写两个值，与 `SetParameters` 写全部参数相同；传的仍是旧的零件整数）。PlayMode 测试 `BuildUiSampleTests.BuildScreenAnswersAsRecorded` 在 Play mode 里打开建造界面的皮肤列表、逐个按图标，并把每个图标的调用（方法名和参数）写进录制的样本，原来读的是图标的 `MethodCaller`。第一次在锁内跑它时样本不符：样本支持里还有一处 `ButtonCall` 读 `MethodCaller`，迁移后写成了 `none`。两处都改成用 `PressActionDispatch.Resolve` 从动作的 IL 读出调用和实参，格式不变；改后样本与录制的逐字相同（见下）。GPT 对 #428 的 P3：样本原来按读出的实参直接调 `CustomizePartUI.CustomButtonPressed`，动作派发坏了样本也照样相同；现在每次按都重新找到那个图标，要求它的动作目标就是控件的 `CustomizePartUI`，再调动作的 `Invoke`，样本仍逐字相同。
- 重跑 inventory：active 站点 3 → 0，资产 3424 → 3423（删掉的 prefab），代码里的 `SetMethod` 调用点 27 → 25，剩下的 25 个全在 `TestSupport` 的重放检查里（10b 随 `MethodCaller` 一起处理）；`--strict` 为空。

## 批次 10b（删除 MethodCaller 与迁移期设施）

10a 之后数据和游戏代码里已经没有 `MethodCaller` 调用（inventory 的 active 站点为 0，`--strict` 为空），10b 删除旧路径：

- **游戏代码**：删除 `MethodCaller`；`Button`、`AnimatedButton` 去掉 `methodToCall` 字段、`MethodToCall` 属性、`Awake` 里的 `PrepareCall` 和 `OnActivate` 的双路径，只剩 `m_action`（空 MethodCaller 的 `PrepareCall` 和 `Call` 本来就什么都不做，`TargetComponent` 是空串时 `Call` 在目标为 null 处返回，所以行为不变）；`PullButton` 去掉 `callObject`、`methodToCall` 和 `SendMessage`，`Activate` 在原位置调动作；`DraggableButton` 去掉 `messageTargetObject`、`targetComponent`、`methodToInvoke`、`messageParameter` 和按名字找方法的 `BindTarget`（所有资产里这些字段都是空的，没有代码设置它们，按下从来不调用任何东西）。`Button` 自己的 `messageTargetObject` 等四个字段从反编译起就没有被读（`BindTarget` 是空方法），不属于本任务，后来单独删了（见下面“后续：删除 Button 的消息字段”）。`ScreenshotCapture` 里 `button.MethodToCall != null`（序列化类字段，恒为真）的条件删掉。
- **运行时检查保留**：`LevelButtonActionCheck`、`SelectionButtonActionCheck`、`LevelCompleteButtonActionCheck`、`CakeRaceMenuButtonActionCheck` 在 PlayMode 冒烟测试里检查运行时给按钮的动作。它们原来在一个 `MethodCaller` 上重放旧的 `SetMethod`/`SetParameter`/`Reset` 再比较；`MethodCaller` 删了，改在 `TestSupport/ReplayedCall` 上重放。`ReplayedCall` 照搬 `MethodCaller` 的参数规则（换方法时按位置保留存储项、字符串槽按 bool 读时读它上次的 bool、新位置补默认值、多余项丢掉、`SetParameter` 写第一个），但直接持有目标组件，不按类名 `GetComponent`，方法名来自调用处的 `nameof`（`reflection-sites.txt` 登记）。各检查里“按钮的 MethodCaller 不能有方法名”的前置条件随字段一起删掉。`PressActionDispatch.Compare` 改为接受 `ReplayedCall`。
- **迁移期设施删除**：`Assets/Editor/MethodCallerMigration.cs`（笔记一开始就说最后一批后删除）、`PressActionTests` 的各批 `CanBeMigrated`/`MigratingCopies` 测试和 `AnAlreadyOpenSceneIsRefused`（只留 `PrefabActionsAreBound`）、`PressActionAssetChecks` 里“有动作就不能再有 MethodCaller 调用”的检查、`tools/analysis/methodcaller_inventory.py`、它的测试、`methodcaller-inventory.txt` 和 `press-action-manifests/`（都在 git 历史里；DeepSeek 对 #426 的 P3 说 `--verify` 漏列拉杆时的提示写成“the MethodCaller of …”，这个工具随本批删除，不再修）。`unity_yaml.py` 和 `csharp_index.py` 还有别的用户（`affected.py`、`unity_audio.py`、命名空间 pass），保留，它们原来在 inventory 测试文件里的测试搬到 `test_structural_readers.py`。
- **namecheck**：删除 MethodCaller 的 YAML 检查（组件和方法存在、参数个数和类型、`known-methodcallers.txt`）、`PullButton` 接收者检查、`DraggableButton` 方法检查、`MethodCallerCodeChecks`（`SetMethod` 的 `nameof` 规则）、`migrated-press-actions.txt` 和 `PressActionChecks` 里按清单拒绝 MethodCaller 的逻辑。换成一条覆盖所有资产的规则：被删的调用字段（`Button`/`AnimatedButton.methodToCall`、`PullButton.methodToCall`/`callObject`、`DraggableButton` 的四个字符串）在资产里还可以留着键，但值必须为空（空串、空列表、`{fileID: 0}`、或全是这些值的映射，即清空的 MethodCaller），否则报错；prefab 实例对这些字段的 override（`m_Modifications` 里 `propertyPath: methodToCall.m_methodToInvoke` 之类）同样只许为空（GPT 对 #441 的 P2），override 的目标在源 prefab 里解析到组件的类，所以 `Button` 自己没删的 `targetComponent` 等仍可 override，解析不到的目标只要字段名是被删的名字就按规则处理，自检覆盖这三种情况；现在的资产里没有这样的 override。原因：Unity 按字段名反序列化，字段删了，数据里留下的调用会被静默丢掉，正是“名字即数据”要防的失败方式；而现在约 104 个资产里还留着清空的 `methodToCall` 块，重序列化去掉它们按 AGENTS.md 是单独的机械任务，不和本批混在一起。自检相应改写：删掉 `SetMethod` 的四个用例和 MethodCaller/`DraggableButton` 的方法存在性用例，改成“给被删字段写回一个调用”（`GenericButton` 的 MethodCaller、Workshop 碎片拉杆的 `callObject`/`methodToCall`、`PartButton` 的 `DraggableButton` 字符串、自检 prefab 的按钮），“改名序列化字段”用例改用 `Button.mouseOverScale`。
- **`PullButton` 的动作分支有了自动化测试**（DeepSeek 对 #426 的 P3）：`Assets/Tests/Messages/PullButtonActionTests`（这个程序集是 PlayMode 程序集，测试本身不进 Play mode）经反射调用 `TestSupport/PullButtonActionCheck`：在未激活的 GameObject 上（Edit mode，不跑 Awake），用记录调用的 `RecordingPressAction`/`PressRecorder`，确认没有动作时拉动什么都不调用并结束拖动，有动作时调用恰好一次、调用时 `isDragging` 已经是 false。结束音效排在动作之后这一点只能靠代码保证：`PlayBundleAudio.Play2dEffect` 要游戏数据（`Singleton<GameManager>`），Edit mode 里不加载，测试不放音效。
- **文档**：AGENTS.md（CLAUDE.md）“名字即数据”第 2 条改成按动作描述，并写明被删字段只许为空；第 4 条改成“没有字符串消息了”；`link.xml` 的说明去掉 MethodCaller；phase-h H3 标为完成；namecheck README 的第 2、3、9 节改写。分批表第 9 行补上 `UnlockRoadHogsPartsAction`、`LootCrateSlotAction`（DeepSeek 对 #426 的 P3）。

还剩什么：

1. 约 104 个资产里清空的 `methodToCall`/`callObject` 键（以及 `DraggableButton` 的空字符串键）要靠一次重序列化去掉；那是单独的机械 PR，之后可以把 namecheck 的“被删字段只许为空”改成“不许出现”。验收标准里“旧键为 0”到那时才满足，所以笔记仍是 `proposed`。
2. 本批没有本地跑完整的 `local-unity-check.sh`（合并队列跑）。在锁内的短会话里单独跑过：`PressActionTests.PrefabActionsAreBound`、`PullButtonActionTests`、PlayMode 冒烟的 `SelectionButtonsMatchTheirOldSetMethodCalls`、`CakeRaceMenuButtonMatchesItsOldMethodCaller`、`MainMenuToLevelCompleteAndSave` 和 `BuildUiSampleTests`，全部通过。第一次跑时选关检查失败：`ReplayedCall.SetMethod` 在目标为 null 时先写了方法名再抛异常，而旧 `MethodCaller.SetMethod` 第一句就对 null 目标解引用，什么都没改；改成先取 `GetMethod`（null 目标在这里抛）再赋值后通过。这正是重放模型要照搬的规则（沙盒选关里特殊沙盒按钮的 `SetMethod` 拿到 null 目标）。

## 后续：删除 Button 的消息字段

`Button` 的 `messageTargetObject`、`targetComponent`、`methodToInvoke`、`messageParameter`，连同只为它们存在的运行时字段 `component`、`methodInfo`、`parameterArray` 和空方法 `BindTarget`（`Awake` 里的调用一起去掉）都删了。反编译的原版里 `BindTarget` 就是空的，代码、Editor、测试和工具都不读这四个字段；它们是 `Button` 的私有字段，`Button` 又不是 partial，所以任何读取都只能在 `Button.cs` 里，而那里只有声明。资产里 477 个 Button 及其子类组件（104 个文件）的这四个键连同 `MainMenu.unity` 的 `methodToInvoke: OpenSandboxIAP` 一起删掉，按 `unity_yaml.py` 的结构解析整键删除（手改 YAML，等同 Unity 重序列化会写出的结果）；`DraggableButton` 的两个空键照旧留着。namecheck 的被删调用字段规则加上 `Button` 的这四个（键只许为空，prefab 实例 override 同理）。`MainMenu.OpenSandboxIAP` 没有调用方（它的唯一引用就是上面那个死字段），和只有它调用的 `GameManager.LoadSandboxLevelSelectionAndOpenIapMenu` 一起删掉。

## 未决问题

- `LootWheel_Baked.prefab` 没有被任何场景或 Prefab 引用（只有 bake Editor 常量和注释提到它），但它的两个 active 目标组件缺失。迁移前要么补上组件，要么单独删掉这个试点；不要把它算进正常批次。
- `PressAction.Prepare` 在 Awake 记 Error 会新增日志。旧 `PrepareCall` 只在组件存在、方法缺失时记；target 为 null 时静默。试点决定记，因为迁移后的 null target 一定是数据错误。
- 动作组件放在按钮上会改变 Prefab 的组件顺序。新增组件没有 `Awake`/`Update`。批次 2 时这里写过“`GetComponents<MonoBehaviour>()` 的遍历只用于 `AnimationPlayback`，不覆盖这些 UI 对象”，这是错的（#347 的审查指出）：`AnimationPlayback.InvokeReceiver` 对它所在 GameObject 的每个 MonoBehaviour 按事件名 `GetMethod`（public 和非 public）并调用，动作组件在同一 GameObject 上就会被遍历到；Unity 的 `Animation`/`Animator` 事件也是同样的按名字分发。所以一个名为 `Invoke` 或 `Prepare` 的动画事件会直接调用动作；一个原来没有接收者的事件名如果恰好是动作的方法名，也会从“记 Error”变成“调用”。现状：整个仓库只有两条动画事件，`StarLevelMapTransition.anim` 的 `LoadLevel`（`StarLevelTransition.unity`）和 `CrossPromotionOverlayFadeOut.anim` 的 `DismissDialog`（`CrossPromotionOverlay.prefab`，批次 8），都不是任何动作的方法名；批次 1–3 的资产不引用这两个 clip（批次 3 的开始按钮和齿轮按钮挂着 `AnimationPlayback`，但它们的 clip 没有事件）。迁移脚本和 `PrefabActionsAreBound` 从批次 3 起拒绝冲突（见“检查”第 4 项）。运行时用代码给 `AnimationPlayback` 加 clip 的情况不在检查范围内，目前没有这样的代码。
- 是否把 `IPressAction`/`PressAction` 放到独立 asmdef，等 H4/I1 的 Modding API 决定；当前先放在 `Assembly-CSharp`。

## Alternatives considered

- **（a）每个 `(component, method)` 一个动作组件** — 最强论据是数据里没有枚举、每个动作自包含、`Invoke` 只有一行；也是 H3 原文“每种动作一个小组件”的字面读法。没选：136 个类、290 个实例，33 个多方法 family 的同一个目标会被拆成多个类；`LevelSelector` 运行时从 `LoadLevel` 切到 `LoadOpeningCutscene` 要换组件类型，`PurchaseInfo` 改参数也要知道具体动作类，组件顺序和迁移量都更大。
- **（b）目标组件实现 `IPressAction`，按钮序列化一个对象引用** — 最强论据是不新增组件、调用最直接，类型系统能保证目标实现接口。没选：Unity 不能把接口字段序列化成场景/Prefab 对象引用，字段必须是具体 `UnityEngine.Object` 类型再运行时转接口；一个类型只能实现一个无参 `Press()`，33 个 family 有多个动作，`MainMenu` 有 14 个；76 个站点带参数，共享的 `Press()` 没有参数位，把参数塞进目标组件会让多个按钮互相覆盖。
- **`UnityEvent`** — 最强论据是 Inspector 原生、编辑器工具成熟、事件顺序可视化。没选：UnityEvent 在 YAML 里仍把方法名存成 `m_MethodName` 字符串，目标类型也按名字/程序集记录；改名、改命名空间照样静默失效，H3 的问题原样保留。前一篇 [typed messages note](../../implemented/architecture/2026-11-30-typed-messages-and-event-enum.md) 已经因此拒绝过它。
- **一个全局枚举 + 一个 `PressAction` 类做派发** — 最强论据是代码量最小、不用 68 个组件、数据只多一个 `m_kind` 和几个参数字段。没选：会得到一个 136 值的全局枚举和一个 136 分支的 god switch，参数字段要跨 family 共用（`string`/`int`/`bool` 的并集），类型安全只剩 switch case 内部；每次加动作都改同一个文件，和 H4 “拆大方法”的方向相反。按 family 拆开后每个 switch 只有 1–14 个 case，参数字段也只属于该 family。
- **保留字符串，继续靠 namecheck** — 最强论据是零迁移风险，namecheck 已经能查出大部分坏引用。没选：它只能检查“数据里的名字还能找到”，查不出目标对象没挂组件（`LootWheel_Baked`）、运行时 `SetMethod` 的动态目标（LevelSelector）、以及 `PullButton` 的 `DontRequireReceiver` 静默失败；H3 的目标就是删掉这批名字，继续保留等于放弃 H3 的完成标准。

## Acceptance criteria

- `python3 -I tools/check.py` 通过；inventory 重建后 483 个站点全部归零，136 个调用对全部出现在迁移 manifest，旧 `m_methodToInvoke`/`m_targetComponent`/`methodToCall` 在 `.prefab`/`.unity`/`.asset` 中为 0。
- `MethodCaller`、`MethodCaller.SetMethod`、`PullButton.methodToCall`/`callObject`、`SendMessage` 的字符串调用在 first-party 代码和资产里消失；`known-methodcallers.txt` 删除，`reflection-sites.txt` 的 `PullButton.methodToCall` 行删除。
- 新 `PressActionChecks` 和 `Assets/Tests/NameGuards/PressActionTests.cs` 入库，覆盖：旧键为 0、`m_action` 引用类型、`m_kind` 已定义、`m_target` 组件已挂且类型匹配、每个 `Kind` 恰好一个 case、case 调用的方法签名与字段一致、枚举快照不变。
- 290 个 active 站点各有一个动作组件；187 个空槽无动作；6 个 null-target 站点被清空并有清单说明；`LootWheel_Baked` 要么修复，要么删除。
- Unity 编译、EditMode、PlayMode smoke、严格物理回放和截图比较全部通过；回放哈希、步数、完成状态不变；菜单截图在目标路径上不变。
- 每个批次一个 PR，约 1,500 行以内；迁移脚本在最后一批后删除；AGENTS 第 2 条和 phase-h H3 更新为“已迁移”。

## Risks

- **资产量大**：290 个动作组件、80 个有调用的资产（Shop 40、MainMenu 32、DailyChallengeDialog 17 最重），Prefab/场景 diff 会有数千行；和正在进行的 H3/Spine bake 分支容易冲突。按子系统分批、每批先 rebase 再迁移，机械性的 prefab 改动单独成提交。
- **Prefab variant/嵌套 Prefab**：给实例新增组件会写 override；`PrefabUtility` 的保存路径、`m_AddedComponents`/`m_AddedGameObjects` 和嵌套实例的行为要在试点里验证。失败时脚本必须整批回滚提示，不能留下半迁移资产。
- **运行时改方法的参数复用**：`LevelSelector`、`PurchaseInfo`、`CustomizePartUI`、`LevelComplete`、`TooltipInfo`、`ContentLock` 都依赖旧 `SetMethod`/`SetParameter` 的“保留旧值、补默认值”规则；新 setter 如果清空字段会改变参数（虽然多数目标不读），必须在迁移前后对比有效参数。
- **陈旧数据**：15 个 `known-methodcallers` 站点、6 个 null-target 站点、2 个缺失组件的 `LootWheel_Baked` 站点。前两类今天不调用或不等价，迁移必须按有效参数处理并在 manifest 中标记；第三类必须修复或删除，不能静默跳过。
- **mod 兼容性**：删掉 `MethodCaller`/`PullButton.methodToCall` 会破坏按字符串或按 `SetMethod` 写的外部 Harmony mod；`PullButton` 的多接收者语义也会消失（当前只有 1 个接收者，但 mod 可以加）。这是 H3 的明确取舍，mod 应改为实现/挂 `PressAction`。
- **测试与截图**：`PlayModeSmokeTestSupport`、`Batch1CrateTestSupport`、`WheelTraceTestSupport`、`Desktop/ScreenshotCapture` 用 `MethodToInvoke`/`TargetComponent` 找按钮；迁移后要改成按动作类型/kind 找，否则这些测试会失败或截错按钮。
- **枚举数据冻结**：`Kind` 的数字一旦迁移就冻结，追加只能放末尾；`press-actions.txt` 快照必须随第一个迁移 PR 入库，否则后续重排不会失败。
- **时序证明**：物理回放主要覆盖玩法，不覆盖所有菜单按钮；必须结合 PlayMode smoke 和目标截图，不能只靠回放哈希。
