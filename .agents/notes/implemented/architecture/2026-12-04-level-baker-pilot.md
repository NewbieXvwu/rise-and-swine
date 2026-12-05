# Agent Note: 关卡烘焙试点：紧凑格式、BakedLevelLoader 与初始化顺序

Status: implemented

## Problem

模组架构（[可模组化架构](../../proposed/architecture/2026-11-29-modding-architecture.md)，`docs/architecture/modding.md` 的 I3 与里程碑 4）要把 277 个关卡从 Rovio 的私有二进制格式（`*_data.bytes`，`LevelLoader` + `ObjectDeserializer` 按字符串名反射赋值）换成 Unity 原生的关卡 prefab，之后才能删掉 `ObjectDeserializer`、`.bytes` 和 [`[LevelDataName]` 别名](2026-12-01-level-data-name-aliases.md)。物理手感是第一原则：关卡对象在什么状态下醒来（Awake/OnEnable）、PhysX 里的刚体和碰撞体在哪里被创建，都可能改变物理。全量转换之前要证明烘焙关卡与二进制关卡在严格回放里逐位一致，并且解决试点暴露的三个阻塞：烘焙产物的仓库体积（维护者正在给仓库和 git 历史瘦身）、重烘不能每次产生不同的文件、以及每个关卡组件的初始化代码会不会读到提前到 Awake 之前的关卡值。

## Decision

### 格式：记录表 + 只为带覆盖的记录建嵌套实例 + 原样的地形段

一关烘焙成三个文件，放在 `Assets/LevelBaked/<loader 所在的目录名>/`（例如 `episode_6/episode_6_level_24.prefab`）：

- `<关卡>.prefab`：未激活的根对象上挂 `BakedLevel`。`m_records` 按二进制加载器的深度优先顺序列出全部记录（下标就是 `DynamicObject.LoaderRecord`）：名字、子记录数（分组）、模板（直接引用模板 prefab）、`LevelLoader.DataType`、位置、欧拉角、缩放。只有 `DataType.PrefabOverrides` 的记录在根下有对象：模板的嵌套 prefab 实例，关卡值是 prefab override；`m_overrides` 按记录顺序给出这些对象和数据设置的引擎值（`LevelValues`，每条直接引用它所在的组件）。分组也保存成空对象，带覆盖的对象挂在它们的分组下。
- `<关卡>_terrain.bytes`：每条地形记录在关卡数据里的地形段（类型字节之后的网格、颜色、按下标引用的纹理、控制纹理），按记录顺序原样拼接。没有地形的关卡没有这个文件。`BakedLevel.m_terrainSections` 记下每段属于哪条记录、在文件里的起止，以及烘焙时读取器从关卡数据读走的那些字节的 FNV-1a 哈希。烘焙器把每段都经游戏自己的读取器（`LevelLoader.ReadTerrainForBake`）读回一遍：读取器必须正好读到段尾，建出的地形（各子对象、网格的顶点/UV/颜色/三角形、碰撞体、材质颜色与纹理、`e2dTerrain` 的平铺偏移、曲线纹理和控制纹理的像素）与它从关卡数据建的逐位相同，否则烘焙失败。
- `<关卡>.bake.md`：报告。

`BakedLevel` 自带 loader 的 `m_references` 副本（地形段按下标引用纹理），不依赖 loader prefab，全量转换后可以只靠它加载。

### 烘焙器（`Assets/Editor/LevelBake/`）

- `LevelBaker.Bake` 不重写关卡格式，在编辑模式的临时场景里运行游戏自己的读取代码：`LevelLoader.ReadForBake` 走与 `Awake` 相同的 `ReadLevel`，差别只经过 `LevelLoader.IBakeSession`（复制模板、汇报每条记录及其数据段在 `.bytes` 里的起止、不发 `OnDataLoaded`、编辑模式用 `DestroyImmediate`）。`ObjectDeserializer.Observer` 汇报每个被设置的名字去了哪里，以及引擎组件上每次赋值的确切输入。游戏里这两个钩子都是 null。
- 复制模板时只给带覆盖的记录建嵌套 prefab 实例（`PrefabUtility.InstantiatePrefab`），其余记录用 `Object.Instantiate` 复制，全部在未激活的 holder 下创建，烘焙中不运行任何 Awake/OnEnable。loader 的模板可以是 prefab 里的子对象（`episode_6_level_8` 和 `episode_6_level_vi` 的 `MayanArt9` 是 `Stone5_2.prefab` 的子对象），它不能成为嵌套实例，游戏里也只是 `Instantiate` 这个子对象。
- 带覆盖的实例保存前，把读取器给它的根位姿和数据改过的引擎值换回模板的值：从模板的同一组件按序列化属性原样拷回（`SerializedObject.CopyFromSerializedProperty`），拷回后逐位核对。拷回会把它们记成值与模板相同的 override（修改前 6 个试点 prefab 里有 23 条：风扇 `BoxCollider` 的中心、风区子对象的位置、粒子初速），模板以后改了这些值也到不了烘焙关卡。所以烘焙器随后只保留两类 override：数据设置的 MonoBehaviour 字段（`m_Enabled` 是引擎值，不算），和 Unity 给每个嵌套实例根必写的名字与位姿（`PrefabUtility.IsDefaultOverride`）；其余一律删掉（`KeepLevelOverridesOnly`）。报告在保存后核对：实例上出现别的 override、删掉了模板的组件或对象，烘焙就失败。实例里保存的是"模板 + 关卡的 MonoBehaviour 值 + 数据新增的组件"，模板的其他改动照常到达。
- 稳定的 file ID（`StableFileIds`）：`SaveAsPrefabAsset` 之后，根对象和组件、每个分组、每个嵌套实例的 `PrefabInstance`、数据新增到实例上的组件，各按"它在关卡里是什么"（记录下标、实例内的兄弟路径、组件类型与序号）取 SHA-256 的前 63 位做新 ID；实例内对象的 stripped 文档按 Unity 的规则 `(PrefabInstance ^ 源对象 ID) & 0x7FFFFFFFFFFFFFFF` 重算；改写文件内全部本地引用后重新导入，再让 Unity 用 `ForceReserializeAssets` 按自己的顺序和格式重写一次，最后加载保存结果做全量比对。其余文件只由数据决定；已存在的文件原地覆盖，GUID 不变。
- 失败即停（`LevelBakeReport`）：读取器打出的错误（包括它读不懂的值类型或对象级块、找不到的名字，`ObjectDeserializer` 现在都记错误日志；`tools/namecheck` 证明发货数据里没有前两种）、任何源资产被弄脏、无法重放的引擎值（字段分支也上报引擎组件上的赋值）、引擎值换不回模板值、数据新增的组件不在审过的名单里（只有 `CameraPreview`，见下）、带覆盖的记录引用运行时生成的网格或材质、记录之间的引用、通过只写属性设置的值和 `[SerializeReference]` 值（读不回来，无法核对）、以及保存再加载后任何一个序列化属性（浮点逐位）或被设置成员的值发生变化。报告列出每个被设置的名字、被游戏丢弃的覆盖文本、数据新增的组件、地形段大小和带覆盖的记录。
- 保存后的核对按身份而不是名字：引用（表里的对象、每条引擎值的目标）按相对根的兄弟路径和组件在对象上的序号比较（`level_24` 有三条都叫 `Bridge` 的记录），所以每条引擎值都要解析回读取器实际设置的那个组件；带覆盖的记录必须仍是其模板的嵌套实例，分组不能落在任何实例里。
- 失败的烘焙把它写过的 prefab、地形段、报告和 loader prefab 恢复原样（先存快照，失败或抛异常就写回，再强制重新导入，连只改在内存里的 loader 也丢掉），报告写到 `Library/LevelBake/`；只有核对通过的烘焙才写报告、改 loader。实测：快照后把 loader 在内存里指向别处、磁盘上写成半个文件，恢复后文件逐字节回到原样，内存里的引用也回到原值，没有未保存的改动。
- 烘焙器把关卡的烘焙位置写进 loader prefab 的 `m_bakedLevel`；烘焙产物还不在 episode bundle 里，所以写的是项目路径，只有 Editor 能加载（`BakedLevelLoader.LoadAsset`）。`LevelBaker.Bake(loader, folder, setLoaderReference: false)` 只烘焙、不改 loader。
- `LevelBaker.BakeAll()` 烘焙全部 277 关（本机约 180 秒），删掉不再有 loader 的产物，并写输入清单 `tools/ci/level-bake-inputs.txt`：每个 loader、它的关卡数据、它的模板以及模板嵌套或派生自的 prefab、这些 prefab 上的脚本（字段改名会挪动 override）、数据可以新增的组件的脚本。模板只是引用的资产不算输入：烘焙关卡用同样的方式引用它们。

### 运行时（`LevelLoader.DataSource`、`BakedLevelLoader`、`BakedLevel`）

