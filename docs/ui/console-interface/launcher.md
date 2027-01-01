# The launcher: three grey layouts

Part of the [gamepad interface concept](README.md), [#6736](https://github.com/Simarglok/arcanum-steamwoven/issues/6736), 2026-12-30. **Layout 2 is the launcher now** ([as built](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)), all its pages included ([the build](#the-build)). "Today" on this page is the launcher before it. The layouts are grey boxes and text with example folders and dates; colours and pictures come later ([#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420), after [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629)).

**Decision: layout 2, list and details.** The owner, 2026-12-30, shown the three first pages and three states of layout 2 and asked whether to take it and begin to build it, without new graphics for now: «да, берём список и подробности, начинай строить» ("yes, we take the list and the details, begin to build"),
relayed by the coordinator. Layouts 1 and 3 stay here as what was compared.

| Layout | In one sentence |
| --- | --- |
| 1. Rows | The launcher of today put in order: the panel in the middle, pages, rows of buttons, one or two lines of help, Play at the bottom of every page |
| 2. List and details | A list of lines at the left; at the right everything about the line in focus: words, choices, sample |
| 3. Rail and tiles | Play and the pages stand in a rail at the left on every page; each setting is a large tile |

All three are one page to open in a browser, with no network: [launcher-layouts.html](launcher/launcher-layouts.html) (on GitHub it is shown as text; download it first). The bar above the layout chooses layout, state, size of the text and window.

| Input | Does |
| --- | --- |
| Arrows, Enter, Esc, Q and E; the pad's cross or left stick, A, B, LB and RB; mouse; finger | What they do in the launcher |
| 1, 2, 3, or Y on the pad | The layout |
| Comma and full stop, or X on the pad (next only) | The state |
| T, W, D | Text 100, 125, 150 %; 1920 x 1080 or 1280 x 800; the device in hand, whose signs and keys are named |
| L | The row of a later task, to see that it has a place |
| C, M | The bar away; the measurement of every screen |

## The same in all three

- **The first page holds Play and what needs the player**: one sentence with one button for each. What is in order has no line. With a game that can start, the focus is on Play and one A starts it; else it is on what is missing.
- **Five pages, LB and RB:** Play, Screen, HD, Game, Advanced. Screen stands second, before HD and Game, because the line Window was the first thing the owner needed on Windows: one RB, and the focus is on it.
- **The first run is short.** Game found: Play has the focus, above or beside it stand the folder, the rules and the offer of the HD. No game: three sentences ("The game is installed on this device", "I have the installer from GOG", "I own the game on Steam"), each with its way.
- **An installation has the screen to itself:** what is done, the bar with numbers, the steps, what becomes of the game, and Cancel with what it leaves behind. The other pages wait. Only the download of a build leaves Play usable, as today; Play then stops the download.
- **Cancel asks first**, in every installation: "Stop the installation? The HD you have stays." with the focus on "Go on". A press counts only when it began 250 ms after the screen or the box came, so two quick presses of the A that began an installation cannot end it.
- **Help is one or two lines about the thing in focus** and replaces the seven lines of today.
- **B leads to Play** from every page ("To Play") and from there to Quit, which it does not press. From a page below another (HD effects, HD fonts, Steam, the list of folders) it leads first to whoever opened it ("To HD", "To Game"). It never loses a choice, because every choice is saved at once. Reset asks first.
- **The prompts say what a button does now:** "A Play", "A Install it", "A Change", "A Open". One that does nothing is not shown: no LB on the first page, no RB on the last, no A on a choice that is taken already. They stand at the bottom right in the order of [rules](rules.md#prompts), for the device in hand only; with a mouse or a finger there are none.
- **Help names a key only while mouse or keys are in hand** (H, F11, Shift, Alt+F4, W). The pad has no way of its own to the original look (H), so with it that sentence is left out. This screen at a start is opened by Shift, and with the pad by View ([#6737](https://github.com/Simarglok/arcanum-steamwoven/issues/6737)); View is named beside Shift too, since it is no key.
- What does not fit scrolls, with a bar that is always seen; the line in focus is always whole in view. The name of the build moves to the bottom left.
- One arrangement serves mouse, finger, keys and pad. The folder list of the pad ([#6707](https://github.com/Simarglok/arcanum-steamwoven/issues/6707)) becomes a page like the others; mouse, keys and finger still get the system's window.

## Changing a value in layout 2

- Left and right change the value of the line in focus at once, as in the game's own options with the pad ([menus](../../input/controller-schemes.md#menus-saves-and-questions-arc-gpad-6598)): it stops at the ends, and held it goes on with the repeat of the lists (the coordinator, 2026-12-30; first it changed once). The signs ‹ › stand at the value of this line alone, each only while that way leads somewhere.
- A leads to the choices at the right, for a long list or the explanation of each; B leads back to the line. Mouse and finger press a choice directly.
- "Custom" of HD source opens the list of folders, so left and right pass it over; it is taken with A.
- The window itself changes with Play or after a short rest on a value, so passing over "Fullscreen (Windowed)" does not switch it twice. How long the rest is, the build decides on the device.

This keeps to [rules](rules.md): one press for one step, no hold, A for the main thing, B back. They do not name left and right for values; the game's options do.

## Compared

Presses are counted from Play with the pad, by the page itself, which tries every way.

| | 1. Rows | 2. List and details | 3. Rail and tiles |
| --- | --- | --- | --- |
| Start the game | 1 | 1 | 1 |
| Reach the line Window | 1 | 1 | 1 |
| Change Window from fullscreen to a window | 4 | **3** | 5 |
| Turn HD off | 4 | **3** | **3** |
| Seen without a press | all short choices of the page | the values of the page, the choices of one line; on the first page what Play starts | the values of the page, the state of each page |
| Play in sight | on every page | on the first page, B from the others | on every page |
| Page HD with text at 150 % in 1280 x 800 | scrolls | fits | scrolls |
| Room for a long explanation or a sample | two lines, a narrow box | **half of the screen** | two lines, a strip |
| Target for a finger | 64 px | 76 px, choices 72 px | **132 px** |
| New parts to build | the fewest: the rows of today, two more pages, the line of help | list, panel of details | rail, tiles, box with choices |

**Recommended was layout 2**, also by the coordinator of the gamepad interface. It is the arrangement of that interface's pages (tabs on LB and RB, a list, details in a fixed panel), so the launcher and the game are learned once, and it needs the fewest presses. The balance options ([#6064](https://github.com/Simarglok/arcanum-steamwoven/issues/6064))
will need a name, an explanation, a range and a default for each line, which only this one has room for, and the effects and fonts of the HD have their sample beside the choice. Its price: Play is not in sight on the other pages. Layout 1 is the cheap way; layout 3 is the best for a finger and shows Play everywhere.

## Inventory

Every part of the launcher on `main` at e833868f8 and its place. The place is the same in the three layouts; only its shape differs (row, line, tile).

| Today | Place |
| --- | --- |
| Play, Quit | First page; in layouts 1 and 3 on every page |
| Reset settings | Advanced, asks first |
| Why the screen opened: first run, folder gone, installation changed, new build | The heading and the sentences of the first page. "Installation changed" is a sentence there with "Another folder…", as on the first run |
| "Opened on request", "Shown at every start" | **Dropped** from the screen: the player did it |
| State of the settings file: "read", "none stored yet" | **Dropped**: in order |
| The settings file is damaged, a newer build's, or cannot be read | A sentence on the first page; for a newer build's and an unreadable one with "Reset…" |
| Game folder and its check in words | Game, "Game folder": the path in the line, the check in its help. A folder that cannot be opened: a sentence on the first page that names what is missing |
| Buttons for the other folders found | Game, "Also found", one line each |
| Choose folder… | Game, "Game folder"; on the first page when the game is missing |
| Install from GOG installer… | Game, "GOG installer"; on the first page when the game is missing. innoextract missing: a sentence with how to get it |
| Install from Steam…: guide, console, command, remark, stages, status, target, import, other place | The page "Install from Steam" below Game, in four steps and a line "If nothing happens" |
| Cancel unpacking, Cancel copying, Cancel | Cancel of the installation's own screen, which asks first |
| Rules | Game; on the first run also a sentence on the first page |
| Window | Screen, first line |
| Monitor (with two or more) | Screen |
| World zoom (HD On) | Screen; without HD the line stays and says that it needs HD |
| Screen: Full width, Original 4:3 (HD On) | Screen, renamed "Picture shape", since the page has the name Screen. With the pad in hand its help says that the game then always fills the window |
| HD Off, On | HD |
| HD pack Auto, Game, Custom, and the note on what the next start reads | HD, "HD source"; the note is its help. Custom asks for the folder, as today |
| Install from archive…, Install HD of DATE, the date, progress, Cancel | HD, "Installed HD"; a newer HD is a sentence on the first page; the progress is the installation's own screen. The archive may hold the HD as PNG or in the smaller [version 2](../../formats/hd-pack.md#version-2-the-form-for-other-devices) (WebP, one file for repeated pictures); a launcher from before version 2 says "This archive was made for another version of the game. Nothing was changed." and keeps the installed HD |
| HD archives: folder, what was found, Choose folder… or Change…, Forget | HD, "HD archives". What is only in the cloud, not whole or for another build is named in this line |
| The installed HD does not fit this build; the last HD install was cut off (both found when the screen opens) | A sentence on the first page with "Install HD…" |
| How an HD install ended | The help of the line after it; a failure is a sentence on the first page |
| Tab HD effects: nine rows, sample, Back to defaults | The page "HD effects" below HD; since ARC-UI-6780 also "Animation" and the strengths of the liquid, the boiling, the lamps and the line, and the sample goes through a gain of experience and emptying columns in 11.6 s |
| Tab HD fonts: nine rows with samples, Back to defaults | The page "HD fonts" below HD |
| Show this screen at every start | Advanced, "Show this screen: When needed, At every start" |
| Skip the three start-up movies | Game, "Start-up movies: Play, Skip" |
| Hold Cmd+Q (Alt+F4) to quit | Advanced, "Hold to quit" |
| Look for a new build at every start | Advanced, "Look for new builds" |
| Separate rendering thread, and "not applied" with Metal on a Mac or with OpenGL | Advanced, "Drawing thread: Safe, Separate"; the reason in its help |
| Debug mode | Advanced |
| New build: offer, download, Cancel, Restart now, Try again | A sentence with one button on the first page; the download has the installation's screen |
| "This is the newest build." | Advanced, "This build" |
| Open its page | Advanced, "This build", always there; the button of the sentence when the build cannot update itself |
| Why an update failed, "The game was updated…" | A sentence on the first page; the second goes with the next start |
| Preparing the game data (first Play) | The installation's own screen; the game starts by itself after it |
| Notices: wait, unpacked, copied, reset, not written | The help line; a failure is a sentence on the first page |
| The help text of seven lines | Cut up: each sentence is the help of its line |
| Which build runs, which HD, rules, window and folder a start takes | Layout 2: plain lines beside Play; layouts 1 and 3: the help of Play |
| Tooltips of Window, Screen, Monitor | The help of the choice in focus, so pad and finger get them too |
| List of folders for the pad: place, remark, Up, Use this folder, new folder, rows, Cancel | A page like the others; B leaves it from its top |
| Name of the build | Bottom left |
| Title "Arcanum Steamwoven" | Top right in layouts 1 and 2; layout 3 has none |
| Line of prompts, tabs | The prompts at the bottom right, the pages above |

**What the build changed below the screen** ([#6743](https://github.com/Simarglok/arcanum-steamwoven/issues/6743)): before it the folder, the rules, the monitor, "show at start", the movies, the thread, "hold to quit" and debug mode were stored by Play; now every choice is stored when it is made. The folder is the one exception: Play confirms it.
Reset keeps the stored game folder too: before, it wrote the defaults without it, so Reset and then Quit made the next start a first run.

**World zoom stays.** The owner's «убери масштаб» of 2026-12-25 was about `uiScale`, a size of the interface that was stored and never used; it is gone since [#5789](https://github.com/Simarglok/arcanum-steamwoven/issues/5789). World zoom is another setting, the owner's own choice of 2026-11-20
([#2937](https://github.com/Simarglok/arcanum-steamwoven/issues/2937), option C). Whether it is still wanted in the launcher is a question of its own for the owner.

## Shared with the gamepad interface, and what waits

| Part of the gamepad interface | Use in the launcher |
| --- | --- |
| Sizes, contrast, focus and prompts of [rules](rules.md) | As they are |
| The signs of the pad in hand (`ControllerGlyphs`, which `PromptStrip` draws too) | As they are, in `LauncherPrompts` |
| The behaviour of list and focus (`PadList`, `PadFocus`): a focus that is never lost, rows with a second text at the right | The same behaviour; whether the code can be shared is for the build to decide, since the launcher is made of the engine's own controls and must also serve mouse and keys |
| The question with two answers (`PadQuestionPage`) | The shape for "Stop the installation?" and "Reset the settings?" |
| Left and right change a value (the options of the game) | The same in layout 2 |
| Two quick presses are one | As it is; the launcher's own rule of one second after an install began ([#6724](https://github.com/Simarglok/arcanum-steamwoven/issues/6724)) stays |

| Waits for | Its place |
| --- | --- |
| [#6627](https://github.com/Simarglok/arcanum-steamwoven/issues/6627), size of the text and margin for a television | Connected: no line here, the launcher takes both from the options of the game (Pad Text, Pad Margin), for every device |
| [#6064](https://github.com/Simarglok/arcanum-steamwoven/issues/6064), balance options | A line on Game that opens a page made from the list of options (key L) |
| [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629), the finished pictures, then [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420) | The look of whichever layout is chosen |

## The build

Three parts and one task beside them, in this order; after each the launcher on `main` is whole.

| Issue | What it brings |
| --- | --- |
| [#6737](https://github.com/Simarglok/arcanum-steamwoven/issues/6737) | View held at a start opens the launcher, as Shift does. **Done** |
| [#6743](https://github.com/Simarglok/arcanum-steamwoven/issues/6743) | Pages, lines, sentences and prompts as a model without Godot. In the screen of today: Cancel asks, choices are kept at once, Reset keeps the game folder. **Done**: `src/Arcanum.Presentation/Launcher` |
| [#6744](https://github.com/Simarglok/arcanum-steamwoven/issues/6744) | The new screen in place of the old one: the five pages and the screen of an installation; the pages below kept their content. **Done**: `LauncherView`. A value of the window rests 0.8 s before it changes; right on a line without values leads to its presses |
| [#6745](https://github.com/Simarglok/arcanum-steamwoven/issues/6745) | HD effects, HD fonts, the steps for Steam and the list of folders in the new form. **Done**: `LauncherAside` holds what stays in sight above the details; the signs of LB and RB beside the pages, short paths in the lines, and the size of the text and the margin on every page |

Their [look](launcher-look.md) is that of the gamepad interface since [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420); three more slices follow. The [inventory](#inventory) is the check list of all three parts.

## Measured

By the page itself (key M) in Chrome on macOS on 2026-12-30: 21 states, two of them also with HD Off, for each layout at 1920 x 1080 and 1280 x 800 with text at 100, 125 and 150 %, 414 screens in all; the row of a later task was shown on Game.
Sizes are in units of a height of 1080 and count a text from a tall letter to a hanging one, as [rules](rules.md#text) do.

| | Layouts 1, 2, 3 | Rule |
| --- | --- | --- |
| Smallest text (prompts, names on tiles) | 24.1 px | 18; prompts 22 |
| Labels, values | 29.7 px | 22 |
| Help | 27.8 px | 26 |
| Titles | 37.1 px and more | 34 |
| Lowest contrast | 4.8, 4.8 and 4.5 : 1 | 4.5 : 1 |
| Smallest target | 64 px | 48 |
| Text cut, over the edge or beside its box; targets over each other; focus out of view | 0 | 0 |
| Controls the cross does not reach | 0 | 0 |

- In the 1280 x 800 window everything is 0.74 times as large, so the smallest text is 17.9 px there; the floor for that size is 9.
- The 88 px wanted for a finger on tabs and answers is met by Play and by the tiles of layout 3, not by tabs (64) and rows.
- A television's margin (96 px at the sides) was not drawn. A real pad, the handheld and a finger were not tried with this page.
