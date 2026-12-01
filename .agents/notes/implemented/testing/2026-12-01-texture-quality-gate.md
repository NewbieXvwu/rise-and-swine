# Agent Note: 纹理压缩的验收工具与阈值

Status: implemented

## Problem

`docs/research/build-size.md` 第 2–4 步要按平台重新压缩纹理（漫画和未压缩 UI、按类别的格式与 mip、选择性 4096 菜单页）。维护者的验收规则是画质不能低于原版：仓库里的纹理是 AI 放大 2 倍后的版本，原版（放大前）在放大提交的父提交里，被历史重写删掉的 11 张大图在 `~/rs-logs/history-rewrite/original-textures/`。改任何导入设置之前，需要一个工具读出 Unity 真正为每个平台编码出来的纹理，逐张和源图、原版比较，并且阈值要在看到数字之前定下。

## Decision

- `tools/texture-quality/measure.py` 直接读 CI 发布的播放器包（macOS ZIP、iOS IPA、Linux tar.gz、Windows ZIP、Android APK、Web ZIP）：用 UnityPy 读出播放器文件和资源包里的每个 `Texture2D`，用 texture2ddecoder 解码 mip 0（RGB24、RGBA32、BC1/BC3/BC7、Crunch、ASTC、ETC2 都覆盖）。这是游戏实际加载的编码数据，不需要打开 Unity。
- UnityPy 1.25 还读不了 Unity 6000.7 写出的两样东西，工具里打了补丁：UnityFS 9 的块记录多了 64 位偏移且块按 16 字节对齐，要按偏移读块；资源包的类型树是格式 33（"mhtt" 块，共享子树），整段跳过（前面的序列化大小给出终点），对象改用 UnityPy 自带的类型树读，和播放器自身不带类型树的文件一样。UnityPy 声明的 `fmod-toolkit` 依赖内含专有的 FMOD 库，只用于导出音频：`--no-deps` 安装，导入时放一个空模块占位。
- 分数：对当前源图（放大后的 PNG），在源图尺寸下算 SSIM（高斯窗 11、σ 1.5）和 PSNR，分别对叠在白底、叠在黑底的 RGB 和 alpha 算，取最差；另算每个 256×256 非透明块的最低 SSIM，防止大图集里一个坏掉的字形被平均掉。对原版（有的话），在原版尺寸下算"损失"：未压缩源图缩到原版尺寸对原版的分数，减去构建结果缩到同尺寸的分数，这样放大本身和原版的差异不计入，只计压缩和尺寸上限带来的部分。缩放在线性光、预乘 alpha 下做（Lanczos）。
- 阈值写在 `classes.json`，按类别（UI、漫画、Spine、世界、背景、地形填充、地形边、引擎），在测量任何纹理之前提交（`68fc20a7`），之后没有改过；README 写了每类的理由。对原版的损失上限是 SSIM 0.01、PSNR 2 dB。
- 看到基线之后加了一条规则（维护者批准，记在 README 的"Changes after the baseline"和 `classes.json` 的 `psnr_visible_below`）：构建结果对原版在 40 dB 以上时，不计 PSNR 损失。起因是四张 32×32 的轮廓纹理（`Border` 等）源图和原版完全相同（99 dB），构建结果 48 dB，算出 11.87 dB 的"损失"，但 SSIM 损失不到 0.0003，肉眼看不出。这条规则同时让另外七张桌面纹理（对原版 44–47 dB）和 Android 的 `Background_Maya_Sheet_01`（47.8 dB）变为通过；基线低于阈值的数量：macOS/Windows/Linux 53→42、Web 50→39、Android 43→41、iOS 23 不变。
- 第 4 步：MenuAtlas、MenuAtlas2、IngameAtlas 1–3 按 4096 源尺寸、用各平台压缩格式发布（维护者要求保住放大后的细节，2048 只大致等于原版、对源图不达标），单独报告各平台的包体和显存代价。
- 当前构建的六个平台报告作为基线提交在 `tools/texture-quality/baselines/`，后续每个改设置的 PR 都用 `--compare` 给出前后对比，并附受影响画面的 E6 截图。

## Alternatives considered

- **在 Unity 编辑器里按平台导入后用 GPU 读回** — 用的就是 Unity 自己的解码；但要为每个平台切换目标并重新导入，每个工作树还要 10 GB 以上的 Library，而 CI 已经为每个平台构建好播放器。直接读播放器包，测的正是发布出去的数据。
- **只和当前源图比较** — 最简单；但当前源图是 AI 放大的，压缩结果和它比只说明"像不像放大图"，不能回答"是否不低于原版"。两者都比，原版那一侧按损失计。
- **只和原版比较** — 直接对应维护者的规则；但 140 多张里只有一部分有原版，其余仍需要和源图比；而且只看原版尺寸会放过放大后细节的损失。
- **看到基线数字后再定阈值** — 可以让当前构建刚好通过；但那样阈值就是在描述现状，而不是质量要求。维护者要求先定阈值。唯一的例外是上面的 40 dB 规则，它修的是度量本身的假象（源图等于原版时 PSNR 损失被放大），不是为了让某张图过线，并且如实记录为看到基线之后的改动。

## Consequences

- **收益**：每个纹理设置的改动都有逐张、逐平台的客观分数和前后对比，并且能追溯到改动前定下的阈值。
- **代价与已知上限**：当前构建本身就有不少纹理低于阈值（加 40 dB 规则后 macOS/Windows/Linux 42 张、Web 39、Android 41、iOS 23），主要是 4096 的菜单和游戏图集在构建里被限制到 2048（MenuAtlas SSIM 0.946、块 0.82），以及部分成就图标和几页 Crunch 漫画。它们对原版的损失很小（MenuAtlas 0.0023），说明 2048 上限大致等于原版清晰度、但丢掉了放大后的细节；维护者已决定第 4 步按 4096 发布。UnityPy 的两处补丁只针对 Unity 6000.7 的格式，升级 Unity 或 UnityPy 后要复查。像素分数抓不到动态和缩放下的问题，所以仍要看截图。

## Verification

- `measure.py --self-test`：同图得 1 和 99 dB；σ 0.05 噪声约 26 dB；alpha 为 0 处的颜色不计；小块损坏让最低块分数低于整体；渐变放大再缩小保持；对原版 48 dB 时不计 PSNR 损失、30 dB 时计。
- 用 CI 产物（macOS Release run 46533904672、Linux Unity run 46533909650、发布 macos-46518461774 的 iOS IPA）跑出六个平台的基线：各 198 张纹理，各类别编码大小与研究文档一致（macOS 背景 77.58、漫画 45.00、世界 33.44 MiB；iOS 合计 176.31 MiB）。抽查漫画解码图的方向和画面正确。去掉 `fmod-toolkit` 的环境重跑 iOS，报告逐字节相同。
