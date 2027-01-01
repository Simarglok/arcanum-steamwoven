# Arcanum Steamwoven alpha: install and first start

This is the instruction for a player of the packaged alpha build (ARC-DEV-047, Windows ARC-DEV-048). The build is a test build of an unfinished
reimplementation: the game can be played, but it is an alpha and not complete
([component catalogue](../project/status.md)). It contains **no game content**: it reads the files of your own copy of
*Arcanum: Of Steamworks and Magick Obscura* at run time and never writes into that folder.
The copy may be from GOG or Steam, and the launcher can import both ([section 4](#4-point-the-game-at-your-arcanum-files)). The game is tested with the GOG release
1.0.7.4; the Steam copy is less tried.

Platforms: **macOS on Apple Silicon** (M1 or later; a compressed disk image, `.dmg`), **Windows 11 x64** (a folder with
`Arcanum Steamwoven.exe`, delivered as one zip) and, new and untried on a device, **SteamOS and other Linux x86-64** (a `.tar.gz`, section 3a).

The macOS app needs a Mac with **Apple Silicon** and **macOS 13 or later**; it does not start on an Intel Mac. .NET 10, which is inside, is
supported by Microsoft on macOS 15 and later. The build is tried on macOS 27 only.

Every key and mouse control of the game, grouped by purpose, is in the repository:
[Hotkeys](https://github.com/Simarglok/arcanum-steamwoven/blob/main/docs/player/hotkeys.md) (a web link, as this instruction is also copied
beside the build). The sections below name only the keys of their own steps.

A **gamepad** plays the game too, with an interface of its own that shows as soon as you use the pad and names its buttons at the lower edge of
the screen; the mouse or a key brings the original interface back. It is new: its look is still plain, and nobody has played the whole game
with it yet. The bug report (section 9) needs a keyboard.

## 1. Get the build

The builds are published on GitHub, the newest first: [Releases](https://github.com/Simarglok/arcanum-steamwoven/releases). Take the
`.dmg` for a Mac, the `.zip` for Windows 11 or the `.tar.gz` for SteamOS and Linux from **Assets**; dots stand for the spaces of the names below.

Both builds are made on the developer's Mac with `./arcanum package mac` and `./arcanum package win`, from `main` or from
a chosen commit. How to build them, where they land and which commit they come from is in the repository:
[Packaged builds](https://github.com/Simarglok/arcanum-steamwoven/blob/main/docs/workflow/packaging.md)
(a web link, as this instruction is also copied beside the build as its `README.md`, next to `BUILD.txt`).

**macOS:** copy `Arcanum Steamwoven macOS Apple Silicon.dmg` to the Mac and double-click it. A window opens with the app, a link to the
Applications folder and a `README.txt` with the steps of section 2. The app is self-contained; nothing else is installed.

**Windows:** download the zip on the PC, or copy it there (a USB stick, a shared folder or a file transfer). Section 3 says how to unpack and start
it. The folder in it is self-contained too (the .NET runtime is inside); nothing is installed.

**Which build is this?** The launcher (bottom left) and the main menu (bottom right) show a line:
`Arcanum Steamwoven alpha · main 1a2b3c4d5e · 2026-10-28` — the first ten digits of the commit of `main` it was built from
and that commit's date. For a build from the releases page, the text of its release links the full commit; a build made with
`./arcanum package` has it in the `BUILD.txt` beside it. A build started from the source instead says
`not a packaged build`.

## 2. Install and first start on macOS: "Open Anyway"

<!-- The part between the two marks is also the README.txt of the disk image (tools/local_dev/mac_image.py): plain ASCII, no command. -->
<!-- disk-image-readme:start -->
This build is for a Mac with Apple Silicon (M1 or later) and macOS 13 or later. It does not start on an Intel Mac.

The app is not notarized by Apple (that needs a paid developer account), so macOS blocks its first start when it was
downloaded or received by AirDrop, a messenger or mail. You allow it once, for this app only:

1. In the window of the disk image, drag **Arcanum Steamwoven** onto **Applications**. If macOS says that an older copy is
   there, choose **Replace**. Start the game from Applications, not from the disk image.
2. Open the **Applications** folder and double-click **Arcanum Steamwoven**. If it opens, you are done. If macOS says
   "Apple could not verify "Arcanum Steamwoven" is free of malware that may harm your Mac or compromise your privacy",
   click **Done** (not **Move to Trash**).
3. Choose **Apple menu > System Settings**, click **Privacy & Security** in the sidebar and scroll down to **Security**.
   There it says that "Arcanum Steamwoven" was blocked to protect your Mac. Click **Open Anyway**. The button is there for
   about an hour after step 2; if it is gone, do step 2 again.
4. macOS asks once more. Click **Open Anyway** (on some versions **Open**) and enter your login password or use Touch ID.

From then on the game opens with a double click. This is needed once for each new version of the game.

The names above are those of macOS 27.3 in English, compared on 2026-12-25 with the system's own texts and with Apple's
support pages: https://support.apple.com/en-us/102445 and
https://support.apple.com/guide/mac-help/open-a-mac-app-from-an-unknown-developer-mh40616/mac
On another version or in another language they may differ a little.
<!-- disk-image-readme:end -->

A build made on this Mac, or copied from a local folder or disk, carries no download mark and opens at step 2. The steps follow Apple's
pages; they have not yet been tried with a downloaded copy of this build.

## 3. First start on Windows 11: unzip, then "Run anyway"

The Windows build is **not signed** (a code-signing certificate costs money), so Windows does not know its publisher.

1. **Unpack the zip; do not start the game from inside it.** Right-click `Arcanum Steamwoven Windows x64.zip` →
   **Extract All…** and pick a folder you can write to, for example `C:\Games` or your Documents folder (not
   `C:\Program Files`, which needs administrator rights). Windows proposes a folder named after the zip, so the game
   ends up in `…\Arcanum Steamwoven Windows x64\Arcanum Steamwoven\` (remove the last part of the proposed path to skip the
   outer folder). The game folder `Arcanum Steamwoven` holds
   `Arcanum Steamwoven.exe`, `Arcanum Steamwoven.pck`, a `data_Arcanum.TerrainViewer_windows_x86_64` folder and an `ffmpeg` folder. Keep them
   together: the `.exe` does not start without the first two beside it, and plays no movies without `ffmpeg`.
2. **Start `Arcanum Steamwoven.exe`.** If the zip came from the internet, a messenger or mail, Windows marks the files and
   **Microsoft Defender SmartScreen** stops the first start with a blue window "Windows protected your PC". Press
   **More info**, check that the app is `Arcanum Steamwoven.exe` with "Publisher: Unknown publisher", and press
   **Run anyway**. It is asked once for this file.
   (Same effect, before unpacking: right-click the zip → **Properties** → tick **Unblock** → **OK**; the unpacked files then
   carry no mark and SmartScreen does not ask.)
3. **Smart App Control.** On a PC where *Smart App Control* is on (Windows Security → App & browser control), Windows may
   block an unsigned app outright, with no "Run anyway" button. Smart App Control has no per-app exception; the build
   cannot start there unless you turn it off, which is your own decision for the whole PC.

These steps follow Microsoft's documentation. The game has been played on one Windows 11 device, a handheld PC, where Windows asked about the
unknown publisher once, at the first start. How Smart App Control treats this build has not been reported yet.

## 3a. First start on SteamOS and other Linux systems

This build is a first test: it starts on a clean Ubuntu in an automatic check, and nobody of the project has tried it on a real device. Every step for a Steam Deck with pictures, what to try
and how to report it is on [the page for SteamOS](https://github.com/Simarglok/arcanum-steamwoven/blob/main/docs/player/steamos.md).

<!-- The part between the two marks is also the README.txt of the Linux archive (tools/local_dev/linux_package.py): plain ASCII. -->
<!-- linux-readme:start -->
This build is for SteamOS 3 and other 64-bit Linux systems with an x86-64 processor (glibc 2.31 or later, OpenGL 3.3, OpenSSL as
every desktop system has it). No administrator password is needed and nothing of the system changes: the .NET runtime and FFmpeg are inside.
It holds no file of the original game; you need your own copy of Arcanum.

1. Unpack the archive: in the file manager **Extract here**, or in a terminal: `tar -xzf "Arcanum Steamwoven Linux x86_64.tar.gz"`
   (from the releases page the name has dots for the spaces). On SteamOS do this and the next two steps in Desktop Mode.
2. Open the new folder **Arcanum Steamwoven** and start **install.sh**. It copies the game into `Games/Arcanum Steamwoven` in your home folder
   and puts it into the menu. Start it again for a newer build. To take the game away: `./install.sh --remove`; your saves stay.
   Or install nothing and start **Arcanum Steamwoven.x86_64** right here; then keep everything in the folder together.
   If the system says that a file may not be run, allow it: right-click, **Properties**, **Permissions**, **Is executable**.
3. To play in Gaming Mode, add the program to Steam: in Steam **Games**, **Add a Non-Steam Game to My Library**, and tick
   **Arcanum Steamwoven**, or **Browse** to **Arcanum Steamwoven.x86_64**.
4. Install your own Arcanum with Steam like any other game, or your GOG copy with Heroic or Lutris; it may lie on a memory card. The
   launcher finds it by itself. If you installed it while the launcher was open, press **Look again**. Elsewhere: press **Choose folder...**
   and pick the folder that holds `Arcanum.exe`.

Your settings, saves and bug reports are in `~/.local/share/Arcanum Steamwoven Game` (or in `$XDG_DATA_HOME`, if you set it), never
beside the program. They stay until you delete that folder.
<!-- linux-readme:end -->

## 4. Point the game at your Arcanum files

The game needs the folder of your own Arcanum (GOG or Steam): the folder that holds `Arcanum.exe`, `arcanum1.dat`,
`arcanum2.dat` and `modules/Arcanum.dat`.

**From Steam** (Windows or Mac). Steam sells Arcanum for Windows only; its console can still download the files on a Mac.
Start Steam and sign in to the account that owns the game. In the launcher press **Steps for Steam…** on the first page (or **Steam copy** on the page Game), then:

1. Press **Open** on the line **Open console**. If no console tab appears, quit Steam and start it with the `-console` option (on a Mac:
   `/Applications/Steam.app/Contents/MacOS/steam_osx -console` in Terminal).
2. Press **Copy** on the line **Copy command**, paste `download_depot 500810 500811` into the console and press Enter. Steam downloads about 1.2 GB.
3. Keep this page open. It notices the finished download by itself, copies it into the folder shown after
   **Copy into** (**Change…** picks another new or empty one) and chooses it; the words under the stages at the right say how far it is.
   If nothing happens after the console says `Depot download complete`, go to that line and press **Import now**, or **It is
   elsewhere…** with the path the console printed.

The launcher never asks for your Steam password. This route has not been tried with a real Steam download yet. The first
**Play** may need the 1.0.7.4 `Arcanum.exe` (see below); if the Steam files carry another executable, the screen says so.

**On SteamOS and other Linux systems** install the game itself: from Steam like any other game (it is listed as a game for Windows; only its files are needed), or your GOG copy with Heroic or Lutris.
The launcher looks into all libraries of Steam, on a memory card too, into the folder Heroic has on its list, and into the folders called Arcanum in `~/Games`, `~/Games/Heroic` and `~/Games/gog`. The offline installer
of GOG can be unpacked as on a Mac (C below); for that put the program `innoextract` from [its page](https://constexpr.org/innoextract/) into `~/.local/bin`. This search has been tested with made-up folders only.

**From GOG on Windows**, install Arcanum from GOG as usual (GOG Galaxy or the offline installer). The launcher looks, in this order,
at the install folder GOG records in the registry (the GOG game key of Arcanum), then at `C:\GOG Games\Arcanum` (the
offline installer's default) and `C:\Program Files (x86)\GOG Galaxy\Games\Arcanum` (GOG Galaxy's default). A game
installed elsewhere is found through the registry; if it is not, press **Choose folder…** (page Game, **Game folder**) and pick the folder that holds
`Arcanum.exe`. This detection has so far been tested only with synthetic folders; how it works on a real Windows PC has not been reported yet.

**From GOG on a Mac**: GOG sells Arcanum for Windows only, so use one of these:

- **A. Copy an installed game from Windows.** Install Arcanum from GOG on a Windows PC (GOG Galaxy or the offline
  installer; the default folder is `C:\GOG Games\Arcanum`) and copy that whole folder to the Mac as
  `/Applications/Arcanum`. The launcher finds it there (or in `~/Applications/Arcanum`) by itself.
- **B. CrossOver.** Install GOG Arcanum into a CrossOver bottle. The launcher looks into the bottles
  (`~/Library/Application Support/CrossOver/Bottles/*/drive_c/GOG Games/Arcanum`) by itself.
- **C. Unpack the GOG offline installer** (`setup_arcanum_….exe` from your GOG library). The launcher does it for you:
  install [innoextract](https://constexpr.org/innoextract/) (`brew install innoextract`), press **Unpack it…**
  on the first page (or **GOG installer** on the page Game), pick the installer and then a new or empty folder; the launcher checks the installer,
  unpacks it, checks that `Arcanum.exe` is the 1.0.7.4 one and chooses the folder (Play stores it). By hand, the same is
  `innoextract --gog -m -d ~/Games/Arcanum setup_arcanum_….exe`, then choose the folder that holds `Arcanum.exe` (for the
  1.0.7.4 installer the files land in the folder root, not in `app`). Tried on 2026-11-04 on the 1.0.7.4 installer
  ([ARC-RES-087](../workflow/packaging.md)): the files unpack in seconds with `Arcanum.exe` in the folder
  root, game files byte-identical to a real installation. Such a folder has no `data/proto` (the original writes it at its own
  first start, which cannot run on a Mac): the first **Play** builds those files from your own `Arcanum.exe` (about half a minute,
  see below), and the map files the original writes at its first start.
- **Other wrappers** (Whisky, a Wineskin-style `.app`): choose the wrapper or its game folder with **Choose folder…**;
  the launcher looks inside a chosen `.app` for its `drive_c`.

On the first start the **launcher** screen opens before the main menu:

1. The first page names the folder it found; without one it asks which is true: the game is installed here, you have the
   installer from GOG, or you own it on Steam. Another folder: page **Game**, **Game folder**. A folder that is not a game is refused with the reason in words (for example which file is missing).
2. Choose the **rules** (page **Game**): *Steamwoven* (the original game with the recorded fixes) or *Original* (the retail 1.0.7.4 rules,
   bugs included). They can be switched later in play under Options.
3. Press **Play**. The folder and the rules are remembered; the next start goes straight to the main menu. On a folder that
   the original game never started (for example one unpacked from the GOG installer) the first Play also prepares the game's
   prototype files from your own `Arcanum.exe`: the screen shows the progress (about half a minute, with **Cancel**)
   and keeps the result in the settings folder below, so later starts are not delayed. This needs the 1.0.7.4 `Arcanum.exe`;
   with another executable the screen says so. Your game folder is only read.

To open the launcher again, **hold Shift**, or **View** on a gamepad, while the game starts. Every choice on the launcher is kept at once, also without **Play**; only the game folder is confirmed by **Play**. **Reset settings** on the launcher
puts the rules and the other choices back and keeps the game folder. **Cancel** of an installation asks before it stops anything.

The launcher has five pages: **Play**, **Screen**, **HD**, **Game** and **Advanced**. Turn them with **Q** and **E**, **LB** and **RB**, the mouse or a finger. On a page the lines stand at the left; at the right is everything about the line in
focus. **Left** and **right** change its value (hold them to go on); **Enter** or **A** leads to the values at the right, **Esc** or **B** back, and from any page to Play. The page **HD** has **HD** (Off/On: the HD interface art and fonts and the relit night
lighting), the installed HD and its archives, **HD source** for an HD pack you have built or copied yourself, and with HD On **HD effects** and **HD fonts**; **World zoom** is on the page Screen (none of them is in the Options window). Each choice
is saved at once, **Reset settings** leaves these alone, and the source applies from the next start.

**Window**, the first line of the page Screen: fullscreen, fullscreen as a window without borders, or an ordinary window. With left and right the window changes when the value has rested for a moment.

**Picture shape** on the page Screen needs HD On. "Full width" (the default) fills the window with the world; "Original 4:3" shows
the original's screen in the middle with black bars around it. The choice is saved at once. It holds for mouse and keyboard:
with a gamepad in hand and its interface (Options, Controls: Pad Interface, the default) the game always fills the window.

**Theme**, the last line of the page Screen: Brass and Wood, Dark Glass or Auto, which is dark while your device is in dark mode. It is the same setting as Theme in the gamepad options of the game; the launcher changes at once.

**Monitor** shows on the page Screen when two or more monitors are attached. Pick the one the game should open on and press
**Play**; "The system's choice" is the default. If that monitor is not attached at a later start, the game opens where the
system puts it and uses your monitor again once it is back. **Reset settings** keeps this choice.

**Start-up movies** (page Game) is **Play** by default, so the two company logos and the movie after
them play as in the original (a key ends each one). Choose **Skip** to skip them. The "Loading Arcanum..."
picture between them shows either way, for 3 seconds, and each start shows the next of its three pictures. The other
movies still play.

**Drawing thread** (page Advanced) is **Safe** by default. **Separate**, which is experimental, gives more frames per second when the hero walks or
the view scrolls, but the engine warns that it may crash. After **Play** the game then closes and starts once more by itself (a
few seconds). If it crashes, start the game again with **Shift** (or **View** on a gamepad) held and choose **Safe**.
On a Mac the option is not applied, because it leaks memory with Metal; the launcher says so and keeps your choice.

## 4a. The movies

The game plays the original's movies (the logos, the intro, the endings) from your Arcanum folder. **You need to install nothing for them**: the program that
reads them, FFmpeg, is inside the build. If you installed FFmpeg for an older build, the game no longer needs it.

If a movie does not play, the game goes on without it. Then check:

1. **Start-up movies** in the launcher is **Play** (it skips only the logos and the movie before the menu).
2. The movies are there: the `modules/Arcanum/movies` folder of your Arcanum has files that end in `.bik`. If not, install the game again.
3. The build is whole. On Windows the `ffmpeg` folder with `ffmpeg.exe` and `ffprobe.exe` lies beside `Arcanum Steamwoven.exe`; an antivirus may have taken them
   away. Unpack the zip again (macOS: copy the app again).
4. Still nothing: report it with Ctrl+B (section 9) and say which movie it was.

This software uses libraries from the [FFmpeg](https://ffmpeg.org/) project under the LGPLv2.1. Its licence, its source code and how it was built are in the `ffmpeg` folder
(macOS: right-click the app → **Show Package Contents** → `Contents/Resources/ffmpeg`). You may replace the two programs with your own; on macOS then sign the app again in Terminal:
`codesign --force --sign - "/Applications/Arcanum Steamwoven.app"`.

## 5. Where your settings and saves live

The build keeps its own folder, separate from any developer build:

    macOS:    ~/Library/Application Support/Arcanum Steamwoven Game/
    Windows:  %APPDATA%\Arcanum Steamwoven Game\      (C:\Users\<you>\AppData\Roaming\Arcanum Steamwoven Game)
    Linux:    ~/.local/share/Arcanum Steamwoven Game/    ($XDG_DATA_HOME, if it is set; bug reports always go here)

It holds your settings (`arcanum.cfg`: the launcher settings, the options, Always Run, the volumes and the HD choices), the game data prepared from your `Arcanum.exe` (`prototypes/`, built once; it is
rebuilt by itself when the executable or the game's data change), the options, the saves (`saves/`) and Godot's log of the last runs
(`logs/godot.log`), and the bug reports that could not be written beside the game (`reports/`, section 9). Deleting the folder starts
the game as on its first run. The game folder of Arcanum is only read.

## 6. Updating

At every start the game asks GitHub once whether a newer build is published, also when it goes straight to the main menu. That is all it does by
itself: **nothing is downloaded until you press the button.** The question runs beside the game and does not hold up the start. When it finds a newer
build, **the next start opens the launcher** with the offer; press **Play** there to go on without it. After **Play** or **Quit** the launcher does not
open for that build again, only for a newer one. The first page names the new one with its date and size; the page Advanced says at **This build** whether yours is the newest.
Without a network, or when GitHub does not answer, nothing changes and the game starts as usual.

1. Press **Download it**. The screen shows how much is here; **Cancel** stops it. The game checks the size and the check sum of the file and
   unpacks it beside the build you have. A broken file is thrown away and changes nothing.
2. Press **Restart now**. The game closes, the new build takes the place of the old one and the launcher opens again (this takes a few seconds).

To see the offer at any other time, hold **Shift**, or **View** on a gamepad, while the game starts, or set **Show this screen**
(page Advanced) to **At every start**.

- **Turn it off:** set **Look for new builds** (page Advanced) to **Off**. The choice is kept at once; the game then asks nobody, and the launcher does not open by itself for a build.
- **What is sent:** an ordinary request for a public page of this project on GitHub. It names the program "launcher" and nothing else: no
  name, no number of your device, not even which build you have. Like every web site, GitHub sees your internet address.
- **Your things stay:** saves and settings are in the folder of section 5. The `reports` folder, an HD pack and any file of yours beside the game are
  not moved.
- **The way back:** the build before is kept once, in the folder `Arcanum Steamwoven previous build` beside the app (Windows and Linux: inside the game folder).
  To return to it, close the game, take the new files away and move the old ones back. Do not keep anything of your own there. If a step of the update fails, the game puts the old build back
  by itself and says so. Only a computer that goes off in the very seconds of the exchange can leave the game without its program: then move the
  content of that folder back by hand.
- **Where it cannot work:** a folder the game may not write into (`C:\Program Files`, another user's Applications folder), and on a Mac an app that was never moved out of the
  folder it was downloaded to (macOS then runs a hidden read-only copy). On Windows also a program that you renamed. The launcher says what to do. macOS may ask once whether Arcanum Steamwoven may
  change apps (**System Settings > Privacy & Security > App Management**).
- **What the check means:** the builds are **not signed** by a known publisher. The game takes them only from this project's page on GitHub, over a
  secure connection, and the check sum finds a file that was damaged on the way. It does not protect you if somebody takes over the project's
  GitHub account: the check sum comes from the same place as the file.

The updated game should open without the questions of sections 2 and 3, because a file fetched by the game itself carries no download mark. This was
seen on one Windows 11 device: Windows asked about the unknown publisher once, at the first start, and not after the update by the launcher.

**By hand:** the builds are on the [releases page](https://github.com/Simarglok/arcanum-steamwoven/releases). On macOS
drag the new app from its disk image over the old one and allow it once more (section 2); on Windows delete the old program files (`Arcanum Steamwoven.exe`,
`Arcanum Steamwoven.pck`, the `data_...`, `ffmpeg` and `licences` folders) and unpack the new zip in their place (do not unpack over them, or files of
the old build may stay).

Settings and saves stay in either case. A newer build loads the saves of older builds (from the first packaged
build on); an older build refuses a save made by a newer one.

## 6a. Closing the game (Cmd+Q, Alt+F4)

Closing the window, Cmd+Q on macOS or Alt+F4 first asks the original's question ("Quit the current game?", Yes or No; Y, N, Return and
Escape answer too), so a stray key does not end a session. **Holding** Cmd+Q (about two seconds, as in a browser) quits at once without the
question; **Hold to quit** on the launcher's page Advanced turns that off (it is on by default). The game stands
still while the question is up.

## 7. Debug mode

The debug mode is a testing aid for the alpha, **not part of the game**. It is off unless you turn it on. While it is on,
the world map (key **W**, also inside buildings and caves) lists every area of the world, known or not, and **Teleport**
moves you to the selected area at once. Without it the world map has no area list and you travel only by clicking the map,
as in the original game.

**Turn it on:** hold **Shift** (or **View** on a gamepad) while the game starts to open the launcher, set **Debug mode** (page Advanced) to **On** and press **Play**. The
choice is stored, so the next starts keep it until you turn it off there (or press **Reset settings**). While it is on, the
line in the bottom right corner of the main menu ends in `DEBUG MODE`.

Advanced, for one start only: start the game with the argument `-- --debug-mode`. On macOS, in Terminal:
`"/Applications/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven" -- --debug-mode` (adjust the path to where the
app is). On Windows, in a command prompt in the game folder: `"Arcanum Steamwoven.exe" -- --debug-mode`, or put
` -- --debug-mode` after the target of a shortcut to the `.exe`.

**Use it:** press **W** in play, select an area in the list on the right and press **Teleport**. The game loads the world
around that area and puts you on a walkable spot in it, together with the companions that follow you. A teleport takes
no game time and does not mark the area as discovered; areas you have really discovered stay marked in yellow. Normal
travel on the world map works as without the debug mode. The debug mode also shows the panel of diagnostic text at the top
of the window from the start (section 8), and a magenta frame and a yellow cross at the feet of your character (where the
game places it); without the debug mode they are not drawn.

**Saves:** the debug mode does not change the rules or what a save holds, but a save made while it is on has `[DEBUG]`
before its location in the save's details (the line under the list in the save and load windows), so you can tell it apart. Such a save loads normally with the debug mode off.

## 8. Showing and hiding the diagnostic panel

The panel of diagnostic text at the top of the window (the mode, the status and the diagnostic palette button) is a
development aid, so it is hidden unless the debug mode is on (section 7). Press **Ctrl+Shift+F10** to show it and again to
hide it (on a Mac keyboard where the F keys control brightness or volume, hold **fn** as well: **fn+Ctrl+Shift+F10**). It
works with or without the debug mode and lasts until the game closes: the next start hides the panel again (or shows it,
with the debug mode). If the game folder or an area fails to load while the panel is hidden, the failure line still appears
on its own at the top of the window. The diagnostic palette keeps its own key, **Ctrl+Shift+F9**, whether the panel is shown
or not.

## 9. Reporting a bug (Ctrl+B)

Press **Ctrl+B** (the Control key, also on a Mac) whenever something looks wrong: in play, in the main menu, over any open
window, in either rules mode (*Original* or *Steamwoven*). No debug mode is needed. The game keeps the moment of the key
press first, then pauses and opens a small window with one text field:

- Write what you did and what happened, then press **Send** (or Ctrl+Enter). **Cancel** (or Escape) drops the report and
  nothing is written.
- **Copy short text** takes a few lines to the clipboard that you may post in public: the build, the device, the screen, the drawing driver, the
  frame rate and the last errors, without texts in quotes and the names of personal folders (ARC-DEV-7041). Read them before you post them.
- After Send the window says where the report went; **Close** (or Escape) returns to the game.

The game always keeps the last 120 seconds of its log and of its own events (map, cell, combat and window changes, message
log entries, timed events) in memory, so a report holds the time before the key press. Nothing is uploaded; the report
stays on this computer.

**Where the report goes.** Next to where the game was started from, in a `reports` folder:

    macOS:    the folder that holds Arcanum Steamwoven.app, for example /Applications/reports/2026-10-28_17-43-30/
    Windows:  the game folder beside Arcanum Steamwoven.exe, for example C:\Games\Arcanum Steamwoven\reports\2026-10-28_17-43-30\

The folder is named after the local date and time of the key press (`_2`, `_3`… for a second report in the same second). If
that place cannot be written (a protected Windows folder such as `C:\Program Files`, a read-only disk, or a Mac app started
from a downloaded copy that macOS runs from a hidden read-only place), the report goes to the user folder of section 5
instead, `Arcanum Steamwoven Game/reports/YYYY-MM-DD_HH-MM-SS/`, and the window says so and why. (On a Mac, moving the app
to the Applications folder, as in section 2, lets reports go beside it.) A build started from
the source writes into its own user folder's `reports`. On a Mac, an app kept in Downloads, Desktop or Documents makes
macOS ask once, on the first Send, whether Arcanum Steamwoven may use that folder (again after a new build replaces the
app); if you refuse, the report goes to the user folder as above.

**What the folder holds.**

| File | Content |
| --- | --- |
| `report.md` | Your text; the build (commit and date); the time; the rules mode; the map; the hero's position (map, cell, facing, sector); the combat state (combat mode, turn-based round); the open windows; the game time; the platform. It also lists what is missing and why (for example no save in the main menu before a game). |
| `log.txt` | The last 120 seconds before the key press, one line each: UTC time, seconds before the key, `log`, `error` or `event`, text. Patterns the game's log watchdog counted over the whole session (beyond those 120 seconds) are in the section "Log watchdog (whole session)" of `report.md`: rule, severity, count, object, first and last time. |
| `short.txt` | The short text of the button **Copy short text**, the only file of the folder that may be posted in public. |
| `screenshot.png` | The screen as it was when the key was pressed, before the report window opened. |
| `save/slot0000.json` (with `slot0000.meta.json` and `slot0000.png`) | The game saved at that moment the way F7 saves it, as a save of the ordinary save list. Unlike F7 it is also taken while a window is open, but a save holds the game, not the window: an open dialog, barter or map window is closed after loading it. There is no save in the main menu before a game, and none while a map change, a cast or a spell missile is under way; `report.md` then says why. The same save is also written into the game's own save list as a new slot named "Bug report DATE TIME - first words of your text" (your Russian letters are written in Latin ones there), so you can load it from Load Game without copying; an existing save is never overwritten. |

The folder contains pictures and texts of your own copy of Arcanum. Keep it to yourself and the developers; never publish it
or put it into the project's repository. To report something, use [the form for players](https://github.com/Simarglok/arcanum-steamwoven/issues/new?template=player-report.yml) with the short text.

**Loading the report's save.** Copy the three `slot0000.*` files into the save folder of section 5 (`saves/map/` in the
packaged game), renaming all three to a slot number that is not taken there (for example `slot0042.json`,
`slot0042.meta.json`, `slot0042.png`), and choose it in **Load Game**. A save copied as `slot0000` over an existing
`slot0000` would replace that save.

**Asking an agent to read a report.** Give the agent the folder's full path and ask, for example:

> Read the bug report in `/Applications/reports/2026-10-28_17-43-30/`: `report.md` first, then `screenshot.png`, then
> `log.txt` from its end. Tell me what went wrong, which component it belongs to, and whether the save reproduces it.

The agent reads `report.md` for the player's words and the game state, looks at the screenshot, and reads `log.txt`
backwards from the key press (the `event` lines show what the game did, the `error` lines what failed). To reproduce, it
loads the save as above, or reads it with the save list in code (`GameSaveLibrary` on the report's `save` folder). It keeps
the report's contents (game texts, pictures, the save) out of commits, as for any original game content.

**Archiving handled reports** (ARC-DEV-056). A report is read once: when it is handled, it moves out of the way so that
nobody returns to it.

- A report counts as handled once a fix thread has started for it (it has its task code) or the owner has called it not a
  bug.
- Move the handled report's whole folder, unchanged, into `archive/` inside the same `reports` folder (for example
  `/Applications/reports/archive/2026-10-28_17-43-30/`, or the user folder's `reports/archive/` for a report that went
  there). Never delete a report, and never move one that is not handled yet.
- Append one line per report to `reports/archive/INDEX.md` (create it with the first one):
  `- <report folder name> · <date handled, YYYY-MM-DD> · <task code, or "not a bug"> · <short summary>`.
- Reports to read are the dated folders directly in `reports/`; an agent asked to read the reports skips `archive/`
  unless it is asked for an archived one. The archive holds the same original content as the reports: it never goes
  into the repository either.

Not built yet: an upload or a GitHub issue from the window, a report from the launcher screen (before the main menu), and a
true pause of what runs on the wall clock while any window is open (NPC goal runs and flights in progress keep going under
the report window, as under the game's other windows; the screenshot, log and save are taken before it opens).
