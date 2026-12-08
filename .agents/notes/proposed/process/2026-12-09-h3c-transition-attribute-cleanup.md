# Agent Note: H3c 删除 `[FormerlySerializedAs]` 的检查工具和 runbook

Status: proposed

## Problem

[H3 统一命名](../../implemented/process/2026-12-03-h3-uniform-naming.md)定下：序列化字段改名时由改名工具加 `[FormerlySerializedAs("旧名")]`，等所有序列化字段改完，在 6.7 集成 Editor 里串行跑一次 Reserialize All、重建 AssetBundle，确认没有任何资产还存着旧键（包括 prefab 覆盖项的 `propertyPath`），再用一个单独的提交删掉全部 `[FormerlySerializedAs]`。那份 note 只定了顺序，没有工具：

- "确认没有旧键"没有检查。namecheck 的 `YamlChecks` 用 `FindSerializedField` 匹配字段时把旧名也算作合法，所以它看不出旧键还在；prefab 覆盖项的 `propertyPath` 它不解析目标类型。漏掉一个旧键，删掉特性后 Unity 读不到那个值，字段静默回到默认值，不报错。
- 删除特性靠手工或正则：特性和别的特性写在同一个列表里、上面有文档注释、写在声明同一行的情况都有，`using UnityEngine.Serialization;` 删不删要看文件里还用不用这个命名空间。
- 删除特性会改 IL（特性在元数据里），现有的 `compare_il.py` 会报差异，证明不了"除了这些特性什么都没变"。

`[LevelDataName]` 不在这一步：它随 `ObjectDeserializer` 在 I3 之后一起删（[关卡字段别名](../../implemented/architecture/2026-12-01-level-data-name-aliases.md)）。

## Proposal

### 工具（本 PR）

- **`NameCheck --former-names`**（`tools/namecheck/FormerNames.cs`）：在 `Assets` 下所有以 `%YAML` 开头的文件里（prefab、场景、ScriptableObject 资产等，`Tests/**/Fixtures` 除外）结构化地找旧键，复用 namecheck 的 `UnityYaml` 读取器和 `CodeModel`：
  - MonoBehaviour 文档：按 `m_Script` 的 GUID 找到类型，键按 `FindSerializedField` 对到字段（含基类），再按字段声明的元素类型进入嵌套的可序列化类、结构体和它们的列表。键不是字段的现名而是它的某个旧名，就是一处命中。
  - PrefabInstance 的 `m_Modifications`：按 `target` 的 GUID（来自 `.meta`）找到源 prefab 里的对象，经过 stripped 对象（`m_CorrespondingSourceObject`）和源 prefab 里嵌套的 prefab 实例（嵌套实例里对象的 fileID 是实例的 fileID 与对象在那个 prefab 里的 fileID 的异或）解析到真正的组件，再沿 `propertyPath`（`a.b.Array.data[2].c`）逐段对字段。目标解析不出来的覆盖项单独计数，有一个就不算通过：看不全就不能放行。
  - 输出 Markdown：每个旧名的命中数、覆盖项命中数、文件数；有命中或有解析不出的覆盖项时退出码为 1。`NAMECHECK_VERBOSE=1` 时逐条列出位置。
  - 不覆盖：AssetBundle 是这些源文件构建出来的，重建即可；动画曲线绑定现名、不认这个特性（`AnimationChecks` 管）；关卡数据用 `[LevelDataName]`。
- **`RenameMembers strip-formerly-serialized-as`**（`tools/format/RenameMembers/AttributeStripper.cs`）：用快照里 Unity 的编译输入建所有程序集的语义模型，删除绑定到 `UnityEngine.Serialization.FormerlySerializedAsAttribute` 的特性。只含这类特性的列表连同它那一行删掉，列表上方的注释（列表在最前时就是文档注释）挪到后面的内容上，写在声明同一行的列表保留缩进；和别的特性同列表时只删它和它的逗号；之后编译器报 CS8019（未使用）的 `using UnityEngine.Serialization;` 一起删。非活动 `#if` 分支里的特性绑定不到，报出来，什么都不写。它先跑 `FormerNames`，数据里还有旧键就拒绝；`--skip-data-check` 只做演练，不能和 `--write` 一起用。
- **`SourceProof il --drop-attribute TYPE` / `compare_il.py --drop-attribute TYPE`**：两边都不输出这种特性，其余逐字节比较。删除提交的 IL 证明就是"去掉这一种特性后全部相同"。

