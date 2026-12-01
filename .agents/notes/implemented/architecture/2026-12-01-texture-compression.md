# Agent Note: 纹理按平台压缩

Status: implemented

## Problem

`docs/research/build-size.md` 第 2～4 步：四张漫画页（`Comic_CakeRace`、`Comic_DailyChallenge`、`Comic_Maya_Intro_01`、`Comic_Maya_mid_01`）和转盘 `Wheel` 在所有平台都没有压缩（桌面 RGB24，iOS RGBA32），占 macOS 纹理的 48.75 MiB、iOS 的 62.58 MiB；两张游戏图集和两个奖励按钮开着 `isReadable`，每张多一份 CPU 副本。验收规则见[纹理质量门](../testing/2026-12-01-texture-quality-gate.md)：每张纹理过分数阈值，受影响的画面过 E6 截图对比。

原因不在格式设置：这五张图的边长都不是 2 的幂，又开着 mipmap，Unity 遇到这种组合时不管指定什么格式都不压缩。Maya 两页本来就有 ASTC 和 Crunch 的覆盖设置，构建里仍是 RGBA32/RGB24；同样设置的 2 的幂页面（`Comic_Maya_end_01`）都压缩了。块压缩格式（BC、ETC）还要求边长是 4 的倍数，CakeRace（1478）和 Maya Intro（1450）的高度也不满足。

## Decision

- **四张漫画页补成 2048×2048**：在图片顶端补上若干行顶行像素的副本，材质的 `_MainTex` 纵向缩放设为 原高度/2048（`Comic_CakeRaceIntro`、`Comic_DailyChallenge`、`Comic_Episode_6_Start`、`Comic_Episode_6_Mid`，都是这几页专用、只在各自过场里用的材质）。Unity 的纹理坐标以图片底边为 0，原来的像素行位置不变，旧坐标乘以这个缩放正好落在同一行上，所以每个分镜采样的仍是原来那些像素，没有任何重采样。缩放值 1478/2048 等都是二进制下精确的小数。补出的行是顶行的副本，和原来在顶边夹取（clamp）采样到的内容相同。着色器 `_Custom/Unlit_ColorTransparent_Geometry` 用 `TRANSFORM_TEX`，双三次采样用的 `_MainTex_TexelSize` 也与新尺寸一致。页面是 2 的幂，mipmap 保留，和其余 13 页漫画一样。
- **转盘** 用导入器的"放大到 2 的幂"（2048×2048），mipmap 保留；它在屏幕上缩得很小，E6 看不出差别。
- 格式：桌面 BC7（保留最高压缩质量），iOS 和 Android ASTC 6×6，Web DXT1（漫画）/ DXT5（转盘）。ASTC 6×6 和其余漫画页相同，分数远高于阈值，不需要更小的块。
- 关掉 `Ingame_Characters_Sheet_01`、`Ingame_Sheet_04`、`RewardVideoButton`、`RewardVideoButtonRetry` 的 `isReadable`：引用它们的只有渲染器材质；全部代码里读 CPU 像素的只有截图（读自己的渲染纹理）和地形控制图（自己创建、自己写）。
- `coin_background` 和 `PurpleCoin_background` 不在任何构建里（它们的材质没有被引用），这次不动。

## Alternatives considered

- **导入器"放大到 2 的幂"（漫画）** — 不改源图；但 Unity 自己的缩放滤镜偏软：在源图尺寸下只有 36.2～37.1 dB（Lanczos 放大再缩回是 42～44 dB），E6 在 1920 和 1440 下 DailyChallenge 明显变糊（平均差 1.29，超阈值）。
- **原尺寸、关掉 mipmap** — 1920 和 1440 下几乎与原来相同（平均差约 0.3），内存最小；但 960×540 这样的小窗口里画面比原来锐、细线有锯齿（平均差 1.45，超阈值），而且 1478、1450 的高度仍不能用 BC。
- **复制两行把高度凑成 4 的倍数** — 不重采样；但分镜的纹理坐标是按高度的比例算的，内容会错开最多半个放大后像素，E6 在所有尺寸都显示一圈边缘差异。
- **用 mip 偏移抵消拉伸造成的 mip 选择变化** — Metal 的采样器没有逐纹理的 LOD 偏移，设置后截图逐字节不变，而且糊的真正原因是 Unity 的缩放滤镜。
- **把源图用 Lanczos 重采样成 2048×2048** — 质量比导入器缩放好；但仍是整页重采样，补边加材质缩放是精确的。

## Consequences

