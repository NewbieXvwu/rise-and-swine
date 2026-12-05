# Agent Note: I5 模组加载器：发现、清单、加载顺序、模组档案与验证用模组

Status: proposed

## Problem

[可模组化架构](2026-11-29-modding-architecture.md)（`docs/architecture/modding.md` 的 I5 节）定下了加载器的方向：`mod.json` 清单、按依赖拓扑排序、独立的模组存档档案、UI Toolkit 的模组界面、SDK 模板工程。那份设计写于两件事之前：

- [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)（#262 已合并为 proposed）改成 **6.7 期间桌面发行版继续用 IL2CPP，代码模组以 7.0 CoreCLR 为目标**。`modding.md` 的"桌面先换 Mono、纯数据模组以后再说"因此倒了过来：6.7 期间所有发行平台都是 IL2CPP，能交付给玩家的只有数据模组。#264 的证据也说明代码模组还没有可用的后端：6.7 实验 CoreCLR 上 Harmony 先因裁剪掉 `OperatingSystem.get_Platform` 失败，保留 CoreLib 后又在 `HarmonySharedState..cctor` 抛 `NullReferenceException`；7.0 的结果未出。
- [I2 资源 ID](2026-12-05-resource-ids.md) 把装置 XML 的 `part` 属性、模组档案里的零件存档键、`Registry.Override` 明确推给 I5。

所以 I5 缺一份能按今天的代码落地的方案：清单的确切格式，哪些部分现在就能在 IL2CPP 主线上做，哪些要等 I6，以及按什么顺序拆成能单独合并、单独证明无回归的小 PR。

约束（按 AGENTS.md 的优先级）：

- **没有模组时手感一字不变。** 加载器在没有启用模组时必须是惰性的：不建文件、不写文件、不加载资源包、不改注册表、不调 `UnityEngine.Random`。严格回放哈希与加载器合并前相同。
- **模组会话不能碰维护者的原版存档。** 原版 `Progress.dat`、`Settings.xml`、`contraptions/` 在一次模组会话前后逐字节相同。
- iOS、Android、Web 只能用 IL2CPP，不能加载 C# 模组；目录里出现代码模组时要明确告诉玩家。6.7 的桌面版也一样。
- fork 只有一个用户（维护者自己），不做模组商店、自动下载、签名基础设施，也不为假想玩家写迁移。

今天的代码里和加载器有关的事实（`origin/main` `93f7d2b2`，路径相对 `Assets/Scripts/Assembly-CSharp/`，namespace 机械提交后会移动）：

- 所有存档都经过一个入口：`WPFPrefs.PersistentDataPath`（`WPFPrefs.cs:19-33`），namecheck 禁止游戏代码直接用 `Application.persistentDataPath`。读它的只有 `GameProgress`（`Progress.dat`、`Progress_<玩家>.dat`，`GameProgress.cs:62-91`）、`UserSettings`（`Settings.xml`，`UserSettings.cs:7`）、`WPFPrefs` 的装置读写（`contraptions/`，`:76,88`）和截图工具。`Achievements.xml` 已随成就系统删除。macOS 播放器上这个路径是 `~/Library/Application Support/<bundle id>`（`MacSaveDirectory`），Editor 和回放另有覆盖。
- `Settings.xml` 不只是设备设置：除了音量、静音、语言（`Localizer.LocaleOverrideKey`）和桌面设置面板的图形选项，它还存 `CompactEpisodeSelector.CurrentEpisodeKey`、`CurrentSandboxEpisodeKey`、`<场景名>_active_page`、`game_mode` 和 `LastUsed_<零件成员名>`。
- `PlayerPrefs` 只存 `HatchManager.InstallIdKey`（安装 ID），不是进度。
- `SettingsData` 把键写在 XML 属性里（`SettingsData.cs:138-142`），键里可以有冒号；不认识的键原样读回、原样写出。
- `Assets/Scripts/Modding/` 现在只有动画播放组件（`RiseAndSwine.Modding` asmdef，无引用）；游戏代码仍在 `Assembly-CSharp`，asmdef 不能反向引用它，I4 的程序集拆分还没做。
- 早于第一个场景的钩子有九个 `BeforeSceneLoad`、一个 `SubsystemRegistration`（`AnimationPlaybackPlayerLoop`）；同一阶段内的先后不固定。
- 原版资源包按 `BuildTarget` 名放在 `Library/AssetBundles/<target>/`（`CreateAssetBundles.cs:15`），运行时从 `StreamingAssets/AssetBundles/` 读（`Bundle.cs:94`）。`CreateAssetBundles.Build` 调 `BuildPipeline.BuildAssetBundles(outputDirectory, options, target)`，会把**所有**标了包名的资源打进去。
- 正式支持的语言是 8 个：`en-EN`、`fr-FR`、`it-IT`、`de-DE`、`es-ES`、`zh-CN`、`zh-TW`、`ja-JP`（`Localizer.cs:56`）。

