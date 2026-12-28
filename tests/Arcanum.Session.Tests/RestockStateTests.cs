using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-WORLD-094: the restock event in the session (ledger RK1–RK8): the schedule at a window open, the firing's decision through the
// host's facts, the clear (persistent items stay, made items leave no deleted-item record) and the generation with labelled rolls, and
// the saved event and discarded made number (schema 51). A synthetic seed: the smith (a pile of 10 coins, a worn hammer and a persistent
// ring), its chest (a pile of 30 coins, an axe and 20 bullets) and a box; the half-elf hero. Entities and numbers are invented.
[TestClass]
public sealed class RestockStateTests
{
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Sword = new(SessionItemType.Weapon, 4021, 2003, 32003);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly SessionItemKind Key = new(SessionItemType.Key, 9001, 3400, 33400);
    private const int SmithSource = 5, ChestSource = 7;

    private class World : ISessionRestockWorld
    {
        public Dictionary<string, RestockHolder> Facts { get; } = new()
        {
            ["smith"] = new(RestockHolderKind.Npc, SmithSource, false, false, 0, false),
            ["chest"] = new(RestockHolderKind.Container, ChestSource, false, false, 0x1, false),
            ["box"] = new(RestockHolderKind.Container, ChestSource, false, false, RestockRules.RegeneratesAloneFlag, true),
        };
        public string? Merchant { get; set; } = "smith";
        public HashSet<string> Kept { get; } = ["ring"];
        public Dictionary<int, SessionRestockSet> Sets { get; } = new()
        {
            // Equal coin bounds draw nothing; a rate of 100 always creates, 0 never.
            [SmithSource] = new(SessionRestockSetStatus.Read, new(25, 25, [new(100, 1), new(0, 1), new(100, 2), new(100, 2)])),
            [ChestSource] = new(SessionRestockSetStatus.Read, new(40, 40, [new(100, 1), new(100, 3), new(100, 99)])),
        };
        public SessionInsertCheck Insert { get; set; } = _ => SessionInsertVerdict.Accepted;
        public List<(SessionMapId Map, string Holder)> Checks { get; } = [];

        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        /// <summary>ARC-SCRIPT-2913: run once by the first facts question of a pass (which then answers "no such object"), to move the actor between two firings.</summary>
        public Action? BeforeFirstFacts { get; set; }
        public RestockHolder? RestockFacts(SessionMapId map, string entity)
        {
            if (BeforeFirstFacts is { } hook) { BeforeFirstFacts = null; hook(); return null; }
            return Facts.TryGetValue(entity, out var facts) ? facts : null;
        }
        public string? RestockMerchant(SessionMapId map, string container) => Merchant;
        public bool Persistent(SessionMapId map, string item) => Kept.Contains(item);
        public SessionRestockSet RestockSet(int source) => Sets[source];
        public SessionRestockItem? RestockItem(int basicPrototype) => basicPrototype switch
        {
            1 => new(Sword),
            2 => new(Bullets, 1, 10),
            3 => new(Key),
            _ => null,
        };
        public SessionItemKind RestockPileKind => GoldPile;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) { Checks.Add((map, holder)); return Insert; }
        public bool Ready { get; set; } = true;
        public bool RestockReady => Ready;
        public ISessionItemScriptHost? Scripts { get; set; }
        public ISessionItemScriptHost? ItemScripts(SessionMapId map) => Scripts;
    }

    private static SessionMapInventorySeed Seed() => new(
        [
            new("smith", SessionHolderKind.Npc, false, true, [], ["purse", "hammer", "ring"]),
            new("chest", SessionHolderKind.Container, false, false, [], ["gold-a", "axe", "bullets"]),
            new("box", SessionHolderKind.Container, false, false, [], []),
        ],
        [
            new("purse", Facts(SessionItemType.Gold, 3200, quantity: 10), null),
            new("hammer", Facts(SessionItemType.Weapon, 2001, location: 1004), null),
            new("ring", Facts(SessionItemType.Armor, 2805), null),
            new("gold-a", Facts(SessionItemType.Gold, 3200, quantity: 30), null),
            new("axe", Facts(SessionItemType.Weapon, 2002), null),
            new("bullets", Facts(SessionItemType.Ammo, 3301, quantity: 20) with { AmmoType = 1 }, null),
        ]);

    private static GameSessionOwner Owner(GameSessionLimits? limits = null, SessionMapInventorySeed? seed = null)
    {
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed ?? Seed()).Failure);
        return owner;
    }

    private static void Schedule(GameSessionOwner owner, string holder) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ScheduleRestock(owner.Version, holder, hasSource: true).Disposition);

    private static SessionEventPassResult Fire(GameSessionOwner owner, ISessionEventWorld world, long ms = RestockRules.MaxDelayMs)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed,
            owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        return owner.ProcessEvents(world);
    }

    private static string[] List(GameSessionOwner owner, string holder) =>
        owner.QueryMapInventory(Exterior)!.Holders.Single(h => h.Entity == holder).Items.Select(item => item.Entity).ToArray();

    [TestMethod]
    public void A_window_open_on_an_object_with_a_source_replaces_its_restock_event()
    {
        using var owner = Owner();
        var now = owner.QueryClockSnapshot().GameTimestampMs;
        var draws = owner.QueryRandom().Draws;
        Schedule(owner, "smith");
        Assert.AreEqual((1L, draws + 1), (owner.Version.Revision, owner.QueryRandom().Draws), "one revision, one restock.delay draw");
        var first = owner.QueryRestocks().Single();
        Assert.AreEqual(("smith", Exterior), (first.Holder, first.Map));
        Assert.IsTrue(first.DeadlineMs - now is >= RestockRules.MinDelayMs and <= RestockRules.MaxDelayMs, "12 to 24 game hours (RK2)");
        Schedule(owner, "smith");
        Assert.AreEqual(1, owner.QueryRestocks().Count, "the pending event is replaced (0x45BF10)");
        // An object without a source keeps its pending event and draws nothing.
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.ScheduleRestock(owner.Version, "smith", hasSource: false).Disposition);
        Assert.AreEqual((1, draws + 2), (owner.QueryRestocks().Count, owner.QueryRandom().Draws));
        // Refused before any effect.
        foreach (var holder in new[] { "pc", "-", "made:3", "bad id" })
            Assert.AreEqual(GameSessionFailure.InvalidEvents, owner.ScheduleRestock(owner.Version, holder, true).Failure, holder);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.ScheduleRestock(new(owner.Identity, 99), "chest", true).Failure);
        Assert.AreEqual((2L, 1), (owner.Version.Revision, owner.QueryRestocks().Count));
    }

    // ARC-WORLD-1300 (VP68, VPG5, owner decision 2026-11-12): the Original setting schedules 12 hours plus the original's 15-bit draw (at
    // most 32,767 ms); Steamwoven keeps the intended 12..24 hours. Both settings are bounded by the same payload check.
    [TestMethod]
    public void The_original_setting_restocks_after_twelve_hours_plus_a_15_bit_draw_and_steamwoven_after_twelve_to_twenty_four()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var owner = Owner();
            owner.SelectRules(mode);
            var deadlines = new HashSet<long>();
            var late = 0;
            for (var i = 0; i < 40; i++)
            {
                var now = owner.QueryClockSnapshot().GameTimestampMs;
                Schedule(owner, "smith");
                var delay = owner.QueryRestocks().Single().DeadlineMs - now;
                deadlines.Add(delay);
                Assert.IsTrue(delay is >= RestockRules.MinDelayMs and <= RestockRules.MaxDelayMs, $"{mode}: inside the payload check's range");
                if (mode == RuleMode.Original) Assert.IsTrue(delay <= RestockRules.NarrowMaxDelayMs, $"{mode}: 12 hours plus at most 32,767 ms ({delay})");
                else if (delay > RestockRules.NarrowMaxDelayMs) late++;
            }
            Assert.IsTrue(deadlines.Count > 1, $"{mode}: the delay is still drawn");
            // Forty draws over 12 hours all landing in the first 33 seconds has no chance, so Steamwoven shows the whole range.
            if (mode == RuleMode.Steamwoven) Assert.IsTrue(late > 30, $"Steamwoven draws the whole 12..24 hours ({late} of 40 later than 12 h + 32.8 s)");
        }
        Assert.AreEqual((true, false), (ItemRuleProfile.Original.RestockDelayIsNarrow, ItemRuleProfile.Steamwoven.RestockDelayIsNarrow));
    }

    // ARC-WORLD-1300 (AC2): a saved restock event keeps loading whatever the setting that drew it, and the setting can change between
    // the schedule and the load (D4).
    [TestMethod]
    public void A_restock_event_saved_under_either_setting_loads_under_both()
    {
        foreach (var (saved, loaded) in new[] { (RuleMode.Original, RuleMode.Steamwoven), (RuleMode.Steamwoven, RuleMode.Original) })
        {
            using var owner = Owner();
            owner.SelectRules(saved);
            Schedule(owner, "smith");
            var text = GameSessionSnapshotCodec.Encode(owner.Capture());
            using var restored = Restore(Decode(text));
            restored.SelectRules(loaded);
            Assert.AreEqual(owner.QueryRestocks().Single(), restored.QueryRestocks().Single(), $"{saved} saved, {loaded} loaded");
            Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()), $"{saved} saved, {loaded} loaded");
        }
    }

    [TestMethod]
    public void A_living_npc_is_cleared_but_for_its_persistent_items_and_generated_again()
    {
        using var owner = Owner();
        var world = new World();
        // A made item the smith already holds (a sale) is cleared without a deleted-item record.
        Assert.AreEqual("made:1", owner.AddItemToNpc(owner.Version, "smith", Sword, _ => SessionInsertVerdict.Accepted).Item);
        Schedule(owner, "smith");
        var revision = owner.Version.Revision;
        var fired = Fire(owner, world).Restocks.Single();
        Assert.AreEqual((RestockStep.Regenerate, false), (fired.Decision.Step, fired.Postponed));
        var done = fired.Regenerations.Single();
        Assert.AreEqual(("smith", SessionRestockOutcome.Regenerated, 3, 25, "made:2", 0, 0), (done.Holder, done.Outcome, done.Removed, done.Coins, done.Pile,
            done.Refused, done.Skipped));
        CollectionAssert.AreEqual(new[] { "made:3", "made:4", "made:4" }, done.Created.ToArray(), "the second bullets join the first stack");
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision");
        CollectionAssert.AreEqual(new[] { "ring", "made:2", "made:3", "made:4" }, List(owner, "smith"));
        Assert.IsTrue(owner.IsItemDestroyed("purse") && owner.IsItemDestroyed("hammer"), "worn and gold items go too (RK5)");
        Assert.IsFalse(owner.IsItemDestroyed("made:1") || owner.IsItemDestroyed("ring"));
        Assert.AreEqual((25, 20), (owner.QueryNpcGold("smith"), owner.QueryAmmo("made:4")!.Value.Units));
        Assert.AreEqual(1, owner.Capture().Inventory.LastDiscardedMade);
        Assert.AreEqual(0, owner.QueryRestocks().Count, "a regeneration schedules nothing");
        Assert.IsTrue(world.Checks.All(check => check == (Exterior, "smith")));
    }

    [TestMethod]
    public void The_line_and_coin_draws_are_labelled_session_rolls()
    {
        using var owner = Owner();
        var world = new World();
        world.Sets[SmithSource] = new(SessionRestockSetStatus.Read, new(30, 10, [new(50, 1), new(50, 1)]));
        Schedule(owner, "smith");
        var draws = owner.QueryRandom().Draws;
        Fire(owner, world);
        Assert.AreEqual(draws + 3, owner.QueryRandom().Draws, "the coins, then one percent per line");
        // The same seed and position give the same rolls.
        using var again = Owner();
        Schedule(again, "smith");
        Fire(again, world);
        CollectionAssert.AreEqual(List(owner, "smith"), List(again, "smith"));
        Assert.AreEqual(owner.QueryNpcGold("smith"), again.QueryNpcGold("smith"));
        Assert.IsTrue(owner.QueryNpcGold("smith") is >= 10 and <= 30, "reversed bounds are swapped");
    }

    [TestMethod]
    public void A_dead_or_led_npc_does_nothing_and_gets_no_new_event()
    {
        foreach (var facts in new RestockHolder[] { new(RestockHolderKind.Npc, SmithSource, true, false, 0, false), new(RestockHolderKind.Npc, SmithSource, false, true, 0, false),
            new(RestockHolderKind.Npc, 0, false, false, 0, false), new(RestockHolderKind.Other, SmithSource, false, false, 0, false) })
        {
            using var owner = Owner();
            var world = new World();
            world.Facts["smith"] = facts;
            Schedule(owner, "smith");
            var revision = owner.Version.Revision;
            var fired = Fire(owner, world).Restocks.Single();
            Assert.AreEqual((RestockStep.None, 0), (fired.Decision.Step, fired.Regenerations.Count), facts.ToString());
            Assert.AreEqual((revision, 0), (owner.Version.Revision, owner.QueryRestocks().Count));
        }
        // An object the host no longer has does nothing either.
        using var gone = Owner();
        var none = new World();
        none.Facts.Remove("smith");
        Schedule(gone, "smith");
        Assert.AreEqual(RestockStep.None, Fire(gone, none).Restocks.Single().Decision.Step);
    }

    [TestMethod]
    public void A_container_on_screen_is_scheduled_again_and_off_screen_regenerates_through_its_merchant()
    {
        using var owner = Owner();
        var world = new World();
        world.Facts["chest"] = world.Facts["chest"] with { OnScreen = true };
        Schedule(owner, "chest");
        var fired = Fire(owner, world).Restocks.Single();
        Assert.AreEqual(RestockStep.Reschedule, fired.Decision.Step);
        Assert.AreEqual("chest", owner.QueryRestocks().Single().Holder, "scheduled again (0x4640C0)");
        CollectionAssert.AreEqual(new[] { "gold-a", "axe", "bullets" }, List(owner, "chest"));

        world.Facts["chest"] = world.Facts["chest"] with { OnScreen = false };
        var revision = owner.Version.Revision;
        fired = Fire(owner, world).Restocks.Single();
        Assert.AreEqual(new RestockDecision(RestockStep.RegenerateMerchantAndContainer, true), fired.Decision);
        CollectionAssert.AreEqual(new[] { "smith", "chest" }, fired.Regenerations.Select(r => r.Holder).ToArray(), "the merchant first");
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision for both");
        var chest = fired.Regenerations[1];
        Assert.AreEqual((3, 40, 1), (chest.Removed, chest.Coins, chest.Created.Count));
        Assert.AreEqual(2, chest.Skipped, "a key line and a prototype the host does not know");
        CollectionAssert.AreEqual(new[] { chest.Pile!, chest.Created[0] }, List(owner, "chest"));
        Assert.AreEqual(0, owner.QueryRestocks().Count);
    }

    [TestMethod]
    public void An_off_screen_container_without_a_living_merchant_does_nothing_and_a_merchant_without_a_source_keeps_its_list()
    {
        foreach (var (merchant, facts) in new (string?, RestockHolder?)[] { (null, null), ("smith", new(RestockHolderKind.Npc, SmithSource, true, false, 0, false)),
            ("smith", new(RestockHolderKind.Npc, SmithSource, false, true, 0, false)), ("box", null) })
        {
            using var owner = Owner();
            var world = new World { Merchant = merchant };
            if (facts is { } given) world.Facts["smith"] = given;
            Schedule(owner, "chest");
            var fired = Fire(owner, world).Restocks.Single();
            Assert.AreEqual(RestockStep.None, fired.Decision.Step, merchant);
            Assert.AreEqual(0, owner.QueryRestocks().Count, "not scheduled again (RK3)");
        }
        using var plain = Owner();
        var sourceless = new World();
        sourceless.Facts["smith"] = sourceless.Facts["smith"] with { InventorySource = 0 };
        Schedule(plain, "chest");
        var only = Fire(plain, sourceless).Restocks.Single();
        Assert.AreEqual(new RestockDecision(RestockStep.RegenerateMerchantAndContainer, false), only.Decision);
        Assert.AreEqual("chest", only.Regenerations.Single().Holder);
        CollectionAssert.AreEqual(new[] { "purse", "hammer", "ring" }, List(plain, "smith"));
    }

    [TestMethod]
    public void A_container_that_regenerates_alone_does_so_on_screen()
    {
        using var owner = Owner();
        Schedule(owner, "box");
        var fired = Fire(owner, new World()).Restocks.Single();
        Assert.AreEqual(RestockStep.Regenerate, fired.Decision.Step);
        Assert.AreEqual((0, 40), (fired.Regenerations.Single().Removed, fired.Regenerations.Single().Coins));
    }

    [TestMethod]
    public void Sets_that_do_not_read_clear_or_keep_the_list()
    {
        using var owner = Owner();
        var world = new World();
        world.Sets[SmithSource] = new(SessionRestockSetStatus.Unreachable, null);
        Schedule(owner, "smith");
        var revision = owner.Version.Revision;
        var done = Fire(owner, world).Restocks.Single().Regenerations.Single();
        Assert.AreEqual((SessionRestockOutcome.Cleared, 2, 0), (done.Outcome, done.Removed, done.Created.Count), "cleared, nothing generated (RK7)");
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        CollectionAssert.AreEqual(new[] { "ring" }, List(owner, "smith"));

        using var kept = Owner();
        world.Sets[SmithSource] = new(SessionRestockSetStatus.Unsupported, null);
        Schedule(kept, "smith");
        revision = kept.Version.Revision;
        done = Fire(kept, world).Restocks.Single().Regenerations.Single();
        Assert.AreEqual((SessionRestockOutcome.Unsupported, 0), (done.Outcome, done.Removed));
        Assert.AreEqual(revision, kept.Version.Revision, "an unsupported set changes nothing");
        CollectionAssert.AreEqual(new[] { "purse", "hammer", "ring" }, List(kept, "smith"));
        // A set without lines is not one the rules read.
        world.Sets[SmithSource] = new(SessionRestockSetStatus.Read, null);
        Schedule(kept, "smith");
        Assert.AreEqual(SessionRestockOutcome.Unsupported, Fire(kept, world).Restocks.Single().Regenerations.Single().Outcome);
    }

    [TestMethod]
    public void Refused_items_are_destroyed_and_a_persistent_pile_takes_the_coins()
    {
        using var owner = Owner();
        var world = new World { Insert = item => item.Facts.Kind.Type == SessionItemType.Weapon ? SessionInsertVerdict.TooHeavy : SessionInsertVerdict.Accepted };
        world.Kept.Add("purse");
        Schedule(owner, "smith");
        var done = Fire(owner, world).Restocks.Single().Regenerations.Single();
        Assert.AreEqual((25, "purse", 1), (done.Coins, done.Pile, done.Refused), "the sword is refused and destroyed");
        Assert.AreEqual(35, owner.QueryNpcGold("smith"));
        CollectionAssert.AreEqual(new[] { "purse", "ring", "made:1" }, List(owner, "smith"));
    }

    [TestMethod]
    public void Without_a_restock_host_or_the_maps_seed_the_event_waits_a_minute()
    {
        using var owner = Owner();
        Schedule(owner, "smith");
        var fired = Fire(owner, new NoHost()).Restocks.Single();
        Assert.IsTrue(fired.Postponed);
        Assert.AreEqual(owner.QueryClockSnapshot().GameTimestampMs + SessionEventKinds.RestockRetryDelayMs, owner.QueryRestocks().Single().DeadlineMs);
        Assert.IsTrue(Fire(owner, new World(), SessionEventKinds.RestockRetryDelayMs).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.Regenerate });
    }

    // ARC-SCRIPT-2857 (NT2, IE2): the items a restock creates have no parent, so 0x4617F0 → 0x461810 never reaches the parented transfer that runs the holder's transfer script (point 32): a holder with the point regenerates as one without.
    [TestMethod]
    public void A_holder_with_a_transfer_script_regenerates_as_any_other()
    {
        var scripted = Seed() with { Holders = [.. Seed().Holders.Select(h => h.Entity == "smith" ? h with { ScriptPoints = [SessionScriptPoint.Transfer] } : h)] };
        using var owner = Owner(seed: scripted);
        Schedule(owner, "smith");
        var done = Fire(owner, new World()).Restocks.Single().Regenerations.Single();
        Assert.AreEqual(("smith", SessionRestockOutcome.Regenerated, 25, 0, 0), (done.Holder, done.Outcome, done.Coins, done.Refused, done.Skipped));
        CollectionAssert.AreEqual(new[] { "ring", "made:1", "made:2", "made:3" }, List(owner, "smith"));
        Assert.AreEqual(25, owner.QueryNpcGold("smith"));
    }

    [TestMethod]
    public void A_clear_the_deleted_item_budget_cannot_hold_waits_a_minute()
    {
        using var owner = Owner(new GameSessionLimits(maxDurabilityRecords: 1));
        Schedule(owner, "smith");
        var revision = owner.Version.Revision;
        var fired = Fire(owner, new World()).Restocks.Single();
        Assert.AreEqual((true, GameSessionFailure.None, 0), (fired.Postponed, fired.ScheduleFailure, fired.Regenerations.Count));
        Assert.AreEqual(revision, owner.Version.Revision);
        CollectionAssert.AreEqual(new[] { "purse", "hammer", "ring" }, List(owner, "smith"), "nothing is cleared");
        Assert.AreEqual(owner.QueryClockSnapshot().GameTimestampMs + SessionEventKinds.RestockRetryDelayMs, owner.QueryRestocks().Single().DeadlineMs);
    }

    private sealed class ScriptWorld(params string[] present) : World, ISessionScriptWorld
    {
        public bool ObjectExists(SessionMapId map, string entity) => present.Contains(entity);
        public bool RunScriptCall(SessionScriptCall call) => true;
    }

    [TestMethod]
    public void A_host_that_checks_objects_answers_for_restock_holders_too()
    {
        using var owner = Owner();
        Schedule(owner, "chest");
        var strange = new ScriptWorld();
        strange.Facts.Remove("chest");
        var pass = Fire(owner, strange);
        Assert.IsTrue(pass.Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None, Regenerations.Count: 0 }, "a missing holder's event does nothing (RK3)");
        Assert.AreEqual(0, owner.QueryRestocks().Count);
        Schedule(owner, "box");
        Assert.AreEqual(RestockStep.Regenerate, Fire(owner, new ScriptWorld("box")).Restocks.Single().Decision.Step);
    }

    // One window of the main map lists some holders of its map number; the others stand in the windows that are not shown.
    private static SessionMapInventorySeed Window(params string[] holders)
    {
        var all = Seed();
        var listed = all.Holders.Where(holder => holders.Contains(holder.Entity)).ToArray();
        return new(listed, all.Items.Where(item => listed.Any(holder => holder.Items.Contains(item.Entity))).ToArray()) { Window = true };
    }

    private static void Show(GameSessionOwner owner, params string[] holders) =>
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Window(holders)).Failure);

    [TestMethod]
    [DataRow("smith", RestockStep.Regenerate)]
    [DataRow("chest", RestockStep.RegenerateMerchantAndContainer)]
    public void An_event_of_a_holder_in_another_window_waits_until_its_window_is_shown(string holder, RestockStep step)
    {
        using var owner = Owner(seed: Window("smith", "chest"));
        Schedule(owner, holder);
        Show(owner, "box");
        // The host of the shown window knows neither holder, with and without an object check of its own.
        Assert.IsTrue(Fire(owner, new ScriptWorld("box")).Restocks.Single() is { Postponed: true, ScheduleFailure: GameSessionFailure.None, Regenerations.Count: 0 });
        var waiting = owner.QueryRestocks().Single();
        Assert.AreEqual(0, Fire(owner, new ScriptWorld("box")).Restocks.Count, "it is held, not asked again");
        Show(owner, "box");
        Assert.AreEqual(0, Fire(owner, new ScriptWorld("box")).Restocks.Count, "another window without it");
        Assert.AreEqual(waiting, owner.QueryRestocks().Single(), "and stays as it was");
        using var loaded = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(holder, loaded.QueryRestocks().Single().Holder, "a save keeps the waiting event");
        Show(loaded, "smith", "chest");
        // The chest is on screen when its window opens on it: the event came due while it was not.
        var world = new World();
        world.Facts["chest"] = world.Facts["chest"] with { OnScreen = true };
        var fired = Fire(loaded, world, SessionEventKinds.RestockWindowDelayMs).Restocks.Single();
        Assert.AreEqual((false, step), (fired.Postponed, fired.Decision.Step));
        Assert.IsTrue(fired.Regenerations.All(done => done.Outcome == SessionRestockOutcome.Regenerated));
        Assert.AreEqual(0, loaded.QueryRestocks().Count);
    }

    [TestMethod]
    public void An_event_of_a_destroyed_object_or_of_one_a_whole_map_does_not_list_does_nothing()
    {
        using var destroyed = Owner(seed: Window("chest"));
        Schedule(destroyed, "chest");
        Assert.AreEqual(GameSessionDisposition.Changed, destroyed.ApplyChanges(destroyed.Version, null,
            [new(Exterior, MapChangeKey.ForEntity("chest", GameSessionOwner.ObjectDestroyedProperty), 1)]).Disposition);
        Show(destroyed, "box");
        Assert.IsTrue(Fire(destroyed, new World()).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None });
        Assert.AreEqual(0, destroyed.QueryRestocks().Count);
        // One destroyed while its event waits ends at the next window, whether it lists the object or not.
        using var later = Owner(seed: Window("chest"));
        Schedule(later, "chest");
        Show(later, "box");
        Assert.IsTrue(Fire(later, new World()).Restocks.Single().Postponed);
        Assert.AreEqual(GameSessionDisposition.Changed, later.ApplyChanges(later.Version, null,
            [new(Exterior, MapChangeKey.ForEntity("chest", GameSessionOwner.ObjectDestroyedProperty), 1)]).Disposition);
        Show(later, "smith");
        Assert.IsTrue(Fire(later, new World()).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None });
        Assert.AreEqual(0, later.QueryRestocks().Count);
        using var whole = Owner();
        Schedule(whole, "stranger");
        Assert.IsTrue(Fire(whole, new World()).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None });
        Assert.AreEqual(0, whole.QueryRestocks().Count);
    }

    [TestMethod]
    public void A_held_event_of_an_npc_that_joined_the_hero_ends_at_the_next_window()
    {
        using var owner = Owner(seed: Window("smith"));
        Schedule(owner, "smith");
        Show(owner, "box");
        Assert.IsTrue(Fire(owner, new ScriptWorld("box")).Restocks.Single().Postponed);
        Assert.AreEqual(0, Fire(owner, new ScriptWorld("box")).Restocks.Count, "held");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "smith").Disposition);
        Show(owner, "box");
        Assert.IsTrue(Fire(owner, new ScriptWorld("box")).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None });
        Assert.AreEqual(0, owner.QueryRestocks().Count);
    }

    [TestMethod]
    public void An_event_of_an_npc_the_hero_leads_does_not_wait_for_another_window()
    {
        using var owner = Owner(seed: Window("smith"));
        Schedule(owner, "smith");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "smith").Disposition);
        Show(owner, "box");
        Assert.IsTrue(Fire(owner, new ScriptWorld("box")).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.None }, "a follower gets nothing wherever it is (RK3)");
        Assert.AreEqual(0, owner.QueryRestocks().Count);
    }

    private sealed class NoHost : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    // ARC-WORLD-096: a host whose data has not loaded yet answers nothing; the event waits a minute as without a host.
    [TestMethod]
    public void A_host_that_is_not_ready_yet_makes_the_event_wait_a_minute()
    {
        using var owner = Owner();
        Schedule(owner, "smith");
        var world = new World { Ready = false };
        Assert.IsTrue(Fire(owner, world).Restocks.Single() is { Postponed: true, Regenerations.Count: 0 });
        Assert.AreEqual(0, world.Checks.Count);
        CollectionAssert.AreEqual(new[] { "purse", "hammer", "ring" }, List(owner, "smith"), "nothing is cleared");
        world.Ready = true;
        Assert.IsTrue(Fire(owner, world, SessionEventKinds.RestockRetryDelayMs).Restocks.Single() is { Postponed: false, Decision.Step: RestockStep.Regenerate });
    }

    internal sealed class NoMap : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    // ARC-WORLD-096: a pass through a cast host (the viewer's, while it has one) wraps the host's event world; the restock event still
    // reaches the restock host behind it, for a plain and for a script world.
    [TestMethod]
    public void A_pass_through_a_cast_host_reaches_the_restock_host_behind_it()
    {
        foreach (var world in new World[] { new(), new ScriptWorld("smith") })
        {
            using var owner = Owner();
            Schedule(owner, "smith");
            var caster = new SessionSpellCaster(owner, _ => null, new NoMap(), world);
            Assert.AreEqual(ClockMutationDisposition.Changed,
                owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, RestockRules.MaxDelayMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);
            var fired = caster.ProcessEvents().Restocks.Single();
            Assert.AreEqual((false, RestockStep.Regenerate), (fired.Postponed, fired.Decision.Step), world.GetType().Name);
            Assert.IsTrue(world.Checks.Count > 0, "the regeneration asked the wrapped host's insert check");
        }
    }

    [TestMethod]
    public void The_event_and_the_discarded_made_number_are_saved()
    {
        using var owner = Owner();
        var world = new World();
        world.Sets[SmithSource] = new(SessionRestockSetStatus.Unreachable, null);
        Assert.AreEqual("made:1", owner.AddItemToNpc(owner.Version, "smith", Sword, _ => SessionInsertVerdict.Accepted).Item);
        Schedule(owner, "smith");
        Fire(owner, world);
        Schedule(owner, "chest");
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, "\"lastDiscardedMade\":1,\"grid\":[");
        StringAssert.Contains(text, "\"kind\":\"inventory.restock\"");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
        Assert.AreEqual(owner.QueryRestocks().Single(), restored.QueryRestocks().Single());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        // No made item is left, and a new one still never takes the discarded number.
        Assert.AreEqual("made:2", restored.AddItemToNpc(restored.Version, "smith", Sword, _ => SessionInsertVerdict.Accepted).Item);
        // A saved event naming the player or a made item, or with a delay no schedule makes, is refused.
        var deadline = owner.QueryRestocks().Single().DeadlineMs;
        foreach (var damaged in new[] { text.Replace("\"map\":79,\"entity\":\"chest\"", "\"map\":79,\"entity\":\"pc\""), text.Replace("\"map\":79,\"entity\":\"chest\"", "\"map\":79,\"entity\":\"made:7\""),
            text.Replace($"\"deadlineMs\":{deadline}", $"\"deadlineMs\":{deadline + 1}") })
        {
            Assert.AreNotEqual(text, damaged);
            Assert.AreEqual(GameSessionFailure.InvalidEvents, GameSessionOwner.Restore(Decode(damaged), RestoreOptions()).Failure);
        }
    }

    /// <summary>ARC-UI-038: the opening shop's direct regeneration (0x463E20 from 0x545F1D, ledger OS7): no event tests run; a merchant
    /// without a source of its own is only cleared (RK4: persistent items stay, nothing is generated, no wield, RK15), a container with a
    /// source is generated, an NPC with one wields after it; the refusals change nothing.</summary>
    [TestMethod]
    public void A_direct_regeneration_clears_a_sourceless_merchant_and_generates_its_chest()
    {
        using var owner = Owner();
        var world = new World();
        world.Facts["smith"] = world.Facts["smith"] with { InventorySource = 0, Dead = true, PcLeader = true };
        world.Facts["chest"] = world.Facts["chest"] with { OnScreen = true };
        var revision = owner.Version.Revision;
        var cleared = owner.RegenerateInventory(owner.Version, "smith", world);
        Assert.AreEqual((GameSessionDisposition.Changed, SessionRestockOutcome.Cleared, 2, 0), (cleared.Disposition, cleared.Regeneration!.Outcome,
            cleared.Regeneration.Removed, cleared.Regeneration.Created.Count), "death, a PC leader and the screen are the event's tests, not this one's");
        Assert.IsNull(cleared.Regeneration.Wield, "a source of 0 ends after the clear");
        CollectionAssert.AreEqual(new[] { "ring" }, List(owner, "smith"));
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        var chest = owner.RegenerateInventory(owner.Version, "chest", world);
        Assert.AreEqual((SessionRestockOutcome.Regenerated, 3, 40), (chest.Regeneration!.Outcome, chest.Regeneration.Removed, chest.Regeneration.Coins));
        Assert.AreEqual((2, 2), (List(owner, "chest").Length, chest.Regeneration.Skipped), "the pile and the sword; the key and the line without a prototype are skipped");
        Assert.AreEqual(0, owner.QueryRestocks().Count, "a regeneration schedules nothing");
        using var dressed = Owner();
        Assert.IsNotNull(dressed.RegenerateInventory(dressed.Version, "smith", new World()).Regeneration!.Wield, "an NPC with a source wields after it (RK15)");
        // Refused before any effect.
        var before = owner.Version;
        Assert.AreEqual(GameSessionFailure.InvalidItem, owner.RegenerateInventory(owner.Version, "made:1", world).Failure);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.RegenerateInventory(new(owner.Identity, 99), "chest", world).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.RegenerateInventory(owner.Version, "nobody", world).Failure);
        world.Facts["box"] = world.Facts["box"] with { Kind = RestockHolderKind.Npc };
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.RegenerateInventory(owner.Version, "box", world).Failure, "the host and the seed disagree on its kind");
        world.Ready = false;
        Assert.AreEqual(GameSessionFailure.InventoryUnavailable, owner.RegenerateInventory(owner.Version, "chest", world).Failure);
        Assert.AreEqual(before, owner.Version);
    }

    // ARC-SCRIPT-2887 (ledger TQ19, NT2): a restock item and the restock pile are created objects moved in through 0x4617F0 → 0x461810 (no parent): the prototype's get script (4) runs before the insert check with the holder as the triggerer (skip default refuses
    // the item, which 0x463E20 destroys), and the insert-item script (21) after it. The synthetic prototypes: the pile has both scripts, the sword a get script that skips the default.
    private static IReadOnlyList<SessionPrototypeScript>? ScriptedPrototype(int prototype) => prototype switch
    {
        9056 => new SessionPrototypeScript[] { new(SessionScriptPoint.Get, CreatedItemScriptTests.GetScript, 0, 0), new(SessionScriptPoint.InsertItem, CreatedItemScriptTests.InsertScript, 0, 0) },
        4021 => new SessionPrototypeScript[] { new(SessionScriptPoint.Get, 705, 0, 0) },
        _ => null,
    };

    [TestMethod]
    public void A_restock_pile_runs_its_get_and_insert_scripts_and_a_restock_item_whose_get_script_skips_the_default_is_refused()
    {
        using var owner = Owner();
        owner.AttachItemScripts(ScriptedPrototype);
        var host = new CreatedItemScriptTests.Host(owner);
        host.Programs[705] = Arcanum.Session.Tests.InsertItemScriptTests.Program(Arcanum.Session.Tests.InsertItemScriptTests.C(Arcanum.Data.Scripts.ScrCatalogue.Action.ReturnSkipDefault));
        var world = new World { Scripts = host };
        var chest = owner.RegenerateInventory(owner.Version, "chest", world).Regeneration!;
        Assert.AreEqual((40, 1, 2), (chest.Coins, chest.Refused, chest.Skipped), "the pile is made, the sword is refused by its get script (destroyed), the key and the unknown line are skipped");
        Assert.AreEqual(1, List(owner, "chest").Length, "only the pile is in the chest");
        CollectionAssert.AreEqual(new[] { "hero reads 5", "hero reads 6" }, chest.Messages.Select(message => message.Text).ToArray(), "a container is no critter: the hero's reading of the pile's lines");
    }

    [TestMethod]
    public void A_restock_item_whose_prototype_has_scripts_is_not_created_without_a_script_host()
    {
        using var owner = Owner();
        owner.AttachItemScripts(ScriptedPrototype);
        var chest = owner.RegenerateInventory(owner.Version, "chest", new World()).Regeneration!;
        Assert.AreEqual((0, 0, 4), (chest.Coins, chest.Refused, chest.Skipped), "the pile and the sword carry scripts nothing can run: both skipped, as the key and the unknown line");
        Assert.AreEqual(0, List(owner, "chest").Length);
    }

    // ARC-SCRIPT-2909 (0x463E20 → 0x4617F0 → 0x466640's merge branch): a restock line's ammunition that joins the holder's stack is a created object too: its prototype's get (4) and insert-item (21) scripts run before it is destroyed and its units join the stack.
    private static IReadOnlyList<SessionPrototypeScript>? ScriptedAmmoPrototype(int prototype) => prototype == 7059
        ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, CreatedItemScriptTests.GetScript, 0, 0), new(SessionScriptPoint.InsertItem, CreatedItemScriptTests.InsertScript, 0, 0) }
        : null;

    [TestMethod]
    public void A_restock_ammunition_line_that_joins_a_stack_runs_the_incoming_objects_get_and_insert_scripts()
    {
        using var owner = Owner();
        owner.AttachItemScripts(ScriptedAmmoPrototype);
        var world = new World { Scripts = new CreatedItemScriptTests.Host(owner) };
        Schedule(owner, "smith");
        var done = Fire(owner, world).Restocks.Single().Regenerations.Single();
        Assert.AreEqual((25, 0, 0), (done.Coins, done.Refused, done.Skipped));
        CollectionAssert.AreEqual(new[] { "made:2", "made:3", "made:3" }, done.Created.ToArray(), "the second bullets join the first stack");
        CollectionAssert.AreEqual(new[] { "npc reads 5", "npc reads 6", "npc reads 5", "npc reads 6" }, done.Messages.Select(message => message.Text).ToArray(), "the new stack and the merged object each read both lines");
        Assert.AreEqual(20, owner.QueryAmmo("made:3")!.Value.Units);
        Assert.IsNull(owner.QueryAmmo("made:4"), "the incoming object is gone");
    }

    [TestMethod]
    public void A_restock_ammunition_merge_refused_by_the_insert_check_after_the_get_script_leaves_the_stack_alone()
    {
        using var owner = Owner();
        owner.AttachItemScripts(ScriptedAmmoPrototype);
        var host = new CreatedItemScriptTests.Host(owner);
        var calls = 0;
        // The checks in order: the coins pile, the sword, the first bullets (a new stack), the second bullets (the merge).
        var world = new World { Scripts = host, Insert = _ => ++calls == 4 ? SessionInsertVerdict.NoRoom : SessionInsertVerdict.Accepted };
        Schedule(owner, "smith");
        var done = Fire(owner, world).Restocks.Single().Regenerations.Single();
        Assert.AreEqual((1, 10), (done.Refused, owner.QueryAmmo("made:3")!.Value.Units), "the merged line is refused by the host's check, as a new item would be");
        CollectionAssert.AreEqual(new[] { "npc reads 5", "npc reads 6" }, done.Messages.Select(message => message.Text).ToArray(), "a refused line reports no lines (a restock keeps the made ones only)");
    }

    // ARC-SCRIPT-2913 (TL33): the restock event of a holder of another map is parked there as the original parks it: the queue fires it only while the PC is on that map, so an off-screen map's restock never runs the created items' scripts through the
    // shown map's host. It stays pending while the PC is away and runs, scripts included, when the map is shown again.
    private static void Place(GameSessionOwner owner, ActorPlacement placement) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, placement).Disposition);

    private static SessionMapInventorySeed CaveSeed() => new(
        [new("cave-smith", SessionHolderKind.Npc, false, true, [], ["cave-purse", "cave-hammer"])],
        [new("cave-purse", Facts(SessionItemType.Gold, 3200, quantity: 10), null), new("cave-hammer", Facts(SessionItemType.Weapon, 2001, location: 1004), null)]);

    [TestMethod]
    public void A_restock_of_another_maps_holder_stays_parked_until_its_map_is_shown_and_then_runs_the_created_items_scripts()
    {
        using var owner = Owner();
        owner.AttachItemScripts(ScriptedAmmoPrototype);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, CaveSeed()).Failure);
        var world = new World { Scripts = new CreatedItemScriptTests.Host(owner) };
        world.Facts["cave-smith"] = world.Facts["smith"];
        Place(owner, new(Cave, new(5, 5), Start.Facing));
        Schedule(owner, "cave-smith");
        Place(owner, Start);
        var away = Fire(owner, world);
        Assert.AreEqual(0, away.Restocks.Count, "the event of the map the PC left is not due while the PC is away");
        Assert.AreEqual((1, Cave), (owner.QueryRestocks().Count, owner.QueryRestocks().Single().Map), "it stays pending on its map");
        CollectionAssert.AreEqual(new[] { "cave-purse", "cave-hammer" }, owner.QueryMapInventory(Cave)!.Holders.Single().Items.Select(item => item.Entity).ToArray(), "its list is untouched");
        Place(owner, new(Cave, new(5, 5), Start.Facing));
        var shown = owner.ProcessEvents(world).Restocks.Single();
        Assert.AreEqual((Cave, "cave-smith", false), (shown.Map, shown.Holder, shown.Postponed));
        var done = shown.Regenerations.Single();
        Assert.AreEqual((25, 0, 0), (done.Coins, done.Refused, done.Skipped), "no created item is lost");
        CollectionAssert.AreEqual(new[] { "npc reads 5", "npc reads 6", "npc reads 5", "npc reads 6" }, done.Messages.Select(message => message.Text).ToArray(), "the scripts of the created ammunition ran once the map was shown");
    }

    // The actor's map cannot change during a pass (the session refuses it), so no firing of one map is ever answered on another.
    [TestMethod]
    public void A_map_change_during_a_pass_is_refused_so_every_firing_stays_on_the_actors_map()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, CaveSeed()).Failure);
        Schedule(owner, "smith");
        Schedule(owner, "chest");
        var world = new World();
        GameSessionMutationResult? moved = null;
        world.BeforeFirstFacts = () => moved = owner.PlaceActor(owner.Version, new(Cave, new(5, 5), Start.Facing));
        var pass = Fire(owner, world);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidEventPass), (moved!.Value.Disposition, moved.Value.Failure));
        Assert.AreEqual(Exterior, owner.QueryActor().Map);
        Assert.AreEqual(2, pass.Restocks.Count);
        Assert.IsTrue(pass.Restocks.All(firing => firing.Map == Exterior), "every firing of the pass is for the actor's map");
    }
}
