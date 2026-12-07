# Agent Note: macOS 桌面版的脚本后端（I6）

Status: proposed

## Problem

macOS 发行版现在由 `MacReleaseBuild` 强制用 IL2CPP 构建（Release 配置、OptimizeSpeed、Minimal 裁剪）。阶段 I 要开放 Harmony 级别的 C# 代码模组，IL2CPP 把托管代码提前编译成原生代码，普通 Harmony 既改不了游戏方法，也加载不了模组程序集；能加载的只有带 JIT 的 Mono 和 CoreCLR。换后端会改变托管代码的浮点代码生成，而手感一致是项目的第一优先级。可选项受 Unity 版本约束：

| Unity 版本（2026-12-05 查） | Mono | IL2CPP | CoreCLR |
| --- | --- | --- | --- |
| 6.7，最新 `6000.7.0b11`（Beta，LTS 尚未正式发布） | 桌面播放器与 Editor | 桌面播放器 | 实验性桌面播放器（macOS、Windows、Linux），官方称技术预览、不适合生产、不在 LTS 支持范围内；Editor 仍跑 Mono |
| 7.0，最新 `7000.0.0a23`（2026-12-01，Alpha） | 桌面播放器与 Editor 均已移除 | 桌面播放器 | 桌面播放器，Editor 也跑 CoreCLR；Unity 路线图称 Beta 在 2026-12、正式版在 2027 Q1 |

AGENTS.md 要求主线代码也能在 7.0 编译，所以无论 6.7 选什么，7.0 的桌面播放器只剩 IL2CPP 和 CoreCLR。

失败条件：选定的后端让无模组的游戏在同一台机器、同一份资源和输入下与发行对照产生不同的通关结果或轨迹，或者让代码模组在发行格式的播放器里装不上补丁。

## Proposal

**6.7 期间桌面发行版继续用 IL2CPP，不发布 Mono 版；代码模组以 7.0 的 CoreCLR 播放器为目标后端。** 6.7 的实验性 CoreCLR 只用于提前做兼容性实验，Mono 只作为“必须在 7.0 前交付代码模组”时的备选，且须先过下文的物理和签名门槛。

理由按 AGENTS.md 的优先级排：

1. **手感。** 浮点探针里 CoreCLR 与 IL2CPP 的 74 个值逐位相同，Mono 有 8 个不同，其中 2 条落在力的计算路径上（见“实测证据”）。选 CoreCLR 作为代码模组后端，玩家从 IL2CPP 发行版过渡时托管算术不变；选 Mono 则要先接受一次算术变化，到 7.0 再换回单精度，手感要验两次。
2. **可模组性。** 目前只有 Mono 在发行格式的播放器里跑通了 Harmony（4/4 个用例）；6.7 的 CoreCLR 在 Harmony 构造函数里就失败。但模组架构规定代码模组要等阶段 H 的大规模改名之后才开放（Harmony 按方法名打补丁），所以 6.7 期间并没有必须由 Mono 承担的代码模组发布。
3. **可读性。** 后端选择不影响源码；三种后端共用同一份游戏代码。
4. **Unity 7.0 兼容。** 7.0 已经移除桌面 Mono，在 Mono 上做的签名、裁剪、物理基线和模组加载验证到 7.0 全部作废。

数据模组不受后端影响：IL2CPP 播放器照常加载按平台构建的资源包和现有组件类型，检测到带代码的模组包时给出本地化提示，与 iOS、Android、Web 的处理一致（见 [可模组化架构](2026-11-29-modding-architecture.md)）。

落地步骤：

