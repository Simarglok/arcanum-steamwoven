using Arcanum.Data.Characters;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The item spells of an item the hero takes from an NPC (ledger R6414-1) over the synthetic seed of InventoryStateTests: virgil wears a vest and carries a ring, the corpse wears a helmet.
[TestClass]
public sealed class NpcTakeSpellTests
{
    private const string Virgil = "virgil", Vest = "vest";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);

    private sealed class Steps(GameSessionOwner owner) : ISessionItemTriggers
    {
        public List<string> Calls { get; } = [];
        public Action<string>? Ran { get; init; }
        public bool Supports(string item) => true;
        private SessionItemTriggerResult Note(string step, string item, string holder)
        {
            var worn = owner.QueryHolderItems(holder is SessionSpellCaster.Hero ? Virgil : holder)!.Any(held => held.Entity == item && held.Facts.Worn);
            Calls.Add($"{step} {item} {holder} worn={worn}");
            Ran?.Invoke(step);
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null) => Note("pickup", item, holder);
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => Note(eventMask == ItemSpellTriggerRules.Unwear ? "unwear" : "drop", item, holder);
        public SessionItemTriggerResult Remove(string item, string holder) => Note("remove", item, holder);
        public SessionItemTriggerResult EndRuns(string item, string holder) => Note("end", item, holder);
    }

    private static GameSessionOwner Owner()
    {
        var stats = Defaults(); stats[2] = 20;
        int[] basic = new int[12];
        basic[(int)Skill.PickPocket] = 20 | (int)Arcanum.Simulation.Combat.SkillTraining.Master << 6;
        var owner = CreateWith(HalfElf(stats) with { Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] } });
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        return owner;
    }

    private static InventoryMutationResult Buy(GameSessionOwner owner, string item, bool worn, SessionInsertCheck? check = null) =>
        owner.BarterBuy(owner.Version, Virgil, item, 1, 0, default, GoldPile, check ?? Accept, Accept, wornItem: worn);

    private static readonly string[] WornSteps = ["end vest virgil worn=True", "unwear vest virgil worn=True", "drop vest virgil worn=False"];

    [TestMethod]
    public void A_worn_item_bought_off_the_doll_ends_its_runs_and_fires_its_unwear_with_the_npc_as_the_holder()
    {
        using var owner = Owner();
        var steps = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        var bought = Buy(owner, Vest, worn: true);
        Assert.AreEqual(GameSessionDisposition.Changed, bought.Disposition, $"{bought.Failure}");
        CollectionAssert.AreEqual(WornSteps, steps.Calls);
        Assert.AreEqual(3, bought.ItemSpells.Count);
        Assert.AreEqual(owner.Version, bought.Version);
        Assert.IsTrue(owner.QueryPcInventory().Any(item => item.Entity == Vest));
    }

    [TestMethod]
    public void An_item_out_of_the_pack_has_no_unwear()
    {
        using var owner = Owner();
        var steps = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionDisposition.Changed, Buy(owner, "ring", worn: false).Disposition);
        CollectionAssert.AreEqual(new[] { "end ring virgil worn=False", "drop ring virgil worn=False" }, steps.Calls);
    }

    [TestMethod]
    public void A_stolen_worn_item_makes_the_same_steps_before_the_heros_pickup()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GrantHeroFatePoint(owner.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ArmHeroFate(owner.Version, FateKind.PickPocket).Disposition);
        var steps = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        var stolen = owner.PickPocket(owner.Version, new(Virgil), PickPocketDirection.Steal, Vest, default, Accept, triggers: steps);
        Assert.AreEqual(1, stolen.Moved, $"{stolen.Failure}");
        CollectionAssert.AreEqual(WornSteps.Append($"pickup vest {SessionSpellCaster.Hero} worn=False").ToArray(), steps.Calls);
        Assert.AreEqual(4, stolen.Move!.Value.ItemSpells.Count);
    }

    [TestMethod]
    public void The_loot_of_a_body_and_the_dialogs_negative_in_make_them_too()
    {
        using var owner = Owner();
        var steps = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, "corpse", "helmet", Accept).Disposition);
        CollectionAssert.AreEqual(new[] { "end helmet corpse worn=True", "unwear helmet corpse worn=True", "drop helmet corpse worn=False" }, steps.Calls);
        steps.Calls.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToPc(owner.Version, Virgil, 2800, Accept).Disposition);
        CollectionAssert.AreEqual(WornSteps, steps.Calls);
    }

    [TestMethod]
    public void A_refused_take_runs_no_step()
    {
        using var owner = Owner();
        var steps = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionFailure.InsertRefused, Buy(owner, Vest, worn: true, _ => SessionInsertVerdict.TooHeavy).Failure);
        Assert.AreEqual(0, steps.Calls.Count);
        Assert.AreEqual(revision, owner.Version.Revision);
    }

    [TestMethod]
    public void A_planned_transfer_does_not_ask_for_the_executors_and_the_transfer_makes_the_steps()
    {
        using var owner = Owner();
        var steps = new Steps(owner);
        var host = new NoDropTransferStateTests.QuietHost(owner);
        var asked = 0;
        owner.StandingItemTriggers = () => { asked++; return steps; };
        Assert.AreEqual("ring", owner.QueryNamedItemTransfer(Virgil, null, 2804, host, Accept).Item?.Entity);
        Assert.AreEqual((0, 0), (asked, steps.Calls.Count));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TransferNamedItem(owner.Version, Virgil, null, 2804, Accept, host).Disposition);
        Assert.AreEqual(1, asked);
        CollectionAssert.AreEqual(new[] { "end ring virgil worn=False", "drop ring virgil worn=False" }, steps.Calls);
    }

    [TestMethod]
    public void An_executor_that_moves_the_item_away_ends_the_take()
    {
        using var owner = Owner();
        var steps = new Steps(owner)
        {
            Ran = step => { if (step == "unwear") Assert.AreEqual(GameSessionDisposition.Changed, owner.RemoveItemFromNpc(owner.Version, Virgil, "ring").Disposition); },
        };
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionDisposition.Changed, Buy(owner, Vest, worn: true).Disposition, "a change elsewhere does not stop it");

        using var other = Owner();
        var taking = new Steps(other)
        {
            Ran = step =>
            {
                if (step != "unwear") return;
                other.StandingItemTriggers = null;
                Assert.AreEqual(GameSessionDisposition.Changed, Buy(other, Vest, worn: true).Disposition);
            },
        };
        other.StandingItemTriggers = () => taking;
        var late = Buy(other, Vest, worn: true);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion), (late.Disposition, late.Failure));
        Assert.AreEqual(1, other.QueryPcInventory().Count(item => item.Entity == Vest));
    }
}
