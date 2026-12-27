# [FR-UI-002](../ui-media-lifecycle.md#fr-ui-002) — In-game HUD, hotkeys and contextual control

Status: Partial — in the viewer

## Implemented

The keys `I`, `C`, `L`, `T`, `W` (the world map on the starting map, in a sector with a town map the town map on any map, ARC-UI-048, ARC-UI-084), `R`, F7/F8 (with save and load messages, ARC-DEV-168), Num Lock, Ctrl, Shift/Alt/the attack target as in the original (window letters with Ctrl/Alt/Command do nothing, with Shift they act, ARC-INPUT-004);

the action cursor; the palette; the diagnostic HUD (the last reserved key is in the pinned header, ARC-INPUT-003); gamepad presets in the lab (ARC-GPAD-005); the original's top and bottom interface bars with its art (ARC-UI-018, checked against the exe, GB1–GB7): the character, log, inventory, schematics and map buttons open and close their windows, the character, log, inventory and schematics buttons show Down on a quick click (ARC-UI-123), "Combat" toggles combat mode on release over the button and shows the Down frame even on a quick click in Legacy and HD (ARC-UI-120), "Fate Points" and "Sleep" show the Down frame on a quick click (ARC-UI-121), "Spells" opens the spell panel (with ARC-UI-053 in the bottom bar's message window, like mode 1 of the original: college buttons and spell icons, SPN1–SPN6);

"Skills" and the `K` key show the skill pane the same way (ARC-UI-1113, bar mode 2, SKP1–SKP7: the pane's art, the four skill-bar buttons with their icons, names from `skill_ui.mes`, sounds 3000/3001, a press that makes the button the latest action and runs prowling, pick pocket, disarm traps or repair, a right drag onto the quick slots);

button frames, sounds 3000/3001, the button name on hover from `intgame.mes`; the hero's health and fatigue gauges in the flasks of the bottom bar with the numbers and the poison level, health and fatigue bars on the companions' portraits (a red tint below 20 %) and on the creature under the cursor by the original's rules (ARC-UI-020, CH7–CH9);

the experience progress strip under the hot-key bar (ARC-UI-1365, GB13–GB14: eleven pieces of interface art 772–782 filled by the progress toward the next level, drawn at once when experience changes); the flasks are drawn with the original's art (18/17/19 and the empty flask 20, the "surface" 8 rows above the level), without the bars the original's compact panel in the lower right corner, the original's companion frames (art 503–505, 616) with their 32 × 32 portraits and the portrait with the name of the hovered companion in the message window (ARC-UI-024, PA1–PA6);

hotkeys `1`..`0` and `A` (ARC-UI-022, HK1–HK9): records in the session and the save, assignment with `Ctrl`+digit, clearing with `Ctrl`+`Shift`+digit, the item under the inventory window's cursor with a digit; an item dragged by mouse from the inventory window and released over a panel slot goes onto that record (ARC-DEV-306, B31);

the message log in the bottom bar as in the original (ARC-UI-023, ML1–ML8): the last ten records (level-up, burden, spell lines), repeats are not stored, the original's art, icons and sounds 3005/3004, paging with the top and bottom half of the window, button names after three seconds of quiet, the spell or skill panel takes the window;

the quick slot panel on the bottom bar (ARC-UI-027, HK10–HK16): slot art, spell and skill icons, the item counter, a click on a slot, dragging with the right button (from a slot, from the spell panel and the weapon panel; between slots, onto a slot, from the panel), last-action buttons with sounds 3000/3001, the light-bulb button without a function, as in the original;

item icons on the slots (ARC-UI-032, HK17–HK18): inventory art up to 32 × 32 or an icon by type, complexity and hex (0x554C20); using an item in the inventory window on release of the right button, as in the original.

Descriptions on hover over the slots and the last-action buttons (ARC-UI-035, HK20–HK23): the skill and spell tooltip in the message window (kinds 7 and 8, college icon, will and cost), in panel mode only the name in its text area, the item window (an icon by type and the name in color: hexed, magic), also in the inventory window with a still cursor;

the lines of the item window after the name are ARC-UI-108 (OH12–OH18), the examine scenario is ARC-DEV-326 (HK24); the action point preview of turn-based combat is not done yet.

ARC-UI-2452 (#2452): with the HD option and the generated interface on, the HUD strips are laid out by the Steamwoven layout model, full width on generated wood, with a generated backdrop under an open menu ([prototype](../../ui/steamwoven-interface-trd.md#prototype-of-the-play-screen-arc-ui-2452));

the owner decides the panel proportions (#2453).

ARC-UI-3740: while F10 has hidden the bar, posted messages show in the original's compact popup for 3 s ([ledger IB9–IB11](../../research/ledger/ui-audio.md#interface-bar-toggle-arc-ui-3623));

ARC-UI-3912: a hovered object's window and a pane's hover text show in that popup too (IB17, IB18); the hovered object's windows in it are #3912.

The bars, the clock with the Sleep button, the follower panel with its scroll arrows and hide button, the Fate Point window, the skill and spell panes, the message window and its scrolling, the lit buttons and the compact bars on F10 are drawn with the original's art (ARC-UI-1111, -1112, -1113, -1200, -1364, -1888, -3928).

## Left

A drop on a hotkey slot plays the item's drop sound (ARC-UI-5762, R5762-2). The slots preview no action points (no issue, FR-COMBAT-011).

A follower without a portrait shows its first letters instead of its body (no issue).

## Documents

[Palette](../../input/diagnostic-palette.md), [health and fatigue bars](../../rendering/terrain-viewer.md#health-and-fatigue-bars-arc-ui-020), [panel art](../../rendering/terrain-viewer.md#panel-art-arc-ui-024), [the original's controls](../original-keyboard-mouse.md), [quick slots](../../world/spell-cast-host.md#the-hotkey-bars-art-and-drag-arc-ui-027), [gamepad presets](../../input/gamepad-presets.md), quick press of the combat button, [Controller schemes experiment](../../input/controller-schemes.md) (epic #1371).
