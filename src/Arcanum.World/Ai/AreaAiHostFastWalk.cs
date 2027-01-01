using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// ARC-COMBAT-5628 (0x42E9B0 with 0x4B8040, GT230): the ports of the fast walk of an NPC or a follower in its own turn of a round.
public sealed partial class AreaAiHost
{
    /// <summary>The relocations of the fast walk (a test and the diagnostics read it): one a jump in Original, one a tile in Steamwoven.</summary>
    public int FastMoves { get; private set; }

    /// <inheritdoc />
    public bool FastWalk(string id) => id != Pc && InRound && RoundActor == id && TurnBasedRules.FastTurn(roundActive: true, current: true, _scene.FastTurnBased(), pc: false, InCombatMode(id),
        RunsOf(id).Any(run => run.Bottom.Goal is GoalType.Attack or GoalType.AttemptAttack), (DangerBits(id) & DangerFlags.BackingOff) != 0);

    /// <inheritdoc />
    public bool FastWalkIsOneJump => _session.Rules.Navigation.FastWalkIsOneJump;

    /// <inheritdoc />
    public bool JumpTo(string id, CellCoord before, CellCoord to)
    {
        _startedStep = null;
        if (id == Pc || !TryNpc(id, out var npc)) return false;
        var facing = RoutePlanner.Toward(ToChart(before), ToChart(to));
        if (_followers.ContainsKey(id))
        {
            if (_scene.Shared.Followers?.Jump(id, to, facing) != true) return false;
            // The companion drive tells the tiles of its own steps only.
            _notices.Add(new(AreaAiNoticeKind.Entered, id, null) { Cell = to });
        }
        else
        {
            Movers.Restore(id, npc.Row.Key, npc.Origin, to, facing, npc.MapOffset);
            RecordPlace(id);
            NoteEntered(id, to);
        }
        _startedStep = id;
        NoteArrival(id, to, walked: false);
        OpenRestOnStep(id, before, to);
        FastMoves++;
        _notices.Add(new(AreaAiNoticeKind.Step, id, null));
        return true;
    }

    /// <inheritdoc />
    public bool JumpStepOpen(string id, CellCoord from, CellCoord next)
    {
        if (AiExecutorRules.Distance(from, next) != 1 || LivingCritterOn(next, id) || ClosedDoorBetween(id, from, next) is not null || WindowBetween(from, next)) return false;
        var chart = ToChart(from);
        // As StepBlocked: a walker whose plan passes critters has the corner of a diagonal step pass them too.
        var passing = PlansPastCritters(id, scripted: false);
        return new AreaRouteSource(Steps, _scene.Chart, MovedRecords, PassagesFor(id), crittersPass: () => passing, dead: DeadRecord).Assess(chart, RoutePlanner.Toward(chart, ToChart(next))) == RouteStepVerdict.Open;
    }

    /// <inheritdoc />
    public bool LivingCritterAt(string id, CellCoord cell) => LivingCritterOn(cell, id);

    /// <inheritdoc />
    public bool SpotsTrap(string id, CellCoord next) => TrapSpottedOn(id, next);

    /// <inheritdoc />
    public bool EntryActs(string id, CellCoord cell) => _scene.TileScriptOn(cell);

    /// <inheritdoc />
    public void NextTurnDecides() => _scene.NextTurnDecides();
}
