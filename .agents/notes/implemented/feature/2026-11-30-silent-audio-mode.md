# Agent Note: 不出声但不改变游戏行为的静音模式

Status: implemented

## Problem

本机跑测试和录统计基线时，Unity Editor 一直在 Play 模式里放游戏音效。只把 Editor 主输出静音（`EditorUtility.audioMasterMute`）没有用：音频流仍在向系统输出，macOS 会把用户的 AirPods 从 iPhone 抢到 Mac 上（2026-11-30 项目所有者反馈）。

游戏逻辑会读音频状态：`AudioManager` 用 `AudioSource.isPlaying` 维护活动循环音效和 3D 一次音效名单，`MusicManager` 用 `isPlaying` 和播放时间决定继续、暂停和恢复，`Bird` 用名单里的 `NoiseLevel`、音量与位置算噪音决定是否醒来。直接空实现 `Play`、只静音或直接关 Unity Audio 都会改变这些状态，进而改变物理回放。

## Decision

把“游戏以为在播放什么”和“真正出声”拆成两层：

- 新增 `Assets/Scripts/Assembly-CSharp/Desktop/AudioOutput.cs`，它是游戏代码唯一请求声音的入口。真实模式把 `Play`、`Stop`、`Pause`、`UnPause`、`PlayOneShot`、`PlayDelayed`、`PlayScheduled`、`PlayClipAtPoint`、`AudioListener` 的音量和暂停原样转给 Unity。
- 静音模式不调用上述任何 Unity 播放 API。每个 `AudioSource` 有一个 `ConditionalWeakTable` 里的替身时钟，按 clip 长度、pitch、loop 标志和 stop/pause 调用回答 `IsPlaying`、`GetTime`、`GetTimeSamples`。`time` 和 `timeSamples` 的写入也走同一层。时钟用 `Time.realtimeSinceStartupAsDouble`，和真实音频一样不受 `Time.timeScale` 影响。
- `AudioSource` 的 clip、volume、pitch、loop、mute、enabled、`ignoreListenerVolume`、transform 和 `gameObject` 仍是真实组件和真实值；`AudioManager` 的活动音效名单、0.15 秒重复抑制、`UnityEngine.Random` 选择和音量计算完全没动。`Bird` 看到的仍是同一批 `AudioSource` 和同一个 `NoiseLevel`。
- 静音开关是 `AudioOutput.SilentMode`。Editor 下用 `SessionState` 保存，默认值取 `Application.isBatchMode`，所以批处理 Editor 里的测试和 `tools/ci/local-unity-check.sh` 默认静音，正式版和普通交互 Editor 默认关闭。`PhysicsReplay.Begin` 和 `PlayModeSmokeTestSupport.Begin` 显式打开；`PlayModeSmokeTestSupport.End` 恢复之前的值。
- `RS_REAL_AUDIO=1` 是关闭测试静音的反向开关：`PhysicsReplay.Begin` 和 smoke 的支持代码读这个环境变量，用于“静音关闭时严格回放仍然通过”的验收。
- 所有直接调用点都改走 `AudioOutput`：`AudioManager`、`MusicManager`、`LevelComplete`、`MotorWheel`、`GoldenPig`、`WorkshopMenu`、`DessertSelector`、`Pig`、`BasePart`、`ScreenshotCapture`。粒子系统和 `Animation` 的同名方法保持原样。
- `tools/namecheck` 新增语义检查：用最小 `UnityEngine` stub 让 Roslyn 绑定 `AudioSource`/`AudioListener` 的传输和状态成员，禁止 `Desktop/AudioOutput.cs`、`Desktop/SilentAudioWatcher.cs`、测试和 Editor 代码以外的直接使用；`GetComponent<AudioSource>().Play()` 有语法回退。自测覆盖直接调用失败、`AudioOutput` 内部通过、`ParticleSystem.Play`/`Animation.Play` 通过。

### Play-on-awake 和焦点暂停

Unity 的 `playOnAwake` 在脚本拿到 `AudioSource` 之前就会原生开始播放。扫描 `Assets/**/*.prefab` 和 `*.unity` 后，带 `m_PlayOnAwake: 1` 且有 clip 的源共 36 个，全部是 prefab（没有 scene 级实例）：

