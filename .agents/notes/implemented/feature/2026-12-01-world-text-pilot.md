# Agent Note: 世界空间文字（T1 试点、T2 全量）：TextMesh 换成 TextMeshPro，排版逐字一致

Status: implemented

## Problem

游戏里 1332 个世界空间文字都是旧版 `TextMesh`（动态字体、64 px 位图），Unity 7 之后的路线是 TextMeshPro。[计划](../../../../docs/plans/animation-and-text.md) 的 T1 要求先迁一组样本：主菜单文字、关卡里的零件计数、CJK 提示框、走深度测试的排行榜文字、带货币图标的文字；换完以后锚点、基线、颜色、裁剪、排序、深度、点击区域都和原来一样，只允许 SDF 字形边缘的差别。第一次尝试（草稿 PR #101）在 `TextMesh` 旁边叠一个 TMP 子物体，用动态字体资产，E6 平均差 0.9–31.3，原因是 TMP 自己的排版规则和 TextMesh 不同，单靠调字号和偏移对不齐。

## Decision

### 排版：先把 TextMesh 量准，再让 TMP 照着放

- TextMesh 的排版用一个模型描述（`Assets/Editor/WorldText/WorldTextParity.cs` 的 `LegacyLayout`），并用像素对比证明它和 TextMesh 一致：同样的字体纹理、同样的材质，模型网格和 TextMesh 的渲染结果最大差 1 级（光栅化噪声），覆盖 5 个语言字体、9 种锚点、3 种对齐、行距、多行、首尾空格、空行、内嵌图标。
- 模型的规则（都是量出来的，不是猜的）：
  - 笔位每个字前进 `CharacterInfo.advance`（64 px 时的整数）；行高是 `Font.lineHeight`，第二行起每行再加 `lineHeight × lineSpacing`，末尾空行也算一行；
  - 首个基线在块顶下方 `ascent` 处，`ascent` 是字面在 64 px 时的升部（CC Battle Cry 为 51.2，不是 `Font.ascent` 的 51）；
  - 块宽是最宽一行的笔位宽（首尾空格都算），锚点取块上的点，对齐在块内放每一行；
  - 字距只来自字体的 `kern` 表（只有 AngryBirds 有，73 对，整数像素）。字距作用在“上一个不是空格、制表符、换行的字”和当前字之间，所以会跨空格、跨换行生效；内嵌图标会打断字距；
  - 但对齐时，一行按“笔位宽减去该行最后一个字前的字距”来算宽度；
  - `<quad>` 图标高 `floor(scale × 64)`，宽为高 × 标签里三位小数的 UV 宽高比，站在基线上，前进其宽度。
- `WorldTextLayout`（`Assets/Scripts/Assembly-CSharp/WorldText/`）挂在每个转换后的文字上，保存原来的 `anchor` 和 `alignment`。它订阅 `TMP_Text.OnPreRenderText`，在 TMP 排完版、上传网格之前，按上面的模型重新算每个字的笔位和基线，把顶点和 `textInfo` 移过去；字距也由它按 TextMesh 的规则施加，转换后的文字关掉 TMP 自己的字体特性（TMP 只给相邻字加字距）。
- 同一个组件把渲染器（含 TMP 子网格）的 `localBounds` 设成 TextMesh 的块矩形：读文字渲染器 bounds 的代码拿到和以前一样的值，透明物体按距离排序时也和以前一样。

### 字体资产：从游戏已带的字体烘焙静态 SDF

