# Arcanum Steamwoven on SteamOS (Steam Deck and other handhelds)

**This build is a first test.** Nobody of the project has a Steam Deck or another SteamOS device. The build starts on Ubuntu in an automatic check, and the
launcher was tried at the size of the Deck's screen with a made-up copy of the game; everything on this page about a real device is what should happen,
not what somebody has seen. If you have such a device, [the checks below](#what-to-try) are what we ask of you.

You need **your own copy of Arcanum** (*Arcanum: Of Steamworks and Magick Obscura*) from Steam or GOG. The build holds no file of it and never changes your copy.
The game is an unfinished alpha. The general instruction is [Install and first start](alpha-build.md); this page has what is different here.

![The way in four steps: download the archive, unpack it and start install.sh, add the game to Steam, install your own Arcanum](images/steamos-steps.svg)

## 1. Download and unpack

1. Switch to **Desktop Mode**: hold the power button and choose it in the menu.
2. Open the [releases page](https://github.com/Simarglok/arcanum-steamwoven/releases) in a browser and take `Arcanum.Steamwoven.Linux.x86_64.tar.gz` from **Assets** of the
   newest release. A night on which this build failed has none and says so; take it from the release before.
3. In the file manager right-click the file and extract it there. You get the folder **Arcanum Steamwoven**.

## 2. Install

Start `install.sh` in that folder: a double click, then **Execute**. If the file manager only shows its text, open Konsole and type:

```sh
cd ~/Downloads
tar -xzf Arcanum.Steamwoven.Linux.x86_64.tar.gz
"Arcanum Steamwoven/install.sh"
```

It needs no password and changes nothing of the system. It puts the game into `Games/Arcanum Steamwoven` in your home folder and **Arcanum Steamwoven** into the menu under
Games. After that you may delete the download and the unpacked folder. Starting it again, also from a newer build, puts that build in place of the old one; a file of your own beside the
game stays. You may also skip this step and start `Arcanum Steamwoven.x86_64` from wherever you unpacked it.

**To take the game away again**, in Konsole:

```sh
"$HOME/Games/Arcanum Steamwoven/install.sh" --remove
```

The game and its menu entry are gone; **your saves, settings and bug reports stay** in `~/.local/share/Arcanum Steamwoven Game`. Delete that folder too if you want nothing left,
and remove the game from your Steam library there.

## 3. Add it to Steam

Gaming Mode shows only what is in your Steam library. Still in Desktop Mode:

1. In Steam open **Games** > **Add a Non-Steam Game to My Library**.
2. Tick **Arcanum Steamwoven** in the list. If it is not there: **Browse**, go to `Games/Arcanum Steamwoven` in your home folder and choose `Arcanum Steamwoven.x86_64`.
3. Press **Add Selected Programs**.

Do not force a compatibility tool (Proton) for it: this is a program for Linux. Back in Gaming Mode it is in the library under **Non-Steam**.

## 4. Your Arcanum files

![Where the launcher looks: the Steam libraries on the internal disk and the memory card, and the folders of Heroic and Lutris](images/steamos-files.svg)

- **Steam copy.** Install Arcanum from your Steam library like any other game, on the internal disk or a memory card. You do not have to start it. Our launcher reads Steam's own list of
  libraries and finds it.
- **GOG copy.** Install it with Heroic or Lutris. The launcher looks into the folder Heroic has on its list and into folders called Arcanum in `~/Games`, `~/Games/Heroic` and `~/Games/gog`.
- **Elsewhere.** Press **Choose folder...** and pick the folder that holds `Arcanum.exe`.

Installed while our launcher was open? Press **Look again**. The first **Play** may take about half a minute, because the game prepares some data from your `Arcanum.exe`.

Without Arcanum the launcher asks what is true; with it the first page names the folder (the values are examples):

![The launcher without the game: three answers, and Look again for a copy from Steam](images/steamos-launcher-no-game.png)

![The launcher with the game: Play has the focus, and at the right stands the folder of the copy from Steam](images/steamos-launcher-ready.png)

## 5. Controls

- **Gamepad.** In Steam's controller settings choose a layout of the kind **Gamepad**. The game then shows an interface for it, and the lower edge of the screen names the buttons. In the launcher the
  cross goes through the lines, **A** chooses, **B** goes back, **LB** and **RB** (L1 and R1 on a Steam Deck) turn the pages.
- **Touch and trackpads** work as a mouse. A touch of the mouse or a key brings the original's interface back, the next press on the gamepad ours.
- **The launcher again**, for settings and updates: hold **View** (the button with two windows) while the game starts.
- **Text**, for the name of your hero or a save: Steam's keyboard opens with **Steam + X**.
- **Bug report**: **Ctrl+B**, which needs a keyboard: one that is attached, or Steam's own. You can also give Ctrl+B to a back button in Steam's controller settings.

## 6. Updates

The launcher asks GitHub once at every start whether a newer build is there. **Download it**, then **Restart now** exchanges the build in its folder; nothing has to be installed again and the
entry in Steam stays ([how it works and how to turn it off](alpha-build.md#6-updating)).

## Known limits

- Never started on a real device by us, neither in Desktop Mode nor in Gaming Mode.
- 64-bit x86 processors only. Devices with ARM processors do not work.
- The gamepad interface is new, and nobody has played the whole game with it.
- The HD pack is not offered for download. The game looks like the original without it.
- Steam's cloud does not keep the saves of this game.
- The entry in the Steam library has no pictures yet ([#7043](https://github.com/Simarglok/arcanum-steamwoven/issues/7043)).

## What to try

One of these is enough; every answer helps, also "it works". Please write it into [the form for players](https://github.com/Simarglok/arcanum-steamwoven/issues/new?template=player-report.yml), with the numbers of the checks.

1. **Start.** Does the launcher open, in Desktop Mode and in Gaming Mode?
2. **Your Arcanum.** Does the first page name the right folder by itself? Is it a Steam copy or a GOG copy, and with which program was it installed?
3. **Gamepad.** Can you go through all five pages of the launcher and start the game without touching the screen? Can you walk, talk, fight and open the inventory?
4. **Button signs.** Do the signs at the lower edge match the buttons of your device?
5. **Touch and trackpad.** Does one touch do one thing, in the launcher and in the game?
6. **Sound.** Music, voices and steps, from the speakers and from headphones. Does it crackle?
7. **Movies.** Do the movies before the main menu play with picture and sound?
8. **Sleep and waking.** Press the power button in the middle of play, wait a few minutes and wake the device. Do picture, sound and gamepad come back?
9. **Television.** In the dock: does the picture fill the screen, can the texts be read, does an outer gamepad work? What happens when you take the device out while playing?
10. **Memory card.** Arcanum on a card: is it found? Start once with the card taken out: the launcher should say that the folder is gone, and find it again when the card is back.
11. **Frame rate.** What does Steam's performance display show in the Crash Site and in Tarant? Is walking smooth?
12. **Battery and heat.** How much charge does an hour of play take? Is the fan loud?
13. **Save and load.** Save, quit from the menu, start again and load. Does Steam notice that the game has ended?
14. **Update.** When the launcher offers a newer build: does **Restart now** bring it, with the window in front and the gamepad working, and do your saves stay?

**For those who want to go deeper:** Steam as a Flatpak on another system; GOG with Lutris; **Look again** after installing Arcanum while the launcher is open; **Choose folder...** in Gaming Mode; the GOG installer with
`innoextract` in `~/.local/bin` and without it; an update while Arcanum lies on a memory card; **Open its page** (page Advanced) in Gaming Mode.

## What to send, and what not to post

The form asks for the device, the system, the build, what you did and what happened. Everything in it is **public**.

- **The short text.** Press Ctrl+B in the game and then **Copy short text**, and paste it into the form. It holds the build, the device, the screen, the drawing driver, the frame rate and the last errors. Texts in quotes and
  the names of personal folders are taken out. After **Send** the same text lies as `short.txt` in the report's folder, for the time you are back in Desktop Mode. Read it before you post it.
- **Please do not post anything else of the report's folder**, nor the folder itself: `screenshot.png`, `log.txt`, `report.md` and the save hold pictures and texts of the original game, which are not ours to publish. The same is true of
  your own screenshots and videos of the game: say in words what you saw.
- **You may post** a picture of our launcher or of an error message of the system, as long as no picture of the game is in it.
- Keep the folder (`~/.local/share/Arcanum Steamwoven Game/reports`). If we need more, we ask in the answer to your report.
- **The game does not start at all?** Start it in Konsole with `"$HOME/Games/Arcanum Steamwoven/Arcanum Steamwoven.x86_64"` and copy the last lines it prints. Take your user name out of them first.
