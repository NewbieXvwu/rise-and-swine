# Agent Note: 可模组化架构（阶段 I）

Status: proposed

## Problem

项目目标之一是给模组作者尽可能大的自由：数据模组加上 Harmony 级别的代码模组。当前代码里零件类型是封闭枚举（整数值写进存档和关卡数据），关卡是 Rovio 的私有二进制格式，没有公开 API，IL2CPP 后端也加载不了 C# 代码。

## Proposal

完整设计在 `docs/architecture/modding.md`（主代理和 GPT 各自独立写方案后合并，两份原稿在 `docs/architecture/proposals/`，所有者把决定权交给主代理）。要点：

- 内容用字符串 ID（`rs:balloon`），旧整数值只存在于一张冻结的兼容表里；原版存档键保持不变。
- 零件定义改为 ScriptableObject，物理参数留在 prefab 上；277 个关卡烘焙成 prefab，仍走 `LevelStub` 加载流程，并保留原来的分组实例化顺序和 `OnDataLoaded` 时序；哈希和截图都一致后才删 `ObjectDeserializer`。试点（六关）已落地：记录表 + 只为带覆盖的记录建嵌套实例 + 原样的地形段，全部 277 关都能烘焙，git 体积与 `.bytes` 相当，重烘逐字节相同；查明副本必须在模板位姿醒来、引擎值在醒来后按数据顺序设置，见 [关卡烘焙试点](../../implemented/architecture/2026-12-04-level-baker-pilot.md)。
- 继续用 AssetBundle，不用 Addressables。
- 程序集拆成 ThirdParty / Modding / Game / Desktop；`RiseAndSwine.Modding` 按 SemVer 管理，可以引用 UnityEngine；事件同步分发，单个处理函数出异常不影响其他；覆盖冲突按加载顺序取胜；每个版本公布可打补丁方法签名的完整差异。
- 模组使用独立的存档档案，原版存档完全不碰；缺零件的装置不构建、不改文件。
- I6 先验证 Unity 6.7 的桌面 Mono 候选版，保留 IL2CPP 作为物理对照和发行回退。6.7 Beta 已提供实验性桌面 CoreCLR，7.0 Alpha 已移除桌面 Mono，并提供 macOS arm64、Windows x64 和 Linux x64 的 CoreCLR 播放器。7.0 兼容构建单独验证 CoreCLR，按播放器实际通过的能力开放代码模组。程序集按进程生命周期加载，启用、停用和更新在重启后生效。iOS、Android 和 Web 继续用 IL2CPP，加载纯数据模组，检测到代码模组时提示不支持。[后端调研](../../../../docs/research/harmony-and-backends.md)
- I6 在 macOS arm64 的 CI 上用独立 Unity 6.7 b11 工程运行 IL2CPP、Mono 和 CoreCLR。手动构建传入 `harmony_probe=true`，由 CI 的 `unity-license` 并发组排队。浮点对照复用游戏表达式，另用两条诊断式区分中间精度与乘加融合。Harmony 从播放器外加载，检查首次调用前打补丁、预热后打补丁、循环中的直接调用，以及一个封闭值类型泛型实例。运行记录分别保留 Unity 原始签名与临时加固签名的结果。
- 必须在阶段 H 的大规模改名之后开放模组（Harmony 按方法名打补丁）。

## I6 evidence

Unity 6.7 b11 的 macOS arm64 对照中，CoreCLR 的 74 个值与 IL2CPP 逐位相等，Mono 有 8 个差异。Mono 的反汇编证实诊断乘加保留了双精度中间值。两种 JIT 播放器在最小裁剪下均执行了动态方法，随后因外置程序集依赖解析失败而未安装补丁，因而这次运行无法判断所需签名权限。 [实测及日志](../../../../docs/research/harmony-and-backends.md#results-with-minimal-stripping-2026-12-03)

6 个游戏表达式差异分别来自装置功耗扣减（3 个）、接触点速度沿法线的投影（2 个）和黏轮推力（1 个）。功耗因子进入轮和风扇的力上限，黏轮推力直接传给 `AddForceAtPosition`。碰撞投影的分支只设置一次性状态并调用空的破坏钩子。探针输入为固定样本，轨迹影响须用实际蓝图测量。 [表达式与调用链](../../../../docs/research/harmony-and-backends.md#results-with-minimal-stripping-2026-12-03)

补跑在 Mono 探针关闭裁剪后通过四组 Harmony 用例，热循环中的前置和后置补丁各命中 40 万次。Unity 原始临时签名无需加固运行时权限，加固临时签名仅启用 `allow-jit` 即通过。CoreCLR 能解析外置程序集并执行动态方法，但 Harmony 构造函数在三种签名下都找不到 `OperatingSystem.get_Platform()`，还没有可用的补丁结果或签名权限结论。补跑复现了浮点结果。 [补跑与签名证据](../../../../docs/research/harmony-and-backends.md#follow-up-with-framework-dependencies-preserved-2026-12-03)

`osxeditor-arm64` 严格基线运行在 6.7 b11 的 Editor Mono JIT 下，当前 macOS 发版使用 IL2CPP，现有发行版已经可能与该基线产生轨迹差异。先用同一 macOS CI 执行器、同提交和同素材跑 Editor 对照与带回放入口的 IL2CPP 播放器，挑少量覆盖动力轮和黏轮的蓝图，比对规范启动时钟、种子和 120 步内的哈希。优先评估 Unity 7 CoreCLR，6.7 CoreCLR 用于实验验证，IL2CPP 继续承担 6.7 发版。若须在 6.7 提前交付代码模组，Mono 仍需通过发行签名和物理对照。 [最小回放方案](../../../../docs/research/harmony-and-backends.md#compare-the-current-player-with-the-editor-baseline)

## Alternatives considered

两份方案的分歧和取舍理由记录在 `docs/architecture/modding.md` 末尾的决策记录表里（例如关卡烘焙的初始化时序采纳 GPT 方案，事件同步分发采纳 Claude 方案）。

保留桌面 IL2CPP 能沿用当前发行格式，并给后端切换提供玩家实际运行环境的对照。BepInEx 可以在部分 IL2CPP 游戏里提供原生补丁，但要为每个目标维护额外运行时、生成的程序集和原生桥接，Apple Silicon 仍有预加载兼容问题，所以 I6 优先走 Mono 和 CoreCLR。CoreCLR 补丁失效时先区分程序集绑定、动态代码、跳转和内联。RuntimeDetour 可定位故障，`NoInlining` 可保住已确认的稳定钩子，Cecil 织入留待实测证明有需要时评估。

## Acceptance criteria

见 `docs/architecture/modding.md` 的里程碑。切换后端前，在同一机器用相同 Unity 版本、资源和输入种子比较两个无模组播放器，按后端保留严格回放哈希，以逐蓝图的通关率、耗时和关键物理事件判断手感是否等价。用发行格式的播放器验证前置补丁、后置补丁、指令改写和预热后的普通调用。Apple Silicon 用实际发行签名验收。其余里程碑沿用同后端严格回放门槛。

## Risks

关卡烘焙可能改变实例化时序。探针出现浮点位差异时，可据此定位后端代码生成差异，手感仍由项目播放器回放判定。补丁目标都禁用了内联，热循环可观测补丁是否持续生效，实际升层须从反汇编确认。发行签名、游戏调用点和 Unity 7.0 由各自的播放器验证。
