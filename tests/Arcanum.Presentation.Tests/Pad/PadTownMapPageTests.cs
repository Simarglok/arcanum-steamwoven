using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The notes of an invented map: the game's own list and entry, with the letters of the pad over them.</summary>
internal sealed class PadNotesGame : IPadMapNotesPort, IPadNotePort
{
    private readonly MapNoteEntry _entry = new();
    private (int X, int Y) _at;
    private int _index;

    public PadNotesGame() => Typing = new(new PadNoteText(this));

    public AreaTownNotes List { get; set; } = new();
    public bool WritesNotes { get; set; } = true;
    public PadTypingPage Typing { get; }
    public List<string> Asked { get; } = [];
    public string Texts => string.Join(", ", List.Items.Select(note => note.Text));

    public IReadOnlyList<AreaTownNote> Notes => List.Items;
    public AreaTownNote? At(long x, long y) => List.Hit(x, y) is >= 0 and var hit ? List.Items[hit] : null;
    public bool Changes(AreaTownNote note) => AreaTownNotes.IsEditable(note);
    public string? Write(long x, long y)
    {
        Asked.Add($"write {x},{y}");
        (_at, _index) = (((int)x, (int)y), List.Hit(x, y));
        if (_index >= 0 && !List.IsEditable(_index)) return "This note cannot be edited.";
        if (_index < 0 && List.IsFull) return "No more notes fit on this map.";
        _entry.Open(_index < 0 ? "" : List.Items[_index].Text);
        return null;
    }
    public void Remove(int id) { Asked.Add($"remove note {id}"); List.EditByQuill(List.Items.ToList().FindIndex(note => note.Id == id), ""); }

    MapNoteEntry? IPadNotePort.Note => _entry.IsOpen ? _entry : null;
    public void EndNote(bool accept)
    {
        if (accept && _index < 0) List.AddByQuill(_at.X, _at.Y, _entry.Text, 0);
        else if (accept) List.EditByQuill(_index, _entry.Text);
        _entry.Close();
    }
}

/// <summary>The map of a town by the simulated pad, over the game's own way and notes and an invented town.</summary>
[TestClass]
public sealed class PadTownMapPageTests
{
    // 1,600 x 1,200 pixels; the hero stands at its middle.
    private static readonly AreaTownMapInfo Info = new(1, 6400, 4800, 25, 38, 1000, 1000, .25);

    private sealed class Game : IPadTownMapPort
    {
        private object _opening = new();
        public PadPageFrameTests.Game Windows { get; } = new() { Window = PadPages.TownMap };
        public PadNotesGame Book { get; } = new();
        public AreaTownWaypoints Way { get; } = new();
        public PadPageFrame Frame { get; }
        public PadTownMapPage Page { get; }
        public PadStack Stack { get; }
        public PadDriver Pad { get; }
        public List<string> Asked => Book.Asked;
        public (int X, int Y) Hero { get; } = AreaTownMapLayout.ToPixel(Info, 1000, 1000);

        public Game(params (int X, int Y, string Text, bool Own)[] notes)
        {
            Book.List = AreaTownNotes.Restore(notes.Select((note, i) => new AreaTownNote(200 + i, note.Own ? 0 : AreaTownNotes.DefaultFlags, note.X, note.Y, note.Own ? 0 : 3, note.Text)), 200);
            Frame = new(Windows);
            PadStack stack = null!;
            Page = new(this, Frame, () => stack, Windows.Measure);
            Stack = stack = new(PadOriginalPage.Pages(() => { }, Frame, Page)) { OpenPages = Frame.Open, Notice = () => Frame.Notice };
            Follow();
            Pad = new PadDriver(Stack).Wait(.05);
        }

        public void Follow() => Stack.Follow(Frame.Screen(Windows.Window), Book.Typing.Asked ? Book.Typing : null);
        public void Reopen() { Windows.Window = PadPages.TownMap; _opening = new(); Follow(); Pad.Wait(.05); }

