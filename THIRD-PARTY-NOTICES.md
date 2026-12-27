# Third-party notices

The full texts for what a package ships (Godot and everything compiled into it, .NET, SharpZipLib, the fonts) are in its folder `licences`, FFmpeg's in its folder `ffmpeg`.

## SharpZipLib 1.4.2

Arcanum.Data references SharpZipLib 1.4.2 solely for its low-level `Inflater` API, which exposes completion, remaining-input, dictionary, and output state needed by bounded zlib handling. SharpZipLib is MIT licensed. No third-party DAT parser code, archive, or game data is included.

## FFmpeg 9.0.3 (separate program in the packages)

Arcanum Steamwoven plays the original's Bink movies by running `ffmpeg` and `ffprobe` as separate programs. This software uses libraries from the FFmpeg project (https://ffmpeg.org/) under the LGPLv2.1. The macOS and Windows packages carry an unmodified build of FFmpeg 9.0.3 without its GPL, version 3 and non-free parts, licensed under the GNU Lesser General Public License version 2.1 or later; FFmpeg belongs to its authors and is not covered by the project's MIT licence. The licence text, the configure lines and the exact source archive are in the same folder of the package (`ffmpeg`); you may examine, change and replace the programs. The Windows programs also hold small parts of the mingw-w64 and LLVM runtimes, whose texts are there too. Nothing of FFmpeg is linked into the game or is in this repository. The licence reading is an engineering reading, not legal advice ([Bink movies](docs/research/bink-movies.md), sections 4 and 9).

## .NET runtime 10

The packages carry the .NET 10 runtime (Microsoft and contributors, MIT licensed); its licence and third-party notices are in the package's folder `licences`.

## Godot Engine 4.7.2

Arcanum.Godot is built with Godot Engine 4.7.2 .NET. Godot is MIT licensed: https://github.com/godotengine/godot/blob/4.7.2-stable/LICENSE.txt. The Godot editor and matching export templates are local shared tools, not repository contents or runtime dependencies of Arcanum.Data. No Godot binaries, export templates, game assets (apart from the app icon below), or third-party archives are committed.

## App icon

[`assets/app-icon/steamwoven-icon-1024.png`](assets/app-icon/README.md) is derived from the emblem of *Arcanum: Of Steamworks and Magick Obscura*. It is not covered by the project's MIT licence; the game and its marks belong to their owners.

## Alegreya

[`assets/fonts/alegreya/`](assets/fonts/alegreya/README.md) holds Alegreya 2.009 (variable weight axis; Juan Pablo del Peral, Huerta Tipográfica), drawn in the HD interface in place of the bitmap text font. SIL Open Font License 1.1, no Reserved Font Name; the licence text [`OFL.txt`](assets/fonts/alegreya/OFL.txt) ships with the font in every package.
