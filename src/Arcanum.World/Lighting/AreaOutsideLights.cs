using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>
/// The lights of the creatures whose first cell (the cell of their map data) is not in the shown window's nine sectors. The window's own lights are read from the rows of those sectors alone, while the light of a creature is a part of
/// the object in the original and moves with it (ledger LT10, LT12), whichever sector it was first placed in. Such a creature gives light once it has a body here: when <see cref="AreaOutsideBodies"/> has named it, or in the hero's
/// group. One that stays outside gives none, as it is not drawn. Godot-free, no state.
/// </summary>
public static class AreaOutsideLights
{
    /// <summary>
    /// The creatures of <paramref name="scene"/> (the AI host's) from outside the window's sectors, in two parts: <c>Lit</c>, whose light is here (<paramref name="named"/>, or a companion of <paramref name="group"/>), and <c>Dark</c>, whose light is not,
    /// saved or recalculated: those that stay outside or are <paramref name="gone"/> (a destroy frees the light, the off flag switches it off). This runs at every revision of the session, so a row of the window's own costs one comparison.
    /// </summary>
    public static (IReadOnlyList<AreaAiNpc> Lit, IReadOnlySet<string> Dark) Part(IReadOnlyList<AreaAiNpc> scene, IEnumerable<AreaObjectRecord> named, AreaCompanionGroup? group, Func<string, bool> gone)
    {
        ArgumentNullException.ThrowIfNull(scene); ArgumentNullException.ThrowIfNull(named); ArgumentNullException.ThrowIfNull(gone);
        HashSet<AreaObjectKey>? here = null;
        List<AreaAiNpc>? lit = null;
        HashSet<string>? dark = null;
        for (var i = 0; i < scene.Count; i++)
        {
            if (scene[i].Row.Scope != AreaScope.Context) continue;
            here ??= [.. named.Select(row => row.Key), .. group?.Companions.Select(companion => companion.Speaker.Row.Key) ?? []];
            if (here.Contains(scene[i].Row.Key) && !gone(scene[i].Entity)) (lit ??= []).Add(scene[i]);
            else (dark ??= new(StringComparer.Ordinal)).Add(scene[i].Entity);
        }
        return (lit ?? (IReadOnlyList<AreaAiNpc>)[], dark ?? (IReadOnlySet<string>)System.Collections.Frozen.FrozenSet<string>.Empty);
    }

    /// <summary>
    /// The rows a glow of its own kind (<see cref="AreaWispGlows"/>) may come from beside those of the window's sectors: the creatures <paramref name="named"/> and the companions of <paramref name="group"/>, each once. A companion's row has
    /// the cell its pose is counted from (<see cref="AreaCompanionGroup.Npcs"/>), so one from another map stands right too.
    /// </summary>
    public static IEnumerable<AreaObjectRecord> Rows(IEnumerable<AreaObjectRecord> named, AreaCompanionGroup? group)
    {
        ArgumentNullException.ThrowIfNull(named);
        return (group?.Npcs() ?? []).Select(npc => npc.Row with { WorldX = npc.Origin.X, WorldY = npc.Origin.Y }).Concat(named).DistinctBy(row => row.Key);
    }
}
