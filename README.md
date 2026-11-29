# rise-and-swine

Maintained fork of [Bad-Piggies-Original](https://github.com/BP-Innovation/Bad-Piggies-Original) (formerly known as `bad-piggies-2.3.6`)

Currently tested platforms: PC, Mac & Linux Standalone, Android, and WebGL.

Texture upscaling uses [4x-UltraSharpV2](https://openmodeldb.info/models/4x-UltraSharpV2) by Kim2091, licensed under [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/).

Chinese and Japanese text uses [ZCOOL KuaiLe](https://github.com/googlefonts/zcool-kuaile) (Simplified Chinese), [LXGW Marker Gothic](https://github.com/lxgw/LxgwMarkerGothic) (Traditional Chinese) and [Mochiy Pop P One](https://github.com/fontdasu/Mochiypop) (Japanese), all licensed under the [SIL Open Font License 1.1](https://openfontlicense.org). Their license texts are in `Assets/Resources/localization/fonts`.

[Releases](https://github.com/NewbieXvwu/rise-and-swine/releases) contain Apple Silicon macOS apps and an unsigned iPhone and iPad app (`rise-and-swine-ios.ipa`, iOS / iPadOS 15 or later). Sign and install the `.ipa` with a sideloading tool such as AltStore, SideStore or Sideloadly, or install it with TrollStore. Saves appear in the Files app under On My iPhone / iPad › Rise and Swine.

# Why the name?

I suspect that the original name of Bad Piggies (from before the release) is "When Pigs Fly", which happens to be the name of an episode in the final game. Rise and Swine is also an episode of Bad Piggies, which took the place of When Pigs Fly as the second episode, which is why I named this project after it.

# Building

Firstly, clone the repository (`git clone https://code.chipmunk.land/ChipmunkMC/bad-piggies-2.3.6.git`), and then open it in the Unity Editor.

Next, switch to your preferred platform, and generate AssetBundles with Assets > Build AssetBundles.

Then, copy all files ending in `.unity3d` from the `Assets/AssetBundles` folder to `StreamingAssets/AssetBundles` (create the directory if it doesn't exist).

Now, you can either play in the editor, or build and run the game.