## Proposal

### 结论

1. **先做数据模组，代码模组等 I6。** 发现、清单、排序、模组档案、模组界面、IL2CPP 上的代码模组提示和数据内容（本地化、零件、关卡）全部在当前 IL2CPP 主线上做；程序集加载、`IMod` 生命周期、Harmony 和信任提示等桌面 JIT 后端定下来再做。没有一个发行播放器能跑的代码路径就是死代码，不先写进主线。
2. **模组档案就是 `WPFPrefs.PersistentDataPath` 的又一个覆盖。** 启动时在任何存档打开之前决定本次会话用原版还是某个档案；档案目录里有自己的 `Progress.dat`、`Settings.xml` 和 `contraptions/`。`Settings.xml` 也分开（与 `modding.md` 不同，理由见"模组档案"）。
3. **加载器在原版会话里是惰性的。** 判据只有一个文件：存档根目录下的 `profiles/active.json` 不存在，就什么都不做，连 `mods/` 都不扫描（模组界面打开时才扫描）。
4. **SDK 先放在本仓库里**：`Assets/Mods/<id>/` 下的模组源码加一个 Editor 打包菜单，验证用模组也在这里，本机 Unity 检查打包并加载它。独立的 SDK 模板工程推迟到公开开放模组时，从这套工具导出。
5. **顺序由清单决定，不做手动排序界面。** 覆盖冲突按加载顺序后者胜并警告。

### 目录布局

存档根目录 `<root>` 是今天 `WPFPrefs.PersistentDataPath` 在没有任何档案时的值（macOS 播放器：`~/Library/Application Support/com.newbiexvwu.riseandswine`）。

```
<root>/
  Progress.dat, Settings.xml, contraptions/     原版存档，模组会话永远不打开
  mods/<id>/mod.json                             已安装的模组，文件夹名必须等于清单 id
  mods/<id>/bundles/<BuildTarget>/<name>         按平台打的资源包
  mods/<id>/localization/<locale>.json           本地化表
  mods/<id>/<assembly>.dll                       代码模组（I6 之后才加载）
  profiles/active.json                           {"format":1,"profile":"modded"}；不存在 = 原版会话
  profiles/<name>/profile.json                   档案记录：启用的模组和上次的版本、创建方式
  profiles/<name>/Progress.dat, Settings.xml, contraptions/
  profiles/<name>/loading.marker                 启动标记，到达主菜单后删除
```

- 只有一个模组目录。`modding.md` 里"可执行文件旁的 `Mods/`"不做：macOS 上那是 `.app` 里面或旁边，往包里写文件会破坏签名，一个用户也不需要便携安装。
- 新增 `WPFPrefs.SaveRoot`（今天 `PersistentDataPath` 的值），`PersistentDataPath` 变成"回放和测试覆盖 → 当前档案目录 → `SaveRoot`"。namecheck 的现有规则扩展为：只有 `WPFPrefs` 和加载器读 `SaveRoot`，其余游戏代码只用 `PersistentDataPath`。回放、测试、SimHost 的覆盖排在档案之前，所以它们永远看不到档案目录。

### `mod.json`（格式 1）

```json
{
  "format": 1,
  "id": "bigwheels",
  "version": "1.2.0",
  "name": "Big Wheels",
  "description": "Heavier wheels.",
  "authors": ["…"],
  "api": "^1.0.0",
  "game": ">=1.0.0 <2.0.0",
  "dependencies": { "otherlib": "^0.3.0" },
  "loadAfter": ["somemod"],
  "bundles": ["bigwheels"],
  "assemblies": []
}
```

| 字段 | 必填 | 规则 |
|---|---|---|
| `format` | 是 | 整数；大于加载器支持的值时整个模组停用并说明"需要更新游戏" |
| `id` | 是 | 就是这个模组在 `ResourceId` 里的 namespace：`[a-z0-9_]+`，1–64 个字符；`rs` 保留给原版；必须等于文件夹名 |
| `version` | 是 | SemVer 2.0（`主.次.修订`，可带预发布标签；构建元数据不参与比较） |
| `name` | 是 | 显示名，最多 64 个字符；`description` 最多 1024 个字符；`authors` 最多 16 项 |
| `api` | 是 | 对 `RiseAndSwine.Modding` API 版本的范围。I4 冻结 API 版本之前只接受 `0.x`，每次 API 变化都算不兼容 |
| `game` | 否 | 对游戏版本（`Application.version`）的范围。数据模组的 prefab 引用的是 `Game` 程序集里的组件类型，它们的序列化字段不在 API 的 SemVer 保证内，所以给作者一个可选的上限 |
| `dependencies` | 否 | `id → 版本范围`；缺失或版本不符都让本模组停用 |
| `loadAfter` | 否 | 软顺序：列出的模组存在时排在它们后面，不存在时忽略 |
| `bundles` | 否 | 资源包基名；实际文件是 `bundles/<当前 BuildTarget>/<基名>`，当前平台缺任何一个包，模组停用并说明缺哪个平台 |
| `assemblies` | 否 | 相对路径的 `.dll` 列表；非空即是**代码模组** |

