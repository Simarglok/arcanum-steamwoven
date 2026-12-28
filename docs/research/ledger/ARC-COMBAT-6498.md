# The decay of a companion's body in another window (ARC-COMBAT-6498)

Sources: no new executable reading; the event 0x45EB50, the inventory walk 0x463860 and the destroy 0x43CCA0 as read for [PO10 and BD9](npc-ai.md#body-decay-built-arc-world-1158), the schedule 0x45EBE0 as read for [CW17](scripts.md#dead-companion-body-of-another-window-arc-script-4924).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6498-1 | the body of a companion that died in another window of its home map's number | The original has one object that goes one game day after the death wherever it lies. The main map is one map number with many windows, and the AI host holds no body whose row is outside the shown window. `FireBodyDecay` took the recorded companion cell (`npc.cell`) only for a body whose home is another map number, so this one found no cell and the event was put off minute by minute until a window with its row was shown. Now the recorded cell answers here too; the items lie on it by the home map's own drop change (`item.dropped`), as for any body on its home map. The host's cell still comes first; an older save that also holds a place of the host (`npc.pos`) has the body there, the later record. Both rule modes, no switch, no save schema change: the event waiting in an older save fires at its next minute. | Reconstruction slip, fixed ([#6498](https://github.com/Simarglok/arcanum-steamwoven/issues/6498)) |
| R6498-2 | limits | The body waits, with everything in it, while its list is not attached (`AttachFallenWindowHolders` attaches it with the map), and when it has a destroy script (point 2) of its own until the host holds it, as a body of BD9 does (no NPC a dialog can join has one). | Project limits |

Tests: `OtherWindowBodyDecay6498Tests`; native stages `follower-far` and `teleport-follow` (the body of a companion of the start window goes in the far window, its items on its cell).
