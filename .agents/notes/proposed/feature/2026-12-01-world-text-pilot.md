# Agent Note: 世界空间文字 T1 试点（未完成）

Status: proposed

## Problem

计划要求把世界空间 `TextMesh` 转成 TMP，并替换组件、重绑引用、生成 static SDF 字体。当前分支试图用 overlay bridge 走捷径，结果不满足 T1。

## Proposal

保留字体预设和截图工具作为调查材料，不把 overlay 接入真实 prefab。下一版按计划做组件替换、引用重绑、static atlas 和 TMP sprite tag，再重新采集 E6。

## 结论

本分支只验证了 TMP 字体预设、八语言资源和采样截图流程；它**不是**计划里的 T1 转换器，不能合并。计划要求替换 `TextMesh` 组件并重绑引用；当前实现保留旧组件，用子物体上的 `TextMeshPro` 叠加渲染。这正是 `TextSharpener` 注释里记录为已否决的 bridge 路线。

## 已做

- 用游戏已有的 CC Battle Cry / Angry Birds 字体生成八语言 TMP 预设；CJK 分别挂 ZCOOL、LXGW、Mochiy 回退。
- 为 main-menu 标题、PartButton 计数器、tooltip、LeaderboardEntry 排名和货币标签添加试点 overlay 和阴影；八语言、两种分辨率截图。
- 一个 Editor 转换器和一个可开关的截图工具；名字、旧脚本 GUID/字段、MessageDispatch 接收者顺序未改。

## 未做 / 阻塞

- 未替换组件、未用 `SerializedObject` 重绑 171 条 TextMesh 引用。
- 字体资产仍是 dynamic，不是 shipped strings 的 static SDF；没有 atlas 内存数据。
- 未转换 `<quad>` / `[snout]` 图标到 TMP sprite tag；货币图标的排版仍不对。
- 阴影仍各自作为 overlay，和旧阴影尺寸/模糊不一致。
- 八语言 E6 仍有 0.9–30.3 的平均差和最高 25% 超阈值像素，不能作为 glyph-edge 差异批准。
- 未改 `TextMeshLocale`、`TextMeshHelper`、`Tooltip`、`PartCounter`、`LeaderboardEntry` 的 TMP 路径；wrap/tag/locale refresh 没有按 T1 验收。

## 验收标准

T1 必须用同镜头、同 locale、同分辨率的 before/after E6 证明 anchor、baseline、tint、clipping、sorting、depth 和 hit-region 一致；八语言和 1×/2× 都要看。SDF 只允许 glyph 边缘抗锯齿、笔画粗细和少量 advance 差，且逐项列出批准。静态 SDF atlas 必须记录 padding、纹理格式和内存。名字是数据的引用重绑必须有清单。

## 风险

当前 overlay 会保留一份隐藏的旧 TextMesh 和额外 TMP renderer，性能、排序和事件路径都不符合 T1；八语言平均差 0.9–30.3，不能当 glyph-edge 差批准。动态字体在打包后仍依赖源 Font；CJK 回退、阴影、图标和运行时 wrap 尚未验证。继续沿这条路会重复 TextSharpener 注释里已否决的 bridge 设计。

## 备选方案

按计划做真正的组件替换和引用重绑；共享脚本加 TMP 分支并保留旧 TextMesh 分支；static atlas + TMP sprite asset；若时间不够，只迁一个无脚本的静态标签，不要把未通过的 overlay 接入真实 prefab。

## 下一步（需要重新设计）

按计划做真正的组件替换：先在临时副本上重建 owner 的 `RectTransform`/TMP 几何，再重绑所有入站引用；共享脚本增加 TMP 分支并保留旧 TextMesh 分支；字体改为按 locale 字符集预生成的 static atlas；图标 atlas 转 TMP sprite asset；最后用同镜头、同 locale、同分辨率的 before/after 重新采集并逐项解释 SDF 边缘差。
