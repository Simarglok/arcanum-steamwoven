using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>
/// The hero's followers that stand on the shown map outside its loaded window: one a script sent there alone (<see cref="AreaCompanionGroup.SendBeyond"/>), or one the window moved away from while it could not follow. The group has no
/// body for them; the session's companion cell says where each stands, so the window that holds the cell shows it there and a save keeps it. The catch-up (0x4AD4D0, ledger STF2 and CX9) brings them back as it does a follower the
/// window shows: one more than 30 tiles from the hero that does not wait and can act is stood on the hero's tile outside a round, in Original at its AI pass, in Steamwoven at once
/// (<see cref="Arcanum.Simulation.Navigation.NavigationRuleProfile.FollowWaitsForAiPass"/>).
/// </summary>
public sealed class AreaCompanionsBeyond
{
    private readonly record struct Look(ObjectMark Session, ObjectMark Group, long Party);
    private Look? _looked;
    private string[] _beyond = [];
    // When the AI pass of each comes; a load or a fresh group knows none, and the longest delay is taken from the first look.
    private readonly Dictionary<string, SimulationTime> _passes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cameBack = new(StringComparer.Ordinal);

    /// <summary>A follower was sent out of the window: its next AI pass stays the one it had.</summary>
    internal void Sent(string entity, SimulationTime? pass)
    {
        if (pass is { } due) _passes[entity] = due; else _passes.Remove(entity);
    }

    /// <summary>
    /// One frame, the hero standing as <paramref name="pc"/> at <paramref name="now"/>: whether the group has to be built again because a follower from outside the window is on it now: stood beside the hero here, or walked there by the AI host
    /// (a critter the session created). <paramref name="hold"/> says what keeps a follower from acting.
    /// </summary>
    public bool CameBack(GameSessionOwner session, AreaCompanionGroup group, MovementState pc, SimulationTime now, Func<string, FollowHold> hold)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(pc); ArgumentNullException.ThrowIfNull(hold);
        var look = new Look(ObjectMark.Of(session), ObjectMark.Of(group), session.PartyRevision);
        if (_looked != look)
        {
            if (_looked is { } before && !ReferenceEquals(before.Session, look.Session)) { _passes.Clear(); _cameBack.Clear(); }
            _looked = look;
            _beyond = [.. session.QueryFollowerTreeWithDead(SessionEventKinds.PlayerEntity).Where(entity => Cell(session, group, entity) is { } cell && !group.Shows(cell))];
            foreach (var entity in _passes.Keys.Except(_beyond).ToArray()) _passes.Remove(entity);
        }
        if (_beyond.Length == 0 || session.QueryCombatRound() is not null) return false;
        var hero = group.WorldOf(pc.CommittedCell);
        var back = false;
        foreach (var entity in _beyond)
        {
            if (Cell(session, group, entity) is not { } cell) continue;
            if (group.Shows(cell)) { back = true; continue; }
            if (FollowDistanceRules.Distance(cell, hero) <= FollowDistanceRules.JumpDistance || session.QueryCompanion(entity).WaitBit || session.QueryNpcDeadByLife(entity)) continue;
            if (session.Rules.Navigation.FollowWaitsForAiPass && !PassDue(entity, now) || hold(entity) == FollowHold.Held) continue;
            if (session.ApplyChanges(session.Version, null, Edits(session, group.Map, entity, hero)).Disposition == GameSessionDisposition.Rejected) continue;
            _passes.Remove(entity); _cameBack.Add(entity); back = true;
        }
        return back;
    }

    /// <summary>The followers the catch-up stood on the hero's tile since the last call: the move's notification runs the tile's script for each (ledger TG9).</summary>
    internal IReadOnlyCollection<string> TakeCameBack()
    {
        if (_cameBack.Count == 0) return [];
        var taken = _cameBack.ToArray();
        _cameBack.Clear();
        return taken;
    }

    // Where a follower without a body of the group stands on its map; null for one of the group and one on another map.
    private static CellCoord? Cell(GameSessionOwner session, AreaCompanionGroup group, string entity) =>
        group.Companions.Any(c => c.Entity == entity) || AreaCompanionPlacement.StandsElsewhere(session, group.Map, entity) ? null : AreaCompanionPlacement.StandingCell(session, group.Map, entity);

    private bool PassDue(string entity, SimulationTime now)
    {
        if (!_passes.TryGetValue(entity, out var due))
            _passes[entity] = due = new SimulationTime(now.Value + ExactScalar.Create(AreaCompanionLoyalty.MaxAiTickDelayMs, 1000));
        return AreaCompanionGroup.PassDue(due, now);
    }

    // The move (0x43E770) keeps the rotation; the pixel offset was written 0, 0 when it was sent.
    private static IReadOnlyList<MapChangeEdit> Edits(GameSessionOwner session, SessionMapId map, string entity, CellCoord hero)
    {
        var facing = AreaBodyFacing.Recorded(session, map.RuntimeMap, entity) ?? NeighborDirection.XPlus;
        if (SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter)
            return [new(map, AreaCompanionPlacement.Key(entity), AreaCompanionPlacement.Encode(hero, facing)), new(map, SessionNpcPlacement.Key(entity), SessionNpcPlacement.Encode(hero, facing))];
        var home = new SessionMapId(EntityHomes.HomeOf(session, entity) ?? map.RuntimeMap);
        return AreaCompanionPlacement.HomeCell(session, home, entity) is { } stored ? AreaCompanionPlacement.Edits(entity, home, stored, map, hero, facing)
            : [new(map, AreaCompanionPlacement.Key(entity), AreaCompanionPlacement.Encode(hero, facing))];
    }
}