- `WorldTextFontBuilder` 为 localization 里每个语言字体（以及它们回退的捆绑 CJK 字体）生成 `Resources/localization/fonts/<字体名> SDF.asset`，名字就是 `Localizer.GetTextFont` 加载的名字。字符集是可见 ASCII、Latin-1 和用该字体的各语言全部译文；旧字体没有的字放到它回退的捆绑字体资产里，和以前的回退顺序一致。
- 资产描述的是旧字体，不是字体文件：前进量用旧字体的整数前进量；升部线和行高用旧字体的值；字距对只取 `kern` 表里的对，每对都从 TextMesh 量出来。
- 字形盒用字体引擎画 SDF 时用的整像素盒（`glyphRect` 和向外取整的 bearing），不用它报告的小数轮廓盒。后者会让 TMP 把 SDF 图横向压窄约 4%、左移最多 1 px。
- 采样 48 pt、padding 6；拉丁字体 1024×512，ZCOOL 和 LXGW 2048×2048，Mochiy 2048×1024。图集写成 PNG，导入为 Alpha8 单通道、不压缩、无 mipmap；仓库里全部字体资产约 5 MB。
- 内嵌图标：`WorldTextIconBuilder` 按 `SpriteIconData` 为每个图集材质建一个 TMP sprite asset（`TMP Settings` 的默认 sprite asset 和它的回退），直接用原图集材质画；`TextMeshSpriteIcons` 对转换后的文字写 `<sprite name="[snout]">`，并在上传前把 sprite 的 UV 换成旧标签里三位小数的值。

### 材质：按旧着色器做预设

- `GUI/Text Shader` 在 URP 里不做深度测试（量过：会画在更近的不透明物体上面），`_Custom/Text Shader With Z Test` 做（`LEqual`），且忽略顶点色。预设材质 `Assets/Material/WorldText/<旧材质> (<字体资产>).mat` 记下旧材质的颜色（Z 测试着色器先 clamp）、`_ZTestMode` 和渲染队列（`PartCounterText` 是 3001）。
- TMP Essential Resources 只保留 `TMP Settings`、默认样式表、换行规则文本和 `TMP_SDF-Mobile.shader`。这个着色器删掉了 URP 不用、Unity 7.0 也不再支持的 `Lighting`/`Fog` 固定管线命令，`ZTest` 改为材质属性 `_ZTestMode`。
- `TextMeshLocale` 和 `RefreshLocalizer` 换语言时用新字体的图集，沿用当前材质的颜色和深度测试。排行榜六处原先由 `TextMeshLocaleShader` 恢复深度测试的标签使用现有的深度测试材质预设，错误页的标签沿用自己的预设。转换器清理旧组件时基于原始场景文本删除组件和宿主列表中的对应条目，保留打开场景前的布局和启用状态。

### 转换器与引用重绑

- `WorldTextConverter` 分两步：旧字段类型还在时 `CaptureReferences` 把指向文字和其 Transform 的序列化引用（本资产和所有依赖它的资产）记到 `Library/WorldText/references.json`；改完字段类型后 `Convert` 删除 `TextMesh`、在原位置加 `TextMeshPro` 和 `WorldTextLayout`（保持与其他脚本的相对顺序），复原 Transform（Unity 保留原 fileID，改成 `RectTransform`，矩形是锚点处的一个点），按捕获结果重绑引用，最后 `Verify` 逐条核对。
- 引用指向持有者（场景，或嵌套了目标预制件的预制件）里某个预制件实例的文字时，捕获同时记下这个文字在持有者里的路径和从根开始的兄弟序号，重绑指向该实例自己的文字。预制件资产里的那份文字被所有实例共用，指过去就丢了“是哪个实例”；同名实例只能靠序号区分。`Verify` 不再用重绑时的解析方法求“应指向谁”，而是从实际被指向的对象反查：组件类型、在持有者里的路径和序号、实例的原始来源是否为目标预制件的那个文字。`WorldTextLayoutTests.ConverterKeepsPrefabInstanceReferences` 用两个同名实例覆盖这一点（解析退回旧写法时测试失败，`Verify` 也报错）。对象头里的 `m_CorrespondingSourceObject`、`m_PrefabInstance`、`m_PrefabAsset` 不算引用。
- 场景打开时编辑模式脚本（`GridLayout`、`NeatLayout`）会移动物体，保存场景时这些无关变化会被写进去；转换器保存后把未触碰物体的 YAML 文档恢复成原文，场景 diff 只包含转换的物体。重写文件后，转换器先切到一个新的空场景（不保存），再重新打开重写后的场景；否则 `DestroyImmediate` 留下的内存脏标记会让交互式 Editor 提示保存，之后保存又会把布局变化写回文件。`WorldTextLayoutTests.ConverterLeavesTheEditedSceneClean` 在临时场景上断言 `Edit` 后场景不脏、文件只剩预期删除；`FallbackChainIsIndependentOfLaterTableEdits` 断言 `WithFallbacks` 返回的链是快照，之后改表不会改变它。
- 这次转换的范围：`MainMenu.unity` 的 Facebook 提示气泡和蛋糕赛等级数字（含 4 个描边影子，`PlayerLevelRequirement.levelLabel` 的 5 个引用重绑到 `TextMeshPro[]`），`PartButton`/`DessertButton`/`PartUnavailableButton` 的计数，`tooltip`，`LeaderboardEntry`/`SingleLeaderboardEntry` 的名次及影子，`LeaderboardDialog` 的金币数及影子（`[snout]` 图标）。驱动它们的脚本改为 TMP：`Tooltip`、`PartCounter`、`PartSelector`、`DessertSelector`、`LeaderboardEntry.rankLabel`、`LeaderboardPlayerInfo.totalCoinsWonLabel`、`PlayerLevelRequirement`；共用的 `TextMeshLocale`、`TextMeshHelper`、`TextMeshSpriteIcons` 两条路径并存，到 T2 再删旧路径。`TextUpdated` 等消息的接收者和顺序不变。

