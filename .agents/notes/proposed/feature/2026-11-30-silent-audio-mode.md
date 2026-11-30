# Agent Note: 不出声但不改变游戏行为的静音模式

Status: proposed

## Problem

本机跑测试和录统计基线时，Unity Editor 一直在 Play 模式里放游戏音效。只把 Editor 主输出静音（`EditorUtility.audioMasterMute`）没有用：音频流仍在向系统输出，macOS 会把用户的 AirPods 从 iPhone 抢到 Mac 上（2026-11-30 项目所有者反馈）。Unity 唯一能彻底关音频的办法是工程设置里的 Disable Unity Audio，但游戏逻辑会读音频状态，关掉就改变行为。

## Proposal

把"游戏以为在播放什么"和"真正出声"拆成两层，静音模式只去掉出声那一层：

1. 保留：挑选音效时的那次 `UnityEngine.Random` 调用、`AudioManager` 里 0.15 秒内不重复播放的规则、活动循环音效和 3D 音效名单、音量。小鸟靠这些名单和音量算噪音决定是否醒来（`Bird.cs` 的 `GetActiveLoopingSounds` / `GetActive3dOneShotSounds`），`AudioManager` 和 `MusicManager` 读 `isPlaying` 和播放时间维护名单。
2. 静音模式下不调用 `AudioSource.Play`，改由一个按音效时长计时的替身如实回答 `isPlaying` 和播放时间，Unity 就不会打开系统音频输出。
3. 先在测试和本机集成检查里默认打开；正式版默认关闭。这一层也是以后 mod 替换音频要用的接口。

## Alternatives considered

- **`AudioPlay` 直接空实现** — 最简单；但 `isPlaying` 永远为假，活动音效名单变了，小鸟听到的噪音变，物理回放随之改变。
- **只靠 Editor 主静音或系统静音** — 零改动；但音频流仍在输出，挡不住 macOS 抢耳机。
- **工程设置 Disable Unity Audio** — 一个开关；同样改变 `isPlaying` 等状态，改变行为。
- **用户把 AirPods 设成"上次连接到此 Mac 时"才连接** — 立刻解决抢耳机，当前就这么做；但不解决测试机出声本身。

## Acceptance criteria

- 静音模式下严格回放 607 次逐位一致，统计基线分布不变。
- 静音模式下系统没有音频输出（`pmset -g assertions` 里没有 Unity 的 audio-out）。
- 正式版行为不变。

## Risks

改动集中在 `AudioManager`、`MusicManager` 和少数直接调 `AudioSource` 的地方；漏掉任何一处读音频状态的逻辑都会让静音模式和正常模式行为不一致，所以验收必须用回放而不是只听没有声音。排在阶段 H 里做（2026-11-30 所有者决定"到时候再做"）。
