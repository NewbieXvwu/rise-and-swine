# Agent Note: iOS 包剥离 UnityFramework 的本地符号，符号留在 dSYM

Status: implemented

## Problem

未签名 iOS 包里的 `UnityFramework` 有 124 MiB，其中约 52 MiB 是本地符号表（54 万多条，主要是 IL2CPP 生成的函数名）。玩家设备运行时用不到它们，却让 IPA 多出约 15 MiB（`docs/research/build-size.md` 第 1 步，测量自副本）。这些符号唯一的用处是把崩溃报告里的地址还原成函数名，所以不能直接丢掉。

## Decision

- `.github/scripts/unity-macos.sh xcode-ios` 在 `xcodebuild` 之后、打包 `Payload/` 之前，先用 `dsymutil` 从未剥离的二进制生成 `UnityFramework.framework.dSYM`，再 `xcrun strip -x`：只去掉本地符号，全局符号（导出给 App 可执行文件和 `dlsym` 的）一个不动。
- 同一步做三项检查，任何一项不符就让构建失败：剥离前后 `nm -gU` 列出的已定义全局符号完全相同；二进制的 UUID 不变；dSYM 的 UUID 与二进制相同。原先带链接器 ad-hoc 签名的二进制剥离后重新 ad-hoc 签名并验证（侧载工具安装时都会重新签名；当前构建本来就不带签名）。步骤摘要写出剥离前后的大小和本地符号数。
- dSYM 打成 `rise-and-swine-ios-dSYMs.zip`：作为工作流产物 `ios-dsym` 上传，`main` 的发布作业把它和 IPA 一起附到同一个 GitHub Release，崩溃报告按 UUID 对上这份 dSYM 即可还原函数名。

## Alternatives considered

- **用 Xcode 设置让 xcodebuild 自己剥离**（`DEPLOYMENT_POSTPROCESSING=YES`、`STRIP_INSTALLED_PRODUCT`、`STRIP_STYLE`）— 不用写命令；但这些设置要穿过 Unity 导出的工程和它对 `UnityFramework` 目标的设置，`build` 动作下是否生效、剥到什么程度都要另外验证，而且不会自动检查导出符号和 UUID。显式命令加检查更容易确认。
- **`strip` 不带 `-x`（连全局符号也剥）** — 更小；但 `UnityFramework` 的导出符号是 App 可执行文件和插件链接的接口，剥掉会坏。`-x` 正是研究里在副本上验证过的做法。
- **只把 dSYM 留作工作流产物，不附到 Release** — Release 更干净；但工作流产物有保留期，过期后旧版本的崩溃就无法还原。dSYM 压缩后约 15 MiB，附到 Release 代价很小。

## Consequences

- **收益**：IPA 从 121.63 MiB 降到 106.50 MiB；解包后 `UnityFramework` 从 124.16 MiB 降到 71.83 MiB。
- **代价与已知上限**：崩溃报告需要配合同一构建的 dSYM 才能看到函数名（Release 里附带）。构建本身不生成 DWARF 调试信息，所以 dSYM 只含符号表，还原到函数名为止、没有行号，和剥离前一样。真机启动无法在 CI 上验证，需要侧载一次确认能进关卡和加载资源包。

## Verification

- 在分支上手动运行 iOS Release（run 46533698261，基于 `6abbe443`），与同期 `main` 的 iOS Release（run 46524861203，`b5fd6cc2`）比较：IPA 127,533,268 → 111,676,052 字节（121.63 → 106.50 MiB，−15.12 MiB）；`UnityFramework` 130,131,800 → 75,320,656 字节；两个包的文件列表相同，其余文件只有两次提交间游戏改动带来的几百字节差异。
- CI 日志：本地符号 547,374 → 0，1,372 个已定义全局符号不变，UUID `44095C6E-8E43-3DE8-B231-F9F79F7ACCCC` 未变且与 dSYM 相同。本机下载产物复查：UUID 一致；dSYM 的符号表含 547,374 条本地符号（各类型数量与剥离前相同）；任取一个本地函数地址，`atos` 用 dSYM 还原出函数名，用剥离后的二进制只能得到地址。
- 剥离逻辑先在本机一个小的 arm64 iOS 动态库上试过：UUID 不变，本地符号去掉，导出符号保留。
