using System.Text;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Terrain;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The map of the land by the simulated pad, over the game's own rules of the map and an invented land.</summary>
[TestClass]
public sealed class PadLandMapPageTests
{
    private const long Width = 2000;
    private static readonly Lazy<AreaWorldMapData> Land = new(() =>
    {
        var types = TerrainTypeTable.Create(MesFile.Parse(Encoding.ASCII.GetBytes("{0}{grass}\n{1}{water /b}")).File!, _ => true).Table!;
        var words = new ushort[Width * Width];
        // A lake around the place "Isle", so no way leads there.
        for (var y = 880; y <= 920; y++) for (var x = 280; x <= 320; x++) if (x is < 290 or > 310 || y is < 890 or > 910) words[x + y * Width] = 1 << 11 | 1 << 6;
        var grid = new WorldTerrainGrid(new(1.2f, false, Width, Width, 0), words);
        var map = new WorldMap("start", new(0, 0, Width * 64, Width * 64), grid.Header, null, null, [], [], [], null, []);
        var sectors = new WorldTravelSectors(map, grid, types);
        string At(int x, int y, string name) => $"{x * 64 + 32}, {y * 64 + 32}, 0, 0 /{name}/n";
        var areas = WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", At(120, 100, "Westend"), At(160, 130, "Ashford"), At(1500, 1400, "Farhaven"), At(300, 900, "Isle"), At(140, 90, "Secret")]);
        return new("start", 1, areas, sectors, Width, (int)(Width / AreaWorldMap.PictureScale), new byte[Width / AreaWorldMap.PictureScale * (Width / AreaWorldMap.PictureScale) * 4]);
    });

    // The game with its map open. The orders are the game's own; the words of a refusal are the client's.
    private sealed class Game : IPadLandMapPort, IDisposable
    {
        public PadPageFrameTests.Game Windows { get; } = new() { Window = PadPageFrame.ScreenOf(PadTab.Map) };
        public GameSessionOwner Session { get; } = ConversationSessionFixture.Create();
        public AreaWorldMap Open { get; private set; }
        public PadPageFrame Frame { get; }
        public PadLandMapPage Page { get; }
        public PadStack Stack { get; }
        public PadDriver Pad { get; }
        public List<string> Asked { get; } = [];
        public string? SpellRefuses { get; set; }

        public Game(bool walkable = true, bool teleports = false, params int[] known)
        {
            foreach (var area in known.Length == 0 ? [1, 2, 3, 4] : known) Session.DiscoverArea(Session.Version, area);
            Teleports = teleports;
            Open = New(walkable);
            Frame = new(Windows);
            PadStack stack = null!;
            Page = new(this, Frame, () => stack, Measure);
            Stack = stack = new(PadOriginalPage.Pages(() => { }, Frame, Page)) { OpenPages = Frame.Open, Notice = () => Frame.Notice };
            Follow();
            Pad = new PadDriver(Stack).Wait(.05);
        }

        private AreaWorldMap New(bool walkable) => new(Land.Value, Session, WorldTravelGeometry.Centre(new(100, 100)), walkable);
        public void Lose() { Windows.Window = PadLayer.World; Open = null!; }
        public void Reopen(bool walkable = true, bool keep = false)
        {
            var left = Open;
            Open = New(walkable);
            if (keep) Assert.IsTrue(Open.TakeUp(left.RouteAhead!)); Windows.Window = PadPageFrame.ScreenOf(PadTab.Map); Follow(); Pad.Wait(.05);
        }
        public void Follow() => Stack.Follow(Frame.Screen(Windows.Window));

