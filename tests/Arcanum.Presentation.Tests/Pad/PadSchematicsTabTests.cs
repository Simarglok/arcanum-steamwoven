using System.Globalization;
using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The tab Schematics of the page Character and the page of an NPC who builds, by the simulated pad: over made sheets for what they show, over a session for what A does.</summary>
[TestClass]
public sealed class PadSchematicsTabTests
{
    internal static readonly string[] Crafts = ["Herbs", "Chemistry", "Electricity", "Explosives", "Guns", "Machines", "Smithing", "Cures"];

    /// <summary>The sheets of the eight crafts for a hero of a session; what can be built and what was found is given by the test.</summary>
    internal sealed class Workshop(Func<GameSessionOwner?> hero) : IPadSchematicsPort
    {
        public Func<AreaSchematicsBook?>? Read { get; set; }
        public List<AreaSchematicsView> Found { get; } = [];
        /// <summary>The craft and the page of the sheets that can be built; of the others a part is missing.</summary>
        public HashSet<(int Craft, int Page)> Ready { get; } = [];
        public Func<AreaSchematicsView, string?> Press { get; set; } = _ => null;
        public List<string> Built { get; } = [];
        public bool Builds { get; set; } = true;
        public AreaSchematicsBook? Book
        {
            get
            {
                if (Read is not null) return Read();
                if (hero()?.QueryHeroTechnology() is not { } known) return null;
                var degrees = known.Select(craft => craft.Degree).ToArray();
                AreaSchematicsView[] taught = [.. from craft in Enumerable.Range(0, 8) from page in Enumerable.Range(0, 7) select Sheet(2000 + 10 * craft + page, craft, Ready.Contains((craft, page)) ? AssemblyButton.CanAssemble : AssemblyButton.ItemMissing, page: page)];
                return new(Crafts, [.. known.Select(craft => craft.Expertise)], [.. taught.Where(sheet => sheet.Page < degrees[sheet.Discipline]), .. Found], degrees, taught);
            }
        }
        public string NameOf(AreaSchematicSlot slot) => "thing " + slot.Prototype;
        public string? Build(AreaSchematicsView sheet) { Built.Add(sheet.Tab + " " + sheet.Record); return Press(sheet); }
    }

    private static AreaSchematicsView Sheet(int record, int craft, AssemblyButton button, AreaSchematicTab tab = AreaSchematicTab.Learned, AreaSchematicSlot? first = null, AreaSchematicSlot? second = null, int quantity = 1, int page = 0) =>
        new(tab, craft, Crafts[craft], page, 1, record, false, "Sheet " + record, "How it is made.", first ?? new(100, 1, true, true, 0, craft, 3), second ?? new(101, 2, button != AssemblyButton.ItemMissing, true, 0, craft, 1),
            new(102, 3, true, true, 0, craft), quantity, button, button switch { AssemblyButton.CanAssemble => null, AssemblyButton.ItemMissing => "You lack a part.", _ => "You lack the skill." }, "", 40, null, RecordArt: 700 + record);

    private static AreaSchematicsView Foreign => Sheet(4000, 2, AssemblyButton.ExpertiseLacking, AreaSchematicTab.Found, first: new(111, 5, false, true, -10, 2), second: new(112, 6, true, false, -50, 5, 1));

    private static (Workshop Shop, PadCharacterPageTests.Play Play) Open(Action<Workshop>? set = null, int points = 5, int stats = 20)
    {
        var sheet = new PadCharacterPageTests.Sheet { Session = PadCharacterPageTests.Hero(points, stats, level: 20) };
        var shop = new Workshop(() => sheet.Session);
        set?.Invoke(shop);
        return (shop, PadCharacterPageTests.Open(sheet, schematics: shop).Part().Part().Part());
    }

