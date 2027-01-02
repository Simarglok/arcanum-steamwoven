using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the character over a real session: points spent and taken back, the question before they are kept, the schemes, another person's sheet and the editor of a new character, by the simulated pad.</summary>
[TestClass]
public sealed class PadCharacterPageTests
{
    private static MesFile Mes(string text) => MesFile.Parse(Encoding.Latin1.GetBytes(text)).File!;

    // Invented texts under the numbers the sheet reads.
    private static readonly AreaCharacterSheetTexts Words = AreaCharacterSheetTexts.Create(
        Mes("{7}{Derived}{8}{Resists}{17}{No higher}{18}{Too few points}{21}{Skill is full}{28}{A skill leans on it}{33}{Raise dexterity}{106}{Health\nHow much you can take.}{109}{Strength\nHow hard you hit.}{118}{Load\nWhat you can carry.}{128}{Magick shield\nAgainst spells.}"),
        null, null, gameSchemeNames: Mes("{0}{By hand}{50}{Brawler}"), userSchemeNames: Mes("{1}{My own}"));

    internal static GameSessionOwner Hero(int points = 5, int stats = 8, int level = 1)
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [.. Enumerable.Repeat(stats, 8), 0, 0], level, points, 0, null, null, 385, []);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
    }

    // The client's part with the presses of the original's window. The window closes and opens as TerrainViewerApp does it: the editor of the session with it.
    internal sealed class Sheet : IPadCharacterPort
    {
        public PadPageFrameTests.Game Game { get; } = new();
        public GameSessionOwner Session { get; init; } = Hero();
        public AreaCreationEditor? Editor { get; init; }
        public List<string> Orders { get; } = [];
        public string Screen { get; init; } = PadPageFrame.ScreenOf(PadTab.Character);
        public bool Open => Game.Window == Screen;

        public object? Stamp => Open ? (PadHeroPages.StampOf(Session), Person, Texts) : null;
        public PadHeroPages? Hero => Open && Person is null ? PadHeroPages.Of(Session, Texts, SkillTexts, _ => true) : null;
        public PointChange? Point(AdvancementTrack track, int index, bool spend) => Open && Person is null ? Session.QueryHeroPoint(track, index, spend) : null;
        public AreaNpcSheetPages? Person { get; set; }
        public AreaCharacterSheetTexts Texts { get; set; } = Words;
        public SkillTexts? SkillTexts { get; set; }
        public Arcanum.Data.Magic.SpellData? Spells { get; set; }
        public AreaSpellsPageView? College(int college) => Person?.Spells(Spells, college, AutoLevelRules.DefaultSpellWillpower, Session.Rules.Interface.MasteredSpellCostToldShort) ?? AreaSpellsPage.Build(Session, Spells, college);
        public void Press(AreaSheetPage page, int row, bool spend)
        {
            Orders.Add($"{(spend ? "+" : "-")}{page} {row}");
            var changed = page switch
            {
                AreaSheetPage.Stat => Editor?.PressStat(row, spend).Changed ?? (spend ? AreaStatsPage.Spend(Session, row) : AreaStatsPage.Refund(Session, row)).Changed,
                AreaSheetPage.Skill => Editor?.PressSkill(row, spend).Changed ?? (spend ? AreaSkillsPage.Spend(Session, row) : AreaSkillsPage.Refund(Session, row)).Changed,
                AreaSheetPage.Tech => Editor is not null ? Editor.PressTech(row, spend).Disposition == GameSessionDisposition.Changed : (spend ? AreaTechPage.Spend(Session, row) : AreaTechPage.Refund(Session, row)).Changed,
                _ => Editor?.PressSpell(row, spend, Spells).Changed ?? (spend ? AreaSpellsPage.Learn(Session, row, Spells) : AreaSpellsPage.Unlearn(Session, row, Spells)).Changed,
            };
            Assert.IsTrue(changed, "the page asks for nothing the game refuses: " + Orders[^1]);
        }
        public void Keep() { Orders.Add("keep"); Session.CloseHeroEditor(); Session.OpenHeroEditor(); }
        public void Choose(int scheme) { Orders.Add("scheme " + scheme); AreaSchemesPage.Choose(Session, scheme); }
        public bool CanTurn => Person is not null;
        public void Turn(bool next) => Orders.Add(next ? "next person" : "person before");
        public double Measure(string text, double size, bool heavy) => Game.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;

        // The window that is no longer open has dropped the floor.
        public void Follow(PadStack stack, PadPageFrame frame)
        {
            if (Editor is null) { if (Open && Person is null) Session.OpenHeroEditor(); else Session.CloseHeroEditor(); }
            stack.Follow(frame.Screen(Game.Window));
        }
    }

    internal sealed record Play(Sheet Sheet, PadCharacterPage Page, PadStack Stack, PadPageFrame Frame, PadDriver Pad, List<string> Told)
    {
        public Play Press(params ControllerButtons[] buttons) { foreach (var button in buttons) { Pad.Press(button); Sheet.Follow(Stack, Frame); } Pad.Wait(.02); return this; }
        public Play Go(string id) { for (var i = 0; i < 3 && Page.Elements().All(element => element.Id != id); i++) Part(); Stack.SetFocus(id); Pad.Wait(.02); Assert.AreEqual(id, Stack.Focus); return this; }
        public Play Part() { Pad.Triggers(0, 1).Wait(.05).Triggers(0, 0).Wait(.05); return this; }
        public PadElement The(string id) => Stack.Top.Elements().Single(element => element.Id == id);
        /// <summary>What was given to a line and is not kept, as the line says it.</summary>
        public string Bought(string id) => Stack.Top.Elements().SingleOrDefault(element => element.Id == id + " bought")?.Text ?? "";
        public string Facts => string.Join(" | ", Stack.Top.Elements().Where(element => element.Role != "rule" && element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => element.Detail.Length == 0 ? element.Text : $"{element.Text} {element.Detail}")).Replace("\n", " | ", StringComparison.Ordinal);
        public int Points => Sheet.Session.QueryHeroExperience()!.UnspentPoints;
    }

    internal static Play Open(Sheet? sheet = null, PadPutPageTests.Bar? bar = null, IPadSpellsPort? spells = null, IPadSchematicsPort? schematics = null)
    {
        sheet ??= new Sheet();
        schematics ??= new PadSchematicsTabTests.Workshop(() => sheet.Session) { Builds = sheet.Editor is null && sheet.Person is null };
        var (frame, told) = (new PadPageFrame(sheet.Game), new List<string>());
        PadStack stack = null!;
        Action<bool>? finish = sheet.Editor is null ? null : on => { told.Add(on ? "on" : "back"); sheet.Game.Window = PadPages.OutsidePanel; };
        var page = new PadCharacterPage(sheet, frame, () => stack, schematics, finish, bar is null ? null : new(bar, () => stack, () => PadHoldMode.Hold), spells);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open, Notice = () => frame.Notice, Menu = () => told.Add("menu") };
        sheet.Game.Window = sheet.Screen;
        sheet.Follow(stack, frame);
        return new(sheet, page, stack, frame, new PadDriver(stack).Wait(.05), told);
    }

    internal static Sheet NewHero()
    {
        var (creation, hero) = AreaNewCharacterTests.ElfWoman();
        var draft = AreaNewCharacterTests.Session(hero);
        return new() { Session = draft, Editor = new(creation, draft), Screen = PadPages.NewCharacter };
    }

    private static AreaNpcSheetPages Person() => AreaNpcSheetTests.Virgil();

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, Play play) => new(name, play.Pad, () => string.Join(", ", [.. play.Sheet.Orders, .. play.Told]), () => play.Sheet.Follow(play.Stack, play.Frame));
        yield return () => Scene("character", Open());
        yield return () => Scene("skills", Open().Part());
        yield return () => Scene("spells of a new character", Open(NewHero()).Part().Part());
        yield return () => Scene("schematics of a new character", Open(NewHero()).Part().Part().Part());
        yield return () => Scene("spells of another person", Open(new() { Person = Person() }).Part().Part());
        yield return () => Scene("keep the points", Open().Press(A, B));
        yield return () => Scene("schemes", Open().Press(Y));
        yield return () => Scene("new character", Open(NewHero()));
        yield return () => Scene("another person", Open(new() { Person = Person() }));
    }

    [TestMethod]
    public void The_page_holds_every_value_of_the_sheet_and_fits_the_screen()
    {
        foreach (var open in new[] { Open(), Open(NewHero()), Open(new() { Person = Person() }) })
        {
            var ids = new List<string>();
            for (var part = 0; part < 4; part++)
            {
                Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(open.Page)));
                ids.AddRange(open.Page.Elements().Where(element => element.List is not null).Select(element => element.Id));
                // On the last two parts the rows at the left choose what stands beside them, so only these stay.
                foreach (var id in open.Page.Elements().Where(element => element.List is not null && (part < 2 || element.List is "colleges" or "crafts")).Select(element => element.Id).ToArray())
                {
                    open.Stack.SetFocus(id); open.Pad.Wait(.02);
                    Assert.AreEqual(id, open.Stack.Focus, "every line can have the focus");
                }
                open.Part();
            }
            Assert.HasCount(10 + 3 + 16 + 8 + 5, ids.Where(id => id.Split(' ')[0] is "stat" or "experience" or "alignment" or "aptitude" or "skill" or "derived" or "resistance"));
            Assert.HasCount(8 + 16, ids.Where(id => id.Split(' ')[0] is "craft" or "college"));
            Assert.HasCount(ids.Count, ids.Distinct());
        }
    }

    [TestMethod]
    public void The_panel_says_what_a_line_does_what_the_next_step_costs_and_what_is_missing_in_the_words_of_the_game()
    {
        var play = Open(new() { Session = Hero(points: 1) }).Go("stat 2");
        Assert.AreEqual(("Strength", "How hard you hit.", "A point raises it by one"), (play.The("title").Text, play.The("text").Text, play.Facts));
        Assert.AreEqual("1 point to spend", play.The("points").Text);
        Assert.AreEqual("What you can carry.", play.Go("derived 0").The("text").Text);
        Assert.AreEqual(("Magick shield", "Against spells."), (play.Go("resistance 1").The("title").Text, play.The("text").Text));
        play.Go("stat 2").Press(A).Go("stat 0");
        StringAssert.EndsWith(play.Facts, "With one point more | At most 32 | Too few points");
        Assert.DoesNotContain("A Add", play.Pad.Prompts, "a button that does nothing is not named");
        play.Press(A);
        Assert.HasCount(1, play.Sheet.Orders);
    }

    [TestMethod]
    public void A_spends_and_X_takes_back_down_to_what_stood_there_when_the_page_opened()
    {
        var play = Open().Go("stat 2");
        Assert.DoesNotContain("X ", play.Pad.Prompts);
        play.Press(A, A);
        Assert.AreEqual((3, "+2", "10"), (play.Points, play.Bought("stat 2"), play.The("stat 2").Detail));
        play.Press(X, X, X, X);
        Assert.AreEqual((5, ""), (play.Points, play.Bought("stat 2")));
        Assert.AreEqual("+Stat 2, +Stat 2, -Stat 2, -Stat 2", string.Join(", ", play.Sheet.Orders));
        foreach (var id in new[] { "stat 0", "skill 1" }) play.Go(id).Press(A, X);
        play.Go("college 3").Go("spell 15").Press(A, X).Go("craft 2").Go("sheet 14").Press(A, X);
        Assert.AreEqual((5, 12), (play.Points, play.Sheet.Orders.Count), "a pool, a skill, a spell and a degree");
    }

    [TestMethod]
    public void Points_that_were_spent_are_asked_about_on_every_way_out()
    {
        foreach (var way in new[] { B, View, LB, RB })
        {
            var play = Open().Go("stat 2").Press(way);
            Assert.IsFalse(play.Sheet.Open, "nothing was spent, nothing is asked");
            play = Open().Go("stat 2").Press(A, way);
            Assert.IsTrue(play.Stack.Top is PadAnswersPage, $"{way} asks");
            Assert.AreEqual("Keep the point you spent?", play.The("title").Text);
            Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(play.Stack.Top)));
            play.Press(B);
            Assert.IsTrue(play.Sheet.Open && play.Stack.Top == play.Page, "B stays");
            play.Press(way, DpadRight, A);
            Assert.IsTrue(play.Sheet.Open && play.Stack.Top == play.Page && play.Points == 4, "Stay here");
            play.Press(way, A);
            Assert.AreEqual((4, false), (play.Points, play.Sheet.Session.HeroEditorOpen), $"{way}: Keep");
            Assert.AreEqual(way is B or View ? PadLayer.World : PadPageFrame.ScreenOf(way == LB ? PadTab.Inventory : PadTab.Logbook), play.Sheet.Game.Window, $"{way} goes where it leads");
        }
        // The question opens on Keep, also after another answer was given last.
        var again = Open().Go("stat 2").Press(A, B, DpadRight, DpadRight);
        Assert.AreEqual("answer 2", again.Stack.Focus);
        again.Press(B, B);
        Assert.AreEqual("answer 0", again.Stack.Focus);
    }

    [TestMethod]
    public void Take_back_returns_all_points_also_those_that_hold_each_other()
    {
        var play = Open(new() { Session = Hero(points: 20) });
        play.Go("stat 4").Press(A, A, A, A).Go("skill 1").Press(A, A, A).Go("stat 6").Press(A, A);
        play.Go("college 5").Go("spell 25").Press(A).Go("craft 0").Go("sheet 0").Press(A);
        var spent = 20 - play.Points;
        Assert.IsGreaterThan(9, spent);
        play.Press(B);
        Assert.AreEqual($"Keep the {spent} points you spent?", play.The("title").Text);
        play.Press(DpadRight, DpadRight, A);
        Assert.AreEqual((20, false), (play.Points, play.Sheet.Open));
        var hero = play.Sheet.Session.QueryHero()!;
        Assert.IsTrue(hero.Stats.Take(8).All(stat => stat == 8) && hero.Advancement.Colleges.All(rank => rank == 0) && hero.Advancement.TechDegrees.All(degree => degree == 0) && hero.Advancement.BasicSkills.All(skill => skill == 0));
    }

    [TestMethod]
    public void A_step_back_that_a_skill_holds_says_why()
    {
        var play = Open().Go("skill 1");
        while (play.Pad.Prompts.Contains("A Add", StringComparison.Ordinal)) play.Press(A);
        StringAssert.EndsWith(play.Facts.Split(" | +")[0], "Raise dexterity");
        play.Go("stat 4").Press(A).Go("skill 1").Press(A).Go("stat 4");
        StringAssert.EndsWith(play.Facts, "A skill leans on it");
        Assert.DoesNotContain("X ", play.Pad.Prompts);
    }

    [TestMethod]
    public void X_that_took_a_point_back_puts_nothing_on_a_button_until_the_focus_has_moved()
    {
        var bar = new PadPutPageTests.Bar();
        var prowling = $"skill {HotkeyBarRules.ButtonSkill(0)}";
        var play = Open(new() { Session = Hero(stats: 20) }, bar).Go(prowling).Press(A, A, A);
        Assert.AreEqual(2, play.Points);
        for (var i = 0; i < 5; i++) { play.Press(X); play.Pad.Wait(.3); }
        Assert.AreEqual((5, play.Page, 0), (play.Points, play.Stack.Top, bar.Done.Count), "the points are back and X does nothing more");
        Assert.DoesNotContain("X ", play.Pad.Prompts);

        play.Go("stat 2").Go(prowling);
        Assert.Contains("X To a button", play.Pad.Prompts);
        // Two quick presses are one.
        play.Press(X, X);
        Assert.AreEqual((true, 0), (play.Stack.Top is PadPutPage, bar.Done.Count));
        play.Pad.Wait(.3);
        play.Press(X);
        Assert.AreEqual((HotkeyEntry.ForSkill(SkillBarButton.Prowling), play.Page), (bar.Entries[0], play.Stack.Top));

        // The page that is left and opened again begins anew, also on the same line.
        play.Press(A, X);
        Assert.DoesNotContain("X ", play.Pad.Prompts);
        play.Press(B);
        play.Sheet.Game.Window = play.Sheet.Screen; play.Sheet.Follow(play.Stack, play.Frame); play.Pad.Wait(.05);
        Assert.AreEqual(prowling, play.Stack.Focus);
        Assert.Contains("X To a button", play.Pad.Prompts);
    }

    [TestMethod]
    public void One_step_back_at_a_skill_returns_several_points_when_its_level_stays()
    {
        var sheet = new Sheet { Session = Hero(points: 5, stats: 20) };
        // An effect holds the level at 20, so the game takes points back until it changes: all of them.
        Assert.AreEqual(GameSessionDisposition.Changed, sheet.Session.AddHeroEffect(sheet.Session.Version, new(120, [new(EffectAttributeKind.BasicSkill, 1, EffectChangeOperator.Add, 20)]), EffectCause.Spell).Disposition);
        var play = Open(sheet).Go("skill 1").Press(A, A, A);
        Assert.AreEqual(2, play.Points);
        play.Press(X);
        Assert.AreEqual((5, "+Skill 1, +Skill 1, +Skill 1, -Skill 1"), (play.Points, string.Join(", ", play.Sheet.Orders)));
    }

    [TestMethod]
    public void A_full_line_names_no_next_step_also_without_a_point_to_spend()
    {
        foreach (var (id, words) in new[] { ("skill 1", "Skill is full"), ("college 5", "This is the most there is"), ("craft 1", "This is the most there is") })
            foreach (var left in new[] { 0, 3 })
            {
                var steps = id == "craft 1" ? 7 : 5;
                var play = Open(new() { Session = Hero(steps + left, stats: 20, level: 50) }).Go(id);
                for (var i = 0; i < steps; i++) { if (id != "skill 1") play.Go(id == "craft 1" ? $"sheet {7 + i}" : $"spell {25 + i}"); play.Press(A); }
                play.Go(id);
                Assert.AreEqual(left, play.Points, id);
                StringAssert.Contains(play.Facts, words, $"{id}, {left} points left");
                Assert.DoesNotContain("next step", play.Facts, $"{id}, {left} points left");
                if (id != "skill 1") continue;
                // Lowered by an effect the skill is still full.
                Assert.AreEqual(GameSessionDisposition.Changed, play.Sheet.Session.AddHeroEffect(play.Sheet.Session.Version, new(120, [new(EffectAttributeKind.BasicSkill, 1, EffectChangeOperator.Add, -8)]), EffectCause.Spell).Disposition);
                Assert.AreEqual("12", play.The(id).Detail);
                StringAssert.Contains(play.Facts, words, $"lowered, {left} points left");
                Assert.DoesNotContain("next step", play.Facts, $"lowered, {left} points left");
            }
    }

    [TestMethod]
    public void A_sheet_that_was_closed_with_the_mouse_and_opened_again_starts_from_the_kept_points()
    {
        var play = Open().Go("stat 2").Press(A);
        Assert.AreEqual("+1", play.Bought("stat 2"));
        // The mouse closes and opens the window; the pad's page is not drawn meanwhile and the session has no new revision.
        play.Sheet.Session.CloseHeroEditor();
        play.Sheet.Session.OpenHeroEditor();
        Assert.AreEqual("", play.Bought("stat 2"));
        play.Pad.Wait(.02);
        Assert.DoesNotContain("X ", play.Pad.Prompts);
        play.Press(B);
        Assert.IsFalse(play.Sheet.Open, "nothing is left to ask about");
    }

    [TestMethod]
    public void The_menu_button_and_a_window_closed_by_the_game_ask_nothing()
    {
        var play = Open().Go("stat 2").Press(A, Menu);
        Assert.AreEqual("menu", string.Join(",", play.Told), "the sheet stays open under the menu, so nothing is lost");
        Assert.AreEqual(play.Page, play.Stack.Top);
        play.Press(B);
        play.Sheet.Game.Window = PadLayer.World; play.Press();
        play.Sheet.Follow(play.Stack, play.Frame);
        Assert.AreEqual((PadLayer.World, 4), (play.Stack.Top.Layer.Id, play.Points), "the question goes with its page");
    }

    [TestMethod]
    public void Y_shows_the_schemes_and_A_chooses_one()
    {
        var play = Open().Press(Y);
        CollectionAssert.AreEqual(new[] { "By hand", "My own", "Brawler" }, play.Stack.Top.Elements().Where(element => element.List is not null).Select(element => element.Text).ToArray());
        Assert.AreEqual("chosen", play.The("scheme 0").Detail);
        play.Press(DpadDown, DpadDown, A);
        Assert.AreEqual((50, play.Page), (play.Sheet.Session.QueryHero()!.Advancement.AutoLevelScheme, play.Stack.Top));
    }

    [TestMethod]
    public void Another_persons_sheet_changes_nothing_and_LB_and_RB_lead_to_the_next_companion()
    {
        var play = Open(new() { Person = Person() }, new()).Go("skill 5");
        Assert.AreEqual("Y Schemes, B Back", play.Pad.Prompts);
        Assert.AreEqual("Virgil", play.The("head").Text);
        play.Press(A, X, RB, LB, Y, A);
        Assert.AreEqual("next person, person before", string.Join(", ", play.Sheet.Orders), "the schemes are only shown");
        play.Press(B, B);
        Assert.IsFalse(play.Sheet.Open, "B leaves it without a question");
    }

    [TestMethod]
    public void X_puts_one_of_the_four_skills_on_a_button_where_nothing_was_spent_on_it()
    {
        var bar = new PadPutPageTests.Bar();
        var play = Open(bar: bar);
        foreach (var row in Enumerable.Range(0, 16))
        {
            play.Go($"skill {row}");
            var names = Enumerable.Range(0, 4).Any(button => HotkeyBarRules.ButtonSkill(button) == row);
            Assert.AreEqual(names, play.Pad.Prompts.Contains("X To a button", StringComparison.Ordinal), $"skill {row}");
            if (!names) continue;
            play.Press(X).Pad.Wait(.3);
            Assert.IsTrue(play.Stack.Top is PadPutPage, $"skill {row}");
            play.Press(A);
            Assert.AreEqual((play.Page, $"skill {row}"), (play.Stack.Top, play.Stack.Focus), "the page is there again");
        }
        CollectionAssert.AreEquivalent(Enum.GetValues<SkillBarButton>().Select(HotkeyEntry.ForSkill).ToArray(), bar.Entries.Where(entry => !entry.IsEmpty).ToArray());
        play.Go($"skill {HotkeyBarRules.ButtonSkill(0)}").Press(A);
        Assert.Contains("X Take back", play.Pad.Prompts);
        Assert.DoesNotContain("To a button", Open(NewHero(), bar).Go($"skill {HotkeyBarRules.ButtonSkill(0)}").Pad.Prompts, "a draft has no buttons yet");
        Assert.DoesNotContain("To a button", Open().Go($"skill {HotkeyBarRules.ButtonSkill(0)}").Pad.Prompts, "without the choice of a button nothing offers it");
    }

    [TestMethod]
    public void What_an_attribute_promises_with_one_point_more_is_what_stands_there_after_the_press()
    {
        var told = 0;
        // Also over the steps of the rules: a low strength, a beauty that changes the reaction and the values past the usual ones.
        foreach (var stats in new[] { 5, 8, 11, 19 })
            for (var row = 2; row < 10; row++)
            {
                var play = Open(new() { Session = Hero(stats: stats) }).Go($"stat {row}");
                string[] lines = ["stat 0", "stat 1", .. Enumerable.Range(0, 8).Select(i => $"derived {i}")];
                var (now, then) = (lines.Select(id => play.The(id).Detail).ToArray(), lines.Select(id => play.The(id).Then).ToArray());
                if (!play.Pad.Prompts.Contains("A Add", StringComparison.Ordinal)) continue;
                play.Press(A);
                for (var i = 0; i < lines.Length; i++) Assert.AreEqual(then[i] ?? now[i], play.The(lines[i]).Detail, $"{lines[i]} with the focus on stat {row} at {stats}");
                told += then.Count(value => value is not null);
            }
        Assert.IsGreaterThan(20, told);
    }

    [TestMethod]
    public void The_level_a_skill_can_reach_goes_in_the_steps_points_buy_and_keeps_to_the_attribute()
    {
        string[] Of(int stats) => [.. Open(new() { Session = Hero(stats: stats) }).Go("stat 4").Facts.Split(" | ")];
        Assert.Contains("They go to level 0", Of(5));
        Assert.Contains("They go to level 8", Of(9));
        Assert.Contains("They go to level 20", Of(18));

        // An effect lifts the level to the cap of the attribute: the step that is bought brings only what is left under it.
        var sheet = new Sheet { Session = Hero(stats: 9) };
        sheet.Session.AddHeroEffect(sheet.Session.Version, new(120, [new(EffectAttributeKind.BasicSkill, 1, EffectChangeOperator.Add, 5)]), EffectCause.Spell);
        var play = Open(sheet).Go("skill 1").Press(A);
        var promised = play.Stack.Top.Elements().Single(element => element.Then is not null).Then;
        play.Press(A);
        Assert.AreEqual((3, promised), (play.Points, play.The("skill 1").Detail));
    }

    [TestMethod]
    public void X_held_on_a_skill_that_lies_on_a_button_frees_it_and_its_sign_goes()
    {
        var bar = new PadPutPageTests.Bar();
        var prowling = $"skill {HotkeyBarRules.ButtonSkill(0)}";
        var play = Open(bar: bar).Go(prowling);
        bool Signed() => play.Page.Elements().Any(element => element.Id == $"{prowling} button 0");
        Assert.IsFalse(Signed());
        play.Press(X).Pad.Wait(.3);
        play.Press(A);
        Assert.IsTrue(Signed() && bar.Entries.Contains(HotkeyEntry.ForSkill(SkillBarButton.Prowling)));
        play.Pad.Hold(X, 1.2);
        Assert.AreEqual((false, false, play.Page), (Signed(), bar.Entries.Contains(HotkeyEntry.ForSkill(SkillBarButton.Prowling)), play.Stack.Top));
    }

    [TestMethod]
    public void The_editor_of_a_new_character_records_the_presses_and_leads_on_or_back()
    {
        var play = Open(NewHero()).Go("stat 2").Press(A, Menu, LB);
        Assert.IsTrue(play.Sheet.Open && play.Told.Count == 0, "there are no tabs and no game menu");
        Assert.HasCount(1, play.Sheet.Editor!.Creation.Presses);
        play.Press(B);
        Assert.AreEqual("Go back?", play.The("title").Text);
        play.Press(A);
        Assert.IsTrue(play.Sheet.Open);
        play.Go(PadCharacterPage.Accept);
        Assert.Contains("A Choose", play.Pad.Prompts);
        play.Press(A);
        Assert.AreEqual("on", string.Join(",", play.Told));
        Assert.AreEqual("back", string.Join(",", Open(NewHero()).Press(B).Told), "nothing was given, nothing is asked");
        Assert.AreEqual("back", string.Join(",", Open(NewHero()).Press(A, B, DpadRight, A).Told));
    }

    [TestMethod]
    public void The_page_has_four_parts_and_each_keeps_its_focus()
    {
        var play = Open().Go("skill 9").Part().Go("college 12").Part().Part().Part();
        Assert.AreEqual("skill 9", play.Stack.Focus);
        Assert.AreEqual("college 12", play.Part().Stack.Focus);
        foreach (var sheet in new[] { new Sheet(), NewHero(), new Sheet { Person = Person() } })
            CollectionAssert.AreEqual(new[] { "Attributes", "Skills", "Spells", "Schematics" }, Open(sheet).Page.Elements().Where(element => element.Strip == "part" && element.Text.Length > 0).Select(element => element.Text).ToArray(), "the crafts and the colleges have no part of their own any more");
    }

    [TestMethod]
    public void The_question_counts_the_points_of_every_part_once_and_one_answer_takes_all_of_them_back()
    {
        var play = Open().Go("stat 2").Press(A).Go("skill 1").Press(A).Go("college 3").Go("spell 15").Press(A).Go("craft 2").Go("sheet 14").Press(A, B);
        Assert.AreEqual("Keep the 4 points you spent?", play.The("title").Text);
        play.Press(DpadRight, DpadRight, A);
        Assert.AreEqual((5, false), (play.Points, play.Sheet.Open));
        play = Open().Go("college 3").Go("spell 15").Press(A, RB);
        Assert.AreEqual("Keep the point you spent?", play.The("title").Text);
        play.Press(A);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Logbook), 1), (play.Sheet.Game.Window, play.Sheet.Session.QueryHero()!.Advancement.Colleges[3]), "asked once, and then the page leads on");
    }

    [TestMethod]
    public void A_new_character_learns_a_spell_and_a_degree_goes_on_from_there_and_has_nothing_to_cast_or_build()
    {
        var play = Open(NewHero(), new PadPutPageTests.Bar()).Go("college 3").Go("spell 15");
        Assert.AreEqual("A Learn · 1 point, B Back", play.Pad.Prompts);
        play.Press(A);
        Assert.AreEqual("X Take back, B Back", play.Pad.Prompts);
        play.Press(DpadRight);
        Assert.AreEqual(PadCharacterPage.Accept, play.Stack.Focus);
        play.Press(DpadLeft);
        Assert.AreEqual("spell 15", play.Stack.Focus);
        play.Part().Press(DpadRight, A);
        Assert.AreEqual("sheet 0", play.Stack.Focus);
        Assert.HasCount(2, play.Sheet.Editor!.Creation.Presses);
        Assert.IsFalse(play.Page.Elements().Any(element => element.Id is PadSchematicsTab.Ready or PadSchematicsTab.Found or "active head"));
        Assert.AreEqual("X Take back, B Back", play.Pad.Prompts);
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed text of the sheet stands whole in the panel and each row holds its name and value. Only counts and sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_text_of_the_sheet_fits_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the sheet; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var skills = SkillTexts.Load(stack).Texts!;
        var spells = Arcanum.Data.Magic.SpellData.Open(stack, Arcanum.Data.Magic.SpellRecordMode.LikeOriginal, DataFixProfile.Steamwoven).Data!;
        var play = Open(new() { Texts = AreaCharacterSheetTexts.Load(stack), SkillTexts = skills, Spells = spells });
        var (faults, lines, longest) = (new List<string>(), 0, 0);
        // The spells and the schematics have checks of their own.
        for (var part = 0; part < 2; part++, play.Part())
        {
            string[] ids = [.. play.Page.Elements().Where(element => element.List is not null).Select(element => element.Id)];
            var last = ids[^1];
            foreach (var id in ids)
            {
                play.Stack.SetFocus(id); play.Pad.Wait(.02);
                lines++;
                foreach (var element in play.Page.Elements())
                {
                    if (element.Kind == PadElementKind.Reading && element.Detail.Length == 0)
                    {
                        longest = Math.Max(longest, element.Text.Length);
                        if (PadPicture.TextHeight(element.Text, element.Box.Width, element.TextSize, false, play.Sheet.Measure) + 8 > element.Box.Height) faults.Add($"{id}: '{element.Id}' of {element.Text.Length} letters is cut");
                    }
                    else if (element.Text.Length > 0 && element.Kind != PadElementKind.Panel && play.Sheet.Measure(element.Text, element.TextSize, element.TakesFocus || element.Strong) + play.Sheet.Measure(element.Detail, element.TextSize, true) + (element.Detail.Length > 0 ? 14 : 0) > element.Box.Width - (element.Kind == PadElementKind.Entry ? 2 * (element.Inset ?? PadPicture.Padding) : 0)
                        && element.Box.Height <= 48) faults.Add($"'{element.Id}' is wider than its row");
                }
                if (id is not ("experience" or "next level") && play.Page.Elements().All(element => element.Id != "text")) faults.Add($"{id} has no text");
                if (id == last) PadTextSizeTests.Larger(play.Pad, "part " + part, faults, everyFocus: true);
            }
        }
        Console.WriteLine($"lines={lines} longest={longest} faults={faults.Count}");
        Assert.AreEqual(42, lines);
        Assert.AreEqual("", string.Join("\n", faults.Distinct().Take(20)));
    }
}
