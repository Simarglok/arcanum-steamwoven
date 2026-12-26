# [FR-MAGIC-008](../combat-magic-tech.md#fr-magic-008) — A summon creates a linked effect with a limited duration/scope

Status: Partial — in the viewer

## Implemented

The summon components in the spell records are researched.

ARC-RES-101 (exe read F1, [SUM1–SUM16](../../research/ledger/spell-runs.md#summon-component-and-the-objects-it-creates-arc-res-101)): of the 42 installed Summon components 25 create scenery from seven prototypes (the Fireflash flash, five pieces of Wall of Fire, clouds, fog, walls), 17 create creatures;

there are no items, eye candy objects or other types.

The created object has no timer of its own: it is removed by the record's rows (`Destroy` on `Tgt_Summoned` in CALLBACK or END_CALLBACK) and by Dispel, which ends the run.

The E1-c1 base (ARC-DEV-359): the session creates, saves and hosts a creature by prototype (`oid:critter:n`, a row by the original's creation rule OM13/OM16, a resident NPC of the map, the AI host starts it with a deferred first tick); E1-c2 (ARC-DEV-370): the viewer draws it with a body from the prototype's art, steps and turns it with the AI engines, highlights it under the cursor, lays it down when fallen and removes it on destruction (smoke `created-critter`);

script action 52 creates creatures too (ARC-DEV-371, E1-c3: the tile "branch crack" 1629 creates eight, each with the encounter flag 0x20000, a location notice, smoke `script-critters`), the inventory of a created creature (ARC-DEV-386, E1-c4: a created holder in the seed of the session map, the restock body at creation RK16/RK17 and the best equipment, loot from the corpse; smoke `script-critters` on a real prototype with an inventory source), Summon of creatures is E1-e (ARC-MAGIC-053, [SUM17–SUM22](../../research/ledger/spell-runs.md#summon-component-and-the-objects-it-creates-arc-res-101)): the component picks the prototype by `Proto:` or by the list `List:` (table 0x5B0ED8: weighted, or by the caster's aptitude), creates the creature on the target tile hidden (`OF_DONTDRAW`), summoned (0x4000) and without pickpocketing, the record lines (ObjFlag with mind control and joining the hero's party, EyeCandy, CALLBACK, END_CALLBACK) show and remove it, the death of the summoned ends the run (0x459740), a creation event is queued (TG9), smoke `summon-undead`;

E1-f (ARC-MAGIC-1169, [SUM23](../../research/ledger/spell-runs.md#ai-redirect-and-the-npc-summoners-side-arc-magic-1169)): an NPC summoner's summon takes its faction and alignment, and the AIRedirect component (Animal Lure) turns the NPCs near its target on it through the AI host ([AR1–AR4](../../research/ledger/spell-runs.md#ai-redirect-and-the-npc-summoners-side-arc-magic-1169));

since ARC-RENDER-5618 a summoned air elemental is drawn (the original's missing-art repair of its stand, MA1, smoke `created-critter`); since ARC-RENDER-5700 a created critter stands at its row's object scale before its first animation (same stage); not built: `Clear_Faction:` and `Palette:`, the concealed start (SUM19), the summon as the NPC summoner's follower (#1833), the marking of its carried items (#1834).

The E1-a base (ARC-DEV-347, #924): the session creates, saves and destroys scenery and eye candy objects by prototype (`scenery:n`, `eyecandy:n`, schema 85), carries the summon facts on the created object (spell flags, summoner, run), the objects are drawn and chosen by the viewer (see-through scenery is not chosen).

ARC-DEV-352 (slice E1-b): the Summon component creates scenery by the prototype `Proto:` + 20 on the tile of each passed row of the list (SUM1–SUM4): the Fireflash flash (4070) only on an empty tile of the strike, five pieces of Wall of Fire (4051) along the wall line; the object is marked as summoned (0x4000), its summoner is the run's parent, it is in the run's summoned list (`Tgt_Summoned`, new ones first), a freed run slot releases the list.

Destroy on `Tgt_Summoned` destroys the summoned; the eye candy callbacks (EC11, EC14) work: Fireflash waits for the animation's action frame and in CALLBACK removes the flash, a wall in END calls END_CALLBACK at once (the record has no art) and removes all pieces together.

A wall piece is a loop of goal 77 in the viewer: it animates and burns the tile with the summoner as the source (the summoner and the NPCs led by a PC summoner do not burn, stat bonus 16, the victim's AI hears the attack); a piece without a source burns everyone.

Smoke stages `summon-flash` and `summon-wall`.

Creatures are summoned, follow the summoner and go when the spell ends, and Dispel ends a summons (ARC-MAGIC-034).

ARC-MAGIC-5460: the pieces of Wall of Stone and Wall of Force block the plans and steps of the hero, companions and NPCs by their prototype's flags until the spell ends ([CPB1–CPB4](../../research/ledger/spell-runs.md#created-pieces-that-block-arc-magic-5460); opt-in `QuestScenarioWallsBlockRealDataTests`).

ARC-MAGIC-5489: area damage hurts and breaks the pieces of Wall of Stone; a broken piece still blocks in Original and is gone in Steamwoven (CPB3, CPB5; opt-in `QuestScenarioWallBreaksRealDataTests`).

A created scenery covers in the line of fire of the hero, an NPC, a throw and a cast as a map scenery with its flags does (ARC-MAGIC-5490, CPB6; opt-in `QuestScenarioWallCoverRealDataTests`).

A created critter is on that line from its creation on, before its first step too (ARC-MAGIC-5547, CPB6).

A missed shot or throw that crosses its tile can strike it, as a map NPC (ARC-MAGIC-5585, [PF6](../../research/ledger/combat.md)).

A missed shot does not meet an NPC that is switched off, destroyed by a script or on another map (ARC-MAGIC-5632, PF6).

A shot that hits treats a companion, a map NPC and a created critter alike when it is switched off or destroyed in flight: the shot flies on, in Original it strikes (ARC-MAGIC-5714, PF16).

The second arrow of a pair at a corpse, a broken container or a switched-off scenery hits it as in the original, in Original only (ARC-MAGIC-5736, PF17).

A created critter near the hero is in the turn-based round's scan with its own subturn, listed by when it entered its sector (ARC-MAGIC-5586, ARC-MAGIC-5646, TB13, VL10).

A script's critters in vicinity list the created critters of the shown map (ARC-MAGIC-5587, VL9).

A living created critter holds its cell for a step and a route from its creation on, as a map NPC (ARC-MAGIC-5584, CPB1).

The hero's throw pressed on a living created critter is a throw at it (ARC-MAGIC-5630, TT6).

A shot or throw of a created critter, and an NPC's at one, flies as a map NPC's and goes on after a load, as the hero's at one does (ARC-MAGIC-5631, PF2); an NPC throws whatever it holds, also an item handed to it, picked up or made for it (ARC-MAGIC-5723).

Smoke stages `summon-undead`, `summon-wall` and `summon-flash`.

## Left

Experience and guilt for the burning of a piece do not go to the summoner (no issue).

A component with `Clear_Faction:` or `Palette:` is refused; no installed record has one.

## Documents

[Magick research](../../research/magic-core-evidence.md), [Magick implementation plan](../../research/magic-implementation-plan.md), [Summon: what is created (ARC-RES-101)](../../research/ledger/spell-runs.md) The look of created scenery (ARC-MAGIC-054, [note](../../research/wall-of-fire-look-magic-054.md)): the body of a Wall of Fire piece is drawn with the blit flags of its prototype (additive 0x10), like map bodies;

5 pieces on open ground, confirmed by the owner in the retail game (2026-11-12); blocking terrain drops pieces (ARC-MAGIC-055).

ARC-MAGIC-1841: the mind control line of a creature summon joins the summoned to its caster whoever it is, so an NPC summoner's summon is its forced follower (its leader chain and group, SUM24), leaves it at the end, and the NPC's summon list is not tried again while it lives (SupportRules reads the followers).
