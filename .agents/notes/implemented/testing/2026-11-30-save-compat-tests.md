# Agent Note: 存档兼容的黄金样本测试

Status: implemented

## Problem

存档（`Progress.dat` 用 AES 加 SHA1 校验、`Settings.xml`、装置 XML）的键名、格式和加密都属于"名字即数据"。替换 `CryptoUtility` 的过时 API、以后改名或改应用身份时，任何一个字节变化都会让玩家的旧存档读不出来。

## Decision

`Assets/Tests/SaveCompat/` 有 13 个 EditMode 测试和 6 个黄金样本（`Fixtures/`）：解密样本必须得到原文，原文加密必须得到逐字节相同的样本，读入再保存必须逐字节相同，并在 `de-DE`、`fr-FR` 区域设置下各跑一遍。`CryptoUtility` 已改用 `Aes.Create()`、`SHA1.Create()`、`Rfc2898DeriveBytes(key, salt, 1000, SHA1)`，测试在改动前后都是 13/13 通过。

## Alternatives considered

- **只测"能读回来"** — 写起来简单；但无法发现加密输出变化导致的新旧版本互不兼容。

## Consequences

- **收益**：本机 PR 检查每次都跑这组测试，存档格式的任何意外变化都会被拦下。
- **代价与已知上限**：装置样本固定了 Mono `XmlSerializer` 的命名空间声明顺序，Editor 的 XML 实现变化时要用 `SaveCompatTestSupport.RegenerateFixtures(null)` 重新生成。成就存档在这个 fork 里从来不会推进，`AchievementData` 和它的 2 个黄金样本随死代码清理删除，见 [删死代码与按 Android 折叠平台分支](../simplification/2026-11-29-dead-code-and-platform-folding.md)。
- **存档位置**：这组测试只管文件内容；存档目录怎么定（含 macOS 固定用 bundle id 目录），见 [改名与存档目录](../feature/2026-11-30-product-name-and-save-folder.md)。
