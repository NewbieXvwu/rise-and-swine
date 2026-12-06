# Agent Note: 把 Spine 动画烘焙成 Unity 原生动画并移除 Spine 运行时

Status: implemented

## Problem

42 个 prefab 用 Spine 3.4.02 做角色动画，仓库里放着反编译出来的 Spine 运行时源码（`Assets/Scripts/Assembly-CSharp/Spine/`、`SharpJson/`）。它的许可证（Spine Runtimes License v2.5）只允许"个人或内部使用"，公开分发源码供人修改需要 Esoteric 书面许可或修改者自备编辑器许可。这份源码是之前的作者反编译时一起带进来的，现任所有者接手时并不知情。旧版运行时也没有官方的 URP / Unity 7 支持。

## Decision

游戏通过 `SpineCompactPlayback` 播放由编辑器使用 Spine 3.4.02 和原版动画源烘焙出的紧凑数据，沿用原骨骼挂点、回调顺序和浮点求值顺序。第十批删除旧运行库、`SharpJson`、旧导入资产和依赖它们的烘焙器与参考测试。紧凑播放器保留逐位匹配的三角函数查表与近似公式。`Spine/Skeleton` 着色器仍被烘焙动画的材质引用，保留着色器、材质和许可说明。

调研报告：`docs/research/spine-baking.md`。

## 试点结果（2026-11-30）

- **第一次尝试（否掉）**：按 60 Hz 采样解算后的骨骼矩阵，把每条附件的 2×2 仿射写进 `SpineBakedRenderer`，用普通 `AnimationClip` 播放。顶点和 E6 都过了，但 data-only LZ4 是原数据的 15.6×（ElPorkado）和 6.0×（wheel），按体积否决。
- **现在的表示**：只在 `Assets/SpineBaked/` 下生成副本，原 prefab、场景和消费者不动；Spine 运行时仍在本 PR 中。compact 烘焙器从解析出的 timeline 直接生成通道，普通骨保留 Unity 原生 Transform 层级，由 `SpineCompactPlayback` 读取一个打包的 `*.bytes`。每个 track 存作者帧值和 setup data 值，共享 19-float `CurveTimeline.GetCurvePercent` 表，按 Spine 的区间判断和浮点顺序求值。附件不再有逐附件仿射字段。
- **连续播放语义**：任何播放都不重置 setup（与 Spine 的 `SetAnimation` 一致），track 第一个 key 之前保留当前值。旋转保留当前角并走最短路径（170° -> -170° 走 20°）。平移先加 setup 值和前一关键帧的值，再加插值增量。缩放先插值，再乘 setup 值。两者都在同一表达式里按轨道权重混合。时间、loop、事件和回调全部由移植的 `AnimationState` 决定，见下文“状态机移植”。
- **耳骨**：`Ear_L`、`Ear_R` 保留局部曲线并重新挂到根下；播放时用 Face 的完整变换算起点、用祖先旋转链算朝向，不再使用 60 Hz world track。
- **附件与颜色**：36 个 region 共享 35 份打包单位几何（UV、角点顺序、尺寸、偏移），运行时每个几何只建一次 `Mesh`；附件切换、槽颜色、draw order 和事件存进同一 clip；颜色按槽的浮点 RGBA 求值，渲染时再乘附件色并预乘（见下文）。
- **wheel**：唯一的 `bg` region 挂在 `BN_Shake` 下，没有仿射 helper。root 和 `BN_Shake` 只在 clip 有动画时烘焙 position/scale track；没有 track 的分量保留前一帧（与运行时一致）。播放用 `current += target - current` 和 Spine 的带符号角约减，放在原 `Update` 相位。parity 用真实 `SkeletonAnimation` + `SkeletonUtilityBone` 的 `AnimationState` 逐位比对所有局部 position/rotation/scale 分量，并覆盖保留前一姿态的 PopUp -> Shake 切换；全部相等。122 个 transform、4 个 Collider 和运动学 Rigidbody 都保留。
- **校验**：`ElPorkado_Idle` 在 1,127 个采样点、117,608 个顶点上最坏 **0.0567 px**、RMS **0.0201 px**；`Wheel_Parent` 两个剪辑 1,376 个顶点最坏 **4.77e-06 px**、RMS **1.22e-06 px**。颜色按 1/255 逐通道比对，Shock 的 4.8666 s 步进前后 0.00005 s 通过。packed playback 的 `Unlock`/`Unlock2` 各 1 个事件、合成 seam 的尾/头顺序、t=0 event、loop、最短角/首 key/平移缩放顺序都通过；wheel 全通道逐位比对通过。
- **E6**：`tools/screenshots/compare.py` 比较 8 张前后截图，0 失败；中位平均差 0.024，最坏 0.034（`wheel_PopUp` 起始帧 0.135% 像素超阈值，最大差 28）。
- **完整测试**：EditMode 41/41 通过；`PhysicsReplayTests.Strict` 在套件里 96.49 s。
- **实测 StandaloneOSX LZ4**：ElPorkado compact 纯数据 7,232 B，原 `ElPorkado.bytes` 7,312 B（0.99×）；wheel compact 纯数据 1,904 B，原 `Wheel_Parent.bytes` 1,840 B（1.03×）。维护者目标 ≤2×（14,624 B / 3,680 B）已明显低于上限。ear 改为局部曲线后 ElPorkado 从 14,272 B 降到 7,232 B。整组 prefab 依赖和未转换的 prize 子骨架不在纯数据目标内。
- **已知边界**：compact 路径只覆盖 region 附件；加权网格、FFD/deform 未验证。`BakeAll` 保留目录和 `.meta`，clip/prefab GUID 稳定；ElPorkado root prefab 内部 fileID 稳定，但 tile/wheel prefab 内部 fileID 每次仍会变。颜色只保留一份 4 顶点缓冲，变化时才上传。试点副本没接回真实 prefab/scene，`TextDialog`、`AnimatedButton`、`LootWheel` 的消费者迁移留到下一 PR。

