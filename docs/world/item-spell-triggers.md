# Item spell triggers (ARC-MAGIC-020)

Status: **Implemented bounded component; the viewer passes the triggers on wear and take-off (ARC-UI-015), its cast host knows the hero's items (ARC-UI-016) and the shown map's NPCs' and fires its own life steps' item events (ARC-UI-031); the viewer's attacks, its other life steps and the dying animation's end fire nothing yet.** Work items ARC-MAGIC-020, ARC-MAGIC-022 and ARC-MAGIC-023 (2026-10-28), the first parts of the shared
item trigger slice of [FR-MAGIC-011](../requirements/combat-magic-tech.md#fr-magic-011) ("Outside this plan" of the
[magic implementation plan](../research/magic-implementation-plan.md#outside-this-plan)). Behaviour is the 1.0.7.4 executable's,
read twice ([ledger IT1–IT10](../research/ledger/spell-runs.md#item-spell-triggers-arc-magic-020), [IC1–IC6](../research/ledger/spell-runs.md#combat-and-life-item-triggers-arc-magic-023)); the item spell fields and the
technology side are the [tech devices](tech-devices-runtime.md) contract's (DV1–DV3).

This slice runs an item's spells on its **wear and unwear** and (ARC-MAGIC-022) its **use, pickup and drop** and (ARC-MAGIC-023) the **damage step of the hero's attack on an NPC** through the [cast host](spell-cast-host.md),
and saves the charges the spells spend. The other events are later slices (see [Not ready](#not-ready)); the use is read in ledger
[IU1–IU10](../research/ledger/spell-runs.md#item-use-and-moves-arc-magic-022).

## Rules (`ItemSpellTriggerRules`, Simulation)

- **Slots.** An item has five spell fields (0x64..0x68; 10000 none) and a charge count (0x69; negative unlimited, 0 none). The walk
  takes the slots in order and stops at the first 10000, so an empty slot 0 fires nothing (IT1).
- **Match.** A slot fires when its record's `ItemTriggers:` mask, read for the slot's whole value, shares a bit with the event's
  mask; the run's spell is the value's low byte (LM7).
- **Chance** (`Fire` only). A mask with a chance bit rolls d100 (label `magic.ItemTriggerChance`) and fires at or below Rare 10,
  Uncommon 20, Common 40 or Frequent 66, the first bit in that order (IT2).
- **Aim.** The other object (`Target_Attacker`, so `Item_Used`), its weapon or armour slot, nothing for the melee bit alone, the tile
  for `Parent_Atks_Location`, else the holder (IT3). No target object and no tile start no run.
- **Fire** (0x4CB830): each firing becomes a run without the casting goal (goal 73), with the event's mask as the run's triggers, which
  gate the record's components (IT4).
- **Withdraw** (0x4CBFF0, unwear and drop): no chance; per match the first run whose parent is the holder, whose target is the holder
  and whose spell is the slot's is interrupted (the source is not compared, IT6), then the spell runs again at the holder with the
  event's mask and the casting goal (IT5).
- Event masks for every wrapper are constants of the rules (IT7); the wear, unwear, pickup, drop, item used and the damage step's
  events have callers here.

## Session (`SessionSpellCaster`, `SessionItemTriggers`)

- **Items as objects.** A cast host built with an item lookup (`Func<string, SessionItemSpells?>`: entity, holder, type, slots,
  charges, complexity and, since ARC-MAGIC-022, the item flags; `SessionItemSpells.FromCombatFields` for original data) answers an item its holder carries as an object at
  the holder's location with the inventory flag, owner the holder. Its run object is not a critter; it pays as an item (charges, the
  payment's item branch); a record with `ChargesFromCells:` takes the cells of the hero's stack for an item the hero holds (TC1 need
  from the item's complexity).
- **`StartItemSpells`** fires an event for one item and holder and starts the runs: source the item, parent the holder, the item power
  `EquipmentRules.EffectivePower` for the invocation check, `SkipCastGoal` and the event mask as triggers. Outcomes: started, no
  target, not ready (an attacker's worn weapon or armour), refused (the creation's answer kept).
- **`WithdrawItemSpells`** interrupts the matching run (`SessionSpellRunActionKind.Interrupt`) and starts the recast with the casting
  goal.
- **`SessionItemTriggers`** (`ISessionItemTriggers`) joins a host and its combat world for the session's moves: `Supports` (the host
  knows the item as the hero's; its charges are saved, see [Saved state](#saved-state-arc-magic-022)), `Fire`, `Withdraw`. It plays each started run's goal at
  once: the goal's start (`StartGoal`, 4 action points in a turn-based round), then the release (`Release`, its BEGIN). No eye-candy
  art paces it. A withdrawal's recast ends its goal (`EndGoal`). A fired run's goal 73 has no end node: when its start refuses, the
  original leaves the run in its slot, never begun (IT10); both rule modes free it unpaid (owner decision 2026-10-28: a slot leak,
  fixed without a switch).
- **Equipment.** `Equip` and `Unequip` take an optional `ISessionItemTriggers` of the same session. Without one, as before
  ARC-MAGIC-020, an item with item spells is refused (`ItemEffectUnsupported`), and so is a move of an item that is the source of a
  run in the table or (ARC-MAGIC-022) that carries the item spells mark. With one, an item with spells moves when the host supports it; the unwear of the item when it
  left another slot and the unwear of the occupant it displaced run inside the removals, each before its wield-off point 25
  (ARC-SCRIPT-4286, ledger BTO9; also when the occupant's insert check refuses and the move rolls back), then after the move (and its item event
  scripts) the item's wear (`EquipmentMutationResult.ItemSpells`); `Unequip` and the drops of a worn item run the unwear before points 25 and 28.
  A rolled back move fires no wear.

## Saved state (ARC-MAGIC-022)

- **Charges.** The payment's item branch spends one of a positive charge count when it commits and sets the item's magical flag
  (0x4) with it (0x450420, ledger DV1). The cast host saves that spend: `SpendItemCharge` keeps the charges left by entity
  (`QueryItemCharges`; the item's own field is the baseline until the session holds a count), and the host's item lookup reads the
  saved count and, for an item with a row, the magical flag (`SessionItemSpells.Magical`). A row is only made by a spend, so it also
  stands for the flag; it goes with the item when the session deletes it. The original also sets the flag when the payment is only
  asked (a cost check) for an item with charges; that is not visible, because an item can only reach 0 charges by a spend that
  sets the flag, and the flag is read only at 0 charges (the use's spell path, the AI's fail-chance predictor RS6).
- **Mark.** A worn item that carries item spells and was worn through a trigger host keeps the mark `SessionWornItem.ItemSpells`;
  without a host `Equip` and `Unequip` refuse a move of a marked item or occupant (`ItemEffectUnsupported`), so a loaded game (whose
  runs are not saved, MT9b) still takes the item off through a host and runs its unwear. The other ways a worn item leaves run no
  executor yet and refuse a marked item: the attack with a wielded "default throws" weapon and a script's "destroy item named" (`ItemEffectUnsupported`, #6501; no installed item reaches either). A first break still takes it off without its unwear (not ready).
- **A drop the hero did not ask for (ARC-MAGIC-6327).** A critical hit, a crippled arm and a spell's Disarm drop a marked item of the hero as any
  other, through the host's standing executors (`GameSessionOwner.StandingItemTriggers`, `HeroDropRemoval`), in the original's order (0x461AB0 →
  0x466E00 → 0x467860, IU9, PI2): the runs the item is the source of end (`EndRuns`, 0x457450), the unwear fires (0x4CBFC0), the item leaves the
  hand, wield off 25, the drop's withdrawal (`Drop`, 0x4CC130), remove item 28, then the placement with junk pile and decay. A refused drop
  (drop script, no-drop flag) fires nothing. Without a host the marked item stays (step `ItemSpellsUnsupported`). An unwear spell that takes the item
  away or moves the hero to another map leaves nothing to drop (step `NoItem`). An NPC's item still runs none of these steps (BTO9: no installed
  item reaches it). A Disarm's damage step runs inside the run rules, where the session refuses an action on the runs, so its spell steps wait, in the same
  order, until the rules are idle (`SessionSpellCaster.RunOrDefer`, as the item events do; also for a worn item an acid breaks): they come after the
  scripts 25 and 28 and after the next weapon is wielded, and see the item as it was in the hand. The original runs them inside the step; no installed
  weapon has a wear, unwear or drop spell, so only the end of its runs is reached.
  Reached: seven installed weapons carry item spells, and five of them stand on the maps, on the ground or carried: 6085 (5 times), 6130 (once),
  6132 (9), 6133 (9) and 6134 (16) (`SpelledWeaponCensusRealDataTests`); a main-map mage's Disarm takes 6134 from the hero
  (`QuestScenarioDisarmedHeroRealDataTests`).
- **The hero's best-items choice.** The automatic weapon switch (`WieldBestWeapon`: a worn-out or lost weapon, no ammunition) and the choice of every slot after
  a monster body ends (`EquipBest`) wield an item with item spells as a wear of the player's does: `Equip` and `Unequip` with the standing executors, so the
  choice gets its mark and its wear spells and an occupant its unwear ([R6351-1](../research/ledger/ARC-MAGIC-6351.md)). Without executors, or with ones that do not know the item, the step
  names it (`ItemEffectUnsupported`) and it stays in the pack. At the end of a Disarm the wear fires inside the run rules, so it waits as the drop's
  steps do (`SessionItemTriggers.Fire` goes through `RunOrDefer`) and comes after them, in the original's order.
- **An NPC's best-items choice.** The AI gate's re-wield, the regeneration's wield and the one after a Trait ends (`RewieldNpc`, `WieldNpcBest`) move items with item spells too, over a host that gives
  the NPC's script context: the standing executors run with the NPC as the holder, the unwear before the wield off 25 and the wear before the wield on 24 (`NpcWieldSpells`, [R6362-1](../research/ledger/ARC-MAGIC-6362.md)).
  Without executors, or for a chosen item they do not know as the NPC's, the step names it (`ItemEffectUnsupported`) and it stays in the pack; a worn one then stays on.
- **An item the hero takes from an NPC.** The purchase off a companion's doll or pack (`BarterBuy`), the theft (`PickPocket`), the loot of a body (`LootItem`), the dialog's negative `IN` (`GiveItemToPc`) and a script's transfer to the hero (`TransferNamedItem`) make the removal's steps through the
  standing executors with the NPC as the holder (`NpcTakeSpells`, [R6414-1](../research/ledger/ARC-MAGIC-6414.md)): the item's runs end and a worn item's unwear fires before the move, the drop's withdrawal follows the wield-off script. Without executors an item that is the
  source of a run is refused (`ItemEffectUnsupported`); an item an executor moved away is not taken (`StaleVersion`).
- **Batches.** The notes of an event pass are applied after the pass, so two charge payments of one pass are both made against the
  count before it; one that then finds no charge left spends nothing, where the original would refuse it.
- **Always written (ARC-MAGIC-2434).** The original's payment writes field 105 of the source it is given, so `SpendItemCharge` asks
  no tracked item (the host's item lookup names the item, whatever map seed the session has attached) and no shared budget: the
  counts have a budget of their own (`GameSessionLimits.MaxItemCharges`, 65,536), no longer part of the durability records, so a
  full durability budget cannot lose a spend. A spend is refused (and logged as `ChargeNotSaved`) only for a deleted item, the
  65,537th count or an exhausted revision counter. `RechargeItemCharges` writes the same counts and the same budget (ARC-MAGIC-2443: the recharge
  asks no tracked item either; it is refused only for a deleted item, the charge budget or an exhausted revision counter).
- Both are in snapshot schema 49 ([game session](game-session-runtime.md#snapshot-schema-62)): `durability.charges` (`entity`,
  `charges` 0..1,000,000, ordinal order, within the charge budget of its own) and each worn item's `itemSpells`.

## Item use (ARC-MAGIC-022)

`SessionItemTriggers.UseItem(item, target)` is the spell branch of the hero's item use (0x462CC0, IU1). The host runs the use's
earlier steps first, as the original does (ARC-WORLD-108: an NPC's use of an item it holds takes the same branch with the NPC as
holder; the slot-0 activation casts nothing for a caster that is not a PC, ledger NU2, so only `Item_Used` and the spend follow, the
spend out of the NPC's list, [AI host](ai-host.md#item-use-arc-world-108)): the scroll test (`SessionSpellCaster.ScrollTooHard`: a scroll's spell needs intelligence
5, 0x4B1750, and a PC is told message 13), the targeting cursor for an item that needs a target (item flag 0x100) and has none, a trap
device's own use, and the use script, which may stop the use. Outcomes: the host does not know the item (`Unknown`; before ARC-WORLD-108 any item not the hero's);
no charges and no magical flag (`NoMagic`: the reading, lockpick, healing kit and spending branches stay the host's, with their 4
action points); else `Used`, in this order (the use charges no action points; each casting goal charges its own 4 in a turn-based
round, so a goal refused there frees its run while a food or scroll is still spent):

1. **Slot 0** (0x4605E0 → the callback 0x57CE30, IU2–IU3): nothing for an empty slot (`NoSpell`; the original reads outside the
   record table, IU6) or a record with item triggers (`Triggered`). Otherwise the activation (`SpellUiRules.Activate`, 0x57BC70, IU4)
   with the holder as caster and no Shift or Alt (the interface mode change it makes is the host's): `Nothing` when the hero cannot act or the spell is disabled; a cast at once at the
   holder's tile (`AtCaster`, the use's target unread); otherwise, whether the cursor would open or the action points refuse, the cast
   at the use's target (`AtTarget`). Both go through `SessionSpellCaster.CastAt` with the item as source (IU5: the holder is the
   parent, the power it draws from the item; an item source skips the cost check), and the casting goal plays at once with its end,
   so the BEGIN's payment spends the item's charge (saved, see below). A spell aimed at an inventory item (`InventoryTarget`) is not
   ready: nothing is cast, where the original opens the inventory and casts at the use's target.
2. **Item used** (0x4CBF70, IU7): the executor with `ItemUsed` (0x1000) and the use's target as the other object; its runs play as
   the other executors' (goal 73).
3. **Spend**, food and scrolls only (`SessionSpellCaster.SpendUsedItem`): the session deletes the item (`GameSessionOwner.DestroyUsedItemWithLines`,
   refused for an item the hero does not hold or wears, that is not food or a scroll, or past the durability budget), then the source
   of every run whose parent or source is the item is cleared (0x4574D0, IU8; the original clears first, and nothing reads the runs
   in between); a refused deletion clears nothing. Its destroy script is the host's. A scroll is spent whatever its slot-0 cast did.

The installed uses ([census](#installed-data)): 84 scrolls (69 cast at a picked target, 13 at once, 1 at an inventory item, 1 through
`Item_Used`), 43 food items (41 `Item_Used` potions, 2 at a picked target), 3 weapons with 20 charges and one unlimited (at a picked
target), and 22 items with unlimited charges whose slot 0 has item triggers (wear items and `Item_Used` devices).

## Pickup and drop (ARC-MAGIC-022)

The hero's inventory moves take an optional `ISessionItemTriggers` like `Equip` (results in `InventoryMutationResult.ItemSpells`):

- **Pickup** (0x4CBAA0 from the insertion 0x466640, IU10): after `PickUpItem`, `LootItem`, `GiveItemToPc` and `TakeItemFromNpc` moved
  an item into the hero's list, the executor fires with `ItemSpellTriggerRules.Pickup` and the hero as holder (after the move and its
  scripts; in the original after the item is listed, before its insert-item script). An ammunition item merged into a stack is
  deleted and fires nothing, as in the original.
- **Removal** (0x467860, IU9, [R5784-4](../research/ledger/ARC-RES-5784.md)): when the hero's item goes to an NPC or a container (`GiveItemToNpc`,
  `GiveItemToContainer`, the sales `BarterSell` and `BarterSellWorn`), the steps run at their places through the caller's executors or the
  standing ones (`NpcTakeSpells` with the hero as the holder): the runs the item is the source of end by event, unless technological or with item
  triggers and no maintenance period (0x457450), and a worn item's unwear fires before the move; the drop's withdrawal (0x4CC130) follows the
  wield-off script. A refused move runs none of them; an executor that takes the item away ends the move (`StaleVersion`, nothing paid).
  Without executors a source of a run or a marked worn item is refused (`ItemEffectUnsupported`). An ammunition item merged into the
  recipient's stack is deleted with the move, or after its scripts when it has any; no installed ammunition carries item spells.
  A dialog's refused hand-over of the hero's own item (TK2, `SettleRefusedHandover`) makes the same steps through the standing executors before the item is destroyed (0x43CCA0) or laid on the NPC's cell (0x466E00, 0x466E50): both
  ends go through the same removal ([R6488-1](../research/ledger/ARC-MAGIC-6488.md)). A step that takes the item from the hero, or moves the hero to another map, leaves nothing to settle and the dialog goes on.
  The game does not reach it until [#6504](https://github.com/Simarglok/arcanum-steamwoven/issues/6504): its dialogs hand over with a check that accepts every item. A follower's item (`SettleRefusedHandoverOf`) runs no spell steps yet and is refused as the source of a run (same issue).
- Without a host the moves run no executor; no installed record fires on a pickup or a drop (census), so only the removal's ending
  of runs is visible in the installed game. No viewer or dialog caller passes a host yet (the viewer's pickup and loot, the dialog
  `IN` port).

## Combat events (ARC-MAGIC-023)

The combat and life wrappers each walk their parent's worn items (slots 1000..1008 in order) and call the executor with the event's
other object (IC1). `ItemSpellTriggerRules` (Simulation) holds them as rules:

- **`DamageStep`** lists the wrapper calls of one damage step (0x4B4390, IC2) on a critter, in its order: nothing for an invulnerable or
  already dead critter; **stunned** (the target's items, other the attacker) for a stun effect on a critter not yet stunned without a
  knockdown or knockout, before the stun's own start, so also when that start fails; for a knockdown or knockout **going unconscious**
  (the target's, other the attacker) and **target going unconscious** (the attacker's, other the target); **going unconscious** with no
  other object when the step takes a conscious critter to 0 fatigue (0x45D5A0, IC4: it reads the fatigue only, so also when the hit
  kills); **dying** with the kill's damage source (IC5) when the critter dies; then, with an attacker, **parent hit** (the target's,
  other the attacker) and **damages opponent** (the attacker's, other the target).
- **`WornCalls`** is a wrapper's walk: one call per worn item with the event's mask; for damages opponent each item takes
  `Parent_Dmgs_Opponent` then `Target_Hit`, and the attack's weapon also `Parent_Dmgs_Opponent_W_Item` (0x4CBE70).
- **`MeleeHit`**: the parent hit carries `Target_Attacker_Weapon_Melee` for an attack entry's context (never a spell's damage) whose
  weapon is none or has a reach of at most 1 (0x4CBAD0). Since a slot fires on any shared bit, the bit changes only which records with
  that bit alone fire, and those start no run (IT3).

The session fires them for the hero's attack on an NPC (`AttackCritter`, `LandShot`) through `SessionAttack.ItemTriggers`, a trigger
host of the same session (the viewer passes the map's cast host in `CritterAttack` since ARC-MAGIC-060: a melee swing and a shot's strike fire; before that no damage step of the viewer's attack fired an item event, so no weapon, armour or cell weapon fired in play) (`ISessionItemTriggers.Fire` now takes the event's other object, the aim of `Target_Attacker`); the executor
calls and their results are `SessionAttackResult.ItemSpells` (`SessionItemTriggerFiring`). ARC-MAGIC-1188: an NPC's attack fires the same step (0x4B4390 serves any attacker, IC1–IC2): `SessionNpcAttack.ItemTriggers` and `SessionNpcThrow.ItemTriggers` (the AI host passes the map's cast host); the NPC is the attacker and the kill's damage source, its victim the hero (its worn items as the session holds them) or another NPC (the host's worn items); the parent hit's melee bit reads the NPC weapon's reach (an unarmed bite is melee, a bow or a throw is not); the wielded weapon, or the thrown item, is the context weapon of "damages opponent with item"; the same order and the same StillWorn filter (the attacker's side too) as the hero's; a critical self-hit fires none of these. In the step's order, they fire after the
life and experience steps: the stun's and the knockdown's walks (and a going unconscious the knockout caused) before the attack's
critical drops and wear, so over the NPC's items as the host passed them (`SessionAttack.TargetWorn`), the others after them, over the
NPC's items without those this attack's drops or breaks took off (IC3); the hero's items walk as it wore them before the attack's
weapon wear. The host plays each run's goal at once, so a run begins (and its BEGIN acts) before the next executor call. The
context's weapon is the wielded weapon, or a shot's item (kept with the shot: the weapon wielded at the shot, or the thrown item,
which the hero no longer wears); the melee bit reads the reach of the weapon the swing or the shot carries (a throw keeps the
weapon's reach). An NPC's items fire only when the host's item lookup knows them, with their holder the NPC; their spent charges are
saved by entity as the hero's are.

Not fired here: a critical miss that hurts the hero (its damage step's context is not read), an attack whose experience or item step
the session refused (from that step on), the damage step without a host or (for the NPC's items) without the host's item data.

## Life events (ARC-MAGIC-024)

Every life step of the session calls for the item events it makes (`SessionLifeResult.ItemEvents`, `SessionItemEvent`: the event, its
parent, its other object), computed by the rules and fired by the host; the session fires none by itself:

- **`LifeStep`** (the fatigue setter 0x45D5A0, IC4, IC7): a step that takes a conscious critter to 0 fatigue fires its **going
  unconscious** with no other object. It reads the fatigue only, so a step that also kills fires it too. Every life call carries it:
  the spell payment, a run step's fatigue in combat mode, the overexertion, the encumbrance drain, scripts' damage and kills.
- **`SpellDamageStep`** (DH1, IC8): `ApplyDamage` with `SessionDamageParties` (the attacker and the damage source the kill credits)
  gives a damage step's calls (`DamageStep` with no melee bit and no weapon). The cast host passes the run's parent as the attacker
  and its other object, else its parent, as the damage source (since ARC-MAGIC-025 a run's other object is the executor's attacker
  global: the attacker of an attack start's first worn item and of an attacks a location, IC10). `ApplyDamage` without
  parties (a script's damage, a critical miss that hurts the hero) gives only the fatigue setter's call, which needs no context.
- **`DyingEnd`** (0x42FF40, IC5, IC7, DE1–DE3): `QueryDyingEndItemEvents` gives a dead critter's **dying** with no other object. Since
  ARC-MAGIC-3592 the hosts ask at the dying goal's last node, through `SessionSpellCaster.DyingAnimationEnded`: an NPC's goal 31 in
  `AreaAiHost.DyingFinished`, the hero's in `AreaHeroRunsHost` when its dying run ends by its own step (the fall played out, already
  lying, or one the viewer cannot play). A dying run cut short (interrupted, destroyed) never reaches the node and fires nothing; a
  critter alive again by then fires nothing; without a cast host nothing fires. The original's guard on run flag 0x200 is not built:
  nothing in the retail game sets it. A kill with a killer has fired dying with the killer already, so such a critter fires it twice:
  the original's behaviour in both modes, without a switch, since no retail record uses `Parent_Dying`
  ([rule modes](rule-modes.md), revisit in [#3627](https://github.com/Simarglok/arcanum-steamwoven/issues/3627)).

`GameSessionOwner.FireItemEvents` walks each event's parent's worn items (the hero's as the session holds them, an NPC's from the
host; any other parent fires nothing) through a trigger host; it is refused (nothing fires) from inside the run rules and during an
event pass. The cast host (`SessionSpellCaster`) fires the events of its own steps through its `ItemTriggers`: a spell's damage
step (applied while the run rules act, so its events wait), a payment's fatigue and its event passes' life steps fire after the
action's or pass's notes are applied (`Act`, `ProcessEvents`); `FireItemEvents` takes a host's own life results and
`DyingAnimationEnded` a critter's dying animation end (the dying goal's last node). The runs a firing starts play their goals at once, and the events their
damage calls for join the same firing, in order, up to 64 walks (`MaxItemEventsPerFiring`; the rest are dropped and logged as
`ItemEventsDropped`). A firing the session refuses (a host's callback from inside the run rules or an event pass) leaves the events
for the action's or pass's own firing. Without `ItemTriggers` nothing fires and the events are dropped.

MG46 (IC9): a run an item event started damages with the item's holder as the attacker, so a `Target_Hit` weapon's spell fires the
weapon again on its own damage, and two wearers of `Parent_Hit` armour answer each other, until the target dies or the charge runs
out. Original keeps it (`ItemRunDamageFiresHooks`). Steamwoven (owner decision 2026-10-28, ARC-MAGIC-025: the narrow fix) keeps every
call of such a damage step and lets each item fire at most once in a chain: the cast host tags the item events of a damage step of a
run an item event started with the run's chain (`SessionItemEvent.Chain`: its source and the items whose runs led to it, recorded
when an item event's firing starts the run), and a walk skips those items (`ItemSpellTriggerRules.ChainSkips`). So an item spell's
damage still fires every other item once (a `Parent_Hit` armour answers a `Target_Hit` weapon's spell, and the attacker's armour may
answer that), and the chain ends when every item in reach has fired. The 64-walk bound stays for the Original setting. Runs are not
saved, so a chain is followed only within the session's run table: an item run the cast host has no record for (its slot reused, or
started by a host's direct `FireItemEvents` call outside the cast host) carries only its own source.

## Attack events (ARC-MAGIC-025)

- **`AttackStart`** (0x432700 → 0x4CBD40, IC6, IC15): each swing's attack animation, after its checks and its action point charge,
  fires the attacker's **attacks an opponent** with the target as the other object. `QueryAttackStartItemEvents(attacker, target)` (test seam)
  gives the event (the hero's `PlayerEntity` or an NPC's entity as the attacker); the host asks when it starts the animation and
  fires it. A throw starts no attack animation (IC14) and asks nothing.
- **The attacker global** (IC10): 0x4CBD40 and 0x4CBDB0 put their parent in a global that the executor copies into its runs' other
  object, so the first worn item's runs of an attack start (`ItemTriggerCall.RunOtherIsParent`) and an attacks a location's runs take
  the attacker as their other object (`SpellInvocation.Other`, captured as `SpellRun.Other`; `ISessionItemTriggers.Fire`'s
  `runOther`): the damage source their kills credit (DH1) and the other party of their target areas.
- **`LocationCall`** (0x4CBDB0, IC10, IC12): every end of a projectile's flight fires the shooter's **attacks a location** with the
  projectile's item: at the struck object's tile after the hit, at the destination of a shot without a target or of a boomerang
  flying back, and at the projectile's tile at its range end. There is no walk and no type test: one executor call with the item,
  no other object and the tile (the aim of `Parent_Atks_Location`). `QueryShotEndItemEvents(shot, tile)` gives the hero's event
  (`SessionItemEvent.Item`, `.Tile`) for a shot still in flight; the host asks before the strike or end call (`LandShot`,
  `LandShotOnObject`, `EndShot`, `LandThrownItem`, `ReturnShot`) and fires it after. A thrown shot that struck already gives none:
  its strike was its end.
- **The item's own parent** (IC11): a spell an item starts runs with the item's parent (0x450A50): its holder while it is in an
  inventory, else the item itself. A host's item lookup reports an item on the map (a thrown item after its end) as its own holder;
  such an item fires for any executor parent, which only the parent aim reads.
  ARC-DEV-259 (B14): the viewer's cast map answers an object for such an item (its kind and cell from the session's entry for the item lying on
  the map, in flight excluded), whatever the item's map row says: the row of a thrown grenade still carries the carried flag 0x1000 its
  pick-up left, which had made the lookup find no object for the item and the item event end `Refused` (no run, the grenade left lying). The
  grenades of the installed data (spells 175 and 179) end their BEGIN with a Destroy component on self (0x451AF0, DS1–DS3): the item is
  deleted (`GameSessionOwner.DestroyLyingItem`), and the runs of the destroyed object end by event, lose their source or end as the
  "other" object (0x459740, DS4, applied after the outer action or pass). Their Summon component stays not ready (MT17).
- **`ItemParentCalls`** (0x4CBE70's item branch, IC13): a damage step whose attacker is an item (a spell run whose parent is the
  item) fires that item's own **target hit** with the victim as the executor's parent and the item as the other object; every other
  event of an item parent fires nothing. `FireItemEvents` takes an `isItem` test for it; the cast host answers from its map's object
  types (5..14). Such a run's source is the item itself, so in Steamwoven this target hit is always in its chain and never fires
  (MG46: the item fired already for the event that started the run); the Original setting fires it (latent: no installed record has
  both `Parent_Atks_Location` and `Target_Hit`).
- A critical self-hit (`AttackCritter`, `AttackObject`) returns its life step's events (`ItemEvents`: the fatigue setter's going
  unconscious, IC4) for the host to fire; the hero's damage step in it reads no context (IC2).

## Installed data

The census (`ItemSpellCensusRealDataTests`, opt-in `DAT_ROOT`) finds four wear items, all armour with unlimited charges and no move
scripts: 8168, 8169 and 8170 carry record 168, a maintained technology heal that pays cells (its MAINTAIN components are gated by
`Wear`), and 8207 carries record 182, whose BEGIN sets object flags on the wear and clears them on the unwear. Nothing fires on pickup
or drop. Of the combat events (ARC-MAGIC-023 census) only the damage step's are used, all with unlimited charges and no chance bit:
weapon 6130 (record 147, `Target_Hit|Target_Attacker`: a damage that pays cells through ChargeNBranch), weapons 6175 and 6179 (records
203 and 204, `Parent_Dmgs_Opponent_W_Item|Target_Attacker`: a Cast component, not executed yet, and a damage) and armour 8215
(record 87, `Parent_Hit|Target_Attacker|Target_Attacker_Weapon_Melee`: a damage at the attacker). The 14 `Parent_Atks_Location`
records are thrown items' (food 10105, 13 generic items). Of the components, Heal runs, and NoOp, TestNBranch and ChargeNBranch run since ARC-MAGIC-044 ([control components](spell-cast-host.md#control-components-arc-magic-044)): record 168 pays its cell through ChargeNBranch before it heals (its maintenance cost is 0, so the stage pays nothing). The unwear's recast of record 168 is maintained too;
its MAINTAIN aims at the run's target (the holder) and its components are gated by `Wear`, so its first tick applies nothing and ends
it, as in the original (a MAINTAIN with an empty target list would count as applied and keep the run).

## Differences from the original

| Original | Steamwoven | Switch |
| --- | --- | --- |
| The wear and unwear executors run inside the wield and unwield (0x4677B0, 0x467CB0), before the light recalculation and script points 24/25 (IT8). | The unwear executor of a take-off (`Unequip`, the break's take-off of a hero's or NPC's item) runs before the item's points 25, 28 and 21 (ARC-SCRIPT-4273, ledger BTO4). The wear executor and the unwear of a swap or a drop still run after the move and its scripts (found: [#4286](https://github.com/Simarglok/arcanum-steamwoven/issues/4286)). Two installed armour objects carry both an unwear spell and a take-off point; neither script reads what the spell changes (BTO7). | — (order of the session's move) |
| A fired run whose goal 73 refuses at its start stays in its slot, never begun (IT10). | Freed unpaid in both modes. | none (owner decision 2026-10-28: fixed in both modes) |
| The casting goal's release waits for the caster's eye candy (EC7). | The goals of item spells are released at once. | — (presentation, not ready) |
| The damage step's executor calls run inside the step, and their goal 73 runs begin after it (IC2). | The stun's and knockdown's calls run before the attack's drops and wear, the others after them, each walk over the items as they were at its point (IC3); each run begins at once, before the next call. | — (order of the session's attack and the goals played at once) |
| The attacker's damages opponent walk comes before its weapon wear, so a weapon this attack's wear breaks still fires (IC2). | The hero's walk names the weapon, but the host no longer knows it as held once the wear broke it, so it fires nothing. | — (not visible: no installed weapon carrying combat triggers breaks in one hit) |
| The kill's dying event waits for the victim's dying script (point 12), which may stop it (IC5). | It always fires: the session runs no dying script. | — (scripts are the host's, not ready) |
| A firing's runs begin a frame later each (goal 73), so an item chain (MG46) spreads over frames. | The goals play at once and their events join the same firing, at most 64 walks; the rest are dropped and logged. | none (technical bound) |
| A spell's damage step calls the item wrappers inside the run's processing (IC8). | Its events fire after the run's pass and notes, in the order queued: the runs' damage steps of an event pass first, then the pass's other life steps (the encumbrance drain), then the payments of its notes. | — (order of the cast host: the session refuses a run start while the run rules act) |
| A run an item event started fires its parent's items again on its own damage (MG46, IC9). | Each item fires at most once in a chain of item spells; every other item's answer stays (owner decision 2026-10-28, ARC-MAGIC-025). | `ItemRunDamageFiresHooks` |
| A projectile's end fires its attacks a location inside the flight, after the end and the hit (IC12). | The host asks for it before the session's strike or end call and fires it after; a thrown item's strike and landing, which the session splits, give one event. | — (order of the session's projectile calls) |
| An item use's empty slot 0 on the spell branch reads a record outside the table (IU6). | Nothing is cast. | none (technical bug, fixed in both modes; owner rule 2026-10-28) |
| A used scroll whose slot-0 spell targets an inventory item opens the inventory and is cast at the use's target (IU4). | Nothing is cast and the scroll is still spent (one installed scroll). | — (not ready: inventory targets) |
| A used food or scroll has its runs' sources cleared before their goals play, so their BEGIN finds no source and charges nothing. | The goals play at once, so the item pays its charge before it is spent and deleted. | — (not visible: the item is deleted; no installed food or scroll reaches the spell branch with no charge left) |

## Not ready

- The other inventory moves run no pickup or removal executor yet: barter (a purchase fires no pickup), a critical drop of an NPC's item, items placed or created on the ground by the session, the NPCs' own inventories and the other items scripts move
  (their pickup and drop fire nothing in the installed game; the removal's ending of runs is missing there). Picking such an item up
  again through `PickUpItem` or `LootItem` fires its pickup.
- The item use's other branches (reading, lockpick, healing kit, food and scroll spending without magic) are the host's own calls
  (`UseWrittenItem`, `PickLock…`, `HealWithItem`); no viewer action calls `UseItem` yet. Spells aimed at an inventory item through a
  use, and an NPC's use (the activation refuses a holder that is not a player's PC, SU1) are not ready.
- The item events of an NPC's attack (ARC-WORLD-092's `AttackByNpc` fires no damage step events yet). The viewer's cast host has
  its item lookup and its `ItemTriggers` since ARC-UI-031 (below), but no viewer caller fires the life results the viewer makes
  itself (running, overexertion) or asks for the attack start's and the shot ends' events, and the viewer does not report the
  dying animation's end. The 14 thrown items with
  `Parent_Atks_Location` fire nothing yet: the session throws only a wielded "default throws" weapon (the throwing dagger 6072),
  and the AI's throw goal is not hosted. The projectile ends' script points (7, 8, 0x22, 0x23) run no script. The aims at the
  other's worn weapon or armour stay not ready (no installed record uses them).
- Hotkeys (0x57C080, IP7–IP9) and spells aimed at an inventory item; the weapon's spell pane (0x57C040) is in the viewer since
  ARC-UI-016 ([spell cast host](spell-cast-host.md#the-weapons-spell-pane-arc-ui-016)).
- The best-items choice at the start of a new game (`EquipBest`, `WieldStartBest`) skips items with spells: it runs before any cast host exists.
- A first break of a marked worn item takes it off without its unwear (0x4CBFC0), and its runs keep the item as source.
- The viewer's inventory window (ARC-UI-015) passes `SessionItemTriggers` over the shown map's cast host to `Equip` and `Unequip`;
  the session's runs are not saved (MT9b), so a loaded game wears its items without their runs. The cast host's item lookup
  (ARC-UI-016, ARC-UI-031) knows the hero's kit items (their prototypes' fields), its taken items (their object rows) and the items
  the shown map's NPCs hold now (their rows, with the NPC as holder, `AreaCombatHost.NpcItemSpells`); a carried row is placed at its
  holder through that lookup (`AreaSpellCastMap.Object` answers none for the inventory flag 0x1000). It is built with its
  `ItemTriggers` (one `SessionItemTriggers`, the same the window's moves and item use pass), so its own spell damage steps, payments
  and event passes fire the worn items of the hero and the shown map's NPCs. Made items an NPC holds read their prototype's spells, and the items of a companion from another map are found by identity and stand where it stands. NOT READY: a container's items (no executor reaches them). A ground row the hero took and then gave to an NPC still answers as a map object at
  its old cell (the row's cell is not moved, an older gap). A carried NPC item the session destroyed or a critical hit dropped is no
  object at all (as the hero's are), so a run aimed at it does not see it gone. The headless `QuestScenarioCastRealDataTests` (ARC-DEV-4773) checks it before its first
  cast (every item the map's NPCs hold is known as its NPC's and stands at it) and records that cast's executor calls (every NPC
  item walked known as its holder's).
