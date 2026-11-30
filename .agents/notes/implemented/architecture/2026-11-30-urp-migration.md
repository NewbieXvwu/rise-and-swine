# Agent Note: 从内置渲染管线迁到 URP

Status: implemented

## Problem

项目跑在 Unity 6 的内置渲染管线（BiRP）上，而 Unity 7.0 删掉了 BiRP；项目目标之一是主线代码也能在 7.0 上编译。BiRP 下的锐化（RCAS）靠一台专门的呈现相机加 `CameraEvent` 命令缓冲实现，这套接口在 URP 里不存在。另外，BiRP 窗口版播放器在开着 RCAS（桌面默认）和 4x MSAA 时，游戏世界整个上下颠倒，只有之后画的 IMGUI 是正的。

## Decision

- 渲染用 URP 17（Unity 6.7 自带版本）的 Universal Renderer 和 Render Graph。资产放在 `Assets/Settings/Rendering/`，由 `Assets/Editor/UrpMigration.cs` 生成；颜色空间仍是 Gamma，不改任何颜色。
- 原来清颜色或天空盒的屏幕相机成为 Base 相机；只清深度或什么都不清的相机成为 Overlay 相机，按 depth 顺序加入在它之前绘制的那台 Base 相机的栈，只在原相机清深度时才清深度。`UrpMigration` 负责转换场景和 prefab 里的相机，剔除遮罩、视口等其余设置不变。
- RCAS 是一个 `ScriptableRendererFeature`（`Assets/Scripts/Assembly-CSharp/Desktop/RcasRendererFeature.cs`），只对每帧最后一个 Base 栈的最后一台相机生效。判断所属栈时用 `cameraData.baseCamera`，为空时（开屏、过场动画这类独自绘制的 Base 相机）用相机本身。
- 着色器只保留 URP 会画的 pass：`MaskOverlay` 的环境光改用 `unity_AmbientSky × 0.5`，代替 URP 从不设置的 `glstate_lightmodel_ambient`；两个着色器的 BiRP 回退改为 `Fallback Off`。
- 这些规则由结构化检查守住，见 [检查必须理解结构](../process/2026-11-30-structure-aware-checks.md)：`tools/namecheck/RenderingChecks.cs` 检查 BiRP 专用的 C# 接口和相机栈 YAML，`Assets/Tests/Rendering/ShaderPipelineTests.cs` 用 `ShaderUtil` / `ShaderData` 检查每个 pass。
- 物理、相机参数和执行顺序都不动；迁移只换画面的绘制方式。

## Alternatives considered

- **留在 BiRP，等 7.0 再说** — 风险最小，画面一个像素都不会变；但 7.0 上编译不过，迟早要迁，拖到后面只会让截图基线和改动量都更大。
- **URP 的 2D Renderer** — 本来就是 2D 游戏，还能用 2D 光照。实际换上后跑过一次完整截图对比，结果接近，但夜间关 6-22 的合成和 BiRP 不同；同一轮对比里 Universal Renderer 更接近 BiRP（逐像素相同的帧 208 对 205，最差的帧 0.20 对 0.56），所以不选。
- **切到 Linear 颜色空间** — URP 推荐的设置；但所有贴图、顶点色和混合结果都会变，违反"画面和手感一样"的第一原则。
- **RCAS 继续用一台呈现相机** — 改动最小；但 URP 没有 `CameraEvent`，相机后处理只能走 renderer feature，再加一台相机还会多一次全屏拷贝。

## Consequences

- **收益**：主线不再依赖 BiRP，7.0 的阻碍少了一项；窗口版开着 RCAS 时的颠倒画面随之消失；以后的全屏效果都按 renderer feature 的写法加。
- **代价与已知上限**：在 Editor 离屏截图下，每帧耗时中位数从 1.37 ms 涨到 2.03 ms（1920x1080，同一套截图工具测得）。以后新加相机必须决定它是 Base 还是哪个栈的 Overlay，不能再靠 depth 叠画。Spine 运行时自带的着色器也必须一直保持 URP 能画，见 [Spine 烘焙提案](../../proposed/architecture/2026-11-30-bake-spine-to-native.md)。若 7.0 改动 Render Graph 接口，`RcasRendererFeature` 是第一个要改的地方。

## Verification

- `python3 -I tools/check.py`（含 namecheck 的渲染规则和自测），EditMode 测试 `ShaderPipelineTests`，PlayMode 测试 `PhysicsReplayTests.Strict`。
- E6 截图对比（`tools/screenshots/`，见 [截图对比](../testing/2026-11-30-screenshot-comparison.md)）：`baselines/birp.json` 对 `baselines/urp.json`，界面和建造画面逐像素相同或只差几个色阶，剩下的差异都能在同一管线的两次运行之间复现。
