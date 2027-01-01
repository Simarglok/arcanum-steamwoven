# Packaged builds (ARC-DEV-047, Windows ARC-DEV-048, daily ARC-DEV-062)

A packaged build is the game for a player: the game project `src/Arcanum.Godot` exported with its own player name and user
folder, started without inputs, so it opens the launcher ([ARC-UI-014](../rendering/terrain-viewer.md#launcher-screen-arc-ui-014))
and the original main menu. It is separate from the developer builds of the export endpoints (`artifacts/world-builds`,
the build registry, `./arcanum area`/`map`), which it neither reads nor changes. The owner's build instruction
(prerequisites, `main` or a chosen commit, outputs) is this page; the player
instruction is [docs/player/alpha-build.md](../player/alpha-build.md). Platforms: **macOS** (Apple Silicon only, an ad-hoc signed `.app`, smoked on
the Mac, and a compressed disk image of it), **Windows 11 x64** (exported on the Mac from the installed Godot 4.7.2 .NET Windows templates, unsigned,
checked by its files only, delivered as one zip) and **SteamOS and other Linux x86_64** ([below](#the-linux-package-arc-dev-7039): exported on the Mac as well, one `.tar.gz`, started by a job on GitHub).

## Prerequisites on the Mac

The build runs on a Mac from a committed state of the repository, never from local changes: `git archive` of one commit
into a fresh temporary folder, so uncommitted or untracked files cannot enter it.

- the .NET SDK that the packaged commit's `global.json` pins (**10.0.405**), in [its own folder](toolchain.md#the-sdk-folder-of-a-checkout-arc-dev-3775);
- Godot **4.7.2 .NET** at `/Applications/Godot_mono.app`;
- its export templates `4.7.2.stable.mono` (Godot: Editor → Manage Export Templates), which hold both the macOS and the
  Windows templates;
- this repository cloned with the `origin` remote (the command fetches `origin main` itself);
- the project's own FFmpeg in `~/.local/share/arcanum-steamwoven-ffmpeg`: the first package run builds it (a download of 137 MB; Xcode's command line tools), later runs only check it ([below](#ffmpeg-in-the-packages-arc-dev-5788));
- for the macOS smoke only: the game in `/Applications/Arcanum`, `~/Applications/Arcanum` or a CrossOver bottle (without
  it the smoke is skipped and the run says so).

## Command

    ./arcanum package mac                 # fetch origin main, build that commit, smoke it, install it
    ./arcanum package win                 # the same commit flow for Windows 11 x64: file checks, zip, install
    ./arcanum package linux               # the same commit flow for SteamOS and other Linux x86_64: file checks, .tar.gz, install
    ./arcanum package mac --ref COMMIT    # another commit (still fetched first unless --no-fetch)
    ./arcanum package mac --verbose       # the step lines here instead of the quiet run log

It runs as an `export` in the [launch queue](toolchain.md#launch-queue-arc-dev-033) (quiet by default: the run log holds
every line, stdout keeps PASS or FAIL). The builder is `tools/local_dev/package.py` (tests
`tools/local_dev/test_package.py`). Steps, each with its log in `artifacts/packages/logs/<platform>/`:

1. `git fetch origin main` in the main checkout, then the commit of `--ref` and its commit date.
2. `git archive` of that commit into a fresh temporary folder: only the commit's tracked files, never the working
   tree, so uncommitted or untracked files cannot enter a package and the checkout is not touched. The commit's
   [app icon](../../assets/app-icon/README.md) is then copied into the extracted game project (the
   [icon](#what-makes-the-package-different-from-a-developer-build) below).
   The local HD pack and Steamwoven kit are no part of a package and are neither read nor written
   ([kit install](../ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca), ARC-DEV-6220).
3. `restore` (the viewer solution, `--locked-mode`), `build`, `import` (Godot `--headless --import`), `export`
   (`--export-release "macOS package"` or `"Windows package"`), with the canonical toolchain of [toolchain.md](toolchain.md) (the pinned SDK first
   on `PATH`, the Godot shell sentinel). The export log must show the pinned SDK, as for the export endpoints.
   A macOS export takes the arm64 half of Godot's template ([below](#the-macos-disk-image-arc-dev-5808)).
   Then the [licence texts](#licence-texts-arc-dev-6398) are written into the product.
   Then [FFmpeg](#ffmpeg-in-the-packages-arc-dev-5788) is copied into the product; on macOS the
   [icon for the system's styles](#the-macos-icon-in-the-systems-styles-arc-dev-3472) is added and the bundle signed again.
4. macOS: the bundle has its executable, `codesign --verify --deep --strict` passes, the signature is ad-hoc, `lipo -archs`
   says `arm64` and no file in it holds code of another processor (ARC-DEV-5808).
   Windows (no signing step): `Arcanum Steamwoven.exe` is a PE x86-64 GUI executable whose version resource carries the
   product name (the preset's `application/modify_resources`, which Godot 4.7 writes itself without rcedit),
   `Arcanum Steamwoven.pck` is a Godot pack exported with the `steamwoven_package` feature, and one
   `data_*_windows_x86_64` folder holds the game assembly, `GodotSharp.dll` and the .NET runtime (`coreclr.dll`,
   `hostfxr.dll`).
   Both (ARC-DEV-3856): the data folder (macOS arm64, Windows x86_64) carries one .NET runtime, of the
   major version of the pinned SDK, with every file its own `deps.json` lists; `BUILD.txt` names it (`runtime .NET 10.0.16 (...)`).
5. Smoke (macOS only: a Windows build cannot start on the Mac, so `BUILD.txt` says `smoke NOT RUN`), when the game is in `/Applications/Arcanum`, `~/Applications/Arcanum` or a CrossOver bottle (the launcher's
   own macOS candidates): the exported app is started with
   `-- --native-smoke` and a fresh `LAUNCHER_SETTINGS_TEST_PATH` (a player's first start). The game's answer to
   that flag is the start check only (`TerrainViewerStartCheck.cs`, ARC-DEV-4710): the launcher finds the game folder,
   Play starts it and the main menu opens with the game's texts over the loaded start map. The app must print
   `ARC-DEV-047 build Arcanum Steamwoven alpha · main <commit>` with its user folder `Arcanum Steamwoven Game`, then
   `ARC-DEV-4710 start check launcher PASS` and `ARC-DEV-4710 start check main menu PASS`, and then `ARC-DEV-5788 start check movie PASS`: the game found the
   package's own FFmpeg and it gave the first frame and the sound of the installed movie 8 (nothing is shown). The smoke stages, probes and
   self-test are not in the package: they are the tool project's (`tools/terrain-viewer/Godot`), which references the
   game project and derives `ViewerToolsApp` from `TerrainViewerApp`.
   With `--hold-while-playing` ([`daily`](#daily-package-build-arc-dev-062)) the app is not started while the owner plays.
   Without the game the smoke is skipped and the run says so; `--no-smoke` skips it on purpose. `BUILD.txt` and the
   final `PASS` line record whether the smoke passed or was skipped.
6. Windows: the export folder `Arcanum Steamwoven/` is zipped as `Arcanum Steamwoven Windows x64.zip` (the folder is the
   zip's top entry), the one file a player copies to the PC. macOS: the [disk image](#the-macos-disk-image-arc-dev-5808) is made and
   checked; the profiling package gets none.
7. Only then the build is installed (below). A failed step installs nothing and prints the step, its exit code, its log
   and the log's last 20 lines. The temporary folder is removed, also when the queue stops the run (`--keep-work` keeps
   it). The owner's opt-in variables (`DAT_ROOT`, `ARC_*`, `ARCANUM_*` but the queue's own, `LAUNCHER_SETTINGS_*`,
   `WORLD_DIAGNOSTIC_*`) are dropped from the build and smoke environment.

### Candidate build (ARC-DEV-3856)

    ./arcanum package mac --ref HEAD --no-fetch --candidate FOLDER     # win too; a build for a check, never the player's

The same steps, but nothing is written into the player's places, so a task may run it:

- the build, its `BUILD.txt`, `previous/` and the logs go into FOLDER (a scratch folder; one that is, holds or lies in the main checkout's
  `artifacts/` or `local/` or in a user folder of the game or the launcher is refused);
- the app's user folder is `Arcanum Steamwoven Candidate`, also when it is started by hand, and its map cache is there too: the build writes
  the setting `arcanum/candidate` into the extracted `project.godot`, and a commit whose client does not read it is refused;
- `--ref` is read in the worktree the command runs from, so `HEAD` is the task's own commit (committed files only);
- the run waits its turn in the queue, and it holds while the owner plays (exit 119).

Remove FOLDER and `~/Library/Application Support/Arcanum Steamwoven Candidate` when the check is done.

### The way back to .NET 8

Revert what the [switch](toolchain.md#the-sdk-folder-of-a-checkout-arc-dev-3775) changed (`global.json`, the target framework and the lock
files) on `main`; the packager and `./arcanum daily` then take the .NET 8 SDK from `~/.local/share/dotnet`, which stays installed, and
`BUILD.txt` names runtime 8. Nothing in `tools/local_dev` is changed for it. For one build, `--ref` of a commit from before the switch does
the same.

### FFmpeg in the packages (ARC-DEV-5788)

Every package carries the project's [own FFmpeg build](toolchain.md#own-ffmpeg-build-arc-dev-5787) as a separate program (owner decision 2026-12-25), so the movies
need no installation. The folder is `Contents/Resources/ffmpeg` in the `.app` (beside the .NET folders, sealed by the same ad-hoc signature) and `ffmpeg` beside the
`.exe`. It holds `ffmpeg` and `ffprobe`, the LGPL text, `SOURCE.txt` (the FFmpeg notice, the configure lines), `build.json` and the exact source archive.

- **What must go together:** nothing beside the package. The source archive (12 MB) is inside, so whoever gets the `.app` or the zip has the source with it, as the licence
  asks ([Bink movies, section 9](../research/bink-movies.md#9-the-projects-own-ffmpeg-and-what-shipping-it-asks-for-arc-dev-5787)). Do not take the folder out of a copy you hand on.
- **Checks:** `verify_output` runs on the folder inside the product: a missing file, another version, configure line or SHA-256 fails the package. `BUILD.txt` names the
  version, the configure lines and the SHA-256 of the programs and of the source archive.
- **No silent package without movies:** when the machine has no usable copy and it cannot be built (no network, no compiler), the run fails before the long build,
  installs nothing and says why; the installed package stays.
- **Replacing it:** a player may replace the two programs. On macOS the bundle's seal then no longer matches; `codesign --force --sign - "Arcanum Steamwoven.app"` signs it again.
- **Size** (candidates of 2026-12-25 against the packages of the night before): the `.app` 24 MB more on disk (465 to 490 MB; the folder is 24 MB, 12 of them the source archive),
  the Windows zip 15 MB more (99 to 114 MB).

### The macOS disk image (ARC-DEV-5808)

Owner decision 2026-12-25: the macOS package is built for Apple Silicon only and comes as a compressed disk image
([decisions](../architecture/decisions.md)). The code is [`mac_image.py`](../../tools/local_dev/mac_image.py), called by `package.py`.

- **Apple Silicon only.** Godot's macOS template holds one universal program, and an export with the preset's `binary_format/architecture="arm64"` looks for
  an arm64 one. So each run makes its own copy of the template in the temporary folder: the arm64 half (`lipo -thin`) and an `Info.plist` without the two
  places that name `x86_64`, and names it as the custom template of the preset in the extracted source. The .NET publish then makes one data folder. The profiling
  package is made the same way. The installed templates are not changed.
- **The check** reads every file of the app: a universal program, Mach-O code of another processor, a .NET assembly compiled for one, a second data folder or an
  `x86_64` in the `Info.plist` fails the package.
- **The image** holds the app, a link to `/Applications` and `README.txt`. A writable image is mounted without a Finder window at a folder of
  the run, filled and compressed. Two shorter ways do not serve: `hdiutil create -srcfolder` mounts a volume of its own in `/Volumes`, and `hdiutil makehybrid` gives
  every file Finder information, after which `codesign` refuses the app.
- **`README.txt`** is the marked part of [the player instruction](../player/alpha-build.md) of the packaged commit as plain ASCII text, so there is one source; an
  instruction without the marks, or with another character, fails before the build. A double click opens it in TextEdit.
- **Checked after it is made:** `hdiutil verify`; mounted read-only and without a Finder window at a folder of the run; exactly the three entries; every file of the app
  with the same mode and SHA-256; `codesign --verify --deep --strict` of the app in it; then unmounted, also after a failure or a stop (a stop waits for it, by force). An image that fails, or that
  stays mounted, ends the run, and the packages of the last run stay as they were.
- **An older commit** has a universal preset and is refused: build it with its own `./arcanum` in a worktree of that commit.

Measured on 2026-12-25 (macOS 27.3.1, Apple M4 Pro, one run each, the app of candidate `0707bd1bb`, 257 MB of files):

| Format | Image | Time to compress | Copy the app out | Opens on |
| --- | --- | --- | --- | --- |
| UDZO (zlib) | 108 MB | 4.5 s | not measured | every macOS |
| ULFO (LZFSE) | 99 MB | 4.0 s | 0.6 s | macOS 10.11 and later |
| **ULMO (LZMA)** | **76 MB** | 5.0 s | 4.4 s | macOS 10.15 and later |

ULMO is used: a quarter smaller than ULFO for a few seconds, and the app itself needs macOS 13.

| Size | Before (universal) | After (Apple Silicon) |
| --- | --- | --- |
| The `.app` on the disk | 490 MB | 246 MB |
| The FFmpeg folder in it | 24 MB | 18 MB |
| What a player gets | the `.app` | an image of 76 MB |

### The Linux package (ARC-DEV-7039)

`./arcanum package linux` makes one archive for SteamOS 3 and other 64-bit Linux systems (owner request 2027-01-01). The code is `package.py` with
[`linux_package.py`](../../tools/local_dev/linux_package.py) and [`elf_file.py`](../../tools/local_dev/elf_file.py). `./arcanum daily` builds it after the two others and the release takes it along,
but [a failure of it holds nothing back](#publishing-on-github-arc-dev-6398) (ARC-DEV-7041). The launcher finds the game there and updates itself from a release that names the package (ARC-DEV-7040, [what it reads](#what-the-launcher-reads-arc-dev-6399)).

- **What is in it.** The folder `Arcanum Steamwoven` with `Arcanum Steamwoven.x86_64`, the `.pck`, the .NET folder `data_Arcanum.TerrainViewer_linuxbsd_x86_64`, `ffmpeg` (our own build for Linux), `licences`, `install.sh`, `icon.png` (the repository's `icon.png`), `README.txt`
  (the marked part of [the player instruction](../player/alpha-build.md)) and `BUILD.txt`. Programs carry the executable bit in the archive whatever the building disk kept; every entry belongs to nobody in particular and has the commit's time.
- **`install.sh`** ([`linux_install.sh`](../../tools/local_dev/linux_install.sh), ARC-DEV-7041; for players: [SteamOS](../player/steamos.md)) copies the folder into `~/Games/Arcanum Steamwoven` and writes
  `arcanum-steamwoven.desktop` into `$XDG_DATA_HOME/applications`; it needs no root and refuses it. The new build is copied beside the old one first, then the entries are exchanged by renames, and a step that fails puts the old ones back.
  `--remove` takes both away, with the launcher's `Arcanum Steamwoven previous build`. It moves and deletes only the names of its own list, so a file of the player stays; the package fails when that list is not
  exactly what the folder holds. It never touches the user folder, and the program keeps its name in a folder that may be written, as the launcher's update needs. Tests run it with `sh` in a made-up home folder.
- **Checks on the Mac.** The program, the pack's feature and the .NET folder; the [check of a published package](#publishing-on-github-arc-dev-6398) over the finished folder, so a file that is not on the list, one of the original game
  among them, makes no package; and every native file: x86-64, no newer C library than **glibc 2.31**, C++ library than GLIBCXX 3.4.28 (Steam Runtime 3 "sniper", which is Debian 11; SteamOS 3 is newer), and only libraries of every Linux system or of
  its own folder. The one exception is .NET's bridge to the LTTng tracer, which is loaded only when that tracing is switched on. `BUILD.txt` names the number of native files and the newest C library one asks for.
- **What the system must have**: OpenGL 3.3, X11 (or XWayland), fontconfig, the C++ library and **OpenSSL** (`libssl`, from which .NET takes its check sums), all of them in every desktop system; the exact list for Ubuntu 24.04 is `LIBRARIES` in
  `linux_start.py`. Sound needs PulseAudio, PipeWire or ALSA. **ICU is not needed**: the Linux export is built with `InvariantGlobalization`, because .NET ends a program at its start where it finds no ICU. The client uses cultures for the order of a date only; on Linux
  the country of `LC_ALL`, `LC_TIME` or `LANG` decides it (`AreaClockText.SystemDatePattern`).
- **Where the game writes.** Settings, saves, logs, prepared game data, the map cache and bug reports: all in `$XDG_DATA_HOME/Arcanum Steamwoven Game`, by default `~/.local/share/Arcanum Steamwoven Game`, never beside the program (on macOS and Windows a bug report goes beside the game first).
- **The start on GitHub.** The job `linux-start` of `daily.yml` (once a day for `main`; for a branch `gh workflow run daily.yml --ref BRANCH`) builds the package of its commit with the same builder ([`linux_export.py`](../../tools/local_dev/linux_export.py)), and
  [`linux_start.py`](../../tools/local_dev/linux_start.py) starts it in a container of a clean Ubuntu 24.04 with only `LIBRARIES`, as an ordinary user, on a virtual display of 1280 x 800 drawn in software: `ldd` over every native file, a first start up to the launcher's first
  screen, a start that finds a made-up copy of Steam in a library on another file system by Steam's own list, a start with a made-up game folder whose names are in capitals and that lies on another file system, the game's own start check with it (`--native-smoke`: the launcher, Play, the main menu opens; what follows needs the original's texts and map), and that nothing was written outside the user folder. An Ubuntu 20.04 with glibc 2.31 then
  opens the launcher without a display. Last, a test unpacks the built package with the launcher's own update (`Linux_TheBuiltPackageIsTaken`). The run keeps `linux-start` for 14 days: the report, the game's logs, the pictures and the list of libraries. No original data is there, so no movie is played. The self-test of the tool project, which no package holds, runs on Linux for every push (`tests.yml`, job `dotnet-viewer`).

### Building another commit

`--ref` is resolved in the main checkout with `git rev-parse` after `git fetch origin main`, so every commit of `main`
(also an older one) works directly, and so do a tag or `origin/BRANCH`. A commit that is only on another branch must be in
the checkout first: `git fetch origin BRANCH`, then `--ref origin/BRANCH` or the hash. Only committed files of that commit
are built; the checkout itself is not touched. `--no-fetch` skips the fetch (offline, or a commit already present).
Other options (`./arcanum package --help`): `--no-smoke` skips the macOS smoke, `--keep-work` keeps the temporary source and
export folder for a look, `--verbose` streams the step lines instead of the quiet run log.

Two limits: the build line in the game always reads `main <commit>`, also for a commit that is not on `main` (check
`BUILD.txt` for the real commit), and the player instruction copied beside the build is the one of that commit, so an
older commit ships its older instruction.

## Where the build lands

In the **main checkout** (also when the command runs from a worktree):

    artifacts/packages/macos/Arcanum Steamwoven.app                       to start here
    artifacts/packages/macos/Arcanum Steamwoven macOS Apple Silicon.dmg   to give to a player: the same app
    artifacts/packages/windows/Arcanum Steamwoven Windows x64.zip
    artifacts/packages/linux/Arcanum Steamwoven Linux x86_64.tar.gz
    artifacts/packages/<platform>/BUILD.txt       commit, date, product, smoke result, map-smoke result, .NET runtime, disk image, FFmpeg
    artifacts/packages/<platform>/README.md       the player instruction of that commit
    artifacts/packages/<platform>/previous/       the build before, with its BUILD.txt and README.md
    artifacts/packages/logs/<platform>/           the last run's step logs
    artifacts/packages/logs/daily/                the last ./arcanum daily run: report.txt and each step's log

The next successful package replaces the current build and moves it to `previous/` (the older `previous/` goes).
`./arcanum clean` lists each platform's current package as KEEP (never removed) and `previous/`, with an interrupted
install's `.incoming-*`, as DISPOSABLE with its size; `./arcanum clean --apply` removes those, keeping no previous build,
and refuses while a package run is going (ARC-DEV-055, [build retention](build-retention.md)). A package
run itself uploads nothing; what is published, and when, is [below](#publishing-on-github-arc-dev-6398).

## Publishing on GitHub (ARC-DEV-6398)

The installed player packages are published as one GitHub **prerelease** (owner decision 2026-12-27, [decisions](../architecture/decisions.md)):
`./arcanum daily` does it by itself after a green night, and a build made by hand is published with

    ./arcanum release --dry-run   # check the packages and print the tag, the files, build.json and the text; sends nothing
    ./arcanum release             # the same, then publish

The code is [`release.py`](../../tools/local_dev/release.py) and [`release_check.py`](../../tools/local_dev/release_check.py) (tests `test_release.py`, with a fake `gh`).
The profiling package and a candidate build are never published.

1. **Which packages.** `artifacts/packages/macos` and `windows` of the main checkout. Refused: packages of two commits, a commit that is not on `origin/main`, one that
   is already published, a candidate build. **The package for SteamOS and Linux** (`artifacts/packages/linux`, ARC-DEV-7041) goes along when it is there, of the same commit and without a finding.
   Anything else about it only leaves it out: `RELEASE WARNING the linux package is left out, ...` says why, and the release text says that this release has no build for SteamOS. A release that went out without it does not get it later.
2. **The tag** is `nightly-YYYY-MM-DD`, the day of the publication on this Mac, on the packages' commit; a second one of a day is `nightly-YYYY-MM-DD-2`. A tag that
   exists, also one without a release, is never taken again.
3. **The check of the contents** runs on copies of the very files that are uploaded: the image is mounted, the zip and the `.tar.gz` unpacked. Any finding stops the publication:
   - a file that is not on the list of known files, in the package or in the Godot pack inside it: so no file of the original game, HD pack, save or report;
   - in any file: the home folder, the full name or the `git` address of this Mac's user, or a home path other than that of GitHub's own build machine (`/Users/runner`, in
     Godot's and .NET's files); in the project's own files also any home path or e-mail address. The log names the file and the kind, never the text. The path of the temporary build folder
     (`/var/folders/...`) is in the assemblies and is no finding;
   - a missing [licence text](#licence-texts-arc-dev-6398), another FFmpeg than the pinned one, a game that was not built from the commit of `BUILD.txt`.

   A new kind of file in a package needs its line in `release_check.py`; until then the night ends with that finding.
4. **The upload** goes into a draft, which only the project sees: the packages, then `build.json`. GitHub's list of the files is read back (size and SHA-256), and only then the
   draft is made visible, which also makes the tag. A run that fails before that leaves at most the draft; the next run removes it (only a draft with this tool's
   mark, read again right before) and starts again. **Nothing published is deleted or replaced**, neither a release nor a tag.
5. **The release text** names the commit, the checks that ran (a build by hand: that the full map chain did not run on it), the merged pull requests since the nearest published
   build (a title with a path or an address is left out), how to install on each system and that the player needs their own copy of the game. It is public and goes through the same check for personal text.
6. **The account.** The `gh` login of this Mac for `Simarglok`; another active account is switched with `gh auth switch`, and an account that stays another one is refused.
   The tool reads, prints and stores no token. The launchd agent of the [daily](#daily-package-build-arc-dev-062) needs no change: its `PATH` has `gh`, and the daily already
   asks GitHub with the same login from there (the `windows-tests` lines of its log). The first upload from the agent is still to be seen.

Exit codes: 0 published (`RELEASE PASS`), 1 refused or failed (`RELEASE FAIL` with the reason). With `--daily` a commit that is already published is `RELEASE NOTHING`, exit 0.

### build.json, the file the launcher reads

Every release has the asset `build.json`: UTF-8, at most 64 KB. The launcher's update ([#6399](https://github.com/Simarglok/arcanum-steamwoven/issues/6399)) reads it, so a change
of its form is a change of both.

```json
{
  "schema": 1,
  "tag": "nightly-2026-12-28",
  "commit": "<40 hex digits>",
  "date": "2026-12-28",
  "time": "2026-12-28T01:02:03Z",
  "packages": [
    {"system": "macos-arm64", "file": "Arcanum.Steamwoven.macOS.Apple.Silicon.dmg", "bytes": 80000000, "sha256": "<64 lower-case hex digits>"},
    {"system": "windows-x64", "file": "Arcanum.Steamwoven.Windows.x64.zip", "bytes": 120000000, "sha256": "<64 lower-case hex digits>"},
    {"system": "linux-x64", "file": "Arcanum.Steamwoven.Linux.x86_64.tar.gz", "bytes": 110000000, "sha256": "<64 lower-case hex digits>"}
  ]
}
```

- `date` and `time` are those of the packaged commit (the committer's time, in UTC). `time` decides which build is newer; the day in the tag is the day of the publication and
  may differ from `date`, so the tag is never compared.
- `file` is the asset's name on GitHub: the package's name with dots for spaces. Its address is
  `https://github.com/Simarglok/arcanum-steamwoven/releases/download/<tag>/<file>`.
- Tags match `^nightly-YYYY-MM-DD(-N)?$`. A reader ignores a release without `build.json` and unknown keys, and takes an unknown `schema` as "no update".
- The image holds `Arcanum Steamwoven.app` at its top, the zip the one folder `Arcanum Steamwoven`.
- `linux-x64` is missing when that package failed on the day (ARC-DEV-7041); the launcher on Linux then has nothing to offer from this release.

### Licence texts (ARC-DEV-6398)

Every package holds the folder `licences` (`Contents/Resources/licences` in the `.app`, beside the `.exe` on Windows), written by
[`licences.py`](../../tools/local_dev/licences.py) before the signature: the project's `LICENSE` and `THIRD-PARTY-NOTICES.md` of the packaged commit; Godot's licence and the notices of
everything compiled into it, as the engine that exports holds them; the licence and notices of the .NET runtime pack that the export's `deps.json` names; the texts of the NuGet
libraries (`assets/licences/`); the OFL texts of the HD text fonts. FFmpeg's texts and its source archive lie in [its own folder](#ffmpeg-in-the-packages-arc-dev-5788).
A NuGet library without a text in `licences.LIBRARIES`, or a missing text, fails the package.

The Windows package also holds Microsoft's .NET Library License, `dotnet-library-LICENSE.txt` (ARC-DEV-6529; which files it covers and why:
the row ".NET runtime 10, Windows" of the notices). Players are told in two places and confirm nothing (owner decision 2026-12-28): that file says at its top that using the package accepts
the terms for those files, and the release text (every release has the Windows package) says the same in one line with a link. A new text of Microsoft's is copied from the page the file names, with the new date.

What the project uses of others, shipped or not, is listed in [`THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md); `tools/docs_check.py` fails when a font, package or lock-file entry has no row there.

## What the launcher reads (ARC-DEV-6399)

The launcher of a player's package looks for a newer build in the repository's GitHub releases ([launcher](../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)): the latest published
one with a [`build.json`](#buildjson-the-file-the-launcher-reads). Of the packages it needs:

- the disk image with `Arcanum Steamwoven.app` (identifier `org.arcanumsteamwoven.game`, a whole signature) at its top;
- the zip with the one top folder `Arcanum Steamwoven` that holds the `.exe`, the `.pck` and one `data_*_windows_x86_64` folder;
- the `.tar.gz` with the same one top folder that holds the `.x86_64` with its executable bit, the `.pck` and one `data_*_linuxbsd_x86_64` folder: files and folders only, no link; of the modes only the executable bit is taken.

A top entry named `reports`, `saves` or `hd-pack` is refused.

The builds are not signed: the SHA-256 finds a broken download, not a taken GitHub account.

## Profiling package (ARC-DEV-3379)

    ./arcanum package mac --profiling     # for the owner's own measurements; never distributed

The same flow as `package mac` (fetch, `git archive`, restore, build, import, export, checks, menu smoke, install), with
these differences. Use: [Mac performance monitoring](mac-performance-monitoring.md#profiling-package-arc-dev-3379).

| Step | Player package | Profiling package |
|---|---|---|
| Export | `--export-release "macOS package"` | `--export-debug "macOS profiling"`: the same custom feature `steamwoven_package`, so the game behaves as the player's |
| C# code | `ExportRelease`: optimized, ReadyToRun | `ExportDebug` with the MSBuild property `ArcanumProfiling` (set only by this option; removed from the caller's environment): optimized, ReadyToRun too |
| Name and user folder | `Arcanum Steamwoven`, `Arcanum Steamwoven Game` | `Arcanum Steamwoven Profiling` for both: the two settings are rewritten in the extracted `project.godot` only (the build fails if either line is not there exactly once) |
| Bundle id | `org.arcanumsteamwoven.game` | `org.arcanumsteamwoven.profiling` |
| Signature | ad-hoc | ad-hoc with `com.apple.security.get-task-allow` (checked; without it nothing is installed) |
| Installed to | `artifacts/packages/macos/` | `artifacts/packages/macos-profiling/`, with `BUILD.txt` (a `profiling` line), this build's monitoring page as `README.md` and its own `previous/`; logs in `artifacts/packages/logs/macos-profiling/` |

A commit older than this option has no `macOS profiling` preset and is refused. `--profiling` is for `mac` only.
Only this command builds it: `./arcanum daily` and a player package run leave it as it is. So it cannot go stale
unnoticed (ARC-DEV-3478), a successful `./arcanum package mac` or `win` prints, and `./arcanum daily` puts into its
report after packaging, `WARNING the profiling package is out of date: ...` with both commits and this command, when the
installed profiling package holds neither the packaged commit nor a later one; the exit code and result do not change.
`./arcanum clean` treats its folder like a platform's
([build retention](build-retention.md)), and the launch queue of a checkout with this change treats a game running from
it like the player package ([details](mac-performance-monitoring.md#profiling-package-arc-dev-3379)).

## Daily package build (ARC-DEV-062)

The complete smoke run (the Crash Site smoke, the map batteries and every stage) runs only here, and only when `main` changed since the last package
([smoke scope](tasks.md#smoke-scope)). One command does the whole day:

    ./arcanum daily               # fetch origin main; skip if both packages hold it; else checks, smoke, export gates, packages, release
    ./arcanum daily --dry-run     # fetch, say whether it would build and print the steps; run nothing else
    ./arcanum daily --force       # build although the packages hold origin/main or the last day failed on it
    ./arcanum daily --print-launchd   # the launchd agent (03:00), for the owner to load

It is `tools/local_dev/daily.py` (tests `tools/local_dev/test_daily.py`). It is not itself a queued run: each of its
steps takes its own place in the [launch queue](toolchain.md#launch-queue-arc-dev-033), so it refuses to run inside
`./arcanum run`, and one `daily` runs at a time per repository (a lock in the git folder; `--dry-run` takes none).

**Any failure blocks the packages** (owner decision 2026-10-29): a failed check, smoke or export gate ends the day with no package,
the packages stay at their last commit, and the report names each failed step with its run log and first error, so a
thread to find and fix it starts from the report; the first day after the fix packages. **The smoke runs even when
the root checks failed or timed out** (owner decision 2026-11-15, ARC-DEV-2224: the daily of 11-15 ran no smoke after a
dotnet timeout of 2700 s, which hid a day of smoke regressions): the checks and then the smoke always run, the report
shows both results, and a red check or a red smoke alone blocks the package (no green checks, no package). Only a
check that was *stopped* (a signal, exit 128 and above) ends the day without a smoke.

1. `git fetch origin main` in the main checkout (`--no-fetch` skips it). `SKIP` (exit 0, nothing built; step 7 still looks for an open publication) when the
   `BUILD.txt` of both `artifacts/packages/macos` and `artifacts/packages/windows` holds that commit with a
   `map-smoke PASS` line, the mark of a package `daily` made: a package made by hand (`map-smoke NOT RUN`) does not
   count, so the chain still runs for it. `SKIP` with exit 1 when the last `daily` run found that same commit failing
   its root checks, smoke or export gates (its report's `failed commit` line): a failing `main` is not run again every day; the fix's
   commit runs, or `--force`. A stopped run, a cut-off smoke chain, a failed package, an export that failed while the
   owner played (step 5) or a red run that overlapped sleep (below) is not the commit's failure and is tried again.
2. A fresh detached `git worktree` of that commit in an `arcanum-daily-*` folder of the system temporary folder: the
   steps run the commit's own commands there, never the owner's checkout or working tree. The worktree is removed at
   the end, also when the run is stopped; one kept by `--keep-work` or left by a killed run is removed by the next
   `daily` (under its lock, so never a running one's). Each step runs in a process group of its own (ARC-DEV-2243): a
   step that passes its limit, or a day that is stopped, gets SIGTERM for the whole group, on which a queue run in it
   stops its command and gives up its place, and SIGKILL after 30 s for whatever is left; the step has ended before the
   worktree is removed.
3. The root checks ([AGENTS.md](../../AGENTS.md#implementation-and-evidence)): the solution's locked restore, build and
   tests (`./arcanum run --kind dotnet`), then the `dat_probe.py` and `oracle.py` self-tests, the `tools/local_dev` unit
   tests (`tools/local_dev/run_tests.py`), `docs_check.py` (30 minutes at most each of these four) and
   `./arcanum smoke self-test --headless` (ARC-DEV-2237: step 4 does not run it; the command takes its own places in the
   launch queue for the viewer build, the project import and the self-test, under the queue's limits; after a passing one
   step 4 finds the project imported, after a red one the daily removes the project's `.godot` folder, so step 4 imports
   again rather than smoke what a cut-off build or import left). They run without the owner's opt-in
   variables (`DAT_ROOT`, `ARC_*`, `ARCANUM_*` but the launcher's home), so no real-data test turns on. The oracle
   self-test uses the main checkout's `local/original-oracle/venv` (or `ARCANUM_ORACLE_VENV`), its cache of the locked
   Unicorn, rather than installing it into the fresh worktree each day; one that cannot load Unicorn is a failed check.
   A failed or timed-out check does not stop the day: the remaining checks and the smoke (step 4) still run. A step that
   ends with the timeout exit (124) gets a report line that names the cause from its own log: the run time hit the
   queue's limit (the dotnet step's 45 minutes, counted from the start of the run, with the seconds it waited for its
   place first; in the smoke chain's log the last timeout and its own ticket), the daily's own limit of an unqueued step
   (30 minutes), or, with no queue line in the log, "cause unknown" (queue wait cannot be told from run time).
   After them, `./arcanum smoke viewer-tests` (ARC-DEV-5855): for a merge GitHub runs the root .NET tests, these and most tooling tests on Linux, so this step and
   the root checks are their daily run on macOS. The report and the first lines also name GitHub's last daily run: the .NET tests on Windows and the
   tooling modules on macOS (`windows-tests` and `macos-tooling-tests`, each `PASS|FAIL|NONE`, with `LATE` after 30 hours; ARC-DEV-5856); it stops no package. Then `./arcanum smoke data-checks` ([the regular run](completability-checks.md#the-regular-run-arc-dev-5365),
   ARC-DEV-5365): the generated quest and dialog checks and the headless quest scenarios on the installed game, which the
   command finds itself. It is a check of the daily only, not a root check of a PR; a new finding, or no installed game, is
   a failed check. The report lists its findings and its known failures.
4. `./arcanum smoke complete` ([smoke runner](toolchain.md#smoke-runner-arc-dev-061), ARC-DEV-396): its viewer build
   (and the import, unless step 3's self-test left the project imported), the Crash Site smoke, the map batteries and
   then every stage the viewer accepts (about twenty processes; about 35 minutes of slot with the two long stages), and with
   an installed HD pack the [HD readbacks of the menu windows](../rendering/terrain-viewer.md#hd-readbacks-of-the-menu-windows-arc-dev-2293)
   (`menu-hd`; without a pack the report says they were skipped). A
   failed, not run or stopped step means no package (it runs also after red root checks, which block the package too); a
   group of stages that fails only after other stages of its process and whose every stage passes alone in the retry
   (order-dependent, ARC-DEV-396) is reported but does not end the day.
5. The universal [ARC-DEV-015 export gates](local-development.md#routine-check-of-the-export-arc-dev-3648) (ARC-DEV-3648),
   as one `--kind export` queue run in a second fresh worktree of the commit, gates only: nothing is registered. It runs
   after a red check or smoke too (not after a stopped smoke); a failed or stopped export, or one whose worktree cannot be
   made, means no package. Two of its gates open windows, so the playing mode is read again before it: with the owner
   playing it is not run and nothing packages (`RESULT SKIP`, exit 0, nothing recorded against the commit; a red check
   or smoke of the same day still fails it). The queue does not hold an export for the mode, so it can also start while
   the export waits or runs (ARC-DEV-3805): `daily` reads it when the step starts, every 5 s and when it ends, and an
   export that fails after any read found it on (a game already quit too) is not recorded as the commit's failure: a
   `export gates failure not recorded against the commit` line and, unless a check or the smoke failed (still recorded),
   `RESULT SKIP`, exit 0, no package; the next daily runs the commit again. The gates still run and open their two windows
   beside the game, a game shorter than the 5 s between reads may be missed, and an export that passes packages as usual.
   The gates'
   logs are copied to `artifacts/packages/logs/daily/export-gates/`.
6. `./arcanum package mac`, then `win`, of that same commit (`--ref COMMIT --no-fetch`), each told the chain's result as
   `--map-smoke`, which `BUILD.txt` keeps as its `map-smoke` line (`PASS (crash-site, main, town, wild, ruins, stages-main, ...)`: the steps that ran); a
   plain `./arcanum package` writes `map-smoke NOT RUN (...)`. Each platform is tried even when the other failed.
   A package replaces the installed build, which a game of the owner may be running from, so **`daily` replaces nothing
   while the owner plays** (ARC-DEV-3949): it reads the [playing mode](toolchain.md#owner-is-playing-mode-arc-dev-2272)
   before each package step (on: `package-mac NOT RUN owner is playing`) and runs the builder with
   `--hold-while-playing`, which reads it again after the build, twice: right before the mac native smoke would start
   the exported app (ARC-DEV-4053; on: the app is not started) and right before the replacement. Either way, while the
   mode is on the new build is dropped, the installed one, `previous/` and `BUILD.txt` stay, exit 119,
   `package-mac HELD owner is playing`. The day
   then ends `RESULT SKIP` (exit 0, nothing recorded against the commit; another package that failed still makes it
   `RESULT FAIL`), and the next daily builds the commit again, both platforms even if one was installed (a held `--force` rebuild of a
   commit both packages already hold needs `--force` again). A game started
   while the native smoke's app already runs does not stop it, and one started in the moment of the replacement itself
   is not covered. A plain `./arcanum package`, the owner's own run, starts the smoke's app and replaces the build
   whether or not the mode is on, unless it is given `--hold-while-playing`.

   After both, `package-linux` (ARC-DEV-7041), with a limit of 120 minutes that counts its wait in the queue. When it fails, is stopped, or is held because the owner plays, the report has
   `WARNING no package linux of this commit`, the release goes out without it and the day still ends `RESULT PASS packaged ... for mac, win, WITHOUT linux`. It is not built after a failed or held package of the other two. A stop of the whole daily in this step leaves the two installed and unpublished; the next daily publishes them.

7. `./arcanum release --daily` ([publishing](#publishing-on-github-arc-dev-6398), ARC-DEV-6398), only when the packages for macOS and Windows of this day were made and installed. When it fails, the
   packages stay installed, the report names the failure and ends `RESULT FAIL release failed`, and nothing is recorded against the commit. **The next daily repeats it**, also
   one that builds nothing (a packaged or known red commit; its lines go under the last report) or that ends red: then it publishes the installed packages of the last green
   day, if both are the daily's own, of one commit and not published yet. A day that ends in another way (a failed or held package, export gates that did not count
   because the owner played, a stop) leaves it to the day after. It uploads nothing while the owner plays. A package held because the owner played is
   published by the run that installs it.

**Schedule** (ARC-DEV-3784). The repository starts nothing; the owner's launchd agent runs the daily at 03:00 (it has the launch queue until about
04:45, so other sessions queue nothing then) from its own fresh worktree of `origin/main` under `caffeinate`, and logs to `~/Library/Logs/arcanum-daily.log`. Print it from an
up-to-date checkout in a plain terminal (the agent keeps that shell's `PATH`) into a temporary file, so that a failed print
leaves the installed plist as it was, and load it:

    ./arcanum daily --print-launchd > /tmp/arcanum-daily.plist && plutil -lint /tmp/arcanum-daily.plist &&
      mv /tmp/arcanum-daily.plist ~/Library/LaunchAgents/com.arcanum.steamwoven.daily.plist
    launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/com.arcanum.steamwoven.daily.plist

An agent installed before this command (set up by hand) has no `ExitTimeOut` and a stop leaves its worktree behind:
replace it, with `launchctl bootout gui/$(id -u)/com.arcanum.steamwoven.daily` (if loaded) before the commands above.
A `bootout` while a daily runs stops it as the [rolling smoke's agent is stopped](toolchain.md#rolling-smoke-on-main-arc-dev-2226)
and logs `daily agent: stopped, its worktree is removed`.

**Sleep** (ARC-DEV-3739: on 2026-12-02 the smoke ran with the lid closed on battery, in dark wakes only, where window
runs hardly advance and audio takes no samples). While it runs, `daily` holds a power assertion
(`caffeinate -i -s`, `tools/local_dev/sleep_state.py`): the Mac does not idle-sleep, and on AC power does not sleep;
nothing stops the sleep of a closed lid on battery (on AC a requested or closed-lid sleep may still leave a dark wake,
not tested), and no power setting is changed. At its end it reads
`pmset -g log` for the time from its start: the report's second line says either `sleep: none during this run`, or
`WARNING sleep: this run overlapped system sleep from ...: asleep N s, in dark wake M s of T s; its results and
timings cannot be trusted`, or that this is unknown (the log cannot be read or does not reach back). The mark alone
blocks nothing: a green run still packages. A red run whose checks, smoke and export gates overlapped sleep still packages nothing
but gets no `failed commit` line, so the next day runs the same commit again.
Runs outside `daily` are [marked by the queue](toolchain.md#sleep-during-a-queued-run-arc-dev-3777).

Every step's whole output goes to `artifacts/packages/logs/daily/STEP.log` (the queue's own run logs as well), and the
report, one line per step, for each failed step (and each failed smoke) its run log, first error with up to 8 lines
of context and last error, and a `RESULT` line, to
`artifacts/packages/logs/daily/report.txt` (the next run that builds replaces the folder); stdout shows the same
`DAILY` lines.

After that, whatever the day ended with (but a stop signal), `daily` runs `./arcanum local-audit --weekly`, the
[weekly report of the working data](local-data.md#weekly-report-arc-dev-6953) (ARC-DEV-6953; "not due" on most days, left out while the owner plays).
Its lines go under `report.txt`; a failure is a `WARNING` and never changes the day's result or exit code.

Nothing else under `artifacts/packages` is written by `daily` itself, so the bug reports beside a package
(`artifacts/packages/macos/reports/`) are never touched. Exit codes: 0 `RESULT PASS`, `SKIP` of a packaged commit or a
playing owner (at the start, before the export gates, an export that failed while the owner played, or a package not
replaced while they played: `RESULT SKIP`);
1 `RESULT FAIL` (a check, the smoke chain, the export gates, a package or the publication failed; the line names the failed checks, the smoke and the export result together; a package that passed is still installed and named),
`RESULT STOPPED` (a stop signal; the worktree is still removed) or `SKIP` of a commit that already failed.

## What makes the package different from a developer build

- **Oldest macOS**: 13, Godot's own minimum for Apple Silicon; the libraries of .NET 10 are built for macOS 12.
- **Preset** `Windows package` in the same file: Windows Desktop, `x86_64`, the same custom feature, the `.pck` beside
  the `.exe` (not embedded), no console wrapper, `codesign/enable` off, product name `Arcanum Steamwoven` written into the
  executable's version resource, ANGLE exported on Godot's default (auto) and no D3D12 Agility SDK (the project renders
  with the Compatibility renderer).
- **Preset** `macOS package` in `src/Arcanum.Godot/export_presets.cfg`: bundle id `org.arcanumsteamwoven.game`,
  custom feature `steamwoven_package`, `binary_format/architecture="arm64"` and Godot's built-in ad-hoc signature.
- **Feature overrides** in `project.godot`, active only in a build with that feature: `config/name` "Arcanum Steamwoven"
  (the app and its window), and a custom user folder "Arcanum Steamwoven Game", so `user://` is
  `~/Library/Application Support/Arcanum Steamwoven Game/` on macOS, `%APPDATA%\Arcanum Steamwoven Game\` on Windows and `$XDG_DATA_HOME/Arcanum Steamwoven Game/` on Linux.
  It is not the developer launcher's home `~/Library/Application Support/Arcanum Steamwoven`
  ([launcher research](../project/status/session.md)), and source runs and the endpoint exports keep Godot's
  default `app_userdata/Arcanum Terrain Viewer`.
  The same feature keeps 100 logs (`debug/file_logging/max_log_files`, Godot's default is five), so the game's own
  `logs/godot.log` of an incident survives later launches ([#2285](https://github.com/Simarglok/arcanum-steamwoven/issues/2285)).
- **HD text fonts** (ARC-UI-4283, ARC-UI-4332): the build copies the five fonts of the launcher's "HD text font" line from
  `assets/fonts/<id>/` (`alegreya`, `cantora`, `yrsa`, `gentium`, `grenze`; each font as `<id>-....bin`, so Godot does not
  import it, and its `OFL.txt` as `<id>-OFL.txt`) into the extracted project's `hd-text/`, and every package preset exports
  that folder (`include_filter`), so every licence ships with its font in every package. The viewer reads
  `res://hd-text/<name>.bin` and, in a source run, the file under `assets/`; with neither, HD text falls back to the bitmap
  font. EB Garamond (`ebgaramond`, ARC-UI-6533) goes the same way for two fonts of [the interface's places](../ui/steamwoven-interface-fonts.md#the-fonts-of-the-places-arc-ui-6533) (`AreaHdFontPlaces.ProjectFiles`),
  and so do the 18 files (17 folders, 2.6 MiB; ARC-UI-6554) of the other fonts the player may choose for a place. A commit without a font's folder builds without it; one with the font but no licence fails. The names the viewer
  reads are `AreaHdTextFontSpec`'s; `tools/local_dev/test_package.py` compares them with the build's list and the committed
  files with their SHA-256 in `tools/font_pilot/candidates.json`.
  The list and the copying are `tools/local_dev/text_fonts.py`, which the [export gates](local-development.md) use too (ARC-DEV-6587): their build
  of the tool project gets the same `hd-text/`, so its self-test checks the fonts a player's build offers.
- **App icon** (ARC-DEV-3457): `project.godot` sets `config/icon.steamwoven_package="res://app-icon.png"`. The build
  copies `assets/app-icon/steamwoven-icon-1024.png` of the packaged commit to that name inside the extracted project
  only (the checkout gets no second copy), and fails if the commit sets the icon but lacks the picture; a commit from
  before the icon sets none and keeps Godot's. Godot converts it itself: `icon.icns` of the macOS bundles, the icon
  resources of the Windows `.exe` (16 to 256 px); both were read back from the built player packages. The same setting
  is the one Godot reads at start for the running program's window, Dock and taskbar icon (not yet seen on screen,
  [#3469](https://github.com/Simarglok/arcanum-steamwoven/issues/3469)). The presets leave `application/icon` empty,
  since a preset's icon would win. On macOS 26 and later the [compiled icon](#the-macos-icon-in-the-systems-styles-arc-dev-3472)
  is shown instead of the `.icns`, which alone would stand on a grey tile of the system.
  The copy is made by the builder of the running checkout, so a checkout from before ARC-DEV-3457 must be updated before
  it packages a newer commit (`./arcanum daily` runs the packaged commit's own builder).
- **Project icon outside the packages, start-up splash** (ARC-DEV-3467): both `project.godot` files (the client and the tool
  project) name `ProjectArt/icon.png` as the icon of source runs and developer exports, and `ProjectArt/splash.png` as the
  splash of every run and package: the icon picture (the wheel with its transparent margin) at 56 % of the window's height on the launcher's own ground colour.
  The two folders hold the same files; their `.gdignore` keeps Godot from importing them (it reads both as plain files).
- **Build line**: the package step sets the MSBuild properties `ArcanumPackageCommit`, `ArcanumPackageDate` and `ArcanumPackageTime` (the commit time in UTC, by which
  the launcher tells the newer build; as environment variables); the viewer project turns them into assembly metadata, and `ViewerBuildInfo` shows
  `Arcanum Steamwoven alpha · main <first 10 digits> · <date>` in the bottom right corner of the launcher and the main
  menu (a source run or an endpoint export shows `not a packaged build`). Every run prints
  `ARC-DEV-047 build <that line> user=<user folder>` at start.
- **Precompiled code** (ARC-UI-3419): the release export publishes the viewer's assemblies ReadyToRun
  (`PublishReadyToRun` in the viewer project for the `ExportRelease` configuration), so the first use of a window or a
  rule does not wait for the JIT compiler. It made the macOS app, universal then, about 80 MB larger, and the first export
  downloads the matching `Microsoft.NETCore.App.Crossgen2` package from NuGet; a source run is unchanged.

### The macOS icon in the system's styles (ARC-DEV-3472)

macOS 26 and later draw an app icon on a tile in the icon style the user chose (Default, Dark, Clear, Tinted). The
macOS packages (player, candidate, profiling) carry the icon for that beside Godot's `icon.icns`:

- Source: [`assets/app-icon/AppIcon.icon`](../../assets/app-icon/README.md#the-macos-icon-document), a parchment tile, in the Dark
  style an iron one (owner's choice, ARC-DEV-3468). The builder adds the wheel, the commit's
  `steamwoven-icon-1024.png`, to a temporary copy.
- After the export `xcrun actool` compiles it (log `actool.log`); `Assets.car` goes into `Contents/Resources` and
  `Info.plist` gets `CFBundleIconName` = `AppIcon`. Then the bundle is signed.
- **Needs Xcode 26 or later**, selected with `xcode-select`. The builder looks for `actool` before the build
  (`find-actool.log`): without it, or when it makes no `Assets.car`, the package fails and nothing is installed. A Windows
  package needs none, and a commit from before the icon document is built without it, with a note.
- **Older macOS**: the compile's minimum is macOS 13, so `actool` also puts plain pictures of the icon on its parchment tile into
  `Assets.car`, and `icon.icns` with `CFBundleIconFile` stays. How macOS 13 to 15 show it was not checked (no such Mac).
- Godot 4.7 has an export option for this (`application/liquid_glass_icon`). It is left empty: it takes the
  path of `actool` from the editor's settings, which belong to the machine, and this step fails with a clear message instead.

## Not done

- A start of the Linux package on a real device: nobody here has one. The owner asks players after the announcement ([#7041](https://github.com/Simarglok/arcanum-steamwoven/issues/7041)).

- A wider try of the Windows build. The owner started, updated and played it on one Windows 11 device, a handheld PC
  (2026-12-30, [what was seen](../requirements/coverage/FR-PRODUCT-005.md)). Not reported from there: the GOG detection
  (registry and default folders, so far synthetic tests only) and a save and load, nor a current build on another PC. The Windows
  build is not signed (a free signature would need a free certificate route, none chosen).
- An import of a real Steam download (**Install from Steam…**, ARC-DEV-3515, ARC-DEV-3519, synthetic tests only) on macOS or Windows,
  including whether its `Arcanum.exe` lets the first Play prepare the game data, is the owner's check ([#3516](https://github.com/Simarglok/arcanum-steamwoven/issues/3516)).
- The search for an installed Steam copy (ARC-DEV-3517, synthetic tests only) on a Windows 11 PC is part of the same owner's check.
- Bundling `innoextract` into the package, so the player needs no separate install (the "A+" option of the GOG installer research, ARC-RES-087), is not built.
- The icon on a Windows 11 PC (Explorer, taskbar) and in the Dock of a running macOS package, still to be confirmed by
  the owner ([#3469](https://github.com/Simarglok/arcanum-steamwoven/issues/3469)); notarization (needs a paid Apple Developer ID), automatic updates.
- Starting a downloaded (quarantined) copy was not tried: the instruction's "Open Anyway" steps follow Apple's
  documentation.
