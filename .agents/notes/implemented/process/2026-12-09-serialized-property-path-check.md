# Agent Note: 按路径读序列化字段的调用进 namecheck

Status: implemented

## Problem

Editor 工具和测试用 `SerializedObject.FindProperty`、`SerializedProperty.FindPropertyRelative` 按路径读写序列化字段，也有代码拿 `propertyPath` 和常量比较。Unity 按字段当前的序列化名查找，`[FormerlySerializedAs]` 只管读旧资产，不管这些调用。字段改名照样编译，调用却返回 null，要等哪个 Unity 测试碰巧读到才暴露。12-09 DeepSeek 审 #420（H3 改名精灵图标成员）时发现，`SpriteIconData.SpriteIcon.tag` 改名后 `WorldTextLayoutTests` 第 432 行的 `FindPropertyRelative("tag")` 坏了，而 namecheck 没有任何一条规则看这些路径。名字不是常量的调用（`FindProperty(name)`）已经由检查 11 列进 `reflection-sites.txt`，常量路径是空白。H3 还要大量改名，这类调用约有 200 处。

## Decision

namecheck 加检查 23（`tools/namecheck/SerializedPropertyPaths.cs`），见 `tools/namecheck/README.md` 第 23 节。要点：

- **结构化读取**：`Assets` 下所有 C# 文件在 `UNITY_EDITOR` 下与一份很小的 Unity API 桩一起编译，桩只声明路径经过的东西（`SerializedObject`、`SerializedProperty`、`GetComponent`、`Editor`、`[SerializeField]`、`[CustomEditor]`、`LoadAssetAtPath`），其余 Unity 类型是错误类型、保留名字。路径取常量值（字面量、常量、`nameof`），按 `.` 逐步解析，`Array.size`、`Array.data[i]` 也认。
- **能定类型就按类型查**：`new SerializedObject(x)` 看 `x` 的静态类型，`GetComponent<T>()`、`GetComponent(typeof(T))`、`GetComponent("T")`、`LoadAssetAtPath<T>`、强转、自定义 Editor 的 `serializedObject`（`[CustomEditor(typeof(T))]`）都能定类型；`FindProperty` 得到的属性、它的 `Copy()`、`GetArrayElementAtIndex`、只赋值一次的局部变量、所有调用方都传同一个东西的参数，类型跟着走。每一步都要是 Unity 会序列化的字段（public 或 `[SerializeField]`/`[SerializeReference]`，非 static、const、readonly、`[NonSerialized]`；自动属性的 `[field: SerializeField]` 或 `[field: SerializeReference]` 是 `<Name>k__BackingField`），在本类型、基类里找；对象（组件、资产）运行时可能是派生类，所以还到派生类里找（`MethodCallerMigration` 用 `AddComponent(Type)` 加的 `PressAction` 子类就是这样）。
- **Unity 自己的类按资产里的键查**：内置类和包脚本的字段名从项目自己的 YAML 里取（预制体、场景、资产、剪辑、材质、`ProjectSettings`），即 Unity 实际写出的键，按类合并、按层嵌套；第一方脚本的对象不算，它们的字段以代码为准。资产里已经没有的类（旧版 `Animation` 组件）写进 `unity-serialized-fields.txt`，每行注明 YAML 出处，资产里重新出现的行报冗余。
- **定不了类型就按名字查**：每一步必须是某个第一方类型的序列化字段名、资产里 Unity 写过的某个键，或 Unity 对象头（`m_Script` 等）。这一层弱，但能抓到改名后哪里都不存在的名字。
- **棘轮**：解析不了但经审查确认正确的调用写进 `known-serialized-paths.txt`（成员、调用、理由，键法同 `reflection-sites.txt`）；列出的调用解析通过了或不存在了就报错，清单只减不增。现在清单为空：196 处常量路径里 119 处按第一方类型解析，26 处按 Unity 类，51 处只能按名字（测试经反射拿游戏类型、接收任意 `SerializedObject` 的辅助方法）。
- **DeepSeek 审 #431 之后**：`known-serialized-paths.txt` 对照合并基点（`--style-base`）比较，同一个调用列出的次数不能比基点多，原来只查"列了却已解析"，新加一处解析不了的调用再加一行就能过。`[SerializeReference]` 的值可能是派生类或实现类，所以按接口声明的字段到实现类里找，声明成 `object` 的之后只按名字查。`propertyPath` 是从对象根开始的完整路径，按属性所在的对象解析（`FindProperty`、`GetIterator`），`switch` 语句和表达式里直接对它或对含它的元组（`switch (type.Name, property.propertyPath)`）的常量和 `or` 模式都检查。基类是 Unity 或包里的类型时，只认那个基类在资产里的键和对象头，不再认资产里任何键；`Array` 只能接在数组（列表、YAML 序列、未知）后面。每个 YAML 文件的键按文件版本在进程里只读一次。
- **GPT 复审 #431 之后**：DeepSeek 那条"私有 `[SerializeReference]` 还要 `[SerializeField]`"是错的，撤回：Unity 6.7 的序列化规则里单独的 `[SerializeReference]` 就让私有字段被序列化，自动属性的 `[field: SerializeReference]` 后备字段也是（Unity 自己的 `VisualElementAsset.m_SerializedData` 只标了 `[SerializeReference]`）。基类是 Unity 或包里的类型时，第一方子类自己的对象在资产里写出的键也算（`RcasRendererFeature` 的资产写着 `ScriptableRendererFeature` 的 `m_Active`），并且沿着找到的键往下走，标量后面接 `Array` 报错。元组 `switch` 里整个元组模式用 `or` 连起来（`(_, "a") or (_, "b")`）也检查。合并基点没有清单文件时按空清单算，引入这个检查的提交本身也不能列调用。
- 报错信息要求跟着字段一起改路径，能看到字段时改用 `nameof(Type.field)`。`AGENTS.md`“名字即数据”第 6 条补了一句。

