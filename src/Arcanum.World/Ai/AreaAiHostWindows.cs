// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// The windows on an NPC's way: whether its body jumps them, when its plan goes round them, and the jump itself.
public sealed partial class AreaAiHost
{
    /// <summary>Whether the NPC's body jumps a window (<see cref="WindowJumpRules.MayJump"/> on the art it is drawn with now); one whose row stores no art is not refused, and the hero's own overlay decides for the hero.</summary>
    public bool JumpsWindows(string id) => id == Pc || !TryNpc(id, out var npc)
        || AreaNpcWornArt.Now(npc.Row, id, _session, static _ => null) is not { } art || WindowJumpRules.MayJump(art);

    /// <summary>
    /// Whether the plan of this walk goes round every window while there is a way without fire (<see cref="NavigationRuleProfile.CalmNpcJumpsWindows"/> off): the everyday walk of a calm NPC nobody leads. A fight, a flight, a follower
    /// and a script's walk take a window when it is the shorter way.
    /// </summary>
    private bool KeepsFromWindows(string id, AiPathRequest request) => !_session.Rules.Navigation.CalmNpcJumpsWindows && id != Pc && !request.Scripted
        && request.Kind is AiPathKind.ToTile or AiPathKind.Near && !_followers.ContainsKey(id) && Leader(id) is null && !_session.QueryCombatMode(SessionCombatant.Critter(id));

    // What one plan of a walk keeps to: round every window, round every fire the walker minds, round every living critter with no second plan past them, and for a walk near an object only the way to the object's own tile (NearRoute's first plan).
    private readonly record struct WindowPlan(bool RoundWindows = false, bool RoundFires = false, bool RoundCritters = false, bool OntoTarget = false);

    private bool Burns(string id, CellCoord cell) => _scene.Shared.Fires(id) is { Count: > 0 } fires && fires.Contains(ToChart(cell));

    /// <summary>
    /// The way of a calm NPC whose body jumps windows, after the plan round them gave <paramref name="round"/> (null: none). It takes the window when there is no other way, not even past a critter in a doorway, and
    /// when the way round leads over a fire it minds and a way without one is left, by a window or a longer way round. A walk near an object asks <see cref="NearThroughWindow"/> first.
    /// </summary>
    private AiPath? ThroughWindowAfterAll(string id, AiPathRequest request, CellCoord to, AiPath? round, bool metWindow, Func<WindowPlan, AiPath?> plan)
    {
        if (request.Kind == AiPathKind.Near && request.Range > 0 && StepsAside(request.Target)) return NearThroughWindow(id, request, to, plan) ?? round ?? (metWindow ? plan(default) : null);
        var path = round ?? (metWindow ? plan(default) : null);
        // A walk near an item or a door plans here with the budget of its distance (NearRoute), so at a range of 2 or more it could turn between two tiles while the doorway burns. No calm goal asks for more than 1 there.
        return path is not null && path.Steps.Any(step => Burns(id, step)) ? RoundFires(id, request, to, plan, new(RoundFires: true)) ?? path : path;
    }

    // The way without fire. One that leads out of the local search's reach of the goal is none for a walk that may use no corridor: from there it would find no way on.
    private AiPath? RoundFires(string id, AiPathRequest request, CellCoord to, Func<WindowPlan, AiPath?> plan, WindowPlan windows) =>
        plan(windows) is { } way && (request.Kind == AiPathKind.ToTile && ToOwnStandpoint(id, to)
            || way.Steps.All(step => Math.Max(Math.Abs(step.X - to.X), Math.Abs(step.Y - to.Y)) < OriginalPathRequest.DirectLimit)) ? way : null;

    // The way to the tile an object stands on: round the windows when one without fire leads there, else by a window or a longer way without fire. Null when none does, or only one past a critter in a doorway: the walk's own plan stands. The ways
    // are asked whole and with one budget from everywhere, so the next segment decides the same. The object's own tile is not walked onto: a fire there does not count.
    private AiPath? NearThroughWindow(string id, AiPathRequest request, CellCoord to, Func<WindowPlan, AiPath?> plan)
    {
        AiPath? Segment(AiPath? way) => way is null ? null : new([.. NearRoute.Segment(way.Steps, to, request.Range, _session.Rules.Navigation.FollowRunEndsBesideLeader)]);
        bool Unburnt(AiPath way) => !way.Steps.Any(step => step != to && Burns(id, step));
        var door = plan(new(RoundWindows: true, RoundCritters: true, OntoTarget: true));
        if (door is not null && Unburnt(door)) return Segment(door);
        door ??= plan(new(RoundWindows: true, OntoTarget: true));
        if (door is not null && Unburnt(door)) return null;
        return Segment(RoundFires(id, request, to, plan, new(RoundFires: true, OntoTarget: true)) ?? (door is null ? plan(new(OntoTarget: true)) : null));
    }

    /// <inheritdoc />
    public bool WindowOn(string id, CellCoord next) => Tile(id) is { } from && WindowBetween(from, next, id);

    /// <summary>
    /// The window jumps of the paralysed and the stoned are broken off (ledger R6352-4): each stands on the tile it is on, the near one until the clip's action frame and the far one after it, and its run ends.
    /// The original walks one more tile when the path goes on, a technical bug that is not copied.
    /// </summary>
    private void BreakHeldJumps()
    {
        foreach (var id in _jumpers.Count == 0 ? [] : _jumpers.ToArray())
            if (Movers.Of(id) is not { Jumping: true } mover || !mover.Stepping(_nowMs)) _jumpers.Remove(id);
            else BreakIfHeld(id);
        foreach (var id in _followers.Keys.ToArray()) BreakIfHeld(id);
        BreakIfHeld(Pc);
    }

    // The map NPCs whose window jump began and may be under way.
    private readonly HashSet<string> _jumpers = new(StringComparer.Ordinal);

    private void BreakIfHeld(string id)
    {
        if (!Paralysed(id) && !Stoned(id) || !BreakJump(id) || _session.QueryGoals().MainRunOf(id) is not { } run) return;
        EndNodes(_session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel).Steps);
    }

    // Whether a window jump of the critter was under way and is broken off now.
    private bool BreakJump(string id)
    {
        if (id == Pc) return _scene.HeroPush?.BreakJump() == true;
        if (_followers.ContainsKey(id)) return _scene.Shared.Followers?.BreakJump(id) == true;
        if (!Movers.BreakJump(id, _nowMs)) return false;
        _jumpers.Remove(id);
        RecordPlace(id);
        return true;
    }
}
