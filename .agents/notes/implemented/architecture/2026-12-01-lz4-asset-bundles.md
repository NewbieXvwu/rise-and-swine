# Agent Note: 所有平台的资源包改用 LZ4

Status: implemented

## Problem

`CreateAssetBundles` 只给 iOS 和 Web 用分块 LZ4，macOS、Linux、Windows、Android 用默认的 LZMA。LZMA 包在 `AssetBundle.LoadFromFileAsync` 打开时整包解压进内存，包不卸载就一直占着（`docs/research/runtime-memory.md`）：音乐包常驻，章节包在关卡里常驻，所以第 1 章关卡里有 5.65 MB、第 6 章有 30.27 MB 的解压副本，Android 因为纹理格式更大，分别是 9.98 MB 和 38.26 MB。LZ4 包按块读取，不需要整包副本。

## Decision

- `CreateAssetBundles.Build` 对所有平台用 `BuildAssetBundleOptions.ChunkBasedCompression`。加载代码不变：非 Web 平台仍用 `LoadFromFileAsync`，Web 仍用 `UnityWebRequestAssetBundle`，打开、取资源、卸载的时机都不变。包里的内容不变（各包解压后的大小与改前逐个相同），只换了压缩方式。
- 代价是文件变大：桌面平台的 11 个包从 23.70 MB 到 30.59 MB（+6.89 MB），Android 从 29.02 MB 到 38.67 MB（+9.65 MB，APK 不再压缩 StreamingAssets 里的包，所以 APK 增加同样多）。维护者已批准这项内存换体积的取舍（`docs/research/runtime-memory.md` 的第二优先项）。

## Alternatives considered

- **保持 LZMA，打开后用 `AssetBundle.RecompressAssetBundleAsync` 在本机转成 LZ4 缓存** — 包体不变；但第一次运行要写一份额外的缓存，要处理缓存失效和磁盘空间，而且加载路径变了。直接发 LZ4 简单得多。
- **不压缩（`UncompressedAssetBundle`）** — 读取最快；但桌面包会从 24 MB 涨到 58 MB，LZ4 已经去掉了整包解压，没有必要再多付 28 MB。
- **只给 Android 换 LZ4** — 内存最紧的平台先受益；但桌面平台同样常驻整包副本（第 6 章 30 MB），多出的 7 MB 包体在桌面上不是问题。

## Consequences

- **收益**：打开的 LZMA 包不再有整包解压副本。启动时音频包和音乐包的 6.90 MB（音频包初始化后卸载，音乐包的 2.79 MB 常驻），第 1 章关卡 5.65 MB（Android 9.98 MB），第 6 章 30.27 MB（Android 38.26 MB）。解码也快得多（研究里离线测的全部 11 个包：LZMA 723 ms，LZ4 9 ms）。
- **代价与已知上限**：发布包变大：macOS ZIP +4.77 MB，Linux tar.gz +4.84 MB，Windows ZIP +4.82 MB，Android APK +9.67 MB；iOS 和 Web 本来就是 LZ4，不变。LZ4 仍有块缓冲、索引和文件页；实际常驻峰值要在播放器里采样，CI 上没有做。纹理按平台压缩（`build-size.md` 的后续步骤）会缩小包体，也会缩小这里的增量。

## Verification

- 分支上手动运行 macOS Release（run 46533904672）和 Linux Unity（run 46533909650），与 `main` 最近一次的产物比较（macOS Release Build 79，`096c9032`；Linux Unity run 46518461667，`096c9032`）。用一个只读 UnityFS 头和块表的小脚本统计每个包：改后 macOS、Linux、Windows、Android 的 11 个包全部是 LZ4HC 块（少数块不压缩），每个包解压后的大小与改前相同；Web 的包大小逐字节不变。
- Linux Unity 的编辑模式和播放模式测试通过，四个播放器都构建成功。严格物理回放这一步失败，原因与本改动无关：本次 runner 是 `amd-epyc-9v45`，没有它的 CPU 基线；698 条回放的哈希与 `main` 那次运行（`096c9032`）完全相同，也与仓库里 `amd-epyc-7763` 的基线完全相同。
- 没有在 Unity 里本地运行，也没有在真机上测内存。
