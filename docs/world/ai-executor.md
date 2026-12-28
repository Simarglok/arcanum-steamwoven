# NPC AI executor: perform, the starters and the goal machine (ARC-WORLD-086)

Status: **Implemented bounded component**, ARC-WORLD-086, NPC combat AI plan slice
[I7](../research/npc-combat-ai-plan.md#phase-1-faithful-reconstruction).
How the retail 1.0.7.4 executable carries out what an AI pass chose ([execution study](../research/npc-ai-execution.md), stage
A6; ledger [EX1–EX23](../research/ledger/npc-ai.md#npc-ai-action-execution-arc-res-066), two readers, re-read by this task:
EX21–EX23): perform's dispatch, the starters with their start gate, and the animation goals of an attack, an approach, a flight,
a back-off run and following, in real time and in a turn-based round. The rules are drivers in
`Arcanum.Simulation.Ai.AiExecutorRules` over an `IAiPerformWorld` (perform and the starters) and an `IAiGoalWorld` (the goals),
with labelled `IAiRollSource` rolls; the session stores the NO_FLEE they set. No host runs them yet: the viewer's AI host is
slice I10.

## Perform and the starters

World members are called in the original's order. Ids are the host's object ids; `AiSchedulerRules.Pc` names the local PC.

| Rule | Original | What it decides |
| --- | --- | --- |
| `Perform` | 0x4AC180 | `AiPerformResult`: the kind, the run the object keeps (a started or retargeted one with `Started`, else the current run it was given; a default-throws weapon gives the throw starter's run (goal 37) or its refusal) and a starter's refusal. In a round nothing unless it is the NPC's turn; BACKING_OFF → the back-off: I5's `BackOff` step, then on `Runs` the run to the "away" tile (goal 4, running unless encumbered; its starter 0x433C80 asks no gate, EX22), else BACKING_OFF cleared (reached, or no tile, MR15); a cast, item or skill action → its starter with the pass's choice ([action goals](ai-action-goals.md), slice I8b); otherwise by the danger state: NONE → leave combat mode, then a leaderless NPC's routine, a waiting follower nothing more, another follower the follow starter and the loyalty check; COMBAT_FOCUS → the back-off start (I5), else the grenade step and its throw starter (I8, I8b), else the attack starter with the pass's alerted sound; FLEE → perform fleeing (I5's session step) and, when it says so, the flee starter; SURRENDER → perform surrender. |
| `StartGate` | 0x4348E0 | Active; outside a round passes; in a round only the current critter, a PC always, an NPC when the cost fits its action points or its fatigue is above 35 % (`TurnBasedRules.NpcMayStartAction`). |
| `StartAttack` | 0x434B00 | Self refused; a removable "default throws" weapon is taken off and the throw starter runs with it at the target's tile (slice I8b); the gate with the weapon's attack cost; Body of Air without the elemental flag, an attack on the same target already queued (or any attack already swinging), a failed interrupt of lower-priority animations and a boomerang in flight refuse, each asking the critters on the tile to step apart (`AiTileSharerRules.StepApart`, goal 68; ARC-AI-1315); before the interrupt the tile-sharer finder (0x436720, `AiTileSharerRules.AskBlocker`) asks another living, not busy NPC on the attacker's tile to move (the larger handle stand-in, or the NPC when the attacker is the hero) and no attack starts (`AiStartRefusal.TileSharer`); an attack run still approaching another target restarts as one attack goal on the new target (inference: the original updates the running goal); the goal holds the target and the sound; running for an NPC with fatigue above 8. |
| `StartFlee` | 0x434980 | The gate with cost 0; goal 25 away from the source with the run's `Flight` flag (0x400). |
| `StartFollow` | 0x4346A0 | NPCs only; none while the leader is within 4 tiles (7 spread out); a follow, walk-near or run-near run is kept; the gate with cost 0 and the interrupt, then goal 24 walking. |
| `StartSpreadOut` | 0x436960 | The gate with cost 0, then goal 69 (no flight flag). The dialog action `SO` that newly sets the NPC flag calls it through the AI host (`AreaAiHost.StartSpreadOut`, ARC-SCRIPT-1135); the viewer's spread-out order (`CompanionOrderType.SpreadOut`) sets the flag only and does not start the goal yet. |
| `AttackPossible` | 0x4294F0 | Attacker active, not in Body of Air unless elemental, the target neither destroyed, off nor dead, and a path when the line of fire reports a foreign blocker. |
| `InReach` | (0x429960) | Distance at most the weapon's range (at least 1) and a clear line (cost below 26, no foreign blocker), as `LineOfFireRules.InReach`. |
| `RangedApproachStops` | 0x425590 | EX9: Steamwoven stops at the first tile in reach; Original only when the attack is impossible, the line clear and a weapon wielded. |
| `EscapeDestination` | (0x426A80) | The rotation from the source's tile to the NPC's (0x4B8D50) and the tile `range + 1` neighbour steps from the source in it (EX23). |

## The goal machine (`Step`, 0x423560)

A run (`AiGoalRun`) is an immutable stack of at most 8 goals (`AiGoalFrame`: goal, node, target, tile, range, sound, planned
segment). `Step` runs nodes of the top goal until one waits: a node names the next node, pushes a goal with a copy of the parent's
data (a ninth ends the run, `Overflow`), pops (the parent restarts at its first node in the same step; popping the bottom goal
finishes the run with no end step, EX21), pops two, replaces itself, restarts (the step ends), waits, chooses the end step or kills
the run. The 101st node of a step ends the owner's subturn and kills the run. The result carries the next run, the delay in game
milliseconds (0: the next frame), how it ended and the last reason code (`AiExecutorReason`, the overlay's "why").

| Goal | What it does |
| --- | --- |
| Attack (18) | Target there and not dead, else the goal pops (AG2: no end step); attack possible, else (in a round, ending the attacker's subturn) the end step; get up, unconceal (not a PC); in reach → attempt attack (19); range 1; within it with the first step clear, else push the combat approach (79); adjacent but out of reach → no way (below); Steamwoven pushes 79 there too, which walks to a cell that strikes ([ARC-AI-6288](../research/ledger/ARC-AI-6288.md)). |
| Attempt attack (19) | Reach again; the weapon's attack cost (a run that cannot pay it is killed); the world's turn to the target and attack animation; at its action frame reach again → the world's hit step (resolver, wear, missile, notification), else no hit; then the goal pops. An NPC's attack goal ends after one attack: its next attack is the next AI pass (real-time cadence, or the subturn hook in a round). |
| Combat approach (79) | Within range 1 with a clear step → pop; get up, unconceal; the attack's path (0x4280D0) or no path (below); the alerted sound once; push the ranged walk (80) for a weapon range above 1, else the melee walk (61), with the planned segment (at most 8 steps). |
| Walks (5, 61, 80) | The melee walk pops when the target left its planned tile; the ranged walk pops two when it did, or when `RangedApproachStops` (writing the weapon's range into the goals); the end of the segment pops. A next step on an occupied tile (a living critter, a spotted trap, a flight's blocking tile) waits 0..300 ms (`ai.BlockedStepWait`) and one that cannot start draws no wait but also ends the step (inference: the next frame goes on); then node 10 charges 2 and the plain and ranged walks end the run while the melee walk pops to re-plan (EX20). A paralysed or stoned walker's step is refused with no wait: the plain and ranged walks end through node 10, the melee walk's run is killed and its subturn ends, as the original's node guard does after re-planning in place (ARC-AI-5882). Under the Original switch `HeldWalkerOpensDoor` the hold is asked last: an occupied step or one that cannot start answers first, and a closed door on the step is opened before the refusal (ARC-AI-6262). The original tests a living critter only on the stored path's last step unless the run flies (0x427110, [LR12](../research/ledger/world.md)): the executor passes the step's place, and under the Original switch `NavigationRuleProfile.MiddleStepPassesCritters` a middle step is given past critters, in and out of combat mode (a map NPC's body and a held companion's walk alike; ARC-AI-3908); Steamwoven refuses a living critter on any step. A walk that stops on such a step leaves the mover on the critter's tile. Each step: in a round the step check (walk 2, run 1 with fatigue above 0; the pending cost written; an unpaid step kills the run, its cost left pending, EX6 and EX21) and the consume, then the world's step. Running needs the run's flag and encumbrance below 4. |
| Flee (25) | Running unless encumbered at 4 or more; range 9; within it with the way back clear (the source's tile not blocking) → push move away; else 2 action points and the end step (`FleeSafe`). |
| Move away (52) | Get up, unconceal; within range with the clear step, else pop; the escape line to `EscapeDestination` (a flight's straight line that accepts every step and does not search; the spread-out one may search): a bent line after a partial straight one sets NO_FLEE; push the plain walk. No line (also a gone source or an entangled NPC): in a round a non-PC's subturn ends; a stoned, stunned or paralysed NPC ends there; any other faces the source, gets NO_FLEE and ends (`FleeCornered`). Under the spread-out goal Steamwoven sets no NO_FLEE (EX12). |
| Run to tile (4) | At the tile → pop; the path to the tile or no path; push the plain walk. |
| Follow (24), spread out (69) | Range 2 (5 spread out). The spread-out goal pushes move away (range inherited) while the leader is closer than 3 (1 without the flag). Within range with a clear step → 2 action points and a restart after 100 ms; otherwise the walk near (8) within range + 2, else the run near (56): both goals become it (ARC-AI-5715), so its arrival ends the run. |
| Walk near (8), run near (56) | Within range with a clear step → pop; the path of `NearRoute` (0x427990, [R6276](../research/ledger/ARC-AI-6276.md): to the target's own tile, under Original in segments of at most 7 steps that end beside it, under Steamwoven to the first tile within the range) or no path; the walk near pushes the melee walk (61: a leader that moved is planned for at the next step, a blocked step plans again), the run near the plain walk (5: the leader is asked again only at the segment's end, a blocked step ends the run; ARC-AI-5715); the run near runs unless encumbered. |
| Pause (6) | One second, then the end step. |

**Critters on the way.** Under the Original switch `NavigationRuleProfile.NpcPlanPassesCritters` ([LR14](../research/ledger/world.md#long-and-far-routes-arc-world-060),
ARC-AI-3997) an NPC that is not itself in combat mode (the hero's combat mode and a round do not matter) plans past living PCs and NPCs: every
walk and the attack-possible test, but not the attack's approach (0x4280D0) nor the back-off's away line, which block on them in both modes. A
living critter on the tile a plan walks to still refuses it; the step's terrain test and its door search pass critters too, and the cell stepped
onto is tested as before (LR12). Steamwoven plans an NPC's walk around living critters in and out of combat mode. Since ARC-SCRIPT-4144 one case falls back to the original's plan:
the walk to a tile or near an object (not the attack's approach or an escape) of an NPC that is no follower and not in combat mode, when no route
around the critters exists. It is planned past them, and a step something holds passes them while the stored path's end has no route around; the
stored path's last step and a flight still refuse a living critter. Nothing is saved: the question is asked again at each held step
([ledger DW2, DW3](../research/ledger/scripts.md#the-doctors-walk-to-the-bank-arc-script-4144)). A companion's own
follow walk passes them outside combat mode in both modes (ARC-WORLD-075).

**A script's walk (ARC-SCRIPT-4159, [ledger SW1-SW5](../research/ledger/scripts.md#script-walks-plan-as-the-original-arc-script-4159)).** A walk that a script's walk to (69) or run to (74) commands (frame flag
`ScriptWalk` on the run's bottom goal, saved) plans and steps as the original in both rule modes: `NpcPlanPassesCritters` and `MiddleStepPassesCritters` read as in Original, with or without a way around.
When the tile it walks to is held, the second path request of goals 7 and 55 takes it to the tile before, and the run ends about a second later. Another starter's new destination makes it an ordinary walk again.

**No way.** A planner without a path (and the attack goal adjacent but out of reach) pushes the pause in real time, so the run
ends a second later and the next AI pass decides again; in a round the run ends at once, and a planner's failure ends a non-PC's
subturn (0x4B7C90).

**Action points.** The check (0x4B7790) and the consume (0x4B7CD0) act only in a round and only for the critter whose turn it is.
The world holds the round's pending cost (`PendingCost`) and sets it to 0 at each subturn start. 0x433270 (the blocked step, the
flight's end, the follower's re-check) charges 2 to anyone but the local PC. At the end step the Original setting charges an NPC
the pending cost again (EX6); Steamwoven charges nothing there.

## Session (`GameSessionOwner`)

| Operation | Original | What it does |
| --- | --- | --- |
| `SetNoFlee(entity)` | 0x4AF1D0 | Stop fleeing first (0x4AF170: an NPC in FLEE goes to NONE through the setter; the host then ends its flee goals), then `DangerFlags.NoFlee` on the NPC's danger record, for good, one revision (none when not fleeing and set). The setter's rule 2 reads it besides the caller's `DangerSetterFacts.NoFlee` (ARC-AI-1513). |

**State.** `DangerFlags.NoFlee` (critter flag 0x8000000 as the AI sets it) is saved in both settings: the snapshot moves to schema
45 (flag name `NoFlee`; schemas 1..44 are refused, not migrated). A map change keeps it. The run itself is the host's and is not
saved: a load leaves every NPC without a run, so its next AI pass starts one.

## Settings

| ID | Original 1.0.7.4 (switch on) | Steamwoven | Switch |
| --- | --- | --- | --- |
| EX6 | An end step in a round charges an NPC the round's pending cost again, so throws, item uses and aborted actions after a walk pay their last step twice. | Nothing is charged at the end step. | `CombatAnomalyProfile.EndStepRechargesPendingCost` |
| EX9 | The ranged approach stops at a clear shot only when the attack has become impossible, so it walks to the tile next to a still target. | It stops at the first tile in reach. | `CombatAnomalyProfile.RangedApproachSkipsClearShot` (ARC-COMBAT-015) |
| EX12 | The spread-out goal's move away sets NO_FLEE for good when its escape line bends or fails. | Not from a spread-out move away; flights keep it. | `CombatAnomalyProfile.SpreadOutSetsNoFlee` |

EX20 (a blocked step ends a ranged approach's run but only the segment of a melee one), EX21–EX23 and the dead branches of EX13
follow the original in both settings.

## Not ready

- **Host.** The AREA viewer's AI host ([AI viewer host](ai-host.md), ARC-WORLD-092, slice I10's first part) implements both worlds,
  holds one run per NPC, steps it on the world clock and wires the scheduler's perform stage; in a turn-based round
  (ARC-WORLD-095, [turn-based round](ai-host.md#turn-based-round-arc-world-095)) its runs pay the round's costs through the session
  and its pending cost reads 0 after each subturn start.
- **Other goals.** The casting (26, 82), item use (39), skill (33), throw (37) and pickup (15, 16) goals and their starters are
  [slice I8b](ai-action-goals.md) (the decisions are [AI support](ai-support.md), slice I8); the PC's attack goal and its
  auto-attack repeat stay the hero attack's ([hero attack](hero-attack-runtime.md)).
- **EX15.** The notification of a ranged hit on a line-of-fire blocker is the attack resolution's, inside the world's hit step;
  its switch `RangedBlockerHitNotifiesAimedTarget` is implemented (ARC-COMBAT-2164): an attack that does not fly and met a blocker
  alerts the aimed target, deliberately, in the Original setting and the blocker, with the accidental bit, in Steamwoven
  (`HostilityRules.RangedBlockerNotice`; the NPC's `AreaAiHost.Hit`, the hero's `HeroBlockerAttacked`). A shot that flies is not this
  switch's (its event comes at the strike). Open edge: the blocker's immediate AI pass after the hit stays the struck object's in
  both settings.
- **Run details.** The end nodes' animation clean-up, the priority interrupt test after a run and the subturn hook that follows a
  run's end in a round are the host's. The NO_FLEE in the critter's data is still the caller's fact for the hostility and morale
  rules; the host ORs the session bit into it.
- **Orders.** The attack, stop and curse orders and the follower rule are slice I9's ([AI followers](ai-followers.md)); the spread-out
  order (0x45F600) that calls `StartSpreadOut` is the companions thread's.

## Tests

`ExecutorRulesTests` (Simulation, an invented open grid with straight-line paths): reach, attack possible, escape destination, the
start gate; the run's 1..8 goals, the 101st node; melee and ranged attacks with approach, sound, action frame and target loss; get up and unconceal; no path in real time
and in a round; EX9 and EX20 in both settings; the round's charges, an unpaid step and EX6; the flight to 10 tiles, encumbered,
cornered (stunned, gone source) and blocked; EX12 and the spread-out walk; the back-off run; following and its in-range charge;
perform's dispatch, the attack starter's refusals, a retarget during an approach and a kept swing; a step that cannot start; the
stack overflow. `ExecutorTests` (Session): `SetNoFlee`, the setter's
rule 2 over it, and the schema-45 round trip.
