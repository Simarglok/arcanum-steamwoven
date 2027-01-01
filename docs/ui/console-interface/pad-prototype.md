# The prototype for look and handling

Part of the [gamepad interface](README.md), [#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081). A page in the browser where styles and new elements of the gamepad's interface are tried, compared and
felt with a pad before they are built in the game. Owner, 2027-01-01: it stays, grows with the work and is the working tool for the look and the handling on consoles and handhelds. When a task starts here and who does what:
[workflow](../../workflow/pad-prototype.md). The earlier [grey prototype](prototype.md) of the whole interface is another page and stays as it is.

**Bounds.** It is a drawing board, no part of the game: nothing in `src/` reads it and no package holds it. Chances, prices and the ground of the fight are made up. It decides no rule.

## Opening it

```sh
./arcanum pad-prototype            # makes the page ready and prints its path
./arcanum pad-prototype --check    # the same, then the checks
```

Open the printed `tools/pad_prototype/index.html` by a double click, in Safari or Chrome. There is no server and no network. Without the command it opens too.

- **The pictures of the game** (frames, figures, portraits) are never in git. The command copies those that `sources.json` names from the image archive of the main checkout into the ignored `local/pad-prototype/art/` of its own
  checkout; `./arcanum tidy` takes them away again. Without them the page draws a simple scene of our own and says so above the list. `index.html?plain` shows that scene on purpose.
- **Plates, lamps and signs** are the files of the [kit](look.md) in `assets/pad-kit`, the font is that of `assets/fonts`. One thing is laid over them: the lamps of dark glass get the blue light the owner chose, until the kit has it
  ([#7084](https://github.com/Simarglok/arcanum-steamwoven/issues/7084)). Thin lines are drawn from the numbers of a scene, as in the game.
- **A choice is one line**, for example `#wood.full.21.6c.25.1a.33.35.36.38`: theme, motion, then a style for each element in the order of the list. It stands in the address and at the foot of the list. A line of another scene begins with its name:
  `#menu:glass.calm.2.4`. Lines of the rounds before this page mean the same as then, so a style keeps its number for good (one exception: since round 4 a bare 37 is 37b).

## The files

All in [`tools/pad_prototype`](../../../tools/pad_prototype):

| File | What it holds |
| --- | --- |
| `index.html` | The page, and the one list of scene files |
| `page.js` | The choice, the time line, mouse, keys and pad, for any scene |
| `prototype.js` | What scenes share: `PadPrototype.add`, the pictures, the parts of the kit that stretch |
| `scenes/fight/` | The fight: `marks.js` every number, `turn.js` the example turn, `draw.js` the drawing, `plain.js` our own pictures, `scene.js` what joins them to the page |
| `scenes/menu.js` | The menu of a target: the small example, one file |
| `pictures/`, `textures.py` | Two textures of our own and the script that draws them |
| `sources.json`, `prepare.py` | Which pictures of the game a scene needs, and the command |
| `check.mjs` | The checks |

**Numbers.** `marks.js` is the one table of the marks of a fight, with no logic in it; the game takes its names and values over. That both stay equal is held by a test once the game has its table ([#7083](https://github.com/Simarglok/arcanum-steamwoven/issues/7083)).

## Adding a style

Give it the next free number of the scene in the table of its element, with a `name` and, if it moves, `motion` with the times and an `accent` in words (the tip on the button). Draw it where the scene draws that element. The button, the line of choice
and the checks follow by themselves. In `scenes/menu.js` a third focus would be:

```js
focus: {
  1: { name: 'Frame of the kit', ... }, 2: { name: 'Lamp beside the row', ... },
  5: { name: 'Underline', motion: { change: 80, accent: 'the line grows from the left' }, width: 3 }      // 3 and 4 are styles of the rows
}
```

and in `paint`: `if (here && choice.focus === '5') { ... }`. `finishes: true` gives a style the finishes a, b and c of the scene's table `finishes`; `variants: { a, b }` with `usual: 'a'` gives it two forms; the line names only the one that is not usual.

## Adding an element

Four places of the same scene: a table with its styles in `numbers`; its name in `elements`, **at the end**, so that the old lines can be told apart; a style in every set; its span in `loop.focus`, where the example shows it. Then draw it.
A longer line makes the shorter ones of this scene unreadable: name the line of the owner's choice anew in the sets, in the checks and in the issue.

## Adding a scene

One file in `scenes/` (or a folder, when it grows), its `<script>` line in `index.html` after `prototype.js`, and one call. `scenes/menu.js` is the example to copy:

```js
PadPrototype.add({
  id: 'menu', title: 'Menu of a target',
  numbers: T,                                             // sets, a table for each element, loop: { length, parts, focus }
  elements: [['focus', 'Focus'], ['rows', 'Rows']],       // the order of the line of choice
  view: { w: 1920, h: 1080 },                             // the units of the mouse; 16:9
  pictures: { kit: ['panel', 'row', 'focus', 'lamp', 'lamp.off'] },   // also own: [...] of pictures/ and game: [...] of sources.json
  open(art) {                                             // art['wood.panel'], art['glass.lamp'], art.ground ...
    return {
      example(canvas, t, choice) { },                     // draws the example at any millisecond, with no memory of the last frame
      free: { repeat, help, start, update, frame, step, point, press, actions }      // the hands: see the file
    };
  }
});
```

- `actions` is the list of what keys and buttons do: `{ keys: ['x'], pad: 2, run }`, with `button: 'Text'` also a button of the page. The numbers of `pad` are those of the browser's standard pad (0 A, 1 B, 2 X, 3 Y, 4 LB, 5 RB, 6 LT, 7 RT, 8 View, 9 Menu, 10 and 11 the sticks pressed); the D-pad and the left stick always come as `step`.
- A scene with pictures of the game names them in `pictures.game` and in `sources.json` and has `plain()`, which gives a canvas of the same size for each, drawn by code.
- A nine-part of the kit is stretched by `PadPrototype.stretch`; its cuts stand in `prototype.js`.
- No `import` and no `fetch`: a page opened as a file may do neither.

## Checks

```sh
node tools/pad_prototype/check.mjs                                                   # all, about ten seconds
node tools/pad_prototype/check.mjs --only styles                                     # kit, styles, first, plates, choice or hands
node tools/pad_prototype/check.mjs --art --pictures FOLDER --at 7400 '#menu:wood.full.1.3'    # pictures of choices at moments; never into git
node tools/pad_prototype/check.mjs --pace                                            # frames a second, by hand on a quiet machine
```

They need Node 22 or later and Chrome or Edge, no package, and draw with the simple scene unless `--art` is given. The driver is that of the [grey prototype](prototype.md#tests). They run with the tooling tests, on GitHub too.

| Check | Holds |
| --- | --- |
| `kit` | The cuts the page repeats are those of `parts.json`; `sources.json` names the pictures the scenes ask for |
| `styles` | Every style with its finishes, in both themes and the three motions, over the example of every scene: no error, and no two styles of an element look the same |
| `first` | The fight: on the first frame after a move at least 70 % of a mark's pixels are there, nearly nothing of the old place is left, and price, chance and rest are right in 600 moves |
| `plates` | The fight: the plates of a way keep apart, and stand the same whether the example ran to a moment or was set there |
| `choice` | Every set and lines of older rounds come back the same from the address; a wrong line is refused; a line of another scene opens it |
| `hands` | Keys, a simulated pad, the mouse, 3,000 frames by chance |
| all | No error in the console and no call to the network |

Not held by them: how the motion feels, and a real pad. That is what the page is for.