- 每个关卡的 loader prefab 有一个开关 `m_dataSource`：`Bytes`（默认，全部 277 关）或 `Baked`。`LevelLoader.EditorDataSourceOverride` 只在 Editor 里存在，供截图强制选源；回放测试改用 loader 副本上序列化的开关，走的是 player 会走的路。`LevelBakeTests.SerializedSwitchSelectsBaked` 证明存盘的开关本身有效：把一个试点 loader 复制一份，用 Unity 的序列化写进 `m_dataSource: 1`、从磁盘重新导入，没有 Editor 覆盖时它选 `Baked`，引用的烘焙关卡能加载并通过 `Validate`；测完删掉副本。`Bytes` 路径执行的 Unity 调用与改动前完全相同（`Strict` 全部 277 关与基线一致）。两条路径的 loading 标志都在 `finally` 里复位，加载失败不会让下一关的 `LevelManager`、`Bridge` 一直等不到 `OnDataLoaded`。
- **烘焙路径在烘焙产物进 bundle 之前只在 Editor 里能用。** 烘焙产物还不在 episode bundle 里，`m_bakedLevel` 存的是项目路径，只有 `BakedLevelLoader.LoadAsset` 的 Editor 分支（`AssetDatabase`）能加载；player 里 `BundleDataObject.LoadValue` 在已加载的 bundle 里按名字找，找不到，于是记一条错误、改从二进制数据加载（这时还没建任何对象）。所以在计划第 3 步把烘焙 prefab 放进 bundle、`m_bakedLevel` 改存裸资产名之前，不能把任何发货 loader 的 `m_dataSource` 切到 `Baked`；`m_dataSource` 在 Inspector 里的提示和 `DataSource` 的注释也写了这一点。
- 烘焙关卡不合用时不加载错的关卡（`BakedLevelLoader.TryLoad`）。创建任何对象之前，`Validate` 核对：烘焙关卡就是这个 loader 的关卡（`BakedLevel.SceneName` 等于 loader 的场景名，指向别关的 prefab 不加载），表不空；分组的子记录数正好用完整张表，顶层记录数等于烘焙时数据里的（`BakedLevel.TopLevelCount`，少算一个分组子记录会多出顶层记录），非分组记录有模板、数据类型合法，覆盖条目按顺序对应带覆盖的记录；每个烘焙对象仍在模板根位姿、与模板同形（子对象数、组件类型及顺序，数据只能在后面新增组件）、在 Editor 里仍是模板的实例，每条引擎值的目标存在、属于这个对象、是该成员所属的组件类型；地形段按记录顺序一段接一段、正好铺满地形文件，没有空段，每段字节的哈希与烘焙时读取器从关卡数据读走的相同；地形记录的模板是读取器能填的地形（有 `e2dTerrain`，`_fill` 有 `MeshFilter` 和 `Renderer`（材质由副本醒来时的 `e2dTerrain` 建），`_curve` 有 `MeshFilter`，段里要建碰撞体时有带 `MeshCollider` 的 `_collider`）；`LevelLoader.ScanTerrain` 按 `ReadTerrain` 的读法走一遍每段、不建任何东西，必须正好读到段尾，控制纹理不能是 0 字节（`LoadImage` 会拒绝），段里按下标用到的纹理都在关卡的 `References` 范围内（引用表不能为空），并且类型对：填充纹理是 `Texture2D`，曲线纹理是 `Texture`（读取器用 `as` 转换，转换失败现在也记错误，不再悄悄设成空）。`Validate` 自己抛异常也算不通过，不会冲出 `Awake`。烘焙器对每个刚存下的关卡跑一遍 `Validate`，不通过就算烘焙失败，所以新烘出的关卡总能通过，`ScanTerrain` 与读取器在全部 277 关的每个地形段上都停在同一个位置。
- 只在还没建任何对象时回退：烘焙关卡缺失、加载不了或 `Validate` 不通过，`LevelLoader` 记一条错误后改从二进制数据加载（两种数据都在的期间）。一旦开始建对象，之后的任何失败都不回退：`TryLoad` 销毁这次加载在活动场景根上新建的对象，`LevelLoader` 记一条错误后停止加载，`LoadedDataSource` 为空。被醒来的代码挂到已有对象下或放进 `DontDestroyOnLoad` 的对象拆不到，会留下来；拆掉的也只是对象：已经醒来的对象，其代码对单例、事件订阅等的改动撤不掉，再从二进制数据加载一遍会把这些改动再做一遍。上一轮还会回退时实测过（Play 模式，`episode_6_level_24` 的倒数第二条带覆盖记录人为改坏终态位姿）：回退后关卡从二进制数据完整加载，但界面比单纯二进制加载多出一份 `PartListing` 和 `BackgroundMask`。建了对象之后还会失败的只有代码、模板或 Unity 的漂移，烘焙产物本身的问题都在建对象之前查：模板或游戏代码在 `Awake`、`OnEnable`、`OnDataLoaded` 里抛异常（模板被改坏、代码 mod，这时二进制路径会遇到同一个原因）；放置代码与烘焙时不一致，终态位姿差了位（每条带覆盖的记录设完引擎值后，局部位姿必须与烘焙时二进制读取器留下的逐位相同，`Override.FinalPosition/Rotation/Scale`）；醒来时改了层级或组件的代码让引擎值的目标落空（`Set` 检查兄弟路径和组件序号的边界与类型）；`ReadTerrain` 的读法变了，读之前流不在段的起点或读完不在段尾，或地形段没有用完；Unity 自身的行为变了（例如控制纹理的 `LoadImage`）。没有坏掉的烘焙关卡与二进制加载出同样的场景（同一测试里 1695 个对象、根对象名字逐一相同）。`LevelLoader.LoadedDataSource` 记下实际用的数据源，回放测试要求它等于要测的那个，回退和中途停下都不会被当成"烘焙与二进制相同"。
- 加载时不拿烘焙关卡与 `.bytes` 比对，也不给表、覆盖和引擎值另存哈希。产物是否还是关卡数据和模板会烘出来的样子，由重烘比对负责：`.bytes`、loader、模板和它们的脚本（输入清单）、`Assets/LevelBaked/` 下任何文件一改，`tools/ci/affected.py level-bake` 就选中全量重烘，过期的、手改的、删了条目的烘焙在 PR 的本机 Unity 检查里就失败（实测见 Verification）。全量切换之后 `.bytes` 会删掉，运行时比对它没有前途；运行时只查"这份产物能不能安全地建出来"，也就是上面的 `Validate`。
- `LevelLoader.LoadPrefabInstance`（复制模板、命名、放置、读取记录数据）和 `LevelLoader.CreateGroup` 由两条路径共用：二进制读取器从 `.bytes` 读参数后调用它们，`BakedLevelLoader` 从记录表读参数后调用它们，分组、无覆盖记录和地形记录（从地形段读取）因此走完全相同的代码。
- 带覆盖的记录：在未激活的 staging 父对象下 `Instantiate` 烘焙对象（根位姿逐位就是模板的，加载前已核对），先把副本自己设为未激活，改名为 `<模板名>(Clone)`，挪到场景根，再按模板的激活状态 `SetActive`：Awake/OnEnable 在场景根运行，看不到父对象，之后也没有父对象变化，与二进制加载器 `Instantiate` 模板时一样；改回记录名后用与 `LevelLoader` 相同的 `parent`、`position`、`rotation = Quaternion.Euler(...)`、`localScale` 调用放置；再按数据顺序设置关卡的引擎值（`LevelValues`：目标组件在副本里的位置，按它此刻在烘焙对象里的兄弟路径和组件序号找；目标已不存在就报错要求重烘）；然后设置 `LoaderRecord` 并发 `OnDataLoaded`。地形段没有用完也算失败。
- `BakedLevel.EngineMember`、`LevelLoader.DataType` 与 `LevelLoader.DataSource` 以整数存进 prefab，`tools/namecheck` 的 `baked-level-enums` 快照禁止重排或改号。

### 初始化顺序：查到的事实

- **PhysX 记住创建时的位姿。** 直接在最终位置激活烘焙对象时，`episode_6_level_24` 的两条哈希变了：`ActivatedHingeDoor` 的门被创建在最终位置，而二进制加载器把门创建在模板位姿后再旋转移动。PhysX 用世界坐标下的形状位姿计算质心与惯量，最低位舍入不同（质心 x `36000000` 对 `37000000`，惯量、`HingeJoint` 自动计算的 `connectedAnchor`、刚体位置差 1 ulp）。所以副本必须在模板位姿醒来，引擎值必须在醒来和放置之后按数据顺序设置。
- **Transform setter 会归一化旋转，`Instantiate` 和序列化不会。** `WindArea` 的 `WindEffect1..3` 子物体模板旋转是 `(3e9fbd31,3f22724b,be9fbd31,3f22724d)`，经 setter 写回变成 `(3e9fbd32,3f22724c,be9fbd32,3f22724e)`；`FloatingStarBox`/`FloatingPartBox` 的根旋转 `(0,0,3ec3ef17,3f6c8360)` 也会变。它们都带物理，所以模板值只能通过序列化原样保存在实例里，不能在运行时用 setter 设回。
- **Awake 读名字。** `Challenge.Awake` 按 GameObject 名字排序本关的挑战并编号，所以副本醒来时名叫 `<模板名>(Clone)`，与二进制加载器的副本相同。
- **数据新增的组件只有一种，别的会让烘焙失败。** 全部 277 关里，数据只给 `CameraSystem` 的 `GameCamera` 新增 `CameraPreview`；名单之外的组件（例如带物理的 `Rigidbody`、`BoxCollider`、`HingeJoint`、`LevelRigidbody`，或在 Awake 里看名字和位姿的 `Challenge`、`AreaAchievement`、`CollectBoxAchievement`）一旦被数据新增，烘焙失败，直到加载器像二进制路径一样在放置之后再加它。二进制路径里它在 `ObjectDeserializer` 读到时才创建，烘焙路径里它随记录一起醒来；它的 `Awake` 为空，没有 `OnEnable`/`OnDisable`，`IngameCamera` 在 `Start` 里才找它，两条路径时刻相同。它的 `m_Enabled` 在实例里是 `AddComponent` 时的值，关卡值同样在醒来后设置。
- **数据设置的引擎值（全部 277 关）：** Transform 本地位置（277 关）与旋转（267）、缩放（9）；`CameraPreview.enabled`（277）、`LevelManager.enabled`（274）；`Camera` 正交大小（277）与背景色（171）；`BoxCollider` 尺寸（17）与中心（10）；`Rigidbody.isKinematic`（12）；`ParticleSystem` 起始速度与寿命（5）。都在 `EngineMember` 里，没有一关有无法重放的引擎值。
- **MonoBehaviour 字段在 Awake 时已是关卡值**，见下面的审计。
- 竞速关的 `TimeChallenge.m_targetTime` 被烘焙成当前字段名 `TargetTime` 的 prefab override：H3 改名与烘焙可以并行，`[LevelDataName]` 随 `ObjectDeserializer` 一起删除。

