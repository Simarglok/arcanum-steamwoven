using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of spells: the colleges, their spells, the kept-up ones and those of the held thing, by the simulated pad.</summary>
[TestClass]
public sealed class PadSpellsPageTests
{
    private sealed class Mage : IPadSpellsPort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Pane = true };
        public int[] Ranks { get; } = new int[SpellBookRules.Colleges];
        public int College { get; set; }
        public List<PadKeptSpell> Up { get; } = [];
        public List<string> Asked { get; } = [];
        public string? Refuses { get; set; }
        public bool Mastered { get; set; }
        public SpellData? Data { get; set; }
        public int? Fatigue { get; set; }

        public AreaSpellsPageView? Book
        {
            get
            {
                var view = AreaSpellsPage.BuildFor(Data, College, Ranks, Mastered ? College : -1, CharacterRace.Human, AutoLevelRules.DefaultSpellWillpower, null, 0, costToldShort: false);
                return Data is not null ? view : view with { Spells = [.. view.Spells.Select(row => row with { Cost = Fatigue ?? 5 * row.Rank, MaintainCost = row.Rank == 2 ? 1 : null, MaintainPeriod = row.Rank == 2 ? 10 : null, Description = $"What spell {row.Spell} does." })] };
            }
        }
        public void Choose(int college) { Asked.Add($"choose {college}"); College = college; }
        public IReadOnlyList<PadKeptSpell> Kept => Up;
        public int Places { get; set; } = 3;
        public PadHeldSpells? Held { get; set; }
        public string? Description(int spell) => $"Text of {spell}.";
        public string Picture(int spell) => $"icon {spell}";
        public Func<int, bool, SpellAmountForecast?> Tells { get; set; } = (_, _) => null;
        public SpellAmountForecast? Amounts(int spell, bool held) => Tells(spell, held);
        public string? Creature(int prototype) => Names(prototype);
        public Func<int, string?> Names { get; set; } = prototype => $"Creature {prototype}";
        public int CastPoints => 4;
        public bool Locked { get; set; }
        public string? Cast(int spell) { Asked.Add($"cast {spell}, page {(Game.Pane ? "open" : "closed")}"); return Refuses; }
        public string? CastHeld(int slot) { Asked.Add($"cast held {slot}, page {(Game.Pane ? "open" : "closed")}"); return Refuses; }
        public HotkeyEntry? HeldEntry(int slot) => Held?.Spells.FirstOrDefault(spell => spell.Slot == slot) is { } spell ? HotkeyEntry.ForItemSpell("staff", spell.Spell) : null;
        public void End(int run) { Asked.Add($"end {run}"); Up.RemoveAll(kept => kept.Run == run); }
        public double Measure(string text, double size, bool heavy) => Game.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;
        public void Keep(int run, int spell, bool ending = false) => Up.Add(new(run, spell, $"Kept {spell}", ending, Picture(spell)));
    }

    private sealed class Play
    {
        public Mage Mage { get; } = new();
        public PadPutPageTests.Bar Bar { get; } = new();
        public PadPutPage Put { get; }
        public PadStack Stack { get; }
        public PadSpellsPage Page { get; }
        public PadDriver Pad { get; }
        private readonly PadPageFrame _frame;

        public Play(Action<Mage>? hero = null)
        {
            (Mage.College, Mage.Ranks[3], Mage.Ranks[13]) = (3, 2, 5);
            hero?.Invoke(Mage);
            _frame = new(Mage.Game);
            PadStack stack = null!;
            Page = new(Mage, _frame, () => stack.Held(PadPages.Spells), id => stack.SetFocus(id), Put = new(Bar, () => stack, () => Arcanum.Input.PadHoldMode.Hold));
            Stack = stack = new(PadOriginalPage.Pages(() => { }, _frame, Page)) { OpenPages = _frame.Open, Notice = () => _frame.Notice };
            Pad = new PadDriver(stack).Wait(.05); // the pad at rest first, as in the client
            Mage.Game.Pane = false;
            Open();
        }

        public void Open()
        {
            // The frame opens what was open last; the first time it goes there from the bag.
            Press(View);
            for (var i = 0; i < 8 && Stack.Top != Page; i++) Press(RB);
            Assert.AreSame(Page, Stack.Top);
            Pad.Wait(.05);
        }
        public void Follow() => Stack.Follow(_frame.Screen(Mage.Game.Window));
        public Play Press(params Arcanum.Input.ControllerButtons[] buttons) { foreach (var button in buttons) { Pad.Press(button); Follow(); Pad.Wait(.02); } return this; }
        public PadElement The(string id) => Page.Elements().Single(element => element.Id == id);
        public PadElement Focused => The(Stack.Focus!);
        public string[] List(string name) => [.. Page.Elements().Where(element => element.List == name).Select(row => $"{row.Text}/{row.Detail}{(row.Grey ? " grey" : "")}")];
    }

    /// <summary>The page as it opens, for the rule of two quick presses.</summary>
    // The bar of the colleges stands nearly at the spells; the two still scroll apart.
    [TestMethod]
    public void With_larger_text_the_colleges_scroll_and_the_spells_beside_them_stay()
    {
        foreach (var size in new[] { 1.25, 1.5 }) TestLook.With(new(size, false), () =>
        {
            var pad = Scenes().First()().Pad;
            var stack = pad.Stack;
            stack.Type = () => new(new(size, false), PadTextSizeTests.Measure, Arcanum.Input.GlyphFamily.Xbox);
            PadElement[] On(int college) { stack.SetFocus("college " + college); pad.Wait(.02); return [.. stack.Elements(stack.Top)]; }
            static PadBox[] Spells(PadElement[] page) => [.. page.Where(element => element.List == "spells" && !element.Hidden).Select(element => element.Box)];
            var (first, last) = (On(0), On(SpellBookRules.Colleges - 1));
            Assert.IsNotEmpty(Spells(first));
            CollectionAssert.AreEqual(Spells(first), Spells(last));
            Assert.IsTrue(first.Single(element => element.Id == "college 0").Hidden != last.Single(element => element.Id == "college 0").Hidden, "the colleges scrolled");
        });
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, string? refuses)
        {
            var play = new Play(mage =>
            {
                mage.Keep(4, 15); mage.Keep(9, 60); mage.Refuses = refuses;
                mage.Held = new("Staff", "7 charges", [new(0, 3, "Harm", true, "icon 3"), new(1, 9, "Divine", true, "icon 9")]);
            });
            play.Pad.Wait(.5);
            return new("spells, " + name, play.Pad, () => string.Join(", ", play.Mage.Asked), play.Follow);
        }
        yield return () => Scene("the page closes for the cast", null);
        yield return () => Scene("the cast is refused", "Not now.");
    }

    [TestMethod]
    public void The_page_opens_on_the_college_the_pane_remembers_and_chooses_none_by_itself()
    {
        var play = new Play();
        Assert.AreEqual("spell 15", play.Stack.Focus);
        Assert.IsTrue(play.The("college 3").Marked);
        Assert.IsEmpty(play.Mage.Asked);
        var none = new Play(mage => mage.College = 14);
        Assert.AreEqual("college 14", none.Stack.Focus, "nothing of it is learned");
        Assert.IsFalse(none.The("college 14").Hidden, "the remembered college is in sight");
        var far = new Play(mage => mage.College = 13);
        Assert.AreEqual("spell 65", far.Stack.Focus);
        Assert.IsFalse(far.The("college 13").Hidden, "also while the focus is on its spells");
    }

    [TestMethod]
    public void Y_puts_a_known_spell_or_one_of_the_held_thing_on_a_button()
    {
        var play = new Play(mage => mage.Held = new("Staff", "7 charges", [new(0, 3, "Harm", true, "icon 3"), new(2, 9, "Ward", false, "icon 9")]));
        StringAssert.Contains(play.Pad.Prompts, "Y To a button");
        play.Press(Y, RB);
        Assert.AreEqual((HotkeyEntry.ForSpell(15), PadPages.Spells), (play.Bar.Entries[2], play.Pad.Top), "RB is a slot there and no other page");
        foreach (var (focus, entry) in new[] { ("held 0", HotkeyEntry.ForItemSpell("staff", 3)), ("held 2", HotkeyEntry.ForItemSpell("staff", 9)) })
        {
            play.Stack.SetFocus(focus); play.Pad.Wait(.05);
            play.Press(Y, X);
            Assert.AreEqual(entry, play.Bar.Entries[0], "the pane of a thing lets every spell of it be dragged");
        }
        foreach (var focus in new[] { "spell 17", "college 3" })
        {
            play.Stack.SetFocus(focus); play.Pad.Wait(.05);
            play.Press(Y);
            Assert.AreEqual(PadPages.Spells, play.Pad.Top, focus);
        }
        play.Stack.SetFocus("spell 15"); play.Pad.Wait(.05);
        play.Mage.Locked = true;
        play.Press(Y);
        Assert.AreEqual(PadPages.Spells, play.Pad.Top, "the turn of another");
        Assert.IsEmpty(play.Mage.Asked);
    }

    [TestMethod]
    public void Known_spells_have_their_cost_and_are_marked_when_kept_up_and_the_others_are_dim()
    {
        var play = new Play(mage => mage.Keep(7, 16));
        CollectionAssert.AreEqual(new[] { "College 4 spell 1/5 fatigue", "College 4 spell 2/kept up · 10 fatigue", "College 4 spell 3/not learned grey", "College 4 spell 4/not learned grey", "College 4 spell 5/not learned grey" }, play.List("spells"));
        Assert.AreEqual("icon 15", play.The("spell 15").Picture);
        Assert.AreEqual("College 4/2 of 5", play.List("colleges")[3]);
        Assert.AreEqual("College 1/ grey", play.List("colleges")[0]);
        play.Press(DpadDown);
        Assert.AreEqual(("10 fatigue", "1 in 10 seconds", "4 points", "What spell 16 does."),
            (play.The("fact Cost").Detail, play.The("fact While kept up").Detail, play.The("fact In a turn").Detail, play.The("open text").Text));
    }

    [TestMethod]
    public void The_focus_on_a_college_chooses_it_and_A_goes_to_its_spells()
    {
        var play = new Play().Press(DpadLeft);
        Assert.AreEqual("college 3", play.Stack.Focus);
        play.Press(DpadDown);
        CollectionAssert.AreEqual(new[] { "choose 4" }, play.Mage.Asked);
        Assert.AreEqual("College 5 spell 1/not learned grey", play.List("spells")[0]);
        play.Press(A);
        Assert.AreEqual("spell 20", play.Stack.Focus);
        play.Press(DpadLeft);
        Assert.AreEqual("college 4", play.Stack.Focus, "left leads back to the college the spells are of");
    }

    [TestMethod]
    public void What_the_mouse_chose_meanwhile_stays_also_with_the_focus_on_another_college()
    {
        var play = new Play().Press(DpadLeft);
        play.Mage.College = 13;
        play.Pad.Wait(.05);
        Assert.AreEqual("college 13", play.Stack.Focus);
        Assert.IsEmpty(play.Mage.Asked);
        play.Press(DpadRight); play.Mage.College = 3;
        play.Pad.Wait(.05);
        Assert.StartsWith("spell 1", play.Stack.Focus!);
        Assert.AreEqual("College 4 spell 1", play.The("spell 15").Text);
    }

    [TestMethod]
    public void The_way_up_and_down_beside_the_colleges_never_leads_into_them()
    {
        for (var college = 0; college < SpellBookRules.Colleges; college++)
            for (var kept = 0; kept <= 5; kept++)
                for (var held = -1; held <= 5; held++)
                {
                    var play = new Play(mage =>
                    {
                        (mage.College, mage.Ranks[college]) = (college, 5);
                        for (var i = 0; i < kept; i++) mage.Keep(i, 10 + i);
                        if (held >= 0) mage.Held = new("Staff", "3 charges", [.. Enumerable.Range(0, held).Select(i => new PadHeldSpell(i, 30 + i, $"Own {i}", true, "icon 1"))]);
                    });
                    play.Pad.Hold(DpadUp, .6);
                    Assert.AreEqual($"spell {college * SpellBookRules.Ranks}", play.Stack.Focus);
                    play.Pad.Hold(DpadDown, 4).Press(DpadDown);
                    Assert.AreEqual(held > 0 ? $"held {held - 1}" : held == 0 ? "held nothing" : kept > 0 ? $"kept {kept - 1}" : "kept nothing", play.Stack.Focus, $"college {college}, {kept} kept, {held} held");
                    play.Pad.Hold(DpadUp, 4).Press(DpadUp);
                    Assert.AreEqual($"spell {college * SpellBookRules.Ranks}", play.Stack.Focus);
                    Assert.IsEmpty(play.Mage.Asked);
                }
    }

    [TestMethod]
    public void A_casts_a_known_spell_after_the_page_has_closed()
    {
        var play = new Play().Press(DpadDown, A);
        CollectionAssert.AreEqual(new[] { "cast 16, page closed" }, play.Mage.Asked);
        Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id);
        Assert.IsNull(play.Stack.Notice!());
        play.Open();
        Assert.AreEqual("spell 16", play.Stack.Focus, "the page comes back where it was");
    }

    [TestMethod]
    public void A_cast_that_is_refused_tells_why()
    {
        var play = new Play(mage => mage.Refuses = "not enough action points").Press(A);
        Assert.AreEqual("not enough action points", play.Stack.Notice!());
    }

    [TestMethod]
    public void A_spell_tells_what_it_does_now_also_one_not_learned_and_one_of_the_held_thing()
    {
        SpellAmountForecast Harm(int now) => new([new(false, 0, SpellAmountWhole.None, now, now, 3, 40)], 0, Arcanum.Simulation.Combat.GameDifficulty.Normal);
        SpellAmountForecast Own(int now) => Harm(now) with { Price = new(1, 0, true) };
        var play = new Play(mage =>
        {
            mage.Tells = (spell, held) => held ? Own(9) : spell is 15 or 19 ? Harm(21) : null;
            mage.Held = new("Staff", "3 charges", [new(0, 55, "Own", true, "icon 55"), new(1, 56, "By itself", false, "icon 56")]);
        });
        string[] Facts() => [.. play.Page.Elements().Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => element.Text + (element.Detail.Length > 0 ? ": " + element.Detail : ""))];
        void At(string focus) { play.Stack.SetFocus(focus); play.Pad.Wait(.02); }
        At("spell 15");
        CollectionAssert.IsSubsetOf(new[] { "Damage: 21 (max 40)" }, Facts());
        play.Mage.Tells = (spell, held) => Harm(held ? 9 : 14);
        CollectionAssert.Contains(Facts(), "Damage: 14 (max 40)", "the open page asks anew each time it is drawn");
        play.Mage.Tells = (spell, held) => held ? Own(9) : spell is 15 or 19 ? Harm(21) : null;
        At("spell 19");
        CollectionAssert.AreEqual(new[] { "Not learned: learn it on the page Character", "Damage: 21 (max 40)" }, Facts().Take(2).ToArray());
        At("spell 16");
        Assert.IsFalse(Facts().Any(fact => fact.StartsWith("Damage", StringComparison.Ordinal)));
        At("held 0");
        CollectionAssert.AreEqual(new[] { "Left: 3 charges", "Damage: 9 (max 40)", "Cost: 1 charge", "In a turn: 4 points" }, Facts());
        At("held 1");
        CollectionAssert.AreEqual(new[] { "Left: 3 charges" }, Facts(), "one that acts by itself is not cast from here");
    }

    [TestMethod]
    public void The_cost_is_what_the_cast_takes_in_the_list_and_beside_it_and_the_effects_stand_before_it()
    {
        var play = new Play(mage =>
        {
            mage.Fatigue = 3;
            mage.Tells = (_, _) => new([], 20, Arcanum.Simulation.Combat.GameDifficulty.Normal) { Effects = [new(EffectAttributeKind.Stat, 10, EffectChangeOperator.Add, 10, 10)], Price = new(3, 1, false), Summons = new(7, 8) };
        });
        CollectionAssert.AreEqual(new[] { "College 4 spell 1/3 fatigue", "College 4 spell 2/3 fatigue" }, play.List("spells").Take(2).ToArray());
        CollectionAssert.AreEqual(new[] { "Armor class: +10", "Brings: Creature 7", "At best: Creature 8", "Cost: 3 fatigue", "While kept up: 1 in 20 seconds", "In a turn: 4 points" },
            play.Page.Elements().Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => $"{element.Text}: {element.Detail}").ToArray());
    }

    [TestMethod]
    public void A_does_nothing_at_a_spell_that_is_not_learned_and_the_page_says_where_it_is_learned()
    {
        var play = new Play().Press(DpadDown, DpadDown);
        Assert.AreEqual("B Back", play.Pad.Prompts);
        Assert.AreEqual("learn it on the page Character", play.The("fact Not learned").Detail);
        play.Press(A);
        Assert.IsEmpty(play.Mage.Asked);
        Assert.AreSame(play.Page, play.Stack.Top);
    }

    [TestMethod]
    public void A_ends_a_kept_up_spell_and_the_focus_goes_to_the_next()
    {
        var play = new Play(mage => { mage.Places = 5; mage.Keep(4, 15); mage.Keep(9, 60); mage.Keep(2, 15); mage.Keep(5, 1, ending: true); });
        Assert.AreEqual("Kept up now: 4 of 5", play.The("kept head").Text);
        CollectionAssert.AreEqual(new[] { "Kept 15/", "Kept 60/", "Kept 15/", "Kept 1/ending grey" }, play.List("kept"));
        for (var i = 0; i < 6; i++) play.Press(DpadDown);
        Assert.AreEqual(("kept 9", "A End it, B Back"), (play.Stack.Focus, play.Pad.Prompts));
        Assert.AreEqual("Text of 60.", play.The("open text").Text);
        play.Press(A);
        CollectionAssert.AreEqual(new[] { "end 9" }, play.Mage.Asked);
        Assert.AreEqual("kept 2", play.Stack.Focus);
        play.Press(DpadDown);
        Assert.AreEqual("B Back", play.Pad.Prompts, "one that is ending is ended once");
    }

    [TestMethod]
    public void The_spells_of_the_held_thing_stand_below_with_its_charges()
    {
        var play = new Play(mage => { mage.Keep(4, 15); mage.Held = new("Old staff", "12 charges", [new(0, 33, "Harm", true, "icon 33"), new(2, 90, "Glow", false, "icon 90")]); });
        Assert.AreEqual(("Old staff", "12 charges"), (play.The("held head").Text, play.The("held head").Detail));
        CollectionAssert.AreEqual(new[] { "Harm/", "Glow/acts by itself grey" }, play.List("held"));
        Assert.IsGreaterThan(play.The("kept 4").Box.Bottom, play.The("held 0").Box.Y);
        for (var i = 0; i < 7; i++) play.Press(DpadDown);
        Assert.AreEqual(("held 2", "Y To a button, B Back"), (play.Stack.Focus, play.Pad.Prompts));
        play.Press(DpadUp, A);
        CollectionAssert.AreEqual(new[] { "cast held 0, page closed" }, play.Mage.Asked);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void When_the_thing_leaves_the_hand_the_focus_goes_to_the_list_above_and_no_college_is_chosen(bool whileOpen)
    {
        var play = new Play(mage => mage.Held = new("Old staff", "12 charges", [new(0, 33, "Harm", true, "icon 33")]));
        for (var i = 0; i < 6; i++) play.Press(DpadDown);
        Assert.AreEqual("held 0", play.Stack.Focus);
        if (!whileOpen) play.Press(B);
        play.Mage.Held = null;
        if (!whileOpen) play.Open();
        play.Pad.Wait(.05);
        Assert.IsEmpty(play.List("held"));
        Assert.AreEqual("kept nothing", play.Stack.Focus);
        Assert.IsEmpty(play.Mage.Asked);
    }

    [TestMethod]
    public void In_the_turn_of_another_nothing_is_cast_ended_or_chosen()
    {
        var play = new Play(mage => mage.Keep(4, 15));
        play.Mage.Locked = true;
        play.Press(A);
        for (var i = 0; i < 5; i++) play.Press(DpadDown);
        play.Press(A, DpadLeft, DpadDown);
        play.Pad.Wait(.05);
        Assert.IsEmpty(play.Mage.Asked);
        Assert.AreEqual("college 3", play.Stack.Focus, "the focus goes back to the college that is open");
    }

    [TestMethod]
    public void Every_state_of_the_page_keeps_the_rules_of_size_and_reach()
    {
        for (var kept = 0; kept <= 5; kept++)
            for (var held = -1; held <= 5; held++)
            {
                var play = new Play(mage =>
                {
                    for (var i = 0; i < kept; i++) mage.Keep(i, 10 + i);
                    if (held >= 0) mage.Held = new("Staff", "unlimited charges", [.. Enumerable.Range(0, held).Select(i => new PadHeldSpell(i, 30 + i, $"Own {i}", true, "icon 1"))]);
                });
                Assert.IsEmpty(PadLayerCheck.Faults(play.Page), $"{kept} kept, {held} held");
                var shown = play.Page.Elements().Where(element => element is { Hidden: false, Kind: PadElementKind.Entry } && element.List is not null).ToArray();
                foreach (var one in shown)
                    foreach (var other in shown)
                        Assert.IsTrue(ReferenceEquals(one, other) || one.Box.Right <= other.Box.X || other.Box.Right <= one.Box.X || one.Box.Bottom <= other.Box.Y || other.Box.Bottom <= one.Box.Y, $"{kept} kept, {held} held: {one.Id} over {other.Id}");
                Assert.IsLessThanOrEqualTo(PadPageFrame.Bottom, shown.Max(element => element.Box.Bottom));
            }
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed name and explanation of the sixteen colleges and their spells stands whole on the page. Only sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_text_of_the_spells_fits_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the spells; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!;
        var (faults, texts) = (new List<string>(), 0);
        // The hard game has the most lines, and the caster's aptitude the widest numbers. The creatures have their own names.
        var effects = MesFile.Parse(stack.Read(ContentPhase.Candidate(stack.Resolve("rules/effect.mes"), ContentLoadPhase.GameStart)!).Bytes!).File!;
        var (prototypes, descriptions, names) = (ContentPrototypes.Open(stack), ObjectDescriptionCatalog.Load(stack).Catalog!, new AreaCreatureNames());
        SpellForecastCaster Caster(int mastered) => new(new("mage", SpellObjectFacts.PcType, 99), new(true, SpellCostRules.DwarfRace, mastered), number => EffectRules.ReadLoaded(effects, null, number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null,
            file => names.Of(prototypes.Read, descriptions, file) is null ? null : new(SessionSpellCaster.CritterObjectType, 0));
        foreach (var rank in new[] { 0, SpellBookRules.Ranks })
            for (var college = 0; college < SpellBookRules.Colleges; college++)
            {
                var play = new Play(mage => { (mage.Data, mage.College, mage.Mastered) = (data, college, rank > 0); mage.Ranks[college] = rank; mage.Names = file => names.Of(prototypes.Read, descriptions, file); mage.Tells = (spell, _) => SpellAmountForecast.Of(SessionSpellRecords.Translate(data.Records[spell]), Caster(rank > 0 ? college : SpellBookRules.NoMastery), Arcanum.Simulation.Combat.GameDifficulty.Hard); });
                for (var kept = 0; rank > 0 && kept < SpellBookRules.Ranks; kept++) play.Mage.Keep(kept, college * SpellBookRules.Ranks + kept);
                foreach (var focus in Enumerable.Range(college * SpellBookRules.Ranks, SpellBookRules.Ranks).Select(spell => $"spell {spell}").Append($"college {college}"))
                {
                    play.Stack.SetFocus(focus); play.Pad.Wait(.02);
                    Assert.AreEqual(focus, play.Stack.Focus);
                    foreach (var element in play.Page.Elements().Where(element => element.Text.Length > 0 && !element.Id.StartsWith("tab", StringComparison.Ordinal)))
                    {
                        var (width, heavy) = (element.Box.Width - (element.Kind == PadElementKind.Entry ? 2 * PadPicture.Padding : 0) - (element.Picture is null ? 0 : 102), element.Id == focus || element.Kind == PadElementKind.Title);
                        var wide = element.Kind != PadElementKind.Reading && play.Mage.Measure(element.Text, element.TextSize, heavy) + (element.Detail.Length == 0 ? 0 : 14 + play.Mage.Measure(element.Detail, element.TextSize, heavy)) > width;
                        var high = element.Kind == PadElementKind.Reading && PadPicture.TextHeight(element.Text, width, element.TextSize, false, play.Mage.Measure) > element.Box.Height;
                        if (wide || high) faults.Add($"{element.Id} at {focus}, rank {rank}");
                        texts++;
                    }
                    PadTextSizeTests.Larger(play.Pad, $"{focus}, rank {rank}", faults);
                }
            }
        Console.WriteLine($"texts={texts} faults={faults.Count} {string.Join("; ", faults.Distinct().Take(12))}");
        Assert.IsGreaterThan(1000, texts);
        Assert.IsEmpty(faults, string.Join("; ", faults.Distinct().Take(12)));
    }
}
