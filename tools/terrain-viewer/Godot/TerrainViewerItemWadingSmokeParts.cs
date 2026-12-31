using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The items' step of the native stage "wading" (ledger R6356-1 to R6356-4): a made item pushed from the shore into the water and back, two things the hero drops in the water and the pile they make, and what flies over the water in both settings.
public partial class ViewerToolsApp
{
    private const int WadingWeapon = 6050, WadingThing = 15100;

    private async Task<string> ItemWadingStepAsync(GameSessionOwner session, CellCoord shore, CellCoord water, Action<bool, string> require, Func<string, Task> picture)
    {
        var data = await TechSmokeDataAsync();
        var map = new SessionMapId(CurrentAreaMap);
        var rules = session.Rules.Mode;
        AreaDrawCommand Drawn(string entity, CellCoord cell, bool wet, bool flat = true)
        {
            SyncAreaInventory();
            SyncAreaGroundBodies();
            var body = _groundBodies.GetValueOrDefault(PlacedKey(CurrentAreaMap, entity));
            require(body is not null, $"{entity} is drawn at {cell}");
            var rows = !wet ? 0 : flat ? body!.Destination.Height : Math.Min(AreaScenePlan.WadingRows, body!.Destination.Height);
            require(body!.Phase == (flat ? 3 : 4) && (body.Sunk, body.WadeRows) == (wet, rows), $"{entity} flat={flat}: phase={body.Phase} sunk={body.Sunk} rows={body.WadeRows} on a tile with water={wet}");
            var chart = _readyArea!.Plan.Chart;
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(cell.X - chart.OriginX)), checked((int)(cell.Y - chart.OriginY)));
            require(body.Destination.Y + body.Hot!.Value.Y == tile.Y + 20 + (wet ? AreaOverlayPartRules.WadingShift : 0), $"{entity}'s anchor is at {body.Destination.Y + body.Hot.Value.Y}, its tile's at {tile.Y + 20}");
            return body;
        }
        async Task Picked(string entity, AreaDrawCommand body)
        {
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            await Look(new(checked((int)body.MapX), checked((int)body.MapY)));
            var found = 0; var at = body.Destination;
            for (var y = 0; y < at.Height; y += 2)
                for (var x = 0; x < at.Width; x += 2)
                    if (AreaObjectAtScreen(_canvas.GetGlobalTransformWithCanvas() * new Vector2(at.X + x + .5f, at.Y + y + .5f), roofs: false, spared: other => other != body.Identity, mask: 0) == body.Identity) found++;
            require(found > 0, $"{entity} is picked where it is drawn ({at})");
        }

        Task Look(CellCoord cell) => LookAtCellAsync(cell);
        var open = OpenWaterFrom(water);

        // A made weapon, pushed from the shore into the water and back again.
        var kind = PrototypeItems()?.Item(WadingWeapon)?.Kind;
        require(kind is not null, "the weapon's prototype reads");
        var made = session.CreateGroundItem(session.Version, kind!.Value, map, shore, AreaDropMapNow()!, DropOwner.PcSide);
        require(made is { Disposition: GameSessionDisposition.Changed, Item: not null }, $"an item was made on the ground: {made.Disposition} {made.Failure}");
        var item = made.Item!;
        foreach (var (cell, wet) in new[] { (shore, false), (open, true), (shore, false), (open, true) })
        {
            require(session.MoveGroundItem(session.Version, item, cell).Disposition != GameSessionDisposition.Rejected, $"the item is pushed to {cell}");
            await Picked(item, Drawn(item, cell, wet));
            await picture(wet ? "item-water" : "item-shore");
            if (!wet) continue;
            // The same item as it was drawn before it could wade, for the comparison only.
            _canvas!.SetAreaMovingBodies([AreaBodyStyleRules.Sink(Drawn(item, cell, true), false)]);
            await picture("item-water-dry");
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
        require(session.QueryObjectFlags(item).IsEmpty, "the session keeps no flag for it");
        require(session.MoveGroundItem(session.Version, item, shore).Disposition == GameSessionDisposition.Changed, "the item is pushed back out of the way");

        // What the hero drops where he stands in the water: one thing, then a second that makes a pile of both.
        string Drop()
        {
            var thing = TechSmokeGive(data, WadingThing);
            var facts = _inventoryHost!.GridMoveItem(session, thing, _areaKitGridMove);
            require(facts is not null, $"the item {thing} has grid facts");
            var dropped = session.DropHeroItem(session.Version, thing, facts!, _inventoryHost.ItemScripts(session), ItemTriggersNow());
            require(dropped.Disposition == GameSessionDisposition.Changed && dropped.DeclinedBy is null, $"the hero drops {thing}: {dropped.Disposition} {dropped.Failure}");
            return thing;
        }
        var one = Drop();
        var lies = session.QueryPlacedItems().Single(placed => placed.Entity == one).Cell;
        require(lies == water, $"it lies where the hero stands: {lies} {water}");
        await Picked(one, Drawn(one, lies, true));
        await picture("dropped-water");
        var two = Drop();
        var pile = session.QueryJunkPiles().FirstOrDefault(stands => stands.Items.Any(thing => thing.Entity == two));
        require(pile is not null, "the two things gathered in a junk pile");
        await Picked(pile!.Entity, Drawn(pile.Entity, pile.Cell, true, flat: false));
        await picture("pile-water");

        // What flies over the water: by the rule setting, asked of a projectile of the host standing over each tile.
        var flown = 0;
        try
        {
            foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
                foreach (var (from, wet) in new[] { (open, true), (shore, false) })
                {
                    session.SelectRules(mode);
                    var to = new CellCoord(from.X + 3, from.Y);
                    var projectile = new AreaProjectile
                    {
                        Shot = new(long.MaxValue), Owner = session, Map = CurrentAreaMap, Target = _readyArea!.Snapshot.Objects[0], Destination = to,
                        Art = PrototypeItems()!.Item(WadingWeapon)!.Art, Flight = ProjectileRules.Launch(from, to)!, State = new(false, true, 10),
                    };
                    require(ProjectileHost().Launch(projectile, from, null), "the projectile is launched");
                    SyncAreaProjectileBodies();
                    var body = _projectileBodies.Single().Value;
                    require(body.Sunk == (wet && mode == RuleMode.Original), $"the projectile over water={wet} in {mode} is drawn sunk={body.Sunk}");
                    await Look(from);
                    if (wet) await picture("flight-" + mode.ToString().ToLowerInvariant());
                    ProjectileHost().Finish(projectile, killRun: true);
                    flown++;
                }
        }
        finally { session.SelectRules(rules); SyncAreaProjectileBodies(); }
        return $"item={item} dropped={one} pile={pile.Entity} flown={flown}";
    }

    /// <summary>The camera at three times the size on a cell of the shown map.</summary>
    private async Task LookAtCellAsync(CellCoord cell)
    {
        var chart = _readyArea!.Plan.Chart;
        var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(cell.X - chart.OriginX)), checked((int)(cell.Y - chart.OriginY)));
        _camera!.ResetWorld(new Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 3);
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Water near <paramref name="water"/> but away from the hero in it, whose body would hide what lies there.</summary>
    private CellCoord OpenWaterFrom(CellCoord water)
    {
        var names = CueContent().Tiles!;
        return _readyArea!.Snapshot.Terrain.Where(t => names.IsWater(t.RawArt)).Select(t => new CellCoord(checked((int)t.WorldX), checked((int)t.WorldY)))
            .Where(c => Math.Max(Math.Abs(c.X - water.X), Math.Abs(c.Y - water.Y)) >= 3).DefaultIfEmpty(water).MinBy(c => Math.Abs(c.X - water.X) + Math.Abs(c.Y - water.Y));
    }
}
