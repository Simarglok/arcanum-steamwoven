using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The part of the stage "pad-target" for the names of what is near: at the things and as a list, both on the original's map, with the mark at the one in focus; they go with the view, the filters hold
    /// what they say, B leaves the target as it was and A acts on the one in focus.</summary>
    /// <param name="stand">Puts the hero beside a thing of the map; false when he cannot stand there.</param>
    private async Task PadNamesAsync(AreaObjectKey talker, IReadOnlyList<AreaObjectRecord> rows, Func<AreaObjectRecord, bool> stand, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task> picture, Action<bool, string> require)
    {
        var world = _pad._world;
        static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
        string About() => $"{StackText()}, near {world.Near?.Count}, list {_pad.Names?.ListBox}, focus {_pad.Names?.Marked?.SourceIndex}, target {world.Target?.Key.SourceIndex}";
        PadElement[] Entries() => [.. _pad.Names!.Elements().Where(element => element.Kind == PadElementKind.Entry && element.TakesFocus)];
        void Check(string when)
        {
            require(_pad.Names is not null && world.Near is { Count: > 0 }, $"{when}: the names lie over the world: {About()}");
            var (names, near) = (_pad.Names!, world.Near!);
            require(near.All(thing => thing.Name == HoverIndex()!.Name(thing.Key) || thing.Name == "Something"), $"{when}: the names are those of the game");
            require(names.Marked is { } marked && world.Target?.Key == marked && PadRingFault(marked) is null, $"{when}: the one in focus is marked: {(names.Marked is { } key ? PadRingFault(key) : null)} {About()}");
            var shown = names.Elements().Where(element => !element.Hidden).ToArray();
            var hud = world.Hud.Concat(PadWorldPage.HudPlaces).ToArray();
            require(!shown.Any(element => hud.Any(box => Meet(box, element.Box))), $"{when}: nothing covers the HUD: {string.Join(" ", shown.Select(element => $"{element.Id} {element.Box}"))}");
            if (names.ListBox is { } list) { require(world.Target!.Name.Length == 0 || world.Free.Right <= list.X, $"{when}: the plate of the marked one has its place beside the list"); return; }
            var boxes = Entries().Select(element => element.Box).ToArray();
            require(boxes.Length == near.Count && near.Count <= PadNamesPage.Most, $"{when}: {boxes.Length} names for {near.Count} things");
            for (var i = 0; i < boxes.Length; i++) for (var k = i + 1; k < boxes.Length; k++) require(!Meet(boxes[i], boxes[k]), $"{when}: no name covers another");
        }
        // The people nearest to the talker first, so the window of the map seldom moves.
        var home = SmokeChartCellOf(rows.First(row => row.Key == talker));
        long Far(AreaObjectRecord row) { var cell = SmokeChartCellOf(row); return Math.Max(Math.Abs(cell.X - home.X), Math.Abs(cell.Y - home.Y)); }
        async Task OpenAtThings()
        {
            // frames: each round is one place and two presses on the stage's own clock
            foreach (var row in rows.Where(row => row.Type == AreaHoverIndex.NpcType).OrderBy(Far).Take(12))
            {
                if (!stand(row)) continue;
                await frames(2);
                if (!world.HasNear) continue;
                await press(JoyButton.DpadUp);
                if (_pad.Names is { ListBox: null } && world.Near!.Count >= 2) return;
                await press(JoyButton.B);
            }
            require(false, "beside one of the people the names stand at the things");
        }

        await OpenAtThings(); Check("names"); await picture("names");
        var before = world.Target!.Key;
        await press(JoyButton.RightShoulder);
        require(world.Target?.Key != before, "RB goes to the next name: " + About()); Check("the next name");
        await press(JoyButton.LeftShoulder);
        require(world.Target?.Key == before, "and LB back: " + About());

        // The view moves, and the names with it.
        var at = Entries().ToDictionary(element => element.Id, element => element.Box);
        _camera!.ResetWorld(WorldAnchor + new Vec2(0, 30), WorldViewport, 1); await frames(2);
        require(Entries().Any(element => at.TryGetValue(element.Id, out var was) && element.Box.Y < was.Y), "the names go with the view");

        // Of the sticks the right one alone reaches the world, and it goes on when the names close; the left one waits until it is let go.
        IntentFrame Sticks(bool left, bool right) => _pad.Sticks(new(right ? new(1, 0) : default, left ? new(1, 0) : default, false, false, false, false, false, false, false, 0, 0, default, true, "smoke")
        { ActorActive = left, CameraActive = right, SourceDeviceId = SimulatedPadId });
        require(Sticks(true, true) is { ActorActive: false, CameraActive: true, CameraPan.X: 1, Movement.X: 0 }, "under the names the right stick moves the view and the left one not the hero");
        // Another window of the map: the names wait for it with their focus. Another map takes them away.
        var kept = _pad.Names!.Marked;
        _pad.LeaveMap(windowMove: true); await frames(2);
        require(_pad.Names?.Marked == kept && world.Target?.Key == kept, "a window move keeps the names and the focus: " + About());

        var times = new double[200];
        for (var i = 0; i < times.Length; i++) { var start = Stopwatch.GetTimestamp(); _pad.FollowWorld(.01); times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
        Array.Sort(times);
        await press(JoyButton.B);
        require(_pad.Names is null && _pad.Layers.Top is PadWorldPage, "B closes the names: " + About());
        require(Sticks(true, true) is { ActorActive: false, CameraActive: true }, "the view goes on, the hero waits");
        require(Sticks(false, true) is { CameraActive: true } && Sticks(true, true).ActorActive, "and walks when the left stick was let go");
        await press(JoyButton.DpadUp);
        require(_pad.Names is not null, "the names are back");
        _pad.LeaveMap(windowMove: false);
        require(_pad.Names is null, "another map takes the names away");
        await frames(2);

        // More than six: things laid on the ground around the talker, and taken out of the game again.
        var session = _areaSession!;
        require(stand(rows.First(row => row.Key == talker)), "the hero stands at the talker");
        var data = await TechSmokeDataAsync();
        session.AttachItemWeights(data.WeightOf);
        var made = new List<string>();
        var middle = session.QueryActor().Cell;
        var prototypes = Enumerable.Range(15000, 200).Where(prototype => data.Kind(prototype) is { } kind && kind.Type != SessionItemType.Ammo).Take(12).ToArray();
        (int X, int Y)[] places = [(2, 0), (-2, 0), (0, 2), (0, -2), (2, 2), (-2, -2), (3, -2), (-2, 3), (4, 0), (0, 4), (-4, 1), (1, -4)];
        for (var i = 0; i < Math.Min(places.Length, prototypes.Length); i++)
            if (session.CreateGroundItem(session.Version, data.Kind(prototypes[i])!.Value, new SessionMapId(CurrentAreaMap), new(middle.X + places[i].X, middle.Y + places[i].Y), AreaDropMapNow()!, DropOwner.PcSide).Item is { } item) made.Add(item);
        SyncAreaInventory(); PublishWorldSelection(); await frames(3);
        await press(JoyButton.DpadUp);
        require(_pad.Names?.ListBox is not null && world.Near!.Count > PadNamesPage.Most, $"with {made.Count} things laid around the names are a list: {About()}");
        Check("list"); await picture("names-list");
        var all = Entries().Length;
        require(all == world.Near!.Count, $"the list has all {world.Near.Count} things: {all}");
        PadNearKind[] kinds = [.. new[] { PadNearKind.Person, PadNearKind.DoorOrChest, PadNearKind.Thing, PadNearKind.Other }.Where(kind => world.Near!.Any(thing => thing.Kind == kind))];
        PadNearKind Held() => world.Near!.First(thing => thing.Key == _pad.Names!.Marked).Kind;
        require(_pad.Names!.Elements().Any(element => element.Id == $"group {Held()}"), $"the group of the one in focus has its word: {Held()}");
        // frames: one press of RB for each group of the list
        for (var i = 0; i < kinds.Length && kinds.Length > 1; i++)
        {
            var from = Array.IndexOf(kinds, Held());
            await press(JoyButton.RightShoulder);
            require(Held() == kinds[(from + 1) % kinds.Length], $"RB goes to the next group: {Held()} after {kinds[from]}");
        }
        // What is gone from the game is gone from the names.
        var crowd = world.Near!.Count;
        foreach (var item in made) session.DestroyItem(session.Version, item, new(1, 0, 0, false));
        SyncAreaInventory(); PublishWorldSelection(); await frames(3);
        require(world.Near!.Count < crowd && Entries().Length == Math.Max(1, world.Near.Count) && _pad.Names!.ListBox is not null, $"what is gone has no name, and the list stays: {crowd} before, {About()}");
        await press(JoyButton.B);

        // B leaves the target of the world as it was; A acts on the one in focus.
        require(stand(rows.First(row => row.Key == talker)), "the hero stands at the talker"); await frames(2);
        var faced = world.Target?.Key;
        await press(JoyButton.DpadUp); await press(JoyButton.RightShoulder); await press(JoyButton.B); await frames(1);
        require(_pad.Names is null && world.Target?.Key == faced, "B leaves the target as it was: " + About());
        await press(JoyButton.DpadUp);
        // frames: one press for each name
        for (var i = 0; i < 40 && world.Target?.Key != talker; i++) await press(_pad.Names!.ListBox is null ? JoyButton.RightShoulder : JoyButton.DpadDown);
        require(world.Target?.Key == talker && world.Word.Text == "Talk", "the talker is among the names: " + About());
        // X opens the menu of the one in focus, in the world alone it opens nothing.
        await press(JoyButton.X);
        require(_pad.Names is null && _pad.Layers.Top is PadTargetMenuPage && world.Target?.Key == talker && world.Entries.Count > 1, "X at the names opens the menu of the one in focus: " + About());
        await picture("names-menu");
        await press(JoyButton.B); await press(JoyButton.X);
        require(_pad.Layers.Top is PadWorldPage && world.Target?.Key == talker, "B leads into the world, where X opens no menu: " + About());
        await press(JoyButton.DpadUp);
        require(world.Target?.Key == talker, "the names open on the target: " + About());
        await press(JoyButton.A);
        require(_pad.Names is null && (ShownHeroRunsHost?.TalkRun is not null || ConversationOpen), "A closes the names and begins the talk: " + _conversationNotice);
        GD.Print($"pad-target names: frame {Math.Round(times[times.Length / 2], 3)} ms");
    }
}
