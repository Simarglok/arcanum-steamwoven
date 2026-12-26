# [FR-CHAR-021](../characters-skills.md#fr-char-021) — Automatic allocation on a level-up

Status: Implemented

## Implemented

Schemes from `gamelevel.mes`/`userlevel.mes`, purchases as in the original (AL1–AL14), the rule 70; the hero's scheme at creation and on levels, the player's choice of the scheme on the sheet's fourth tab (ARC-UI-1742, and the creation editor's, ARC-UI-1792, ALP5: nothing is bought, the next level step runs it, AL12), companion levels (ARC-WORLD-036);

a scheme change by a script — SCR action 139 checked against the exe (OL30), in the session `SetAutoLevelScheme`, in the viewer in dialog scenarios (ARC-SCRIPT-016); the level step for waiting companions by the owner decision D7 (ARC-WORLD-047, OL29): in Original only in a window-sized rectangle around the hero on the loaded map, in Steamwoven all waiting ones, and the skipped steps of those whose map is not loaded are stored in the session and applied when it loads (snapshot schema 33).

The bought stats, points and level count in the fight, the AI and the maximum hit points and fatigue as on the sheet (ARC-COMBAT-5590); a companion's doll ratings and the spell runs read them too (ARC-COMBAT-5591); each strength point bought recalculates the encumbrance (ARC-COMBAT-5649).

Evidence: the auto-level tests and `NpcAutoLevelRewieldTests`.

Script action 139 runs in the dialog, use and tile hosts.

## Left

Reservation: a scheme number outside 0..199 is refused where the original stores it.

## Documents

[Auto-level](../../world/advancement-runtime.md), [Virgil's scheme](../../research/virgil-auto-level.md), [Orders and loyalty](../../research/companion-orders-loyalty-evidence.md), [set S8](../../scripting/scr-dispatcher-runtime.md#set-auto-level-scheme-arc-script-016-set-s8)
