using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The step of the native stage "wading" for what the session creates (ledger R6434-1 to R6434-3): a pool of blood, an upright scenery, a piece of a wall of fire (additive) and a laid trap's marker, each on the shore and in the water.
public partial class ViewerToolsApp
{
    private const int WadingTrapMarker = 26021;

    private async Task<string> CreatedWadingStepAsync(GameSessionOwner session, CellCoord shore, CellCoord water, Action<bool, string> require, Func<string, Task> picture)
    {
        var map = new SessionMapId(CurrentAreaMap);
        var open = OpenWaterFrom(water);
        var read = _createdPrototypeRead;
        require(read is not null && ExtraArt() is not null, "the module's prototypes and art read");
        int Prototype(Func<ObjectSoundFields, bool> fits) => _createdPrototypeNumbers.FirstOrDefault(number => ObjectSoundReader.ReadPrototype(read!, number).Fields is { } fields && fits(fields));
        var upright = Prototype(f => f.Type == SceneryType && (f.Flags & (FlatFlag | AreaHoverIndex.ClickThroughFlag)) == 0 && f.BlitFlags == 0 && !AreaDataOwner.NamesNoArt(f.CurrentArt) && f.CurrentArt >> 28 is not (1 or 3)
            && ExtraArt()!.Load(f.CurrentArt).Frame is { } art && art.Frame.Height is > 40 and < 160);
        var victim = Prototype(f => f.Type == Arcanum.Data.Combat.CombatFieldReader.NpcType);
        require(upright != 0 && victim != 0, $"the data holds an upright scenery ({upright}) and a critter ({victim})");

        // The body on its tile, by the kind of its prototype, and the same body as it was drawn before it could wade, for the comparison only.
        async Task Drawn(string name, string entity, CellCoord cell, bool wet, int offsetY = 0)
        {
            SyncAreaInventory();
            SyncAreaGroundBodies();
            var body = _groundBodies.GetValueOrDefault(PlacedKey(CurrentAreaMap, entity));
            require(body is { Hot: not null }, $"{name} {entity} is drawn at {cell}");
            var rows = !wet || body!.Additive ? 0 : body.Phase == 3 ? body.Destination.Height : Math.Min(AreaScenePlan.WadingRows, body.Destination.Height);
            require((body!.Sunk, body.WadeRows) == (wet, rows), $"{name} phase={body.Phase} additive={body.Additive} sunk={body.Sunk} rows={body.WadeRows} on a tile with water={wet}");
            var chart = _readyArea!.Plan.Chart;
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(cell.X - chart.OriginX)), checked((int)(cell.Y - chart.OriginY)));
            var anchor = body.Destination.Y + body.Hot!.Value.Y;
            require(anchor == tile.Y + 20 + offsetY + (wet ? AreaOverlayPartRules.WadingShift : 0), $"{name}'s anchor is at {anchor}, its tile's at {tile.Y + 20}, its own offset {offsetY}");
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            await LookAtCellAsync(cell);
            await picture($"{name}-{(wet ? "water" : "shore")}");
            if (!wet) return;
            _canvas.SetAreaMovingBodies([AreaBodyStyleRules.Sink(body, false)]);
            await picture(name + "-water-dry");
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }

        var kinds = new List<string>();
        foreach (var (cell, wet) in new[] { (shore, false), (open, true) })
        {
            // A critter that dies there leaves its pool, with the pixel offset it lay at; the critter itself is taken away.
            var critter = session.CreateObject(session.Version, SessionCreatedKind.Critter, victim, map, cell);
            require(critter.Object is not null, $"a critter was made: {critter.Disposition} {critter.Failure}");
            var killed = session.ApplyDamage(session.Version, SessionLifeTarget.Critter(critter.Object!.Entity, new LifeFacts(), default), new LifeDamage { HitPoints = 100000 });
            require(killed.Disposition == GameSessionDisposition.Changed, $"it died: {killed.Failure}");
            var left = session.LeaveBloodPool(session.Version, critter.Object.Entity, map, cell, 6, -4, default);
            require(left.Pool is not null, $"it left a pool: {left.Failure} {left.Refusal}");
            require(session.DestroyCreatedObject(session.Version, critter.Object.Entity).Disposition == GameSessionDisposition.Changed, "the critter is taken away");
            await Drawn("pool", left.Pool!.Entity, cell, wet, -4);

            foreach (var (name, prototype) in new[] { ("scenery", upright), ("fire", SummonWallFile), ("trap", WadingTrapMarker) })
            {
                var made = session.CreateObject(session.Version, SessionCreatedKind.Scenery, prototype, map, cell);
                require(made.Object is not null, $"{name} {prototype} was made: {made.Disposition} {made.Failure}");
                try
                {
                    await Drawn(name, made.Object!.Entity, cell, wet);
                    require(name != "fire" || _groundBodies[PlacedKey(CurrentAreaMap, made.Object.Entity)].Additive, "the piece of the wall of fire is additive");
                    kinds.Add($"{name}:{prototype}:{(wet ? "water" : "shore")}");
                }
                finally { session.DestroyCreatedObject(session.Version, made.Object!.Entity); }
            }
        }
        SyncAreaInventory();
        return $"pools=2 {string.Join(' ', kinds)}";
    }
}
