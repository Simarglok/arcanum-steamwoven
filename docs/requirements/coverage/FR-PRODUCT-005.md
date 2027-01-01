# [FR-PRODUCT-005](../content-product.md#fr-product-005) — Platforms are verified on one functional base

Status: Partial — in the viewer

## Implemented

Build and checks on macOS.

The GOG folder search knows Windows 11 (registry, default folders) and macOS (ARC-DEV-046), the installed Steam copy search the same two (ARC-DEV-3517, synthetic tests), the registry is read only on Windows.

The player build on macOS: `./arcanum package mac` (ARC-DEV-047) — a universal `.app` from a fresh `origin/main`, its own user folder, an ad-hoc signature, a launcher and main menu smoke on the built app, the commit and date in the launcher and the menu; the player's instructions.

The Windows 11 x64 build: `./arcanum package win` (ARC-DEV-048) — export on the Mac, a folder with `Arcanum Steamwoven.exe` (unsigned) in one zip, checks by files (PE x86-64 GUI, the product name in the resource, a `.pck` with the package flag, the .NET folder); a Windows section in the player's instructions (unpacking, SmartScreen, GOG search).

Installation from the offline GOG installer without Windows (ARC-DEV-074) was checked on macOS with the 1.0.7.4 installer.

The first Play on an installation without `data/proto` builds the prototype files (ARC-DEV-069) and the map aggregates (ARC-DEV-082); the code does not depend on the OS (the .NET file API); checked on macOS; nobody has reported a check of this step on Windows.

The Steam depot import (ARC-DEV-3515) was checked by synthetic tests on macOS only.

Reading map files on Windows (ARC-DEV-049): binding a file to a path through the OS sharing mode and comparing size and write time instead of `System.Native` (it was absent on Windows, and every map load crashed); the branch was checked by tests on macOS.

The Linux x86_64 build for SteamOS and other systems: `./arcanum package linux` (ARC-DEV-7039) — the same export on the Mac as one `.tar.gz` with the .NET runtime and our own FFmpeg; every native file is held to the C library of the Steam Runtime; a daily job on GitHub starts the package on a clean Ubuntu (launcher, main menu with a made-up game folder in capitals on another file system) and opens the launcher on glibc 2.31; settings, saves and reports follow `XDG_DATA_HOME`.

The launcher on SteamOS (ARC-DEV-7040): finds the copy of Steam in every library, on a memory card and in Flatpak too, and the GOG copy of Heroic and Lutris; updates itself from a `.tar.gz` named `linux-x64` in `build.json`, with the executable bits kept and the old build put back after a failed step; its own texts, and the whole screen by the gamepad alone and by touch alone at 1280x800. Synthetic tests, the self-test and the daily start on Ubuntu; no device.

The SteamOS build for players (ARC-DEV-7041): the nightly release takes the Linux package along, and a failure of it holds the others not back and is told; `install.sh` in the archive installs into the home folder with a menu entry and takes it away again; [a page with the steps and fourteen checks](../../player/steamos.md), a form for players on GitHub, and a short text in the Ctrl+B window without content of the original. Tests with made-up packages and home folders; no device.

Published builds (ARC-DEV-6398): a green night, or `./arcanum release` by hand, makes a GitHub prerelease with the disk image, the zip and `build.json`, after a check of what is inside the packages; tested with a fake `gh`, the first real release is still to come.

## Left

The Windows build has run on one Windows 11 device, a handheld PC (owner, 2026-12-30): the game started, the launcher's button updated it to a newer build, full screen worked, and the Crash Site, its cave and turn-based fights were played with the gamepad. Not reported from there: how the game folder was found, the first-start files, saving and loading, Smart App Control; a current build on another PC. An early build refused its first map on Windows 11 on 2026-10-29 because the installation had no prototype files ([prototype extraction](../../research/prototype-extraction.md)); the first Play builds them since ARC-DEV-069. The Linux package has not run on a real device; players are asked with [the checks for SteamOS](../../player/steamos.md#what-to-try) after the announcement. Handhelds [#1174](https://github.com/Simarglok/arcanum-steamwoven/issues/1174); the owner's checks of the icon and of a real Steam download are [#3469](https://github.com/Simarglok/arcanum-steamwoven/issues/3469) and [#3516](https://github.com/Simarglok/arcanum-steamwoven/issues/3516). macOS stability: [#3541](https://github.com/Simarglok/arcanum-steamwoven/issues/3541).

The .NET 10 and Godot 4.8 moves are [#3853](https://github.com/Simarglok/arcanum-steamwoven/issues/3853) and [#3864](https://github.com/Simarglok/arcanum-steamwoven/issues/3864).

## Documents

[Tools](../../workflow/toolchain.md), [packaging](../../workflow/packaging.md)
