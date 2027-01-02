# The marks of a fight

ARC-GPAD-7072, [#7072](https://github.com/Simarglok/arcanum-steamwoven/issues/7072), epic [#7071](https://github.com/Simarglok/arcanum-steamwoven/issues/7071).
In the hero's turn the gamepad shows what the points reach, the way, the target and more. Each of these has several styles the player may choose from.

**Scope:** the model, the table of the styles, their motion, the place of the marks among the bodies of the world, the setting; reach 21 and the ways 6 (finishes a and c) and 24;
the target 25 to 29 and a spell on one creature 32 and 33 ([#7074](https://github.com/Simarglok/arcanum-steamwoven/issues/7074)); the order of the turns 36 and 37 and the points 38 and 39, each in both forms (ARC-GPAD-7076).
**Not ready:** another reach is drawn as 21 and another way as 6c; area and line of fire look as before
([#7073](https://github.com/Simarglok/arcanum-steamwoven/issues/7073), [#7075](https://github.com/Simarglok/arcanum-steamwoven/issues/7075));
a spell shows its marks only in the hero's turn of a round; no page chooses a style yet
([#7077](https://github.com/Simarglok/arcanum-steamwoven/issues/7077)). Without the gamepad nothing is drawn and nothing of the picture changes.

## The parts

| Part | What it does |
| --- | --- |
| `PadFightPicture` | The model: cells in reach with their cost and whether a blow is left, the way and where the points end, target, area, line of fire, order, points. Cells of the chart only: no game, no style, no place on the screen |
| `fight-marks.json`, `PadFightTable` | Every number and colour of every style, drawn or not. A style is read into a record of its own; a missing number is an error when the program reads the table |
| `FightMarksChoice` | The player's choice: a style for each element with its finish (`6c`), the motion, the ready set it began from |
| `PadFightTracks` | Since when each element is open, what changed, what fades |
| `PadReachMap`, `PadWayStyle` (`PadRoute`, `PadEscapement`) | What a style puts on the ground at a moment, without Godot |
| `PadFightTargets` (`PadFightFigure`, `PadFightPortrait`), `PadFightSpells` | What a style of the target and of a spell puts at a creature, without Godot. `PadFightFigure` is the creature as its own pixels have it: how far they reach from its foot; a man, a wolf and a giant are told apart by nothing else |
| `PadFightDrawer` | The one drawer, a `Node2D`. It gets the picture, the choice, the theme, the time and where the middle of a cell is. The fight uses it, a preview can too |
| `PadFightBodies`, `PadFightPaint`, `PadFightStamps` | The nodes among the bodies, their shaders (foil, second shadow, darkroom, tint) and the small pictures |
| `ViewerFightMarks` | The side of the client: which body a name of the picture means, where its nodes go, the picture or the blade a plate holds |
| `AreaDrawLayers`, `TerrainCanvas.GroundMarks` | The order of drawing of a view and the place of the marks in it |
| `ViewerPadTurn` | Makes the picture from the plan of the turn |
| `PadFightOrder`, `PadHudRound` | Who is in the order as the hero knows it; the styles and the phase of their motion |
| `PadOrderLook`, `PadPointsLook` | The order and the points as elements of the HUD, without Godot |
| `PadFaces`, `ViewerPadFaces` | The picture of a fighter |

## The table

The prototype of the epic is the working tool for the look. Its `fight-marks.js`, since then `tools/pad_prototype/scenes/fight/marks.js`, is turned into the table by `node tools/pad_kit/fight_marks.js SOURCE src/Arcanum.Presentation/Pad/fight-marks.json`;
nothing is written into the JSON by hand. A test holds the styles and sets of the table and those of the setting together. A unit is a pixel of the world at its usual zoom, a cell is 80 by 40, a time is in milliseconds.

So a number the prototype changes is one line here. In the code stand only the shapes' own geometry and the smoothness of an edge.

## How a slice adds a style

1. **Table.** The numbers are in the JSON already. Add a record with the fields the style is drawn by and one line in the constructor of `PadFightTable` that reads it. Colours are names of the theme, asked with `Colour(theme, name)`.
2. **What it shows.** A way is a class under `PadWayStyle`: `Stamps` gives small SVG pictures with place, turn and opacity, `Shade` a soft shadow under them; `Of` makes it and `Drawn` names it. A reach takes `PadReachMap` and a shader of its own beside
   `ReachLayer`. A new kind of element (target, area, line of fire) gets a layer of its own in `PadFightDrawer`; what stands above the bodies does not belong under `GroundMarks` and needs a second node.
3. **Motion.** `PadFightTracks` needs a track for a new element; `PadFightTrack.At` gives the phase from the `motion` of the style. Place, price and end never depend on the phase.
4. **Picture of the turn.** `ViewerPadTurn.Show` fills the field of `PadFightPicture`. Area and line are empty today.
5. **Test.** In `PadFightMarksTests`: the marks of a picture made by hand, at rest, opening and after a change, in both themes. Then the pictures of the stage `pad-turn` ([check](#check)).

## The order of the turns

It is a part of the HUD, above the world. Only the Steamwoven rules show it (`TurnOrderListHidden`).

| Style | What stands there |
| --- | --- |
| 36a, usual | A line of plates from the one who acts: his picture, his name ("Your turn" for the hero) and a line under it, no lamp. Behind him the others, each with number, small picture and name |
| 36b | The same; only the one who acts has a picture |
| 37b, usual of 37 | A board at the left: the one who acts above a rule on a lit ground, the others below it |
| 37a | The same; everybody has a picture |

- **At most four** stand there (`order.shown`), then "+N". A name is measured in the weight it is drawn with. Where the line of 36 cannot leave a cut name 165 units, one fighter less stands in it and is counted in "+N".
- The line has the whole room up to the plate of the fate points and stands in the middle of the screen where it can. The messages begin below the order.
- **Who is not seen** (`ViewerPadWorld.Sees`: he neither stands open on the screen nor is in the hero's own sight) is neither in the list nor in "+N". A companion always counts as seen, as the HUD shows his frame. While an unseen one acts the order stays as it was: the last one before him whom the hero sees keeps the turn. That is never the hero, who would be told that he may act. If the hero sees nobody, he stands there alone and without a turn.
- **Picture:** the portrait the game shows of the hero or a companion, else one made from the creature's own first standing frame, turned to the left whatever way it faces: the head of one that stands upright, nearly all of a low one.
  It is the original's frame with HD on as well, made once in a fight for the pixels it is drawn at.

## The points

| Style | What stands there |
| --- | --- |
| 38a, usual | Twenty places of 18 units as in the original |
| 38b | As many lamps as the hero has points in this turn, in larger sockets; a plan that takes more adds the missing ones in red |
| 39 | No lamps: what there is, the prices of the way and of the act below one another, and the rest in a lit window |

Above the lamps stand what the plan takes at the left ("Move 7 Strike 5") and the rest at the right ("4 points left", "2 points short"). Without a plan the left says "Action points", or "Your turn" where the order is hidden. In the turn of another the panel says who acts, or "Not your turn" where that has no room and the order tells it. Left is lit, planned is orange, missing is red, spent is dark; no lamp is struck through.

Nothing of the order and of the points reads the screen: no `BackBufferCopy` and no `hint_screen_texture`.

## The place in the picture

Ground, black masks, what lies under all, the low ring, lying bodies, shadows, **the marks**, then all that stands (figures, trees, walls), the lit second draw, the upper ring, roofs. So a tree, a wall, a figure and a roof
cover a mark. What lies on a creature (25, 27, 28) is a node of its own directly after the creature's item, so what stands before the creature covers the mark as well. The darkroom is one dark node right before that item and a mask for each
body in front of it, by that body's own alpha; over a faded wall, through which the dark is seen already, next to none (`MaskPart`). The signs of a spell lie over all that stands. After each submission of the canvas the nodes follow the pictures, in the same frame. A target wholly hidden behind something keeps
its ring over what hides it, as before; any other target with a style has no ring. Numbers and plates stay on the canvas of the gamepad, above the world. The marks are one child of the world's canvas that moves to its place when the number of items below it changes; no other item moves.

## Motion

- The first frame after a change is right in place, price and end. Only an accent takes time.
- **Full** has the accents of each style. **Calm** has one change of brightness when an element opens or closes. **Off** has none.
- A change sooner than 160 ms after the last one starts no new accent: the cursor is held.
- What closes fades, unless something else opens in the same moment.
- At rest no uniform is set and nothing is drawn anew.

## Blending with the ground

The prototype uses the blend modes of a browser. Godot has mix, add, subtract, multiply and premultiplied alpha, and a shader that reads the screen makes the engine copy it.

| Mode | How | Cost |
| --- | --- | --- |
| Laying a colour over, screen, multiply, add, and any chain of them | For a pixel `d` of the ground each is `d * m + a`, channel by channel, and so is a chain. A shader works out `m` and `a` of the whole chain; one box is drawn twice, first with `blend_mul` and the colour `m`, then with `blend_add` and the colour `a` | Two draws of the box, no copy of the screen. Reach 21 is drawn so |
| Overlay and soft-light (the worn finish b) | Not a straight line of `d`, so the ground has to be read. One `BackBufferCopy` with the rectangle of the marks, as a child of the drawer before all worn marks, and one shader with `hint_screen_texture` for all of them. Never one copy for each mark | One copy of a part of the screen a frame, and only while a worn mark is shown. Measured at 1920 x 1080 in a window of the owner's Mac, by the length of a frame with 600 copies less that with 300: 0.06 ms for a copy of the whole view, 0.04 ms for one of 400 x 250 (`ARC_PAD_TURN_COPY=1`). None of the styles 25 to 29, 32 and 33 makes one |

The darkroom has a limit: its dark is the multiplier of the table and no more, `overMarks` leaves the marks of the ground a part of their light, and the creature is lit by `brighter` once.

The worn picture is fixed to the world: its place comes from the world's coordinates of the point, not from the screen or the hero's cell.

## Target and spell

- The part of the body and the chance to hit stand in the plate alone; no style writes a word or a number.
- Help and harm differ by form: curls with a cross against a zigzag with a bolt (32), a hanging thread with crosses against a high arc with bolts (33). Colour comes on top.
- A creature without a usable picture (nothing opaque, or meant while nothing draws it) gets the blade, whatever is chosen, and `PadFightTargets.NoPicture` is the sentence a preview shows for it.
- While a spell is aimed the style of the target steps back by `underAction` of the table.
- A foe that falls loses the mark at once, without fading. A node that is not shown holds no picture.
- The other foe gets the style in the frame it is chosen, and the last one has its own pixels again in that frame.

## The setting

`fightMarks` in the launcher's line of the general settings, never in a save: `set` (`workshop`, `clockwork`, `watch`, `map`), `motion` (`full`, `calm`, `off`) and a style for `reach`, `way`, `target`, `area`, `spell`, `shot`, `order`
and `points`. A value that is missing or unknown is that of Workshop, the set the owner chose (2027-01-01). Nothing is written while all is as in Workshop.

## Check

`PadFightMarksTests`, `PadFightTargetsTests`, `AreaDrawLayersTests`, `FightMarksChoiceTests`. `./arcanum smoke pr --stages pad-turn` holds the real order of drawing and, in a window, that what stands covers a mark pixel by pixel;
`--env ARC_PAD_TURN_CAPTURE=PREFIX` saves the ways named in `ARC_PAD_TURN_WAYS` (`6c` alone without it) at rest and in the middle of their motion, in the theme of `ARC_PAD_THEME`. The same stage puts a man, a wolf and the creature with the largest picture on both sides of the hero, tries every style of the target and the spell on them and compares
pixels; with a capture it saves them too (`ARC_PAD_TURN_TARGETS=few`: the man alone; `ARC_PAD_TURN_SIZE`, `ARC_PAD_TURN_TEXT=150`). `pad-covered` holds the ring of a hidden target.
The order and the points: `PadHudRoundTests`, and in the same stage who stands in the order, that one who is not seen is not missed and that the accent of each style ends. The capture saves them as `order-STYLE-MOMENT`.
