# Agent Note: 可模组化架构（阶段 I）

Status: proposed

## Problem

项目目标之一是给模组作者尽可能大的自由：数据模组加上 Harmony 级别的代码模组。当前代码里零件类型是封闭枚举（整数值写进存档和关卡数据），关卡是 Rovio 的私有二进制格式，没有公开 API，IL2CPP 后端也加载不了 C# 代码。

## Proposal

完整设计在 `docs/architecture/modding.md`（主代理和 GPT 各自独立写方案后合并，两份原稿在 `docs/architecture/proposals/`，所有者把决定权交给主代理）。要点：

- 内容用字符串 ID（`rs:balloon`），旧整数值只存在于一张冻结的兼容表里；原版存档键保持不变。
- 零件定义改为 ScriptableObject，物理参数留在 prefab 上；277 个关卡烘焙成 prefab，仍走 `LevelStub` 加载流程，并保留原来的分组实例化顺序和 `OnDataLoaded` 时序；哈希和截图都一致后才删 `ObjectDeserializer`。
- 继续用 AssetBundle，不用 Addressables。
- 程序集拆成 ThirdParty / Modding / Game / Desktop；`RiseAndSwine.Modding` 按 SemVer 管理，可以引用 UnityEngine；事件同步分发，单个处理函数出异常不影响其他；覆盖冲突按加载顺序取胜；每个版本公布可打补丁方法签名的完整差异。
- 模组使用独立的存档档案，原版存档完全不碰；缺零件的装置不构建、不改文件。
- 桌面版切到 Mono 以支持 Harmony，用统计层验证物理；先在 CoreCLR 上做 Harmony 可行性试验，失败则按 MonoMod → `NoInlining` → Cecil 加载期织入的顺序降级。iOS/Android/Web 仍用 IL2CPP，检测到代码模组时提示不支持。
- 必须在阶段 H 的大规模改名之后开放模组（Harmony 按方法名打补丁）。

## Alternatives considered

两份方案的分歧和取舍理由记录在 `docs/architecture/modding.md` 末尾的决策记录表里（例如关卡烘焙的初始化时序采纳 GPT 方案，事件同步分发采纳 Claude 方案）。

## Acceptance criteria

见 `docs/architecture/modding.md` 的里程碑；每个里程碑都必须保持严格回放哈希不变（切换后端那一步改用统计层）。

## Risks

关卡烘焙的实例化时序、Mono 与 IL2CPP 的浮点差异、Harmony 在 Unity CoreCLR 上的可用性，详见设计文档的风险表。