- 版本范围只支持四种写法：`1.2.0`（精确）、`^1.2.0`、`>=1.2.0`、`>=1.2.0 <2.0.0`。自己写几十行解析，不引入 npm 风格的 SemVer 库，也不写 JSON Schema（`modding.md` 原则 4）。
- 用工程里已有的 Newtonsoft 读成 `JObject` 再逐字段校验：文件最大 64 KiB，嵌套最深 8 层；不认识的字段记警告不报错，让新版清单在旧游戏上仍能报出清楚的错误；类型不对、缺必填字段、多余的 `..`、绝对路径都是错误。
- 路径（`bundles`、`assemblies`、本地化文件）解析后必须仍在 `mods/<id>/` 里；任何一级是符号链接就拒绝。
- 目录里有 `.dll` 但 `assemblies` 为空也按代码模组处理（避免把代码模组误当数据模组加载一半）。
- 加载器读到的每个错误都写进日志（带模组 ID），也显示在模组界面上；没有静默跳过。

### 解析与加载顺序

1. 扫描 `mods/*/mod.json`，逐个解析和校验。
2. 决定可加载集合：档案启用的模组，去掉解析失败、`format` 或 `api`/`game` 不符、缺当前平台包的；当前播放器不能加载代码（见下）时去掉代码模组；然后反复去掉依赖不满足的模组，直到不再变化。每个被去掉的模组记下第一个原因（"依赖 `otherlib` 已停用：需要代码模组支持"）。
3. 拓扑排序：边来自 `dependencies` 和在场的 `loadAfter`。环上的模组全部停用。同层按 `id` 的序数比较排序，所以结果只由清单决定，与文件系统枚举顺序无关。
4. 按这个顺序加载内容（见"数据模组"）。

"当前播放器能不能加载代码"是一个编译期常量：`ENABLE_IL2CPP` 或 `UNITY_WEBGL` 时为否。EditMode 测试通过一个内部开关模拟两种情况。

### 模组档案

- **决定时点**：`RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)`，早于所有现有的 `BeforeSceneLoad` 钩子和第一个场景，因而早于 `GameProgress.Awake`、`UserSettings` 打开文件。决定之后 `PersistentDataPath` 不再变；决定之前有人读它就记错误（今天没有这样的读者，冒烟测试会看到新出现的）。
- **原版会话**：`profiles/active.json` 不存在、或命令行有 `-rs-vanilla`、或处于回放/测试/SimHost（与 `SimHostBootstrap` 认同样的命令行开关，加上 Editor 里的 `TestProfilePath`、`PhysicsReplay.ProfilePath`、`ReplayFixture.ProfilePath`）时，加载器到此为止。
- **档案会话**：读 `profile.json`，按上一节解析。档案启用的任何模组不能加载时，**这次会话按原版启动，不加载任何模组**，模组界面说明原因；不打开档案、不改档案文件。这比 `modding.md` 的"阻止档案"更具体：没有半加载的状态。
- **崩溃标记**：加载模组前写 `loading.marker`，主菜单出现后删除。启动时标记还在，就按原版启动，模组界面显示"上次带模组启动没有到达主菜单"。不需要在第一个场景之前弹界面。
- **新建档案**：在模组界面里选"空白"或"从原版复制"。复制是一次性的：把 `<root>` 下的 `Progress.dat`、`Settings.xml`、`contraptions/` 拷进档案目录，以后两边互不影响。两种方式都复制 `Settings.xml`，让图形、音频和语言设置从原版起步。
- **`Settings.xml` 跟着档案走。** `modding.md` 让设备设置共享，但今天的 `Settings.xml` 也存当前章节（`CurrentEpisodeKey`）、上次用的零件（`LastUsed_<零件>`）和页码；模组章节或模组零件一旦写进去，原版就会读到它不认识的章节或零件。按键拆分要给每个键归类、多一个文件；一个用户在两个档案里各调一次音量的代价更小。
- **档案里的模组 ID**（接 I2 推过来的两项）：
  - 存档键：原版零件仍用 `LegacyPartIds.SaveName(id)`，所以从原版复制来的进度照常可读；模组零件用完整 ID（`part_bigwheels:heavy_wheel`、`LastUsed_bigwheels:heavy_wheel`）。原版档案里永远没有注册过的模组零件，也就不会出现这种键。
  - 装置 XML：原版零件的单元照旧只写 `partType` 整数；模组零件的单元写 `part="bigwheels:heavy_wheel"`，`partType` 写 `0`（`Unknown`）。读取时有 `part` 就用它。
  - 装置里有未注册的零件（模组被移除或停用）：不搭建、不改文件，提示缺哪些零件，玩家可选择丢弃（`modding.md` 已定）。
