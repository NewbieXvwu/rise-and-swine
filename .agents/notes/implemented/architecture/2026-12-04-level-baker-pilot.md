# Agent Note: 关卡烘焙试点：烘焙器、BakedLevelLoader 与初始化顺序

Status: implemented

## Problem

模组架构（[可模组化架构](../../proposed/architecture/2026-11-29-modding-architecture.md)，`docs/architecture/modding.md` 的 I3 与里程碑 4）要把 277 个关卡从 Rovio 的私有二进制格式（`*_data.bytes`，`LevelLoader` + `ObjectDeserializer` 按字符串名反射赋值）换成 Unity 原生的关卡 prefab，之后才能删掉 `ObjectDeserializer`、`.bytes` 和 [`[LevelDataName]` 别名](2026-12-01-level-data-name-aliases.md)。物理手感是第一原则，关卡对象在什么状态下醒来（Awake/OnEnable）、PhysX 里的刚体和碰撞体在哪里被创建，都可能改变物理。全量转换之前必须用三关试点证明：烘焙出来的关卡与二进制关卡在严格回放里逐位一致，并弄清初始化顺序里到底哪些东西影响结果。

## Decision

### 烘焙器（`Assets/Editor/LevelBake/`）

- `LevelBaker.Bake` 不重写关卡格式，而是在编辑模式的临时场景里运行游戏自己的读取代码：`LevelLoader.ReadForBake` 走与 `Awake` 相同的 `ReadLevel`，差别只经过 `LevelLoader.IBakeSession`（创建可保存的 prefab 实例、汇报每条记录、不发 `OnDataLoaded`、编辑模式用 `DestroyImmediate`）。`ObjectDeserializer.Observer` 汇报每个被设置的名字去了哪里（字段、属性、别名、引擎分支、被游戏丢弃）以及引擎组件上每次赋值的确切输入。游戏里这两个钩子都是 null。
- 非地形记录保存为模板 prefab 的嵌套实例加 prefab overrides，引用指向同一批资产，模板以后的改动也会同时到达二进制路径和烘焙路径。实例在读取期间一直处于未激活状态，烘焙中不运行任何 Awake/OnEnable，保存的是"模板 + 关卡数据"。
- 地形记录按游戏的方式读取（`e2dTerrain.OnEnable` 照常运行），保存为普通对象；运行时生成的网格、材质和控制纹理存进 prefab 旁边每块地形一个的 `.asset`，名字保持运行时的名字（`MeshCombine` 按材质名合并地面网格）。`e2dTerrain` 存为禁用：网格已存在时它的 `OnEnable` 会用关卡格式从未存过的曲线数据重建控制纹理，并写进已保存的共享材质。地形的 `MeshCollider` 存为禁用，由加载器在记录末尾启用，与二进制加载器一致。
- 烘焙根对象未激活：Prefab Mode 里不会运行 `[ExecuteInEditMode]` 的初始化（`Bridge` 在编辑模式下会重建桥板）。
- 烘焙失败即停（`LevelBakeReport`）：读取器打出的错误（包括它读不懂的值类型或对象级块、找不到的名字，这些现在都会记错误日志）、任何源资产被弄脏、无法重放的引擎值（字段分支也上报引擎组件上的赋值）、数据新增的组件不在审过的名单里（只有 `CameraPreview`：binary 路径在放置之后才加组件，它的 Awake/OnEnable 在记录的位姿和名字下运行，烘焙路径随记录一起醒来）、带物理组件却会被 Transform setter 改写的模板旋转、记录之间的引用、通过只写属性设置的值和 `[SerializeReference]` 值（读不回来，无法核对）、以及保存再加载后任何一个序列化属性（浮点逐位）或被设置成员的值发生变化。失败的烘焙把它写过的 prefab、地形资产和报告恢复原样，不改 loader 的引用，报告写到 `Library/LevelBake/`。报告 `<关卡>.bake.md` 列出每条记录、每个被设置的名字、被游戏丢弃的名字、数据新增的组件、地形资产，以及 `ObjectDeserializer` 读不到的覆盖文本（遇到它不消费的块就停下，例如 `HingeJoint` 的值；游戏从未应用这些文本，烘焙也不包含它们）。
- 烘焙器把关卡的烘焙位置写进 loader prefab 的 `m_bakedLevel`；试点关卡不在 episode bundle 里，所以写的是项目路径，只有 Editor 能加载（`BakedLevelLoader.LoadAsset`）。

