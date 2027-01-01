# Our own prototypes

Status: **Implemented bounded component** (ARC-TECHNOLOGY-6775, ARC-TECHNOLOGY-6636, ARC-TECHNOLOGY-6788, ARC-SCRIPT-7001). What the game adds to the installed prototypes: items that lie dead in the original, creatures of our own and the medallions the masters in Tulla give again. Not taken from any patch; nothing is written into the player's files.

`OwnPrototypes` (`Arcanum.Data/Objects`) is one small table of numbers. Each row is **derived from installed prototypes** when a prototype record is read (`PrototypeRecords.Read`, the one reader behind the throw, the art, the AI, the name, the sounds and the save), so no rule asks for an item number. The rows of a mod would go here; no file is read for it yet, and the table is no plugin interface.

## Rows

| Row | What it says |
| --- | --- |
| `OwnItemRow` | An installed item takes the scripts, the item flags and the generic flags of another installed item. Where the script it took makes one creature, it makes ours instead (`OwnPrototypes.Made`, asked by the run of a thrown item), and where the talk script of ours names the item it acts as, it gives its own back (`OwnPrototypes.TakenBack`, asked by the transform of a talk; [R6788-5](../research/ledger/ARC-TECHNOLOGY-6788.md)). |
| `OwnCreatureRow` | A creature of ours: an installed creature under our number, with the description of an item as its name (known and unknown). `DeathCharge` is the item that goes off at its death, `Spent` the creature it is afterwards. `FollowsAs` is an installed follower whose internal name, scripts, AI values and Speed it has; `LitBy` an item whose light it gives off; `NeverFights` sets the NPC flag NO_ATTACK and the critter flag NO_FLEE. |
| `OwnNamedItemRow` | An item of ours: an installed item under our number with its own name, description and pictures, identified, of the complexity given, without worth and without scripts of its own beyond the model's. |

| Number | Row | Derived from |
| --- | --- | --- |
| 15191 | the item of schematic 5060, Explosive Decoy | acts as the Clockwork Decoy item 15136 (script 29017); its creature 27411 becomes 990191 |
| 990191 | the Explosive Decoy, standing | creature 27411 (internal name 6719, which the AI treats as a decoy), named as 15191; charge 15152, the Explosive Grenade that schematic 5060 uses up; spent 990192 |
| 990192 | the same after its blast | creature 27411, named as 15191 |
| 15190 | the item of schematic 5050, Illuminated Decoy | acts as the Mechanized Arachnid item 15086 (script 1022, a forced follow outside the follower limit); its creature 28480 becomes 990193 |
| 990193 | the Illuminated Decoy, following | the body, the look and the life of creature 27411, named as 15190; internal name 6400, talk script 1023, AI values and Speed of the Mechanized Arachnid 28480; the light of 15090, the Electric Light that schematic 5050 uses up |

**Medallions.** 990100 to 990115, by college: item 8075 with the name (2832 on), the description (30567 on), the pictures and the complexity 50 the map data give the medallion of that college. Two things differ from the installed one: its worth is 0, not 500, so no merchant pays for it and losing one again earns nothing; and it lacks the insert script 3030, which only turns on an object that stands switched off in the map data. `AreaMasteryMedallion` says when one is made ([DF14](data-fixes.md#fixes)).

**Numbers.** Our creatures and named items have the prototype files 990000 to 990999 (`FirstNumber`, `LastNumber`); a new row takes a free number there. A number once given is in saves and is never given another meaning.

## The player's data goes first

- An installed prototype with one of our numbers is read as it is. Our row is then not there, and neither is what depends on it: the item stays the dead one. The client's log names the clash (`own-prototypes clash: ...`, from `OwnPrototypes.Clashes`).
- An item that has a script of its own (a patched installation) keeps it, and what that script makes.
- Without a model (15136, 27411) the item stays as the data makes it.

## Death charges

`SessionSpellCaster.DeathCharges` (the cast host; the row by `AreaDeathCharges`): the first time a created creature with a charge lies dead on the hero's map while the spell rules are idle,

1. it becomes its spent prototype, so it goes off once, also when it is raised and killed again;
2. a real item of the charge is laid on the tile it stands on (its recorded place after a push, not the one it was made on) and attacks that location, as a thrown one does where it lands. The damage, the reach, the push, the anger, the guards and the experience are therefore the grenade's own: spell 175 reaches two tiles, and its area leaves out the thrower and his party ([TA6, TA7](../research/ledger/spell-runs.md)), so neither the hero nor his followers are hurt;
3. the item destroys itself in its blast. One that no spell run uses (a refused run, an executor that fails) is destroyed at once, so none is left to pick up.

At the session's limit of created items (8192) no charge can be laid and the blast is lost.

The hero is the thrower. When he is dead the creature answers for itself and nobody is credited.

**What is due is read from the session**, a dead creature that is not spent, never kept in a list. So a kill inside a spell run or an event pass goes off after it in the same call; a save between the death and the blast goes off after the load; a map left between the two goes off when the hero is back there. A blast may kill the next such creature: each is spent before its own blast, so a chain ends.

| How it goes | What happens |
| --- | --- |
| killed by the hero, an enemy, a follower, a spell, a trap, poison, a script's kill, another blast | the blast |
| Disintegrate | it kills first and takes the body away about two seconds later: the blast. Under the Original rules a target its damage does not kill is taken away without a death ([MG49](../world/rule-modes.md)): no blast |
| a script's destroy, a script's transform (the talk that takes it up again) | no death: no blast |
| the hero leaves the map | it stays there with its charge |

## The Illuminated Decoy

- **It follows** as the Mechanized Arachnid does and takes no place in the follower limit. The Clockwork Decoy's Speed 5 would leave it behind, so it has the arachnid's 20.
- **Its light** is written in the creature's own light fields, as the original saves a critter's light: extra large, the lamp's full size. The [carried light](../rendering/area-lighting.md) of a critter draws it on its body, by day and night, on every map and after a load. The installed Electric Light has no charges, so
  nothing is spent, and there is no state to keep. A dead one still shines where it lies, as any critter with a saved light.
- **It never fights.** The AI host reads NO_ATTACK from the creature's record (`DangerSetterFacts.NoAttack`): a fight or a flight it is asked for ends as no danger, also when the player orders an attack. No installed NPC stores the flag (`NoAttackFlagCensusRealDataTests`). The flag does not cover an attack scroll or wand in its own hands, which the AI may use before it is asked for a fight; it has no inventory source and as a mechanical creature picks nothing up, so nothing but a script or a planted item could give it one.
- **It is no decoy to the AI**: only the internal name 6719 is. Enemies treat it as any follower of the hero, so they may strike it.

## Limits

- Only the hero's throw makes a creature; an NPC's thrown item runs no script.
- An item row reaches the objects made from the prototype. A placed map object 15191 would keep the map's own record; no map holds one.
- No save schema change: a save holds the prototype number as before. A build without the table cannot build a creature of our numbers and leaves it out.

Evidence: `OwnPrototypesTests`, `SessionDeathChargeTests`, `QuestScenarioExplosiveDecoyRealDataTests`, `QuestScenarioIlluminatedDecoyRealDataTests`, `QuestScenarioCreatureBackToItemRealDataTests` (`DAT_ROOT`), smoke stage `created-critter`.
