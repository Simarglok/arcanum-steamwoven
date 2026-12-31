# A creature goes back to its item (ARC-TECHNOLOGY-6788)

2026-12-31. Source: [#6788](https://github.com/Simarglok/arcanum-steamwoven/issues/6788). The transform itself is [TI5, TI5b to TI5f](technology.md) and [TZ58](scripts.md); this page adds what the creature-into-item branch does. Read again in the decompiled C export of the retail 1.0.7.4 executable (0x447220, case 0x28; no oracle run); the scripts are read from the installed data.

| ID | Question | Answer | Verdict |
| --- | --- | --- | --- |
| R6788-1 | where the item lies | The new object is made on the old object's own location (0x4ED8B0). It is put into a holder (0x4617F0) only when the **old** object was an item (types 5 to 14) that somebody held (0x4612A0). A creature has no holder, so its item lies on the creature's tile. The case asks neither the hero's pack, its weight nor a fight or a round: a full bag changes nothing, and the hero picks the item up as any other. | In the original |
| R6788-2 | what the item keeps | The creature's hit points in percent (0x4AB400), as damage `(100 - percent) * maximum / 100`, at most maximum - 1 (0x43D5A0, 0x43D530). Fatigue is read and written for critters only; an item becomes a creature at full fatigue. The rotation of the picture is written only where the art class has one, which an item's has not. | In the original |
| R6788-3 | whether it is a death | No: the old object is destroyed (0x43CCA0), not killed. No experience, no body, no dying script; a destroy script, where one is attached, runs first (F6). What it held goes with it, but for items with the invulnerable flag (TI5b F4). | In the original |
| R6788-4 | the talk scripts | 29018 (Clockwork Decoy): transform into 15116, return. 30301 (Medical Arachnid), 1023 (Mechanized Arachnid 28480), 1344 (28481), 30009 (28482): disband the attachee, transform into 15212, 15066, 15092 and 15133, return. All return "skip default", so no window opens. No line asks for a fight. The numbers in the scripts are 20 less than the prototype files. | Original data |
| R6788-5 | Steamwoven | `AreaUseScriptHost.ItemOfCreature` and `ApplyTransform`: as above in both rule modes, no switch. A creature of our own table gives its own item (`OwnPrototypes.TakenBack`): 990191 gives 15191, 990193 gives 15190. The share of hit points goes both ways (`ItemShare`, `CarryItemShare` for the thrown item). The AI host lets the creature go in the same frame, so a round goes on. | Steamwoven |

**Reach.** With the weapon ready a click on a follower is refused and one on another creature is an attack, as in the original; the talk needs the weapon put away, on the pad too (A says Talk). A talk that was asked for before a round begins still gives the item.

**Limit.** An item planted on such a creature is lost with it, as in the original.
