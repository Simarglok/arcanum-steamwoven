# Third-party notices

What Arcanum Steamwoven uses that others made: where it comes from, under which licence, and where it lies. This is an explanation for people, not legal advice; the licence text itself always decides.

## What the project's MIT licence covers

- The [MIT licence](https://github.com/Simarglok/arcanum-steamwoven/blob/main/LICENSE) covers **only the project's own code and documentation**.
- A product of others stays under its own licence, also when its file lies in this repository or in a package. The project's MIT licence gives no rights to it.
- A product that is free only for non-commercial use is marked **NON-COMMERCIAL ONLY** in the column "Limits". Whoever uses the project commercially has to remove such a product or get a licence for it. Today these are the three fonts [only on the player's machine](#only-on-the-players-machine).
- *Arcanum: Of Steamworks and Magick Obscura* and its files belong to their owners. The player brings their own copy; apart from the [app icon](#pictures) nothing made from the game is in the repository or in a package.

The full licence texts for what a package ships (Godot and everything compiled into it, .NET, SharpZipLib, the fonts) are in its folder `licences`, FFmpeg's in its folder `ffmpeg`.

**Where it lies:** *repository* (the file is in git), *package* (the macOS and Windows builds carry it), *player's machine* (only there, never passed on by the project), *development* (only the machine that builds, tests or draws; not in git, not in a package).

## In the packages

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **Godot Engine 4.7.2** (.NET edition, with its libraries GodotSharp, GodotSharpEditor and Godot.SourceGenerators) | Juan Linietsky, Ariel Manzur, Godot Engine contributors | [godotengine/godot](https://github.com/godotengine/godot/tree/4.7.2-stable) | [MIT](https://github.com/godotengine/godot/blob/4.7.2-stable/LICENSE.txt); the parts compiled into it have their own licences | The engine of the game client | package; the editor and the export templates: development | Keep the notices |
| **Godot.NET.Sdk 4.7.2** | Godot Engine contributors | [modules/mono](https://github.com/godotengine/godot/tree/4.7.2-stable/modules/mono) | [MIT](https://github.com/godotengine/godot/blob/4.7.2-stable/LICENSE.txt) | Builds the client's C# projects | development | Keep the notice |
| **.NET runtime 10, macOS** | .NET Foundation and contributors | [dotnet/runtime](https://github.com/dotnet/runtime) | [MIT](https://github.com/dotnet/core/blob/main/license-information.md); its parts of others are in its own notices | Runs the C# code | package (macOS) | Keep the notices |
| **.NET runtime 10, Windows** | Microsoft; .NET Foundation and contributors | [dotnet/runtime](https://github.com/dotnet/runtime) | By [Microsoft's page](https://github.com/dotnet/core/blob/main/license-information-windows.md): `coreclr.dll` and `Microsoft.DiaSymReader.Native.amd64.dll` under the [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm), the other files MIT | Runs the C# code | package (Windows) | Those two files: passed on only as part of an application; users and distributors have to agree to terms that protect them at least as much; more conditions in [the licence](assets/licences/dotnet-library-LICENSE.txt). How players are told: [packaging](docs/workflow/packaging.md#licence-texts-arc-dev-6398). **Unclear:** the licence file inside the runtime pack says plain MIT |
| **SharpZipLib 1.4.2** | SharpZipLib Contributors | [icsharpcode/SharpZipLib](https://github.com/icsharpcode/SharpZipLib/tree/v1.4.2) | [MIT](assets/licences/SharpZipLib-LICENSE.txt) | Arcanum.Data uses only its `Inflater`, to unpack the zlib data of the game's archives | package; the licence text: repository | Keep the notice |
| **FFmpeg 9.0.3** (programs `ffmpeg` and `ffprobe`) | the FFmpeg developers | [ffmpeg.org](https://ffmpeg.org/releases/ffmpeg-9.0.3.tar.xz) | [LGPL 2.1 or later](https://github.com/FFmpeg/FFmpeg/blob/n9.0.3/COPYING.LGPLv2.1) for this build ([more](#ffmpeg)) | Plays the original's Bink movies, as a separate program | package | Whoever passes the programs on passes on the licence text and the source too |
| **mingw-w64 and LLVM runtimes** (small parts inside the Windows FFmpeg programs, from the compiler llvm-mingw below) | the mingw-w64 project; the LLVM Project | [mingw-w64.org](https://www.mingw-w64.org/), [llvm.org](https://llvm.org/) | Permissive notices of mingw-w64; Apache 2.0 with LLVM exceptions; both texts lie beside the programs | Runtime of the two programs | package (Windows) | Keep the notices |

### FFmpeg

This software uses libraries from the FFmpeg project (https://ffmpeg.org/) under the LGPLv2.1. The packages carry an unmodified build without its GPL, version 3 and non-free parts. The licence text, the configure lines and the exact source archive are in the package's folder `ffmpeg`; you may examine, change and replace the programs. Nothing of FFmpeg is linked into the game or is in this repository ([Bink movies](docs/research/bink-movies.md), sections 4 and 9).

## Fonts in the repository and the packages

All six draw text of the HD interface: five are the player's choice in the launcher ([HD text fonts](docs/ui/hd-text-fonts-pilot.md)), EB Garamond draws [two smaller fonts](docs/ui/hd-interface-fonts-pilot.md). The files are unchanged copies from [Google Fonts](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl); their hashes are in the README of each folder. The SIL Open Font License 1.1 (OFL) allows use, also commercial, changing and passing on; it forbids selling a font by itself, and a changed font stays under the OFL.

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **Alegreya 2.009** | The Alegreya Project Authors (Juan Pablo del Peral, Huerta Tipográfica) | [huertatipografica/Alegreya](https://github.com/huertatipografica/Alegreya) | [OFL 1.1](assets/fonts/alegreya/OFL.txt) | HD interface text, the default | repository ([`assets/fonts/alegreya/`](assets/fonts/alegreya/README.md)), package | Not sold by itself |
| **Cantora One 1.002** | Pablo Impallari, Rodrigo Fuenzalida | [ofl/cantoraone](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/cantoraone) | [OFL 1.1](assets/fonts/cantora/OFL.txt) | HD interface text, a choice | repository ([`assets/fonts/cantora/`](assets/fonts/cantora/README.md)), package | Not sold by itself; a changed copy may not be called "Cantora" |
| **EB Garamond 1.003** | The EB Garamond Project Authors | [ofl/ebgaramond](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/ebgaramond) | [OFL 1.1](assets/fonts/ebgaramond/OFL.txt) | HD interface: newspaper articles, the level line of a spell (ART 483, 28) | repository ([`assets/fonts/ebgaramond/`](assets/fonts/ebgaramond/README.md)), package | Not sold by itself |
| **Gentium Book Plus Bold 6.101** | SIL International | [ofl/gentiumbookplus](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/gentiumbookplus) | [OFL 1.1](assets/fonts/gentium/OFL.txt) | HD interface text, a choice | repository ([`assets/fonts/gentium/`](assets/fonts/gentium/README.md)), package | Not sold by itself; a changed copy may not be called "Gentium" or "SIL" |
| **Grenze 1.003** | The Grenze Project Authors | [Omnibus-Type/Grenze](https://github.com/Omnibus-Type/Grenze) | [OFL 1.1](assets/fonts/grenze/OFL.txt) | HD interface text, a choice | repository ([`assets/fonts/grenze/`](assets/fonts/grenze/README.md)), package | Not sold by itself |
| **Yrsa 2.004** | The Yrsa-Rasa Project Authors | [rosettatype/yrsa-rasa](https://github.com/rosettatype/yrsa-rasa) | [OFL 1.1](assets/fonts/yrsa/OFL.txt) | HD interface text, a choice | repository ([`assets/fonts/yrsa/`](assets/fonts/yrsa/README.md)), package | Not sold by itself |

## Pictures

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **App icon** (derived from the emblem of the original game) | The emblem: the owners of *Arcanum*; the drawing: made with OpenAI's image generation | [`assets/app-icon/`](assets/app-icon/README.md) | None from this project: not covered by its MIT licence | Icon of the game and of the repository | repository (also `icon.png`), package | The game and its marks belong to their owners; the project cannot give anyone rights to the emblem |
| **OpenAI image generation** (through the Codex CLI and ChatGPT) | OpenAI | [Codex](https://github.com/openai/codex) | A service, not a licensed file: [Terms of Use](https://openai.com/policies/row-terms-of-use/), [Europe](https://openai.com/policies/eu-terms-of-use/) ([what they say](#what-openais-terms-say-about-the-pictures)) | Draws pictures of the HD interface from the original's pictures | player's machine (the pictures, in the HD pack or kit); only the app icon is in the repository | The pictures are derived from the game's art, so the project does not pass them on |

### What OpenAI's terms say about the pictures

Read on 2026-12-28 (terms effective 2026-01-01; the European ones updated 2026-01-16):

- As between the user and OpenAI, and as far as the law permits, the user keeps their rights in what they send and owns the output; OpenAI assigns to the user its own rights in the output, if any.
- The output may not be unique, and the assignment does not reach the output of other users.
- The user must have the rights needed for what they send. OpenAI's terms give nobody rights to the original game's art.
- The output may not be passed off as made by a human and may not be used to develop models that compete with OpenAI.
- The terms have no clause that limits the output to non-commercial use.

Another image service may draw what this one refused; it gets its own entry here once the owner has chosen it.

## Only on the player's machine

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **innoextract** (any version; tried with 1.9) | Daniel Scharrer | [dscharrer/innoextract](https://github.com/dscharrer/innoextract) | [zlib licence](https://github.com/dscharrer/innoextract/blob/master/LICENSE) | Unpacks the player's GOG installer, when the player has installed it | player's machine | None for this use |
| **Morpheus** ("Altsys Fontographer 4.1 5/21/96") | Eric Oehler, © 1996 Kiwi Media Inc. | [dafont](https://www.dafont.com/morpheus.font) | [Its readme](https://www.dafont.com/morpheus.font) in the archive: shareware, "If you like this font, send me money. I ask $5 for this one." | Main menu, titles, labels and names of the HD interface (ART 27, 327) | player's machine: the local HD pack; never in the repository or a package | **NON-COMMERCIAL ONLY**; the terms give no right to pass it on or change it, so the project does neither. Fallback: our own drawing of the font |
| **Cloister Black 2.50** | Dieter Steffmann, © Typographer Mediengestaltung, 2001 | [dafont](https://www.dafont.com/cloister-black.font) | [The author's site of January 2013](https://web.archive.org/web/20130106194228/http://www.steffmann.de/wordpress/): free for non-professional purposes; the file says "All rights reserved" | Numbers of the HD interface (ART 171) | player's machine: the local HD pack; never in the repository or a package | **NON-COMMERCIAL ONLY**; no written right to pass it on or change it, so the project does neither. Fallback: our own drawing of the font |
| **Caslon Antique 002.023** | Dieter Steffmann, © Typographer Mediengestaltung, 2000 | [1001 Fonts](https://www.1001fonts.com/caslon-antique-font.html) | [The author's site of January 2013](https://web.archive.org/web/20130106194228/http://www.steffmann.de/wordpress/): free for non-professional purposes; the archive's own text beside it | Names of the schematics in the HD interface (ART 371) | player's machine: the local HD pack; never in the repository or a package | **NON-COMMERCIAL ONLY**; passing on only privately as the unchanged archive, publishing and changes only with the author's written permission. Fallback: our own drawing of the font |

## Only for development

None of these is in the repository or in a package. "Local venv" is a private Python environment that a tool fills from its lock file.

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **.NET SDK 10.0.405** | .NET Foundation and contributors | [dotnet/sdk](https://github.com/dotnet/sdk) | [MIT](https://github.com/dotnet/sdk/blob/main/LICENSE.TXT) for the source; the notices of its parts lie in the SDK's folder | Builds and tests the C# code | development | None for this use |
| **Microsoft.NET.Test.Sdk 18.10.1** (with the test packages it brings in) | Microsoft | [microsoft/vstest](https://github.com/microsoft/vstest) | [MIT](https://github.com/microsoft/vstest/blob/main/LICENSE) | Runs the C# tests | development | None for this use |
| **MSTest.TestFramework 4.4.1** (with the analyzers it brings in) | Microsoft | [microsoft/testfx](https://github.com/microsoft/testfx) | [MIT](https://github.com/microsoft/testfx/blob/main/LICENSE) | Writes the C# tests | development | None for this use |
| **MSTest.TestAdapter 4.4.1** (with Microsoft.Testing.Platform, its extensions and Microsoft.ApplicationInsights) | Microsoft | [microsoft/testfx](https://github.com/microsoft/testfx) | [MIT](https://github.com/microsoft/testfx/blob/main/LICENSE) | Runs the C# tests | development | None for this use |
| **Python 3** | Python Software Foundation | [python/cpython](https://github.com/python/cpython) | [PSF licence](https://docs.python.org/3/license.html) | Runs the project's tools | development | None for this use |
| **unicorn 2.1.4** | Nguyen Anh Quynh and contributors | [unicorn-engine/unicorn](https://github.com/unicorn-engine/unicorn/tree/2.1.4) | Engine: [GPL 2](https://github.com/unicorn-engine/unicorn/blob/2.1.4/COPYING); its Python binding [names BSD](https://github.com/unicorn-engine/unicorn/blob/2.1.4/bindings/python/pyproject.toml) | Runs single functions of the player's `Arcanum.exe` as a [reference](tools/original-oracle/README.md) | development (local venv) | GPL: never copied into or linked with the project's code |
| **potracer 0.0.4** (a port of Potrace) | Tatarize; Potrace: Peter Selinger | [tatarize/potrace](https://github.com/tatarize/potrace) | [GPL 2](https://github.com/tatarize/potrace/blob/master/LICENSE) or later ([PyPI](https://pypi.org/project/potracer/0.0.4/)) | Traces the player's own bitmap fonts ([HD fonts](docs/workflow/hd-font.md)) | development (local venv) | GPL: never copied into or linked with the project's code |
| **numpy 2.5.4** | NumPy Developers | [numpy/numpy](https://github.com/numpy/numpy) | [BSD 3-Clause](https://github.com/numpy/numpy/blob/v2.5.4/LICENSE.txt); parts under 0BSD, MIT, Zlib, CC0 | Font and picture tools | development (local venv) | None for this use |
| **scipy 1.18.1** | Enthought, SciPy Developers | [scipy/scipy](https://github.com/scipy/scipy) | [BSD 3-Clause](https://github.com/scipy/scipy/blob/v1.18.1/LICENSE.txt) | Font and picture tools | development (local venv) | None for this use |
| **pillow 13.0.0** | Secret Labs AB, Fredrik Lundh, Jeffrey A. Clark and contributors | [python-pillow/Pillow](https://github.com/python-pillow/Pillow) | [MIT-CMU](https://github.com/python-pillow/Pillow/blob/13.0.0/LICENSE) | Font and picture tools | development (local venv) | None for this use |
| **fonttools 4.69.1** | Just van Rossum and contributors | [fonttools/fonttools](https://github.com/fonttools/fonttools) | [MIT](https://github.com/fonttools/fonttools/blob/4.69.1/LICENSE) | Font comparison | development (local venv) | None for this use |
| **scikit-image 0.26.0** | the scikit-image team | [scikit-image/scikit-image](https://github.com/scikit-image/scikit-image) | [BSD 3-Clause](https://github.com/scikit-image/scikit-image/blob/v0.26.0/LICENSE.txt); some parts under other free licences | Fits redrawn interface pictures | development (local venv) | None for this use |
| **opencv-python-headless** (with OpenCV 5.0.0) | Olli-Pekka Heinisuo; OpenCV: its contributors | [opencv/opencv-python](https://github.com/opencv/opencv-python) | [MIT](https://github.com/opencv/opencv-python/blob/master/LICENSE.txt) (packaging), [Apache 2.0](https://github.com/opencv/opencv/blob/5.x/LICENSE) (OpenCV); [the libraries inside](https://github.com/opencv/opencv-python/blob/master/LICENSE-3RD-PARTY.txt) have their own | The local HD world map | development | None for this use |
| **Real-ESRGAN ncnn Vulkan 20220424** (program, with ncnn inside, and the network weights) | Xintao Wang; ncnn: Tencent | [program](https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan), [release with the weights](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) | [MIT](https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan/blob/master/LICENSE) (program), [BSD 3-Clause](https://github.com/Tencent/ncnn/blob/master/LICENSE.txt) (ncnn), [BSD 3-Clause](https://github.com/xinntao/Real-ESRGAN/blob/master/LICENSE) (repository of the weights) | Enlarges pictures for the local HD pack and kit | development | **Unclear:** the weights carry no licence of their own ([reading](docs/rendering/hd-upscale-research.md#licences)); weights and results are not passed on |
| **Capstone** and **pefile** (versions not recorded) | Nguyen Anh Quynh; Ero Carrera | [capstone-engine/capstone](https://github.com/capstone-engine/capstone), [erocarrera/pefile](https://github.com/erocarrera/pefile) | [BSD 3-Clause](https://github.com/capstone-engine/capstone/blob/master/LICENSE.TXT); [MIT](https://github.com/erocarrera/pefile/blob/master/LICENSE) | Earlier readings of the player's `Arcanum.exe` | development | None for this use |
| **xBRZ 1.9** | Zenju | [sourceforge.net/projects/xbrz](https://sourceforge.net/projects/xbrz/) | GPL 3, with an exception for a few named programs ([reading](docs/rendering/hd-upscale-research.md#licences)) | A finished comparison of ways to enlarge pictures; not in use | development | GPL: never copied into or linked with the project's code |
| **ImageMagick 7** | ImageMagick Studio LLC | [ImageMagick/ImageMagick](https://github.com/ImageMagick/ImageMagick) | [ImageMagick License](https://imagemagick.org/license/) | Picture tools and their tests | development | None for this use |
| **FFmpeg, full build** (of Homebrew or Ubuntu) | the FFmpeg developers | [ffmpeg.org](https://ffmpeg.org/) | [GPL](https://ffmpeg.org/legal.html), as these builds switch its GPL parts on | Makes the test movies | development | Not the build the packages carry; never packaged |
| **llvm-mingw 20261215** | Martin Storsjö; LLVM and mingw-w64: their contributors | [mstorsjo/llvm-mingw](https://github.com/mstorsjo/llvm-mingw/releases/tag/20261215) | [ISC](https://github.com/mstorsjo/llvm-mingw/blob/20261215/LICENSE.txt) (its scripts); LLVM: Apache 2.0 with LLVM exceptions | Compiles the Windows FFmpeg programs | development | None for this use; its runtime parts are listed under "In the packages" |
| **Xcode command line tools** | Apple | [developer.apple.com](https://developer.apple.com/xcode/) | [Apple's agreements](https://www.apple.com/legal/sla/), not a free licence | Compiler, signature and disk image of the macOS build | development | Not passed on |
| **Ghidra 12.2** | National Security Agency | [NationalSecurityAgency/ghidra](https://github.com/NationalSecurityAgency/ghidra) | [Apache 2.0](https://github.com/NationalSecurityAgency/ghidra/blob/master/LICENSE) | Reads the player's `Arcanum.exe`; what it exports stays local | development | None for this use |
| **OpenJDK 25** | Oracle and the OpenJDK community | [openjdk/jdk25u](https://github.com/openjdk/jdk25u) | [GPL 2 with the Classpath Exception](https://github.com/openjdk/jdk25u/blob/master/LICENSE) | Runs Ghidra | development | None for this use |
| **actions/checkout 7.0.1** | GitHub and contributors | [actions/checkout](https://github.com/actions/checkout) | [MIT](https://github.com/actions/checkout/blob/v7.0.1/LICENSE) | Tests on GitHub | development | None for this use |
| **actions/setup-dotnet 6.1.0** | GitHub and contributors | [actions/setup-dotnet](https://github.com/actions/setup-dotnet) | [MIT](https://github.com/actions/setup-dotnet/blob/v6.1.0/LICENSE) | Tests on GitHub | development | None for this use |

### Fonts of the item pictures

[`item_lettering.py`](tools/steamwoven_ui/item_lettering.py) sets the words on the local HD item pictures with these fonts and fetches them from [one fixed commit of Google Fonts](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317). The font files are not in the repository or in a package; the licences allow use in pictures.

| Product | Author | Source | Licence | Used for | Where it lies | Limits |
| --- | --- | --- | --- | --- | --- | --- |
| **Alfa Slab One** | The Alfa Slab One Project Authors | [`ofl/alfaslabone/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/alfaslabone) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/alfaslabone/OFL.txt) | Item pictures | development | A changed font may not be called "Alfa Slab" |
| **Rye** | Sorkin Type Co | [`ofl/rye/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/rye) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/rye/OFL.txt) | Item pictures | development | A changed font may not be called "Rye" |
| **Old Standard TT Bold** | The Old Standard Project Authors | [`ofl/oldstandardtt/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/oldstandardtt) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/oldstandardtt/OFL.txt) | Item pictures | development | None for this use |
| **IM Fell Great Primer SC** | Igino Marini | [`ofl/imfellgreatprimersc/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/imfellgreatprimersc) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/imfellgreatprimersc/OFL.txt) | Item pictures | development | None for this use |
| **UnifrakturCook Bold** | j. 'mach' wust, Peter Wiegel | [`ofl/unifrakturcook/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/unifrakturcook) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/unifrakturcook/OFL.txt) | Item pictures | development | A changed font may not be called "UnifrakturCook" |
| **Pinyon Script** | The Pinyon Project Authors | [`ofl/pinyonscript/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/pinyonscript) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/pinyonscript/OFL.txt) | Item pictures | development | None for this use |
| **La Belle Aurore** | Kimberly Geswein | [`ofl/labelleaurore/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/labelleaurore) | [OFL 1.1](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/labelleaurore/OFL.txt) | Item pictures | development | None for this use |
| **Special Elite** | Brian J. Bonislawsky (Astigmatic) | [`apache/specialelite/`](https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/apache/specialelite) | [Apache 2.0](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/apache/specialelite/LICENSE.txt) | Item pictures | development | None for this use |

## Adding a product

Add its row in the same change that starts to use it, with every column filled and the licence read from its own text. `tools/docs_check.py` fails when one of these has no row: a font in `assets/fonts/`; and, with the version, a NuGet package or SDK, a Python package of a `requirements.lock`, FFmpeg, llvm-mingw or a GitHub action; it also knows the fonts of the item pictures. The other rows are kept by hand.

A product that is free only for non-commercial use needs the owner's choice first ([decision](docs/architecture/decisions.md)). Its file enters the repository or a package only when its own terms allow passing it on; else it stays on the player's machine and only the row is here. It is never the only one for its role. The row looks like this:

```text
| **Name version** | author | source link | link to the terms | the role it fills | player's machine | **NON-COMMERCIAL ONLY**; what else the terms forbid (passing on, changing). Fallback: the free font or our own drawing used without it |
```
