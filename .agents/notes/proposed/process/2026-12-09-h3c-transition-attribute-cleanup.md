# Agent Note: H3c 删除 `[FormerlySerializedAs]` 的检查工具和 runbook

Status: proposed

## Problem

[H3 统一命名](../../implemented/process/2026-12-03-h3-uniform-naming.md)定下：序列化字段改名时由改名工具加 `[FormerlySerializedAs("旧名")]`，等所有序列化字段改完，在 6.7 集成 Editor 里串行跑一次 Reserialize All、重建 AssetBundle，确认没有任何资产还存着旧键（包括 prefab 覆盖项的 `propertyPath`），再用一个单独的提交删掉全部 `[FormerlySerializedAs]`。那份 note 只定了顺序，没有工具：

- "确认没有旧键"没有检查。namecheck 的 `YamlChecks` 用 `FindSerializedField` 匹配字段时把旧名也算作合法，所以它看不出旧键还在；prefab 覆盖项的 `propertyPath` 它不解析目标类型。漏掉一个旧键，删掉特性后 Unity 读不到那个值，字段静默回到默认值，不报错。
- 删除特性靠手工或正则：特性和别的特性写在同一个列表里、上面有文档注释、写在声明同一行的情况都有，`using UnityEngine.Serialization;` 删不删要看文件里还用不用这个命名空间。
- 删除特性会改 IL（特性在元数据里），现有的 `compare_il.py` 会报差异，证明不了"除了这些特性什么都没变"。

`[LevelDataName]` 不在这一步：它已随 `ObjectDeserializer` 在 I3 第 (d) 步删掉（[关卡字段别名](../../implemented/architecture/2026-12-01-level-data-name-aliases.md)，[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)）。

## Proposal

### 工具（本 PR）

- **`NameCheck --former-names`**（`tools/namecheck/FormerNames.cs`）：复用 namecheck 的 `UnityYaml` 读取器和 `CodeModel`，结构化地找旧键：
  - 读哪些文件：`Assets` 下（测试 fixture 也算）所有 Unity 序列化资产的扩展名（`.prefab`、`.unity`、`.asset`、`.anim`、`.mat` 等）都必须是文本 YAML（允许 UTF-8 BOM，不是就报问题），其他以 `%YAML` 开头的文件也读。只认 `%YAML 1.1` 开头的第一版会悄悄跳过 14 个带 BOM 的文件（审阅指出）。
  - 什么是 `[FormerlySerializedAs]`：`CodeModel` 用语义模型绑定（加一个 Unity 特性的替身），别名、常量参数都认，别的命名空间里同名的特性不算；名字不是常量字符串就报问题。删除工具用的是 Unity 的编译输入，删除工具要求它找到的特性和验证工具列出的（`FormerNames.Attributes`：文件、行、名字）逐个相同，只比总数会让"两个变量共用的一个特性"和"漏看的一个特性"互相抵消。
  - 模型：`Assets` 下全部 C#（游戏、Editor 和测试代码，按 Editor 编译的方式带 `UNITY_EDITOR`），因为资产由 Editor 写，Editor 或测试的对象也可能装着游戏类型。类型一律用语义模型走（`CodeModel.SymbolCompilation`，给 `[SerializeField]`、`[SerializeReference]`、`[FormerlySerializedAs]` 加替身）：基类、partial 部分、using 别名、外层命名空间里的同名类型、泛型基类和泛型字段类型都按编译器的方式解析，不再按名字猜（两轮复查里找到的十种绕过大多出在按名字解析上）。字段是否序列化按 Unity 的规则：public、`[SerializeField]` 或 `[SerializeReference]`，自动属性带 `[field: SerializeField]` 的支持字段也算。删除工具只删这个模型覆盖的文件里的特性。
  - MonoBehaviour 文档：`m_Script` 必须是模型里的脚本，`package-scripts.txt` 里的包脚本只计数跳过；GUID 哪里都找不到就是脚本丢了，报问题（故意坏掉的测试 fixture 除外）。键按现名或旧名对到该类型（含基类）的序列化字段，再进入字段值：数组和 `List<T>` 装的是 `T`，其他类型（含泛型类型）装的是它自己。`m_Name` 这类 Unity 自己的键只在文档根上跳过。**对不上任何字段的键是问题**（`known-unresolved.txt` 里列出的除外），所以旧键无论因为什么没被认出，最后都会落到这条上；引擎和库类型的值是 Unity 的键，不读；值的类型是解析不出的类型参数时也是问题。`[SerializeReference]` 的值按 `references.RefIds` 里记的具体类型读 `data`，本仓库定义的程序集（预定义的 `Assembly-CSharp*` 加上 `Assets` 下每个 asmdef）里模型不认识的类型报问题。键不是字段的现名而是它的某个旧名，就是一处命中。
  - PrefabInstance 的 `m_Modifications`：按 `target` 的 GUID（来自 `.meta`）找到源 prefab 里的对象，经过 stripped 对象（`m_CorrespondingSourceObject`）和源 prefab 里嵌套的 prefab 实例（嵌套实例里对象的 fileID 是实例的 fileID 与对象在那个 prefab 里的 fileID 的异或，带符号和清掉符号位两种都试）解析到真正的组件，再沿去掉引号的 `propertyPath`（`a.b.Array.data[2].c`，带方括号时 Unity 加单引号）逐段对字段。目标或某一段解析不出来都算未解析，对不上任何字段的段也一样，有一个就不通过。
  - 输出一张 Markdown 表；有命中、未解析或任何问题时退出码为 1，有问题或未解析的覆盖项时摘要写"无法判断"，不写 0。`NAMECHECK_VERBOSE=1` 时逐条列出位置。参数读完才运行，`--root` 写在后面也生效。
  - 不覆盖：AssetBundle 是这些源文件构建出来的，重建即可；动画曲线绑定现名、不认这个特性（`AnimationChecks` 管）；二进制关卡数据和 `[LevelDataName]` 已删，烘焙关卡的覆盖值按序列化字段名存，在本工具的范围内。
