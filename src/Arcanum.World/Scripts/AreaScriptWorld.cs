// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-081: what the world actions of a use, tile or sector script read from the viewer (set S15): the PC's live cell (the session's
/// actor placement follows the walking actor only at a save or a map change), whether a shown row is destroyed or switched off in the session
/// (the original's object lists skip it), the item a script's prototype number names (<see cref="AreaPrototypeItems.ScriptItem"/>), and the
/// shown map as the create action's placement reads it (null when there is none). ARC-WORLD-114: <see cref="Kill"/> applies a script's
/// kill (58) to an NPC of the shown map, a death with no killer, and answers whether the session took it; <see cref="CanKill"/> says
/// beforehand whether it can (the NPC's combat values read; null: always). Without <see cref="Kill"/>, or for an NPC it cannot kill, a
/// kill leaves the run unapplied. ARC-SCRIPT-047: <see cref="CritterCell"/> is an NPC's live cell when it is not where its map data puts
/// it (an NPC the AI moved, a companion; null: its row's cell), for the critters in a run's vicinity. ARC-SCRIPT-050: <see cref="MapArea"/> is
/// the shown map's map-list area and whether it is the start map, for get area (84); null when the viewer has no map-list row for it (outside
/// map mode), and then get area is not answered. ARC-SCRIPT-052: <see cref="PeaceFacts"/> are an NPC's facts for a script's stop attacking
/// (109; null: the session's defaults) and <see cref="Stopped"/> is the host's part of each NPC's stop (its animation interrupt), run after
/// the session took it. ARC-DEV-178 (B19): <see cref="StartMapAreaAt"/> is the area at a tile of the start map (<see cref="AreaStartMapAreas"/>) for get
/// area when the shown map is the start map with map-list area 0; null (or an answer of null): not answered. ARC-DEV-231 (MIG13 S14a, GT158–GT161):
/// <see cref="ScriptWalk"/> starts a script's walk to (69) or run to (74) of an NPC of the shown map to a cell (the AI host's goal 7 / 55 starter) and answers what happened;
/// without it a run with a walk or run action is left unapplied. ARC-DEV-233 (S14b, GT162): <see cref="HealFatigue"/> takes an amount of fatigue damage off an NPC of the shown map through the session's life
/// step (whose get-up starts for a critter that comes round) and answers whether the session took it; without it a run with a heal fatigue is left unapplied. <see cref="ScriptAnimate"/> starts a script's perform animation (62, goal 0 or 60) of an NPC of the shown map in the AI host and
/// answers what happened; without it a run with a perform animation is left unapplied. ARC-DEV-234 (S14c, GT164): <see cref="ScriptSteal"/> starts a script's try to steal 100 coins (115) of an NPC of the shown map
/// from another NPC or the PC (<see cref="AreaScriptWorld"/> passes the victim as the PC's scheduler id) and answers what happened; without it a run with a steal is left unapplied. ARC-DEV-236 (S14e, GT187): <see cref="ScriptProne"/> makes an NPC of the shown map lie down (a level-4 interrupt of its runs, then the fall art) and answers what happened; without it a run with a become prone is left unapplied. ARC-DEV-241 (S14f, GT183/GT184): <see cref="ScriptCast"/> (caster, target, spell, free, unresistable) casts a script's spell at an NPC of the shown map or the PC by an NPC of the shown map or by none, and answers what happened; without it a run with a cast is left unapplied. ARC-DEV-243 (S14g, GT194–GT197): <see cref="ScriptDamage"/> (victim, amount, damage type, unresistable) deals a script's damage to an NPC of the shown map or the PC and <see cref="ScriptHeal"/> (victim, amount) heals its hit points; each answers what happened, and without it a run with the action is left unapplied.
/// ARC-DEV-371 (E1-c3): <see cref="Critter"/> says whether a script's prototype number (the basic number, <see cref="AreaPrototypeItems.PrototypeOffset"/> added for the file) names a critter prototype the
/// session can create (a prototype file that reads as an NPC's), so a create object of it makes a critter (<see cref="GameSessionOwner.CreateCritterNear"/>) and not a ground item; without it a critter prototype is
/// refused as before. <see cref="CreatedRow"/> answers a created critter's base record by its entity (the run's NPC rows are the shown map's and the loaded maps'; a critter created at run time has none of them).
/// ARC-DEV-386 (E1-c4): <see cref="CritterMade"/> is told the entity of each critter the run created, right after it exists, so the host generates its inventory (the original's create finish runs the restock body 0x463C60, OM16, RK14);
/// ARC-SCRIPT-3915: <see cref="TransformMade"/> is told the critter a use run's transform made, before the run's later actions on it, so the host runs it (the AI host and its combat values) by then.
/// without it a created critter's list stays empty. ARC-SCRIPT-1163 (E5-a, NS2): <see cref="ScriptReaction"/> changes an NPC of the shown map's reaction toward the PC (set reaction 30 when its flag is true, adjust reaction 31) in the AI host and answers what happened;
/// ARC-SCRIPT-1481 (VT1–VT3): <see cref="Vitals"/> answers an NPC's vitals (the hero's are the session's) for get hit points, get fatigue points and get stat 24, and <see cref="ScriptHealLife"/> (victim, fatigue amount, poison amount) takes fatigue damage and poison level off the hero or an NPC of the shown map through the session's life step; without it a run with a hero's heal fatigue or a heal poison is left unapplied.
/// without it a run with a reaction action is left unapplied. ARC-SCRIPT-1164 (E5-b, WO3, WO4): <see cref="Openable"/> answers a portal's or container's lock identity, T0 baseline and ART facts on the shown map
/// (<see cref="AreaScriptOpenable"/>; null for an object that is neither or not shown), for set lock state (53), toggle open or closed (88) and obj is open (36); without it those runs are left unapplied and the condition stops the run.
/// ARC-SCRIPT-1294 (RM6): <see cref="ScriptStopSpell"/> (object entity, spell) interrupts the first active run of the spell that holds the object (the cast host's <see cref="Arcanum.Session.SessionSpellCaster.StopSpellOnObject"/>) and answers what happened;
/// without it a run with a stop spell is left unapplied. ARC-SCRIPT-1620 (TI6): <see cref="ScriptAttack"/> (attacker entity, victim entity) raises the attack event of a script's attack (36, 0x447D2F) in the AI host (flags 2, loudness 1) and answers the stop of its plan;
/// without it a run with an attack is left unapplied.
/// ARC-SCRIPT-1735 (E5-a tail, ledger NS5, NS9): <see cref="ArtExists"/> says whether an art id names an ART file of the module's content (the original's test 0x502220 before a change art number, action 59, writes the new art id); without it a run with a change art number is left unapplied.
/// ARC-SCRIPT-1562 (WE2, CP7, CP8): <see cref="Aptitude"/> answers an NPC of the shown map's effective magick-tech aptitude (the hero's is the session's) for the magick-tech adjustments (91, 80) of a combat-point script; without it those runs stop at an NPC.
/// ARC-SCRIPT-1733 (CS5, CS6): <see cref="CanSee"/> and <see cref="CanHear"/> (observer, target; the PC as the scheduler's id) answer the sight (0x4AF260) and hearing (0x4AF470, normal loudness) checks of an NPC through the AI host, null for an observer or target it
/// holds no facts of (the PC included since ARC-SCRIPT-1773); without them obj can see obj and obj can hear obj stop the run.
/// ARC-WORLD-1837 (ledger TT20): <see cref="NpcTeleportRefusal"/> names why a script's teleport (44, 102) of an NPC of the shown map to a cell of the shown map cannot be requested (the AI host does not hold it, it is a follower, the cell is not held), or null,
/// and <see cref="RequestNpcTeleport"/> records the request in the session's one slot (the original's 0x4D3380; the object moves at the next ping), called only after the run applied; without them a run that teleports an object other than the hero is left unapplied.
/// ARC-SCRIPT-2326 (AR2): <see cref="BodyArmorUseArt"/> answers the use art of the body armour the hero wears (item field 0x5F, the one the hero's drawn body takes its armour part from), null when it is not read; without it get armor of the hero stops the run while armour is worn.
/// ARC-SCRIPT-2505 (GR1): <see cref="StandardReaction"/> answers the standard effective reaction (0x4C0CC0) of an NPC of the shown map toward the hero (null: not known; without it get reaction of an NPC that is no dialog speaker is not modelled).
/// ARC-SCRIPT-2342 (AR2, AR7): <see cref="NpcBodyArmor"/> answers what an NPC the session dressed wears on its body-armour slot now (null: not read; without it get armor of such an NPC is not modelled).
/// ARC-SCRIPT-2506 (TI5): <see cref="CarryVitals"/> (created critter entity, hit-point percentage, fatigue percentage) sets the new critter of a script's transform (40) to the old one's percentages through the session's life
/// (<see cref="AreaUseScriptHost.TransformDamage"/> makes the damage from the new critter's own maxima) and answers whether it did; without it a transform of an NPC below full hit points or fatigue is refused whole.
/// ARC-SCRIPT-2514 (BS3c, 0x43CCA0 → 0x423FF0, 0x459740): <see cref="ObjectDestroyed"/> is told each shown-map scenery or container, and (ARC-SCRIPT-3959) placed NPC, a script's destroy applied, right after the session recorded it, so the viewer ends the object's goal runs (its loop, eye-candy overlays and hover) and the spell runs aimed at or cast from it; without it the runs stay as before.
/// ARC-SCRIPT-3530 (ARC-SCRIPT-2788 before it): <see cref="Companions"/> answers the companions the party holds on the shown map (<see cref="AreaScriptCompanion"/>), each with the record of its home map as the record resolver reads it; the host reads such an object like one of the shown map's.
/// ARC-SCRIPT-2519 (TI5c, F2, 0x502880, 0x502930): <see cref="NpcFacing"/> answers the facing an NPC of the shown map stands in now (its mover's, else its map art's rotation) so the made critter of a transform takes it; without it (or for an NPC it does not know) the made critter keeps its prototype's art facing.
/// ARC-SCRIPT-3598, ARC-SCRIPT-3602 (TT20): <see cref="HeroTeleportRefusal"/> and <see cref="RequestHeroTeleport"/> take the hero's teleport of a handed-up item run and of the host's own item use (<see cref="AreaUseScriptHost.RunItemUse"/>) as the map transfer (<see cref="AreaMapTransfers.ScriptTeleportRefusal"/>,
/// <see cref="AreaMapTransfers.QueueScriptTeleport"/>); without them an item move or item use whose script teleports the hero is refused.
/// ARC-SCRIPT-3528 (MSC3): <see cref="HeroWeaponUseArt"/> answers the use art of the weapon the hero wears and <see cref="NpcWeapon"/> what an NPC of the shown map holds on the weapon location; without them get weapon type of an armed hero, or of any NPC, stops the run.
/// ARC-SCRIPT-3717 (WE1): <see cref="NpcEffectTarget"/> answers the life target of an NPC of the shown map, whose effect list a script's add effect and remove effect change; without it (or its answer) such a run on an NPC is refused.
/// ARC-MAGIC-5646 (ledger VL10): <see cref="SectorEntries"/> answers the shown map's record of sector entries, brought up to now, which orders the critters in vicinity inside a sector; without it they are listed as on arrival.
/// </summary>
public sealed record AreaScriptWorld(Func<CellCoord?> PcCell, Func<AreaObjectRecord, bool> Gone, Func<int, AreaPrototypeItem?> Item, Func<IDropMap?> DropMap,
    Func<ScrObjectRef, bool>? Kill = null, Func<ScrObjectRef, bool>? CanKill = null, Func<ScrObjectRef, CellCoord?>? CritterCell = null,
    Func<(int Area, bool StartMap)?>? MapArea = null, Func<string, SessionPeaceFacts>? PeaceFacts = null, Action<SessionPeaceStep>? Stopped = null,
    Func<CellCoord, int?>? StartMapAreaAt = null, Func<string, CellCoord, bool, string>? ScriptWalk = null,
    Func<ScrObjectRef, int, bool>? HealFatigue = null, Func<string, int, string>? ScriptAnimate = null, Func<string, string, string>? ScriptSteal = null, Func<string, string>? ScriptProne = null,
    Func<string?, string, int, bool, bool, string>? ScriptCast = null, Func<string, int, int, bool, string>? ScriptDamage = null, Func<string, int, string>? ScriptHeal = null,
    Func<string, bool>? ScriptDamageAsk = null, Func<int, bool>? Critter = null, Func<string, AreaObjectRecord?>? CreatedRow = null,
    Action<string>? CritterMade = null, Func<string, int, bool, string>? ScriptReaction = null, Func<ScrObjectRef, AreaScriptOpenable?>? Openable = null,
    Func<string, int, string>? ScriptStopSpell = null, Func<string, AreaScriptVitals?>? Vitals = null, Func<string, int, int, string>? ScriptHealLife = null,
    Func<string, string, string>? ScriptAttack = null, Func<string, int?>? Aptitude = null, Func<string, string, bool?>? CanSee = null, Func<string, string, bool?>? CanHear = null,
    Func<uint, bool>? ArtExists = null, Func<ScrTeleport, string?>? NpcTeleportRefusal = null, Action<ScrTeleport>? RequestNpcTeleport = null,
    Func<uint?>? BodyArmorUseArt = null, Func<string, AreaScriptWornArmor?>? NpcBodyArmor = null, Func<string, int?>? StandardReaction = null, Func<string, int, int, bool>? CarryVitals = null,
    Func<string, NeighborDirection?>? NpcFacing = null, Action<ScrObjectRef>? ObjectDestroyed = null,
    Func<string, string?, string, int, int, string>? ScriptUseItemWithSkill = null, Func<IReadOnlyList<AreaScriptCompanion>>? Companions = null,
    Func<ScrTeleport, string?>? HeroTeleportRefusal = null, Action<ScrTeleport>? RequestHeroTeleport = null,
    Func<string, SessionLifeTarget?>? NpcEffectTarget = null, Action<string>? TransformMade = null,
    Func<string, AreaScriptNpcStats?>? NpcStats = null, Func<CellCoord, int>? SectorAptitude = null,
    Func<uint?>? HeroWeaponUseArt = null, Func<string, AreaScriptWielded?>? NpcWeapon = null,
    Func<AreaSectorEntries?>? SectorEntries = null);