### 运行时（`LevelLoader.DataSource`、`BakedLevelLoader`、`BakedLevel`）

- 每个关卡的 loader prefab 有一个开关 `m_dataSource`：`Bytes`（默认，全部 277 关）或 `Baked`。`LevelLoader.EditorDataSourceOverride` 只在 Editor 里存在，供截图强制选源；回放测试改用 loader 副本上序列化的开关。`Bytes` 路径执行的 Unity 调用与改动前完全相同。加载烘焙关卡时 loading 标志在 `finally` 里复位，烘焙关卡加载失败不会让下一关的 `LevelManager`、`Bridge` 一直等不到 `OnDataLoaded`。
- `BakedLevel` 在烘焙 prefab 的根上按二进制加载器的深度优先顺序列出记录；记录下标就是 `DynamicObject.LoaderRecord`。`BakedLevelLoader` 在同一个 loading 标志下逐条实例化记录，从不一次实例化整个 prefab；分组记录用与 `ReadParentObject` 相同的调用创建。
- prefab 记录按二进制加载器对它做过的事重走一遍：在未激活的 staging 父对象下复制，设回模板根的本地位姿和模板的引擎值（`TemplateValues`），改名为 `<模板名>(Clone)`，在场景根激活（Awake/OnEnable 在这里运行）；改回记录名后用与 `LevelLoader` 相同的 `parent`、`position`、`rotation = Quaternion.Euler(...)`、`localScale` 调用放置；再按数据顺序重新设置关卡的引擎值（`LevelValues`：Transform 本地位姿、`BoxCollider` 中心与尺寸、`Rigidbody.isKinematic`、`Behaviour.enabled`、相机与粒子的值）；然后设置 `LoaderRecord`、对有覆盖的记录发 `OnDataLoaded`、启用地形碰撞体。每条记录结束时检查最终本地位姿与烘焙值逐位相同，不同就报错。
- `BakedLevel.EngineMember` 与 `LevelLoader.DataSource` 以整数存进 prefab，关卡数据把 `LevelLoader.DataType` 存成字节，`tools/namecheck` 的 `baked-level-enums` 快照禁止重排或改号。

### 初始化顺序：试点查到的事实

- **PhysX 记住创建时的位姿。** 第一版直接在最终位置实例化烘焙对象，`episode_6_level_24` 的两条哈希就变了：`ActivatedHingeDoor` 的门被创建在最终位置，而二进制加载器把门创建在模板位姿后再旋转移动。PhysX 用世界坐标下的形状位姿计算质心与惯量，最低位舍入不同（质心 x `36000000` 对 `37000000`，惯量、`HingeJoint` 自动计算的 `connectedAnchor`、刚体位置差 1 ulp），压力按钮和风扇碰撞体的包围盒也差 1 ulp。按上面的顺序重走模板位姿和引擎值之后，五次尝试的完整物理轨迹（第 1 步前每个刚体、碰撞体、关节的全部参数，以及 120 步里每个刚体每步的位姿与速度）逐字节相同。所以"Awake 的时机"不是唯一风险：引擎值必须走与二进制加载器相同的设置序列，不能直接从最终值开始。
- **Awake 读名字。** `Challenge.Awake` 按 GameObject 名字排序本关的挑战并编号，所以副本醒来时名叫 `<模板名>(Clone)`，与二进制加载器的副本相同。
- **Transform setter 会归一化旋转，`Instantiate` 不会。** 模板位姿用 setter 设回，`Flower6`、`GoldLid01` 的模板旋转（`0.7071069, 0.7071068`）因此会变最低位；它们没有刚体、碰撞体或关节，报告里记为说明；带物理组件的记录遇到这种模板旋转时烘焙失败。
- **MonoBehaviour 字段在 Awake 时已是关卡值。** 二进制加载器的副本醒来时还是模板值，关卡值在 Awake 之后才写入。三关里被设置的字段（`ActivatedHingeDoor`、`PressureButton`、`Collectable`、`Bridge`、`PositionSerializer`、`Fan`、`LevelManager`、`TimeChallenge`、`UnmanagedSprite.m_textureWidth/Height`、`CameraPreview`）都不在 Awake/OnEnable 里读取，而是在 `OnDataLoaded` 或更晚，两条路径时刻相同。`UnmanagedSprite.Awake` 读 `m_spriteWidth/Height` 等，试点关卡没有设置它们。
- **数据会新增组件。** 每关 `CameraSystem` 的 `GameCamera` 都由数据加上 `CameraPreview`（模板上没有）。二进制路径里它在其余对象激活之后才创建，烘焙路径里它随记录一起激活；它的 Awake 为空，也不是物理组件。
- 竞速关的 `TimeChallenge.m_targetTime` 被烘焙成当前字段名 `TargetTime` 的 prefab override：H3 改名与烘焙可以并行，`[LevelDataName]` 随 `ObjectDeserializer` 一起删除。

