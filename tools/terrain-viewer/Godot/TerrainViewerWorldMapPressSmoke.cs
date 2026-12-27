using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-5405 (a part of stage "bar"): the player's Map press while the world-map data are still read. The read is held back by a task the step ends itself, with the
// result the real read gave, so the step does not depend on the machine's speed. Prints outcomes only.
public partial class ViewerToolsApp
{
    /// <summary>Runs after the bar stage's own Map step (the data are read, the map opens here, no window is open). <paramref name="click"/> is the stage's click on a bar button.</summary>
    private async Task RunWorldMapPressSmokeAsync(Func<AreaBarButton, Task> click, Func<int, Task> frames)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-5405 native-smoke map-press FAIL " + why);
            throw new InvalidOperationException("ARC-UI-5405 map press smoke: " + why);
        }
        var read = _worldMapData!;
        TaskCompletionSource<AreaWorldMapDataLoad> Hold()
        {
            var held = new TaskCompletionSource<AreaWorldMapDataLoad>();
            _worldMapData = null; _worldMapDataTask = held.Task;
            return held;
        }
        async Task Closed(string why) { await frames(4); Require(_worldMapData is not null && !WorldMapOpen, why); }
        try
        {
            foreach (var key in new[] { false, true })
            {
                var name = key ? "W" : "Map";
                var held = Hold();
                if (key) InventoryKey(Key.W); else await click(AreaBarButton.Map);
                await frames(3);
                Require(!WorldMapOpen && _worldMapData is null, $"{name}: no map while the data are read");
                InventoryKey(Key.W); // the second press while waiting
                await frames(1);
                held.SetResult(read);
                for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until, 5_000);) await frames(1);
                Require(WorldMapOpen, $"the {name} press during the read opened the map when it ended: {_gameBarNotice ?? _worldMapStatus}");
                CloseWorldMapByPlayer();
                await Closed($"{name}: the second press did not open the map again");
            }

            var window = Hold();
            InventoryKey(Key.W); InventoryKey(Key.L);
            await frames(2);
            Require(LogbookOpen, "the logbook opened while the press waited: " + _logbookStatus);
            CloseLogbookByPlayer();
            window.SetResult(read);
            await Closed("a window opened meanwhile dropped the press");

            var combat = Hold();
            InventoryKey(Key.W);
            ToggleCombatMode();
            await frames(2);
            Require(HeroInCombatMode, "the hero entered combat mode while the press waited: " + _combatModeNotice);
            ToggleCombatMode();
            combat.SetResult(read);
            await Closed("combat mode begun meanwhile dropped the press");

            var bad = Hold();
            InventoryKey(Key.W);
            await frames(2);
            bad.SetResult(new(AreaWorldMapDataStatus.StackFailed, null, "smoke"));
            await Closed("a read that ended badly opened no map");
            Require(_worldMapStatus == "world-map data StackFailed (message 605)", "a read that ended badly refuses with its status: " + _worldMapStatus);
            await WorldMapRefusalAsync(605, () => InventoryKey(Key.W));
            _worldMapData = read;
            await RunBlockedSectorRefusalSmokeAsync();
            await RunWorldMapWalkSmokeAsync(click, frames, Require);
            GD.Print("ARC-UI-5405 native-smoke map-press PASS (Map button and W kept over the read, one window; dropped by a window, by combat mode and by a failed read)");
        }
        finally { _worldMapData = read; _worldMapDataTask = null; _worldMapStatus = null; }
    }
}
