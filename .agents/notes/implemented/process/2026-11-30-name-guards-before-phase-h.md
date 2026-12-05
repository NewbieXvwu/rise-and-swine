# Agent Note: 阶段 H 改名前补齐名字即数据的守卫

Status: implemented

## Problem

阶段 H 要大规模改名。GPT 审计 `main` 时列出八处按字符串查名字、却没有检查的地方：动画事件和动画曲线按名字找方法、字段和子物体；`InactiveButton` 用反射写 `Button.animate`；`ObjectDeserializer` 找不到关卡数据里的组件类型时静默跳过；代码里 33 处 `MethodCaller.SetMethod` 用字符串写方法名，`MethodCaller` 找不到方法时不报错；契约 XML 的属性名因为 `XmlAttribute` 被截成 `Xml` 而没进快照，`BasePart.PartType` 的数值没有快照；`Progress.dat` 里由常量、拼接或 `part.ToString()` 组成的键不在快照里；预制体和场景按 GUID 找脚本，类改名后变成丢失脚本。这些改名都能编译通过，游戏却悄悄失效。

## Decision

每个名字用最能理解它结构的工具守住，并都带一个故意破坏的例子证明检查会失败（规则见 [structure-aware-checks](2026-11-30-structure-aware-checks.md)）：

- **C# 能写死的就不用字符串**：`SetMethod` 的方法名一律写 `nameof(...)`（目标不是 `this` 时写成 `nameof(类型.方法)`）；`InactiveButton` 改走 `internal Button.SetAnimate`。`tools/namecheck/MethodCallerCodeChecks.cs` 要求名字是 `nameof` 或常量，并按 `Type.GetMethod(name)` 的规则核对：目标类型（从第一个参数的声明类型读出，读不出时用 `nameof` 的限定类型）上必须恰有一个同名公有方法，而且参数个数不少于 `SetMethod` 传入的值（`SetParameters` 按下标写参数）。
- **存档格式进快照**：`expected/part-types.txt` 记录 `BasePart.PartType` 的"名字 = 数值"，契约 XML 存的是数值；`wpf-names.txt` 按 `XmlSerializer` 的规则，从每个 `new XmlSerializer(typeof(T))` 的类型推出 XML 形状，记成元素路径、属性前加 `@`（`ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@partType`）。路径是数据而不是 C# 名字：改成员名但保留 XML 名不变，去掉 `[XmlAttribute]`（值会改从子元素读，旧存档读成 0）或改没有命名特性的公有成员则会失败。`ContraptionDatasetList` 来自公有属性，`[XmlArray]` 所在的受保护字段 `XmlSerializer` 根本不读。`gameprogress.txt`/`usersettings.txt` 的键写成模式：字面量原样，看不出的值写 `{}`，枚举值写 `{类型}`，跟踪常量、拼接、`string.Format`、插值、局部变量和同类非序列化字段的赋值，以及拼出键的辅助方法的返回值（`LootCrateSlot.GetSlotIdentifier(index)` 记为 `LootCrateSlot_{}`）；用到的枚举成员名也进快照，所以改一个 `PartType` 成员名会让 `part_{BasePart.PartType}` 这一族键的检查失败。H3e 盘点（#285）找出的漏项由一个只引用 corlib 的语义模型补上（`CodeModel.Semantics`，游戏符号能绑定，Unity 类型是错误类型）：`string.Concat`（含 `new object[] {…}`，`star_effect_ep_{}_row_{}`）；任意类的非 `const` 静态字段，取初值和全部赋值（`CompactEpisodeSelector` 的三个键、`CheatsUtility.versionStatusCheat` 的 `cheatMimicOlderVersion`）；构造函数参数，取每个 `new` 传入的实参（`GraphicsOptions.Option<T>` 的 11 个 `rs_*` 键）；枚举成员的类型（`LootCrateSlot.State.Locked.ToString()`）。`TimeManager` 的计时器 id 存进 `TimerIds` 和 `{id}_date`，记为 `timer daily_challenge_timer`、`timer LootCrateSlot_{}`。写入值里含枚举名的记成"键 = 值"（`LootCrateSlot_{} = {LootCrateSlot.State},{LootCrateType}`），这些枚举的成员名一同进快照，因为读档时按名字 `Enum.Parse`。`SettingsData.LoadXml` 只认的四个元素标签（`Int32`/`Single`/`Boolean`/`String`，写入时是值的 CLR 类型名）进 `xml-names.txt`。
- **资产里的名字分两层查，测试不运行游戏代码**：场景无法在不运行其 `[ExecuteInEditMode]` 脚本的情况下打开（实测 `OpenPreviewScene` 也一样，Spine 会留下 `DontSave` 网格），而集成 Editor 里跑完会打开场景的旧版测试后，同一会话的严格物理回放在第 6 章暗关上失败，新开的 Editor 则通过。所以：namecheck（`AnimationChecks.cs`）从 YAML 检查预制体和场景里每个 `Animation`/`Animator`（经控制器）播放的剪辑，事件函数在该物体的脚本上要有签名兼容的接收方法，带事件的剪辑必须有物体播放；脚本曲线（class ID 114）要指向该脚本当前名字的序列化字段；每个 `m_Script` GUID 要么是 `Assets` 下的脚本，要么列在 `package-scripts.txt`（28 个 URP/SRP 包脚本）。EditMode 测试（`Assets/Tests/NameGuards/`）只以资产形式读预制体，用 Unity 的 `AnimationUtility` 核对事件接收方法和每条曲线的绑定，用 `MonoScript.GetClass()` 核对所有预制体、场景、资产引用的脚本（场景只看依赖，不打开）；全部事件另有一份"剪辑: 函数"清单。每个测试的 `TearDown` 断言已加载的场景及其根物体不变、没有新的场景物体或 `DontDestroyOnLoad`/`HideAndDontSave` 物体。每条曲线必须至少在一个播放它的预制体物体上能绑定：同一剪辑会被层级不同的对象共用，只在场景里能绑定的曲线（`GearAnimation` 的子物体 `Gear` 只在 `MainMenu.unity` 存在）不算失败，其脚本字段仍由 namecheck 检查。审计里那 75 个不在 `Assets/Scripts` 的脚本引用全是 URP/SRP core 包的脚本，没有丢失脚本。测试不设已知例外清单。
- **两类曲线按"它是什么"处理，不按失败名单**：`Transform.m_LocalEulerAnglesHint` 是 Unity 写在旋转曲线旁、只存在于 Editor 的提示属性，播放器里没有这个属性，Unity 保存剪辑时还会重新写出它，所以旁边有旋转曲线时跳过；Unity 3 时代直接动画 `Material`（class ID 21）的曲线 `GetFloatValue` 解析不了，但旧版 `Animation` 会把它应用到该路径渲染器的材质上（在 Unity 里采样 `GoalVanishing` 确认目标旗的 alpha 会变化），所以改为检查该路径有渲染器、材质有这个属性。
- **从不生效的数据直接删除**（项目所有者的决定：废弃的东西趁早删，不登记成例外）：`ToolBoxButtonSlide` 里指向已不存在的 `MoreBundles` 的曲线、`SandboxStarCounterCompleted` 里绑到 `ScreenPlacement.relativePosition` 却找不到组件的 4 条曲线（唯一使用者 `InGameFlightMenu` 的这些子物体上没有 `ScreenPlacement`），都用 `AnimationUtility.SetEditorCurve(clip, binding, null)` 由 Unity 改写剪辑；删除前后剪辑长度不变（Unity 同时写出了 Editor 用的 `m_EditorCurves`）。`InGameFlightMenu` 的 `EditorButtons`（三个开发用按钮）被 `InGameFlightMenu.OnEnable` 无条件隐藏，`InGameMechanicGiftScreen` 的礼物界面因广告纹理从未赋值会在打开当帧关闭，这四个按钮玩家都点不到；清空它们指向不存在方法的 `MethodCaller` 映射，`known-methodcallers.txt` 因此少了 4 条。另外三个对话框预制体整体删除：推送通知询问框 `AskAboutNotifications`（连同 `NotificationQueryDialog` 脚本）、Facebook 登录框 `ConnectToFacebook`（连同 `ConnectToFacebookDialog` 脚本和 `FacebookLoginButton` 里从未赋值的字段）、未被使用的零件定制菜单 `CustomizePartMenu`（玩家看到的定制界面是运行时加到零件控件上的 `CustomizePartUI`，脚本保留）。它们只被 `GameData` 里从没有代码读取的字段引用，这些字段一并删除，`GameData.asset` 由 Unity 重新序列化，只少了这三行；本 fork 也已经去掉了 Facebook 和推送通知。删除后 `known-methodcallers.txt` 不再有 missing 条目。按钮物体本身不删：删掉 `EditorButtons` 后严格物理回放（`PhysicsReplayTests.Strict`）的哈希大面积变化，很可能因为这些按钮的 `BoxCollider` 在实例化到隐藏之间进过物理场景；只清空映射时回放不变。
- **查找失败要出声**：`ObjectDeserializer` 找不到组件类型时 `Debug.LogError`（namecheck 本来就会因 `(component)` 失败，`known-unresolved.txt` 里没有这类条目）。`MethodCaller.PrepareCall` 在组件存在但没有该公有方法时报错（`Button.Awake` 会调用它，所以坏数据在实例化时就出声）；组件不存在时它保持安静，因为脚本可能稍后再加组件，此时由 `Call()` 在照旧抛出 `NullReferenceException` 前报错。
- 只在动画数据里出现名字的方法和字段（`StarLevelTransition.LoadLevel`、`CrossPromotionOverlay.DismissDialog`、`AnimateColor.color`）带注释，阶段 H 改名时能看到。