        public PadTown? Town => Windows.Window == PadPages.TownMap ? new(ObjectMark.Of(_opening), 1600, 1200, Hero, [(Hero.X + 20, Hero.Y)], Way.Items) : null;
        // East of the hero lies a wall.
        public string? AddPoint(long x, long y)
        {
            Asked.Add($"point {x},{y}");
            if (Way.Items.ToList().FindIndex(point => point.Pixel == (x, y)) is >= 0 and var there) { Way.Select(there); return null; }
            return AreaWorldMapMessages.Of(Way.Add((x, y), AreaTownMapLayout.ToLocation(Info, x, y), (1000, 1000), (from, to) => from != to && x < 1200)) is { } number ? $"message {number}" : null;
        }
        public void RemovePoint(int index) { Asked.Add($"remove {index}"); Way.Select(index); Way.Remove(); }
        public string? Walk() { Asked.Add("walk"); Windows.Window = PadLayer.World; return null; }
        public void ShowLand() => Asked.Add("land");

        public IReadOnlyList<AreaTownNote> Notes => Book.Notes;
        public bool WritesNotes => Book.WritesNotes;
        public AreaTownNote? At(long x, long y) => Book.At(x, y);
        public bool Changes(AreaTownNote note) => Book.Changes(note);
        public string? Write(long x, long y) => Book.Write(x, y);
        public void Remove(int id) => Book.Remove(id);

        public string[] Rows => [.. Page.Elements().Where(element => element.List == "town").Select(element => element.Text + (element.Detail.Length > 0 ? $" ({element.Detail})" : ""))];
        public string Planned => string.Join("; ", Page.Elements().Where(element => element.Id is "way points" or "way hours").Select(element => element.Text));
        public PadBox View => Page.Elements().Single(element => element.Id == "town").Source;
        public void Sound() => Assert.IsEmpty(PadLayerCheck.Faults(Page));
    }

    private static Game Noted() => new((700, 500, "Smithy", false), (400, 300, "Buried gold", true));