### 演练结果（`main` `0325babb`）

- `NameCheck --former-names`：196 个旧名（196 个字段）；读了 3716 个 YAML 文件、17083 个脚本文档、41399 个 prefab 覆盖项。还剩 **2919 个旧键**，分布在 76 个文件、160 个旧名上；覆盖项里 0 个；36 个旧名已经没有旧键（LootWheel 20 个、LootWheelPopup 5 个、PartSelector 4 个等，它们的批次改名时连数据一起改了）；0 个覆盖项解析不出。最多的是 `FaceRotation+TargetInfo` 的 6 个字段（1194 个键，32 个文件）、`LevelManager+PartCount` 的 2 个字段（922 个，主要是烘焙关卡）、`Pig+Expression`（256）、`Pig`（192）、`LevelManager+CameraLimits`（88）、`KingPig`（81）。
- `RenameMembers strip-formerly-serialized-as --skip-data-check`：196 个特性、37 个 `using`，37 个文件。源码里文本上有 197 处，多出来的一处是 `LevelDataNameAttribute.cs:11` 注释里的示例。

### 前提（12-09）

- H3b 没有做完：style 基线里还有 3168 个 `field-name`、872 个 `public-unity-field`（194 个文件），每个改名的序列化字段都会再加一个特性。开着的改名 PR 里 #411（灯光，+39）、#420（Sprite，+25）、#427（每日挑战，+58）在加特性。
- 所有序列化字段改完、上面这些 PR 合并之前不开始；开始时队列清空并暂停，期间不合并任何改资产或序列化字段的 PR。

### Runbook

1. **确认前提**：`git grep -c 'FormerlySerializedAs("' -- 'Assets/*.cs'` 的数字和 style 基线的 `field-name`/`public-unity-field` 里属于序列化字段的部分不再变化；开着的 PR 里没有新增 `FormerlySerializedAs`（扫描方法：每个 PR 对它和 `origin/main` 的合并基点做 `git diff -- 'Assets/*.cs'`，数新增行）。
2. **Reserialize**（只改 `Assets`，不改 `.meta` 和 `ProjectSettings`），在集成 worktree 上、持锁：
   ```sh
   python3 -I tools/ci/editor_lock.py -- sh -c '
     set -e
     INT=~/rise-and-swine-int
     python3 -I tools/ci/editor_reset.py "$INT"
     git -C "$INT" fetch -q origin && git -C "$INT" checkout -q --detach origin/main
     unity command script eval "var paths = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(UnityEditor.AssetDatabase.GetAllAssetPaths(), p => p.StartsWith(\"Assets/\"))); UnityEditor.AssetDatabase.ForceReserializeAssets(paths, UnityEditor.ForceReserializeAssetsOptions.ReserializeAssets); return paths.Count.ToString();" --project-path "$INT" --no-banner --timeout 3600
     git -C "$INT" switch -c chore/h3c-reserialize
     git -C "$INT" add -A Assets
     git -C "$INT" -c core.hooksPath=/dev/null commit -qm "Reserialize every asset so that no serialized field keeps a former name"
   '
   ```
   这是机械提交：单独一个提交，合并后把它的哈希加进 `.git-blame-ignore-revs`。`ProjectSettings/AudioManager.asset` 的 `m_DisableAudio` 是检查脚本设的，不提交。
