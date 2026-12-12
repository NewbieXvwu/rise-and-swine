# Rise and Swine

A maintained fork of Bad Piggies 2.3.6, based on [Bad-Piggies-Original](https://github.com/BP-Innovation/Bad-Piggies-Original) (formerly `bad-piggies-2.3.6`). The game plays exactly like the original; the code is being modernised and made readable, with support for mods planned.

## Download

[Releases](https://github.com/NewbieXvwu/rise-and-swine/releases) contain:

- **macOS** (Apple Silicon): `rise-and-swine-macos-arm64.zip`.
- **iPhone and iPad** (iOS / iPadOS 15 or later): `rise-and-swine-ios.ipa`, unsigned. Sign and install it with a sideloading tool such as AltStore, SideStore or Sideloadly, or install it with TrollStore. Saves appear in the Files app under On My iPhone / iPad › Rise and Swine.

Windows (x64, Mono), Linux (x64), Android (arm64 APK, debug-signed) and Web builds are not released yet. The [Linux Unity workflow](https://github.com/NewbieXvwu/rise-and-swine/actions/workflows/linux-unity.yml) builds them after each change to `main` and keeps them as workflow artifacts for testing.

## Saves

- **macOS**: `~/Library/Application Support/com.newbiexvwu.riseandswine`, always. Unity would switch to `~/Library/Application Support/NewbieXvwu/Rise and Swine` wherever the Editor has created that folder; the game ignores it, so Editor test progress never replaces a real save.
- **iPhone and iPad**: the app's Documents folder, shown in the Files app under On My iPhone / iPad › Rise and Swine.

## Building

1. Install Unity **6000.7.0b11** (the version in `ProjectSettings/ProjectVersion.txt`) with Unity Hub or the [Unity CLI](https://unity.com/), plus the build support module for your platform.
2. Clone this repository and open it: `git clone https://github.com/NewbieXvwu/rise-and-swine.git`, then `unity open rise-and-swine` (or add it in Unity Hub).
3. Build the AssetBundles once, and again after changing anything under `Assets/BundledAssets`: **Assets › Build AssetBundles**. They go to `Assets/StreamingAssets/AssetBundles`, where the game loads them.
4. Open `Assets/Scene/Scenes/UI/SplashScreen.unity` and press Play, or make a build with **File › Build Profiles**.

The release builds run `RiseAndSwine.EditorTools.MacReleaseBuild.Build` and `IosReleaseBuild.Build` (in `Assets/Editor/`) from the command line, and the Linux CI runs `LinuxPlayerBuild`, `WindowsPlayerBuild`, `AndroidPlayerBuild` and `WebPlayerBuild`; see `.github/workflows/`.

## Contributing

Read [AGENTS.md](AGENTS.md) first: it applies to people as well as AI agents. In short, the original physics must not change, many member names are stored in level data and prefabs (so a rename can silently break the game), and `python3 -I tools/check.py` must pass before every commit.

## Why the name?

I suspect that the original name of Bad Piggies (from before the release) is "When Pigs Fly", which happens to be the name of an episode in the final game. Rise and Swine is also an episode of Bad Piggies, which took the place of When Pigs Fly as the second episode, which is why I named this project after it.

## Credits

See [third-party notices](THIRD-PARTY-NOTICES.md) for component credits and license texts, and [licensing research](docs/research/licences.md) for distribution questions still open.

- Texture upscaling uses [4x-UltraSharpV2](https://openmodeldb.info/models/4x-UltraSharpV2) by Kim2091, licensed under [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/).
- Chinese and Japanese text uses [ZCOOL KuaiLe](https://github.com/googlefonts/zcool-kuaile) (Simplified Chinese), [LXGW Marker Gothic](https://github.com/lxgw/LxgwMarkerGothic) (Traditional Chinese) and [Mochiy Pop P One](https://github.com/fontdasu/Mochiypop) (Japanese), all licensed under the [SIL Open Font License 1.1](https://openfontlicense.org). Their license texts are in `Assets/Resources/localization/fonts`.