- **收益**：四页漫画和转盘全部压缩，mipmap 和原来一样，画面与原来一致（E6 见下）；两张图集和两个按钮不再有 CPU 副本。构建前后的大小见 PR 里每个平台的 `measure.py --compare` 表。
- **代价与已知上限**：
  - 四页漫画的源图现在带着顶端的补边，材质缩放和图片高度绑在一起：换图时要保持原高度和补边，或同时改材质缩放。
  - `UnmanagedSprite` 只在编辑模式、网格缺失时用 `texture.height` 重算尺寸（`ResetSize` 和 `MapUVToTexture` 的非运行分支），补边后算出的高度会变；运行时用场景里存的尺寸和网格，不受影响。
  - 补边的页面比原尺寸多占一些显存（2048×2048 对 2048×1088～1478），但仍远小于原来的未压缩数据。

## Verification

- 用 Unity 自己的压缩器（`EditorUtility.CompressTexture`）在本机预先评估各格式：对已发布的纹理，结果与构建里读出的分数一致到 0.01 dB（`Comic_Maya_end_01` ASTC 6×6、`RewardVideoButton` 的 DXT5/ASTC/ETC2）。
- E6（Editor 离屏，macOS 目标和 iOS 目标各一次，1920×1080、1440×1080、960×540，前后各两次取噪声底）：桌面四页漫画和转盘平均差 0.18～0.32、超 24 级的像素不超过 0.001%；iOS（ASTC 6×6）在 1920 和 1440 下 0.45～0.84，960×540 下 Episode6_Mid 为 1.07（超过像素 0.08%），属于 ASTC 的均匀低幅误差，且 960×540 比任何 iOS 屏幕都小。主菜单的差异是按真实时间走的动画，两次"改后"运行之间同样大。

## 4096 图集（PR 3）

- `MenuAtlas`、`MenuAtlas2`、`IngameAtlas`、`IngameAtlas2`、`IngameAtlas3` 的源图是 4096×4096，此前没有平台覆盖，受 DefaultTexturePlatform 的 2048 上限，发布时只有 2048。按维护者的决定（"4096 atlases ship at 4096"），四个构建平台显式设 4096：Standalone BC7（强制最高压缩质量）、iOS 和 Android ASTC 6×6、WebGL DXT5，mipmap 保留（13 级）。DefaultTexturePlatform 仍是 2048，其余纹理不变。
- 成本（五张合计，编码大小即显存）：桌面和 Web 26.67 → 106.67 MiB（+80.00），iOS 11.91 → 47.45（+35.54），Android 26.67 → 47.45（+20.78，因为同时从 ETC2 换成 ASTC 6×6）。叠加纹理压缩系列 PR 2 的节省：桌面 +57.94，iOS −15.14，Android −22.66，Web +40.66。
- 质量（Unity 自己的编码器在 4096 下，对当前源）：BC7 44.61～48.82 dB，ASTC 6×6 39.56～43.15 dB，DXT5 38.73～42.03 dB，全部过 ui（0.98/38/0.95）和 world（0.97/36/0.93）阈值；对放大前原图的损失不超过 0.00186 SSIM 和 0.03 dB。最紧的是 DXT5 `MenuAtlas` 的 38.73 dB（ui 阈值 38）。
- 备选：
  - **继续 2048** — 大约是原版游戏的清晰度，但丢掉了 2× 放大的细节：`MenuAtlas` 对当前源只有 0.946 SSIM、0.824 tile；这正是要发 4096 的原因。
  - **桌面 DXT5** — 省一半（每张 21.33 → 10.67 MiB 带 mips），但 `MenuAtlas` 只有 38.73 dB，比 BC7 低 5.9 dB；桌面有 BC7 就用 BC7。
  - **ASTC 5×5 / 4×4** — 质量更高但更大（5×5 每张 10.26 MiB mip0，4×4 16 MiB），6×6 已经过阈值。
  - **Android 继续 ETC2** — `MenuAtlas` 36.78 dB，不过 ui 的 38。
  - **`MenuAtlas`、`MenuAtlas2` 关 mipmap** — 桌面省约 10.7 MiB，但要在 960×540 下另做 E6 证明固定尺寸 HUD 不出锯齿，本次不做。
- E6（Editor 离屏，macOS 和 iOS 目标，1920×1080、1440×1080、960×540，前后各两次取噪声底）：新图集让菜单和 HUD 明显更锐——图标和文字边缘的差值最大，不是位移或伪影（裁剪对照里放大器的玻璃高光、菜单零件图标都更干净）。macOS 菜单平均差 0.44～0.85，最大 0.504% 的像素超 24（`ui/main_menu` 在 1440 下，阈值 0.5%）；游戏内建造画面 0.17～0.25、开跑画面 0.14～0.21。iOS 菜单 0.24～0.68，全部低于 0.5%。`ui/loot_wheel` 和关卡建造画面在 iOS 上有转盘动画相位和建造预览落件相位造成的不可比差异（转盘停在不同的奖品上、预览还没落完），单列说明，不作为纹理差异；960×540 下两者与噪声一致。