- `Assets/BundledAssets/music_collection.unity3d/`：`LevelSelectionMusic`、`InFlightMusic`、`ABXmasInstrumental`、`BuildingMusic`、`AmbientCave`、`CakeRaceMusic`、`MusicTheme`、`FeedingMusic`。
- `Assets/BundledAssets/episode_*_levels.unity3d/`：`AmbientJungle`、`AmbientMorning`、`AmbientPlateau`、`AmbientNight`、`AmbientHalloween`、`AmbientMaya`、`InFlightMusicMaya`、`InFlightMusicHalloween`。
- `Assets/BundledAssets/audio_collection.unity3d/`：`MotorWheelOnIceStart`、`tutorial_book_appears_v01`、`tutorial_book_disappears_v01`、`unlock_secretlevel_v01`、`unlock_sandbox_v02`、`pageturn_v01`、`zoom_in_v01`、`zoom_out_v01`。
- `Assets/Prefab/`：`CS_EP1Start`、`CS_EP1End`、`CS_EP2Start`、`CS_EP2End`、`CS_EP2aStart`、`CS_EP2aMid_Crash`、`CS_EP6Start`、`CS_EP6Mid`、`CS_EP6End`、`BP_14_SFX_King_Pig_GotCake`、`BP_14_SFX_TaDaa`、`BP_14_SFX_King_Pig_Angry`。

`AudioManager` 在静音模式实例化这些 prefab 前，临时把 prefab 的 `playOnAwake` 设成 false，实例化后恢复；随后它原有的 `Play` 调用建立替身时钟。这样原生播放不会先跑，真实模式完全不改。场景加载或其它路径实例化的源由 `SilentAudioWatcher` 在 `sceneLoaded` 和周期性扫描时调用 `AudioOutput.PlayOnAwake` 接管；它只在静音模式安装。接管时先读 `source.time`，调用 `source.Stop()` 停掉 Unity 已开始的原生播放，再按原生已播时间（没有则为 0）启动替身时钟。

`Assets/BundledAssets/episode_5_levels.unity3d/BuildingMusicHalloween.prefab` 也有 `playOnAwake` 但没有 clip；Unity 对它 `Play()` 后 `isPlaying` 为 false。静音模式现在对 null clip 直接清掉时钟，不进入永不结束的播放状态。

`AudioListener.pause`（`MusicManager` 的焦点丢失/恢复）现在也走 `AudioOutput`：静音模式冻结全部替身时钟（包括 one-shot），恢复时从冻结点继续；`IsPlaying` 对 `enabled == false` 或层级不活跃的 source 返回 false 并清掉时钟，和 Unity 一致。暂停、pitch、loop、one-shot 状态都由 `AudioOutput` 的时钟维护。再次 `Play()` 正在播放的 source 会像 Unity 一样从 0 重启；listener pause 会保留 scheduled/delayed 的剩余延迟；只播放过 one-shot 的 source 在 `Pause`/`UnPause` 后只恢复 one-shot，不会误启动主 clip。

Disable Unity Audio 下 Unity 自己会返回一组不同的值：`AudioListener.volume` 永远读 1，`AudioClip.Create` 生成 clip 的 `length`/`samples`/`frequency` 都是 0，`AudioSource.pitch` 设为负数会读回 1，`AudioSource.time` 和原生 `playOnAwake` 也没有可读的播放时间。`AudioOutput` 因此自己保存 listener volume（`GetListenerVolume`/`SetListenerVolume`），把零长度 clip 当作没有 clip，并继续用真实资源 clip 的 `length`（禁用音频时资源 clip 仍保留长度）。测试改用仓库里的短 ogg 资源而不是生成 clip；pitch 变化和原生 play-on-awake 的测试在 `AudioSettings.outputSampleRate == 0` 时用 `Assume` 跳过，因为这两件事完全依赖 Unity 音频。负 pitch 在当前 Unity 会被钳到 1，游戏也没有使用，测试记录这一事实。

### 系统音频输出这一半