- **`RenameMembers strip-formerly-serialized-as`**（`tools/format/RenameMembers/AttributeStripper.cs`）：用快照里 Unity 的编译输入建所有程序集的语义模型，删除绑定到 `UnityEngine.Serialization.FormerlySerializedAsAttribute` 的特性。只含这类特性的列表连同它那一行删掉，列表上方的注释（列表在最前时就是文档注释）挪到后面的内容上，写在声明同一行的列表保留缩进；和别的特性同列表时只删它和它的逗号；之后编译器报 CS8019（未使用）的 `using UnityEngine.Serialization;` 一起删。非活动 `#if` 分支里的特性绑定不到，报出来，什么都不写。它先跑 `FormerNames`，数据里还有旧键就拒绝；`--skip-data-check` 只做演练，不能和 `--write` 一起用。
- **`SourceProof il --drop-attribute TYPE` / `compare_il.py --drop-attribute TYPE`**：两边都不输出这种特性，其余逐字节比较。删除提交的 IL 证明就是"去掉这一种特性后全部相同"。

### 演练结果（`main` `0325babb`）

- `NameCheck --former-names`（审阅后的版本，`main` `aa2a33f2` 的快照）：196 个旧名（196 个字段）；读了 3731 个 YAML 文件（比第一版多 15 个：14 个带 BOM 的和测试 fixture）、17443 个脚本文档、41399 个 prefab 覆盖项，1323 个包脚本、测试或 Editor 脚本的文档跳过，1 个键对不上字段；0 个问题。还剩 **2919 个旧键**，分布在 76 个文件、160 个旧名上；覆盖项里 0 个；36 个旧名已经没有旧键（LootWheel 20 个、LootWheelPopup 5 个、PartSelector 4 个等，它们的批次改名时连数据一起改了）；0 个覆盖项解析不出。最多的是 `FaceRotation+TargetInfo` 的 6 个字段（1194 个键，32 个文件）、`LevelManager+PartCount` 的 2 个字段（922 个，主要是烘焙关卡）、`Pig+Expression`（256）、`Pig`（192）、`LevelManager+CameraLimits`（88）、`KingPig`（81）。
- `RenameMembers strip-formerly-serialized-as --skip-data-check`：196 个特性、37 个 `using`，37 个文件。与验证工具的 196 个名字一致。源码里文本上还有几处提到这个名字（`LevelDataNameAttribute.cs` 注释里的两处、`LevelDataNameTests.cs:78`），不是特性。

### 前提（12-09）

