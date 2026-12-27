# The light of an object made at run time (ARC-RENDER-5857)

Read on 2026-12-27 by one Opus reader (F1, no oracle run) in the decompiled C of the retail 1.0.7.4 executable, over [LT1, LT4 and LT10 to LT14](world.md#lights-on-all-maps-arc-res-069).

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R5857-1 | create finish 0x442260, light build 0x4D9590 | Every way to make an object ends in 0x442260: a random encounter (0x559550), script action 52 (0x4ED8B0) and a summon (0x450C40) through the create 0x43CBA0, a monster generator's copy through 0x43CC30 and 0x4421A0. It calls 0x4D9590 with insert at once and without a condition, before the NPC's heartbeat start (0x4AD6E0) and its restock (0x463C60), so the light is there from the creation and not from the first draw. | in the original |
| R5857-2 | create from a prototype 0x4058E0, getter 0x406CA0 | The create copies no light field: fields 13 to 15 are read from the prototype until something writes them. A copy has its template's. | in the original |
| R5857-3 | restock 0x463C60, light recalculation 0x467E80 | The only thing that changes the light at creation is the restock of an NPC with an inventory source, when it puts on or takes off an item with light bits (LT12). That no light item is worn does not clear the light. | in the original |
| R5857-4 | kill 0x45DA20, destroy 0x43CCA0 with 0x443770 and 0x4D9A90 | The light moves with the object (LT10). A kill leaves it on the body. The destroy frees it at once; a summoned critter's goes when the end of its run destroys it. | in the original |

Installed data (opt-in `AreaCreatedCritterLightRealDataTests`): nine critter prototypes have a primary light (27332 to 27338, 27387, 27389), and none of them has an inventory source, so R5857-3 meets none. Scripts 30098 (makes 27337) and 30121 (makes 27334) and one monster generator (27333) make such critters; no summon and no random encounter does.

Built in both rule modes: `AreaAiHost.CreatedLit`, `AreaCritterLights.Visitors` ([area lighting](../../rendering/area-lighting.md#object-lights-arc-data-039)).
