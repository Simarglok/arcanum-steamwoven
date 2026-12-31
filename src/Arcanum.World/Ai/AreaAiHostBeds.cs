using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-1162 (E3-d, slice 2, ledger SWB16–SWB21): the beds of the shown map as the AI host sees them: the placed beds (scenery of art sub-type 0x16, with the world cell each stands on) and who lies in them
/// (<see cref="AreaBedOccupancy"/>, the one the hero's rest uses too, so a bed an NPC sleeps in refuses the hero with message 10).
/// </summary>
/// <param name="Occupancy">Who lies in each bed.</param>
/// <param name="Placed">The beds of the shown map, each with the world cell it stands on; read at each question.</param>
public sealed record AreaAiBeds(AreaBedOccupancy Occupancy, Func<IReadOnlyList<(AreaObjectKey Key, CellCoord Cell)>> Placed);

public sealed partial class AreaAiHost
{
    // The original's NPC flag 0x200 (the "arrived at its standpoint" latch, SWB21): set once by the standpoint step's near branch, cleared by its far branch and by the unseat. ARC-AI-1314: it is the NPC's session state
    // (<see cref="SessionNpcRouteState"/>, saved with the object) over the map row's own bit, so a rebuilt host and a loaded game find an NPC at its standpoint with the latch set and do not look for a bed again.
    // A sleeper the session's saved critter flag keeps is seated again by <see cref="RecoverSeat"/>, in the bed its saved bed field names (ARC-WORLD-1525).
    private const uint StandpointLatchFlag = 0x200;

    private static bool LatchData(AreaNpcRoute route) => (route.NpcFlags & StandpointLatchFlag) != 0;

    private bool LatchOf(string npc) => _session.QueryStandpointLatch(npc) ?? (RouteOf(npc) is { } route && LatchData(route));

    // False when the write was refused (the latch is then as it was).
    private bool WriteLatch(string npc, bool on)
    {
        if (RouteOf(npc) is not { } route) return false;
        if (LatchOf(npc) == on) return true;
        return _session.WriteRouteStep(_session.Version, npc, new SessionMapId(_scene.RuntimeMap), latch: on, dataLatch: LatchData(route)).Failure == GameSessionFailure.None;
    }

    /// <summary>The NPCs of this host whose standpoint latch (the original's NPC flag 0x200) is set.</summary>
    public IReadOnlySet<string> Arrived => Bodies.Where(LatchOf).ToHashSet(StringComparer.Ordinal);

    // ARC-WORLD-1525 (VBG14): the original saves the occupant in the bed's field 0x46; here the sleeper's session field names the bed (SessionNpcBed), by the bed's sector and ordinal. A bed of the mobile list or out of the code's range has no code
    // and is not saved: the re-seat takes the bed of the nearer standpoint then, as for an older save. A refused write leaves the record as it was (the fallback covers it).
    private static long? BedCode(AreaObjectKey bed) =>
        bed.Kind == AreaSourceKind.Static && bed.Sector is { } sector ? SessionNpcBed.Code(sector, bed.SourceIndex) : null;

    private void WriteBedRecord(string npc, AreaObjectKey? bed) =>
        _session.WriteNpcBed(_session.Version, npc, new SessionMapId(_scene.RuntimeMap), bed is { } placed ? BedCode(placed) : null);

    // What the bed part of a route step did (a short text for the NPC's trace), or null when the step has none.
    private string? BedStep(string npc, NpcRouteStep step, AreaNpcRoute? route)
    {
        if (_scene.Beds is not { } beds || route is null) return null;
        ReconcileBeds(beds);
        if (step is { Outcome: NpcRouteOutcome.AtStandpoint, Standpoint: { } stand }) return SeatAtStandpoint(npc, beds, stand);
        if (step.Outcome != NpcRouteOutcome.Sleeping) return null;
        var recovered = RecoverSeat(npc, beds, route);
        return step.Reseat ? (recovered is null ? "" : recovered + ", ") + Reseat(npc, beds, route) : recovered;
    }

    // The bed on a tile: the finder (0x4AD140) tests neither the hour nor the NPC. The first bed of the shown map's list stands for "the" bed there.
    [OriginalFunction(0x4AD140, OriginalFunctionScope.Partial)]
    private static AreaObjectKey? BedAt(AreaAiBeds beds, RouteLocation tile)
    {
        foreach (var (key, cell) in beds.Placed()) if (cell.X >= 0 && cell.Y >= 0 && (uint)cell.X == tile.X && (uint)cell.Y == tile.Y) return key;
        return null;
    }