### 全量切换（T2）：按区域转换

- 切换按区域分批，每批一个 PR（菜单、选关、关卡内界面、结算与对话框、商店、蛋糕赛与排行榜、制作人员名单，最后退役 `TextSharpener` 和旧代码路径）。`WorldTextConverter.Areas` 列出每个区域的资产；`CaptureReferences("<区域>")` 在旧字段类型下记引用，改完字段类型后 `Convert("<区域>")` 转换资产里的每一个 `TextMesh`，`Verify("<区域>")` 核对。
- 文字和持有引用的对象都按从根开始的兄弟序号定位，名字路径只用于报告和复核：制作人员名单、列表行里大量同级对象同名，按名字会指错对象。项目里只有一个预制件实例（烘焙的 `EpisodeButtonMM_Baked`），没有实例覆盖要迁移。
- `TextMesh.offsetZ`（223 个 0.1、8 个 -0.2）由 `WorldTextLayout.offsetZ` 承接：量过，`offsetZ` 是局部 z，不随字号缩放，字形和 bounds 都移过去。
- `TextMesh` 不画 C0（换行和制表符除外）、DEL、C1 控制字符，也不给宽度；`WorldTextLayout` 作为 TMP 的 `ITextPreprocessor` 在排版前去掉它们，文字本身不变。两条以 U+0090 开头的法语注册文案因此不再画缺字方块（这两条没有被任何界面使用）。
- 玩家名与 mod 文本可能含静态图集外的字符（如 U+0141），旧 TextMesh 用 CC Battle Cry 的动态字体能画出来，TMP 换字体会混字形或豆腐块。`WorldTextFontFallbacks` 在启动时（`RuntimeInitializeLoadType.BeforeSceneLoad`）为每种静态字体用同源字体建一个内存中的动态 TMP 字体（`<字体> Names SDF`，48 px 采样、单个 1024 图集、不开多图集），并把它插到静态字体 **fallback 列表第一位**，其后才是各语言原有的 CJK fallback（每个 CJK fallback 后面跟它的动态孪生）；扩展字符因此用原字体字形，缺字继续走原有 fallback。默认字符串都被静态图集覆盖，不会进入动态资产，截图基线不变。动态字体不落盘：早先把它做成提交的 `<字体> Names SDF.asset`，TMP 会把运行时画过的每个字形烘进资产，跑一次游戏或测试就把工作区弄脏（#155 的本地检查就是这样失败的）。`WorldTextFontBuilder.Build()` 只重建静态资产并写死 TMP 启动时计算的材质 `_ScaleRatioA/C`（0.85714287 / 0.6964286），这样 `ShaderUtilities.UpdateShaderRatios` 找不到变化、不再把材质标脏。`WorldTextConverter.FontAsset` 按 `atlasPopulationMode == Static` 找静态资产。
- 区域划分：`WorldTextConverter.Areas` 列出所有带 `TextMesh` 的资产，每个资产只属于一个区域（`EveryTextMeshHasOneArea` 直接读 prefab/scene 的 `!u!102` 头，不打开场景；GPT 库存的 975 个组件、37 个资产与各区域之和一致）。区域元组的 `Converted` 标记该区域已经 `Convert` 过，“已转换区域没有 TextMesh”的测试只看这些区域，所以下一个区域的定义可以在转换之前就加进来；`Convert` 时把该区域的标记改成 true。
- 制作人员名单的两份预制件共迁移 452 个文字组件。版本号和运行时生成的名单使用 `TMP_Text`，字号按旧版的尺寸比例缩放，阴影沿用旧版的第二层文字和位移。E6 从同一个滚动起点每隔一屏取样一次，覆盖 18 页。
- 收尾盘点覆盖 2,178 个预制件、33 个场景及 11 个资源包标签。没有剩余的旧文字组件，最终改动只收拢运行时分支，把名单的 78 个阴影材质引用换成现有 TMP 预设，并删除锐化开关、旧本地化着色组件及失去消费者的文字材质。旧存档的 `rs_gfx_sharp_text` 键已废弃，设置读取器仍能读取带该键的文件。脚本 `TextMeshLocale` 的 GUID 保留，现只处理 TMP。
- Roslyn 检查禁止新增旧文字类型引用，只允许现有转换器、字体测量和编辑器对照用的临时组件，并固定各文件的引用数。Unity YAML 和长度前缀关卡数据的结构检查拒绝旧文字组件。内置 `GUI/Text Shader` 仍用于关卡场景的遮罩材质。
- 离屏菜单排序包含 TMP 隐藏的子网格，否则日文和简繁中文的条款按钮回退字形会先于按钮底图绘制，截图上只剩底图。
- 商店与战利品箱区域（`shop`）：`Shop`、`Slot`、`UnlockLootCrateSlot`、`NoFreeSlotsPopup`、`PurchaseLootcrateConfirmation`、`PurchaseProductConfirmation`、`DailyChallengeDialog`、`LootCratePopup`、`LootReward`、`KingsFavoritePopup`。`Shop` 的道具计数、`LootCrateSlot` 的价格/计时/状态标签、`UnlockLootCrateSlotDialog` 的价格与计时标签、`PurchaseProductConfirmDialog` 和 `DailyChallengeDialog` 取的文字改取 `TextMeshPro`；`DailyChallengeRevealAd.debugLootCrateLocation` 也改成 `TMP_Text`（引用重绑时字段类型不匹配才会暴露）。`RefreshLocalizer` 增加 TMP 构造：换语言时设 `font` 和 `WorldText.LocaleMaterial`，并把 `fontSharedMaterial` 放回渲染器（`TextDialog`、`LootWheelPopup` 会在运行时换渲染器材质，不放回会留着旧语言的图集）；字号按 TMP 的 `fontSize` 缩放，行距经 `WorldText.ToTextMeshProLineSpacing` 换算。`LootCratePopup`/`LootReward` 的奖励行由 `TextKeyPair` 设置，转换后自动走 TMP 路径。

