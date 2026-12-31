# A raise ends the spell runs on the body (ARC-MAGIC-6856)

Source: [#6856](https://github.com/Simarglok/arcanum-steamwoven/issues/6856). It continues [UE1](spell-runs.md#spell-run-endings-of-a-critter-arc-dev-301), [HL4](skills.md#heal-arc-skills-005), [R6274-2](ARC-MAGIC-6274.md) and [R6500-1](ARC-COMBAT-6500.md). Prose and addresses only. Read on 2026-12-31 in the exports of the 1.0.7.4 executable (F1).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6856-1 | record heal applier 0x4B58C0, the call of 0x459740 at 0x4B5B38 | The branch UE1 left unread is the raise: a dead target, the raise flag, no refusal by its flags and none by its raise script. After the art, the pool, the flight, the object flags, the stun, the decay event and the fatigue damage of 10 it tells the runs that the target is gone, with no further condition, for a PC and an NPC alike; the reaction, the join and the heal amounts follow. A refused raise and a heal of a living critter do not reach it. | Original; `GameSessionOwner` tells `ObjectGone` for a raise as for a death, in both modes |
| R6856-2 | spell runs of a gone object 0x459740 | The guard 0x5B0BA4 holds the raising run while its component is processed, so it is spared: records 58, 109 and 194 last on. A run whose target is the body ends by event 1 ms later with its END components; the raised critter's runs on others lose their source, or end when it is their parent, as at its death. | Original |

Installed records (census `SpellRaiseCensusRealDataTests`): seven raise (58, 64, 100, 109, 121, 190, 194), all with the full heal, so a raise is never a step that changes nothing; 56, 136 and 216 set the flag 0x2000000 on a body and last.

Difference: the cast host tells the runs after the outer action, so after the join and the heal amounts. For a cast with a goal that is at once, and the END comes with the event 1 ms later in both. A raise fired inside an event pass (a script's 121) is told when the whole pass is over, as a death is: another run on the body whose BEGIN falls into the same pass acts first and ends afterwards, where the original frees it before its BEGIN. By reading; whether an installed script reaches it is not checked.

A late ending touches only the runs that stood when it was called for (`SessionSpellRunAction.Starts`: how many runs the session had started by then), as the original ends them at that moment: a run that starts between the raise and the telling (a later event of the pass, a later item of the firing, a cast after a life step made outside the cast host) goes on. The same holds for the endings of a death, a faint, a Dispel and a broken entanglement, which share the list. In both modes.

Limit of that: the original fires three item events (stunned, going unconscious, target going unconscious: 0x4CBB80, 0x4CBBF0, 0x4CBE00) before the kill 0x45DA20, so a run they start on the dying critter ends with it. Here item events fire after the life step, so a kill inside an item firing spares such a run, as a kill outside one did already. No installed record uses these triggers (ledger IC2).

Open by reading only: Create Undead (58) on a body whose raise script refuses still lies on it, as a refusal does not stop the run (a body with the unrevivifiable flag is no target of 58, so nothing stays there). A later Resurrect that passes then ends that run, and its END kills the raised critter again, in the original as here.
