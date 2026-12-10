# Agent Note: Unity 6.7 下进入 Play 模式必须重载脚本域

Status: implemented

## Problem

升级到 Unity 6000.7.0b11 后，第二次进入 Play 模式时游戏卡在开屏并抛 `NullReferenceException`。Unity 6.7 对从没设置过该选项的工程默认跳过域重载，而游戏把状态放在静态字段里（例如 `SingletonSpawner.spawnDone`），上一轮的值留了下来，单例就不再生成。

## Decision

`ProjectSettings/EditorSettings.asset` 显式设置 `m_EnterPlayModeOptionsEnabled: 1`、`m_EnterPlayModeOptions: 0`，即每次进入 Play 模式都重载域和场景。

## Alternatives considered

- **关闭域重载、逐个重置静态字段** — 进入 Play 模式更快；但 Project Auditor 列出游戏代码有 233 个静态字段，逐个改造风险大、收益小。

## Consequences

- **收益**：编辑器里的 Play 模式和测试行为与构建一致。
- **代价与已知上限**：每次进入 Play 模式多几秒。若以后要关闭域重载，必须先处理所有静态状态：逐个重置和检查见[不重载脚本域也能进 Play 模式](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)，工程设置在升级 6.8 前保持每次重载。
