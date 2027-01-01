// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-092: the shown map as the AI host sees it, supplied by the viewer. Cells are world cells (the line of fire's and the
/// map rows'); the step evidence and the planners take chart cells through <see cref="Chart"/>. Every provider is read at each
/// question, so the host follows the viewer's live state (the hero's cell, the companions, the removed objects).
/// Every member is required, so a connection the game forgets does not compile. A nullable one says in its comment when there is none.
/// </summary>
public sealed record AreaAiScene
{
    public required int RuntimeMap { get; init; }
    public required AreaChart Chart { get; init; }
    public required AreaStepSnapshot Steps { get; init; }
    /// <summary>What the game and the quest kit read the same way (<see cref="AreaAiAssembly.Shared"/>): doors, companions, the removed objects, body timing, the heartbeat scripts.</summary>
    public required AreaAiSharedPorts Shared { get; init; }
    /// <summary>Whether the scene shows a window of its map (<c>AreaMapPlans.OpensAsWindow</c>) and not the whole: the map goes on past the evidence of <see cref="Steps"/>, so an NPC may stand on a cell the scene does not hold (ARC-WORLD-6786).</summary>
    public required bool ShowsWindow { get; init; }

    /// <summary>ARC-DEV-118 (MIG9 S5b, K1 §3.5): the host's chart over the loaded sectors (<c>LoadedSectorChart.Steps</c>), read at each question: while it
    /// answers a snapshot the planners and the steps read it instead of <see cref="Steps"/>, so a cell of a sector the session's cache has not loaded is
    /// outside the evidence; null before a first sector is read: <see cref="Steps"/>. No provider: the map is loaded whole.</summary>
    public required Func<AreaStepSnapshot?>? LoadedSteps { get; init; }
    /// <summary>ARC-DEV-118: told after the host touched sectors in the session's cache (a planner reading a goal in an unloaded sector, RL11), so the
    /// chart reads what entered the cache. Null: the map is loaded whole.</summary>
    public required Action? SectorsTouched { get; init; }
    /// <summary>The NPCs the host runs (companions are left out: ARC-WORLD-115 runs the hero's through <see cref="AreaAiSharedPorts.Followers"/>).</summary>
    public required IReadOnlyList<AreaAiNpc> Npcs { get; init; }
    /// <summary>ARC-COMBAT-4127: the hero's followers (following or waiting) outside the companion group; <see cref="Npcs"/> leaves them out and the host runs none of them.</summary>
    public required IReadOnlyCollection<string> LedOut { get; init; }
    public required AreaCombatHost Combat { get; init; }
    /// <summary>ARC-DEV-137 (MIG13 S6): the ART of an NPC's animation (frames and rate) for the critter-state goals' timing; null when the header does not read or
    /// the viewer cannot read that animation (a stun then ends at once, GT26; a body with no stunned ART answers its stand's clip, ARC-COMBAT-5605).</summary>
    public required Func<string, int, AiAnimationClip?> AnimationClip { get; init; }
    /// <summary>ARC-AI-1486 (the item system's pickup switch 0x5E8800, lowered by 0x468190 when an inventory window opens in loot or See Contents mode on a container, 0x5727B0; raised by 0x468180 at its close,
    /// 0x573440): whether such a window is open now (a container of the map or a junk pile). While it is, no NPC starts a pickup (<see cref="AreaAiHost.NpcPickupsOn"/>).</summary>
    public required Func<bool> LootWindowOpen { get; init; }
    /// <summary>ARC-AI-1655 (0x461810, 0x466640): the shown map's item script host, which runs the get (4) and insert-item (21) scripts of an item an NPC picks up (<see cref="GameSessionOwner.PickUpItemByNpc"/>); null:
    /// an item with one of those scripts is refused for an NPC.</summary>
    public required Func<ISessionItemScriptHost?> ItemScripts { get; init; }
    /// <summary>ARC-AI-1313 (0x4D9240 at the dark wander's node 0x425D60): the light level 0..255 at a world cell, as the viewer's lighting answers it for a light-aware check.</summary>
    public required Func<CellCoord, int> CellLight { get; init; }
    /// <summary>ARC-WORLD-1162 (SWB17–SWB21): the beds of the shown map and who lies in them, shared with the hero's rest; a map without beds places none, so an NPC at its standpoint finds no bed. Null: beds are not played at all (the quest kit), and an NPC at its standpoint does not look for one.</summary>
    public required AreaAiBeds? Beds { get; init; }
    /// <summary>ARC-TECHNOLOGY-1619 (VB2-2 gap d): what the host knows of an object other than a critter by its session entity (a trap's shooter object, a scenery, a door): the facts the hostility rules read of it (its type, tile, object
    /// flags and busted state), or null for an id that names none. An attack event of an id it does not know ends at <see cref="AttackEventStop.Missing"/>.</summary>
    public required Func<string, AreaAiObjectFacts?> ObjectFacts { get; init; }
    /// <summary>ARC-AI-1636 (VB2-2 gap d): the door, window, container, scenery or trap an object id names as the session damages it (<see cref="AreaObjectAttackTarget.Object"/>, with its map row), or the item on the ground (<see cref="AreaObjectAttackTarget.Item"/>), for an NPC's fight against an object it holds as
    /// its COMBAT_FOCUS; null for an id that names none (a wall, an object the session destroyed). Such a fight then swings and finds nothing to damage.</summary>
    public required Func<string, AreaObjectAttackTarget?> ObjectAttackTarget { get; init; }
    /// <summary>The hero's world cell now, or null without a hero on this map.</summary>
    public required Func<CellCoord?> HeroCell { get; init; }
    /// <summary>ARC-SCRIPT-1773 (CS5, AW3): the hero's current facing as the object rotation 0..7 (the octant the sight check compares: <see cref="GridActorMath.Octant"/>), for a sight check with the hero as the observer
    /// (<see cref="AreaAiHost.ScriptCanSee"/>); null: the hero's facing is not known, and the asking line fails.</summary>
    public required Func<int?> HeroRotation { get; init; }
    /// <summary>ARC-DEV-116 (MIG11 S5): whether the map list holds a map (the destination of an NPC's change of place, the original's map list lookup).</summary>
    public required Func<int, bool> MapListed { get; init; }
    /// <summary>ARC-DEV-116: the requests of NPCs waiting for the session's slot (Steamwoven). The viewer owns the list, so a rebuilt host (a companion
    /// joined or went home, a reload of the area) goes on with the requests the earlier host held.</summary>
    public required List<(string Npc, int Map, CellCoord Cell)> Homecomings { get; init; }
    /// <summary>ARC-WORLD-1837: the same for the script teleports of NPCs waiting for the session's slot (Steamwoven), with the request's flags and clock seconds.</summary>
    public required List<(string Npc, int Map, CellCoord Cell, ChangeOfPlaceFlags Flags, int Seconds)> ScriptTeleports { get; init; }
    /// <summary>ARC-AI-1605 (ledger AW18, VBG9): the screen offset the hero or a companion (by its entity) has left inside its committed cell while a step is under way (<see cref="AreaCritterLights.StepOffset"/>), which the original adds to the start of its
    /// sight and sound lines (<see cref="AreaAiHost.ObserverOffset"/>); null: the critter is not tracked, and its offset is (0, 0) as before.</summary>
    public required Func<string, (int X, int Y)?> ObserverStep { get; init; }
    /// <summary>The shown map's line of fire now (walls, doors, objects, the companions on their cells), or null.</summary>
    public required Func<ILineOfFireMap<AreaObjectRecord>?> LineOfFire { get; init; }
    /// <summary>The shown map as the drop's placement reads it, or null.</summary>
    public required Func<Arcanum.Simulation.Items.IDropMap?> DropMap { get; init; }
    /// <summary>ARC-WORLD-1157 (SZ6): what the viewer shows (the game window and an object's drawn rectangle), for a generator's off-screen option; null: nothing is shown, so every rectangle is off the view.</summary>
    public required Func<IAreaRestockScreen?> Screen { get; init; }
    /// <summary>The hero's worn items with their durability values, or null.</summary>
    public required Func<IReadOnlyDictionary<EquipmentSlot, SessionWearItem>?> HeroWorn { get; init; }
    /// <summary>ARC-AI-2673 (ledger DSV5): the condition baseline (hp_pts, hp_adj, hp_damage, destroyed bits) of an item the PC holds: a kit item's comes from the hero load (the viewer's kit durability), a taken or made item's from its own fields
    /// (<see cref="AreaInventoryHost.RepairBaseline"/>); null for an item the PC does not hold. An NPC's repair of such an item reads it.</summary>
    public required Func<string, ItemCondition?> HeroItemCondition { get; init; }
    /// <summary>The NPC the hero talks with, or null.</summary>
    public required Func<string?> ConversationPartner { get; init; }
    /// <summary>Whether the hero is switched off (object flag 0x2): the original hides the party while a journey over the world map runs (0x5615D0), and no NPC passes the AI gate then.</summary>
    public required Func<bool> HeroSwitchedOff { get; init; }
    /// <summary>ARC-DEV-177 (MIG13 S11e): the dialog-end callback the AI gate calls (0x5678D0 through 0x5F848C): the viewer ends the PC's conversation with this NPC at its next safe point (in the viewer a barter has already closed the dialog, so nothing is open to end).</summary>
    public required Action<string> ConversationEnded { get; init; }
    /// <summary>Whether the end of the hero's dialog with this NPC was asked for and its window only waits for the safe point to close: <see cref="ConversationPartner"/> still names the NPC then, the original's partner is empty already.</summary>
    public required Func<string, bool> ConversationEnding { get; init; }
    /// <summary>The context the hero enters combat mode with when attacked (the viewer's turn-based setting and round world).</summary>
    public required Func<SessionCombatModeContext> HeroCombatMode { get; init; }
    /// <summary>ARC-COMBAT-3667: whether the turn-based option is on (the combat-mode entry then starts no fidget, ledger ATB10).</summary>
    public required Func<bool> HeroTurnBased { get; init; }
    /// <summary>Whether the player is in the world, so that a foe going over to the attack may begin a turn-based fight: no rest window, no travel map and no pending map change or load.</summary>
    public required Func<bool> FightMayBegin { get; init; }
    /// <summary>ARC-COMBAT-3609: the "auto attack" option (0x4B8230), which an attacked hero reads before it attacks back.</summary>
    public required Func<bool> HeroAutoAttack { get; init; }
    /// <summary>ARC-RENDER-038: the ART an NPC's body has for a request (its animation, weapon part and shield: an attack, a skill, a throw, the crouch), by the art id it has now, whether or not the shown window holds the NPC;
    /// <see cref="AreaAiAttackArt.NoFile"/> when it has no such file; null when the file does not read: the clip then has the usual timing and is not drawn.</summary>
    public required Func<AreaAiNpc, AreaAiAttackArtRequest, AreaAiAttackArt?> AttackArt { get; init; }
    /// <summary>Whether the hero's body has a crouch ART (animation 5): every race's has one, the shape of an animal has none.</summary>
    public required Func<bool> HeroHasCrouchArt { get; init; }
    /// <summary>ARC-RENDER-1126 (0x4AABE0, 0x4A92D0): the sound id of an NPC's alerted bark (its sound base + 5, 0x4F0ED0), or null when it has none. The danger update's setter call
    /// that makes the NPC hostile stores it in the pass record, and the combat approach goal plays it once (<see cref="PlaySound"/>, node 0x4296D0).</summary>
    public required Func<string, int?> AlertedSound { get; init; }
    /// <summary>ARC-WORLD-099: whether the hero runs no animation (its walk or attack, which count in the original's animations-complete
    /// test).</summary>
    public required Func<bool> HeroIdle { get; init; }
    /// <summary>The hero stays in a fall his sheet cut (<see cref="AreaHeroKnockdownHost.FallCut"/>): conscious, he still shows the fall's art, so no fidget picks him.</summary>
    public required Func<bool> HeroFallCut { get; init; }
    /// <summary>ARC-WORLD-102: the shown map's cast host (the hero's casts go through it too), or null while the spell data or the
    /// map's magic world is missing: the NPCs then know no spell.</summary>
    public required Func<SessionSpellCaster?> Spells { get; init; }
    /// <summary>ARC-WORLD-102: the cast entry's eye candy of a spell on the NPC (goal 27's play, 0x429F00), started at 0 ms, or null
    /// when none plays (no table, art, part or free slot, an ART that does not read).</summary>
    public required Func<string, int, CastEyeCandyAnimation?> CastEyeCandy { get; init; }
    /// <summary>ARC-WORLD-102: whether a spell's projectile eye candy has art (0x458B70), so its release launches a missile
    /// (ARC-WORLD-105: <see cref="AreaAiNoticeKind.Missile"/>, flown by the viewer).</summary>
    public required Func<int, bool> MissileArt { get; init; }
    /// <summary>ARC-SCRIPT-1590 (0x441980, item use 0x462CC0): runs the use script (point 1) of an item an NPC holds, the NPC as the user and triggerer and the target (the entity the use names, "pc" for the hero) as the extra object, and answers whether the use goes on (a script that
    /// ran default, or none that runs: refused, not applied); false when it skipped the default (the food script 30282 always does, after it destroyed the item).</summary>
    public required Func<string, string, string?, bool> ItemUseScript { get; init; }
    /// <summary>ARC-AI-2821 (ledger TQ14, exe 0x4AE120): runs the will-KOS script (attachment point 22) of the deciding NPC (first argument) with the candidate (second, "pc" for the hero) as the triggerer and answers whether the kill-on-sight evaluation goes on: false when the script vetoed it (skipped the default); true when it ran default, has no script or could not run (refused, not applied).</summary>
    public required Func<string, string, bool> WillKos { get; init; }
    /// <summary>ARC-COMBAT-1776 (0x42A4E0): the lock a pick-locks goal's target names (a door, window or container of the shown map, by the goal's target string), as the session picks it: the object, its T0 lock facts, the lock's difficulty and the
    /// light at it; null for a target that is none or gone.</summary>
    public required Func<string, SessionPickLockTarget?> PickLockTarget { get; init; }
    /// <summary>ARC-AI-2625 (0x4C7160 case 7, the target test 0x4BBDD0): the trap class of the object a spot-trap attempt names (its script at point 1: magical for header flag 0x2, non-magical for 0x1; <see cref="TrapClass.None"/> for a target with no trap, the
    /// hero, or one the shown map does not hold). On a target without a trap the attempt is the roll and the master's second roll alone.</summary>
    public required Func<string, TrapClass> TargetTrapClass { get; init; }
    /// <summary>ARC-DEV-246 (MIG13 S14l, GT208): the victim's catching-thief script (point 11) after a noticed pick pocket, with the NPC thief as the triggerer; true when the consequences go on ("run default", or no script); false when the script's answer, or a run the viewer cannot finish, stops them.</summary>
    public required Func<string, string, bool> CatchingThief { get; init; }
    /// <summary>ARC-SCRIPT-2858 (TQ16, 0x4C7160): the NPC thief's own caught-thief script (point 33) of a noticed failed pick pocket: the thief (the attachee) and the victim (the triggerer; the hero is "pc"); run just before <see cref="CatchingThief"/> and its answer is ignored.</summary>
    public required Action<string, string> CaughtThief { get; init; }
    /// <summary>ARC-AI-2084 (ledger GW5): a guard witness's catching-thief script (point 11, 0x4AEE50) after it saw or heard the actor at an act on a portal, container or scenery: the witness (the attachee), the actor (the triggerer; the hero is "pc") and the guarded object (the script's extra object); true when the witness goes on ("run default", or no script that runs), false when the script skipped the default and the witness is left out.</summary>
    public required Func<string, string, string, bool> GuardCatchingThief { get; init; }
    /// <summary>ARC-DEV-258 (MIG13 S14n, GT63): launches the projectile of a generic item (a grenade) an NPC threw: the thrower, its shot, the thrower's tile and the throw's location; true when the
    /// flight began (the viewer then lands the item where it ends and fires its event). Null (nothing flies here: the dialog stage) or false: the item lands on the location at once, with no event (a flight the projectile host refused to start has ended the shot, and the item stays on the thrower's cell).
    /// ARC-COMBAT-1717: the same for a thrown weapon, whose destination is the struck critter's tile (a decided hit, the viewer strikes through <see cref="AreaAiHost.LandShot"/> and lands the item) or the scatter tile (a miss); a host that can fly it
    /// makes the throw fly (<see cref="SessionNpcThrow.Flight"/>), and a false answer there resolves the throw at once (a hit striking first).
    /// The last argument is the row of the object that is no critter the throw was decided for (the line of fire's blocker); null for any other throw.</summary>
    public required Func<string, SessionShot, CellCoord, CellCoord, AreaObjectRecord?, bool>? LaunchThrown { get; init; }
    /// <summary>ARC-DEV-282 (PF1, PF2): launches the arrow or bullet of an NPC's bow or firearms attack: the shooter, its target (an NPC's entity or the hero), the shot, the shooter's tile and the target's; true
    /// when the flight began (the viewer then lands the strike through <see cref="AreaAiHost.LandShot"/> where it ends). Null (nothing flies here: the dialog stage): the attack lands at once; false: the host strikes the aimed target at once.</summary>
    public required Func<string, string, SessionShot, CellCoord, CellCoord, bool>? LaunchShot { get; init; }
    /// <summary>ARC-COMBAT-1140 (RA4): the door, window, container, scenery or trap a map row of the line of fire's blocker stands for, with its session target (<see cref="AreaObjectAttackTarget.Object"/>); null for a row that is
    /// none (an item, a projectile, one the session destroyed, a wall: a wall is struck without a target). No provider (the dialog stage): no object or wall takes an NPC's shot, the line's check just fails.</summary>
    public required Func<AreaObjectRecord, AreaObjectAttackTarget?>? ObjectTarget { get; init; }
    /// <summary>ARC-COMBAT-1140 (RA4, PF2): launches the arrow or bullet of an NPC's bow or firearms attack on the object or wall that stopped its line of fire: the shooter, the blocker's row (the shot's target: it strikes it
    /// where it crosses the tile), the shot, the shooter's tile and the aimed target's (the original keeps the target location); true when the flight began (the viewer then lands the strike through
    /// <see cref="AreaAiHost.LandShotOnObject"/> where it ends). Null (nothing flies here: the dialog stage) or false: the host strikes the blocker at once.</summary>
    public required Func<string, AreaObjectRecord, SessionShot, CellCoord, CellCoord, bool>? LaunchShotAtObject { get; init; }
    /// <summary>ARC-COMBAT-1140: an NPC's shot decided and landed at once on an object or wall (the shot did not fly): the shooter, the blocker's row, its target (null for a wall) as it was before the hit, and the session's result, for what the viewer does after an object hit
    /// (the floaters, the trap and BUST script, the sounds, the redraw). A shot that flew is landed by the viewer itself.</summary>
    public required Action<string, AreaObjectRecord, AreaObjectAttackTarget?, SessionObjectAttackResult, AreaStrikeWeapon?> ObjectStruck { get; init; }
    /// <summary>ARC-DEV-261 (MIG13 S14m, GT198–GT199): a victim's taking-damage script (point 0x17) asked by an NPC's damage: the victim and the damage's attacker (null: none) in, whether the damage goes on out (false: the script skipped the default, which cancels the whole damage step). The hero has no script data and is not asked.</summary>
    public required Func<string, string?, bool> TakingDamage { get; init; }
    /// <summary>ARC-SCRIPT-1483 (CP1–CP3): the combat-point scripts (hit 7, critter hits 26, critical hit 34) of an NPC's hit, asked before its damage step: the attacker, the victim (the hero is <c>"pc"</c>) and the session's hit event in.</summary>
    public required Action<string, string, SessionHitScriptEvent> HitScripts { get; init; }
    /// <summary>ARC-SCRIPT-2828 (0x4B47F8): the critical-hit scripts (point 34) of the worn armour of whoever takes a critical damage step of an NPC's attack: the attacker, the victim (the hero is <c>"pc"</c>) and the session's armour event in.</summary>
    public required Action<string, string, SessionArmourCriticalEvent> ArmourScripts { get; init; }
    /// <summary>ARC-MAGIC-1189 (ledger TT10, SP2): the shown map's trap host (<see cref="AreaTraps"/>), which checks the next tile of an NPC's or a companion's step for an unknown trap
    /// before the step starts (0x427110) and rolls the NPC's own spot attempt; null: the NPCs meet no trap.</summary>
    public required Func<AreaTraps?> Traps { get; init; }
    /// <summary>ARC-DEV-287 (MIG13 tail T6): the hero's body for the knockback (its art rotation and its relocation onto a tile); null (the dialog stage): the hero cannot be pushed here.</summary>
    public required IAreaHeroPush? HeroPush { get; init; }
    /// <summary>ARC-COMBAT-5628: the player's "fast turn-based" setting (0x5FC228), read at every step of a round.</summary>
    public required Func<bool> FastTurnBased { get; init; }
    /// <summary>ARC-COMBAT-5628: <see cref="AreaHeroCombatHost.StepNextTurn"/>, asked inside an NPC's failed payment (Original).</summary>
    public required Action NextTurnDecides { get; init; }
    /// <summary>ARC-COMBAT-5628: whether the world tile has a script an NPC's entry runs.</summary>
    public required Func<CellCoord, bool> TileScriptOn { get; init; }
}

