using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (stage "waiting-inventory", only when named, with --hero and --debug-mode, on a main-map window with a map exit: the Crash Site), with the AI host on as in play: a creature with goods is made in the
    // very frame the hero uses an exit, so no AI frame comes between. The game is saved on the other map, loaded, and the creature has its goods there and after the way back. On the way out the item data is loaded; on the way
    // back a second creature is made while the item data still loads.
    private async Task RunAreaWaitingInventorySmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-6874 waiting-inventory smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WAITING_INVENTORY_FAILED");
        }
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || _createdPrototypeRead is null || RestockHostNow() is null) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _mapTransfers is null || _createdPrototypeRead is not { } read || RestockHostNow() is not { } restock)
        { GD.Print("ARC-WORLD-6874 native-smoke waiting-inventory NONE (needs --hero, an area session, the item data and a window of a map with exits)"); return; }
        // The first critter prototype whose inventory source always gives something.
        var prototype = Enumerable.Range(1, 40000).Select(n => n + AreaPrototypeItems.PrototypeOffset).FirstOrDefault(number =>
            CreatedObjectRows.Critter(read, number, SessionCreatedObject.CritterPrefix + "1", CurrentAreaMap, 0, 0).Row is { } row
            && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter?.InventorySource is { } source and not 0
            && restock.Set(source).Set is { } set && (set.MinCoins > 0 || set.Lines.Any(line => line.Rate >= 100)));
        if (prototype == 0) { GD.Print("ARC-WORLD-6874 native-smoke waiting-inventory NONE (no critter prototype with a sure inventory)"); return; }
        var home = CurrentAreaMap;
        var (simulatedFocus, focused, testTime, aiBefore, library) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke, _saveLibraryForSelfTest);
        var saves = ViewerAutomatedStorage.TempFolder("arc-world-6874-");
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        void Frames(int count) { for (var i = 0; i < count; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); } }
        string[] Goods(string entity, int map) =>
            [.. (_areaSession!.QueryMapInventory(new(map))?.Holders.FirstOrDefault(h => h.Entity == entity)?.Items ?? []).Select(item => item.Entity).Order(StringComparer.Ordinal)];
        async Task<(string Entity, string[] Goods)> LeaveBehind(string when, bool toHome, bool dataLoads)
        {
            var left = CurrentAreaMap;
            var loaded = _barterData;
            string? made = null;
            var used = await UseMapExitAsync(site => site.DestinationRuntime == home == toHome, () =>
            {
                var hero = HeroPoolPlace()!.Value.Cell;
                made = _areaSession!.CreateCritterNear(_areaSession.Version, prototype, new(left), new(hero.X, hero.Y), AreaDropMapNow()!).Object?.Entity;
                Require(made is not null, when + ": a creature is made");
                QueueCreatedInventory(made!);
                if (dataLoads)
                {
                    _barterData = null;
                    _barterDataTask = Task.Run(async () => { await Task.Delay(400); return loaded!.Value; });
                }
                return Task.CompletedTask;
            });
            Require(used is not null, when + ": the map has a usable exit");
            Frames(3);
            Require(CurrentAreaMap != left && _areaSession!.QueryCreatedObject(made!)?.Map.RuntimeMap == left, when + ": the hero is on the other map and the creature on the one he left");
            QuickSave();
            Require(System.IO.Directory.EnumerateFiles(saves, "*", System.IO.SearchOption.AllDirectories).Any() && _quickSaveStatus?.Contains("quick saved", StringComparison.Ordinal) == true,
                $"{when}: the save on the other map is accepted: {_quickSaveStatus}");
            var goods = Goods(made!, left);
            Require(goods.Length > 0, when + ": the creature has its goods");
            var before = _areaSession;
            QuickLoad();
            // The loaded session lists the goods of a map once it was shown: they are compared after the way back.
            Require(!ReferenceEquals(_areaSession, before) && _areaSession!.QueryCreatedObject(made!) is not null, $"{when}: the loaded game has the creature: {_quickSaveStatus}");
            Frames(3);
            GD.Print($"ARC-WORLD-6874 waiting-inventory {when}: creature={made} prototype={prototype} map={left} goods={goods.Length} {_quickSaveStatus}");
            return (made!, goods);
        }
        try
        {
            _saveLibraryForSelfTest = new(saves);
            _aiForSmoke = true;
            var first = await LeaveBehind("on the way out", toHome: false, dataLoads: false);
            var away = CurrentAreaMap;
            var second = await LeaveBehind("on the way back, the item data loading", toHome: true, dataLoads: true);
            Require(Goods(first.Entity, home).SequenceEqual(first.Goods), "the first creature has the same goods after the way back");
            Require(await UseMapExitAsync(site => site.DestinationRuntime == away) is not null, "the exit is used again");
            Frames(3);
            Require(Goods(second.Entity, away).SequenceEqual(second.Goods), "the second creature has the same goods after the way back");
            foreach (var entity in new[] { first.Entity, second.Entity })
                Require(_areaSession!.DestroyCreatedObject(_areaSession.Version, entity).Disposition == GameSessionDisposition.Changed, "it is taken out of the stage: " + entity);
            Frames(1);
            Require(await UseMapExitAsync(site => site.DestinationRuntime == home) is not null, "an exit leads back");
            Frames(1);
            GD.Print("ARC-WORLD-6874 native-smoke waiting-inventory PASS " + System.Text.Json.JsonSerializer.Serialize(new { Home = home, Away = away, Prototype = prototype, Goods = new[] { first.Goods.Length, second.Goods.Length } }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null;
            _saveLibraryForSelfTest = library;
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
