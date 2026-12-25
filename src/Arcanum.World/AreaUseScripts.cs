using Arcanum.Data.Area;
using Arcanum.Data;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation;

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

/// <summary>ARC-SCRIPT-3530 (ledger XM1): one companion the party holds on the shown map: its session entity, the object record of its home map (the original keeps one object
/// wherever it stands, FM3; the record resolver answers it by identity) and that map's number, which keeps the record's state.</summary>
public sealed record AreaScriptCompanion(string Entity, AreaObjectRecord Row, int HomeMap);

/// <summary>ARC-SCRIPT-3528 (ledger MSC3): what an NPC holds on the weapon location (1004): whether an item is there and its use art (item field 0x5F, null when not read).</summary>
public sealed record AreaScriptWielded(bool Wields, uint? UseArt);

/// <summary>ARC-SCRIPT-3894: what get stat reads of an NPC: its life target (its effect list and life) and its stored stats (the 28 of the field, what a spell wrote laid over them).</summary>
public sealed record AreaScriptNpcStats(SessionLifeTarget Target, IReadOnlyList<int> Stats);

/// <summary>ARC-SCRIPT-2342 (AR2): the use art (item field 0x5F) of the item an NPC wears in the body-armour slot (1006), or null when it wears none (<see cref="AreaScriptWorld.NpcBodyArmor"/>).</summary>
public sealed record AreaScriptWornArmor(uint? UseArt);

/// <summary>ARC-SCRIPT-1481 (VT1–VT3): the vitals of an NPC of the shown map for get hit points (107), get fatigue points (108) and get stat of the poison level (24): the current and maximum hit points and fatigue and the poison level,
/// as the session's life status gives them (<see cref="AreaScriptWorld.Vitals"/>).</summary>
public readonly record struct AreaScriptVitals(int HitPoints, int MaxHitPoints, int Fatigue, int MaxFatigue, int Poison);

/// <summary>ARC-SCRIPT-1164 (WO3, WO4): what a script's lock and open actions need of a portal or container of the shown map: the session's lock identity and T0 baseline (<see cref="GameSessionOwner.QueryOpenable"/>) and, for a portal, its ART
/// (<see cref="PortalArt"/>, the frames a toggle steps through, ledger LK10); for a container the ART's frame count (it opens to frame 1 when it has a second frame).</summary>
public sealed record AreaScriptOpenable(SessionOpenable Openable, SessionOpenableBaseline Baseline, Arcanum.Simulation.Locks.PortalArt? Art, int FrameCount)
{
    /// <summary>Whether a toggle of the closed object ends open: a portal has an open frame (<see cref="Arcanum.Simulation.Locks.PortalFrameRules.Toggled"/> from frame 0), a container a second frame.</summary>
    public bool CanOpen => Art is { } art ? Arcanum.Simulation.Locks.PortalFrameRules.Toggled(art, 0) != 0 : FrameCount > 1;

    /// <summary>The frame a toggle leaves from <paramref name="frame"/>: a portal's (<see cref="Arcanum.Simulation.Locks.PortalFrameRules.Toggled"/>), a container's previous frame when it is open (not frame 0) and 1 (its next frame) when closed (ledger WO4) with a second frame.</summary>
    public int ToggledFrame(int frame) => Art is { } art ? Arcanum.Simulation.Locks.PortalFrameRules.Toggled(art, frame) : frame != 0 ? frame - 1 : FrameCount > 1 ? 1 : 0;
}

/// <summary>ARC-WORLD-081: one create object a run applied: the prototype number as the script named it, the object it was created next to,
/// and the session's result (<see cref="InventoryMutationResult.Item"/> the new item; none under the Steamwoven limit).</summary>
public sealed record AreaScriptCreation(int Prototype, ScrObjectRef Near, InventoryMutationResult Result)
{
    /// <summary>ARC-DEV-371: the entity of the critter this create object made (null for an item or a creation that made nothing).</summary>
    public string? Critter { get; init; }

    /// <summary>ARC-DEV-371: the cell the critter was put on, where the location notification of its creation (ledger TG9) runs the tile's script.</summary>
    public CellCoord? Cell { get; init; }
}

/// <summary>What a scripted use did: ran with a teleport of the player (<see cref="Teleport"/>), ran without one, was refused
/// by the dispatcher or by the session, found no script content, or asked for a teleport the caller cannot take (then
/// nothing of the run is applied).</summary>
public enum AreaScriptedUseOutcome { Teleport, NoTeleport, Refused, EffectsRejected, ContentUnavailable, TeleportRefused }

/// <summary>ARC-WORLD-1162 (SWB5): the answer of a bed's use script to the rest hook: <see cref="RunDefault"/> is the answer 1 (the run-default end and an object with no script on the point), which refuses the hero;
/// <see cref="SkipDefault"/> any other answer, which goes on to the seat; <see cref="NotModelled"/> a run the host could not apply (a script it refuses or cannot read, a teleport from a bed), which decides nothing.</summary>
public enum AreaBedAnswer { RunDefault, SkipDefault, NotModelled }

/// <summary>A bed's use run: the answer and the run it came from (its printed lines, dialog and detail).</summary>
public sealed record AreaBedScriptRun(AreaBedAnswer Answer, AreaScriptedUse Use);

/// <summary>ARC-DEV-3728: <see cref="AreaUseScriptHost.ProbeExamine"/>'s answer: the examine script's number, whether the dispatcher's answer is "skip default", whether a run would change nothing in the game (no draw and no effect
/// but printed lines) and whether the script drew from the generator. <paramref name="Skips"/> is what <see cref="AreaUseScriptHost.RunExamine"/> then answers only for a run that changes nothing: a draw may turn the answer, and
/// the run of a script with effects may be rejected (the object is then described).</summary>
public sealed record AreaExamineProbe(int Script, bool Skips, bool ChangesNothing, bool Drew)
{
    /// <summary>ARC-DEV-3728, ARC-DEV-3782: the check's choice for the body; <paramref name="scriptRun"/> says that a hover already ran <see cref="Script"/> to a skip default.
    /// A script that drew is passed over whatever the probe answered: the real draw may turn the answer, and it moves the generator.</summary>
    public AreaExamineChoice Choose(bool scriptRun) => Drew || Skips && !ChangesNothing ? AreaExamineChoice.PassedOver
        : Skips && scriptRun ? AreaExamineChoice.Skipping : AreaExamineChoice.Hover;
}

/// <summary>ARC-DEV-3782: what the hover-window check does with a probed body (<see cref="AreaExamineProbe.Choose"/>): <see cref="Hover"/> it; leave it as <see cref="Skipping"/> (it answers skip default and its script was already run once);
/// or leave it <see cref="PassedOver"/>, its real answer not known and its script not run for it (the run would draw, or has effects besides printed lines).</summary>
public enum AreaExamineChoice { Hover, Skipping, PassedOver }

/// <summary>A scripted use: the outcome, the first teleport of the player the run asked for, the printed lines the viewer
/// shows, the dispatcher's result and a detail (identifiers and statuses only).</summary>
public sealed record AreaScriptedUse(AreaScriptedUseOutcome Outcome, ScrTeleport? Teleport, IReadOnlyList<string> Lines, ScrRunResult? Run, string Detail)
{
    /// <summary>ARC-WORLD-110: the trap meeting before the use script (null when the object carries no trap or no trap host is set).
    /// When it cancels the use (<see cref="AreaTrapMeeting.Cancels"/>) the script did not run: the outcome is
    /// <see cref="AreaScriptedUseOutcome.NoTeleport"/> with no run.</summary>
    public AreaTrapMeeting? Trap { get; init; }

    /// <summary>ARC-SCRIPT-4372 (IAD4): whether an immediate run applied something at its line before the finish (a refused run then keeps those effects). False for a run that applied nothing.</summary>
    public bool AppliedAtLine { get; init; }

    /// <summary>ARC-SCRIPT-046: the conversation a tile or sector script asked for (its own or a called script's dialog action, which
    /// the original starts between the PC and the action's attachee, an NPC of the shown map), with the run's other effects applied and
    /// no teleport; the caller opens it. Null for every other run.</summary>
    public ScrDialogStart? Dialog { get; init; }

    /// <summary>ARC-DEV-309 (B21): the lines the run printed (print line, 24) that the original hands to the interface's message window
    /// (ledger IS2, PW1), each with the type the script named (the entry type of the window, ML1–ML2: 4 and 5 are stored, 6 is a transient
    /// text); only for a run that applied (<see cref="AreaScriptedUseOutcome.Teleport"/> or <see cref="AreaScriptedUseOutcome.NoTeleport"/>),
    /// and empty otherwise. <see cref="Lines"/> holds the same texts without the type.</summary>
    public IReadOnlyList<AreaPrintedLine> Printed { get; init; } = [];

    /// <summary>ARC-WORLD-1837 (ledger TT20): the teleports of NPCs the applied run recorded as requests (<see cref="AreaScriptWorld.RequestNpcTeleport"/>), in action order; the run's outcome stays
    /// <see cref="AreaScriptedUseOutcome.NoTeleport"/> (that outcome is the hero's change of place, which no such run asks for).</summary>
    public IReadOnlyList<ScrTeleport> NpcTeleports { get; init; } = [];
}

/// <summary>ARC-DEV-309: one printed line of a run with the entry type of the message window the script named (the print line's second
/// number, ledger IS2, PW1).</summary>
public readonly record struct AreaPrintedLine(int Type, string Text);

/// <summary>
/// ARC-SCRIPT-015 (plan slice S4, viewer part): the AREA viewer's SCR host for a use click on an object whose use script can
/// reach a teleport, and since ARC-SCRIPT-017 for the tile and sector scripts the player enters (<see cref="RunPlaced"/>). The attachee is a T0 object of the shown map (any row of its snapshot, by <see cref="EntityId"/>; an
/// item or holder of another loaded map through its <see cref="AreaInventoryMap"/> rows); its use slot is the row's
/// effective attachment, overridden by the session's map changes <c>use.lf</c>, <c>use.counters</c> and
/// <c>use.script</c>. It answers the S4 guards (<see cref="IScrObjectQueries"/>) from the session: the PC's quest log and the
/// quests' global states, the hero's kit, carried and worn items, the holders' current lists, and from the rows the T0 name and
/// spell flags.
/// The PC's reputations are the session's (ARC-WORLD-044); no other object has one. Everything else the viewer does not model
/// answers "no", as for the dialog and item hosts.
/// </summary>
public sealed class AreaUseScriptHost : IScrHost, IScrWorldService, IScrWorldObjectQueries, IScrReactionQueries, IScrObjectQueries, IScrGroupQueries, IScrWorldQueries, IScrObjectStateQueries, IScrContainerQueries, IScrAreaQueries, IScrStoreQueries, IScrStatQueries, IScrSpellQueries, IScrStoryQueries, IScrVitalQueries, IScrItemQueries, IScrMagickTechQueries, IScrCritterQueries, IScrCritterStateQueries, IScrCritterFieldQueries, IScrStatAdjustQueries, IScrPortalQueries
{
    /// <summary>Map-change keys of an object's use slot.</summary>
    public const string LocalFlagsProperty = "use.lf", CountersProperty = "use.counters", ScriptProperty = "use.script";
    /// <summary>ARC-SKILLS-010: the catching-thief point (11) whose slot an NPC's run keeps as map changes too, under <c>scr11.*</c>.</summary>
    public const int CatchingThiefPoint = 11;
    /// <summary>ARC-SCRIPT-2858: the thief's caught-thief point (33).</summary>
    public const int CaughtThiefPoint = ScrPoint.CaughtThief;
    /// <summary>ARC-WORLD-114: the map-change key of an NPC a script's toggle state (56) switched off (value 1; absent while it is as its
    /// map data has it). The original flips object flag 0x2; an NPC switched off is neither drawn nor in the object lists, and its AI
    /// passes stop at the gate (<see cref="SwitchedOff"/>).</summary>
    public const string OffProperty = "obj.off";
    /// <summary>ARC-SCRIPT-049: the map-change key of the faction a script's set faction (134) gave an NPC (absent while it has its map
    /// data's; HW4). The original writes the NPC's faction field (0x124), which the save keeps; <see cref="Faction"/> reads it back.</summary>
    public const string FactionProperty = "npc.faction";
    /// <summary>ARC-SCRIPT-052: the map-change key of an NPC a script's destroy (68) took out of the world (value 1). The original sets object
    /// flag 0x1 (TD2); a destroyed NPC is neither drawn nor in the object lists, and the view no longer reaches it (<see cref="Destroyed"/>).</summary>
    public const string DestroyedProperty = GameSessionOwner.ObjectDestroyedProperty;
    /// <summary>The object flag "off" (0x2) of the original.</summary>
    public const int OffObjectFlagBit = 0x2;
    private const int PcType = 15, NpcType = 16, IdentifiedItemFlag = 0x1, DestroyedObjectFlag = 0x1, OffObjectFlag = OffObjectFlagBit, FirstItemType = 5, LastItemType = 14, WrittenItemType = 13;
    private const string ScriptPart = "script", LocalFlagsPart = "lf", CountersPart = "counters";

    /// <summary>The map-change property of a slot's part at a point the host writes back: <c>use.*</c> for the use point,
    /// <c>scr&lt;point&gt;.*</c> for the catching-thief point and (ARC-WORLD-114) the first-heartbeat and heartbeat points, and
    /// (ARC-SCRIPT-047) the dialog point's <c>dialog.*</c>, the keys the dialog host keeps a speaker's dialog slot under
    /// (<see cref="AreaScriptHost"/>), which a heartbeat's call-ex of the dialog point writes.</summary>
    public static string SlotProperty(int point, string part) => point switch
    {
        ScrPoint.Use => "use." + part,
        ScrPoint.Dialog => "dialog." + part,
        // ARC-SCRIPT-3716: slots are read on AI ticks, so the names of a point are built once.
        _ => SlotProperties.GetOrAdd((point, part), static key => $"scr{key.Point}.{key.Part}"),
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Point, string Part), string> SlotProperties = new();
    /// <summary>The spell flag the original reads as mind-controlled (field 20, bit 27; ledger SG3).</summary>
    public const uint MindControlledFlag = 0x0800_0000;

    /// <summary>
    /// ARC-SCRIPT-3892, ARC-SCRIPT-3914 (ledger TZ40–TZ49): the one set of every point this host runs: use, examine, unlock, catching thief, item use, tile and sector, first heartbeat and heartbeat, leader sleeping, new sector,
    /// will-KOS, taking damage, the combat points and an NPC's own drop, dying and the other points <see cref="RunDangerPoint"/> and its kin run, caught thief, destroy and BUST. It is <see cref="ScrAdmissionSet.Latest"/>
    /// whole (ARC-SCRIPT-3915: transform object, 40, which a run applies to a placed NPC only, <see cref="TransformRefusal"/>); the original's script executor (0x447220) has no per-point set. A command the host cannot apply leaves its run unapplied with the reason
    /// (<see cref="AreaScriptedUse.Detail"/>); a conversation asked for by a run of examine, unlock, catching thief, item use, a trap script or a bed is left unapplied (no installed script reaches it there).
    /// </summary>
    public static ScrAdmissionSet Admission { get; } = new("latest-area-uses", ScrAdmissionSet.Latest.Conditions,
        ScrAdmissionSet.Latest.Actions, ScrAdmissionSet.Latest.ValueKinds, ScrAdmissionSet.Latest.FocusKinds, ScrAdmissionSet.Latest.CounterIndexWraps);

    /// <summary>ARC-SCRIPT-3915 (ledger TI5, F11): the later actions of a run that transforms its attachee name the made critter (<see cref="FinishTransforming"/>).</summary>
    public bool RebindsTransformedAttachee => true;

    /// <summary>ARC-WORLD-114: whether a script switched the NPC <paramref name="entity"/> of map <paramref name="map"/> off
    /// (<see cref="OffProperty"/>).</summary>
    public static bool SwitchedOff(GameSessionOwner session, int map, string entity) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), MapChangeKey.ForEntity(entity, OffProperty)) == 1;

    /// <summary>
    /// ARC-SCRIPT-1360: whether an NPC of the shown map is switched off now. Toggle state (56) flips the object flag "off" (0x2) of the original, so an NPC the map data
    /// stores off (the quest NPCs a heartbeat switches on once the story reaches them) is off until a toggle clears the bit: the session's object-flag change over the data's
    /// (<see cref="GameSessionOwner.WriteObjectFlag"/>), or a script's toggle of an NPC the data stores on (<see cref="OffProperty"/>).
    /// </summary>
    public static bool NpcOff(GameSessionOwner session, int map, string entity, long dataFlags) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectFlags(entity).Object(unchecked((int)dataFlags)) is var flags && (flags & OffObjectFlag) != 0 || SwitchedOff(session, map, entity);

    /// <summary>ARC-SCRIPT-052: whether a script destroyed the NPC <paramref name="entity"/> of map <paramref name="map"/>
    /// (<see cref="DestroyedProperty"/>). ARC-SCRIPT-3941: a created critter is destroyed by the session's removal of it (its number is never given again), so one the session no longer holds reads as destroyed.</summary>
    public static bool Destroyed(GameSessionOwner session, int map, string entity) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), MapChangeKey.ForEntity(entity, DestroyedProperty)) == 1
        || SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter && session.QueryCreatedObject(entity) is null;

    /// <summary>ARC-SCRIPT-049: the faction of the NPC <paramref name="row"/> now: the one a script's set faction gave it
    /// (<see cref="FactionProperty"/>), else <paramref name="loaded"/>, its map data's.</summary>
    public static int Faction(GameSessionOwner session, AreaObjectRecord row, int loaded)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        return AreaConversationHost.FactionNow(session, new SessionMapId(row.Key.RuntimeMap), EntityId(row), loaded);
    }

    /// <summary>ARC-SCRIPT-1163 (NS3): the standpoint of the NPC <paramref name="entity"/> now: the location a script's set day or night standpoint wrote (<see cref="SessionNpcStandpoint"/>), else null (the map data's stands).</summary>
    public static AreaRouteLocation? Standpoint(GameSessionOwner session, int map, string entity, bool day) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), SessionNpcStandpoint.Key(entity, day)) is { } set ? AreaRouteLocation.FromNumber(set) : null;

    /// <summary>ARC-WORLD-081: the label of a script's random draws on the session's generator.</summary>
    public const string RandomLabel = "scr.random";

    private readonly ScrEffectOutputs _outputs = new();
    private readonly List<AreaScriptFloat> _floats = [];
    // ARC-SCRIPT-2881: the lines the remove-item script (28) of the item a use script destroyed printed during the apply in flight, read by the use after it.
    private readonly List<SessionScriptMessage> _removalMessages = [];
    private readonly List<AreaScriptEyeCandy> _eyeCandies = [];

    /// <summary>ARC-SCRIPT-1592: the script eye candy (action 120) of the runs applied since the last call, in order, for the viewer to play on its objects (<see cref="AreaEyeCandyHost.PlayScript"/>); the talk host's
    /// <see cref="AreaScriptHost.TakeEyeCandies"/> holds those of a dialog's runs.</summary>
    public IReadOnlyList<AreaScriptEyeCandy> TakeEyeCandies()
    {
        var eyeCandies = _eyeCandies.ToArray();
        _eyeCandies.Clear();
        return eyeCandies;
    }

    private AreaScriptNewspaper.TextsCache? _newspaperTextsField;
    private AreaScriptNewspaper.TextsCache _newspaperTexts => _newspaperTextsField ??= new(() => _content);

    /// <summary>ARC-SCRIPT-3565: the schematic window requests (129) of the runs applied since the last call (<see cref="AreaScriptHost.TakeSchematics"/>).</summary>
    public IReadOnlyList<AreaSchematicScriptOpen> TakeSchematics() => _outputs.TakeSchematics();

    /// <summary>ARC-RENDER-1171 (SS4): whether a run applied since the last call asked for the end of the game (132); see <see cref="AreaScriptHost.TakeEndGame"/>.</summary>
    public bool TakeEndGame() => _outputs.TakeEndGame();

    /// <summary>ARC-SCRIPT-1241: the fades (103) of the runs applied since the last call that ask for a movie, in order, for the viewer to play (their clock jumps are done; a fade with no movie and a sound is in <see cref="TakeSounds"/>).</summary>
    public IReadOnlyList<AreaScriptFade> TakeFades() => _outputs.TakeFades();

    /// <summary>ARC-UI-2034 (ledger TB16): how many fade actions (103) the runs applied since the last call, whether or not they ask for a movie; each empties the speech bubble table first (see <see cref="AreaScriptHost.TakeFadeClears"/>).</summary>
    public int TakeFadeClears() => _outputs.TakeFadeClears();

    /// <summary>ARC-DEV-298: the float lines (23) of the runs applied since the last call, in order, each with its text, for the viewer to float over its speaker
    /// (the talk host's <see cref="AreaScriptHost.TakeFloats"/> for a tile script).</summary>
    public IReadOnlyList<AreaScriptFloat> TakeFloats()
    {
        var floats = _floats.ToArray();
        _floats.Clear();
        return floats;
    }

    /// <summary>ARC-SCRIPT-3561: the effect sounds of the runs applied since the last call (play sound, play sound on, a fade without a movie), in order, for the viewer to play; scheme requests went to the session.</summary>
    public IReadOnlyList<ScrSound> TakeSounds() => _outputs.TakeSounds();

    /// <summary>
    /// ARC-SCRIPT-3567, ARC-SCRIPT-3586: applies what the item runs the session committed left for the host (<see cref="GameSessionOwner.TakeItemScriptHandUps"/>) through the shared applier, into this host's
    /// outputs and creations, where the viewer takes them with a use run's. The host calls it in the frame the move was made in.
    /// </summary>
    public void ApplyItemScriptHandUps()
    {
        foreach (var handUp in _session.TakeItemScriptHandUps())
            if (ScrEffectApplier.ApplyItemHandUp(_session, handUp, IsPc, obj => _session.QueryPcLeader(obj.Code) is not null || FollowsPc(obj) ? Pc : null,
                    obj => StandsHere(obj) ? AdvancementOf(obj) : null, CreateFromItemRun, ApplyItemObjectStates, ApplyItemSkillUse, ApplyItemTeleports, _outputs) is { } why)
                ScrRefusalRecord.Shared.RejectEffects(0, ScrPoint.Use, "session-item", "an item run's handed-up effects: " + why);
    }

    // ARC-SCRIPT-3587: the thrown item whose run's effects this host applies now (null otherwise): its landing tile, which places it for a creation next to it, and the object-state requests the thrown-item host carries out itself.
    // It stays set during runs nested in the apply (a destroy point), whose requests would have to read like the thrown run's own to be taken for them.
    private ThrownApply? _thrown;

    private sealed class ThrownApply(ScrObjectRef item, CellCoord tile, IReadOnlySet<ScrObjectStateRequest> own, Func<ScrObjectStateRequest, bool> apply, Func<int, ScrSlot?> loadedAt, Func<bool> destroyScript)
    {
        public ScrObjectRef Item => item;
        public ScrSlot? LoadedAt(int point) => loadedAt(point);
        public bool HasDestroyScript => destroyScript();
        public CellCoord Tile => tile;
        public bool Owns(ScrObjectStateRequest request) => own.Contains(request);
        public bool Apply(ScrObjectStateRequest request) => apply(request);
        public bool Reached { get; set; }
    }

    /// <summary>
    /// ARC-SCRIPT-3587 (slice 2i of epic #3523): checks and applies the effects of a thrown item's hit or miss run (<see cref="AreaThrownItemScripts"/>) as a use run's, through the shared applier and this host's per-request path: every request is
    /// checked before anything applies. <paramref name="own"/> holds the object-state requests the caller planned and carries out itself through <paramref name="applyOwn"/>, in action order with the others; a creation next to
    /// <paramref name="item"/> is placed at <paramref name="tile"/>. ARC-SCRIPT-3646 (ledger TZ1, 0x441980): the item's own local flags and counters are written back after the effects (<paramref name="loaded"/> is the loaded element of a map item at the run's point),
    /// unless the run destroyed or transformed the item (the original writes them onto the destroyed object); a destroy of the item itself is applied when it has no destroy script (<paramref name="destroyScript"/>). A teleport of the hero is recorded after the run applied (TT20).
    /// <c>Started</c> is whether the apply began: a result that is no success then left the earlier steps applied.
    /// </summary>
    internal (AreaScriptedUse Result, bool Started) ApplyThrownRun(ScrRunResult run, ScrObjectRef item, CellCoord tile, IReadOnlySet<ScrObjectStateRequest> own, Func<ScrObjectStateRequest, bool> applyOwn,
        ScrSlot? loaded, Func<int, ScrSlot?> loadedAt, bool destroyScript, ThrownImmediate? immediate = null)
    {
        if (_content is null)
        {
            ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, run.Point, ScrRefusalRecord.CurrentHost, "no script content");
            return (new(AreaScriptedUseOutcome.ContentUnavailable, null, [], run, $"script {run.Script}: no script content"), false);
        }
        var thrown = new ThrownApply(item, tile, own, applyOwn, loadedAt, () => destroyScript);
        var previous = _thrown;
        _thrown = thrown;
        try
        {
            var finished = Finish(run, teleport => ItemTeleportRefusal([teleport]), writeback => WriteThrownSlot(writeback, item, run.Point, loaded), item, immediate: immediate?.Scope);
            // Only a run that ended the item keeps its landing cell: an item that lives on may move and end elsewhere.
            if (_session.IsItemDestroyed(item.Code)) _thrownCells[item.Code] = tile;
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
            return (finished, thrown.Reached || immediate?.Scope.Applied == true);
        }
        finally { _thrown = previous; }
    }

    /// <summary>ARC-SCRIPT-4373 (ledger IAT20): a thrown item's run as one immediate run of this host. <see cref="Options"/> go to the dispatcher: every effect group the earlier parts moved applies at its line through this host's own paths (the thrown item's destroy of itself, its slots and the like read
    /// <see cref="ThrownApply"/>, set from here until <see cref="Dispose"/>), in action order, up to the run's transform (40), which stays collected, so every later object state, creation, slot, fade and follow is too (a story or flag write still applies at its line) and the thrown-item host applies it with the made critter, as before. <see cref="Scope"/> goes to
    /// <see cref="ApplyThrownRun"/>, which finishes the run with it. Without script content here the options are plain (the apply then refuses the run, nothing applied).</summary>
    internal sealed class ThrownImmediate : IDisposable
    {
        private readonly Action _restore;
        internal ThrownImmediate(ScrRunOptions options, ImmediateScope scope, Action restore) => (Options, Scope, _restore) = (options, scope, restore);
        public ScrRunOptions Options { get; }
        public ImmediateScope Scope { get; }
        public void Dispose() => _restore();
    }

    // ARC-SCRIPT-4373 (review nit): a run that ends before its finish (an unreadable script, a host that could not answer) leaves the remove-item lines of its at-line destroys in the long-lived list: they go with the run, as a finish's do.
    private void TrimRemovals(int from)
    {
        if (_removalMessages.Count > from) _removalMessages.RemoveRange(from, _removalMessages.Count - from);
    }

    /// <summary>ARC-SCRIPT-4373: starts the immediate run of a thrown item (<see cref="ThrownImmediate"/>). <paramref name="destroyScript"/> reads the item's destroy slot as it stands when asked (a change script of the run may write one before the destroy).</summary>
    internal ThrownImmediate BeginThrownRun(ScrObjectRef item, CellCoord tile, Func<int, ScrSlot?> loadedAt, Func<bool> destroyScript, ScrRuleProfile rules, ScrAdmissionSet admission)
    {
        var previous = _thrown;
        var scope = new ImmediateScope(_removalMessages.Count);
        if (_content is null) return new ThrownImmediate(new ScrRunOptions { Rules = rules, Admission = admission }, scope, () => { });
        _thrown = new ThrownApply(item, tile, new HashSet<ScrObjectStateRequest>(), _ => false, loadedAt, destroyScript);
        return new ThrownImmediate(ImmediateRun(rules, scope, admission), scope, () => { _thrown = previous; TrimRemovals(scope.RemovalFrom); });
    }

    /// <summary>ARC-SCRIPT-3657 (ledger TZ2): one object-state request of a thrown run on the critter its transform made, bound to it: checked now, over the state the earlier steps left, and applied through the one per-request path.
    /// <c>Why</c> names a request this host cannot apply, which is left out; <c>Ok</c> is false when the session refused the apply.</summary>
    internal (bool Ok, string? Why) ApplyMadeRequest(ScrObjectStateRequest request) =>
        ObjectStateRefusal([], [request]) is { } why ? (true, why) : (ApplyObjectState(request), null);

    /// <summary>ARC-SCRIPT-3657: checks and applies the other effects of a thrown run that name the critter <paramref name="made"/> by its transform (<see cref="ScrEffects.SplitByName"/>, rebound to it), after the run's own were applied.</summary>
    internal AreaScriptedUse ApplyThrownTail(ScrRunResult tail, ScrObjectRef made) => Finish(tail, teleport => ItemTeleportRefusal([teleport]), _ => true, made);

    // ARC-SCRIPT-3646: where each thrown item that its run, applied by this host, destroyed or transformed had landed (<see cref="CellOf"/>).
    private readonly Dictionary<string, CellCoord> _thrownCells = new(StringComparer.Ordinal);

    // ARC-SCRIPT-3646 (ledger TZ1, 0x441980 → 0x4F01D0): the changed header of the run goes back to the item. After a destroy or a transform the original writes it to the destroyed object, so nothing reads it. A made or kit item, and one
    // the session already keeps a slot of, takes it in the session's item slots; a map item as map changes against its loaded element, as a use run keeps an object's slot.
    private bool WriteThrownSlot(ScrWriteback writeback, ScrObjectRef item, int? point, ScrSlot? loaded)
    {
        if (writeback.Source != ScrSource.Object || writeback.Attachee != item || writeback.Point != point) return false;
        if (_session.IsItemDestroyed(item.Code)) return true;
        if (_session.QueryPrototypeItemKind(item.Code) is not null || _session.QueryItemScriptSlot(item.Code, writeback.Point) is not null)
            return _session.StoreItemScriptSlot(_session.Version, new(item.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected;
        return loaded is { } element && _session.ApplyChanges(_session.Version, null, SlotEdits(item, writeback.Point, writeback.Slot, element)).Disposition != GameSessionDisposition.Rejected;
    }

    // ARC-SCRIPT-3658 (ledger TZ14): a slot of the thrown item itself that a call script ex or change script of its run wrote, at any point: kept where its own header write-back is kept, and lost with a destroyed item.
    private bool IsThrownItemSlot(ScrWriteback write) => _thrown is { } thrown && write.Source == ScrSource.Object && write.Attachee == thrown.Item;
    private bool CanKeepThrownItemSlot(ScrWriteback write) => _session.IsItemDestroyed(_thrown!.Item.Code) || _session.QueryPrototypeItemKind(_thrown.Item.Code) is not null
        || _session.QueryItemScriptSlot(_thrown.Item.Code, write.Point) is not null || KeptAsMapChanges(write.Point) && _thrown.LoadedAt(write.Point) is not null;

    /// <summary>ARC-SCRIPT-3646: the slot of a map item at a point as the session's map changes left it over its loaded element <paramref name="loaded"/>.</summary>
    internal ScrSlot LyingItemSlot(ScrObjectRef item, int point, ScrSlot loaded) => OverMapChanges(item, point, loaded);

    // ARC-SCRIPT-3597: the object states of a handed-up item run, applied by the shared step through this host's one per-request path. The move itself is applied now (and the shown map may be another one), so each request is checked
    // again just before it applies, over the state the earlier ones left: one that cannot apply any more is left out and noted, and the others still apply. The lines the item scripts of its item actions printed wait for the viewer.
    private string? ApplyItemObjectStates(IReadOnlyList<ScrObjectStateRequest> states)
    {
        string? left = null;
        var from = _removalMessages.Count;
        var applied = ScrEffectApplier.ApplyObjectStates(states, request =>
        {
            if (ItemObjectStateRefusal([request]) is not { } why) return ApplyObjectState(request);
            left ??= why;
            return true;
        });
        _itemHandUpLines.AddRange(_removalMessages.GetRange(from, _removalMessages.Count - from));
        _removalMessages.RemoveRange(from, _removalMessages.Count - from);
        return applied ? left : "the session refused an object state";
    }

    /// <summary>ARC-SCRIPT-3597: the first object-state request of an item move's runs this host cannot apply, named; null when every one can be.</summary>
    internal string? ItemObjectStateRefusal(IReadOnlyList<ScrObjectStateRequest> states) =>
        // A move made while an item's use run applies must not borrow that run's destroy of the item in use: the hand-up is applied later, with no item in use.
        _itemUse is { } used && states.Any(request => request.Change == ScrObjectStateChange.Destroy && request.Object == used)
            ? $"destroy of {used.Code}, the item in use, is not modelled in an item move"
            : ObjectStateRefusal([], states);

    /// <summary>ARC-SCRIPT-3598: the first use item with skill request (79) of an item move's runs this host cannot start, named; null when every one can be (<see cref="SkillUseRefusal(IReadOnlyList{ScrSkillUse})"/>, as for a use run).</summary>
    internal string? ItemSkillUseRefusal(IReadOnlyList<ScrSkillUse> uses) => SkillUseRefusal(uses);

    // ARC-SCRIPT-3598: one request of a handed-up item run, checked again just before it starts (the move is applied now).
    private string? ApplyItemSkillUse(ScrSkillUse use)
    {
        if (SkillUseRefusal([use]) is { } why) return why;
        StartSkillUse(use);
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-3598 (TT20): why the teleports of an item move's runs cannot be recorded, or null. The original's slot holds one request whoever makes it, so the hero's together with another object's is not told apart (as in a use run and a talk
    /// run); the hero's goes through <see cref="AreaScriptWorld.HeroTeleportRefusal"/>, an NPC's through <see cref="NpcTeleportRefusedBecause"/>.
    /// </summary>
    internal string? ItemTeleportRefusal(IReadOnlyList<ScrTeleport> teleports)
    {
        var heroAsked = teleports.Any(t => IsPc(t.Object));
        if (heroAsked && teleports.Any(t => !IsPc(t.Object))) return "a move that teleports the hero and another object is not modelled";
        foreach (var teleport in teleports)
            if (!heroAsked) { if (NpcTeleportRefusedBecause(teleport) is { } npcWhy) return npcWhy; }
            else if (_world?.HeroTeleportRefusal is not { } hero || _world.RequestHeroTeleport is null) return "a teleport of the hero is not modelled here";
            else if (hero(teleport) is { } heroWhy) return heroWhy;
        return null;
    }

    // ARC-SCRIPT-3598: the teleports of one handed-up item run, checked again and recorded in action order: the hero's as the map transfer (a pending one drops it, TR4), an NPC's in the session's change-of-place slot.
    private string? ApplyItemTeleports(IReadOnlyList<ScrTeleport> teleports)
    {
        if (ItemTeleportRefusal(teleports) is { } why) return why;
        foreach (var teleport in teleports)
            if (IsPc(teleport.Object)) _world!.RequestHeroTeleport!(teleport);
            else RequestNpcTeleport(teleport);
        return null;
    }

    /// <summary>ARC-SCRIPT-4671: whether an item run's hand-ups were applied as the run ended, so the outputs they left (lines, awards, floats,
    /// schematics, creations, sounds) wait here for the viewer, which clears it as it takes them.</summary>
    public bool HasItemHandUpOutputs { get; set; }

    private readonly List<SessionScriptMessage> _itemHandUpLines = [];

    /// <summary>ARC-SCRIPT-3597: the lines the item scripts run by handed-up item actions printed since the last call, in order, for the message window.</summary>
    public IReadOnlyList<SessionScriptMessage> TakeItemHandUpLines()
    {
        var lines = _itemHandUpLines.ToArray();
        _itemHandUpLines.Clear();
        return lines;
    }

    // ARC-SCRIPT-3586: the creations of a handed-up item run, checked again (the shown map may be another one by now) and made by the shared step.
    private bool CreateFromItemRun(ScrEffects effects) => Creatable(effects.Creations) is null && ApplyCreations(effects);

    /// <summary>ARC-SCRIPT-3586: the first create object of an item move's runs this host or the session cannot make, named; null when every one can be.</summary>
    internal string? ItemCreationRefusal(IReadOnlyList<ScrCreateRequest> creations) => Creatable(creations);

    /// <summary>ARC-UI-049: the reading actions of the runs applied since the last call whose viewer is the PC, in order.</summary>
    public IReadOnlyList<ScrReadingRequest> TakeReadings() => _outputs.TakeReadings();

    /// <summary>
    /// The session entity of a row: a mobile's own id (<see cref="AreaConversationState.EntityId"/>, as the inventory and
    /// dialog hosts name it); a sector object's sector and window ordinal, because sector objects carry a null id and so
    /// share one id digest (the transition reader and the area owner key them the same way).
    /// </summary>
    public static string EntityId(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // ARC-TECHNOLOGY-5459, ARC-MAGIC-5489: the key of a laid trap marker or a created scenery carries its whole session entity (it is no oid: entity).
        if (row.Key.SourceSha256 is Arcanum.Data.Objects.CreatedObjectRows.MarkerSource or Arcanum.Data.Objects.CreatedObjectRows.ScenerySource) return row.Key.ObjectIdSha256;
        // A static row without a sector is not a use site here (the transfers match statics by sector and ordinal).
        return row.Key.Kind == AreaSourceKind.Static && row.Key.Sector is { } sector ? $"sector:{sector}:{row.Key.SourceIndex}" : AreaConversationState.EntityId(row);
    }

    private readonly GameSessionOwner _session;
    private readonly IReadOnlyCollection<AreaInventoryMap> _maps;
    private readonly ScriptContent? _content;
    private readonly int _shownMap;
    private readonly List<SessionExperienceAward> _awards = [];

    /// <summary>ARC-SCRIPT-019: the experience awards the runs' completed quests gave since the last call, in order; the viewer passes
    /// their follower steps and level-up messages on.</summary>
    public IReadOnlyList<SessionExperienceAward> TakeAwards()
    {
        var awards = _awards.ToArray();
        _awards.Clear();
        return awards;
    }
    private readonly Dictionary<string, AreaObjectRecord> _shown = new(StringComparer.Ordinal);
    // ARC-WORLD-081: the shown map's scenery in snapshot order, for the vicinity; ARC-SCRIPT-047: its NPCs likewise.
    // ARC-SCRIPT-2041: its portals likewise (focus kind 19); ARC-SCRIPT-2322: its containers (focus kinds 17 and 18).
    private readonly List<(string Entity, AreaObjectRecord Row)> _scenery = [], _npcs = [], _portals = [], _containers = [];
    private readonly AreaScriptWorld? _world;
    private readonly List<AreaScriptCreation> _created = [];
    private (string Entity, AreaObjectRecord Row)? _clicked;

    /// <summary>ARC-WORLD-081: the create objects of the runs applied since the last call, in order.</summary>
    public IReadOnlyList<AreaScriptCreation> TakeCreations()
    {
        var created = _created.ToArray();
        _created.Clear();
        return created;
    }

    /// <param name="shownMap">The shown map's runtime number.</param>
    /// <param name="shown">The shown map's object rows (its snapshot's): any of them can be the attachee or a guard's object.</param>
    /// <param name="maps">The loaded maps' inventory rows (items and holders), for objects of other maps.</param>
    /// <param name="content">The game's scripts; null when they could not be loaded. The host borrows it.</param>
    /// <param name="world">ARC-WORLD-081: the viewer's answers for the world actions; without it the vicinity is empty, a create object is
    /// not applied (the run's effects are refused) and random still draws.</param>
    public AreaUseScriptHost(GameSessionOwner session, int shownMap, IEnumerable<AreaObjectRecord> shown, IReadOnlyCollection<AreaInventoryMap> maps,
        ScriptContent? content, AreaScriptWorld? world = null)
    {
        _world = world;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        ArgumentNullException.ThrowIfNull(shown);
        _maps = maps ?? throw new ArgumentNullException(nameof(maps));
        _content = content;
        _shownMap = shownMap;
        // A mobile id repeated by several rows keeps the first; the clicked row answers for its own (Run).
        foreach (var row in shown)
        {
            _shown.TryAdd(EntityId(row), row);
            if (row.Type == SceneryType && row.WorldX is not null && row.WorldY is not null) _scenery.Add((EntityId(row), row));
            if (row.Type == PortalObjectType && row.WorldX is not null && row.WorldY is not null) _portals.Add((EntityId(row), row));
            if (row.Type == ContainerObjectType && row.WorldX is not null && row.WorldY is not null) _containers.Add((EntityId(row), row));
            if (row.Type == NpcType && row.WorldX is not null && row.WorldY is not null && _shown[EntityId(row)] == row) _npcs.Add((EntityId(row), row));
        }
    }

    /// <summary>
    /// ARC-SCRIPT-1165 (E5-c): the effect rule of a blessing or curse number (the module's blessing and curse table's effect entry, then the effect table's rule), which a script's add blessing (25) or add curse (27)
    /// needs; the viewer sets it once the tables are read. Without it such an action is refused (<see cref="AreaScriptStory.Apply"/>).
    /// </summary>
    public Func<SessionBlessingKind, int, SessionEffectDefinition?>? BlessingEffects { get; set; }

    /// <summary>ARC-SCRIPT-2787: where an object's shown name comes from for <c>@npcname@</c> in a printed or floated line (<see cref="AreaDialogNames.NpcNameSource"/>); null: the diagnostic placeholder.</summary>
    public Func<AreaObjectRecord, string?>? NpcName { get; set; }

    /// <summary>ARC-SCRIPT-2811 (ledger NM3, NM4): where any object's shown name comes from as an observer sees it (<see cref="AreaDialogNames.ObjectNameSource"/>): the not-yet-met description an NPC triggerer's <c>@pcname@</c> prints, an item attachee's
    /// name; null: those names are not read (a printed line prints the hero's name, an item host's line naming them is refused).</summary>
    public AreaObjectNameSource? ObjectName { get; set; }

    /// <summary>ARC-SCRIPT-2811: the name a printed line's token prints for <paramref name="row"/> (empty when its name has no text); null when this host has no name source.</summary>
    public string? LineName(AreaObjectRecord row, CritterRecognition recognition, bool markedIdentified)
    {
        ArgumentNullException.ThrowIfNull(row);
        return ObjectName is { } source ? source(row, recognition, markedIdentified) ?? string.Empty : null;
    }

    /// <summary>ARC-SCRIPT-2811: <see cref="LineName(AreaObjectRecord, CritterRecognition, bool)"/> of the row this host reads for <paramref name="obj"/>; null for an object it has no row of (and for the hero, whose name is the session's).</summary>
    public string? LineName(ScrObjectRef obj, CritterRecognition recognition, bool markedIdentified) => !IsPc(obj) && Row(obj) is { } row ? LineName(row, recognition, markedIdentified) : null;

    /// <summary>
    /// ARC-SCRIPT-2811 (ledger NM4): the names of a printed line: <c>@pcname@</c> is the first object of the line context, the run's triggerer: the hero's player name, or for an NPC (or any other object this host has a row of, observer none) its name
    /// read by <see cref="ObjectName"/> (an NPC's not-yet-met description); <c>@npcname@</c> is the attachee, its own observer (a recognized NPC). An object with no row or a host with no source keeps the hero's name and the speaker name of <see cref="NpcName"/>.
    /// </summary>
    private DialogSpeakerNames LineNames(ScrObjectRef? triggerer, ScrObjectRef? attachee)
    {
        var pcName = triggerer is { } who ? LineName(who, CritterRecognition.NotRecognized, false) : null;
        // The attachee is its own observer; an item the session marked identified shows its identified name (ObjectName reads the marks, the NpcName source only the stored flags).
        var npcName = attachee is not { } at ? AreaDialogNames.NpcName(NpcName, null)
            : IsPc(at) ? AreaDialogNames.PcName(_session)
            : Row(at) is { } row && ObjectName is not null ? LineName(row, CritterRecognition.Recognized, row.Type is >= 5 and <= 14 && _session.QueryItemIdentified(at.Code))
            : AreaDialogNames.NpcName(NpcName, Row(at));
        return AreaDialogNames.Of(_session, AreaConversationProfile.Diagnostic.Names, pcName, npcName);
    }

    // SQ1–SQ12 (ARC-SCRIPT-1165): the story and time questions, from the session.
    /// <summary>
    /// ARC-SCRIPT-3914 (ledger TZ46): get skill (47). The PC's effective level from the session hero; 0 for an object that is no critter. Not modelled (null, so the dispatch ends with nothing applied) for a session without a hero
    /// and for an NPC, whose effects' changes this host does not read: the installed use and tile scripts that ask (1628, 3039, 3040) leave the script before it unless the triggerer is the PC.
    /// </summary>
    public int? SkillLevel(ScrObjectRef obj, int skill) => skill is < 0 or >= SkillRules.BasicCount + SkillRules.TechCount ? 0
        : IsPc(obj) ? _session.QueryHeroSkills()?[(Skill)skill].Level
        : Row(obj) is { Type: not (NpcType or PcType) } ? 0 : null;

    public ScrGameTime? Time() => AreaScriptStoryQueries.Time(_session);
    public int GlobalQuestState(int quest) => AreaScriptStoryQueries.GlobalQuestState(_session, quest);
    public bool? RumorKnown(ScrObjectRef obj, int rumor) => AreaScriptStoryQueries.RumorKnown(_session, IsPc(obj), rumor);
    public bool RumorQuelled(int rumor) => AreaScriptStoryQueries.RumorQuelled(_session, rumor);
    public bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => AreaScriptStoryQueries.HasBlessing(_session, IsPc(obj), number, curse);

    private const int SceneryType = 3;

    /// <summary>
    /// ARC-WORLD-081 (PG3), ARC-SCRIPT-2976 (ledger VL1, VL5, VL8): the shown map's scenery within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, in the original's tile-list order
    /// (<see cref="TileListAround"/>); the PC's place is its live cell. Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : SceneryAround(at);

    private IReadOnlyList<ScrObjectRef> SceneryAround(CellCoord at) => TileListAround(_scenery, at);

    /// <summary>
    /// ARC-SCRIPT-2041 (PV1–PV3), ARC-SCRIPT-2976 (VL5, VL8): the shown map's portals within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, open, closed or locked alike, in the original's
    /// tile-list order (<see cref="TileListAround"/>). Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> PortalsInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : TileListAround(_portals, at);

    private const int OffsetXSlot = 2, OffsetYSlot = 3, TypeSpecificFlagsSlot = 36;
    private const long FlatObjectFlag = 0x4, FrontSceneryFlag = 0x200;

    /// <summary>
    /// ARC-SCRIPT-2976 (ledger VL5, SO2): the objects of the tile lists within reach in the original's walk: tile rows from the low y, the tiles of a row from the low x (a raster across the sector edges), and inside a tile the draw order: flat
    /// objects (object flag 0x4) first in insert order, a flat scenery with scenery flag 0x200 at the very front; then ascending by the second rank (v + h) and the first (v - h) of the offsets (<see cref="AreaScenePlan.BodyRanks"/>: the offsets' ranks, a portal's fixed offset by its art rotation), an equal pair in insert order, which for map-loaded objects is the file's record order, taken as the snapshot's. Not modelled: the wall rules of the insert (a wall on the tile can reorder portals and scenery; walls are no part of these lists), sectors that fail to lock, the moves and later inserts of objects (a moved or created object counts as newest) and the order of a fold.
    /// </summary>
    [OriginalFunction(0x4F20A0, OriginalFunctionScope.Partial)]
    private IReadOnlyList<ScrObjectRef> TileListAround(List<(string Entity, AreaObjectRecord Row)> list, CellCoord at)
    {
        return list.Select((s, index) => (s, index))
            .Where(t => Math.Abs(t.s.Row.WorldX!.Value - at.X) <= ScrWorld.VicinityReach && Math.Abs(t.s.Row.WorldY!.Value - at.Y) <= ScrWorld.VicinityReach && _world?.Gone(t.s.Row) != true)
            .Select(t => (t.s, t.index, Key: TileKey(t.s.Row, t.index)))
            .OrderBy(t => t.s.Row.WorldY!.Value).ThenBy(t => t.s.Row.WorldX!.Value)
            .ThenBy(t => t.Key.Group).ThenBy(t => t.Key.Second).ThenBy(t => t.Key.First).ThenBy(t => t.index)
            .Select(t => new ScrObjectRef(_shownMap, t.s.Entity)).ToArray();
    }

    /// <summary>The place of an object in its tile's list: group 0 the flats (a front scenery before the rest, by the group), group 1 the upright ones with their two ranks (SO2).</summary>
    private (int Group, int Second, int First) TileKey(AreaObjectRecord row, int index)
    {
        var flags = Number(row, ObjectFlagsSlot) ?? 0;
        if ((flags & FlatObjectFlag) != 0)
            return row.Type == SceneryType && ((Number(row, TypeSpecificFlagsSlot) ?? 0) & FrontSceneryFlag) != 0 ? (-1, -index, 0) : (0, 0, 0);
        var (first, second) = AreaScenePlan.BodyRanks(row.Type, unchecked((uint)(Number(row, CurrentArtSlot) ?? 0)), unchecked((int)(Number(row, OffsetXSlot) ?? 0)), unchecked((int)(Number(row, OffsetYSlot) ?? 0)));
        return (1, second, first);
    }

    /// <summary>
    /// ARC-SCRIPT-2319 (GF2, GF5): the direct followers of <paramref name="leader"/> as the session's follower array holds them (field 0xF1; <see cref="GameSessionOwner.QueryFollowers"/>): the hero's party followers for the PC, an NPC's own followers for an
    /// NPC row of the shown map; nothing for any other object (the original reads a non-critter as having none). The followers are named on the shown map, as the leader tests of <see cref="Leader"/> and the follower walk of the critter-state
    /// conditions name them; a follower standing on another map is the carried companion of the shown map's seed (FM1).
    /// </summary>
    [OriginalFunction(0x4411C0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<ScrObjectRef> FollowersOf(ScrObjectRef leader)
    {
        if (IsPc(leader)) return _session.QueryParty().Followers.Select(f => new ScrObjectRef(_shownMap, f.Entity)).ToArray();
        if (Row(leader) is not { Type: NpcType }) return [];
        return _session.QueryFollowers(leader.Code).Select(f => new ScrObjectRef(leader.Map, f)).ToArray();
    }

    /// <summary>
    /// ARC-SCRIPT-2322 (CV1–CV3): the shown map's containers within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, in snapshot order (the portals' rule with the
    /// container type). Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> ContainersInVicinity(ScrObjectRef centre)
    {
        if (VicinityCentre(centre) is not { } at) return [];
        return ContainersAround(at);
    }

    /// <summary>
    /// ARC-SCRIPT-2335 (IV2): the containers in the vicinity of an item, the attachee of its insert-item script: the scan is centred on the item's own location field, which an insertion does not write, so it is the tile its map data
    /// gives (a held item keeps the tile it had where the map placed it, also on another map than its own: the original scans the current map around the stale coordinates, so an item taken to another map reads the row of its origin map) or, for an item the session put on the ground, the tile it lies on; null for an item of another map, one without a row (made at run time) or without a tile.
    /// </summary>
    public IReadOnlyList<ScrObjectRef>? ContainersNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? ContainersAround(cell) : null;

    /// <summary>ARC-SCRIPT-4010 (ledger IV80, IV81): the containers in the vicinity of the hero, the attachee an insert-item script named in the item's place with assign object (2947): the scan is centred on the
    /// attachee's own location field, the hero's live tile. Null for any other object, a hero named on another map or one without a tile.</summary>
    public IReadOnlyList<ScrObjectRef>? ContainersNearHero(ScrObjectRef hero) => IsPc(hero) && hero.Map == _shownMap && Place(hero) is { } cell ? ContainersAround(cell) : null;

    /// <summary>ARC-SCRIPT-2376 (IV25, PG3): the scenery in the vicinity of an item, the attachee of its insert-item script, around the same centre as <see cref="ContainersNearItem"/> (null when the item has none).</summary>
    public IReadOnlyList<ScrObjectRef>? SceneryNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? SceneryAround(cell) : null;

    /// <summary>ARC-SCRIPT-2376 (IV25, TG4): the PCs and NPCs in the vicinity of an item, the attachee of its insert-item script, around the same centre as <see cref="ContainersNearItem"/> (null when the item has none).</summary>
    public IReadOnlyList<ScrObjectRef>? CrittersNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? CrittersAround(cell) : null;

    /// <summary>ARC-SCRIPT-3786 (ledger TZ34): the PCs and NPCs around a container of the shown map, the attachee of its transfer script (altar 2145 names everyone in the vicinity), by the container's place; null for any
    /// other object.</summary>
    public IReadOnlyList<ScrObjectRef>? CrittersNearContainer(ScrObjectRef container) =>
        container.Map == _shownMap && Row(container) is { Type: ContainerObjectType } && Place(container) is { } cell ? CrittersAround(cell) : null;

    /// <summary>
    /// ARC-SCRIPT-2323 (ledger MSC12, KV1–KV6): the items lying on the shown map within <see cref="ScrWorld.VicinityReach"/> tiles of the centre (<see cref="VicinityCentre"/>) on both axes, not destroyed or switched
    /// off, in the order of the session's ground view (the original's order, the sectors' mobile lists, is not read); an item in an inventory or a junk pile is not on the ground. Empty for a centre without a place.
    /// </summary>
    public IReadOnlyList<ScrObjectRef> ItemsInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is { } at ? ItemsAround(at) : [];

    private IReadOnlyList<ScrObjectRef> ItemsAround(CellCoord at)
    {
        var map = new SessionMapId(_shownMap);
        // A map whose inventory seed is not attached has only the items the session itself laid on it.
        var lying = _session.QueryMapInventory(map) is { } view
            ? view.Ground.Select(ground => (ground.Item.Entity, ground.Cell))
            : _session.QueryPlacedItems().Where(placed => placed.Map == map).Select(placed => (placed.Entity, placed.Cell));
        return lying.Where(item => Math.Abs((long)item.Cell.X - at.X) <= ScrWorld.VicinityReach && Math.Abs((long)item.Cell.Y - at.Y) <= ScrWorld.VicinityReach && !_session.IsItemDestroyed(item.Entity))
            .Select(item => new ScrObjectRef(_shownMap, item.Entity))
            // Off or gone in the map data or the session, as the other vicinity scans leave such objects out.
            .Where(item => Row(item) is not { } row || _world?.Gone(row) != true && IsSwitchedOff(item) != true).ToArray();
    }

    // ARC-SCRIPT-2323: an item lying on the shown map that the session can destroy there: one it put on the ground, or an NPC's item lying where it dropped.
    private bool LyingScriptItem(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && IsItemObject(obj)
        && (_session.QueryPlacedItems().Any(placed => placed.Entity == obj.Code && placed.Map.RuntimeMap == _shownMap) || _session.QueryDroppedItem(obj.Code) is { } dropped && dropped.Map.RuntimeMap == _shownMap);

    // The item's own location field as the host reads it (IV2, IV8): the placed cell of a session-dropped item lying on the ground, else the tile it last lay on after the session dropped it and took it up again or a pickup took it from the ground where an NPC dropped it, a container spilled it or a push left it (a held item keeps that stale
    // location field in the original, also on another map: the scan is of the shown map around those coordinates), else the tile of its map data or of the carried item's row; null for an item of another map with no drop, or one without a tile.
    // ARC-SCRIPT-1704: with <paramref name="anyMap"/> (a vicinity scan, whose centre is the location field whichever map the reference names) an item named on another map reads its row by identity too, and a dropped item matches on its origin map.
    private CellCoord? ItemCentre(ScrObjectRef item, bool anyMap = false)
    {
        if ((item.Map == _shownMap || anyMap) && _session.QueryPlacedItems().FirstOrDefault(p => p.Entity == item.Code && (p.Map.RuntimeMap == item.Map || anyMap && p.Origin?.RuntimeMap == item.Map)) is { } placed) return placed.Cell;
        if (_session.QueryItemLastDrop(item.Code) is { } dropped) return dropped;
        if (item.Map != _shownMap && !anyMap) return null;
        // ARC-SCRIPT-2701 (IV8): a map-data item lying loose on another tile than its data holds (a drop of an NPC, a spill, a throw's landing, a push) reads that tile, also in the insert-item run of its own pickup.
        if (_session.QueryItemLooseCell(item.Code) is { } loose) return loose;
        // Only an item has this centre: a callee a call script ex runs for an NPC or scenery asks the use host's own scans (live cells), so such an attachee has no answer here and the session refuses the move.
        return (Row(item) ?? CarriedItemRow(item)) is { Type: >= FirstItemType and <= LastItemType, WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue ? new CellCoord((int)x, (int)y) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-2975 (ledger VL2, VL3, VL6): the containers within reach, in the original's order: sector rows from the low y, the sectors of a row from the low x (64-tile sectors), inside a sector newest first, which for a
    /// container (it never moves) is the reverse of its load order, read as the reverse of the snapshot order. Not modelled: a sector not loaded is skipped there, and the order of the loads of the sector's own file is taken as the snapshot's.
    /// </summary>
    private IReadOnlyList<ScrObjectRef> ContainersAround(CellCoord at)
    {
        return _containers.Select((s, index) => (s, index))
            .Where(t => Math.Abs(t.s.Row.WorldX!.Value - at.X) <= ScrWorld.VicinityReach && Math.Abs(t.s.Row.WorldY!.Value - at.Y) <= ScrWorld.VicinityReach && _world?.Gone(t.s.Row) != true)
            .OrderBy(t => t.s.Row.WorldY!.Value >> SectorShift).ThenBy(t => t.s.Row.WorldX!.Value >> SectorShift).ThenByDescending(t => t.index)
            .Select(t => new ScrObjectRef(_shownMap, t.s.Entity)).ToArray();
    }

    /// <summary>The sectors are 64 tiles wide (ledger VL1): a tile's sector is its coordinate shifted by this.</summary>
    private const int SectorShift = 6;

    /// <summary>
    /// ARC-SCRIPT-1704 (CP14, IV2): the centre of a vicinity scan whose centre is <paramref name="centre"/>. The original's vicinity builder reads the object's own location field (the object field reader's field 2, ledger CP14) and scans the current map around it, so an item
    /// (a combat-point script's weapon, which the hero carries from the map it took it on, or an NPC holds) is centred on its own stale location (<see cref="ItemCentre"/>: the tile a session-dropped item lies on, else the tile of its map data, read by
    /// identity from the origin map when the item is carried here), whichever map the reference names; any other object is centred on its place when it is of the shown map. Null (an empty scan) for an object without a place, a made or kit item
    /// (the location its creation wrote is not read) and an object of another map.
    /// </summary>
    private CellCoord? VicinityCentre(ScrObjectRef centre) => !IsPc(centre) && IsItemObject(centre) ? ItemCentre(centre, anyMap: true) : OnShownMap(centre) ? Place(centre) : null;

    /// <summary>
    /// ARC-SCRIPT-047 (TG4): the shown map's PCs and NPCs within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not
    /// destroyed or switched off, the centre itself and the dead included: the NPC rows at their live cells
    /// (<see cref="AreaScriptWorld.CritterCell"/>, else the row's), the critters the session created there (ARC-MAGIC-5587) and the PC at its live cell, listed in the original's order as far as it is read: sector rows from the low y, sectors from the low x, newest first inside a sector by the record of sector entries (ARC-SCRIPT-2975, ARC-MAGIC-5646, ledger VL2-VL4, VL6, VL10).
    /// Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    [OriginalFunction(0x440FF0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : CrittersAround(at);

    /// <summary>ARC-MAGIC-5646 (VL11): the same list with the PC first of its sector.</summary>
    public IReadOnlyList<ScrObjectRef> CrittersInVicinityPcFirst(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : CrittersAround(at, pcFirst: true);

    private IReadOnlyList<ScrObjectRef> CrittersAround(CellCoord at, bool pcFirst = false)
    {
        static bool Near(CellCoord cell, CellCoord at) => Math.Abs((long)cell.X - at.X) <= ScrWorld.VicinityReach && Math.Abs((long)cell.Y - at.Y) <= ScrWorld.VicinityReach;
        // ARC-MAGIC-5646 (VL3, VL10): inside a sector the latest entry comes first. The record numbers the creations and the crossings of everyone in one sequence; a map NPC it has no number for came with the map.
        var entries = _world?.SectorEntries?.Invoke() ?? new AreaSectorEntries();
        var found = new List<(ScrObjectRef Ref, CellCoord Cell, long Entered, int Index)>();
        // Off in the play mask (0x5E2F88 = 3): destroyed or switched off in the map data (object flags 0x1, 0x2) or gone in the session.
        for (var index = 0; index < _npcs.Count; index++)
        {
            var n = _npcs[index];
            if (((Number(n.Row, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0 || NpcOff(_session, _shownMap, n.Entity, Number(n.Row, ObjectFlagsSlot) ?? 0) || _world?.Gone(n.Row) == true) continue;
            var obj = new ScrObjectRef(_shownMap, n.Entity);
            if (Place(obj) is not { } cell || !Near(cell, at)) continue;
            var home = n.Row is { WorldX: { } hx, WorldY: { } hy } && hx is >= int.MinValue and <= int.MaxValue && hy is >= int.MinValue and <= int.MaxValue ? new CellCoord((int)hx, (int)hy) : cell;
            found.Add((obj, cell, entries.OfLoaded(n.Entity, cell, home), index));
        }
        var party = _world?.Companions?.Invoke() ?? [];
        // ARC-MAGIC-5587 (VL9): the critters the session created on the shown map (a summon, an encounter creature, a generator's copy, a script's), dead or alive, less the switched off (a destroyed one the session no longer
        // holds) and those of the party, listed below. The walk of 0x440B40 knows no difference. One the record has not seen (this run made it) is the newest, the last made first.
        foreach (var made in _session.QueryCreatedObjects(new SessionMapId(_shownMap)))
        {
            var obj = new ScrObjectRef(_shownMap, made.Entity);
            if (made.Kind != SessionCreatedKind.Critter || party.Any(c => c.Entity == made.Entity) || _world?.CreatedRow?.Invoke(made.Entity) is not { } row || Place(obj) is not { } cell) continue;
            entries.Admit(made.Entity, cell);
            var flags = Number(row, ObjectFlagsSlot) ?? 0;
            if ((flags & DestroyedObjectFlag) == 0 && !Destroyed(_session, _shownMap, made.Entity) && !NpcOff(_session, _shownMap, made.Entity, flags) && !_world.Gone(row) && Near(cell, at))
                found.Add((obj, cell, entries.Of(made.Entity), 0));
        }
        if (Place(Pc) is { } pc)
        {
            entries.Admit(null, pc);
            if (Near(pc, at)) found.Add((Pc, pc, pcFirst ? long.MaxValue : entries.Of(null), 0));
        }
        // ARC-SCRIPT-3530: the companions held here whose record is no row of the shown map's list. The party arrives the hero first, then its followers from the last to the first (VL10).
        foreach (var carried in party.Reverse())
        {
            var flags = Number(carried.Row, ObjectFlagsSlot) ?? 0;
            var obj = new ScrObjectRef(_shownMap, carried.Entity);
            if (_npcs.Any(n => n.Entity == carried.Entity) || (flags & DestroyedObjectFlag) != 0 || Destroyed(_session, carried.HomeMap, carried.Entity)
                || NpcOff(_session, carried.HomeMap, carried.Entity, flags) || Place(obj) is not { } cell) continue;
            entries.Admit(carried.Entity, cell);
            if (Near(cell, at)) found.Add((obj, cell, entries.Of(carried.Entity), 0));
        }
        // ARC-SCRIPT-2975 (VL2, VL3): sector rows from the low y, sectors from the low x, newest first inside a sector (rows that came with the map: the reverse of the snapshot order). Not modelled (VL6): sectors the original has not loaded.
        return found.OrderBy(f => (long)f.Cell.Y >> SectorShift).ThenBy(f => (long)f.Cell.X >> SectorShift).ThenByDescending(f => f.Entered).ThenByDescending(f => f.Index)
            .Select(f => f.Ref).ToArray();
    }

    /// <summary>
    /// ARC-SCRIPT-050 (GA2, GA3): what get area stores for any object of a run on the shown map, the current map of the original: the shown
    /// map's map-list area when it is not 0, else 0 unless the shown map is the start map, where the original places the object by its
    /// location (the nearest area whose town map is the object's sector's, 0x4CB630; ARC-DEV-178, <see cref="AreaScriptWorld.StartMapAreaAt"/>).
    /// Null (the line fails) when the world gives no map-list row (outside map mode), and on the start map when the object has
    /// no place here or the world cannot answer for its sector.
    /// </summary>
    public int? AreaOf(ScrObjectRef obj) => _world?.MapArea?.Invoke() is not { } map ? null
        : map.Area != 0 ? map.Area
        : !map.StartMap ? 0
        : Place(obj) is { } cell ? _world.StartMapAreaAt?.Invoke(cell) : null;

    /// <summary>ARC-DEV-157 (GS1, GS3): the PC's stat by the original's number from the session hero (<see cref="GameSessionOwner.QueryHeroScriptStat"/>), an NPC's of the shown map as <see cref="NpcStat"/>;
    /// null (the line fails) for any other object and for a stat that is not held.</summary>
    public int? EffectiveStat(ScrObjectRef obj, int stat) =>
        stat == PoisonStat ? Vitals(obj)?.Poison is { } poison ? Math.Clamp(poison, 0, Arcanum.Simulation.Combat.LifeLimits.MaxPoisonLevel) : null
        : IsPc(obj) ? _session.QueryHeroScriptStat(stat) : NpcStat(obj, stat);

    // ARC-SCRIPT-3894 (GS5, GS6): the stat of an NPC of the shown map (a follower of the party among them) from the world's stored stats and the session's effect list
    // (GameSessionOwner.QueryNpcScriptStat). The aptitude adds the adjustment of the sector the NPC stands in, so an NPC without a place has none.
    private int? NpcStat(ScrObjectRef obj, int stat)
    {
        if (!OnShownMap(obj) || _world?.NpcStats?.Invoke(obj.Code) is not { } npc) return null;
        var sector = 0;
        if (stat == Arcanum.Session.GameSessionOwner.ScriptStatAptitude)
        {
            if (Place(obj) is not { } cell || _world.SectorAptitude is not { } adjustment) return null;
            sector = adjustment(cell);
        }
        return _session.QueryNpcScriptStat(obj.Code, npc.Target, npc.Stats, stat, sector);
    }

    /// <summary>ARC-SCRIPT-4009: what an item event's run needs of an NPC of the shown map (<see cref="SessionItemCritter"/>); null for another map or without combat values.</summary>
    public SessionItemCritter? ScriptCritter(ScrObjectRef npc) =>
        OnShownMap(npc) && _world?.NpcStats?.Invoke(npc.Code) is { } known ? new(known.Target, known.Stats) : null;

    /// <summary>ARC-SCRIPT-1481 (VT5): the stat number of the poison level (24). The getter (0x4B0490) adds the object's effects to the base level and clamps to 0..1000 (the range tables 0x5B5194 and 0x5B5204); no installed effect changes it (ledger PZ6).</summary>
    public const int PoisonStat = 24;

    // ARC-SCRIPT-1481: the vitals of the PC (the session's life) or of an NPC of the shown map (the world's answer); null for any other object.
    private AreaScriptVitals? Vitals(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroLife() is { } life ? new(life.Status.HitPoints, life.Status.MaxHitPoints, life.Status.Fatigue, life.Status.MaxFatigue, life.Record.State.PoisonLevel) : null;
        return StandsHere(obj) ? _world?.Vitals?.Invoke(obj.Code) : null;
    }

    /// <summary>ARC-SCRIPT-1481 (VT1): get hit points, the current and the maximum of the PC or of an NPC of the shown map; null for another object (not modelled).</summary>
    public (int Current, int Maximum)? HitPoints(ScrObjectRef obj) => Vitals(obj) is { } v ? (v.HitPoints, v.MaxHitPoints) : null;

    /// <summary>ARC-SCRIPT-1481 (VT2): get fatigue points, as <see cref="HitPoints"/>.</summary>
    public (int Current, int Maximum)? FatiguePoints(ScrObjectRef obj) => Vitals(obj) is { } v ? (v.Fatigue, v.MaxFatigue) : null;

    /// <summary>ARC-SCRIPT-1481 (VT4, ledger WE2, EQ9): the item's power ratio for the PC or NPC that holds it, <see cref="Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio"/> of its complexity and the owner's aptitude (stat 16, clamped to the
    /// aptitude range); 100 for an owner the host holds a row for that is neither (ARC-SCRIPT-1662); null for an owner it has no row for, an NPC whose aptitude is not known, or an item the host does not know. ARC-SCRIPT-1562: a hero's worn item is read as the session has it (<see cref="GameSessionOwner.QueryWornPowerRatio"/>, the helper of the deferred item calls; a made item has no row), the
    /// rest of the items by their row; an NPC of the shown map has its aptitude from the world (<see cref="AreaScriptWorld.Aptitude"/>).</summary>
    public int? PowerRatio(ScrObjectRef item, ScrObjectRef owner)
    {
        if (IsPc(owner) && _session.QueryWornPowerRatio(item.Code) is { } worn) return worn;
        if (ComplexityOf(item) is not { } complexity || CritterAptitude(owner) is not { } holder) return null;
        // ARC-SCRIPT-1662 (WE2, CP8; exe 0x4614A0, 0x461540): an owner that is neither the PC nor an NPC (a container, scenery, an item) has its complexity as the item's power, so the ratio is 100 whatever the complexity (0 reads 100 as well).
        var limits = Arcanum.Simulation.Equipment.EquipmentLimits.MaxMagnitude;
        if (complexity < -limits || complexity > limits) return null;
        if (!holder.Critter) return 100;
        if (holder.Aptitude is not { } aptitude) return null;
        return Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio(complexity, Math.Clamp(aptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude));
    }

    /// <summary>
    /// ARC-SCRIPT-1562 (CP7, exe read 2026-11-13: action 80 at 0x44933F, 0x461620; <see cref="Arcanum.Simulation.Combat.AttackRules.MagickCancelChance"/>): the chance in percent that the target's aptitude cancels the item for the attacker: 0 unless both
    /// are a PC or an NPC (the original's type test of 0xF and 0x10); the aptitudes are the PC's of the session and an NPC's of the world. Null for an item without a row here, an NPC whose aptitude the world does not give, or an object the host has no row for.
    /// </summary>
    public int? MagickCancelPercent(ScrObjectRef item, ScrObjectRef attacker, ScrObjectRef target)
    {
        // The original's order: the attacker's type, then the target's (neither a critter: no chance, whatever the item); only then the aptitudes. A critter's aptitude is the attack path's, clamped to the aptitude range.
        if (CritterAptitude(attacker) is not { } from) return null;
        if (!from.Critter) return 0;
        if (CritterAptitude(target) is not { } to) return null;
        if (!to.Critter) return 0;
        if (ComplexityOf(item) is not { } complexity || from.Aptitude is not { } a || to.Aptitude is not { } b) return null;
        var (min, max) = (Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude);
        return Arcanum.Simulation.Combat.AttackRules.MagickCancelChance(complexity, Math.Clamp(a, min, max), Math.Clamp(b, min, max));
    }

    private const uint AnimalCritterFlag = 0x8;

    /// <summary>
    /// ARC-SCRIPT-1562 (CP9, exe read 2026-11-13: condition 37 at 0x4451B0 case 0x25): whether the object is an NPC with the animal critter flag (0xDA bit 0x8) as the session has it (<see cref="GameSessionOwner.QueryObjectFlags"/> over the row's stored flags); false for the PC and
    /// any other object type; null for an object this host has no row for or one whose fields do not read.
    /// </summary>
    public bool? IsAnimal(ScrObjectRef obj) => NpcCritterBit(obj, AnimalCritterFlag);

    // ARC-SCRIPT-1733: whether a critter-flag bit (field 0xDA) is set on an NPC as the session has the flags (the stored flags of the row under the written ones); false for the PC and any other object type (the original tests the object type 0x10 first); null for an object this
    // host has no row for or one whose fields do not read.
    private bool? NpcCritterBit(ScrObjectRef obj, uint bit)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type != NpcType) return false;
        return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter is { } critter
            ? (unchecked((uint)_session.QueryObjectFlags(obj.Code).Critter(unchecked((int)critter.Flags))) & bit) != 0 : null;
    }

    /// <summary>
    /// ARC-SCRIPT-1661 (CP11): whether the object is a PC or an NPC with the combat-mode bit (critter flags 0xDA bit 0x40000) as the session has it (<see cref="GameSessionOwner.QueryCombatMode"/>: the hero's, or the NPC's by entity); false for any other object type; null for an object
    /// this host has no row for.
    /// </summary>
    /// <remarks>Exe read 2026-11-13: condition 31 at 0x4451B0 case 0x1f, the test 0x4B3D50.</remarks>
    public bool? IsInCombat(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is not null && _session.QueryCombatMode(SessionCombatant.Hero);
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && _session.QueryCombatMode(SessionCombatant.Critter(obj.Code));
    }

    /// <summary>
    /// ARC-SCRIPT-1661 (CP12), ARC-SCRIPT-1705, ARC-SCRIPT-2574: this host adjusts the alignment (stat 19) of the hero, which the session stores as a base stat, and of an NPC row it reads: one of the shown map or of another map it was given, or a critter created at run time
    /// (the entry the stat setter writes into the NPC's stored base stats, kept as the written entry <c>npc.stat.19</c>; <see cref="NpcStoredAlignment"/>); every other stat and a scenery, portal or container stop the dispatch as not modelled.
    /// </summary>
    /// <remarks>Exe read 2026-11-13: action 137 at 0x447220 case 0x89, base stat 0x4B0740, stat setter 0x4B0980 with the range tables 0x5B5194 and 0x5B5204.</remarks>
    public bool CanAdjustStat(ScrObjectRef obj, int stat) =>
        stat == AreaScriptStory.AlignmentStat && (IsPc(obj) ? _session.QueryHero() is not null : NpcStoredAlignment(obj) is not null);

    // ARC-SCRIPT-1705, ARC-SCRIPT-2574: the stored base alignment (0x4B0740) of an NPC row (the shown map's, another given map's or a created critter's) with the entries the session wrote over the row's fields; null for an object that is no NPC, one with no row here, or fields that do not read.
    private int? NpcStoredAlignment(ScrObjectRef obj)
    {
        if (Row(obj) is not { } row || row.Type != NpcType) return null;
        var stats = AreaWrittenCritterFields.Read(_session, row)?.Critter?.BaseStats;
        return stats is { Count: Arcanum.Session.SessionCritterIndexedWrites.StatCount } ? stats[AreaScriptStory.AlignmentStat] : null;
    }

    /// <summary>ARC-SCRIPT-5099 (ledger SQ17 step 3, IV18; 0x4C4E60): the quest giver's reaction change of a set PC quest state in a run: the giver is the run's attachee, an NPC of the shown map; a quest now Accepted lifts
    /// its reaction toward the hero to 41 when it is lower, one now Completed adds 10 (the dialog's QU rule). Any other giver (an item, a tile, an NPC with no AI host here) is left as it is, as the original's type test does.</summary>
    internal bool QuestGiverReaction(ScrObjectRef giver, SessionQuestState now)
    {
        // A refused reaction write is not a refusal of the run (the quest is already stored; the dialog path reports it as indeterminate): the AI host's answer is the trace only.
        if (_world?.ScriptReaction is not { } react || !StandsHere(giver)) return true;
        if (now == SessionQuestState.Accepted)
        {
            if (_world.StandardReaction?.Invoke(giver.Code) is not { } current || current >= Arcanum.Simulation.Reaction.ReactionRules.AcceptedQuestReaction) return true;
            LastReaction = react(giver.Code, Arcanum.Simulation.Reaction.ReactionRules.AcceptedQuestReaction, true);
        }
        else LastReaction = react(giver.Code, Arcanum.Simulation.Reaction.ReactionRules.CompletedQuestBonus, false);
        return true;
    }

    // ARC-SCRIPT-1705, ARC-SCRIPT-2574 (0x4B0980 for an NPC, stat 19): the stored base alignment plus the number, clamped to -1000..1000, written as the object's base stat; the followers' re-check is the PC's only, so none is armed. A request the session refuses refuses the run.
    internal bool AdjustNpcStat(ScrObjectRef who, int stat, int delta)
    {
        if (stat != AreaScriptStory.AlignmentStat || NpcStoredAlignment(who) is not { } stored) return false;
        var next = (int)Math.Clamp((long)stored + delta, AreaCompanionData.MinAlignment, AreaCompanionData.MaxAlignment);
        if (next == stored) return true;
        // The record is kept on the NPC's own map (a created critter's is the shown one); the written entries are read by identity wherever the NPC stands.
        return _session.WriteCritterStat(_session.Version, new SessionMapId(StateMap(who)), AreaConversationState.EntityId(Row(who)!), AreaScriptStory.AlignmentStat, next).Disposition != GameSessionDisposition.Rejected;
    }

    private const uint ProwlingCritterFlag = 0x1, UndeadCritterFlag = 0x4, InvulnerableObjectFlag = 0x400000, InvisibleSpellFlag = 0x1,
        SummonedSpellFlag = 0x4000, NoStrayNpcFlag = 0x8000, AssociateBlockingObjectFlags = 0x102;

    // Object field 0x18 (obj_f_aid, slot 23): the art id the object was built with, which a polymorph does not change (the current art is field 1).
    private const int BaseArtSlot = 23;

    /// <summary>ARC-SCRIPT-1733 (CS1, exe read 2026-11-13: condition 10 at 0x4451B0, 0x4C0C40): met before, of an NPC toward the PC: the same object twice is true; a second object that is not the PC or a first that is not an NPC is false; else whether the NPC's reaction memory holds the PC
    /// in a remembered slot (<see cref="SessionReaction.MetBefore"/>), which the conversation slot is not, so it is false during the first talk. Null for an NPC this host has no row for.</summary>
    public bool? MetPcBefore(ScrObjectRef npc, ScrObjectRef pc)
    {
        if (npc == pc) return true;
        if (!IsPc(pc) || IsPc(npc)) return false;
        if (Row(npc) is not { } row) return null;
        return row.Type == NpcType && _session.QueryReactionRecord(npc.Code) is { MetBefore: true };
    }

    /// <summary>ARC-SCRIPT-2505 (ledger GR1): get reaction of the first object toward the second. A first object that is no NPC (the PC, or a row of the shown map that is not an NPC) gives 50 whatever the second object is: the
    /// enemy-list test reads only an NPC's list and the type tests that follow end at 50 (Kerghan's script 1105 line 57 loops over the vicinity, which holds the PC). An NPC of the shown map toward the PC is the standard effective reaction
    /// the world reads for it (the AI host's, the same session query the dialog's reaction conditions read), whether or not it is a dialog speaker. Null (not modelled) for a first object this host has no row for, an NPC toward a second
    /// object that is not the PC (its enemy list is not read here), or a world without the answer.</summary>
    public int? ReactionOf(ScrObjectRef npc, ScrObjectRef pc)
    {
        if (IsPc(npc)) return NonNpcReaction;
        if (Row(npc) is not { } row) return null;
        if (row.Type != NpcType) return NonNpcReaction;
        return IsPc(pc) && _world?.StandardReaction is { } ask ? ask(npc.Code) : null;
    }

    private const int NonNpcReaction = 50;

    /// <summary>ARC-SCRIPT-1733 (CS2, case 15): bit 0x1 of the spell flags (<see cref="SpellFlags"/>, field 0x14) of any object, the flags the session's spells wrote included.</summary>
    public bool? IsInvisible(ScrObjectRef obj) => SpellFlags(obj) is { } flags ? (unchecked((uint)flags) & InvisibleSpellFlag) != 0 : null;

    /// <summary>ARC-SCRIPT-1733 (CS3, case 25 → 0x4AF210 → 0x4AAB00): an NPC whose danger state is surrender (the fleeing bit 0x10 is read first and wins, then critter flag 0x4000), the session's danger record; false for the PC and any other object type.</summary>
    public bool? IsSurrendered(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && _session.QueryDanger(obj.Code).State == Arcanum.Simulation.Ai.DangerState.Surrender;
    }

    /// <summary>
    /// ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS4, case 26 → 0x4C1110, 0x460460): an NPC is in dialog while its conversation slot (entry 0 of the reaction-PC array, field 0x129) holds the PC: the session's reaction record. Every other object type, and the PC, goes to the dialog layer's callback
    /// (0x460460 → 0x567400 → 0x567420: in single player always the dialog slot 0 of the PC, whichever object was named), which returns the slot's word +0x1850: 1 from the dialog start (0x567460, after the NPC's conversation slot opened) until its close (0x5678D0,
    /// 0x567A20), else 0. The session's conversation slots tell the same span (<see cref="GameSessionOwner.QueryDialogOpen"/>: the conversation host opens an NPC's slot at the start and closes it at every exit), so a scenery or item answers as the PC does. Null for an object this host
    /// has no row for.
    /// </summary>
    public bool? IsInDialog(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryDialogOpen();
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType ? _session.QueryReactionRecord(obj.Code) is { InConversation: true } : _session.QueryDialogOpen();
    }

    /// <summary>ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS5): sight (0x4AF260) of an NPC of the shown map or the PC toward an NPC of it or the PC, through the AI host (<see cref="AreaScriptWorld.CanSee"/>); null for any other pair.</summary>
    public bool? CanSee(ScrObjectRef observer, ScrObjectRef target) => Perceives(observer, target, _world?.CanSee);

    /// <summary>ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS6): hearing (0x4AF470 at the normal loudness 1) of an NPC of the shown map or the PC toward an NPC of it or the PC, through the AI host (<see cref="AreaScriptWorld.CanHear"/>); null for any other pair.</summary>
    public bool? CanHear(ScrObjectRef listener, ScrObjectRef source) => Perceives(listener, source, _world?.CanHear);

    private bool? Perceives(ScrObjectRef from, ScrObjectRef to, Func<string, string, bool?>? check)
    {
        if (check is null || (!IsPc(from) && !StandsHere(from))) return null;
        if (!IsPc(to) && !StandsHere(to)) return null;
        return check(IsPc(from) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : from.Code, IsPc(to) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : to.Code);
    }

    /// <summary>ARC-SCRIPT-1733 (CS7, case 30): object flag 0x400000 (field 0x13) of any object: the PC's and an NPC's as the session has them (the stored flags under the written ones), another row's as stored; null for an object this host has no row for.</summary>
    public bool? IsInvulnerable(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : (unchecked((uint)_session.QueryObjectFlags(AreaScriptHost.PcCode).Object(0)) & InvulnerableObjectFlag) != 0;
        if (Row(obj) is not { } row) return null;
        var stored = unchecked((int)(Number(row, ObjectFlagsSlot) ?? 0));
        return (unchecked((uint)(row.Type == NpcType ? _session.QueryObjectFlags(obj.Code).Object(stored) : stored)) & InvulnerableObjectFlag) != 0;
    }

    /// <summary>ARC-SCRIPT-1733 (CS8, case 38): an NPC with the undead critter flag (0xDA bit 0x4); false for the PC and any other object type.</summary>
    public bool? IsUndead(ScrObjectRef obj) => NpcCritterBit(obj, UndeadCritterFlag);

    /// <summary>ARC-SCRIPT-1733 (CS9, case 51 → 0x45EDE0): the prowling bit (0xDA bit 0x1) of a PC or an NPC, which the session keeps as concealment of the hero and of its followers (<see cref="GameSessionOwner.IsConcealed"/>); an NPC also reads prowling when its stored critter flags hold the bit; false for any other object type.</summary>
    public bool? IsProwling(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is not null && _session.IsConcealed(SessionCombatant.Hero);
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && (_session.IsConcealed(SessionCombatant.Critter(obj.Code)) || NpcCritterBit(obj, ProwlingCritterFlag) == true);
    }

    /// <summary>ARC-SCRIPT-1772 (CQ1, exe read 2026-11-13: action 38 at 0x447220 case 0x26, 0x45D010): an NPC's social class (field 0x128, the map data's; no script or action writes it), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? SocialClassOf(ScrObjectRef obj) => NpcField(obj, row => row.EffectiveFields.FirstOrDefault(field => field.Slot == SocialClassSlot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= int.MaxValue ? (int)n : 0);

    /// <summary>ARC-SCRIPT-1772 (CQ2, case 0x27, 0x45D290): an NPC's origin (field 0x123) as it is now, a dialog action's set origin over the map data's (<see cref="AreaConversationHost.Scope(AreaObjectRecord, GameSessionOwner)"/>), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? OriginOf(ScrObjectRef obj) => NpcField(obj, row => AreaConversationHost.Scope(row, _session).Origin);

    /// <summary>ARC-SCRIPT-1772 (CQ3, case 0x59, 0x45D080): an NPC's faction (field 0x124) as it is now, a script's set faction over the map data's (<see cref="Faction"/>), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? FactionOf(ScrObjectRef obj) => NpcField(obj, row => AreaConversationHost.Scope(row, _session).Faction);

    /// <summary>
    /// ARC-SCRIPT-2326 (ledger AR1–AR3, exe read 2026-11-16) and ARC-SCRIPT-2342 (AR2, AR7): get armor (32), the armour part of the object's current art id. A critter's current art is rewritten by the wield hooks when body armour (slot 1006)
    /// goes on or off and by a Trait polymorph, so the answer follows what the session did to the critter, not the stored art alone. The PC: a polymorphed hero (monster art, armour bits 0, nothing can be worn) 0; else the armour part of the use art of the body armour
    /// it wears (<see cref="AreaScriptWorld.BodyArmorUseArt"/>, null when not read: not modelled), 0 bare. An NPC: polymorphed (<see cref="GameSessionOwner.QueryTraitArt"/>) 0; one the session dressed (<see cref="GameSessionOwner.QueryNpcWorn"/>, a regeneration's best items,
    /// the barter and loot windows) the part its body armour gives (<see cref="Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt"/> over its stored art: 0 bare, an item whose part the art type cannot hold is refused and the part stays 0), null when the world does not read it;
    /// any other row from its stored current art (field 1, slot 0), 0 for an art that is no critter's or monster's (items, scenery, unique NPCs); null for an object this host has no row for or one whose row holds no current art.
    /// </summary>
    public int? ArmorOf(ScrObjectRef obj)
    {
        if (IsPc(obj))
        {
            if (_session.QueryHero() is null) return null;
            // A polymorphed hero wears a monster body with its armour part 0 (the apply takes every worn item off; the wear check refuses a polymorphed critter): AR7.
            if (_session.QueryTraitArt(SessionSpellCaster.Hero) is not null) return 0;
            // Bare: underwear (part 0). Worn: the use art's armour part, which the world's hero body reads; not read there: not modelled.
            var part = 0;
            if (_session.QueryEquipment().Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor))
            {
                if (_world?.BodyArmorUseArt?.Invoke() is not { } use) return null;
                part = Arcanum.Simulation.Equipment.BodyArmorArtRules.ItemArmor(use);
            }
            return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.WithArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.CritterArt << 28, part));
        }
        if (Row(obj) is not { } row || Number(row, CurrentArtSlot) is not { } art) return null;
        var stored = unchecked((uint)art);
        if (row.Type == NpcType)
        {
            // The apply of a Trait polymorph takes the worn items off and writes a monster art (field 1); the stored base art (0x18) stays. The monster art's armour bits start at 0 (inferred, TR-reads of AR7).
            if (_session.QueryTraitArt(obj.Code) is not null) return 0;
            if (_session.QueryNpcWorn(obj.Code) is { } dressed)
            {
                // The insert and removal of a wear slot run the hooks for an NPC as for the PC: the art took the armour part of the body armour the NPC wears now (0 when none).
                var wearsArmor = dressed.Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor);
                if (!wearsArmor) return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt(stored, stored, null)!.Value);
                // The record says armour is worn: a world that finds none (an item whose fields are not read yet, a broken one) is not modelled rather than bare.
                if (_world?.NpcBodyArmor?.Invoke(obj.Code) is not { UseArt: { } } worn) return null;
                var wornArt = Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt(stored, stored, worn.UseArt);
                // A refused wield (an art type that cannot hold the part) leaves the part the clear before it wrote: 0.
                return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(wornArt ?? Arcanum.Simulation.Equipment.BodyArmorArtRules.WithArmor(stored, 0));
            }
        }
        // ARC-SCRIPT-2351 (AR8): an NPC the session never dressed whose map-data body armour was taken off since (a script take or steal, loot, a break): the removal's wield-off hook set the part to 0 (AR2), which the stored art does not show.
        if (row.Type == NpcType && _session.QueryNpcBodyArmorTakenOff(obj.Code))
            return 0;
        return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(stored);
    }

    /// <summary>
    /// ARC-SCRIPT-3528 (ledger MSC3, MSC4): get weapon type (70). The item on the weapon location of the PC (the session's worn weapon, its use art as <see cref="AreaScriptWorld.HeroWeaponUseArt"/> reads it) or of an NPC of the
    /// shown map (<see cref="AreaScriptWorld.NpcWeapon"/>): 1 with none, else bits 6..9 of the use art fragment. Null (not modelled) for any other object, an NPC the world does not know and a weapon whose use art is not read.
    /// </summary>
    public int? WeaponType(ScrObjectRef obj)
    {
        uint? use;
        if (IsPc(obj))
        {
            if (_session.QueryHero() is null) return null;
            if (!_session.QueryEquipment().Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)) return NoItemWeaponType;
            use = _world?.HeroWeaponUseArt?.Invoke();
        }
        else
        {
            if (Row(obj) is not { } row || row.Type != NpcType || _world?.NpcWeapon?.Invoke(obj.Code) is not { } held) return null;
            if (!held.Wields) return NoItemWeaponType;
            use = held.UseArt;
        }
        return use is { } art ? Arcanum.Data.Combat.CombatItemArt.Subtype(art) : null;
    }

    private const int ArmorType = (int)SessionItemType.Armor;

    /// <summary>ARC-SCRIPT-4067 (ledger MSC9, MSC13): the PC's gold, the session's hero pile; null (not modelled) without a hero and for any other object.</summary>
    public int? GoldHeld(ScrObjectRef obj) => IsPc(obj) && _session.QueryHero() is not null ? _session.QueryGold() : null;

    /// <summary>ARC-SCRIPT-4067 (MSC9, MSC13): adjust gold applies to the PC losing gold, the one case an installed run reaches.</summary>
    public bool CanAdjustGold(ScrObjectRef obj, int amount) => amount < 0 && IsPc(obj) && _session.QueryHero() is not null;

    /// <summary>ARC-SCRIPT-4067 (ledger MSC10): true for an object that is no PC; for the PC, whether its followers that are not forced are at least its max followers stat (15).</summary>
    public bool? HasMaxFollowers(ScrObjectRef obj)
    {
        if (!IsPc(obj)) return true;
        // The stat as the session's follow check computes it (its range is 1..7, so the original's 0 does not occur).
        if (_session.QueryHeroPartySide() is not { } side) return null;
        return _session.QueryParty().NonForcedFollowers >= side.MaxFollowers;
    }

    /// <summary>
    /// ARC-SCRIPT-4067 (ledger MSC11): whether an NPC has the wait flag (0x8): the session's wait bit of a companion record, else the NPC flags of the map data as the session left them
    /// (the AI host reads the same two). False for the PC and any other type; null for an object this host has no row of and the session does not record as waiting.
    /// </summary>
    public bool? IsWaitingForLeader(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        var companion = _session.QueryCompanion(obj.Code);
        if (companion.WaitBit) return true;
        // A companion carried here with no row at hand: the session's record of a follower is what is known of its flag.
        if (Row(obj) is not { } row) return companion.LedByPc ? false : null;
        if (row.Type != NpcType) return false;
        if (Number(row, NpcFlagsSlot) is not { } stored) return null;
        return (unchecked((uint)_session.QueryObjectFlags(obj.Code).Npc(unchecked((int)stored))) & WaitNpcFlag) != 0;
    }

    private const uint WaitNpcFlag = 0x8;

    /// <summary>The weapon type of a critter that holds nothing on the weapon location (the original's unarmed, ledger MSC3).</summary>
    private const int NoItemWeaponType = 1;

    /// <summary>
    /// ARC-SCRIPT-3528 (ledger MSC5, MSC6): get armor coverage (111): -1 for the PC, an object that is no item and an item that is no armour, else bits 14..16 of its inventory art. An item with a row (a held map's, or its home map's when carried here) reads it; one that stands on a
    /// prototype of the session (made or kit) reads the prototype's. Null (not modelled) for an object this host has no row or kind of, or armour whose inventory art is not read.
    /// </summary>
    public int? ArmorCoverage(ScrObjectRef item)
    {
        if (IsPc(item)) return -1;
        // An item carried here from another map reads the row of its home map, as the item field actions do (CarriedItemRow).
        if ((Row(item) ?? CarriedItemRow(item)) is { } row)
        {
            if (row.Type != ArmorType) return -1;
            return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } stored ? Arcanum.Data.Combat.CombatItemArt.Coverage(stored.InventoryArt) : null;
        }
        if (!IsPrototypeItem(item) || _session.QueryPrototypeItemKind(item.Code) is not { } kind) return null;
        if ((int)kind.Type != ArmorType) return -1;
        return _world?.Item(kind.Prototype - AreaPrototypeItems.PrototypeOffset)?.InventoryArt is { } art ? Arcanum.Data.Combat.CombatItemArt.Coverage(art) : null;
    }

    // The three getters read a field only of an object whose type is NPC (0x10) and answer 0 for any other type, the PC included.
    private int? NpcField(ScrObjectRef obj, Func<AreaObjectRecord, int> read)
    {
        if (IsPc(obj)) return 0;
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType ? read(row) : 0;
    }

    /// <summary>
    /// ARC-SCRIPT-1771 (CS12, exe read 2026-11-13: condition 11 at 0x4451B0 → 0x45F460): for the PC the PC itself, else the object's leader (0x45DE00: the hero, or since ARC-SCRIPT-1842 an NPC leader; none: false). True when one of the leader's followers (the hero's party, or the NPC leader's follower array)
    /// is summoned (spell flag 0x4000), has no NPC flag 0x8000 and no animal critter flag and has neither object flag 0x102; a follower with 0x102 only logs a warning and the walk goes on. A follower this host cannot read (it has no row on the shown map) is unknown and the answer is null unless
    /// another follower decides it. The followers of a follower (0x441260 recurses) are not held by the session and are not walked.
    /// </summary>
    public bool? HasBadAssociates(ScrObjectRef obj)
    {
        if (IsPc(obj)) { if (_session.QueryHero() is null) return null; }
        else
        {
            if (Row(obj) is not { } row) return null;
            if (row.Type != NpcType || _session.QueryLeader(obj.Code) is null) return false;
        }
        var leader = IsPc(obj) ? AreaScriptHost.PcCode : _session.QueryLeader(obj.Code)!;
        var unknown = false;
        var followers = leader == AreaScriptHost.PcCode ? _session.QueryParty().Followers.Select(f => f.Entity).ToList() : _session.QueryFollowers(leader);
        foreach (var follower in followers)
        {
            var who = new ScrObjectRef(_shownMap, follower);
            if (SpellFlags(who) is not { } spell || Row(who) is not { } followerRow) { unknown = true; continue; }
            if ((unchecked((uint)spell) & SummonedSpellFlag) == 0) continue;
            if (Arcanum.Data.Combat.CombatFieldReader.Read(followerRow).Fields?.Npc is not { } npc) { unknown = true; continue; }
            if ((unchecked((uint)_session.QueryObjectFlags(who.Code).Npc(unchecked((int)npc.Flags))) & NoStrayNpcFlag) != 0) continue;
            if (NpcCritterBit(who, AnimalCritterFlag) is not { } animal) { unknown = true; continue; }
            if (animal) continue;
            var stored = unchecked((int)(Number(followerRow, ObjectFlagsSlot) ?? 0));
            if ((unchecked((uint)_session.QueryObjectFlags(who.Code).Object(stored)) & AssociateBlockingObjectFlags) == 0) return true;
        }
        return unknown ? null : false;
    }

    /// <summary>
    /// ARC-SCRIPT-1771 (CS13, exe read 2026-11-13: condition 19 at 0x4451B0, 0x406CA0 field 0x18, 0x502700 = art type = bits 28..31, 0x503F20 = monster number = bits 23..27 of a type 0xC art): whether the base art of the object (its own art field 0x18, which a polymorph does not touch) is a monster art
    /// of that number. The PC's base art is a human critter art (class 2: its body and gender come from the character's race), so false. Null for an object this host has no row for, and for an NPC whose art field does not read.
    /// </summary>
    public bool? IsMonsterOfType(ScrObjectRef obj, int type)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : false;
        if (Row(obj) is not { } row) return null;
        if (Number(row, BaseArtSlot) is not { } art) return row.Type == NpcType ? null : false;
        var id = unchecked((uint)art);
        return id >> 28 == Arcanum.Simulation.Equipment.BodyArmorArtRules.MonsterArt && (int)((id >> 23) & 31) == type;
    }

    // ARC-SCRIPT-1562: what a critter-or-not object gives a magick-tech adjustment: Critter false for a row of the shown map that is neither the PC nor an NPC (no aptitude is read), else the aptitude (the PC's of the session, an NPC's of the world; null when not known).
    // Null for an object this host has no row for.
    private (bool Critter, int? Aptitude)? CritterAptitude(ScrObjectRef obj)
    {
        if (IsPc(obj)) return (true, _session.QueryHeroScriptStat(Arcanum.Session.GameSessionOwner.ScriptStatAptitude));
        if (Row(obj) is not { } row) return null;
        if (row.Type != NpcType) return (false, null);
        return (true, OnShownMap(obj) ? _world?.Aptitude?.Invoke(obj.Code) : null);
    }

    // The magick-tech complexity of an item the host has a row for (the item in use is a row of its origin map), else of an item the hero wears (a made or kit item has no row, ARC-SCRIPT-1562); null for any other (not modelled).
    // ARC-DEV-1591: the item in use that its own run destroyed, with the complexity read just before (a made or kit item owns no row, and the session forgets it at once).
    private (ScrObjectRef Item, int? Complexity)? _destroyedUseComplexity;

    private int? ComplexityOf(ScrObjectRef item) => _destroyedUseComplexity is { } kept && kept.Item.Equals(item) && _session.IsItemDestroyed(item.Code) ? kept.Complexity : Row(item) is { } row
        ? Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } fields ? fields.MagickTechComplexity : null
        : _session.QueryWornComplexity(item.Code) ?? PrototypeItemComplexity(item);

    /// <summary>ARC-SCRIPT-1594 (VT8): the magick-tech complexity of a made or kit item's prototype (the original makes every object as a copy of its prototype, which holds the value until something writes it), as the viewer reads it
    /// (<see cref="AreaInventoryHost.PrototypeComplexity"/>); null without the source or for an item that stands on no prototype of the session.</summary>
    public Func<int, int?>? PrototypeComplexity { get; set; }

    private int? PrototypeItemComplexity(ScrObjectRef item) =>
        IsPrototypeItem(item) && _session.QueryPrototypeItemKind(item.Code) is { } kind ? PrototypeComplexity?.Invoke(kind.Prototype) : null;

    // ARC-SCRIPT-1594 (VT8): an item of the shown map's session that owns no object row: one the session made (a made item) or the starting kit holds, wherever it lies or is carried; its slots and prototype come from the session.
    private bool IsPrototypeItem(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is null && _session.QueryPrototypeItemKind(obj.Code) is not null;

    /// <summary>ARC-SCRIPT-3717 (WE5, 0x464370): the identified test: the PC and an object that is no item are not identified; an item with complexity 0 or less is, else its stored flag 0x1 or the session's mark. Null (not known) for an object the
    /// host has no row of, and for a made or kit item above complexity 0 without the mark (its prototype's flag is not read here).</summary>
    public bool? IsIdentified(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is { } row) return IdentifiedRow(_session, row, obj.Code);
        return PrototypeItemComplexity(obj) is { } complexity && (complexity < 1 || _session.QueryItemIdentified(obj.Code)) ? true : null;
    }

    /// <summary>The identified test over an object row (WE5, 0x464370): a row of no item type is not identified; an item row by its complexity, its stored flag 0x1 and the session's mark. Null when the row's item fields
    /// do not read. The item script host asks it too (ARC-SCRIPT-3748).</summary>
    internal static bool? IdentifiedRow(GameSessionOwner session, AreaObjectRecord row, string entity)
    {
        if (row.Type is < FirstItemType or > LastItemType) return false;
        return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } stored
            ? ItemServiceRules.IsIdentified(row.Type, stored.MagickTechComplexity, (stored.Flags & IdentifiedItemFlag) != 0 || session.QueryItemIdentified(entity))
            : null;
    }

    /// <summary>The use host runs no rewield.</summary>
    public bool ItemsBeingRewielded() => false;

    /// <summary>ARC-DEV-157 (GS2): the PC's dumb background (55, 74, 75); false for any other object.</summary>
    public bool IsDumbByBackground(ScrObjectRef obj) => IsPc(obj) && _session.QueryHeroDumbBackground();

    // ARC-DEV-3728: null outside ProbeExamine; inside it, whether the dispatch asked for a draw.
    private bool? _probeDrew;

    /// <summary>ARC-WORLD-081 (PG5): a draw from the session's generator, labelled <see cref="RandomLabel"/>.</summary>
    public int Random(int low, int high)
    {
        if (_probeDrew is not null) { _probeDrew = true; return low; }
        var roll = _session.Roll(RandomLabel, low, high);
        return roll.Roll?.Value ?? throw new InvalidOperationException($"AREA_USE_SCRIPT_RANDOM_REFUSED {roll.Failure}");
    }

    /// <summary>ARC-SCRIPT-049 (HW3): an object's tile as the vicinity places it (the PC's and an NPC's live cell, a row's world cell); null
    /// without one.</summary>
    public (long X, long Y)? Location(ScrObjectRef obj) => Place(obj) is { } cell ? (cell.X, cell.Y) : null;

    /// <summary>
    /// ARC-SCRIPT-2426 (IV36–IV39, HW3): the location field distance between reads on an insert-item run: an item reads its own location field (the tile a session-dropped item lies on, else the tile it last lay on after a pickup (IV8), else the tile of its map data or the carried item's row: the same centre as
    /// the vicinity scans of the run, <see cref="ContainersNearItem"/>, IV2), any other object its place as <see cref="Location"/> gives it. Null for an object without a place (an item of another map, one with no tile).
    /// </summary>
    public (long X, long Y)? LocationOfObject(ScrObjectRef obj)
    {
        if (IsPc(obj) || !IsItemObject(obj)) return Location(obj);
        return ItemCentre(obj) is { } at ? (at.X, at.Y) : null;
    }

    // An item the run can name: a row of the item types (the shown map's or a carried item's) or one the session put on the ground.
    private bool IsItemObject(ScrObjectRef obj) =>
        Row(obj) is { } row ? row.Type is >= FirstItemType and <= LastItemType
        : CarriedItemRow(obj) is not null || _session.QueryPlacedItems().Any(p => p.Entity == obj.Code && (p.Map.RuntimeMap == obj.Map || p.Origin?.RuntimeMap == obj.Map)) || _session.QueryItemLastDrop(obj.Code) is not null;

    /// <summary>ARC-SCRIPT-049 (HW1): the PC's and an NPC's death as the session holds it (an NPC: its map data or a kill); null for any
    /// other object (an object's hit points are not read here) and for an object of no loaded row. ARC-WORLD-4665: the condition (0x4451B0, case 22)
    /// asks the dead test 0x45D8D0, so an NPC whose maximum fell under its damage with no death is dead (<see cref="GameSessionOwner.QueryNpcDeadByLife"/>).</summary>
    public bool? IsDead(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroLife()?.Status.IsDead ?? false;
        return Row(obj) is { Type: NpcType } ? _session.QueryNpcDeadByLife(obj.Code) : null;
    }

    /// <summary>ARC-SCRIPT-049 (HW2): the "off" object flag of the row's map data, or for an NPC (of the shown map or a carried follower's home map, ARC-WORLD-1436) what <see cref="NpcOff"/> says:
    /// the session's object-flag change over the data's and a script's toggle state (<see cref="OffProperty"/>); the PC is never off; null for an object of no loaded row.</summary>
    public bool? IsSwitchedOff(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        var data = Number(row, ObjectFlagsSlot) ?? 0;
        if (row.Type == NpcType) return NpcOff(_session, obj.Map, obj.Code, data);
        // ARC-SCRIPT-2324 (OT8): a scenery's off flag is the map data's under a script's toggle state of it; any other object type reads the map data's.
        return row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType ? _session.QueryObjectOff(new SessionMapId(obj.Map), obj.Code, (data & OffObjectFlag) != 0) : (data & OffObjectFlag) != 0;
    }

    // ARC-MAGIC-030 (MT21b, SC1): the object's spell flags (field 20) as the original's field getter reads them for any object type: a row's effective value, and for a
    // critter the flags the session's spell components wrote over it (QueryObjectFlags); the PC has no row, its flags are the written ones. The PC of a session without a hero and
    // an object of no loaded row are unknown (null: the run stops). The body-of-element bits are written by no spell component yet (the ObjFlag component takes only the hold
    // bits), so a running body spell does not show here until it does.
    public int? SpellFlags(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : _session.QueryObjectFlags(AreaScriptHost.PcCode).Spell(0);
        if (Row(obj) is not { } row) return null;
        var stored = unchecked((int)(Number(row, SpellFlagsSlot) ?? 0));
        return row.Type == NpcType ? _session.QueryObjectFlags(obj.Code).Spell(stored) : stored;
    }

    // SC2: the influence test 0x459380 over the session's spell runs (the run's target only: its two object lists are not modelled). The PC without a hero is asked nothing
    // (no runs); an object of no loaded row is unknown.
    public bool? IsInfluencedBy(ScrObjectRef obj, int spell)
    {
        if (!IsPc(obj) && Row(obj) is null) return null;
        return SpellRunRules.UnderInfluence(_session.QuerySpellRuns(), IsPc(obj) ? AreaScriptHost.PcCode : obj.Code, spell);
    }

    // SC3: known (0x4B1950) over the object's spell book (0x4B1AB0: a PC's or NPC's stored ranks, rank 0 for any other object).
    public bool? KnowsSpell(ScrObjectRef obj, int spell) => BookOf(obj) is { } of ? of.Book is { } book && SpellBookRules.IsKnown(book, spell) : null;

    // SC4: the mastered college (0x4B1CB0): the book's, -1 for none and for any object that is neither a PC nor an NPC.
    public int? MasteredCollege(ScrObjectRef obj) => BookOf(obj) is { } of ? of.Book?.MasteredCollege ?? SpellBookRules.NoMastery : null;

    // The spell book the original reads for the object: the hero's (null without a hero: unknown), an NPC's as the session records it, else as its map data stores it (the book
    // outside its ranges or missing fields: unknown), none for another object type (a PC or NPC type is the only one with ranks); an object of no loaded row is unknown.
    private ObjectBook? BookOf(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroSpellBook() is { } hero ? new ObjectBook(hero) : null;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (NpcType or PcType)) return new ObjectBook(null);
        var book = _session.QueryNpcSpellBook(obj.Code) ?? SpellBookRules.FromFields(Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter?.SpellTech);
        return book is null ? null : new ObjectBook(book);
    }

    // The spell book of an object that has a place in the model; Book is null for an object type with no ranks.
    private readonly record struct ObjectBook(SpellBook? Book);

    // The loaded advancement of an NPC row as its map data gives it (the effects change no sheet value), null when its fields give no admissible sheet.
    // ARC-MAGIC-1475: the base stats a spell wrote into the NPC lie over its stored ones (the sheet a script reads and the one a recruit is seeded from).
    private SessionNpcAdvancement? AdvancementOf(ScrObjectRef npc) =>
        Row(npc) is { } row && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields is { } fields
            ? AreaAdvancement.Npc(_session, npc.Code, fields, _ => null)?.Loaded : null;

    // An object's tile: the PC's live cell (the session's placement without a world), an NPC's live cell (ARC-SCRIPT-047), a row's world cell.
    private CellCoord? Place(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _world?.PcCell() ?? _session.QueryActor().Cell;
        if (_thrown is { } thrown && thrown.Item == obj) return thrown.Tile;
        // ARC-SCRIPT-3530: a companion stands where the party holds it; the record's cell is its home map's, so it answers only on that map's number.
        if (Companion(obj) is { } carried && _world?.CritterCell?.Invoke(new(carried.HomeMap, obj.Code)) is { } held) return held;
        if (CarriedFromAway(obj)) return _world?.CritterCell?.Invoke(obj) ?? Known?.Invoke()?.Place(obj.Code)?.Cell;
        if (_world?.CritterCell?.Invoke(obj) is { } live) return live;
        if (CarriedBody(obj) is not null) return Known!.Invoke()!.Place(obj.Code)?.Cell;
        return Row(obj) is { WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue
            ? new CellCoord((int)x, (int)y) : null;
    }

    /// <summary>ARC-SCRIPT-3561: where an object stands now (the PC's cell, an NPC's live cell, a row's world cell), for the viewer to play a play-sound-on request there; null when unknown.</summary>
    /// <remarks>ARC-SCRIPT-3646 (0x41B930 reads the object's location at the action): an item lying on the shown map is where it lies, and a thrown item that its run destroyed or transformed is still heard where it landed.</remarks>
    public CellCoord? CellOf(ScrObjectRef obj) => !IsPc(obj) && LyingCell(obj.Code) is { } lying ? lying
        : _thrownCells.TryGetValue(obj.Code, out var landed) ? landed : Place(obj);

    private CellCoord? LyingCell(string entity) => _session.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == entity && placed.Map.RuntimeMap == _shownMap)?.Cell;

    public ScrObjectRef Pc => new(_session.QueryActor().Map.RuntimeMap, AreaScriptHost.PcCode);

    /// <summary>ARC-SCRIPT-050: the shown map's runtime number (the dialog host borrows this host's answers only for its own map).</summary>
    public int ShownMap => _shownMap;

    /// <summary>ARC-SCRIPT-2335: whether the host reads a row for the object (the shown map's, a loaded map's or a created critter's).</summary>
    public bool KnowsObject(ScrObjectRef obj) => Row(obj) is not null;

    /// <summary>ARC-SCRIPT-3530: the companion the object names while the party holds it on the shown map, under the shown map's number (as the talk host and this host's follower
    /// and vicinity lists name it) or its home map's (as a deferred call's role and a tile script's triggerer do); else null.</summary>
    private AreaScriptCompanion? Companion(ScrObjectRef obj) => IsPc(obj) ? null
        : _world?.Companions?.Invoke().FirstOrDefault(c => c.Entity == obj.Code && (obj.Map == _shownMap || obj.Map == c.HomeMap)) ?? CarriedBody(obj);

    /// <summary>ARC-WORLD-5877: the lookup by identity for the shown map, asked for an NPC neither the maps' rows nor the party hold; null: none is asked.</summary>
    public Func<IAreaKnownObjects?>? Known { get; set; }

    // ARC-WORLD-5877: the body of a companion that died here away from its home map or window: the group drops the dead, the object still lies here and keeps its list and its state on its home map.
    private AreaScriptCompanion? CarriedBody(ScrObjectRef obj)
    {
        if (Known is null || _shown.ContainsKey(obj.Code) || CreatedCritter(obj) || _maps.Any(map => map.RuntimeMap == _shownMap && map.TryGetRow(obj.Code, out _))) return null;
        if (Known.Invoke() is not { } known || known.Critter(obj.Code) is not { } row || (obj.Map != _shownMap && obj.Map != row.Key.RuntimeMap) || known.Place(obj.Code) is null) return null;
        return new(obj.Code, row, row.Key.RuntimeMap);
    }

    // ARC-SCRIPT-3530: whether the row's object is on the shown map: a row of it, or a companion the party holds there.
    private bool StandsOnShownMap(AreaObjectRecord row, string entity) => row.Key.RuntimeMap == _shownMap || Companion(new(_shownMap, entity)) is not null;

    // ARC-SCRIPT-3530: the map whose records keep the object's state: a companion's home map wherever it stands (as its dialog state, ARC-DEV-081), else the object's own.
    private int StateMap(ScrObjectRef obj) => Companion(obj)?.HomeMap ?? obj.Map;

    // ARC-SCRIPT-3530: a companion carried here from another map, whose transform (which lays things on the shown map's cells) is not modelled.
    private bool CarriedFromAway(ScrObjectRef obj) => Companion(obj) is { } carried && carried.HomeMap != _shownMap;

    // ARC-SCRIPT-4119: the map the destroy of a carried companion lays its items on (null: the map that keeps its record).
    private SessionMapId? DropMapOfCarried(ScrObjectRef obj) => CarriedFromAway(obj) ? new SessionMapId(_shownMap) : null;

    private AreaObjectRecord? Row(ScrObjectRef obj)
    {
        // ARC-WORLD-5810: the row of the run answers under its own map too: an item of a companion carried here (or taken from it) is named by its home map, where its slot is kept.
        if (_clicked is { } clicked && clicked.Entity == obj.Code && (obj.Map == _shownMap || obj.Map == clicked.Row.Key.RuntimeMap)) return clicked.Row;
        if (obj.Map == _shownMap && _shown.TryGetValue(obj.Code, out var shown)) return shown;
        if (_maps.FirstOrDefault(map => map.RuntimeMap == obj.Map) is { } map && map.TryGetRow(obj.Code, out var row)) return row;
        // ARC-DEV-371: a critter created at run time is in none of the maps' rows.
        if (obj.Map == _shownMap && _world?.CreatedRow?.Invoke(obj.Code) is { } created) return created;
        // ARC-SCRIPT-3530: a companion the party holds here is no row of the shown map; its home map's record answers.
        if (Companion(obj) is { } carried) return carried.Row;
        return _itemUse is { } item && item.Equals(obj) ? OtherMapRow?.Invoke(obj) : null;
    }

    /// <summary>ARC-DEV-316: the item whose use script runs now (the only object <see cref="OtherMapRow"/> answers for), else null.</summary>
    private ScrObjectRef? _itemUse;
    // ARC-SCRIPT-1590: the NPC that uses the item of the run (null: the PC), whose list the destroy of the item in use leaves.
    private ScrObjectRef? _itemUser;
    // ARC-SCRIPT-3942: the item of a RunItemUse run only (a combat point's run also names its attachee in _itemUse), which a transform turns into an item.
    private ScrObjectRef? _usedItem;

    /// <summary>
    /// ARC-DEV-316 (B32 tail): the row of the item whose use script runs (<see cref="RunItemUse"/>) when its origin map is one the host was
    /// not given (an item taken on another map and used here), read by identity from the stored rows (the viewer wires the inventory host's
    /// record resolver). In the original an object carries its script slots wherever it is, so an item's use script runs on any map. Only
    /// the running item is asked: every other query about an object of an unheld map still answers as before (no row). Called with the
    /// item's origin map as <see cref="ScrObjectRef.Map"/>; null when no such row is found.
    /// </summary>
    public Func<ScrObjectRef, AreaObjectRecord?>? OtherMapRow { get; set; }

    /// <summary>The slot an object's row loaded for the point, or null.</summary>
    public static ScrSlot? LoadedSlot(AreaObjectRecord row, int point)
    {
        ArgumentNullException.ThrowIfNull(row);
        var element = row.EffectiveFields.SingleOrDefault(field => field.Slot == 31)?.Elements.SingleOrDefault(e => e.Key == point);
        if (element is not { Words.Count: 3 } || element.Words[2] is < 0 or > ScrCatalogue.MaxScriptNumber || element.Words[0] is < 0 or > uint.MaxValue
            || element.Words[1] is < 0 or > uint.MaxValue) return null;
        return new((int)element.Words[2], (uint)element.Words[0], (uint)element.Words[1]);
    }

    // ARC-WORLD-125: an object whose map data holds no use slot still has the (empty) element in the original (SA1); a script trap device writes its slot onto such an object, so the use point reads as an empty
    // slot under the written script exactly when the session holds one. Every other point and every object the session wrote nothing on keep reading the loaded slot alone.
    private ScrSlot? LoadedOrPlaced(AreaObjectRecord row, string entity, int point) =>
        LoadedSlot(row, point) ?? (point == ScrPoint.Use && Written(row, entity, point, ScriptPart) ? new ScrSlot(0, 0, 0)
            : CreatesElement(row, point) && (Written(row, entity, point, ScriptPart) || Written(row, entity, point, LocalFlagsPart) || Written(row, entity, point, CountersPart)) ? new ScrSlot(0, 0, 0) : null);

    private bool Written(AreaObjectRecord row, string entity, int point, string part) =>
        _session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), MapChangeKey.ForEntity(entity, SlotProperty(point, part))) is not null;

    // ARC-SCRIPT-3716 (ledger TZ23; case 99 of 0x447220, 0x4E7740): a slot write onto an element the object's attachment array lacks makes it, from zeros. ARC-SCRIPT-3626 (TZ97): built for every point the host keeps
    // on an NPC (script 2707 writes the heartbeat point onto NPCs that load none; tile script 2023 writes Virgil's first-heartbeat point); an element that is there but unreadable is never replaced, and another object type still needs its loaded element.
    private static bool CreatesElement(AreaObjectRecord row, int point) => row.Type == NpcType && KeptAsMapChanges(point)
        && row.EffectiveFields.SingleOrDefault(field => field.Slot == 31)?.Elements.Any(e => e.Key == point) != true;

    // The element a slot write is stored against: the loaded or placed one, else the zero element the write itself makes; null where the host cannot keep the write.
    private ScrSlot? WriteBaseline(AreaObjectRecord row, string entity, int point) => LoadedOrPlaced(row, entity, point) ?? (CreatesElement(row, point) ? new ScrSlot(0, 0, 0) : null);

    /// <summary>The slot of the object at the point. The use slot is the loaded one under the session's map changes, and since
    /// ARC-WORLD-110 its script is 0 once the trap state removed the trap it names (docs/world/trap-state-runtime.md).</summary>
    public ScrSlot? Slot(ScrObjectRef attachee, int point)
    {
        // ARC-SCRIPT-1594 (VT8): a made or kit item reads the slot the session kept for it, else its prototype's element.
        if (IsPrototypeItem(attachee)) return _session.QueryItemScriptSlot(attachee.Code, point) is { } own ? new(own.Script, own.LocalFlags, own.Counters) : null;
        if (Row(attachee) is not { } row || LoadedOrPlaced(row, attachee.Code, point) is not { } loaded) return null;
        if (!KeepsSlot(row, point)) return loaded;
        // ARC-SCRIPT-3717: a map item's wield-on slot the session's item runs kept is the one they and this host read (the original has the one element).
        if (IsMapItemWieldSlot(row, point) && _session.QueryItemScriptSlot(attachee.Code, point) is { } wielded) return new(wielded.Script, wielded.LocalFlags, wielded.Counters);
        var slot = OverMapChanges(attachee, point, loaded);
        return point == ScrPoint.Use && TrapStateOf(row, attachee.Code, slot) is { Removed: true } ? slot with { Script = 0 } : slot;
    }

    private ScrSlot OverMapChanges(ScrObjectRef attachee, int point, ScrSlot loaded) => OverMapChanges(_session, attachee, point, loaded);

    internal static ScrSlot OverMapChanges(GameSessionOwner session, ScrObjectRef attachee, int point, ScrSlot loaded)
    {
        long? Read(string property) => session.QueryObjectChange(new SessionMapId(attachee.Map), MapChangeKey.ForEntity(attachee.Code, property));
        return new(Read(SlotProperty(point, ScriptPart)) is { } script ? checked((int)script) : loaded.Script,
            Read(SlotProperty(point, LocalFlagsPart)) is { } flags ? checked((uint)flags) : loaded.LocalFlags,
            Read(SlotProperty(point, CountersPart)) is { } counters ? checked((uint)counters) : loaded.Counters);
    }

    // The points whose slot a run writes back as map changes (SlotProperty). ARC-DEV-312: the dying point's slot is kept under scr12.* (no save schema step: the keys are strings).
    // ARC-SCRIPT-3716 (ledger TZ22): the will-KOS point is kept too (scr22.*), and the will-KOS run reads it live (0x441980 reads the element at every call).
    private static bool KeptAsMapChanges(int point) => point is ScrPoint.Examine or ScrPoint.Use or ScrPoint.Dialog or CatchingThiefPoint or ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat or ScrPoint.TakingDamage or ScrPoint.NewSector or ScrPoint.LeaderSleeping or ScrPoint.Bust or ScrPoint.Dying or ScrPoint.Destroy
        or ScrPoint.EnterCombat or ScrPoint.ExitCombat or ScrPoint.StartCombat or ScrPoint.EndCombat or ScrPoint.CaughtThief or ScrPoint.LeaderKilling or ScrPoint.Unlock or ScrPoint.Raise or ScrPoint.WillKos or ScrPoint.Hit or ScrPoint.CritterHits or ScrPoint.CriticalHit or ScrPoint.Miss or ScrPoint.CriticalMiss;

    // ARC-SCRIPT-3717 (ledger TZ24): the wield-on point of a map item, which a combat-point run writes through call script ex. The session's item runs keep that slot in the session's item slots; before they did, this host keeps it as map changes (scr24.*,
    // no save schema change), which the item script host reads under them (<see cref="AreaItemScriptHost.Slot"/>).
    private static bool IsMapItemWieldSlot(AreaObjectRecord row, int point) => point == SessionScriptPoint.WieldOn && row.Type is >= FirstItemType and <= LastItemType;

    private static bool KeepsSlot(AreaObjectRecord row, int point) => KeptAsMapChanges(point) || IsMapItemWieldSlot(row, point);

    // The trap's view of the use slot: the loaded one under the session's script and counters; null without a use slot or for a stored
    // script number outside the catalogue's range (it names no script the content holds).
    private ScrSlot? TrapSlot(AreaObjectRecord row, string entity)
    {
        if (LoadedOrPlaced(row, entity, ScrPoint.Use) is not { } loaded) return null;
        long? Read(string part) => _session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), MapChangeKey.ForEntity(entity, SlotProperty(ScrPoint.Use, part)));
        var script = Read(ScriptPart) ?? loaded.Script;
        if (script is < 0 or > ScrCatalogue.MaxScriptNumber) return null;
        return new((int)script, loaded.LocalFlags, Read(CountersPart) is { } counters ? unchecked((uint)counters) : loaded.Counters);
    }

    /// <summary>
    /// ARC-WORLD-125: the use script now in the slot 1 of the shown map's object <paramref name="row"/> as a script trap device finds it: the loaded slot under the session's writes, 0 for a slot that holds no script, one
    /// the trap state removed or an object with no slot at all.
    /// </summary>
    public int UseScriptOf(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Slot(new ScrObjectRef(row.Key.RuntimeMap, EntityId(row)), ScrPoint.Use)?.Script ?? 0;
    }

    /// <summary>
    /// ARC-WORLD-125: the use slot (attachment point 1) of the item <paramref name="entity"/> that was taken from the map <paramref name="originMap"/> and is carried now, as its own data holds it (the
    /// item's use script a trap device copies); null for an item the host does not find, as <see cref="RunItemUse"/> reads it.
    /// </summary>
    public ScrSlot? ItemUseSlot(int originMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var item = new ScrObjectRef(originMap, entity);
        var before = _itemUse;
        _itemUse = item;
        try { return Row(item) is null ? null : Slot(item, ScrPoint.Use); }
        finally { _itemUse = before; }
    }

    /// <summary>ARC-WORLD-125: the script file header flags of a script number the content holds (0 for any other): the trap class of a device's script (<see cref="Arcanum.Simulation.Traps.TrapRules.Classify"/>).</summary>
    public uint TrapHeaderFlags(int script) =>
        script != 0 && _content is not null && Script(script) is { Status: ScrScriptStatus.Found, Program: { } program } ? program.FileFlags : 0;

    /// <summary>ARC-WORLD-110: a trap's session object: the row's map and its entity (<see cref="EntityId"/>).</summary>
    public static SessionTrapped Trapped(AreaObjectRecord row) => new(new SessionMapId((row ?? throw new ArgumentNullException(nameof(row))).Key.RuntimeMap), EntityId(row));

    /// <summary>
    /// ARC-WORLD-110: the trap baseline of a row (<see cref="SessionTrapBaseline"/>): a trap object (type 17) or another object, its use
    /// slot as the session's map changes hold it (the script a use wrote back, before the trap state's removal), the script file's header
    /// flags (0 for a script the content does not hold) and the row's object flags (slot 18). Null without script content, without a
    /// use slot, or for a stored number outside the catalogue's range.
    /// </summary>
    public SessionTrapBaseline? TrapBaseline(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return TrapSlot(row, EntityId(row)) is { } slot ? Baseline(row, slot) : null;
    }

    private SessionTrapBaseline? Baseline(AreaObjectRecord row, ScrSlot slot)
    {
        if (_content is null || slot.Script is < 0 or > ScrCatalogue.MaxScriptNumber) return null;
        var header = slot.Script != 0 && Script(slot.Script) is { Status: ScrScriptStatus.Found, Program: { } program } ? program.FileFlags : 0;
        return new(row.Type == TrapObjectType ? Arcanum.Simulation.Traps.TrapCarrier.TrapObject : Arcanum.Simulation.Traps.TrapCarrier.TrappedObject,
            slot.Script, header, unchecked((int)slot.Counters), unchecked((int)(Number(row, ObjectFlagsSlot) ?? 0)));
    }

    /// <summary>ARC-WORLD-110: the row's trap state now (<see cref="GameSessionOwner.QueryTrap"/> over <see cref="TrapBaseline"/>), or
    /// null without a baseline.</summary>
    public SessionTrapState? TrapState(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var entity = EntityId(row);
        return TrapSlot(row, entity) is { } slot ? TrapStateOf(row, entity, slot) : null;
    }

    // The trap state over the written slot; without a recorded trap state the baseline alone (no session call).
    private SessionTrapState? TrapStateOf(AreaObjectRecord row, string entity, ScrSlot slot)
    {
        if (Baseline(row, slot) is not { } baseline) return null;
        var map = new SessionMapId(row.Key.RuntimeMap);
        if (_session.QueryMapChange(map, MapChangeKey.ForEntity(entity, GameSessionOwner.TrapStateProperty)) is null)
            return new(Arcanum.Simulation.Traps.TrapRules.Classify(baseline.Script, baseline.HeaderFlags), baseline.Script, baseline.ObjectFlags, false);
        return _session.QueryTrap(new(map, entity), baseline);
    }

    private const int TrapObjectType = 17, ObjectFlagsSlot = 18;

    /// <summary>
    /// ARC-COMBAT-011: whether the object's use script is a trap (0x4BBDD0, ledger OD6): the script of its point-1 slot as the
    /// session holds it, when it is not 0 and its file's header flags carry 0x1 (non-magical) or 0x2 (magical); a script the
    /// content does not hold or cannot read is none, as the original's header read fails. Since ARC-WORLD-110 a trap the trap state
    /// removed is none. Null without script content (unknown).
    /// </summary>
    public bool? IsTrap(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_content is null) return null;
        // A stored number outside the catalogue's range names no script the content holds, so it is no trap, like a script the
        // original cannot load.
        return TrapState(row) is { Trapped: true };
    }

    public ScrScriptLookup Script(int number) => AreaScriptHost.Lookup(_content, number);

    public bool GlobalFlag(int index)
    {
        var flags = _session.Flags;
        var read = flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(index)));
        return read.Status == GlobalFlagReadStatus.Known && read.Value is { } value ? value : throw new InvalidOperationException("AREA_USE_SCRIPT_FLAG_UNREADABLE");
    }

    /// <summary>ARC-SCRIPT-019: the session's story-state number.</summary>
    public int StoryState() => _session.QueryStoryState();

    /// <summary>ARC-DEV-100 (GV1–GV4): the session's global variables and the hero's variables and flags, which the sets of this host admit
    /// (the use, tile, sector and heartbeat runs). A session without a hero reads 0 for the PC's.</summary>
    public int GlobalVariable(int index) => _session.QueryGlobalVariable(index);
    // ARC-DEV-265: the session holds the hero's arrays alone; another PC reads 0 (SessionScriptLimits.IsHero).
    public int PcVariable(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) ? _session.QueryPcVariable(index) : 0;
    public bool PcFlag(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) && _session.QueryPcFlag(index);
    /// <summary>ARC-SCRIPT-2957 (ledger TQ32, addresses there): the interpreter's entry gate, which every object point of this host runs through (the other hosts answer false, #2988): an NPC (type 16) whose NPC flags (slot 69) carry the monster-generator bit 0x80000 runs no script and answers run default.</summary>
    public bool IsMonsterGenerator(ScrObjectRef attachee) => Row(attachee) is { Type: 16 } row && Number(row, NpcFlagsSlot) is { } flags && (flags & MonsterGeneratorNpcFlag) != 0;
    private const int NpcFlagsSlot = 69;
    private const long MonsterGeneratorNpcFlag = 0x80000;
    // ARC-SCRIPT-047 / ARC-SCRIPT-2464: the dialog gates of a call-ex or call script callee on an NPC's dialog point (E6, TG5), all three read on the NPC's row of the shown map: dead as the session holds it (map data or killed),
    // surrendered as the session's danger record says (0x4AF210, <see cref="IsSurrendered"/>) and mind-controlled by bit 0x8000000 of the spell flags, field 0x14 (<see cref="IsMindControlled(AreaObjectRecord)"/>).
    // The gates are independent, as the dispatcher tests them one after the other. The PC, another map's object and anything that is not an NPC meet none.
    public ScrDialogState DialogState(ScrObjectRef attachee)
    {
        if (!StandsHere(attachee) || Row(attachee) is not { } row) return ScrDialogState.Normal;
        var state = ScrDialogState.Normal;
        // ARC-WORLD-4665: the dispatcher's gate (0x4449B0, point 9) asks the dead test 0x45D8D0, a maximum fallen under the damage included.
        if (_session.QueryNpcDeadByLife(attachee.Code)) state |= ScrDialogState.Dead;
        if (IsSurrendered(attachee) == true) state |= ScrDialogState.Surrendered;
        if (IsMindControlled(row)) state |= ScrDialogState.MindControlled;
        return state;
    }
    public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
    /// <summary>ARC-SCRIPT-3565 (E3, 0x441980): a trap object of the shown map, by its object type alone (17): one whose script becomes 0 is destroyed instead of the slot's writeback.</summary>
    public bool IsTrapObject(ScrObjectRef attachee) => ShownTrapObject(attachee);
    public ScrObjectRef? Player() => Pc;
    public bool IsPc(ScrObjectRef critter) => critter.Code == AreaScriptHost.PcCode;
    /// <summary>ARC-SCRIPT-1842 (0x45DE00): the critter's leader as the session holds it: the PC for a follower or waiting NPC of the hero, the NPC leader of a follower of an NPC (named on the critter's map), else null.</summary>
    public ScrObjectRef? Leader(ScrObjectRef critter) => IsPc(critter) ? null : _session.QueryLeader(critter.Code) switch
    {
        null => null,
        AreaScriptHost.PcCode => Pc,
        var leader => new ScrObjectRef(critter.Map, leader),
    };

    // The hero's side: the PC's follower or waiting NPC (the host's own reads that mean the hero's party, not the script leader query).
    private bool FollowsPc(ScrObjectRef critter) => !IsPc(critter) && _session.QueryCompanion(critter.Code).LedByPc;
    public bool SameObject(ScrObjectRef a, ScrObjectRef b) => AreaScriptHost.SameCritter(a, b);
    public bool IsJilted(ScrObjectRef critter) => !IsPc(critter) && _session.QueryCompanion(critter.Code).Jilted;

    // SG1: the PC's own entry (botched reads as 6); any other object the quest's global state. A number outside the quest
    // log's range (1000..1999) names no quest the session holds and reads 0; no installed script asks one (the real-data check).
    public int QuestState(ScrObjectRef obj, int quest)
    {
        if (!SessionStoryLimits.IsQuest(quest)) return 0;
        if (!IsPc(obj)) return (int)_session.QueryGlobalQuest(quest);
        return _session.QueryQuest(quest) is { } entry ? entry.Botched ? (int)SessionQuestState.Botched : (int)entry.State : 0;
    }

    // SG2: a direct item of the object's current list (the hero: kit and carried items; a holder: its list now).
    public bool HoldsItemNamed(ScrObjectRef obj, int name) => Items(obj).Any(item => item.Name == name);

    // ARC-SCRIPT-1164 (WO4, WO5, WO9): the world-object questions. A portal's or container's open state is the session's ART frame (0x4F08C0, 0x502B50: not 0 is open); any other object is not open; an object the host has no row of is unknown.
    private AreaScriptOpenable? OpenableOf(ScrObjectRef obj) => _world?.Openable?.Invoke(obj);

    bool? IScrWorldObjectQueries.IsOpen(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (PortalObjectType or ContainerObjectType)) return false;
        return OpenableOf(obj) is { } facts ? _session.QueryOpenable(facts.Openable, facts.Baseline).Open : null;
    }

    bool? IScrWorldObjectQueries.CanOpen(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (PortalObjectType or ContainerObjectType)) return false;
        return OpenableOf(obj)?.CanOpen;
    }

    bool IScrWorldObjectQueries.SectorBlocked(int x, int y) => _session.QuerySectorBlocked(new SessionMapId(_shownMap), x, y);

    bool IScrWorldObjectQueries.GeneratorBlocked(int slot) => _session.QueryGeneratorSlot(slot)?.Blocked ?? false;

    private const int PortalObjectType = 1, ContainerObjectType = 2;

    // SG3: the object's own name number (field 22) and spell flags (field 20) of any type, from its row's effective fields.
    // The PC has no row: its name number is not modelled and reads 0, its spell flags none.
    // ARC-SCRIPT-2323: an item the shown map has no row for answers by the row it carried here, else by its kind (a made or script-created item has no row: its name is its prototype's, or the one a script gave it).
    public int NameOf(ScrObjectRef obj) => (Row(obj) ?? (IsPc(obj) ? null : CarriedItemRow(obj))) is { } row ? NameOf(_session, row) : IsPc(obj) ? 0 : RowlessItemName(obj);

    private int RowlessItemName(ScrObjectRef obj) => _session.QueryPrototypeItemKind(obj.Code) is { } kind ? _session.QueryItemName(obj.Code, kind.Name) : 0;

    public bool IsMindControlled(ScrObjectRef obj) => Row(obj) is { } row && IsMindControlled(row);

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): a row's own name number (field 22), 0 when it holds none.</summary>
    public static int NameOf(AreaObjectRecord row) => Number(row, NameSlot) is { } name ? unchecked((int)name) : 0;

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): whether a row's own spell flags (field 20) carry the mind-controlled bit.</summary>
    public static bool IsMindControlled(AreaObjectRecord row) => Number(row, SpellFlagsSlot) is { } flags && (unchecked((uint)flags) & MindControlledFlag) != 0;

    /// <summary>
    /// ARC-SCRIPT-1772 (CQ5): <see cref="NameOf(AreaObjectRecord)"/> with the name number a script's rename gave an NPC (<see cref="SessionNpcName.Property"/>, kept only while it differs from the map data's), which the name conditions and the dialog's follower-named test
    /// read; ARC-SCRIPT-2375 (IV30): and an item (<see cref="SessionItemName.Property"/>); every other row keeps its own.
    /// </summary>
    public static int NameOf(GameSessionOwner session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        if (row.Type == NpcType && session.QueryMapChange(new SessionMapId(row.Key.RuntimeMap), SessionNpcName.Key(EntityId(row))) is { } renamed) return unchecked((int)renamed);
        // ARC-SCRIPT-2375 (IV30): an item's renamed number is the item's own field, found by its identity wherever the item is now.
        return row.Type is >= FirstItemType and <= LastItemType && session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), SessionItemName.Key(EntityId(row))) is { } itemRenamed ? unchecked((int)itemRenamed) : NameOf(row);
    }

    private const int SpellFlagsSlot = 19, NameSlot = 21, SocialClassSlot = 85, CurrentArtSlot = 0;

    private static long? Number(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= uint.MaxValue ? n : null;

    // SG4: the item in that inventory location (the hero's worn slots; a holder's items by their location).
    public int? WieldedItemName(ScrObjectRef obj, int location) => Items(obj).FirstOrDefault(item => item.Location == location)?.Name;

    /// <summary>SG5: only a PC has reputations; the session PC's (ARC-WORLD-044).</summary>
    public bool HasReputation(ScrObjectRef obj, int reputation) => IsPc(obj) && _session.HeroHasReputation(reputation);

    /// <summary>OV3: a row's type field; the PC (no row) is type 15.</summary>
    public int? ObjectType(ScrObjectRef obj) => IsPc(obj) ? PcType : Row(obj)?.Type;


    private sealed record HeldItem(int Name, int? Location);

    private IEnumerable<HeldItem> Items(ScrObjectRef obj)
    {
        if (IsPc(obj))
        {
            var worn = _session.QueryEquipment().Worn.ToDictionary(item => item.Entity, item => (int)item.Slot, StringComparer.Ordinal);
            int? Location(string entity) => worn.TryGetValue(entity, out var slot) ? slot : null;
            return _session.QueryHeroKit().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity)))
                .Concat(_session.QueryPcInventory().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity))))
                // ARC-MAGIC-051: an item the hero assembled lives in the made items, not the kit or the pack (the powered shield's timer needs its name).
                .Concat(_session.QueryMadeItems().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity)))).ToArray();
        }
        var holder = _session.QueryMapInventory(new SessionMapId(StateMap(obj)))?.Holders.FirstOrDefault(h => h.Entity == obj.Code);
        return holder is null ? [] : holder.Items.Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Facts.Kind.Name), item.Facts.InventoryLocation)).ToArray();
    }

    /// <summary>
    /// Runs the object's use script with the PC as the triggerer and applies its effects: the global flags, the deferred
    /// calls, then the object's use slot as map changes (a value equal to the loaded one clears its key). The first teleport of
    /// the player is returned for the caller's transfer; <paramref name="teleportRefusal"/> names why the caller cannot take
    /// it (or null), and then the run is not applied. Another object's teleport is not modelled and leaves the run unapplied.
    /// Effects apply as the run goes: a step the session refuses leaves the earlier ones applied, as for a dialog script.
    /// Printed lines are read for the caller to show; effect sounds wait in the host for the viewer (<see cref="TakeSounds"/>).
    /// </summary>
    [OriginalFunction(0x441980, OriginalFunctionScope.Partial)]
    public AreaScriptedUse Run(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null) => Run(row, rules, teleportRefusal, takesDialog: true);

    /// <summary>
    /// ARC-SCRIPT-4205 (0x57A558, ledger BU4): the use script of a dead target under the pick-pocket cursor, run exactly as <see cref="Run"/> but with the PC as the extra object too; the loot window's own run follows it.
    /// </summary>
    public AreaScriptedUse RunPickPocketCursorUse(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null) =>
        Run(row, rules, teleportRefusal, takesDialog: true, Pc);

    private AreaScriptedUse Run(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal, bool takesDialog, ScrObjectRef? extra = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script Run");
        var used = RunUse(row, rules, teleportRefusal, takesDialog, extra, out var trap);
        return trap is null ? used : used with { Trap = trap };
    }

    /// <summary>
    /// ARC-WORLD-1162 (0x57B180, SWB5): the bed's use script on attachment point 1, run with the hero as triggerer exactly as a use is (<see cref="Run"/>: the trap meeting first, then the script with its effects applied), and
    /// its answer in the hook's terms. A trap that ended the call answers 0 (the entry point's trap branch), so the hero goes on to the seat; a script that ended <i>run default</i>, and a bed with no script on the
    /// point (the entry point's answer for it, SA10), answer 1, which refuses the hero. A run the host does not model (a refused script, a teleport from a bed, a conversation) is <see cref="AreaBedAnswer.NotModelled"/>, except one refused after a line applied at its line, which answers as its script does (ARC-SCRIPT-4463, <see cref="AnswerStands"/>).
    /// </summary>
    public AreaBedScriptRun RunBed(AreaObjectRecord row, ScrRuleProfile rules)
    {
        var used = Run(row, rules, _ => "a teleport from a bed's script is not modelled", takesDialog: false);
        if (used.Trap is { Cancels: true }) return new(AreaBedAnswer.SkipDefault, used);
        // A conversation the script asks for is the viewer's to start (the rest hook then pops the interface stack it stands on), which is not modelled: the run is left unapplied (takesDialog above) and gives no answer.
        // ARC-SCRIPT-4463: a run refused after a line applied answers as its script does; one that asked for a conversation stays unmodelled (see above).
        if (!AnswerStands(used) || used.Run is not { } run || run.Effects.Dialog is not null && used.Outcome != AreaScriptedUseOutcome.NoTeleport) return new(AreaBedAnswer.NotModelled, used);
        return new(run.Outcome == ScrOutcome.RunDefault ? AreaBedAnswer.RunDefault : AreaBedAnswer.SkipDefault, used);
    }

    /// <summary>
    /// ARC-WORLD-110: the trap meeting of a use (<see cref="AreaTraps.Use"/>), asked by <see cref="Run"/> before the use script: null
    /// lets the use go on as before (the object carries no trap, or no trap host is set).
    /// </summary>
    public Func<AreaObjectRecord, AreaTrapMeeting?>? Traps { get; set; }

    private AreaScriptedUse RunUse(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal, bool takesDialog, ScrObjectRef? extra, out AreaTrapMeeting? trap)
    {
        trap = null;
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var entity = EntityId(row);
        if (row.Key.RuntimeMap != _shownMap) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        // The object entry point's spot and trap run (E2, E4) come first; a trap spotted now or a native run fired ends the use (skip
        // default), and an ordinary trap script runs below with the spot decided.
        trap = Traps?.Invoke(row);
        if (trap is { Cancels: true }) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "trap: " + trap.Describe());
        // The clicked row answers for its entity during this run, whichever copy of a repeated id the index kept.
        _clicked = (entity, row);
        try
        {
            var attachee = new ScrObjectRef(_shownMap, entity);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, Pc, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, teleportRefusal, writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: takesDialog, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-SKILLS-010: an NPC's catching-thief script (point 11, PP7) after a noticed pick-pocket failure, with the PC (the thief) as the
    /// triggerer (ARC-DEV-246: or <paramref name="thief"/>, an NPC thief of the shown map) and no extra object (ARC-AI-2084: or <paramref name="guarded"/>, the portal, container or scenery a guard witness watches); its slot is kept as map changes (<see cref="SlotProperty"/>). A teleport is not modelled from it and
    /// leaves the run unapplied. The caller reads its outcome: anything but "run default" stops the theft's consequences.
    /// </summary>
    public AreaScriptedUse RunCatchingThief(AreaObjectRecord row, ScrRuleProfile rules, ScrObjectRef? thief = null, ScrObjectRef? guarded = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCatchingThief");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity)) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        _clicked = (entity, row);
        try
        {
            var attachee = new ScrObjectRef(_shownMap, entity);
            var run = ScrDispatcher.RunObject(new(CatchingThiefPoint, attachee, thief ?? Pc, guarded), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a catching-thief script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-SCRIPT-2858 (TQ16, exe read 2026-11-19): the caught-thief script (point 33) of <paramref name="thief"/>, an NPC of the shown map, which a noticed failed steal or plant of an NPC thief runs through the script dispatcher (0x441980, 0x4C7160) just before the
    /// victim's catching-thief script (point 11, <see cref="RunCatchingThief"/>): the thief is the attachee, the victim (<paramref name="victim"/>: the hero or an NPC) the triggerer, no extra object here (the original passes the attempt's object), line 0, under
    /// <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The original ignores the answer (the next call is made whatever it is). A thief that is not a row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunCaughtThief(string thief, ScrObjectRef victim, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCaughtThief");
        ArgumentNullException.ThrowIfNull(thief); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, thief);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.CaughtThief) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.CaughtThief);
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.CaughtThief);
        var previous = _clicked;
        _clicked = (thief, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.CaughtThief, attachee, victim, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a caught-thief script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-WORLD-114: an NPC's first-heartbeat (10) or heartbeat (19) script, which the AI tick runs with the NPC as the attachee and
    /// the triggerer (0x4AD200), under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>).
    /// Its toggle state switches an NPC of the shown map off and back on (<see cref="OffProperty"/>), its kill goes to the world's
    /// <see cref="AreaScriptWorld.Kill"/>; either for another object leaves the run
    /// unapplied. The caller reads the outcome: anything but "run default" stops the tick's pass.
    /// </summary>
    public AreaScriptedUse RunHeartbeat(AreaObjectRecord row, int point, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunHeartbeat");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat)) throw new ArgumentOutOfRangeException(nameof(point), "Not a heartbeat point.");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        // A tick runs often: as for a step, only the files this run reads are checked (after the run, in Finish).
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity) || row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, "not an NPC of the shown map");
        _clicked = (entity, row);
        try
        {
            var npc = new ScrObjectRef(_shownMap, entity);
            var scope = new ImmediateScope(_removalMessages.Count);
            var run = ScrDispatcher.RunObject(new(point, npc, npc, null), this, ImmediateRun(rules, scope));
            return Finish(run, _ => "a teleport from a heartbeat script is not modelled", writeback => WriteObjectSlot(writeback, npc), npc, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-AI-2821 (ledger TQ14; exe 0x4AE120, the call 0x441980(candidate, npc, none, 22)): the will-KOS script (attachment point 22) of <paramref name="row"/>, the NPC that decides, run with <paramref name="candidate"/> as the triggerer, no extra object
    /// and line 0, after the target validity test and before the rest of the kill-on-sight rule, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The answer 0 ("skip default") vetoes the
    /// kill-on-sight (<see cref="WillKosVetoes"/>); anything else lets the evaluation go on. A refused or unapplied run, an NPC with no script at the point, and an NPC of another map veto nothing.
    /// </summary>
    public AreaScriptedUse RunWillKos(AreaObjectRecord row, ScrObjectRef candidate, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunWillKos");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity) || row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, "not an NPC of the shown map");
        var attachee = new ScrObjectRef(_shownMap, entity);
        if (Slot(attachee, ScrPoint.WillKos) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.WillKos);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.WillKos, attachee, candidate, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a will-KOS script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>ARC-AI-2821: whether a will-KOS run (<see cref="RunWillKos"/>) vetoes the kill-on-sight: the dispatcher's "skip default" (return 0 of 0x441980; a script that runs past its last line ends the same way), but not a script file that cannot be opened (run default). A run that was not applied cancels nothing.</summary>
    public static bool WillKosVetoes(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // A script file that cannot be opened answers 1 ("run default") in the interpreter 0x4449B0 (the result local of 0x4449B0 is set to 1 when the file open fails), so a missing or unreadable file vetoes nothing, unlike the dispatcher's own skip default for it elsewhere.
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault && run.Stop is not (ScrStop.MissingScript or ScrStop.UnreadableScript);
    }

    // ARC-DEV-254 (GT198): the original's guard (global 0x5FC26C) is set around the point-0x17 script call only; a damage dealt while it runs skips the script.
    /// <summary>
    /// ARC-DEV-254 (MIG13 S14j, GT198–GT203): the taking-damage script (attachment point 0x17, 23) of <paramref name="victim"/>, an object of the shown map (any type: the original runs it for portals, containers, scenery and items too), run by the
    /// damage apply 0x4B4390 before the destroyed, invulnerable and wall gates and before the resistance step. The triggerer is the damage's attacker (<paramref name="attacker"/>, null for a damage without one: a script's own damage,
    /// the null handle), the extra object none, line 0, under <see cref="Admission"/> (ARC-SCRIPT-2513: the heartbeat set plus play script eye candy and destroy); its slot is kept as map changes (<see cref="SlotProperty"/>). A nested damage dealt while the script runs (the guard, which brackets the script
    /// call only) skips it: no run. The caller reads <see cref="TakingDamageVetoes"/>. An object that is not a row of the shown map, or has no slot at the point, has no script (the step goes on).
    /// </summary>
    public AreaScriptedUse RunTakingDamage(string victim, ScrObjectRef? attacker, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunTakingDamage");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        if (_nesting.IsRunning(ScrPoint.TakingDamage)) return NestingBlocked(ScrNestingVerdict.DamageGuard, "taking-damage", 0, ScrPoint.TakingDamage);
        var attachee = new ScrObjectRef(_shownMap, victim);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.TakingDamage) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.TakingDamage);
        using var nested = _nesting.Enter(ScrPoint.TakingDamage, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "taking-damage", useSlot.Script, ScrPoint.TakingDamage);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.TakingDamage, attachee, attacker, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a taking-damage script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-1483 (exe read 2026-11-13, ledger CP1–CP5): the combat-point script <paramref name="point"/> of <paramref name="attachee"/>, which the original's hit step runs once the hit is decided and before the damage step (0x4B3770 for a swing or an
    /// arrow's strike: the calls at 0x4B37A3, 0x4B37CD and 0x4B37FC; 0x4B2F60 for a projectile's strike: 0x4B2F90, 0x4B2FD4, 0x4B3003; both through 0x441980, whose answer these call sites ignore). The three points: the hit script (7) of the attack
    /// context's weapon (the weapon item, nothing for bare hands) with the attacker as the triggerer and the victim as the extra object; the critical-hit script (34) of the same weapon, for a critical hit, with the same objects; and the critter-hits
    /// script (26) of the attacker with the victim as the triggerer and no extra object. The attachee is a row of the shown map (an NPC, or an item an NPC holds or lies there) or, for a carried item, a row the item host reads by identity
    /// (<see cref="OtherMapRow"/>, as <see cref="RunItemUse"/> does); an object with no slot at the point has no script (<see cref="AreaScriptedUseOutcome.NoTeleport"/> with no run). Under <see cref="Admission"/>; the slot is kept as map
    /// changes. A teleport and a conversation are not modelled from a hit and refuse the run at their line (the lines before it stay applied, IAD4); no answer cancels the hit.
    /// ARC-COMBAT-1719 (0x4B2870, ledger PF9, PS5): the same call serves the two ends of a projectile's flight, where the original runs the weapon's hit script (7, and 34 for a critical weapon) at the destination of a shot with no target
    /// and its miss script (8, and 35) at the range end, with the shooter as the triggerer and the shot's target (none for a scattered throw) as the extra object.
    /// </summary>
    public AreaScriptedUse RunCombatPoint(int point, ScrObjectRef attachee, ScrObjectRef? triggerer, ScrObjectRef? extra, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCombatPoint");
        ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.Hit or ScrPoint.CritterHits or ScrPoint.CriticalHit or ScrPoint.Miss or ScrPoint.CriticalMiss or ScrPoint.Drop)) throw new ArgumentOutOfRangeException(nameof(point), "Not a combat point.");
        var (previousItem, previousUser) = (_itemUse, _itemUser);
        // An item the host was not given a map of is read by identity, as an item's use is; every other object is a row of a loaded map.
        _itemUse = attachee;
        // ARC-SCRIPT-4382: the user of an outer item use is no part of this run (a nested drop or hit run that destroys its own item removes it from its own holder).
        _itemUser = null;
        try
        {
            if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
            var previous = _clicked;
            _clicked = (attachee.Code, row);
            try
            {
                var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
                return Finish(run, _ => "a teleport from a combat-point script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
            }
            finally { _clicked = previous; }
        }
        finally { (_itemUse, _itemUser) = (previousItem, previousUser); }
    }

    /// <summary>
    /// ARC-SCRIPT-2853 (exe read, ledger PI1, VP6; 0x461AB0 → 0x441980, TQ19): the drop script (point 5) of the item <paramref name="item"/> that the holder <paramref name="holder"/> (the triggerer; the PC's handle for the hero) is about to drop,
    /// run before the no-drop check; no extra object. It uses the same executor and set as <see cref="RunCombatPoint"/> (an item row of the shown map, or a carried item read by identity). Read the answer with <see cref="ItemDropRefuses"/>.
    /// </summary>
    public AreaScriptedUse RunItemDrop(ScrObjectRef item, ScrObjectRef holder, ScrRuleProfile rules) => RunCombatPoint(ScrPoint.Drop, item, holder, null, rules);

    /// <summary>ARC-SCRIPT-2853: whether an item drop run (<see cref="RunItemDrop"/>) refuses the drop: the dispatcher's "skip default" (0 of 0x441980, which a script that runs past its last line ends in too), as for <see cref="TakingDamageVetoes"/>. An item with no script at the point answers run default.</summary>
    public static bool ItemDropRefuses(AreaScriptedUse ran) => TakingDamageVetoes(ran);

    /// <summary>ARC-SCRIPT-2853: whether the host applied an item drop run, or found no script to run (<see cref="AreaScriptedUseOutcome.NoTeleport"/>); a refused or unapplicable run is not modelled and the drop stays unapplied.</summary>
    public static bool ItemDropModelled(AreaScriptedUse ran) => AnswerStands(ran);

    /// <summary>The object type of an armour piece (armour, shields, helmets, gauntlets, boots, rings and medallions), which the damage apply's armour loop asks (0x4B47F8: type 7).</summary>
    private const int ArmourType = 7;

    /// <summary>
    /// ARC-SCRIPT-2828 (0x4B4390, the loop at 0x4B47F8, GT201; ledger TQ23): the critical-hit script (point 34) of each armour piece <paramref name="worn"/> (an entity of the victim's wear slots 1000–1008, in slot order; an item of another
    /// type, a weapon or a generic item, runs none) for a critical damage step on a living critter: the attacker is the triggerer, <paramref name="victim"/> (the one who takes the damage: the attacker itself on a critical self-hit) the extra
    /// object, line 0, through <see cref="RunCombatPoint"/> (its set, its slot kept as map changes); the answers are ignored. A piece the host cannot read (no row) or with no script at the point runs nothing. Returns the runs, one per piece
    /// that was asked, in order.
    /// </summary>
    public IReadOnlyList<AreaScriptedUse> RunArmourCritical(IReadOnlyList<ScrObjectRef> worn, ScrObjectRef attacker, ScrObjectRef victim, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(worn); ArgumentNullException.ThrowIfNull(rules);
        var runs = new List<AreaScriptedUse>(worn.Count);
        foreach (var piece in worn)
        {
            // An item the host was not given a map of is read by identity, as its use is (the type is the row's).
            var previous = _itemUse;
            _itemUse = piece;
            bool armour;
            try { armour = Row(piece)?.Type == ArmourType; }
            finally { _itemUse = previous; }
            if (armour) runs.Add(RunCombatPoint(ScrPoint.CriticalHit, piece, attacker, victim, rules));
        }
        return runs;
    }

    /// <summary>
    /// ARC-WORLD-1160 (E3-a; 0x57BAC0, 0x4411C0, ledger SWB8): the leader-sleeping script (attachment point 29) of <paramref name="follower"/>, an NPC of the shown map that leads the hero's rest: the rest's option click runs it for
    /// every direct follower of the sleeper with the hero as the triggerer and the follower as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>).
    /// The answer decides nothing (the click goes on whatever it says). A follower that is not a row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    [OriginalFunction(0x57BAC0, OriginalFunctionScope.Partial)]
    public AreaScriptedUse RunLeaderSleeping(string follower, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunLeaderSleeping");
        ArgumentNullException.ThrowIfNull(follower); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, follower);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.LeaderSleeping) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.LeaderSleeping);
        var previous = _clicked;
        _clicked = (follower, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.LeaderSleeping, attachee, Pc, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a leader-sleeping script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2822 (ledger TQ7; 0x4F2330 → 0x441980 with point 0x1B): the new-sector script (attachment point 27) of <paramref name="follower"/>, a direct follower of the hero: the hero's sector entry (a crossing, and also the arrival, teleport and
    /// placement of mode 2) runs it for every direct follower after the sector's own script (which may be none), the hero as the triggerer, the follower as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes
    /// (<see cref="SlotProperty"/>). The original tests only the follower's slot and the generator flag: no map, distance, waiting or alive gate, so a follower carried from another map (named by its home map) runs it as well, through its carried body row
    /// (<see cref="AreaScriptWorld.Companions"/>). The answer decides nothing. A follower with no row the host reads, or no script at the point, runs nothing.
    /// </summary>
    [OriginalFunction(0x4F2330, OriginalFunctionScope.Partial)]
    public AreaScriptedUse RunNewSector(ScrObjectRef follower, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunNewSector");
        ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (Row(follower) is not { } row || Slot(follower, ScrPoint.NewSector) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        var previous = _clicked;
        _clicked = (follower.Code, row);
        try
        {
            var scope = new ImmediateScope(_removalMessages.Count);
            var run = ScrDispatcher.RunObject(new(ScrPoint.NewSector, follower, Pc, null), this, ImmediateRun(rules, scope));
            return Finish(run, _ => "a teleport from a new-sector script is not modelled", writeback => WriteObjectSlot(writeback, follower), follower, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-312 (exe read 2026-11-10, ledger DY1–DY3): the dying script (attachment point 12) of <paramref name="victim"/>, a creature of the shown map whose hit points the damage or kill has just written, which the kill (0x45DA20)
    /// runs through the script dispatcher (0x441980, 0x45DA57) before any death processing: the killer (<paramref name="killer"/>, null for a death with no source: a script's kill or damage, a burn) as the triggerer, the victim as the
    /// attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The caller reads <see cref="DyingStops"/>. A victim that is not a row of the shown map,
    /// or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDying(string victim, ScrObjectRef? killer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDying");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Dying) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Dying);
        using var nested = _nesting.Enter(ScrPoint.Dying, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "dying", useSlot.Script, ScrPoint.Dying);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Dying, attachee, killer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a dying script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-AI-1530 (exe read 2026-11-13, ledger VB2-6): the enter-combat (13, 0x4AAE29) or exit-combat (14, 0x4AAF32) script of <paramref name="npc"/>, an NPC of the shown map, which the danger setter 0x4AABE0 runs through the script
    /// dispatcher (0x441980) when the NPC starts or stops fighting: the setter's target (<paramref name="triggerer"/>, none for an exit with no target) as the triggerer, the NPC as the attachee, no extra object, line 0, under
    /// <see cref="Admission"/> (the set of the other NPC death and combat scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). The setter ignores the answer. An NPC that is not a row of the shown map, or has
    /// no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDangerPoint(int point, string npc, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDangerPoint");
        ArgumentNullException.ThrowIfNull(npc); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.EnterCombat or ScrPoint.ExitCombat)) throw new ArgumentOutOfRangeException(nameof(point), "Not an enter-combat or exit-combat point.");
        var attachee = new ScrObjectRef(_shownMap, npc);
        if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
        // ARC-AI-1634: a danger setter reached while another danger script of this host is being applied (the script's stop attacking or set-state effect, which the session commits while the outer run's effects are still
        // being applied) runs its script nested, as the original's does (the setter has no guard: the state bits written before the script keep a call from entering twice); the run is counted.
        var inDanger = _nesting.IsRunning(ScrPoint.EnterCombat) || _nesting.IsRunning(ScrPoint.ExitCombat);
        using var nested = _nesting.Enter(point, npc);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "danger", useSlot.Script, point);
        if (inDanger) NestedDangerRuns++;
        var previous = _clicked;
        _clicked = (npc, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a danger-point script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2820 (TQ12, exe read 2026-11-19): the start-combat (15) or end-combat (16) script of <paramref name="npc"/>, an NPC of the shown map, through the script dispatcher (0x441980) at the two places the original calls it: the AI gate 0x4A8570 (16 in real
    /// time only, then 15, on every AI pass of an NPC in combat mode; the NPC's danger source as the triggerer, none without one) and the turn-based subturn end 0x4B7630 (16 for the outgoing non-PC actor, the actor as the triggerer too). The NPC is the attachee, no extra object,
    /// line 0, under <see cref="Admission"/> (the set of the other NPC combat scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). Both callers ignore the answer. An NPC that is not a row of the shown map, or has no script at the point, runs nothing.
    /// The original has no guard; a script whose effects reach the same pass again runs nested, so the depth is bounded (<see cref="ScrNestingPolicy"/>).
    /// </summary>
    public AreaScriptedUse RunCombatPassPoint(int point, string npc, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(npc); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.StartCombat or ScrPoint.EndCombat)) throw new ArgumentOutOfRangeException(nameof(point), "Not a start-combat or end-combat point.");
        var attachee = new ScrObjectRef(_shownMap, npc);
        // ARC-SCRIPT-2852: the slot test is the pass's one early-out (it runs on every AI pass of an NPC in combat mode), so it comes before the refusal record opens.
        if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        using var _host = ScrRefusalRecord.ForHost("use-script RunCombatPassPoint");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
        using var nested = _nesting.Enter(point, npc);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "combat pass", useSlot.Script, point);
        var previous = _clicked;
        _clicked = (npc, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a combat pass script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2859 (TQ25, exe read 2026-11-19, LK1-LK3): the leader-killing script (attachment point 20, 0x14) of <paramref name="follower"/>, a direct follower of the killer's PC leader, which the kill step (0x45DA20, the loop after the
    /// experience award, the alignment step and the kill log) runs through the script dispatcher (0x441980) when an NPC dies: the dead NPC (<paramref name="victim"/>) as the triggerer, the follower as the attachee, the PC leader
    /// (<paramref name="leader"/>) as the extra object, line 0, under <see cref="Admission"/> (the set of the other NPC point scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). The kill step ignores the
    /// answer. A follower that is not a row of the shown map, or has no script at the point, runs nothing. The original has no guard; a script whose effects kill another NPC reaches the loop again nested, so the depth is bounded
    /// (<see cref="ScrNestingPolicy.MaxDepth"/>).
    /// </summary>
    public AreaScriptedUse RunLeaderKilling(string follower, string victim, ScrObjectRef leader, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunLeaderKilling");
        ArgumentNullException.ThrowIfNull(follower); ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, follower);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.LeaderKilling) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.LeaderKilling);
        using var nested = _nesting.Enter(ScrPoint.LeaderKilling, follower);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "leader-killing", useSlot.Script, ScrPoint.LeaderKilling);
        var previous = _clicked;
        _clicked = (follower, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.LeaderKilling, attachee, new ScrObjectRef(_shownMap, victim), leader), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a leader-killing script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2860 (TQ11, exe read 2026-11-19, UL1-UL3): the unlock script (attachment point 3) of <paramref name="target"/>, a portal or container of the shown map, which both open attempts (0x4AEB70, 0x4AED80) run through the script
    /// dispatcher (0x441980) before the lock test: the opener (<paramref name="opener"/>: the PC or an NPC) as the triggerer, the object as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map
    /// changes (<see cref="SlotProperty"/>). The attempt reads the answer (<see cref="UnlockRefused"/>: 0 refuses the opening). A target that is not a row of the shown map, or has no script at the point, runs nothing. The original has no guard; a script
    /// whose effects open or toggle its own object reaches the attempt again nested, so a run of the same object inside its own run is not made (another object's attempt runs) (<see cref="AreaScriptedUseOutcome.Refused"/>).
    /// </summary>
    public AreaScriptedUse RunUnlock(string target, ScrObjectRef opener, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunUnlock");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Unlock) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Unlock);
        using var nested = _nesting.Enter(ScrPoint.Unlock, target);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "unlock", useSlot.Script, ScrPoint.Unlock);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Unlock, attachee, opener, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from an unlock script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2860 (UL2): what the open attempt reads from an unlock run (<see cref="RunUnlock"/>): true when the dispatcher answered 0 ("skip default", which includes a script that runs past its last line), so the attempt answers 4 and refuses the
    /// opening; false when the object has no script at the point or the script answered "run default" (the attempt goes on to the lock test); null when the run did not finish and applied no line at its line (refused by the admission, effects the host cannot apply, an unreadable or
    /// changed file, a nested run; ARC-SCRIPT-4463: a run refused after a line applied still has its script's answer, see <see cref="AnswerStands"/>): the original has no such case, so the caller keeps the refusal it had before this point was run.
    /// </summary>
    public static bool? UnlockRefused(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) || ran.Outcome is AreaScriptedUseOutcome.Teleport ? UseStops(ran) : null;
    }

    /// <summary>
    /// ARC-MAGIC-1167 (magic audit MA-10, exe read 2026-11-13, ledger RZ1-RZ3): the raise script (attachment point 18, 0x12) of <paramref name="target"/>, a creature of the shown map that a heal with the raise bit is about to bring back:
    /// the heal applier (0x4B58C0, the call at 0x4B5A46) runs it through the script dispatcher (0x441980) after it has computed the refusal by the creature's flags and before it tests that refusal, so it runs whether the flags refuse or not. The healer
    /// (<paramref name="healer"/>, the heal record's parent; null for a heal with none) is the triggerer, the target the attachee, line 0, under <see cref="Admission"/> (the set of the other NPC point scripts); its slot is kept as map
    /// changes (<see cref="SlotProperty"/>). The record's source (a critter parent's wielded weapon, 0x4B23B0) is the extra object in the original; it is none here (the spell host knows no weapon identity, and MG36 passes the caster no weapon). The caller reads <see cref="RaiseRefuses"/>.
    /// A target that is not a row of the shown map, or has no script at the point, runs nothing (the raise goes on). The original has no guard; a script whose effects raise the same creature again reaches this call nested, so the depth is bounded
    /// (<see cref="ScrNestingPolicy.MaxDepth"/>) and a deeper call runs nothing.
    /// </summary>
    public AreaScriptedUse RunRaise(string target, ScrObjectRef? healer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunRaise");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Raise) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Raise);
        using var nested = _nesting.Enter(ScrPoint.Raise, target);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "raise", useSlot.Script, ScrPoint.Raise);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Raise, attachee, healer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a raise script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-MAGIC-1167 (RZ2): whether a raise run (<see cref="RunRaise"/>) refuses the raise: the dispatcher's "skip default" (return 0 of 0x441980, which the applier tests as <c>result == 0</c>, 0x4B5A4E), as for the taking-damage script
    /// (<see cref="TakingDamageVetoes"/>): a script number whose file the content lacks, a trap script and a script that runs past its last line skip the default too. A run that was not applied (refused by the admission, effects the viewer
    /// cannot apply, a teleport) refuses nothing: the raise goes on.
    /// </summary>
    public static bool RaiseRefuses(AreaScriptedUse ran) => TakingDamageVetoes(ran);

    // ARC-SCRIPT-3529: the one nesting policy of the triggered scripts this host runs (ledger NSC9).
    private readonly ScrNestingPolicy _nesting = new();

    private AreaScriptedUse NestingBlocked(ScrNestingVerdict verdict, string kind, int script, int point) => verdict switch
    {
        ScrNestingVerdict.DamageGuard => new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "nested damage: the guard skips the script"),
        ScrNestingVerdict.SameObject => Early(AreaScriptedUseOutcome.Refused, $"this object's {kind} script is already running: it does not run again inside itself", script, point),
        _ => Early(AreaScriptedUseOutcome.Refused, $"nested {kind} scripts: the depth bound {ScrNestingPolicy.MaxDepth} is reached", script, point),
    };

    /// <summary>ARC-AI-1634: how many danger-script runs of this host began while another was being applied (the logged nested runs of <see cref="RunDangerPoint"/>).</summary>
    public int NestedDangerRuns { get; private set; }

    /// <summary>
    /// ARC-DEV-312 (DY2): whether a dying run (<see cref="RunDying"/>) stops the death processing: the dispatcher's "skip default" (return 0 of 0x441980 ends the kill at 0x45DA61), which a script that runs past its last line
    /// also returns. A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file, a requested teleport) stops nothing: the death goes on.
    /// </summary>
    public static bool DyingStops(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-4378, ARC-SCRIPT-4463 (ledger IAD4, IAT28, IAT33): whether the answer of the run (0 skip default, 1 run default) is read at all. A run the host applied (NoTeleport) answers; so does a run refused at a later line after earlier lines applied at their line:
    /// the original has no refusal (the interpreter applies every line live and the dispatcher returns what it answered, ledger IAT26), so what the applied lines did stands and the answer with it. A run refused before anything applied has no answer to read; neither has a run a call ended (an unreadable callee, the call bound): the original skips such a callee and goes on (IAT26), so the SkipDefault our interpreter fills in at the stop is no answer of the script.
    /// </summary>
    public static bool AnswerStands(AreaScriptedUse ran) =>
        ran.Outcome is AreaScriptedUseOutcome.NoTeleport
        || ran.AppliedAtLine && (ran.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused || ran.Outcome is AreaScriptedUseOutcome.Refused && ran.Run is { } run && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth));

    /// <summary>ARC-TECHNOLOGY-1760: the script reference of an object of the shown map by its script entity (<see cref="EntityId"/>), as a BUST breaker.</summary>
    public ScrObjectRef ObjectRef(string entity) => new(_shownMap, entity);

    /// <summary>ARC-SCRIPT-4265 (OD15): a break's breaker by its entity as a BUST triggerer: the hero (<see cref="SessionEventKinds.PlayerEntity"/>) is <see cref="Pc"/>, any other an object of the shown map.</summary>
    public ScrObjectRef BreakerRef(string entity) => entity == SessionEventKinds.PlayerEntity ? Pc : ObjectRef(entity);

    /// <summary>
    /// ARC-DEV-260 (ledger OD4, OD15): the BUST script (attachment point 30) of <paramref name="victim"/>, an object of the shown map, which the break
    /// (0x43F1C0) runs through the script dispatcher (0x441980) with <paramref name="breaker"/> as the triggerer (null: a break with no attacker,
    /// the null handle), the object as the attachee and no extra object, under <see cref="Admission"/>. The break ignores the answer, so
    /// the caller reads nothing from it; its slot is kept as map changes (<see cref="SlotProperty"/>). An object that is not a row of the shown
    /// map, or has no script at the point, runs nothing. ARC-SCRIPT-4275 (BTP2): a teleport of the hero is checked before anything applies
    /// (<see cref="AreaScriptWorld.HeroTeleportRefusal"/>; a refused one, or a host without the seams, leaves the teleport unrequested; ARC-SCRIPT-4371: the lines before it stay applied at their lines, IAD4) and queued after it;
    /// an NPC's is the request <see cref="NpcTeleportRefusedBecause"/> admits, as in every run of this host.
    /// </summary>
    public AreaScriptedUse RunBust(string victim, ScrObjectRef? breaker, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunBust");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        // ARC-SCRIPT-4206: an item carried here from another map has no row of the shown map: its origin map's row stands for the run's length (as the item destroy gate reads it).
        if ((Row(attachee) ?? CarriedItemRow(attachee)) is not { } row) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            if (Slot(attachee, ScrPoint.Bust) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Bust);
            using var nested = _nesting.Enter(ScrPoint.Bust, victim);
            if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "bust", useSlot.Script, ScrPoint.Bust);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Bust, attachee, breaker, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            // ARC-SCRIPT-4275 (ledger BTP2): the teleport is only a request the script records (TT20), made by the next ping, after the break and the attack ended; the hero's is queued as the other hosts' are, an NPC's is recorded by Finish.
            var finished = Finish(run, HeroOnlyTeleportRefusal, writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
            return finished;
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-4206 (ledger DU4, OD15, IBS5): the BUST point of an item a critter holds that has just broken, the session's hook (<see cref="GameSessionOwner.AttachHeldItemBust"/>): <see cref="RunBust"/> with the breaker
    /// the session names (<see cref="SessionEventKinds.PlayerEntity"/>: the PC; another entity: that object of the shown map; null: none). A run is kept for the viewer (<see cref="TakeHeldItemBustRuns"/>); its answer is ignored.
    /// An item with no row the host reads (a kit or made item) runs nothing: no installed prototype carries the point (ledger IBS1).
    /// </summary>
    public AreaScriptedUse RunHeldItemBust(string item, string? breaker, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(rules);
        var ran = RunBust(item, breaker is null ? null : BreakerRef(breaker), rules);
        if (ran.Run is not null)
        {
            while (_heldItemBustRuns.Count >= MaxPendingDestroyRuns) _heldItemBustRuns.Dequeue();
            _heldItemBustRuns.Enqueue(ran);
        }
        return ran;
    }

    /// <summary>ARC-SCRIPT-4206: every held-item BUST run since the last take, oldest first; the viewer shows their lines and awards.</summary>
    public IReadOnlyList<AreaScriptedUse> TakeHeldItemBustRuns()
    {
        if (_heldItemBustRuns.Count == 0) return [];
        var runs = _heldItemBustRuns.ToArray();
        _heldItemBustRuns.Clear();
        return runs;
    }

    private readonly Queue<AreaScriptedUse> _heldItemBustRuns = new();

    /// <summary>ARC-SCRIPT-2501: the rules of the latest run this host began, which a destroy point run nested in that run's effects takes (the original has one executor; the rule mode is the session's).</summary>
    private ScrRuleProfile Remember(ScrRuleProfile rules) => _lastRules = rules;

    private ScrRuleProfile? _lastRules;

    /// <summary>
    /// ARC-SCRIPT-2501 (ledger TD2, BS3, BD8): the destroy point (2) of <paramref name="victim"/>, an object of the shown map that an object destroy (0x43CCA0) is about to remove: the object is the triggerer and the attachee, no extra
    /// object, line 0 (0x441980 at 0x43CD0E), under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>, keys scr2.*, no schema step). The caller reads <see cref="DyingStops"/> (return 0 keeps the object). An object that is not a
    /// row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDestroyPoint(string victim, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDestroyPoint");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Destroy) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Destroy);
        using var nested = _nesting.Enter(ScrPoint.Destroy, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "destroy", useSlot.Script, ScrPoint.Destroy);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Destroy, attachee, attachee, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a destroy script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2501 (ledger TD2, BS3): a script's destroy of a scenery of the shown map. An object already destroyed (its map data's flag 0x1, or an earlier destroy) is left as it is; otherwise the scenery's destroy point (2) runs first, and
    /// a return of 0 (skip default, <see cref="DyingStops"/>) keeps it; else the session records it destroyed (the object condition, which the view reads as gone: not drawn, not picked, out of the vicinity lists). A script that destroys the
    /// scenery whose destroy point is running leaves it to that run (the original would run the point again, as flag 0x1 is set last). The runs the original ends at once (0x423FF0, 0x459740) are ended through <see cref="AreaScriptWorld.ObjectDestroyed"/> (ARC-SCRIPT-2514); the other clean-up is not modelled (BS3).
    /// </summary>
    private bool DestroyScenery(ScrObjectRef obj)   // ARC-SCRIPT-3565: a trap object too (the same object destroy 0x43CCA0)
    {
        if (AlreadyDestroyed(obj) || _nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        switch (RunDestroyPointGate(obj, false))
        {
            case DestroyPointFate.Failed: return false;
            case DestroyPointFate.Kept: return true;
        }
        return AlreadyDestroyed(obj) || DestroyStanding(obj);
    }

    // The destroy itself of a scenery, container, trap or (ARC-MAGIC-5821) door of the shown map, its destroy point asked already.
    private bool DestroyStanding(ScrObjectRef obj)
    {
        // ARC-WORLD-2502 (0x43CCA0 → 0x4639E0): a container's invulnerable items are dropped on its cell with the destroy (a junk pile only destroyed, a never generated 0x200 container regenerated first).
        var applied = ShownContainer(obj) && Place(obj) is { } cell
            ? NotedRemoval(_session.DestroyMapContainer(_session.Version, new SessionMapId(obj.Map), obj.Code, cell, IsJunkPile(obj), ItemScripts)).Disposition != GameSessionDisposition.Rejected
            : _session.ApplyChanges(_session.Version, null,
                [new(new SessionMapId(obj.Map), MapChangeKey.ForEntity(obj.Code, GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition != GameSessionDisposition.Rejected;
        // ARC-SCRIPT-2514 (BS3c): the destroy (0x43CCA0) kills every goal run of the object (0x423FF0) and tells the spell runs (0x459740): the viewer's hosts end them.
        if (applied) _world?.ObjectDestroyed?.Invoke(obj);
        return applied;
    }

    private enum DestroyPointFate { Proceed, Kept, Failed }

    /// <summary>
    /// ARC-SCRIPT-2501 / ARC-SCRIPT-2644 (TD2): runs the destroy point (2) of <paramref name="obj"/> as the first step of its object destroy (0x43CCA0) and says what follows: <see cref="DestroyPointFate.Proceed"/> (no point, or it answered to go on, or the point's run
    /// destroyed the object itself), <see cref="DestroyPointFate.Kept"/> (the point answered 0), <see cref="DestroyPointFate.Failed"/> (the run did not apply: nothing is destroyed on a guess). The object's own destroy that the point raises again is left to the running one.
    /// </summary>
    private DestroyPointFate RunDestroyPointGate(ScrObjectRef obj, bool forBreak)
    {
        if (Slot(obj, ScrPoint.Destroy) is not { Script: > 0 }) return DestroyPointFate.Proceed;
        var ran = RunDestroyPoint(obj.Code, _lastRules ?? _session.Rules.Scripts);
        // ARC-SCRIPT-2686: only a break's or an item's gate keeps its run for the viewer (a script's destroy has its own caller to show it); ARC-SCRIPT-2749: every run is kept in order, so two deleting steps in one pass show both.
        if (forBreak) KeepDestroyPointRun(ran);
        // A point run that did not apply (a nested refusal the plan could not see, a callee the set does not admit) leaves the object and fails the run: the original has no such case, so nothing is destroyed on a guess.
        // ARC-SCRIPT-4378: a point run refused after a line applied at its line has done part of its work already, so the destroy neither goes on nor repeats it on a guess: the script's own answer stands (0 keeps the object, 1 lets it go).
        if (!AnswerStands(ran)) return DestroyPointFate.Failed;
        if (DyingStops(ran)) return DestroyPointFate.Kept;
        return DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-SCRIPT-2644 (ledger TD2, OD7–OD11): the session's gate for the break's object destroy (<see cref="GameSessionOwner.AttachObjectDestroyGate"/>): a door, container (after its drop), trap or busted scenery of the shown map that the break is about to destroy runs its destroy point (2) first
    /// (0x43F1C0 → 0x43CCA0, the object as the triggerer and the attachee), and the answer 0 (or a run that did not apply) keeps it. False: the object stays. An object of another map, one with no destroy point, or one whose point is already running (it destroyed itself) answers true.
    /// </summary>
    public bool BreakMayDestroy(SessionObjectTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Map.RuntimeMap != _shownMap) return true;
        var obj = new ScrObjectRef(_shownMap, target.Entity);
        // The row's own entity id is the code the scripts and the guard use (the viewer names a container by its inventory holder id).
        if (_content is null || Row(obj) is not { } row) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-SCRIPT-2722 (ledger TD2, OD12): the session's gate for the break's item deletion (<see cref="GameSessionOwner.AttachItemDestroyGate"/>): an item that is hit again after its first break is deleted through the object destroy
    /// (the break's items case, ledger BS3g), which runs the item's destroy point (2) first (the item as the triggerer and the attachee). The answer 0, or a run that did not apply, keeps the item. False: the item stays. An item carried here from another map reads the row of its origin map (ARC-SCRIPT-2749); an item that has no row the host reads (held by a critter with no origin map, a made or kit item: open), one with no destroy point, or one whose point is already running (it destroyed itself) answers true. The run is kept for the viewer
    /// (<see cref="TakeDestroyPointRuns"/>).
    /// </summary>
    public bool ItemMayDestroy(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_content is null) return true;
        // ARC-SCRIPT-2749: an item carried here from another map has no row of the shown map: its row is read by identity from its origin map (as an item's use script reads it), and stands as the row of the run for the gate's length.
        var carried = Row(obj) is null ? CarriedItemRow(obj) : null;
        var row = carried ?? Row(obj);
        if (row is not { Type: >= FirstItemType and <= LastItemType }) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        var previous = _clicked;
        if (carried is not null) _clicked = (obj.Code, carried);
        try { return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed; }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-4203 (ledger BD8): the engine's own destroy of an NPC of the shown map (a decayed body, 0x45EB50 → 0x43CCA0): its destroy point (2) runs first, the NPC as the triggerer and the attachee, line 0.
    /// False: the NPC stays (the point answered 0, or its run did not apply). True for an NPC with no destroy point, an object that is no NPC of the shown map, or a host without script content. The run is kept for
    /// the viewer (<see cref="TakeDestroyPointRuns"/>).
    /// </summary>
    public bool DestroyPointAllows(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_content is null || Row(obj) is not { Type: NpcType } row) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-MAGIC-5821 (ledger DZ2–DZ5): goal 32 (0x424D00 → 0x43CCA0) on an object of the shown map, the end of an eye candy that destroys its object (Disintegrate): an NPC, a companion held here from any map, a created critter, a door, a scenery,
    /// a container, a trap or an item on the ground. Its destroy point (2) runs first (the run is kept for <see cref="TakeDestroyPointRuns"/>); the answer 0 keeps the object, which stays off, as goal 32 set it before the call. Otherwise the object
    /// is destroyed as a script's destroy does it: the invulnerable items on its tile, everything else it holds gone with it, its party links, goal runs and spell runs ended. The hero is not destroyed (its death stands).
    /// Limit: a companion carried here from another map has no row its destroy point could run on (no installed companion has one).
    /// </summary>
    public AreaGoalDestroy DestroyByGoal(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_session.IsItemDestroyed(obj.Code)) return new(AreaGoalDestroyOutcome.Gone);
        if (!IsPc(obj) && _session.QueryItemLies(new SessionMapId(_shownMap), obj.Code)) return DestroyLyingByGoal(obj);
        if (IsPc(obj) || Row(obj) is not { } row) return new(AreaGoalDestroyOutcome.NoObject);
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (AlreadyDestroyed(obj) || _session.IsItemDestroyed(obj.Code) || _nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return new(AreaGoalDestroyOutcome.Gone);
        // MG49: nothing in the original asks whether the creature died; Steamwoven leaves a living one alone.
        if (row.Type == NpcType && !_session.Rules.Magic.EyeCandyDestroysTheLiving && !_session.QueryNpcDeadByLife(obj.Code)) return new(AreaGoalDestroyOutcome.Alive);
        var away = CarriedFromAway(obj);
        if (!away)
        {
            var fate = RunDestroyPointGate(obj, true);
            if (fate == DestroyPointFate.Failed) return new(AreaGoalDestroyOutcome.Refused);
            if (fate == DestroyPointFate.Kept)
            {
                SwitchOffByGoal(obj, row);
                return new(AreaGoalDestroyOutcome.Kept);
            }
            if (AlreadyDestroyed(obj) || _session.IsItemDestroyed(obj.Code)) return new(AreaGoalDestroyOutcome.Destroyed);
        }
        var mark = _removalMessages.Count;
        var destroyed = row.Type is PortalObjectType or ContainerObjectType or Arcanum.Data.Combat.CombatFieldReader.SceneryType or Arcanum.Data.Combat.CombatFieldReader.TrapType ? DestroyStanding(obj)
            : row.Type == NpcType && (CreatedCritter(obj) ? RemoveCreatedCritter(obj, Place(obj)) : DestroyNpcByGoal(obj, away));
        var lines = _removalMessages.GetRange(mark, _removalMessages.Count - mark);
        _removalMessages.RemoveRange(mark, lines.Count);
        return new(destroyed ? AreaGoalDestroyOutcome.Destroyed : AreaGoalDestroyOutcome.Refused) { Messages = lines };
    }

    // An item on the ground, whatever laid it there. One made at run time or of the hero's kit has no row (and no destroy point); one brought from another map reads its origin's row, which stands as the row of the run (as in ItemMayDestroy).
    private AreaGoalDestroy DestroyLyingByGoal(ScrObjectRef item)
    {
        if (_nesting.IsRunning(ScrPoint.Destroy, item.Code)) return new(AreaGoalDestroyOutcome.Gone);
        var carried = Row(item) is null ? CarriedItemRow(item) : null;
        if ((carried ?? Row(item)) is { } row)
        {
            var previous = _clicked;
            if (carried is not null) _clicked = (item.Code, carried);
            DestroyPointFate fate;
            try { fate = RunDestroyPointGate(item, true); }
            finally { _clicked = previous; }
            if (fate == DestroyPointFate.Failed) return new(AreaGoalDestroyOutcome.Refused);
            if (fate == DestroyPointFate.Kept)
            {
                SwitchOffByGoal(item, row);
                return new(AreaGoalDestroyOutcome.Kept);
            }
            if (_session.IsItemDestroyed(item.Code)) return new(AreaGoalDestroyOutcome.Destroyed);
        }
        return new(DestroyLying(item) ? AreaGoalDestroyOutcome.Destroyed : AreaGoalDestroyOutcome.Refused);
    }

    private bool DestroyLying(ScrObjectRef item)
    {
        if (_session.DestroyLyingItem(_session.Version, item.Code).Disposition == GameSessionDisposition.Rejected) return false;
        _world?.ObjectDestroyed?.Invoke(item);
        return true;
    }

    // The NPC leaves its leader, of whichever kind, and frees its own followers (0x45E180), before its invulnerable items drop where it stands.
    private bool DestroyNpcByGoal(ScrObjectRef npc, bool away)
    {
        if (Place(npc) is not { } cell) return false;
        if (NotedRemoval(_session.DestroyMapNpc(_session.Version, new SessionMapId(StateMap(npc)), npc.Code, cell, leaveLeaders: true, scripts: ItemScripts, dropMap: DropMapOfCarried(npc))).Disposition == GameSessionDisposition.Rejected) return false;
        NpcDestroyed(away ? new(_shownMap, npc.Code) : npc);
        return true;
    }

    // 0x43D0E0: goal 32 writes "off" before it asks the destroy. A respawning scenery its break switched off already is left to its respawn.
    private void SwitchOffByGoal(ScrObjectRef obj, AreaObjectRecord row)
    {
        var map = new SessionMapId(StateMap(obj));
        if (row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType
            && _session.QueryObjectCondition(map, obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Off) return;
        _session.ApplyChanges(_session.Version, null, [new(map, MapChangeKey.ForEntity(obj.Code, OffProperty), 1)]);
    }

    /// <summary>
    /// ARC-SCRIPT-2749 (ledger BS3g): every destroy-point run the gates made since the last take, oldest first (two deleting steps of one pass, such as an armour and a weapon wearing out under one attack, each keep their own run); the viewer shows their lines and awards.
    /// </summary>
    public IReadOnlyList<AreaScriptedUse> TakeDestroyPointRuns()
    {
        if (_destroyPointRuns.Count == 0) return [];
        var runs = _destroyPointRuns.ToArray();
        _destroyPointRuns.Clear();
        return runs;
    }

    private readonly Queue<AreaScriptedUse> _destroyPointRuns = new();

    // A host nobody drains (a test, a map with no viewer) keeps a bounded tail: the oldest run goes first.
    private const int MaxPendingDestroyRuns = 64;

    private void KeepDestroyPointRun(AreaScriptedUse ran)
    {
        while (_destroyPointRuns.Count >= MaxPendingDestroyRuns) _destroyPointRuns.Dequeue();
        _destroyPointRuns.Enqueue(ran);
    }


    // ARC-SCRIPT-2501: a scenery of the shown map.
    private bool ShownScenery(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.SceneryType };

    // ARC-SCRIPT-3565: a trap object (type 17) of the shown map.
    private bool ShownTrapObject(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.TrapType };

    // ARC-WORLD-2502: a container of the shown map (including a junk pile, prototype 3043).
    private bool ShownContainer(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.ContainerType };

    // ARC-WORLD-2502 (DD2): a junk pile, which the destroy's inventory step (0x4639E0) leaves alone.
    private bool IsJunkPile(ScrObjectRef obj) => Row(obj) is { PrototypeNumber: SessionObjectFacts.JunkPilePrototypeFile };

    // ARC-SCRIPT-2501: why the destroy point of a scenery cannot run (null: it has none, or its script is readable; ARC-SCRIPT-3527: a command
    // outside the destroy-point set fails its own line of the run).
    private string? DestroyPointRefusal(ScrObjectRef obj)
    {
        if (Slot(obj, ScrPoint.Destroy) is not { Script: > 0 } own) return null;
        return Script(own.Script) is { Status: ScrScriptStatus.Found, Program: not null } ? null : $"destroy of {obj.Code} runs its destroy script {own.Script}, which is unreadable";
    }

    /// <summary>
    /// ARC-SKILLS-1156 (ledger TT5): a new item of the basic prototype <paramref name="prototype"/> (a script's create-object number, as a disarmed trap's device
    /// is named; the world's item lookup adds the 20 of the file, <see cref="AreaPrototypeItems.ScriptItem"/>) in the hero's pack (<see cref="GameSessionOwner.CreateItemForHero"/>), with its prototype's weight, scripts and ammunition facts. Null when the world has
    /// no item data for the number.
    /// </summary>
    public InventoryMutationResult? GiveHeroPrototypeItem(int prototype, SessionInsertCheck insertCheck)
    {
        if (_world?.Item(prototype) is not { } item) return null;
        _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
        _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
        _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
        return _session.CreateItemForHero(_session.Version, item.Kind, insertCheck, ItemScripts, item.Ammo);
    }

    /// <summary>
    /// ARC-COMBAT-1878 (ledger TT5; 0x4BC7B0 → 0x4617F0): a new item of the prototype <paramref name="prototype"/> in the pack of the NPC <paramref name="npc"/> (<see cref="GameSessionOwner.AddItemToNpc"/>), as a follower's expert disarm makes the device for itself,
    /// with the same weight, script and no-drop facts as <see cref="GiveHeroPrototypeItem"/>. Null when the world has no item data for the number. <paramref name="insertCheck"/> is the check of the NPC's pack (the viewer passes its diagnostic one, which accepts any item). A pack that refuses (no room, the insert check) is the result's refusal; the original's device then stays at the NPC's feet (not modelled).
    /// </summary>
    public InventoryMutationResult? GiveNpcPrototypeItem(string npc, int prototype, SessionInsertCheck insertCheck)
    {
        ArgumentNullException.ThrowIfNull(npc);
        if (_world?.Item(prototype) is not { } item) return null;
        _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
        _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
        _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
        return _session.AddItemToNpc(_session.Version, npc, item.Kind, insertCheck, item.Ammo, ItemScripts);
    }

    /// <summary>
    /// ARC-DEV-260 (ledger OD4, OD6): the ordinary trap script (the use slot, point 1) of <paramref name="row"/> run by the trap trigger (0x4BCB00)
    /// with <paramref name="triggerer"/> (null: none, a ranged attack or a damage with no attacker) as the triggerer and the object as the
    /// attachee, under <see cref="Admission"/>. Unlike a use it makes no spot attempt and no trap check first. Its slot is kept as map changes
    /// (<see cref="SlotProperty"/>); a teleport is not modelled from it and leaves the run unapplied.
    /// </summary>
    public AreaScriptedUse RunTrapScript(AreaObjectRecord row, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunTrapScript");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        var entity = EntityId(row);
        if (row.Key.RuntimeMap != _shownMap) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        var attachee = new ScrObjectRef(_shownMap, entity);
        if (Slot(attachee, ScrPoint.Use) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        using var nested = _nesting.Enter(ScrPoint.Use, entity);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "trap", useSlot.Script, ScrPoint.Use);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a trap script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-254 (GT199): whether a taking-damage run (<see cref="RunTakingDamage"/>) cancels the damage: the dispatcher's "skip default" (return 0 of 0x441980; a script that runs past its last line ends the same way). A script number whose file the content lacks, a trap script and a script that runs past its last line skip the default, as
    /// the original does (GT199). A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file, a requested teleport) cancels nothing: the damage goes on. A dialog the script asks for is not started.
    /// </summary>
    public static bool TakingDamageVetoes(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-3941 (ledger TZ51; 0x4B4390): whether the damage step the taking-damage run <paramref name="ran"/> of <paramref name="victim"/> was asked for is lost: the script skipped the default (<see cref="TakingDamageVetoes"/>), or it destroyed the
    /// victim (a transform), after which the damage apply returns on the destroyed flag, whatever the script returned.
    /// </summary>
    public bool TakingDamageStops(AreaScriptedUse ran, string victim) => TakingDamageVetoes(ran) || ran.Run is not null && DestroyedHere(victim);

    /// <summary>ARC-SCRIPT-4119: whether a script destroyed <paramref name="entity"/> of the shown map, a companion carried here read on the map that keeps its record.</summary>
    public bool DestroyedHere(string entity) => Destroyed(_session, StateMap(new(_shownMap, entity)), entity);

    /// <summary>
    /// ARC-DEV-326 (B18, ledger HK22, OH1): the examine script (attachment point 0) of <paramref name="row"/>, which the original runs
    /// whenever it describes an object (0x57CD60, the call at 0x57CD93, reached from the world's hover 0x553A70, the hotkey bar's hover
    /// 0x550150, the inventory's still pointer 0x573C74 and the barter and dialog windows; the viewer runs it from the first three) through the script dispatcher (0x441980) with the
    /// local PC as the triggerer, the object as the attachee, no extra object and line 0, for any object type. The description follows only
    /// when the answer is not "skip default" (<see cref="ExamineSkips"/>). An object with no script at the point answers "run default"
    /// without a run (0x441980 finds no attachment). The run's effects apply as a use's do, under <see cref="Admission"/>; its slot is kept
    /// as map changes (<see cref="SlotProperty"/>). A teleport is not modelled from an examine: the run stays unapplied. A run that asks for a conversation is left unapplied (ARC-SCRIPT-3914, TZ47; no installed examine script asks for one).
    /// </summary>
    public AreaScriptedUse RunExamine(AreaObjectRecord row, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunExamine");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        var attachee = new ScrObjectRef(row.Key.RuntimeMap, entity);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            if (Slot(attachee, ScrPoint.Examine) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Examine);
            if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.Examine);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Examine, attachee, Pc, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from an examine script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-3728: the examine dispatch of <see cref="RunExamine"/> for <paramref name="row"/> with nothing applied (no effect, no slot write, no refusal record entry;
    /// a draw from the session's generator is not made, the lowest value is read and the run counts as changing something). Null where <see cref="RunExamine"/> would not dispatch (no script at the
    /// point, content unavailable). A check's own question: the original has no such step.
    /// </summary>
    public AreaExamineProbe? ProbeExamine(AreaObjectRecord row, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        var attachee = new ScrObjectRef(row.Key.RuntimeMap, entity);
        var previous = _clicked; var probing = _probeDrew;
        _clicked = (entity, row);
        try
        {
            if (Slot(attachee, ScrPoint.Examine) is not { Script: > 0 } slot || _content is null || !_content.VerifySeen()) return null;
            _probeDrew = false;
            var run = ScrDispatcher.RunObject(new(ScrPoint.Examine, attachee, Pc, null), this, new() { Rules = Remember(rules), Admission = Admission, Record = new() });
            var skips = run.Outcome == ScrOutcome.SkipDefault && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth);
            return new(slot.Script, skips, run.Effects.IsEmptyBesidesLines && _probeDrew == false, _probeDrew == true);
        }
        finally { _clicked = previous; _probeDrew = probing; }
    }

    /// <summary>
    /// ARC-MAGIC-048 (E4-c, ledger CN6, CN7): the use script (attachment point 1) of <paramref name="target"/>, an object of the shown map, run through the script dispatcher (0x441980) with any triggerer (<paramref name="triggerer"/>;
    /// null: none) and any extra object (<paramref name="extra"/>), which is the seam the Use spell component (0x452ED0) needs: it passes the target in all three object pairs, so the object runs its own use script as if it had used itself. The attachee is the target,
    /// line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). An object that is not a row of the shown map, or has no use slot with a script, has none (no run: the original's dispatcher finds no
    /// attachment). Not modelled: the trap preamble of the dispatcher's use point (0x4BBFE0, 0x4BBE40: a trapped target does not meet its trap here, <see cref="AreaTraps.Use"/> is the PC's) and a teleport the script asks for
    /// unless the caller takes it (<paramref name="teleportRefusal"/>; without one the run is left unapplied). One method per original address: the PC's use is <see cref="Run"/>.
    /// ARC-WORLD-1805: a caller that can queue the hero's change of place (the door's use node for the hero, ledger TT18, TT20) passes <paramref name="teleportRefusal"/>, which names why it cannot take the asked teleport (or null);
    /// a run that asked for one applied returns <see cref="AreaScriptedUseOutcome.Teleport"/> with it, for the caller to queue (the original's action only records the request, 0x447220 case 0x2C → 0x4D3380).
    /// </summary>
    public AreaScriptedUse RunUseScript(string target, ScrObjectRef? triggerer, ScrObjectRef? extra, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunUseScript");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Use) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Use);
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.Use);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, triggerer, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, teleportRefusal ?? (_ => "a teleport from a use component's script is not modelled"), writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-WORLD-1668 (ledger TT18, 0x428A10 → 0x441980 point 1): whether the use script a door's use node ran (<see cref="RunUseScript"/>, the opener as the triggerer and the extra object) stops the use: the dispatcher's answer 0, "skip default",
    /// which includes a script that runs past its last line. A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file, a requested teleport the caller could not take), an object with no use script and a native trap script the trap code left unmet stop nothing:
    /// the use goes on (the original's node returns 1 for no attachment: 0x441980 answers 1). ARC-WORLD-1805: a run that asked for a teleport the caller took (<see cref="AreaScriptedUseOutcome.Teleport"/>) answers as its script does: the teleport is only a request
    /// the script recorded (0x4D3380), so "run default" lets the door open first and "skip default" keeps it shut, the request standing either way.
    /// ARC-SCRIPT-4370 (IAD4): a run refused after some of its lines applied at their line keeps those effects; "not applied" here means the answer is not read, not that nothing changed.
    /// </summary>
    public static bool UseStops(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // The dispatcher's stop at a native trap script (30000..30007) is no answer of a script: the trap code runs those, and a trap whose meeting could not be made here (no cast host, a critter the host cannot apply
        // it for) was left unmet, so the use goes on as before and the door opens (a divergence: the original fires and, for a self-removing trap, consumes it).
        return (AnswerStands(ran) || ran.Outcome is AreaScriptedUseOutcome.Teleport) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault && run.Stop != ScrStop.TrapScript;
    }

    /// <summary>
    /// ARC-SCRIPT-2789: whether the reading of a written item goes on after its use script's run (<see cref="RunItemUse"/>). The original has no refused run: its interpreter runs every script to an end (the dispatcher answers 0 "skip default" or 1 "run default", ledger IU rows) and the
    /// reading (item use) goes on unless the answer is 0, so a script this host refuses (a command outside the set, a question it cannot answer, a script file it cannot read) is only a gap of the model, never the original's stop. A refused run applied nothing at the finish (ARC-SCRIPT-4372, IAD4: the lines it applied at their line before the refusal stay applied),
    /// so the reading goes on without its other effects (as a door's use and a bed's rest hook go on, <see cref="UseStops"/>, <see cref="AreaBedAnswer.NotModelled"/>); a run that applied goes on with run default and stops with skip default. Effects the host rejected
    /// (<see cref="AreaScriptedUseOutcome.EffectsRejected"/>) after a line applied at its line (ARC-SCRIPT-4463, <see cref="AnswerStands"/>) answers as its script does; without such a line, for a changed script file and for a refused teleport (the run wanted the hero elsewhere, as <see cref="NpcItemUseGoesOn"/>) the reading stays stopped as before: part of the run is known to have been wanted.
    /// </summary>
    public static bool ReadingGoesOn(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // a refused teleport keeps the reading stopped, as NpcItemUseGoesOn does (ARC-SCRIPT-4372): the run wanted the hero elsewhere
        if (ran.Outcome == AreaScriptedUseOutcome.TeleportRefused) return false;
        return ran.Outcome is AreaScriptedUseOutcome.Teleport || AnswerStands(ran) ? ran.Run?.Outcome != ScrOutcome.SkipDefault : ran.Outcome == AreaScriptedUseOutcome.Refused;
    }

    /// <summary>ARC-DEV-326: whether an examine run (<see cref="RunExamine"/>) leaves the object without a description: the dispatcher's
    /// "skip default" (return 0 of 0x441980, 0x57CD9B), which includes a script that runs past its last line. A run that was not applied
    /// (refused, effects the viewer cannot apply, an unreadable or changed file, a requested teleport) or an object with no
    /// script describes as before: the viewer shows the description of an object it cannot examine.</summary>
    public static bool ExamineSkips(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-020: an item's use script (point 1, item use 0x462CC0; ledger IU rows) with the PC as the user and no target, before
    /// the use goes on: the run's outcome decides (run default lets the use go on, skip default stops it). The item is a row of a
    /// loaded map's inventory (<see cref="AreaInventoryMap"/>), named by its origin map and entity; its use slot is kept as map
    /// changes there. ARC-SCRIPT-3602 (TT20): a teleport of the hero is checked before anything applies (<see cref="AreaScriptWorld.HeroTeleportRefusal"/>; a refused one, or a host without the seams, leaves the teleport refused and unqueued, <see cref="AreaScriptedUseOutcome.TeleportRefused"/>; the lines before it stay applied, IAD4) and, once the run applied, queued by the host itself (<see cref="AreaScriptWorld.RequestHeroTeleport"/>; the outcome is <see cref="AreaScriptedUseOutcome.Teleport"/> and the caller queues nothing); the script only records the request, so the use goes on as its answer says. ARC-SCRIPT-1481 (IU2): with a <paramref name="target"/> entity (the PC's, or an NPC of the shown map) that object is the use's target too (the extra object: a right click and the use icon with Shift
    /// target the hero, the item cursor a critter; the food use script 30282 heals its extra object).
    /// </summary>
    public AreaScriptedUse RunItemUse(int originMap, string entity, ScrRuleProfile rules, string? target = null, ScrObjectRef? user = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunItemUse");
        ArgumentNullException.ThrowIfNull(entity); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        // ARC-SCRIPT-1594 (VT8): a made item or one of the starting kit owns no object row and no origin map; it is named by the shown map.
        var item = new ScrObjectRef(originMap, entity);
        if (Row(item) is null && IsPrototypeItem(new ScrObjectRef(_shownMap, entity))) item = new ScrObjectRef(_shownMap, entity);
        // ARC-SCRIPT-1590 (IU2): an NPC of the shown map that eats or drinks is the user, the triggerer of the script, and its own list loses the item the script destroys.
        if (user is { } npc && !IsPc(npc) && (npc.Map != _shownMap || Row(npc) is not { Type: NpcType })) return Early(AreaScriptedUseOutcome.Refused, "the user is not an NPC of the shown map");
        _itemUse = item;
        _itemUser = user is { } holder && !IsPc(holder) ? holder : null;
        var usedBefore = _usedItem;
        var keptBefore = _destroyedUseComplexity; // ARC-DEV-1591: the kept complexity lives for this run only (a nested use run restores the outer one's)
        _usedItem = item;
        try
        {
            if (Row(item) is null && !IsPrototypeItem(item)) return Early(AreaScriptedUseOutcome.Refused, "the item is not a row of a loaded map");
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, item, _itemUser ?? Pc, target is null ? null : target == AreaScriptHost.PcCode ? Pc : new ScrObjectRef(_shownMap, target)), this, ObjectImmediateRun(rules, out var scope, item));
            var finished = Finish(run, HeroOnlyTeleportRefusal, writeback => WriteObjectSlot(writeback, item), item, takesDialog: false, immediate: scope);
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } asked }) _world!.RequestHeroTeleport!(asked);
            return finished;
        }
        finally { _itemUse = null; _itemUser = null; _usedItem = usedBefore; _destroyedUseComplexity = keptBefore; }
    }

    /// <summary>
    /// ARC-SCRIPT-3645 (slice 2o of epic #3523, ledger SS2): runs slide script <paramref name="script"/> for <see cref="AreaSlideScripts"/> — an event holding only the script number, no attachee or triggerer — against this host's
    /// answers, and checks and applies its effects as a use run's. The queued slides are the caller's, from the result's run. A teleport of the hero is recorded after the run applied (TT20). A result without a run did not dispatch.
    /// </summary>
    internal AreaScriptedUse RunSlideScript(int script, ScrAdmissionSet admission)
    {
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var scope = new ImmediateScope(_removalMessages.Count);
        var run = ScrDispatcher.RunCall(new ScrCallEvent(script, 0, null, null), this, ImmediateRun(_session.Rules.Scripts, scope, admission));
        var finished = Finish(run, teleport => ItemTeleportRefusal([teleport]), _ => true, takesSlides: true, immediate: scope);
        if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
        return finished;
    }

    // ARC-SCRIPT-3602, ARC-SCRIPT-4275: why the hero's teleport of an item's use run or of a bust run cannot be queued, or null.
    private string? HeroOnlyTeleportRefusal(ScrTeleport teleport) =>
        _world?.HeroTeleportRefusal is { } hero && _world.RequestHeroTeleport is not null ? hero(teleport) : "a teleport of the hero is not modelled here";

    /// <summary>
    /// ARC-SCRIPT-1590, ARC-SCRIPT-3602: whether the use of an item an NPC holds goes on after its use script's run (<see cref="RunItemUse"/>): an applied run (with or without the hero's teleport) goes on with run default only; a refused hero teleport
    /// leaves the use undone; any other refused or unapplied run is a gap of the model, so the use goes on as without a script.
    /// </summary>
    public static bool NpcItemUseGoesOn(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return ran.Outcome switch
        {
            AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport => ran.Run?.Outcome == ScrOutcome.RunDefault,
            AreaScriptedUseOutcome.TeleportRefused => false,
            // ARC-SCRIPT-4372 (IAD4, review F1): a refused run that applied lines at their line has done part of the use already (a heal, the item's own destroy): the default use goes on only as the script's own answer says.
            _ when ran.AppliedAtLine => ran.Run?.Outcome == ScrOutcome.RunDefault,
            _ => true,
        };
    }

    /// <summary>Map-change keys of a tile or sector script's slot, on its sector: <c>tile.N.script</c>, <c>tile.N.lf</c>,
    /// <c>tile.N.counters</c> for the tile index N, <c>sector.script</c>, <c>sector.lf</c>, <c>sector.counters</c>.</summary>
    public static string PlacedProperty(MapPlacedScript placed, string part)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return placed.Trigger == MapTransitionTrigger.TileEntry ? $"tile.{placed.Tile}.{part}" : $"sector.{part}";
    }

    public const string PlacedScriptPart = "script", PlacedLocalFlagsPart = "lf", PlacedCountersPart = "counters";

    /// <summary>A tile or sector script's slot now: the sector file's attachment, overridden by the session's map changes on
    /// its sector (<see cref="PlacedProperty"/>) of the shown map.</summary>
    public ScrSlot PlacedSlot(MapPlacedScript placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        long? Read(string part) => _session.QueryMapChange(new SessionMapId(_shownMap), MapChangeKey.ForSector(placed.Sector.Id, PlacedProperty(placed, part)));
        return new(Read(PlacedScriptPart) is { } script ? checked((int)script) : placed.Script,
            Read(PlacedLocalFlagsPart) is { } flags ? checked((uint)flags) : placed.LocalFlags,
            Read(PlacedCountersPart) is { } counters ? checked((uint)counters) : placed.Counters);
    }

    /// <summary>
    /// ARC-SCRIPT-017: runs a tile script (the PC entered its tile) or a sector script (the PC entered its sector) of the
    /// shown map, from line 0 as a use with the PC as the triggerer and no attachee, and applies its effects as
    /// <see cref="Run"/> does. A changed slot is written back as map changes on its sector; the dispatcher discards a tile
    /// script's changes under the original's rule (ledger X3). ARC-SCRIPT-046: a tile script runs for an NPC of the shown map that
    /// entered its tile as well (<paramref name="triggerer"/>; ledger TR3: for a PC or an NPC), and a dialog action of the run is
    /// handed to the caller (<see cref="AreaScriptedUse.Dialog"/>, set <see cref="Admission"/>).
    /// </summary>
    public AreaScriptedUse RunPlaced(MapPlacedScript placed, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null, ScrObjectRef? triggerer = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunPlaced");
        ArgumentNullException.ThrowIfNull(placed); ArgumentNullException.ThrowIfNull(rules);
        if (placed.Trigger is not (MapTransitionTrigger.TileEntry or MapTransitionTrigger.SectorEntry)) throw new ArgumentException("Not a tile or sector script.", nameof(placed));
        // The original runs a sector script for the PC only.
        if (triggerer is not null && placed.Trigger != MapTransitionTrigger.TileEntry) throw new ArgumentException("A sector script runs for the PC only.", nameof(triggerer));
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        // ARC-DEV-328: the original keeps one object wherever it stands (FM1), so a companion carried here runs the tile's script as any NPC does; it is named by
        // its home map, and the viewer's live cell for it (<see cref="AreaScriptWorld.CritterCell"/>) says it stands here.
        if (triggerer is { } npc)
        {
            var row = Row(npc);
            // ARC-SCRIPT-2788: the refusal names the clause that failed (the row, its type, or the map the NPC stands on).
            if (row is null) return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} of map {npc.Map} has no object row the host reads");
            if (row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} is not an NPC (object type {row.Type})");
            if (npc.Map != _shownMap && _world?.CritterCell?.Invoke(npc) is null)
                return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} of map {npc.Map} does not stand on the shown map {_shownMap}");
        }
        // A step runs often: unlike a click it checks only the files this run reads (the check after the run), not every
        // file seen so far.
        var slot = PlacedSlot(placed);
        var scope = new ImmediateScope(_removalMessages.Count);
        var options = ImmediateRun(rules, scope);
        var run = placed.Trigger == MapTransitionTrigger.TileEntry
            ? ScrDispatcher.RunTile(new(slot, triggerer ?? Pc), this, options)
            : ScrDispatcher.RunSector(new(slot, Pc), this, options);
        var source = placed.Trigger == MapTransitionTrigger.TileEntry ? ScrSource.Tile : ScrSource.Sector;
        return Finish(run, teleportRefusal, writeback => WritePlacedSlot(writeback, placed, source), immediate: scope);
    }

    /// <summary>
    /// ARC-WORLD-2038 (ledger TT20): why a script's teleport of an object other than the hero cannot be recorded as the NPC request (<see cref="AreaScriptWorld.RequestNpcTeleport"/>), or null: no world seam, an object that is no NPC of the shown map,
    /// the AI host's own refusal (a follower, a cell it does not hold on the shown map, a map the viewer does not list; a destination on another map is ARC-WORLD-2039: only the NPC's record moves, FM1). The use host's finish and the talk and call host's apply (<see cref="AreaScriptHost.Apply"/>) both ask it before anything applies.
    /// </summary>
    public string? NpcTeleportRefusedBecause(ScrTeleport other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (_world?.NpcTeleportRefusal is not { } npcRefusal || _world.RequestNpcTeleport is null) return $"a teleport of {other.Object.Code} is not modelled";
        if (!StandsHere(other.Object)) return $"a teleport of {other.Object.Code}, which is no NPC of the shown map, is not modelled";
        return npcRefusal(other);
    }

    /// <summary>ARC-WORLD-2038 (TT20): records a script's teleport of an NPC in the session's one change-of-place slot (the object moves at the next ping), after <see cref="NpcTeleportRefusedBecause"/> answered null and the run applied.</summary>
    public void RequestNpcTeleport(ScrTeleport teleport) => _world!.RequestNpcTeleport!(teleport);

    /// <summary>ARC-SCRIPT-3555: a use that ended before any dispatch (no content, a changed file, an object off the shown map, a nesting guard): the host's own rejection, noted with its reason, and (ARC-SCRIPT-3559) the slot's script and point where the entry read the slot first (0 and none where unknown).</summary>
    private static AreaScriptedUse Early(AreaScriptedUseOutcome outcome, string detail, int script = 0, int? point = null)
    {
        ScrRefusalRecord.Shared.RejectEffects(script, point, ScrRefusalRecord.CurrentHost, detail);
        return new(outcome, null, [], null, detail);
    }

    private int? _runRemovalFrom;

    private AreaScriptedUse Finish(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee = null, bool takesSlides = false, bool takesDialog = true, ImmediateScope? immediate = null)
    {
        // ARC-SCRIPT-4357 (IAT11, review): the remove-item lines of a destroy applied at its line join the run's own, so the bracket of FinishRun starts where the dispatch did.
        var removalFrom = immediate?.RemovalFrom;
        _runRemovalFrom = removalFrom;
        // The request that failed at its line belongs to this run's scope: a run nested in this one (a dying or destroy script an at-line request raised) has a scope of its own.
        var atLineFailed = immediate?.Failed;
        // ARC-SCRIPT-3915: a run nested in another's apply (a destroy point, a kill's dying script) is no part of the outer run's transform.
        var outer = _transforming;
        _transforming = null;
        // ARC-SCRIPT-4382: the item in use and its user belong to the item-use run (or a run of that item) itself; a run nested in its apply (a dying or destroy script of a neighbour the line killed) has none, so the item's destruction
        // does not skip its own slot write and its own item removals do not reach the outer user.
        var (outerItem, outerUser, outerUsed) = (_itemUse, _itemUser, _usedItem);
        if (outerItem is { } inUse && attachee != inUse) (_itemUse, _itemUser, _usedItem) = (null, null, null);
        // ARC-SCRIPT-4217: the refused request and the apply's reason are this run's; a nested run leaves the outer one's.
        var (outerRefused, outerWhy) = (RefusedRequest, _applyRefused);
        (RefusedRequest, _applyRefused) = (null, null);
        AreaScriptedUse finished;
        try
        {
            if (atLineFailed is { } failedAtLine)
            {
                // ARC-SCRIPT-4377: the reason the applier gave at the line is the refusal's; the reset above is for the run's own finish, not for a failure of its lines.
                _applyRefused = immediate!.FailedWhy;
                // The request applied in part at its line: the rest of the run is left unapplied, as a refused run's.
                RefusedRequest = failedAtLine;
                finished = new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {(failedAtLine is ScrObjectStateRequest failedState ? $"{failedState.Change} of {failedState.Object.Code}" : failedAtLine is ScrCreateRequest failedCreation ? $"create object {failedCreation.Prototype} near {failedCreation.Near.Code}" : failedAtLine is ScrWriteback failedSlot ? $"the slot of point {failedSlot.Point} of {failedSlot.Attachee?.Code ?? "no object"}" : failedAtLine is ScrEffects ? "a flag, variable, story or quest write" : failedAtLine is ScrCallRequest failedCall ? $"the deferred call of script {failedCall.Script}" : failedAtLine is ScrWorldRequest failedToggle ? $"the toggle {failedToggle.Change} ({failedToggle.A},{failedToggle.B})" : "a request")} failed at its line");
            }
            else
            finished = _thrown is null && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth)
                && run.Effects.ObjectStates.Any(request => request.Change == ScrObjectStateChange.Transform)
                    ? FinishTransforming(run, teleportRefusal, write, attachee, takesSlides, takesDialog)
                    : FinishRun(run, teleportRefusal, write, attachee, takesSlides, takesDialog);
        }
        finally { _transforming = outer; _runRemovalFrom = null; (_itemUse, _itemUser, _usedItem) = immediate?.OuterItem ?? (outerItem, outerUser, outerUsed); }
        // A run that ended before its bracket (refused early) leaves no at-line line behind in the long-lived list.
        if (removalFrom is { } mark && _removalMessages.Count > mark) _removalMessages.RemoveRange(mark, _removalMessages.Count - mark);
        // ARC-SCRIPT-4359 (review): a run refused after some of its effects applied at their line keeps them (IAD4), so its own slot (its once-guard local flags and counters) is stored too, or the next run would apply them again.
        if (immediate?.Applied == true && (finished.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused or AreaScriptedUseOutcome.Refused || run.StoppedSlot is not null)
            // ARC-SCRIPT-4377: a run a call ended (an unreadable callee, the call bound) collects no effects, but what applied at its lines stands, so the slot it had reached is stored too (IAD4)
            && (run.Effects.Writeback ?? run.StoppedSlot) is { } ownSlot
            // a tile or sector run's writeback names no attachee (its placed slot); an attachee destroyed or removed by the run keeps none
            && !(_itemUse is { } usedGone && ownSlot.Attachee == usedGone && _session.IsItemDestroyed(usedGone.Code)) // ARC-SCRIPT-4372 (review F2, ARC-SCRIPT-1481): the item in use that the run destroyed keeps no slot
            && (ownSlot.Attachee is not { } ownerOfSlot || !AlreadyDestroyed(ownerOfSlot) && !(SessionCreatedObject.KindOf(ownerOfSlot.Code) == SessionCreatedKind.Critter && _session.QueryCreatedObject(ownerOfSlot.Code) is null)))
            write(ownSlot);
        var refusal = new AreaScriptRefusal(_applyRefused, run.Effects.OriginOf(RefusedRequest));
        (RefusedRequest, _applyRefused) = (outerRefused, outerWhy);
        // ARC-SCRIPT-3555: a host rejection of a finished run's effects goes to the run-time record with the reason this host knows 
        if (finished.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused or AreaScriptedUseOutcome.ContentUnavailable
            || finished.Outcome == AreaScriptedUseOutcome.Refused)
            AreaScriptRefusal.Note(run.Script ?? 0, run.Point, finished.Detail, refusal);
        return immediate?.Applied == true ? finished with { AppliedAtLine = true } : finished;
    }

    // ARC-SCRIPT-3915 (slice 3d of epic #3523, ledger TZ50-TZ53): a run of this host with a transform (40) of its attachee. The transform is planned before anything applies (TransformRefusal; a second one or a dialog action beside it is refused too), so
    // a run that cannot make it is left unapplied whole with the reason. The requests that name the made critter cannot be checked before it exists: its object states are planned and applied in action order after the transform, one the host cannot
    // apply is left out and noted; the other families that name it (calls, lines, float lines, eye candies, ...) are checked and applied together after the run's own, as a thrown item's are (TZ10). The attachee's own write-back goes to the destroyed old object
    // in the original (TZ1), so none is stored.
    private AreaScriptedUse FinishTransforming(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee, bool takesSlides, bool takesDialog)
    {
        var asked = run.Effects.ObjectStates.Where(request => request.Change == ScrObjectStateChange.Transform).ToArray();
        RefusedRequest = asked[asked.Length > 1 ? 1 : 0];
        var refusal = asked.Length > 1 ? "a second transform in one run is not modelled"
            : run.Effects.Dialog is not null ? "a dialog action together with a transform is not modelled" : TransformRefusal(asked[0]);
        if (refusal is not null) return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {refusal}");
        RefusedRequest = null;
        var transforming = new TransformingRun(ScrTransformedObject.Placeholder(asked[0].Object.Map, 1));
        var (others, named) = run.Effects.SplitByName(transforming.Placeholder);
        _transforming = transforming;
        var own = FinishRun(run.WithEffects(others), teleportRefusal, write, attachee, takesSlides, takesDialog);
        _transforming = null;
        if (transforming.Made is not { } made) return own;
        if (!named.IsEmpty && own.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
        {
            var tail = FinishRun(run.WithEffects(named.Rebind(transforming.Placeholder, made)), teleportRefusal, _ => true, made, takesSlides, takesDialog);
            if (tail.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
                own = own with { Lines = [.. own.Lines, .. tail.Lines], Printed = [.. own.Printed, .. tail.Printed], NpcTeleports = [.. own.NpcTeleports, .. tail.NpcTeleports] };
            else
            {
                // ARC-SCRIPT-4217: a failed apply of the tail keeps its reason in the left-out note.
                transforming.LeftOut.Add(_applyRefused is { } tailWhy ? $"{tail.Detail}: {tailWhy}" : tail.Detail);
                _applyRefused = null;
            }
        }
        // A run already rejected is recorded once, by Finish.
        if (transforming.LeftOut.Count == 0 || own.Outcome is not (AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)) return own;
        var left = $"left out on the made critter: {string.Join("; ", transforming.LeftOut)}";
        ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, run.Point, ScrRefusalRecord.CurrentHost, left);
        return own with { Detail = $"{own.Detail}; {left}" };
    }

    private sealed class TransformingRun(ScrObjectRef placeholder)
    {
        public ScrObjectRef Placeholder { get; } = placeholder;
        public ScrObjectRef? Made { get; set; }
        public List<string> LeftOut { get; } = [];
        /// <summary>Whether the run's plan before anything applies leaves the request to the transform's own plan and steps.</summary>
        public bool Owns(ScrObjectStateRequest request) => request.Change == ScrObjectStateChange.Transform || request.Object == Placeholder || request.Other == Placeholder;
    }

    private TransformingRun? _transforming;
    // The objects whose destroy script runs inside their own transform now (ApplyTransform).
    private readonly HashSet<ScrObjectRef> _inTransform = [];

    private bool ApplyStatesOfRun(ScrEffects effects) => _transforming is not { } transforming
        ? ScrEffectApplier.ApplyObjectStates(effects, request =>
        {
            if (ApplyObjectState(request)) return true;
            RefusedRequest = request;
            return false;
        })
        : ScrEffectApplier.ApplyTransformingStates(effects.ObjectStates, ApplyObjectState,
            request =>
            {
                if ((transforming.Made = ApplyTransform(request, keepRemovalLines: true)) is { } made && !TransformsItemInUse(request.Object)) _world!.TransformMade?.Invoke(made.Code);
                return transforming.Made;
            },
            request =>
            {
                var (ok, why) = ApplyMadeRequest(request);
                if (why is not null) transforming.LeftOut.Add(why);
                return ok;
            });

    private AreaScriptedUse FinishRun(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee, bool takesSlides, bool takesDialog)
    {
        var takenRemovalFrom = _runRemovalFrom;
        _runRemovalFrom = null;
        // ARC-SCRIPT-018: a call that ended the dispatch (an unreadable callee, the call bound) applied nothing: not a run.
        if (run.Stop is ScrStop.UnreadableScript or ScrStop.CallDepth)
            return new(AreaScriptedUseOutcome.Refused, null, [], run, $"script {run.Script}: {run.Stop}");
        if (_content!.Changed) return new(AreaScriptedUseOutcome.ContentUnavailable, null, [], run, $"script {run.Script}: a script file changed since it was first read");
        var effects = run.Effects;
        // ARC-WORLD-1837 (TT20): a teleport of an NPC of the shown map to a cell of the shown map is only a request the script records (0x447220 case 0x2C → 0x4D3380), which the AI host's relocation carries out at the next ping.
        // The original's slot holds one request whoever makes it, so a run that asks for the hero's and another object's teleport is not told apart here (not modelled), nor is a teleport to another map or of an object that is no NPC of the shown map.
        var npcTeleports = new List<ScrTeleport>();
        if (effects.Teleports.Any(t => !IsPc(t.Object)))
        {
            if (effects.Teleports.FirstOrDefault(t => IsPc(t.Object)) is { } mixed && (RefusedRequest = mixed) is not null)
                return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: a run that teleports {mixed.Object.Code} and another object is not modelled");
            foreach (var other in effects.Teleports)
            {
                if (NpcTeleportRefusedBecause(other) is { } npcWhy) { RefusedRequest = other; return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {npcWhy}"); }
                npcTeleports.Add(other);
            }
        }
        // A teleport the caller cannot take (a map the mode cannot open, an arrival not admitted) leaves the use undone.
        else if (effects.Teleports.FirstOrDefault() is { } asked && teleportRefusal?.Invoke(asked) is { } refusal && (RefusedRequest = asked) is not null)
            return new(AreaScriptedUseOutcome.TeleportRefused, asked, [], run, refusal);
        var lines = new List<string>();
        var printedLines = new List<AreaPrintedLine>();
        foreach (var line in effects.Lines)
        {
            if (_content.Dialog(line.Script, _session.Rules.Data) is not { Status: ScriptContentStatus.Read, Document: { } document }) continue;
            // ARC-SCRIPT-2787, ARC-SCRIPT-2811 (0x44B390 → 0x416B00): @pcname@ is the line context's first object, the triggerer, and @npcname@ the attachee of the running script.
            var printed = ScrPrintedLine.Read(document, line.Line, false, LineNames(line.Triggerer, line.Attachee ?? attachee));
            if (printed.Status != ScrPrintedLineStatus.Shown) continue;
            lines.Add(printed.Text);
            printedLines.Add(new(line.Kind, printed.Text));
        }
        // ARC-DEV-298 (FL2, FL4): each float line's text, read before anything applies; a DLG that is missing or unreadable floats nothing (the original's load fails), a line
        // the NPC-line step would do more for (generated text, an action field other than a reaction change, FL9) leaves the run unapplied.
        var floats = new List<AreaScriptFloat>();
        var floatActions = new List<DialogConversation>();
        foreach (var line in effects.Floats)
        {
            if (_content.Dialog(line.Script, _session.Rules.Data) is not { Status: ScriptContentStatus.Read, Document: { } document }) continue;
            var printed = ScrPrintedLine.Read(document, line.Line, false, AreaDialogNames.For(_session, AreaConversationProfile.Diagnostic.Names, AreaDialogNames.NpcName(NpcName, Row(line.Speaker) ?? (attachee is { } at2 ? Row(at2) : null))));
            if (printed.Status != ScrPrintedLineStatus.Shown && ScrPrintedLine.HasActionField(document, line.Line) && PrepareFloatReaction(line, document) is { } prepared)
            {
                floatActions.Add(prepared.Conversation);
                printed = new(ScrPrintedLineStatus.Shown, prepared.Text, printed.Detail);
            }
            if (printed.Status != ScrPrintedLineStatus.Shown && (RefusedRequest = line) is not null) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: float line {line.Line} of script {line.Script} is not a plain line this host runs");
            floats.Add(new(line.Speaker, printed.Text, line.Pc, AreaScriptFloat.VoiceOf(document, line.Script, line.Line), line.Script, line.Line));
        }
        // ARC-SCRIPT-1764 (NP10): the float newspaper headline requests, read before anything applies.
        floats.AddRange(AreaScriptNewspaper.Floats(_session, effects, _newspaperTexts.Get));
        // ARC-WORLD-081: a create object the viewer cannot apply (no world, a prototype that is no item, an object without a place on the shown
        // map) leaves the whole run unapplied.
        if (Creatable(effects) is { } refusedCreation)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: create object {refusedCreation}");
        // ARC-WORLD-114: likewise a toggle state or kill the viewer cannot apply.
        if (ObjectStateRefusal(effects) is { } refusedState)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedState}");
        // ARC-SCRIPT-3717: likewise an add effect or remove effect this host cannot apply.
        if (EffectChangeRefusal(effects.EffectChanges) is { } refusedEffect)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedEffect}");
        // ARC-SCRIPT-2752 (ledger SX3): likewise a use item with skill the AI host cannot start.
        if (SkillUseRefusal(effects.SkillUses) is { } refusedSkill)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedSkill}");
        // ARC-SCRIPT-3892 (TZ42): queue slide (131), which the event set admits and no installed script reaches at its points, is applied only by a slide run (its caller takes the queue); any other run is left unapplied whole.
        if (!takesSlides && effects.Slides.Any(request => request.Kind != ScrSlideKind.EndGame)
            && (RefusedRequest = effects.Slides.First(request => request.Kind != ScrSlideKind.EndGame)) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: queue slide is not modelled by this host");
        // ARC-SCRIPT-3565: likewise a trap object the viewer cannot destroy.
        if (TrapDestroyRefusal(effects) is { } refusedTrap)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedTrap}");
        // ARC-SCRIPT-3914 (TZ47): an entry point whose caller opens no conversation (examine, unlock, catching thief, item use, trap script, bed) leaves such a run unapplied; no installed script asks for one there.
        if (!takesDialog && effects.Dialog is { } unopened && (RefusedRequest = unopened) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a conversation of script {unopened.Script} is not opened at this point");
        // ARC-SCRIPT-046: a conversation goes to an NPC of the shown map; such a run applies nothing and counts as refused, so a tile's unconditional teleport still fires as before (ARC-WORLD-031).
        // ARC-WORLD-2358 (ledger TT20): the hero's teleport of the same run is allowed (the dialog opens inside the run and ends it, the ping takes the request at the next frame), a teleport of an NPC together with the conversation
        // is not (the speaker may be the one that moves): that pair stays refused.
        if (effects.Dialog is { } dialog && (dialog.Npc is not { } speaker || !StandsHere(speaker) || npcTeleports.Count > 0)
            && (RefusedRequest = dialog) is not null)
            return new(AreaScriptedUseOutcome.Refused, null, lines, run, $"script {run.Script}: a conversation of script {dialog.Script} with "
                + (dialog.Npc?.Code ?? "no NPC") + (npcTeleports.Count > 0 ? " and a teleport of an NPC" : "") + " is not modelled");
        // ARC-SCRIPT-052: a conversation with an NPC destroyed (before or by this run) is not modelled (the view no longer has him).
        if (effects.Dialog is { Npc: { } talker } && (AlreadyDestroyed(talker)
            || effects.ObjectStates.Any(r => r.Change == ScrObjectStateChange.Destroy && r.Object == talker))
            && (RefusedRequest = effects.Dialog) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a conversation with the destroyed {talker.Code} is not modelled");
        // A slot a callee's dialog stored, or (ARC-SCRIPT-047) a call-ex run changed, is kept as the object's map changes of that point, which
        // need its loaded element; a point the host does not keep, or an object without the element (the original writes its sparse
        // attachment array; the host makes an NPC's element at any kept point, CreatesElement), leaves the run unapplied, checked before anything applies.
        if (effects.SlotWrites.FirstOrDefault(SlotUnkept) is { } unkept && (RefusedRequest = unkept) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: the point {unkept.Point} slot of {unkept.Attachee?.Code ?? "no object"} a callee or a change script wrote is not kept (no loaded element)");
        // ARC-SCRIPT-2881: the lines the used-up item's remove-item script (28) printed with the deletion follow the run's own, also when a later action of the run was refused (the deletion and its 28 are committed by then).
        var removalFrom = Math.Min(_removalMessages.Count, takenRemovalFrom ?? int.MaxValue);
        var applied = Apply(effects, write);
        var removalLines = _removalMessages.GetRange(removalFrom, _removalMessages.Count - removalFrom);
        _removalMessages.RemoveRange(removalFrom, removalLines.Count);
        foreach (var message in removalLines) { lines.Add(message.Text); printedLines.Add(new(message.Kind, message.Text)); }
        if (!applied) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script} {run.Stop}: the session refused its effects") { Printed = [.. removalLines.Select(m => new AreaPrintedLine(m.Kind, m.Text))] };
        // ARC-SCRIPT-3208 (FL6): the float lines' action strings run after the run's other effects, as in a talk run.
        foreach (var action in floatActions)
            if (!action.RunNpcLine()) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a float line's action string did not run");
        _floats.AddRange(floats);
        // ARC-SCRIPT-3646 (0x44C7A0): an eye candy on the thrown item is on the object lying on the shown map, whatever map its row came from.
        _eyeCandies.AddRange(AreaScriptEyeCandy.Of(effects).Select(candy => _thrown is { } flying && candy.Object == flying.Item ? candy with { Object = new(_shownMap, candy.Object.Code) } : candy));
        // ARC-WORLD-1837: the requests are recorded after the run applied, in action order (the script goes on; the object moves at the next ping).
        foreach (var requested in npcTeleports) RequestNpcTeleport(requested);
        var teleport = npcTeleports.Count > 0 ? null : effects.Teleports.FirstOrDefault();
        if (effects.Dialog is { } talk)
            return teleport is null
                ? new(AreaScriptedUseOutcome.NoTeleport, null, lines, run, $"script {run.Script} {run.Stop} at SCR line {run.StopLine}: conversation of script {talk.Script} node {talk.Node}")
                    { Dialog = talk, Printed = printedLines }
                // ARC-WORLD-2358: the hero's teleport written before the dialog action, with the conversation the run opened (the caller queues the transfer for the next frame and opens the conversation).
                : new(AreaScriptedUseOutcome.Teleport, teleport, lines, run, $"script {run.Script}: teleport to {teleport.CatalogueMap} ({teleport.X},{teleport.Y}) and conversation of script {talk.Script} node {talk.Node}")
                    { Dialog = talk, Printed = printedLines };
        return teleport is null
            ? new(AreaScriptedUseOutcome.NoTeleport, null, lines, run, $"script {run.Script} {run.Stop} at SCR line {run.StopLine}: " + (npcTeleports.Count > 0 ? $"{npcTeleports.Count} teleport request(s) of NPCs" : "no teleport"))
                { Printed = printedLines, NpcTeleports = npcTeleports }
            : new(AreaScriptedUseOutcome.Teleport, teleport, lines, run, $"script {run.Script}: teleport to {teleport.CatalogueMap} ({teleport.X},{teleport.Y})") { Printed = printedLines };
    }

    // ARC-SCRIPT-2880: the lines the remove-item scripts of the destroys the run being applied makes printed join the used-up item's (ARC-SCRIPT-2881) in one list, which the run's result takes.
    private void NoteRemovalLines(IReadOnlyList<SessionScriptMessage> lines) => _removalMessages.AddRange(lines);

    private GameSessionMutationResult NotedRemoval(GameSessionMutationResult result) { NoteRemovalLines(result.Messages); return result; }

    private InventoryMutationResult NotedRemoval(InventoryMutationResult result) { NoteRemovalLines(result.Messages); return result; }

    /// <summary>ARC-SCRIPT-3526: a talk run's add effect and remove effect requests through the shared applier (<see cref="TalkStateRefusal"/> planned them).</summary>
    internal bool ApplyEffectChangesOfRun(ScrEffects effects) => ScrEffectApplier.ApplyEffectChanges(_session, effects, IsPc, EffectDefinition, NpcEffectTarget) is null;

    private SessionEffectDefinition? EffectDefinition(int number) => ItemScripts?.EffectDefinition(number);

    private SessionLifeTarget? NpcEffectTarget(ScrObjectRef obj) => StandsHere(obj) ? _world?.NpcEffectTarget?.Invoke(obj.Code) : null;

    // ARC-SCRIPT-3717 (ledger TZ24, WE1): why this host cannot apply a run's add effect and remove effect requests, or null: each names the PC or an NPC of the shown map whose life the host reaches, with an effect whose rule the tables hold and a cause the
    // session takes. An effect that changes the magick/tech aptitude (stats 16, 22, 23) is not applied: a power ratio the same run read after it would have to see it (the installed 220..225 change strength, dexterity and constitution).
    private string? EffectChangeRefusal(IReadOnlyList<ScrEffectRequest> changes)
    {
        foreach (var change in changes)
        {
            RefusedRequest = change;
            var obj = change.Object;
            if (IsPc(obj) ? _session.QueryHeroLife() is null : NpcEffectTarget(obj) is null) return $"effect {change.Effect} on {obj.Code}, which is not the PC or an NPC of the shown map with a life here, is not modelled";
            if (EffectDefinition(change.Effect) is not { } rule) return $"effect {change.Effect} has no rule here";
            if (rule.Changes.Any(c => c.Kind == Arcanum.Data.Characters.EffectAttributeKind.Stat && c.Attribute is 16 or 22 or 23)) return $"effect {change.Effect} changes the magick/tech aptitude: not modelled";
            if (change.Change == ScrEffectChange.Add && !Enum.IsDefined((Arcanum.Simulation.Character.EffectCause)change.Cause)) return $"effect {change.Effect} has the unknown cause {change.Cause}";
        }
        RefusedRequest = null;
        return null;
    }

    // ARC-SCRIPT-4217: the step of the last apply that failed, in the session's or the applier's words.
    private string? _applyRefused;

    /// <summary>ARC-SCRIPT-4217: the request the last planner refused (null when it planned none or knows no request).</summary>
    internal object? RefusedRequest { get; private set; }

    private bool ApplyFailed(string why) { _applyRefused = why; return false; }

    private bool Apply(ScrEffects effects, Func<ScrWriteback, bool> writeSlot)
    {
        // The effect rule of every blessing or curse the run adds is known before anything applies (a missing rule refuses the run whole).
        if (!AreaScriptStory.BlessingRulesResolve(_session, effects, IsPc, BlessingEffects)) return ApplyFailed("a blessing the rules do not resolve");
        // ARC-SCRIPT-3587: from here a failure leaves earlier steps applied.
        if (_thrown is { } thrown) thrown.Reached = true;
        if (ScrEffectApplier.ApplyState(_session, effects, IsPc, _awards.Add, BlessingEffects, AdjustNpcStat, QuestGiverReaction) is { } stateWhy) return ApplyFailed(stateWhy);
        // ARC-SCRIPT-3717 (WE1): the add effect and remove effect requests in action order (EffectChangeRefusal checked them).
        if (ScrEffectApplier.ApplyEffectChanges(_session, effects, IsPc, EffectDefinition, NpcEffectTarget) is { } effectWhy) return ApplyFailed(effectWhy);
        // ARC-SCRIPT-3565: ammunition units before the deferred calls, as the dialog host orders them.
        if (ScrEffectApplier.ApplyAmmo(_session, effects, IsPc) is { } ammoWhy) return ApplyFailed(ammoWhy);
        // Sounds are the shared applier's: scheme pairs go to the session, effect sounds wait for the viewer (ARC-SCRIPT-3561: the original gates no sound by point).
        ScrEffectApplier.ApplySounds(_session, effects, _outputs);
        if (ScrEffectApplier.ApplyCalls(_session, effects) is { } callsWhy) return ApplyFailed(callsWhy);
        // ARC-SCRIPT-3565: the auto-level schemes (an NPC of the shown map by its own sheet) and the schematic window requests.
        if (ScrEffectApplier.ApplySchemes(_session, effects, IsPc, obj => StandsHere(obj) ? AdvancementOf(obj) : null) is { } schemeWhy) return ApplyFailed(schemeWhy);
        ScrEffectApplier.ApplySchematics(effects, IsPc, obj => _session.QueryPcLeader(obj.Code) is not null || FollowsPc(obj) ? Pc : null, _outputs);
        // Readings, fades and the end game: the shared applier (ARC-UI-049, ARC-SCRIPT-1241, ARC-RENDER-1171).
        var fadesApplied = ScrEffectApplier.ApplyShow(_session, effects, IsPc, _outputs);
        if (!fadesApplied) return ApplyFailed("a fade the session refused");
        // ARC-WORLD-081, ARC-SCRIPT-3562: creations and the sector and generator toggles go through the shared applier (Creatable and ObjectStateRefusal checked them).
        if (!ApplyCreationsAndWorldChanges(effects)) return ApplyFailed("a creation or a world toggle the session refused");
        // ARC-WORLD-114: toggle state and kill in action order (ObjectStateRefusal checked them); ARC-SCRIPT-052: destroy and stop attacking; ARC-SCRIPT-3915: the transform and the requests on the made critter.
        if (!ApplyStatesOfRun(effects)) return ApplyFailed(RefusedRequest is ScrObjectStateRequest failed ? $"{failed.Change} of {failed.Object.Code} failed" : "an object-state change failed");
        // ARC-SCRIPT-046: the slots a called script's dialog action stored (an object's use slot), and (ARC-SCRIPT-047) the slots call-ex
        // runs changed, as map changes.
        foreach (var stored in effects.SlotWrites)
            if (IsThrownItemSlot(stored) ? !WriteThrownSlot(stored, _thrown!.Item, stored.Point, _thrown.LoadedAt(stored.Point))
                : stored.Attachee is not { } owner || !WriteObjectSlot(stored, owner))
            {
                RefusedRequest = stored;
                return ApplyFailed($"the slot of point {stored.Point} of {stored.Attachee?.Code ?? "no object"} could not be written");
            }
        // ARC-SCRIPT-2752 (SX3): the use-item-with-skill starter of each request in order, after the run's other effects (SkillUseRefusal checked them; a slot write that fails after it leaves the goal started); the original ignores the starter's answer, so a refusal of the gate or the table goes on.
        ScrEffectApplier.ApplySkillUses(effects, use => StartSkillUse(use));
        // ARC-SCRIPT-3565 (E3): a trap object whose script became 0 is destroyed in place of its writeback (TrapDestroyRefusal checked it).
        if (effects.DestroyTrapObject is { } trap) return ScrEffectApplier.ApplyTrapDestroy(trap, DestroyScenery) || ApplyFailed($"the trap object {trap.Code} could not be destroyed");
        // ARC-SCRIPT-3915 (TZ1, TZ9): after a transform the run's write-back goes to the old object: a destroyed one's is read by nothing (none is stored), one its destroy script kept takes it.
        if (effects.Writeback is { Attachee: { } old } && (_transforming?.Made is not null && AlreadyDestroyed(old)
            // ARC-SCRIPT-3941: a removed created critter keeps no slot.
            || SessionCreatedObject.KindOf(old.Code) == SessionCreatedKind.Critter && _session.QueryCreatedObject(old.Code) is null)) return true;
        // ARC-SCRIPT-1481: the item in use that the run destroyed keeps no slot (a counter raised after the destroy would be an orphan map change).
        if (_itemUse is { } gone && _session.IsItemDestroyed(gone.Code)) return true;
        return effects.Writeback is not { } writeback || writeSlot(writeback) || ApplyFailed($"the run's own slot of point {writeback.Point} could not be written");
    }

    // ARC-SCRIPT-3208: the planned NPC-line step of a float line with an action string, or null when this host cannot run it: the string holds more
    // than a reaction change, the speaker is no NPC of the shown map (the hero included: no installed use-host line floats one with a string), no AI
    // host is there, or the text is generated.
    private (DialogConversation Conversation, string Text)? PrepareFloatReaction(ScrFloatLine line, DlgDocument document)
    {
        var speaker = line.Speaker;
        if (_world?.ScriptReaction is not { } react || !StandsHere(speaker) || Row(speaker) is not { } row) return null;
        var ports = new AreaUseFloatPorts((value, set) => LastReaction = react(speaker.Code, value, set));
        var participants = new DialogParticipants(new DialogId(line.Script), AreaConversationState.PcParticipant, AreaConversationState.Npc(0));
        var request = new DialogConversationRequest(new DialogNodeId(line.Line), participants, new DialogScriptLine(0), AreaConversationProfile.Diagnostic.Pc,
            AreaDialogNames.For(_session, AreaConversationProfile.Diagnostic.Names, AreaDialogNames.NpcName(NpcName, row)));
        var conversation = DialogConversation.PrepareNpcLine(document, request, new DialogConversationPorts(ports, ports, _session.Flags, World: ports));
        return conversation.NpcLineChangesReactionsOnly && conversation.NpcLine is { } npc ? (conversation, npc.Text) : null;
    }

    private bool ReactsHere(ScrObjectStateRequest request) => _world?.ScriptReaction is not null && StandsHere(request.Object) && request.Other is { } who && IsPc(who);

    private void ApplyReaction(ScrObjectStateRequest request) =>
        LastReaction = _world!.ScriptReaction!(request.Object.Code, request.Value, request.Change == ScrObjectStateChange.SetReaction);

    // ARC-SCRIPT-4090 (ledger NSC1, IAR1-IAR3): the options of an object-point run of this host. Its adjust reaction toward the PC applies inside the action, as the
    // original's (0x4C0DE0), so the get reaction of a later line reads it (installed: the dying script 2866 through 1961 line 29). Only an examine probe keeps
    // every effect collected; every run of this host, the item use included (IAT19), uses ImmediateRun.
    /// <summary>ARC-SCRIPT-4370 (ledger IAT17): the options of an object-point run of the plain points (use, trap use, examine, catching thief, caught thief, will KOS, leader sleeping, danger, combat pass, leader killing, unlock, raise) as one immediate run:
    /// every effect group applies at its line through this host's own paths, in action order, and <paramref name="scope"/> goes to <see cref="Finish"/> as <c>immediate:</c>. ARC-SCRIPT-4371 (IAT18): the points whose finish nests a death or break script (dying, bust, destroy point, taking damage, hit, critical hit, miss, drop, critter hits) use it too; ARC-SCRIPT-4372 (IAT19): so does the item use (`RunItemUse`); the session-level item host is not this host's.</summary>
    private ScrRunOptions ObjectImmediateRun(ScrRuleProfile rules, out ImmediateScope scope, ScrObjectRef attachee)
    {
        scope = new ImmediateScope(_removalMessages.Count);
        // ARC-SCRIPT-4382: a run of another object than the item in use, begun inside an item use (the dying or destroy script of a neighbour a line killed), has no item in use or user while its own lines apply; Finish gives them back.
        if (_itemUse is { } inUse && attachee != inUse)
        {
            scope.OuterItem = (_itemUse, _itemUser, _usedItem);
            (_itemUse, _itemUser, _usedItem) = (null, null, null);
        }
        return ImmediateRun(rules, scope);
    }

    /// <summary>ARC-SCRIPT-4358: what one immediate run (heartbeat, new-sector, tile, sector, slide) of this host keeps apart from the others, so a run nested in it (a script an at-line request raised) cannot take or leak its failure: where its
    /// remove-item lines start, and the first request that was planned but failed to apply at its line (the run is refused at its finish, the request is not collected again).</summary>
    internal sealed class ImmediateScope(int removalFrom)
    {
        public int RemovalFrom { get; } = removalFrom;
        public object? Failed { get; set; }
        /// <summary>ARC-SCRIPT-4377: the reason the applier gave for the request that failed at its line, when it gave one.</summary>
        public string? FailedWhy { get; set; }
        /// <summary>Whether anything of the run applied at its line (a refused run then still stores its own slot, see Finish).</summary>
        public bool Applied { get; set; }
        /// <summary>ARC-SCRIPT-4382: the item in use and its user of the run this one is nested in, which the host cleared at its start (<see cref="ObjectImmediateRun"/>).</summary>
        public (ScrObjectRef? Item, ScrObjectRef? User, ScrObjectRef? Used)? OuterItem { get; set; }
    }

    // ARC-SCRIPT-4093 (ledger IAT7-IAT10): the options of a heartbeat, tile, sector or new-sector run. As the dialog and deferred-call runs' (ARC-SCRIPT-4092), it also applies a fade (103) and a make follow (21)
    // inside the action, so a later line reads the jumped clock and the new follower. Every other effect stays collected for Finish. The run is entered from the frame thread only (ScrEngineThread).
    private ScrRunOptions ImmediateRun(ScrRuleProfile rules, ImmediateScope scope, ScrAdmissionSet? admission = null, Action<SessionExperienceAward>? addAward = null, Func<ScrFade, bool>? fadeAtAction = null) => new()
    {
        Rules = Remember(rules), Admission = admission ?? Admission, ApplyAtAction = request => ApplyAtActionOrFollow(request, scope),
        ApplyFadeAtAction = fade => scope.Failed is null && AppliedAtLine(fadeAtAction?.Invoke(fade) ?? ScrEffectApplier.ApplyFadeAtAction(_session, fade, _outputs), scope),
        ApplyCreationAtAction = creation => CreatedAtLine(creation, scope),
        ApplyStateAtAction = fragment => StateAtLine(fragment, scope, addAward ?? _awards.Add),
        ApplySlotAtAction = write => SlotAtLine(write, scope),
        ApplyCallAtAction = call => CallAtLine(call, scope),
        ApplyWorldAtAction = change => WorldAtLine(change, scope),
    };

    /// <summary>ARC-SCRIPT-4369 (ledger IAT16): the options of a dialog or dialog call run of the dialog host (<see cref="AreaScriptHost.RunOptions"/>) as one immediate run of this host: every effect group the earlier parts moved
    /// applies at its line through this host's paths, with the dialog host's own experience award list and fade output. <paramref name="scope"/> tells the dialog host's finish what failed and what applied; it ends the run with <see cref="EndTalkRun"/>.</summary>
    internal ScrRunOptions TalkRun(ScrRuleProfile rules, ScrAdmissionSet admission, Action<SessionExperienceAward> addAward, Func<ScrFade, bool> fadeAtAction, out ImmediateScope scope)
    {
        scope = new ImmediateScope(_removalMessages.Count);
        return ImmediateRun(rules, scope, admission, addAward, fadeAtAction);
    }

    /// <summary>ARC-SCRIPT-4369: the dialog host shows no remove-item line, so the lines the run's destroys at their line (and its finish) noted leave the long-lived list, as a use run's finish takes its own.</summary>
    internal void EndTalkRun(ImmediateScope scope)
    {
        if (_removalMessages.Count > scope.RemovalFrom) _removalMessages.RemoveRange(scope.RemovalFrom, _removalMessages.Count - scope.RemovalFrom);
    }

    /// <summary>ARC-SCRIPT-4380 (ledger IAT22): the options of an item event's run of the session-level item host (<see cref="AreaItemScriptHost.BeginImmediateRun"/>) as one immediate run of this host, the item the script is attached to the item in use (a destroy of it
    /// leaves the hero's list as the use run's does): every effect group applies at its line through this host's paths, in action order. Dispose ends it (the lines a destroy noted are not kept here, the item host shows its own).</summary>
    internal ISessionImmediateItemRun BeginItemRun(ScrRuleProfile rules, ScrAdmissionSet admission, ScrObjectRef item, Action<SessionExperienceAward> addAward, string? npcHolder = null) => new ItemEventRun(this, rules, admission, item, addAward, npcHolder);

    private sealed class ItemEventRun : ISessionImmediateItemRun
    {
        private readonly AreaUseScriptHost _host;
        private readonly ImmediateScope _scope;
        private readonly ScrObjectRef? _useBefore, _userBefore, _usedBefore;

        public ItemEventRun(AreaUseScriptHost host, ScrRuleProfile rules, ScrAdmissionSet admission, ScrObjectRef item, Action<SessionExperienceAward> addAward, string? npcHolder)
        {
            _host = host;
            _scope = new ImmediateScope(host._removalMessages.Count);
            Options = host.ImmediateRun(rules, _scope, admission, addAward);
            (_useBefore, _userBefore, _usedBefore) = (host._itemUse, host._itemUser, host._usedItem);
            host._itemUse = host._usedItem = item;
            // ARC-SCRIPT-4396 (IV47): an item an NPC holds destroys itself through the NPC's own removal (its remove-item script 28 with the NPC as the triggerer), as the NPC's own use does.
            host._itemUser = npcHolder is null ? null : new ScrObjectRef(item.Map, npcHolder);
        }

        public ScrRunOptions Options { get; }
        public bool Applied => _scope.Applied;
        public bool Failed => _scope.Failed is not null;
        /// <summary>ARC-SCRIPT-4377: the applier's reason for the request that failed at its line, when it gave one.</summary>
        public string? FailedWhy => _scope.FailedWhy;

        // ARC-SCRIPT-4671: what the run left collected is applied as it ends, before the move's next run, with no item in use (as the viewer's own
        // take applies a hand-up): that guard is for a move made while a use run applies, and would drop a destroy the run's check admitted.
        public void ApplyHandUps()
        {
            if (!_host._session.HasItemScriptHandUps) return;
            var mine = (_host._itemUse, _host._itemUser, _host._usedItem);
            (_host._itemUse, _host._itemUser, _host._usedItem) = (null, null, null);
            try
            {
                _host.ApplyItemScriptHandUps();
                _host.HasItemHandUpOutputs = true;
            }
            finally { (_host._itemUse, _host._itemUser, _host._usedItem) = mine; }
        }

        public void Dispose()
        {
            _host.EndTalkRun(_scope);
            (_host._itemUse, _host._itemUser, _host._usedItem) = (_useBefore, _userBefore, _usedBefore);
        }
    }

    // ARC-SCRIPT-4357, ARC-SCRIPT-4675 (ledger IAT11, IAT52): every object state of these runs applies at its line, planned as one request by the same ObjectStateRefusal the finish uses and applied
    // by the same ApplyObjectState, so the scripts it raises (dying, destroy, bust) run inside the action, before the next line (NSC1). A request the host cannot plan is collected, and the finish
    // refuses the run as before. A transform is never applied here: the finish makes the new object (ARC-SCRIPT-3915).
    // Once a request of the run failed at its line the run is refused at its finish: nothing later is offered an apply (it is collected and left unapplied with the rest of the refused run).
    private bool ApplyAtActionOrFollow(ScrObjectStateRequest request, ImmediateScope scope) =>
        scope.Failed is null && request.Change != ScrObjectStateChange.Transform && ObjectStateRefusal([], [request]) is null && ApplyAtLine(request, scope);

    private static bool AppliedAtLine(bool applied, ImmediateScope scope)
    {
        scope.Applied |= applied;
        return applied;
    }

    // A request the host planned but whose apply failed may have run its raised scripts and changed state: it is not collected again (the finish would repeat it), the run is refused at its finish.
    private bool ApplyAtLine(ScrObjectStateRequest request, ImmediateScope scope)
    {
        scope.Applied = true;
        if (!ApplyObjectState(request)) scope.Failed ??= request;
        return true;
    }

    // ARC-SCRIPT-4358 (IAT12, PG1): a create object applies at its line through the creation path the finish uses (Creatable plans it, ApplyCreations makes it and notes it for the viewer), so a later line reads the new object. Planned
    // alone, against the state the earlier lines left (the finish plans the run's creations together against the state before them).
    private bool CreatedAtLine(ScrCreateRequest request, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        if (Creatable([request]) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        if (!ApplyCreations([request])) scope.Failed ??= request;
        return true;
    }

    // ARC-SCRIPT-4359 (IAT13): the flag, variable, story, quest, rumor, blessing and gold writes of these runs apply at their line, one write as a one-write ScrEffects through the applier the finish uses (blessing rules checked first, as the
    // finish checks them before anything applies); a blessing the rules do not resolve is not applied (the interpreter collects it and the finish refuses the run). A write that began and failed refuses the run at its finish.
    private bool StateAtLine(ScrEffects fragment, ImmediateScope scope, Action<SessionExperienceAward> addAward)
    {
        if (scope.Failed is not null || !AreaScriptStory.BlessingRulesResolve(_session, fragment, IsPc, BlessingEffects)) return false;
        // ARC-SCRIPT-4360 (IAT14): an add effect or a remove effect is planned by the finish's own check and applied by its applier; one the host cannot take is collected and refuses the run at its finish.
        if (fragment.EffectChanges.Count > 0 && EffectChangeRefusal(fragment.EffectChanges) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        var why = ScrEffectApplier.ApplyState(_session, fragment, IsPc, addAward, BlessingEffects, AdjustNpcStat, QuestGiverReaction) ?? ScrEffectApplier.ApplyEffectChanges(_session, fragment, IsPc, EffectDefinition, NpcEffectTarget);
        if (why is not null && scope.Failed is null) (scope.Failed, scope.FailedWhy) = (fragment, why);
        return true;
    }

    // ARC-SCRIPT-4672 (IAT54): a deferred call joins the session's queue at its line, and a sector or generator toggle is written there, each through the applier the finish uses.
    // A toggle the finish would refuse stays collected; a write that began and failed refuses the run at its finish.
    private bool CallAtLine(ScrCallRequest call, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        scope.Applied = true;
        if (ScrEffectApplier.ApplyCalls(_session, [call]) is { } why) (scope.Failed, scope.FailedWhy) = (call, why);
        return true;
    }

    private bool WorldAtLine(ScrWorldRequest change, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        if (ObjectStateRefusal([change], []) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        if (!ScrEffectApplier.ApplyWorldChanges(_session, [change], _shownMap)) scope.Failed = change;
        return true;
    }

    // ARC-SCRIPT-4359 (IAT13): the slot of another object's point a call script ex callee, a change script or a dialog action stored, written at its line as the finish writes it (the same unkept check first: a slot this host does not keep is
    // left collected and the finish refuses the run).
    private bool SlotAtLine(ScrWriteback write, ImmediateScope scope)
    {
        if (scope.Failed is not null || SlotUnkept(write)) return false;
        scope.Applied = true;
        // ARC-SCRIPT-4373: a slot of the thrown item goes through its own writer, as the finish's.
        if (IsThrownItemSlot(write) ? !WriteThrownSlot(write, _thrown!.Item, write.Point, _thrown.LoadedAt(write.Point))
            : write.Attachee is not { } owner || !WriteObjectSlot(write, owner)) scope.Failed ??= write;
        return true;
    }

    private bool SlotUnkept(ScrWriteback w) => IsThrownItemSlot(w) ? !CanKeepThrownItemSlot(w) : w.Source != ScrSource.Object || w.Attachee is not { } owner
        || Row(owner) is not { } held || !KeepsSlot(held, w.Point) || WriteBaseline(held, owner.Code, w.Point) is null;

    /// <summary>ARC-SCRIPT-3563 (slice 2d of epic #3523): one object-state request of a run, applied as the use host applies it in action order (<see cref="ObjectStateRefusal"/> planned it); the dialog host's talk run hands every request but a transform to it through <see cref="AreaScriptHost.Apply"/>, so the two hosts cannot drift apart. False when the session refuses (the later requests do not apply).</summary>
    internal bool ApplyObjectState(ScrObjectStateRequest request)
    {
        if (_thrown is { } thrown && thrown.Owns(request)) return thrown.Apply(request);
        if (request.Change is ScrObjectStateChange.SetLockState or ScrObjectStateChange.ToggleOpenClosed or ScrObjectStateChange.CreateItem
            or ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed or ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
        {
            if (!ApplyWorldObject(request)) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.Kill && IsPc(request.Object)) return ScrEffectApplier.KillHero(_session);
        if (request.Change == ScrObjectStateChange.Kill) { if (!_world!.Kill!(Here(request.Object))) return false; return true; }
        // ARC-SCRIPT-3646 (ledger TZ4, 0x43CCA0): the thrown item that destroys itself leaves the ground and is deleted at the action; the hosts end its goal and spell runs.
        if (request.Change == ScrObjectStateChange.Destroy && _thrown is { } flying && flying.Item == request.Object)
        {
            if (_session.IsItemDestroyed(request.Object.Code)) return true;
            if (_session.DestroyLyingItem(_session.Version, request.Object.Code).Disposition == GameSessionDisposition.Rejected) return false;
            _world?.ObjectDestroyed?.Invoke(request.Object);
            return true;
        }
        if (request.Change == ScrObjectStateChange.Destroy)
        {
            // ARC-SCRIPT-1481 (VT6): the item being used goes out of the PC's list (0x43CCA0 through the session's used-item destruction).
            if (_itemUse is { } used && used.Equals(request.Object))
            {
                if (_session.IsItemDestroyed(used.Code)) return true;
                // ARC-DEV-1591 (VT8, exe read 2026-12-21: 0x43CCA0 only marks the object destroyed and takes it out of the holder, 0x461540 reads its complexity afterwards): the food script reads its power ratio (action 91) after its own destroy, so the complexity is kept for the rest of the run.
                _destroyedUseComplexity = (used, ComplexityOf(used));
                // ARC-SCRIPT-1590: an NPC's food leaves its own list (the item destruction 0x43CCA0, as its spent food does).
                var removed = _itemUser is { } eater ? _session.RemoveItemFromNpc(_session.Version, eater.Code, used.Code, ItemScripts) : _session.DestroyUsedItemWithLines(_session.Version, used.Code, ItemScripts);
                if (removed.Disposition == GameSessionDisposition.Rejected) return false;
                _removalMessages.AddRange(removed.Messages);
                return true;
            }
            // ARC-SCRIPT-2323 (KV6, 0x43CCA0): an item lying on the shown map is destroyed where it lies.
            if (LyingScriptItem(request.Object))
            {
                if (_session.IsItemDestroyed(request.Object.Code)) return true;
                if (_session.DestroyLyingItem(_session.Version, request.Object.Code).Disposition == GameSessionDisposition.Rejected) return false;
                _world?.ObjectDestroyed?.Invoke(request.Object);
                return true;
            }
            // ARC-SCRIPT-2501 (BS3): a scenery of the shown map; ARC-WORLD-2502: a container of it (its destroy point first, then the destroy with the drop of its invulnerable items).
            if (ShownScenery(request.Object) || ShownContainer(request.Object) || ShownTrapObject(request.Object))
            {
                if (!DestroyScenery(request.Object)) return false;
                return true;
            }
            // TD2: an NPC already destroyed is left as it is.
            if (AlreadyDestroyed(request.Object)) return true;
            // ARC-SCRIPT-3941: a created critter goes by the session's removal of it (installed: the first heartbeat 1525 of the critter 1528 makes, the heartbeat 1338).
            if (CreatedCritter(request.Object)) return RemoveCreatedCritter(request.Object, Place(request.Object));
            // ARC-WORLD-2493 (0x43CCA0 → 0x4639E0): the NPC's invulnerable items are dropped on its cell with the destroy; an NPC with no cell of its own is destroyed with its list.
            // ARC-SCRIPT-4119: a companion carried from another map is destroyed on the map that keeps its record, its items dropped where it stands.
            var kept = new SessionMapId(StateMap(request.Object));
            var away = CarriedFromAway(request.Object);
            // ARC-SCRIPT-2963 (0x43CCA0 at 0x43CD0E, TD2, CC1): the NPC's destroy point (2) runs before the leave and the drop; an answer 0 keeps the NPC, a run that did not apply destroys nothing on a guess. A companion's point runs too (the disband comes after it).
            if (!away && !_nesting.IsRunning(ScrPoint.Destroy, request.Object.Code))
            {
                switch (RunDestroyPointGate(request.Object, false))
                {
                    case DestroyPointFate.Failed: return false;
                    case DestroyPointFate.Kept: return true;
                }
                if (AlreadyDestroyed(request.Object)) return true;
            }
            var destroyed = Place(request.Object) is { } cell
                ? NotedRemoval(_session.DestroyMapNpc(_session.Version, kept, request.Object.Code, cell, scripts: ItemScripts, dropMap: DropMapOfCarried(request.Object)))
                : _session.ApplyChanges(_session.Version, null,
                    [new(kept, MapChangeKey.ForEntity(request.Object.Code, DestroyedProperty), 1)]);
            if (destroyed.Disposition == GameSessionDisposition.Rejected) return false;
            NpcDestroyed(away ? new(_shownMap, request.Object.Code) : request.Object);
            return true;
        }
        if (request.Change == ScrObjectStateChange.StopAttacking) { if (!StopAttacking(request.Object)) return false; return true; }
        if (request.Change == ScrObjectStateChange.PerformAnimation)
        {
            // GT155 has no type test and GT173 makes a non-critter art ignore the action; the PC and other maps are not modelled: such a target is left as it is, the run's other effects apply.
            if (StandsHere(request.Object)) LastAnimation = _world!.ScriptAnimate!(request.Object.Code, request.Value);
            return true;
        }
        if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable) { ApplyScriptDamage(request); return true; }
        if (request.Change == ScrObjectStateChange.Attack) { ApplyScriptAttack(request); return true; }
        if (request.Change == ScrObjectStateChange.MakeFollow) { if (!ApplyMakeFollow(request)) return false; return true; }
        if (request.Change == ScrObjectStateChange.GiveSpellMastery)
        {
            // SC5: the PC, or an NPC of the shown map (ObjectStateRefusal checked its sheet); any other object does nothing in the original. The spell-book rule decides, the run goes on.
            if (IsPc(request.Object) ? !AreaScriptSpells.GiveMastery(_session, null, request.Value)
                : StandsHere(request.Object) && AdvancementOf(request.Object) is { } npc && !AreaScriptSpells.GiveMastery(_session, npc, request.Value)) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealHitPoints) { ApplyScriptHeal(request); return true; }
        if (request.Change == ScrObjectStateChange.CastSpell) { ApplyScriptCast(request); return true; }
        if (request.Change == ScrObjectStateChange.StopSpell)
        {
            // RM6 (0x4593F0): the PC or any object of the shown map; the lookup finds a run only where one holds the object, and the run goes on whatever it answers.
            LastStopSpell = null;
            if (IsPc(request.Object) || OnShownMap(request.Object))
                LastStopSpell = _world!.ScriptStopSpell!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value);
            return true;
        }
        if (request.Change == ScrObjectStateChange.BecomeProne)
        {
            // GT187: an NPC of the shown map; the PC and any other object are left as they are (the run's other effects apply).
            if (StandsHere(request.Object)) LastProne = _world!.ScriptProne!(request.Object.Code);
            return true;
        }
        if (request.Change == ScrObjectStateChange.StealCoins)
        {
            // GT164: a thief that is an NPC of the shown map; the victim an NPC of the shown map or the PC; any other pair is left as it is. The thief's type is not checked in the original.
            if (StandsHere(request.Object) && request.Other is { } victim && (IsPc(victim) || StandsHere(victim)))
                LastSteal = _world!.ScriptSteal!(request.Object.Code, IsPc(victim) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : victim.Code);
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealFatigue)
        {
            // GT162: a negative amount raises the damage in the original (not modelled); the session's refusal does not stop the run (GT154).
            // ARC-SCRIPT-1481: the PC's fatigue damage falls through the session's life step too (VT2).
            if (request.Value > 0 && IsPc(request.Object)) LastHealLife = _world!.ScriptHealLife!(Arcanum.Simulation.Ai.AiSchedulerRules.Pc, request.Value, 0);
            else if (request.Value > 0 && StandsHere(request.Object)) _world!.HealFatigue!(Here(request.Object), request.Value);
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealPoison)
        {
            // VT3: the PC or an NPC of the shown map; the level falls by the amount to 0 at most through the session's life step (the stat setter's timer event, ledger PZ1, PZ3); a negative amount raises it (ARC-SCRIPT-1593).
            if (request.Value != 0 && (IsPc(request.Object) || StandsHere(request.Object) && !AlreadyDestroyed(request.Object)))
                LastHealLife = _world!.ScriptHealLife!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, 0, request.Value);
            return true;
        }
        if (request.Change is ScrObjectStateChange.WalkTo or ScrObjectStateChange.RunTo)
        {
            // GT154: fire and forget. GT158: a negative X gives the original's Y = -1 (an off-map tile) and a negative Y is off the map too: nothing is started (a project choice, the walk's result is never seen).
            if (request.Value >= 0 && request.Value2 >= 0 && StandsHere(request.Object))
                LastWalk = _world!.ScriptWalk!(request.Object.Code, new CellCoord(request.Value, request.Value2), request.Change == ScrObjectStateChange.RunTo);
            return true;
        }
        if (request.Change == ScrObjectStateChange.Disband)
        {
            // NS1: a follower or waiting NPC of the PC, or (ARC-SCRIPT-1842) a follower of an NPC, is let go (the session's leave with the follow check skipped); a free object, the PC and any object that follows no one do nothing. The AI host sees the leave on its next tick.
            if (IsPc(request.Object)) return true;
            var left = _session.LeaveParty(_session.Version, request.Object.Code, new PartyLeave(Force: true));
            if (left.Disposition == GameSessionDisposition.Rejected && left.Failure != GameSessionFailure.InvalidCompanion) return false;
            return true;
        }
        if (request.Change is ScrObjectStateChange.SetReaction or ScrObjectStateChange.AdjustReaction)
        {
            // NS2: any pair but an NPC of the shown map toward the PC is left as it is (the original acts for an NPC and a PC only, and this viewer's facts are the shown map's).
            if (ReactsHere(request)) ApplyReaction(request);
            return true;
        }
        if (request.Change == ScrObjectStateChange.ChangeArtNumber)
        {
            if (!ApplyArt(request)) return false;
            return true;
        }
        if (request.Change is ScrObjectStateChange.SetDayStandpoint or ScrObjectStateChange.SetNightStandpoint)
        {
            // NS3: an NPC (type 16) of the shown map takes the location as its standpoint (the record is kept even when it equals the row's); any other object is left as it is. The extended actions also write the teleport map.
            if (!StandsHere(request.Object)) return true;
            var day = request.Change == ScrObjectStateChange.SetDayStandpoint;
            var packed = SessionNpcStandpoint.Pack(unchecked((uint)request.Value), unchecked((uint)request.Value2));
            var set = _session.SetMapChange(_session.Version, new SessionMapId(StateMap(request.Object)), SessionNpcStandpoint.Key(request.Object.Code, day), packed);
            if (set.Disposition == GameSessionDisposition.Rejected) return false;
            if (request.Map is { } catalogueMap)
            {
                var teleport = _session.SetTeleportMap(_session.Version, request.Object.Code, new SessionMapId(unchecked(catalogueMap - 4999)));
                if (teleport.Disposition == GameSessionDisposition.Rejected) return false;
            }
            return true;
        }
        if (request.Change == ScrObjectStateChange.SetFaction)
        {
            // HW4: an NPC only (ObjectStateRefusal checked the map); a faction equal to its map data's clears the key.
            if (IsPc(request.Object) || Row(request.Object) is not { Type: NpcType } npc) return true;
            var loaded = AreaConversationHost.Scope(npc).Faction;
            var set = _session.ApplyChanges(_session.Version, null, [new(new SessionMapId(StateMap(request.Object)),
                MapChangeKey.ForEntity(request.Object.Code, FactionProperty), request.Value == loaded ? null : request.Value)]);
            if (set.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.ToggleInvulnerability)
        {
            // CQ4: the flag 0x400000 of the hero or an NPC (ObjectStateRefusal checked the object) is flipped over the state the session has now, so the writes of a run with the same object twice follow each other.
            var stored = IsPc(request.Object) ? 0 : unchecked((int)(Number(Row(request.Object)!, ObjectFlagsSlot) ?? 0));
            var flipped = _session.WriteObjectFlag(_session.Version, request.Object.Code, SessionObjectFlagField.Object, unchecked((int)InvulnerableObjectFlag), IsInvulnerable(request.Object) != true,
                dataHas: (unchecked((uint)stored) & InvulnerableObjectFlag) != 0);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.Rename)
        {
            // CQ5: an NPC's name number (ObjectStateRefusal checked the object); a number equal to its map data's clears the key.
            if (Row(request.Object) is not { Type: NpcType } renamed) return true;
            var written = _session.ApplyChanges(_session.Version, null, [new(new SessionMapId(StateMap(request.Object)),
                SessionNpcName.Key(request.Object.Code), request.Value == NameOf(renamed) ? null : request.Value)]);
            if (written.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        // ARC-SCRIPT-1360: the original flips the object flag "off" itself. An NPC the map data stores off is switched on (and off again) through the session's object-flag change over
        // the data's; one the data stores on keeps the toggle key.
        if (Row(request.Object) is { Type: NpcType } toggledNpc && ((Number(toggledNpc, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0)
        {
            var data = Number(toggledNpc, ObjectFlagsSlot) ?? 0;
            var flipped = _session.WriteObjectFlag(_session.Version, request.Object.Code, SessionObjectFlagField.Object, OffObjectFlag, !NpcOff(_session, StateMap(request.Object), request.Object.Code, data), dataHas: true);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        // ARC-SCRIPT-2324 (OT8): a scenery of the shown map flips the off flag it reads now (the map data's, or an earlier toggle's record): the record keeps 1 for off and 0 for on over a data that stores it off,
        // and is cleared when the flag is back to what the data stores, so an even number of toggles leaves no record.
        if (ShownScenery(request.Object) && Row(request.Object) is { } toggledScenery)
        {
            var dataOff = ((Number(toggledScenery, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0;
            var willBeOff = !_session.QueryObjectOff(new SessionMapId(request.Object.Map), request.Object.Code, dataOff);
            var flipped = _session.ApplyChanges(_session.Version, null,
                [new(new SessionMapId(request.Object.Map), SessionItemOff.Key(request.Object.Code), willBeOff == dataOff ? null : willBeOff ? 1 : 0)]);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        var key = MapChangeKey.ForEntity(request.Object.Code, OffProperty);
        var toggled = _session.ApplyChanges(_session.Version, null,
            [new(new SessionMapId(StateMap(request.Object)), key, SwitchedOff(_session, request.Object.Map, request.Object.Code) ? null : 1)]);
        if (toggled.Disposition == GameSessionDisposition.Rejected) return false;
        return true;
    }

    /// <summary>ARC-SCRIPT-1164 (WO1): what the session answered to the last create item a run applied (smoke and test seam; null before any).</summary>
    public InventoryMutationResult? LastCreatedItem { get; private set; }

    /// <summary>ARC-SCRIPT-1164 (WO1): the insert check the created item's holder answers (the viewer's inventory host's); null: every item is taken.</summary>
    public SessionInsertCheck? InsertCheck { get; init; }

    /// <summary>ARC-MAGIC-1823 (ledger IE3, IE4, IE6): the shown map's item script host; with it a script's transfer item from the hero to an NPC or container runs the item's wield-off, remove-item and insert-item scripts as the hero's give does
    /// (<see cref="GameSessionOwner.TransferNamedItem"/>), and (ARC-MAGIC-2252) so does the take from an NPC or container (the hero's transfer script, remove item, insert item); the plan makes a dry run of the move through it. Null: such an item is refused when the run is planned.</summary>
    public ISessionItemScriptHost? ItemScripts { get; init; }

    // ARC-SCRIPT-1164 (E5-b): set lock state (53, 0x441DD0), toggle open or closed (88, 0x4EEF80 and the container's 0x4EEF20, 0x4EEEC0) and create item (66) on what ObjectStateRefusal admitted. False when the session refuses.
    private bool ApplyWorldObject(ScrObjectStateRequest request)
    {
        if (request.Change is ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed or ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
            return ApplyItemAction(request);
        if (request.Change == ScrObjectStateChange.CreateItem)
        {
            var item = _world!.Item(request.Value)!;
            _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
            _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
            _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
            var check = InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck;
            // ARC-SCRIPT-2912, ARC-SCRIPT-2910 (TQ19): a new item runs its get and insert-item scripts with the hero or the NPC as the triggerer; their lines join the run's.
            var created = IsPc(request.Object) ? NotedRemoval(_session.CreateItemForHero(_session.Version, item.Kind, check, scripts: ItemScripts)) : NotedRemoval(_session.AddItemToNpc(_session.Version, request.Object.Code, item.Kind, check, scripts: ItemScripts));
            LastCreatedItem = created;
            // A full list or an insert check that says no leaves the item not taken (the hero's path drops it to the ground); the run's other effects stay applied, so this is no refusal of the run (review of ARC-SCRIPT-1164).
            return created.Disposition != GameSessionDisposition.Rejected || created.Failure is GameSessionFailure.BudgetExceeded or GameSessionFailure.InsertRefused;
        }
        // Any other object type (and the PC) does nothing, as in the original (WO3, WO4).
        if (IsPc(request.Object) || Row(request.Object) is not { Type: PortalObjectType or ContainerObjectType } || OpenableOf(request.Object) is not { } facts) return true;
        if (request.Change == ScrObjectStateChange.SetLockState)
        {
            // WO3: the value 1 locks and 0 unlocks, both as a key or script does (the Lock event an hour after unlocking a locked object); any other value clears the locked bit with a plain write, no event (0x441DD0).
            var locked = request.Value == 1 ? _session.SetOpenableLocked(_session.Version, facts.Openable, facts.Baseline, true)
                : request.Value == 0 ? _session.SetOpenableLocked(_session.Version, facts.Openable, facts.Baseline, false)
                : _session.WriteOpenableFlag(_session.Version, facts.Openable, facts.Baseline, Arcanum.Simulation.Locks.LockRules.LockedBit, false);
            return locked.Disposition != GameSessionDisposition.Rejected;
        }
        // WO4: a destroyed object is left as it is; a portal goes to the frame its steps end on (LK10), a container opens to its next frame or closes to 0.
        if (AlreadyDestroyed(request.Object)) return true;
        var frame = _session.QueryOpenable(facts.Openable, facts.Baseline).Frame;
        var target = facts.ToggledFrame(frame);
        return target == frame || _session.SetOpenableFrame(_session.Version, facts.Openable, facts.Baseline, target).Disposition != GameSessionDisposition.Rejected;
    }

    /// <summary>ARC-SCRIPT-1279 (WO2, WO7): what the session answered to the last transfer item or destroy item named a run applied (smoke and test seam; null before any).</summary>
    public InventoryMutationResult? LastNamedItem { get; private set; }

    // The holder the session's named-item finder takes for an object of a run: the hero for the PC, the object's own code for any other (the session answers nothing for one no attached map lists as a critter or container, as the finder 0x462480 does).
    private string? HolderOf(ScrObjectRef holder) => IsPc(holder) ? null : holder.Code;

    // ARC-SCRIPT-3597: an object's type for the item field actions: its row's, else (an item of an item move that was carried here, made or of the starting kit) the carried row's or the session's prototype kind.
    private int? ItemTypeOf(ScrObjectRef obj) =>
        Row(obj)?.Type ?? CarriedItemRow(obj)?.Type ?? (obj.Map == _shownMap && _session.QueryPrototypeItemKind(obj.Code) is { } kind ? (int)kind.Type : null);

    // ARC-SCRIPT-1279 (WO6, WO8): the item of the object operand a field action writes: a row of the loaded maps whose type is an item (5..14), a written one (13) for set written start; null when the action does nothing (the PC, another type, an item
    // already deleted), as in the original.
    private string? ItemFieldTarget(ScrObjectRef obj, bool writtenOnly)
    {
        if (IsPc(obj) || ItemTypeOf(obj) is not { } type || type is < FirstItemType or > LastItemType || writtenOnly && type != WrittenItemType || _session.IsItemDestroyed(obj.Code)) return null;
        return obj.Code;
    }

    // ARC-SCRIPT-1279: transfer item (41), destroy item named (126), set written start (94) and toggle item inventory display (127) on what ObjectStateRefusal admitted. False when the session refuses.
    private bool ApplyItemAction(ScrObjectStateRequest request)
    {
        switch (request.Change)
        {
            case ScrObjectStateChange.DestroyItemNamed:
            {
                var destroyed = NotedRemoval(_session.DestroyNamedItem(_session.Version, HolderOf(request.Object), request.Value, ItemScripts));
                LastNamedItem = destroyed;
                return destroyed.Disposition != GameSessionDisposition.Rejected;
            }
            case ScrObjectStateChange.TransferItem:
            {
                var moved = _session.TransferNamedItem(_session.Version, HolderOf(request.Object), HolderOf(request.Other!.Value), request.Value, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck, ItemScripts);
                LastNamedItem = moved;
                // A holder's insert check that says no, or a full list, leaves the item where it was and the run goes on (0x461810 returns without moving it). The session's own budgets (its NPC item total, ammunition and durability records, a 32-bit sum) answer the same way: the item stays and the run goes on (ledger WO17).
                return moved.Disposition != GameSessionDisposition.Rejected || moved.Failure is GameSessionFailure.BudgetExceeded or GameSessionFailure.InsertRefused || moved.Failure == GameSessionFailure.ItemNotDroppable && HolderOf(request.Other!.Value) is null;
            }
            case ScrObjectStateChange.SetWrittenStart:
                return ItemFieldTarget(request.Object, writtenOnly: true) is not { } written || _session.SetItemWrittenStart(_session.Version, written, request.Value).Disposition != GameSessionDisposition.Rejected;
            default:
                return ItemFieldTarget(request.Object, writtenOnly: false) is not { } shown || _session.ToggleItemDisplay(_session.Version, shown).Disposition != GameSessionDisposition.Rejected;
        }
    }

    /// <summary>ARC-DEV-231: what the AI host answered to the last walk to or run to a run applied (smoke and test seam; null before any).</summary>
    public string? LastWalk { get; private set; }

    /// <summary>ARC-DEV-233: what the AI host answered to the last perform animation a run applied (smoke and test seam; null before any).</summary>
    public string? LastAnimation { get; private set; }

    /// <summary>ARC-DEV-234: what the AI host answered to the last try to steal 100 coins a run applied (smoke and test seam; null before any).</summary>
    public string? LastSteal { get; private set; }

    /// <summary>ARC-DEV-243: what the viewer answered to the last script damage a run applied (smoke and test seam; null before any or when nothing was applied).</summary>
    public string? LastDamage { get; private set; }

    /// <summary>ARC-DEV-243: what the viewer answered to the last script heal of hit points a run applied (smoke and test seam).</summary>
    public string? LastHeal { get; private set; }

    /// <summary>ARC-DEV-241: what the AI host answered to the last script cast a run applied (smoke and test seam; null before any).</summary>
    public string? LastCast { get; private set; }

    /// <summary>ARC-SCRIPT-1481: what the life step answered to the last heal of fatigue (the PC's) or poison a run applied (test and smoke seam; null before any).</summary>
    public string? LastHealLife { get; private set; }

    /// <summary>ARC-DEV-236: what the AI host answered to the last become prone a run applied (smoke and test seam; null before any).</summary>
    public string? LastProne { get; private set; }

    /// <summary>ARC-SCRIPT-1294: what the viewer answered to the last script stop spell a run applied (smoke and test seam; null before any).</summary>
    public string? LastStopSpell { get; private set; }

    /// <summary>ARC-SCRIPT-1163 (NS2): what the AI host answered for the last reaction change a run applied (null: none yet).</summary>
    public string? LastReaction { get; private set; }

    /// <summary>ARC-SCRIPT-1620 (TI6): what the AI host answered to the last script attack a run applied (the stop of the attack event's plan; smoke and test seam; null before any or when nothing was raised).</summary>
    public string? LastAttack { get; private set; }

    /// <summary>ARC-SCRIPT-1620: whether the world gives the script attack (<see cref="ApplyScriptAttack"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptAttack => _world?.ScriptAttack is not null;

    /// <summary>
    /// ARC-SCRIPT-1620 (TI6, VB2-2 gap d), ARC-SCRIPT-1679: why one attack (36) request of a run cannot be applied here, null when it can. The attacker (<see cref="ScrObjectStateRequest.Other"/>) is an object the AI host holds: the PC; an NPC standing on
    /// the shown map, a carried follower named by its home map included (the original keeps one object wherever it stands, FM1, so it is told apart by <see cref="AreaScriptWorld.CritterCell"/> and not by the map of its record); or an object of the shown map
    /// that is no critter and no item (a wall, portal, container, scenery or trap object: 0x447D2F gives 0x4A9650 no type test of either side, and an NPC victim of such an attacker is asked into COMBAT_FOCUS on it, 0x4AABE0, through the AI host's object facts,
    /// #1619; a victim of another kind does nothing more). Not modelled: an item as the attacker (the AI host describes no item; unreached by the installed scripts, ARC-SCRIPT-1691, ledger TI6), an object of no loaded row, and an object of another map that no companion stands for.
    /// </summary>
    public string? AttackRefusal(ScrObjectStateRequest request)
    {
        if (request.Other is not { } attacker) return "attack has no attacker";
        if (IsPc(attacker) || StandsHere(attacker)) return null;
        var row = attacker.Map == _shownMap ? Row(attacker) : null;
        if (row is { } && row.Type is not (PcType or NpcType) && row.Type is < FirstItemType or > LastItemType) return null;
        var what = attacker.Map != _shownMap ? "an object of another map that no companion stands for" : row is null ? "an object of no loaded row" : row.Type is >= FirstItemType and <= LastItemType ? "an item" : "an NPC row that is not standing here";
        return $"attack by {attacker.Code} is not modelled ({what} as the attacker; only the PC, an NPC standing on the shown map or an object of it that is no item)";
    }

    /// <summary>
    /// One attack (36) request of a run, applied (<see cref="AttackRefusal"/> said it can be): the attack event (0x4A9650, flags 2, loudness 1) of the attacker on the victim in the AI host. A victim that is neither the PC nor an NPC standing here (a carried
    /// follower counts by identity, <see cref="StandsHere"/>) is left as it is (the host holds no such object: the event's early exit); the answer is the stop of the event's plan. Shared by the dialog host (<see cref="AreaScriptHost.Apply"/>).
    /// </summary>
    public void ApplyScriptAttack(ScrObjectStateRequest request)
    {
        LastAttack = null;
        if (request.Other is { } attacker && (IsPc(request.Object) || StandsHere(request.Object))) LastAttack = _world!.ScriptAttack!(attacker.Code, request.Object.Code);
    }

    /// <summary>
    /// ARC-SCRIPT-1842 (#1322, TI6): why one make follow (21) request of a run cannot be applied here, null when it can. The original's join (0x45DE90, force 1) tests only that the follower is an NPC, and the leader may be any object; here the follower is
    /// the PC (the join does nothing for it), or an NPC standing on the shown map (a carried follower by identity, <see cref="StandsHere"/>), and the leader the PC or such an NPC. Not modelled: an NPC of another map that no companion stands for, and a leader
    /// that is neither (an object of the shown map that is no critter: the session would keep it as a leader no host describes).
    /// </summary>
    public string? MakeFollowRefusal(ScrObjectStateRequest request)
    {
        if (request.Other is not { } leader) return "make follow has no leader";
        if (IsPc(request.Object)) return null;
        if (!StandsHere(request.Object)) return $"make follow of {request.Object.Code} is not modelled (only an NPC standing on the shown map follows)";
        if (!IsPc(leader) && !StandsHere(leader)) return $"make follow under {leader.Code} is not modelled (only the PC or an NPC standing on the shown map leads)";
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-1842 (#1322, TI6): one make follow (21) request of a run, applied (<see cref="MakeFollowRefusal"/> said it can be): the session's forced join under the leader (<see cref="GameSessionOwner.ForceJoinLeader"/>, 0x45DE90 with force 1): the
    /// follower leaves any leader it had, the hero's party or an NPC's array, and joins the leader's array at its end. The PC as the follower does nothing (the original's NPC test). A join the session refuses as a follower of itself or a cycle of leaders
    /// (a project choice: the original would write the cycle), or over the session's bounds (the hero's companion limit, 256 followers of an NPC, the written-flags bound: the original's forced join has no limit), joins nothing and leaves
    /// the run going on; any other refusal (a stale version) stops it. The join's concealment call reaches the AI host at the write (ARC-COMBAT-4112); its other bookkeeping sees the new leader on its next look.
    /// </summary>
    public bool ApplyMakeFollow(ScrObjectStateRequest request)
    {
        if (IsPc(request.Object) || request.Other is not { } leader) return true;
        var joined = _session.ForceJoinLeader(_session.Version, request.Object.Code, IsPc(leader) ? AreaScriptHost.PcCode : leader.Code);
        return joined.Disposition != GameSessionDisposition.Rejected || joined.Failure is GameSessionFailure.InvalidCompanion or GameSessionFailure.BudgetExceeded;
    }

    /// <summary>ARC-SCRIPT-1168: whether the world gives the script cast (<see cref="ApplyScriptCast"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptCast => _world?.ScriptCast is not null;

    /// <summary>
    /// One cast request of a run (the six cast actions 48, 61, 118, 121, 122, 136), applied (ARC-SCRIPT-1168: shared by the dialog host, <see cref="AreaScriptHost.Apply"/>). GT183/GT184: the target an NPC of the shown map or the PC; the caster an NPC of the
    /// shown map, the PC (ARC-DEV-244: the hero's casting goal) or none (a missing caster handle, 61 and 136). Another map's object and a non-NPC caster are left as they are.
    /// </summary>
    public void ApplyScriptCast(ScrObjectStateRequest request)
    {
        LastCast = null;
        var free = (request.Value2 & (int)ScrCastFlags.Free) != 0;
        var unresistable = (request.Value2 & (int)ScrCastFlags.Unresistable) != 0;
        // ARC-SCRIPT-2323 (KV4, KV5): a cast with no caster at an item lying on the shown map (the detonator's explosion at each plastique): the cast host's invocation check keeps the item or moves the run to a tile.
        if ((IsPc(request.Object) || StandsHere(request.Object) || request.Other is null && LyingScriptItem(request.Object)) && (request.Other is not { } by || IsPc(by) || StandsHere(by)))
            LastCast = _world!.ScriptCast!(request.Other is { } caster ? IsPc(caster) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : caster.Code : null, IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value, free, unresistable);
    }

    // ARC-SCRIPT-1679, ARC-SCRIPT-4250 (FM1): the one resolver of a script's NPC: an NPC standing on the shown map, told by identity: a row of the shown map, or the row of a companion body carried here and named by its home map, whose live cell the world
    // gives here (the tile script's test of the same). Every action and query of an NPC asks it; the PC and any other object are not its.
    private bool StandsHere(ScrObjectRef obj) => !IsPc(obj) && Row(obj) is { Type: NpcType } && (obj.Map == _shownMap || _world?.CritterCell?.Invoke(obj) is not null);

    // ARC-SCRIPT-4250: an object the shown map holds: one it names, or a carried companion body under its home map's number.
    private bool OnShownMap(ScrObjectRef obj) => obj.Map == _shownMap || StandsHere(obj);

    // ARC-SCRIPT-4250: the name the world's hooks take a script's NPC by: a carried body named by its home map goes under the shown map's number, where the viewer holds it.
    // ARC-SCRIPT-4269: the talk host names its own objects by it too.
    internal ScrObjectRef Here(ScrObjectRef obj) => obj.Map != _shownMap && StandsHere(obj) ? new(_shownMap, obj.Code) : obj;

    /// <summary>ARC-SCRIPT-1563: whether the world gives the script damage (<see cref="ApplyScriptDamage"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptDamage => _world?.ScriptDamage is not null;

    /// <summary>ARC-SCRIPT-1563: whether the world gives the script heal (<see cref="ApplyScriptHeal"/>) this host applies.</summary>
    public bool CanApplyScriptHeal => _world?.ScriptHeal is not null;

    /// <summary>
    /// One damage (60) or apply unresistable damage (138) request of a run, applied (ARC-SCRIPT-1563: shared by the dialog host, <see cref="AreaScriptHost.Apply"/>). GT194: an NPC of the shown map, the PC, or (ARC-DEV-255, GT195) a door, window, container, scenery or trap
    /// of the shown map; any other object is left as it is, and a destroyed object takes none (object flags 0x400001, GT195). The victim's taking-damage script is asked (GT198) through the world's damage; a destroyed object is asked all the same.
    /// </summary>
    public void ApplyScriptDamage(ScrObjectStateRequest request)
    {
        LastDamage = null;
        if (IsPc(request.Object) || (StandsHere(request.Object) || ShownDamageable(request.Object)) && !AlreadyDestroyed(request.Object))
            LastDamage = _world!.ScriptDamage!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value, request.Value2,
                request.Change == ScrObjectStateChange.DamageUnresistable);
        // ARC-DEV-261 (GT198): the taking-damage script comes before the destroyed gate, so a destroyed object is asked all the same (its answer cannot change the outcome: it takes none).
        else if (StandsHere(request.Object) || ShownDamageable(request.Object)) _world!.ScriptDamageAsk?.Invoke(request.Object.Code);
    }

    /// <summary>One heal hit points (75) request of a run, applied (GT196: a living PC or NPC of the shown map; any other object does nothing in the original). ARC-SCRIPT-1563: shared by the dialog host.</summary>
    public void ApplyScriptHeal(ScrObjectStateRequest request)
    {
        LastHeal = null;
        if (IsPc(request.Object) || StandsHere(request.Object) && !AlreadyDestroyed(request.Object))
            LastHeal = _world!.ScriptHeal!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value);
    }

    // ARC-SCRIPT-1735 (E5-a tail, ledger NS5, NS9), ARC-SCRIPT-1779, ARC-SCRIPT-1778 (door and container rows of the change art number ledger): change art number (59) writes an object's art id (field 1). The plan of one request: what the run must
    // refuse (an object the viewer cannot draw with another art), no change (the PC and the critter classes, a destroyed object, an id no ART file names, an id equal to the current one), or the art id to keep. Scenery of a loaded map, items with a
    // loaded row, and a door or window and a container of the shown map; the rest is refused so the run is left unapplied before anything applies. A door or window and a container hold their open state in the art id's frame (ledger LK10, LW2),
    // which the action resets to 0 with the new id: the object is closed after it, whatever its frame was and also when the id stays, and its lock fields stay.
    private const int ArtSlot = 0;

    private readonly record struct ArtChange(string? Refusal, uint? Art, uint Baseline, AreaScriptOpenable? Openable = null);

    private ArtChange ArtPlan(ScrObjectRef obj, int number)
    {
        // NS5, AN13/AN15: the PC's art is a critter class, whose number setter answers the id 0, which names an indoor floor tile whose file exists (AN13); the original would turn the object into that tile, an exe bug fixed in both modes (AN15, rule modes Scripts row): a critter, a monster and the PC change nothing on purpose.
        if (IsPc(obj)) return default;
        // 0x43EB30: an object destroyed (object flag 0x1, or by a script) is left as it is, whatever its type.
        if (AlreadyDestroyed(obj)) return default;
        // ARC-SCRIPT-1826 (AN18): an item the session deleted (its lists no longer name it, so no row or prototype is found for it) is a destroyed object too: left as it is, the run goes on.
        if (_session.IsItemDestroyed(obj.Code)) return default;
        // ARC-SCRIPT-1826 (AN18): the object's row on a map the host holds; else, for an item, the row of its origin map (a map-data item carried here) or its prototype's art (a made or script-created item).
        int type; long? stored;
        if (Row(obj) is { } row) (type, stored) = (row.Type, Number(row, ArtSlot));
        else if (CarriedItemRow(obj) is { } carried)
        {
            // A carried item destroyed in its map data (object flag 0x1) is left as it is, like any destroyed object (AN5).
            if (((Number(carried, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0) return default;
            (type, stored) = (carried.Type, Number(carried, ArtSlot));
        }
        else if (MadeItemArt(obj) is { } made) (type, stored) = made;
        else return new($"change art number of {obj.Code} is not modelled (no loaded row)", null, 0);
        if (stored is not { } storedArt) return new($"change art number of {obj.Code} is not modelled (the row names no art)", null, 0);
        var baseline = unchecked((uint)storedArt);
        if (type == NpcType)
            // A critter class (2 critter, 12 monster) answers the id 0: nothing changes. A unique NPC's art (13) takes a number, but the viewer draws an NPC from its body, not from one art id: not modelled.
            return ObjectArtNumber.IsCritterClass(baseline) ? default : new($"change art number of {obj.Code} is not modelled (an NPC of art class {ObjectArtNumber.Class(baseline)})", null, baseline);
        var portal = type == Arcanum.Data.Combat.CombatFieldReader.PortalType; var container = type == Arcanum.Data.Combat.CombatFieldReader.ContainerType;
        // ARC-SCRIPT-1779 (AN10): an item (types 5..14) takes the number in its own range (0x502830) and keeps the ground art as object field 1; its inventory art (field 0x5D) and its paper-doll art are other fields the action does not write.
        var isItem = type is >= FirstItemType and <= LastItemType;
        if (type != SceneryType && !isItem && !portal && !container)
            return new($"change art number of {obj.Code} is not modelled (only scenery, items, a door, a window and a container take a new art, not an object of type {type})", null, baseline);
        if (isItem && _session.IsItemDestroyed(obj.Code)) return default;
        var expected = portal ? 3 : container ? 7 : isItem ? 6 : 4;
        var current = _session.QueryObjectArt(new SessionMapId(StateMap(obj)), obj.Code) ?? baseline;
        // ARC-SCRIPT-4027 (AN1, AN2, AN5: the number setter goes by the art's class, the writer asks no object type): an installed container drawn with a scenery art takes a scenery's number, and its open state is that art's frame as a container art's is (AD1).
        if (ObjectArtNumber.Class(current) != expected && !(container && ObjectArtNumber.Class(current) == 4))
            return new($"change art number of {obj.Code} is not modelled (art class {ObjectArtNumber.Class(current)})", null, baseline);
        var next = ObjectArtNumber.Changed(current, number, out _);
        if (_world?.ArtExists is not { } exists) return new($"change art number of {obj.Code} needs the module's art index", null, baseline);
        // 0x502220: the new id is written only when its ART file exists.
        if (!exists(next)) return new(null, null, baseline);
        if (!portal && !container)
        {
            // An id equal to the current one (a number out of range keeps it) writes nothing: no record moves and no revision.
            return next == current ? new(null, null, baseline) : new(null, next, baseline);
        }
        // The openable's lock identity and T0 baseline (the shown map's door or container); the frame reset needs them, and it runs also when the id stays.
        return OpenableOf(obj) is { } openable ? new(null, next, baseline, openable) : new($"change art number of {obj.Code} is not modelled (the object is not a door or container of the shown map)", null, baseline);
    }

    private ArtChange ArtPlan(ScrObjectStateRequest request) => ArtPlan(request.Object, request.Value);

    /// <summary>
    /// ARC-SCRIPT-2335 (IV5): the plan of a change art number as <see cref="ArtPlan(ScrObjectRef, int)"/> makes it, for the session's item set, which applies it in its own revision; null for an object the plan refuses (a run the host cannot apply),
    /// an empty plan (no change) for the objects the action leaves as they are.
    /// </summary>
    public SessionObjectArtPlan? PlanObjectArt(ScrObjectRef obj, int number)
    {
        var plan = ArtPlan(obj, number);
        return plan.Refusal is not null ? null : new(new SessionMapId(StateMap(obj)), obj.Code, plan.Art, plan.Baseline, plan.Openable?.Openable, plan.Openable?.Baseline);
    }

    // ARC-SCRIPT-1826 (AN18): the map the session names as the origin of an item it moved (the hero's taken item, an item of the hero lying on the ground, an item the hero gave away), or null.
    private SessionMapId? ItemOrigin(string entity)
    {
        foreach (var taken in _session.QueryPcInventory()) if (taken.Entity == entity) return taken.Origin;
        foreach (var placed in _session.QueryPlacedItems()) if (placed.Entity == entity) return placed.Origin;
        foreach (var given in _session.QueryGivenItems()) if (given.Entity == entity) return given.Origin;
        return null;
    }

    // ARC-SCRIPT-1826 (AN18): the row of a map-data item that is not a row of a map the host holds under the map the script names (the shown map): carried here from another map, so its row is read by identity from the origin map the session names
    // (the same lookup an item's use script makes, <see cref="OtherMapRow"/>). Null for an object that is no item the session moved, and for an item whose row no map reads.
    private AreaObjectRecord? CarriedItemRow(ScrObjectRef obj)
    {
        if (OtherMapRow is not { } read || ItemOrigin(obj.Code) is not { } origin) return null;
        return read(new(origin.RuntimeMap, obj.Code)) is { Type: >= FirstItemType and <= LastItemType } row ? row : null;
    }

    // ARC-SCRIPT-1826 (AN18): a made or script-created item (made:n) owns no row: the original makes it as a copy of its prototype, so its art is the prototype's current art (the world's prototype reader, as the viewer draws a created item). The hero's
    // starting kit items (kit:n) are not read this way (the viewer draws their art from the kit load): null, and the run is refused.
    private (int Type, long? Art)? MadeItemArt(ScrObjectRef obj)
    {
        if (GameSessionOwner.ObjectOriginOf(obj.Code) != SessionObjectOrigin.Made || _session.QueryPrototypeItemKind(obj.Code) is not { } kind) return null;
        return _world?.Item(kind.Prototype - AreaPrototypeItems.PrototypeOffset) is { } prototype ? ((int)kind.Type, prototype.Art) : null;
    }

    // The change of one request, written as the object's art id (the data's id returns the object to its baseline) and, for a door, window or container, the closed frame (AD1). False when the session refuses.
    private bool ApplyArt(ScrObjectStateRequest request)
    {
        var plan = ArtPlan(request);
        if (plan.Art is not { } art) return true;
        var set = _session.SetObjectArt(_session.Version, new SessionMapId(StateMap(request.Object)), request.Object.Code, art, plan.Baseline);
        if (set.Disposition == GameSessionDisposition.Rejected) return false;
        if (plan.Openable is not { } openable) return true;
        return _session.SetOpenableFrame(_session.Version, openable.Openable, openable.Baseline, 0).Disposition != GameSessionDisposition.Rejected;
    }

    // ARC-DEV-255 (GT195): a portal, container, scenery or trap of the shown map, the objects a script's damage reaches besides the PC and an NPC.
    private bool ShownDamageable(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.PortalType or Arcanum.Data.Combat.CombatFieldReader.ContainerType
        or Arcanum.Data.Combat.CombatFieldReader.SceneryType or Arcanum.Data.Combat.CombatFieldReader.TrapType };

    // ARC-SCRIPT-052 (TD2): destroyed in its map data (object flag 0x1) or by a script (DestroyedProperty).
    private bool AlreadyDestroyed(ScrObjectRef obj) =>
        Row(obj) is { } row && (((Number(row, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Destroyed
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.TrapType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Trap) == SessionObjectCondition.Destroyed
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.ContainerType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Container) == SessionObjectCondition.Destroyed
            || row.Type == PortalObjectType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Portal) == SessionObjectCondition.Destroyed)
        || Destroyed(_session, StateMap(obj), obj.Code);

    // ARC-SCRIPT-052 (TD3): the NPCs a stop attacking of the object reaches (the PC's whole follower tree for the PC (0x4AA4A0, ARC-WORLD-2119)) with the world's facts for each.
    private Dictionary<string, SessionPeaceFacts> StopFacts(ScrObjectRef obj)
    {
        var npcs = IsPc(obj) ? _session.QueryFollowerTree(AreaScriptHost.PcCode).ToArray() : [obj.Code];
        return npcs.ToDictionary(npc => npc, npc => _world?.PeaceFacts?.Invoke(npc) ?? new SessionPeaceFacts(), StringComparer.Ordinal);
    }

    // The session refuses a stop (InvalidDangerFacts) for an NPC with a focus on the hero's side and no reaction facts, or with a focus while in
    // combat mode and no combat-mode facts: such a run is left unapplied before anything applies.
    private string? StopRefusal(ScrObjectRef obj)
    {
        foreach (var (npc, facts) in StopFacts(obj))
        {
            if (_session.QueryDanger(npc).Focus is not { } focus) continue;
            if ((focus.IsHero || _session.QueryPcLeader(focus.Entity!) is not null) && facts.Reaction is null)
                return $"stop attacking of {npc}, which fights the hero's side, needs its reaction facts";
            if (_session.QueryCombatMode(SessionCombatant.Critter(npc)) && facts.CombatMode?.Facts is null)
                return $"stop attacking of {npc}, in combat mode, needs its combat-mode facts";
        }
        return null;
    }

    // ARC-SCRIPT-052 (TD3): the session's stop attacking for the PC (each follower) or an NPC, with the world's facts for each NPC it reaches,
    // then the host's part of each step.
    private bool StopAttacking(ScrObjectRef obj)
    {
        var hero = IsPc(obj);
        var facts = StopFacts(obj);
        var stop = _session.StopAttacking(_session.Version, new SessionStopAttackingRequest
            { Combatant = hero ? SessionCombatant.Hero : SessionCombatant.Critter(obj.Code), Facts = facts });
        if (stop.Disposition == GameSessionDisposition.Rejected) return false;
        foreach (var step in stop.Steps) _world?.Stopped?.Invoke(step);
        return true;
    }

    /// <summary>The answer of the last use item with skill (79) a run applied (<see cref="AreaScriptWorld.ScriptUseItemWithSkill"/>), for the tests and the log.</summary>
    public string? LastSkillUse { get; private set; }

    // ARC-SCRIPT-3565: why the trap object a run destroys in place of its writeback cannot be destroyed (null: none, or it can).
    private string? TrapDestroyRefusal(ScrEffects effects) => effects.DestroyTrapObject is not { } trap ? null
        : !ShownTrapObject(trap) ? $"destroy of {trap.Code}, which is no trap object of the shown map, is not modelled"
        : AlreadyDestroyed(trap) ? null : DestroyPointRefusal(trap);

    /// <summary>ARC-SCRIPT-3565: destroys a planned trap object (<see cref="TalkStateRefusal"/>), for the dialog host's talk run.</summary>
    internal bool DestroyTrapObjectOfRun(ScrObjectRef trap) => DestroyScenery(trap);

    /// <summary>ARC-SCRIPT-3565: starts one planned use item with skill request (<see cref="SkillUseRefusal"/>) through the AI host and keeps its answer.</summary>
    internal string StartSkillUse(ScrSkillUse use) => LastSkillUse = _world!.ScriptUseItemWithSkill!(use.Source.Code, use.Item?.Code, use.Target.Code, use.Skill, use.Modifier);

    /// <summary>
    /// ARC-SCRIPT-2752 (ledger SX3, SX4; the lockpicks' and the skeleton key's use scripts carry it): a use item with skill (79) is applied for an NPC of the shown map as the source, with the pick-locks skill (14: the
    /// check takes the modifier) on a portal of the shown map; the AI host starts the goal 40. The refusal text of any other request, which leaves the run unapplied whole: no AI host, the hero as the source (its goal runs
    /// are the hero host's), a source that is no NPC of the shown map, another skill, a target that is no portal of the shown map (a container's lock is not wired).
    /// </summary>
    private string? SkillUseRefusal(IReadOnlyList<ScrSkillUse> uses)
    {
        foreach (var use in uses)
        {
            RefusedRequest = use;
            if (_world?.ScriptUseItemWithSkill is null) return "use item with skill needs the AI host";
            if (IsPc(use.Source)) return "use item with skill by the hero is not modelled (the hero's goal 40 is the hero host's)";
            if (!StandsHere(use.Source)) return $"use item with skill by {use.Source.Code}, which is no NPC of the shown map, is not modelled";
            if (use.Skill != Arcanum.Simulation.Ai.AiExecutorRules.PickLocksSkill) return $"use item with skill {use.Skill} is not modelled (only pick locks takes the modifier)";
            if (use.Target.Map != _shownMap || _world.Openable?.Invoke(use.Target) is not { Art: not null }) return $"use item with skill on {use.Target.Code}, which is no portal of the shown map, is not modelled";
        }
        RefusedRequest = null;
        return null;
    }

    // ARC-WORLD-114: the first toggle state or kill of the run the viewer cannot apply, named; null when every one can be. Both act on an NPC
    // of the shown map only; a kill needs the world's kill (ARC-SCRIPT-1360: an NPC its map data has off is switched on by a toggle, see NpcOff). ARC-SCRIPT-052: destroy takes an NPC of the shown map out of the world unless it follows the PC (the party removal is not
    // read) or has a destroy-point script (the destroy event is audit slice 4); stop attacking acts on the PC or an NPC of the shown map.
    private string? ObjectStateRefusal(ScrEffects effects) => ObjectStateRefusal(effects.WorldChanges, effects.ObjectStates);

    private string? ObjectStateRefusal(IReadOnlyList<ScrWorldRequest> worldChanges, IReadOnlyList<ScrObjectStateRequest> objectStates)
    {
        // ARC-SCRIPT-1164 (WO5): a sector with a negative number, or an x beyond the 26 packed bits, is not kept in the session's keys.
        foreach (var change in worldChanges)
            if ((RefusedRequest = change) is ScrWorldRequest && change.Change == ScrWorldChange.SectorBlocked && SessionSectorBlock.Pack(change.A, change.B) is null)
                return $"toggle sector blocked of ({change.A},{change.B}) is not modelled (a negative sector or an x beyond 26 bits)";
        // ARC-SCRIPT-1279: the (holder, name) pairs earlier item actions of the run touched: each plan below is read against the state before the run, so an action that meets a pair an earlier one changed would be planned on a stale list.
        var touched = new HashSet<(string? Holder, int Name)>();
        foreach (var request in objectStates)
        {
            RefusedRequest = request;
            // ARC-SCRIPT-3587: the thrown-item host planned this one itself.
            if (_thrown?.Owns(request) == true) continue;
            // ARC-SCRIPT-3915: the transform is planned by TransformRefusal, a request on the made critter after it exists.
            if (_transforming?.Owns(request) == true) continue;
            if (request.Change == ScrObjectStateChange.StopAttacking)
            {
                if (!IsPc(request.Object) && !StandsHere(request.Object))
                    return $"stop attacking of {request.Object.Code} is not modelled (only the PC or an NPC of the shown map)";
                if (StopRefusal(request.Object) is { } refused) return refused;
                continue;
            }
            // ARC-SCRIPT-3646 (TZ4): the thrown item destroys itself; its destroy point is not run for a lying item.
            if (request.Change == ScrObjectStateChange.Destroy && _thrown is { } flying && flying.Item == request.Object)
            {
                if (flying.HasDestroyScript) return $"destroy of {request.Object.Code}, the thrown item, runs its destroy script, which is not modelled";
                // ARC-SCRIPT-4077: a full durability budget refuses the run before any collected effect applies (the destroy itself would fail after an earlier collected effect, such as a cast, had applied; one applied at its line stays, IAD4).
                if (_session.LyingItemDestructionRefusal(request.Object.Code) is { } full) return $"destroy of {request.Object.Code}, the thrown item, is refused by the session ({full})";
                continue;
            }
            if (request.Change == ScrObjectStateChange.Destroy)
            {
                // ARC-SCRIPT-1481 (VT6): the item whose use script runs destroys itself (the food use script 30282 ends by it): the PC's food or scroll leaves its list through the session.
                if (_itemUse is { } used && used.Equals(request.Object))
                {
                    if (_session.IsItemDestroyed(used.Code)) continue;
                    if ((_itemUser is { } eater ? _session.NpcItemRemovalRefusal(eater.Code, used.Code, ItemScripts) : _session.UsedItemDestructionRefusal(used.Code, ItemScripts)) is { } why) return $"destroy of the item in use {used.Code} is refused by the session ({why})";
                    continue;
                }
                // ARC-SCRIPT-2323 (KV6): an item lying on the shown map; its destroy script is not run for a lying item, so one that carries it refuses the run.
                if (LyingScriptItem(request.Object))
                {
                    if (Slot(request.Object, ScrPoint.Destroy) is { Script: > 0 }) return $"destroy of {request.Object.Code}, an item on the ground, runs its destroy script, which is not modelled";
                    // ARC-SCRIPT-4077: likewise a full durability budget.
                    if (_session.LyingItemDestructionRefusal(request.Object.Code) is { } full) return $"destroy of {request.Object.Code}, an item on the ground, is refused by the session ({full})";
                    continue;
                }
                // ARC-SCRIPT-2501 (BS3): a scenery of the shown map is destroyed by DestroyScenery, its destroy point run first; ARC-WORLD-2502: so is a container, whose invulnerable items the session's budgets may refuse to lay down.
                if (ShownScenery(request.Object) || ShownContainer(request.Object) || ShownTrapObject(request.Object))
                {
                    if (AlreadyDestroyed(request.Object)) continue;
                    if (DestroyPointRefusal(request.Object) is { } pointWhy) return pointWhy;
                    if (ShownContainer(request.Object) && Place(request.Object) is { } containerCell
                        && _session.DestroyMapContainerRefusal(new SessionMapId(request.Object.Map), request.Object.Code, containerCell, IsJunkPile(request.Object), ItemScripts) is { } containerWhy)
                        return $"destroy of {request.Object.Code} is refused by the session ({containerWhy})";
                    continue;
                }
                var carriedHere = CarriedFromAway(request.Object);
                if (request.Object.Map != _shownMap && !carriedHere || IsPc(request.Object) || Row(request.Object) is not { Type: NpcType } npc)
                    return $"destroy of {request.Object.Code} is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)";
                // TD2: one destroyed in its map data, or by an earlier run, is left as it is.
                if (AlreadyDestroyed(request.Object)) continue;
                // ARC-WORLD-2493: the destroy drops the NPC's invulnerable items (0x4639E0), which the session's budgets may refuse; checked before any effect applies.
                if (CreatedCritter(request.Object) && carriedHere) return $"destroy of {request.Object.Code}, a created critter carried from another map, is not modelled";
                if (!CreatedCritter(request.Object))
                {
                    // ARC-SCRIPT-4119 (0x45E180): a follower leaves the party with its destroy; with no tile its items could not be laid down.
                    if (Place(request.Object) is { } dropCell)
                    {
                        if (_session.DestroyMapNpcRefusal(new SessionMapId(StateMap(request.Object)), request.Object.Code, dropCell, ItemScripts, DropMapOfCarried(request.Object)) is { } dropWhy)
                            return $"destroy of {request.Object.Code} is refused by the session ({dropWhy})";
                    }
                    else if (carriedHere || _session.QueryCompanion(request.Object.Code).Standing != CompanionStanding.Free)
                        return $"destroy of {request.Object.Code}, a companion with no tile, is not modelled";
                }
                // ARC-SCRIPT-3941: the session's removal of a created critter drops and unlinks it itself, so below only its destroy script is asked.
                if (CreatedCritter(request.Object))
                {
                    if (Place(request.Object) is { } createdCell && _session.DestroyCreatedObjectRefusal(request.Object.Code, createdCell, ItemScripts) is { } createdWhy)
                        return $"destroy of {request.Object.Code} is refused by the session ({createdWhy})";
                    if (LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } ownDestroy) return $"destroy of {request.Object.Code} runs its destroy script {ownDestroy.Script}, which is not modelled";
                    continue;
                }
                // ARC-SCRIPT-1842: the map change does not reach the session's destroy (which unlinks, 0x45E180), so a leader or follower of an NPC is left as it is.
                if (_session.QueryLeader(request.Object.Code) is { } leader && leader != SessionEventKinds.PlayerEntity || _session.QueryFollowers(request.Object.Code).Count > 0)
                    return $"destroy of {request.Object.Code}, which leads or follows an NPC, is not modelled";
                // ARC-SCRIPT-2963 (TD2, CC1): the destroy point (2) of a placed NPC of the shown map runs first (the apply below); one carried from another map has no row here to run it on.
                if (carriedHere && LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } own) return $"destroy of {request.Object.Code} runs its destroy script {own.Script}, which is not modelled";
                if (!carriedHere && DestroyPointRefusal(request.Object) is { } npcPointWhy) return npcPointWhy;
                continue;
            }
            if (request.Change == ScrObjectStateChange.PerformAnimation)
            {
                if (_world?.ScriptAnimate is null) return "perform animation needs the AI host";
                continue;
            }
            if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable)
            {
                if (_world?.ScriptDamage is null) return "damage needs the viewer's session";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealHitPoints)
            {
                if (_world?.ScriptHeal is null) return "heal hit points needs the viewer's session";
                continue;
            }
            // ARC-SCRIPT-1620 (TI6, VB2-2 gap d), ARC-SCRIPT-1679: the attacker (the first object of operand 1) is the PC, an NPC standing here (a carried follower by identity) or an object of the shown map that is no item (the AI host's object facts, #1619);
            // an item or an object it does not hold is refused whole. The victim needs no test: the event's own early exits leave an object the host does not hold as it is.
            if (request.Change == ScrObjectStateChange.Attack)
            {
                if (_world?.ScriptAttack is null) return "attack needs the AI host";
                if (AttackRefusal(request) is { } why) return why;
                continue;
            }
            if (request.Change == ScrObjectStateChange.MakeFollow)
            {
                if (MakeFollowRefusal(request) is { } why) return why;
                continue;
            }
            // ARC-MAGIC-030 (SC5): give spell mastery acts on the PC and on an NPC of the shown map whose sheet its map data gives; a PC or NPC row of another map, or an object of no loaded
            // row, is not modelled (the original would write it), and any other object type does nothing, as in the original.
            if (request.Change == ScrObjectStateChange.GiveSpellMastery)
            {
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { } masteryRow) return $"give spell mastery of {request.Object.Code} is not modelled (no loaded row)";
                if (masteryRow.Type is not (NpcType or PcType)) continue;
                if (masteryRow.Type == PcType || !StandsHere(request.Object)) return $"give spell mastery of {request.Object.Code} is not modelled (only the PC or an NPC of the shown map)";
                if (AdvancementOf(request.Object) is null) return $"give spell mastery of {request.Object.Code} needs its sheet, which its map data does not give";
                continue;
            }
            if (request.Change == ScrObjectStateChange.CastSpell)
            {
                if (_world?.ScriptCast is null) return "cast spell needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.StopSpell)
            {
                if (_world?.ScriptStopSpell is null) return "stop spell needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.BecomeProne)
            {
                if (_world?.ScriptProne is null) return "become prone needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.StealCoins)
            {
                if (_world?.ScriptSteal is null) return "steal needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealFatigue)
            {
                if (IsPc(request.Object) ? _world?.ScriptHealLife is null : _world?.HealFatigue is null) return "heal fatigue needs the session's life step";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealPoison)
            {
                // VT3: a negative amount raises the level (the level minus the amount, ARC-SCRIPT-1593): the life step is asked with the negative amount.
                if (_world?.ScriptHealLife is null) return "heal poison needs the session's life step";
                continue;
            }
            if (request.Change is ScrObjectStateChange.WalkTo or ScrObjectStateChange.RunTo)
            {
                // ARC-DEV-231: the walk and the run of an NPC of the shown map that the AI host drives; any other target is left as it is (StandsHere), the run's other effects apply.
                var walkName = request.Change == ScrObjectStateChange.WalkTo ? "walk to" : "run to";
                if (_world?.ScriptWalk is null) return $"{walkName} needs the AI host";
                continue;
            }
            // ARC-SCRIPT-1163 (E5-a, NS1–NS3): disband acts through the session's party and needs nothing of the viewer; the reactions need the AI host's facts of an NPC of the shown map; the standpoints are written for an NPC of the shown
            // map (any other object does nothing, as in the original); change art number has no host yet.
            if (request.Change == ScrObjectStateChange.Disband) continue;
            if (request.Change is ScrObjectStateChange.SetReaction or ScrObjectStateChange.AdjustReaction)
            {
                if (_world?.ScriptReaction is null) return "a reaction change needs the AI host";
                continue;
            }
            if (request.Change is ScrObjectStateChange.SetDayStandpoint or ScrObjectStateChange.SetNightStandpoint)
            {
                // The extended actions' teleport map is the catalogue map less 4,999; the session holds maps from 1 (the original stores any value), so a lower one is left unapplied before anything applies.
                if (StandsHere(request.Object) && request.Map is { } catalogueMap && unchecked(catalogueMap - 4999) < 1)
                    return $"set standpoint of {request.Object.Code} names the map {catalogueMap}, which the session cannot keep as a teleport map";
                continue;
            }
            if (request.Change == ScrObjectStateChange.ChangeArtNumber)
            {
                if (ArtPlan(request) is { Refusal: { } artRefusal }) return artRefusal;
                continue;
            }
            // ARC-SCRIPT-049 (HW4): set faction changes an NPC and leaves any other object as it is; an NPC of another map is not kept.
            if (request.Change == ScrObjectStateChange.SetFaction)
            {
                // An object of no loaded row may be an NPC as well: not modelled either.
                if (!IsPc(request.Object) && Row(request.Object) is null or { Type: NpcType } && !OnShownMap(request.Object))
                    return $"set faction of {request.Object.Code} is not modelled (only an NPC of the shown map)";
                if (!IsPc(request.Object) && Row(request.Object) is null)
                    return $"set faction of {request.Object.Code} is not modelled (no loaded row)";
                continue;
            }
            // ARC-SCRIPT-1772 (CQ4): toggle invulnerability writes the object flags (field 0x13), which the session keeps for the hero and a mobile NPC; any other object type is not modelled (its flags are the map data's).
            if (request.Change == ScrObjectStateChange.ToggleInvulnerability)
            {
                if (IsPc(request.Object)) { if (_session.QueryHero() is null) return "toggle invulnerability of the PC needs a hero"; continue; }
                if (Row(request.Object) is not { Type: NpcType }) return $"toggle invulnerability of {request.Object.Code} is not modelled (only the PC or an NPC)";
                continue;
            }
            // ARC-SCRIPT-1772 (CQ5): rename writes the name number (field 0x16), which the session keeps for an NPC (SessionNpcName) and the name readers consult; the PC's name number is not modelled and any other object type's is the map data's.
            if (request.Change == ScrObjectStateChange.Rename)
            {
                if (IsPc(request.Object)) return "rename of the PC is not modelled (the hero's name number is not kept)";
                if (Row(request.Object) is not { Type: NpcType }) return $"rename of {request.Object.Code} is not modelled (only an NPC)";
                continue;
            }
            // ARC-SCRIPT-1164 (E5-b, WO1, WO3, WO4): lock state and the open toggle act on a portal or container of the shown map (any other object type does nothing, as in the original), create item on the PC or an NPC with an
            // inventory list; the item actions (transfer, destroy named, written start, display) are checked below.
            if (request.Change is ScrObjectStateChange.SetLockState or ScrObjectStateChange.ToggleOpenClosed)
            {
                var action = request.Change == ScrObjectStateChange.SetLockState ? "set lock state" : "toggle open or closed";
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { } lockRow) return $"{action} of {request.Object.Code} is not modelled (no loaded row)";
                if (lockRow.Type is not (PortalObjectType or ContainerObjectType)) continue;
                if (request.Object.Map != _shownMap || OpenableOf(request.Object) is null) return $"{action} of {request.Object.Code} needs its lock and art facts, which only a portal or container of the shown map has";
                continue;
            }
            if (request.Change == ScrObjectStateChange.CreateItem)
            {
                if (_world?.Item(request.Value) is not { } made) return $"create item {request.Value}: no item prototype";
                if (made.Kind.Type is SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo) return $"create item {request.Value}: a {made.Kind.Type} is not modelled";
                touched.Add((HolderOf(request.Object), made.Kind.Name));
                // ARC-SCRIPT-2912, ARC-SCRIPT-2910 (TQ19): the new item's get and insert-item scripts run for the hero or the NPC that receives it, which needs the item script host.
                if ((IsPc(request.Object) || Row(request.Object) is { Type: NpcType }) && ItemScripts is null && made.Scripts.Any(script => script.Point is SessionScriptPoint.Get or SessionScriptPoint.InsertItem))
                    return $"create item {request.Value} in {request.Object.Code}: its get or insert-item script needs the item script host";
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { Type: NpcType }) return $"create item in {request.Object.Code} is not modelled (only the PC or an NPC)";
                if (_session.QueryMapInventory(new SessionMapId(StateMap(request.Object)))?.Holders.Any(h => h.Entity == request.Object.Code) != true)
                    return $"create item in {request.Object.Code}: the NPC has no inventory list";
                continue;
            }
            // ARC-SCRIPT-1279 (WO2, WO7): the session's named-item move and destroy say, before anything applies, whether they can (a holder that is no critter or container, or has no such item, does nothing, as in the original).
            if (request.Change is ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed)
            {
                var holders = request.Change == ScrObjectStateChange.TransferItem ? new[] { HolderOf(request.Object), HolderOf(request.Other!.Value) } : new[] { HolderOf(request.Object) };
                // A second action on an item name in a holder an earlier action of the run moved, destroyed or created in is not planned: the earlier step may have changed which item is first.
                if (holders.Any(holder => touched.Contains((holder, request.Value)))) return $"{request.Change} of the item named {request.Value} meets an earlier item action of the run on the same holder and name, which is not modelled";
                foreach (var holder in holders) touched.Add((holder, request.Value));
                var plan = request.Change == ScrObjectStateChange.TransferItem
                    ? _session.QueryNamedItemTransfer(HolderOf(request.Object), HolderOf(request.Other!.Value), request.Value, ItemScripts, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck) : _session.QueryNamedItemDestroy(HolderOf(request.Object), request.Value, ItemScripts);
                if (plan.Refusal is { } why) return why;
                continue;
            }
            // ARC-SCRIPT-1279 (WO6, WO8): the item's row decides: an item row of the loaded maps takes the write, the PC and any other type do nothing, an object with no loaded row cannot be told from an item.
            if (request.Change is ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
            {
                if (!IsPc(request.Object) && ItemTypeOf(request.Object) is null) return $"{request.Change} of {request.Object.Code} is not modelled (no loaded row)";
                continue;
            }
            // ARC-SCRIPT-3929: the PC's kill (the altar tile script 2151) goes through the session's life step, which needs no combat values and no AI host.
            if (request.Change == ScrObjectStateChange.Kill && IsPc(request.Object))
            {
                if (_session.QueryHero() is null) return "kill of pc needs a hero";
                continue;
            }
            var name = request.Change == ScrObjectStateChange.Kill ? "kill" : "toggle state";
            // ARC-SCRIPT-2324 (OT8): a toggle state of a scenery of the shown map flips its off flag (the view reads it as gone); a destroyed or respawning-off scenery is out of the vicinity lists, so only an object named directly can reach here.
            if (request.Change == ScrObjectStateChange.ToggleOff && ShownScenery(request.Object)) continue;
            if (!StandsHere(request.Object))
                return $"{name} of {request.Object.Code} is not modelled (only an NPC of the shown map)";
            if (request.Change == ScrObjectStateChange.Kill && (_world?.Kill is null || _world.CanKill?.Invoke(Here(request.Object)) == false))
                return $"kill of {request.Object.Code} needs its combat values";
        }
        RefusedRequest = null;
        return null;
    }

    // ARC-SCRIPT-3562: the shared applier's creation step over this host's shown map (the use run's and a talk run's), then the sector and generator toggles.
    internal bool ApplyCreationsAndWorldChanges(ScrEffects effects) => ApplyCreations(effects) && ScrEffectApplier.ApplyWorldChanges(_session, effects, _shownMap);

    private bool ApplyCreations(ScrEffects effects) => ApplyCreations(effects.Creations);

    private bool ApplyCreations(IReadOnlyList<ScrCreateRequest> creations)
    {
        if (creations.Count > 0 && _world is not null)
            ScrEffectApplier.AttachCreationData(_session, _world);
        var creationHost = _world is null ? null : new ScrCreationHost(_shownMap, _world, Place, OwnerOf, _created.Add);
        return ScrEffectApplier.ApplyCreations(_session, creations, creationHost);
    }

    // The first create object of the run the viewer or the session cannot apply, named; null when every one can be, so a run is never left
    // half applied by a creation.
    private string? Creatable(ScrEffects effects) => Creatable(effects.Creations);

    private string? Creatable(IReadOnlyList<ScrCreateRequest> creations)
    {
        if (creations.Count == 0) return null;
        if (_world is null || _world.DropMap() is null) return "needs the shown map";
        var critters = creations.Count(request => _world.Item(request.Prototype) is null && _world.Critter?.Invoke(request.Prototype) == true);
        foreach (var request in creations)
        {
            RefusedRequest = request;
            var item = _world.Item(request.Prototype);
            // ARC-DEV-371: a critter prototype (a file that reads as an NPC's) is created as a critter; any other type stays refused.
            if (item is null && _world.Critter?.Invoke(request.Prototype) != true) return $"{request.Prototype}: no item prototype and no critter prototype";
            if (!OnShownMap(request.Near) || Place(request.Near) is not { } near) return $"{request.Prototype}: {request.Near.Code} has no place on the shown map";
            var refusal = item is null
                ? _session.QueryCreateCritterRefusal(request.Prototype + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), near, critters)
                : _session.QueryCreateGroundItemRefusal(item.Kind, new SessionMapId(_shownMap), near, creations.Count - critters);
            if (refusal is { } refused) return $"{request.Prototype}: the session would refuse it ({refused})";
        }
        RefusedRequest = null;
        return null;
    }

    // The walk's owner beside the object a creation names (PG2): the PC and its companions are the PC's side, another NPC an NPC, any other
    // object an object.
    private DropOwner OwnerOf(ScrObjectRef near)
    {
        if (IsPc(near) || FollowsPc(near)) return DropOwner.PcSide;
        return Row(near) is { Type: 15 or 16 } ? DropOwner.Npc : DropOwner.Object;
    }

    /// <summary>ARC-SCRIPT-2198: the first reason the dialog host cannot apply the state requests of a talk run through this host, or null. A talk run holds disband (22) and create item (66) of the shown map's objects (the same plan as a use run's:
    /// the party, the item prototype and the holder's list), and the slots of other objects its change script (99) and call-ex callees wrote (<see cref="CanWriteObjectSlot"/>). ARC-SCRIPT-2440: and one transform of a placed NPC (40,
    /// <see cref="TransformRefusal"/>); any other transform is refused whole.</summary>
    internal string? TalkStateRefusal(ScrEffects effects)
    {
        RefusedRequest = null;
        var transforms = effects.ObjectStates.Where(request => request.Change == ScrObjectStateChange.Transform).ToArray();
        if (transforms.Length > 1) { RefusedRequest = transforms[1]; return "a second transform in one run is not modelled"; }
        foreach (var request in transforms)
            if (TransformRefusal(request) is { } refusal) { RefusedRequest = request; return refusal; }
        // ARC-SCRIPT-3565: the trap object destroy of a talk run is planned as a use run's is.
        if (TrapDestroyRefusal(effects) is { } refusedTrap) return refusedTrap;
        // ARC-SCRIPT-3565: use item with skill of a talk run is planned as a use run's is.
        if (SkillUseRefusal(effects.SkillUses) is { } refusedSkill) return refusedSkill;
        // ARC-SCRIPT-3526: add effect and remove effect of a talk run are planned as a use run's are.
        if (EffectChangeRefusal(effects.EffectChanges) is { } refusedEffect) return refusedEffect;
        foreach (var write in effects.SlotWrites)
            if (!CanWriteObjectSlot(write)) { RefusedRequest = write; return $"the slot of point {write.Point} of {write.Attachee?.Code} cannot be stored (no loaded element on the shown map)"; }
        // ARC-SCRIPT-3562: create object and the sector toggle of a talk run are planned as a use run's are.
        if (Creatable(effects) is { } refusedCreation) return $"create object {refusedCreation}";
        // ARC-SCRIPT-3563: every other request of the run is planned by the use run's own plan (the damage, heal, attack and cast kinds and give spell mastery the dialog host plans itself).
        var planned = effects.ObjectStates.Where(request => request.Change != ScrObjectStateChange.Transform && !TalkHostPlans(request.Change)).ToArray();
        return planned.Length == 0 && effects.WorldChanges.Count == 0 ? null : ObjectStateRefusal(effects.WorldChanges, planned);
    }

    /// <summary>
    /// ARC-SCRIPT-2440, ARC-SCRIPT-2506 (ledger TI5, TI5b, exe read 2026-11-17, F1–F12): why a transform (40) of <paramref name="request"/>'s object into critter prototype <see cref="ScrObjectStateRequest.Value"/> cannot be applied here, or null.
    /// Modelled: an NPC of the shown map, placed or (ARC-SCRIPT-3941) created, not already destroyed, becomes a created critter of the prototype's file (the script's number + 20, F1) on its tile in the session; it starts from its prototype alone (F2; its inventory
    /// is the host's restock of a created critter, F4) and carries the old NPC's hit-point and fatigue percentages (F2, F3: <see cref="TransformDamage"/>, through <see cref="AreaScriptWorld.CarryVitals"/> when either is below 100); the old NPC's destroy
    /// script (point 2) runs first and a refusal of it keeps the old NPC while the made critter stands (F6); then the old NPC is destroyed as a script destroy does (the map change, its invulnerable items dropped on its tile, F4), a follower of the PC
    /// leaves the party and an NPC's leader and followers are unlinked (F5). The old art's rotation goes to the made critter as its recorded place (ARC-SCRIPT-2519, <see cref="AreaScriptWorld.NpcFacing"/>). The AI focus, enemy list, combat entries and items left in the destroyed holder need no code (ledger TI5c: the original leaves the handle in place and its readers refuse a destroyed object, as ours do).
    /// </summary>
    internal string? TransformRefusal(ScrObjectStateRequest request)
    {
        var obj = request.Object;
        string Not(string why) => $"transform of {obj.Code} into prototype {request.Value} is not modelled ({why})";
        if (ScrTransformedObject.Is(obj)) return Not("the object a transform made");
        // ARC-SCRIPT-3915: the old object's destroy script runs inside its transform; a transform of it there would create critters and run that script again without end.
        if (_inTransform.Contains(obj)) return Not("it is being transformed already: its destroy script transforms it again");
        // ARC-SCRIPT-3942: the item whose use script runs transforms into an item (installed: 1198).
        if (TransformsItemInUse(obj)) return ItemTransformRefusal(request) is { } itemWhy ? Not(itemWhy) : null;
        if (IsPc(obj) || obj.Map != _shownMap || CarriedFromAway(obj) || Row(obj) is not { Type: NpcType }) return Not("only an NPC of the shown map");
        if (AlreadyDestroyed(obj)) return Not("the NPC is destroyed already");
        if (DestroyPointRefusal(obj) is { } scriptWhy) return Not(scriptWhy);
        if (_world?.Critter is not { } critter || !critter(request.Value)) return Not("no critter prototype the session can create");
        if (Place(obj) is not { } cell) return Not("it has no tile");
        if (_world.Vitals?.Invoke(obj.Code) is not { } vitals) return Not("its hit points and fatigue are unknown: the shares cannot be carried");
        if (vitals.MaxHitPoints <= 0 || vitals.MaxFatigue <= 0) return Not("a maximum of 0: the original divides by it without a guard (0x4AB400)");
        if (TransformPercents(vitals) is not (100, 100) && _world.CarryVitals is null) return Not("its hit points or fatigue are below full and the viewer's life cannot carry the shares");
        if (TransformDestroyRefusal(obj, cell) is { } dropWhy) return Not($"the session would refuse the destroy's drops ({dropWhy})");
        if (_session.QueryCreateObjectRefusal(SessionCreatedKind.Critter, request.Value + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), cell) is { } why) return Not($"the session would refuse it ({why})");
        return null;
    }

    // ARC-SCRIPT-3942: whether the object is the item whose use script runs now.
    private bool TransformsItemInUse(ScrObjectRef obj) => _usedItem is { } used && used.Equals(obj);

    // ARC-SCRIPT-3942 (ledger TZ58-TZ60; 0x447220 case 0x28, 0x43CCA0, 0x4617F0): why the item in use cannot become an item of the prototype, or null. Modelled: the hero's own
    // undamaged generic item into a generic item prototype with no get or insert-item script (installed: 1198, 15087 into 15088).
    private string? ItemTransformRefusal(ScrObjectStateRequest request)
    {
        var obj = request.Object;
        if (_itemUser is not null) return "only an item the hero uses";
        if (_world?.Item(request.Value) is not { } made) return "no item prototype the session can create";
        if (made.Scripts.Any(script => script.Point is SessionScriptPoint.Get or SessionScriptPoint.InsertItem)) return "the new item has a get or insert-item script";
        // The original gives the new item the old one's hit-point percentage (0x4AB400); the share of a damaged item is not carried here.
        if (Row(obj) is { } row && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields is { } fields && SessionItemConditions.FromCombatFields(fields) is { } baseline
            && _session.QueryItemCondition(obj.Code, baseline) is { Damage: > 0 })
            return "the item is damaged: its hit-point share is not carried to the new item";
        return _session.ItemTransformRefusal(obj.Code, made.Kind, ItemScripts) is { } why ? $"the session would refuse it ({why})" : null;
    }

    // ARC-SCRIPT-3942 (ledger TZ58, TZ59): the old item leaves the hero's list and is destroyed (its remove-item script runs), then the new item is inserted as any created one
    // (0x4617F0: get and insert-item scripts, weight, the first free grid place; refused, it lies on the hero's tile). ItemTransformRefusal planned it. Returns the made item.
    private ScrObjectRef? ApplyItemTransform(ScrObjectStateRequest request)
    {
        var removed = _session.DestroyTransformedItem(_session.Version, request.Object.Code, ItemScripts);
        if (removed.Disposition == GameSessionDisposition.Rejected) return null;
        _removalMessages.AddRange(removed.Messages);
        if (GiveHeroPrototypeItem(request.Value, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck) is not { Disposition: not GameSessionDisposition.Rejected, Item: { } item } made) return null;
        LastCreatedItem = made;
        _removalMessages.AddRange(made.Messages);
        return new ScrObjectRef(_shownMap, item);
    }

    // ARC-SCRIPT-3941: whether the object is a critter the session created and still holds.
    private bool CreatedCritter(ScrObjectRef obj) => _session.QueryCreatedObject(obj.Code) is { Kind: SessionCreatedKind.Critter };

    // ARC-SCRIPT-3941: the destroy of a created critter (0x43CCA0): the session removes it, dropping its invulnerable items on its cell and unlinking it; the hosts then end its goal and spell runs (0x423FF0, 0x459740). False: refused, nothing done.
    private bool RemoveCreatedCritter(ScrObjectRef critter, CellCoord? cell)
    {
        var removed = _session.DestroyCreatedObject(_session.Version, critter.Code, cell, ItemScripts);
        if (removed.Disposition == GameSessionDisposition.Rejected) return false;
        _removalMessages.AddRange(removed.Messages);
        _world?.ObjectDestroyed?.Invoke(critter);
        return true;
    }

    // ARC-SCRIPT-3959 (ledger TZ64): what the object destroy (0x43CCA0) ends of a destroyed placed NPC: every goal run it owns (0x423FF0; the session's destroy ended them already, the map change of an NPC with no cell
    // did not) and, through the hosts, its spell runs (0x459740) and the overlays under its cast id, as for a created critter.
    private void NpcDestroyed(ScrObjectRef npc)
    {
        _session.EndGoalsOfDestroyed(npc.Code);
        _world?.ObjectDestroyed?.Invoke(npc);
    }

    // ARC-SCRIPT-3941: why the session would refuse the destroy of the old object of a transform: a map NPC is destroyed by a map change, a created critter by its removal.
    private GameSessionFailure? TransformDestroyRefusal(ScrObjectRef old, CellCoord cell) => _session.QueryCreatedObject(old.Code) is not null
        ? _session.DestroyCreatedObjectRefusal(old.Code, cell, ItemScripts)
        : _session.DestroyMapNpcRefusal(new SessionMapId(old.Map), old.Code, cell, ItemScripts);

    // ARC-SCRIPT-2506 (F2): the hit-point and fatigue percentages of the old NPC, current × 100 / maximum truncated (0x4AB400, 0x4AB430), each capped at 100 (a higher one carries no damage).
    private static (int HitPoints, int Fatigue) TransformPercents(AreaScriptVitals vitals) =>
        ((int)Math.Min(100, vitals.HitPoints * 100L / vitals.MaxHitPoints), (int)Math.Min(100, vitals.Fatigue * 100L / vitals.MaxFatigue));

    /// <summary>
    /// ARC-SCRIPT-2506 (ledger TI5, F3, 0x43D530): the damage a transform sets on the new critter so it holds the old one's percentages: <c>(100 - percent) * maximum / 100</c> for hit points, at most maximum - 1 (the new critter never starts dead), and for fatigue the
    /// same without that clamp (a fatigue share can leave the new critter out cold). A percentage of 100 or more carries no damage (a negative damage is not stored).
    /// </summary>
    public static (int HitPoints, int Fatigue) TransformDamage(int hitPointPercent, int maxHitPoints, int fatiguePercent, int maxFatigue) =>
        ((int)Math.Clamp((100L - hitPointPercent) * maxHitPoints / 100, 0, Math.Max(0, maxHitPoints - 1)),
         (int)Math.Clamp((100L - fatiguePercent) * maxFatigue / 100, 0, Arcanum.Simulation.Combat.LifeLimits.MaxAmount));

    /// <summary>ARC-SCRIPT-2440 (ledger TI5): the critter the last <see cref="ApplyTransform"/> made (test and smoke seam; null before any).</summary>
    public SessionCreatedObject? LastTransformed { get; private set; }

    /// <summary>
    /// ARC-SCRIPT-2440, ARC-SCRIPT-2506 (ledger TI5; <see cref="TransformRefusal"/> planned it): the transform of a placed NPC, in the original's order: the new critter of the prototype's file is created on the old one's tile (a failure ends the action, nothing
    /// else happens) and told to the host (<see cref="AreaScriptWorld.CritterMade"/>), it takes the old NPC's percentages, the old NPC's destroy script runs (a refusal keeps the old NPC and the made critter stands, F6), then the old NPC is destroyed (its leader
    /// links and, for a follower of the PC, its place in the party go; the invulnerable items drop on its tile). Returns the made object, or null when something refused: the made critter then goes again, so a refusal never leaves two of them.
    /// </summary>
    internal ScrObjectRef? ApplyTransform(ScrObjectStateRequest request, bool keepRemovalLines = false)
    {
        LastTransformed = null;
        var old = request.Object;
        if (TransformsItemInUse(old)) return ApplyItemTransform(request);
        var cell = Place(old)!.Value;
        // The plan's vitals may have moved since (an earlier request of the run): read again, refuse on any that cannot carry.
        if (_world?.Vitals?.Invoke(old.Code) is not { MaxHitPoints: > 0, MaxFatigue: > 0 } oldVitals) return null;
        var percents = TransformPercents(oldVitals);
        var made = _session.CreateObject(_session.Version, SessionCreatedKind.Critter, request.Value + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), cell);
        if (made.Object is not { } critter) return null;
        LastTransformed = critter;
        _world.CritterMade?.Invoke(critter.Entity);
        // ARC-SCRIPT-2519 (TI5c, F2, 0x502880 and 0x502930): the made critter takes the old object's art rotation, read now while the old NPC stands. Steamwoven keeps a critter's facing as its recorded place (npc.pos: the AI host
        // stands a created critter there when it hosts it and a save keeps it), written once nothing can take the critter away again. A follower of the PC has no mover facing of its own in the AI host (its body is the companion's): not carried.
        var facing = FollowsPc(old) ? null : _world.NpcFacing?.Invoke(old.Code);
        void CarryFacing() { if (facing is { } turned) _session.RecordNpcPlace(_session.Version, new SessionMapId(_shownMap), critter.Entity, cell, turned); }
        // The old NPC stays on any refusal below: the made critter goes again (the host's sync of it is the viewer's own, as for any created critter that is destroyed).
        ScrObjectRef? Undo()
        {
            _session.DestroyCreatedObject(_session.Version, critter.Entity, scripts: ItemScripts);
            LastTransformed = null;
            return null;
        }
        // The earlier requests and the creation may have used the session's budgets since the plan: asked again before anything else applies.
        if (TransformDestroyRefusal(old, cell) is not null) return Undo();
        if (percents is not (100, 100) && _world.CarryVitals?.Invoke(critter.Entity, percents.HitPoints, percents.Fatigue) != true) return Undo();
        // F6: the old object's destroy script runs first; a return of 0 keeps it (the creation stands either way), a run that could not apply leaves everything as it was.
        if (Slot(old, ScrPoint.Destroy) is { Script: > 0 })
        {
            AreaScriptedUse ran;
            _inTransform.Add(old);
            try { ran = RunDestroyPoint(old.Code, _lastRules ?? _session.Rules.Scripts); }
            finally { _inTransform.Remove(old); }
            if (!AnswerStands(ran)) return Undo();   // ARC-SCRIPT-4378: a run refused after a line applied is not undone: its own answer stands
            if (DyingStops(ran)) { CarryFacing(); return new ScrObjectRef(_shownMap, critter.Entity); }
        }
        // F5: a follower of the PC leaves the party (the same forced leave as a disband, NS1); an NPC's leader and followers are unlinked by the session's destroy.
        if (FollowsPc(old))
        {
            var left = _session.LeaveParty(_session.Version, old.Code, new PartyLeave(Force: true));
            if (left.Disposition == GameSessionDisposition.Rejected && left.Failure != GameSessionFailure.InvalidCompanion) return Undo();
        }
        // ARC-SCRIPT-2880: the lines the removal scripts of the dropped items print join a run of this host (ARC-SCRIPT-3915); the talk host has no run to join them to (it shows none of a transform's).
        var removalMark = _removalMessages.Count;
        var refusedDestroy = CreatedCritter(old) ? !RemoveCreatedCritter(old, cell)
            : NotedRemoval(_session.DestroyMapNpc(_session.Version, new SessionMapId(old.Map), old.Code, cell, leaveLeaders: true, scripts: ItemScripts)).Disposition == GameSessionDisposition.Rejected;
        if (!keepRemovalLines) _removalMessages.RemoveRange(removalMark, _removalMessages.Count - removalMark);
        if (refusedDestroy) return Undo();
        // A removed created critter told the hosts itself (RemoveCreatedCritter).
        if (SessionCreatedObject.KindOf(old.Code) != SessionCreatedKind.Critter) NpcDestroyed(old);
        CarryFacing();
        return new ScrObjectRef(_shownMap, critter.Entity);
    }

    // ARC-SCRIPT-3563: the kinds the dialog host plans and applies itself (damage, heal, attack and cast through the use host's AI path with its own checks, give spell mastery by the speaker's advancement); a transform has its own plan and step.
    private static bool TalkHostPlans(ScrObjectStateChange change) => change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable or ScrObjectStateChange.HealHitPoints
        or ScrObjectStateChange.Attack or ScrObjectStateChange.CastSpell or ScrObjectStateChange.GiveSpellMastery;

    /// <summary>ARC-SCRIPT-2198: whether <see cref="WriteObjectSlot(ScrWriteback)"/> can store the slot (an object of the shown map with the loaded element at a point kept as map changes), a pure lookup.</summary>
    internal bool CanWriteObjectSlot(ScrWriteback writeback) => writeback is { Source: ScrSource.Object, Attachee: { } attachee }
        && (IsPrototypeItem(attachee) ? KeptAsMapChanges(writeback.Point) : Row(attachee) is { } row && KeepsSlot(row, writeback.Point) && WriteBaseline(row, attachee.Code, writeback.Point) is not null);

    /// <summary>ARC-SCRIPT-2198: stores the slot of another object a talk run wrote (change script, a call-ex callee's result) as map changes, as a use run does.</summary>
    internal bool WriteObjectSlot(ScrWriteback writeback) => CanWriteObjectSlot(writeback) && WriteObjectSlot(writeback, writeback.Attachee!.Value);

    /// <summary>ARC-WORLD-2382: whether <see cref="WriteUseSlot"/> can store the run's slot (a use slot of an object of the shown map that has the loaded element), a pure lookup the talk host asks before anything applies.</summary>
    internal bool CanWriteUseSlot(ScrWriteback writeback) => writeback is { Source: ScrSource.Object, Point: ScrPoint.Use, Attachee: { } attachee }
        && Row(attachee) is { } row && LoadedOrPlaced(row, attachee.Code, ScrPoint.Use) is not null;

    /// <summary>ARC-WORLD-2382 (point 1, 0x447282): the use-slot write a deferred call's dialog action makes (the speaker's local flags and counters), as map changes of the shown map's object, as a tile run's writes are.</summary>
    internal bool WriteUseSlot(ScrWriteback writeback) => CanWriteUseSlot(writeback) && WriteObjectSlot(writeback, writeback.Attachee!.Value);

    private bool WriteObjectSlot(ScrWriteback writeback, ScrObjectRef attachee) =>
        writeback.Attachee == attachee && IsPrototypeItem(attachee) ? WritePrototypeItemSlot(writeback, attachee)
        // ARC-SCRIPT-3717: a map item's wield-on slot the session already keeps takes the write there.
        : writeback.Attachee == attachee && writeback.Source == ScrSource.Object && Row(attachee) is { } row && IsMapItemWieldSlot(row, writeback.Point) && _session.QueryItemScriptSlot(attachee.Code, writeback.Point) is not null
            ? _session.StoreItemScriptSlot(_session.Version, new(attachee.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected
        : writeback.Attachee == attachee && ObjectSlotEdits(writeback) is { } edits && _session.ApplyChanges(_session.Version, null, edits).Disposition != GameSessionDisposition.Rejected;

    // ARC-SCRIPT-1594 (VT8): the slot a run left on a made or kit item is the session's (the item owns no row, so no map change keeps it); an item the run destroyed keeps none.
    private bool WritePrototypeItemSlot(ScrWriteback writeback, ScrObjectRef item) =>
        !KeptAsMapChanges(writeback.Point) ? false
        : _session.IsItemDestroyed(item.Code) ? true
        : _session.StoreItemScriptSlot(_session.Version, new(item.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected;

    // The map changes that keep a slot write of an object: the loaded element's three parts, each cleared where it is back at its loaded value (ARC-DEV-096: where the object's record sits, which may be another map than the attachee's). Null for a write the
    // host does not keep (no row, a point outside the kept ones, no loaded element).
    private MapChangeEdit[]? ObjectSlotEdits(ScrWriteback writeback)
    {
        if (writeback.Source != ScrSource.Object || writeback.Attachee is not { } attachee
            || Row(attachee) is not { } row || !KeepsSlot(row, writeback.Point) || WriteBaseline(row, attachee.Code, writeback.Point) is not { } loaded) return null;
        return SlotEdits(attachee, writeback.Point, writeback.Slot, loaded);
    }

    private MapChangeEdit[] SlotEdits(ScrObjectRef attachee, int point, ScrSlot slot, ScrSlot loaded)
    {
        var map = new SessionMapId(StateMap(attachee));
        MapChangeEdit Edit(string property, long value, long baseline)
        {
            var key = MapChangeKey.ForEntity(attachee.Code, property);
            return value == baseline ? new(_session.QueryObjectRecordMap(key) ?? map, key, null) : new(map, key, value);
        }
        return
        [
            Edit(SlotProperty(point, ScriptPart), slot.Script, loaded.Script),
            Edit(SlotProperty(point, LocalFlagsPart), slot.LocalFlags, loaded.LocalFlags),
            Edit(SlotProperty(point, CountersPart), slot.Counters, loaded.Counters),
        ];
    }

    /// <summary>
    /// ARC-SCRIPT-2432 (IV40): the map changes of a change script (99) of a critter of the shown map, for the session's item set, which applies them in its own revision: the same edits a use run writes (<see cref="WriteObjectSlot"/>); null for any
    /// other object (a scenery, a container, an item, the hero) (a critter with no loaded element at the point gets it made, ARC-SCRIPT-3626).
    /// </summary>
    public IReadOnlyList<MapChangeEdit>? PlanCritterSlot(ScrWriteback writeback) =>
        writeback.Attachee is { } attachee && Row(attachee) is { Type: NpcType } ? ObjectSlotEdits(writeback) : null;

    /// <summary>ARC-SCRIPT-2432 (IV40): whether the object is a critter the host holds a row for (its attachment slots are kept as map changes, <see cref="Slot"/>).</summary>
    public bool IsCritterRow(ScrObjectRef obj) => Row(obj) is { Type: NpcType };

    private bool WritePlacedSlot(ScrWriteback writeback, MapPlacedScript placed, ScrSource source)
    {
        if (writeback.Source != source || writeback.Attachee is not null || writeback.Point != ScrPoint.Use) return false;
        var map = new SessionMapId(_shownMap);
        MapChangeEdit Edit(string part, long value, long baseline) =>
            new(map, MapChangeKey.ForSector(placed.Sector.Id, PlacedProperty(placed, part)), value == baseline ? null : value);
        var result = _session.ApplyChanges(_session.Version, null,
        [
            Edit(PlacedScriptPart, writeback.Slot.Script, placed.Script),
            Edit(PlacedLocalFlagsPart, writeback.Slot.LocalFlags, placed.LocalFlags),
            Edit(PlacedCountersPart, writeback.Slot.Counters, placed.Counters),
        ]);
        return result.Disposition != GameSessionDisposition.Rejected;
    }
}
