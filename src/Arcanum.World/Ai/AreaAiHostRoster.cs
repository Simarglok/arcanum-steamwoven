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

    /// <summary>
    /// ARC-COMBAT-4135: the companion group's list changed (a free speaker's first join in map mode, a mind-controlled NPC once its body is built, a leave). The host goes on and no run of any other
    /// critter is touched (the original ends none at a join, ledger ATB37): a joiner leaves the host's NPCs (its own runs were interrupted by its join's concealment call) and its mover goes, since
    /// the group draws its body; one that left the group is an NPC of the host again on its recorded place. <paramref name="now"/> is the scene of the moment. Returns how many need a tick, which the caller schedules: the NPCs that came back
    /// and the members that entered without one (a follower back from beyond the window, whose heartbeat ended there, ARC-WORLD-6822).
    /// </summary>
    public int Regroup(AreaAiScene now)
    {
        ArgumentNullException.ThrowIfNull(now);
        var followers = (now.Shared.Followers?.Npcs ?? []).ToDictionary(n => n.Entity, StringComparer.Ordinal);
        var back = new HashSet<string>(StringComparer.Ordinal);
        var unticked = 0;
        foreach (var entity in followers.Keys.Where(e => !_followers.ContainsKey(e)).ToArray())
        {
            if (_session.QueryAiTick(entity) is null) unticked++;
            if (_npcs.Remove(entity)) { EndHeldFidget(entity, GoalInterruptRules.MaxLevel); _inserted.Remove(entity); }
            _npcLeaders.Remove(entity); _ledOutRows.Remove(entity); Movers.Remove(entity);
        }
        var left = _followers.Where(f => !followers.ContainsKey(f.Key)).ToArray();
        _followers.Clear();
        foreach (var (entity, npc) in followers) _followers[entity] = npc;
        _led.RemoveWhere(entity => !_followers.ContainsKey(entity));
        // A living leaver outside the scene's window keeps the row it had as a follower. The body of one without a row here (its home is another map or window) is none of the host's, as after a load: its companion cell tells where it lies.
        foreach (var (entity, held) in left)
            // A created one that the session destroyed is nobody's: SyncCreated does not know it as its own and would leave it among the NPCs.
            if (CreatedGone(entity)) Movers.Remove(entity);
            else if (!now.LedOut.Contains(entity) && (now.Npcs.FirstOrDefault(n => n.Entity == entity) ?? (CompanionBody(entity) ? null : held)) is { } row && _npcs.TryAdd(entity, row)) back.Add(entity);
        RosterChanged();
        back.UnionWith(TakeLedOut(now.Npcs, now.LedOut));
        _scene = _scene with { LedOut = now.LedOut, Shared = _scene.Shared with { Followers = now.Shared.Followers } };
        if (back.Count > 0) RestorePlaces(back);
        return back.Count + unticked;
    }

    // The body of a companion the map's data has: without a row in the window it is found, drawn and placed by its companion cell, and none of the host's. A created critter's row is on every window.
    private bool CompanionBody(string entity) => SessionCreatedObject.KindOf(entity) != SessionCreatedKind.Critter && MoverDead(entity)
        && _session.QueryMapChange(new SessionMapId(_scene.RuntimeMap), AreaCompanionPlacement.Key(entity)) is not null;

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
