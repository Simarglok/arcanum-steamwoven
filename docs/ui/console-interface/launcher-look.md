# The launcher's look

ARC-UI-7047, [#7047](https://github.com/Simarglok/arcanum-steamwoven/issues/7047), epic [#3542](https://github.com/Simarglok/arcanum-steamwoven/issues/3542). The launcher gets the two themes of the
[gamepad interface](look.md) and is drawn from the same [kit of parts](look.md#the-kit-in-the-game). Owner, 2027-01-01: «И надо графику лаунчера тоже начать делать по тому же принципу тем и стиля»
("the launcher's graphics should be begun by the same principle of themes and style too"). This replaces the owner's word of 2026-12-30 that the launcher keeps its look. The main menu keeps its look.

**Scope:** the design, with scripts that draw the new parts and put the screens together, and [how it is built](#the-building). In the launcher since ARC-UI-6420: ground, tabs, lines, Play, panel, choices, prompts, question box, list of folders; since ARC-UI-7054 [the line Theme](#the-theme).
**Not ready:** progress, steps, stages and samples ([#7052](https://github.com/Simarglok/arcanum-steamwoven/issues/7052)), the lettering and the picture of the first page ([#7053](https://github.com/Simarglok/arcanum-steamwoven/issues/7053)).
The arrangement is that of today, [layout 2](launcher.md): this page moves nothing.

## The choice

Shown both versions of the first page and eight screens, in both themes, and asked whether the look is accepted and which first page it is to be, the owner answered on 2027-01-01: «B», and confirmed it in the task's own session the same day.

- **The look is accepted** in both themes, with the lettering of the name as shown.
- **The first page is version B, with a picture of our own** under and behind the list. Version A was the same page plain: the same places, only the ground of the theme under the list.

The composites are in `final/` of ARC-UI-7047 in the image archive, first `ARC-UI-7047-first-page-v3.png`.

## The elements and their parts

What `LauncherView`, `LauncherRow`, `LauncherAside` and `LauncherQuestionBox` draw today, and the part that draws it. Parts without a mark are those of [look.md](look.md#parts-for-every-element);
**new** ones are [below](#the-new-parts). Sizes are in units of a screen 1080 high, before the text is made larger.

| Element | States | Parts | Size |
| --- | --- | --- | --- |
| Ground of the window | one | `page` | the window |
| Picture of the first page | one | `picture`, **new** | to the panel's frame, 690 high |
| Title "Arcanum Steamwoven" | one; on a page below another its name stands there instead, in the ink of a heading | `title`, **new** | 648 × 66 |
| Page's tab | usual | none, `divider` between two | 150 and more × 64 |
| | chosen | `held`, heavy text | |
| | focus | `focus`, heavy text | |
| | under the mouse | `edge` | |
| | off while an installation runs | none, ink of what is off; the chosen one keeps `held` | |
| Signs at the ends of the tabs | shown, or its place kept free | `sign` | 42 high |
| Heading of the first page | one | none: 44 high, heavy, title ink | |
| Play | usual | `plate`, title ink | 914 × 120 |
| | focus | `focus` | |
| | under the mouse | `plate` and `held` | |
| Line | usual | `row`; over the picture `plate` | 914 × 76 and higher |
| | focus | `focus`, heavy text | |
| | its values or presses have the focus | `held` | |
| | under the mouse | `row` and `edge`; over the picture `plate` and `held` | |
| | refused | `grey`, over the picture `plate` with `grey`; off and in focus `focus.off` | |
| | something is wrong | as the state says, the value in red beside its words | |
| Value with its signs ‹ › | each sign only while that way leads somewhere | none: letters | |
| Panel of the details | one | `panel` on `ground` | 914 × 900 |
| Title, help, remark, count, what was said | usual, wrong (red) | none | 38, 28, 30 high |
| Fact beside Play | one | `rule` under it, **new** | |
| Choice | usual | `row` with `mark`, **new** | 834 × 72 and higher |
| | taken | `row` with `mark.on`, **new**; heavy text | |
| | focus, focus and taken | `focus` with `mark` or `mark.on`, heavy text | |
| | under the mouse | `row` and `edge` | |
| | cannot be used | `grey` with `mark`; in focus `focus.off` | |
| Press beside a line ("Open", "Change…") | as a choice | as a choice, without a mark | |
| Sample of a font | one | the sample as the game draws it, `edge` round it, 2 outside | 842 × 130 |
| Live sample of the strip | one | the three cut-outs as the game draws them; one `edge` round all three, 8 outside | the cut-outs keep their own pixels, so their size does not follow the window; in the middle of the 842 |
| Progress | `LauncherWork.Share` 0 to 1 | `holder` with ten `long` over `long.off`, half as large again, as the way to the next level in the game | 842 × 36 |
| | no end known (`Share` is null) | three lamps in a row are lit and go from left to right, one place in 0.4 s | |
| Step of an installation | done | none, the word "done" | 914 × 60 |
| | now | `held`, heavy text, the word "now" | |
| | to come | none, ink of what is off | |
| Stage of the copy from Steam | usual | `row` | 46 high |
| | now, now and wrong | `held`, heavy text; wrong in red | |
| Question box | one | `panel` on `ground`, with `page` under it, because the ground of glass lets a little through and would show the words below; over the page a shade of 73 % | 960 wide |
| Answer | usual, focus, under the mouse | as a line, text in the middle | 430 × 88 |
| List of folders | as the lines | as the lines | |
| Scroll bar | seen whenever there is more | `scroll`, `thumb` | 18 wide |
| Prompt | one; only with pad or keys | `prompt` with one `sign` for each button | 52 high |
| Way out for mouse and finger ("To Play") | usual | `plate` | 200 × 56 |
| | under the mouse | `plate` and `held` | |
| Name of the build | one | none | 24 high |

- **Under the mouse** is a state the gamepad does not have. It needs no part of its own: the frame `edge` of the bag is brighter than the line of a `row` and has no dark gap, so it is not taken for the focus. What is a `plate` already has such a frame, so it gets the amber ground `held` instead. Pressed looks as in focus, because a press takes the focus.
- **No state is told by colour alone**, as [look.md](look.md#parts-for-every-element) asks: the focus has its own frame and heavy text, what is refused has a weak frame on a darker ground and its reason in words, a choice that is taken has a lit bead in place of an empty ring.
- **Rows over the picture** are `plate`, which the kit already has for an entry that stands over the world. So the picture never lies behind letters.
- **Prompts, signs and the progress** grow with the text as a whole, ends too: the part is brought to that size from its master. A prompt stays 4 clear of the panel and of the edge of the window.
- **The font** is Alegreya, as in the gamepad interface, in place of the engine's own. At the same height it is narrower, so no text of the eight screens needs more lines than today. A row that needs fewer lines than today is lower, and what stands below moves up.

### The new parts

| Part | Stretch | Size in units | Why none of the kit fits |
| --- | --- | --- | --- |
| `mark`, `mark.on` | fixed | 24 × 24, with 3 for the shadow | The gamepad interface has no choice of one among several. The kit's lamps are upright tubes that count points |
| `rule` | three pieces, ends 24 | 6 high | `divider` is upright and its light comes from the left; laid on its side its light would be wrong |
| `title` | fixed, smaller where the tabs need the room | 648 × 66 | The name as a lettering of its own; the kit has no letters |
| `picture` | fixed, drawn as wide as the list's side | 996 × 690 | Only the first page has one |

They join the manifest `parts.json`, and the style has a file `launcher.json` ([as it is](../../../assets/pad-kit/style/launcher.json)) for the layer `launcher`, so it is built beside the other groups. `mark`, `mark.on` and `rule` are in the kit, `title` and `picture` join it with their slice.
A theme has to have them as it has every other part. Together they are 0.9 MB for wood and 1.0 MB for glass, most of it the picture.

**The lettering** is drawn for this project: capitals with thick and thin strokes, wedges for feet, a small spur at half height and a taller first letter, and below it two threads woven into each other, for the second half of the name.

**The picture** is a town whose chimneys give up threads of steam, which weave themselves into cloth in the sky, and an airship on its way through them. In wood it is laid in with pieces of other woods, in glass it is etched, with lit windows.
It stands on a brass line above the name of the build, reaches from the left edge of the window to the panel's frame, and grows with a wider window. A long list, or a large text, covers it from above; the town stays in sight longest.

## The theme

- **One setting** with the line Theme of the gamepad options ([#7029](https://github.com/Simarglok/arcanum-steamwoven/issues/7029)): a choice in the launcher is the choice in the game and the other way round. It lies in `arcanum.cfg` with the other gamepad options, from which the launcher already takes the size of the text and the margin.
- **Its place** is the page **Screen**, the last line: **Theme**, with *Brass and Wood* (the default), *Dark Glass* and *Auto*. The page says how the program looks on this screen; HD is about the game's pictures, Advanced about what few need.
  Its help: "The look of this launcher and of the game's gamepad pages. Auto is dark while this device is in dark mode."
- **It is a line like the others**, so nothing new is learned: left and right on the cross, the stick or the keys change it, A or Enter leads to its choices, mouse and finger press a choice directly. It is stored when it is made, as every choice.
- **It changes at once**, the launcher itself being the sample. It does not rest as the line Window does, because nothing but the picture changes; focus, page and scrolled lists stay.
- **Auto** follows the device by the [rules of look.md](look.md#the-setting-and-auto): ask in the next frame, ask again when the window gets the focus, take the callback back before the program quits. Where the system does not tell, the theme is wood and the help of Auto says "This device does not tell, so it is Brass and Wood."
- **How it is built:** the host stores the choice through the settings of the game (`LauncherHdSettings`), which the client follows once a frame (`PadKitFiles.Follow`), in the launcher as in the game; `LauncherKit` takes its theme from there, makes the other parts on its worker
  and the launcher changes when they are whole. Until then the old theme stays.
- **A first start** has no setting yet and is wood.
- **Without the kit** the launcher draws today's plain look: the same places, grey plates, the engine's font. A single part that is missing or broken leaves the plain drawing for that element only, and the log names it once. Without `title` the name stands there as text, without `picture` the page is plain. Play never waits for a picture. The line Theme stays, as it is the game's too; its help begins with "This build has only the plain look."

## The numbers of the rules

Measured by `launcher.py measure` on 106 layouts read from the launcher: its first page in four states, all pages, the pages below them, the list of folders, two installations and two questions, at 1920 × 1080 and 1280 × 800 with the text at 100, 125 (with the margin of a television) and 150 %.
For every text the value is the contrast that 99 of 100 pixels under it reach; the table gives the lowest of all screens. [Asked](rules.md#contrast): 4.5, for what is off 3.

| Text, at 100 / 125 / 150 % | Asked | Wood | Wood, picture | Glass | Glass, picture |
| --- | ---: | ---: | ---: | ---: | ---: |
| Answer | 4.5 | 6.9 / 6.7 / 6.7 |  | 5.2 / 5.2 / 5.2 |  |
| Name of the build | 4.5 | 7.6 / 8.2 / 7.7 | 7.7 / 8.2 / 7.7 | 7.6 / 7.6 / 7.6 | 7.6 / 7.6 / 7.6 |
| Choice | 4.5 | 6.8 / 6.9 / 6.8 |  | 5.2 / 5.2 / 5.2 |  |
| Count of the progress | 4.5 | 13.6 / 12.8 / 13.3 |  | 10.4 / 10.4 / 10.2 |  |
| Title of the details | 4.5 | 11.8 / 12.0 / 11.8 | 11.9 / 12.0 / 12.1 | 7.6 / 7.6 / 7.7 | 7.8 / 7.8 / 7.8 |
| Heading of the first page | 4.5 | 10.3 / 8.9 / 8.8 | 10.3 / 8.9 / 8.8 | 7.9 / 7.8 / 7.8 | 7.9 / 7.8 / 7.8 |
| Help | 4.5 | 11.8 / 11.8 / 11.8 | 13.3 / 12.7 / 12.3 | 10.3 / 10.2 / 10.3 | 10.3 / 10.4 / 10.3 |
| Way out | 4.5 | 14.4 / – / – |  | 11.0 / – / – |  |
| Line, its sign › | 4.5 | 7.1 / 6.1 / 6.3 | 7.1 / 6.1 / 6.3 | 5.1 / 5.2 / 5.2 | 5.1 / 5.2 / 5.2 |
| Line, name | 4.5 | 6.8 / 6.7 / 6.7 | 6.9 / 6.8 / 6.8 | 5.2 / 5.2 / 5.2 | 5.2 / 5.2 / 5.2 |
| Line, value | 4.5 | 6.2 / 6.1 / 6.2 | 6.8 / 6.7 / 6.8 | 5.2 / 5.2 / 5.2 | 5.2 / 5.2 / 5.2 |
| Fact, name | 4.5 | 7.7 / 7.7 / 7.7 | 7.7 / 7.7 / 7.7 | 7.4 / 7.4 / 7.4 | 7.4 / 7.4 / 7.4 |
| Play | 4.5 | 6.6 / 6.8 / 6.8 | 6.6 / 6.8 / 6.8 | 5.2 / 5.2 / 5.2 | 5.2 / 5.2 / 5.2 |
| Prompt | 4.5 | 14.7 / 14.5 / 14.5 | 14.7 / 14.6 / 14.6 | 10.9 / 10.7 / 10.7 | 10.9 / 10.7 / 10.7 |
| What a list of folders is for | 4.5 | 10.7 / 9.4 / 9.1 |  | 8.0 / 7.9 / 7.8 |  |
| Sign of a button | 4.5 | 5.1 / 5.1 / 5.1 | 5.1 / 5.1 / 5.1 | 8.8 / 9.0 / 9.0 | 8.8 / 9.0 / 9.0 |
| Stage | 4.5 | 9.5 / 9.6 / 9.6 |  | 6.6 / 6.5 / 6.6 |  |
| Step to come | 3 | 3.9 / 4.2 / 4.1 |  | 4.8 / 4.8 / 4.8 |  |
| Step, name | 4.5 | 8.6 / 8.8 / 8.6 |  | 7.5 / 7.5 / 7.5 |  |
| Step, word | 4.5 | 6.1 / 6.1 / 6.2 |  | 6.6 / 6.5 / 6.6 |  |
| Page's tab, off | 3 | 4.0 / 3.9 / 4.0 |  | 4.3 / 4.2 / 4.2 |  |
| Page's tab | 4.5 | 9.2 / 9.4 / 9.2 | 9.2 / 9.6 / 9.2 | 7.4 / 7.5 / 7.4 | 7.5 / 7.5 / 7.5 |
| Question, its text | 4.5 | 13.1 / 12.3 / 12.2 |  | 10.4 / 10.4 / 10.3 |  |
| Title of the question, name of a page below | 4.5 | 10.0 / 9.8 / 9.5 |  | 7.2 / 7.2 / 7.2 |  |
| Fact, value | 4.5 | 12.0 / 12.2 / 12.1 | 12.0 / 12.2 / 12.1 | 10.3 / 10.3 / 10.3 | 10.3 / 10.3 / 10.3 |
| Where the list is | 4.5 | 6.9 / 6.0 / 6.1 |  | 7.5 / 7.5 / 7.6 |  |
| Whole path | 4.5 | 13.8 / 13.5 / 12.9 |  | 10.2 / 10.4 / 10.4 |  |

A line or a choice that is refused, in focus or not, has no screen among these; it is measured with the kit: 5.1 and 3.5 in wood, 4.9 and 4.6 in glass ([contrast](look.md#contrast)).

| | Measured | Asked by [rules.md](rules.md) |
| --- | --- | --- |
| Smallest text at 1920 × 1080, text 100 / 125 / 150 % | 22.2 / 23.8 / 24.0 px: the letters on the signs, at 150 % the name of the build | 22 |
| Smallest text at 1280 × 800, text 100 / 125 / 150 % | 16.4 / 17.7 / 18.0 px | 9 |
| Lines, values, choices, tabs | 30 / 37.5 / 45 units | 22 |
| Help | 28 / 35 / 42 units | 26 |
| Titles | 38 / 47.5 / 57 units | 34 |
| Smallest side of a target | tab 64, line 76, choice 72, answer 88, Play 120, way out 56 units | 48 |
| Texts cut | 0 | 0 |

- The smallest target is the button "To Play" that only mouse and finger have. Tabs are 64 high, not the 88 that are wanted for a finger, as [before](launcher.md#measured); they are no smaller than today.
- The name is a picture, not a text that has to be read: the system's window has the same words. It is drawn smaller only where the tabs need the room (at 1280 × 800 with larger text, to 0.76).
- The sample of a font was measured with the text at 100 % only, and no screen here has the live sample of the strip. What stands below a sample with larger text is held by the self-test of [#7052](https://github.com/Simarglok/arcanum-steamwoven/issues/7052).
- No text of these layouts is cut and none stands over another. A single word longer than its place ("setup_arcanum_….exe" at 150 % in 1280 × 800) is parted, as today.

## Making it

The scripts stand beside those of the kit in [`tools/pad_kit`](../../../tools/pad_kit) and need Python with Pillow (with Raqm), NumPy and SciPy:

| File | What it does |
| --- | --- |
| [`launcher_parts.py`](../../../tools/pad_kit/launcher_parts.py) | `python launcher_parts.py OUT`, after `parts.py OUT`: the lettering and the picture in both themes; the other new parts are made by `parts.py` |
| [`launcher_picture.py`](../../../tools/pad_kit/launcher_picture.py) | The picture of the first page; the script above calls it |
| [`launcher.py`](../../../tools/pad_kit/launcher.py) | `compose` puts a screen together, `states` draws every state, `measure` gives the tables above and fails when a number is too low, `read` makes a layout from a dump |
| [`launcher/`](../../../tools/pad_kit/launcher) | The eight screens as layouts: what stands where, without a part or a colour |

```sh
cd tools/pad_kit
python parts.py /tmp/parts && python launcher_parts.py /tmp/parts
python launcher.py compose launcher/ready.json wood /tmp/parts /tmp/ready.png --picture
python launcher.py measure /tmp/parts launcher/*.json
```

**Where the places come from.** They are read from the running launcher, not copied from a picture: a local change of its self-test wrote the boxes and texts of all its controls beside each screenshot. That change is not in the repository. Folders, dates and builds are examples.

**Source and licence.** The new parts, the letters and the picture are drawn by these scripts from numbers: polygons, curves, seeded noise, one light from the upper left and the brass of the kit. No picture, font or image generator was used, and nothing was taken from the original game or from the app icon.
Scripts and parts are the project's own work under its MIT licence and may lie in the repository. The [pictures for a Steam library](https://github.com/Simarglok/arcanum-steamwoven/issues/7042) can take the lettering and the town from here, so that they and the launcher are one family.
The composites lie in the local image archive under ARC-UI-7047; the sample of a font in them shows the game's own letters.

## The building

[#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420) is too big for one PR, so it is the first of four:

| Issue | What it builds | Waits for | Its files |
| --- | --- | --- | --- |
| [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420) | Ground, tabs, lines, Play, panel, choices, prompts, question box, list of folders; the plain look where the kit is missing | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | `LauncherLook`, `LauncherRow`, `LauncherView`, `LauncherQuestionBox`; in `assets/pad-kit` `style/launcher.json` and the parts `mark`, `mark.on`, `rule` |
| [#7052](https://github.com/Simarglok/arcanum-steamwoven/issues/7052) | Progress, steps, stages, samples | [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420) | `LauncherAside`, `LauncherFontSample`, `LauncherStripSample`, a file for the progress, the steps in `LauncherRow` |
| [#7053](https://github.com/Simarglok/arcanum-steamwoven/issues/7053) | The lettering and the picture of the first page | [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420) | A file of its own, two lines in `LauncherView` |
| [#7054](https://github.com/Simarglok/arcanum-steamwoven/issues/7054) | The line Theme | [#6420](https://github.com/Simarglok/arcanum-steamwoven/issues/6420), [#7029](https://github.com/Simarglok/arcanum-steamwoven/issues/7029) | The line in `LauncherModelSettings`, its choice in `LauncherPanelModel` and `LauncherHdSettings`, the theme of `LauncherKit` |

**How a part gets to the engine's controls.** The launcher is made of them, not of the canvas of the gamepad pages. `LauncherLook.Box` gives a flat style box; `LauncherLook.Part` gives the parts of a kind and state as a style box of the project's own, `LauncherPartBox`. It lays one or more parts over the place with
`PadPartPieces`, as the canvas does, which a `StyleBoxTexture` could not: it holds one picture and puts its edges on broken pixels. So places, focus, touch and scrolling stay as they are. `PadKit` answers which parts a state has, and the same code brings the masters to size (`LauncherKit`, on a worker that begins before the launcher is built).

- **A state the kit cannot draw** is drawn flat, with its own colours, for that element alone; the log names the part once.
- **The names of the pages, rows and prompts** keep the sizes of today. A letter on a sign is as large as its disc has room for, so it grows less than the text: 22 units and more at every size.
- **The self-test** (`TerrainViewerLauncherKitTest.cs`) holds the table above in both themes, the contrast of the texts and of the frame of the focus on the drawn picture, and the launcher without the kit and without the picture or the row in `parts.json` of each single part. `ARC_LAUNCHER_PROBE=kit` runs it alone, `ARC_LAUNCHER_PROBE=shots` with `ARC_LAUNCHER_SCREEN_SHOTS=DIR` only saves the pictures of the pages. `TerrainViewerLauncherThemeTest.cs` holds the line Theme, with the settings file (`ARC_LAUNCHER_PROBE=theme`).
