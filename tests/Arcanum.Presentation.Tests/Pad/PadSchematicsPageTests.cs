using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the schematics by the simulated pad: over made sheets for what it shows, over a session for what A does.</summary>
[TestClass]
public sealed class PadSchematicsPageTests
{
    private sealed class Game : IPadSchematicsPort
    {
        public PadPageFrameTests.Game Frame { get; } = new();
        public Func<AreaSchematicsBook?> Read { get; set; } = () => null;
        public Func<AreaSchematicsView, string?> Press { get; set; } = _ => null;
        public List<string> Built { get; } = [];
        public bool Open => Frame.Window == PadPageFrame.ScreenOf(PadTab.Schematics);
        public AreaSchematicsBook? Book => Open ? Read() : null;
        public string? NpcBuilder { get; set; }
        public string NameOf(AreaSchematicSlot slot) => "thing " + slot.Prototype;
        public string? Build(AreaSchematicsView sheet) { Built.Add(sheet.Tab + " " + sheet.Record); return Press(sheet); }
        public double Measure(string text, double size, bool heavy) => Frame.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;
    }

    private static readonly string[] Crafts = ["Herbs", "Chemistry", "Electricity", "Explosives", "Guns", "Machines", "Smithing", "Cures"];

    private static AreaSchematicsView Sheet(int record, int craft, AssemblyButton button, AreaSchematicTab tab = AreaSchematicTab.Learned, AreaSchematicSlot? first = null, AreaSchematicSlot? second = null, int quantity = 1) =>
        new(tab, craft, Crafts[craft], 0, 1, record, false, "Sheet " + record, "How it is made.", first ?? new(100, 1, true, true, 0, craft, 3), second ?? new(101, 2, true, true, 0, craft, 1),
            new(102, 3, true, true, 0, craft), quantity, button, button switch { AssemblyButton.CanAssemble => null, AssemblyButton.ItemMissing => "You lack a part.", _ => "You lack the skill." }, "", 40, null);

    private static readonly AreaSchematicsBook Book = new(Crafts, [0, 0, 40, 0, 0, 20, 0, 0],
    [
        Sheet(2000, 0, AssemblyButton.CanAssemble, quantity: 5),
        Sheet(2400, 2, AssemblyButton.CanAssemble, first: new(110, 4, true, true, -30, 2, 2)),
        Sheet(2410, 2, AssemblyButton.ItemMissing, first: new(100, 1, true, true, 0, 2, 1), second: new(100, 1, false, true, 0, 2, 1)),
        Sheet(4000, 2, AssemblyButton.ExpertiseLacking, AreaSchematicTab.Found, first: new(111, 5, false, true, -10, 2), second: new(112, 6, true, false, -50, 5, 1)),
    ]);

