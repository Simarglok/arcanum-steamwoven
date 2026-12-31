// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The shown map as the script host (<see cref="AreaUseScriptHost"/>) sees it: what the conditions and actions of a script read from the live map, and what they make it do. Every member is read at each question, so the host follows the live state.
/// Every member is required, so a connection the game forgets does not compile. The game supplies all of them. A question the map has no answer to is answered null (or by an empty list); a member that is itself null says "this host cannot do it at
/// all": only a map without the game around it (<see cref="AreaScriptEmptyWorld"/>: the tests, the dialog stage, the quest kit) has such, and a run holding that action is left unapplied whole. (ARC-WORLD-081, set S15; ARC-DEV-6033.)
/// </summary>
public sealed record AreaScriptWorld
{
    // The map and its objects.

    /// <summary>The PC's live cell (the session's actor placement follows the walking actor only at a save or a map change); null: the session's placement counts.</summary>
    public required Func<CellCoord?> PcCell { get; init; }
    /// <summary>Whether a shown row is destroyed or switched off in the session (the original's object lists skip it).</summary>
    public required Func<AreaObjectRecord, bool> Gone { get; init; }
    /// <summary>The item a script's prototype number names (<see cref="AreaPrototypeItems.ScriptItem"/>); null when it names none.</summary>
    public required Func<int, AreaPrototypeItem?> Item { get; init; }
    /// <summary>The item file a creature becomes, by prototype file numbers (the creature's, the item its script names): <see cref="Arcanum.Data.Objects.OwnPrototypes.TakenBack"/>.</summary>
    public required Func<int, int, int> TakenBack { get; init; }
    /// <summary>The shown map as the placement of a create object reads it; null when no map is shown: nothing can be created.</summary>
    public required Func<IDropMap?> DropMap { get; init; }
    /// <summary>The shown map's map-list area and whether it is the start map, for get area (84); null when the map has no map-list row (outside map mode): get area is not answered. (ARC-SCRIPT-050.)</summary>
    public required Func<(int Area, bool StartMap)?> MapArea { get; init; }
    /// <summary>The area at a tile of the start map (<see cref="AreaStartMapAreas"/>), asked when the shown map is the start map with map-list area 0; null when the tile has none or the world-map data is not read yet: get area is not answered. (ARC-DEV-178, B19.)</summary>
    public required Func<CellCoord, int?> StartMapAreaAt { get; init; }
    /// <summary>The adjustment the sector at a cell makes to the magick-tech aptitude of an NPC standing in it, for get stat; 0 where it makes none. (ARC-SCRIPT-3894.)</summary>
    public required Func<CellCoord, int> SectorAptitude { get; init; }
    /// <summary>The shown map's record of sector entries, brought up to now, which orders the critters in vicinity inside a sector; null when none is kept: they are listed as on arrival. (ARC-MAGIC-5646, ledger VL10.)</summary>
    public required Func<AreaSectorEntries?> SectorEntries { get; init; }
    /// <summary>A portal's or container's lock identity, T0 baseline and ART facts on the shown map, for set lock state (53), toggle open or closed (88) and obj is open (36); null for an object that is neither or not shown: such a run is left unapplied and the
    /// condition stops the run. (ARC-SCRIPT-1164, E5-b, WO3, WO4.)</summary>
    public required Func<ScrObjectRef, AreaScriptOpenable?> Openable { get; init; }
    /// <summary>Whether an art id names an ART file of the module's content (the original's test 0x502220 before a change art number, 59, writes the new id). Null: no content is read, and a run with a change art number is left unapplied. (ARC-SCRIPT-1735, NS5, NS9.)</summary>
    public required Func<uint, bool>? ArtExists { get; init; }

    // Who stands on the map.