- `MacReleaseBuild` 保持 `ScriptingImplementation.IL2CPP` 不动。
- 7.0 兼容构建（单独 worktree，不提交 7.0 写出的资源）加一个 CoreCLR 播放器目标，跑 [#246](https://github.com/NewbieXvwu/rise-and-swine/pull/246) 的同机严格回放和 [#201](https://github.com/NewbieXvwu/rise-and-swine/pull/201) 的 Harmony 探针。
- 7.0 CoreCLR 播放器同时满足“回放与 IL2CPP 播放器一致”和“Harmony 四个用例通过”之后，另起一篇 Note 把桌面发行版切到 CoreCLR，本篇转 implemented 或被其取代。

## 实测证据

### 浮点探针（#201，Unity 6.7 b11，macOS arm64 CI）

独立 Unity 工程把游戏里的表达式喂固定的合成输入，三种后端各算 74 个值（72 个游戏表达式 + 2 个诊断式），两次运行（[47139951626](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47139951626)、[47146927657](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47146927657)）在每个后端上都完全复现：

| 后端 | 与 IL2CPP 的差异 | 原因 |
| --- | --- | --- |
| CoreCLR（.NET 10.0.10-dev） | 0 / 74 | Tier 0 与 IL2CPP 都发出分开的单精度 `fmul`/`fadd` |
| Mono 6.13.0 | 8 / 74，其中游戏表达式 6 个，诊断式 2 个 | Mono 用双精度做中间运算，返回时才收窄成 float；诊断乘加得 `a8800000`，其余两个后端得 `00000000` |

Mono 的 6 个游戏表达式差异：

| 表达式 | 差异数 | 对游戏的影响 |
| --- | --- | --- |
| `Contraption.GetEnginePowerFactor` 的功耗扣减 | 3 | 功耗因子决定 `> 1f` 分支，并进入 MotorWheel、FanPropeller 的力上限和 StickyWheel 的最大力 |
| `BasePart.OnCollisionEnter` 的接触点速度点积 | 2 | 只影响 `m_breakVelocity` 分支；该分支设置一次性标志并调用空的 `OnBreak`，本版本对力和关节没有可观察影响 |
| `StickyWheel.FixedUpdate` 的推力乘积 | 1 | 结果直接传给 `AddForceAtPosition`，作用在轮子和接触的动态刚体上 |

探针用的是合成输入，只能证明 Mono 的算术会在力的输入上产生最后一位的差异，不能给出轨迹差异的大小；轨迹要靠播放器回放测。

探针只覆盖加减乘。三角、幂、指数、对数函数在 IL2CPP 与 CoreCLR 之间并不一致（IL2CPP 把 `Mathf` 的这些函数编成 C 的单精度函数），这正是 CoreCLR 播放器 3 个蓝图超容差的原因，修法见 [CoreCLR 的单精度数学函数](../../implemented/bug-fix/2026-12-07-coreclr-float-math.md)。

### 同机严格回放（#246，run [47245662683](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47245662683)）

试点集是 6 关（`episode_1/level_05、15、22、30`，`episode_2/scenario_69`，`episode_3/level_09`）、14 个蓝图行、每行 120 步。

| 对照 | 结果 |
| --- | --- |
| CI 上的 Editor（Mono JIT） vs 仓库里的 `osxeditor-arm64` 严格基线 | 14 / 14 行哈希、步数和起始时钟全部相同；5 个 EditMode 测试通过 |
| Editor vs IL2CPP 播放器 | **没有数据。** IL2CPP 播放器第 1 批启动约 8 秒后以非零码退出，日志停在卸载未用资源之后，没有堆栈；上一轮 [47200119101](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47200119101) 是在商店材质初始化时因 NullGfxDevice 中断 |
| Editor vs Mono 播放器、Mono vs IL2CPP | **没有数据。** 脚本先跑 IL2CPP，失败后 Mono 播放器没有运行 |

所以到目前为止，三种后端在真实关卡上**没有任何一行**播放器回放结果；“IL2CPP 发行版是否已经偏离 Editor 基线”也没有答案。仓库的严格基线是在 Editor 的 Mono JIT 下录的，而玩家拿到的是 IL2CPP，这两者之间本来就可能有上表同样的算术差异。

**后来的实测（2026-12-06）。** #246 后来跑通了，但它的播放器只带空场景，缺地形着色器，关卡加载到地形就停了，结果作废；#304 修好后重跑了严格层和统计层全量（[结果](../testing/2026-11-30-headless-player-replay.md)）。上面两个问题现在有答案：IL2CPP 发行版在 120 步内就与 Editor 基线有 552/607 行不同（Editor 与 Mono 播放器逐行相同）；CoreCLR 与 IL2CPP 播放器有 21 行不同，统计层 3 个蓝图超容差（如 `episode_5_cave/scenario_97/one-star` 50/50 → 0/50），6.7 和 7.0 结果相同。合成探针里 CoreCLR 与 IL2CPP 是 0/74，真实关卡上却不是，所以下面验收第 1 条要求的"一致"不成立，切 CoreCLR 前要先定位这几行的首个分歧步。

### Harmony（#201，Harmony 2.4.3，外置 `netstandard2.1` 模组）

| 后端 | 结果 |
| --- | --- |
| Mono（关闭裁剪） | 4 个用例全部通过：首次调用前打补丁、预热后打补丁、热循环直接调用、封闭 `int` 泛型实例。热循环前置和后置补丁各命中 400,000 次，每个转译器运行一次。Unity 原样的临时签名不需要任何权限；加固运行时的临时签名只需 `com.apple.security.cs.allow-jit`。Developer ID 签名未测 |
| Mono（最小裁剪） | 解析外置模组时找不到 `netstandard 2.1.0.0`，补丁未安装 |
| CoreCLR（保留框架依赖后） | 两个外置程序集都能加载，动态方法能执行；但在三种签名下，Harmony 构造函数都因找不到 `System.OperatingSystem.get_Platform()` 抛 `MissingMethodException`，没有装上任何补丁。热调用已经由 OSR 升到 Tier 1，补丁能否跨层存活、需要哪些签名权限都未测 |
| IL2CPP | 不能加载托管模组；BepInEx 的 IL2CPP 路线要额外运行时和生成程序集，Apple Silicon 预加载仍有问题，不在支持范围内（见 [后端调研](../../../../docs/research/harmony-and-backends.md)） |

### 包体与启动时间

游戏本身只量过 IL2CPP：已安装的 `GameAssembly.dylib` 31.29 MiB、`UnityPlayer.dylib` 29.38 MiB（[包体调研](../../../../docs/research/build-size.md)）。Mono 和 CoreCLR 的游戏包体、三种后端的冷启动时间都没有量。Mono 跑 Harmony 需要关闭托管裁剪，CoreCLR 需要保留框架依赖，两者的包体都会比当前最小裁剪大。

## 与原版的关系

原版 2.3.6 本身就跨两种后端：Android 版是 Unity 2017.4.26f1 的 armeabi-v7a Mono，iOS 64 位版只能是 IL2CPP（[原版物理调研](../../../../docs/research/physics-vs-original.md)）。维护者做过的“升到 Unity 6 手感无差别”的试玩对比，用的是哪种后端没有记录。因此“跟原版手感一样”不能直接推出某一种后端；本篇以当前 IL2CPP 发行版为对照，因为那是玩家手里现在的版本。

## Alternatives considered

- **6.7 桌面版改用 Mono** — 最强理由：唯一今天就能在发行格式播放器里跑通 Harmony 全部用例的后端，签名要求最低（原样临时签名即可），Editor 的严格基线也是在 Mono 下录的。否掉：探针里 Mono 在功耗扣减和黏轮推力两条力路径上与 IL2CPP 不同，玩家要先吃一次算术变化；7.0 移除桌面 Mono，到时还要再换一次后端、再验一次手感；而代码模组本来就要等阶段 H 改名完成，6.7 期间没有非 Mono 不可的发布。若维护者要在 7.0 之前交付代码模组，这条路重新成立，但须先拿到 #246 的 Mono 对 IL2CPP 播放器回放结果。
- **6.7 桌面版改用实验性 CoreCLR** — 最强理由：算术与 IL2CPP 逐位一致，又是 7.0 的方向。否掉：Unity 明确称其为不适合生产的技术预览，不受 LTS 支持；Harmony 在 b11 里构造函数就失败，切过去得不到代码模组，只多担运行时风险。
- **长期保留 IL2CPP，代码模组走 BepInEx IL2CPP** — 最强理由：不换后端，手感零风险。否掉：要为每个版本维护额外的 CoreCLR 运行时、生成的互操作程序集和原生桥接，Apple Silicon 预加载有未合并的问题；转译器只能改包装层 IL，改不了编译好的游戏体，达不到“Harmony 级”的承诺。
- **IL2CPP 与 Mono 双发行** — 最强理由：玩家自选手感或模组。否掉：项目只有一位用户（维护者），两套播放器意味着两套签名、两份严格基线和两倍 CI 时间，收益只是提前一个季度左右拿到代码模组。

## Acceptance criteria

- 本篇被采纳时：`MacReleaseBuild` 仍用 IL2CPP，发行流程无改动。
- 切换到 CoreCLR 之前必须拿到：
  1. #246 的同机播放器回放：同一 CI 执行器、同一提交和资源，IL2CPP 播放器与 CoreCLR 播放器在试点 14 行上哈希、步数和结果全部一致，随后跑全量 698 行；任何不一致都定位到首个分歧步和它的力输入后再决定。
  2. #201 的 Harmony 四个用例在 7.0 CoreCLR 播放器上全部通过，并记录最小签名权限（临时签名与加固签名各一份）。
  3. 统计层：按 [物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md) 的方法逐蓝图比较通关率，差异在既定容差内。
- 若改走 Mono：同样的 1 和 3 改成 Mono 对 IL2CPP，另加发行签名的 Harmony 验证。

## Risks

- **证据还缺。** 三种后端在真实关卡上的播放器回放结果为零；IL2CPP 播放器在 #246 两轮里都没跑完第 1 批。在它跑通之前，“CoreCLR 手感等同 IL2CPP”只是由 74 个合成样本推断的，不是关卡级实测。
- **Editor 基线与发行版之间可能已有差异。** 严格基线在 Mono JIT 下录制，发行版是 IL2CPP；若 #246 显示两者不同，需要维护者决定以哪一个为手感基准（见下）。
- **7.0 时间表。** 7.0 仍是 Alpha（a23），Beta 和正式版日期来自路线图；若 7.0 推迟，代码模组随之推迟。重新评估条件：7.0 正式版晚于 2027 Q2，或维护者要求提前开放代码模组。
- **CoreCLR 的 Harmony 失败可能不止一处。** `OperatingSystem.get_Platform()` 缺失修好后，还可能遇到分层编译后补丁失效、内联绕过、加固运行时下原生辅助库的库验证等问题；6.7 实验播放器上的通过不代表 7.0 也通过，反之亦然。
- **原版对照。** 原版 Android 是 32 位 ARM 上的旧版 Mono，它的 float 中间精度没有实测；若它也保留双精度中间值，那么 Mono 在这几条表达式上反而更接近 Android 原版。本篇不以此为依据，因为 iOS 原版是 IL2CPP，且维护者的手感对比未记录后端。

需要维护者拍板：

1. 接受“6.7 不发代码模组，等 7.0 CoreCLR”，还是要在 7.0 之前用 Mono 提前交付（后者须等 #246 的 Mono 回放）。
2. 手感基准以哪一个为准：玩家手里的 IL2CPP 发行版，还是仓库里在 Editor Mono 下录的严格基线。
