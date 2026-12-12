# Agent Note: I5 模组加载器：发现、清单、加载顺序、模组档案与验证用模组

Status: proposed

## Problem

[可模组化架构](2026-11-29-modding-architecture.md)（`docs/architecture/modding.md` 的 I5 节）定下了加载器的方向：`mod.json` 清单、按依赖拓扑排序、独立的模组存档档案、UI Toolkit 的模组界面、SDK 模板工程。那份设计写于两件事之前：

- [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)（#262 已合并为 proposed）改成 **6.7 期间桌面发行版继续用 IL2CPP，代码模组以 7.0 CoreCLR 为目标**。`modding.md` 的"桌面先换 Mono、纯数据模组以后再说"因此倒了过来：6.7 期间所有发行平台都是 IL2CPP，能交付给玩家的只有数据模组。#264 的证据也说明代码模组还没有可用的后端：6.7 实验 CoreCLR 上 Harmony 先因裁剪掉 `OperatingSystem.get_Platform` 失败，保留 CoreLib 后又在 `HarmonySharedState..cctor` 抛 `NullReferenceException`。后来查清第二个故障是 Harmony 用 Cecil 生成的共享状态程序集引用了播放器没带的 `mscorlib 4.0.0.0` 门面：保留 CoreLib、经 `AppDomain.AssemblyResolve` 解析门面之后，6.7 与 7.0 的 CoreCLR 探针播放器四个用例全过，临时签名不需要 `allow-jit`（[Unity 7.0 主线](2026-12-05-unity7-mainline.md) 的 Harmony 一节）。加载器要把这两步做进去。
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
- `PlayerPrefs` 只存 `HatchManager.InstallIdKey`（`hatch_install_id`，安装 ID，不是进度），但这个存储是整个安装共享的，不在存档目录里：`HatchManager.InitPlayer`（`HatchManager.cs:96-105`）不论在线还是离线，没有这个键就生成一个并 `PlayerPrefs.Save()`；作弊菜单的 "Clear PlayerPrefs"（`CheatsUtility.cs:625-628`）调 `PlayerPrefs.DeleteAll()`；截图工具写固定值或清空（`ScreenshotCapture.cs:155,3024`）。键丢了，下一次原版启动就换成一个新的访客 ID。
- **打开存档本身就会写存档目录。** `GameProgress.Awake` 调 `ChangePlayer(string.Empty)`，首次设置玩家时立即 `GameProgress.Save()`（`GameProgress.cs:19-28,91-105`）；`SettingsData.Save` 经 `TransactionalFileWrite` 用 `File.Replace` 把旧文件轮换成 `.bak`（`SettingsData.cs:309-327`）。读取时主文件坏了依次退到 `.bak`、`.bak2`（`:164-198`）。所以只要游戏以某个目录启动，那个目录的主文件和备份就会变。
- **自动化在进入 Play 模式之后才换存档目录。** 严格和统计回放在 `EnterPlayMode` 之后才调 `PhysicsReplay.BeginBatch`（`PhysicsReplayTests.cs:331-340`），Editor 里的 SimHost 同样在之后调 `BeginSimHost`，PlayMode 冒烟在测试体里设 `TestProfilePath`（`PlayModeSmokeTests.cs:31-36`）；启动钩子运行时这些属性都还是空的。独立播放器的 SimHost 和截图工具带命令行开关（`-rs-sim-port`、`-rs-capture`），启动时就能读到。
- Windows CI 播放器用 Mono（`WindowsPlayerBuild.cs:13`），所以"不是 IL2CPP"不等于"带了代码模组加载器"。
- iOS 导出已经带 `UIFileSharingEnabled` 和 `LSSupportsOpeningDocumentsInPlace`（`IosReleaseBuild.cs:115-118`），存档所在的 Documents 在"文件" app 里可见。
- `SettingsData` 把键写在 XML 属性里（`SettingsData.cs:138-142`），键里可以有冒号；不认识的键原样读回、原样写出。
- `Assets/Scripts/Modding/` 现在只有动画播放组件（`RiseAndSwine.Modding` asmdef，无引用）；游戏代码仍在 `Assembly-CSharp`，asmdef 不能反向引用它，I4 的程序集拆分还没做。
- 早于第一个场景的钩子有九个 `BeforeSceneLoad`；`SubsystemRegistration` 阶段是各类型的静态状态重置（只写回初始值，见[不重载脚本域也能进 Play 模式](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)）；同一阶段内的先后不固定。
- 原版资源包按 `BuildTarget` 名放在 `Library/AssetBundles/<target>/`（`CreateAssetBundles.cs:15`），运行时从 `StreamingAssets/AssetBundles/` 读（`Bundle.cs:94`）。`CreateAssetBundles.Build` 调 `BuildPipeline.BuildAssetBundles(outputDirectory, options, target)`，会把**所有**标了包名的资源打进去。
- 正式支持的语言是 8 个：`en-EN`、`fr-FR`、`it-IT`、`de-DE`、`es-ES`、`zh-CN`、`zh-TW`、`ja-JP`（`Localizer.SupportedLocaleIds()`）。

## Proposal

### 结论

1. **先做数据模组，代码模组等 I6。** 发现、清单、排序、模组档案、模组界面、IL2CPP 上的代码模组提示和数据内容（本地化、零件、关卡）全部在当前 IL2CPP 主线上做；程序集加载、`Mod` 生命周期、Harmony 和信任提示等桌面 JIT 后端定下来再做。没有一个发行播放器能跑的代码路径就是死代码，不先写进主线。
2. **模组档案就是 `WPFPrefs.PersistentDataPath` 的又一个覆盖。** 启动时在任何存档打开之前决定本次会话用原版还是某个档案；档案目录里有自己的 `Progress.dat`、`Settings.xml` 和 `contraptions/`。`Settings.xml` 也分开（与 `modding.md` 不同，理由见"模组档案"）。
3. **模组会话失败也不回退到原版存档。** `active.json` 存在时，原版目录只在维护者明确选择原版时打开（命令行 `-rs-vanilla`，或在模组界面关掉模组后重启）；模组加载失败的会话用一个临时目录启动，原版和档案的文件都不打开。
4. **加载器在原版会话里是惰性的。** 判据只有一个文件：存档根目录下的 `profiles/active.json` 不存在，就什么都不做，连 `mods/` 都不扫描（模组界面打开时才扫描）。
5. **自动化永远是原版，而且在发现模组之前就定下来。** Editor 默认不加载模组，只有进入 Play 模式之前显式设置的开关才加载；播放器认命令行开关。回放、SimHost、冒烟和截图因此不依赖它们进入 Play 模式之后才设置的临时目录。
6. **安装 ID 只有原版会话写 `PlayerPrefs`。** 档案有自己的 ID，自动化用内存里的 ID。
7. **SDK 先放在本仓库里**：`Assets/Mods/<id>/` 下的模组源码加一个 Editor 打包菜单，验证用模组也在这里，本机 Unity 检查打包并加载它。独立的 SDK 模板工程推迟到公开开放模组时，从这套工具导出。
8. **顺序由清单决定，不做手动排序界面。** 覆盖冲突按加载顺序后者胜并警告。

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
  profiles/<name>/profile.json                   档案记录：启用的模组和上次的版本、创建方式、安装 ID
  profiles/.blocked/                             被拦下的会话用的临时存档，每次被拦下的启动先清空
  profiles/<name>/Progress.dat, Settings.xml, contraptions/
  profiles/<name>/loading.marker                 启动标记，到达主菜单后删除