- 档案里也加载不了的东西（某个键指向已停用模组的章节）按游戏今天对未知值的处理走，另外记一条错误日志；不为此写迁移。
- 版本号标签在档案会话里显示"modded"（数据模组和代码模组都算）。
- 联机在任何档案里都保持只读（阶段 C），模组会话影响不到别人。

### 数据模组（当前 IL2CPP 主线可做）

数据模组的全部内容都是资产和文本，只用游戏里已有的组件类型，所以 IL2CPP 播放器能加载。按依赖从少到多：

| 内容 | 文件 | 进入哪里 | 依赖 |
|---|---|---|---|
| 本地化表 | `localization/<locale>.json`，扁平的 `键 → 文本` | `Localizer`：带本模组前缀的键（`bigwheels:part.heavy_wheel`）是新键；不带前缀的键必须是已有的原版键，算覆盖（翻译模组就是这样做的）；既不是原版键也不带本模组前缀是错误。没给的语言回退到 `en-EN` | 只需一个注册入口（`modding.md` 的 `Localizer.RegisterTable`），在本系列里加 |
| 零件 | 资源包里的目录资产，列出 `PartDefinition` 和它们的 prefab | `Registry<PartDefinition>`，排在全部原版零件之后 | I2-4 到 I2-6（`ResourceId`、注册表、调用点迁移）、I3 的 `PartDefinition` 资产类型 |
| 关卡与章节 | 资源包里的 `LevelDefinition`、`EpisodeDefinition` 和烘焙关卡 prefab | 关卡与章节注册表 | I3 全量转换完成、烘焙关卡进资源包 |
| 覆盖原版内容 | 目录资产里显式声明的覆盖项 | `Registry.Override`；两个模组覆盖同一 ID 时后加载者胜并在模组界面警告 | 同上 |

规则：

- 资源包在 `BeforeSceneLoad` 同步加载（注册表冻结之前），按加载顺序。
- 加载后检查每个注册的 prefab 及其子物体有没有丢失的脚本（`GetComponents<Component>()` 里的 null）。IL2CPP 的引擎代码裁剪可能去掉原版从不使用的 Unity 组件，模组 prefab 用到它就会丢；发现任何丢失的脚本，整个模组停用并报出 prefab 路径。
- 模组资源包**自带**它引用的原版资产（打包时复制进去），不依赖原版资源包的布局。代价是模组更大、原版资产的修正不会传到模组里；好处是原版重新打包不会悄悄弄坏模组。
- 模组内容不进入原版的随机池（宝箱、预设奖励、国王最爱等），除非定义上显式声明；否则一装模组，原版关卡里的随机结果就会变。I2 要求的三处"按旧枚举数值顺序遍历"只遍历原版零件。
- 原版之后注册、原版顺序不变：这样"装了模组但不用模组内容"的会话里，原版关卡的物理和随机序列与原版会话相同（见验收第 4 条）。
- 平台：桌面三平台一起做。iOS 和 Android 上加载器同样能读数据模组，但玩家要能把文件放进去（iOS 的文件共享键、Android 的应用外部目录），这是单独的小 PR，按 GOAL §5 第 3 条"数据 mod 以后再考虑"排在桌面验证之后。Web 没有可写的模组目录，加载器关闭，模组界面显示"此平台不支持模组"。

### 代码模组（等 I6）