        public AreaWorldMap? Map => Windows.Window == PadPageFrame.ScreenOf(PadTab.Map) ? Open : null;
        public bool Teleports { get; }
        public string? ChoosePlace(int area) { Asked.Add($"place {area}"); return Teleports ? SpellRefuses : Words(Open.AddArea(area)); }
        public string? AddPoint(WorldMapPixel pixel) { Asked.Add($"pixel {pixel.X},{pixel.Y}"); return Words(Open.AddWaypoint(pixel)); }
        public string? RemovePoint(int index) { Asked.Add($"remove {index}"); Open.Select(index); Open.RemoveWaypoint(); return null; }
        public string? Travel() { Asked.Add("travel"); return AreaWorldMapMessages.JourneyNote(Open.Start()); }
        // The full list is silent, as in the original.
        private static string? Words(AreaWorldMapRefusal refusal) => AreaWorldMapMessages.Of(refusal) is { } number ? $"message {number}" : AreaWorldMapMessages.WaypointNote(refusal);
        public double Measure(string text, double size, bool heavy) => Windows.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;
        public PadNotesGame Book { get; } = new();
        public bool HasTown { get; init; }
        public bool ShowTown() { if (HasTown) Asked.Add("town"); return HasTown; }
        public IReadOnlyList<AreaTownNote> Notes => Book.Notes;
        public bool WritesNotes => Book.WritesNotes;
        public AreaTownNote? At(long x, long y) => Book.At(x, y);
        public bool Changes(AreaTownNote note) => Book.Changes(note);
        public string? Write(long x, long y) => Book.Write(x, y);
        public void Remove(int id) => Book.Remove(id);
        public string[] Rows => [.. Page.Elements().Where(element => element.List == "land").Select(element => element.Text + (element.Detail.Length > 0 ? $" ({element.Detail})" : ""))];
        public string Way => string.Join("; ", Page.Elements().Where(element => element.Id is "way points" or "way hours").Select(element => element.Text));
        public PadBox View => Page.Elements().Single(element => element.Id == "land").Source;
        public void Sound() { Assert.IsEmpty(PadLayerCheck.Faults(Page)); }
        public void Dispose() => Session.Dispose();
    }

