# [FR-CONTENT-001](../content-product.md#fr-content-001) — Original resources are read from selected sources

Status: Partial — in the viewer

## Implemented

Installation discovery and the content stack (ARC-DATA-011); through it the map catalog, map plans, prototypes, MES, scripts, dialogs, sound and lighting are read; `./arcanum setup` writes the inputs.

The player's game folder (ARC-DEV-046): stored in the `launcher` line of `arcanum.cfg`, searched in fixed GOG locations (the registry and default folders on Windows, `/Applications`, `~/Applications`, CrossOver bottles and the selected Wine wrapper on macOS), checked by the content stack and the map inputs with a typed result, and recognized (hash of `Arcanum.exe` 1.0.7.4, GOG marker);

starting the viewer without arguments opens it; the launcher screen (ARC-UI-014) shows the folder check in words and lets the player choose the folder with the system dialog.

Installation without Windows from the offline GOG installer (ARC-DEV-074, [research](../../workflow/packaging.md)): a launcher button calls `innoextract` (looked up in PATH and the Homebrew folders), checks the game id, the installer checksums and the disk space, unpacks into a new empty folder and accepts it only if `Arcanum.exe` in the root gives fingerprint 1.0.7.4;

the folder is then chosen like an ordinary one.

Installation from the player's own Steam copy (ARC-DEV-3515, [launcher](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)): the launcher shows the Steam console command `download_depot 500810 500811`, finds the downloaded depot in Steam's content folders (macOS, Windows, CrossOver bottles) or takes a chosen one, refuses an unfinished download and copies it into a new or empty folder;

since ARC-DEV-3519 it watches those folders and the libraries of Steam's list while the panel is open and imports the finished download by itself; synthetic tests only, no real download imported yet ([#3516](https://github.com/Simarglok/arcanum-steamwoven/issues/3516)); a regular Steam installation (Windows, or a Windows Steam in a CrossOver bottle) is found in the library folders of Steam's list and offered like the GOG folders ([ARC-DEV-3517](../../rendering/terrain-viewer.md#installed-steam-copy-arc-dev-3517), synthetic tests only).

For a fresh installation without `data/proto` there is a base for building prototypes from the player's own `Arcanum.exe`: a PE reader and an integer x86 interpreter with service hooks and a census ([ARC-DEV-067](../../project/components/Arcanum.Executable.md), slice E2); the prototype builder ([ARC-DEV-068](../../project/components/Arcanum.Executable.md#the-prototype-builder), slice E3) runs the original's own functions and builds all 1423 files, equal to the files the original wrote on Windows (opt-in test on the player's data);

on the first Play (ARC-DEV-069) the launcher prepares these files itself for a folder without `data/proto` (for an installation the original has never run): it builds them from the player's `Arcanum.exe` (1.0.7.4 only), keeps a cache in the settings folder keyed by the exe hash and the data it was built from, checks it at every start and attaches it as a base source of the content stack above the archives and below `data/` ([E4 results](../../research/prototype-extraction.md#e4-results-arc-dev-069));

on a fresh GOG folder unpacked by `innoextract`, building 1423 files took 27 s and a repeated start 0.2 s.

For an installation without `modules/Arcanum/maps` (ARC-DEV-082) the same start also builds the 81 map mobile-object aggregate files that the original writes at the first start of the module: the original's own code (0x4102F0, name from 0x411830, module GUID from the end of `Arcanum.dat`) reads the editor `.mob` files in the interpreter, and the result lies in the same cache (`maps/`, its own manifest) and is attached by the same source;

all 81 files match the original's files by names, lengths and record fields, and the main menu passes its own `--native-smoke` on a fresh installation ([E5 results](../../research/prototype-extraction.md#e5-results-arc-dev-082)).

## Left

An installer split into several `.bin` files is refused in words (no issue).

A downloaded Steam depot is not imported by itself when it finishes ([#3519](https://github.com/Simarglok/arcanum-steamwoven/issues/3519)).

The Windows folder search has run only in tests ([#1174](https://github.com/Simarglok/arcanum-steamwoven/issues/1174)).

Reservation: the pinned regression profiles read their files only in part; an old or foreign aggregate is left as the original leaves one with a matching GUID.

## Documents

[Resource order](../../research/content-precedence.md), [map plans](../../world/whole-map-plans.md#resources-in-content-stack-order)