### 初始化审计：关卡组件的初始化代码读不读关卡值

`tools/namecheck` 的 `LevelInitReads`（Roslyn，带一个最小的 `UnityEngine` stub）列出：在二进制加载器设置关卡值之前 Unity 会调用的代码（`Awake`、`OnEnable`、`OnDisable`（数据设置的 `m_Enabled` 会禁用组件）、`OnDestroy`、`OnAfterDeserialize`、`OnTransformParentChanged`，取 Unity 实际调用的最派生声明，跟进它们调用的游戏方法、属性访问器和构造函数）里，对关卡数据设置过的成员的每一次读取。`base.X()` 跟进基类自己的方法体；对组件自身的虚调用跟进它的类型实际运行的覆盖，对别的对象的虚调用跟进游戏里每一个覆盖。lambda 和匿名方法当作当场运行一并跟进（检查器分不清当场调用和存起来以后调用的），作为委托传出的方法组不跟进；两种加载器都设 loading 标志，所以只在 `LevelLoader.IsLoadingLevel()` 为假时才走的分支也不跟进。数据设置的属性，其 setter 写到自己对象上的字段（包括经它在自己对象上调用的方法和 setter 写的）也算数据设置的成员。构造函数和字段初始化器在 Unity 反序列化之前运行，两条路径里都看不到任何一方的值。结果是快照 `tools/namecheck/expected/level-init-reads.txt`，新的读取会让 `tools/check.py` 失败，必须先在这里审过。

关卡里出现的组件类型共 68 个：66 个游戏组件在 loader 模板及其嵌套 prefab 上，1 个（`CameraPreview`）由数据新增，另有相机模板上 URP 的 `UniversalAdditionalCameraData`。检查器读不到包的源码，包脚本列在 `LevelInitReads.ExemptPackageScripts` 里，各写明为什么它的初始化看不到关卡值：`UniversalAdditionalCameraData` 的初始化只有 `OnAfterDeserialize`（迁移自己字段的版本）和 `OnDestroy`（释放自己的渲染目标），关卡数据比 URP 早，不设它的任何字段，数据设置的相机值是两条路径都在相机醒来后才设的引擎值。模板上任何别的解析不了的脚本、loader 引用的不是 prefab 的模板、检查器看不见的基类、没有源码的初始化声明，都让 `tools/check.py` 失败，不再静默跳过。66 个游戏组件与数据新增的 1 个的审计结果：

| 组件 | 数据设置的成员 | 初始化函数 | 加载期间读到关卡值 |
|---|---|---|---|
| `LevelManager` | 32 个（`m_partTypeCounts`、`m_constructionGridRows`、`m_darkLevel`、`m_raceLevel`、`m_sandbox`、相机与预览参数、蓝图等） | Awake、OnEnable | 否（见快照第 1 类） |
| `Bridge` | `forceEnd`、`stepBreakForces`、`stepRopes`、`steps` | Awake | 否（`OnDataLoaded` 只在未加载时由 Awake 调用） |
| `Fan` | `alwaysOn`、`delayedStart`、`horizontalRamp`、`offTime`、`onTime`、`spinupRamp`、`startTime`、`targetForce`、`verticalRamp` | Awake | 否 |
| `WindArea` | `m_calculateParticleValues`、`m_windPowerFactor`、`windDirectionHandle` | Awake | 否 |
| `LevelRigidbody` | `breakOnlyByBird`、`breakOnlyByGoldenPig`、`lockPosition` | Awake | 否 |
| `UnmanagedSprite` | `m_textureHeight`、`m_textureWidth` | Awake | 否 |
| `MentalTools.BezierCurve` | `bezierCurve`、`bezierPointCount`、`loop` | Awake | 否 |
| `CameraPreview`（数据新增） | `m_animationTime`、`m_controlPoints`、`m_easing` | Awake（空） | 否 |
| `TimeChallenge` | `TargetTime` | Awake | 否 |
| `AreaAchievement`、`CollectBoxAchievement`、`DontUsePartChallenge`、`StarBox` | 各 1 个（`achievementId`、`boxToCollect`、`m_partType`、`collected`） | Awake | 否 |
| `ActivatedHingeDoor`、`AncestorPig`、`CameraExportAction`、`Collectable`、`LevelBalloon`、`MentalTools.BezierMesh`、`PartBox`、`PointLightSource`、`PositionSerializer`、`PressureButton`、`RotationTutorial` | 有 | 无 | 否 |
| `Balloon`、`BridgeStep`、`CameraSystem`、`CartWheel`、`FanPropeller`、`Frame`、`IngameCamera`、`Panel`、`PartSecret`、`PerfectFlightChallenge`、`RiseAndSwine.Modding.AnimationPlayback`、`RopeVisualization`、`Slingshot`、`Sprite`、`SpriteAnimation`、`SpriteReference`、`TNTBox`、`Tail`、`TransportChallenge`、`Umbrella`、`WaypointChallenge`、`e2dTerrain`、`e2dTerrainGenerator` | 无 | 有 | 否（`Sprite` 系见快照第 2 类） |
| `AnimationHandler`、`Bird`、`CloudGenerator`、`DessertPlace`、`DynamicObject`、`DynamicTNTBox`、`FaceRotation`、`FixedRotation`、`GoalBox`、`LevelStart`、`ListenerPosition`、`MetallicObject`、`ParallaxManager`、`RandomChildActivator`、`RigidbodyFreezer`、`RigidbodyRotationConstraints`、`SecretPlace`、`SecretStatue`、`Tutorial`、`e2dMeshObject` | 无 | 无 | 否 |

表里的初始化函数是加入 `OnDisable`、`OnDestroy` 之前的；之后 30 个类型有 `OnDestroy`，5 个（`IngameCamera`、`e2dTerrain`、`RopeVisualization`、`AnimationPlayback`、`LevelManager`）有 `OnDisable`，其中只有 `LevelManager` 读到关卡值，见快照第 3 类。完整的表由 `dotnet run --project tools/namecheck -- --level-init-report` 生成。

快照里的读取全部审过，加载期间都不会发生：

1. `LevelManager.Awake` 经 `DelayOnDataLoaded` 到 `OnDataLoaded`、`SetupGameMode`、`GameManager.InitializeTestLevelState`，读 `m_darkLevel`、`m_raceLevel`、`m_sandbox`、`PositionSerializer.prefab`：只在 `!SingletonSpawner.SpawnDone` 时发生，也就是关卡场景被单独打开、单例还不存在（Rovio 的编辑流程）。`LevelLoader.Awake` 在读关卡前就生成或已有单例，两种加载器都不会走到这里。
   跟进 lambda 和别的对象上的虚调用之后，这条路径上多出的读取（`BaseGameMode`、`CakeRaceMode`、`GameMode` 的状态切换与零件计数，`Contraption.StartContraption`，`PointLightSource`、`PointLightContainer` 的灯光初始化，`TimeChallenge.TimeLimit`，`Wings.ChangeVisualConnections` 读的 `size`）同属这一类：`LevelManager.Awake` 的方法体只有这条分支和被 loading 标志排除的那条。
2. `Sprite`、`SpriteAnimation`、`SpriteReference` 的初始化经 `Sprite.UpdateCollider` 读 `BoxCollider.size`（stub 不建模，记为 unbound）：这是引擎值，副本醒来时是模板的值，与二进制加载器相同，关卡值在醒来后才设置。
3. `LevelManager.OnDestroy` 经 `SetGameState(Undefined)` 和游戏模式的 `CleanUp` 读零件计数、蓝图和关卡类型：只在关卡被拆掉时运行，这时两种加载器都早已设完关卡值；烘焙关卡建了对象之后失败、被拆掉时也会运行，这时加载停止，不再从二进制数据加载。

以后出现新的读取时的修法，按优先顺序：

