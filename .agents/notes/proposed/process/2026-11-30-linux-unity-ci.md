# Agent Note: 合并到 main 时的 Linux + Unity CI

Status: proposed

## Problem

GOAL.md §5.1 要求合并到 main（改动涉及代码或资产时）和手动触发时，跑完整测试、构建 Windows/Linux/Android/Web，并跑一个只报告的 Unity 7.0 金丝雀任务。macOS runner 稀缺，Unity Personal 许可证同一时间最多两台设备。

## Proposal

- 用 GitHub 托管的 Linux runner，沿用现有 macOS 发布流程的激活方式：每次任务开始激活、结束时无条件归还（`if: always()`）。
- 和 macOS/iOS 发布共用一个并发组，严格串行；本机算一台、CI 算一台，正好在 Personal 两台的限制内（所有者确认）。
- 不设定时任务；用 GitHub 原生排队，不让任务互相取消。
- 7.0 金丝雀：复制一份工程用 7.0 alpha 打开、编译、跑测试，只报告、不阻止合并、绝不提交它写出的文件。
- 严格物理回放的 `linuxeditor-x64` 基线需要单独录制并审核后，才在 Linux 上作为强制检查。

调研：`docs/research/third-party-and-ci.md`。

## Alternatives considered

- **自托管的常驻 Linux runner** — 一次登录永久激活，最稳；但所有者没有现成机器，现有托管方式已经在 macOS 发布上稳定运行。
- **全部留在本机跑** — 不占 CI；但其他平台构建和 7.0 金丝雀需要在本机装更多模块和 7.0 alpha。

## Acceptance criteria

合并一个改动代码的 PR 后，Linux 任务按顺序跑完测试和四个平台构建，许可证被归还，金丝雀结果作为报告出现。

## Risks

若某次归还失败，名额可能被占住，需要到 Unity 账号里手动释放；GitHub 并发组里排队中的任务会互相替换，需要按"只保留最新"的语义设计。
