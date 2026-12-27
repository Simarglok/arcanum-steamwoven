using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The bodies that walk into the water and out of it: the rule is AreaWading's; this gives it the places of the frame and draws what it changed.
internal sealed partial class ViewerBodies
{
    private readonly AreaWading _wading = new();

    /// <summary>The body of an item that came to lie at this cell of the shown map (dropped, thrown, pushed, a junk pile), of a pool of blood or a scenery the session created there, or of a projectile over it: lowered and see-through in the water (<see cref="AreaWading.Lying"/>).</summary>
    internal AreaDrawCommand Lying(AreaDrawCommand command, CellCoord cell, TileSoundTable? tiles, uint data = 0) =>
        _scene.Area is { } area && tiles is not null ? AreaWading.Lying(command, data, AreaHeroGround.Sinkable(area.Snapshot, cell, tiles)) : command;

    /// <summary>Looks where the hero, the companions and the critters of the shown map stand and writes who wades; true when a body began or stopped (its style is then applied, the eye candy on it is the caller's).</summary>
    internal bool FollowWading(TileSoundTable? tiles)
    {
        if (_scene.Area is not { } area || _scene.Session is not { } session || _scene.CurrentMap != area.Snapshot.RuntimeMap || session.QueryActor().Map.RuntimeMap != area.Snapshot.RuntimeMap
            // Without the tile names (the sound catalogue was refused, which its loader reports) nobody begins or stops wading.
            || tiles is null) return false;
        var ai = _client.AiHost is { } host && ReferenceEquals(host.Session, session) ? host : null;
        var hero = _scene.Actor.Session is AreaGridSession grid ? _client.WorldCellCoord(grid) : (CellCoord?)null;
        var changed = _wading.Follow(session, area.Snapshot.RuntimeMap, AreaWading.Of(session, area.Snapshot.RuntimeMap, hero, _client.AreaCompanions, ai?.Movers, ai?.NowMs ?? 0),
            entity => unchecked((uint)(entity == SessionSpellCaster.Hero ? 0 : _client.CombatHost?.Fields(entity)?.Object.Flags ?? 0)), cell => AreaHeroGround.Sinkable(area.Snapshot, cell, tiles), entity => ai?.NpcCell(entity));
        if (changed) SyncAreaBodyStyles();
        return changed;
    }
}