- IL2CPP 播放器（6.7 的全部发行平台）发现代码模组时：不加载它的任何部分（资源包多半依赖它的代码），依赖它的模组一并停用；模组界面在该模组上显示本地化的"此平台不支持代码模组"；当前档案启用了它时，按"档案会话"的规则以原版启动并说明原因。
- 桌面 JIT 后端定下来之后（7.0 CoreCLR；若维护者按 #262 的待定问题 1 选择 6.7 Mono 提前交付，同样适用）：
  - 用 `Assembly.LoadFrom` 按加载顺序加载 `assemblies`（Mono 和 .NET 都支持），模组之间的程序集引用由 `AppDomain.AssemblyResolve` 映射到已加载的模组程序集；不卸载，启用、停用、更新都在重启后生效。
  - 找到唯一实现 `IMod` 的类型（I4 的 API）：`OnRegister(ModContext)` 注册内容和服务 → 注册表冻结 → `OnLoaded(ModContext)` 订阅事件、通过 `ctx.Harmony`（ID 为模组 ID）打补丁。
  - 任何阶段抛异常：该模组本次会话停用，日志和模组界面带模组 ID。
  - `ComponentHelper.GetComponentTypeByName` 在第一次使用时缓存程序集列表（`ComponentHelper.cs`），所以代码模组必须在第一个场景前加载完；`ObjectDeserializer` 删除后这条约束消失。
  - 每个模组的私有数据放在 `profiles/<name>/modsave/<id>/`，通过 `ctx.Storage`。
  - 第一次启用代码模组时提示它拥有游戏的全部权限（文件、网络），写明模组名和版本；程序集哈希变化时再问一次（哈希记在 `profile.json`）。不做沙箱、签名或证书。
  - `0Harmony`（MIT）只进桌面 JIT 播放器，不进 IL2CPP 播放器；在那之前不加入仓库。

### 模组界面

- UI Toolkit，作为设置面板里的一页（与 `DesktopSettingsPanel` 同一套主题），所有平台都有入口。
- 内容：当前会话是原版还是哪个档案；已安装模组的名字、ID、版本、数据/代码、状态（启用、停用、出错、本平台不支持）和第一个原因；覆盖冲突；档案的创建方式；新建档案（空白/从原版复制）；勾选模组、切换"带模组启动"；"重启后生效"的提示；桌面上打开模组目录。
- 所有玩家可见的文字进本地化，8 种语言齐全。截图用 `tools/screenshots/capture.py --editor` 检查。

### SDK 与验证用模组

- **本仓库内的模组工作区**：`Assets/Mods/<id>/` 放模组源码（清单模板、资产、本地化表），Editor 菜单"Build Mod"用显式的 `AssetBundleBuild[]` 为当前或指定平台打包，写出 `mod.json` 和目录结构，输出到 `Library/ModBuilds/<id>/`（不进 git）。
- 模组资产**不**设置 AssetBundle 名，原版的 `CreateAssetBundles` 因而不会把它们打进原版资源包；`tools/check.py` 检查 `Assets/Mods/` 下没有任何 `assetBundleName`。
- 验证用模组 `slice` 随内容类型逐步长大，每一步都由本机 Unity 检查打包并在 PlayMode 测试里从临时存档根加载：
  1. 空模组和只含一个 `.dll` 文件的"代码模组"：发现、排序、档案切换、IL2CPP 提示。
  2. 本地化表：一个新键、一个原版键的覆盖。
  3. 零件 `slice:heavy_wheel`：原版轮子的 prefab 变体，只改质量和贴图；在档案里存一个用它的装置再读回；移除模组后装置不搭建、文件不变。
  4. 关卡 `slice:test_ground`（授予 `slice:heavy_wheel`）和一个原版关卡的覆盖；从原版复制来的旧装置存档在档案里照常搭建。
  5. I6 之后：一个 Harmony 前置/后置补丁、一个事件处理器、一个服务替换，在发行格式（签名）的 macOS 播放器里验证，用 `modding.md` 的验收清单（前置、后置、转译器、两模组同一方法的优先级、预热后的调用、易被内联的调用方）。
- **独立 SDK 模板工程**推迟到公开开放模组（`modding.md` 里程碑 10）：那时从工作区导出打包菜单、`RiseAndSwine.Modding` 引用程序集和剥离过方法体的 `RiseAndSwine.Game` 引用程序集（需要 I4 的程序集拆分），并由 CI 打包 `slice`。

### 代码放在哪里

- 不依赖游戏的部分（清单模型与解析、版本范围、解析与排序、模组目录扫描、档案文件读写）放新 asmdef `RiseAndSwine.ModLoader`（`Assets/Scripts/ModLoader/`），只引用 `RiseAndSwine.Modding` 和 Newtonsoft，`Assembly-CSharp` 自动引用它。可以只用 EditMode 测试覆盖。
- 和游戏连接的部分（`AfterAssembliesLoaded` 钩子、`WPFPrefs`、`Localizer` 注册入口、注册表接入、模组界面）在 I4 拆出 `RiseAndSwine.Game` 之前留在游戏代码里，按 [目录与 namespace](2026-12-04-folders-and-namespaces.md) 的布局放；拆分时随游戏代码一起移动，`modding.md` 的 `RiseAndSwine.ModLoader` 到那时再吸收它们。

### PR 顺序

所有 C# PR 都在 namespace 机械提交合并之后开始，不与它同时在飞（同 I2）。验证用语同 [I2 资源 ID](2026-12-05-resource-ids.md)：**严格回放**、**本机检查**（`tools/ci/local-unity-check.sh <pr>`）。

