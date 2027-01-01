# The gamepad interface: concept pages

Epic [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417). The game gets a second interface for the gamepad. It is thought through on paper
first: references and rules, the inventory of our screens, layouts, a prototype, and only then graphics and code. The pages of the plan are built
and work without a setting as soon as a pad is in hand; what each does is in [the pad's page](../../input/controller-schemes.md#the-gamepad-interface-arc-gpad-6592).

| Page | What it holds | Issue |
| --- | --- | --- |
| [References](references.md) | How fourteen role-playing and tactics games solve each task with a pad, with links to the sources and to pages with screenshots | [#6418](https://github.com/Simarglok/arcanum-steamwoven/issues/6418) |
| [Rules](rules.md) | Numbers for text, contrast, safe areas, wheels, focus, prompts, holds and chords | [#6418](https://github.com/Simarglok/arcanum-steamwoven/issues/6418) |
| [Screens](screens.md) | Every screen, HUD part and world action of ours: its limits, the original's rules it depends on, keep, adapt or replace | [#6418](https://github.com/Simarglok/arcanum-steamwoven/issues/6418) |
| [Concepts](concepts.md) | Three concepts of the whole interface as grey layouts to open in a browser, compared, one recommended | [#6419](https://github.com/Simarglok/arcanum-steamwoven/issues/6419) |
| [Grey prototype](prototype.md) | The chosen concept as a page to play with a pad, the map of transitions, two ways for trade, the tests | [#6431](https://github.com/Simarglok/arcanum-steamwoven/issues/6431) |
| [Prototype for look and handling](pad-prototype.md) | The working tool: a page where styles and new elements are tried, compared and felt with a pad before the game gets them; how to add a style, an element, a scene | [#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081) |
| [In the game](game-plan.md) | The accepted prototype against the code: what the game has, what is missing, which side gives way, the chances shown, the shape of the code, the issues in order | [#6577](https://github.com/Simarglok/arcanum-steamwoven/issues/6577) |
| [Look](look.md) | The two themes (brass and dark wood, and for the night thin brass on dark glass), the kit of parts that draws them, how it works in the game, contrast and brightness measured, the setting with Auto, the issues | [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629) |
| [Marks of a fight](fight-marks.md) | What lies on the ground in a turn: the model, the table of styles, their motion, the order of drawing, how they blend with the ground, the setting | [#7072](https://github.com/Simarglok/arcanum-steamwoven/issues/7072) |
| [Launcher](launcher.md) | The launcher on the pad, the mouse and the finger: its inventory and three grey layouts, the chosen one (list and details) and its build | [#6736](https://github.com/Simarglok/arcanum-steamwoven/issues/6736) |
| [Look of the launcher](launcher-look.md) | The launcher in the same two themes: every element with its states and parts, the lettering and the picture of its own, the line Theme, the numbers measured, the building | [#7047](https://github.com/Simarglok/arcanum-steamwoven/issues/7047) |

## What holds for all pages

Owner decisions:

- The prototype comes first, always: a new page, element, look or change is made in the [prototype](pad-prototype.md) and looked at by the owner there, and only then a task carries it into the game ([workflow](../../workflow/pad-prototype.md), 2027-01-01).
- The gamepad is whole in every rule mode, with HD on and off.
- Its elements are our own new work, kept in the repository and not derived from the original's art.
- Mouse and keyboard keep the original's interface ([KM-01](../../requirements/original-keyboard-mouse.md)).
- Combat is designed for turn-based and fast turn-based first. Real time stays possible and is named as not recommended for the pad.
- The owner accepted the split of the screens into keep, adapt and replace on 2026-12-27 ([screens](screens.md)).

The device the numbers are made for: a handheld with a 7 inch screen of 1920 × 1080, a built-in Xbox pad and a touch screen (the ROG Ally X class). A pad on a
Mac or PC and a television is the second case.

## How to read the marks

Every statement about another game or a guideline carries its basis:

| Mark | Meaning |
| --- | --- |
| **[R]** | The page was opened and its text read on 2026-12-27. Pictures on it were not judged, only the text |
| **[S]** | Seen only as an excerpt of a search result: the page refused the read or was not opened. A lead, not a fact |
| **[O]** | Our conclusion. No source says it |
| **not found** | Searched for and not found. It is not a statement that the game lacks it |

"Players" beside a mark means a forum opinion, "review" one reviewer's opinion. Foreign pictures are linked, never copied.
