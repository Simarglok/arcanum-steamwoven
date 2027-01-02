# Rules with numbers for the gamepad interface

Part of the [gamepad interface concept](README.md), [#6418](https://github.com/Simarglok/arcanum-steamwoven/issues/6418), 2026-12-27. In each section **Sources say** comes
first and **We propose** [O] second; the proposals are for the layouts ([#6419](https://github.com/Simarglok/arcanum-steamwoven/issues/6419)) and are tried on the handheld before they bind.

The Xbox pages were read at their living address docs.xbox.com; the copies on learn.microsoft.com call themselves an archive. The numbers used here are the same in both.
XAG is the Xbox Accessibility Guideline: advice, not a condition of release. The handheld page is the test list of Microsoft's handheld programme.

## Text

**Sources say**

| Source | Number |
| --- | --- |
| [Handheld programme](https://docs.xbox.com/build/gdk-and-engines/handheld/handheld-guidelines-and-testcases.md) [R] | At 1920 × 1080 never below **14 px**, **18 px** or more recommended; legible from 12 inches (30 cm) |
| [Steam Deck](https://partner.steamgames.com/doc/steamdeck/compat) [R] | At 1280 × 800 never below 9 px |
| [XAG 101](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-101-text-display.md) [R] | At 1080p: console 26 px, PC 18 px. Text can grow to 200 %. Lines of at most 80 characters, line spacing 1.5 or more, paragraphs 2 × that |
| The same page, mobile and streaming [R] | 18 px for each 100 dots per inch |

**What it means on 7 inches** [O]: the screen has about 315 dots per inch. 14 px are 1.1 mm, 18 px 1.5 mm, 24 px 1.9 mm, 26 px 2.1 mm, 28 px 2.3 mm. The mobile rule would ask for about
57 px, for which our screens have no room.

**We propose** [O]

| Text | Size at 1920 × 1080 |
| --- | --- |
| Nothing the player has to read is smaller than | 18 px |
| Labels, numbers, prompts | 22 px |
| Dialogue, books, log, descriptions | 26 px; 24 px is the floor |
| Titles of screens | 34 px |
| Setting for text size | 100, 125 and 150 %; the page scrolls and nothing is cut. 200 % is the aim of XAG 101; which screens can carry it, the layouts show |

- The size is the height from the top of a tall letter to the bottom of a hanging one, as XAG 101 measures it, not the number in a font's name.
- On another resolution the size follows the height of the screen: `size × height / 1080`, never under the floor of the Steam Deck's rule.
- A television is read from further away: the 26 px of XAG 101 become the floor for labels too. The game does not force it: Pad Text at 125 % makes labels 27.5 px ([how it is built](../../input/controller-schemes.md#the-size-of-the-text-and-the-margin-arc-gpad-6627)).
- **Our windows today:** at 1920 × 1080 the original's composition is drawn 1.8 times as large ([SWI-LAY-1, SWI-ORG-1](../steamwoven-interface-trd.md)). Its usual font Flare12 then has a nominal size of 21.6 px, Garmond9 of the newspapers 16.2 px, and the small
  print of the telegram form, Garmond6, 10.8 px. This is calculated, not measured on the device. So a kept window passes the floor of 18 with its usual font, not the 24 for reading; the newspaper passes 14 but not 18, the telegram's small print neither ([sizes at 1280 × 800](../../input/handheld-ui-scale.md)).

## Contrast

**Sources say** ([XAG 102](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-102-contrast.md) [R]): text and important signs 4.5 : 1 against the background; large text (52 px on a console at 1080p) and switched-off elements 3 : 1;
a high-contrast mode 7 : 1; colour never the only sign.

**We propose** [O]: 4.5 : 1 for everything that is read, measured at the lightest and the darkest place of the background; 7 : 1 for dialogue and books. Text over the world always lies on a plate. A broken item, a price
that cannot be paid, a point that will be spent: each has a sign or a word beside its colour.

## Safe area

**Sources say** ([Xbox screen areas](https://docs.xbox.com/build/core-features/graphics/overviews/screen-areas.md) [R]): text and controls stay 96 px from the left and right edge and 40 px from the top and bottom at 1920 × 1080, which is about the inner 90 %. The page gives this
rectangle as 1720 × 1000 as well; 96 px on both sides leave 1728.

**We propose** [O]: these edges are the default when the picture goes to a television, with a setting for the margin. On the handheld's own screen nothing is hidden, so 32 px on every side are enough. The world is always drawn to the edge.
The original's strips lie at the very top and bottom, outside this area, one more reason not to use them for the pad.

## Wheels

**Sources say**

- [A study of 1993](https://www.billbuxton.com/MMExpert.html) [R]: below 10 % errors with up to **8 entries on 2 levels**; with 8 or more and deeper it fails even experts. The main directions are fastest and safest. It was made with pen and mouse, not with a pad and not in a game.
- [Steam Input](https://partner.steamgames.com/doc/features/steam_controller/radial_menus) [R]: up to 20 entries can be set, which is a limit and not advice; an entry in the centre can stand for "never mind".
- Games: one level is liked, tiers are not (Pillars, Dragon Age, Baldur's Gate 3, [references](references.md)).

**We propose** [O]: at most 8 entries and one level. The centre means nothing and leaving it there closes the wheel without effect. Up, right, down and left hold what is used most. Every wheel can also be used with single presses of the D-pad.
An entry never changes its place by itself. A set of more than 8 becomes a page with a list, not a second ring: 16 colleges of 5 spells, 8 disciplines, 12 fates.

## Focus

**Sources say**

- [XAG 113](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-113-ui-focus-handling.md) [R]: always visible, never off the screen, better by several signs at once (frame, fill, weight of the text); an open box takes the focus and does not let it out.
- [XAG 112](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-112-ui-navigation.md) [R]: the order can be foreseen and is the same on every screen. A list in one direction goes round at its end, a grid does not. Large sets (log, bag) need a second way in, such as a filter. A map that is zoomed needs another way than scrolling, for example a list of places.
- [XAG 114](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-114-ui-context.md) [R]: players always know which screen they are on; labels stand beside what they name.

**We propose** [O]

- Two signs at least: a frame of 4 px and a fill or a heavier text. The frame has 3 : 1 against what lies under it.
- Focus moves on the press, not on the release. Held, it repeats after 400 ms every 100 ms.
- A screen opens with the focus where it was left. After an action that removes the element (sold, taken, used) the focus goes to the next one of the same list, never to nothing.
- Details stand in a fixed panel and never cover the focus.
- A chosen world target stays when the stick is let go, until the player moves on, chooses another or presses B.
- Each of these gets an automatic test, since the patch lists of others are full of such faults.

## Prompts

**Sources say:** only the signs of the device in hand; mouse and keyboard signs only while they are used [R, [handheld programme](https://docs.xbox.com/build/gdk-and-engines/handheld/handheld-guidelines-and-testcases.md), [Steam Deck](https://partner.steamgames.com/doc/steamdeck/compat)]. The game can be played at once with the pad alone, with no
setting to change, and text can be entered with an on-screen keyboard [R, handheld programme].

**We propose** [O]: one line of prompts at the bottom of every screen, always in the same place and order: A, X, Y, B. At most five, each a sign and one or two words; the hold that puts the bag in order stands before them as a sixth (the owner's prototype, 2027-01-02). A prompt that has no effect now is not shown. A world target carries its own prompt beside its name.
B always goes back one step, A always does the main thing, LB and RB always change the screen or tab, Menu always opens the game's menu.

## Holds, chords and sticks

**Sources say** ([XAG 107](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-107-input.md) [R]): menus work with single presses and with digital input alone. Avoid two buttons at once and long holds (it asks about 2 to 3 seconds and more). Do not require two
sticks, or a stick and the D-pad, at once. Sticks can be set by at least ± 50 %. All can be remapped, and the player chooses between hold and toggle [[R]](https://gameaccessibilityguidelines.com/?p=3198). A standard for one hand: not found.

**We propose** [O]

- No action needs two inputs at once. A second row of shortcuts behind a held trigger (6 + 6 in Diablo II) is allowed only if one press can also keep the row open.
- A hold is at most 0.5 s, shows its progress and has another way. It serves what must not happen by accident: end the turn, drop, sell all.
  Two exceptions, 1 s (`PadLayer.LongHold`): LB at the end of a turn with points left, and the button that puts the bag in order (the owner, 2026-12-30: «Завершение хода нужно не через диалог подтверждения, а через удержание 1 секунду. И сортировку в инвентаре снизить удержание до 1 секунды», [#6785](https://github.com/Simarglok/arcanum-steamwoven/issues/6785); before it 1.5 s for the bag, [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605)). The [prototype](pad-prototype.md) the owner looked at on 2027-01-02 holds 1 s as well where a hold ends active spells or takes a thing or a skill off its button (rounds 8 and 9), and so does the game. Another one needs the owner's word.
- Moving the camera is never needed while walking: the view follows the hero.
- After a new line of dialogue the answers take no press for 250 ms, and only a press that began after that counts. No source gives a number; the prototype has to test it.
- **Two quick presses of A are one.** After an A that gave an order, or after which another layer or window came on top, a further A does nothing for 250 ms, on no layer and in no window of the original's below. The layers hold this for every page (`PadStack.QuietAfterA`; no option changes it, Answers Wait is the talk's own time), so a new page
  ([#6600](https://github.com/Simarglok/arcanum-steamwoven/issues/6600), [#6602](https://github.com/Simarglok/arcanum-steamwoven/issues/6602), [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605), [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606),
  [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620)) adds no wait of its own, only its scene in `PadTwiceTests`, which fails without one. An action meant for quick succession says so (`IPadPage.Quick`): today the keys of the letters alone, not their Done. The slots have the same rule with the same time: after a slot that did something and opened no choice its button (X, Y, RB or RT) does nothing for 250 ms, also when LT brought or took away the other six meanwhile; the other buttons work at once ([#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611)). Every other button, a hold and a held direction know no wait.
- Deadzone and speed of both sticks and hold or toggle are being built with [#1375](https://github.com/Simarglok/arcanum-steamwoven/issues/1375), pull request [#6413](https://github.com/Simarglok/arcanum-steamwoven/pull/6413).

## Touch

**Sources say** ([XAG 107](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-107-input.md) [R]): a target for the finger is at least 15 × 15 mm on a phone and 24 × 24 mm on a tablet. A handheld is not named.

**We propose** [O]: touch is an addition and nothing depends on it, since the pad reaches everything. So every target is at least **48 px** (3.9 mm), and answers, tabs and the buttons of a box want **88 px** (about 7 mm). This is less than the source asks:
its 15 mm are about 186 px on this screen, and five answers of that height would take 930 of the 1080 px ([concepts](concepts.md)).

As built: [touch](../../input/controller-schemes.md#touch-arc-gpad-6625).
