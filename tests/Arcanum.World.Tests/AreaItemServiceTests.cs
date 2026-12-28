using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-UI-1731: the item identify and item repair windows' model over a session (ledger IS1–IS6; invented prototypes, prices and entities).
[TestClass]
public sealed class AreaItemServiceTests
{
    private const int KitSword = 4030, KitAxe = 4040;

    private static CombatFields Weapon(int prototype, int worth, int complexity = 0) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, prototype, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 10, worth, 0, complexity, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static CombatFields Gold() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0, 3200, 33200, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 0, 1, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;

    private static AreaBarterData Data() => AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020}"),
        new Dictionary<int, CombatFields>
        {
            [KitSword] = Weapon(KitSword, 100), [KitAxe] = Weapon(KitAxe, 400, complexity: 30), [AreaBarterData.GoldPrototype] = Gold(),
        });

    // kit:1 is a plain sword (worth 100, identified), kit:2 a magickal axe (worth 400, complexity 30, not identified); the hero has 1000 gold.
    private static GameSessionOwner Session(RuleMode rules = RuleMode.Steamwoven)
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0,
            null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, KitSword, 4100, 34100)), new SessionHeroKitItem(new(SessionItemType.Weapon, KitAxe, 4200, 34200))]);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var cell = AreaGridSession.Cell(AreaGridSession.Spawn);
        var flags = AreaStartingHero.NewGameFlags(new(new(Guid.NewGuid()), new(Guid.NewGuid())), new(Guid.NewGuid()), load.Flag);
        var session = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, flags,
            new(new(1), new(checked((int)cell.X), checked((int)cell.Y)), Arcanum.Simulation.Movement.NeighborDirection.XPlus), Hero: load.Definition,
            Experience: load.Experience, AutoLevel: load.AutoLevel) { Rules = rules }).Owner!;
        var seed = new SessionMapInventorySeed(
            [new("merchant", SessionHolderKind.Npc, false, false, [], ["coins"])],
            [new("coins", new(new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 4300, 34300), 10, 0, 0, 100, []), null)]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(session.QueryActor().Map, seed).Failure);
        return session;
    }

    private static AreaBarter Barter(GameSessionOwner session, AreaBarterData data) =>
        new(session, new AreaInventoryHost([]), data, new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false),
            () => 50, _ => true, (entity, _) => entity);

    private static (SessionNpcAdvancement, AdvancementModifiers)? Repairer(int points, SkillTraining training)
    {
        int[] tech = new int[4];
        tech[0] = points | (int)training << 6;
        return (new SessionNpcAdvancement("merchant", new(CharacterRace.Human, false, [8, 8, 8, 8, 20, 8, 8, 8], 0, 0, 1, 0,
            [.. new int[12]], [.. tech], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), 0), AdvancementModifiers.None);
    }

    private static AreaItemService Service(GameSessionOwner session, ItemServiceKind kind, int points = 4, SkillTraining training = SkillTraining.Expert) =>
        new(Barter(session, Data()), kind, () => Repairer(points, training));

    private static ItemCondition Stock() => SessionItemConditions.FromCombatFields(Weapon(KitSword, 100))!.Value;

    private static void Damage(GameSessionOwner session, string entity, int amount) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageItem(session.Version, entity, Stock(), amount).Disposition);

    [TestMethod]
    public void Identify_quotes_a_hundred_for_an_unidentified_item_and_refuses_an_identified_one()
    {
        using var session = Session();
        var view = Service(session, ItemServiceKind.Identify).View();
        var byEntity = view.Items.ToDictionary(line => line.Entity);
        Assert.AreEqual(ItemServiceStatus.AlreadyIdentified, byEntity["kit:1"].Quote.Status, "no complexity: identified");
        Assert.AreEqual((ItemServiceStatus.Quoted, 100, 5800, 5899), (byEntity["kit:2"].Quote.Status, byEntity["kit:2"].Quote.Price, byEntity["kit:2"].Quote.LineFirst, byEntity["kit:2"].Quote.LineLast));
        Assert.AreEqual(1000, view.HeroGold);
    }

    /// <summary>ARC-UI-1907: the installed coin pile (prototype 9076) and the ammunition prototypes it shares the item list with: the complexity that decides the identify quote (IS4).
    /// Printed counts only; the first observation is pinned.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_coin_pile_is_quoted_by_its_complexity()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var loaded = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat"));
        Assert.AreEqual(AreaBarterDataStatus.Ready, loaded.Status, loaded.Detail);
        var gold = loaded.Data!.Prototype(AreaBarterData.GoldPrototype);
        Assert.IsNotNull(gold, "the coin pile prototype");
        Console.WriteLine($"gold type={gold.Object.Type} complexity={gold.Item?.MagickTechComplexity} flags={gold.Item?.Flags}");
        Assert.AreEqual((int)SessionItemType.Gold, gold.Object.Type);
        Assert.IsTrue(gold.Item!.MagickTechComplexity <= 0 || (gold.Item.Flags & 1) != 0, "identify quotes the coin pile as already identified");
    }

    [TestMethod]
    public void A_press_on_the_coin_pile_is_quoted_as_an_item_and_an_unknown_press_is_ignored()
    {
        // ARC-UI-1907 (IS4, IS6): gold is type 8, inside 5..14: the original quotes it like any item, with no line of the project's.
        using var session = Session();
        var identify = Service(session, ItemServiceKind.Identify).Click(SessionHeroGrid.GoldEntity);
        Assert.AreEqual((AreaItemServiceAction.Refused, ItemServiceStatus.AlreadyIdentified, 0), (identify.Action, identify.Quote!.Value.Status, identify.Paid), identify.Text);
        Assert.AreEqual(1000, session.QueryGold());
        var repair = new AreaItemService(Barter(session, Data()), ItemServiceKind.Repair, () => Repairer(10, SkillTraining.Expert)).Click(SessionHeroGrid.GoldEntity);
        Assert.AreEqual((AreaItemServiceAction.Refused, ItemServiceStatus.NothingToRepair), (repair.Action, repair.Quote!.Value.Status), repair.Text);
        var unknown = Service(session, ItemServiceKind.Identify).Click("nothing:1");
        Assert.AreEqual(AreaItemServiceAction.None, unknown.Action);
    }

    [TestMethod]
    [DataRow(ItemServiceKind.Identify, RuleMode.Original, true)]
    [DataRow(ItemServiceKind.Identify, RuleMode.Steamwoven, false)]
    [DataRow(ItemServiceKind.Repair, RuleMode.Original, true)]
    [DataRow(ItemServiceKind.Repair, RuleMode.Steamwoven, false)]
    public void A_stale_price_confirmed_on_the_coin_pile_pays_in_the_original_setting_only(ItemServiceKind kind, RuleMode rules, bool pays)
    {
        // ARC-UI-1907, ledger IS5/IS12: a price kept from an earlier quote is paid on a refused pile; the pile itself is not changed.
        using var session = Session(rules);
        if (kind == ItemServiceKind.Repair) Damage(session, "kit:1", 20);
        var service = Service(session, kind);
        var quoted = service.Rest(kind == ItemServiceKind.Identify ? "kit:2" : "kit:1")!;
        Assert.AreEqual(ItemServiceStatus.Quoted, quoted.Quote!.Value.Status, "the first item is quoted");
        var draws = session.QueryRandom().Draws;
        var confirm = service.Click(SessionHeroGrid.GoldEntity);
        Assert.AreEqual(pays && kind == ItemServiceKind.Repair ? 2 : 0, session.QueryRandom().Draws - draws, "the repairer's invocation spends two draws (IS7)");
        Assert.AreEqual(pays ? 1000 - quoted.Quote.Value.Price : 1000, session.QueryGold(), $"{kind} {rules}: {confirm.Action} {confirm.Text}");
        Assert.AreNotEqual(AreaItemServiceAction.Failed, confirm.Action, confirm.Text);
        Assert.AreEqual(pays ? quoted.Quote.Value.Price : 0, confirm.Paid, confirm.Text);
    }

    [TestMethod]
    public void A_repair_of_an_absent_coin_pile_is_refused_and_changes_nothing()
    {
        using var session = Session();
        Assert.AreEqual(GameSessionFailure.None, session.GiveGoldToNpc(session.Version, "merchant", 1000, Data().GoldKind(), AreaInventoryHost.DiagnosticInsertCheck).Failure);
        Assert.AreEqual(0, session.QueryGold());
        var npc = Repairer(10, SkillTraining.Expert)!.Value;
        var (draws, version) = (session.QueryRandom().Draws, session.Version);
        var result = session.RepairForService(version, "merchant", npc.Item1, npc.Item2, SessionHeroGrid.GoldEntity, default);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable), (result.Disposition, result.Failure));
        Assert.AreEqual((draws, version), (session.QueryRandom().Draws, session.Version));
    }

    [TestMethod]
    public void A_repair_of_the_coin_pile_with_a_damaged_baseline_keeps_no_durability_record()
    {
        using var session = Session();
        var npc = Repairer(10, SkillTraining.Expert)!.Value;
        var damaged = Stock() with { Damage = 20 };
        var result = session.RepairForService(session.Version, "merchant", npc.Item1, npc.Item2, SessionHeroGrid.GoldEntity, damaged);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, result.Failure.ToString());
        Assert.AreEqual(damaged, session.QueryItemCondition(SessionHeroGrid.GoldEntity, damaged), "no record is kept for the pile: the baseline is read back");
    }

    // The window with generated lines, as in play: "quote:first:price" of the plain generator and "class:group"; <paramref name="draws"/> counts the quotes made.
    private static AreaItemService Spoken(GameSessionOwner session, ItemServiceKind kind, List<int> draws) =>
        new(Barter(session, Data()), kind, () => Repairer(4, SkillTraining.Expert),
            (first, _, price) => { draws.Add(first); return $"quote:{first}:{price?.ToString() ?? "-"}"; }, group => $"class:{group}");

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_resting_pointer_quotes_an_item_once_and_an_empty_place_clears_it(RuleMode rules)
    {
        using var session = Session(rules);
        var draws = new List<int>();
        var service = Spoken(session, ItemServiceKind.Identify, draws);
        Assert.IsNull(service.Rest(null), "nothing remembered: an empty place changes nothing");
        Assert.AreEqual(AreaItemServiceAction.Quoted, service.Rest("kit:2")!.Action);
        var view = service.View();
        Assert.AreEqual(("kit:2", 100, "quote:5800:100"), (view.Selected, view.KeptPrice, view.Message));
        Assert.IsNull(service.Rest("kit:2"), "the same item again");
        Assert.AreEqual(1, draws.Count, "one line is drawn for one rest");
        Assert.AreEqual(0, service.Rest(null)!.Paid);
        view = service.View();
        Assert.AreEqual((null, ItemServiceRules.NoPrice, ""), (view.Selected, view.KeptPrice, view.Message));
        Assert.AreEqual(AreaItemServiceAction.Quoted, service.Rest("kit:2")!.Action, "it is quoted anew after an empty place");
        Assert.AreEqual((1000, false), (session.QueryGold(), session.QueryItemIdentified("kit:2")), "a rest pays nothing");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void One_click_pays_and_identifies_rested_on_or_not_and_the_item_is_then_refused(RuleMode rules, bool rested)
    {
        using var session = Session(rules);
        var service = Spoken(session, ItemServiceKind.Identify, []);
        if (rested) service.Rest("kit:2");
        var paid = service.Click("kit:2");
        Assert.AreEqual((AreaItemServiceAction.Done, 100), (paid.Action, paid.Paid), paid.Text);
        Assert.AreEqual((900, 200, true), (session.QueryGold(), session.QueryNpcGold("merchant"), session.QueryItemIdentified("kit:2")));
        Assert.AreEqual((ItemServiceRules.NoPrice, ""), (service.View().KeptPrice, service.View().Message), "line and price are cleared");
        var again = service.Click("kit:2");
        Assert.AreEqual((AreaItemServiceAction.Refused, ItemServiceStatus.AlreadyIdentified, 0), (again.Action, again.Quote!.Value.Status, again.Paid));
        Assert.AreEqual(900, session.QueryGold(), "nothing more is paid");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_answer_of_a_click_that_paid_nothing_stays_in_steamwoven_only(RuleMode rules)
    {
        using var session = Session(rules);
        Assert.AreEqual(GameSessionFailure.None, session.GiveGoldToNpc(session.Version, "merchant", 950, Data().GoldKind(), AreaInventoryHost.DiagnosticInsertCheck).Failure);
        var stays = rules == RuleMode.Steamwoven;
        var service = Spoken(session, ItemServiceKind.Identify, []);
        var poor = service.Click("kit:2");
        Assert.AreEqual((AreaItemServiceAction.NoMoney, 0, 50, false, "class:2000"), (poor.Action, poor.Paid, session.QueryGold(), session.QueryItemIdentified("kit:2"), poor.Text));
        Assert.AreEqual((stays ? "class:2000" : "", stays ? "kit:2" : null), (service.View().Message, service.View().Selected));
        Assert.AreEqual(stays, service.Rest("kit:2") is null, "Steamwoven: the rest that follows the click does not replace the answer");
        var repair = Spoken(session, ItemServiceKind.Repair, []);
        Assert.AreEqual((AreaItemServiceAction.Refused, 0), (repair.Click("kit:1").Action, session.QueryGold() - 50));
        Assert.AreEqual(stays ? "quote:6000:-" : "", repair.View().Message, "nothing to repair");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, 900)]
    [DataRow(RuleMode.Steamwoven, 1000)]
    public void The_release_of_the_reply_click_pays_in_the_original_setting_only(RuleMode rules, int gold)
    {
        using var session = Session(rules);
        var service = Spoken(session, ItemServiceKind.Identify, []);
        var step = service.Click("kit:2", ofReply: true);
        Assert.AreEqual((gold, gold < 1000), (session.QueryGold(), session.QueryItemIdentified("kit:2")), step.Text);
        Assert.AreEqual(gold < 1000 ? "" : "quote:5800:100", service.View().Message);
    }

    [TestMethod]
    public void A_click_on_a_refused_item_after_a_rest_on_a_quoted_one_costs_nothing_in_steamwoven()
    {
        using var session = Session();
        Assert.IsFalse(session.Rules.Items.ServiceKeepsStalePrice);
        var service = Service(session, ItemServiceKind.Identify);
        service.Rest("kit:2");
        var click = service.Click("kit:1");
        Assert.AreEqual((AreaItemServiceAction.Refused, 0, 1000), (click.Action, click.Paid, session.QueryGold()));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_click_on_a_refused_item_pays_the_price_of_the_item_rested_on_before_in_the_original_setting(bool restedOnBoth)
    {
        // Ledger IS5: the refused quote of the identified sword leaves the axe's price 100, and the click pays it for nothing.
        using var session = Session(RuleMode.Original);
        Assert.IsTrue(session.Rules.Items.ServiceKeepsStalePrice);
        var service = Service(session, ItemServiceKind.Identify);
        service.Rest("kit:2");
        if (restedOnBoth) service.Rest("kit:1");
        Assert.AreEqual(100, service.View().KeptPrice);
        var click = service.Click("kit:1");
        Assert.AreEqual((AreaItemServiceAction.Done, 100, 900), (click.Action, click.Paid, session.QueryGold()), click.Text);
        Assert.IsFalse(session.QueryItemIdentified("kit:2"), "the item that was quoted is not the one served");
        // An empty place between the two drops the price.
        service.Rest("kit:2"); service.Rest(null);
        Assert.AreEqual((AreaItemServiceAction.Refused, 900), (service.Click("kit:1").Action, session.QueryGold()));
    }

    [TestMethod]
    public void Repair_quotes_by_damage_and_the_repairers_forced_run_restores_and_is_paid()
    {
        using var session = Session();
        Damage(session, "kit:1", 20);
        var service = Service(session, ItemServiceKind.Repair);
        var line = service.View().Items.Single(item => item.Entity == "kit:1");
        var condition = session.QueryItemCondition("kit:1", Stock())!.Value;
        Assert.AreEqual(20, condition.Damage);
        // The PC's sale price of the sword to the repairer: 100 × (10 / 2 + 50) / 100 = 55 (haggle 10, multiplier 100), before the damage scaling.
        var expected = ItemDurabilityRules.RepairQuote(condition, 55, RepairTraining.Expert, session.Rules.Items);
        Assert.AreEqual((ItemServiceStatus.Quoted, expected.Cost, 6100, 6199), (line.Quote.Status, line.Quote.Price, line.Quote.LineFirst, line.Quote.LineLast));
        var untouched = service.View().Items.Single(item => item.Entity == "kit:2").Quote;
        Assert.AreEqual(ItemServiceStatus.NothingToRepair, untouched.Status);

        var draws = session.QueryRandom().Draws;
        var done = service.Click("kit:1");
        Assert.AreEqual(AreaItemServiceAction.Done, done.Action, done.Text);
        Assert.AreEqual(expected.Cost, done.Paid);
        Assert.AreEqual(1000 - expected.Cost, session.QueryGold());
        Assert.AreEqual(100 + expected.Cost, session.QueryNpcGold("merchant"));
        Assert.IsTrue(done.Condition!.Value.Damage < 20, "the run restored hit points");
        Assert.AreEqual(done.Condition, session.QueryItemCondition("kit:1", Stock()));
        Assert.AreEqual(draws + 2, session.QueryRandom().Draws, "the skill run always takes its two draws");
    }

    [TestMethod]
    public void The_forced_run_restores_at_least_one_point_and_takes_the_trainings_share_of_the_adjustment()
    {
        // Ledger RP2/DU8: the forced run's amount is the maximum x effectiveness / 100, at least 1; hp_adj falls by the training's share (none 10, expert 1).
        foreach (var (training, percent) in new[] { (SkillTraining.None, 10), (SkillTraining.Expert, 1) })
        {
            using var session = Session();
            Damage(session, "kit:1", 20);
            var before = session.QueryItemCondition("kit:1", Stock())!.Value;
            var service = Service(session, ItemServiceKind.Repair, points: 0, training: training);
            var done = service.Click("kit:1");
            Assert.AreEqual(AreaItemServiceAction.Done, done.Action, done.Text);
            var after = done.Condition!.Value;
            Assert.IsTrue(before.Damage - after.Damage >= 1, $"{training}: at least one point is restored");
            Assert.AreEqual(before.Adjustment - (int)((long)before.MaximumHitPoints * percent / 100), after.Adjustment, $"{training}: the share of the adjustment");
        }
    }

    [TestMethod]
    public void A_broken_item_is_mended_only_by_a_master()
    {
        using var session = Session();
        Damage(session, "kit:1", 400);
        Assert.IsTrue(session.QueryItemCondition("kit:1", Stock())!.Value.Broken);
        Assert.AreEqual(ItemServiceStatus.NeedsMaster, Service(session, ItemServiceKind.Repair).View().Items.Single(item => item.Entity == "kit:1").Quote.Status);
        var master = Service(session, ItemServiceKind.Repair, training: SkillTraining.Master);
        var quote = master.View().Items.Single(item => item.Entity == "kit:1").Quote;
        Assert.AreEqual((ItemServiceStatus.Quoted, true), (quote.Status, quote.Price >= 2));
        var done = master.Click("kit:1");
        Assert.AreEqual(AreaItemServiceAction.Done, done.Action, done.Text);
        Assert.IsFalse(session.QueryItemCondition("kit:1", Stock())!.Value.Broken, "a master clears the destroyed bit of the current art");
    }

    [TestMethod]
    public void Without_the_repairers_skills_a_repair_is_not_offered()
    {
        using var session = Session();
        var service = new AreaItemService(Barter(session, Data()), ItemServiceKind.Repair, () => null);
        Assert.AreEqual(AreaItemServiceAction.None, service.Click("kit:1").Action);
        Assert.AreEqual(1000, session.QueryGold());
    }
}