- H3b 没有做完：style 基线里还有 3168 个 `field-name`、872 个 `public-unity-field`（194 个文件），每个改名的序列化字段都会再加一个特性。开着的改名 PR 里 #411（灯光，+39）、#420（Sprite，+25）、#427（每日挑战，+58）在加特性。
- 所有序列化字段改完、上面这些 PR 合并之前不开始；开始时队列清空并暂停，期间不合并任何改资产或序列化字段的 PR。

### Runbook

1. **确认前提**：`git grep -c 'FormerlySerializedAs("' -- 'Assets/*.cs'` 的数字和 style 基线的 `field-name`/`public-unity-field` 里属于序列化字段的部分不再变化；开着的 PR 里没有新增 `FormerlySerializedAs`（扫描方法：每个 PR 对它和 `origin/main` 的合并基点做 `git diff -- 'Assets/*.cs'`，数新增行）。
2. **Reserialize**（只改 `Assets` 下 Unity 序列化的资产，不改 `.meta`、`ProjectSettings`、脚本、贴图和 `.bytes`），在集成 worktree 上、持锁，先确认 worktree 干净：
   ```sh
   python3 -I tools/ci/editor_lock.py -- sh -c '
     set -e
     INT=~/rise-and-swine-int
     python3 -I tools/ci/editor_reset.py "$INT"
     git -C "$INT" fetch -q origin && git -C "$INT" checkout -q --detach origin/main
     test -z "$(git -C "$INT" status --porcelain -- Assets)"
     unity command script eval "var exts = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { \".prefab\", \".unity\", \".asset\", \".anim\", \".controller\", \".mat\", \".lighting\" }; var paths = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(UnityEditor.AssetDatabase.GetAllAssetPaths(), p => p.StartsWith(\"Assets/\") && exts.Contains(System.IO.Path.GetExtension(p)))); UnityEditor.AssetDatabase.ForceReserializeAssets(paths, UnityEditor.ForceReserializeAssetsOptions.ReserializeAssets); return paths.Count.ToString();" --project-path "$INT" --no-banner --timeout 3600
     git -C "$INT" switch -c chore/h3c-reserialize
     git -C "$INT" add -A Assets
     git -C "$INT" -c core.hooksPath=/dev/null commit -qm "Reserialize every asset so that no serialized field keeps a former name"
     git -C "$INT" push -q -u origin chore/h3c-reserialize
     git -C "$INT" checkout -q --detach origin/main
   '
   ```
   扩展名单子是 12-09 树里实际有的序列化资产类型，执行前按 `FormerNames.SerializedExtensions` 再核对一次。然后从这个分支开 PR（needs-review）。这是机械提交：单独一个提交，合并后把它的哈希加进 `.git-blame-ignore-revs`。`ProjectSettings/AudioManager.asset` 的 `m_DisableAudio` 是检查脚本设的，不提交。
3. **验证数据**：在这个分支上 `NameCheck --former-names` 必须是 0 个旧键、0 个解析不出的覆盖项；`tools/check.py` 通过。
4. **重建 bundle 并跑本地检查**：资产变了，`local-unity-check.sh` 按身份键重新暂存 bundle（T0）；烘焙器已删，烘焙关卡跟其它 prefab 一样由 Unity 重新序列化，之后每条覆盖仍要能解析（namecheck 的 `BakedLevelOverrides`），每关仍要过 `LevelBakeTests.EveryBakedLevelValidates`；PlayMode 冒烟、物理回放严格哈希、`tools/screenshots` 的截图对比（`capture.py --editor`）都不变。合并这个 PR。
5. **删除特性**（下一个 PR，基于刚合并的 `main`）：
   ```sh
   dotnet run --project tools/format/RenameMembers/RenameMembers.csproj -c Release -- strip-formerly-serialized-as --root . --write
   git grep -n 'FormerlySerializedAs' -- 'Assets/*.cs'   # 只剩注释和测试里提到名字的几处，没有特性
   ```
   也是单独一个机械提交（加进 `.git-blame-ignore-revs`）。同一个 PR 里把 namecheck 的 `[FormerlySerializedAs]` 计数从通知改成必须为 0 的检查，注释里的示例改写掉。
6. **证明**：`compare_il.py --player-dag 200000P --drop-attribute UnityEngine.Serialization.FormerlySerializedAsAttribute --base main --head HEAD`，三个配置全部相同；`compile-check.py`、`tools/check.py`、本地检查（这一步不改资产，bundle 键不变）。

## Alternatives considered

