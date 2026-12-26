# [FR-ITEM-018](../items-economy.md#fr-item-018) — Assembling a device from a schematic

Status: Implemented

## Implemented

The component gate and assembly are read in the exe (ARC-RES-062); assembly data are read (ARC-TECHNOLOGY-001): components 1 and 2 and a product with alternatives (prototype = base + 20) and the quantity of each schematic; the component gate, the button and assembly are implemented (ARC-TECHNOLOGY-004): own inventory only, an exact prototype, worn, broken and description-changed ones are skipped, 2000..2009 are spares, expertise ≥ −complexity;

the button: first expertise, then the item (O7 closed by a third read and the texts); the hero's assembly in the session is one transaction without losses (TC3), an item reserve (TC4), a repeated gate check (TC5), products into the inventory as created items (schema 24); checked against the exe (SA1–SA6) and on 118 schematics;

the assembly button in the schematics window in the viewer (ARC-TECHNOLOGY-005): text 2 and sound 3018 + the discipline on success, texts 0/1 on refusal; assembly by an NPC crafter (ARC-TECHNOLOGY-006): components from the NPC's list, products into its list (the ARC-WORLD-055 store), the same transaction without losses;

ammunition as components and products (ARC-WORLD-066); a product that the inventory does not accept lands on the crafter's tile (the hero's or an NPC's) in the store of items on the ground, the assembly goes through, as in the original (ARC-WORLD-070, SA3–SA5); a product keeps the complexity of its prototype, in the list and on the ground (ARC-WORLD-083, MC1).

The schematics window (`T`) is drawn in the original's look (ARC-UI-142, SW9–SW14): art 365, page buttons and tabs, the art, name and description of the record, two component slots with pictures, the assembly button with an edge by state, a lens over the world; when the art is not read a diagnostic panel remains.

The shading of an item without expertise and the art variant of an item of type 5 and 7 are by design.

A created pet joins the party and follows across maps (ARC-MAGIC-050), an NPC crafter's expertise is read (`QueryNpcTechnology`), and components outside the grid count (ARC-WORLD-1133).

Evidence: smoke stages `tech-craft` and `tech-products`, `SchematicAssemblyStateTests`, `NpcAssemblyStateTests`.

## Left

None that a player notices: a product too heavy for an NPC crafter is still taken (no issue).

## Documents

[Technology research](../../research/technology-evidence.md#assembly-0x56e720-fr-item-018-f2), [schematic data contract](../../formats/schematics.md), [assembly](../../world/schematic-assembly-runtime.md), [schematics window](../../world/schematic-window-runtime.md), [technology item scripts (ARC-RES-112)](../../research/ledger/technology.md)