1. 把读取挪到 `OnDataLoaded` 或 `Start`：两条路径里关卡值都已就位；挪动前确认 Awake 与 `OnDataLoaded` 之间没有别的代码用到读出的结果（回放证明行为不变）。
2. 照 `LevelManager`、`Bridge` 的做法按 `LevelLoader.IsLoadingLevel()` 分支：加载期间把初始化推迟到 `OnDataLoaded`。
3. 值本身是引擎值（Transform、碰撞体、刚体、`enabled`、相机、粒子）：已经由"实例保留模板值、醒来后按数据设置"处理。
4. 最后手段：把这个类型的那个字段像引擎值一样从 prefab override 里拿出来，作为表里的类型化值在醒来后写入。不用反射或 `JsonUtility` 按名字赋值。

### 体积：各种表示的实测

在 3 个试点关卡（`episode_6_level_iii`、`episode_6_level_24`、`level_race_02`）和全部 277 关上测，"git 打包"是把文件提交进空仓库后 `git repack -adf --window=250 --depth=50` 的 pack 大小：

| 表示 | 3 关原始 | 3 关 git 打包 | 277 关原始 | 277 关 git 打包 |
|---|---|---|---|---|
| 今天的 `.bytes` | 624 KB | 307 KB | 24.1 MB | 12.1 MB |
| 试点第一版：每条记录一个嵌套实例，地形存成 `Mesh`/材质/纹理 `.asset` | 7.5 MB | 1.04 MB | 约 290 MB（按 `.bytes` 比例推算） | 约 41 MB（推算） |
| 现行：记录表 + 带覆盖的嵌套实例 + 地形段 | 964 KB | 318 KB | 40.6 MB（实测全量） | 12.3 MB（实测全量） |
| 现行的报告 `.bake.md` | 29 KB | 4 KB | 2.0 MB | 0.09 MB |

单项成本（实测）：一条记录做成嵌套实例约 3.1 KB YAML（`PrefabInstance` 文档加两个 stripped 文档），277 关有 2.4 万条无覆盖记录，都做成实例要多约 75 MB；一条表行约 258 字节；地形存成 Unity 资产是地形段的 8.3 倍（网格 YAML 把顶点流写成十六进制，一个曲线顶点 36 字节数据、72 个字符，地形段里一个顶点 8 字节）。现行格式 277 关 19.9 MB 的 prefab YAML 里，带覆盖的实例占 8.7 MB（其中 Unity 对嵌套实例根总要写的位置、旋转、欧拉提示默认 override 3.3 MB，`LevelManager.m_partTypeCounts` 2.2 MB），表行 7.0 MB，分组 1.2 MB，stripped 文档约 1.5 MB（引擎值改成直接引用组件后，每个被引用的实例组件都要一个），引用与引擎值各约 0.6 MB；地形段 20.6 MB，与 `.bytes` 里的地形部分一字节不差。

player 里的体积（bundle，macOS，`BuildPipeline.BuildAssetBundles` 在批处理模式下构建）：把 277 关全部烘焙后，同一套 bundle 布局构建两次，一次关卡数据是 `.bytes`，一次是烘焙 prefab 加地形段。两次都把所有模板、loader 引用的资产和它们的依赖放进同一个共享 bundle（今天这些内容随 `Resources` 进 player），所以 episode bundle 之间只差关卡数据：

| | 今天的 `.bytes` | 现行格式 | 差 |
|---|---|---|---|
| 9 个关卡 bundle，LZ4（发货用的压缩） | 21.72 MB | 24.23 MB | +2.51 MB（+11.5%） |
| 同上，不压缩 | 41.78 MB | 50.15 MB | +8.37 MB（+20%） |
| 共享 bundle（模板、引用的资产及其依赖） | 67.3 MB（LZ4）/ 243.5 MB（不压缩） | 相同 | 0 |
| 不设共享 bundle，烘焙 prefab 直接放进 episode bundle | — | 每个 63–84 MB，合计约 665 MB（LZ4） | 约 27 倍 |

增加的部分是表和带覆盖记录的完整对象（不压缩约 12 MB，LZ4 压得很好）；地形段与 `.bytes` 里的一样。最后一行说明放置位置是硬约束：烘焙 prefab 直接引用模板，bundle 构建会把模板和它们用到的纹理复制进每个引用它们的 episode bundle，所以模板必须进一个共享 bundle，或者烘焙 prefab 留在 `Resources`。

### 侧表与模板改动

试点第一版的侧表（模板位姿与名字、`TemplateValues`、引擎值的路径和组件下标、地形的 `LateColliders`）是烘焙时模板状态的快照，模板一改就和模板对不上：例如给 `Fan.prefab` 在 `BoxCollider` 前面加一个组件，存下的下标就指向新组件。现行格式：

- 模板位姿、名字和引擎值不再另存：实例里保存的就是模板自己的值（不是 override，见"烘焙器"），模板改了它们跟着变；只有实例根的名字与位姿是 Unity 必写的默认 override，加载时与模板逐位核对，不同就不用这份烘焙。
- 引擎值直接引用目标组件。引用指向模板里那个组件的身份（嵌套实例里对象的 ID 由 `PrefabInstance` 和源对象 ID 推出），模板加组件、挪组件都不会让它指错；加载时按目标此刻的位置找副本里的对应组件。实测：在 `Fan.prefab` 的 `BoxCollider` 前面插入第二个 `BoxCollider` 后，`level_24` 风扇的尺寸值仍然落在原来那个碰撞体上（它的序号从 2 变成 3），新插入的不受影响。
- `LateColliders` 不存在了：地形记录由 `LevelLoader` 自己的代码在运行时建，禁用空网格碰撞体、不论如何做 cooking、`hasCollision` 为假时延迟 `Destroy`，都与二进制路径逐行相同；烘焙里的 `DestroyImmediate` 只作用于不保存的对象。
- 模板、关卡数据或烘焙器改了要重烘：全部 277 关的产物都提交在 `Assets/LevelBaked/` 下。`LevelBakeTests.RebakingEveryLevelChangesNoFile` 就地重烘全部 277 关，逐字节比较产物、loader 和输入清单，有任何不同就失败，结束时恢复原样。它标了 `[Explicit]`（约 3 分钟），由 `tools/ci/local-unity-check.sh` 在 `tools/ci/affected.py level-bake` 判定受影响时运行：PR 改了输入清单里的文件、烘焙产物、`Assets/Resources/levels/`、烘焙器或加载代码（`LevelLoader`、`BakedLevelLoader`、`BakedLevel`、`ObjectDeserializer`、`BundleDataObject`、`LevelDataNameAttribute`），或者 Unity 版本与包（`Packages/manifest.json`、`Packages/packages-lock.json`、`ProjectSettings/ProjectVersion.txt`：烘焙写出的文件出自 Unity 的序列化和 prefab 代码）。清单读不到时，任何 prefab、脚本和 `.bytes` 都算受影响。别的项目设置（`EditorSettings` 的序列化方式、`ProjectSettings` 的脚本宏等）不在选择里：它们一改烘焙写出的字节，每次 Unity 检查都跑的试点双烘就会看到。`RebakingThePilotChangesNoFile` 仍在每个动到 Unity 读取的文件的 PR 上随 EditMode 测试运行，把六个试点关卡各烘两次，守住烘焙器的确定性。

### 截图门槛

截图工具对同一个二进制连跑两次本身就不完全相同：同一 Play 会话里前面关卡留下的物理状态会改变后面关卡的结果，暗关的遮罩和灯笼按真实时钟闪烁，排序并列的共面半透明精灵谁先画不固定，制作人员名单在不同 Editor 进程间取景不同（实测见[截图对比](../../implemented/testing/2026-11-30-screenshot-comparison.md)的"确定性的边界"）。决定：同一个二进制连跑两次，两次之间变了的像素就是噪声掩码；烘焙运行与二进制运行对比时，每个不同的像素都必须落在掩码里，否则不通过，不设别的容差。

先前报的两处噪声里，"构建界面零件按钮的底色（青或灰）"并不存在，是看错了：四次试点运行里零件按钮区域逐像素相同。"桥绳摆动"是主菜单在任何目标重设随机数之前就随机挑装饰载具，过滤运行的第一关继承了它的随机数消耗和物理状态；截图工具现在在第一个场景加载前设种子（PR #248）。

### 重烘确定性

同样的数据、同样的烘焙器，重烘写出同样的字节：277 关在临时目录里重烘一次，1679 个文件（prefab、地形段、报告、meta）全部逐字节相同；在空目录里重新烘焙，prefab 只差新地形文件的 GUID 那一行（新文件的 `.meta` 按仓库规定用随机 GUID；已有文件原地覆盖，GUID 不变）。`LevelBakeTests.RebakingThePilotChangesNoFile`（EditMode）把试点烘两次：第一次与提交的文件比（不同就是"产物过期，请重烘"），第二次与第一次比（不同就是"烘焙器不确定"）；`RebakingEveryLevelChangesNoFile` 把全部 277 关烘一次与提交的文件比。两者结束时都把文件恢复原样，不弄脏工作区。

### 试点关卡

