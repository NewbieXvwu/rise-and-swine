# Agent Note: 检查必须理解结构，不写逐行正则

Status: implemented

## Problem

仓库靠机械检查守住"名字即数据"等约定。URP 迁移 PR 第一版在 `tools/check.py` 里用逐行正则扫描着色器和 C# 源码（`BIRP_SHADER_RE`、`BIRP_API_RE`），GPT 审查发现它把 URP 自带 `Unlit.shader` 的 `LightMode = "MotionVectors"` 误报为违规。逐行正则会匹配注释和字符串，也会漏掉跨行写法，项目所有者要求改用结构化解析。

## Decision

- C# 规则写进 [`tools/namecheck/`](../../../../tools/namecheck/README.md) 的 Roslyn 工具（语法树），它由 `tools/check.py` 在每次提交前和 Linux CI 中运行，并带 `--self-test`（故意制造破坏、必须被抓到）。
- 着色器和资产用 Unity 自己的 API 在 EditMode 测试里检查（如 `ShaderUtil.GetShaderData` 逐 pass 读 `LightMode`，`Assets/Tests/NameGuards/` 用 `AnimationUtility` 和 `MonoScript` 查动画事件、曲线和脚本绑定，见 [name-guards-before-phase-h](2026-11-30-name-guards-before-phase-h.md)）；本机 PR 检查会跑 EditMode 测试。EditMode 检查同样要带一个故意破坏的例子（内存对象或 `Fixtures/` 下的坏资产）证明它会失败。
- 两者都没有时，才用会剥掉注释和字符串的 tokenizer。
- 规则写在 [AGENTS.md](../../../../AGENTS.md)"Before every commit"一节，所有代理共用。
- 凡是数值会被序列化的枚举，要给"名字↔数值"建快照（`tools/namecheck/expected/event-enums.txt`、`part-types.txt`），防止重新编号悄悄改变存档或 prefab 的含义；名字进存档键的枚举（`part_{BasePart.PartType}` 这类键族）把成员名记进 `gameprogress.txt`。

## Alternatives considered

- **逐行正则** — 写起来最快、零依赖；但会误报注释/字符串、漏报跨行写法，已经实际误报过一次。
- **只在 Unity 里检查** — 最权威；但 Linux CI 没有 Unity，C# 规则放 Roslyn 可以在每个 PR 上秒级运行。

## Consequences

- **收益**：检查结果可信，误报不会让人习惯性绕过检查。
- **代价与已知上限**：Roslyn 工具只看语法、不做语义绑定；涉及类型解析的规则要谨慎（例如枚举按声明类型解析，而不是写死类名）。
