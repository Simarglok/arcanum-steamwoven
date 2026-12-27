using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Godot;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-RENDER-041: the pool prototype's current art (4048, read when the content stack opens; null when it does not read), the
    // recorded deaths (critter, death time) already seen on the shown map and session, and the world time each pool this view left
    // started its frames at (a pool the view did not see left shows its last frame).
    private protected uint? _bloodPoolArt;
    private protected object? _bloodPoolDeathStamp, _bloodPoolDeathBaseline;
    private HashSet<(string Critter, long DeathMs)> _bloodPoolDeaths = [];
    private protected readonly Dictionary<string, long> _bloodPoolStarts = new(StringComparer.Ordinal);
    // ARC-DEV-163: the pools this view saw left (a start is dropped from _bloodPoolStarts when the pool has played to its last frame); the smoke asks it.
    private protected readonly HashSet<string> _bloodPoolSeen = new(StringComparer.Ordinal);
    private protected (int Frames, int FramesPerSecond)? _bloodPoolTiming;
    private protected HashSet<AreaObjectKey> _bloodPoolKeys = [];
    private const int OffsetXSlot = 2, OffsetYSlot = 3;

    /// <summary>
    /// ARC-RENDER-041: a death the view sees recorded on the shown map leaves a pool of blood (0x42FED0 → 0x432D90, ledger BP1–BP7):
    /// a critter standing on the map (its own NPC, a companion carried here, a created one) lies at the cell its body is drawn on (a companion's or an AI walker's cell, with no pixel offset; else its recorded or
    /// map cell and offsets), the hero at its committed cell. The deaths recorded when the map and session were first seen leave none
    /// (they were before this view, or a save that predates pools). The NPC's flags come from its map data and the hero's are none; the session lays the
    /// flags it wrote on the critter (stoned, undead, elemental) over them when it leaves the pool (ARC-COMBAT-1928). As the original (0x42FED0 runs when the dying goal has played its
    /// frames), a death leaves its pool when its dying animation has played (ARC-RENDER-040, <see cref="DyingPending"/>; the hero's is
    /// its fall). A refusal or failure is said once.
    /// </summary>
    private void LeaveBloodPoolsForNewDeaths()
    {
        if (_readyArea is not { } area || _areaSession is not { } session || _inventoryHost is null || !AttackMapActive) return;
        // ARC-RENDER-040: a death the fallen bodies have not seen yet starts its dying animation first.
        var fallenBefore = _fallenBodies;
        SyncAreaCombatBodies();
        if (!ReferenceEquals(fallenBefore, _fallenBodies)) _canvas?.SetAreaMovingBodies(AreaMovingCommands());
        var now = WorldMilliseconds();
        var stamp = (ObjectMark.Of(area), ObjectMark.Of(session), session.Version.Revision, CurrentAreaMap, DyingPendingStamp(CurrentAreaMap, now));
        if (Equals(stamp, _bloodPoolDeathStamp)) return;
        _bloodPoolDeathStamp = stamp;
        var deaths = new List<(string Critter, long DeathMs, Func<(CellCoord Cell, int OffsetX, int OffsetY, BloodPoolFacts Facts)?> Where)>();
        if (session.QueryLife(SessionLifeTarget.Hero).View is { Record.DeathTimeMs: { } heroDeath })
            deaths.Add((SessionEventKinds.PlayerEntity, heroDeath, HeroPoolPlace));
        // ARC-RENDER-5824, ARC-WORLD-5877 (0x432D90 takes any critter): a companion carried here and a created critter leave one too; a death on another map is only noted.
        foreach (var (critter, death) in session.QueryCritterDeaths()) deaths.Add((critter, death, () => NpcPoolPlace(critter)));
        var baseline = (ObjectMark.Of(area), ObjectMark.Of(session), CurrentAreaMap);
        if (!Equals(baseline, _bloodPoolDeathBaseline))
        {
            _bloodPoolDeathBaseline = baseline;
            _bloodPoolDeaths = deaths.Select(d => (d.Critter, d.DeathMs)).ToHashSet();
            _bloodPoolStarts.Clear(); _bloodPoolSeen.Clear();
            return;
        }
        foreach (var (critter, deathMs, where) in deaths)
        {
            if (_bloodPoolDeaths.Contains((critter, deathMs)) || DyingPending(CurrentAreaMap, critter, now)) continue;
            _bloodPoolDeaths.Add((critter, deathMs));
            if (critter != SessionEventKinds.PlayerEntity && KnownObjects()?.StandsHere(critter) != true) continue;
            if (where() is not var (cell, offsetX, offsetY, facts))
            {
                GD.Print($"ARC-RENDER-041 blood-pool critter={critter} not left: no cell");
                continue;
            }
            var left = session.LeaveBloodPool(session.Version, critter, new SessionMapId(CurrentAreaMap), cell, offsetX, offsetY, facts);
            if (left.Disposition == GameSessionDisposition.Changed && left.Pool is { } pool) { _bloodPoolStarts[pool.Entity] = WorldMilliseconds(); _bloodPoolSeen.Add(pool.Entity); }
            GD.Print($"ARC-RENDER-041 blood-pool critter={critter} disposition={left.Disposition} failure={left.Failure} refusal={left.Refusal}"
                + (left.Pool is { } p ? $" entity={p.Entity} cell={p.Cell.X},{p.Cell.Y} offset={p.OffsetX},{p.OffsetY}" : ""));
        }
    }

    // Where the hero lies: its committed cell, the pixel offset an interrupted push left it at (ARC-RENDER-5593), no critter flags (null without the hero's grid).
    private protected (CellCoord Cell, int OffsetX, int OffsetY, BloodPoolFacts Facts)? HeroPoolPlace()
    {
        if (_worldActor.Session is not AreaGridSession hero) return null;
        var world = hero.Chart.ToWorld(hero.State.CommittedCell);
        var cell = new CellCoord(checked((int)world.X), checked((int)world.Y));
        return (cell, _worldActor.Rest.X, _worldActor.Rest.Y, new BloodPoolFacts(0, 0, 0, TileBlocks(cell), _gameSettings.ViolenceFilter));
    }

    // Where a critter of the shown map lies and what its data says (null when its row or fields do not read).
    private protected (CellCoord Cell, int OffsetX, int OffsetY, BloodPoolFacts Facts)? NpcPoolPlace(string entity)
    {
        if (KnownObjects() is not { } known || known.Critter(entity) is not { WorldX: { } x, WorldY: { } y } row || _combatHost?.Fields(entity) is not { } fields) return null;
        var moved = AreaCompanionCommands()?.FirstOrDefault(c => c.Identity == row.Key) ?? AiMoverCommands().FirstOrDefault(c => c.Identity == row.Key);
        // The row of a companion carried here has the cell of its home map: the body lies where the session recorded it.
        var recorded = moved is null ? known.Place(entity) : null;
        var cell = moved is not null ? new CellCoord(moved.MapX, moved.MapY) : recorded?.Cell ?? new CellCoord(checked((int)x), checked((int)y));
        // ARC-RENDER-5144: an NPC only turned still has its map data's offset; one that walked has none.
        (int X, int Y) rest = _aiHost?.Movers.Of(entity) is { } mover && mover.Key == row.Key ? mover.Rest : _areaCompanions?.Companions.FirstOrDefault(c => c.Key == row.Key)?.Rest ?? (0, 0);
        var offsetX = moved is null ? recorded?.OffsetX ?? (int)(Number(row, OffsetXSlot) ?? 0) : rest.X;
        var offsetY = moved is null ? recorded?.OffsetY ?? (int)(Number(row, OffsetYSlot) ?? 0) : rest.Y;
        return (cell, offsetX, offsetY, new BloodPoolFacts(fields.Critter?.Flags ?? 0, fields.Critter?.Flags2 ?? 0, fields.Object.SpellFlags, TileBlocks(cell), _gameSettings.ViolenceFilter));
    }

    // 0x4D7110 on the step evidence: a tile it settles as not open blocks; one it cannot speak for does not (the critter stood there).
    private bool TileBlocks(CellCoord cell) => _worldActor.Session is AreaGridSession grid &&
        grid.Snapshot.Terrain(new AreaStepCell(cell.X, cell.Y)) is { Coverage: CardinalTraversalCoverage.Supported, Disposition: not CardinalTraversalDisposition.Open };

    /// <summary>The frame of each pool still playing its frames, for the ground bodies' stamp (null when none plays); a pool that has
    /// reached its last frame stops playing.</summary>
    private string? BloodPoolFramesStamp()
    {
        if (_bloodPoolStarts.Count == 0) return null;
        if (_bloodPoolTiming is not { } timing) return $"unread:{_bloodPoolStarts.Count}";
        var now = WorldMilliseconds();
        int FrameOf(long start) => BloodPoolRules.Frame(now - start, timing.Frames, timing.FramesPerSecond);
        foreach (var (entity, start) in _bloodPoolStarts.ToArray())
            if (FrameOf(start) >= timing.Frames - 1) _bloodPoolStarts.Remove(entity);
        return _bloodPoolStarts.Count == 0 ? null
            : string.Join('|', _bloodPoolStarts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}:{FrameOf(p.Value)}"));
    }

    /// <summary>ARC-RENDER-041: each pool of blood lying on the shown map, drawn flat at its cell with its critter's pixel offsets from the
    /// pool prototype's art: the frame <see cref="BloodPoolRules.Frame"/> gives since the view left it, else its last frame. It is not
    /// hovered or picked (the prototype is clicked through).</summary>
    private void AddBloodPoolBodies(AreaLoadResult area, Dictionary<AreaObjectKey, AreaDrawCommand> bodies, Func<uint, string, AreaExtraFrame?> frameOf)
    {
        _bloodPoolKeys = [];
        if (_areaSession is not { } session) return;
        var pools = session.QueryBloodPools(new SessionMapId(CurrentAreaMap));
        if (pools.Count == 0) return;
        if (ExtraArt() is null || _bloodPoolArt is not { } art || frameOf(art, "blood-pool") is not { } first)
        {
            if (_groundReported.Add("nopool:")) GD.Print("ARC-RENDER-041 blood-pool not drawn: no pool art");
            return;
        }
        var frames = Math.Clamp(first.FramesPerGroup, 1, 32);
        _bloodPoolTiming = (frames, first.FramesPerSecond);
        var now = WorldMilliseconds();
        var tiles = CueContent().Tiles;
        foreach (var pool in pools)
        {
            var index = _bloodPoolStarts.TryGetValue(pool.Entity, out var start)
                ? BloodPoolRules.Frame(now - start, frames, first.FramesPerSecond) : frames - 1;
            if (frameOf(WithSceneryFrame(art, index), "blood-pool") is not { } frame) continue;
            var key = PlacedKey(area.Snapshot.RuntimeMap, pool.Entity);
            _bloodPoolKeys.Add(key);
            var command = AreaScenePlan.Place(area.Plan.Chart, key, frame.Visual, pool.Cell.X, pool.Cell.Y, true);
            var at = command.Destination;
            // The creation asks the pool's tile like any other object's (0x442260, ledger R6434-1); the offsets given after it ask nothing.
            bodies[key] = _bodies.Lying(command with { Destination = new(checked(at.X + pool.OffsetX), checked(at.Y + pool.OffsetY), at.Width, at.Height) }, pool.Cell, tiles);
        }
    }

    // A scenery art id at another frame (bits 14..18, AreaObjectArt).
    private protected static uint WithSceneryFrame(uint aid, int frame) => (aid & ~(31u << 14)) | ((uint)Math.Clamp(frame, 0, 31) << 14);
}
