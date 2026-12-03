# Agent Note: 每关截图对比（E6）

Status: implemented

## Problem

渲染改动（换渲染管线、改着色器、改相机）会悄悄改变画面，而物理回放测试只看物理，看不到画面。需要一个能在改动前后对比全部界面和全部关卡的验收手段，它的结果又不能被动画、随机数、网络和存档状态这些与渲染无关的变化淹没。

## Decision

- `Assets/Scripts/Assembly-CSharp/Desktop/ScreenshotCapture.cs`（只在开发版和 Editor 里编译）按固定顺序走完开屏、主菜单、设置面板、章节和关卡选择、蛋糕赛菜单、作弊面板、过场动画、每个关卡的建造画面，以及每个关卡按自身一星蓝图开跑 0.5 秒后的画面（沙盒关没有一星蓝图，不跑）。
- 截图专用模式把每帧固定为 0.02 s（`Time.captureDeltaTime`），加载时冻结游戏时间，每个目标前重设全局随机数和粒子种子，等每日挑战初始化完，用自己的存档并在每次运行前清空，静音、关垂直同步、关开发控制台。`GameTime` 的时钟覆盖在截图结束时清除。
- 主菜单等载具生成，蛋糕赛菜单等加载遮罩结束，然后开始计算固定帧数。等待期间，海岸泡沫的游戏时钟和蛋糕赛云层的实时钟均停止。主菜单及其对话框、制作人员名单取景时把装饰载具留在生成姿势，避免物理碰撞带动背景相机。制作人员名单从滚动组件首个启用帧固定列表位置和循环动画。离屏渲染按原有排序层、顺序和深度绘制，并以层级顺序打破半透明网格的排序并列。
- 两种取帧方式：Editor 离屏合成（`--editor`，可在 batch 模式和锁屏下跑），和开发版播放器读真实后台缓冲（`--app`，需要解锁的桌面）。
- Editor 离线采集同时跳过登录和联网探测，避免主菜单商店的免费箱标记随探测完成时机出现。
- 蛋糕赛先确认控制器已初始化锁定状态，再读取加载遮罩。赛季奖励等待弹窗或交互时，普通菜单目标立即报告加载失败。三个启动步骤中任一超时都会写入失败清单并停止整轮采集。子协程失败会释放父协程，对话框和临时赛制用 `finally` 清理。
- 制作人员名单沿用目标入口的随机数种子。滚动与循环动画从组件首次启用开始计帧，同一编辑器编译内用新存档复跑时，288 对旧版截图逐字节相同。
- `tools/screenshots/capture.py` 要求播放器退出码为 0 且写出新的 `capture.json`；`capture.json` 记下应拍的镜头（`expected`）和没拍成的镜头及停在哪一步（`failed`）。子协程失败或等待超时会结束整个目标，跳过该目标的 PNG。拍摄和对比命令都返回非零状态，即使旧运行留下了同名截图。
- `compare.py` 规则：拍摄方式（模式、尺寸、图形设备、画质选项）不同就拒绝对比；任一方缺图都算失败，两方都缺也算；等待超时或场景、关卡状态不一致的一对不可比，也算失败；用两次同版本运行的差异作噪声底（`--noise`），噪声报告的像素阈值必须一致。
- 世界空间文字转换（[T1 试点](../feature/2026-12-01-world-text-pilot.md)）的验收用 `text/` 目标（提示框、零件和甜点计数、排行榜、玩家页金币、换语言后的主菜单）。T2 加了按区域的 `text/<区域>/` 目标（如 `text/menus/` 打开主菜单的各个对话框）。每次截图同时写 `text-samples.json`，记下每个文字（`TextMesh` 或 TMP）在每张图里的屏幕矩形；`text_pairs.py` 按它裁切前后两次运行并报告平均差、超阈值比例、平坦区差异（`% flat`）、对齐位移和 bounds 差。`-rs-capture-locale` 指定语言，`-rs-capture-sharp-text` 指定 `TextSharpener` 开关，`-rs-capture-offline`（仅 Editor）不登录。语言和 `sharpText` 记在 `capture.json` 的 `options` 里，所以 `compare.py` 不会拿不同语言的两次运行做对比。在此之前的运行没有这两项，`compare.py`（`run_settings.py`）按当时的默认值补齐：锐化开、`en-EN`，旧基线仍可直接对比；`tools/check.py` 运行 `test_run_settings.py`。纹理压缩（[comics and wheel](../architecture/2026-12-01-texture-compression.md)）另外加了蛋糕赛和每日挑战两段过场（`cutscene/CakeRaceIntro`、`cutscene/DailyChallenge`）和转盘弹窗（`ui/loot_wheel`），放在世界文字目标之后，前面目标的时序不变。`LootWheelPopup.Open()` 最后播放的 `CommonAudio.jokerLevelUnlocked` 在游戏数据里没有赋值，会抛 `UnassignedReferenceException`（此时弹窗已经打开），截图工具只记一条警告。
- 图片不进仓库（没有 LFS），`baselines/*.json` 只记每张图解码后像素的 SHA-256 和拍摄设置，可以按记录重建并核对。

## Alternatives considered

- **把截图提交进仓库** — 最直观，评审时直接看图；但每次全量约 1100 张，仓库没有 LFS，每次重录都会让仓库膨胀。
- **只用播放器截屏** — 拍到的就是玩家看到的；但 macOS 在锁屏或窗口被遮挡时不再绘制播放器，无人值守跑不了，所以 Editor 离屏合成是主路径，播放器截屏只用来抽查。
- **只比哈希** — 最简单；但菜单里有按真实时间走的动画，开跑画面受物理混沌影响，哈希每次都不一样，必须有带噪声底的数值对比。

## Consequences

- **收益**：渲染改动有了覆盖全部关卡的数值证据，迁移 URP 时靠它找到了 `MaskOverlay` 环境光项丢失的问题，交叉审查发现的独自绘制的 Base 相机没被锐化的问题，也是靠它确认修好的。
- **代价与已知上限**：一对完整运行（两种尺寸）在 Editor 里约 23 分钟。开跑画面本质上有噪声：物理碰撞顺序会放大微小差异；两份基线是在[关卡拆除事件修复](../bug-fix/2026-11-30-level-teardown-events.md)之前拍的：离开 1-11 后旧关卡的游戏模式一直挂在 `UIEvent` 上，HUD 状态随 Editor 会话而不同，夜间关 6-06～10、6-21～25、6-36～40 的开跑镜头在大多数完整运行里于 "start" 一步失败。修复后这些镜头都能拍到；拿新运行和这两份基线比开跑画面时要靠噪声底和人工看图，开跑画面能否改用严格阈值待重拍基线后再评估。离屏合成看不到 IMGUI 和最后一步拷到屏幕的过程，这部分只能靠播放器截屏检查。

## Verification

- `python3 -I tools/screenshots/capture.py --editor --project-path . --out <目录>`，再用 `compare.py` 对比；`manifest.py check <目录> tools/screenshots/baselines/birp.json` 核对基线。
- 使用说明和已知噪声来源见 `tools/screenshots/README.md`。