- 跨区域共用的脚本在过渡期两条路径并存，最后一个 PR 删旧路径：`TextMeshLocale`、`TextMeshHelper`、`TextMeshSpriteIcons`、`Localizer`，以及 `TextDialog` 的运行时部分（确认按钮文字、内嵌图标）。`TextDialog.texts` 这个序列化字段只有 5 个预制件用到（沙盒解锁三个、`NoFreeSlotsPopup`、`GetMoreScrapPopup`），分属三个区域，所以过渡期字段类型是 `Component`（`TextMesh` 或 `TextMeshPro`，名字不变，原有引用照样读出），`TextKeyPair` 的 `Text`、`Wrap`、`EnsureSpriteIcon` 按实际类型分派；最后一个 PR 改回单一类型。
- 内嵌图标：转换后的文字把 `[snout]` 写成 `<sprite name="[snout]">`，标签名里还带着 `[snout]`；对话框重开时会对同一段文字再转换一次（`TextDialog.UpdateTextMeshSpriteIcons`），所以 `TextMeshSpriteIcons.ReplaceOutsideSprites` 跳过已有 sprite 标签里的内容。旧版写的 `<quad>` 里没有标签，不需要这一步。
- 对话框先 `EnsureSpriteIcon` 再 `Wrap`。TMP 的图标标签里有一个空格（`<sprite name="[scrap]">`），旧的按词换行会在标签中间断行，TMP 就把断掉的标签当字面文字画出来（E6 的“补零件”弹窗整段显示成 `NAME="[SCRAP]"` 之类）。`TextMeshHelper.Wrap` 的拉丁文分支换行前把每个 sprite 标签换成形状相同的 `<quad ... />`（旧图标本来就是一个 1 字符的词，相邻两个也算两个），换完再换回标签；CJK 分支本来就把整个标签当一个零宽词，不需要改。这个标签形式只有 `TextMeshSpriteIcons` 会写。
- E6 的 `-rs-capture-offline` 运行在清档之后把 `hatch_install_id` 设成固定值：设置弹窗的客服 ID 就是安装 ID，每次新档都不同。只在离线运行时这样做，避免所有运行登录同一个游客账号。
- `TextMeshLocale` 换语言时，TMP 路径也把渲染器材质设成语言材质：旧路径每次都设渲染器材质；`LootWheelPopup` 先把转动按钮的渲染器材质放回 Awake 时存下的那份再刷新翻译，TMP 的材质 setter 看到值没变就不动，渲染器就留着英文字体的图集，法、意、德、西四种语言的“免费”字形错乱（E6 发现）。
- 中日韩回退顺序每次以字体资产原有的列表为起点，随后清理 TMP 的字形查询缓存，并标记现有文本重新排版。沿用上次生成的列表会保留第一次启动时的顺序，已显示的字也会直接命中旧缓存。蛋糕赛 HUD 把回放中的对手名称按字面显示，与结算页相同。
- 区域外的代码若在运行时按类型取已转换区域的文字（`GetComponent<TextMesh>`），会取到空；每批改动前按引用和 `GetComponent` 调用逐个核对，E6 和冒烟测试兜底。

