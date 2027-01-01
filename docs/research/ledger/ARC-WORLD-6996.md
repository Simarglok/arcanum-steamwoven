# The home of an encounter creature moved off a blocked tile (ARC-WORLD-6996)

2027-01-01: read from the exports of the retail 1.0.7.4 executable (the decompiled C) for
[#6996](https://github.com/Simarglok/arcanum-steamwoven/issues/6996); nothing run. It continues
[R6964-12](ARC-RES-6964.md) and [R5778-2](ARC-WORLD-5778.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6996-1 | the standpoints of a moved creature (0x559260, 0x4058E0, 0x43E770, 0x4ACDB0) | The creature is made on its ring tile, and the creation (0x559550 → 0x43CBA0 → 0x442130 → 0x4058E0) writes that tile as an NPC's day and night standpoint (fields 0x121, 0x122). Only then is the tile tested; a creature on a blocked one is relocated, which writes neither field. The forced standpoint step of a creature without a leader, more than 1 tile from its standpoint (4 for a wanderer), relocates it there and asks nothing of the tile. | Original keeps it; doubtful behaviour, Steamwoven makes the tile it was moved to its home (`MovedEncounterCreatureKeepsBlockedHome`) |

**Built:** `EncounterSpots.Home`, recorded by `GameSessionOwner.RunRandomEncounter` in the session's standpoint fields, which the AI host's route
steps read before the row's and a save keeps. The creature's tile, facing and draws are the same as before in both modes.

**Limit:** with the session's change budget full the home is not recorded and the creature is at home where it stands. A creature made before a change of the
rule mode keeps the home it was given.