| 步 | 内容 | 依赖 | 验证 | 规模 |
|---|---|---|---|---|
| **现在可做（IL2CPP 主线）** | | | | |
| L1 清单与解析 | `RiseAndSwine.ModLoader`：清单格式 1、版本范围、解析与排序（含停用原因）、目录扫描与路径限制 | 无 | EditMode 夹具：每类错误各一个（坏 ID、`rs`、文件夹名不符、超长、超深、`..`、符号链接、缺依赖、版本不符、环、`loadAfter` 不在场、`format` 过新、IL2CPP 下的代码模组及其依赖者），排序结果与枚举顺序无关 | S–M |
| L2 档案 | `WPFPrefs.SaveRoot`、档案覆盖、`AfterAssembliesLoaded` 决定、`-rs-vanilla`、回放/测试/SimHost 强制原版、崩溃标记、新建档案（空白/复制）；namecheck 规则扩展 | L1 | 严格回放与基线完全一致；PlayMode：没有 `active.json` 时一次完整会话后存档根目录的文件列表和哈希不变、没有新建 `mods/` 或 `profiles/`；档案会话前后原版三类文件逐字节相同；回放夹具在有 `active.json` 时仍用原版；SaveCompat 通过 | M |
| L3 模组界面 | 设置面板里的模组页、版本号标签、IL2CPP 与 Web 的提示、8 种语言文本 | L2 | 本机检查；Editor 截图；模拟 IL2CPP 开关下的提示截图 | M |
| L4 本地化表 | `Localizer` 注册入口、新键与覆盖、回退、冲突警告；`slice` 第 1–2 步和模组工作区的打包菜单 | L2（可与 L3 同批合并，免得界面先上线却没有可加载的内容） | PlayMode：`slice` 加载后新键和覆盖生效，原版会话不受影响；`tools/check.py` 的 `assetBundleName` 检查 | M |
| L5 零件 | 资源包加载、目录资产、丢失脚本检查、零件注册与随机池规则、档案里的模组零件存档键和装置 `part` 属性；`slice` 第 3 步 | L4、I2-6、I3 的 `PartDefinition` | PlayMode：装置存取、移除模组后不搭建也不改文件；**装了 `slice` 但不用其内容**时，试点关卡的严格回放与原版会话哈希相同；抽奖黄金样本在同样条件下不变 | M–L |
| L6 关卡、章节与覆盖 | 关卡和章节注册、`Registry.Override` 与冲突；`slice` 第 4 步 | L5、I3 全量转换与烘焙关卡进资源包 | PlayMode 走完 `slice:test_ground`；被覆盖的原版关卡在原版会话里哈希不变 | M–L |
| L7 移动端文件入口（可选） | iOS 文件共享、Android 外部目录 | L5 | iOS 未签名包手动验证（维护者）、Android 每晚构建 | S |
| **等 I6** | | | | |
| C1 代码模组加载 | `Assembly.LoadFrom`、`IMod` 生命周期、`ModContext`、`ctx.Storage`、信任提示与哈希 | I6 选定桌面 JIT 后端、I4 的 `IMod`/`ModContext` | 在 JIT 播放器上跑 PlayMode；IL2CPP 播放器上仍只有提示 | M |
| C2 Harmony | `ctx.Harmony`、`0Harmony` 只进 JIT 播放器 | C1，#201/#264 的 Harmony 探针在目标后端通过 | `slice` 第 5 步在发行格式的 macOS 播放器（CI runner）里通过 | M |
| C3 SDK 模板导出 | 引用程序集、模板工程、CI 打包 `slice` | I4 程序集拆分、公开开放模组 | CI 打包并加载 | M |

## 其他笔记的审计

- [可模组化架构](2026-11-29-modding-architecture.md)：部分重叠。它持有阶段 I 的整体方向，本篇细化 I5，并在两处改变它（数据模组先于代码模组、`Settings.xml` 跟档案走）。两篇互链，本篇不取代它。
- [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)：部分重叠。本篇以它的结论划分"现在做"与"等 I6"；它的待定问题 1 改变的只是 C1–C3 的开始时间，不改变加载器设计。
- [I2 资源 ID](2026-12-05-resource-ids.md)：部分重叠。它推给 I5 的三项（装置 `part` 属性、模组档案的零件存档键、`Registry.Override`）在本篇的"模组档案"和 L5/L6 里落地；两篇互链。
- [改名与存档目录](../../implemented/feature/2026-11-30-product-name-and-save-folder.md)：相关但不重叠。它定下 macOS 存档目录取 bundle id 目录，本篇的 `SaveRoot` 就是那个目录。
- [目录与 namespace](2026-12-04-folders-and-namespaces.md)：相关。决定新代码放哪里，本篇遵循它。
- 其余命中 `mod`/`IL2CPP` 的笔记（回放、动画、烘焙）与加载器无关。

