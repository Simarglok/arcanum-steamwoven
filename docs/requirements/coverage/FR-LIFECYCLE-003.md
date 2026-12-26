# [FR-LIFECYCLE-003](../ui-media-lifecycle.md#fr-lifecycle-003) — Consistent save payload, schema and load failure

Status: Implemented

## Implemented

A strict session snapshot of schema 87 (with ARC-DEV-208 the `goals` section, the goal series of NPCs, doors and scenery; ARC-DEV-210 the `spells` section, settled spell runs with the upkeep bar and their `magic.run` events, schema 73; ARC-DEV-288 the `flights` section, projectiles in flight (the hero's arrows and throws, NPC arrows and grenades) with the flight, the goal 36 run and the outcome decided at the shot, after a load they fly on, as in the original, schema 80; ARC-UI-104 town map notes, schema 81; ARC-UI-110 world map notes, schema 82; ARC-DEV-302 flags written by spells onto creatures, schema 83; ARC-DEV-289 magic projectiles in flight with the flight and the goal 28 run, and NPC casts in progress with the spell run up to BEGIN, schema 84; ARC-DEV-347 scenery and eye-candy objects created from a prototype, schema 85; ARC-DEV-351 the transfer mark `obj.teleported` on an item carried to another map by a place change, schema 86; ARC-DEV-348 the NPCs' effect lists, schema 87; ARC-DEV-290 the hero's walk, turn and states, without a schema step: after a load the walk lays the path again from the saved cell; ARC-DEV-317 the hero's attack and throw, a wind-up after a load is played out without paying again; ARC-DEV-318 the hero's cast with the cast queue under it, F7 no longer refuses during a cast; ARC-DEV-319 the hero's conversation, use, pickup and lockpicking together with the approach; ARC-DEV-321 the hero's pickpocket, a restored attempt goes without the theft window, like goal 86 of the original; ARC-DEV-291 a recheck of B10–B12, all sub-steps of saving in flight PASS, MIG14 complete) with all domains (NPC links are `objects.links` rows, ARC-DEV-095; object script attachments are `objects.state` rows, ARC-DEV-096; steps 64 → 65 and 65 → 66), typed refusals, a check before the session is replaced;

a quick load keeps the session when a slot is damaged.

The oldest readable schema is 106 and the current one 112.

Evidence: `SnapshotUpgradeTests`, `SnapshotRestoreTests`, `SnapshotKeepingTests`, smoke stage `roundtrip`.

## Left

None by the owner's decision: saves older than schema 106 are refused until the first release.

The original's own saves are not read (no issue).

## Documents

[Session snapshot](../../world/game-session-runtime.md#snapshot-schema-62), [older saves](../../world/game-session-runtime.md#older-saves-arc-ui-037)