## Alternatives considered

- **EditMode 测试里用 Unity 自己解析路径** — Unity 说了算，内置类字段也全；但路径散在约 40 个 Editor 和测试文件里，测试要么得运行这些代码，要么得自己再找一遍调用和接收者类型，等于在 Unity 里重写这个检查，而且 PR 只有改到 Unity 读的文件才跑；改名的 PR 在 `tools/check.py` 就该失败。
- **把所有这类调用改成 `nameof`** — 编译器直接守住；但很多测试程序集引用不到 Assembly-CSharp（只能经反射拿类型），内置类和包脚本的字段（`m_LocalPosition`、URP 资产的 `m_MainLightRenderingMode`）没有可 `nameof` 的成员，私有 `[SerializeField]` 字段在类外也写不了 `nameof`。检查里把 `nameof` 当成首选建议。
- **内置类字段用手写清单** — 最简单；但要维护几十个类的字段，容易漏也容易写错。资产里 Unity 写出的键就是它自己的序列化结果，随项目自动更新，只有资产里已不存在的类才手写，并注明出处。
- **从 `UnityEngine.dll` 反射取字段** — 内置类的序列化字段（`m_` 开头的那些）在原生层，托管 API 只有属性，反射拿不到；CI 上也没有 Unity。
- **只按名字查，不推断类型** — 实现小；但 `tag`、`name`、`offsetZ` 这类名字在别的类型上常有，#420 这样的改名多半漏过。按类型查能精确到 `SpriteIconData.SpriteIcon` 没有 `tag`。

## Consequences

- **收益**：改名序列化字段时，按类型能定位的 145 处路径在 `tools/check.py` 里失败并指出类型；按名字查的 51 处在名字彻底消失时失败。在真仓库上把 `SpriteIcon.tag` 改成 `m_tag`，检查报出 `WorldTextLayoutTests.cs:432`。
- **代价与已知上限**：namecheck 多读一遍资产 YAML，约 4 秒。只看 `UNITY_EDITOR` 这一组预处理符号。按名字查的那一层只证明名字在某处存在，不证明在那个对象上。不检查字段类型是否可序列化（`Dictionary` 字段、没有 `[Serializable]` 的类）；Unity 值类型（`Vector3`、`AnimationCurve`、`UnityEvent`）之下只按名字查；`propertyPath` 用 `Equals`、`StartsWith` 之类比较的不检查；`PropertyField` 的 `bindingPath` 项目里没有用到，未覆盖。
- 以后有调用解析不了时，先改代码（定类型、`nameof`），其次补 `unity-serialized-fields.txt`，最后才进 `known-serialized-paths.txt`。

## Verification

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`：新增 5 个故意破坏（数组元素的 `FindPropertyRelative` 指向改名后的字段，即 #420；私有无 `[SerializeField]`、`[NonSerialized]`、static 字段和属性名；经自定义 Editor、`GetComponent("T")`、数组路径找不存在的字段；Unity `Transform` 没有的键和哪里都没有的名字、`propertyPath` 比较；清单里已能解析的调用和资产里已有的 Unity 字段）和 2 个无害改动（各种能解析的路径：嵌套、`Array.data[i]`、`Array.size`、`List<T>`、`nameof`、自动属性后备字段、对象头、派生类字段、`GetComponent` 三种写法、Unity `Transform` 的键、按名字查的参数、非常量参数不归本检查；列出理由的不可解析调用）。
- 审查后又加：故意破坏 1 个（私有 `[SerializeReference]`、按值存的基类字段里找派生类字段、按根对象解析的 `propertyPath ==` 和元组 `switch` 里不存在的名字、`float` 后面接 `Array`），无害改动 1 个（接口、`object`、数组三种 `[SerializeReference]`，基类私有 `[SerializeField]`，`propertyPath ==`、元组 `switch` 和 `or` 模式）；另起一个 Git 临时仓库，基点只有空清单时新增一行报"the list grew"，基点已有同一行时通过，基点没有清单文件时也报。GPT 复审后：私有 `[SerializeReference]` 及其子字段、`[field: SerializeReference]` 后备字段的子字段、元组 `or` 模式、RCAS 资产里的 `m_Active` 改为无害改动；元组 `or` 模式里不存在的名字、`m_Active.Array.size`、资产里没有的 `m_NotInTheAsset` 加进故意破坏。
- 真仓库 `python3 -I tools/check.py` 通过，清单为空。
- 相关：[阶段 H 改名前补齐名字即数据的守卫](2026-11-30-name-guards-before-phase-h.md)、[H3 成员改名的守卫](2026-12-01-h3-member-rename-guards.md)（名字不是常量的 `FindProperty` 由检查 11 和 `RenameMembers` 管）。
