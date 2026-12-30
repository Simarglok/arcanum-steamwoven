# Pick pocket runtime (ARC-SKILLS-010)

Status: **Implemented bounded component**, ARC-SKILLS-010 (2026-10-28), task S15 of the skills plan,
on the session's [NPC gold and transfers](inventory-runtime.md#npc-gold-and-transfers-arc-world-071) (ARC-WORLD-071), the
[shared skill check](skill-check-runtime.md), the fate points (ARC-WORLD-054) and the AI's attack event (ARC-WORLD-080, ARC-WORLD-092).
The hero steals an item from a living NPC or plants one of its own on it: the start's refusals, the check, the amounts that move, the
detection of a failure, the theft's alignment change and the consequences of a caught thief. Pure rules: `PickPocketRules` in
[`Arcanum.Simulation.Skills`](../../src/Arcanum.Simulation/Skills/PickPocketRules.cs); session: `PickPocket` in
[`GameSessionPickPocket.cs`](../../src/Arcanum.Session/Skills/GameSessionPickPocket.cs); viewer: the palette's **Pick pocket (then press an
NPC)** and the inventory window in steal mode in map mode, on any map
([`TerrainViewerAreaPickPocket.cs`](../../src/Arcanum.Godot/Skills/TerrainViewerAreaPickPocket.cs),
[`AreaPickPocket.cs`](../../src/Arcanum.World/Skills/AreaPickPocket.cs)). No snapshot schema change: what a theft changes is the
inventory transfers', the alignment and the fate the hero's, the catching-thief script's slot map changes.
Requirements: [FR-ITEM-015](../requirements/items-economy.md#fr-item-015) (steal and plant),
[FR-CHAR-019](../requirements/characters-skills.md#fr-char-019) (a skill used).

## Evidence

- The retail 1.0.7.4 `Arcanum.exe`: rows PP1–PP8 of the [verification ledger](../research/ledger/skills.md#pick-pocket-arc-skills-010),
  read on 2026-10-21 by two independent readers who agree on every row, and PP9–PP11, one reading by this task (the refusal bits, the
  window's mode, the skill bar's file, the drop handlers without the quantity window, no stolen flag on the item, the check node's refused charge). No row is an
  anomaly that needs a rule-mode switch.
- The check, its difficulty and the fate: [SC1–SC17](../research/ledger/skills.md#skill-check-arc-skills-003) (pick pocket is opposed
  by the victim's perception; SC11 its worn-slot and size terms; SC14 its fate kind 8), FT6.
- Installed original: the native smoke below (outcomes and counts only).

## Rules

| Rule | Behaviour (original) | API |
| --- | --- | --- |
| Start (PP1, PP9) | A dead thief, a stoned target (spell flag 0x10000) and the thief itself are refused silently; a target with critter flags 2 bit 0x80 ("no pickpocket") or critter flag 0x20000000 (mechanical) floats `skill_ui.mes` line 525, before the life test; a dead target is looted; a living one opens the window in steal mode only while the thief sees it. Followers are not refused; the start costs nothing. | `PickPocketRules.Open`, `NotAllowed` |
| Attempt (PP2, PP11) | Each drag is one attempt: 4 action points in the thief's subturn of a turn-based round (a charge it cannot pay skips the check), then the shared check. Steal-mode drags never ask how many (PP10). | `GameSessionOwner.PickPocket(..., world)` |
| Amount (PP3) | On a success: gold min(quantity, 100) (the rest of the pile stays), ammunition min(quantity, 20), any other item whole; a steal from the victim to the thief, a plant the other way. No item flag or worn slot refuses (a worn slot raises the difficulty, SC11). A move the insertion refuses is a failure that is never noticed; a critical success adds nothing. | `PickPocketRules.Amount` |
| Detection (PP4) | Only a failure: a critical failure always (a master is caught on one), any other only when the thief is untrained and the victim's `random(1, 20)` is at most its effective perception; a master planting never; a fated attempt is a critical success and never noticed. | `PickPocketRules.Detection`, `NoticedByRoll` |
| Alignment (PP5) | After a theft that moved something (never a plant, never from a victim the thief summoned): with `a` the victim's alignment and `b` the thief's, `a ≥ 0` lowers the thief's base by `trunc(trunc(a / 20) / 2)` to no less than `−100 − a`; `a < 0` with `b ≤ a` by `trunc(trunc(a / 20) / 2)` to no less than `a − 100`; else nothing. A base already at or below the bound stays. | `PickPocketRules.AlignmentAfterTheft` |
| Caught thief (PP7) | After a noticed failure: the thief's script at point 33 (answer ignored), then the victim's at point 11 (catching thief), whose answer other than run default stops the rest; then a victim led by the thief stops it; else the attack event of the thief on the victim (loudness 1). Nothing else changes reaction, alignment or marks. | `PickPocketRules.Caught` |
| No experience, no stolen flag (PP6, PP10) | No branch grants experience; a theft sets no item flag 0x8000 (only the sale check reads it, BT3). | — |

`PickPocket(version, victim, direction, item, newStackKind, insertCheck, world?, scripts?, triggers?)` takes a `SessionPickPocketVictim`
(the NPC, its effective perception ±1,000, its alignment, its state for the check's awareness term, whether it is unaware of the hero,
whether the hero summoned it), the direction, the item (a listed item of the victim for a steal, one of the hero's for a plant) and,
for ammunition, the kind of a new stack. Refused before anything is charged or rolled: no hero or a dead one (`PickPocketUnavailable`),
victim facts out of bounds or a victim that is no living NPC standing on the actor's map (`InvalidPickPocketVictim`), the version, no seed
(`InventoryUnavailable`), an item the side does not hold (`ItemNotAvailable`; coins when the hero has none), a plant of coins without a gold kind for a new pile (`InvalidItem`), a gold pile
with an insert-item script (`ItemScriptUnsupported`), ammunition without a stack kind (`InvalidAmmo`), a key or key ring (`ItemTypeUnsupported`). With a world in a turn-based round, another's subturn or an inactive
hero is `PickPocketOutOfTurn`; in the hero's subturn it charges 4 action points first (its own revision), and a charge the hero
cannot pay ends its subturn and refuses the attempt (`PickPocketOutOfTurn` with the charge). The draws come from the session generator: the check's two d100, then the
perception die when it is rolled. On a success the move runs through `TakeGoldFromNpc`, `TakeAmmoFromNpc`, `TakeItemFromNpc`,
`GiveGoldToNpc`, `GiveAmmoToNpc` or `GiveItemToNpc`; the check, the move, the alignment and the fate share the move's revision, and an attempt that moves
nothing takes one revision of its own. The check's draws are committed before the move (whose item scripts and pickup or removal
triggers draw after them) and put back when the move is refused for any reason but the insert check (or throws), unless a host's call back into the owner
committed state meanwhile. The thief's alignment `b` is the hero's effective alignment (the
stored one under the effect list, clamped, ARC-WORLD-5093); the change and its bound apply to the stored one. A move refused for any reason but the insert check (a script the session does not run, a
budget, the revision) refuses the attempt after the charge, with nothing rolled or moved. The answer carries the check, the amount
moved, the move's own result, the die, whether the failure was noticed, the new alignment and whether the fate was used.

## Viewer

The palette's **Pick pocket (then press an NPC)** stands for the skill bar's pick-pocket button (the bar's button is a later task)
and needs the map's AI host (normal play has it; the smokes turn it on). The next left press on an NPC of the map's seed, or on a companion standing here (ARC-WORLD-5730), runs the start
at once, at sight distance (ARC-DEV-186: no walk; each Steal or Plant walks the hero to reach 1) with the start's rules (`AreaPickPocket.Start`): the hero's sight of the target (0x4AF260 through the AI host) is taken with the
hero turned toward it, as the viewer does not track the hero's facing; a press anywhere else, a walk or another click cancels it. A
dead target is looted: under the Original rules its window opens at once when the hero, turned to it, sees it, with no step and no action points, and a body out of sight gives nothing (`PickPocketCursorOpensBodyFromAfar`, R6718-5, ARC-SKILLS-6728);
in Steamwoven the click's use goal 81 walks the hero to reach 1 first. The steal window lists the victim's current items with **Steal:** buttons (no Take
all, no quantity window) and the hero's with **Plant:** buttons; each press is one attempt, and one that started closes the window in both rule modes (`PickPocketAttempt`; one that cannot start leaves it open), with the AI host's victim facts
(`AreaPickPocket.Victim`: effective perception and alignment, unconscious, asleep or stunned, unaware when out of combat mode and
neither seeing nor hearing the hero at normal loudness) and the round's world in a turn-based round. `skill_ui.mes`
line 500 or 501 (the project's text when the file does not read) goes to the message window and floats over the hero, white or red, whatever window is open
(`AreaPickPocket.ResultLine`, [R6758-1](../research/ledger/ARC-UI-6758.md)); a refused attempt shows neither. An attempt ordered with the gamepad is told by the pad's notice alone. A started attempt
plays the item's lift and put-down sounds once each, for a drag and for a right release (R6758-2). A noticed failure runs `AreaPickPocket.Caught`: the victim's
catching-thief script through the use-script host (`RunCatchingThief`, its slot kept as `scr11.*` map changes), the leader test and
the AI host's attack event of the hero on the victim, then a steal window opened again meanwhile closes. Since ARC-UI-065 the window shows the original's steal
window with the game's art (the loot frame without Take all; [steal window](../rendering/terrain-viewer.md#inventory-window-pickup-and-loot-arc-ui-004)):
there each drag across the two grids, or a right release on an item, is the attempt (a right release asks the receiver's weight and room first and starts none after a refusal, `AreaPickPocket.RefusedBeforeLift`,
[R6503-1](../research/ledger/ARC-UI-6503.md); a drag onto the victim's doll is a plant when the slot takes the item and is empty, `AreaHolderWear.Takes`,
[R6523-1](../research/ledger/ARC-UI-6523.md); `AreaPickPocket.Attempt` asks a plant's victim for weight and room after the roll and tells the hero a refusal), and the Steal and Plant buttons stay in the
debug mode's diagnostic view (ARC-UI-2764; Ctrl+Shift+J, ARC-UI-2615).

**The body after an attempt.** The attempt comes first, then goal 86 asks how it ended (`HeroPickPocketClip`): a success, a refusal and a body without the ART pop at once; a failure plays the skill clip (animation 12, unarmed, 1278 ms with the
installed ARTs) and pops at its end ([R5753-2 and R5753-8](../research/ledger/ARC-SKILLS-5753.md)). `HeroSkillClip` holds the clip for its run only: a new order, a round's start, a stun, a map change or a load ends it and nothing but the picture is lost.
Frames and moments are `ActionClip`'s, the rule every body's action clip uses. Tests: `ActionClipTests`, `HeroSkillGoalsTests`, `HeroSkillClipTests`; smoke stage `pickpocket` (`Clips`).

### The hero's coins (ARC-SKILLS-5776)

The hero's coins are a count here and one pile, `SessionHeroGrid.GoldEntity`, in its grid; a plant names that entity and gives the kind of a new pile (the gold prototype). As [R5776-1](../research/ledger/ARC-SKILLS-5776.md) reads the
original, the attempt is any plant's (check, 4 action points, a failure's notice, no alignment change) with the size term of the pile's art; a success moves min(coins, 100) through `GiveGoldToNpc`: into the victim's pile without an insert check, or as a
new pile after it (a refused one lies on the victim's tile and the attempt still succeeded). In the window the pile is dragged to the victim's grid or right-released, and no quantity window asks. Tests: `PlantCoinsStateTests`,
`CarriedCompanionPickPocketStateTests`; smoke stage `pickpocket` (`ARC-SKILLS-5776 native-smoke plant-coins PASS`).

### A companion carried to another map (ARC-WORLD-5730)

The original keeps one object wherever it stands, so a follower is a victim on every map (PP1). Here a companion carried to a map of another number keeps its list on its home map's seed: the attempt finds it
through the one lookup of a companion's list (`GameSessionOwner.QueryNpcHolder`: the actor's map first, then the other attached maps), and a stolen item keeps that map as its origin. A victim another map lists must stand
on the actor's map (its `npc.map` change), else the attempt is `InvalidPickPocketVictim`. The press, the walk of the skill goal and the caught thief's step find the companion by its identity (`IAreaKnownObjects.CritterOf`, `Critter`, [the one lookup](entity-lookup.md): the shown
map's row, else its home map's), and the window names it and its items from the row the record resolver holds. A noticed failure changes no reaction and ends at the leader test (PP7), so the companion stays in the party.
An item whose scripts would run needs its row read by the item script host (`CarriedRowPoints`), as every other move from a carried companion. Tests: `CarriedCompanionPickPocketStateTests` (each case at home and away), `AreaCarriedCompanionScriptTests` (the catching-thief script's two answers),
`AreaCarriedCompanionPickPocketTests`, the opt-in `QuestScenarioCompanionCarryRealDataTests`; smoke stage `follower-home` (`ARC-WORLD-5730 native-smoke visitor-steal PASS`).

**Every reader of one item's row (ARC-WORLD-5810).** An item of a companion carried here, or one taken from it, has no row among the shown map's (`AreaInventoryHost.Maps`). What names, draws, prices, sounds or examines one item
therefore asks `AreaInventoryHost.KnownRow`, the same row at home and away: the message window's item description, the hotkey icon, the item sounds, an item in flight (its art and, for an NPC's throw, its pace), an item lying on the ground (it was not drawn before),
the barter window's names and prices. The examine script (point 0, [HK24](../research/ledger/spell-runs.md)) runs with the item named by its home map, where its slot is kept (`AreaUseScriptHost.RunExamine`), also when the pointer rests on the item
lying on another map. Tests: `AreaCarriedCompanionScriptTests` (in the companion's list, just taken, after a map change, after a load, on the ground; at home and away), `AreaBarterTests`; smoke stage `follower-home` (`ARC-WORLD-5810 native-smoke visitor-item PASS`).

## Boundaries (NOT READY)

- **Walk per attempt (ARC-DEV-186):** as the original, the press opens the window at any distance the thief sees (no walk, GT144) and
  each Steal or Plant that could start closes it and is the skill goal 33, which walks to range 1 in the open map before goal 86
  makes the attempt (ARC-UI-6645, [R6645-1](../research/ledger/ARC-UI-6645.md)). A victim that moves on is followed by the goal's replan; a victim who cannot be reached ends the run
  ("the attempt did not happen"). Not modelled: the close of the window by a click elsewhere (the window is modal in the viewer). Viewer limits of the walk:
  an exit tile transfer, a scripted dialog or an input-device change ends the run ("the attempt did not happen"), and a victim that steps off between the goal's range test and the attempt is still robbed
  (one cell of slack, as the smoke tolerates).
- **The thief's own script** (point 33) is not run for the hero thief: the viewer's hero carries no scripts. An NPC thief's (script action 115, ARC-DEV-246; its base alignment drops by the theft's step as the hero's does, ARC-AI-2624, `AreaAiHost.LowerThiefAlignment`) runs through `AreaAiScene.CaughtThief` → `AreaUseScriptHost.RunCaughtThief` (ARC-SCRIPT-2858: the thief attached, the victim the triggerer, answer ignored) before the victim's point 11. A victim's catching-thief script that the
  script host cannot run (an action outside its admission set, no content) stops the consequences as Not ready, with nothing applied.
- **Worn items** (ARC-DEV-1338, [PP12](../research/ledger/skills.md#pick-pocket-arc-skills-010)): the original steals a worn item (its slot raises the difficulty, SC11), and so does the session. The steal's move
  is `TakeItemFromNpc` with `unwield`, as the loot of a body and the barter window's doll take one: the insert check sees the item unwielded (inventory location −1), wield-off (25) and
  remove-item (28) run with the victim as triggerer (a script host is needed for an item that has them, else the attempt is refused with `ItemScriptUnsupported` after the charge, nothing rolled or moved), over the victim's own wield
  context when the viewer gives it (`AreaInventoryHost.NpcWearer`, the optional `npcWearer` argument of `PickPocket`), the victim's wear record drops the item and it is marked to re-wield (flag 0x40; the running AI
  puts on its best items again, ARC-AI-1139). A worn item with the no-drop flag fails on the remove check (`ItemNotDroppable`, quiet). Test: `PickPocketStateTests`,
  `AMasterStealsAWornItemOffTheVictimAndTheInsertCheckSeesItUnwielded`.
- **Built (ARC-AI-5088, save schema 112):** the PC victim's "item stolen" mark (critter flags 2 bit 0x01, PP6): a script's NPC thief that moved coins sets `SessionHeroState.ItemStolen`, the next open of the inventory, loot, barter or item-service window clears it and posts line 7 of the inventory message file as a message; an NPC victim's mark has no reader and is not kept.
- **Not modelled:** the plant, item and ammunition variants for an NPC thief (none is reached: script action 115, PP8, SX5, steals gold only, PP15), summoned
  victims (the viewer has none), the floating refusal line 525 (the status line shows it; [#6770](https://github.com/Simarglok/arcanum-steamwoven/issues/6770)), the skill bar's button and the hotkey
  bar's recent entry, the window's behaviour after a caught thief (the viewer closes it; the original's was not read), the
  multiplayer packets.

## Checks

`tests/Arcanum.Simulation.Tests/Skills/PickPocketRulesTests.cs` (start order, amounts, the detection table, the alignment bounds, the
caught order), `tests/Arcanum.World.Tests/AreaPickPocketLineTests.cs` (which line an attempt has), `tests/Arcanum.Session.Tests/PickPocketStateTests.cs` (a theft in one revision with its alignment, the summoned
victim, 100 coins and 20 units, plants, the perception die and the critical failure, a trained failure and a master's plant never
noticed, the fate, a refused insertion, the turn-based charge, refusals before any roll), the viewer self-test (the palette's control
count) and the native smoke `ARC_AREA_MAP_SMOKE_ONLY=pickpocket` with `--hero` (only when named; marker
`ARC-SKILLS-010 native-smoke pickpocket PASS`): the AI host on, the hero next to a living free NPC with a plain item (not gold, ammunition, a key, a script item, a worn one, nor a weapon, armour or generic item, which the running AI may wield before the attempt: ARC-DEV-1330), the palette arms,
the start opens the steal window, an attempt of a hero out cold leaves it open and each started one closes it (ARC-UI-6645), a fated theft and a fated plant move the item, then up to ten plain thefts until one is noticed, each with its line in the message window and over the hero and its item sounds, while an attempt refused at its charge tells nothing (ARC-UI-6758)
(the stage opens the window again for each); a critter the flags refuse floats the refusal. With the game's art the
theft and the plant are drags in the original look and the first plain theft a right release (ARC-UI-065).