### 顺带修的缺陷

四个 `LeaderboardFont*` 材质的 `_MainTex` 指向 Unity 内置字体纹理（反编译遗留），排行榜的名次、名字、分数、金币数一直是空白。现在指向 CC Battle Cry 的字体纹理，和其他文字材质一样。这是行为变化（排行榜文字重新可见），也是 E6“之前”截图能拍到这些文字的前提。

## Alternatives considered

- **在 TextMesh 旁叠 TMP 子物体（PR #101）** — 不碰脚本和引用，风险看似最小；但旧组件和新组件同时存在，每个文字多一个渲染器，排版只能按样本手调，E6 对不上，也是 `TextSharpener` 注释里已否掉的路线。
- **只靠 TMP 自己的对齐和字体度量** — 不需要每次排版后再移动顶点；但 TMP 按可见字符和每个字体的升部对齐，尾随空格、块锚点和行对齐不同、回退字形、图标、跨空格字距都会让位置不同，而这些在游戏里都出现。
- **TMP 的字距特性** — 不需要自己查表；但 TMP 只给相邻两个字加字距，还会把不同字体资产的字形索引混在一起查表，和 TextMesh 不同。
- **动态字体资产** — 不用预生成字符集；但打包后仍依赖源字体、首次出现的字形会改图集，排版和截图都不稳定，计划也要求静态图集。玩家名等任意文字的动态回退留给 T2。
- **把图集作为资产内嵌纹理** — Unity 的默认做法；但 YAML 里的纹理数据约为 PNG 的 3–8 倍，仓库会多出约 30 MB。
- **按截图调 `_FaceDilate` 让 SDF 笔画变粗** — 能让差值更小；但这是按眼调参。真正的原因是字形盒错位，修掉以后墨迹边缘与 TextMesh 相差 0.125 字体像素以内，不需要调粗细。

## Consequences