```

- 只有一个模组目录。`modding.md` 里"可执行文件旁的 `Mods/`"不做：macOS 上那是 `.app` 里面或旁边，往包里写文件会破坏签名，一个用户也不需要便携安装。
- 新增 `WPFPrefs.SaveRoot`（今天 `PersistentDataPath` 的值），`PersistentDataPath` 变成"回放和测试覆盖 → 本次会话的目录（原版会话是 `SaveRoot`，档案会话是档案目录，被拦下的会话是 `profiles/.blocked/`）"。namecheck 的现有规则扩展为：只有 `WPFPrefs` 和加载器读 `SaveRoot`，其余游戏代码只用 `PersistentDataPath`。回放、测试、SimHost 的覆盖排在档案之前，所以它们永远看不到档案目录。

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
| `api` | 是 | 对 `RiseAndSwine.Modding` API 版本的范围。0.x 期间遵循 [I4 公开模组 API](2026-12-06-modding-public-api.md) 的规则：次版本号表示破坏性改动、修订号表示新增，`^0.3.0` 等价于 `>=0.3.0 <0.4.0`（1.0 起按主版本号） |
| `game` | 否 | 对游戏版本（`Application.version`）的范围。数据模组的 prefab 引用的是 `Game` 程序集里的组件类型，它们的序列化字段不在 API 的 SemVer 保证内，所以给作者一个可选的上限 |
| `dependencies` | 否 | `id → 版本范围`；缺失或版本不符都让本模组停用 |
| `loadAfter` | 否 | 软顺序：列出的模组存在时排在它们后面，不存在时忽略 |
| `bundles` | 否 | 单个路径段命名的资源包基名（不含路径分隔符）；实际文件是 `bundles/<当前 BuildTarget>/<基名>`，当前平台缺任何一个包，模组停用并说明缺哪个平台 |
| `assemblies` | 否 | 相对路径的 `.dll` 列表；非空即是**代码模组** |

- 版本范围只支持四种写法：`1.2.0`（精确）、`^1.2.0`、`>=1.2.0`、`>=1.2.0 <2.0.0`。自己写几十行解析，不引入 npm 风格的 SemVer 库，也不写 JSON Schema（`modding.md` 原则 4）。
- 用工程里已有的 Newtonsoft 读成 `JObject` 再逐字段校验：文件必须为合法 UTF-8（接受可选 UTF-8 BOM，拒绝 UTF-16 或无效字节序列），最大 64 KiB，嵌套最深 8 层；不认识的字段记警告不报错，让新版清单在旧游戏上仍能报出清楚的错误；类型不对、缺必填字段、自引用 `dependencies`/`loadAfter`、多余的 `..`、绝对路径都是错误。
- 路径（`bundles`、`assemblies`、本地化文件）按跨平台（含 Windows 非法字符与保留设备名）与单段/相对路径规则校验，解析后必须仍在 `mods/<id>/` 里；任何一级是符号链接就拒绝。
  - **TOCTOU 再校验**：L1 在发现与解析阶段先校验路径；真正打开文件前**必须**再次对最终路径执行 `ModPathSafety.TryResolveInsideMod`，防止发现与加载之间发生目录替换。L4 的本地化表已做到（`ModLocalizationLoader` 对 `localization/` 和每个表文件打开前各解析一次）；L5 的 `AssetBundle` 加载和 C1 的 `Assembly.LoadFrom` 仍待做。
  - **符号链接真机检查（TODO 顺延至 L4/C2 发行播放器阶段）**：目前通过 `FileAttributes.ReparsePoint` 检测符号链接，已在 Editor / MonoBleedingEdge 下测通；因 L2 尚未构建或启动 macOS/Windows IL2CPP 发行格式播放器，真机运行时 `ReparsePoint` 的确认顺延至后续拥有发行格式播放器实机验证的步骤（L4 资源包打包实机阶段，或 C2 macOS 发行播放器验收阶段）一并完成。
- 目录里有 `.dll` 但 `assemblies` 为空也按代码模组处理（避免把代码模组误当数据模组加载一半）。
- 加载器读到的每个错误（包括缺少 `mod.json` 的子目录；解析/扫描错误按文件夹名归因而不与同 ID 合法模组冲突）都写进日志（带模组 ID 或文件夹名），也显示在模组界面上；没有静默跳过。

### 解析与加载顺序

1. 扫描 `mods/*/mod.json`，逐个解析和校验。
2. 决定可加载集合：档案启用的模组，去掉解析失败、`format` 或 `api`/`game` 不符、缺当前平台包的；当前播放器不能加载代码（见下）时去掉代码模组；然后反复去掉依赖不满足的模组，直到不再变化。每个被去掉的模组记下第一个原因（"依赖 `otherlib` 已停用：需要代码模组支持"）。
3. 拓扑排序：边来自 `dependencies` 和在场的 `loadAfter`。环上的模组全部停用。同层按 `id` 的序数比较排序，所以结果只由清单决定，与文件系统枚举顺序无关。
4. 按这个顺序加载内容（见"数据模组"）。

"当前播放器能不能加载代码"不从脚本后端推断：Windows CI 播放器已经是 Mono，用 `ENABLE_IL2CPP` 判断会让它在 C1 存在之前就把代码模组当成可加载，结果只加载了它的资源包、也不显示提示。改为一个显式能力 `ModLoaderCapabilities.CodeMods`：C1 之前在所有播放器和 Editor 里都是 `false`；C1 合并后，只有构建脚本给通过 C2 验收的桌面播放器加上脚本符号 `RS_CODE_MODS` 时才为 `true`。EditMode 测试通过一个内部开关模拟两种情况。

### 模组档案

- **会话种类**在 `RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)` 里决定，早于所有现有的 `BeforeSceneLoad` 钩子、第一个场景和模组发现，只用那时已经存在的信息（见下一节"哪些会话可以加载模组"）。四种：原版、自动化（也是原版，但安装 ID 不落盘）、档案、被拦下。
- **原版会话**：`profiles/active.json` 不存在或命令行有 `-rs-vanilla`。加载器到此为止，`PersistentDataPath` 立即定为 `SaveRoot`。
- **档案会话分两个阶段加载，存档目录在两阶段之后才定。**
  1. 只读检查：读 `profile.json`，按上一节解析；打开每个启用模组的资源包、读目录资产、做丢失脚本检查、解析本地化表；检查每个 ID 合法、不与原版或其他模组重复（显式覆盖除外）。这一阶段不改任何注册表，也不写任何文件。
  2. 发布：按加载顺序把内容交给注册表和 `Localizer`。第 1 阶段已经排除了会让第 2 阶段失败的输入；零件的注册要等 I2 建好原版零件注册表的那一刻（它需要 `GameData`），紧接在原版之后，资源包则在第 1 阶段就已打开并校验。
  - 第 1 阶段全部通过、崩溃标记不在，存档目录才定为档案目录，然后写 `loading.marker`。
  - 存档目录定下之前读 `PersistentDataPath` 的代码记一条错误并得到 `profiles/.blocked/`，所以过早的读者既碰不到原版也碰不到档案。
- **被拦下的会话**：档案启用的任何模组在第 1 阶段不合格、档案里的 `format` 过新、或启动时 `loading.marker` 还在（上次带模组启动没有到达主菜单）。不发布任何模组内容；存档目录是 `profiles/.blocked/`（先清空），原版目录和档案目录都不打开，因此 `GameProgress` 启动时的 `Save` 和 `.bak` 轮换只发生在这个临时目录里。游戏照常启动，主菜单出现后自动打开模组页，写明原因，提供"关掉模组并重启"（删除 `active.json`）和"再试一次"（删除崩溃标记后重启）。不自动以原版启动：那会让一次失败的模组启动改写原版的 `Progress.dat` 和它的 `.bak`。
- **到达主菜单之后的失败**（第 2 阶段里意外的异常、I6 之后代码模组的事件处理器或补丁抛异常）已经无法撤销，存档目录也已是档案目录：该模组本次会话停用，日志和模组界面带模组 ID，存档继续留在档案里。档案是模组故障的影响上限，原版目录不在其内。
- **新建档案**：在原版会话的模组界面里选"空白"或"从原版复制"。复制按文件原样拷贝，不经过 `SettingsData` 的读写，所以原版文件不会被保存或轮换：`Progress.dat`、`Progress_*.dat`、`Settings.xml` 各自连同 `.bak`、`.bak2`，以及整个 `contraptions/`。备份一起拷，是因为主文件损坏时 `SettingsData.Load` 靠它们恢复；只拷主文件，原版能恢复的进度在档案里会变成空白。两种方式都复制 `Settings.xml` 及其备份，让图形、音频和语言设置从原版起步。复制在主线程上同步进行，与 `GameProgress.Update` 的自动保存不会交错。
- **`Settings.xml` 跟着档案走。** `modding.md` 让设备设置共享，但今天的 `Settings.xml` 也存当前章节（`CurrentEpisodeKey`）、上次用的零件（`LastUsed_<零件>`）和页码；模组章节或模组零件一旦写进去，原版就会读到它不认识的章节或零件。按键拆分要给每个键归类、多一个文件；一个用户在两个档案里各调一次音量的代价更小。
- **档案里的模组 ID**（接 I2 推过来的两项）：
  - 存档键：原版零件仍用 `LegacyPartIds.SaveName(id)`，所以从原版复制来的进度照常可读；模组零件用完整 ID（`part_bigwheels:heavy_wheel`、`LastUsed_bigwheels:heavy_wheel`）。原版档案里永远没有注册过的模组零件，也就不会出现这种键。
  - 装置 XML：原版零件的单元照旧只写 `partType` 整数；模组零件的单元写 `part="bigwheels:heavy_wheel"`，`partType` 写 `0`（`Unknown`）。读取时有 `part` 就用它。
  - 装置里有未注册的零件（模组被移除或停用）：不搭建、不改文件，提示缺哪些零件，玩家可选择丢弃（`modding.md` 已定）。
- 档案里也加载不了的东西（某个键指向已停用模组的章节）按游戏今天对未知值的处理走，另外记一条错误日志；不为此写迁移。
- 版本号标签在档案会话里显示"modded"（数据模组和代码模组都算）。
- 联机在任何档案里都保持只读（阶段 C），模组会话影响不到别人。

### 安装 ID 与 `PlayerPrefs`

- `HatchManager` 不再直接读写 `PlayerPrefs`，改经一个按会话种类取值的 `InstallId`：
  - 原版会话：照旧读写 `PlayerPrefs` 的 `hatch_install_id`，键名和值都不变。
  - 档案会话：ID 存在 `profile.json` 的 `installId`。"从原版复制"时复制原版的值（联机只读，用同一访客身份读排行榜不影响别人）；"空白"时生成新的。从不写 `PlayerPrefs`。
  - 自动化和被拦下的会话：每次启动在内存里生成，不落盘。
  - 今天 Editor 里的 PlayMode 冒烟只换了存档目录、跳过联网登录（`PlayModeSmokeTestSupport.cs:41-55`），`HatchManager` 的离线分支（`HatchManager.cs:86-105`）照样调 `InitPlayer`，把 `hatch_install_id` 写进 Editor 的 `PlayerPrefs`。这是现有行为，L2 随 Editor 自动化的判定（下一节）一起修掉。
- 作弊菜单的 "Clear PlayerPrefs" 只在原版会话里可用；其他会话里显示为禁用，说明它会删掉原版的安装 ID。
- 截图工具的固定 ID 和清空是它自己的行为，它运行时会话已被判为自动化（见下一节），不涉及档案。
- 检查：namecheck 加一条 Roslyn 规则，`UnityEngine.PlayerPrefs` 的成员只能在 `InstallId`、`CheatsUtility`（受上面的会话判断保护）和 `ScreenshotCapture` 里引用，自测用例在别处引用一次必须报错。

### 哪些会话可以加载模组

会话种类必须在发现模组之前定下，因此只用启动钩子运行时已经存在的信息：

- **播放器**：命令行有 `-rs-sim-port`（独立 SimHost）、`-rs-capture`（截图工具）或 `-rsReplaySession`（物理回放播放器） → 自动化；有 `-rs-vanilla` → 原版；否则看 `profiles/active.json`。（WebGL 播放器无独立模组文件系统，固定走 `ForceVanilla`，不探测磁盘。）
- **Editor**：不管 Editor 存档根下有没有 `active.json`，都不按它加载模组。会话种类由进入 Play 模式之前设置的 `SessionState` 键决定：
  - `RiseAndSwine.ModLoader.Automation`：自动化。由每个自动化入口在进入 Play 模式之前设置、结束后清除：严格和统计回放（`PhysicsReplayTests` 在 `yield return new EnterPlayMode()` 之前）、Editor 里的 SimHost、截图工具的 Editor 采集（`capture.py --editor`）、`WheelTeardownTests`，以及 PlayMode 冒烟和 `GoalAreaPlaybackTests`（Test Runner 自己进入 Play 模式，所以用在进入之前运行的 `IPrebuildSetup` 设置，`IPostBuildCleanup` 清除）。这样安装 ID 只在内存里，`BeginBatch`、`BeginSimHost` 或 `TestProfilePath` 生效之前会话就已经不是原版；`-rs-capture-offline` 也改走 `InstallId.SetAutomationOverride`，不再把固定 ID 写进 `PlayerPrefs`。
  - `RiseAndSwine.ModLoader.Root`：档案会话，用这个键给出的临时根目录代替 `SaveRoot`。设置它的只有 Editor 菜单 "Rise and Swine/Mods/Play With Mods…"（维护者手动试模组，退出 Play 模式即清除）和 L5 的"装了模组但不用其内容"对照测试。
  - 两个键都没有：原版会话，即维护者在 Editor 里手动进 Play 模式。
  - `SessionState` 跨域重载保留、Editor 退出时清空，不会意外留到下一次启动。漏设 `Automation` 的入口会被当成原版会话，所以下面的断言要逐个入口覆盖。
- **证明没有加载模组**：因程序集已用命名空间 `RiseAndSwine.ModLoader`，公开静态持有类命名为 `ModLoaderRuntime`（若类也叫 `ModLoader` 会在 `RiseAndSwine.*` 内被子命名空间遮蔽），对外暴露只读的 `ModLoaderRuntime.Session`（`ModSessionInfo`：会话种类、已发布模组 ID 列表等）。严格和统计回放把它写进 `Report.ModSession`，测试断言会话为 `Automation`、列表为空；SimHost 的启动日志及 `"hello"` 响应同样断言并附带 `modSession`；PlayMode 冒烟断言会话种类恰好是自动化、`PlayerPrefs` 里没有新写的 `hatch_install_id`。L5 的对照测试反过来断言会话是档案且列表里有 `slice`，避免把两次原版运行当成对照。

### 数据模组（当前 IL2CPP 主线可做）

数据模组的全部内容都是资产和文本，只用游戏里已有的组件类型，所以 IL2CPP 播放器能加载。按依赖从少到多：

| 内容 | 文件 | 进入哪里 | 依赖 |
|---|---|---|---|
| 本地化表 | `localization/<locale>.json`，扁平的 `键 → 文本` | `Localizer`：带本模组前缀的键（`bigwheels:part.heavy_wheel`）是新键；不带前缀的键必须是已有的原版键，算覆盖（翻译模组就是这样做的）；既不是原版键也不带本模组前缀是错误。新键没给的语言回退到模组自己的 `en-EN`；覆盖只在模组给出的语言里生效 | **L4 已实现**，规则见下 |
| 零件 | 资源包里的目录资产，列出 `PartDefinition` 和它们的 prefab | `Registry<PartDefinition>`，排在全部原版零件之后 | I2-4 到 I2-6（`ResourceId`、注册表、调用点迁移）、I3 的 `PartDefinition` 资产类型 |
| 关卡与章节 | 资源包里的 `LevelDefinition`、`EpisodeDefinition` 和烘焙关卡 prefab | 关卡与章节注册表 | I3 全量转换完成、烘焙关卡进资源包 |
| 覆盖原版内容 | 目录资产里显式声明的覆盖项 | `Registry.Override`；两个模组覆盖同一 ID 时后加载者胜并在模组界面警告 | 同上 |

本地化表的规则（L4，`ModLocalizationLoader`、`ModLocalizationOverlay`，游戏侧 `ModContentStages`、`ModLocalization`）：

- 文件只能是 `localization/<locale>.json`，`<locale>` 是游戏的 8 种语言之一（`Localizer.SupportedLocaleIds()`，按序数比较大小写）；`localization/` 里的子目录、别的扩展名、不认识的语言都是错误。没有 `localization/` 的模组得到空表。
- 每个文件不超过 1 MiB，严格 UTF-8（可带 BOM），根是对象，值只能是非空字符串，重复的键是错误。键要么是原版的 `text_id`（大小写敏感），要么是 `<本模组 id>:<名字>`，名字 1–128 个字符，只用字母、数字、`_`、`.`、`-`；带别的前缀（包括 `rs:`）是错误。
- 新键必须出现在模组的 `en-EN.json` 里：没给的语言回退到它，否则那个语言会显示原始键名。覆盖原版文本**不**回退：模组只覆盖了英文时，法文仍是原版法文，不会被换成模组的英文。所以只做翻译的模组可以没有 `en-EN.json`。
- 覆盖原版文本时守住格式占位符：游戏把一些原版文本交给 `string.Format`（例如 `RefreshLocalizer` 的倒计时），而用哪些文本是由 prefab 里的文字决定的，代码里查不全。所以凡是本身是合法 .NET 复合格式串的原版文本（按同一语言取，缺这个语言时取游戏回退到的 `en-EN`）都当格式串看：覆盖它的文本也必须是合法格式串（字面大括号写成 `{{`、`}}`），用到的参数下标集合与原版完全相同，否则这张表不合格、会话被拦下。本身不合法的原版文本不可能被 `string.Format` 用，覆盖不受限。代价：给一句只用来显示的原版文本写字面大括号要写成 `{{`，会原样显示两个；原版里没有这种文本需要写大括号的。解析器（`ModCompositeFormat`）比 .NET 更严：格式段里不允许出现大括号，所以它接受的 .NET 一定接受。
- 两个模组在同一语言里覆盖同一个原版键：后加载者胜，发布时记一条警告（带模组 ID）。新键不会冲突，因为前缀就是模组 ID。
- 第 1 阶段读出并校验每个启用模组的表（这是档案会话里唯一读原版 `localization_data` 的额外一次，且只在有模组覆盖原版键时才读）；任何一个表不合格，会话被拦下，原因写明模组、文件和键。第 2 阶段按加载顺序发布到 `ModLocalization`。
- `Localizer.PopulateTranslations` 在原版文本之后叠上 `ModLocalization.Published`（当前语言一次，首次建英文表时 `en-EN` 一次）；覆盖沿用原版条目的 `character_size`、`line_spacing` 系数。原版和自动化会话从不发布，`Published` 是 `null`，翻译表与原来逐项相同。

规则：

- 资源包在第 1 阶段（第一个场景之前）同步打开并校验，按加载顺序；内容在第 2 阶段注册（见"模组档案"）。
- 加载后检查每个注册的 prefab 及其子物体有没有丢失的脚本（`GetComponents<Component>()` 里的 null）。IL2CPP 的引擎代码裁剪可能去掉原版从不使用的 Unity 组件，模组 prefab 用到它就会丢；发现任何丢失的脚本，这次会话被拦下，模组页报出模组和 prefab 路径。
- 模组资源包**自带**它引用的原版资产（打包时复制进去），不依赖原版资源包的布局。代价是模组更大、原版资产的修正不会传到模组里；好处是原版重新打包不会悄悄弄坏模组。
- 模组内容不进入原版的随机池（宝箱、预设奖励、国王最爱等），除非定义上显式声明；否则一装模组，原版关卡里的随机结果就会变。I2 要求的三处"按旧枚举数值顺序遍历"只遍历原版零件。
- 原版之后注册、原版顺序不变：这样"装了模组但不用模组内容"的会话里，原版关卡的物理和随机序列与原版会话相同（见验收第 4 条）。
- 平台：桌面三平台一起做。iOS 和 Android 上加载器同样能读数据模组，按 GOAL §5 第 3 条"数据 mod 以后再考虑"排在桌面验证之后（L7）。iOS 已有文件共享键，`Documents/mods/` 在"文件" app 里可见，L7 在 iOS 上只需验证和写说明；Android 用应用的外部文件目录。
- **Web** 没有玩家能放文件的模组目录，也没有任何接收 `mod.json` 的入口（上传、拖放都不做）；加载器在 `UNITY_WEBGL` 下编译为只有原版会话。模组页显示专门的本地化文字"网页版不能安装模组（数据模组和代码模组都不行）"，而不是通用的"不支持"。以后若给 Web 加任何接收清单的入口，那个入口必须先显示这条拒绝。

### 代码模组（等 I6）

- `ModLoaderCapabilities.CodeMods` 为 `false` 的播放器（C1 之前是全部播放器，之后是 IL2CPP 播放器和没有通过 C2 验收的播放器）发现代码模组时：不加载它的任何部分（资源包多半依赖它的代码），依赖它的模组一并停用；模组界面在该模组上显示本地化的"此版本不能加载代码模组"；在原版会话的模组界面里不能勾选它；当前档案启用了它时，这次会话被拦下并说明原因。
- 桌面 JIT 后端定下来之后（7.0 CoreCLR；若维护者按 #262 的待定问题 1 选择 6.7 Mono 提前交付，同样适用）：
  - 用 `Assembly.LoadFrom` 按加载顺序加载 `assemblies`（Mono 和 .NET 都支持），模组之间的程序集引用由 `AppDomain.AssemblyResolve` 映射到已加载的模组程序集；不卸载，启用、停用、更新都在重启后生效。
  - 入口是程序集里唯一一个非抽象的 `Mod` 子类（[I4 公开模组 API](2026-12-06-modding-public-api.md) 的抽象类，不是接口 `IMod`：往抽象类加带空实现的虚方法不破坏已有模组）。第一个场景之前只加载程序集、找出并校验这个类型；`OnRegister(ModContext)` 注册内容 → 注册表冻结 → `OnLoaded(ModContext)` 订阅事件，这几步在 I4 的服务就绪点 S（`SingletonSpawner.Initialize` 实例化完全部公共单例）按加载顺序同步运行，早于第一个关卡。
  - `ModContext` 没有 Harmony 属性：`RiseAndSwine.Modding` 要进所有 IL2CPP 播放器，不能引用只进 JIT 播放器的 `0Harmony`。要打补丁的模组自己 `new Harmony(ctx.Id)`，加载器只保证 `0Harmony` 能加载。
  - 程序集加载或类型校验失败：仍在第一个场景之前，存档目录还没定，这次会话被拦下。`OnRegister`、`OnLoaded` 或之后抛异常：按"模组档案"里"到达主菜单之后的失败"处理，该模组停用，档案是影响上限。
  - `ComponentHelper.GetComponentTypeByName` 在第一次使用时缓存程序集列表，曾要求代码模组在第一个场景前加载完；它和 `ObjectDeserializer` 已在 I3 第 (d) 步一起删掉（[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)），这条约束已消失。
  - 每个模组的私有数据放在 `profiles/<name>/modsave/<id>/`，经 `ctx.DataDirectory` 只给路径，模组自己读写，不另设存储接口。
  - 第一次启用代码模组时提示它拥有游戏的全部权限（文件、网络），写明模组名和版本；程序集哈希变化时再问一次（哈希记在 `profile.json`）。不做沙箱、签名或证书。
  - `0Harmony`（MIT）只进桌面 JIT 播放器，不进 IL2CPP 播放器；在那之前不加入仓库。

### 模组界面

- UI Toolkit，作为设置面板里的一页（与 `DesktopSettingsPanel` 同一套主题），所有平台都有入口。
- 内容：当前会话是原版还是哪个档案；已安装模组的名字、ID、版本、数据/代码、状态（启用、停用、出错、本平台不支持）和第一个原因；覆盖冲突；档案的创建方式；新建档案（空白/从原版复制）；勾选模组、切换"带模组启动"；"重启后生效"的提示；桌面上打开模组目录。
- 所有玩家可见的文字进本地化，8 种语言齐全。截图用 `tools/screenshots/capture.py --editor` 检查。

L3 落地时的做法（`ModsPage`、`ModsPageModel` 在 `RiseAndSwine.ModLoader`，界面 `ModsSection` 在游戏的 `Menus` 下）：

- "一页"做成 `DesktopSettingsPanel` 滚动列表里的"模组"一节，放在"通用"之后，和其他节同一套控件；`DesktopSettingsPanel.OpenMods()` 打开面板并滚到这一节。面板只在真正打开时才读磁盘：游戏自己的设置弹窗出现时面板也会构建（为了底部的入口按钮），那时这一节只放标题，原版会话因此不会在玩家没看模组页时扫描 `mods/`。
- 被拦下的会话：第一次到主菜单时（`MainMenu.Start` → `DesktopSettingsPanel.ShowModsIfBlocked`，每次运行一次）自动打开到模组页，显示本地化的说明和加载器给出的原文原因（文件、键、模组 ID，不翻译），提供"关掉模组"（删除 `active.json`）和上次崩溃时的"再试一次"（删除 `loading.marker`）。游戏不能可靠地自己重新启动，所以"重启"做成提示"重启游戏后生效"，桌面上另给一个"退出游戏"按钮；移动端只有提示。
- 档案：界面只管一个档案 `modded`（一个玩家用不到多个）。还没有档案时，"新建模组档案"一行选"复制我的进度"（默认）或"从头开始"，第一次打开"加载模组"开关时按它创建并设为活动档案；打开开关也算玩家明确的"再试一次"，会顺带删掉档案里残留的 `loading.marker`（否则被拦下后点"关掉模组"、以后再打开时，下一次启动又会因为旧的崩溃标记被拦下）；关掉开关只删 `active.json`，档案和它的存档都留着。每个模组一行开关，写进 `profile.json` 的 `enabledMods`（`ModProfileStore.SetEnabledMods`，排序去重，加载顺序仍只由清单决定）。本平台加载不了的代码模组和坏模组没有开关，除非它已被勾选，好让玩家取消。
- 什么时候提示重启：被拦下的会话一律提示；否则下一次启动是否带模组、或带的模组集合与本次已发布的不同时提示。
- 自动化会话（回放、截图、测试）的模组页只显示一句固定说明，不读任何存档根，截图因此不随机器上装了什么模组而变。Web 上只显示专门的一句"网页版不能安装模组（数据模组和代码模组都不行）"。
- 版本号：游戏里唯一显示版本号的是调试菜单的标题，档案会话里在后面加 `modded`。
- 覆盖冲突暂时只进日志（L4 发布时带模组 ID 的警告），不在页面上列出；等第二个会覆盖原版文本的模组出现再加。
- 截图：`ScreenshotCapture` 在 `-rs-capture-mods` 下加三个目标 `mods/settings_profile`、`mods/settings_blocked`、`mods/settings_web`，用 `ModsSection.CaptureSample` 喂固定的模型（截图运行是自动化会话，不会真的加载模组），不进默认目标列表，也就不影响已有基线。

### SDK 与验证用模组

- **本仓库内的模组工作区**：`Assets/Mods/<id>/` 放模组源码（清单、资产、本地化表）。`ModWorkspaceBuilder`（`Assets/Editor/Mods/`，菜单 `Tools/Rise and Swine/Mods/Build Workspace Mods`）把它打包成加载器读的 `mods/<id>/` 布局，输出到 `Library/ModBuilds/<id>/`（不进 git）；测试调同一个 `Build(id, modsDirectory)` 打进临时存档根。L4 起它复制 `mod.json` 和 `localization/`，并用加载器自己的规则（`ModManifestParser`、`ModLocalizationLoader`，原版键表取自 `Localizer`）检查结果，打得出来的模组就是游戏会接受的模组；工作区里有它还不会打包的文件（以及声明了 `bundles` 或 `assemblies` 的清单）直接报错，不悄悄漏掉。它先在输出目录旁的临时目录里打包并检查，通过后才替换上一次的结果，失败时上一次的好结果留着。资源包用显式的 `AssetBundleBuild[]` 按平台打包，随 L5 加入。
- 模组资产**不**设置 AssetBundle 名，原版的 `CreateAssetBundles` 因而不会把它们打进原版资源包。检查放在 EditMode 测试 `ModWorkspaceTests` 里（经 `AssetImporter.GetAtPath` 读 `Assets/Mods` 下每个资产和文件夹的 `assetBundleName`），不在 `tools/check.py` 里：AGENTS.md 要求资产规则用 Unity 自己的 API 检查，本机检查在每个改动 Unity 文件的 PR 上都跑它。同一个测试类还用 `AssetDatabase.GetDependencies` 从构建场景、全部 `Resources` 资产和全部资源包出发查依赖，确认工作区资产不会被带进播放器，并拒绝工作区里的脚本、插件和 `Resources`/`StreamingAssets`/`Plugins`/`Editor` 文件夹。
- 验证用模组 `slice` 随内容类型逐步长大，每一步都由本机 Unity 检查打包并在 PlayMode 测试里从临时存档根加载：
  1. 空模组和只含一个 `.dll` 文件的"代码模组"：发现、排序、档案切换、IL2CPP 提示。工作区里只放数据模组：`Assets/` 下的 `.dll` 会被 Unity 当成插件导入进游戏，所以"代码模组"夹具留在 L1/L2 的 EditMode 临时目录里。
  2. 本地化表：一个新键（`slice:greeting`，`en-EN` 和 `fr-FR`）、一个原版键的覆盖（`MI_LOADING`，只有 `en-EN`）。**L4 已实现**。
  3. 零件 `slice:heavy_wheel`：原版轮子的 prefab 变体，只改质量和贴图；在档案里存一个用它的装置再读回；移除模组后装置不搭建、文件不变。
  4. 关卡 `slice:test_ground`（授予 `slice:heavy_wheel`）和一个原版关卡的覆盖；从原版复制来的旧装置存档在档案里照常搭建。
  5. I6 之后：一个 Harmony 前置/后置补丁（模组自己 `new Harmony(ctx.Id)`）、一个事件处理器、一次服务查询加一个设置节（第一版 API 没有可替换的服务），在发行格式（签名）的 macOS 播放器里验证，用 `modding.md` 的验收清单（前置、后置、转译器、两模组同一方法的优先级、预热后的调用、易被内联的调用方）；中立性对照用 I4 A4 的 `noop` 模组走 JIT 测试档案。
- **独立 SDK 模板工程**推迟到公开开放模组（`modding.md` 里程碑 10）：那时从工作区导出打包菜单、`RiseAndSwine.Modding` 引用程序集和剥离过方法体的 `RiseAndSwine.Game` 引用程序集（需要 I4 的程序集拆分），并由 CI 打包 `slice`。

### 代码放在哪里

- 不依赖游戏的部分（清单模型与解析、版本范围、解析与排序、模组目录扫描、档案文件读写）放新 asmdef `RiseAndSwine.ModLoader`（`Assets/Scripts/ModLoader/`），只引用 `RiseAndSwine.Modding` 和 Newtonsoft，`Assembly-CSharp` 自动引用它。可以只用 EditMode 测试覆盖。
- 和游戏连接的部分（`AfterAssembliesLoaded` 钩子、`WPFPrefs`、`Localizer` 注册入口、注册表接入、模组界面）在 I4 拆出 `RiseAndSwine.Game` 之前留在游戏代码里，按 [目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md) 的布局放；拆分时随游戏代码一起移动，`modding.md` 的 `RiseAndSwine.ModLoader` 到那时再吸收它们。

### PR 顺序

所有 C# PR 都在 namespace 机械提交合并之后开始，不与它同时在飞（同 I2）。验证用语同 [I2 资源 ID](2026-12-05-resource-ids.md)：**严格回放**、**本机检查**（`tools/ci/local-unity-check.sh <pr>`）。

| 步 | 内容 | 依赖 | 验证 | 规模 |
|---|---|---|---|---|
| **现在可做（IL2CPP 主线）** | | | | |
| L1 清单与解析 | **已实现**：`RiseAndSwine.ModLoader`（`Assets/Scripts/ModLoader/`：`ModManifest`、`ModManifestParser`、`SemVer`、`VersionRange`、`ModPathSafety`、`ModDiscovery`、`ModResolver`、`ModLoaderCapabilities`、`ModDisableReasonKind`）及 `RiseAndSwine.ModLoaderTests`（`Assets/Tests/ModLoader/`）；`CodeMods` 默认 `false`（带 `OverrideCodeModsForTests` 内部开关）；`ModResolveOptions` 要求显式传入 `EnabledModIds`（空集即全部停用）；`DefaultApiVersion` 暂为 `0.1.0`（`TODO(A1)`：A1 接通 `ModdingApi.Version` 后改为读取它，若 I2-2 先合并则为 `0.2.0`）；资源包与程序集路径仅在 `ModResolver` 按目标平台解析一次，L2 需在 IL2CPP 播放器验证符号链接检查，L4/L5/C1 打开文件前需做 TOCTOU 路径再校验 | 无 | EditMode 夹具：每类错误各一个（坏 ID、`rs`、文件夹名不符、缺 `mod.json` 文件夹与套娃解压提示、非法 UTF-8/UTF-16、超长、超深、自引用依赖/`loadAfter`、Windows 非法字符与保留名、非单段 `bundles`、`..`、符号链接、缺依赖、版本不符、环、`loadAfter` 不在场、`format` 过新、不能加载代码时的代码模组及其依赖者），排序结果与枚举顺序无关 | S–M |
| L2 档案与会话种类 | **代码与测试夹具已完成（待 Unity 实机/CI 运行验证）**：`WPFPrefs.SaveRoot` 与 `PersistentDataPath` 分离（含 `SimHostBootstrap` 改用 `WPFPrefs.PersistentDataPath`）、`ModLoaderBootstrap`（`AfterAssembliesLoaded` 会话判定与异常兜底进 `Blocked`，`MainMenu.Start` 清理 `loading.marker`；WebGL 无磁盘探测固定 `ForceVanilla`；播放器认 `-rs-sim-port`/`-rs-capture`/`-rsReplaySession` 与 `-rs-vanilla`；Editor 通过共享 `ModEditorAutomationSession` 统一管理 `Automation`/`Root` `SessionState` 键及恢复）、`ModProfileStore`（原子 `.creating-<guid>` 临时目录构建、`Flush(true)` 原子落盘、`active.json`/`loading.marker` 恢复路径日志提示）与 `ModSessionCoordinator` 两阶段加载骨架、`ModLoaderRuntime.Session`（写进 `PhysicsReplay` 报告及 `SimHost` 启动/hello 响应）、`profiles/.blocked/` 隔离、`InstallId`（含 `ScreenshotCapture -rs-capture-offline` 内存覆盖与 `CheatsUtility` 原版门控）、Roslyn `SaveDirectoryChecks`（覆盖全部 `#if` 分支并限制 `SaveRoot` 与 `SessionState` 键字面量）与 `PlayerPrefsChecks`（附带 `SelfTest` 破坏用例）。已验证：`namecheck`（含全部自测）及 `csc.dll` 编译（Editor / 全部关联测试程序集）+ Mono shim 单测。**仍待完成**：(1) 本 PR 在 Unity 本机检查中实机运行 `ModLoaderTests`、`ModLoader.EditorTests`（含 `EnterPlayMode` 原版进主菜单零路径、档案保存与被拦下后原版字节/备份零改动、`.bak` 损坏恢复、启动异常进 `Blocked`）、`PlayModeSmokeTests`、`PhysicsReplayTests` 与 `SaveCompatTests`；(2) 上文第 106 行的 IL2CPP 播放器 `FileAttributes.ReparsePoint` 真机验证顺延至 L4/C2 发行播放器阶段 | L1 | 严格回放与基线完全一致，结果里的会话是自动化（未加载模组）；PlayMode：没有 `active.json` 时启动到主菜单后，加载器自己的路径（`mods/`、`profiles/`、标记）一个都不存在；用一个临时存档根，放一份很小的原版存档（`Progress.dat` 及 `.bak`、`.bak2`，`Settings.xml`，一个装置），依次跑一次档案会话（从原版复制、存进度和装置）和一次被拦下的会话（坏清单），之后原版文件含备份逐字节相同、没有新的 `.bak` 轮换、`PlayerPrefs` 里的安装 ID 没变；主文件损坏的原版存档复制后，档案从 `.bak` 读出原来的进度；Editor 存档根里有 `active.json` 时回放和冒烟仍断言为自动化且不改 Editor `PlayerPrefs`；SaveCompat 通过 | M |
| L3 模组界面 | **已实现**（做法见"模组界面"）：设置面板里的模组页、版本号标签、被拦下时自动打开与"关掉模组"、代码模组提示、Web 的专门提示、8 种语言文本 | L2 | EditMode `ModsPageTests`（各会话种类读到什么、数据/代码/坏模组的状态、开关只改 `profiles/`、何时提示重启、`SetEnabledMods`）；本机检查；`capture.py --editor --extra "-rs-capture-mods" --filter '^mods/'` 截下档案、被拦下（含加载不了的代码模组）和 Web 三种状态 | M |
| L4 本地化表 | **已实现**：`RiseAndSwine.ModLoader` 的 `ModLocalizationRules`、`ModLocalizationTable`、`ModLocalizationLoader`（第 1 阶段只读校验，打开前 TOCTOU 再解析）、`ModLocalizationOverlay`（回退、加载顺序、冲突警告）；游戏侧 `ModContentStages`（`IModSessionStageHandler`；`ModLoaderBootstrap` 只交一个工厂，协调器读到档案之后才创建它，原版和自动化会话不分配它）、`ModLocalization`（本会话已发布的表，`SubsystemRegistration` 复位）、`Localizer` 在原版文本之后叠加；`Assets/Mods/slice/` 工作区和 `ModWorkspaceBuilder`。没先做 L3：本地化是第一种真正的数据内容，界面上线时就有可加载的模组 | L2 | EditMode `ModLocalizationTests`：每类坏表一个夹具、回退与覆盖规则、冲突后者胜；`ModWorkspaceTests`：工作区没有 `assetBundleName`，构建场景、`Resources` 和资源包都不依赖工作区，工作区里没有脚本、插件或按名字生效的特殊文件夹，每个工作区模组打包后被发现为合法数据模组；PlayMode `ModLocalizationPlayTests`：`slice` 的档案会话里新键和覆盖生效，同一存档根去掉 `active.json` 后是原版文本，坏表让会话在第 1 阶段被拦下且不写 `loading.marker`；本机检查的严格回放与 SaveCompat 不变 | M |
| L5 零件 | 资源包加载、目录资产、丢失脚本检查、零件注册（紧接在 I2 建原版零件注册表之后）与随机池规则、档案里的模组零件存档键和装置 `part` 属性；`slice` 第 3 步 | L4、**I2-7a**（`BasePart` 的序列化身份换成 `ResourceId`，#469；在那之前实例的 `Id` 仍由旧枚举得出，`slice:heavy_wheel` 会以原版轮子的身份搭建和存档）、I3 的 `PartDefinition`；要在关卡数量表、飞行按钮或皮肤里用模组零件还要 I2-7b，见下面的盘点 | PlayMode：装置存取、移除模组后不搭建也不改文件；**装了 `slice` 但不用其内容**时（`SessionState` 键指向临时根，断言会话是档案且已发布 `slice`），试点关卡的严格回放与原版会话哈希相同；抽奖黄金样本在同样条件下不变 | M–L |
| L6 关卡、章节与覆盖 | 关卡和章节注册、`Registry.Override` 与冲突；`slice` 第 4 步 | L5、I3 全量转换与烘焙关卡进资源包 | PlayMode 走完 `slice:test_ground`；被覆盖的原版关卡在原版会话里哈希不变 | M–L |
| L7 移动端文件入口（可选） | iOS 沿用已有的文件共享键（`Documents/mods/`），只写说明；Android 外部文件目录 | L5 | iOS 未签名包手动验证（维护者）、Android 每晚构建 | S |
| **等 I6** | | | | |
| C1 代码模组加载 | `Assembly.LoadFrom`、`Mod` 生命周期（S 时 `OnRegister`/`OnLoaded`）、`ModContext`、`ctx.DataDirectory`、信任提示与哈希 | I6 选定桌面 JIT 后端；I4 A3–A5（`Mod`、`ModContext`、事件和服务，与 C1 同批合并） | 在 JIT 播放器上跑 PlayMode；IL2CPP 播放器上仍只有提示 | M |
| C2 Harmony | `0Harmony` 只进 JIT 播放器（没有 `ctx.Harmony`，模组自己 `new Harmony(ctx.Id)`）；通过验收的播放器的构建脚本加 `RS_CODE_MODS` | C1，#201/#264 的 Harmony 探针在目标后端通过 | `slice` 第 5 步在发行格式的 macOS 播放器（CI runner）里通过 | M |
| C3 SDK 模板导出 | 引用程序集、模板工程、CI 打包 `slice` | I4 程序集拆分、公开开放模组 | CI 打包并加载 | M |

**L5 盘点：I2-7a 之后模组零件还缺什么**（2026-12-09，读的是 I2-5 各批和 I2-7a（#469）合并后的代码）。I2-7a 之后，模组零件的 prefab 自带 ID，`BasePart.Id` 读出来就是它，`PartRegistry.Build` 也接受表外的合法 ID。但游戏里凡是经 `LegacyPartIds` 回到旧整数或旧名字的地方，遇到表外 ID 都会记错误并退回 `Unknown`/空串；凡是按 `GameData.m_parts` 或表的顺序遍历的地方，都看不到模组零件。L5 要逐项处理：

- **注册入口**：`PartRegistry.Build(gameData)` 只从 `GameData.m_parts` 建表，没有给模组追加定义的入口。L5 在 `PartRegistry.Initialize` 里，紧接原版之后按加载顺序追加，重复 ID 按 `Registry` 已有的规则报错。`GameData.GetPart(ResourceId)` 已经查注册表，不用改。
- **装置文件**：`ContraptionDataset.ContraptionDatasetUnit` 只有整数 `partType`。写入方（`Contraption` 存蓝图、`GameMode` 存原型）用 `LegacyPartIds.ToInteger(part.Id)`，模组零件会记一条错误并写成 0；读取方（`LevelManager`、`GameMode`、`MenuContraptionController`、`ScreenshotCapture`）用 `ToId(unit.partType)`，0 读回来是 `None`，零件就丢了。L5 给单元加 `[XmlAttribute("part")]` 的 ID（"模组档案"一节的规则：原版零件不写，模组零件写 ID 和 `partType="0"`），并把这几处读写都换成"有 `part` 就用它"。这一项不依赖 I2-7b。
- **存档键**：零件键族的实参都是 `LegacyPartIds.SaveName(id)`。对表外 ID，它记错误并返回空串，所以**所有模组零件会共用同一个键**（如 `SandboxParts("")`）。涉及的键族：`GameProgress` 的沙盒数量和已解锁数量（全局的和按关卡的）、`RaceLevelPartUnlocked`，`PredefinedRewards` 的 `PredefinedRewardGiven`，`PartBox` 的 `PartTutorialShown`，`CustomizationManager` 的 `LastUsedCustomPart`。L5 要一个"存档名"函数：表里的 ID 给旧名字，表外的给完整 ID（"模组档案"一节）。namecheck 的 `SaveKeys` 要认它，就像 I2-5d 让它认 `SaveName` 那样。`LegacyPartIds.SaveName` 本身不改：它仍是冻结表，错误日志也是在守护原版路径。
- **搭建界面看不到模组零件**：`ConstructionUI.Awake` 按 `GameData.m_parts` 建零件描述；`PartListing.FillPartData` 和 `CustomizePartUI` 按 `LegacyPartIds.InLegacyOrder` 遍历。它们是 I2 不变量 3 的"三处旧顺序遍历"中的两处（第三处是作弊菜单），必须保持只遍历原版。所以模组零件要在原版之后另加一段遍历注册表里的模组定义，不要改原版那几段循环。`PartSelector` 有两处用 `m_partOrder[id]` 取排序键（`SetParts` 和建零件描述的那处），而 `m_partOrder` 只有 `PartOrder.bytes` 里的名字：模组零件会抛 `KeyNotFoundException`。L5 要给模组零件一个排在全部原版之后的排序键（按加载顺序）。`PartListing` 的选择图标以 `SaveName(id)` 命名，模组零件同样要换成上面的存档名函数。
- **沙盒里怎么拿到模组零件**：沙盒关卡的数量 = 关卡数量表 + `GameProgress.GetSandboxPartCount`（`LevelManager.GetPartTypeCount`、`BaseGameMode`），后者只经存档键。所以只要存档键和搭建界面这两项做完，`slice` 第 3 步就能不等 I2-7b，用沙盒数量把模组零件发给玩家。关卡自己的数量表（`LevelManager.PartCount`）、零件盒（`PartBox.partType`）、飞行按钮（`GadgetButton.m_partType`）和皮肤（`CustomPartInfo.partType`）仍是枚举字段，属于 I2-7b。在那之前：带动力的模组零件没有飞行按钮（`InGameFlightMenu` 的排序经 `TryToLegacy` 得到 `Unknown`），模组零件不能有皮肤，关卡数据也不能直接给模组零件。`slice:heavy_wheel` 是被动零件，不受影响。
- **反应**：`GameData.GetPartReaction` 对 `PartReactions.bytes` 里没有的 ID 记错误并返回 null（I2 不变量 7），猪对模组零件就没有反应。L5 由定义给出反应，或者在定义里写明"无反应"，从而不记这条错误；原版的错误日志保留。
- **已经能处理表外 ID 的地方**：`SimIds.PartName` 给出完整 ID，`SimAttempt.ParsePart` 接受注册表里的 ID（I2-5g）；`BasePart.BaseType(ResourceId)` 对表外 ID 原样返回；`PhysicsReplay` 只读零售存档，不会遇到模组零件。

## 其他笔记的审计

- [可模组化架构](2026-11-29-modding-architecture.md)：部分重叠。它持有阶段 I 的整体方向，本篇细化 I5，并在两处改变它（数据模组先于代码模组、`Settings.xml` 跟档案走）。两篇互链，本篇不取代它。
- [I4 公开模组 API](2026-12-06-modding-public-api.md)：部分重叠。它持有代码模组的 API（入口抽象类 `Mod`、`ModContext`、事件与服务、0.x 版本规则）；它要求本篇改的七处已同步：`Mod` 代替 `IMod`、没有 `ctx.Harmony`、`ctx.DataDirectory` 代替 `ctx.Storage`、`OnRegister`/`OnLoaded` 挪到服务就绪点 S、`-rsReplaySession` 判为自动化、0.x 兼容规则、`slice` 第 5 步。两篇互链。
- [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)：部分重叠。本篇以它的结论划分"现在做"与"等 I6"；它的待定问题 1 改变的只是 C1–C3 的开始时间，不改变加载器设计。
- [I2 资源 ID](2026-12-05-resource-ids.md)：部分重叠。它推给 I5 的三项（装置 `part` 属性、模组档案的零件存档键、`Registry.Override`）在本篇的"模组档案"和 L5/L6 里落地；两篇互链。
- [改名与存档目录](../../implemented/feature/2026-11-30-product-name-and-save-folder.md)：相关但不重叠。它定下 macOS 存档目录取 bundle id 目录，本篇的 `SaveRoot` 就是那个目录。
- [目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md)：相关。决定新代码放哪里，本篇遵循它。
- 其余命中 `mod`/`IL2CPP` 的笔记（回放、动画、烘焙）与加载器无关。

## 落地时要同步的文档

L1 合并时同步 `docs/architecture/modding.md` 的 I5 节与里程碑 7、8（已随 L1 同步）：

- 模组目录只有 `<root>/mods/`，没有可执行文件旁的 `Mods/`；文件夹名必须等于 `id`。
- 清单加 `format`，`game` 改为可选，`bundles` 按 `bundles/<BuildTarget>/` 分平台，写明四种版本范围写法。
- `Settings.xml` 跟着档案走；档案不能加载或崩溃标记还在时，本次会话被拦下、用临时存档启动，不按原版启动；复制档案时连同 `.bak`、`.bak2`。
- 会话种类在 `AfterAssembliesLoaded` 决定，档案目录在两阶段检查之后才定；Editor 默认不加载模组。
- 安装 ID 按会话种类分开存放。
- "Data mods on IL2CPP" 一节：数据模组是 6.7 期间唯一交付的模组，先于代码模组；I6 节的"桌面换 Mono"已由 [桌面脚本后端](2026-12-05-desktop-scripting-backend.md) 改写。
- 不做手动排序；SDK 先是仓库内的模组工作区，模板工程在里程碑 10 导出。

## Alternatives considered

- **模组与原版共用一份存档，按模组 ID 给键加前缀** — 最强理由：不用切换档案，原版进度在模组会话里直接可用，也不需要"从原版复制"。否掉：模组零件会写进装置文件，模组章节会写进 `CurrentEpisodeKey`，覆盖原版关卡后打出的星级会记在原版关卡的键上；原版再读这份存档就会遇到它不认识的零件和章节，而这是维护者唯一的真实存档。一个模组的 bug 就能弄坏它。
- **按启用的模组集合自动派生档案（集合的哈希作档案名）** — 最强理由：零界面，档案与模组永远一致，不存在"档案需要的模组不在了"。否掉：加或去掉一个只改文字的模组就换到一个空档案，进度"消失"；玩家没法在一条模组战役里中途加模组。
- **`Settings.xml` 在档案之间共享（`modding.md` 的写法）** — 最强理由：图形、音频、语言只设一次。否掉：今天的 `Settings.xml` 还存当前章节、上次用的零件和页码，模组 ID 会因此进入原版文件；按键拆成两个文件要给每个键归类，并在两个读写入口之间分流。新建档案时复制一次已经让设置从原版起步。若两边设置分叉真的造成困扰，再把设备设置拆出来。
- **启动时弹出档案选择界面** — 最强理由：每次启动都能临时选原版或模组，不用进设置再重启。否掉：档案必须在第一个场景之前定下，那时游戏的界面系统还没起来，要另写一套启动界面；代码模组反正要重启才生效；临时用原版启动已有 `-rs-vanilla`，被拦下的会话在主菜单里说明原因，也不需要提前提问。
- **模组加载失败时自动以原版启动** — 最强理由：玩家照常能玩，不会看到一个空进度的临时会话。否掉：游戏一启动就保存 `Progress.dat` 并把旧文件轮换成 `.bak`，一次失败的模组启动就会改动原版存档和它的备份；维护者想玩原版时用 `-rs-vanilla` 或关掉模组，是明确的选择。
- **`PlayerPrefs` 的键按档案加前缀（`<profile>/hatch_install_id`）** — 最强理由：改动最小，`HatchManager` 只换一个键名。否掉：档案的键仍写进全安装共享的存储，作弊菜单的 `DeleteAll` 照样连原版的键一起删；把档案的 ID 放进 `profile.json`，档案就是一个自包含的目录，删掉它不留痕迹。
- **Editor 里也按 `active.json` 加载模组，由各个测试自己声明原版** — 最强理由：Editor 的 Play 模式与播放器行为一致，手动试模组不用额外的菜单。否掉：回放、SimHost 和冒烟都是在进入 Play 模式之后才设置临时目录，启动钩子看不到它们；要每个入口都在进入 Play 模式前声明原版，漏掉一个就会让回放在模组内容下运行。默认原版、只有显式开关才加载，漏掉的结果是"没加载模组"，不会出错。
- **6.7 期间就在 Editor 的 Mono 上实现代码模组加载和 Harmony** — 最强理由：Editor 每次进 Play 模式都重载脚本域，Harmony 在 Mono 上可用，能提前打磨 `Mod` 生命周期和 SDK 的代码模组路径。否掉：没有一个发行播放器能跑这段代码，主线上会长期挂着只在 Editor 里有效的路径；Editor 里的通过也证明不了发行播放器（`modding.md` 要求在签名的发行格式播放器里验收）；CoreCLR 上 Harmony 的两层失败还没解决，提前写的加载代码可能要按目标后端返工。
- **现在就建独立的 SDK 模板 Unity 工程（`modding.md` 的写法）** — 最强理由：模组作者不需要游戏源码，和 Minecraft 的 MDK 一样，CI 也能证明 SDK 没有腐烂。否掉：多一个工程就多一份十几 GB 的 `Library`、多占 CI 的 Unity 许可证时段；剥离方法体的 `Game` 引用程序集要等 I4 拆出 `RiseAndSwine.Game` 才能生成；唯一的模组作者现在就有完整仓库。仓库内的工作区本身就是模板将来要装的工具，公开开放模组时导出。
- **模组资源包依赖原版资源包，而不是复制原版资产** — 最强理由：模组更小，原版资产的修正自动传到模组里。否掉：要让模组构建时看到的原版包布局与发行的完全一致，原版任何一次重新打包都可能让模组的跨包引用悄悄失效；复制进去的模组是自包含的，坏了也只坏在自己身上。
- **模组界面里手动调整加载顺序（`modding.md` 决策表的"玩家可以重排"）** — 最强理由：两个模组覆盖同一内容时，玩家可以决定谁胜出。否掉：一个用户、模组也是自己写的，`loadAfter` 已经能表达顺序，排序结果只由清单决定也更容易复现；真出现两个装着的模组冲突时再加。
- **用 Addressables 或 JSON Schema 校验清单** — 最强理由：现成的目录、标签和校验工具。否掉：`modding.md` 原则 4 已否掉 Addressables（与注册表重复）；清单只有十来个字段，几十行显式校验能给出比通用 Schema 报错更具体的原因，也不多一个依赖。

## Acceptance criteria

1. **惰性**：没有 `profiles/active.json` 时，启动到主菜单后加载器自己的路径（`mods/`、`profiles/`、标记）一个都不存在，也不扫描 `mods/`；严格回放与加载器合并前的基线完全一致。
2. **回放与测试永远是原版**：Editor 存档根里有 `active.json` 和已启用的模组时，严格回放、统计回放、Editor 和独立播放器的 SimHost、PlayMode 冒烟和截图工具记录的 `ModLoader.Session` 都是自动化（不是原版、不是档案）、已发布模组列表为空，安装 ID 不写进 `PlayerPrefs`。
3. **原版存档不受影响**：在一个临时存档根的小型原版存档上，一次档案会话（含"从原版复制"、在档案里存装置和进度）和一次被拦下的会话之后，原版的 `Progress.dat`、`Settings.xml` 及各自的 `.bak`、`.bak2`、`contraptions/` 逐字节相同，`PlayerPrefs` 里的安装 ID 不变；主文件损坏时，复制出的档案从 `.bak` 恢复出原来的进度。
4. **装了模组但不用其内容时手感不变**：档案里加载 `slice` 后，试点关卡的严格回放哈希和抽奖黄金样本与原版会话相同。
5. **不能加载代码的播放器上的代码模组**：模组界面显示本地化提示，该模组及依赖它的模组不加载任何内容；档案启用了它时这次会话被拦下并说明原因。macOS IL2CPP 发行播放器和 Windows Mono 播放器各在 CI runner 上验证一次；Web 的模组页显示专门的提示。
6. **解析**：L1 的每类错误都有对应夹具和具体原因；同一组清单在任何枚举顺序下得到相同的加载顺序。
7. **数据验证用模组**：`slice` 第 1–4 步在本机检查的 PlayMode 测试里通过，`slice` 由本机检查从源码打包，不提交构建产物。
8. **代码验证用模组**（等 I6）：`slice` 第 5 步在发行格式（签名）的桌面播放器里通过。
9. 每个 PR：`python3 -I tools/check.py` 输出 `All checks passed.`；改 C# 的 PR 推送前 `python3 -I tools/ci/compile-check.py` 输出 `no errors`。

## Risks

- **启动时点**：有代码在存档目录定下之前读 `PersistentDataPath`（静态构造函数、`SubsystemRegistration` 或 `BeforeSceneLoad` 钩子）。缓解：这样的读取得到 `profiles/.blocked/` 并记错误，碰不到原版或档案；冒烟测试看日志；验收第 3 条兜底。
- **新增的自动化入口忘了判为自动化**：Editor 里默认原版，忘了只会导致不加载模组；播放器里新的自动化开关必须加进会话判断，否则它会在 `active.json` 存在时进入档案会话。缓解：验收第 2 条按入口逐个断言 `ModLoader.Session`，新增入口时一并加断言。
- **IL2CPP 引擎代码裁剪**：模组 prefab 用到原版从不使用的 Unity 组件时，播放器里没有这个类型。缓解：加载后的丢失脚本检查让模组整体停用并报出路径，而不是加载一半；SDK 文档写明数据模组只能用游戏内容已经用到的组件。
- **资源包与 Unity 版本绑定**：主线换到 7.0 后，6.7 打的模组包可能无法加载。缓解：`game` 范围；Unity 自己拒绝不兼容的包时，加载器把它的错误显示为模组停用原因；工作区里的模组源码可以重新打包。
- **数据模组也依赖内部组件的序列化字段**：`Game` 程序集里组件的字段改名（加 `[FormerlySerializedAs]` 也只对重新导入有效，对已打好的包未必）会让模组 prefab 丢值。缓解：开放模组之前名字已在阶段 H 定下；`game` 范围给作者兜底；公开开放后 `harmony-targets.txt` 一类的差异清单扩展到可序列化字段。
- **随机池与原版顺序**：遗漏一处"遍历全部零件"的随机或顺序逻辑，就会让装了模组的会话里原版关卡结果变化。缓解：验收第 4 条，模组内容默认不进随机池，I2 的三处旧顺序遍历只遍历原版。
- **`Settings.xml` 分叉**：档案和原版的设备设置会各走各的。接受；若造成困扰再拆设备设置（见 Alternatives）。
- **档案会话与联机**（L2 时记下的风险，L3 上线前核对）：从原版复制的档案带着原版 `installId`，以同一访客身份登录 PlayFab。核对 `PlayFabRest`：只有 `LoginWithCustomID`（`CreateAccount: true`，同一个 ID 登录的是同一个已有账号）、排行榜与玩家统计的读取、`GetUserData`/`GetTitleData`，以及两个只取数据的云脚本 `fetchOpponentReplay`、`fetchCakeRaceWeek`；上传成绩的路径在阶段 C 已删除。所以模组会话写不到任何在线数据，这条风险不再挡 L3。以后若加任何在线写接口，必须先按会话种类关掉它。
- **代码模组的时间表跟着 I6 走**：7.0 推迟或 CoreCLR 上 Harmony 仍不通过，C1–C3 随之推迟；数据模组不受影响。若维护者选择 6.7 Mono 提前交付，C1–C3 改在 Mono 播放器上做，设计不变。
- **第 1 阶段在 `AfterAssembliesLoaded` 读 `Resources`**（L4）：有模组覆盖原版键时，校验要读原版 `localization_data`。Editor 里这个时点由 PlayMode 测试 `ModLocalizationPlayTests` 覆盖，测试由合并队列的本机检查运行（写这段时还没跑过）；发行播放器里还没验证（L4 不启动播放器）。读不到时 `Localizer.ReadVanillaTexts` 抛异常，协调器把它当第 1 阶段失败，会话被拦下并写明原因，不会把坏表当好表发布。L5 第一次在 CI 的播放器里加载模组时一并确认。
- **模组文本的字形**：原版字体图集只保证覆盖 `localization_data` 里的字符；模组文本里的其他字符靠 `CjkFontFallback` 等回退，可能显示为方块。`slice` 只用 ASCII；SDK 文档写明。
- 回滚：L1–L4 不改任何原版落盘格式，单独 revert 即可；档案目录在 `<root>/profiles/`，删掉它就回到纯原版状态。

维护者已于 2026-12-08 确认，上文的推荐全部采纳：

1. 数据模组先于代码模组，6.7 期间只交付数据模组（跟随 #262）。
2. `Settings.xml` 跟着档案走，新建档案时复制一次（含 `.bak`、`.bak2`）。
3. 档案启用的模组有任何一个加载不了（或崩溃标记还在），这次会话不发布任何模组内容，以被拦下的会话启动：存档在 `profiles/.blocked/` 的临时目录，原版和档案的文件都不打开（见"模组档案"）。
4. 不做可执行文件旁的 `Mods/` 目录，也不做手动排序界面，顺序只由清单决定。
5. SDK 先做仓库内的模组工作区，独立模板工程在公开开放模组时导出。