## Alternatives considered

- **只在 `Call()` 里报错** — 第一版这样做：`InGameFlightMenu` 的三个开发按钮和礼物盒在每个关卡开始时都会触发 `PrepareCall`，冒烟测试要求零错误；但这样坏数据要等玩家按下才出声。确认这四个按钮玩家点不到、清空了它们的映射之后，报错就放回 `PrepareCall`。
- **删除点不到的按钮物体** — 最干净；但改变了严格物理回放，违背"手感完全不变"，所以只清空映射。
- **测试里列已知绑定不上的曲线** — 第一版这样做，能精确到每个预制体；但项目所有者要求死数据直接删、不登记，共享剪辑的情况改用"至少一个对象能绑定"的规则。
- **删除 `m_LocalEulerAnglesHint` 和材质曲线** — 试过：前者删掉后 Unity 保存时又写回来；后者在 Unity 里采样证实会改材质颜色，是活数据，删了会改变表现。
- **EditMode 测试里打开场景再恢复** — 第一版这样做，Unity 怎么绑定最权威，场景也能覆盖；但打开场景会运行游戏的 Edit 模式脚本，场景布局恢复了，它们留下的对象和状态却改变了同一会话里的物理回放。曲线的路径和组件只在预制体上用 Unity 核对，场景交给 namecheck 读 YAML（事件、脚本字段、脚本 GUID），不复原场景层级。
- **快照里把整族键展开成每个 `PartType` 成员一行** — 直接看得到每个键；但每族要乘以约 50 个成员，快照膨胀而信息不增加，"模式 + 枚举成员名"等价。