- `episode_6/episode_6_level_iii`：有蓝图的关卡里地形最多（51 块，39 块带碰撞，6841 个填充顶点）。
- `episode_6/episode_6_level_24`：`OnDataLoaded` 里完成初始化的对象最多（3 座 `Bridge`、4 扇 `ActivatedHingeDoor` 与压力按钮、`Collectable`、带 `BoxCollider` 覆盖的 `Fan`、`isKinematic` 覆盖的 `DynamicBoxChallenge`），也是 PhysX 位姿历史问题现身的关卡。
- `episode_race/level_race_02`：竞速关（`m_raceLevel`，两个 `TimeChallenge`，12 个 TNT 箱）。
- `episode_6/episode_6_level_17`：暗关，有 LitArea（`BezierCurve`/`BezierMesh` 在 `OnDataLoaded` 里建网格）和 4 条带覆盖的铰链记录，三个蓝图。
- `episode_3/level_01`：`WindArea` 的子物体旋转不是归一化不动点、又带物理，是旧方案（醒来前用 setter 设回模板值）失败的那一类。
- `episode_6_sandbox/episode_6_dark sandbox`：沙盒、暗关、`SpringJoint` 绳子连着旋转不是不动点的 `FloatingStarBox`，451 条记录。沙盒没有蓝图，借用 `episode_6_level_17` 的一星蓝图回放（`<关卡>/borrowed`，基线里没有这一项，只比两种加载器）。

### 两源对比：全部 277 关

`PhysicsReplayTests.BakedLevelsMatchBytes`（`[Explicit]`）把每一关先从二进制数据、再从烘焙 prefab 各加载一遍，两遍都通过 loader 副本上序列化的 `m_dataSource` 选源，在各自的 Play 会话里、同样的规范 `startTicks`。比两样东西，都逐字节：

- **加载完的场景**（`RiseAndSwine.Replay.LevelSceneSnapshot`）：关卡加载完、`Start` 跑过一帧之后、建任何蓝图之前，全局随机数状态（`Random.state`，加载期间多一次或少一次随机数调用都会露出来）；项目的物理设置（重力、接触偏移、休眠阈值、求解迭代、`autoSyncTransforms`、`reuseCollisionCallbacks`、模拟模式、固定步长、层碰撞矩阵：关卡代码改了它们会露出来）；场景根对象的顺序；每个对象按深度优先写出世界位姿，以及对象本身和它每个组件按顺序、经 Unity 序列化（`SerializedObject`）看到的全部属性，渲染器另写 `isPartOfStaticBatch`。浮点写位模式；引用写成它指向什么（场景里的路径加组件序号、资产路径加 local file ID，或者按首次出现编号的运行时对象，内容写在文件末尾：网格写顶点流和三角形的哈希，纹理写像素哈希，材质等写全部序列化属性），所以两次加载的实例 ID 不同也得到相同的文本。同一个文件末尾再写 `PhysicsTrace` 的快照：此刻 PhysX 里每个刚体、碰撞体、关节的全部参数（质量、质心、惯量、cooking 选项、自动算出的 `connectedAnchor`）。这一节是没有蓝图的关卡（沙盒）唯一的物理证据。
- **每个蓝图的严格回放**：哈希、步数、结果和完整物理轨迹；二进制一侧再与本机的严格基线比。

每批烘焙运行紧跟同一批关卡的二进制运行，跑完一项就与二进制那份比，相同的两份当场删掉，只留下不同的（`Library/PhysicsReplay/level-source-traces`，场景是 `<关卡>.scene.txt` 与 `baked_<关卡>.scene.txt`）。一关的快照约 12 MB，全部留着要几 GB。

**噪声底线。** `PhysicsReplayTests.BytesLevelsMatchBytes`（`[Explicit]`）是同一个检查，第二遍也从二进制数据加载：它报出的差别与烘焙无关。第一版快照在这个对照里有三类差别，烘焙运行里也只有这三类。快照对每一类只拿掉噪声本身，不拿掉它所在的东西，各有注释：

1. `GameObject.m_NavMeshLayer`：Unity 不再使用的旧字段，`AudioManager` 实例化的音源（对照里只出现在洞穴关的 `LoopingSound-ambient_cave` 上）是未初始化的内存，两次加载不同。快照只在 `AudioManager` 记着的循环、3D 和 2D 一次性音源上不写它，别的对象照写。
2. `AudioSource.m_PlayOnAwake`：`SilentAudioWatcher` 每 15 帧把 play-on-awake 的音源交给静音时钟并清掉这个标志，而一个 Play 会话等 bundle 加载花了多少帧取决于真实时间。快照写的是交接之前的值：标志还在，或者 `AudioOutput.TookOverPlayOnAwake` 说它已被交接。快照前不再替它交接，回放的音频状态不因检查而变。
3. 暗关的灯光网格池：`PointLightContainer.UpdateMeshes` 按 `FindObjectsByType<PointLightSource>()` 的顺序给每盏灯建一个 `PointLightNN`、`BorderNN`（网格也按序号命名），再按同样的顺序合成一个蒙皮网格。这个顺序取决于进程之前分配过什么（与 `DynamicObject.SortInCloneOrder` 注释里说的是同一件事），两次二进制加载就把同样的网格分给不同的灯，每轮约 15 个暗关。快照把灯池当集合比：每个池对象以它跟随的灯命名（`PointLight of <灯的路径>`、`Border of …`）并按这个名字排序写出，全部属性照写；`PointLightSource.lightTransform` 等引用指向这个名字；池里网格的名字去掉序号；合成网格的 `m_Bones` 写成排好序的集合，几何写成三角形的集合（每个三角形是它的三个顶点：位置、UV、颜色，以及每个权重连同它的骨骼槽的名字和绑定姿势，同一根骨骼的两个槽互换权重也看得见；从最小的顶点起转、保留绕向；再排序）加按骨骼名的绑定姿势。接错的灯、缺的网格、材质的不同都还看得见，看不见的只有分配顺序。顺序本身只影响画面（合成网格的顶点顺序），不碰物理：`colliderSize` 与顺序无关，别处按 `FindObjectsByType` 遍历灯的代码（`GameMode`、`BaseGameMode`）与顺序无关。

**沙盒不再借蓝图。** 试点用 `episode_6_level_17` 的一星蓝图回放沙盒；全量对照里，两次二进制加载的借用回放在某个沙盒里第 1、2 步就分开了（一轮是 `episode_6_tower sandbox`，桥的台阶差 1 ulp；另一轮是 `mmsandbox`，叠放的木板），开始前的 PhysX 状态完全相同。原因没查到底，但二进制对二进制就会分开，借用回放比不出烘焙的问题，只会让检查时好时坏。全量检查因此只按加载后的场景和 PhysX 状态比沙盒；试点检查仍给暗沙盒借蓝图（两轮全量对照里它都一致）。

**结果**（见 Verification）：烘焙关卡与二进制数据加载出的东西在全部 277 关上逐字节相同，没有一处要改烘焙器，也不用重烘。

**快照看不见的。** 以下不在比较之内，是这项检查的边界：

- 对象的创建顺序和 `Awake`/`OnEnable`/`Start`/`OnDataLoaded` 等回调的执行顺序（Unity 6.7 的 `EntityId` 不保证按创建顺序递增），只间接地由随机数状态、场景根顺序和 607 条完整物理轨迹看住；
- 不序列化的状态：组件的私有字段、静态字段和单例（`LevelManager` 的运行时列表、`AudioOutput` 的播放时钟、事件订阅）；
- PhysX 内部的插入顺序与 broadphase 状态（`PhysicsTrace` 写的是每个物体的参数，不是它们进 PhysX 的顺序），只由回放轨迹看住；沙盒没有回放，这一项在沙盒上没有证据；
- 活动场景之外的对象（单例、`DontDestroyOnLoad`）。

物理设置和 `isPartOfStaticBatch` 便宜，已写进快照。

