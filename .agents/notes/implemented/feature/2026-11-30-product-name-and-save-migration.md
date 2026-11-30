# Agent Note: 改产品名和公司名，并一次性迁移旧存档位置

Status: implemented

## Problem

`ProjectSettings` 里一直是 Rovio 的 `companyName: Rovio Entertainment Ltd.`、`productName: Bad Piggies`，fork 的窗口标题、macOS 菜单栏和可执行文件名都还叫 Bad Piggies。改成 `NewbieXvwu` / `Rise and Swine` 本身只是两行配置，但 Unity 在部分平台用这两个名字拼存档路径和 PlayerPrefs 位置，改名会让老玩家"丢档"。另外，2026-11-28 发布的 Build 6（macOS）用的是 Unity 默认 bundle id `com.Company.ProductName`，Build 9 起改成 `com.newbiexvwu.riseandswine` 时没有做迁移，那批玩家的存档已经被留在旧目录里。

## Decision

- `companyName` 改为 `NewbieXvwu`，`productName` 改为 `Rise and Swine`，与 bundle id `com.newbiexvwu.riseandswine` 一致。名字同时定义在 `SaveLocationMigration.CompanyName` / `ProductName`，EditMode 测试核对两者相等。
- 新程序集 `RiseAndSwine.SaveMigration`（`Assets/Scripts/SaveMigration/`）放纯逻辑：`SaveLocationMigration`（找旧目录、复制文件）和 `LegacyPlayerPrefs`（读旧 PlayerPrefs）。`Assembly-CSharp` 里的 `SaveLocationStartup` 只负责启动和判断"这是不是本游戏的存档"，因为后者要用 `CryptoUtility` 和 `GameProgress.ProgressKey`。
- 启动时机是 `RuntimeInitializeLoadType.AfterAssembliesLoaded`：早于所有 `BeforeSceneLoad` 钩子（`GuiManager`、`InputManager`、`CjkFontFallback`、`ScreenshotCapture`、`DesktopGraphicsPipeline.ConfigureLogging`），也早于第一个场景创建 `GameProgress` / `UserSettings`。因为早于 `ConfigureLogging`，发布版里迁移日志仍会写进 Player.log。Editor 和 capture 构建（产品名不同）直接跳过。
- 迁移规则（must / never）：
  - 只复制，**never** 移动或删除旧目录。
  - 只在新目录**没有** `Progress.dat` 时迁移。游戏首次启动就会写出 `Progress.dat`，有它就说明玩家已经在新目录开始玩了，哪怕进度看起来是空的也不覆盖；此时只记一行日志说明旧存档在哪，README 写了手动恢复方法。
  - 新目录里已有的同名文件 **never** 覆盖（记入 `Kept`）。
  - `Progress.dat` 最后复制，先写 `Progress.dat.migrating` 再改名；中途中断时新目录仍没有 `Progress.dat`，下次启动自动重试。
  - 候选旧目录必须通过 `SaveLocationStartup.IsGameSave`：`Progress.dat`（或 `SettingsData` 会回退读取的 `.bak` / `.bak2`）SHA1 校验通过、能用游戏密钥解密成 `<data>` 文档。`com.Company.ProductName` 是所有没设 bundle id 的 Unity 游戏共用的目录，不能只看文件名。
  - 不复制 Unity 自己的东西：根目录下的 `prefs`（Linux PlayerPrefs，单独按键迁移）、`Player.log`、`Player-prev.log`、`Unity/`。
- 各平台依赖关系（Unity 6000.x 文档 + 维护者 Mac 上 Build 40 的实测）：

| 平台 | `persistentDataPath` | PlayerPrefs | 改名后是否移动 | 候选旧目录 |
|---|---|---|---|---|
| macOS 播放器 | `~/Library/Application Support/<bundle id>`；若 `<company>/<product>` 目录已存在（只在跑过 Editor 的机器上）则用它 | `~/Library/Preferences/<bundle id>.plist` | 普通玩家不动 | `<bundle id>`（仅当当前用的是 Editor 目录）、`com.Company.ProductName` |
| iOS | 应用容器 `Documents`（按 bundle id） | `NSUserDefaults`（按 bundle id） | 不动 | 无 |
| Android | `/storage/emulated/<user>/Android/data/<package>/files` | `/data/data/<package>/shared_prefs/<package>.v2.playerprefs.xml` | 不动 | 无 |
| Web | `/idbfs/<页面目录 URL 的 MD5>` | IndexedDB | 不动 | 无 |
| Windows | `%USERPROFILE%\AppData\LocalLow\<company>\<product>` | `HKCU\Software\<company>\<product>` | 移动 | `Rovio Entertainment Ltd.` / `Rovio Entertainment Ltd`（Windows 会去掉目录名末尾的点）/ `Rovio Entertainment Ltd_` 下的 `Bad Piggies` |
| Linux | `~/.config/unity3d/<company>/<product>` | 同目录下的 `prefs` | 移动 | 同 Windows |