    /// <summary>An NPC's live cell when it is not where its map data puts it (an NPC the AI moved, a companion), for the critters in a run's vicinity; null: its row's cell. (ARC-SCRIPT-047.)</summary>
    public required Func<ScrObjectRef, CellCoord?> CritterCell { get; init; }
    /// <summary>The facing an NPC of the shown map stands in now (its mover's, else its map art's rotation), which the critter a transform makes takes; null for an NPC it does not know: the made critter keeps its prototype's facing. (ARC-SCRIPT-2519, TI5c, F2, 0x502880, 0x502930.)</summary>
    public required Func<string, NeighborDirection?> NpcFacing { get; init; }
    /// <summary>The companions the party holds on the shown map, each with the record of its home map as the record resolver reads it; the host reads such an object like one of the shown map's. Empty without companions. (ARC-SCRIPT-3530.)</summary>
    public required Func<IReadOnlyList<AreaScriptCompanion>> Companions { get; init; }
    /// <summary>The base record of a critter created at run time, by its entity (no map's rows hold it); null for any other entity. (ARC-DEV-371, E1-c3.)</summary>
    public required Func<string, AreaObjectRecord?> CreatedRow { get; init; }
    /// <summary>Whether a script's prototype number (the basic number, <see cref="AreaPrototypeItems.PrototypeOffset"/> added for the file) names a critter prototype the session can create, so a create object of it makes a critter
    /// (<see cref="GameSessionOwner.CreateCritterNear"/>) and not a ground item. (ARC-DEV-371, E1-c3.)</summary>
    public required Func<int, bool> Critter { get; init; }

    // What a critter is like.

    /// <summary>An NPC's vitals (the hero's are the session's) for get hit points, get fatigue points and get stat 24; null when not known. (ARC-SCRIPT-1481, VT1–VT3.)</summary>
    public required Func<string, AreaScriptVitals?> Vitals { get; init; }
    /// <summary>An NPC's stored stats for get stat; null when not known: the stat is not answered. (ARC-SCRIPT-3894, GS5, GS6.)</summary>
    public required Func<string, AreaScriptNpcStats?> NpcStats { get; init; }
    /// <summary>An NPC's effective magick-tech aptitude (the hero's is the session's) for the adjustments (91, 80) of a combat-point script; null when not known: the run stops. (ARC-SCRIPT-1562, WE2, CP7, CP8.)</summary>
    public required Func<string, int?> Aptitude { get; init; }
    /// <summary>The life target of an NPC, whose effect list a script's add effect and remove effect change; null when not known: such a run on the NPC is refused. (ARC-SCRIPT-3717, WE1.)</summary>
    public required Func<string, SessionLifeTarget?> NpcEffectTarget { get; init; }
    /// <summary>The standard effective reaction (0x4C0CC0) of an NPC toward the hero; null when not known: get reaction of an NPC that is no dialog speaker is not modelled. (ARC-SCRIPT-2505, GR1.)</summary>
    public required Func<string, int?> StandardReaction { get; init; }
    /// <summary>The sight check (0x4AF260) of an observer toward a target (the PC as the scheduler's id) in the AI host; null when it holds no facts of one of them: obj can see obj stops the run. (ARC-SCRIPT-1733, CS5.)</summary>
    public required Func<string, string, bool?> CanSee { get; init; }
    /// <summary>The hearing check (0x4AF470, normal loudness) of a listener toward a source, answered as <see cref="CanSee"/> is. (ARC-SCRIPT-1733, CS6.)</summary>
    public required Func<string, string, bool?> CanHear { get; init; }
    /// <summary>The use art of the body armour the hero wears (item field 0x5F, the one the hero's drawn body takes its armour part from); null when it is not read: get armor of the hero stops the run while armour is worn. (ARC-SCRIPT-2326, AR2.)</summary>
    public required Func<uint?> BodyArmorUseArt { get; init; }
    /// <summary>What an NPC the session dressed wears on its body-armour slot now; null when not read: get armor of it is not modelled. (ARC-SCRIPT-2342, AR2, AR7.)</summary>
    public required Func<string, AreaScriptWornArmor?> NpcBodyArmor { get; init; }
    /// <summary>The use art of the weapon the hero wears; null when not read: get weapon type of an armed hero stops the run. (ARC-SCRIPT-3528, MSC3.)</summary>
    public required Func<uint?> HeroWeaponUseArt { get; init; }
    /// <summary>What an NPC holds on the weapon location; null when not read: get weapon type of it stops the run. (ARC-SCRIPT-3528, MSC3.)</summary>
    public required Func<string, AreaScriptWielded?> NpcWeapon { get; init; }
    /// <summary>An NPC's facts for a script's stop attacking (109), the host's interrupt of its runs among them; the session's defaults for one the AI host does not hold. (ARC-SCRIPT-052.)</summary>
    public required Func<string, SessionPeaceFacts> PeaceFacts { get; init; }

