# Agent Note: namecheck 的存档键跨 partial 文件解析

Status: implemented

## Problem

H3g P 切片把 `GameManager.LoadSandboxLevel` 原样搬进新的 partial 文件
`GameManager.LevelFlow.cs` 后，namecheck 重新生成
`tools/namecheck/expected/gameprogress.txt` 时会丢掉
`UndefinedSandboxFile_*` 这些键，`expected/usersettings.txt` 也丢掉
`UndefinedSandboxFile_active_page`。这些键来自
`ProgressKeys.LevelStars(GameManager.CurrentSceneName)` 和
`SettingsKeys.ActivePage(...)`：`CurrentSceneName` 的 getter 读
`m_currentLevelName`，字段由私有 `SetCurrentLevelName(sceneName,
loggedPlaceholder = null)` 写入，而带 `SandboxSelector.UndefinedLevelFile`
的调用正好被搬到了另一个 partial 文件。

根因在 `SaveKeys` 的语法查找：字段的声明、初始化器和赋值只看表达式所在的
第一个 `TypeDeclarationSyntax`，私有 setter 的实参也只扫这个声明。partial
类型的其他声明不在扫描范围里，调用一搬走，`UndefinedSandboxFile` 就不再
进入键；纯移动因此改变（缩小）快照，P 切片的"可证明无行为变化"不再成立。
如果接受缩小后的快照，改坏这些存档键就不会被发现。

## Decision

- `SaveKeys` 通过语义模型取 `INamedTypeSymbol.DeclaringSyntaxReferences`，
  把同一个 partial 类型的所有声明当作一个类型：字段的声明、初始化器和
  赋值，以及私有 setter 的调用，都在所有 part 里找；setter 的调用点按
  `IMethodSymbol` 绑定在全部语法树里找。
- 字段赋值优先按 `IFieldSymbol` 比较，同名 local 不会被当成字段；语义模型
  绑定不了（例如 Unity 类型）时保留原来的语法回退。
- 私有 setter 的参数按 `IParameterSymbol` 识别，调用实参按参数名或位置
  匹配；方法必须属于同一个 partial 类型。带 `[SerializeField]` 的字段和
  public 字段仍然不跟初始化器，和原来一样。
- 自测加一件：常量和字段在一个 partial 文件、键调用在另一个 partial 文件
  时，`--save-key-sites` 的 pattern 必须与二者在同一文件时相同
  （`self_test_key`），由 `SelfTest.CheckPartialSaveKey` 比较两次 listing。
- 其他快照也按 partial 检查过：`level-init-reads` 和 `modding-api` 读编译
  符号、`GetMembers` 和全部 `DeclaringSyntaxReferences`；`static-state` 同样
  用符号找成员，列表本身按文件分节，移动一个静态成员是显式的列表改动，不是
  静默丢失。`known-part-type-uses.txt` 是有意的按文件计数，保持不变。
  `save-enum-names` 的表必须在一个声明里带 `Of`；两个 ID 表要求一个表声明。
  它们 partial 拆开时明确报错，而不是悄悄缩小。

## Testing

- `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --self-test`
  通过，包含新增的 partial 存档键用例。
- `python3 -I tools/check.py` 打印 `All checks passed.`。
- `python3 -I tools/ci/compile-check.py` 打印 `no errors`。
- 在 `main` 上跑 `NameCheck --update-snapshots` 无 diff；把
  `LoadSandboxLevel` 原样搬到 `GameManager.LevelFlow.cs` 的 scratch 副本上
  再跑也无 diff（改动前同样操作会让两个快照各少若干行）。

## Alternatives considered

- **只把 `TypeDeclarationSyntax` 换成"同 namespace 同名类型的所有声明"**：
  不依赖语义模型也能写，但会按名字合并泛型、嵌套类型和另一个 assembly 的
  同名类型，和 `CodeModel` 已有的 partial 合并规则不一致；语义模型直接给出
  编译器认可的那一个类型。
- **让 `LoadSandboxLevel` 留在主文件**（#583 当前的绕过）：快照能保住，但把
  namecheck 的限制变成代码布局的约束，下一个 P 切片还会遇到，PR 描述也不得
  不把它记成已知限制。
- **接受快照里删掉的键**：`UndefinedSandboxFile_*` 不再被守住，以后改坏这些
  存档键不会被 namecheck 发现。

## Consequences

- 收益：partial 拆分和普通搬文件都不再改变存档键快照；
  `UndefinedSandboxFile_*`、`UndefinedSandboxFile_active_page` 等继续被检查。
- 代价：字段和 setter 的解析各多一次 `GetDeclaredSymbol` /
  `DeclaringSyntaxReferences` 遍历；setter 调用点在所有语法树里找，但这类
  私有 setter 很少，新增用例只多两次 site listing。
- 快照文件本身没有改动；这是检查器语义的修正，不是对 `main` 数据的重新审核。
