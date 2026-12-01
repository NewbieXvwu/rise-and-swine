# Agent Note: 蛋糕赛回放改用 Newtonsoft 读取，删除 MiniJSON

Status: implemented

## Problem

F4 步骤 2 之后，MiniJSON 只剩 `CakeRaceReplay(string)` 在用。它读三种文本：匹配到的对手回放、排行榜回放，以及存在 `Progress.dat` 里的个人最好成绩（`cake_race_track_{0}_pb_replay`）。三者都是 `TrimmedString()` 手写的格式，其他玩家写的也是同一个写法。读取规则是行为的一部分：字段值必须是带引号的字符串（数字 token 让 `(string)` 转换抛异常，整份回放无效）；缺少必需键就无效；显式 `null` 的名字保留；解析不了的引号等级保持默认值；负的蛋糕索引（爆炸）保留并参与计分；`collectTimes` 按 MiniJSON 一遍建成的 `Hashtable` 的枚举顺序复制。删除 MiniJSON 时这些都不能变。

## Decision

- 应用配置用的第一遍读取挪到 `JsonValue.Read`（`AppConfigJson` 改为调用它）：`JsonTextReader`（`DateParseHandling.None`）读进 `MonoOrderedTable`/`ArrayList`，源顺序插入、重复键后者覆盖、数字一律 `double`、显式 `null` 留下条目、第一个值之后的文本忽略。Json.NET 比 MiniJSON 宽松的几处在这里抛异常，保持为错误：注释、单引号字符串或名字、不带引号的名字、`NaN`/`Infinity`、`undefined` 和构造函数。超出 `long` 的整数按 `double` 读，不再在 `Convert.ToDouble` 上失败。
- `JsonValue.DecodeObject` 改为 `ToDictionary(Read(json))`，单遍，所以回放的 `collectTimes` 顺序仍是"按源顺序填进一个表后的枚举顺序"，但枚举由 `MonoOrderedTable` 按 Unity 6.7 Mono 的 `Hashtable` 桶布局计算（见 [app-config-newtonsoft](2026-12-01-app-config-newtonsoft.md)），在 7.0 的 CoreCLR 上也一致。`CakeRaceReplay` 的构造函数一字未改：同样的转换、`TryParse` 和 try/catch；解析失败时 MiniJSON 返回 `null`、Json.NET 抛异常，两者都让回放无效。
- 删除 `Assets/Scripts/Assembly-CSharp-firstpass/`（只有 `MiniJSON.cs`）和它在 `.editorconfig`、`AGENTS.md`、`THIRD-PARTY-NOTICES.md` 里的条目。
- 两个读取器对以下文本结果不同，前六种作为已知差异记录在测试里：
  - MiniJSON 跳过任意多个逗号、成员之间可以没有逗号、把它不认识的转义（如 `\x`）连同反斜杠一起丢掉，所以这些文本过去有效、现在无效；
  - MiniJSON 对转义写成的代理对（文本 `\ud83d\ude00`）和十六进制数字抛异常，现在有效，前者读成表情符号；
  - Json.NET 认识而 MiniJSON 不认识的转义 `\'`：名字里的 `A\'B` 以前读成 `AB`，现在读成 `A'B`，两者都有效。
- 游戏的写法不转义任何字符，名字原样写进回放。所以写法能产生的新差异只来自名字里带反斜杠的情况：反斜杠后不是合法转义字符时回放从有效变为无效，`\'`、`\u` 加四位十六进制等则读出的名字不同。玩家自己的名字是每次安装生成的十六进制 ID，旧的共享名字里没有反斜杠；维护者决定接受这些差异，不为模仿 MiniJSON 的转义缺陷加兼容层。没有联网取真实回放（共享账号规则禁止登录）。
- 共用的 `JsonValue.Read` 也让 `rawAppConfig` 拒绝单引号字符串（F4 步骤 2 的读取器接受）：给数据 mod 用的配置应当是严格的 JSON，这是有意的。Json.NET 默认的 64 层嵌套上限同样适用于配置和回放（MiniJSON 没有上限，递归到栈溢出为止）；随游戏发布的配置和回放都远低于这个深度。