    // What a run tells the map it did.

    /// <summary>Told the entity of each critter the run created, right after it exists, so its inventory is generated (the original's create finish runs the restock body 0x463C60, OM16, RK14). (ARC-DEV-386, E1-c4.)</summary>
    public required Action<string> CritterMade { get; init; }
    /// <summary>Told the critter a use run's transform made, before the run's later actions on it, so the AI host runs it by then. (ARC-SCRIPT-3915.)</summary>
    public required Action<string> TransformMade { get; init; }
    /// <summary>Told each scenery, container, placed NPC or item a script's destroy applied, right after the session recorded it, so the object's goal runs (its loop, eye-candy overlays and hover) and the spell runs aimed at or cast from it end.
    /// (ARC-SCRIPT-2514, BS3c, 0x43CCA0 → 0x423FF0, 0x459740; ARC-SCRIPT-3959.)</summary>
    public required Action<ScrObjectRef> ObjectDestroyed { get; init; }

    // What an action does to a critter's life. Null: the host has no life step for it.

    /// <summary>Applies a script's kill (58) to an NPC, a death with no killer, and answers whether the session took it. (ARC-WORLD-114.)</summary>
    public required Func<ScrObjectRef, bool>? Kill { get; init; }
    /// <summary>Whether <see cref="Kill"/> can kill the NPC (its combat values read), asked before the run applies anything: a kill of one it cannot kill leaves the run unapplied. (ARC-WORLD-114.)</summary>
    public required Func<ScrObjectRef, bool> CanKill { get; init; }
    /// <summary>Told the life step of a script's kill (58) of the PC, which the session applies without this host, so its damage floats as an NPC's does. (ARC-UI-5915.)</summary>
    public required Action<SessionLifeResult> HeroKilled { get; init; }
    /// <summary>A script's damage (60) or unresistable damage (138): victim, amount, damage type, unresistable; answers what happened. (ARC-DEV-243, S14g, GT194.)</summary>
    public required Func<string, int, int, bool, string>? ScriptDamage { get; init; }
    /// <summary>Asks the taking-damage script of an object that is destroyed already and takes no damage; its answer changes nothing. (ARC-DEV-261, GT198.)</summary>
    public required Func<string, bool> ScriptDamageAsk { get; init; }
    /// <summary>A script's heal hit points (75): victim, amount; answers what happened. (ARC-DEV-243, S14g, GT196.)</summary>
    public required Func<string, int, string>? ScriptHeal { get; init; }
    /// <summary>Takes an amount of fatigue damage off an NPC through the session's life step (whose get-up starts for a critter that comes round) and answers whether the session took it. (ARC-DEV-233, S14b, GT162.)</summary>
    public required Func<ScrObjectRef, int, bool>? HealFatigue { get; init; }
    /// <summary>Takes fatigue damage and poison level off the hero or an NPC (victim, fatigue amount, poison amount) through the session's life step, for the hero's heal fatigue and any heal poison. (ARC-SCRIPT-1481.)</summary>
    public required Func<string, int, int, string>? ScriptHealLife { get; init; }
    /// <summary>Sets the new critter of a script's transform (40) to the old one's hit-point and fatigue percentages through the session's life (<see cref="AreaUseScriptHost.TransformDamage"/> makes the damage from the new critter's own maxima) and answers whether it
    /// did. Null: a transform of an NPC below full hit points or fatigue is refused whole. (ARC-SCRIPT-2506, TI5.)</summary>
    public required Func<string, int, int, bool>? CarryVitals { get; init; }

