// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

// Traps on an NPC's way: spotting, meeting and setting them off.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// ARC-MAGIC-1189 (ledger TT10, SP2): the walk check of the walker's next tile (0x427110): every unknown trap object there gets the NPC's own spot attempt
    /// (<see cref="AreaTraps.WalkCheckNpc"/>, with the NPC's sheet for its spot trap skill and whether the PC leads it); true when it spots one, whose mark a companion writes
    /// (the player knows it from then on). False for the hero, an NPC with no sheet or no life, and when the map has no trap host.
    /// </summary>
    public bool TrapSpottedOn(string id, CellCoord next)
    {
        if (id == Pc || _scene.Traps?.Invoke() is not { } traps || TrapWalker(id)?.Spot is not { } spot) return false;
        var walk = traps.WalkCheckNpc(spot, next);
        if (walk.Spotted is null) return false;
        Trace(id).Step = $"spotted a trap on {next.X},{next.Y}: the walk stops";
        return true;
    }

    /// <summary>ARC-WORLD-1469: the NPC or companion as a trap's triggerer: its entity, whether the PC leads it and, with a sheet and a life, its spot roll's inputs. Null for the hero.</summary>
    private AreaTrapWalker? TrapWalker(string id)
    {
        if (id == Pc) return null;
        // TT2: an NPC with a player character at the top of its chain (0x45DDA0).
        var led = PcLeader(id) == Pc;
        SessionNpcSpot? spot = _scene.NpcSheet?.Invoke(id) is { } sheet && RawBuild(id)?.Target is { } life ? new(life, sheet.Loaded, sheet.Modifiers, led) : null;
        return new(id, led, spot);
    }

    /// <summary>
    /// ARC-WORLD-1469 (ledger TT9, TT8, 0x4305D0): the walker's step arrives on <paramref name="cell"/> (the step the host began, or a companion's own follow step the viewer reports): the first trap
    /// object there meets it (<see cref="AreaTraps.StepNpc"/>, the walker as the triggerer: a known trap fires, an unknown one gets its own spot attempt first). True when the walk ends on that
    /// tile: the trap was spotted or went off, or (ARC-WORLD-1582, TT17) the tile holds any trap object the walker does not step over (<see cref="AreaTraps.StepEndsWalk"/>). False for the hero, when the
    /// map has no trap host, and for a tile with no trap object.
    /// </summary>
    public bool TrapMetOn(string id, CellCoord cell)
    {
        if (TrapWalker(id) is not { } walker || _scene.Traps?.Invoke() is not { } traps) return false;
        // ARC-WORLD-1582 (TT17): the walk ends on any trap object's tile the walker does not step over, also where no meeting was made.
        var ends = traps.StepEndsWalk(cell, walker);
        if (traps.StepNpc(walker, cell) is not { } met) return ends;
        Trace(id).Step = $"met a trap on {cell.X},{cell.Y}: {met.Describe()}";
        _trapMeetings.Add(new(id, met));
        return met.EndsWalk || ends;
    }

    /// <summary>
    /// ARC-WORLD-1469 (ledger TT7, 0x441980 with point 1): the walker uses a trapped object (a door its opener goal pushes). The meeting of its trap with the walker as the triggerer
    /// (<see cref="AreaTraps.UseNpc"/>); true when the use stops (the trap was spotted now, a native run went off, or the session refused the meeting), which ends the opener's run.
    /// </summary>
    public bool TrapMetByUse(string id, AreaObjectRecord row)
    {
        if (TrapWalker(id) is not { } walker || _scene.Traps?.Invoke() is not { } traps || traps.UseNpc(row, walker) is not { } met) return false;
        Trace(id).Step = $"used a trapped object: {met.Describe()}";
        _trapMeetings.Add(new(id, met));
        return met.Cancels;
    }

    private readonly List<AreaTrapNotice> _trapMeetings = [];

    /// <summary>ARC-WORLD-1469: the trap meetings the walkers had since the last call (the viewer logs them and shows the status line), oldest first; the list is emptied.</summary>
    public IReadOnlyList<AreaTrapNotice> TakeTrapMeetings()
    {
        var taken = _trapMeetings.ToArray();
        _trapMeetings.Clear();
        return taken;
    }

    /// <summary><see cref="IAiGoalWorld.StepMeetsTrap"/>: the step just begun onto <paramref name="next"/> meets its trap object (<see cref="TrapMetOn"/>); nothing when that step did not begin.</summary>
    public bool StepMeetsTrap(string id, CellCoord next)
    {
        // Only a step that really began meets its trap: a companion's walk that refused the step, or a mover the host does not run, stands on no new tile.
        var began = _startedStep == id;
        _startedStep = null;
        return began && TrapMetOn(id, next);
    }

    /// <summary>
    /// ARC-COMBAT-5395 (0x430FC0), <see cref="IAiGoalWorld.CountRunStep"/>: the runner's own combat mode decides (in a round or not) and its critter flags give the period; every NPC and companion alike. The charge is the
    /// session's plain fatigue write, whose knock-out starts the fall and ends the walk.
    /// </summary>
    public int CountRunStep(string id, int count, bool replan)
    {
        if (id == Pc || !replan && _startedStep != id || !InCombatMode(id) || RawBuild(id) is not { } build) return count;
        (count, var charge) = RealTimeCombatRules.RunStep(count, RunChargePeriod(_session, id, Fields(id)?.Critter?.Flags ?? 0, Fields(id)?.Critter?.Flags2 ?? 0));
        if (charge) _session.ChargeCombatRun(_session.Version, build.Target);
        return count;
    }

    /// <summary>
    /// ARC-WORLD-124 (E6-b; 0x4AA0D0, ledger TP2, awareness research section 7): the alarm a trap device of record 176 gives when the hero uses it, after the device is consumed. For every NPC in the
    /// square of half-size <see cref="TrapDeviceRules.AlarmRadius"/> around the hero: a dead, gone or mind-controlled NPC and one the hero leads are skipped; one that sees the hero or hears
    /// it (silent) is attacked by the hero through the attack event, which raises the silent noise of radius 2. The notice is given when the device is used, not when it goes off. Returns the NPCs attacked.
    /// </summary>
    [OriginalFunction(0x4AA0D0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<string> TrapDeviceAlarm()
    {
        var alerted = new List<string>();
        if (Tile(Pc) is not { } at) return alerted;
        foreach (var id in _npcs.Keys.Concat(_followers.Keys).Distinct(StringComparer.Ordinal).ToArray())
        {
            if (id == Pc || Gone(id) || DeadCritter(id) || Tile(id) is not { } there) continue;
            if (Math.Max(Math.Abs(there.X - at.X), Math.Abs(there.Y - at.Y)) > TrapDeviceRules.AlarmRadius) continue;
            if ((SpellFlagsOf(id, Fields(id)?.Object.SpellFlags ?? 0) & MindControlledSpell) != 0 || PcLeader(id) == Pc) continue;
            if (See(id, Pc).Excess != 0 && Hear(id, Pc, Loudness.Silent).Excess != 0) continue;
            AttackEvent(Pc, id, loudness: Loudness.Silent);
            alerted.Add(id);
        }
        return alerted;
    }
}