## 落地时要同步的文档

L1 合并时同步 `docs/architecture/modding.md` 的 I5 节与里程碑 7、8：

- 模组目录只有 `<root>/mods/`，没有可执行文件旁的 `Mods/`；文件夹名必须等于 `id`。
- 清单加 `format`，`game` 改为可选，`bundles` 按 `bundles/<BuildTarget>/` 分平台，写明四种版本范围写法。
- `Settings.xml` 跟着档案走；档案不能加载时本次会话按原版启动；崩溃标记不弹界面，直接按原版启动。
- 档案在 `AfterAssembliesLoaded` 决定，不是 `BeforeSceneLoad`。
- "Data mods on IL2CPP" 一节：数据模组是 6.7 期间唯一交付的模组，先于代码模组；I6 节的"桌面换 Mono"已由 [桌面脚本后端](2026-12-05-desktop-scripting-backend.md) 改写。
- 不做手动排序；SDK 先是仓库内的模组工作区，模板工程在里程碑 10 导出。

## Alternatives considered

- **模组与原版共用一份存档，按模组 ID 给键加前缀** — 最强理由：不用切换档案，原版进度在模组会话里直接可用，也不需要"从原版复制"。否掉：模组零件会写进装置文件，模组章节会写进 `CurrentEpisodeKey`，覆盖原版关卡后打出的星级会记在原版关卡的键上；原版再读这份存档就会遇到它不认识的零件和章节，而这是维护者唯一的真实存档。一个模组的 bug 就能弄坏它。
- **按启用的模组集合自动派生档案（集合的哈希作档案名）** — 最强理由：零界面，档案与模组永远一致，不存在"档案需要的模组不在了"。否掉：加或去掉一个只改文字的模组就换到一个空档案，进度"消失"；玩家没法在一条模组战役里中途加模组。
- **`Settings.xml` 在档案之间共享（`modding.md` 的写法）** — 最强理由：图形、音频、语言只设一次。否掉：今天的 `Settings.xml` 还存当前章节、上次用的零件和页码，模组 ID 会因此进入原版文件；按键拆成两个文件要给每个键归类，并在两个读写入口之间分流。新建档案时复制一次已经让设置从原版起步。若两边设置分叉真的造成困扰，再把设备设置拆出来。
- **启动时弹出档案选择界面** — 最强理由：每次启动都能临时选原版或模组，不用进设置再重启。否掉：档案必须在第一个场景之前定下，那时游戏的界面系统还没起来，要另写一套启动界面；代码模组反正要重启才生效；临时用原版启动已有 `-rs-vanilla`，崩溃后的回退也不需要提问。
- **6.7 期间就在 Editor 的 Mono 上实现代码模组加载和 Harmony** — 最强理由：Editor 每次进 Play 模式都重载脚本域，Harmony 在 Mono 上可用，能提前打磨 `IMod` 生命周期和 SDK 的代码模组路径。否掉：没有一个发行播放器能跑这段代码，主线上会长期挂着只在 Editor 里有效的路径；Editor 里的通过也证明不了发行播放器（`modding.md` 要求在签名的发行格式播放器里验收）；CoreCLR 上 Harmony 的两层失败还没解决，提前写的加载代码可能要按目标后端返工。
- **现在就建独立的 SDK 模板 Unity 工程（`modding.md` 的写法）** — 最强理由：模组作者不需要游戏源码，和 Minecraft 的 MDK 一样，CI 也能证明 SDK 没有腐烂。否掉：多一个工程就多一份十几 GB 的 `Library`、多占 CI 的 Unity 许可证时段；剥离方法体的 `Game` 引用程序集要等 I4 拆出 `RiseAndSwine.Game` 才能生成；唯一的模组作者现在就有完整仓库。仓库内的工作区本身就是模板将来要装的工具，公开开放模组时导出。
- **模组资源包依赖原版资源包，而不是复制原版资产** — 最强理由：模组更小，原版资产的修正自动传到模组里。否掉：要让模组构建时看到的原版包布局与发行的完全一致，原版任何一次重新打包都可能让模组的跨包引用悄悄失效；复制进去的模组是自包含的，坏了也只坏在自己身上。
- **模组界面里手动调整加载顺序（`modding.md` 决策表的"玩家可以重排"）** — 最强理由：两个模组覆盖同一内容时，玩家可以决定谁胜出。否掉：一个用户、模组也是自己写的，`loadAfter` 已经能表达顺序，排序结果只由清单决定也更容易复现；真出现两个装着的模组冲突时再加。
- **用 Addressables 或 JSON Schema 校验清单** — 最强理由：现成的目录、标签和校验工具。否掉：`modding.md` 原则 4 已否掉 Addressables（与注册表重复）；清单只有十来个字段，几十行显式校验能给出比通用 Schema 报错更具体的原因，也不多一个依赖。