## 验收上限（维护者）

迁移时，参考对照通过[第九批的验收常量](https://github.com/NewbieXvwu/rise-and-swine/blob/b61ee5503ba946b98023f04d1a032ecdd16ed5b8/Assets/Editor/SpineBake/SpineBakeAcceptance.cs)执行这些上限。第十批删除了依赖旧运行库的对照代码。

- **像素换算**：菜单由 `HUDCamera`（正交尺寸 10）绘制，2560×1600 屏幕上 1 个骨架单位 = `1600 / (2 × 10) = 80` 屏幕像素。episode tile 的 `EpisodeAnimation` 本地缩放是 2.5，所以 tile 的 1 个骨架单位 = 200 像素；wheel 的缩放是 1，所以是 80 像素。
- **纯视觉动画**：顶点位置 worst ≤ 0.5 px、RMS ≤ 0.1 px（上述屏幕像素），这同时约束帧间抖动。离散变化（附件切换、draw order、stepped 颜色、事件）必须在与 Spine 参考相同的 60 Hz 帧上；stepped 通道保持步进，不能变成斜坡。这两个试点没有 `DrawOrderTimeline`，检查遇到它会直接失败而不是悄悄压平；真正使用 draw order 的资产要先补曲线才能通过。颜色和 alpha 在步进边界之外 ≤ 1/255 每通道。循环接缝（0、duration 和前后采样）也满足同样的顶点/颜色上限，不能有 pop。E6 截图平均绝对差 ≤ 0.5（0–255），超过 `compare.py` 阈值的像素 ≤ 0.5%；任何超限帧都要人工看过后才能接受。
- **游戏性、输入和物理：精确**。Collider、Rigidbody、用于点击区域的跟随骨、转盘 spinner 读取的 transform、触发游戏逻辑或声音的事件顺序，都必须和原版同值、同更新相位、同顺序；`PhysicsReplayTests.Strict` 必须原样通过。试点用 wheel manifest 精确比对 transform、4 个 Collider 和运动学 Rigidbody，parity 还用真实 `SkeletonAnimation` + `SkeletonUtilityBone` 逐位比对跟随骨。
- **当前差距**：compact 跟随骨已由 `SpineCompactPlayback.Update` 在 `Update` 相位写，并和真实 `SkeletonAnimation` + `SkeletonUtilityBone` 逐位相等；真实菜单里的点击区域和固定步长转盘轨迹仍要在切换时验证。
- **体积预算**：后续减键和曲线共享花的就是这份视觉预算；约减容差从 0.5 px / 0.1 px / 1/255 推导，不能单独拍；步进边界永远保留。

## 实际切换（2026-12-01）

- **tile**：保留 `EpisodeButtonMM/EpisodeAnimation` 的 GameObject/Transform/fileID，用 `SpineCompactPlayback` 替换旧 `SkeletonAnimation`；它保留源 `MeshFilter`/`MeshRenderer`，把 36 个槽画成一张网格。烘焙的 `ElPorkado` 子层级和只存数据的 `SpineBakedRenderer` 放在它下面。renderer 在 layer 10，沿用源 `Default/0`；`EpisodeButton` 仍在同一路径加运行时 `SortingGroup`。
- **wheel**：保留 MainMenu 的 `LootWheel` 根、`LootWheelPopup`、Rigidbody、Collider、源 `MeshFilter`/`MeshRenderer` 和 `SkeletonUtility-Root/root/BN_Shake` 路径。删除 `SkeletonAnimation`、`SkeletonUtility`，在根加 `SpineCompactPlayback`，由它把烘焙的 `bg` 槽画成一张网格；跟随骨仍在原 `Update` 相位写。`root`/`BN_Shake` 上的 `SkeletonUtilityBone` 删除，由 compact follower 替代。
- **重烘稳定**：`SpineBatchCutover` 按路径更新现有对象；跑第二遍后 prefab/scene 字节一致。`EpisodeButtonMM` 根 `1602949316219397`、`EpisodeAnimation` `1589420968841751`、场景 `LootWheel` `285` 均保持。
- **E6**：匹配基线和候选的 1920×1080 `ui/main_menu`、`ui/episode_selection`、七个 level-selection 页面 10/10 通过；中位平均差 0.000，最坏 0.026（Episode6LevelSelection，最大通道 47）。第一次 main-menu 基线落在不同的菜单 idle 动画帧，已用同一帧的 `/tmp/e6-spine-before/1920x1080` 与 `/tmp/e6-spine-after-final` 对比，报告 `/tmp/e6-spine-report5/report.md`。
- **测试**：完整 EditMode 59/59；`PhysicsReplayTests.Strict` 91.0 s 通过；PlayMode 29/29 通过（14.6 s）。
- **混合**：follower 现在保留与 Spine 相同的持久骨骼值，并直接使用完整的 `bone += (data + previous + (next - previous) * curve - bone) * alpha` 表达式，不再先取整 target。真实 `AnimationState` 探针覆盖第 10、15、20、25、35、45 帧开始的 0.2 s PopUp->Shake，逐 fixed frame 比较 follower 位置/旋转/缩放，全部逐位相等；结束后的开始也覆盖了 completed-track 重启。
- **Open/可见性**：`TextDialog` 与 Spine 分支相同：`State.ClearTracks()` 后 `SetAnimation(0, "PopUp", false)`，第一帧 `Update` 才应用。
- **初始 attachment**：`MeshRenderer.enabled` 只表示整体可见（消费者的开关）；槽当前附件是 `SpineCompactSkeleton` 内部状态，`Awake` 时按 setup 写入，绘制成同一张网格。
- **真实流程 trace**：`WheelTraceTests` 走 SplashScreen -> MainMenu，暂停时间，raycast 真实 Spin 按钮，发送 Press/Release，seed 在点击 FixedUpdate 内立即设置，记录到 payout 结束，并断言奖励。每个 FixedUpdate 记录 root、rootBone、BN_Shake、Wheel Rigidbody、全部 root collider 和 `GuiManager.RayCast`。headless PlayMode 的 Update/Fixed 调度仍让两次运行相差一个 fixed step。四次自然调度、全新 Editor 会话（baseline 两次、candidate 两次）原始 trace 均不一致：baseline F 734/673、candidate 661/722，首次分叉 fixed 0/1/2，奖励均为 `Dessert:40`。因此该偏移是 harness 的 Update/Fixed 相位噪声，不是 cutover 时序变化；对齐比较才是验收标准。奖励断言已改为校验实际 inventory 变化，并加 seed 1 的 Part 奖励覆盖 Shake 路径。
- **trace 每次用新存档（2026-12-06）**：`Library/WheelTrace/Profile-<seed>` 原先跨运行保留。每次 Part 奖励解锁一个零件，下次 `GetRandomCraftablePartFromTier(Common, onlyLocked: true)` 只从仍锁定的普通零件里挑；集成 worktree 的 Profile-1 自 12-04 起把 72 个可合成的普通零件全部解锁，之后抽到的都是重复件，按 `part_salvage_rewards` 付 `Scrap:30`，测试从此每次失败。与同时合并的命名空间改动无关：存档键只用零件名；同一 main（f724bec5b）用旧目录得 `Scrap:30`，移走后连续两次得 `Part:1`。现在 `Run` 先删再建目录，并断言付奖前 scrap 和甜点都为 0。
- **AnimateColor**：`SpineBakedRenderer` 暴露 `AnimateColor`，cutover 复制它；Shock renderer 为 1，`pilot/tile_flash` 在 4.87 s 截帧，基线与候选平均差 0.0002。
- **工具**：试点工具和资源已删除。第九批历史中的 `SpineBatchCutover` 按路径更新图块和转盘层级及已有槽数据。
- **设置按钮**：cutover 还原了 NeatLayout 改动的三个位置（FacebookButton -4.5、FilmButton 1.5、TwitterButton -1.5）。
- **高密度 E6**：匹配的 2560×1600 `ui/main_menu`、`ui/episode_selection`、七个 level-selection 页面 **10/10 通过**，中位平均差 0.000，最坏 0.028（Episode6LevelSelection，最大通道 45）。菜单的 cross-promotion cart 是异步的；匹配基线使用没有 cart 的一次 capture（`/tmp/e6-review-before/2560x1600`），候选 `/tmp/e6-review-after/2560x1600`，报告 `/tmp/e6-review-report/report.md`。
- **事件**：`Unlock`/`Unlock2` 在 `CakeRace_MenuButton`，不在 `Wheel_Parent` 的 PopUp/Shake 里；MainMenu 现有订阅仍属于第三个 rig。compact wheel 没有 LockBreak 可重接；`EventFired` 已存在但没有 cutover 消费者。

## 状态机移植（2026-12-01，PR #140）

第一版 compact 播放器自己实现了播放、排队和回调，评审逐条找出它与 Spine 3.4 不同的地方（`Complete` 的帧位置、切轨漏发 `Start`、只能排一个后继、自然结束后仍持有条目、没有 `ClearTrack` 和多轨、没有时间倍率链、事件回调重入）。维护者决定不再逐个补症状，改为忠实移植：

- `SpineCompactAnimationState`/`SpineCompactTrackEntry`/`SpineCompactAnimationStateData` 逐行移植仓库里的 `AnimationState`/`TrackEntry`/`AnimationStateData`，只把 `Animation.Apply/Mix` 换成 `SpineCompactSkeleton.Apply`（烘焙 timeline 求值）。`SpineCompactPlayback` 对应 `SkeletonAnimation`：`Awake` 初始化并在有初始动画时 `Update(0)`，`Update` 推进并应用，`LateUpdate` 对应 `SkeletonRenderer.LateUpdate`。消费者把 `state` 换成 `State`，逻辑照旧。
- 颜色：槽颜色 timeline 存浮点 RGBA，按 `ColorTimeline` 求值和混合，渲染时乘附件色并按 `FillVerts` 预乘。附件 key 在烘焙时经皮肤解析（`Skeleton.GetAttachment`）。draw order timeline 现在也烘焙（批次 3–8 需要）。格式升为 2（`SBC2`）。
- 可见性：`MeshRenderer.enabled` 归消费者（整体开关）；槽当前附件是 `SpineCompactSkeleton` 内部状态。
- 渲染/排序：整个骨架在源 `MeshRenderer` 上画成一张网格（每个已绘制槽一个 quad，材质变化时增加 submesh），对外仍是一个 renderer/排序值；draw order 是网格内 quad/submesh 的顺序。没有逐槽 renderer、深度带或 `SortingGroup`。
- 验证：`SpineBakeCallbackParity` 让真实 `SkeletonAnimation` 和烘焙播放器执行同样的命令与帧步长，逐帧比对状态级和条目级回调、轨道条目（逐位）和姿势：97 个场景、647 个回调全部一致。端到端宝箱测试覆盖弹窗（关闭按钮、Esc）和关卡内停时打开。记录见 `docs/research/spine-bake-batch-1.md`。

## 迁移批次

[批次计划](../../../../docs/research/spine-bake-batch-plan.md) 从普通图块推进到换肤、变形和约束，最后转换转盘与共用弹窗。编辑器对照、旧导入资产和烘焙工具留在第九批历史中。第十批在删除参考实现前，用独立三角函数与旧运行库完成了 1,829 个连续播放场景的逐位对照。

## 骨骼逐位对照与工坊皮肤

SBC7 存储 Spine 算出的原始 region 角点和骨骼长度。角点及 UV 按浮点位模式去重。运行时直接用骨矩阵变换角点，加权网格则按原影响顺序累加。角点先归一化再还原会改变顶点，舍入去重也会合并本来不同的几何。ElPorkado 同步重烘，恢复旧 SBC2 未保存的耳骨缩放继承标志。

工坊烘焙全部皮肤。附件轨保留原始键，由播放时的当前皮肤及默认皮肤解析。工坊初始使用 Normal，外星转换设置 Alien 后重新初始化，沿用原版换肤和附件选择的顺序。约束的时间轴仍按各自类型索引。求解顺序照 Spine 3.4 的缓存读取骨骼和目标，同深度的 IK 后声明先执行，然后处理路径和变换约束。路径长度间距与链末端计算都使用骨骼定义的长度。

切换工具在移除旧组件前记录序列化引用，再将其回填为新播放器。固定样例同时验证类型已迁移的引用可以回填，以及仍为旧类型的字段会中止迁移。引用检查使用 Unity 的序列化视图读取预制件及运行模式冒烟测试已加载的场景，检查播放器、材质和骨骼驱动的引用目标类型。逐帧对照加入 UV、三角形索引、材质及骨骼缩放符号。工坊测试沿实际场景中的骨架层级检查旋转父节点下的挂点。父节点旋转时，即使当前动画帧没有写入骨骼，也要按 Spine 的世界矩阵更新不继承旋转的挂点，避免它沿用上一帧的局部旋转。

烘焙骨骼的查找与复制在嵌套播放器处停止，避免同名骨骼被重新挂到外层播放器。仓库没有 SBC6 动画文件，读取器去掉了这版的迁移分支。材质缓存以预制件的实际材质初始化，确保首帧无附件时能清掉旧材质。转盘试点预制件也接上了紧凑版奖励播放器，修复原先指向旧组件的字段。

`SpineBakeCallbackParity` 覆盖 26 套重烘骨架，在排队、混合及回调重入期间逐帧比较每根骨骼矩阵的浮点位模式。CakeBar 播放“对手吃蛋糕 → 玩家吃蛋糕 → 开场”时，拆开的缩放插值与混合表达式引入提前舍入，使第 5 帧 `root/BN_L_Frame` 的矩阵分量 `a`、`c` 各相差一个最低有效位的单位（ULP）。缩放、平移和旋转沿用 Spine 3.4 的完整表达式与运算顺序，以保留原版的浮点结果。

## 宝箱、号角与高原骨架

主线的 SBC7 已存储皮肤和原始角点，包含变形的动画文件使用 SBC8。非加权网格以关键帧值替换原始坐标，加权网格则按每次骨骼影响读取一对位移。变形轨道按原附件身份匹配网格，包括继承父网格变形的链接网格。变形缓冲随槽位附件变更清空，重置初始姿态时同名附件也重新绑定。首次写入只把当前轨道的混合权重设为 1。

宝箱播放器由 `SpineCompactLootCrate` 标记定位，奖励插槽沿用原对象并随烘焙骨骼更新。换肤后缺少的附件通过默认皮肤查找，默认附件只保存一份。切换工具回填赛季结算与两种宝箱槽位弹窗的播放器引用，无法确定目标时终止保存。

蛋糕赛结算按旧数组逐项迁移六个号角，保留第一个号角的事件订阅。主菜单转盘领奖也使用紧凑号角，试点转盘预制件继续使用其原有播放器。连续对照逐位检查槽位的变形缓冲和网格顶点，并在开箱动画的采样时间上覆盖七种宝箱皮肤的双向切换。

## 转盘与共用弹窗

第九批在主线核对到 18 个预制件和一个场景仍挂着 Spine 组件。17 个游戏预制件与主菜单的 `SettingsPopup` 使用 `Wheel_Parent`，转盘试点预制件还带有旧星星和号角播放器。共享烘焙保留 `SkeletonUtility-Root/root/BN_Shake`、现有变换和碰撞体。转盘试点接入现有的星星、号角及奖励动画。编辑模式引用检查和场景冒烟检查拒绝再出现旧的 Spine 组件。

运行模式的引用检查覆盖所有已加载场景和 `DontDestroyOnLoad`，包括移入后者的主菜单转盘。测试临时清空真实转盘播放器的动画文件引用，确认检查会报错后立即恢复。预制件与场景检查同时遍历嵌套字段及数组元素。骨骼覆盖的 `Source` 为空时使用骨骼自身。

工坊迁移曾丢掉三档收藏完成提示对 `Lamp1`、`Lamp2`、`Lamp3` 的绑定。三档分别集齐后仍等待一帧，再由对应的紧凑覆盖驱动把灯移到世界坐标 `(10000, 0, 0)`。实景测试逐档写入收藏进度，检查同帧位置不变、次帧灯移出画面以及未集齐的灯保持原位。播放器的变换表和渲染槽遍历都在嵌套播放器边界停止。

## Alternatives considered

- **在第一版播放器上逐个修补评审问题** — 改动小；但每修一处都要重新推导 Spine 的时序，评审列出的七类 P1 说明这条路会一直漏，维护者否决，改为逐行移植状态机。

- **维持现状并注明许可条款** — 工作量最小；但许可问题和 Unity 7 兼容问题都还在。
- **换成同版本官方 spine-unity 源码** — 代码更干净；许可问题与现状相同。
- **换成最新 spine-unity 4.3** — 有 URP 支持；但 4.3 读不了 3.4 的导出，需要原始 `.spine` 工程重新导出，而我们没有。

## Consequences

转盘的骨骼、碰撞体、运动学刚体和两类奖励由参考对照与实景测试覆盖。现有工程继续用引用守卫检查动画、挂点和材质，并用离屏截图检查渲染。工坊三档收藏齐全提示及其灯骨行为由实景测试覆盖。模组无法直接导入原始 Spine 文件，重跑旧运行库对照需要第九批源码。仓库历史仍保留之前的运行库和导入资产，烘焙动画及保留代码的来源见许可说明。