- `temporaryCachePath` 游戏不用；macOS 的 `~/Library/Logs/<company>/<product>/Player.log` 会换目录，不是存档，不迁移。
- PlayerPrefs 只在 Windows、Linux 随名字移动，而且 PlayerPrefs API 只能打开当前的存储，所以按 Unity 的落盘格式直接读旧存储：Linux 解析 `prefs` XML（字符串是 UTF-8 的 base64），Windows 用 `advapi32` 枚举 `HKCU\Software\Rovio Entertainment Ltd.\Bad Piggies` 里名为 `<key>_h<hash>` 的值（字符串是以 NUL 结尾的 UTF-8 `REG_BINARY`）。只复制新存储里还没有的键。
- 要复制哪些键无法在运行时枚举，所以列在 `SaveLocationStartup.MigratedStringKeys`（目前只有 `HatchManager.InstallIdKey` = `hatch_install_id`，见 [联机只读](2026-11-29-read-only-online.md)）。`tools/namecheck/PlayerPrefsChecks.cs` 用 Roslyn 解析所有 `PlayerPrefs.Get*/Set*/HasKey/DeleteKey` 调用：键必须是字面量或 `const string`，必须在列表里；用 `SetInt` / `SetFloat` 直接报错，因为迁移目前只读字符串；列表里没人用的键也报错。`expected/playerprefs.txt` 快照因此也开始包含经由常量传入的键。

## Alternatives considered

- **不改名，保留 Rovio 的公司名和产品名** — 零风险；但 fork 的窗口、菜单栏、可执行文件一直顶着原作名字，Windows / Linux 版一发布就会把存档建在 `Rovio Entertainment Ltd.` 下，以后再改代价更大。
- **只要新目录"没有进度"就用旧存档覆盖** — 能救回已经跑过 Build 9–40 的 Build 6 玩家；但"没有进度"要解读 `GameProgress` 的语义（星数、零件、蛋糕赛周次……），判断错一次就是覆盖真实进度，违反"绝不覆盖新数据"。改为只在没有 `Progress.dat` 时迁移，其余情况记日志并在 README 给手动恢复步骤。
- **用 PlayerPrefs 记一个"已迁移"标记** — 能精确保证只跑一次；但标记写成功而文件没复制完时就永远不会重试。以 `Progress.dat` 是否存在为条件，并把它放到最后原子落盘，同样只跑一次且可重试。
- **整个迁移逻辑放进 `Assembly-CSharp`** — 能直接用 `CryptoUtility`；但测试程序集引用不了 `Assembly-CSharp`，所有测试都得走反射。所以纯逻辑放进独立 asmdef，只有存档校验留在 `Assembly-CSharp`、用反射测一次。
- **在 macOS 上从 `Rovio Entertainment Ltd_/Bad Piggies` 迁移** — 这是 Editor 的目录名，不是播放器的；播放器实测一直用 bundle id 目录，所以不列为候选，免得把 Editor 测试存档搬进正式版。

## Consequences

- **收益**：改名不会让 macOS、iOS 玩家丢任何东西（路径本来就不依赖名字）；Build 6 的 macOS 玩家如果直接升级到本版本，会自动拿回旧存档；以后 Windows / Linux 版即使先用旧名字发过，也能自动迁移；新加 PlayerPrefs 键会被 namecheck 拦下，迁移列表不会悄悄过期。
- **代价与已知上限**：
  - 已经跑过 Build 9–40 的 Build 6 玩家不会自动迁移，只能按 README 手动复制。Build 6 的 PlayerPrefs（`com.Company.ProductName.plist`，只有 `hatch_install_id`）不迁移，丢了只会在下次联机时多建一个 PlayFab 访客账号。
  - macOS "若 `<company>/<product>` 已存在就用它" 来自 Unity 员工在论坛的说明和文档，不是源码：在跑过 Editor 的 Mac 上，Editor 会建出 `NewbieXvwu/Rise and Swine`，之后正式版会改用它，迁移会把 `com.newbiexvwu.riseandswine` 复制过去；普通玩家不受影响。
  - Windows 注册表和 Linux `prefs` 的格式取自 Unity 文档和公开的 `prefs` 样本，没在真机上跑过；Windows 版首发前要实测一次。
  - Windows 上 2012 年的官方 Bad Piggies PC 版如果也用 `LocalLow\Rovio Entertainment Ltd\Bad Piggies`，并且存档能用同一密钥解密，新版首次启动会复制它；这与原版存档格式兼容，视为可接受。
  - 存档格式本身不变，见 [存档兼容测试](../testing/2026-11-30-save-compat-tests.md)；新检查遵循 [结构化检查](../process/2026-11-30-structure-aware-checks.md)。

## Verification

- `Assets/Tests/SaveMigration/SaveLocationMigrationTests.cs`（EditMode，只用临时目录）：仅旧目录、仅新目录、两边都有、都没有、新目录有部分文件、上次中断、非本游戏存档、各平台候选目录、Linux / Windows PlayerPrefs 解码、ProjectSettings 名字一致。
- `python3 -I tools/check.py` 运行 namecheck；`dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test` 里有 4 个针对 PlayerPrefs 键的故意破坏。
