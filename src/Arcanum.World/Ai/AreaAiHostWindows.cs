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
    /// Whether the plan of this walk goes round every window while there is a way (<see cref="NavigationRuleProfile.CalmNpcJumpsWindows"/> off): the everyday walk of a calm NPC nobody leads. A fight, a flight, a follower
    /// and a script's walk take a window when it is the shorter way.
    /// </summary>
    private bool KeepsFromWindows(string id, AiPathRequest request) => !_session.Rules.Navigation.CalmNpcJumpsWindows && id != Pc && !request.Scripted
        && request.Kind is AiPathKind.ToTile or AiPathKind.Near && !_followers.ContainsKey(id) && Leader(id) is null && !_session.QueryCombatMode(SessionCombatant.Critter(id));

    /// <inheritdoc />
    public bool WindowOn(string id, CellCoord next) => Tile(id) is { } from && WindowBetween(from, next, id);

    /// <summary>
    /// The window jumps of the paralysed and the stoned are broken off (0x42D910, ledger R6352-4): each stands on the tile it is on, the near one until the clip's action frame and the far one after it, and its run ends.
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
