# Third-party notices

Rise and Swine is a fan fork of Rovio's *Bad Piggies* 2.3.6. The original game code, art, audio and levels come from Rovio's game. Third-party components retain their own terms. The repository's [MIT license](LICENSE) applies only to material the licensor has the right to license. See the [licensing research](docs/research/licences.md) for evidence and unresolved permissions.

The source column covers copies in a public source distribution. A package manifest, lock entry or installation command references a dependency. The dependency's own terms govern redistribution of its files. The player column describes obligations when the component is included in a distributed binary. Unity may include different files in each target or build configuration. The notices in this file and the linked local font licenses belong with the applicable artifacts.

## Game code and shaders

| Component and provenance | Public source | Distributed players |
| --- | --- | --- |
| **Spine C# and Unity runtimes**, matching Esoteric Software 3.4.02 (`ef501314`), recovered from the original build. `Assets/Scripts/Assembly-CSharp/Spine/` and the associated `Assets/Shader/SpineSkeleton.shader` are part of the inventory. [Tagged v2.5 license](https://github.com/EsotericSoftware/spine-runtimes/blob/ef5013143178918ddfc7cabfbddeae7aec7cf84e/LICENSE) | The default grant is for personal or internal use. Establish permission for public source and adaptation and retain the notices. Include the full terms below for redistribution under v2.5. The separate shader's exact upstream revision is unverified. | Establish the applicable integration and distribution grant. Include its required copyright and full license with the build. The [Spine analysis](docs/research/licences.md#spine-3402) distinguishes the tagged terms and the current Editor agreement. |
| **E2D terrain**, Ondřej Mocný, adapted from the E2D 1.0.0 lineage. Exact game revision unknown. `Assets/Scripts/Assembly-CSharp/e2d*.cs` and `Assets/Resources/{curve,fill}.shader`. [Author's original 1.0.0 package, including `Assets/e2d/LICENSE.txt`](https://dspace.cuni.cz/bitstream/handle/20.500.11956/49483/DPPR_0_0__0_282870_0_104790.unitypackage?sequence=4&isAllowed=y) | Zlib requires keeping the original notice, identifying altered source and crediting the original correctly. This repository's recovered and adapted files are altered source. The original `e2dTriangulator.cs` credits the [Unify Community Triangulator](https://www.unifycommunity.com/wiki/index.php?title=Triangulator). | Product acknowledgement is optional under Zlib. Do not misrepresent origin. The grant for the upstream triangulator is unverified. |
| **MentalTools** Bézier mesh code. Publisher, version and license unknown. `Assets/Scripts/Assembly-CSharp/MentalTools/`. [Provenance search](docs/research/licences.md#identifying-older-components) | No public source grant verified. | No binary grant or required notice verified. |
| **SharpJson** parser, Adriano Tinoco d'Oliveira Rezende, based on Patrick van Bergen's parser. Matching 2016 snapshot included in Spine 3.4.02. `Assets/Scripts/Assembly-CSharp/SharpJson/`. [Tagged parser and MIT text](https://github.com/EsotericSoftware/spine-runtimes/blob/ef5013143178918ddfc7cabfbddeae7aec7cf84e/spine-csharp/src/Json.cs#L49-L75) | Keep the copyright, MIT permission/disclaimer and parser provenance below. | Include the copyright and MIT permission/disclaimer with substantial copies. The containing Spine runtime has separate terms. |
| **MiniJSON**, older Unity community `Hashtable` parser derived from Patrick van Bergen's example. Exact version, adapter author and grant unverified. `Assets/Scripts/Assembly-CSharp-firstpass/MiniJSON.cs`. [Matching lineage](https://github.com/oddgames/UIToolkit/blob/81362752de5601b29e9465715480bdcd03d4ccea/Assets/Plugins/MiniJSON.cs) | The upstream comment documents provenance. Confirm license and attribution for the matching implementation. | No binary grant verified for this implementation. |
| **Pathfinding.JsonFx**, A* Pathfinding Project adaptation of Stephen M. McKamey's JsonFx reader. Exact A* release unverified. `Assets/Scripts/Pathfinding.JsonFx/`. [Older reader and header](https://github.com/piplay-fork/jsonfx-for-unity3d/blob/b4bf550cf81fab69448d97c12efed78a50d3c538/JsonFx/JsonFx.Json/JsonReader.cs) · [Upstream JsonFx license](https://github.com/jsonfx/jsonfx/blob/1c72c653a2c93b9733e1505417b8ff20ab483b68/LICENSE.txt) | Retain the MIT notice for the identified JsonFx lineage. Confirm the terms for the A* modifications. | Include the corresponding MIT notice for the JsonFx portion and confirm the binary grant for the adaptation. |
| **FidelityFX Super Resolution 1.0**, AMD RCAS shader portions in [`RS_DesktopPost.shader`](Assets/Shader/RS_DesktopPost.shader), pinned to `a21ffb8f`. [Exact MIT license](https://github.com/GPUOpen-Effects/FidelityFX-FSR/blob/a21ffb8f6c13233ba336352bdff293894c706575/license.txt) | The shader already retains the AMD copyright and MIT terms. Preserve both. | Include the AMD copyright and MIT permission/disclaimer with builds containing the shader. |

[`RSTrackpad.mm`](Assets/Plugins/macOS/RSTrackpad.mm) is the only source plug-in under `Assets/Plugins`. The fork added it as an AppKit and system API bridge. The macOS player compiles it into `GameAssembly`. There is no separately bundled third-party plug-in in that directory. [Introduction](https://github.com/NewbieXvwu/rise-and-swine/commit/a35204f2a550392978ad8776d4c81a8b8454635f)

[`PlayFabRest.cs`](Assets/Scripts/Assembly-CSharp/PlayFabRest.cs) is the fork's own client for the PlayFab service. It uses Unity networking and Newtonsoft.Json. PlayFab's REST API is an external service dependency. Its service terms are separate from redistribution of SDK code. [REST API](https://learn.microsoft.com/en-us/rest/api/playfab/) · [Replacement commit](https://github.com/NewbieXvwu/rise-and-swine/commit/b804b61c9ea558f90b8e7bbaa368e49e11754f10)

### Historical PlayFab SDK and Ionic

The public Git history includes PlayFab Unity SDK **2.39.180409**, its **SimpleJson** component, and the **Ionic.Crc / Ionic.Zlib** subset of Dino Chiesa's DotNetZip. `PlayFabSettings.SdkVersion` identifies the SDK tag, whose `licenses/` directory supplies the applicable texts for the bundled copies. A standalone DotNetZip version number could not be verified. `b804b61c` removed these three components from the current tree and subsequent player builds. The current `MiniJSON.cs` is a different library.

| Historical component and exact tagged terms | Historical source copies | Historical binary copies |
| --- | --- | --- |
| [PlayFab Unity SDK 2.39.180409, Apache 2.0](https://github.com/PlayFab/UnitySDK/blob/930c525de2062b48803600185cf2800ab2394de9/LICENSE) | Include Apache 2.0, retain applicable notices, mark modified files and carry applicable upstream `NOTICE` attribution where present. | Include Apache 2.0 and applicable `NOTICE` attribution. |
| [Ionic subset at SDK 2.39.180409, Microsoft Public License](https://github.com/PlayFab/UnitySDK/blob/930c525de2062b48803600185cf2800ab2394de9/licenses/ionic.zlib-license.txt) | Retain copyright, patent, trademark and attribution notices. Include the complete Ms-PL and distribute the covered source under it. | Retain those notices and distribute the covered object code under terms that comply with Ms-PL. The upstream files credit Dino Chiesa and Microsoft and identify the zlib lineage. |
| [SimpleJson 1.0.0 as bundled in SDK 2.39.180409, MIT](https://github.com/PlayFab/UnitySDK/blob/930c525de2062b48803600185cf2800ab2394de9/licenses/SimpleJson-license.txt) | Include the copyright of The Outercurve Foundation and the permission/disclaimer. | Include the same notice with substantial copies. |

## Fonts

The paths in the first column are under `Assets/`. They cover nine tracked `.ttf` and `.otf` files. The tree has no `.fnt` files. The three open fonts are under **SIL Open Font License 1.1**. For source or player copies containing them, include their copyright and full OFL. The OFL permits bundling with a program and applies to the font software itself. It prohibits selling the font by itself and restricts reserved font names for modified versions where names are reserved. The full license files here supply the per-font terms. Include these files with the distributed fonts as accessible standalone text or in a readily viewable appropriate metadata field. [OFL 1.1](https://openfontlicense.org/open-font-license-official-text/)

| Files | Family, version and provenance | License or open status |
| --- | --- | --- |
| `Font/CCBattleCryRegular.otf`, `Resources/localization/fonts/ccbattlecryregular.otf`, `Resources/localization/fonts/ccbattlecryregular-zh-cn.otf`, `Resources/localization/fonts/ccbattlecryregular-zh-tw.otf` | **AngryBirdsPiggies**, 1.000. John Roshell, copyright © 2012 Active Images (Comicraft). Four identical binaries with locale-specific Unity import settings. | Exact **Active Images Font License Agreement** is embedded as OpenType `name` ID 13 in each copy. It gives the purchaser limited use in personal, business or distributed projects. Public raw-font and player redistribution authority remains unverified. [Embedded agreement pointer, name ID 14](https://www.comicbookfonts.com/contact/license.html) · [Evidence](docs/research/licences.md#identifying-older-components) |
| `Resources/localization/fonts/angrybirds-regular.ttf`, `Resources/localization/fonts/angrybirds-regular-ja-jp.ttf` | **AngryBirds**, font revision 1.0. Two identical binaries from the game lineage. Publisher and license unverified. | Both raw-file and player redistribution terms remain unverified. [Evidence](docs/research/licences.md#identifying-older-components) |
| `Resources/localization/fonts/lxgwmarkergothic-regular.ttf` | **LXGW Marker Gothic**, 1.012, LXGW Marker Gothic Project Authors. | [Bundled OFL and copyright](Assets/Resources/localization/fonts/lxgwmarkergothic-OFL.txt) · [Upstream](https://github.com/lxgw/LxgwMarkerGothic) |
| `Resources/localization/fonts/mochiypoppone-regular.ttf` | **Mochiy Pop P One**, 2.000, MochiyPop Project Authors. | [Bundled OFL and copyright](Assets/Resources/localization/fonts/mochiypoppone-OFL.txt) · [Upstream](https://github.com/fontdasu/Mochiypop) |
| `Resources/localization/fonts/zcoolkuaile-regular.ttf` | **ZCOOL KuaiLe**, 2.001, ZCOOL KuaiLe Project Authors. | [Bundled OFL and copyright](Assets/Resources/localization/fonts/zcoolkuaile-OFL.txt) · [Upstream](https://github.com/googlefonts/zcool-kuaile) |

## Unity and package notices

Rise and Swine was made with Unity®. Unity is a trademark or registered trademark of Unity Technologies

Copyright © 2005-2026 Unity Technologies. All rights reserved.

The [package lock](Packages/packages-lock.json) resolves these packages against Unity **6000.7.0b11**, changeset `9a8d8be46479`. The [Unity Editor Software Terms §§2.2 and 2.12](https://unity.com/legal/editor-terms-of-service/software) govern the Unity player runtime and its attribution. They permit runtime distribution embedded in projects under the applicable agreement and require preservation of Unity's notices and disclaimers. The public source carries project assets and package references. Redistributed engine or platform binaries are governed by their applicable terms. Check the target's Unity and platform notices, including notices for any embedded open-source code, against the actual player artifacts.

The **Unity Companion License** applies to the packages indicated below. Its §5 requires the license and associated copyright with substantial copies in source or binary form. It limits use to authoring or distributing Unity-dependent content under a valid engine license. Unity's package-specific `LICENSE.md` identifies the copyright and the applicable text. A `Third Party Notices.md` file identifies separately licensed material. For the built-ins, the files cited below are from the exact installation's `Unity.app/Contents/Resources/PackageManager/BuiltInPackages/<package-id>/` on macOS. [Official 6000.7.0b11 release](https://unity.com/releases/editor/beta/6000.7.0b11) · [Unity Companion License text](https://unity.com/legal/licenses/unity-companion-license)

| Package and version | Package license and third-party contents | Player or tool role |
| --- | --- | --- |
| Unity URP, Render Pipelines Core, URP Config and Shader Graph **17.7.0** | Unity Companion License. URP lists **NVIDIA FXAA3_11.h** (BSD-style terms below). Core lists **AMD RadeonRays 4.1** (MIT), **Bullet Physics SDK** (Zlib, revision unspecified) and **Sobol sampler** (MIT, revision unspecified). Core also carries **Inter** (OFL 1.1 with reserved font name `Inter`, exact notice in `Samples~/Common/TextMesh Pro/Resources/Fonts & Materials/Inter-LICENSE.txt`). | URP and Core supply player shaders and runtime. Inter is in an unimported sample. Shader Graph primarily authors shaders, and its Shader Graph Library is in the Apple player assembly manifests. Use the exact built-in notices for corresponding material in a redistribution. |
| Unity Input System **6.7.0** | Unity Companion License in built-in `LICENSE.md`. No separate package-level third-party notice file was found in this version. | Player input and editor tooling. Carry the package copyright and license with substantial copies. |
| Unity UI (uGUI) **2.7.0**, Collections **6.7.0**, Profiling Core **1.0.3** | Unity Companion License in each built-in `LICENSE.md`. | Player or build dependencies. Carry the applicable copyright and license with substantial copies. |
| Unity Graph Authoring **1.0.0**, Searcher **4.9.5** | Graph Authoring is an editor dependency of Shader Graph, with no separate `LICENSE.md` found in the exact built-in. Searcher uses Unity Companion **Package** License v1.0, in its own archive. It requires the copyright and full terms with substantial copies and limits use to Unity-dependent content. [Exact Searcher package](https://download.packages.unity.com/com.unity.searcher/-/com.unity.searcher-4.9.5.tgz) | Editor dependencies. Confirm the grant for any proposed republication of Graph Authoring files. |
| Unity Test Framework **1.9.0**, Unity custom NUnit **2.1.1**, Performance Testing **6.7.0** | Framework and Performance use the Unity Companion License. Custom NUnit uses the [Unity Package Distribution License](https://unity.com/legal/licenses/unity-package-distribution-license), which grants distribution of integrated binaries with project content. NUnit's package notice identifies **NUnit 3.5** (MIT). Performance lists **Perfolizer** (MIT, version unspecified). Keep source-package notices and include the applicable MIT terms with copies shipped in test players. | Testing dependencies. The normal game build does not request test assemblies. Check any separately distributed test player. |
| Unity Burst **2.0.0** | Editor-bundled compiler. `Unity.app/Contents/Resources/Burst/Third Party Notices.md` covers LLVM (Apache 2.0 with LLVM exception and legacy NCSA), Mono.Cecil and .NET material (MIT), and Smash (BSD-2-Clause). Component revisions are unspecified there. | Use the exact module and compiler notices when shipping Burst material. LLVM's exception can waive specified Apache §4 terms for LLVM portions embedded in compiler output. Bundling the compiler itself has separate obligations. |
| Unity Mono.Cecil package **1.11.6** | Unity Companion License. **Mono.Cecil 0.11.5** with a graft from [upstream #914](https://github.com/jbevain/cecil/pull/914) is MIT. Its package carries the original notices. [Exact package](https://download.packages.unity.com/com.unity.nuget.mono-cecil/-/com.unity.nuget.mono-cecil-1.11.6.tgz) | Editor and build dependency of Collections and Pipeline. Include its notices if redistributing the DLLs. |
| Unity Newtonsoft.Json package **3.2.2** | Unity Companion License for the package. **Newtonsoft.Json 13.0.2** is MIT. The package also credits **Json.Net.Unity3D**, **Newtonsoft.Json-for-Unity** and **com.newtonsoft.json** (each MIT, revisions unspecified). [Exact package and notices](https://download.packages.unity.com/com.unity.nuget.newtonsoft-json/-/com.unity.nuget.newtonsoft-json-3.2.2.tgz) · [Upstream 13.0.2 license](https://github.com/JamesNK/Newtonsoft.Json/blob/13.0.2/LICENSE.md) | Used by the player for PlayFab JSON. Include the package license and all applicable copyright/permission notices. |
| Unity Pipeline **1.0.1** | [Unity Terms of Service](https://unity.com/legal/terms-of-service). Bundles renamed copies of **Roslyn Common and CSharp 3.11.0**, **System.Collections.Immutable and System.Reflection.Metadata 10.0.1**, and **System.Runtime.CompilerServices.Unsafe 6.1.2**, all MIT. [Exact package and notices](https://download.packages.unity.com/com.unity.pipeline/-/com.unity.pipeline-1.0.1.tgz) | Editor tooling with conditional player support. The sampled Apple player assembly manifests list `Unity.Pipeline.Attributes.dll`. The renamed compiler DLLs are absent from the manifests. Include their MIT notices in any player or tool bundle that ships them. |
| Built-in `com.unity.modules.*` **1.0.0** and Unity IL2CPP/.NET player runtime | The module list is in the lock; modules come with the exact editor. Unity's runtime terms and the platform installation notices apply. For macOS/iOS the installed `PlaybackEngines/<target>/il2cpp/unityaot/arm64/LICENSE.txt` supplies the .NET Foundation and Contributors MIT terms for the AOT class libraries. | Integrated player runtime. Include the notices accompanying the materials used by the target. Windows, Linux, Android and Web need their own checks for Mono, native libraries, platform SDK redistributables and web toolchain output as applicable. |

## Tools, build services and texture processing

These dependencies are referenced or installed for development and CI. Their distributions, including Python wheels, can contain additional libraries. Preserve the notices for the actual distribution when repackaging it.

| Use | Components and versions | Copying or redistributing the dependency |
| --- | --- | --- |
| `tools/namecheck` (.NET 8 target) | **Microsoft.CodeAnalysis.CSharp** and **Microsoft.CodeAnalysis.Common 4.12.0** ([Roslyn license, exact package source revision](https://github.com/dotnet/roslyn/blob/dfa7fc6bdea31a858a402168384192b633c811fa/License.txt)); **Microsoft.CodeAnalysis.Analyzers 3.3.4** ([exact source revision](https://github.com/dotnet/roslyn-analyzers/blob/22ea6422f85b05ca0793cc3b76375487be407f5d/License.txt)); **System.Collections.Immutable** and **System.Reflection.Metadata 8.0.0** ([.NET exact source revision](https://github.com/dotnet/runtime/blob/5535e31a712343a63f5d7d796cd874e563e5ac14/LICENSE.TXT)). Versions are from the project reference and .NET 8 restore. | MIT. Keep copyright, permission and disclaimer with source and binary copies. Preserve the restored packages' third-party notices if publishing those packages or a bundled tool distribution. |
| `tools/screenshots` | **Pillow** (MIT-CMU for current releases, historical Pillow releases used the HPND-style PIL grant) and **NumPy** (core BSD-3-Clause). Python package versions are unpinned. [Pillow license history](https://pillow.readthedocs.io/en/stable/about.html#license) · [NumPy license](https://github.com/numpy/numpy/blob/main/LICENSE.txt) | Keep copyright and terms/disclaimer in source and include them in the material accompanying redistributed binaries or wheels. Include any extra wheel notices. The scripts install/use libraries on the tool host. |
| `tools/upscale_textures.py` | **PyTorch** (core BSD-3-Clause), **SciPy** (core BSD-3-Clause), **Spandrel** and optional **Spandrel Extra Arches** (MIT package metadata), plus Pillow and NumPy. Versions are unpinned. [PyTorch](https://github.com/pytorch/pytorch/blob/main/LICENSE) · [SciPy](https://github.com/scipy/scipy/blob/main/LICENSE.txt) · [Spandrel](https://pypi.org/project/spandrel/) · [Extra Arches and architecture terms](https://github.com/chaiNNer-org/spandrel/tree/main/libs/spandrel_extra_arches#license) | BSD requires copyright, terms and disclaimer in source and accompanying materials for binaries, and limits endorsement. For MIT retain copyright, terms and disclaimer on substantial copies. Preserve the applicable wheel and architecture notices. The script uses these on the tool host. |
| Workflow tools | GitHub Actions `checkout` **7.0.1**, `cache` **6.1.0**, `setup-dotnet` **6.1.0**, `upload-artifact` **7.0.2**, `download-artifact` **8.0.2** (MIT). [checkout](https://github.com/actions/checkout/blob/v7.0.1/LICENSE) · [cache](https://github.com/actions/cache/blob/v6.1.0/LICENSE) · [setup-dotnet](https://github.com/actions/setup-dotnet/blob/v6.1.0/LICENSE) · [upload-artifact](https://github.com/actions/upload-artifact/blob/v7.0.2/LICENSE) · [download-artifact](https://github.com/actions/download-artifact/blob/v8.0.2/LICENSE) · [actionlint **1.7.12**, MIT](https://github.com/rhysd/actionlint/blob/v1.7.12/LICENSE.txt) | Workflow references and a CI download. Preserve the MIT notices with redistributed copies and the release's own dependency notices when bundling a tool. |
| Vendored contributor skills | Unity CLI and Unity Pipeline skills were installed through Unity CLI. Their install commit records the source and does not pin a separate skill version or license. The import commit and upstream README label `write-notes-like-deepseek` MIT, but the linked upstream `LICENSE` is absent from the inspected snapshot, and the import does not pin an upstream revision. [Unity skill import](https://github.com/NewbieXvwu/rise-and-swine/commit/1e2e5ed8973ad9971df50256cfec2fb1881e9da0) · [Decision-note skill import](https://github.com/NewbieXvwu/rise-and-swine/commit/8d2837a84c3f1da05ba8ce70e6286a140edee837) · [Upstream README](https://github.com/czm15053/write-notes-like-deepseek/blob/72573a5b179de7798bbb7c4aeacdc0df6bf62439/README.md#许可证) | These files are used by contributors. Verify the Unity skill redistribution terms and recover the exact copyright and MIT notice for the decision-note skill. |

**4x-UltraSharpV2** by **Kim2091** was used to upscale game textures. No model weights are tracked or referenced by the game player. The tool takes a local model path. The model is licensed **CC BY-NC-SA 4.0**. Sharing covered model material calls for attribution, a license link or copy, identification of modifications where applicable, and noncommercial use. Sharing adaptations of the model material triggers ShareAlike. That grant identifies the model and does not establish rights in the original textures or the terms for a particular output. [Author's model card](https://huggingface.co/Kim2091/UltraSharpV2) · [Model listing](https://openmodeldb.info/models/4x-UltraSharpV2) · [Exact legal code](https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode.en)

## License texts


### Spine Runtimes Software License v2.5

```text
Spine Runtimes Software License v2.5

Copyright (c) 2013-2016, Esoteric Software
All rights reserved.

You are granted a perpetual, non-exclusive, non-sublicensable, and
non-transferable license to use, install, execute, and perform the Spine
Runtimes software and derivative works solely for personal or internal
use. Without the written permission of Esoteric Software (see Section 2 of
the Spine Software License Agreement), you may not (a) modify, translate,
adapt, or develop new applications using the Spine Runtimes or otherwise
create derivative works or improvements of the Spine Runtimes or (b) remove,
delete, alter, or obscure any trademarks or any copyright, trademark, patent,
or other intellectual property or proprietary rights notices on or in the
Software, including any copy thereof. Redistributions in binary or source
form must include this license and terms.

THIS SOFTWARE IS PROVIDED BY ESOTERIC SOFTWARE "AS IS" AND ANY EXPRESS OR
IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO
EVENT SHALL ESOTERIC SOFTWARE BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES, BUSINESS INTERRUPTION, OR LOSS OF
USE, DATA, OR PROFITS) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER
IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.
```

### E2D terrain 1.0.0 — Zlib

```text
Copyright (c) 2011 Ondrej Mocny http://www.hardwire.cz

This software is provided 'as-is', without any express or implied
warranty.  In no event will the authors be held liable for any damages
arising from the use of this software.
Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:
  1. The origin of this software must not be misrepresented; you must not
claim that you wrote the original software. If you use this software
in a product, an acknowledgment in the product documentation would be
appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.
```

### SharpJson — MIT

```text
Copyright (c) 2016 Adriano Tinoco d'Oliveira Rezende

Based on the JSON parser by Patrick van Bergen
http://techblog.procurios.nl/k/news/view/14605/14863/how-do-i-write-my-own-parser-(for-json).html

Changes made:

	- Optimized parser speed (deserialize roughly near 3x faster than original)
 - Added support to handle lexer/parser error messages with line numbers
 - Added more fine grained control over type conversions during the parsing
 - Refactory API (Separate Lexer code from Parser code and the Encoder from Decoder)


Permission is hereby granted, free of charge, to any person obtaining a copy of this software
and associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:
The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.
THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE
OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### JsonFx reader lineage — MIT

```text
Distributed under the terms of an MIT-style license:

The MIT License

Copyright (c) 2006-2009 Stephen M. McKamey

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### AMD FidelityFX FSR 1.0 — MIT

```text
Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.  IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### Newtonsoft.Json, Unity Pipeline and .NET class libraries — MIT

```text
Newtonsoft.Json — Copyright (c) 2007 James Newton-King
Json.Net.Unity3D — Copyright (c) 2016 SaladLab
Newtonsoft.Json-for-Unity — Copyright (c) 2019 Kalle Jillheden (jilleJr)
com.newtonsoft.json — Copyright (c) 2019 Mike Wuetherick

Unity Pipeline's renamed copies of Roslyn Common, Roslyn CSharp,
System.Collections.Immutable, System.Reflection.Metadata and
System.Runtime.CompilerServices.Unsafe, and Unity's IL2CPP/AOT class libraries:
Copyright (c) .NET Foundation and Contributors
All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.  IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### Unity Companion License — package copyrights and referenced text

```text
com.unity.render-pipelines.universal copyright © 2020 Unity Technologies ApS
com.unity.render-pipelines.core copyright © 2020 Unity Technologies ApS
com.unity.render-pipelines.universal-config copyright © 2020 Unity Technologies ApS
com.unity.shadergraph copyright © 2020 Unity Technologies ApS
com.unity.inputsystem copyright © 2024 Unity Technologies
uGUI copyright © 2015 Unity Technologies
com.unity.collections copyright © 2024 Unity Technologies
com.unity.profiling.core copyright © 2020 Unity Technologies ApS
Test Framework copyright © 2024 Unity Technologies ApS
com.unity.test-framework.performance copyright © 2020 Unity Technologies ApS
Nuget.Newtonsoft.Json copyright © 2022 Unity Technologies ApS
com.unity.nuget.mono-cecil copyright © 2020 Unity Technologies ApS

Unity Companion License ("License")

v1.4

Unity Technologies SF (“Unity”) grants to you a worldwide, non-exclusive,
no-charge, and royalty-free copyright license to reproduce, prepare derivative
works of, publicly display, publicly perform, and distribute the work of
authorship that accompanies this License (“Work”), subject to the following
terms and conditions:

1. Unity Companion Use. Exercise of the license granted herein is permitted as
long as it is in connection with the authoring and/or distribution of
applications, software, or other content under a valid Unity content authoring
and rendering engine software license (“Engine License”). That means, for
example, as long as you authored content using the Work under an Engine
License, you may distribute the Work in connection with that content as you
see fit under this License. No other exercise of the license granted herein is
permitted, and in no event may the Work be used for competitive analysis or to
develop a competing product or service.

2. No Modification of Engine License. Neither this License nor any exercise of
the license granted herein modifies the Engine License in any way.

3. Ownership; Derivative Works.

3.1 You own your content. In this License, “derivative works” means
derivatives of the Work itself--works derived only from the Work by you under
this License (for example, modifying the code of the Work itself to improve
its efficacy); “derivative works” of the Work do not include, for example,
games, apps, or content that you create with the Work. You keep all right,
title, and interest in your own content.

3.2 Unity owns its content. While you keep all right, title, and interest to
your own content per the above, as between Unity and you, Unity will own all
right, title, and interest to all intellectual property rights (including
patent, trademark, and copyright) in the Work and derivative works of the
Work, and you hereby assign and agree to assign all such rights in those
derivative works to Unity. Should assignment be invalid for any reason, you
grant to Unity an irrevocable, perpetual, worldwide, non-exclusive, no-charge,
and royalty-free license (with the right to grant sublicenses) under those
intellectual property rights to those derivative works. You also agree to
waive or refrain from asserting any author’s right, moral rights, or like
rights to the extent necessary to permit exploitation as contemplated under
this License.

3.3 Your right to use derivative works. You will always have the right to use
derivative works of the Work you create, consonant with this License.

4. Trademarks. You are not granted any right or license under this License to
use any trademarks, service marks, trade names, products names, or branding of
Unity or its affiliates (“Trademarks”). Descriptive uses of Trademarks are
permitted; see, for example, Unity’s Trademark Guidelines
athttps://unity.com/legal/branding_trademarks.

5. Notices & Third-Party Rights. This License, including the copyright notice
associated with the Work, must be provided in all substantial portions of the
Work and derivative works thereof (or, if that is impracticable, in any other
location where such notices are customarily placed). Further, if the Work is
accompanied by a Unity “third-party notices” or similar file, you acknowledge
and agree that software or content identified in that file is governed by
those separate license terms.

6. DISCLAIMER, LIMITATION OF LIABILITY. THE Work AND ANY DERIVATIVE WORKS
THEREOF IS PROVIDED ON AN "AS IS" BASIS, AND IS PROVIDED WITHOUT WARRANTY OF
ANY KIND, WHETHER EXPRESS OR IMPLIED, INCLUDING ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE, AND/OR NON-INFRINGEMENT. IN
NO EVENT SHALL ANY COPYRIGHT HOLDER OR AUTHOR BE LIABLE FOR ANY CLAIM, DAMAGES
(WHETHER DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL,
INCLUDING PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES, LOSS OF USE, DATA, OR
PROFITS, AND BUSINESS INTERRUPTION), OR OTHER LIABILITY WHATSOEVER, WHETHER IN
AN ACTION OF CONTRACT, TORT, OR OTHERWISE, ARISING FROM OR OUT OF, OR IN
CONNECTION WITH, THE Work OR ANY DERIVATIVE WORKS THEREOF OR THE USE OF OR
OTHER DEALINGS IN SAME, EVEN WHERE ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

7. USE IS ACCEPTANCE and License Versions. Your access to and use of the Work
constitutes your acceptance of this License and its terms and conditions. This
License may be modified or updated; upon any such modification or update, you
will comply with the terms of the updated License for any use of any of the
Work under the updated License.

8. Use in Compliance with Law and Termination. Your exercise of the license
granted herein will at all times be in compliance with applicable law and will
not infringe any proprietary rights (including intellectual property rights);
this License will terminate immediately (i) on any breach by you of this
License; and (ii) if you commence any form of patent litigation, including a
cross-claim or counterclaim, against anyone wherein you allege that the Work
constitutes direct or secondary/indirect patent infringement.

9. Severability. If any provision of this License is held to be unenforceable
or invalid, that provision will be enforced to the maximum extent possible and
the other provisions will remain in full force and effect.

10. Governing Law and Venue. This License is governed by and construed in
accordance with the laws of the United States and the state of California,
except for its conflict of laws rules; the United Nations Convention on
Contracts for the International Sale of Goods will not apply. You and Unity
agree to submit to the personal and exclusive jurisdiction of and venue in the
state and federal courts located in San Francisco County, California
concerning any dispute arising out of this License.

(10.29.2024)
```

### URP 17.7.0 — third-party notice

```text
This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: FXAA3_11.h (renamed to FXAA3_11.hlsl)

License Type: FXAA3_11.h License

Copyright (c) 2014-2015, NVIDIA CORPORATION. All rights reserved.

https://github.com/hghdev/NVIDIAGameWorks-GraphicsSamples/blob/master/samples/es3-kepler/FXAA/FXAA3_11.h

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions
are met:
 * Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.
 * Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in the
   documentation and/or other materials provided with the distribution.
 * Neither the name of NVIDIA CORPORATION nor the names of its
   contributors may be used to endorse or promote products derived
   from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS ``AS IS'' AND ANY
EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL THE COPYRIGHT OWNER OR
CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL,
EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR
PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY
OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Render Pipelines Core 17.7.0 — third-party notices

```text
This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: RadeonRays 4.1

License Type: MIT License

https://github.com/GPUOpen-LibrariesAndSDKs/RadeonRays_SDK

Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.  IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.

---------

Component Name: Bullet Physics SDK

License Type: zlib License

The files in this repository are licensed under the zlib license, except for the files under 'Extras' and examples/ThirdPartyLibs.

Bullet Continuous Collision Detection and Physics Library
http://bulletphysics.org

This software is provided 'as-is', without any express or implied warranty.
In no event will the authors be held liable for any damages arising from the use of this software.
Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it freely,
subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not claim that you wrote the original software. If you use this software in a product, an acknowledgment in the product documentation would be appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.

---------

Component Name: Sobol sampler

License Type: MIT License

https://github.com/lgruen/sobol

Copyright (c) 2023 Leonhard Gruenschloss

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Unity custom NUnit 2.1.1 — third-party notice

```text
This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: Nunit 3.5
\
License Type: "MIT"
\
Copyright © 2018 Charlie Poole, Rob Prouse
\
https://nunit.org/
\
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### Unity Performance Testing 6.7.0 — third-party notice

```text
This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: Perfolizer

License Type: MIT

Copyright © 2020 Andrey Akinshin; Copyright © 2013-2020. NET Foundation and contributors

https://github.com/AndreyAkinshin/perfolizer

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### Unity Mono.Cecil 1.11.6 — third-party notice

```text
This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: Mono.Cecil

License Type: MIT

The MIT License (MIT)

Copyright (c) 2008 - 2015 Jb Evain
Copyright (c) 2008 - 2011 Novell, Inc.

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```
