# Our own prototypes

Status: **Implemented bounded component** (ARC-TECHNOLOGY-6775). What the game adds to the installed prototypes: items that lie dead in the original and creatures of our own. Not taken from any patch; nothing is written into the player's files.

`OwnPrototypes` (`Arcanum.Data/Objects`) is one small table of numbers. Each row is **derived from installed prototypes** when a prototype record is read (`PrototypeRecords.Read`, the one reader behind the throw, the art, the AI, the name, the sounds and the save), so no rule asks for an item number. The rows of a mod would go here; no file is read for it yet, and the table is no plugin interface.

## Rows

| Row | What it says |
| --- | --- |
| `OwnItemRow` | An installed item takes the scripts, the item flags and the generic flags of another installed item. Where the script it took makes one creature, it makes ours instead (`OwnPrototypes.Made`, asked by the run of a thrown item). |
| `OwnCreatureRow` | A creature of ours: an installed creature under our number, with the description of an item as its name (known and unknown). `DeathCharge` is the item that goes off at its death, `Spent` the creature it is afterwards. |

| Number | Row | Derived from |
| --- | --- | --- |
| 15191 | the item of schematic 5060, Explosive Decoy | acts as the Clockwork Decoy item 15136 (script 29017); its creature 27411 becomes 990191 |
| 990191 | the Explosive Decoy, standing | creature 27411 (internal name 6719, which the AI treats as a decoy), named as 15191; charge 15152, the Explosive Grenade that schematic 5060 uses up; spent 990192 |
| 990192 | the same after its blast | creature 27411, named as 15191 |

**Numbers.** Our creatures have the prototype files 990000 to 990999 (`FirstNumber`, `LastNumber`); a new row takes a free number there. A number once given is in saves and is never given another meaning.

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

## Limits

- Taking it up again by talking is refused, as for the Clockwork Decoy ([#6788](https://github.com/Simarglok/arcanum-steamwoven/issues/6788)).
- Only the hero's throw makes a creature; an NPC's thrown item runs no script.
- An item row reaches the objects made from the prototype. A placed map object 15191 would keep the map's own record; no map holds one.
- No save schema change: a save holds the prototype number as before. A build without the table cannot build a creature of our numbers and leaves it out.

Evidence: `OwnPrototypesTests`, `SessionDeathChargeTests`, `QuestScenarioExplosiveDecoyRealDataTests` (`DAT_ROOT`), smoke stage `created-critter`.
