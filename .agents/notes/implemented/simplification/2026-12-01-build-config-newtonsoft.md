# Agent Note: 构建配置从 JsonFx 迁到 Newtonsoft

Status: implemented

## Problem

`BuildCustomizationLoader.Awake` 用 `Assets/Scripts/Pathfinding.JsonFx/` 把 `Resources/gameconfig.bytes` 读进 `BuildConfiguration`，这是 JsonFx 在树里最后一个调用方。F4 的目标是只保留 Newtonsoft.Json；但 Json.NET 默认按成员名大小写不敏感绑定，配置里拼错的 `"BuildTypeAppup"` 会被它绑到 `BuildTypeAppUp`，而 JsonFx 会忽略。这个差别在 shipped 配置里被 `false` 掩盖，换成默认绑定就会悄悄改变行为。

## Decision

- `BuildConfigurationReader.Read(string)` 用 `JsonTextReader` 逐 token 读对象，`switch` 里按 `nameof(BuildConfiguration.X)` 精确匹配每个属性并显式赋值。大小写不匹配的成员落到 `default` 被跳过；缺失成员保持对象初始化的默认值；重复成员按出现顺序逐个赋值，后一个覆盖前一个。`DateParseHandling.None` 保持字符串原样。
- 不用 `JsonSerializer`/contract resolver，也不用反射：显式赋值让 IL2CPP 看得见每个成员，且把“字段名就是 wire 名”的契约留在代码里。
- `BuildCustomizationLoader.Awake` 改成调用 `BuildConfigurationReader.Read`；`Assets/Scripts/Pathfinding.JsonFx/` 整个删除。
- `Assets/Tests/BuildConfiguration/` 的 EditMode 测试先比较旧 JsonFx 与新 reader 的 12 个属性，再保留从旧 reader 抄下来的期望数组；另有两个 `BuildTypeAppup` 大小写用例和重复成员用例。测试通过 editor-only 的 `BuildConfigurationTestSupport` 反射调用，因为测试程序集不能引用 `Assembly-CSharp`。
- 删除 JsonFx 后同步更新 `THIRD-PARTY-NOTICES.md`、`AGENTS.md` 的仓库布局与第三方清单、`.editorconfig` 的生成代码节和 `docs/plans/phase-h.md` 的旧引用。

## Alternatives considered

- **`JsonSerializer` + 只匹配精确名字的 contract resolver** — 代码短，未来加属性不用改 switch；但需要反射/契约解析，IL2CPP 下的可见性更绕，而且“哪些名字算精确匹配”散在 resolver 里，不如显式 switch 好审。
- **`JObject` 后按属性名查** — 也能做到大小写精确；但 JObject 会为整份配置建树，重复属性的处理依赖 `JsonLoadSettings`，不如流式读取直接保持“按读入顺序赋值”的语义清楚。
- **继续用 JsonFx** — 零改动；但 F4 就是为了删掉这个已无人维护的解析器，留着等于放弃目标。
- **只删 JsonFx，不补测试** — 改动更小；但 `BuildTypeAppup` 的大小写差异不会在 shipped 数据的 `false` 上暴露，必须用合成用例把它钉住。

## Consequences

- **收益**：树里少一个第三方 JSON 解析器；构建配置的读取只有一处显式映射，新增/改名属性会在测试的 12 项快照里暴露，不会静默漂移。`BuildTypeAppup` 仍然被忽略，和 JsonFx 一致。
- **代价与已知上限**：每加一个 `BuildConfiguration` 属性都要在 switch 和测试快照里各加一行；这是有意的显式成本。Json.NET 的解析严格程度和 JsonFx 不完全相同（例如注释、非标准字面量），shipped 配置只用普通对象/字符串/布尔值，测试覆盖的是这份输入。
- **文档**：`docs/research/json-unification.md` 标为第 1 步已落地；历史研究文档里对 JsonFx 的描述保留为历史。
- **没有行为变化**：shipped 配置的 12 个属性逐项与旧 reader 相同；没有改存档、关卡数据、prefab 或事件。

## Verification

```sh
python3 -I tools/check.py
unity command test run --mode editor --filter BuildConfigurationTests --async-tests true --project-path "$PWD"
```

本机结果：4/4 通过（0.02 秒）；full EditMode 43/43（114.08 秒），其中 `PhysicsReplayTests.Strict` 90.27 秒；PlayMode 27/27（13.27 秒），包含新的 smoke test。
