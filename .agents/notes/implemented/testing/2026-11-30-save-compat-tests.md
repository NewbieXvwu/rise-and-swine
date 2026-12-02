# Agent Note: 存档兼容的黄金样本测试

Status: implemented

## Problem

存档（`Progress.dat` 用 AES 加 SHA1 校验、`Settings.xml`、装置 XML）的键名、格式和加密都属于"名字即数据"。替换 `CryptoUtility` 的过时 API、以后改名或改应用身份时，任何一个字节变化都会让玩家的旧存档读不出来。

## Decision

`Assets/Tests/SaveCompat/` 有 27 个 EditMode 测试和 15 个黄金样本（`Fixtures/`），其中 12 个零售测试是本 PR 新增的：原有 6 个样本由本仓库改动前的代码生成，8 个 `Retail*.bytes` 和 1 个 `RetailSaveManifest.txt` 由原版 Android HD 2.3.6 生成（manifest 记录探针写入的值和每个样本的 SHA-256）。解密样本必须得到原文，原文加密必须得到逐字节相同的样本，读入再保存必须保持所有记录值，并在 `de-DE`、`fr-FR` 区域设置下各跑一遍。`CryptoUtility` 已改用 `Aes.Create()`、`SHA1.Create()`、`Rfc2898DeriveBytes(key, salt, 1000, SHA1)`。

## Retail fixtures

原版样本来自 `com.rovio.BadPiggiesHD` 2.3.6（version code 2351，APK SHA-256 `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42`）。临时私有仓库 `NewbieXvwu/rs-retail-save-tmp` 的 run `46897464446` 在 KVM API 30 Google APIs x86_64 模拟器里运行重新签名的原版 APK；安装前启用飞行模式、关闭 Wi-Fi/数据、把 DNS 指向 loopback，并用 `iptables`/`ip6tables` 丢弃非 `lo` 流量，外部 IPv4 ping 失败；加固后的模板同时验证 IPv4/IPv6 规则和 ping。探针用 Mono.Cecil 注入 `Assembly-CSharp.dll`，调用原版自己的 `GameProgress`、`AudioManager`、`WPFPrefs` 和 `CakeRaceMode.SavePersonalBest` 方法，写出四个关卡、沙盒、零件、金币/废料、木箱奖励、蛋糕赛个人最佳、设置和未完成装置。存档实际写在
`/storage/emulated/0/Android/data/com.rovio.BadPiggiesHD/files`，所以采集同时取外部 `files` 和内部 `shared_prefs`。

原版 APK、修改后的 APK 和原版程序集从未上传或提交；只上传了存档和文本日志。临时仓库在下载样本后删除，`gh repo view` 已返回 not found。完整记录见 [原版存档](../../../docs/research/retail-save.md) 和 [`tools/retail-save/`](../../../tools/retail-save/)。

## Alternatives considered

- **只测"能读回来"** — 写起来简单；但无法发现加密输出变化导致的新旧版本互不兼容。
- **只保留自有代码生成的样本** — 能发现本仓库内部的回归；但所有样本都按当前实现生成，无法证明原版 AES/SHA1 载体和 XML 结构仍然兼容。零售样本补上了这个外部边界。

## Consequences

- **收益**：本机 PR 检查每次都跑这组测试，存档格式的任何意外变化都会被拦下；零售样本还固定了原版写出的键名、浮点格式、XML 声明和加密载体。
- **代价与已知上限**：装置样本固定了 Mono `XmlSerializer` 的命名空间声明顺序，Editor 的 XML 实现变化时要用 `SaveCompatTestSupport.RegenerateFixtures(null)` 重新生成。原版 2.3.6 没有持久化语言设置，探针写入的 `locale=de-DE` 只是记录，不是原版会读回的键。Progress/Settings 的 XML 元素顺序是 `Dictionary` 实现细节，零售样本按记录值比较；装置 XML 的命名空间声明顺序在 Unity 2017 与当前 Mono 之间不同（原版 `xsi` 在前，当前 `xsd` 在前），所以装置也按反序列化后的零件比较。
- **存档位置**：这组测试只管文件内容；存档目录怎么定（含 macOS 固定用 bundle id 目录），见 [改名与存档目录](../feature/2026-11-30-product-name-and-save-folder.md)。