- **收益**：排版与 TextMesh 一致到浮点精度（8 个语言、2052 种排版，笔位和基线最大差 0.004 字体像素）；E6 中除排序打平的排行榜名次外，所有样本的位移 ≤ 0.2 px、渲染器 bounds 差 0，剩下的差别都在字形边缘（`% flat` 接近 0）。字体资产不依赖系统字体，静态、可复现，修改 localization 后重跑 builder 即可。
- **代价与已知上限**：
  - `WorldTextLayout` 每次 TMP 重新生成网格都会遍历一遍字符，文字频繁变化时有额外 CPU 开销。
  - 内存：英文常驻约 0.5 MiB；中文再加 4 MiB（ZCOOL 或 LXGW），日文再加 2 MiB（Mochiy）。
  - 没有实现 `<size>`、`<b>`、制表符（游戏文本里都没有用到），也不转换非零 `offsetZ`、`fontSize`、`fontStyle` 的 TextMesh（库存里没有，转换器遇到会报错），T2 处理。
  - 两条法语注册文案以 U+0090 控制字符开头，TMP 会把它画成缺字方块，旧版什么也不画；不在样本里，T2 处理。
  - 排行榜名次和它的影子排序层、顺序、深度都相同（`SetRank` 把名次的 z 缩放设成 0），谁先画由 Unity 的平局规则决定。两次旧版运行之间就会互换，所以 E6 里这对的差值等于噪声，不是转换造成的。
  - 走不到的文字也照样转换，但 E6 拍不到：Amazon 每日奖励（`RewardDialog` 在没有奖励系统时自毁，`dailyreward*` 预制件）、救猪奖励弹窗（奖励数据只来自移动端回调）、资源下载与加载错误提示。每日奖励两条文字用 `_Custom/Unlit_Alpha8Bit_Color`，按深度测试、忽略顶点色的预设转换；它还写深度，TMP 着色器不写。
  - 缩到一两个像素高的文字（主菜单蛋糕赛按钮上 Spine 缩小的“新模式”牌子）旧版会留下几颗像素，SDF 什么也不画。
  - 文字渲染器的 `castShadows`、`receiveShadows` 被 TMP 关掉；两个着色器都没有投影 pass，画面不变。
  - `TextSharpener` 只处理 TextMesh；转换后的文字本来就清晰，它在 T2 退役。它并不像注释说的那样“排版不变”：放大 N 倍栅格化后，TextMesh 用 N×64 px 下取整的前进量和行度量，位置和 bounds 都会偏离原版的 64 px 排版。4K、锐化开（默认）时实测（8 种语言，`~/rs-screenshots/t1/sharp/`）：真正被放大的只有甜点计数、蛋糕赛等级数字和排行榜名次（零件计数、提示框、气泡、带图标的金币数系数为 1，与原版逐像素相同）；锐化后的旧版相对原版局部位移最大 0.5 px，renderer bounds 差最大 1.3 px；TMP 相对原版最大 0.2 px、bounds 差 0。所以 TMP 与“锐化后的旧版”在排行榜名次上相差最多 0.7 px，这是锐化器自己的偏差，TMP 不跟随（跟随就要按分辨率改变排版，偏离原版）。

## Verification

- `Assets/Tests/WorldText/WorldTextLayoutTests.cs`（EditMode）：TextMesh 与模型逐像素一致；TMP 与模型逐字一致；字距对与 TextMesh 一致；深度测试行为一致；各语言译文的每个字都有字形；每个图标标签都有 sprite；样本预制件已转换且组件顺序正确。
- `unity command script eval 'return WorldTextConverter.Verify();'` 核对样本（包括不能在测试里打开的 `MainMenu.unity`）和 5 条重绑的引用。
- `OffsetZIsTextMeshs`、`ControlCharactersAreTextMeshs` 对照 `TextMesh` 的 bounds 和字形；`SpriteTagsWrapLikeQuads` 用同一句话的 `<quad>` 版和 sprite 标签版对比换行结果（含落在行尾、相邻的两个图标）；`ConverterKeepsPrefabInstanceReferences` 覆盖同名文字和同名实例；`ConvertedPrefabsHaveNoTextMesh` 检查已转换区域的预制件。
- T2 每个区域的 E6：该区域的 `ui/`、`text/<区域>/` 目标，8 种语言 × 1920×1080 与 3840×2160，转换前、转换后和第二次转换前（噪声）三组，`text_pairs.py` 逐个文字对比，另按约一字宽的小块做相位相关，找沿一行累积的位移。
- E6：`ScreenshotCapture` 的 `text/` 目标和 `ui/main_menu`，以 `-rs-capture-locale <语言> -rs-capture-sharp-text 0` 拍 8 种语言 × 1920×1080 与 3840×2160，用 `tools/screenshots/text_pairs.py` 对比裁切图，并以两次旧版运行的差作噪声底。