    // SWB21, the standpoint step's near branch: the NPC sets its flag 0x200 once (it is clear), looks for a bed on the standpoint tile and seats itself (0x45F2D0); the answer of the seat is not read, so
    // an NPC whose bed is taken keeps the flag, stands there and is not tried again until it leaves its radius.
    private string? SeatAtStandpoint(string npc, AreaAiBeds beds, RouteLocation stand)
    {
        if (LatchOf(npc)) return null;
        if (!WriteLatch(npc, true)) return "latch write refused";
        if (BedAt(beds, stand) is not { } bed) return "no bed on the standpoint";
        if (!beds.Occupancy.Seat(bed, npc)) return $"bed taken by {beds.Occupancy.Occupant(bed)}";
        if (!WriteSleeping(npc, true))
        {
            beds.Occupancy.Unseat(bed, npc);
            return "sleeping flag refused";
        }
        WriteBedRecord(npc, bed);
        return "seated" + NudgeOffBed(npc, beds, bed);
    }

    // SWB15, SWB16: the sleeper's flags, both session writes over the data's: the sleeping critter flag 0x1000 and the object flag 0x100 (not drawn: the bed's occupied frame shows it). A write that gives back the data's
    // value leaves no change behind. The two are one change here: either both are written or neither.
    private bool WriteSleeping(string npc, bool on)
    {
        var data = Fields(npc);
        var sleeping = data?.Critter is { } critter && (critter.Flags & SleepingFlag) != 0;
        var hidden = data is { } fields && (fields.Object.Flags & DontDraw) != 0;
        var before = Sleeping(npc);
        if (_session.WriteObjectFlag(_session.Version, npc, SessionObjectFlagField.Critter, unchecked((int)SleepingFlag), on, sleeping).Failure != GameSessionFailure.None) return false;
        if (_session.WriteObjectFlag(_session.Version, npc, SessionObjectFlagField.Object, unchecked((int)DontDraw), on, hidden).Failure == GameSessionFailure.None) return true;
        // The second write failed: the first goes back to what the flag said before (not simply the opposite).
        _session.WriteObjectFlag(_session.Version, npc, SessionObjectFlagField.Critter, unchecked((int)SleepingFlag), before, sleeping);
        return false;
    }

    // SWB15 (0x43E770 at the end of 0x45F2D0): a sleeper on the bed's own tile is moved to the neighbour tile in direction 4 (x + 1, y + 1) when that tile exists, with no animation and no offset.
    // Nothing else is tested (the tile may be blocked), as in the original; the move notifies like any placement.
    private string NudgeOffBed(string npc, AreaAiBeds beds, AreaObjectKey bed)
    {
        if (Tile(npc) is not { } at || !beds.Placed().Any(p => p.Key == bed && p.Cell == at)) return "";
        var to = Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(at, NeighborDirection.XPlusYPlus);
        // Like every placement here the target must be a tile the shown map holds and the hero is not on (the original tests nothing but that the tile exists).
        if (!PlaceHeld(to)) return ", no tile to move to";
        // ARC-SCRIPT-4225: a companion body that was disbanded is moved off the bed as any sleeper.
        if (MoveRefusal(npc) is not null || !Stand(npc, to)) return "";
        return $", moved {at.X},{at.Y} -> {to.X},{to.Y}";
    }

    // A sleeper whose critter flag the session saved (a load) but whose bed holds nobody (the occupancy is not saved): ARC-WORLD-1525 (VBG14) the bed the session saved for it takes it again, the exact bed the original's occupant field names;
    // a save with no such record (an older one, a bed of the mobile list) or a saved bed that is gone, taken or not at one of the NPC's standpoints falls back to the bed of its nearer standpoint (a sleeper lay in the bed it stood at; here the place says which).
    private string? RecoverSeat(string npc, AreaAiBeds beds, AreaNpcRoute route) =>
        RecoverSavedBed(npc, beds, route) ?? RecoverNearestBed(npc, beds, route);

    private bool NeedsSeat(string npc, AreaAiBeds beds) =>
        beds.Occupancy.BedOf(npc) is null && (_session.QueryObjectFlags(npc).CritterSet & unchecked((int)SleepingFlag)) != 0;

