using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>Where the town map marks the hero's followers: one marker for each of the hero's follower tree, in its order, where it stands now (ledger WM81).</summary>
public static class AreaTownFollowers
{
    /// <summary>
    /// The cells on the shown map: a companion of <paramref name="group"/> on its own body's, any other follower (a companion's summoned creature, an NPC under a companion, one outside the group) where the AI host of
    /// <paramref name="session"/> has it. A follower on another map, and one neither of them holds, has no place here and is left out.
    /// </summary>
    [OriginalFunction(0x566130, OriginalFunctionScope.Partial)]
    public static IReadOnlyList<(long X, long Y)> Cells(GameSessionOwner session, int map, AreaCompanionGroup? group, AreaAiHost? ai)
    {
        ArgumentNullException.ThrowIfNull(session);
        var shown = new SessionMapId(map);
        var bodies = group?.Map == shown ? group.Companions : [];
        var host = ai is not null && ReferenceEquals(ai.Session, session) ? ai : null;
        var cells = new List<(long X, long Y)>();
        foreach (var entity in session.QueryFollowerTree(SessionEventKinds.PlayerEntity))
        {
            if (bodies.FirstOrDefault(c => c.Entity == entity) is { } body) cells.Add(group!.WorldCell(body.Speaker));
            else if (!AreaCompanionPlacement.StandsElsewhere(session, shown, entity) && host?.BodyCell(shown, entity) is { } cell) cells.Add((cell.X, cell.Y));
        }
        return cells;
    }
}