### 试点关卡

- `episode_6/episode_6_level_iii`：有蓝图的关卡里地形最多（51 块，39 块带碰撞，6841 个填充顶点）。
- `episode_6/episode_6_level_24`：`OnDataLoaded` 里完成初始化的对象最多（3 座 `Bridge`、4 扇 `ActivatedHingeDoor` 与压力按钮、`Collectable`、带 `BoxCollider` 覆盖的 `Fan`、`isKinematic` 覆盖的 `DynamicBoxChallenge`），也是 `-nographics` 下 `ActivatedHingeDoor` 1 ulp 差异的关卡之一。
- `episode_race/level_race_02`：竞速关（`m_raceLevel`，两个 `TimeChallenge`，12 个 TNT 箱）。竞速关只有 one-star 蓝图，三星槽在基线里本来就缺；沙盒关没有蓝图，回放测不了。

## Alternatives considered

- **在 Play 模式里烘焙，保存 Awake 之后的状态。** 最贴近运行时；但 Awake 的副作用（`UnmanagedSprite` 的运行时网格、事件订阅、`Slingshot` 新建的子对象）会被存进 prefab，运行时 Awake 再跑一遍就重复或共享了原本每个实例一份的网格。
- **把所有记录展开成普通对象（不用嵌套 prefab）。** 烘焙最简单；但关卡 YAML 约为现在的十几倍，模板改动也不再同时到达烘焙关卡，二进制路径与烘焙路径会分叉。只有地形这样展开，因为它的网格、材质和子对象本来就全部由数据决定。
- **直接在最终位置激活烘焙对象（第一版）。** 代码最少，地形关和竞速关也确实逐位一致；但 `level_24` 的铰链门证明 PhysX 状态取决于创建位姿与之后的移动，见上。
- **从模板实例化，再用反射或 `JsonUtility` 把烘焙值拷回去。** 能让 Awake 看到模板值；但等于把按名字反射的关卡格式换个外壳保留下来，正是烘焙要去掉的东西。烘焙路径只对少数类型明确的引擎值重放设置。
- **在 Instantiate 时激活、事后改名。** 少一层 staging；但 `Challenge.Awake` 会按记录名而不是 `<模板名>(Clone)` 排序。

## Consequences