**以后何时跑。** `tools/ci/local-unity-check.sh` 在 `tools/ci/affected.py level-parity` 选中时跑 `BakedLevelsMatchBytes`（本机约 20 分钟）：凡是 `level-bake` 选中的改动（会改变烘焙结果），加上检查自己的代码（`PhysicsReplay.cs`、`PhysicsTrace.cs`、`LevelSceneSnapshot.cs`、`PhysicsReplayTests.cs`，快照要问的 `PointLightContainer.cs`、`AudioOutput.cs`，以及发请求、判结果的 `local-unity-check.sh`、`unity-test-run.sh`；这两个脚本改了也选中 `unity`）。所以引入这项检查的 PR 本身也跑它。`[Explicit]` 测试按名字请求，结果只认这次运行、只认这一个测试通过（`tools/ci/unity-test-run.sh`）：Editor 从上一次运行留下的状态文件回答 `test status`，只有新请求真正开始时才删掉它；本来一个被拒的请求（Editor 不在、参数错）会把上一次全量重烘的"完成、通过 1 个"读成这次的结果。现在每次请求先删掉状态文件，请求被拒就记"未开始"，并且要求状态里正好是这个测试、状态为 Passed；Editor 报 `error` 或 `cancelled` 就立刻停止等待，不再等满两小时。状态里没有运行 ID（流水线只在自己的请求文件里记，从不报出来），所以状态认不出是哪一次请求的：两个检查共用一个 Editor 时，同一个测试的两次请求会互相读到对方的结果，一次 PR 的状态就可能贴到另一次提交上。所以不在集成 Editor 的锁下就不发请求。锁是 `tools/ci/editor_lock.py`：`python3 -I tools/ci/editor_lock.py [--wait 秒] -- <命令>` 对 `/tmp/rs-local-check.flock` 取内核的 `flock`，持锁运行命令（子进程），命令结束后放锁并以它的退出码退出；持锁进程一死内核就放锁，没有要读的 PID、没有要接管的过期锁、也没有被复用的 PID 让人空等。命令及其子孙看到 `RS_EDITOR_LOCK_HELD=<锁文件>:<持锁进程>`，持锁进程拿到锁后也把自己的 PID 写进锁文件；`--check` 只在变量里的 PID 等于锁文件里记的、这个进程是调用者的祖先、而且锁确实被持有时才成功（抄来的或自己编的变量不算），嵌套调用直接运行命令。`local-unity-check.sh` 和 `capture.py --editor` 不在锁下时就在锁下重新运行自己，于是它们是持锁进程的子进程，"命令退出前不放锁"对它们成立。SIGTERM、SIGINT、SIGHUP 和 SIGALRM（`run-check.sh` 用 `perl alarm` 的超时）转给命令，命令退出前锁一直在：`local-unity-check.sh` 的退出处理先取消正在跑的 Unity 测试、停掉 Play 模式、等 Editor 回答"没有测试在跑、Play 模式已停"（没有回答不算空闲），有限次等不到就结束集成 Editor 进程（按 `-projectPath <工作区>` 找，先 TERM 后 KILL；`run-check.sh` 在下一次检查前会启动新的），然后才把工作区放回 `origin/main`，全在锁里；连进程都停不掉就不碰工作区。`capture.py --editor` 收到信号时先停 Play 模式（也就停了截图）、等 Editor 报告已停，再退出。bash 只在它正等的命令返回后才执行 trap，所以信号落在一次 `unity` 调用或 `$(...)` 里时，退出会晚这一次调用，不会丢，外层的超时照样结束运行。过渡期里（`run-check.sh` 在本 PR 合并时改用这个锁，之后可以删掉），持锁进程还按旧规矩建 `/tmp/rs-local-check.lock/pid`（写自己的 PID，命令结束时删掉）：活着的旧式主人（不是自己的祖先）就等它，死掉的（包括没人收尸的僵尸进程）由持 `flock` 的唯一进程删掉，所以不会有两个等待者同时接管；旧式主人是自己的祖先（还没改的 `run-check.sh`）就不碰它。`test_editor_lock.py` 用真进程证明：两个持锁者不重叠、`--wait` 到时退出 75 且什么都不跑、持锁进程被 SIGKILL 后两个等待者依次拿到锁、死掉的旧式主人与两个等待者、活着的旧式主人被等待、祖先的旧式锁不被碰、嵌套调用不死锁、被 SIGTERM/SIGALRM 的持锁者在命令清理完之前不放锁、变量里的 PID 不是锁文件记的就不算，以及按 PR 描述改过的 `run-check.sh` 经 `perl alarm` 启动的嵌套检查直接沿用它的锁（不等待、不退出 75）；`test_capture_lock.py` 证明对截图的持锁进程发 SIGTERM 时，Play 模式先停，等着的下一个用户才拿到锁。先前在目录锁上补的几轮（读同一个死 PID 后两个等待者都删锁重建、mkdir 与写 PID 之间被覆盖、PID 被复用后一直等）都不再可能。`test_unity_test_run.py` 用一个替身 `unity` 命令证明被拒、开始后没有状态、别的测试的状态、空运行、失败、跳过、错误和取消都不算通过，错误和取消只轮询一次，不在锁下（包括抄了别人的 `RS_EDITOR_LOCK_HELD`）时不发请求、也不碰对方的状态文件，在锁下的第二个检查等第一个结束，提前结束的检查先取消测试；取消不生效或 Editor 不回答时结束 Editor 进程，空闲的 Editor 不被结束。Linux Unity 工作流手动触发时加 `-f level_parity=true` 才跑，结果表和不同的文件作为 `level-parity` 产物上传；这样的手动运行不再被当作定时构建的比较起点（`unity-inputs-changed.sh` 只认定时运行），否则只跑了对比的一次运行会让下一次定时构建跳过测试和 player。每个 PR 仍跑试点的 `BakedPilotLevelsMatchBytes`。

### 全量转换（277 关）计划

1. 已做：`LevelBaker.BakeAll()` 按 episode 输出到 `Assets/LevelBaked/<episode>/`，loader 的 `m_bakedLevel` 一并写好，数据源仍是 `Bytes`；烘焙产物单独一个提交。
2. 已做：两源对比扩到全部 277 关，加上加载后场景的逐字节对比（见"两源对比"）。截图还没按噪声掩码门槛跑全量。
3. 决定烘焙产物放在哪里：实测（见"体积"）关卡 bundle 在 LZ4 下多 2.5 MB；但模板必须放进共享 bundle，或者烘焙 prefab 留在 `Resources`，否则每个 episode bundle 都会复制一份模板（合计约 665 MB）。今天模板在 `Resources`（loader 引用它们），`.bytes` 在 episode bundle；改成共享 bundle 时要把模板从 `Resources` 挪出去，player 才不会再带一份。建议：烘焙 prefab 和地形段进各自的 episode bundle（与今天的 `.bytes` 同处，`m_bakedLevel` 改存裸资产名），模板连同它们引用的资产进一个共享的模板 bundle，episode bundle 依赖它；`Bundle` 现在不按依赖加载，要先补上按 manifest 依赖加载，并实测启动和进关时间。烘焙 prefab 留在 `Resources` 改动最少，但 277 关全部常驻 player 的 `Resources`，mod 也没法按 episode 替换关卡。这一步先在一个 player 构建里只切一个 episode 验证，loader 的回退（找不到烘焙关卡就读 `.bytes`）在两种数据都在的期间兜底。
4. 按 episode 把 `m_dataSource` 切到 `Baked`：每切一个 episode，跑 `BakedLevelsMatchBytes`、`Strict`（此时它走烘焙路径，基线不变）、该 episode 的截图噪声掩码对比，以及 macOS player 上的严格回放（IL2CPP，烘焙 prefab 从 bundle 加载，这是 Editor 里证明不了的部分）；先切暗关最少、`OnDataLoaded` 初始化最少的 episode（如 `episode_1`），最后切 episode 6 和沙盒。全部切完、回放和截图都通过后，删除 `ObjectDeserializer`、`LevelLoader` 读覆盖文本的部分（`ReadPrefabOverrides`）与 `IBakeSession`、`.bytes`、`[LevelDataName]`，namecheck 的关卡数据检查改由 YAML 检查（`[FormerlySerializedAs]`）接管。`LevelLoader.LoadPrefabInstance`、`CreateGroup` 与地形读取留下，烘焙路径在用；地形段格式只有数字，没有按名字查找的东西。
5. 守护（已做）：`level-init-reads` 快照拦住新的初始化读取；`RebakingThePilotChangesNoFile` 只烘试点（约 8 秒），全量重烘比对（约 3 分钟）放到改了模板、关卡数据或烘焙器的 PR 上（`tools/ci/affected.py level-bake` 选择），产物过期就失败。模板的引擎值与子对象改动会自动到达烘焙关卡（它们不是 override），引擎值的目标跟着组件走；模板根位姿改了或目标组件没了，`BakedLevelLoader` 报错要求重烘。烘焙 prefab 进 bundle 后 `m_bakedLevel` 存裸资产名，不再存项目路径。
6. 之后再做 `LevelDefinition`/`EpisodeDefinition`（里程碑 4 第二项）。

### 未做与后续

- 截图逐位可比不在本轮范围：要让每个关卡都是其 Play 会话里第一个加载的关卡（避开前面关卡留下的物理状态），暗关的遮罩和灯笼改走游戏时钟。在那之前用上面的噪声掩码门槛。
- `ScanTerrain` 是照 `ReadTerrain` 手写的一份读法，两者之间只靠"读到同一个段尾"相连（烘焙时读取器、加载前扫描都必须停在段尾）。以后 `ReadTerrain` 加一项不改变读取字节数的校验（今天的例子是控制纹理不能为空），扫描不会自动跟上，失败就落到建了对象之后。可以做成两者共用一个段遍历器，或加一个测试让两者走遍 277 关的每段并比较结果；这一轮没做。
- 运行时不查值的漂移：烘焙关卡里某条引擎值或记录位置被改了而表的结构没变，`Validate` 照样通过，关卡带着错的值加载。仓库里的改动由全量重烘拦住；过期的 bundle 或改了值的 mod 拦不住。这是不在运行时比对 `.bytes` 的代价，全量切换前要再定。
- `LevelInitReads` 只把数据设置的属性的 setter 经 `this` 写到自己对象上的字段算作数据设置的成员；setter 写到别的对象或静态状态的不算，审计在那里看不到。今天关卡数据设置的属性没有一个带自定义 setter（快照里没有 `set` 行），以后有了要先扩展 `SetterEffects`。
- `tools/screenshots/compare.py --noise` 按整张图比较差异量（不超过噪声的两倍加余量），不是逐像素掩码；按掩码判定要在全量转换做截图对比之前加到 `compare.py`。
- 暗关灯池的顺序取决于分配历史（见"两源对比"的噪声底线第 3 条）。可以照 `DynamicObject.SortInCloneOrder` 把 `PointLightContainer.UpdateMeshes` 里的灯排成原版的顺序（2017.4 按带符号实例 ID 升序，运行时对象 ID 递减，即创建顺序的倒序），画面因此稳定，快照也不必再把灯池写成一行；这是画面行为的改动，单独做。
- 沙盒借用蓝图的回放在两次二进制加载之间会分开，开始前的 PhysX 状态相同，原因未查（猜测是某处按 `FindObjectsByType` 顺序给物理对象做了什么，或 PhysX 内部的插入顺序）。它不是烘焙带来的，但说明沙盒里有一处物理结果取决于分配历史，值得单独查。
- 快照的边界见"两源对比"的"快照看不见的"。