    /// <summary>The places with a way of two points, the cursor over them, and the map of a teleport spell (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, bool teleports, params ControllerButtons[] first)
        {
            var game = new Game(teleports: teleports);
            if (!teleports) { game.Stack.SetFocus("place 1"); game.Pad.Press(A); game.Stack.SetFocus("place 2"); game.Pad.Press(A); }
            game.Pad.Press(first).Wait(.5);
            return new("land, " + name, game.Pad, () => string.Join(", ", game.Asked) + "|" + game.Open.Waypoints.Count, () => { });
        }
        yield return () => Scene("places and points", teleports: false);
        yield return () => Scene("cursor", teleports: false, X, DpadRight, DpadRight);
        yield return () => Scene("teleport", teleports: true);
    }

    [TestMethod]
    public void The_list_names_the_known_places_alone_and_opens_on_the_nearest()
    {
        using var game = new Game();
        CollectionAssert.AreEqual(new[] { "Ashford", "Farhaven", "Isle", "Westend" }, game.Rows);
        Assert.AreEqual("place 1", game.Stack.Focus, "Westend lies nearest to the hero");
        Assert.AreEqual("0 of 30 points; No way chosen yet", game.Way);
        Assert.AreEqual("A Set a point, X Free point, B Back", game.Pad.Prompts);
        Assert.IsFalse(game.Page.Elements().Any(element => element.Text.Contains("Secret", StringComparison.Ordinal)), "nothing on the page names an unknown place");
        game.Sound();
        game.Session.DiscoverArea(game.Session.Version, 5);
        Assert.IsTrue(game.Rows.Contains("Secret"), "a place found on the way comes into the list");
    }

    [TestMethod]
    public void A_finger_on_the_land_sets_a_point_there_and_one_on_a_mark_is_one_on_its_row()
    {
        using var game = new Game();
        var finger = new PadFinger(game.Pad);
        var (view, land) = (game.View, finger.Box("land"));
        finger.Tap(land.X + 400, land.Y + 60);
        CollectionAssert.AreEqual(new[] { $"pixel {view.X + 400:0},{view.Y + 60:0}" }, game.Asked);
        game.Asked.Clear();
        finger.Tap("spot 2");
        CollectionAssert.AreEqual(new[] { "place 2" }, game.Asked);
        Assert.AreEqual("place 2", game.Stack.Focus);
        game.Pad.Wait(.5); game.Asked.Clear();
        finger.Tap("number 1");
        CollectionAssert.AreEqual(new[] { "remove 0" }, game.Asked, "A on a point takes it back");
        game.Asked.Clear();
        game.Pad.Press(X);
        Assert.AreEqual("land cursor", game.Pad.Top);
        view = game.View;
        finger.Tap(land.X + 300, land.Y + 300);
        Assert.IsEmpty(game.Asked, "the cursor goes there");
        finger.Tap("cursor");
        CollectionAssert.AreEqual(new[] { $"pixel {view.X + 300:0},{view.Y + 300:0}" }, game.Asked);
        using var fixedMap = new Game(walkable: false);
        new PadFinger(fixedMap.Pad).Tap(land.X + 400, land.Y + 60);
        Assert.IsEmpty(fixedMap.Asked, "no journey starts from here");
    }

    [TestMethod]
    public void A_sets_points_at_the_places_and_the_way_stands_beside_them()
    {
        using var game = new Game();
        game.Pad.Press(A, DpadDown);
        Assert.AreEqual("point 1", game.Stack.Focus, "after the last place come the points");
        game.Pad.Press(DpadUp, DpadUp, DpadUp, DpadUp, A);
        CollectionAssert.AreEqual(new[] { "Ashford (on the way)", "Farhaven", "Isle", "Westend (on the way)", "Point 1: Westend", "Point 2: Ashford" }, game.Rows);
        Assert.AreEqual("2 of 30 points; about " + game.Open.Estimate().Hours + " hours", game.Way);
        game.Sound();
    }

    [TestMethod]
    public void The_last_or_a_chosen_point_is_taken_back()
    {
        using var game = new Game();
        game.Stack.SetFocus("place 1"); game.Pad.Press(A);
        game.Stack.SetFocus("place 2"); game.Pad.Press(A);
        game.Stack.SetFocus("place 3"); game.Pad.Press(A);
        game.Stack.SetFocus("point 2"); game.Pad.Wait(.02);
        Assert.AreEqual("A Take back, X Free point, Y Travel, B Back", game.Pad.Prompts);
        game.Pad.Press(A);
        CollectionAssert.AreEqual(new[] { "Point 1: Westend", "Point 2: Farhaven" }, game.Rows[^2..]);
        game.Pad.Press(X, X);
        CollectionAssert.AreEqual(new[] { "Point 1: Westend" }, game.Rows[^1..], "with the cursor over the chosen point X takes that one");
        Assert.AreEqual("remove 1,remove 1", string.Join(",", game.Asked.Where(asked => asked.StartsWith("remove", StringComparison.Ordinal))));
    }

    [TestMethod]
    public void The_cursor_sets_a_free_point_and_the_map_goes_with_it()
    {
        using var game = new Game();
        game.Pad.Press(X);
        Assert.AreEqual("A Set a point, B To the list, R3 Write a note", game.Pad.Prompts);
        game.Pad.Press(DpadLeft, DpadDown, A);
        // The picture runs from east to west: sector 120 across lies at 1880.
        Assert.AreEqual("pixel 1870,110", game.Asked[^1], "it starts at the place in focus");
        var before = game.View;
        game.Pad.Stick(-1, 0).Wait(3).Stick(0, 0).Wait(.05);
        Assert.IsLessThan(before.X - 300, game.View.X, "the map went with the cursor");
        var at = game.Page.Cursor.At!.Value;
        Assert.IsTrue(at.X is > 280 and < 340 && Math.Abs(at.Y - 110) < .5, $"three seconds at full tilt: {at}");
        game.Pad.Stick(1, 1).Wait(6).Stick(0, 0).Wait(.05);
        Assert.AreEqual((Width - 1d, Width - 1d), game.Page.Cursor.At, "it stays on the map");
        Assert.AreEqual((Width - PadLandMapPage.Picture.Width, Width - PadLandMapPage.Picture.Height), (game.View.X, game.View.Y));
        game.Pad.Press(B);
        Assert.IsNull(game.Page.Cursor.At);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Map), "place 1"), (game.Pad.Top, game.Stack.Focus), "B leads back to the list");
        Assert.AreEqual("Point 1", game.Rows[^1], "a free point has no name");
    }

    [TestMethod]
    public void Thirty_points_at_most_and_a_refusal_says_why()
    {
        using var game = new Game();
        game.Stack.SetFocus("place 4"); game.Pad.Press(A);
        Assert.AreEqual(("message 601", 0), (game.Frame.Notice, game.Open.Waypoints.Count), "no way leads to the isle");
        for (var i = 0; i < 30; i++) { game.Stack.SetFocus(i % 2 == 0 ? "place 1" : "place 2"); game.Pad.Press(A); }
        Assert.AreEqual((30, null), (game.Open.Waypoints.Count, game.Frame.Notice));
        Assert.StartsWith("30 of 30 points", game.Way);
        game.Sound();
        game.Pad.Press(A);
        Assert.AreEqual((30, "No more than 30 points"), (game.Open.Waypoints.Count, game.Frame.Notice));
        game.Pad.Press(X, A);
        Assert.AreEqual((30, "No more than 30 points"), (game.Open.Waypoints.Count, game.Frame.Notice), "the cursor says it too");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Y_travels_and_B_stops_where_the_hero_stands(bool fromCursor)
    {
        using var game = new Game();
        game.Stack.SetFocus("place 3"); game.Pad.Press(A);
        if (fromCursor) game.Pad.Press(X);
        game.Pad.Press(Y);
        Assert.IsTrue(game.Open.Travelling);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Map), "B Stop here"), (game.Pad.Top, game.Pad.Prompts), "only the stop is left, and the cursor is gone");
        var hours = game.Open.Estimate().Hours;
        for (var i = 0; i < 700; i++) game.Open.Step(_ => { });
        Assert.AreEqual($"On the way; about {game.Open.Estimate().Hours} hours to go", game.Way);
        Assert.IsLessThan(hours, game.Open.Estimate().Hours);
        var (hero, view) = (game.Open.Position, game.View);
        Assert.AreEqual((view.CentreX, view.CentreY), ((double)hero.X, (double)hero.Y), "the map goes with the hero");
        game.Sound();
        game.Pad.Press(LB, RB, View, A, X, Y);
        Assert.IsTrue(game.Open.Travelling && game.Windows.Asked.Count == 0, "no other button does anything: " + string.Join(",", game.Windows.Asked));
        game.Pad.Press(B);
        Assert.AreEqual("close Map", game.Windows.Asked.Single(), "the close of the window is the game's stop");
    }

    [TestMethod]
    public void An_encounter_takes_the_map_away_and_the_next_one_begins_anew()
    {
        using var game = new Game();
        game.Pad.Press(X, A);
        // The game closes its window under the cursor.
        game.Windows.Window = PadLayer.World; game.Follow(); game.Pad.Wait(.05);
        Assert.AreEqual(PadLayer.World, game.Pad.Top);
        Assert.IsEmpty(game.Page.Elements());
        game.Reopen();
        Assert.IsNull(game.Page.Cursor.At);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Map), "place 1"), (game.Pad.Top, game.Stack.Focus));
        // The menu over the cursor takes only the cursor.
        game.Pad.Press(X);
        game.Stack.Follow(PadPages.Menu); game.Follow(); game.Pad.Wait(.05);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Map), null), (game.Pad.Top, game.Page.Cursor.At));
    }

    [TestMethod]
    public void A_teleport_spell_asks_for_a_place_and_offers_no_journey()
    {
        using var game = new Game(teleports: true);
        Assert.AreEqual("A Teleport here, B Back", game.Pad.Prompts);
        Assert.AreEqual("The spell takes you there; Choose a place", game.Way);
        game.SpellRefuses = "message 640";
        game.Pad.Press(X, Y, A);
        Assert.AreEqual(("place 1", "message 640"), (string.Join(",", game.Asked), game.Frame.Notice));
        game.Sound();
    }

    [TestMethod]
    public void Where_no_journey_starts_the_land_can_only_be_looked_at()
    {
        using var game = new Game(walkable: false);
        Assert.AreEqual(("X Cursor, B Back", "No journey starts from here; You can only look at the map"), (game.Pad.Prompts, game.Way));
        game.Stack.SetFocus("place 3"); game.Pad.Press(A, Y, X);
        Assert.AreEqual("B To the list, R3 Write a note", game.Pad.Prompts, "the cursor is there for the notes alone");
        game.Pad.Press(A, Y, B).Wait(.05);
        Assert.IsEmpty(game.Asked);
        var view = game.View;
        Assert.IsTrue(view.X < 500 && view.Right > 500 && view.Y < 1400 && view.Bottom > 1400, $"the map shows the place in focus: {view}");
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name 3").Marked);
    }

    [TestMethod]
    public void B_stops_a_journey_that_another_device_began_under_the_cursor()
    {
        using var game = new Game();
        game.Pad.Press(A, X);
        game.Open.Start();
        game.Pad.Wait(.05);
        Assert.AreEqual("B Stop here", game.Pad.Prompts);
        game.Pad.Press(B);
        Assert.AreEqual("close Map", game.Windows.Asked.Single());
    }

    [TestMethod]
    public void A_kept_way_only_loses_points_where_no_journey_starts()
    {
        using var game = new Game();
        game.Stack.SetFocus("place 1"); game.Pad.Press(A);
        game.Stack.SetFocus("place 2"); game.Pad.Press(A);
        game.Stack.SetFocus("place 3"); game.Pad.Press(A);
        var points = game.Open.Waypoints.Select(point => point.Pixel).ToArray();
        Assert.HasCount(3, points);
        game.Reopen(walkable: false, keep: true);
        game.Stack.SetFocus("point 1"); game.Pad.Wait(.02);
        Assert.AreEqual(("A Take back, X Cursor, B Back", "point 1"), (game.Pad.Prompts, game.Stack.Focus));
        game.Pad.Press(A);
        CollectionAssert.AreEqual(points[1..], game.Open.Waypoints.Select(point => point.Pixel).ToArray());
        // The cursor takes them back as well, and sets none.
        game.Stack.SetFocus("place 4"); game.Pad.Press(X).Wait(.05);
        Assert.AreEqual("X Take back point 2, B To the list, R3 Write a note", game.Pad.Prompts);
        game.Pad.Press(A, Y, X);
        CollectionAssert.AreEqual(points[1..2], game.Open.Waypoints.Select(point => point.Pixel).ToArray());
        game.Pad.Press(X, X);
        Assert.AreEqual(0, game.Open.Waypoints.Count);
    }

    [TestMethod]
    public void The_map_comes_back_to_the_focus_after_the_cursor_and_to_the_next_point_after_one_goes()
    {
        using var game = new Game();
        bool Seen(int area) => WorldTravelGeometry.Pixel(Land.Value.TravelAreas[area].Location, Width) is var at && game.View is var view && at.X > view.X && at.X < view.Right && at.Y > view.Y && at.Y < view.Bottom;
        game.Pad.Press(X); game.Pad.Stick(-1, 1).Wait(6).Stick(0, 0).Wait(.05);
        Assert.IsFalse(Seen(1));
        game.Pad.Press(B); game.Pad.Wait(.05);
        Assert.IsTrue(Seen(1), "after the cursor the place in focus is in sight");
        game.Pad.Press(A);
        game.Stack.SetFocus("place 3"); game.Pad.Press(A);
        game.Stack.SetFocus("point 1"); game.Pad.Wait(.05);
        Assert.IsFalse(Seen(3));
        game.Pad.Press(A); game.Pad.Wait(.05);
        Assert.AreEqual("point 1", game.Stack.Focus);
        Assert.IsTrue(Seen(3), "the next point has the number and the focus, and the map shows it");
    }

    [TestMethod]
    public void A_free_point_that_the_game_gives_to_a_place_has_its_name()
    {
        using var game = new Game();
        var at = WorldTravelGeometry.Pixel(Land.Value.TravelAreas[1].Location, Width);
        game.AddPoint(new(at.X - 3, at.Y));
        Assert.AreEqual(Land.Value.TravelAreas[1].Location, game.Open.Waypoints[0].End);
        CollectionAssert.IsSubsetOf(new[] { "Westend (on the way)", "Point 1: Westend" }, game.Rows);
    }

    [TestMethod]
    public void The_page_does_not_hold_a_closed_map()
    {
        using var game = new Game();
        var closed = Closed(game);
        for (var i = 0; i < 5 && closed.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.IsFalse(closed.IsAlive);
        GC.KeepAlive(game.Page);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Closed(Game game) { game.Page.Elements(); var map = new WeakReference(game.Open); game.Lose(); return map; }
    }

    [TestMethod]
    public void Without_a_known_place_the_list_says_so_and_the_cursor_starts_at_the_hero()
    {
        using var none = new Game(known: 99);
        CollectionAssert.AreEqual(new[] { "No place is known yet" }, none.Rows);
        none.Pad.Press(A);
        Assert.IsEmpty(none.Asked);
        none.Pad.Press(X, A);
        Assert.AreEqual("pixel 1900,100", none.Asked.Single());
        none.Sound();
    }

    [TestMethod]
    public void No_name_covers_another_and_the_one_in_focus_always_stands()
    {
        using var game = new Game(known: [1, 2, 3, 4, 5]);
        foreach (var place in new[] { 1, 2, 5 })
        {
            game.Stack.SetFocus($"place {place}"); game.Pad.Wait(.02);
            var names = game.Page.Elements().Where(element => element.Id.StartsWith("name ", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(names.Single(element => element.Marked).Id == $"name {place}");
            foreach (var a in names) foreach (var b in names) Assert.IsTrue(a == b || a.Box.X >= b.Box.Right || b.Box.X >= a.Box.Right || a.Box.Y >= b.Box.Bottom || b.Box.Y >= a.Box.Bottom, $"{a.Text} and {b.Text}");
        }
    }

    [TestMethod]
    public void The_other_part_is_the_town_and_without_one_the_part_says_so()
    {
        using var game = new Game { HasTown = true };
        game.Pad.Triggers(0, 1).Wait(.05).Triggers(0, 0);
        Assert.AreEqual("town", game.Asked.Single());
        using var none = new Game();
        none.Stack.SetFocus("place 3");
        none.Pad.Triggers(0, 1).Wait(.05).Triggers(0, 0).Wait(.05);
        Assert.IsTrue(none.Page.Elements().Any(element => element.Text == "There is no map of a town here") && none.Page.Elements().Single(element => element.Id == "part 1").Marked);
        Assert.AreEqual("B Back", none.Pad.Prompts);
        Assert.IsTrue(none.Page.Can("tab 1", null), "a finger on a tab leads on from here too");
        none.Sound();
        none.Pad.Press(A, X, Y, R3).Triggers(1, 0).Wait(.05).Triggers(0, 0).Wait(.05);
        Assert.AreEqual((0, "place 3"), (none.Asked.Count, none.Stack.Focus), "back at the land the focus is where it was");
        using var spell = new Game(teleports: true);
        spell.Pad.Triggers(0, 1).Wait(.05).Triggers(0, 0).Wait(.05);
        Assert.AreEqual("A Teleport here, B Back", spell.Pad.Prompts);
        Assert.IsFalse(spell.Page.Elements().Any(element => element.Id.StartsWith("part", StringComparison.Ordinal)), "the map of a spell has no parts");
    }

    [TestMethod]
    public void The_notes_of_the_land_stand_in_the_list_and_on_the_map()
    {
        using var game = new Game();
        game.Book.List.AddByQuill(1700, 200, "Ambush", 1);
        CollectionAssert.AreEqual(new[] { "Ashford", "Farhaven", "Isle", "Westend", "Ambush (your note)" }, game.Rows);
        game.Stack.SetFocus("note 200"); game.Pad.Wait(.05);
        Assert.AreEqual("A Set a point, X Free point, B Back, R3 Note", game.Pad.Prompts);
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name note 200").Marked);
        game.Sound();
        game.Pad.Press(A);
        Assert.AreEqual("pixel 1700,200", game.Asked.Single(), "a way leads to a note too");
        game.Pad.Press(X, DpadUp, DpadUp, R3);
        Assert.AreEqual("write 1700,180", game.Book.Asked.Single());
        game.Book.WritesNotes = false; game.Pad.Wait(.05);
        Assert.AreEqual("A Set a point, X Take back point 1, Y Travel, B To the list", game.Pad.Prompts, "without a quill the cursor writes none");
        game.Pad.Press(R3, B).Wait(.05);
        game.Stack.SetFocus("note 200"); game.Pad.Wait(.05);
        Assert.AreEqual("A Set a point, X Free point, Y Travel, B Back", game.Pad.Prompts, "and the note is only read");
        game.Pad.Press(R3);
        Assert.AreEqual((1, "Ambush (your note)"), (game.Book.Asked.Count, game.Rows.Single(row => row.StartsWith("Ambush", StringComparison.Ordinal))));
        using var spell = new Game(teleports: true);
        spell.Book.List.AddByQuill(1700, 200, "Ambush", 1);
        Assert.HasCount(4, spell.Rows, "the map of a spell asks for a place alone");
    }

    [TestMethod]
    [DataRow(0, 0, 100, 100, "10,10 30x30")]
    [DataRow(20, 20, 30, 25, "20,20 10x5")]
    [DataRow(0, 0, 100, 0, "")]
    [DataRow(25, 100, 25, 0, "25,40 0x-30")]
    public void A_line_is_drawn_only_inside_the_map(double x, double y, double toX, double toY, string expected)
    {
        var line = PadPicture.Clip((x, y), (toX, toY), new(10, 10, 30, 30));
        Assert.AreEqual(expected, line is { } box ? FormattableString.Invariant($"{box.X:0.##},{box.Y:0.##} {box.Width:0.##}x{box.Height:0.##}") : "");
    }
}