3. **验证数据**：在这个分支上 `NameCheck --former-names` 必须是 0 个旧键、0 个解析不出的覆盖项；`tools/check.py` 通过。
4. **重建 bundle 并跑本地检查**：资产变了，`local-unity-check.sh` 按身份键重新暂存 bundle（T0）；`affected.py level-bake` 会触发整关重烘焙，烘焙器写出的 prefab 必须和重新序列化的逐字节相同；PlayMode 冒烟、物理回放严格哈希、`tools/screenshots` 的截图对比（`capture.py --editor`）都不变。合并这个 PR。
5. **删除特性**（下一个 PR，基于刚合并的 `main`）：
   ```sh
   dotnet run --project tools/format/RenameMembers/RenameMembers.csproj -c Release -- strip-formerly-serialized-as --root . --write
   git grep -n 'FormerlySerializedAs' -- 'Assets/*.cs'   # 只剩 LevelDataNameAttribute.cs 注释里的示例
   ```
   也是单独一个机械提交（加进 `.git-blame-ignore-revs`）。同一个 PR 里把 namecheck 的 `[FormerlySerializedAs]` 计数从通知改成必须为 0 的检查，注释里的示例改写掉。
6. **证明**：`compare_il.py --player-dag 200000P --drop-attribute UnityEngine.Serialization.FormerlySerializedAsAttribute --base main --head HEAD`，三个配置全部相同；`compile-check.py`、`tools/check.py`、本地检查（这一步不改资产，bundle 键不变）。

## Alternatives considered

- **把检查放进 `YamlChecks`，在 `tools/check.py` 里常驻** — 好处是每个 PR 都跑。但 H3b 没完之前旧键是预期的，常驻检查只能是通知；而这个检查只在 H3c 的一个时间点上决定能不能删特性，做成单独的模式更清楚。删特性之后旧名本身就不存在了，`YamlChecks` 会把旧键当成"不是序列化字段"报出来，常驻的保护由它接管。
- **按字符串搜旧名（`git grep "  oldName:"`）** — 简单，但旧名常是 `size`、`count`、`type` 这样的词，别的组件的字段也叫这个名字（演练里 `propertyPath: count` 有 39 处，全是别的类型的字段），按文本会大量误报；嵌套类和覆盖项的目标类型也只有结构化解析才分得清。
- **Reserialize 只跑 prefab 和场景** — 少改一些文件。但 ScriptableObject 资产、`.asset` 里的设置同样存着字段名，漏掉就要再跑一轮；全量跑一次，由验证工具确认。
- **删特性用 Unity 的 API Updater 或手工** — Unity 不提供删除这个特性的更新器；手工改 196 处容易漏掉同列表的特性和多余的 `using`，也没有证明。

## Acceptance criteria

- 工具：`NameCheck --self-test` 里 `FormerNameCases` 通过（组件、嵌套类、列表里的旧键；源 prefab 对象、stripped 对象、嵌套 prefab 里对象的覆盖项；现名、别的类型的同名字段、引擎组件不算；目标不存在的覆盖项算作解析不出）；`RenameMembers --self-test` 的三个 strip 用例通过；`SourceProof self-test` 的四个 drop-attribute 用例通过。
- H3c 完成时：`NameCheck --former-names` 为 0；源码里没有 `[FormerlySerializedAs]`，namecheck 对它是硬性 0 检查；删除提交的 IL 证明（`--drop-attribute`）全部相同；本地检查和截图对比不变。

## Risks

- **Unity 没加载到的资产不会被重新序列化**：例如脚本丢失的组件、Editor 加载失败的 prefab。验证工具会把它们里的旧键报出来，按具体文件处理，不放行。
- **验证工具的盲区**：`[SerializeReference]` 的托管引用（一方代码目前没有）、按字符串存字段名的地方（`MethodCaller`、`PullButton` 存的是方法名，不是字段名）、自定义序列化（`ISerializationCallbackReceiver` 自己写的键）不在它的范围里；动画曲线由 `AnimationChecks` 管。新出现这类用法时要补进工具。
- **重新序列化改动大**：几乎每个资产文件都会被重写（Unity 6.7 的格式细节），合并冲突面很大，所以必须在队列清空时做，且与删除特性分成两个 PR。
