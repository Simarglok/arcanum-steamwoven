# [FR-MAGIC-012](../combat-magic-tech.md#fr-magic-012) — The magic and technology interface shows the available actions and the active state

Status: Partial — in the viewer

## Implemented

The schematics window, its calls (`T`, a button, the dialog `su`) and the purchase of degrees in the editor are read in the exe (ARC-RES-062); the rules of buying and returning degrees in the editor and the expertise are implemented in the session (ARC-TECHNOLOGY-002); the hero's schematics window in the viewer (ARC-TECHNOLOGY-005): `T` from the world, the tabs of learned and found ones, the discipline tabs, pages, the state and texts of the assemble button, sounds 3008/3009/3010/3011 and 3018 + discipline, assembly through the session, the script action 129 for a PC (TC2);

checked against the exe (SW1–SW8); the NPC crafter (ARC-TECHNOLOGY-006): the dialog `su` and action 129 for an NPC with a PC leader open the window with the NPC as the crafter — its degrees, its list, an empty found tab, the product goes into its inventory; checked against the exe (NC1–NC8).

The degree buttons `+` and `−` on the Technology page of the character sheet (`AreaTechPage`, ARC-UI-076) and on the technology page of the creation mode editor (ARC-MAGIC-043, CM8, floor TC10).

The spell window (ARC-MAGIC-015): the `M` panel with the hero's known spells, activation and the target cursor (Alt, Shift, cancel with the right button), the refusals spell.mes 600/604/606, checked against the exe (SU1–SU14).

Target selection by cursor in the original's order (ARC-MAGIC-021, SU15–SU19).

Spell effects (ARC-MAGIC-017): the cast's eye candy on the hero sets the release frame (by the action frame of the ART) and the end of the cast goal; the cast's secondary eye candy and the EyeCandy components on targets are their own runs of the goal table beside the object's main run (goals 45–48, 58, 59, 75, 76 by the Play flags, ARC-DEV-143; one-shot, "forever" in a loop until removed; callbacks since ARC-DEV-352 and the fire damage 75 and 76 since ARC-DEV-144);

the hover AGoal 44 is a run, the object's offset is kept by the host, the body is not drawn raised; the front, back and underlay parts are drawn around the object with the scale of the art id and additively with semi-transparency; checked against the exe (EC7–EC14).

The cast queue (ARC-MAGIC-019): a second spell during a cast stands in the queue under the playing one (up to 4, not in turn-based combat) and plays in the order of the presses; a target without eye candy, a refusal at the start or an interruption clears the queue, its runs are released without payment in both modes (MG43, owner decision 2026-10-28);

checked against the exe (QC1–QC6).

The spell missile (ARC-MAGIC-018): on the release frame a spell with missile art (6·s+1) launches a missile instead of the release; it flies along the combat missile's line in 35 ms ticks (`Proj Speed:` steps, otherwise 4), checking nothing on the way, after a leg waits the tempo of its art, catches up with a target that moved by a new leg;

BEGIN is on arrival; a lost missile (a line longer than 100 steps, a map change) is MG44, the run is released without payment in both modes (owner decision 2026-10-28); checked against the exe (SM1–SM9), drawn in the viewer and checked by a smoke.

With ARC-DEV-139 (MIG13 S8a) the missile is a created unsaved object `missile:n`, and its flight is a run of goals 28 and 78 on the common goal table on the animation clock, not viewer timers: it stands on the Esc pause, the start of a round cuts off a flying missile without a release (priority 3, GT62), the first segment always builds the line (GT58 fixes the "latent" line of SM9);

checked against the exe (GT52, GT56–GT58), the line, step and tempo are kept in the host until MIG14.

The weapon spell panel (ARC-UI-016): the weapon button in the `M` panel is visible while the weapon in hand has charges or the magical flag and the difficulty is above 0; it opens the weapon slot panel (mode 8 of the original's bottom panel) — an identified weapon shows its slots, except Technology ones, a slot with item triggers is not activated;

the charges or "unknown" for an unidentified one; a cast from a slot goes with the weapon as the source and pays the weapon's charge; the panel closes when the weapon is taken off; checked against the exe (IP1–IP6), checked by a smoke.

Hotkeys (ARC-UI-022): ten records on `1`..`0` and the two last actions (the last one is `A`) in the session and the save (schema 53); a record is a spell, a skill panel button, an item or an item's spell; pressing a spell in the panel and "Prowling" become the last action; the key starts the spell, an item's spell (first takes the item into the hand), "prowling", repair (the inventory window), putting on a weapon or armor;

an item on a key leaves the grid; a record empties when its item leaves or moves; checked against the exe (HK1–HK9), the lost cast after taking into the hand (HK4) and the reordering of the last actions at load (HK7) are fixed in both modes; checked by a smoke.

The quick slot panel (ARC-UI-027, HK10–HK16): the original's art, spell and skill icons, the item counter, a click on a slot, dragging with the right button from the spell panel and the weapon panel, between slots and from the panel (the original's hidden record after a drop from the panel is a technical bug, fixed in both modes), the last-action buttons;

checked by a smoke; item icons in slots: inventory art or the type icon (ARC-UI-032, HK17–HK18).

The spell panel in the bottom strip (ARC-UI-053, SPN1–SPN6): the original's mode 1 — the background (art 8), the buttons of the colleges in which the hero has a rank, with their art, the icons of the known spells of the chosen college; a college is chosen by a press, a spell is launched by a release over the icon (it becomes the last action), a right press starts dragging to the quick slot panel, the name of the college or spell on hover, sounds 3000/3001;

checked by a smoke; the chosen college is saved with the game (ARC-MAGIC-5785, SPN7).

The schematics window has the original's look (ARC-UI-142), the weapon's spell pane is on the bottom strip (ARC-UI-2304), and a glow of a lasting spell is live and saved (ARC-MAGIC-1229, -1280).

A cast, a missile's launch and the eye candy of a hit, a lasting spell and its end have their sounds, the looping ones held while the effect is shown (ARC-MAGIC-5457); a lasting spell keeps its effect and sound over a window move and a door change and has them again after a map change (ARC-MAGIC-5467).

An NPC, a companion and a creature made while playing show the cast effect on their bodies while they cast, with its light; it leaves with the cast, whatever cuts it, and a loaded cast goes on with it (ARC-MAGIC-5760).

## Left

The hero's cast effect gives no light and starts again after a load ([#6289](https://github.com/Simarglok/arcanum-steamwoven/issues/6289)).

Eye candy has no tint and no autoscale ([#5770](https://github.com/Simarglok/arcanum-steamwoven/issues/5770), parked: no installed entry carries either flag).

The weapon pane draws no icons and no hover description (no issue).

## Documents

[Magick implementation plan](../../research/magic-implementation-plan.md), [Technology research](../../research/technology-evidence.md#the-window-and-its-gate-fr-item-018-fr-magic-012), [Technology degrees](../../world/tech-degrees-runtime.md), [schematics window](../../world/schematic-window-runtime.md), [cast in the viewer](../../world/spell-cast-host.md#the-viewer-arc-magic-015), [eye candy](../../world/spell-cast-host.md#eye-candy-arc-magic-017), [missile and turn](../../world/spell-cast-host.md#the-missile-arc-magic-018), [spell panel](../../world/spell-cast-host.md#the-spell-pane-in-the-bottom-strip-arc-ui-053)
