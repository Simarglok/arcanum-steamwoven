using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-WORLD-5752 (0x45EB50, 0x463860, 0x43CCA0; ledger PO10, BD9): the body of a companion that died on a map of another number than its home map, whose list is on that map's seed, goes one game day after its death; each item of its list lies on the body's
/// tile once, gold with its coins and a key too. Entities, scripts and numbers are invented.
/// </summary>
[TestClass]
public sealed class AwayBodyDecay5752Tests
{
    private const string Pal = "pal", Sword = "pal-sword", Purse = "pal-gold", Darts = "pal-darts", Key = "pal-key", Ghost = "pal-ghost";
    private const int Coins = 120, Units = 30, KeyNumber = 12, HeroCoins = 385;
    private static readonly CellCoord Spot = new(104, 200);
    private static readonly LifeFacts Plain = new() { HitPointPoints = 10, FatiguePoints = 10 };
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionLifeTarget Target = SessionLifeTarget.Critter(Pal, Plain, LifeState.Unharmed);

    // The AI host holds no dead companion the group dropped: it has no cell for it.
    private sealed class World(ISessionItemScriptHost? host = null) : ISessionBodyWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => Plain;
        public CellCoord? BodyCell(SessionMapId map, string entity) => null;
        public ISessionItemScriptHost? ItemScriptHost => host;
    }

    private static SessionMapInventorySeed HomeSeed(SessionItemFacts? extra = null, params int[] holderPoints)
    {
        var items = new List<SessionSeedItem>
        {
            new(Sword, InventoryStateTests.Facts(SessionItemType.Weapon, 2901, (int)Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, 0, null, SessionScriptPoint.RemoveItem) with { Weight = 15 }, null),
            new(Purse, InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: Coins), null),
            new(Darts, InventoryStateTests.Facts(SessionItemType.Ammo, 3301, quantity: Units) with { AmmoType = 1 }, null),
            new(Key, InventoryStateTests.Facts(SessionItemType.Key, 9101) with { KeyId = KeyNumber }, null),
            new(Ghost, InventoryStateTests.Facts(SessionItemType.Food, 3601) with { Summoned = true }, null),
        };
        if (extra is not null) items.Add(new("pal-extra", extra, null));
        return new([new(Pal, SessionHolderKind.Npc, false, false, holderPoints, items.Select(item => item.Entity).ToArray())], items);
    }

    private static void Attach(GameSessionOwner owner, SessionMapInventorySeed? home = null)
    {
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([], [])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, home ?? HomeSeed()).Failure);
    }

    private static GameSessionOwner Dead(SessionMapInventorySeed? home = null, bool attached = true, LifeFacts? facts = null, GameSessionLimits? limits = null)
    {
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = HalfElf() }).Owner!;
        if (attached) Attach(owner, home);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null,
        [
            new(Cave, MapChangeKey.ForEntity(Pal, "npc.map"), Exterior.RuntimeMap),
            new(Exterior, MapChangeKey.ForEntity(Pal, "npc.cell"), SessionNpcPlacement.Encode(Spot, NeighborDirection.XPlus)),
        ]).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, facts is null ? Target : SessionLifeTarget.Critter(Pal, facts, LifeState.Unharmed)).Disposition);
        return owner;
    }

    private static GameSessionOwner Reload(GameSessionOwner owner)
    {
        using (owner)
        {
            var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
            Attach(restored);
            return restored;
        }
    }

    private static void Advance(GameSessionOwner owner, long ms = BloodPoolRules.CritterDecayDelayMs) => Assert.AreEqual(ClockMutationDisposition.Changed,
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.OrdinaryAdvance).Disposition);

    private static void Go(GameSessionOwner owner, SessionMapId map) => Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = map }).Disposition);

    private static bool Destroyed(GameSessionOwner owner) => owner.QueryMapChange(Cave, MapChangeKey.ForEntity(Pal, GameSessionOwner.ObjectDestroyedProperty)) == 1;

    // What lies on the map, loose or in a junk pile.
    private static (SessionInventoryItem Item, CellCoord Cell)[] Lying(GameSessionOwner owner, SessionMapId map) => owner.QueryMapInventory(map) is { } view
        ? [.. view.Ground.Select(ground => (ground.Item, ground.Cell)), .. view.JunkPiles.SelectMany(pile => pile.Items.Select(item => (item, pile.Cell)))] : [];

    // Every place each item is in, on both maps and with the hero, and the coins wherever they are.
    private static int Places(GameSessionOwner owner, string item) => new[] { Exterior, Cave }
        .Sum(map => Lying(owner, map).Count(lying => lying.Item.Entity == item) + owner.QueryMapInventory(map)!.Holders.Sum(holder => holder.Items.Count(held => held.Entity == item)))
        + owner.QueryPcInventory().Count(held => held.Entity == item);

    private static int AllCoins(GameSessionOwner owner) => owner.QueryGold() - HeroCoins + new[] { Exterior, Cave }
        .Sum(map => Lying(owner, map).Select(lying => lying.Item).Concat(owner.QueryMapInventory(map)!.Holders.SelectMany(holder => holder.Items)).Where(item => item.Facts.Kind.Type == SessionItemType.Gold).Sum(item => item.Facts.Quantity ?? 0));

    private static void CheckGone(GameSessionOwner owner, string when)
    {
        Assert.IsTrue(Destroyed(owner), when);
        Assert.IsNull(owner.QueryMapChange(Exterior, MapChangeKey.ForEntity(Pal, GameSessionOwner.ObjectDestroyedProperty)), "the mark is on the map that keeps its record");
        Assert.AreEqual(0, owner.QueryBodyDecays().Count, when);
        Assert.AreEqual(0, owner.QueryHolderItems(Pal)!.Count, when);
        Assert.AreEqual((1, 1, 1, 0, Coins), (Places(owner, Sword), Places(owner, Darts), Places(owner, Key), Places(owner, Ghost), AllCoins(owner)), when);
        Assert.AreEqual(0, Lying(owner, Cave).Length, when);
        var lying = Lying(owner, Exterior);
        Assert.AreEqual(4, lying.Length, when);
        Assert.IsTrue(lying.All(ground => ground.Cell == Spot), when);
        Assert.AreEqual(Units, lying.Single(ground => ground.Item.Entity == Darts).Item.Facts.Quantity, when);
    }

    [TestMethod]
    public void The_body_goes_one_game_day_after_the_death_and_each_item_lies_on_its_tile_once()
    {
        var owner = Dead();
        try
        {
            Advance(owner, BloodPoolRules.CritterDecayDelayMs - 1);
            Assert.AreEqual(0, owner.ProcessEvents(new World()).BodyDecays.Count, "not a millisecond early");
            Advance(owner, 1);
            var fired = owner.ProcessEvents(new World()).BodyDecays.Single();
            Assert.AreEqual((Exterior, Pal, SessionBodyDecayOutcome.Removed, 4, 1), (fired.Map, fired.Entity, fired.Outcome, fired.Dropped, fired.Destroyed));
            CheckGone(owner, "after the day");
            Assert.AreEqual(4, owner.QueryItemDecays().Count, "each laid item decays as any drop");
            owner = Reload(owner);
            CheckGone(owner, "after a save and a load");
            Go(owner, Cave); Go(owner, Exterior);
            CheckGone(owner, "after the map was left and entered again");

            // Everything can be picked up once; the junk pile the drop made is looted as any.
            foreach (var item in Lying(owner, Exterior).Select(ground => ground.Item.Entity).ToArray())
            {
                var pile = owner.QueryJunkPiles().FirstOrDefault(pile => pile.Items.Any(entry => entry.Entity == item));
                var took = pile is null ? owner.PickUpItem(owner.Version, item, Accept) : owner.LootItem(owner.Version, pile.Entity, item, Accept);
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (took.Disposition, took.Failure), item);
            }
            Assert.AreEqual((HeroCoins + Coins, 1, 1), (owner.QueryGold(), Places(owner, Sword), Places(owner, Darts)));
            CollectionAssert.AreEqual(new[] { KeyNumber }, owner.QueryHeroKeys()!.ToArray(), "the key is on the ring");
            Assert.AreEqual(0, owner.QueryPlacedItems().Count);
            owner = Reload(owner);
            Assert.AreEqual((Coins, 1, 0), (AllCoins(owner), Places(owner, Sword), Places(owner, Key)));
            Assert.AreEqual(OpenAttempt.Opens, owner.AttemptOpen(new(Exterior, "sector:1:7"), new(OpenableKind.Portal, LockRules.LockedBit, KeyNumber, 0), false), "the key opens its lock");
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    public void The_day_ends_after_a_save_and_a_load_or_while_the_hero_is_on_another_map()
    {
        var owner = Reload(Dead());
        try
        {
            Go(owner, Cave);
            Advance(owner);
            Assert.AreEqual(0, owner.ProcessEvents(new World()).BodyDecays.Count, "the event waits for its map");
            Assert.AreEqual((1, 1, Coins), (Places(owner, Sword), Places(owner, Key), AllCoins(owner)));
            owner = Reload(owner);
            Go(owner, Exterior);
            Assert.AreEqual(SessionBodyDecayOutcome.Removed, owner.ProcessEvents(new World()).BodyDecays.Single().Outcome);
            CheckGone(owner, "on the return");
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    public void What_the_hero_took_gave_and_planted_before_the_day_is_neither_lost_nor_doubled()
    {
        using var owner = Dead();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, Pal, Darts, Accept).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, Pal, "kit:2", Accept).Disposition);
        var made = owner.AddItemToNpc(owner.Version, Pal, new(SessionItemType.Food, 1000, 1, 30001), Accept).Item!;
        Advance(owner);
        var fired = owner.ProcessEvents(new World()).BodyDecays.Single();
        Assert.AreEqual((SessionBodyDecayOutcome.Removed, 5, 1), (fired.Outcome, fired.Dropped, fired.Destroyed));
        CollectionAssert.AreEquivalent(new[] { Sword, Key, "kit:2", made }, owner.QueryPlacedItems().Where(item => item.Kind.Type != SessionItemType.Gold).Select(item => item.Entity).ToArray());
        Assert.AreEqual((true, Coins), (owner.QueryPcInventory().Any(item => item.Entity == Darts), AllCoins(owner)), "the looted stack stays with the hero");
        // The window open on the body finds nothing more in it.
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.LootItem(owner.Version, Pal, Sword, Accept).Disposition);
    }

    [TestMethod]
    public void A_raised_companion_and_one_the_original_never_lets_decay_stay()
    {
        using var raised = Dead();
        Assert.AreEqual(GameSessionDisposition.Changed, raised.Heal(raised.Version, Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        Assert.AreEqual(0, raised.QueryBodyDecays().Count);
        using var kept = Dead(facts: Plain with { Traits = LifeTraits.NoBodyDecay });
        foreach (var owner in new[] { raised, kept })
        {
            Advance(owner);
            Assert.AreEqual(0, owner.ProcessEvents(new World()).BodyDecays.Count);
            Assert.AreEqual((false, 5, 0), (Destroyed(owner), owner.QueryHolderItems(Pal)!.Count, owner.QueryPlacedItems().Count));
        }
    }

    [TestMethod]
    public void A_body_whose_list_cannot_be_laid_down_whole_waits_with_everything_in_it()
    {
        foreach (var (what, make) in new (string, Func<GameSessionOwner>)[]
                 {
                     ("a key ring", () => Dead(HomeSeed(InventoryStateTests.Facts(SessionItemType.KeyRing, 9102)))),
                     ("a destroy script of its own", () => Dead(HomeSeed(null, SessionScriptPoint.Destroy))),
                     ("no room on the ground", () => Dead(limits: new GameSessionLimits(maxPcItems: 5))),
                 })
        {
            using var owner = make();
            var held = owner.QueryHolderItems(Pal)!.Count;
            Advance(owner);
            Assert.AreEqual(SessionBodyDecayOutcome.Postponed, owner.ProcessEvents(new World()).BodyDecays.Single().Outcome, what);
            Assert.AreEqual((false, held, 0, 1, Coins), (Destroyed(owner), owner.QueryHolderItems(Pal)!.Count, owner.QueryPlacedItems().Count, owner.QueryBodyDecays().Count, AllCoins(owner)), what);
        }
        // The home list is not attached yet: the next minute finds it.
        using var late = Dead(attached: false);
        Advance(late);
        Assert.AreEqual(SessionBodyDecayOutcome.Postponed, late.ProcessEvents(new World()).BodyDecays.Single().Outcome);
        Attach(late);
        Advance(late, 60_000);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, late.ProcessEvents(new World()).BodyDecays.Single().Outcome);
        CheckGone(late, "a minute on");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_remove_script_of_an_item_runs_and_one_that_destroys_it_leaves_nothing(bool destroys)
    {
        const int Script = 701;
        using var owner = Dead();
        var host = new NpcThrowScriptTests.Host(owner);
        host.Carried[Sword] = [SessionScriptPoint.RemoveItem];
        host.Programs[Script] = Program(C(ScrCatalogue.Action.ReturnRunDefault));
        // The host applies the destroy at the script's line.
        if (destroys) host.OnSlot = (item, _) => { if (!owner.IsItemDestroyed(item)) owner.DestroyObject(item); };
        Advance(owner);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, owner.ProcessEvents(new World(host)).BodyDecays.Single().Outcome);
        Assert.AreEqual((destroys ? 0 : 1, 1, destroys), (Places(owner, Sword), host.Asked.Count(line => line == $"slot {Sword} {SessionScriptPoint.RemoveItem}"), owner.IsItemDestroyed(Sword)));
        Assert.AreEqual((1, Coins), (Places(owner, Key), AllCoins(owner)));
    }

    // The guard holds on the home map too, where a seed item lies by its map change.
    [TestMethod]
    public void A_remove_script_that_destroys_an_item_of_a_body_at_home_leaves_nothing_and_the_save_loads()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, HomeSeed()).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, Target).Disposition);
        var host = new NpcThrowScriptTests.Host(owner) { OnSlot = (item, _) => { if (!owner.IsItemDestroyed(item)) owner.DestroyObject(item); } };
        Advance(owner);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, owner.ProcessEvents(new HomeWorld(host)).BodyDecays.Single().Outcome);
        Assert.IsTrue(owner.IsItemDestroyed(Sword));
        Assert.IsFalse(Lying(owner, Exterior).Any(lying => lying.Item.Entity == Sword) || owner.QueryJunkPiles().Any(pile => pile.Items.Any(entry => entry.Entity == Sword)) || owner.QueryItemDecays().Any(decay => decay.Entity == Sword));
        Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture()))).Dispose();
    }

    private sealed class HomeWorld(ISessionItemScriptHost host) : ISessionBodyWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => Plain;
        public CellCoord? BodyCell(SessionMapId map, string entity) => Spot;
        public ISessionItemScriptHost? ItemScriptHost => host;
    }

    [TestMethod]
    public void The_script_destroy_with_a_remove_script_keeps_the_units_of_a_stack_it_lays_on_another_map()
    {
        var seed = HomeSeed();
        var items = seed.Items.Where(item => item.Entity is Sword or Darts).Select(item => item with { Facts = item.Facts with { Invulnerable = true } }).ToArray();
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Attach(owner, new([new(Pal, SessionHolderKind.Npc, false, false, [], [Sword, Darts])], items));
        var host = new NpcThrowScriptTests.Host(owner);
        host.Carried[Sword] = [SessionScriptPoint.RemoveItem];
        owner.NpcWearerScripts = npc => npc == Pal ? new(host, Target, new int[SessionCritterIndexedWrites.StatCount]) : null;
        var result = owner.DestroyMapNpc(owner.Version, Cave, Pal, Spot, scripts: host, dropMap: Exterior);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Assert.AreEqual(Units, Lying(owner, Exterior).Single(lying => lying.Item.Entity == Darts).Item.Facts.Quantity);
        Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture()))).Dispose();
    }

    [TestMethod]
    public void With_no_made_number_left_for_the_coins_the_body_waits()
    {
        using var first = Dead();
        var text = GameSessionSnapshotCodec.Encode(first.Capture());
        var spent = System.Text.RegularExpressions.Regex.Replace(text, "\"lastDiscardedMade\":\\d+", "\"lastDiscardedMade\":2147483647");
        Assert.AreNotEqual(text, spent);
        using var owner = Restore(Decode(spent));
        Attach(owner);
        Advance(owner);
        Assert.AreEqual(SessionBodyDecayOutcome.Postponed, owner.ProcessEvents(new World()).BodyDecays.Single().Outcome);
        Assert.AreEqual((false, 0, Coins), (Destroyed(owner), owner.QueryPlacedItems().Count, AllCoins(owner)));
    }

    [TestMethod]
    public void A_damaged_record_of_a_key_on_the_ground_is_refused()
    {
        using var owner = Dead();
        Advance(owner);
        owner.ProcessEvents(new World());
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        const string Record = "{\"entity\":\"" + Key + "\",\"source\":\"pc\",\"origin\":80,\"map\":79,";
        Assert.IsTrue(text.Contains(Record));
        Assert.AreEqual(GameSessionFailure.None, GameSessionOwner.Restore(Decode(text), RestoreOptions()).Failure);
        Assert.AreEqual(SnapshotDecodeFailure.NotCanonical, GameSessionSnapshotCodec.TryDecode(text.Replace(Record, Record.Replace("\"origin\":80", "\"origin\":0"))).Failure, "no home map");
        void Refused(string changed) => Assert.AreNotEqual(GameSessionFailure.None, GameSessionOwner.Restore(Decode(changed), RestoreOptions()).Failure);
        Refused(text.Replace(Record, Record.Replace("\"source\":\"pc\",\"origin\":80", "\"source\":\"made\",\"origin\":0")));
        Refused(text.Replace(Record, Record.Replace("\"source\":\"pc\",\"origin\":80", "\"source\":\"created\",\"origin\":0")));
        Refused(text.Replace(Record, Record.Replace(Key, "kit:9")));
        var ring = text.Replace("\"type\":\"Key\"", "\"type\":\"KeyRing\"");
        Assert.AreNotEqual(text, ring);
        Refused(ring);
    }
}
