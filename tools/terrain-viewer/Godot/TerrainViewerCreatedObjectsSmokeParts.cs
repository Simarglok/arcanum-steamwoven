using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Godot;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerCreatedObjects.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-DEV-347 (E1-a) native observation (stage "created-scenery", only when named, with --hero, on a map window with the inventory active): the session creates a scenery and an eye-candy object by
    /// prototype next to the hero (two scenery prototypes of the module's data with art, found by a scan); the scenery is drawn at its cell and picked (its hover row is admitted, a click on it is no pickup),
    /// the eye-candy object is drawn and not picked; both are residents of the open map when its residency is open, are in the save, and are gone from the picture, the directory and the save once destroyed.
    /// A refused creation (a prototype that is none) leaves the session as it was. The map's own state is left as it was.
    /// </summary>
    private async Task RunAreaCreatedSceneryStageAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || !InventoryActive || ExtraArt() is not { } art || _createdPrototypeRead is null)
        { GD.Print("ARC-DEV-347 native-smoke created-scenery SKIP (needs --hero, an area session, the inventory and the module's content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-347 created-scenery smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_CREATED_SCENERY_SMOKE_FAILED");
        }
        var runtimeMap = area.Snapshot.RuntimeMap;
        var map = new SessionMapId(CurrentAreaMap);
        var prototypes = new List<int>();
        int? clickThrough = null;
        foreach (var number in _createdPrototypeNumbers)
        {
            // The first needs a pickable scenery (the click-through flag clear); the second any scenery with art, for the eye-candy object.
            if (ObjectSoundReader.ReadPrototype(_createdPrototypeRead, number).Fields is { Type: SceneryType } fields && !AreaDataOwner.NamesNoArt(fields.CurrentArt) && fields.CurrentArt >> 28 is not (1 or 3)
                && art.Load(fields.CurrentArt).Frame is not null && (prototypes.Count > 0 || (fields.Flags & AreaHoverIndex.ClickThroughFlag) == 0))
                prototypes.Add(number);
            if (prototypes.Count == 2 && clickThrough is not null) break;
            if (clickThrough is null && ObjectSoundReader.ReadPrototype(_createdPrototypeRead, number).Fields is { Type: SceneryType } through && (through.Flags & AreaHoverIndex.ClickThroughFlag) != 0
                && !AreaDataOwner.NamesNoArt(through.CurrentArt) && through.CurrentArt >> 28 is not (1 or 3) && art.Load(through.CurrentArt).Frame is not null)
                clickThrough = number;
        }
        if (prototypes.Count < 2) { GD.Print($"ARC-DEV-347 native-smoke created-scenery NONE (the module's data holds {prototypes.Count} scenery prototypes with art, 2 needed)"); return; }
        if (HeroPoolPlace() is not { } hero) { GD.Print("ARC-DEV-347 native-smoke created-scenery SKIP (the hero has no committed cell)"); return; }

        // ARC-RES-101: the Summon prototypes (file numbers 4049 to 4054 and 4070: cloud, force, fire and stone walls, fog, ice, the flash) as the module's data holds them: what the viewer reads of each, said for the
        // record (a 1 x 1 invisible art that does not load is reported here and is not drawn).
        foreach (var number in new[] { 4049, 4050, 4051, 4052, 4053, 4054, 4070 })
        {
            var read = ObjectSoundReader.ReadPrototype(_createdPrototypeRead, number);
            var frame = read.Fields is { } f && !AreaDataOwner.NamesNoArt(f.CurrentArt) && f.CurrentArt >> 28 is not (1 or 3) ? art.Load(f.CurrentArt) : null;
            GD.Print($"ARC-DEV-347 created-scenery summon-prototype={number} type={read.Fields?.Type.ToString() ?? "-"} flags=0x{read.Fields?.Flags ?? 0:X} art=0x{read.Fields?.CurrentArt ?? 0:X8} usable={CreatedPrototype(number) is not null} frame={frame?.Status.ToString() ?? "-"} {frame?.Detail}");
        }

        async Task Settle()
        {
            for (var i = 0; i < 3; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); SyncAreaInventory(); }
        }
        var heldBefore = session.QueryCreatedObjects(map).Count;
        // A refused creation: no prototype (number 0). The session is as it was.
        var bad = session.CreateObject(session.Version, SessionCreatedKind.Scenery, 0, map, hero.Cell);
        Require(bad.Disposition == GameSessionDisposition.Rejected && bad.Failure == GameSessionFailure.InvalidCreatedObject, $"a creation with no prototype is refused: {bad.Disposition} {bad.Failure}");
        Require(session.QueryCreatedObjects(map).Count == heldBefore, "a refused creation leaves nothing");

        var scenery = session.CreateObject(session.Version, SessionCreatedKind.Scenery, prototypes[0], map, new CellCoord(hero.Cell.X + 2, hero.Cell.Y), 0, 0).Object;
        var candy = session.CreateObject(session.Version, SessionCreatedKind.EyeCandy, prototypes[1], map, new CellCoord(hero.Cell.X + 3, hero.Cell.Y), 5, -3).Object;
        try
        {
            Require(scenery is not null && candy is not null, "the session created a scenery and an eye-candy object");
            await Settle();
            var sceneryKey = PlacedKey(runtimeMap, scenery!.Entity);
            var candyKey = PlacedKey(runtimeMap, candy!.Entity);
            Require(_groundBodies.TryGetValue(sceneryKey, out var sceneryBody) && sceneryBody.MapX == scenery.Cell.X && sceneryBody.MapY == scenery.Cell.Y, "the scenery is drawn at its cell");
            Require(_groundBodies.TryGetValue(candyKey, out var candyBody) && candyBody.MapX == candy.Cell.X && candyBody.MapY == candy.Cell.Y, "the eye-candy object is drawn at its cell");
            Require(_groundOnly.TryGetValue(sceneryKey, out var picked) && picked.Entity == scenery.Entity && picked.Row.Type == SceneryType && picked.Row.PrototypeNumber == scenery.Prototype, "the scenery is picked under its row");
            Require(!_groundOnly.ContainsKey(candyKey), "the eye-candy object is not picked");
            Require(HoverIndex() is { } index && index.Contains(sceneryKey) && !index.Contains(candyKey), "the hover index holds the scenery's row and not the eye-candy object's");
            Require(HoverIndex()!.Name(sceneryKey)?.Contains("FieldUnresolved", StringComparison.Ordinal) != true, "the scenery has its prototype's name, or none: " + HoverIndex()!.Name(sceneryKey));
            Require(AreaInventoryTargetOf(sceneryKey) is null, "a click on the scenery is no pickup");
            var directory = session.QueryObject(scenery.Entity);
            Require(directory is { Origin: SessionObjectOrigin.Scenery, Place: SessionObjectPlace.Ground } && directory.Cell == scenery.Cell && directory.Map == map, "the directory finds the scenery");
            var residents = session.QueryResidents(map);
            GD.Print($"ARC-DEV-347 created-scenery residency={residents.Status}");
            if (residents.Status == ResidencyStatus.Open)
                Require(residents.Residents.Any(r => r.Entity == scenery.Entity && r.Origin == SessionResidentOrigin.Created) && residents.Residents.Any(r => r.Entity == candy.Entity),
                    "the created objects are residents of the open map");
            var saved = GameSessionSnapshotCodec.Encode(session.Capture());
            Require(saved.Contains($"\"entity\":\"{scenery.Entity}\",\"kind\":0,\"prototype\":{scenery.Prototype}", StringComparison.Ordinal)
                && saved.Contains($"\"entity\":\"{candy.Entity}\",\"kind\":1,\"prototype\":{candy.Prototype}", StringComparison.Ordinal), "the save holds both objects");
            GD.Print($"ARC-DEV-347 created-scenery scenery={scenery.Entity}/{scenery.Prototype} candy={candy.Entity}/{candy.Prototype} cell={scenery.Cell.X},{scenery.Cell.Y}");

            // A click-through scenery (when the data has one with art) is drawn and not picked: its row carries the flag the hover index reads.
            if (clickThrough is { } through)
            {
                var seen = session.CreateObject(session.Version, SessionCreatedKind.Scenery, through, map, new CellCoord(hero.Cell.X + 4, hero.Cell.Y), 0, 0, SessionCreatedObject.SummonedFlag, SessionEventKinds.PlayerEntity, 1).Object;
                Require(seen is not null, "a click-through scenery is created");
                await Settle();
                var seenKey = PlacedKey(runtimeMap, seen!.Entity);
                Require(_groundBodies.ContainsKey(seenKey) && _groundOnly.TryGetValue(seenKey, out var seenRow) && AreaHoverIndex.ClickThrough(seenRow.Row), $"the click-through scenery {through} is drawn and its row says click-through");
                Require(session.DestroyCreatedObjects(session.Version, [seen.Entity, scenery.Entity]).Objects.Count == 2, "a list of objects is destroyed in one step");
                Require(session.DestroyCreatedObject(session.Version, scenery.Entity).Disposition == GameSessionDisposition.NoChange, "the scenery in that list is gone");
                GD.Print($"ARC-DEV-347 created-scenery click-through={through}");
            }
            else Require(session.DestroyCreatedObject(session.Version, scenery.Entity).Disposition == GameSessionDisposition.Changed, "the scenery is destroyed");
            Require(session.DestroyCreatedObject(session.Version, candy.Entity).Disposition == GameSessionDisposition.Changed, "the eye-candy object is destroyed");
            await Settle();
            Require(!_groundBodies.ContainsKey(sceneryKey) && !_groundBodies.ContainsKey(candyKey) && !_groundOnly.ContainsKey(sceneryKey), "neither is drawn or picked once destroyed");
            Require(session.QueryObject(scenery.Entity) is null && session.QueryObject(candy.Entity) is null, "the directory knows neither once destroyed");
            Require(!GameSessionSnapshotCodec.Encode(session.Capture()).Contains($"\"entity\":\"{scenery.Entity}\"", StringComparison.Ordinal), "the save holds neither once destroyed");
            GD.Print("ARC-DEV-347 native-smoke created-scenery PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = runtimeMap, Scenery = prototypes[0], EyeCandy = prototypes[1],
                Residency = residents.Status.ToString() }));
        }
        finally
        {
            foreach (var made in new[] { scenery, candy })
                if (made is not null && session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
        }
    }
}