## Alternatives considered

- **试点第一版格式：每条记录一个嵌套实例，地形存成网格、材质、纹理资产。** Prefab Mode 里能看到整关，每个对象都能拖动；但 3 关 7.5 MB，全量约 290 MB 文本、打包约 41 MB，是今天的 3.4 倍（打包）到 12 倍（原始）。
- **每条记录一个嵌套实例，地形用地形段文件。** 保住整关可视编辑；每条记录多约 3.1 KB，全量多约 75 MB 原始 YAML。以后要可视编辑，可以做一个按表在编辑器里摆出整关、保存时写回表的工具，不必把 2.4 万条记录都存成实例。
- **地形网格在导入时由 ScriptedImporter 从地形段生成。** git 体积与现行相同，Prefab Mode 里能看见地形；但 player 里地形变成网格（每个曲线顶点 36 字节对 8 字节），还要另外证明导入的网格与运行时建的网格逐位相同。现在由 `LevelLoader` 自己的地形读取在加载时建网格，等价性是同一段代码给的。
- **二进制记录表。** 原始体积少约 5.5 MB；但表不再可读、不能 diff，而 YAML 在 git 里压缩十倍以上（277 关的 prefab YAML 19.3 MB 打包后 1.1 MB），打包后省不了多少。
- **每个 episode 一个共享资产。** 文件数从约 1400 降到几十，字节不变；关卡之间的改动互相冲突，按关加载也更粗。
- **表行用模板下标而不是直接引用。** 原始体积少约 1.8 MB；直接引用可读、可在 Inspector 里拖拽替换、模板列表变了也不会错位。
- **引擎值按路径和组件下标定位（试点第一版）。** 存的是数字，可读也简单；但模板加组件或挪组件后下标指向别的组件，要么写错组件（同类组件），要么类型转换异常，而回放可能看不出来。
- **醒来前用 setter 把引擎值设回模板值（试点第一版的 `TemplateValues`）。** 不改 prefab 里的显示；但 setter 会归一化旋转，277 关里 9 关有旋转不是不动点又带物理的记录，烘焙只能失败。
- **用 `PrefabUtility.RevertPropertyOverride` 把引擎值和根位姿换回模板值。** 语义最直接；但还原根的旋转时也还原了它的父对象，实例跳回创建它的 holder 下，随 holder 一起被删，保存的 prefab 里没有这些记录，随后 Editor 在清场景时崩溃。改用序列化属性拷贝，父对象不动、比特不变。
- **稳定 ID 的其它做法。** 在原 prefab 上就地更新（`LoadPrefabContents` 后保存）能保住已有对象的 ID，但第一次烘焙仍是随机的，删掉产物重烘又全变；自己生成整份 prefab YAML 要重现 Unity 的 override 列表；按路径派生新文件的 GUID 违反仓库"新文件用随机 GUID"的规定，而原地覆盖已经让 GUID 稳定。
- **在 Play 模式里烘焙，保存 Awake 之后的状态。** 最贴近运行时；但 Awake 的副作用（`UnmanagedSprite` 的运行时网格、事件订阅、`Slingshot` 新建的子对象）会被存进 prefab，运行时 Awake 再跑一遍就重复或共享了原本每个实例一份的网格。
- **直接在最终位置激活烘焙对象。** 代码最少，地形关和竞速关也逐位一致；但 `level_24` 的铰链门证明 PhysX 状态取决于创建位姿与之后的移动。
- **从模板实例化，再用反射或 `JsonUtility` 把烘焙值拷回去。** 能让 Awake 看到模板值；但等于把按名字反射的关卡格式换个外壳保留下来，正是烘焙要去掉的东西。
- **在 Instantiate 时激活、事后改名。** 少一层 staging；但 `Challenge.Awake` 会按记录名而不是 `<模板名>(Clone)` 排序。
- **沙盒不带装置回放。** `GameState.Running` 需要装置；借用另一关的蓝图能让沙盒的绳子、星星箱和地形在 120 步里真正动起来。试点检查仍这样做；全量检查不再借，因为两次二进制加载的借用回放本身就会分开（见"两源对比"）。
- **全量对比只比回放哈希和物理轨迹，不比场景。** 现成、便宜；但 14 个沙盒没有蓝图、什么也比不了，不带物理的对象（挑战、成就、`LevelManager` 的关卡参数、界面、灯光、音效）和加载期间的随机数调用都看不见，回放 120 步碰不到的物理对象也看不见。
- **按截图的噪声掩码办法处理快照：每次都跑一遍二进制对二进制，烘焙运行的差别落在对照的差别里就算通过。** 不用在快照里写任何例外；但检查时间翻倍，而且灯池这类差别每轮落在不同的关卡上，掩码要按行、按关卡对齐，最后还是要知道每类差别是什么。改为查清每类噪声的来源、在快照里逐条拿掉并写明理由，对照测试留作随时可跑的 `BytesLevelsMatchBytes`。
- **把灯池排序，从根上消掉第 3 类噪声。** 快照更简单，画面也稳定；但它改的是游戏的画面行为，不属于这次的对比，记在"未做与后续"。
- **灯池整个写成一行、指向它的引用写成 "light pool"（先前的做法）。** 最简单；但接错的灯、少了的网格、材质的不同都一起看不见了。改为把灯池当集合比，只让分配顺序看不见。
- **按运行 ID 认领测试结果。** 最直接；但 `com.unity.pipeline` 的状态文件不带运行 ID，只能靠锁保证一个 Editor 同时只有一个检查。
- **目录锁加 PID（`mkdir /tmp/rs-local-check.lock` 再写 `pid`，`run-check.sh` 原来的做法）。** 不用别的工具，shell 里就能写；但判断"过期"要读 PID，两个等待者会读到同一个死 PID、都删锁重建，`mkdir` 与写 PID 之间被暂停的进程会被别人覆盖，PID 被复用后等待者会一直等。改为内核的 `flock`，目录只为过渡期还没改的脚本保留，只由持 `flock` 的进程维护。
- **快照前替 `SilentAudioWatcher` 把 play-on-awake 音源交接给静音时钟（先前的做法）。** 不必碰 `AudioOutput`；但交接清掉标志，两条加载路径在 play-on-awake 上的真实差别也一起被抹平，而且检查改变了它所回放的游戏状态（单独的 `Strict` 不走这一步）。改为快照写交接之前的值。
- **全部留着差别文件，最后再比。** 代码最简单；但一关约 12 MB 场景快照加每个蓝图的轨迹，全量要几 GB 磁盘。改为每批烘焙运行跟在同一批二进制运行后面，比完就删相同的。

## Consequences

- **收益**：全部 277 关都能烘焙（0 失败，约 180 秒，含逐段地形回读）并已提交，烘焙产物那个提交打包后 11.9 MB，与今天的 `.bytes`（12.1 MB）相当；重烘逐字节相同，评审只看到真正的变化；六个试点关卡在严格回放里与二进制路径逐位一致，完整物理轨迹逐字节相同；默认路径不变；初始化审计变成随代码更新的检查。
- **代价**：工作区原始体积 46 MB（prefab 19.4 MB、地形段 19.6 MB、报告 2.1 MB，其余是 meta）对 `.bytes` 的 24 MB。改了模板、关卡数据或烘焙器的 PR 要带上重烘的产物，本机 Unity 检查为此多跑约 3 分钟。Prefab Mode 里只能看到带覆盖的记录，而且它们停在模板位姿；摆放和无覆盖的记录只在表里，地形只有二进制段，没有可视编辑。地形仍是 Rovio 的地形段格式（只有数字，没有名字）。关卡 bundle 在 LZ4 下多 2.5 MB（+11.5%），前提是模板不进 episode bundle。MonoBehaviour 在 Awake 时看到关卡值这一差别仍在，由 `level-init-reads` 守住而不是消除。
- 全量两源对比：烘焙路径在全部 277 关上加载出逐字节相同的场景、PhysX 状态和 607 条回放，不用改烘焙器。代价是改了模板、关卡数据或烘焙器的 PR 在本机 Unity 检查里再多跑约 20 分钟；快照里拿掉的三类噪声（各有注释和对照测试）是检查看不见的地方。
- 截图对比只在试点第一版格式上做过（与两次二进制运行的噪声相同）；现行格式里无覆盖记录和地形走的是二进制加载器自己的代码，带覆盖的记录与第一版一样是同一模板加同样的值，全量转换时按噪声掩码门槛重跑。

## Verification