## Alternatives considered

- **自己写一个逐字符模仿 MiniJSON 的读取器** — 能连畸形输入一起完全一致；但那等于把 MiniJSON 的怪癖换个名字留下，而差异只出现在写法本身产生不了的文本上（反斜杠名字除外），不值得维护一份新的解析器。
- **`JToken.Parse` 或 `JsonConvert.DeserializeObject<Dictionary<string, object>>`** — 代码更短；但前者拒绝第一个值之后的文本，后者的 `Dictionary` 枚举顺序和数字类型（`long`/`double`）都与 MiniJSON 不同，`collectTimes` 顺序和转换行为要另外证明。
- **在 `CakeRaceReplay` 里单独写回放读取器** — 与应用配置互不影响；但两处都需要"MiniJSON 形状"的第一遍，分开写会出现两份规则不同的读取器。

## Consequences

- **收益**：仓库里只剩 Newtonsoft 和 Spine 自带的 SharpJson 两个 JSON 库；回放读取的每条规则、写法的输出和个人最好成绩的存取都有快照测试。
- **代价与已知上限**：上面列的文本结果变了，写法能产生的只有名字里带反斜杠的回放。无效的个人最好成绩不会"算 0 分"：解析失败时 `collectTimes` 仍为 `null`，下一场比赛结束时 `IsPersonalBest` → `TotalScore` 在遍历它时抛 `NullReferenceException`（`CakeRaceMode.cs:637`、`CakeRaceReplay.cs:226`），发生在结果动画和胜负记录之前。这对 MiniJSON 拒绝的任何个人最好成绩本来就是如此；本次改动只改变了哪些文本会无效，不改变无效之后的处理。无效回放在 MiniJSON 下有时留有部分字段（嵌套对象解析失败时外层继续），现在一律是默认值；排行榜对话框会读无效回放的 `UniqueIdentifier`，但只影响无效回放的显示。`collectTimes` 顺序由 `MonoOrderedTable` 复现 Unity 6.7 Mono 的桶顺序，因此 `TrimmedString()` 写出的顺序在 6.7 和 7.0 一致；快照里的蛋糕时间按索引排序，顺序另由"单遍 `MonoOrderedTable`"模型检查。

## Verification

- `Assets/Tests/CakeRaceReplay/`（EditMode）：43 个 `CakeRaceData` 里随游戏发布的默认回放（39 个非空）、12 个由游戏代码构造并用 `TrimmedString()` 写出的回放、一份匿名化的个人最好成绩、53 个边界用例，与从 MiniJSON 读取器捕获的快照逐字段比较；写法输出与快照逐字节比较；新读取器的 `collectTimes` 顺序与单遍 `MonoOrderedTable` 模型比较；个人最好成绩经加密 `SettingsData` 存取后文本不变；6 个已知差异各有记录。删除 MiniJSON 前的提交里还有一个测试用两个读取器读每个用例并比较全部字段和顺序。`Assets/Tests/AppConfig/MonoOrderedTableTests` 在 6.7 Mono 上证明该模型与 `new Hashtable()` 的枚举顺序一致（含前导 `\0` 的键；7.0 CoreCLR 上跳过）。前导 NUL 的回放用例另有字面量期望顺序 `2:30,0:10`，不依赖模型自证。
- 本机 .NET 8 对照程序（同一进程，两个读取器）：108 个用例两者完全一致（含顺序）；对真实回放做 20 万次随机单/双字符变异，约 7% 结果不同，都属于上述畸形文本类别。`rawAppConfig.bytes` 的第一遍结果与 MiniJSON 一致。
- Unity 自带 csc 按 compile-input 快照编译 `Assembly-CSharp` 和测试程序集，零错误。Unity 里的 EditMode 运行由维护者在本机检查中完成。
