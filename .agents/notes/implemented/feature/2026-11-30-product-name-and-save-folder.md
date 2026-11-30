# Agent Note: 改产品名和公司名，macOS 存档固定在 bundle id 目录

Status: implemented

## Problem

`ProjectSettings` 里一直是 Rovio 的 `companyName: Rovio Entertainment Ltd.`、`productName: Bad Piggies`，fork 的窗口标题、macOS 菜单栏和可执行文件名都还叫 Bad Piggies。改成 `NewbieXvwu` / `Rise and Swine` 本身只是两行配置，但 macOS 播放器的 `Application.persistentDataPath` 有一条隐藏规则：平时用 `~/Library/Application Support/<bundle id>`，可一旦 `~/Library/Application Support/<company>/<product>` 已经存在，就优先用它（Unity 工程师 Evaldas 的原话："A standalone player will only use this slash-formatted path if it already exists on the machine"，[论坛帖](https://discussions.unity.com/t/macos-application-persistentdatapath-inconsistency-bug-with-a-workaround-fix/1643113/5)）。这个目录只有 Editor 会建，里面是 Play mode 的测试进度。维护者的 Mac 上已经有 `NewbieXvwu/Rise and Swine/`，改名后正式版会悄悄切过去，显示 Editor 的测试存档，真实存档还在 `com.newbiexvwu.riseandswine/` 却看不到。Build 40 没出事，只是因为旧公司名末尾的 "." 被 Editor 和播放器各自改写成了不同的目录名。

## Decision

- `companyName` 改为 `NewbieXvwu`，`productName` 改为 `Rise and Swine`，与 bundle id `com.newbiexvwu.riseandswine` 一致。
- `overrideDefaultApplicationIdentifier` 设为 `1`（手工改 YAML），Android 包名不会再被 Unity 按公司名和产品名重新生成。
- 所有存档读写只经过 `WPFPrefs.PersistentDataPath`（`GameProgress`、`UserSettings`、`AchievementData`、`WPFPrefs` 自己、`ScreenshotCapture` 清空 capture 存档）：
  - Editor：`PhysicsReplay.ProfilePath ?? Application.persistentDataPath`，不变。
  - macOS 播放器：固定返回 `~/Library/Application Support/<Application.identifier>`，即 Unity 在干净机器上选的目录；首次访问时 `Directory.CreateDirectory`，因为 Unity 只会创建它自己选的目录。
  - 其他平台（iOS、Android、Web、Windows、Linux）：`Application.persistentDataPath`。
- `tools/namecheck/SaveDirectoryChecks.cs` 用 Roslyn 检查：`Assets/Scripts` 里除 `WPFPrefs.PersistentDataPath` 属性外，任何直接读 `Application.persistentDataPath` 的代码都报错；self-test 有一个跨两行的用例。
- namecheck 的 `expected/playerprefs.txt` 快照现在也解析 `const string` 键（同类或外层类型的 `Const`、`Type.Const`），所以 `HatchManager.InstallIdKey`（`hatch_install_id`）进了快照；之前只收字面量，这个键一直漏掉。
- 不做任何存档迁移，也不复制文件：维护者的真实存档本来就在 bundle id 目录。

各平台存档位置与名字的关系（Unity 6000.x 文档）：macOS（经本属性固定后）、iOS、Android 按 bundle id / 包名，Web 按页面 URL，都不受改名影响；Windows（`LocalLow\<company>\<product>`、注册表 `HKCU\Software\<company>\<product>`）和 Linux（`~/.config/unity3d/<company>/<product>`）随名字变化，但这两个平台从未发布过。

## Alternatives considered

- **一次性迁移旧存档（第一版 PR 实现过，已删除）** — 复制旧目录到新目录、按键读取 Windows 注册表和 Linux `prefs` 里的旧 PlayerPrefs、用 SHA1 加密钥校验旧 `Progress.dat`，还顺带救回 Build 6 留在 `com.Company.ProductName` 里的存档，并由 namecheck 强制维护 PlayerPrefs 键清单。理由最强的一点是"任何玩家都不丢档"；但这个 fork 只有维护者一个玩家，Windows / Linux 从没发布，Build 6 也没有别的玩家，整套代码（两个读旧格式的读取器、一个新程序集、17 个测试）只为假想用户服务，所以删掉。
- **删掉 Editor 建的 `NewbieXvwu/Rise and Swine` 目录** — 不用改代码；但每次在 Editor 里进 Play mode 都会重建它，问题会反复出现。
- **让 Editor 也用 bundle id 目录** — 两边一致；但 Editor 的测试进度会直接写进正式版存档，正是要避免的。

## Consequences

- **收益**：改名不改变任何已有存档的位置；在跑过 Editor 的 Mac 上，正式版也不会再切到 Editor 的测试存档；以后新代码不会绕过这个属性。
- **代价与已知上限**：
  - macOS 的路径是按 Unity 在干净机器上的行为手写的，没有调用 Unity 的 API。如果 Unity 以后改了 macOS 播放器的默认目录，或者改成沙盒应用，要重访这里。
  - Windows / Linux 首次发布时直接用新名字，没有旧存档要处理；如果哪天真有其他玩家，再按需要考虑迁移。
  - 存档格式本身不变，见 [存档兼容测试](../testing/2026-11-30-save-compat-tests.md)；新检查遵循 [结构化检查](../process/2026-11-30-structure-aware-checks.md)。

## Verification

- `python3 -I tools/check.py` 运行 namecheck（含 `SaveDirectoryChecks`）。
- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`：新增两个故意破坏（经 `const` 新增的 PlayerPrefs 键、直接读 `Application.persistentDataPath`）。
- `rg "persistentDataPath" Assets/Scripts` 只剩 `WPFPrefs.cs`。
