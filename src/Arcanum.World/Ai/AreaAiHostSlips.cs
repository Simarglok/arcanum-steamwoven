// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// The slip of an NPC or a companion on ice.
public sealed partial class AreaAiHost
{
    // The tile each NPC's last step goes to, until the walk asks at its centre; a window jump and the fast walk of a round leave none. A follower's own grid asks, whoever walks it: its steps do not end with the host's timer.
    private readonly Dictionary<string, CellCoord> _arrivals = new(StringComparer.Ordinal);

    private void NoteArrival(string id, CellCoord next, bool walked)
    {
        if (walked && !_followers.ContainsKey(id)) _arrivals[id] = next;
        else _arrivals.Remove(id);
    }

    /// <inheritdoc />
    public bool SlipsOnArrival(string id)
    {
        if (!_arrivals.Remove(id, out var cell) || Tile(id) != cell || !SlipsOn(id, cell)) return false;
        KnockDown(id);
        return true;
    }

    /// <summary>The walker stands at the centre of <paramref name="cell"/>: on ice it rolls (<see cref="AreaIceSlips"/>). True when it slipped: its walk ends on the tile and the caller lets it fall (<see cref="KnockDown"/>). False for the hero, whose own body asks.</summary>
    public bool SlipsOn(string id, CellCoord cell)
    {
        if (id == Pc || !_scene.Shared.Slippery(cell) || Build(id) is not { } build || !AreaIceSlips.Npc(_session, build, Fields(id)?.Critter?.Flags2 ?? 0)) return false;
        Trace(id).Step = $"slipped on the ice of {cell.X},{cell.Y}";
        return true;
    }

    /// <summary>The knock-down without a wound: the critter's runs are interrupted at level 5 and the knock-down goal starts, unless the critter is dead or its art shows the fall already.</summary>
    [OriginalFunction(0x435A90, OriginalFunctionScope.Partial)]
    public void KnockDown(string id)
    {
        if (DeadCritter(id) || ShownAnimation(id) == DyingAnimationRules.FallDown) return;
        var started = _session.StartGoal(new GoalStartRequest(id, GoalStarters.KnockDown, AiExecutorRules.KnockDownFrame()), _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
    }
}