实测发现：Unity Editor 在启动时就打开了 `coreaudiod` 的 `audio-out` 上下文，即使没有调用任何 `AudioSource.Play`；禁用所有 `AudioListener`、`AudioListener.pause = true`、`-noaudio` 都不能释放它，`AudioSettings` 也没有运行时关闭接口。因此单靠游戏代码无法让 `pmset` 里的 Unity `audio-out` 断言消失。

要让系统真正没有输出，Editor 必须在启动前打开工程设置的 **Disable Unity Audio**（`ProjectSettings/AudioManager.asset` 的 `m_DisableAudio: 1`）。这会改变 `AudioSource.isPlaying` 和 `time`，正是 `AudioOutput` 替身时钟要补回来的状态；严格回放已在 `m_DisableAudio: 1` + 静音模式下逐位通过。正式版保持 `m_DisableAudio: 0`，本仓库不提交这个设置；做 `pmset` 验收时临时打开，跑完恢复。`tools/ci/local-unity-check.sh` 负责把 `AudioOutput.SilentMode` 和 Editor 主静音打开；如果集成 worktree 的 Editor 没有预先禁用 Unity Audio，`pmset` 仍会看到 Editor 自己的 `audio-out`，这不是游戏播放。

### 测试用的时钟（2026-12-08 补）

`AudioOutputTests` 原先用 `Thread.Sleep` 让真实时钟走动。2026-12-08 12:59 PR #324 的本机检查里，`ListenerPauseFreezesAndResumesEveryClock` 失败，取消暂停后 `GetTime` 读到 0：1 秒的 clip 已经“播完”。要播完，取消暂停后至少要过 0.8 秒，而 NUnit 给整个测试计时只有 0.357 秒。同一时间 `pmset -g log` 显示这台 Mac 处在 “Thermal Emergency Sleep” / DarkWake 循环里（用电池，每分钟睡约 13 次，每次约 3 秒）。可见 `Time.realtimeSinceStartupAsDouble` 跨过了一次系统睡眠，`Thread.Sleep` 和测试自己的计时却没有算进这段时间。这不是游戏代码的错：替身时钟本来就跟真实时间走，回放时则跟 `ReplayFixture.RealTime` 走。

现在这组测试在 SetUp 里把 `ReplayFixture.RealTime` 设成固定值，用 `Advance` 推进，TearDown 在 `finally` 里恢复原值。替身时钟只读这个值，所以测试推进多少，时钟就走多少。原先只能写成“大于 0.2”或“0.24 ± 0.06”的断言，现在都改成精确值（误差 0.0001）。这次失败的测试现在还会检查：暂停期间那一步不计入播放时间。

还有两处不完全由测试决定：

- `PlayScheduled` 要用 `AudioSettings.dspTime` 换算计划时间。开着 Unity 音频时，这个值随真实时间走，所以测试读一次、`AudioOutput` 读一次，两次之间若有一次睡眠，延迟就会变短。`ListenerPauseKeepsAScheduledDelay` 因此改用 `PlayDelayed`：它暂停时保留剩余延迟的方式和 `PlayScheduled` 一样，但不读 `dspTime`。这个测试现在逐步检查：还没开始、还在播放、恢复后正好走了 0.05 s。只有 `ScheduledPlaybackUpdatesTheClock` 还用 `dspTime`，它断言的是“已经开始”，延迟变短只会更早开始，断言仍然成立。
- pitch 的两个测试（`SilentClockRebasesWhenPitchChanges`、`SilentClockFreezesAtPitchZero`）读的是 Unity 自己保存的 `AudioSource.pitch`。原先以 `AudioSettings.outputSampleRate > 0` 为前提，本机检查关了 Unity 音频，所以一直跳过。现在改为以“设下的 pitch 能原样读回”为前提。关音频时 Unity 是否保留 pitch 还没有在 Unity 里确认：保留就会跑，不保留仍然跳过。

真实时钟这条路只剩 `Now` 里的 `??` 回退。`PhysicsReplayTests.ReplayHooksAreInert` 检查回放之外 `RealTime` 为 null，这时 `Now` 读的就是真实时钟。不过它只有恰好排在这组测试之后时，才能发现这组测试没有恢复 `RealTime`，测试顺序并不保证这一点，所以恢复写在 `finally` 里。

