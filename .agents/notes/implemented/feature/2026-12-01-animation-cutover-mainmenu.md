# Agent Note: 动画切换第八批：MainMenu 和共享按钮剪辑

Status: implemented

## Problem

B7 后 MainMenu 还剩三个旧组件：StartButton/`Button_MouseOver`、Secret/`MuljuJump`、GearButton/`GearAnimation`。这三个剪辑不是 MainMenu 独有：`Button_MouseOver` 有 12 个 owner（购买/解锁弹窗的 OK/Buy 按钮），`MuljuJump` 还有两个 SecretPart，`GearAnimation` 还有 InGameBuildMenu 的 Gear。只转 MainMenu 会产生三个隔离副本。

`ButtonAnimation`、`PartSecret` 和 `MainMenu` 仍然直接使用 `Animation`；`ToolboxButton` 也还在用旧 API，但它操作的是 Toolbox 根/按钮，不读取 Gear 子物体。

## Decision

- 一起转换三个剪辑的全部 owner：17 个组件，13 个资产（12 个 prefab + MainMenu）。这样原剪辑直接翻成非 legacy，不需要副本。
- `ButtonAnimation` 增加 `AnimationPlayback` 优先、旧 `Animation` fallback 的过渡路径；`ResetAnimation`/`Play`/`Stop`/`GetClip length` 都走同一套。`[RequireComponent(typeof(Animation))]` 移除，因为 RaceLevelButton 会显式添加旧组件，转换后的 prefab 不能再被自动补一个空 Animation。
- `PartSecret.onTapAnimation` 和 `MainMenu.gearButtonAnimation` 改成 `AnimationPlayback`。批次先把这两个序列化字段清空，转换后再按 **子物体上的 playback** 重绑；PartSecret 的组件在根、动画在 Visualization 子物体上。
- 转换器给本批显式 ignored consumers：`MainMenu`（残留的 social/gear 根代码）和 `ToolboxButton`（Toolbox 根/按钮，不读 Gear 子物体）。序列化引用扫描仍是 0。
- `ButtonAnimation` 的 fallback 保留给尚未转换的 ButtonShake owner；等这些批次完成后删除。

## Alternatives considered

- **只转 MainMenu**：三个共享剪辑会各自生成副本，重复 B6/B7 的临时状态。
- **保留 ButtonAnimation/PartSecret 的旧字段**：转换后旧组件被删，字段为空，按钮/秘密点击会静默失效。
- **把 ToolboxButton 整体移植**：它还有 ToolBoxButtonSlide/ToolBoxButton 两个未转换剪辑；本批只忽略它对 Gear 的祖先检查。

## Consequences

- 旧组件 160 → 143，旧剪辑 45 → 42（本批 17 个组件、3 个剪辑；B7 之后的 main 还包含 #155 的 4 个组件变化）。
- `Button_MouseOver` 12、`GearAnimation` 2、`MuljuJump` 3 个 owner 全部使用 playback；`Assets/AnimationClip/Playback` 仍为空且不创建新副本。
- `ButtonAnimation` 继续支持尚未转换的 ButtonShake owner；MainMenu 的 social 代码和 ToolboxButton 的旧路径留给后续批次。

## Testing

- EditMode `MainMenuAnimationCutoverTests`：3/3（prefab owner 数、三剪辑非 legacy、无副本、消费者字段类型和重绑）。
- 完整 PlayMode：51/51 通过（83.45 秒）。
- 完整 EditMode：121/121 通过（361.16 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（136.49 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
