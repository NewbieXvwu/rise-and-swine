# Agent Note: 只跑物理、不跑游戏循环的快速回放

Status: rejected — 游戏大量影响物理的逻辑在 Update 里，跳过游戏循环测到的就不是这个游戏

## Problem

物理回放需要加载关卡、跑完整游戏循环，统计层全量要几个小时，对 CI 不友好。项目所有者问能否更快地无头跑完。

## Proposal

只实例化关卡和载具，然后在紧循环里直接调用 `PhysicsScene.Simulate`，跳过 Update、协程、渲染和菜单。

## Alternatives considered

- **在无头开发版播放器里跑（`-batchmode -nographics`，按关卡分片多进程并行）** — 保留完整游戏循环，只去掉渲染和菜单；播放器构建一次后不需要 Editor 和许可证就能在多台机器上跑。这是被采纳的方向（待实现）。前提是先实测 `-nographics` 与有画面时哈希一致；**如果不一致，要找出原因，不能直接放弃这条路**——不一致本身说明有游戏逻辑读取了渲染状态，玩家的物理可能也受影响。

## Risks

若有人重提：必须先证明被跳过的 Update/FixedUpdate 逻辑不影响任何刚体（发动机推力、磁铁、拳套、气球、`SuperMagnet`/`SpringBoxingGlove`/`PartSecret` 都在 Update 里改力或速度），否则测试结论无效。