    // What an action starts in the AI host or the cast host; each answers what happened. Null: there is no such host.

    /// <summary>A script's walk to (69) or run to (74, the flag) of an NPC to a cell: the AI host's goal 7 / 55. (ARC-DEV-231, MIG13 S14a, GT158–GT161.)</summary>
    public required Func<string, CellCoord, bool, string>? ScriptWalk { get; init; }
    /// <summary>A script's perform animation (62) of an NPC: goal 0 or 60. (ARC-DEV-233, S14b.)</summary>
    public required Func<string, int, string>? ScriptAnimate { get; init; }
    /// <summary>A script's try to steal 100 coins (115) of an NPC from another NPC or the PC (the scheduler's id). (ARC-DEV-234, S14c, GT164.)</summary>
    public required Func<string, string, string>? ScriptSteal { get; init; }
    /// <summary>A script's become prone: a level-4 interrupt of the NPC's runs, then the fall art. (ARC-DEV-236, S14e, GT187.)</summary>
    public required Func<string, string>? ScriptProne { get; init; }
    /// <summary>A script's cast: caster (null: none), target, spell, free, unresistable. (ARC-DEV-241, S14f.)</summary>
    public required Func<string?, string, int, bool, bool, string>? ScriptCast { get; init; }
    /// <summary>A script's stop spell: interrupts the first active run of the spell that holds the object (object entity, spell; <see cref="Arcanum.Session.SessionSpellCaster.StopSpellOnObject"/>). (ARC-SCRIPT-1294, RM6.)</summary>
    public required Func<string, int, string>? ScriptStopSpell { get; init; }
    /// <summary>A script's attack (36, 0x447D2F): raises the attack event of the attacker on the victim (flags 2, loudness 1) and answers the stop of its plan. (ARC-SCRIPT-1620, TI6.)</summary>
    public required Func<string, string, string>? ScriptAttack { get; init; }
    /// <summary>A script's change of an NPC's reaction toward the PC: set reaction (30) when the flag is true, else adjust reaction (31). Without it a quest giver's own reaction change is skipped and that run still applies. (ARC-SCRIPT-1163, E5-a, NS2.)</summary>
    public required Func<string, int, bool, string>? ScriptReaction { get; init; }
    /// <summary>A script's use item with skill (79): NPC, item (null: none), target, skill, modifier; the NPC's goal 40. (ARC-SCRIPT-2752, SX3.)</summary>
    public required Func<string, string?, string, int, int, string>? ScriptUseItemWithSkill { get; init; }

    // Teleports. A request is made only after its refusal answered null and the run applied. Null: the host has no change of place, and a run that teleports is left unapplied.

    /// <summary>Why a script's teleport (44, 102) of an NPC cannot be requested (the AI host does not hold it, it is a follower, the cell is not held), or an answer of null. (ARC-WORLD-1837, ledger TT20.)</summary>
    public required Func<ScrTeleport, string?>? NpcTeleportRefusal { get; init; }
    /// <summary>Records the NPC's teleport in the session's one slot (the original's 0x4D3380; the object moves at the next ping). (ARC-WORLD-1837, ledger TT20.)</summary>
    public required Action<ScrTeleport>? RequestNpcTeleport { get; init; }
    /// <summary>Why the hero's teleport of a handed-up item run or of the host's own item use (<see cref="AreaUseScriptHost.RunItemUse"/>) cannot be queued (<see cref="AreaMapTransfers.ScriptTeleportRefusal"/>), or an answer of null. (ARC-SCRIPT-3598, ARC-SCRIPT-3602, TT20.)</summary>
    public required Func<ScrTeleport, string?>? HeroTeleportRefusal { get; init; }
    /// <summary>Queues the hero's teleport as the map transfer (<see cref="AreaMapTransfers.QueueScriptTeleport"/>). (ARC-SCRIPT-3598, ARC-SCRIPT-3602.)</summary>
    public required Action<ScrTeleport>? RequestHeroTeleport { get; init; }
}
