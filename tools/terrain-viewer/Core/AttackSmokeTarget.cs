using Arcanum.Simulation.Movement;

namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// The NPC the attack and cast smokes aim at: the first of the candidates (weakest first) the hero can stand near and see, and reaches: has a way to for
/// the attack, a line of fire for the spell. In a town the weakest may be seen over a fence that lets neither through, and the smoke then ends before its first blow.
/// </summary>
public static class AttackSmokeTarget
{
    /// <summary>How many candidates are tried: each one costs a placement of the hero and a drawn frame.</summary>
    public const int Tried = 24;

    /// <param name="stand">Places the hero near the candidate where it sees it, and says where; null when it cannot.</param>
    /// <param name="reaches">Whether the attack or spell of the hero, placed there, reaches the candidate.</param>
    /// <returns>The candidate and the hero's cell, the hero left on it; null when none will do.</returns>
    public static async Task<(T Target, CellCoord Start)?> FirstAsync<T>(IEnumerable<T> weakestFirst, Func<T, Task<CellCoord?>> stand, Func<T, bool> reaches)
    {
        foreach (var candidate in weakestFirst.Take(Tried))
            if (await stand(candidate) is { } start && reaches(candidate)) return (candidate, start);
        return null;
    }
}