- **把检查放进 `YamlChecks`，在 `tools/check.py` 里常驻** — 好处是每个 PR 都跑。但 H3b 没完之前旧键是预期的，常驻检查只能是通知；而这个检查只在 H3c 的一个时间点上决定能不能删特性，做成单独的模式更清楚。删特性之后旧名本身就不存在了，`YamlChecks` 会把旧键当成"不是序列化字段"报出来，常驻的保护由它接管。
- **按字符串搜旧名（`git grep "  oldName:"`）** — 简单，但旧名常是 `size`、`count`、`type` 这样的词，别的组件的字段也叫这个名字（演练里 `propertyPath: count` 有 39 处，全是别的类型的字段），按文本会大量误报；嵌套类和覆盖项的目标类型也只有结构化解析才分得清。
- **Reserialize 只跑 prefab 和场景** — 少改一些文件。但 ScriptableObject 资产、`.asset` 里的设置同样存着字段名，漏掉就要再跑一轮；全量跑一次，由验证工具确认。
- **删特性用 Unity 的 API Updater 或手工** — Unity 不提供删除这个特性的更新器；手工改 196 处容易漏掉同列表的特性和多余的 `using`，也没有证明。

## Acceptance criteria

- 工具：`NameCheck --self-test` 里 `FormerNameCases` 通过（组件、嵌套类、列表里的旧键，带 BOM 的文件和测试 fixture 里的旧键；源 prefab 对象（含带引号的路径）、stripped 对象、嵌套 prefab 里对象的覆盖项；别名、常量写的特性和另一个 partial 部分里的字段；现名、别的类型的同名字段、别的命名空间的同名特性、引擎组件、测试脚本和包脚本不算；目标不存在的覆盖项算作未解析；丢了脚本的组件和不是 YAML 的序列化资产是问题，fixture 里丢的脚本除外）；`RenameMembers --self-test` 的四个 strip 用例通过（含"验证工具不建模的文件拒绝删"）；`FormerNameCases` 还覆盖 GPT 复查的五种绕过（`[SerializeReference]`、Editor 对象里的游戏类型、写在另一个 partial 部分的基类字段、using 别名的字段类型、嵌套类里叫 `m_Name` 的旧字段）和 Claude 复查的六种（泛型包装类型、类型参数字段、using 别名的基类、外层命名空间里有同名诱饵的基类、泛型基类、只带 `[SerializeReference]` 的私有字段），数组元素第一个键下的列表和嵌套映射（DeepSeek 第三轮复查，含外层类型有同名字段的情况；读取器本身也有一个形状用例），外加对不上字段的键算问题、特性逐个比对；`SourceProof self-test` 的四个 drop-attribute 用例通过。
- H3c 完成时：`NameCheck --former-names` 为 0；源码里没有 `[FormerlySerializedAs]`，namecheck 对它是硬性 0 检查；删除提交的 IL 证明（`--drop-attribute`）全部相同；本地检查和截图对比不变。

## Risks

- **Unity 没加载到的资产不会被重新序列化**：例如脚本丢失的组件、Editor 加载失败的 prefab。验证工具会把它们里的旧键报出来，按具体文件处理，不放行。
- **验证工具的盲区**：`[SerializeReference]` 的托管引用（一方代码目前没有）、按字符串存字段名的地方（`MethodCaller`、`PullButton` 存的是方法名，不是字段名）、自定义序列化（`ISerializationCallbackReceiver` 自己写的键）不在它的范围里；动画曲线由 `AnimationChecks` 管。新出现这类用法时要补进工具。
- **读取器的限制**：`UnityYaml` 是按 Unity 的写法读的小读取器，不是完整的 YAML：两格缩进，序列写在键的缩进上，flow 风格的映射（`m_Struct: {old: 1}`）不展开。Unity 对一方的可序列化类写 block 风格，flow 风格和别的缩进只会出现在手改的 YAML 里。数组元素第一个键（`- Steps:`）后面的序列或嵌套映射归这个键；之前的版本把它们挂到元素上，第一个键里的旧键被静默漏看（DeepSeek 第三轮复查），修正后对 `main` 的报告逐字节不变（2919 个旧键、160 个旧名、76 个文件）。读错的形状大多会落到“对不上字段的键是问题”上，但不保证全部。
- **重新序列化改动大**：几乎每个资产文件都会被重写（Unity 6.7 的格式细节），合并冲突面很大，所以必须在队列清空时做，且与删除特性分成两个 PR。