    /// <summary>The list, the cursor and the menu of a note (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, string focus, params ControllerButtons[] first)
        {
            var game = Noted();
            game.AddPoint(600, 600); game.AddPoint(620, 640);
            game.Stack.SetFocus(focus);
            game.Pad.Press(first).Wait(.5);
            return new("town, " + name, game.Pad, () => string.Join(", ", game.Asked) + "|" + game.Way.Count + "|" + game.Book.Texts, game.Follow);
        }
        yield return () => Scene("notes and points", "note 200");
        yield return () => Scene("cursor", "note 201", X, DpadRight, DpadRight);
        yield return () => Scene("menu of a note", "note 201", R3, DpadDown);
    }

    [TestMethod]
    public void The_list_holds_the_hero_the_notes_and_the_points()
    {
        var game = Noted();
        CollectionAssert.AreEqual(new[] { "Where you stand", "Buried gold (your note)", "Smithy (note)" }, game.Rows);
        Assert.AreEqual((PadTownMapPage.Here, "0 of 6 points; No way chosen yet"), (game.Stack.Focus, game.Planned));
        Assert.AreEqual((game.Hero.X, game.Hero.Y), ((int)game.View.CentreX, (int)game.View.CentreY), "it opens on the hero");
        Assert.AreEqual("X Cursor, B Back", game.Pad.Prompts, "a way cannot begin and end where he stands");
        game.Pad.Press(DpadDown);
        Assert.AreEqual("A Set a point, X Cursor, B Back, R3 Note", game.Pad.Prompts);
        Assert.IsTrue(game.View.X < 400 && game.View.Y < 300, $"the map moved to the note: {game.View}");
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name note 201").Marked);
        game.Pad.Press(A);
        CollectionAssert.AreEqual(new[] { "Point 1" }, game.Rows[3..]);
        Assert.AreEqual(("point 400,300", "1 of 6 points; You walk it yourself"), (game.Asked[^1], game.Planned));
        game.Stack.SetFocus(PadTownMapPage.Here); game.Pad.Press(A);
        Assert.AreEqual(2, game.Way.Count, "but it can lead back there");
        game.Sound();
        Assert.IsEmpty(PadLayerCheck.Faults(new Game().Page));
    }

    [TestMethod]
    public void Six_points_at_most_and_a_refusal_speaks_in_the_words_of_the_game()
    {
        var game = new Game((1300, 600, "Behind the wall", false));
        game.Stack.SetFocus("note 200"); game.Pad.Press(A);
        Assert.AreEqual((0, $"message {AreaWorldMapMessages.Of(AreaTownWaypointRefusal.Blocked)}"), (game.Way.Count, game.Frame.Notice));
        game.Stack.SetFocus(PadTownMapPage.Here); game.Pad.Press(X);
        for (var i = 0; i < 6; i++) game.Pad.Press(DpadLeft, DpadLeft, DpadLeft, DpadLeft, A);
        Assert.AreEqual((6, null), (game.Way.Count, game.Frame.Notice));
        game.Pad.Press(A);
        Assert.AreEqual((6, "A point stands here already"), (game.Way.Count, game.Frame.Notice));
        game.Pad.Press(DpadLeft, DpadLeft, DpadLeft, DpadLeft, A);
        Assert.AreEqual((6, $"message {AreaWorldMapMessages.Of(AreaTownWaypointRefusal.TownCap)}"), (game.Way.Count, game.Frame.Notice));
        game.Sound();
    }

    [TestMethod]
    public void A_point_is_taken_back_from_the_list_or_under_the_cursor()
    {
        var game = new Game();
        foreach (var x in new[] { 500, 600, 700 }) game.AddPoint(x, 600);
        game.Stack.SetFocus("point 2"); game.Pad.Wait(.05);
        Assert.AreEqual("A Take back, X Cursor, Y Walk there, B Back", game.Pad.Prompts);
        game.Pad.Press(A);
        CollectionAssert.AreEqual(new[] { 500L, 700L }, game.Way.Items.Select(point => point.Pixel.X).ToArray());
        game.Stack.SetFocus("point 1"); game.Pad.Press(X).Wait(.05);
        Assert.AreEqual("A Set a point, X Take back point 1, Y Walk there, B To the list, R3 Write a note", game.Pad.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(game.Page.Cursor));
        game.Pad.Press(X);
        Assert.AreEqual(700, game.Way.Items.Single().Pixel.X);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Y_walks_the_way_and_the_page_goes(bool fromCursor)
    {
        var game = Noted();
        game.Pad.Press(Y);
        Assert.IsEmpty(game.Asked, "without a point there is no way");
        game.Pad.Press(DpadDown, A);
        if (fromCursor) game.Pad.Press(X);
        game.Pad.Press(Y); game.Follow(); game.Pad.Wait(.05);
        Assert.AreEqual(("walk", PadLayer.World), (game.Asked[^1], game.Pad.Top));
        game.Reopen();
        Assert.AreEqual((PadPages.TownMap, PadTownMapPage.Here, null), (game.Pad.Top, game.Stack.Focus, game.Page.Cursor.At));
    }

    [TestMethod]
    public void A_note_is_written_read_changed_and_removed_at_the_cursor()
    {
        var game = new Game();
        game.Pad.Press(X, DpadRight, R3); game.Follow(); game.Pad.Wait(.05);
        Assert.AreEqual($"write {game.Hero.X + 5},{game.Hero.Y}", game.Asked.Single(), "a step of the D-pad is ten units of the page, five pixels of the town");
        Assert.AreEqual("typing", game.Pad.Top);
        // Without a text no note is made.
        game.Stack.SetFocus(PadTypingPage.Done); game.Pad.Press(A); game.Follow(); game.Pad.Wait(.3);
        Assert.AreEqual((0, "town cursor"), (game.Book.List.Count, game.Pad.Top));
        game.Pad.Press(R3); game.Follow(); game.Pad.Wait(.05);
        game.Pad.Press(A);
        game.Stack.SetFocus(PadTypingPage.Done); game.Pad.Press(A); game.Follow(); game.Pad.Wait(.3);
        Assert.AreEqual((1, "town cursor"), (game.Book.List.Count, game.Pad.Top), "the cursor is still there");
        var text = game.Book.Texts;
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name note 200") is { Marked: true } name && name.Text == text, "the note under the cursor is read");
        Assert.AreEqual("A Set a point, B To the list, R3 Note", game.Pad.Prompts);

        game.Pad.Press(R3).Wait(.05);
        Assert.AreEqual("town note", game.Pad.Top);
        Assert.IsEmpty(PadLayerCheck.Faults(game.Stack.Top));
        game.Pad.Press(A); game.Follow(); game.Pad.Wait(.3);
        Assert.AreEqual("typing", game.Pad.Top, "the first entry changes the text");
        game.Pad.Press(A);
        game.Stack.SetFocus(PadTypingPage.Done); game.Pad.Press(A); game.Follow(); game.Pad.Wait(.3);
        Assert.IsTrue(game.Book.List.Count == 1 && game.Book.Texts.Length == text.Length + 1, game.Book.Texts);

        game.Pad.Press(R3).Wait(.05).Press(DpadDown, A).Wait(.05);
        Assert.AreEqual((0, "remove note 200", "town cursor"), (game.Book.List.Count, game.Asked[^1], game.Pad.Top));
        Assert.AreEqual("A Set a point, B To the list, R3 Write a note", game.Pad.Prompts);
    }

    [TestMethod]
    public void A_note_of_the_town_is_read_and_the_game_says_why_it_stays()
    {
        var game = Noted();
        game.Stack.SetFocus("note 200"); game.Pad.Press(R3);
        Assert.AreEqual((PadPages.TownMap, "This note cannot be edited.", 2), (game.Pad.Top, game.Frame.Notice, game.Book.List.Count));
        game.Stack.SetFocus("note 201"); game.Pad.Press(R3).Wait(.05).Press(DpadDown, A).Wait(.05);
        Assert.AreEqual("Smithy", game.Book.Texts, "from the list the player's own goes as well");
        CollectionAssert.AreEqual(new[] { "Where you stand", "Smithy (note)" }, game.Rows);
    }

    [TestMethod]
    public void Without_a_quill_the_notes_are_only_read()
    {
        var game = Noted();
        game.Book.WritesNotes = false;
        CollectionAssert.AreEqual(new[] { "Where you stand", "Buried gold (your note)", "Smithy (note)" }, game.Rows);
        foreach (var note in new[] { "note 200", "note 201" })
        {
            game.Stack.SetFocus(note); game.Pad.Wait(.05);
            Assert.AreEqual("A Set a point, X Cursor, B Back", game.Pad.Prompts);
            Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name " + note).Marked, "its text is read on the map");
            game.Pad.Press(R3).Wait(.05);
            Assert.AreEqual(PadPages.TownMap, game.Pad.Top);
        }
        // The cursor over the player's note, then over free ground.
        game.Pad.Press(X).Wait(.05);
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "name note 201").Marked);
        foreach (var _ in new[] { "over the note", "beside it" })
        {
            Assert.AreEqual("A Set a point, B To the list", game.Pad.Prompts);
            game.Pad.Press(R3).Wait(.05);
            Assert.AreEqual("town cursor", game.Pad.Top);
            game.Pad.Press(DpadUp, DpadUp, DpadUp, DpadUp, DpadUp);
        }
        Assert.IsNull(game.Page.Cursor.Note);
        Assert.IsEmpty(game.Asked);
        game.Book.WritesNotes = true; game.Pad.Wait(.05);
        Assert.AreEqual("A Set a point, B To the list, R3 Write a note", game.Pad.Prompts, "the same notes under rules with a quill");
    }

    [TestMethod]
    public void The_menu_of_a_note_never_opens_on_the_entry_that_removes()
    {
        var game = new Game((400, 300, "First", true), (700, 500, "Second", true));
        game.Stack.SetFocus("note 200"); game.Pad.Press(R3).Wait(.05).Press(DpadDown, A).Wait(.05);
        game.Stack.SetFocus("note 201"); game.Pad.Press(R3).Wait(.05).Press(A); game.Follow(); game.Pad.Wait(.05);
        Assert.AreEqual(("typing", "Second"), (game.Pad.Top, game.Book.Texts));
    }

    [TestMethod]
    public void The_longest_note_is_read_whole_on_the_map()
    {
        var text = string.Join(" ", Enumerable.Repeat("cellar", 35))[..240];
        var game = new Game((800, 600, text, true));
        game.Stack.SetFocus("note 200"); game.Pad.Wait(.05);
        var plate = game.Page.Elements().Single(element => element.Id == "name note 200");
        Assert.IsGreaterThanOrEqualTo(PadPicture.TextHeight(text, plate.Box.Width - 2 * PadMapLook.NameSide, plate.TextSize, true, game.Windows.Measure), plate.Box.Height);
        game.Sound();
    }

    [TestMethod]
    public void The_panel_of_the_way_keeps_its_two_lines_with_the_largest_letters()
    {
        var game = new Game((700, 500, "The smith owes me forty coins", true));
        game.Stack.Type = () => new(new(1.5, true), game.Windows.Measure, GlyphFamily.Xbox);
        var shown = game.Stack.Elements(game.Page);
        var panel = shown.Single(element => element.Id == "way").Box;
        foreach (var id in new[] { "way points", "way hours" }) Assert.IsTrue(shown.Any(element => element.Id == id && !element.Hidden && PadPicture.Holds(panel, element.Box)), id);
        Assert.IsLessThanOrEqualTo(PadPageFrame.Bottom + 1, panel.Bottom);
        game.Stack.Type = null;
    }

    [TestMethod]
    public void No_point_covers_the_text_of_the_note_in_focus()
    {
        var game = new Game((700, 500, "The smith owes me forty coins", true));
        game.AddPoint(740, 500);
        game.Stack.SetFocus("note 200"); game.Pad.Wait(.05);
        var (plate, point) = (game.Page.Elements().Single(element => element.Id == "name note 200").Box, game.Page.Elements().Single(element => element.Id == "number 1").Box);
        Assert.IsTrue(plate.Right <= point.X || plate.X >= point.Right || plate.Bottom <= point.Y || plate.Y >= point.Bottom, $"{plate} and {point}");
    }

    [TestMethod]
    public void LT_and_RT_lead_to_the_map_of_the_land()
    {
        var game = Noted();
        game.Pad.Triggers(0, 1).Wait(.05).Triggers(0, 0);
        game.Pad.Triggers(1, 0).Wait(.05).Triggers(0, 0);
        CollectionAssert.AreEqual(new[] { "land", "land" }, game.Asked);
        CollectionAssert.AreEqual(new[] { "The land", "The town" }, game.Page.Elements().Where(element => element.Id is "part 0" or "part 1").Select(element => element.Text).ToArray());
        Assert.IsTrue(game.Page.Elements().Single(element => element.Id == "part 1").Marked);
        game.Pad.Press(B);
        Assert.AreEqual("close Map", game.Windows.Asked.Single());
    }

    [TestMethod]
    public void A_town_smaller_than_the_page_stands_in_its_middle()
    {
        var view = new PadMapView(2, (text, size, _) => text.Length * size / 2);
        view.Size(300, 200);
        view.Centre(10, 10);
        Assert.AreEqual((150d, 100d), (view.Source.CentreX, view.Source.CentreY));
        view.Show(290, 190);
        Assert.AreEqual((150d, 100d), (view.Source.CentreX, view.Source.CentreY));
    }
}
