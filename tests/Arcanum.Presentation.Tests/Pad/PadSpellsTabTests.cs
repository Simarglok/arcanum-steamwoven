using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The tab Spells of the page Character: what is known and what can be learned, the casts, the spells that are active and those of the held thing, by the simulated pad.</summary>
[TestClass]
public sealed class PadSpellsTabTests
{
    private sealed class Mage : IPadSpellsPort
    {
        public Func<bool> PageOpen { get; set; } = () => false;
        public int College { get; set; } = 3;
        public List<PadKeptSpell> Up { get; } = [];
        public List<string> Asked { get; } = [];
        public string? Refuses { get; set; }

        public void Choose(int college) { Asked.Add($"choose {college}"); College = college; }
        public IReadOnlyList<PadKeptSpell> Kept => Up;
        public int Places { get; set; } = 3;
        public PadHeldSpells? Held { get; set; }
        public string? Description(int spell) => $"Text of {spell}.";
        public Func<int, bool, SpellAmountForecast?> Tells { get; set; } = (_, _) => null;
        public SpellAmountForecast? Amounts(int spell, bool held) => Tells(spell, held);
        public string? Creature(int prototype) => Names(prototype);
        public Func<int, string?> Names { get; set; } = prototype => $"Creature {prototype}";
        public int CastPoints => 4;
        public bool Locked { get; set; }
        public string? Cast(int spell) { Asked.Add($"cast {spell}, page {(PageOpen() ? "open" : "closed")}"); return Refuses; }
        public string? CastHeld(int slot) { Asked.Add($"cast held {slot}, page {(PageOpen() ? "open" : "closed")}"); return Refuses; }
        public HotkeyEntry? HeldEntry(int slot) => Held?.Spells.FirstOrDefault(spell => spell.Slot == slot) is { } spell ? HotkeyEntry.ForItemSpell("staff", spell.Spell) : null;
        public void End(int run) { Asked.Add($"end {run}"); Up.RemoveAll(kept => kept.Run == run); }
        public void Keep(int run, int spell, bool ending = false) => Up.Add(new(run, spell, $"Kept {spell}", ending, PadArt.Spell(spell)));
    }

    private static PadHeldSpells Staff(params PadHeldSpell[] spells) => new("Old staff", "12 charges", spells, "staff");

    /// <summary>A hero who knows two spells of the fourth college and all of the fourteenth, with points left.</summary>
    private static (Mage Mage, PadPutPageTests.Bar Bar, PadCharacterPageTests.Play Play) Open(Action<Mage>? set = null, int points = 5, int stats = 20, int level = 50, (int College, int Ranks)[]? known = null, SpellData? data = null, bool empty = false)
    {
        known ??= empty ? [] : [(3, 2), (13, 5)];
        var session = PadCharacterPageTests.Hero(points + known.Sum(college => college.Ranks), stats, level);
        session.OpenHeroEditor();
        foreach (var (college, ranks) in known) for (var i = 0; i < ranks; i++) Assert.IsTrue(AreaSpellsPage.Learn(session, college, data).Changed);
        session.CloseHeroEditor();
        var (mage, bar) = (new Mage(), new PadPutPageTests.Bar());
        set?.Invoke(mage);
        var play = PadCharacterPageTests.Open(new() { Session = session, Spells = data }, bar, mage);
        mage.PageOpen = () => play.Sheet.Open;
        play.Part().Part();
        return (mage, bar, play);
    }

