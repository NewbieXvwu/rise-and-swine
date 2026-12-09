# Agent Note: 可模组化架构（阶段 I）

Status: proposed

## Problem

项目目标之一是给模组作者尽可能大的自由：数据模组加上 Harmony 级别的代码模组。当前代码里零件类型是封闭枚举（整数值写进存档和关卡数据），关卡是 Rovio 的私有二进制格式，没有公开 API，IL2CPP 后端也加载不了 C# 代码。

## Proposal

完整设计在 `docs/architecture/modding.md`（主代理和 GPT 各自独立写方案后合并，两份原稿在 `docs/architecture/proposals/`，所有者把决定权交给主代理）。要点：

- 内容用字符串 ID（`rs:balloon`），旧整数值只存在于一张冻结的兼容表里；原版存档键保持不变。盘点、ID 格式、冻结表和逐步计划见 [I2 资源 ID](2026-12-05-resource-ids.md)。
- 零件定义改为 ScriptableObject，物理参数留在 prefab 上；277 个关卡烘焙成 prefab，仍走 `LevelStub` 加载流程，并保留原来的分组实例化顺序和 `OnDataLoaded` 时序；哈希和截图都一致后才删 `ObjectDeserializer`。试点（六关）已落地：记录表 + 只为带覆盖的记录建嵌套实例 + 原样的地形段，全部 277 关都能烘焙，git 体积与 `.bytes` 相当，重烘逐字节相同；查明副本必须在模板位姿醒来、引擎值在醒来后按数据顺序设置，见 [关卡烘焙试点](../../implemented/architecture/2026-12-04-level-baker-pilot.md)。
- 继续用 AssetBundle，不用 Addressables。
- 程序集拆成 ThirdParty / Modding / Game / Desktop（依赖图、环边的切法和 PR 顺序见[程序集拆分](2026-12-05-assembly-split.md)）；`RiseAndSwine.Modding` 按 SemVer 管理，可以引用 UnityEngine；事件同步分发，单个处理函数出异常不影响其他；覆盖冲突按加载顺序取胜；每个版本公布可打补丁方法签名的完整差异。
- 模组使用独立的存档档案，原版存档完全不碰；缺零件的装置不构建、不改文件。清单格式、加载顺序、档案目录、哪些部分在 IL2CPP 主线上先做、哪些等 I6，以及 PR 顺序见 [I5 模组加载器](2026-12-05-mod-loader.md)。
- （已被 [桌面脚本后端](2026-12-05-desktop-scripting-backend.md) 取代：6.7 期间桌面发行版继续用 IL2CPP，代码模组以 7.0 CoreCLR 为目标；本条原文保留作记录。）I6 先验证 Unity 6.7 的桌面 Mono 候选版，保留 IL2CPP 作为物理对照和发行回退。6.7 Beta 已提供实验性桌面 CoreCLR，7.0 Alpha 已移除桌面 Mono，并提供 macOS arm64、Windows x64 和 Linux x64 的 CoreCLR 播放器。7.0 兼容构建单独验证 CoreCLR，按播放器实际通过的能力开放代码模组。程序集按进程生命周期加载，启用、停用和更新在重启后生效。iOS、Android 和 Web 继续用 IL2CPP，加载纯数据模组，检测到代码模组时提示不支持。[后端调研](../../../../docs/research/harmony-and-backends.md) · 桌面版选哪种后端见 [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)。
- 必须在阶段 H 的大规模改名之后开放模组（Harmony 按方法名打补丁）。
- 公开 API（I4）的事件、服务表、程序集边界和 API 快照见 [I4 公开模组 API](2026-12-06-modding-public-api.md)：事件是 Modding 自己的只读类型，由 Game 在原版处理函数之后转发；服务表用带类型的属性，第一版只有查询服务；快照由 namecheck 检查。

## Alternatives considered

两份方案的分歧和取舍理由记录在 `docs/architecture/modding.md` 末尾的决策记录表里（例如关卡烘焙的初始化时序采纳 GPT 方案，事件同步分发采纳 Claude 方案）。

保留桌面 IL2CPP 能沿用当前发行包和物理基线。BepInEx 可以在部分 IL2CPP 游戏里提供原生补丁，但要为每个目标维护额外运行时、生成的程序集和原生桥接，Apple Silicon 仍有预加载兼容问题，所以 I6 优先走 Mono 和 CoreCLR。CoreCLR 补丁失效时先区分程序集绑定、动态代码、跳转和内联。RuntimeDetour 可定位故障，`NoInlining` 可保住已确认的稳定钩子，Cecil 织入留待实测证明有需要时评估。

## Acceptance criteria

见 `docs/architecture/modding.md` 的里程碑。切换后端前，在同一机器用相同 Unity 版本、资源和输入种子比较两个无模组播放器，按后端保留严格回放哈希，以逐蓝图的通关率、耗时和关键物理事件判断手感是否等价。用发行格式的播放器验证前置补丁、后置补丁、指令改写和预热后的普通调用。Apple Silicon 用实际发行签名验收。其余里程碑沿用同后端严格回放门槛。

## Risks

关卡烘焙可能改变实例化时序。切换后端可能改变浮点运算和分支结果，当前严格回放还需要播放器入口才能做同机对照。独立 .NET 8 的 Apple Silicon 前置补丁试验已通过，Unity 播放器中的签名、写入保护、分层编译和内联仍待实测。