    /// <summary>What can be built, a craft to learn from, a sheet that goes after it was built, and an NPC (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, Action<Workshop>? set, params string[] way)
        {
            var (shop, play) = Open(set);
            foreach (var id in way) play.Go(id);
            play.Pad.Wait(.5);
            return new("schematics, " + name, play.Pad, () => string.Join(", ", [.. shop.Built, .. play.Sheet.Orders]), () => play.Sheet.Follow(play.Stack, play.Frame));
        }
        static void Found(Workshop shop) => shop.Found.AddRange([Foreign, Sheet(4001, 0, AssemblyButton.CanAssemble, AreaSchematicTab.Found, quantity: 5), Sheet(4002, 1, AssemblyButton.CanAssemble, AreaSchematicTab.Found)]);
        yield return () => Scene("nothing can be built", null);
        yield return () => Scene("can be built", Found, "found 4001");
        yield return () => Scene("found", Found, PadSchematicsTab.Found, "found 4000");
        yield return () => Scene("a craft", null, "craft 2", "sheet 14");
        yield return () => Scene("the parts are used up", shop => { Found(shop); shop.Press = sheet => { shop.Found.Remove(sheet); return "Done."; }; }, "found 4001");
        yield return () => { var (shop, _, _, pad) = Npc(); pad.Press(DpadRight); return new("schematics, an NPC", pad, () => string.Join(", ", shop.Built), () => { }); };
    }

    private static (Workshop Shop, List<string> Ways, PadSchematicsPage Page, PadDriver Pad) Npc(string? name = "The smith")
    {
        var shop = new Workshop(() => null) { Read = () => new(Crafts, [0, 0, 40, 0, 0, 20, 0, 0], [Sheet(2020, 2, AssemblyButton.CanAssemble)], [0, 0, 1, 0, 0, 0, 0, 0], [Sheet(2020, 2, AssemblyButton.CanAssemble), Sheet(2021, 2, AssemblyButton.ItemMissing, page: 1)]) };
        var (game, ways) = (new PadPageFrameTests.Game(), new List<string>());
        PadStack stack = null!;
        var page = new PadSchematicsPage(shop, game.Measure, () => stack, () => TestLook.Now, new(game), () => name, () => ways.Add("to the tab"), () => ways.Add("leave"));
        stack = new(PadOriginalPage.Pages(() => { }, new PadPageFrame(game), page));
        stack.Follow(PadSchematicsPage.Id);
        return (shop, ways, page, new PadDriver(stack).Wait(.05));
    }

    private static string[] Rows(PadCharacterPageTests.Play play, string list) => [.. play.Page.Elements().Where(element => element.List == list).Select(row => $"{row.Text}: {row.Detail}{(row.Grey ? " grey" : "")}")];

    [TestMethod]
    public void The_column_holds_what_can_be_built_the_crafts_and_what_was_found_and_the_focus_opens_a_row()
    {
        var (_, play) = Open(shop => { shop.Found.Add(Foreign); shop.Found.Add(Sheet(4001, 0, AssemblyButton.CanAssemble, AreaSchematicTab.Found, quantity: 5)); });
        Assert.AreEqual(PadSchematicsTab.Ready, play.Stack.Focus);
        CollectionAssert.AreEqual(new[] { "Can be built: 1" }.Concat(Crafts.Select(craft => $"{craft}: 0 of 7 grey")).Append("Found sheets: 2").ToArray(), Rows(play, "crafts"));
        CollectionAssert.AreEqual(new[] { "Sheet 4001: gives 5" }, Rows(play, "schematics"));
        play.Press(DpadUp);
        Assert.AreEqual(PadSchematicsTab.Found, play.Stack.Focus, "the column goes round");
        CollectionAssert.AreEqual(new[] { "Sheet 4000: skill too low", "Sheet 4001: gives 5" }, Rows(play, "schematics"));
        play.Go("craft 2");
        CollectionAssert.AreEqual(new[] { "1. Sheet 2020: Learn · 1 point grey" }, Rows(play, "schematics").Take(1).ToArray());
        play.Press(A);
        Assert.AreEqual("sheet 14", play.Stack.Focus);
        play.Press(DpadLeft);
        Assert.AreEqual("craft 2", play.Stack.Focus);
        Assert.AreEqual(102, PadArt.ReadPrototype(play.Go("sheet 14").The("sheet 14").Picture!), "a row shows what comes out");
    }

    [TestMethod]
    public void A_degree_is_learned_at_its_sheet_and_X_takes_the_last_one_back()
    {
        var (_, play) = Open();
        play.Go("craft 2").Go("sheet 15");
        Assert.AreEqual("B Back", play.Pad.Prompts, "first comes the degree before it");
        Assert.Contains("First comes Sheet 2020", play.Facts);
        play.Go("sheet 14");
        Assert.AreEqual("A Learn · 1 point, B Back", play.Pad.Prompts);
        play.Press(A);
        Assert.AreEqual(("You learned Sheet 2020", 4, "+Tech 2"), (play.Stack.Notice!(), play.Points, string.Join(", ", play.Sheet.Orders)));
        Assert.AreEqual("A Why not, X Take back, B Back", play.Pad.Prompts);
        play.Press(DpadDown, A);
        Assert.AreEqual("2 of 7", play.The("craft 2").Detail);
        play.Press(DpadUp);
        Assert.DoesNotContain("X ", play.Pad.Prompts, "the degree after it holds it");
        play.Press(DpadDown, X);
        Assert.AreEqual(4, play.Points);
        play.Press(DpadLeft, X);
        Assert.AreEqual((5, 0), (play.Points, play.Sheet.Session.QueryHeroTechnology()!.Value[2].Degree), "also from the row of the craft");
    }

    [TestMethod]
    public void A_degree_that_cannot_be_learned_says_why()
    {
        var (_, play) = Open(stats: 5);
        play.Go("craft 2");
        var least = AutoLevelRules.DegreeMinimumIntelligence(1);
        Assert.AreEqual(least > 5, play.The("sheet 14").Detail.StartsWith("needs ", StringComparison.Ordinal), play.The("sheet 14").Detail);
        (_, play) = Open(points: 0);
        play.Go("craft 2").Go("sheet 14");
        Assert.AreEqual(("no points left", "B Back"), (play.The("sheet 14").Detail, play.Pad.Prompts));
    }

    [TestMethod]
    public void The_sheet_in_focus_has_its_drawing_its_parts_the_skill_and_the_word_of_the_game()
    {
        var (_, play) = Open(shop => shop.Found.Add(Foreign));
        play.Go(PadSchematicsTab.Found).Go("found 4000");
        Assert.AreEqual(("Sheet 4000", "Electricity, found", "How it is made."), (play.The("title").Text, play.The("under").Text, play.The("text").Text));
        Assert.AreEqual(4700, PadArt.ReadDrawing(play.The("drawing").Picture!)!.Value.Art);
        Assert.AreEqual(("thing 111", "missing", "thing 112", "in the bag: 1", "comes out"), (play.The("piece 1 name").Text, play.The("piece 1 says").Text, play.The("piece 2 name").Text, play.The("piece 2 says").Text, play.The("piece 3 says").Text));
        Assert.AreEqual("Skill in Electricity 0, needs 10 | Skill in Machines 0, needs 50 | You lack the skill.", play.Facts);
    }

    [TestMethod]
    public void A_builds_and_tells_what_the_game_said_and_a_degree_that_is_not_kept_is_asked_about_first()
    {
        var (shop, play) = Open(shop => { shop.Found.AddRange([Foreign, Sheet(4001, 0, AssemblyButton.CanAssemble, AreaSchematicTab.Found)]); shop.Ready.Add((2, 0)); shop.Press = sheet => sheet.ButtonText ?? "It is done."; });
        play.Go("found 4001").Press(A);
        Assert.AreEqual(("It is done.", play.Page), (play.Stack.Notice!(), play.Stack.Top));
        play.Go(PadSchematicsTab.Found).Go("found 4000");
        Assert.AreEqual("A Why not, B Back", play.Pad.Prompts);
        play.Press(A);
        Assert.AreEqual("You lack the skill.", play.Stack.Notice!());
        play.Pad.Wait(.5); play.Go("craft 2").Go("sheet 14").Press(A);
        play.Pad.Wait(.5);
        play.Press(A);
        Assert.AreEqual("Keep the point you spent?", play.The("title").Text);
        Assert.Contains("Sheet 2020", play.The("text").Text);
        play.Pad.Wait(.5);
        play.Press(A);
        Assert.AreEqual((2, play.Page), (shop.Built.Count, play.Stack.Top), "the focus is on Back");
        play.Pad.Wait(.5);
        play.Press(A, DpadLeft); play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual("Found 4001, Found 4000, Learned 2020", string.Join(", ", shop.Built));
        Assert.DoesNotContain("X ", play.Pad.Prompts, "the point is kept");
        play.Press(B);
        Assert.IsFalse(play.Sheet.Open, "nothing is left to ask about");
    }

    [TestMethod]
    public void A_sheet_is_built_through_the_session_and_leaves_what_can_be_built()
    {
        using var session = AreaSchematicsTests.Hero();
        var data = AreaSchematicsTests.Data();
        var (shop, play) = Open(shop => shop.Read = () => AreaSchematics.Book(session, data, AreaSchematicsTests.InBag, MesTextProfile.Windows1252));
        shop.Press = sheet =>
        {
            var result = session.AssembleSchematic(session.Version, data.Catalog.Read(sheet.Record).Record!, AreaSchematicsTests.InBag, data.Facts, data.Kind, AreaInventoryHost.DiagnosticInsertCheck);
            return result.Disposition == GameSessionDisposition.Changed ? AreaSchematics.CompletedText(data, MesTextProfile.Windows1252) : sheet.ButtonText;
        };
        CollectionAssert.AreEqual(new[] { "Widget: gives 2" }, Rows(play, "schematics"));
        play.Press(DpadRight, A);
        Assert.AreEqual(("Done", "Nothing can be built now:  grey"), (play.Stack.Notice!(), Rows(play, "schematics").Single()));
        Assert.IsNotNull(play.Stack.Focus);
        var book = shop.Book!;
        CollectionAssert.AreEqual(book.Sheets.Where(sheet => sheet.Tab == AreaSchematicTab.Learned).ToArray(), book.Taught.Where(sheet => sheet.Page < book.Degrees[sheet.Discipline]).ToArray(), "what is known is among what is taught");
    }

    [TestMethod]
    public void An_npc_who_builds_has_a_page_without_points_and_the_window_of_the_hero_leads_to_his_tab()
    {
        var (shop, ways, page, pad) = Npc();
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        Assert.AreEqual("The smith builds", page.Elements()[0].Text);
        pad.Press(DpadDown, DpadDown, DpadDown, DpadRight);
        Assert.AreEqual(("sheet 14", "A Build it, B Back"), (pad.Stack.Focus, pad.Prompts));
        pad.Press(A, DpadDown);
        Assert.AreEqual(("Learned 2020", "B Back"), (string.Join(",", shop.Built), pad.Prompts), "what he has not learned he does not build");
        pad.Press(B);
        CollectionAssert.AreEqual(new[] { "leave" }, ways);
        CollectionAssert.Contains(Npc(null).Ways, "to the tab");
    }

    [TestMethod]
    public void Sheets_that_are_not_read_or_name_a_craft_the_game_does_not_know_leave_the_page_whole()
    {
        var (_, play) = Open(shop => shop.Read = () => null);
        CollectionAssert.AreEqual(new[] { "The schematics are not read:  grey" }, Rows(play, "schematics"));
        Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(play.Page)));
        play.Press(A, X);
        Assert.AreEqual(play.Page, play.Stack.Top);
        (_, play) = Open(shop => shop.Found.Add(Sheet(4100, 0, AssemblyButton.ExpertiseLacking, AreaSchematicTab.Found, first: new(120, 7, true, false, -20, 9, 1), second: new(121, 8, false, false, 0, -1))));
        Assert.AreEqual("You lack the skill.", play.Go(PadSchematicsTab.Found).Go("found 4100").Facts);
        Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(play.Page)));
    }

    [TestMethod]
    public void The_paper_of_a_drawing_is_ruled_and_the_ink_stands_in_its_middle()
    {
        const int width = 160, height = 100;
        var ink = Enumerable.Repeat((byte)255, 60 * 40 * 4).ToArray();
        for (var y = 10; y < 30; y++) for (var x = 5; x < 25; x++) for (var c = 0; c < 3; c++) ink[(y * 60 + x) * 4 + c] = 0;
        Assert.AreEqual((5, 10, 25, 30), PadDrawing.Drawn(ink, 60, 40));
        Assert.IsNull(PadDrawing.Drawn([255, 255, 255, 255], 1, 1));
        var picture = PadDrawing.Compose(width, height, 1, ink, 60, 40);
        int Red(int x, int y) => picture[(y * width + x) * 4];
        Assert.AreEqual((0, 0), (Red(width / 2, height / 2), Red(width / 2 - 15, height / 2)));
        Assert.IsGreaterThan(120, Red(8, 8), "paper");
        var bare = PadDrawing.Compose(width, height, 1, null, 0, 0);
        var blue = Enumerable.Range(0, width).Select(x => Enumerable.Range(0, height).Average(y => bare[(y * width + x) * 4 + 2])).ToArray();
        Assert.IsLessThan(blue.Max() * .8, blue.Min(), "the lines of the ruling");
        CollectionAssert.AreEqual(bare, PadDrawing.Compose(width, height, 1, null, 0, 0), "the same each time");
        Assert.AreEqual((12, 516, 300), PadArt.ReadDrawing(PadArt.Drawing(12, 516.2, 300)));
        Assert.IsNull(PadArt.ReadDrawing(string.Create(CultureInfo.InvariantCulture, $"drawing {1}")));
    }
}