- `PhysicsReplayTests.BakedPilotLevelsMatchBytes`（[物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md)）：每个试点关卡先二进制后烘焙各跑一遍（同样的规范 `startTicks`，都通过 loader 副本上序列化的 `m_dataSource` 选源），逐条比较哈希、步数、结果和完整物理轨迹（逐字节），二进制结果再与 `osxeditor-arm64.strict.json` 比较。macOS（Unity 6000.7.0b11，arm64）实测：

  | 关卡 / 蓝图 | 二进制 | 烘焙 | 基线 |
  |---|---|---|---|
  | `episode_3/level_01/one-star` | `978d89a82afd7004`, 120, fail | 相同 | 相同 |
  | `episode_6_level_17/one-star` | `acf48f9f8b2d0083`, 120, fail | 相同 | 相同 |
  | `episode_6_level_17/three-star` | `0ae31c69338b230b`, 120, fail | 相同 | 相同 |
  | `episode_6_level_17/three-star-2` | `6d3fafb3ad22ba8a`, 120, fail | 相同 | 相同 |
  | `episode_6_level_24/one-star` | `99f01f0ef9f18372`, 120, fail | 相同 | 相同 |
  | `episode_6_level_24/three-star` | `8b0f5dbcf04d9b2f`, 120, fail | 相同 | 相同 |
  | `episode_6_level_iii/one-star` | `7db2ce7328d392a0`, 120, fail | 相同 | 相同 |
  | `episode_6_level_iii/three-star` | `d71badbd91ef1399`, 120, fail | 相同 | 相同 |
  | `episode_6_dark sandbox/borrowed` | `c139062cb57717f6`, 120, fail | 相同 | 基线无此项 |
  | `level_race_02/one-star` | `74e40f87dc56562f`, 120, fail | 相同 | 相同 |

  `level_01`、`level_race_02` 与暗沙盒没有三星蓝图，暗沙盒也没有一星蓝图，两边都记为无蓝图。
- `PhysicsReplayTests.BakedLevelsMatchBytes`（全部 277 关，2026-12-05，集成 worktree 的 batch-mode Editor，macOS arm64，Unity 6000.7.0b11，1234 秒）：通过。277 关加载后的场景快照（含加载后的 PhysX 快照）逐字节相同；基线的 698 项（607 个蓝图、91 个空位）里，烘焙与二进制的哈希、步数、结果全部相同，607 条完整物理轨迹逐字节相同，二进制一侧与 `osxeditor-arm64.strict.json` 全部一致。拿掉噪声之前的几轮：第一版快照下，二进制对二进制的对照与烘焙运行报出的差别是同样三类（`m_NavMeshLayer` 约 25 关、`m_PlayOnAwake` 约 12 关、暗关灯池 15–17 关），借用回放各有一个沙盒分开；只拿掉前两类时，两边都只剩灯池（对照 15 关、烘焙 14 关，落在不同的暗关上）；三类都拿掉后，烘焙运行通过。
- 评审之后（灯池按集合比、音频写交接前的值、`m_NavMeshLayer` 只在 `AudioManager` 的音源上不写、加上物理设置和 `isPartOfStaticBatch`、快照前不再交接音频）在同一个 Editor 里重跑 `BakedLevelsMatchBytes`：通过（2415 秒；Editor 运行久了，比上一轮慢）。277 关场景、698 项回放和 607 条轨迹全部相同。中间一轮只差暗关合成网格的三角形集合：没用到的骨骼影响（权重 0、骨骼下标 0）指向灯池里排第一的灯，按名字写就带进了分配顺序；改为不写权重为 0 的影响之后通过。
- 完整物理轨迹（`PhysicsTrace`：第 1 步前每个刚体、碰撞体、关节的全部参数，包括质量、质心、惯量和 cooking 选项，之后每步每个刚体的位姿与速度）由测试写出并逐字节比较，十对全部相同，包括暗沙盒里连着 `FloatingStarBox` 的 `SpringJoint` 和铰链；比较函数在只差一个浮点位的两份轨迹上报出那一行，缺一份轨迹也报错。
- `PhysicsReplayTests.Strict`：全部 277 关、698 项与基线一致（默认路径走重构后的 `LevelLoader`）。加入加载校验、回退和 `try/finally` 之后重跑：277 关、607 次回放（107 秒）仍与基线一致；`BakedPilotLevelsMatchBytes` 的十对哈希与上表相同，完整物理轨迹逐字节相同，烘焙一侧确实从烘焙 prefab 加载（`LoadedDataSource`）。改成"建了对象之后不回退"、加上场景名、空表和地形模板与引用的检查之后再跑：`Strict` 277 关、607 次回放（124 秒）与基线一致，`BakedPilotLevelsMatchBytes` 十对仍全部相同。
- `LevelBakeTests.RebakingThePilotChangesNoFile` 通过；往一份提交的报告里加一行后它失败并指出该文件，且把文件留在原状。
- `LevelBakeTests.RebakingEveryLevelChangesNoFile`（`[Explicit]`）就地重烘 277 关，181 秒，通过；往非试点关卡 `episode_2/course_02.bake.md` 加一行后它失败并指出该文件，结束时文件仍是测试前的样子。烘焙器对每个存下的关卡跑 `Validate` 之后再跑：155 秒，通过，277 关全部被游戏的检查接受。手改烘焙产物：删掉 `episode_2/course_02.prefab` 里一条引擎值（相机背景色），把 `episode_1/level_05.prefab` 表里一条记录的位置 x 从 0 改成 0.5，`tools/ci/affected.py level-bake` 对这样的改动选"run"，全量重烘失败，正好指出这两个文件，结束时它们仍是手改后的样子（随后用 git 还原）。
- `LevelBakeTests.BrokenTablesAreRejected`：提交的 `episode_6_level_24` 表通过 `Validate`，24 种改坏的表全部被拒（另一关的烘焙关卡、空表、分组少一个或多出子记录、顶层记录数不同、记录没有模板、覆盖条目错位或缺失、模板换成别的 prefab、引擎值在错类型的组件或别的记录上、地形记录变成普通记录、地形段起点偏一个字节、缺一段、属于别的记录、字节被改、空段、地形模板换成非地形、模板副本缺 `_fill` 或 `_curve`、引用表为空、引用表截到地形段用到的最大下标之前、填充纹理引用换成不是 `Texture2D` 的对象、控制纹理改成 0 字节并重算段哈希）；后加的 10 种还要求被拒的理由就是针对它的那项检查，不是被别的检查顺带拦下。`SerializedSwitchSelectsBaked` 通过。
- Play 模式探针（`ProjectSettings/AudioManager.asset` 本地设 `m_DisableAudio: 1` 并 skip-worktree，结束后还原；存档写到临时目录）：`episode_6_level_24` 的 loader 副本分别从二进制数据、烘焙关卡、指向 `episode_6_level_23` 烘焙关卡（建对象之前失败）和内存里改坏一条终态位姿的烘焙关卡（建了对象之后失败）加载。前三种 `LoadedDataSource` 分别是 `Bytes`、`Baked`、`Bytes`，场景里的对象（3195 个，按"场景:名字"排序的清单）三者完全相同，回退的那次只多一条"did not load its baked level (it is the baked level of episode_6_level_23, not of episode_6_level_24 …)"的错误；第四种记一条"stopped loading its baked level (record 226 (BreakableWall) did not end where the binary loader put it in the bake …)"，`LoadedDataSource` 为空，只剩 42 个对象（单例和 loader，全都也在二进制加载的清单里），没有关卡对象，也没有从二进制数据再加载。
- 全量烘焙：277 关 0 失败，每关每个地形段都经游戏的读取器读回、建出逐位相同的地形；全部 277 个 prefab 里的 override 只有两类：数据设置的 MonoBehaviour 字段 21654 条、嵌套实例根的名字与位姿 19745 条。
- `tools/namecheck` 自检（合入 #240 之后：快照里的类型名不带命名空间，组件挪进命名空间不改快照，没导入它的调用方也能解析）：84 个故意的破坏全部发现，20 个无害改动全部接受；合入前是 77 个故意的破坏全部发现（含 lambda、`OnDisable`、`base.X()`、别的对象上的虚调用，以及关卡模板上检查器跟不进的脚本、看不见的基类、不是 prefab 的模板），18 个无害改动全部接受（含模板上豁免的 URP 相机数据）。`tools/ci/test_affected.py` 19 个用例通过（含 Unity 版本与包改动选中全量重烘、别的项目设置不选）。
- 全量烘焙到临时目录（不提交），用上面全部的失败规则（审过的新增组件、读不懂的值类型和块、引擎字段、只写属性、prefab 关联、按身份核对引用）：277 关 0 失败；重烘后 1679 个文件逐字节相同；空目录重新烘焙只差新地形文件的 GUID。
- 失败恢复：把一次失败的烘焙模拟成写坏的 prefab、删掉的地形文件夹和一个多出来的文件后恢复快照，19 个文件逐字节回到原样，多出来的文件被删掉。
- 模板改动：见"侧表与模板改动"，在 `Fan.prefab` 里插入 `BoxCollider` 后引擎值仍落在原来的碰撞体上（测完把模板恢复原样）。
- `LevelBaker.BakePilot()`：六关 0 失败；保存后比较的序列化属性从 1.3 万（`level_01`）到 4.5 万（`level_24`）。
- `python3 -I tools/check.py`：通过，含 `level-init-reads` 与 `baked-level-enums` 快照。
