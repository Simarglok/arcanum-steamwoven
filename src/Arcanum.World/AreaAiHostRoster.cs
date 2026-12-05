using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// ARC-COMBAT-4127: the hero's followers outside the companion group (AreaAiScene.LedOut) join and leave the host's NPCs while the host goes on. The original ends no
// run of another critter at a join, a leave or a wait that runs out; the former rebuild of the host ended every run on the map.
public sealed partial class AreaAiHost
{
    // The hero's followers outside the group as the scene of the moment names them, and the rows of those the host took out of its NPCs (one it walked may lie outside the window by the time it is back).
    private readonly HashSet<string> _ledOut = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AreaAiNpc> _ledOutRows = new(StringComparer.Ordinal);

    /// <summary>
    /// ARC-COMBAT-4127: the hero's followers outside the companion group changed (a join, a leave, a wait that ran out). One that is now led leaves the host's NPCs once it runs nothing beyond a held
    /// fidget (the concealment call of its join has interrupted its runs; what survived that goes on, <see cref="ObserveLeaves"/> takes it out afterwards) and its mover stays where it stands;
    /// one led no more is an NPC of the host again, on its recorded place. No run of any other critter is touched. <paramref name="npcs"/> are the rows of the scene of the moment; a row that was
    /// not led out before is not taken from it. Returns the NPCs that came back (the caller schedules their ticks).
    /// </summary>
    public int Reroster(IReadOnlyList<AreaAiNpc> npcs, IReadOnlyCollection<string> ledOut)
    {
        ArgumentNullException.ThrowIfNull(npcs); ArgumentNullException.ThrowIfNull(ledOut);
        var back = TakeLedOut(npcs, ledOut);
        _scene = _scene with { LedOut = ledOut };
        if (back.Count > 0) RestorePlaces(back);
        return back.Count;
    }

    private HashSet<string> TakeLedOut(IReadOnlyList<AreaAiNpc> rows, IReadOnlyCollection<string> ledOut)
    {
        var was = _ledOut.ToHashSet(StringComparer.Ordinal);
        _ledOut.Clear(); _ledOut.UnionWith(ledOut);
        var back = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in rows)
            if (was.Contains(npc.Entity) && !_ledOut.Contains(npc.Entity) && !_followers.ContainsKey(npc.Entity) && _npcs.TryAdd(npc.Entity, npc)) back.Add(npc.Entity);
        foreach (var (entity, row) in _ledOutRows.Where(held => !_ledOut.Contains(held.Key)).ToArray())
        {
            _ledOutRows.Remove(entity);
            if (Movers.Of(entity) is not null && !_followers.ContainsKey(entity) && _npcs.TryAdd(entity, row)) back.Add(entity);
        }
        if (back.Count > 0) RosterChanged();
        DropLedOut();
        return back;
    }

    // A created critter is the session's list's (SyncCreated), led or not.
    private void DropLedOut()
    {
        var dropped = false;
        foreach (var entity in _ledOut)
        {
            if (!_npcs.TryGetValue(entity, out var row) || _created.Contains(entity) || RunsBeyondFidget(entity)) continue;
            EndHeldFidget(entity, GoalInterruptRules.MaxLevel); _inserted.Remove(entity); _npcs.Remove(entity); _npcLeaders.Remove(entity);
            _ledOutRows[entity] = row; dropped = true;
        }
        if (dropped) RosterChanged();
    }

    private void RosterChanged()
    {
        _scene = _scene with { Npcs = [.. _npcs.Values] };
        _listCache = AiListCache.Empty; _shown.Clear(); _shownRevision = -1;
    }
}