## Alternatives considered

- **`AudioPlay` 直接空实现** — 最简单；但 `isPlaying` 永远为假，活动音效名单变了，小鸟听到的噪音变，物理回放随之改变。
- **只靠 Editor 主静音或系统静音** — 零改动；但音频流仍在输出，挡不住 macOS 抢耳机。
- **只关工程设置 Disable Unity Audio** — 确实没有系统输出；但 `isPlaying` 和 `time` 变成假/零，改变活动名单和音乐状态，改变行为。
- **禁用 `AudioListener` 或 `-noaudio`** — 实测 Editor 仍保持 `audio-out` 上下文，而且禁用 listener 也会影响真实播放的后续恢复。
- **给每个 `AudioSource` 加一个伴生 MonoBehaviour 当时钟** — 不用反射/弱表；但会改变对象上的组件集合，`GetComponents` 和关卡逻辑可能看到多余组件，风险更大。
- **把所有 `AudioSource` 属性都包一层** — 接口更统一；但 `Bird`、`NoiseLevel`、fade 和混音都直接读写真实组件，包一层只会增加改动面，不改变出声行为。

## Consequences

- **行为**：静音模式下不再有游戏声音，但活动名单、音量、`isPlaying`、播放时间和音乐恢复位置保持原值。严格回放和统计分布是验收标准。
- **随机数**：`AudioOutput` 不调用 `UnityEngine.Random`；`AudioManager` 的 0.15 秒重复抑制和随机 clip 选择原样保留。
- **性能**：每个被播放的 source 多一个弱表项和几次 double 运算；`SilentAudioWatcher` 每帧 tick 时钟，并每 15 帧扫描一次 play-on-awake 源。没有额外协程或组件。Namecheck 的音频检查会额外编译一次脚本，约 20 秒。
- **未来 mod 接口**：mod 替换音频时只需要改 `AudioOutput` 这一层；静音/真实切换也只在这里。
- **系统音频**：如上一节，`pmset` 无 `audio-out` 需要 Editor 启动时 Disable Unity Audio；单靠运行时代码做不到。这一限制已写进 `tools/physics-replay/README.md`。
- **未覆盖**：没有直接调用 `AudioSource.PlayOneShot`、`PlayDelayed`、`PlayScheduled` 的游戏代码；层提供了这些方法供未来使用。粒子/动画的同名 API 不属于音频。

## Verification

- `AudioOutputTests`（EditMode，18 个）：clip 结束/查询顺序、null clip、loop、pause、再次 Play 重启、pitch 变化和 0、负 pitch 被 Unity 钳到 1、one-shot 暂停/恢复、`PlayScheduled`、listener pause 保留延迟、disabled source、play-on-awake 原生接管、静音模式自己保存 listener volume。
- 严格回放：静音模式 + Disable Unity Audio，**607 次逐位通过**（106.84 秒）；启用音频时静音模式 Strict 也为 **607 次逐位通过**（101.91 秒）；`RS_REAL_AUDIO=1` 真实播放 + 主静音，**607 次逐位通过**（94.46 秒）。
- 统计回放：用 README 的 documented subset `episode_2/scenario_60_loader|episode_3/level_0[24]_loader`，静音模式 **1/1 通过**（57.72 秒）；完整 3.7 小时未跑。
- E7 smoke：两种音频配置都通过（禁用音频 12.64 秒，启用音频 12.51 秒）。
- `pmset -g assertions`：真实播放时本进程有 `Created for PID: <Unity> ... Resources: audio-out BuiltInSpeakerDevice`；静音 + Disable Unity Audio 时同一 PID 没有该块。普通 Editor + 静音仍有 Editor 启动时的 `audio-out`，原因见上。
- `python3 -I tools/check.py` — All checks passed.
- 禁用音频：full EditMode **74/77**（136.57 秒，3 个依赖原生音频的测试 Inconclusive），full PlayMode **27/27**（13.49 秒）。
- 启用音频：full EditMode **77/77**（127.89 秒），full PlayMode **27/27**（13.31 秒）。