    private static string[] Rows(PadCharacterPageTests.Play play, string list) => [.. play.Page.Elements().Where(element => element.List == list).Select(row => $"{row.Text}/{row.Detail}{(row.Grey ? " grey" : "")}")];
    private static string Name(PadCharacterPageTests.Play play, string id) => play.The(id).Text;

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, string? refuses, params string[] way)
        {
            var (mage, _, play) = Open(mage =>
            {
                mage.Keep(4, 15); mage.Keep(9, 65); mage.Keep(2, 1, ending: true); mage.Refuses = refuses;
                mage.Held = Staff(new(0, 3, "Harm", true, PadArt.Spell(3)), new(1, 9, "Divine", false, PadArt.Spell(9)));
            });
            foreach (var id in way) play.Go(id);
            play.Pad.Wait(.5);
            return new("spells, " + name, play.Pad, () => string.Join(", ", [.. mage.Asked.Where(asked => !asked.StartsWith("choose", StringComparison.Ordinal)), .. play.Sheet.Orders]), () => play.Sheet.Follow(play.Stack, play.Frame));
        }
        yield return () => Scene("a college", null);
        yield return () => Scene("the cast is refused", "Not now.");
        yield return () => Scene("all known", null, "spells known");
        yield return () => Scene("the held thing", null, "spells held");
    }

    [TestMethod]
    public void The_tab_opens_on_the_college_the_pane_remembers_and_chooses_none_by_itself()
    {
        var (mage, _, play) = Open();
        Assert.AreEqual("spell 15", play.Stack.Focus);
        Assert.IsTrue(play.The("college 3").Marked);
        Assert.IsEmpty(mage.Asked);
        (_, _, play) = Open(mage => mage.College = 14);
        Assert.AreEqual("college 14", play.Stack.Focus, "nothing of it is learned");
        Assert.IsFalse(play.The("college 14").Hidden, "the remembered college is in sight");
        (_, _, play) = Open(mage => mage.College = 13);
        Assert.AreEqual("spell 65", play.Stack.Focus);
        Assert.IsFalse(play.The("college 13").Hidden, "also while the focus is on its spells");
    }

    [TestMethod]
    public void A_row_tells_what_a_spell_costs_or_what_it_asks_for_and_the_next_one_that_it_can_be_learned()
    {
        var (_, _, play) = Open(mage => mage.Keep(7, 16));
        var rows = Rows(play, "spells");
        Assert.HasCount(5, rows);
        StringAssert.EndsWith(rows[2], "/Learn · 1 point grey");
        StringAssert.Matches(rows[3], new(@"/level \d+, \S+ \d+ grey$"));
        StringAssert.Contains(rows[1], "active");
        Assert.AreEqual(PadArt.Spell(15), play.The("spell 15").Picture);
        Assert.AreEqual(("2 of 5", "7"), (play.The("college 3").Detail, play.The("spells known").Detail));
        Assert.IsTrue(play.The("college 0").Grey && !play.The("college 3").Grey);
        CollectionAssert.AreEqual(Enumerable.Range(0, 7).Select(_ => true).ToArray(), play.Go("spells known").Page.Elements().Where(element => element.List == "spells").Select(element => !element.Grey).ToArray());
    }

    [TestMethod]
    public void A_learns_the_next_spell_where_it_stands_and_X_takes_the_last_one_back()
    {
        var (mage, _, play) = Open();
        play.Go("spell 18");
        Assert.AreEqual("B Back", play.Pad.Prompts, "first comes the one before it");
        play.Go("spell 17");
        Assert.AreEqual("A Learn · 1 point, B Back", play.Pad.Prompts);
        var name = Name(play, "spell 17");
        play.Press(A);
        Assert.AreEqual(($"You learned {name}", 4, "learned, not kept"), (play.Stack.Notice!(), play.Points, play.The("spell 17").Detail));
        play.Go("spell 16");
        Assert.DoesNotContain("X ", play.Pad.Prompts, "the spell after it holds it");
        play.Go("spell 17").Press(X, X);
        Assert.AreEqual((5, "+Spell 3, -Spell 3"), (play.Points, string.Join(", ", play.Sheet.Orders)), "what was kept before stays");
        play.Press(A).Go("college 3").Press(X);
        Assert.AreEqual(5, play.Points, "also from the row of the college");
        Assert.IsEmpty(mage.Asked);
    }

    [TestMethod]
    public void A_spell_that_cannot_be_learned_says_why_in_its_row_and_A_does_nothing()
    {
        foreach (var (points, stats, level, words) in new[] { (0, 20, 50, "no points left"), (5, 20, 1, "needs level "), (5, 5, 50, "needs ") })
        {
            var (_, _, play) = Open(points: points, stats: stats, level: level, empty: true);
            var at = Enumerable.Range(15, 5).Select(spell => $"spell {spell}").First(id => play.The(id).Detail.StartsWith(words, StringComparison.Ordinal) || play.The(id).Detail.StartsWith("Learn", StringComparison.Ordinal));
            play.Go(at);
            for (var i = 0; i < 4 && play.The(play.Stack.Focus!).Detail.StartsWith("Learn", StringComparison.Ordinal); i++) play.Press(A, DpadDown);
            StringAssert.StartsWith(play.The(play.Stack.Focus!).Detail, words);
            Assert.DoesNotContain("A ", play.Pad.Prompts);
            var before = play.Points;
            play.Press(A);
            Assert.AreEqual(before, play.Points);
        }
    }

    [TestMethod]
    public void The_focus_on_a_college_chooses_it_and_A_goes_to_its_spells()
    {
        var (mage, _, play) = Open();
        play.Press(DpadLeft);
        Assert.AreEqual("college 3", play.Stack.Focus);
        play.Press(DpadDown);
        CollectionAssert.AreEqual(new[] { "choose 4" }, mage.Asked);
        Assert.AreEqual("A To its spells, B Back", play.Pad.Prompts);
        play.Press(A);
        Assert.AreEqual("spell 20", play.Stack.Focus);
        play.Press(DpadLeft);
        Assert.AreEqual("college 4", play.Stack.Focus, "left leads back to the college the spells are of");
        // What the mouse chose meanwhile stays.
        mage.College = 13; play.Pad.Wait(.05);
        Assert.AreEqual("college 13", play.Stack.Focus);
        play.Part(); mage.College = 7; play.Part().Part().Part();
        Assert.AreEqual("college 7", play.Stack.Focus, "also while another tab was open");
        CollectionAssert.AreEqual(new[] { "choose 4" }, mage.Asked);
    }

    [TestMethod]
    public void A_casts_a_known_spell_after_the_page_has_closed_and_a_refusal_tells_why()
    {
        var (mage, _, play) = Open();
        play.Press(DpadDown, A);
        CollectionAssert.AreEqual(new[] { "cast 16, page closed" }, mage.Asked);
        Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id);
        play.Sheet.Game.Window = play.Sheet.Screen; play.Sheet.Follow(play.Stack, play.Frame); play.Pad.Wait(.5);
        Assert.AreEqual("spell 16", play.Stack.Focus, "the page comes back where it was");
        mage.Refuses = "not enough action points";
        play.Press(A);
        Assert.AreEqual("not enough action points", play.Stack.Notice!());
    }

    [TestMethod]
    public void A_cast_asks_about_the_points_and_a_spell_that_is_not_kept_asks_with_the_focus_on_Back()
    {
        var (mage, _, play) = Open();
        play.Go("skill 4").Press(A).Go("spell 15"); play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual(("Keep the point you spent?", "answer 0"), (play.The("title").Text, play.Stack.Focus));
        Assert.IsEmpty(mage.Asked);
        play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual(("cast 15, page closed", 4), (string.Join(",", mage.Asked), play.Points));

        (mage, _, play) = Open();
        play.Go("spell 17").Press(A); play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual("answer 1", play.Stack.Focus);
        Assert.IsEmpty(PadLayerCheck.Faults(play.Stack.Top));
        play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual((play.Page, 0), (play.Stack.Top, mage.Asked.Count));
        play.Pad.Wait(.5); play.Press(A, DpadLeft); play.Pad.Wait(.5); play.Press(A);
        Assert.AreEqual("cast 17, page closed", string.Join(",", mage.Asked));
    }

    [TestMethod]
    public void Y_puts_a_known_spell_or_one_of_the_held_thing_on_a_button_and_held_it_frees_the_button()
    {
        var (mage, bar, play) = Open(mage => mage.Held = Staff(new(0, 3, "Harm", true, "a"), new(2, 9, "Ward", false, "b")));
        StringAssert.Contains(play.Pad.Prompts, "Y To a button");
        play.Press(Y); play.Pad.Wait(.3); play.Press(RB);
        Assert.AreEqual((HotkeyEntry.ForSpell(15), play.Page), (bar.Entries[2], play.Stack.Top), "RB is a slot there and no other page");
        bool Signed() => play.Page.Elements().Any(element => element.Id == "spell 15 button 0");
        Assert.IsTrue(Signed());
        play.Pad.Hold(Y, 1.2);
        Assert.AreEqual((false, HotkeyEntry.Empty, play.Page), (Signed(), bar.Entries[2], play.Stack.Top));
        play.Go("spells held");
        foreach (var (focus, entry) in new[] { ("held 0", HotkeyEntry.ForItemSpell("staff", 3)), ("held 2", HotkeyEntry.ForItemSpell("staff", 9)) })
        {
            play.Go(focus).Press(Y); play.Pad.Wait(.3); play.Press(X);
            Assert.AreEqual(entry, bar.Entries[0], "the pane of a thing lets every spell of it be dragged");
        }
        foreach (var focus in new[] { "college 3", "spell 18" })
        {
            play.Go(focus).Press(Y);
            Assert.AreEqual(play.Page, play.Stack.Top, focus);
        }
        mage.Locked = true;
        play.Go("spell 15").Press(Y);
        Assert.AreEqual(play.Page, play.Stack.Top, "the turn of another");
    }

    [TestMethod]
    public void A_spell_learned_with_a_point_that_is_not_kept_goes_on_a_button_only_after_it_is()
    {
        var (_, bar, play) = Open();
        play.Go("spell 17").Press(A); play.Pad.Wait(.5); play.Press(Y);
        Assert.IsInstanceOfType<PadAnswersPage>(play.Stack.Top);
        play.Pad.Wait(.5); play.Press(DpadLeft, A);
        Assert.IsInstanceOfType<PadPutPage>(play.Stack.Top);
        play.Pad.Wait(.5); play.Press(RB);
        Assert.AreEqual((HotkeyEntry.ForSpell(17), play.Page), (bar.Entries[2], play.Stack.Top));
        play.Press(B);
        Assert.IsFalse(play.Sheet.Open, "the point was kept then, nothing is asked again");
    }

    [TestMethod]
    public void The_active_spells_stand_in_five_places_and_only_A_held_ends_one()
    {
        var (mage, _, play) = Open(mage => { mage.Places = 4; mage.Keep(4, 15); mage.Keep(9, 65); mage.Keep(5, 1, ending: true); });
        Assert.AreEqual("Active spells: 3 of 4", play.The("active head").Text);
        CollectionAssert.AreEqual(new[] { "kept 4", "kept 9", "kept 5" }, play.Page.Elements().Where(element => element.List == "active").Select(element => element.Id).ToArray());
        Assert.AreEqual(("free", PadHead.None, "", PadHead.Locked), (play.The("place 4").Text, play.The("place 4").Head, play.The("place 5").Text, play.The("place 5").Head));
        for (var i = 0; i < 5; i++) play.Press(DpadDown);
        Assert.AreEqual("kept 4", play.Stack.Focus, "down from the last spell");
        play.Press(DpadRight);
        Assert.AreEqual(("kept 9", "Text of 65."), (play.Stack.Focus, play.The("text").Text));
        play.Press(A);
        Assert.IsEmpty(mage.Asked, "a short press ends nothing");
        play.Pad.Hold(A, .6);
        Assert.IsEmpty(mage.Asked);
        play.Pad.Hold(A, 1.2);
        CollectionAssert.AreEqual(new[] { "end 9" }, mage.Asked);
        StringAssert.EndsWith(play.Stack.Notice!(), " ends");
        play.Pad.Wait(.05);
        Assert.StartsWith("kept ", play.Stack.Focus!);
        play.Stack.SetFocus("kept 5"); play.Pad.Wait(.05);
        Assert.AreEqual("B Back", play.Pad.Prompts, "one that is ending is ended once");
        // The same on the row of an active spell, where a short press casts.
        play.Go("spell 15"); play.Pad.Hold(A, 1.2);
        CollectionAssert.AreEqual(new[] { "end 9", "end 4" }, mage.Asked);
    }

    [TestMethod]
    public void A_spell_tells_what_it_does_now_also_one_not_learned_and_one_of_the_held_thing()
    {
        SpellAmountForecast Harm(int now) => new([new(false, 0, SpellAmountWhole.None, now, now, 3, 40)], 0, Arcanum.Simulation.Combat.GameDifficulty.Normal);
        SpellAmountForecast Own(int now) => Harm(now) with { Price = new(1, 0, true) };
        var (mage, _, play) = Open(mage =>
        {
            mage.Tells = (spell, held) => held ? Own(9) : spell is 15 or 19 ? Harm(21) : null;
            mage.Held = Staff(new(0, 55, "Own", true, "a"), new(1, 56, "By itself", false, "b"));
        });
        string[] Facts() => play.Facts.Split(" | ");
        Assert.Contains("Damage 21 (max 40)", Facts());
        mage.Tells = (spell, held) => held ? Own(9) : Harm(14);
        Assert.Contains("Damage 14 (max 40)", Facts(), "the open page asks anew each time it is drawn");
        play.Go("spell 19");
        Assert.Contains("Damage 14 (max 40)", Facts());
        Assert.IsTrue(Facts().Any(fact => fact.StartsWith("Level ", StringComparison.Ordinal) && fact.Contains(", you have 50", StringComparison.Ordinal)));
        Assert.IsFalse(Facts().Any(fact => fact.StartsWith("In a turn", StringComparison.Ordinal)));
        play.Go("spells held").Go("held 0");
        CollectionAssert.AreEqual(new[] { "Damage 9 (max 40)", "Cost 1 charge", "Left 12 charges", "In a turn 4 points" }, Facts());
        play.Press(A);
        CollectionAssert.Contains(mage.Asked, "cast held 0, page closed");
        (_, _, play) = Open(mage => mage.Held = Staff(new PadHeldSpell(1, 56, "By itself", false, "b")));
        play.Go("spells held").Go("held 1");
        CollectionAssert.AreEqual(new[] { "Left 12 charges" }, play.Facts.Split(" | "), "one that acts by itself is not cast from here");
        Assert.DoesNotContain("A ", play.Pad.Prompts);
    }

    [TestMethod]
    public void When_the_thing_leaves_the_hand_the_focus_goes_to_what_is_known()
    {
        var (mage, _, play) = Open(mage => mage.Held = Staff(new PadHeldSpell(0, 33, "Harm", true, "a")));
        play.Go("spells held").Go("held 0");
        mage.Held = null;
        play.Pad.Wait(.05);
        Assert.AreEqual("spells known", play.Stack.Focus);
        Assert.IsEmpty(mage.Asked);
    }

    [TestMethod]
    public void In_the_turn_of_another_nothing_is_cast_ended_or_chosen()
    {
        var (mage, _, play) = Open(mage => mage.Keep(4, 15));
        mage.Locked = true;
        play.Press(A); play.Pad.Hold(A, 1.2);
        play.Press(DpadLeft, DpadDown);
        play.Stack.SetFocus("kept 4"); play.Pad.Wait(.05); play.Pad.Hold(A, 1.2);
        Assert.IsEmpty(mage.Asked);
    }

    [TestMethod]
    public void Every_state_of_the_tab_keeps_the_rules_of_size_and_reach()
    {
        for (var kept = 0; kept <= 5; kept++)
            for (var held = -1; held <= 5; held += 2)
            {
                var (_, _, play) = Open(mage =>
                {
                    for (var i = 0; i < kept; i++) mage.Keep(i, 10 + i);
                    if (held >= 0) mage.Held = Staff([.. Enumerable.Range(0, held).Select(i => new PadHeldSpell(i, 30 + i, $"Own {i}", true, "a"))]);
                });
                if (held >= 0) play.Go("spells held");
                Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(play.Page).Where(fault => !(fault.Contains("'kept ", StringComparison.Ordinal) && fault.EndsWith("never reached", StringComparison.Ordinal)))), $"{kept} kept, {held} held");
                // The page itself leads from the list to the places.
                play.Go("college 3").Go("spell 15");
                for (var i = 0; i < 5; i++) play.Press(DpadDown);
                Assert.AreEqual(kept > 0 ? "kept 0" : "spell 19", play.Stack.Focus);
                for (var i = 1; i < kept; i++) Assert.AreEqual($"kept {i}", play.Press(DpadRight).Stack.Focus);
                if (held >= 0) play.Go("spells held");
                var shown = play.Page.Elements().Where(element => element is { Hidden: false, TakesFocus: true }).ToArray();
                foreach (var one in shown)
                    foreach (var other in shown)
                        Assert.IsTrue(ReferenceEquals(one, other) || one.Box.Right <= other.Box.X || other.Box.Right <= one.Box.X || one.Box.Bottom <= other.Box.Y || other.Box.Bottom <= one.Box.Y, $"{kept} kept, {held} held: {one.Id} over {other.Id}");
                Assert.IsLessThanOrEqualTo(PadPageFrame.Bottom, shown.Max(element => element.Box.Bottom));
                foreach (var element in play.Page.Elements().Where(element => element.TakesFocus).ToArray())
                {
                    play.Stack.SetFocus(element.Id); play.Pad.Wait(.02);
                    Assert.IsNotNull(play.Stack.Focus);
                }
            }
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed name and explanation of the sixteen colleges and their spells stands whole on the page at every size of the text. Only sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_text_of_the_spells_fits_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the spells; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!;
        var (faults, pages) = (new List<string>(), 0);
        // The hard game has the most lines, and the caster's aptitude the widest numbers. The creatures have their own names.
        var effects = MesFile.Parse(stack.Read(ContentPhase.Candidate(stack.Resolve("rules/effect.mes"), ContentLoadPhase.GameStart)!).Bytes!).File!;
        var (prototypes, descriptions, names) = (ContentPrototypes.Open(stack), ObjectDescriptionCatalog.Load(stack).Catalog!, new AreaCreatureNames());
        SpellForecastCaster Caster(int mastered) => new(new("mage", SpellObjectFacts.PcType, 99), new(true, SpellCostRules.DwarfRace, mastered), number => EffectRules.ReadLoaded(effects, null, number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null,
            file => names.Of(prototypes.Read, descriptions, file) is null ? null : new(SessionSpellCaster.CritterObjectType, 0));
        foreach (var rank in new[] { 0, SpellBookRules.Ranks })
            for (var college = 0; college < SpellBookRules.Colleges; college++)
            {
                var (_, _, play) = Open(mage =>
                {
                    (mage.College, mage.Names) = (college, file => names.Of(prototypes.Read, descriptions, file));
                    mage.Tells = (spell, _) => SpellAmountForecast.Of(SessionSpellRecords.Translate(data.Records[spell]), Caster(rank > 0 ? college : SpellBookRules.NoMastery), Arcanum.Simulation.Combat.GameDifficulty.Hard);
                    for (var kept = 0; rank > 0 && kept < SpellBookRules.Ranks; kept++) mage.Up.Add(new(kept, college * SpellBookRules.Ranks + kept, AreaSpellsPage.SpellName(data, college * SpellBookRules.Ranks + kept), false, "a"));
                }, known: rank == 0 ? [] : [(college, rank)], data: data);
                foreach (var focus in Enumerable.Range(college * SpellBookRules.Ranks, SpellBookRules.Ranks).Select(spell => $"spell {spell}").Append($"college {college}"))
                {
                    play.Go(focus);
                    var (usual, pads) = (play.Page.Elements(), TestLook.Now);
                    faults.AddRange(PadTextSizeTests.Faults(usual, usual, pads, covers: true).Select(fault => $"{focus}, rank {rank}: {fault}"));
                    var panel = usual.Single(element => element.Id == "panel").Box;
                    if (usual.Where(element => element.Box.X >= panel.X && element.Box.Y >= panel.Y && !element.TakesFocus).Max(element => element.Box.Bottom) is var end && end > panel.Bottom) faults.Add($"{focus}, rank {rank}: the panel is {end - panel.Bottom:0} too short");
                    PadTextSizeTests.Larger(play.Pad, $"{focus}, rank {rank}", faults);
                    pages++;
                }
            }
        Console.WriteLine($"pages={pages} faults={faults.Count} {string.Join("; ", faults.Distinct().OrderBy(fault => !fault.Contains("too short", StringComparison.Ordinal)).Take(60))}");
        Assert.AreEqual(192, pages);
        Assert.IsEmpty(faults, string.Join("\n", faults.Distinct().Take(20)));
    }
}