- **收益**：三关的烘焙 prefab 在严格回放里与二进制路径逐位一致（下表），完整物理轨迹逐字节相同；默认路径不变（`PhysicsReplayTests.Strict` 全部 277 关仍与基线一致）；报告逐条说明每个关卡值去了哪里。
- **代价**：仓库体积。三关烘焙产物 7.7 MB（gzip 后 1.15 MB），对应 `.bytes` 0.6 MB；按 `.bytes` 总量 24 MB 估算，全量约 300 MB 文本、打包后约 45 MB。其中地形 `.asset` 约占 60%，prefab 里每条记录有 3 条 `m_LocalEulerAnglesHint` override。截图对比只能证明在噪声范围内一致：截图工具本身两次二进制运行就有差异（构建界面零件按钮背景青色或灰色、桥绳摆动），烘焙运行与二进制运行的差异和两次二进制运行之间的差异完全相同。
- **全量转换（277 关）还需要**：
  - 烘焙全部关卡，并对全部关卡跑与 `BakedPilotLevelsMatchBytes` 相同的两源对比（过滤器换成全量即可，约为 `Strict` 的两倍时间）。
  - 把所有关卡报告里"关卡数据设置的名字"与 67 个组件类型的 Awake/OnEnable（及其调用的方法）对照，最好做成 `tools/namecheck` 的 Roslyn 检查：一个被关卡数据设置的成员若在 Awake/OnEnable 里被读或写，就必须单独处理。
  - 汇总所有关卡里由数据新增的组件：不在审过名单里的会让烘焙失败，带物理或 Awake 有副作用的要由加载器在放置之后再加。
  - 带物理组件、且模板旋转不是归一化不动点的记录目前会让烘焙失败，需要另找办法。
  - 沙盒关没有蓝图：要用不带装置的物理快照对比（`PHYSICS_REPLAY_TRACE` 的第 1 步前快照）或截图证明。
  - 把烘焙 prefab 放进 episode bundle（`m_bakedLevel` 改成 bundle 与资产名），加 `LevelDefinition`/`EpisodeDefinition`，逐关把 `m_dataSource` 切到 `Baked`，最后删除 `ObjectDeserializer`、`.bytes`、`[LevelDataName]` 和 `IBakeSession`。
  - 决定体积对策（去掉欧拉角提示 override、地形几何用更紧凑的存法，或接受体积）。
  - 让重新烘焙的输出可比对：同样的数据重新烘焙，内容与 GUID 不变，但 Unity 每次给 prefab 和地形 `.asset` 里的对象分配新的随机 local file ID，YAML 整体重排；全量转换后模板一改就要重烘，需要在原 prefab 上就地更新或其他稳定 ID 的办法，否则评审看不出真正的变化。
  - 侧表（`TemplateValues`、`LevelValues` 的 `Path`/`Component` 下标、模板位姿与名字、`LateColliders`）是烘焙时模板状态的快照，模板改了它不跟着变：要改存稳定引用、加载时发现过期就报错，并用检查强制模板改动后重烘；侧表要与读取器实际设置的组件逐条核对，记录身份按兄弟路径而不是名字（`level_24` 有三条都叫 `Bridge` 的记录），还要核对 prefab 关联（是不是模板的嵌套实例）。
  - `LateColliders` 要与二进制加载器的规则完全一致（启用且网格为空），烘焙关卡也要不论如何都做 cooking；地形 `hasCollision` 为假时二进制路径是延迟 `Destroy`，烘焙路径在同一帧里就没有这个对象。
  - 截图门槛：`docs/architecture/modding.md` 要求截图差异为空，而截图工具两次二进制运行本身就有差异；要么先消除这些噪声，要么明确容差。

## Verification

- `PhysicsReplayTests.BakedPilotLevelsMatchBytes`（[物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md)）：每个试点关卡跑两次（同样的规范 `startTicks`，先二进制后烘焙，都通过 loader 副本上序列化的 `m_dataSource` 选源），逐条比较哈希、步数、结果和完整物理轨迹（逐字节），二进制结果再与 `osxeditor-arm64.strict.json` 比较。macOS（Unity 6000.7.0b11，arm64）实测：

  | 关卡 / 蓝图 | 二进制 | 烘焙 | 基线 |
  |---|---|---|---|
  | `episode_6_level_24/one-star` | `99f01f0ef9f18372`, 120, fail | 相同 | 相同 |
  | `episode_6_level_24/three-star` | `8b0f5dbcf04d9b2f`, 120, fail | 相同 | 相同 |
  | `episode_6_level_iii/one-star` | `7db2ce7328d392a0`, 120, fail | 相同 | 相同 |
  | `episode_6_level_iii/three-star` | `d71badbd91ef1399`, 120, fail | 相同 | 相同 |
  | `level_race_02/one-star` | `74e40f87dc56562f`, 120, fail | 相同 | 相同 |
  | `level_race_02/three-star` | 无蓝图 | 无蓝图 | 无蓝图 |

- 完整物理轨迹（`PhysicsTrace`：第 1 步前每个刚体、碰撞体、关节的全部参数，包括质量、质心、惯量和 cooking 选项，之后每步每个刚体的位姿与速度）由测试自己写出并逐字节比较，只在不同时保留；设置 `PHYSICS_REPLAY_TRACE=<目录>` 则写到那里并保留。哈希只覆盖刚体状态，轨迹比较补上了碰撞体和关节。
- `LevelBaker.BakePilot()`：三关 0 失败；保存后比较的序列化属性约 9.5 万（level iii）、9.2 万（level 24）、5.1 万（race 02）。
- 截图：`tools/screenshots/capture.py --editor --filter '^level/(Episode6LevelSelection/(15|29)|race/R-5)(/run)?$' --extra "-rs-capture-offline -rs-capture-level-source baked"`，与二进制运行对比时用两次二进制运行的噪声：两种尺寸 0 失败。