    // The exact bed of the saved field; a bed that stands on neither standpoint (a stale field of an NPC that was moved, say) is not taken.
    private string? RecoverSavedBed(string npc, AreaAiBeds beds, AreaNpcRoute route)
    {
        if (!NeedsSeat(npc, beds) || _session.QueryNpcBed(npc) is not { } saved) return null;
        foreach (var (key, cell) in beds.Placed())
        {
            if (BedCode(key) != saved) continue;
            var atStandpoint = new[] { route.StandpointNight, route.StandpointDay }.Any(stand => cell.X >= 0 && cell.Y >= 0 && (uint)cell.X == stand.X && (uint)cell.Y == stand.Y);
            if (!atStandpoint || beds.Occupancy.Occupant(key) is not null || !beds.Occupancy.Seat(key, npc)) return null;
            // A save of slice 2 kept the sleeping flag only: the don't-draw flag is written again with it.
            WriteSleeping(npc, true);
            return "seated again in its saved bed";
        }
        return null;
    }

    private string? RecoverNearestBed(string npc, AreaAiBeds beds, AreaNpcRoute route)
    {
        if (!NeedsSeat(npc, beds)) return null;
        foreach (var stand in NearestFirst(npc, route))
            if (BedAt(beds, new(stand.X, stand.Y)) is { } bed && beds.Occupancy.Occupant(bed) is null && beds.Occupancy.Seat(bed, npc))
            {
                // A save of slice 2 kept the sleeping flag only: the don't-draw flag is written again with it.
                WriteSleeping(npc, true);
                WriteBedRecord(npc, bed);
                return "seated again";
            }
        return null;
    }

    // The two standpoints, the one nearer the NPC's tile first (a sleeper lay in the bed it stood at; the original's saved occupant says which, here the place does).
    private AreaRouteLocation[] NearestFirst(string npc, AreaNpcRoute route)
    {
        if (Tile(npc) is not { } at) return [route.StandpointNight, route.StandpointDay];
        long Distance(AreaRouteLocation stand) => Math.Max(Math.Abs((long)at.X - stand.X), Math.Abs((long)at.Y - stand.Y));
        return Distance(route.StandpointDay) < Distance(route.StandpointNight) ? [route.StandpointDay, route.StandpointNight] : [route.StandpointNight, route.StandpointDay];
    }

    // The occupancy is shared and not saved, the session's sleeping flags and bed fields are: the first bed question of a host settles them, so a load into another state, a bed taken by the hero or two sleepers of one tile cannot leave the two
    // disagreeing. An NPC of this host that holds a bed without sleeping (a load before the night) or is dead or gone is taken out; then every NPC the session saved asleep is seated again, all of them before any step seats a new one.
    private bool _bedsReconciled;

    private void ReconcileBeds(AreaAiBeds beds)
    {
        if (_bedsReconciled) return;
        _bedsReconciled = true;
        // ARC-SCRIPT-4225: a companion body sleeps in the beds too (the standpoint step seats a disbanded one).
        foreach (var npc in Bodies.ToArray())
            if (beds.Occupancy.BedOf(npc) is { } bed && (!Sleeping(npc) || Gone(npc) || DeadCritter(npc))) Unseat(npc, beds, bed);
        // The saved beds first, so no sleeper's fallback takes another sleeper's exact bed (ARC-WORLD-1525).
        foreach (var npc in Bodies.ToArray())
            if (RouteOf(npc) is { } route) RecoverSavedBed(npc, beds, route);
        foreach (var npc in Bodies.ToArray())
            if (RouteOf(npc) is { } route) RecoverNearestBed(npc, beds, route);
    }

    // A killed NPC leaves its bed at once (the original's handling of a dead occupant is not read: a project choice, so the bed does not refuse the hero for ever).
    private void ReleaseBed(string npc)
    {
        if (_scene.Beds is { } beds && beds.Occupancy.BedOf(npc) is { } bed) Unseat(npc, beds, bed);
    }

    /// <summary>The NPC lying in <paramref name="bed"/>, left where it lies; null for an empty bed, any other object and the bed the hero rests in.</summary>
    public string? SleeperIn(AreaObjectKey bed)
    {
        if (_scene.Beds is not { } beds) return null;
        // As at a blow on a bed: the first question settles the shared occupancy with the saved sleepers.
        ReconcileBeds(beds);
        return beds.Occupancy.Occupant(bed) is { } occupant && occupant != Pc ? occupant : null;
    }