## Consequences

- **收益**：上述八类改名在 `tools/check.py` 或本机 PR 检查的 EditMode 测试里失败，阶段 H 可以放心改名；快照只增不减。
- **代价与已知上限**：namecheck 只读语法，表达式类型只认 `this`、局部变量、参数、字段/属性、强转、`as` 和 `GetComponent<T>()`，读不出时要求限定 `nameof`；键模式不把调用方的实参代入辅助方法（只有 `{}` 的键不进快照），构造函数参数除外；按枚举成员名查游戏配置（`player_experience_types` 等）不是存档，不在这些快照里。EditMode 测试不打开场景，所以场景里曲线的路径和内置组件属性只能靠预制体共用的剪辑间接覆盖，场景独有的路径不受检查（路径守卫本来是后续任务）；namecheck 的事件检查不展开嵌套预制体（项目里没有嵌套预制体）。这些检查跑在本机 Unity 检查里，不在 `tools/check.py` 里，`AGENTS.md` 已按此措辞。`DraggableButton` 的 `methodToInvoke` 反射不在本次范围内。

## Verification

- `python3 -I tools/check.py` 和 `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`（新增 15 个故意破坏：场景里的动画事件接收方法改名、动画曲线指向的脚本字段改名、场景组件指向不存在的脚本 GUID、关卡组件类改名、`SetMethod` 用字符串、目标方法改成私有、`nameof` 限定错类、传入参数多于方法参数、改 XML 属性名、去掉 `[XmlAttribute]`、改 `XmlSerializer` 读的公有属性名、插入 `PartType` 成员、改 `LootCrateType` 成员名、改键族前缀、改辅助方法拼出的键）。H3e 漏项另有 8 个：改 `string.Concat` 拼出的键、改另一个类读取的静态字段里的键、改传给构造函数的键、改写入值里的 `LootCrateSlot.State` 成员名、改这个值的形状、改计时器 id、改 `SettingsData` 的元素标签、改契约零件嵌套类名（XML 元素名来自它）。
- 本地 Unity 6000.7.0b11（批处理 Editor）：EditMode 32 个、随后在同一会话里跑 PlayMode 12 个（含 `PhysicsReplayTests.Strict`）全部通过，冒烟流程（启动画面 → 主菜单 → 1-1 建造界面）零错误；测试前摆出"一个已加载、一个已卸载、一个附加"的场景布局，测试后不变，`TearDown` 断言也通过。
- `Assets/Tests/NameGuards/` 的 `EventCheckFindsMissingAndIncompatibleReceivers`、`CurveCheckFindsRenamedFieldsAndMissingPaths`（含材质曲线）、`ChecksFindTheBrokenFixture` 用内存对象（探针组件放在运行时测试程序集 `Probes/` 里，Editor 程序集的 MonoBehaviour 不能挂到物体上）和 `Fixtures/` 下的坏预制体证明检查会失败；把 `SandboxStarCounterCompleted` 恢复成删除前的版本，`AnimationCurvesResolve` 会列出那 4 条曲线。
