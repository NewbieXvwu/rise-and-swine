# Agent Note: 从代码生成事件拓扑页 docs/events.md，过期就让 check.py 失败

Status: implemented

## Problem

游戏的控制流有一大块走全局事件总线 `EventManager`：约 150 处 `Send`、110 多处 `Connect`。读代码的人在 `EventManager.Send(new UIEvent(...))` 上按"转到定义"只能跳到总线本身，看不到谁在收；反过来从一个处理函数也看不到谁会触发它。手写一份事件清单很快就会和代码对不上，[关卡拆除时的事件泄漏](../bug-fix/2026-11-30-level-teardown-events.md)那次就是靠逐个读代码才找全订阅和退订。

## Decision

- `tools/namecheck/EventTopology.cs` 用 Roslyn 绑定 `Assets/Scripts` 下全部脚本（corlib 加 `StyleUnityApi` 的 Unity 替身），读每个 `#if` 分支，找出 `EventManager.Send/Connect/Disconnect` 的全部调用。类型实参靠语义推断，方法组、lambda、`new OnEvent<T>(...)`、存在字段里的处理函数都按编译器的方式解析。
- 把自己的泛型参数原样转给总线方法的泛型方法算"包装"（`EventManager.SendOnNextUpdate`、`SendCoroutine`、测试辅助 `RoundTrip`、`SimAttempt.SubscribeTo`），反复找直到没有新的；包装的调用点按它给的类型实参列出，包装内部的调用不列。没有代码调用的包装（`SimAttempt.SubscribeTo` 走反射）在摘要里单独点名。
- 生成 `docs/events.md`：顶部摘要（计数、没有匹配 `Disconnect` 的接收者、`TestSupport` 之外没人发送或没人接收的事件类型），然后按子系统（命名空间 `RiseAndSwine.<子系统>`）分节，每个事件一张发送者表、一张接收者表，带文件链接、连接所在方法（`Awake`/`OnEnable`/`Start`/elsewhere）和匹配的 `Disconnect`。
- 页面不写行号：一个调用点用"文件 + 所在类型.成员"标识，同一成员里对同一事件有多处同类调用时加序号（"(2nd)"），链接只到文件、不带 `#L`。这样只有拓扑本身变了页面才变，挪动代码、在调用点上方增删行都不会让它过期，只挪动代码的并行 PR 也不会在这个文件上冲突。
- "匹配的 `Disconnect`"：同一事件类型，指向同一个方法（直接写方法组，或通过持有该方法组的变量），或持有 lambda 的同一个变量；直接写的 lambda 永远不匹配。
- 检查放在 `Program.Run` 里、`CheckAll` 之后：页面和生成结果不一致就报 `docs/events.md: stale (events changed: ...; new: ...; gone: ...); regenerate it with python3 -I tools/check.py --write-events-doc`，按事件小节比较，说出是哪些事件变了；只有摘要不同时说 `the summary`。`check.py --write-events-doc` 负责构建检查器并重写页面，不跑其他检查。
- 总线方法按名字取全部单类型参数的泛型重载：`Connect` 有不带属主和带属主（`Connect(owner, handler)`，[属主订阅](../../proposed/architecture/2026-12-10-owner-scoped-event-subscriptions.md)）两个，都记作 Connect，各自的 `Disconnect` 照常匹配。只认一个重载（`SingleOrDefault`）会在第二个重载出现时抛异常，取第一个（`FirstOrDefault`）会悄悄漏掉带属主的调用点和它们的退订。
- 事件类型也读每个 `#if` 分支：只在某个分支里声明的类型（如只在 `UNITY_EDITOR` 下存在的测试探针事件）在那个分支的编译里绑定，按完全限定名与 `EventManager.Event` 比较。否则调用点读得到、声明读不到，页面会多出一节"未声明为 `EventManager.Event`"。分支的编译只替换当前文件，别的文件里同一分支声明的类型（编辑器专用的属主类型）在其中是错误类型：这时候选的重载再按实参个数筛一次，剩一个就用它，处理函数实参按形参名或位置从语法里取。
- 绑定失败或分不清事件类型的调用报问题，不静默跳过。

## Alternatives considered

- **放进 `CheckAll`** —— 和其他检查一起跑最省事；但自检的夹具用例会加发送调用和探针文件，每个这样的用例都得重新生成页面或者容忍它过期。放在 `CheckAll` 外面，自检另用 `EventTopologyCases` 在一棵小树上覆盖生成和过期检查。
- **带 `file:line` 和 `#L` 锚点** —— 第一版就是这样，点链接直接跳到调用行；但合并队列里同时有约 40 个 PR，任何在事件调用点上方增删一行的 PR 合并后都会让页面过期、让和 main 的合并结果 `check.py` 失败，并在 `docs/events.md` 上冲突（rebase 越过两个 PR 就变了 6 行）。这份代价远大于少点一次"在文件里搜方法名"，所以改为文件 + 成员 + 序号。
- **按 `EventManager.` 文本前缀找调用** —— 实现简单；但抓不到包装调用、`using static`，也推不出省略的类型实参，项目规则也禁止对源码写逐行正则。
- **用 `CodeModel.Load` 的模型** —— 能复用已有的编译；但它要求 `ObjectDeserializer` 等整套游戏代码，自检的小树建不起来。改为按 `CodeModel` 的解析选项自己读文件，`Sources` 缓存让两边共用同一批语法树。

## Consequences

- **收益**：读者从页面上能直接看到每个事件的发送方和接收方；新增的只订阅不退订会出现在摘要里，在评审时就能看到。
- **代价**：链接只到文件，读者要在文件里再找一次成员；增删事件调用、改所在成员名的 PR 仍要重新生成页面，两个 PR 同时改同一事件的发送者或接收者时仍会在该事件小节冲突。生成约 3 秒，加在每次 `check.py` 上。
- **已知上限**：`Assets/Tests` 不在范围内；处理函数身份只看方法和变量，不看接收对象（`a.OnX` 和 `b.OnX` 算同一个）；通过反射调用的包装列不出具体事件。生成时的结果：36 个事件类型，150 处发送、113 处连接、115 处断开；没有匹配 `Disconnect` 的只有 `MusicManager` 在 `Awake` 里连接的两个（常驻对象）；没有 `TestSupport` 之外无人发送或无人接收的事件类型。