/// <summary>The part of the AI host's scene that the game and the quest kit answer the same way, made in one place (<see cref="AreaAiAssembly.Shared"/>) from <see cref="IAiSceneLive"/>.</summary>
public sealed record AreaAiSharedPorts
{
    /// <summary>ARC-DEV-209 (MIG14 S3, GT49): the door ports the walkers' opener goals run over (the shown map's door host), or null while the map has none.</summary>
    public required Func<IAiDoorWorld?> DoorWorld { get; init; }
    /// <summary>The door a walker uses on a step it may take (<see cref="AreaDoorHost.FirstShut"/>): its entity, or null.</summary>
    public required Func<string, AreaStepAssessment, string?> ShutDoorOf { get; init; }
    /// <summary>A walker's step starts: the shut doors it crosses without a use open, where the rules let them (<see cref="AreaPortalSteps.OpenRest"/>).</summary>
    public required Action<string, AreaStepAssessment> OpenRestOf { get; init; }
    /// <summary>ARC-SCRIPT-2860 (TQ11, UL3): the live passage of every door and window of the shown map as one walker asks it, which the planners and the step tests read in place of the T0 edge rules (<see cref="AreaPortals.Passages(GameSessionOwner, string)"/>): a portal's unlock script runs for that walker as the triggerer at the step test. Null: the map has no portals, and the T0 rules hold.</summary>
    public required Func<string, IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>?> PassagesOf { get; init; }
    /// <summary>Whether the ground at a world cell is ice, where a walker may slip (<see cref="AreaHeroGround.Icy"/>).</summary>
    public required Func<CellCoord, bool> Slippery { get; init; }
    /// <summary>The companions standing here: their session entity, the T0 record they were made from (a visitor's is a row of its home map) and
    /// the world cells they hold now (their live overlay). ARC-DEV-075: the entity is given, never read back from the key on the shown map.</summary>
    public required Func<IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)>> Companions { get; init; }
    /// <summary>ARC-AI-1515: the follow check's facts of a companion the hero hit (<see cref="AreaCompanionLoyalty.Facts"/>: its alignment, level and thresholds against the
    /// PC side, its effective reaction now); null: the check cannot run and the hit changes the reaction only.</summary>
    public required Func<string, PartyConsentFacts?> FollowFacts { get; init; }
    /// <summary>The T0 records the session destroyed or switched off.</summary>
    public required Func<IReadOnlySet<AreaObjectKey>> Removed { get; init; }
    /// <summary>ARC-RENDER-3126: whether one object is among <see cref="Removed"/>, read without making the whole set (the host asks about one critter at a time).</summary>
    public required Func<AreaObjectKey, bool> IsRemoved { get; init; }
    /// <summary>ARC-WORLD-1436: the NPCs the map data stores off that the session switched on, with the world cell of their map data (<see cref="AreaObjectTargets.SwitchedOn"/>): the T0
    /// evidence lists no blocker for them, so the planners hold their cells while the host has not walked them off (a companion, which the host does not run, is not held).</summary>
    public required Func<IReadOnlyList<(AreaObjectKey Key, string Entity, CellCoord World)>> SwitchedOn { get; init; }
    /// <summary>ARC-MAGIC-5460: the world cells of created blocking scenery (<see cref="AreaPcOverlay.Pieces"/>; the same set while no piece came or went): every plan and step test meets them.</summary>
    public required Func<IReadOnlySet<CellCoord>> Pieces { get; init; }
    /// <summary>ARC-WORLD-5470: the chart cells of the shown map's traps by who knows them (<see cref="AreaPcOverlay.KnownTraps(AreaChart)"/>), read by each plan.</summary>
    public required Func<AreaTrapCells> KnownTraps { get; init; }
    /// <summary>The burning chart cells a walker keeps out of (<see cref="AreaPcOverlay.Fires"/>), read by each plan; null: none.</summary>
    public required Func<string, IReadOnlySet<CellCoord>?> Fires { get; init; }
    /// <summary>The light of the chart's cells for a walker that keeps to the dark (<see cref="AreaPcOverlay.WayLight"/>), read by each plan; null for any other.</summary>
    public required Func<string, Func<CellCoord, int>?> WayLight { get; init; }
    /// <summary>The AI parameter table; null (the module has none that reads): every NPC reads row values 0 (the original's out-of-table read is refused as data).</summary>
    public required AiParameterTable? Parameters { get; init; }
    /// <summary>The per-gait step durations; null (the hero's own grid has no timing): <see cref="DiagnosticGridSession.LiveDuration"/>.</summary>
    public required GaitTiming? Timing { get; init; }
    /// <summary>ARC-WORLD-5468: the timing of the body an NPC of this map data's row has now, inside the shown map window or outside it, asked at each of its steps; null is <see cref="Timing"/>. Not asked while that is null.</summary>
    public required Func<string, AreaObjectRecord, GaitTiming?> BodyTiming { get; init; }
    /// <summary>ARC-WORLD-114: runs an NPC's first-heartbeat or heartbeat script (the NPC as attachee and triggerer) and answers whether
    /// the tick goes on ("run default", or no script that runs).</summary>
    public required Func<AiScriptPoint, string, bool> Heartbeat { get; init; }
    /// <summary>ARC-SCRIPT-2820 (TQ12, 0x4A8570 and 0x4B7630): runs an NPC's start-combat (15) or end-combat (16) script with the NPC as the attachee and the given entity ("pc" for the hero, null for none) as the triggerer; the callers ignore the answer.</summary>
    public required Action<AiScriptPoint, string, string?> CombatScript { get; init; }
    /// <summary>ARC-WORLD-115 (NPC AI slice I9, host part): the companions of the shown map the host runs too, and their moves; null:
    /// the hero has no companion group here. ARC-WORLD-119: the free ones too, as any leaderless NPC.</summary>
    public required IAreaAiFollowers? Followers { get; init; }
    /// <summary>ARC-WORLD-109: an NPC's map data's advancement sheet and its effects' modifiers (its skills for a skill attempt), or null
    /// when they cannot be read (its heal attempt is then refused).</summary>
    public required Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?> NpcSheet { get; init; }
}