    private static (Game Game, PadPageFrame Frame, PadSchematicsPage Page, PadStack Stack, PadDriver Pad) Open(Func<AreaSchematicsBook?> read)
    {
        var game = new Game { Read = read };
        var frame = new PadPageFrame(game.Frame);
        PadStack stack = null!;
        var id = PadPageFrame.ScreenOf(PadTab.Schematics);
        var page = new PadSchematicsPage(game, frame, () => stack.Held(id), element => stack.SetFocus(id, element));
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open };
        game.Frame.Window = id;
        stack.Follow(frame.Screen(id));
        return (game, frame, page, stack, new PadDriver(stack).Wait(.05));
    }

    /// <summary>What can be built, a craft with sheets that cannot, and a sheet that goes after it was built (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, int part, bool goes)
        {
            var book = Book;
            var (game, _, _, _, pad) = Open(() => book);
            // The parts are used up, so the next sheet comes under the focus.
            game.Press = sheet => { if (goes) book = book with { Sheets = [.. book.Sheets.Where(other => other.Record != sheet.Record)] }; return "Done."; };
            for (var i = 0; i < part; i++) Turn(pad);
            pad.Wait(.5);
            return new("schematics, " + name, pad, () => string.Join(", ", game.Built), () => { });
        }
        yield return () => Scene("can be built", 0, goes: false);
        yield return () => Scene("a craft", 3, goes: false);
        yield return () => Scene("the parts are used up", 0, goes: true);
    }

    private static void Turn(PadDriver pad, bool right = true) => pad.Triggers(right ? 0 : 1, right ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05);
    private static string Rows(PadSchematicsPage page) => string.Join(" | ", page.Elements().Where(element => element.List is not null).Select(row => $"{row.Text}: {row.Detail}{(row.Grey ? " grey" : "")}"));
    private static PadElement The(PadSchematicsPage page, string id) => page.Elements().Single(element => element.Id == id);
    private static string[] Facts(PadSchematicsPage page) => [.. page.Elements().Where(element => element.Id.StartsWith("fact", StringComparison.Ordinal)).Select(fact => $"{fact.Text}: {fact.Detail}")];

    [TestMethod]
    public void The_first_part_holds_what_can_be_built_and_one_follows_for_each_craft()
    {
        var (_, _, page, _, pad) = Open(() => Book);
        string[] expected =
        [
            "Sheet 2000: learned, can be built | Sheet 2400: learned, can be built", "Sheet 2000: learned, can be built", "No schematic of this craft:  grey",
            "Sheet 2400: learned, can be built | Sheet 2410: learned, part missing grey | Sheet 4000: found, skill too low grey",
        ];
        var parts = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            Assert.IsEmpty(PadLayerCheck.Faults(page));
            parts.Add(page.Elements().Last(element => element.Marked && element.Id.StartsWith("part ", StringComparison.Ordinal)).Text);
            Assert.AreEqual(i is 9 ? expected[0] : i < expected.Length ? expected[i] : expected[2], Rows(page), parts[^1]);
            Turn(pad);
        }
        CollectionAssert.AreEqual(new[] { "Can be built" }.Concat(Crafts).Append("Can be built").ToArray(), parts);
        Assert.AreEqual(102, PadSchematicsPage.PrototypeOf(Rowed(page).Picture!), "a row shows what comes out");

        static PadElement Rowed(PadSchematicsPage page) => page.Elements().First(element => element.List is not null && element.Picture is not null || element.Id == "comes out");
    }

    [TestMethod]
    public void The_sheet_in_focus_tells_its_parts_what_comes_out_the_skill_and_the_word_of_the_game()
    {
        var (_, _, page, _, pad) = Open(() => Book);
        Assert.AreEqual(("Sheet 2000", "Herbs", "How it is made."), (The(page, "open title").Text, The(page, "open title").Detail, The(page, "open text").Text));
        Assert.AreEqual(("thing 100", "in the bag: 3", "comes out, 5 of them", "Can be built"), (The(page, "part 1 needed").Text, The(page, "part 1 needed").Detail, The(page, "comes out").Detail, The(page, "open says").Text));
        CollectionAssert.AreEqual(new[] { "Skill: none needed", "Who builds it: You" }, Facts(page));
        Turn(pad); Turn(pad); Turn(pad);
        CollectionAssert.AreEqual(new[] { "Skill in Electricity: 40, needs 30", "Who builds it: You" }, Facts(page));
        pad.Press(DpadDown);
        Assert.AreEqual(("in the bag: 1", "missing, only 1 in the bag", "You lack a part."), (The(page, "part 1 needed").Detail, The(page, "part 2 needed").Detail, The(page, "open says").Text));
        pad.Press(DpadDown);
        Assert.AreEqual(("missing", "in the bag: 1", "You lack the skill."), (The(page, "part 1 needed").Detail, The(page, "part 2 needed").Detail, The(page, "open says").Text));
        CollectionAssert.AreEqual(new[] { "Skill in Electricity: 40, needs 10", "Skill in Machines: 20, needs 50", "Who builds it: You" }, Facts(page));
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void A_presses_the_button_of_the_sheet_in_focus_and_tells_what_the_game_said()
    {
        var (game, frame, _, _, pad) = Open(() => Book);
        game.Press = sheet => sheet.ButtonText ?? "It is done.";
        Turn(pad); Turn(pad); Turn(pad);
        Assert.AreEqual("A Build it, B Back", pad.Prompts);
        pad.Press(A);
        Assert.AreEqual("It is done.", frame.Notice);
        pad.Press(DpadDown, DpadDown);
        Assert.AreEqual("A Why not, B Back", pad.Prompts);
        pad.Press(A);
        Assert.AreEqual("You lack the skill.", frame.Notice);
        CollectionAssert.AreEqual(new[] { "Learned 2400", "Found 4000" }, game.Built);
        Turn(pad); pad.Press(A);
        Assert.AreEqual((2, "B Back"), (game.Built.Count, pad.Prompts), "nothing to build in an empty part");
        pad.Press(B);
        Assert.AreEqual(PadLayer.World, game.Frame.Window);
    }

    [TestMethod]
    public void An_npc_who_builds_is_named_and_sheets_that_are_not_read_leave_the_page_whole()
    {
        AreaSchematicsBook? book = null;
        var (game, _, page, _, pad) = Open(() => book);
        Assert.AreEqual("The schematics are not read:  grey", Rows(page));
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        pad.Press(A);
        Assert.IsEmpty(game.Built);
        (book, game.NpcBuilder) = (Book, "The smith");
        pad.Wait(.05);
        Assert.AreEqual("Who builds it: The smith", Facts(page)[^1]);
    }

    [TestMethod]
    public void A_part_of_a_craft_the_game_does_not_know_leaves_the_page_whole()
    {
        var strange = Sheet(4100, 0, AssemblyButton.ExpertiseLacking, first: new(120, 7, true, false, -20, 9, 1), second: new(121, 8, false, false, 0, -1));
        var (_, _, page, _, pad) = Open(() => Book with { Sheets = [strange] });
        Turn(pad);
        CollectionAssert.AreEqual(new[] { "Skill: too low", "Who builds it: You" }, Facts(page));
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void A_sheet_is_built_through_the_session_and_leaves_what_can_be_built()
    {
        using var session = AreaSchematicsTests.Hero();
        var data = AreaSchematicsTests.Data();
        var (game, frame, page, stack, pad) = Open(() => AreaSchematics.Book(session, data, AreaSchematicsTests.InBag, MesTextProfile.Windows1252));
        game.Press = sheet =>
        {
            var result = session.AssembleSchematic(session.Version, data.Catalog.Read(sheet.Record).Record!, AreaSchematicsTests.InBag, data.Facts, data.Kind, AreaInventoryHost.DiagnosticInsertCheck);
            return result.Disposition == GameSessionDisposition.Changed ? AreaSchematics.CompletedText(data, MesTextProfile.Windows1252) : sheet.ButtonText;
        };
        Assert.AreEqual("Widget: learned, can be built", Rows(page));
        pad.Press(A);
        Assert.AreEqual(("Done", "Nothing can be built now:  grey"), (frame.Notice, Rows(page)));
        Assert.IsNotNull(stack.Focus);
        Turn(pad);
        Assert.AreEqual("Widget: learned, part missing grey | Widget: learned, skill too low grey", Rows(page));
        pad.Press(A);
        Assert.AreEqual("Missing", frame.Notice, "the refusal in the game's words");
    }
}