    // The attack event of a blow that does not fly comes before the check and the damage (0x4B3170), and its turn of an idle victim to the attacker is finished by the interrupt of the fall or the death (0x42C650), so a critter that
    // one blow fells lies facing its attacker. The event itself is handled after the strike here, when the felled one turns no more; the backstab was settled before the turn (0x4B2210).
    private void TurnBeforeCheck(string attacker, string target)
    {
        if (target != Pc && HostilityRules.AttackEvent(this, attacker, target, AttackEventFlags.None).TurnsVictim) StartTurn(target, attacker);
    }

    // An attack that does not fly and has its ammunition sends its event before the check (0x4B3170), so a sleeper it takes out of the bed is awake to the check (ARC-COMBAT-6470). Whether it is a backstab was settled while it slept (the context builder 0x4B2210).
    private SessionNpcAttack WokenBeforeCheck(string attacker, string target, SessionNpcAttack attack)
    {
        if (target == Pc || attack.AttackerWorn?.GetValueOrDefault(Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.MissileArt is not null || NpcShotSupply.Lacks(_session, attack)) return attack;
        var before = Settled(attack.Backstab);
        if (Sleeping(target) && EventWakes(attacker, target) && NpcAttackOf(attacker, target, attack.Flight) is { } awake) attack = awake;
        TurnBeforeCheck(attacker, target);
        return attack with { Backstab = before };
    }

    /// <summary>The same for the hero's blow that does not fly at the critter <paramref name="target"/>: a sleeper the attack event takes out of its bed is up before the check, an idle victim has turned to the hero, and what decides the backstab (<paramref name="backstab"/>) is returned as it was before both.</summary>
    public SessionBackstabFacts? WokenBeforeHeroCheck(string target, SessionBackstabFacts? backstab)
    {
        var before = Settled(backstab);
        if (Sleeping(target)) EventWakes(Pc, target);
        TurnBeforeCheck(Pc, target);
        return before;
    }

    private bool EventWakes(string attacker, string target) => HostilityRules.AttackEvent(this, attacker, target, AttackEventFlags.None).WakesVictim && WakeFromBed(target);

    private static SessionBackstabFacts? Settled(SessionBackstabFacts? facts)
    {
        if (facts is null) return null;
        var (faces, perceives) = (facts.TargetFacesAttacker(), facts.TargetPerceivesAttacker());
        return new(() => faces, () => perceives);
    }

    // SWB17 (0x4AD0B0, 0x4AD140): looks for a bed at the night standpoint and, when there is none or its occupant is not the NPC, at the day standpoint; when neither holds the NPC it does nothing, else the unseat.
    [OriginalFunction(0x4AD0B0, OriginalFunctionScope.Partial)]
    private string Reseat(string npc, AreaAiBeds beds, AreaNpcRoute route)
    {
        foreach (var stand in new[] { route.StandpointNight, route.StandpointDay })
            if (BedAt(beds, new(stand.X, stand.Y)) is { } bed && beds.Occupancy.Occupant(bed) == npc) return Unseat(npc, beds, bed);
        // Not the original's (its occupant field is saved, so it cannot lie in no bed): a sleeper the session wrote asleep whose bed was lost (taken after a load, its bed gone) would sleep for ever; it is woken.
        if ((_session.QueryObjectFlags(npc).CritterSet & unchecked((int)SleepingFlag)) != 0 && beds.Occupancy.BedOf(npc) is null)
        {
            WriteLatch(npc, false);
            WriteBedRecord(npc, null);
            return WriteSleeping(npc, false) ? "stranded sleeper woken" : "stranded sleeper, flag write refused";
        }
        return "not in a bed at a standpoint";
    }

    // SWB16 (0x45F3A0): the occupant leaves the bed, its sleeping flag and its standpoint latch are cleared.
    private string Unseat(string npc, AreaAiBeds beds, AreaObjectKey bed)
    {
        if (!beds.Occupancy.Unseat(bed, npc)) return "unseat refused";
        WriteLatch(npc, false);
        WriteBedRecord(npc, null);
        return WriteSleeping(npc, false) ? "woken" : "woken, flag write refused";
    }

    // SWB18 (c): the attack event's victim and a sleeping witness are woken through the re-seat (0x4AD0B0): a sleeper that lies in a bed at one of its standpoints leaves it, any other stays asleep.
    private bool WakeFromBed(string npc)
    {
        if (_scene.Beds is not { } beds || RouteOf(npc) is not { } route || !Sleeping(npc)) return false;
        ReconcileBeds(beds);
        var text = Reseat(npc, beds, route);
        Trace(npc).Route = $"woken by an attack: {text}";
        return !Sleeping(npc);
    }
}