## Acceptance criteria

1. **惰性**：没有 `profiles/active.json` 时，一次从启动到关卡再回主菜单的会话不在存档根目录下新建或修改任何加载器的文件（文件列表和哈希前后相同），不扫描 `mods/`；严格回放与加载器合并前的基线完全一致。
2. **回放与测试永远是原版**：存在 `active.json` 和已启用的模组时，严格回放、统计回放、SimHost 和 PlayMode 冒烟测试仍用原版存档和原版内容。
3. **原版存档不受影响**：一次档案会话（含新建"从原版复制"的档案、在档案里存装置和进度）前后，`<root>` 下的 `Progress.dat`、`Settings.xml`、`contraptions/` 逐字节相同。
4. **装了模组但不用其内容时手感不变**：档案里加载 `slice` 后，试点关卡的严格回放哈希和抽奖黄金样本与原版会话相同。
5. **IL2CPP 上的代码模组**：模组界面显示本地化提示，该模组及依赖它的模组不加载任何内容；档案启用了它时本次会话按原版启动并说明原因。macOS IL2CPP 发行播放器在 CI runner 上验证一次。
6. **解析**：L1 的每类错误都有对应夹具和具体原因；同一组清单在任何枚举顺序下得到相同的加载顺序。
7. **数据验证用模组**：`slice` 第 1–4 步在本机检查的 PlayMode 测试里通过，`slice` 由本机检查从源码打包，不提交构建产物。
8. **代码验证用模组**（等 I6）：`slice` 第 5 步在发行格式（签名）的桌面播放器里通过。
9. 每个 PR：`python3 -I tools/check.py` 输出 `All checks passed.`；改 C# 的 PR 推送前 `python3 -I tools/ci/compile-check.py` 输出 `no errors`。

## Risks

- **启动时点**：有代码在 `AfterAssembliesLoaded` 之前读 `PersistentDataPath`（静态构造函数、`SubsystemRegistration` 钩子），会拿到原版路径并打开原版文件。缓解：决定之前读取记错误，冒烟测试看日志；验收第 3 条的哈希对比兜底。
- **IL2CPP 引擎代码裁剪**：模组 prefab 用到原版从不使用的 Unity 组件时，播放器里没有这个类型。缓解：加载后的丢失脚本检查让模组整体停用并报出路径，而不是加载一半；SDK 文档写明数据模组只能用游戏内容已经用到的组件。
- **资源包与 Unity 版本绑定**：主线换到 7.0 后，6.7 打的模组包可能无法加载。缓解：`game` 范围；Unity 自己拒绝不兼容的包时，加载器把它的错误显示为模组停用原因；工作区里的模组源码可以重新打包。
- **数据模组也依赖内部组件的序列化字段**：`Game` 程序集里组件的字段改名（加 `[FormerlySerializedAs]` 也只对重新导入有效，对已打好的包未必）会让模组 prefab 丢值。缓解：开放模组之前名字已在阶段 H 定下；`game` 范围给作者兜底；公开开放后 `harmony-targets.txt` 一类的差异清单扩展到可序列化字段。
- **随机池与原版顺序**：遗漏一处"遍历全部零件"的随机或顺序逻辑，就会让装了模组的会话里原版关卡结果变化。缓解：验收第 4 条，模组内容默认不进随机池，I2 的三处旧顺序遍历只遍历原版。
- **`Settings.xml` 分叉**：档案和原版的设备设置会各走各的。接受；若造成困扰再拆设备设置（见 Alternatives）。
- **代码模组的时间表跟着 I6 走**：7.0 推迟或 CoreCLR 上 Harmony 仍不通过，C1–C3 随之推迟；数据模组不受影响。若维护者选择 6.7 Mono 提前交付，C1–C3 改在 Mono 播放器上做，设计不变。
- 回滚：L1–L4 不改任何原版落盘格式，单独 revert 即可；档案目录在 `<root>/profiles/`，删掉它就回到纯原版状态。

需要维护者拍板：

1. 数据模组先于代码模组、6.7 期间只交付数据模组（推荐：是，跟随 #262）。
2. `Settings.xml` 跟着档案走、新建档案时复制一次（推荐：是）。
3. SDK 先做仓库内的模组工作区，独立模板工程在公开开放模组时导出（推荐：是）。
4. 不做手动排序界面，顺序只由清单决定（推荐：是）。
