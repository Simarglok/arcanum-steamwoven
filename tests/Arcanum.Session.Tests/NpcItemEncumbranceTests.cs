using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GuardWorld = Arcanum.Session.Tests.NpcWieldItemScriptTests.World;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-COMBAT-5707 (0x466640, 0x467860, 0x4E9F70, 0x4EA520 → 0x45F820): an item that enters or leaves an NPC's list, or an effect that moves its strength, recalculates its encumbrance when the level changes.
/// The guard has strength 8 and carries 4000 (levels from 600, 1200, 1800, 2400, 3000 and 3600); weights are invented.
/// </summary>
[TestClass]
public sealed class NpcItemEncumbranceTests
{
    private const string Guard = "oid:guard", Other = "oid:other";
    private static readonly SessionMapId Home = new(80);
    private static readonly SessionEffectDefinition Slow = new(158, [new(EffectAttributeKind.Stat, (int)CharacterStat.Speed, EffectChangeOperator.Add, -2)]);
    private static readonly SessionEffectDefinition Weak = new(50, [new(EffectAttributeKind.Stat, (int)CharacterStat.Strength, EffectChangeOperator.Add, -2)]);

    private static SessionInsertVerdict Accept(SessionInventoryItem item) => SessionInsertVerdict.Accepted;

    private static SessionSeedItem Item(string entity, int weight, int? x = null) =>
        new(entity, InventoryStateTests.Facts(SessionItemType.Generic, 3800) with { Weight = weight }, x is { } at ? new CellCoord(at, 200) : null);

    private sealed class Bench : IDisposable
    {
        public GameSessionOwner Owner { get; }
        public GuardWorld World { get; } = new();
        public int Asked { get; private set; }

        public Bench(RuleMode rules = RuleMode.Steamwoven, SessionMapId? map = null, params string[] held)
        {
            Owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Rules = rules }).Owner!;
            var cells = InventoryStateTests.Facts(SessionItemType.Ammo, 3801, quantity: 100) with { Weight = 8, AmmoType = 0 };
            SessionSeedItem[] items = [Item("anvil", 1250, held.Contains("anvil") ? null : 101), Item("brick", 2000, held.Contains("brick") ? null : 102), Item("case", 1100, held.Contains("case") ? null : 106), Item("feather", 1, held.Contains("feather") ? null : 103), Item("load", 2399, held.Contains("load") ? null : 107),
                new("cells", cells, held.Contains("cells") ? null : new CellCoord(104, 200)), new("more-cells", cells with { Quantity = 400 }, new CellCoord(105, 200)), new("chest-load", Item("x", 1250).Facts, null)];
            Assert.AreEqual(GameSessionFailure.None, Owner.AttachMapInventory(map ?? Exterior, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], held),
                new(Other, SessionHolderKind.Npc, false, false, [], []), new("oid:chest", SessionHolderKind.Container, false, false, [], ["chest-load"])], items)).Failure);
            World.Stored[0] = 8;
            Owner.AttachEncumbranceEffect(Slow);
            Link(Owner);
        }

        public void Link(GameSessionOwner owner) => owner.NpcLoadFacts = npc => { Asked++; return npc == Guard ? new(World.Target, World.Stored) : null; };
        public int Entries => Owner.QueryNpcEffects(World.Target)!.Count(158);
        public long[] Timers => [.. Owner.QueryEvents().Where(e => e.Kind == SessionEventKinds.NpcEncumbrance).Select(e => e.DeadlineMs - e.Payload.Values[0])];
        public void Pick(string item) => Changed(Owner.PickUpItemByNpc(Owner.Version, Guard, item, Accept));
        public void Take(string item) => Changed(Owner.TakeItemFromNpc(Owner.Version, Guard, item, Accept));
        public void Give(string item) => Changed(Owner.GiveItemToNpc(Owner.Version, Guard, item, Accept));

        public void Changed(InventoryMutationResult result)
        {
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(result.Version, Owner.Version, "the recalculation is part of the move's revision");
        }

        public void Dispose() => Owner.Dispose();
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_companion_loaded_past_a_threshold_slows_and_unloaded_again_runs(RuleMode rules)
    {
        using var bench = new Bench(rules);
        bench.Changed(bench.Owner.PickUpItem(bench.Owner.Version, "anvil", Accept));
        bench.Changed(bench.Owner.PickUpItem(bench.Owner.Version, "brick", Accept));
        Assert.AreEqual((0, 0), (bench.Entries, bench.Asked), "the hero's own items ask nothing of an NPC");
        var before = bench.Owner.Version.Revision;
        bench.Give("anvil");
        Assert.AreEqual((2, before + 1), (bench.Entries, bench.Owner.Version.Revision), "1250 of 4000 is level 2, in the gift's one revision");
        Assert.AreEqual(0, bench.Timers.Length);
        bench.Give("brick");
        Assert.AreEqual(5, bench.Entries, "3250 is level 5");
        CollectionAssert.AreEqual(new long[] { 60_000 }, bench.Timers);
        bench.Take("brick");
        Assert.AreEqual(2, bench.Entries);
        bench.Take("anvil");
        Assert.AreEqual(0, bench.Entries);
    }

    // ARC-COMBAT-5726: the level the run decisions read: 60 % of 4000 is 2400.
    [TestMethod]
    [DataRow(1)]
    [DataRow(80)]
    public void The_run_level_changes_at_the_exact_weight_and_is_read_once_per_change(int map)
    {
        // On map 80 the guard's list lies on its home map, away from the hero's.
        var home = new SessionMapId(map);
        using var bench = new Bench(map: home, held: "load");
        var owner = bench.Owner;
        Assert.AreEqual((3, 0, 0), (owner.QueryNpcEncumbranceLevel(Guard), owner.QueryNpcEncumbranceLevel(Other), owner.QueryNpcEncumbranceLevel("oid:nobody")), "2399 of 4000; one without facts and one no seed lists");
        bench.Changed(owner.AddItemToNpc(owner.Version, Guard, new(SessionItemType.Generic, 5602, 5, 6), Accept));
        Assert.AreEqual(3, owner.QueryNpcEncumbranceLevel(Guard));
        if (home == Exterior) bench.Pick("feather"); else { bench.Changed(owner.AddItemToNpc(owner.Version, Guard, new(SessionItemType.Generic, 5603, 5, 6), Accept)); owner.AttachItemWeights(_ => new(1)); bench.Changed(owner.AddItemToNpc(owner.Version, Guard, new(SessionItemType.Generic, 5604, 5, 6), Accept)); }
        Assert.AreEqual(4, owner.QueryNpcEncumbranceLevel(Guard), "2400 of 4000");
        var (reads, asked) = (owner.NpcLevelReads, bench.Asked);
        for (var i = 0; i < 1000; i++) owner.QueryNpcEncumbranceLevel(Guard);
        Assert.AreEqual((reads, asked), (owner.NpcLevelReads, bench.Asked), "no read of the list or the host while nothing changed");
        bench.Changed(owner.RemoveItemFromNpc(owner.Version, Guard, "load"));
        Assert.AreEqual(0, owner.QueryNpcEncumbranceLevel(Guard));
        Assert.AreEqual(reads + 1, owner.NpcLevelReads);
    }

    [TestMethod]
    public void The_run_level_follows_the_strength_and_the_sector_when_magic_weighs()
    {
        using var bench = new Bench(held: "load");
        var owner = bench.Owner;
        var places = 0;
        owner.NpcSectorAptitude = _ => { places++; return 0; };
        Assert.AreEqual(3, owner.QueryNpcEncumbranceLevel(Guard));
        places = 0;
        Assert.AreEqual(3, owner.QueryNpcEncumbranceLevel(Guard));
        Assert.AreEqual(0, places, "a list without magic weight asks no sector");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, bench.World.Target, Weak, EffectCause.Spell).Disposition);
        Assert.AreEqual(5, owner.QueryNpcEncumbranceLevel(Guard), "2399 of 3000");
        var reads = owner.NpcLevelReads;
        owner.NpcEffectRules = null;
        owner.QueryNpcEncumbranceLevel(Guard);
        owner.AttachItemWeights(null);
        owner.QueryNpcEncumbranceLevel(Guard);
        Assert.AreEqual(reads + 2, owner.NpcLevelReads, "other effect rules or item weights: read again");
        owner.NpcLoadFacts = null;
        Assert.AreEqual(0, owner.QueryNpcEncumbranceLevel(Guard), "no host, no level");
    }

    [TestMethod]
    public void A_move_within_a_level_writes_nothing_and_a_weightless_one_asks_nothing()
    {
        using var bench = new Bench(held: "anvil");
        bench.Pick("feather");
        Assert.AreEqual((0, 1), (bench.Entries, bench.Asked), "the original compares the levels, not the entries: a list loaded before this rule waits for a change of level");
        bench.Changed(bench.Owner.AddItemToNpc(bench.Owner.Version, Guard, new(SessionItemType.Generic, 5602, 5, 6), Accept));
        Assert.AreEqual(1, bench.Asked, "an item that weighs nothing");
        bench.Pick("brick");
        Assert.AreEqual(5, bench.Entries, "the next change of level gives every entry that is due");
    }

    [TestMethod]
    public void A_hand_over_a_deletion_and_a_drop_recalculate_the_giver()
    {
        using var bench = new Bench(held: ["anvil", "feather"]);
        bench.Pick("brick");
        Assert.AreEqual(5, bench.Entries);
        bench.Changed(bench.Owner.HandItemBetweenNpcs(bench.Owner.Version, Guard, Other, "brick", Accept));
        Assert.AreEqual(2, bench.Entries);
        bench.Changed(bench.Owner.RemoveItemFromNpc(bench.Owner.Version, Guard, "anvil"));
        Assert.AreEqual(0, bench.Entries);

        // ARC-MAGIC-5723: a thrown item leaves the list at the throw, whatever brought it there.
        using var throwing = new Bench(held: "anvil");
        throwing.Pick("brick");
        foreach (var (item, level) in new[] { ("brick", 2), ("anvil", 0) })
        {
            var thrown = throwing.Owner.ThrowByNpc(throwing.Owner.Version, new(NpcThrowStateTests.Combat(Guard, armed: false), item, 15, new CellCoord(90, 200), new CellCoord(95, 200)));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, level), (thrown.Disposition, thrown.Failure, throwing.Entries), item);
        }

        using var dropping = new Bench(held: "anvil");
        dropping.Pick("brick");
        var drop = new MapChangeEdit(Exterior, MapChangeKey.ForEntity("anvil", GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new CellCoord(5, 5)));
        Assert.AreEqual(GameSessionDisposition.Changed, dropping.Owner.ApplyChanges(dropping.Owner.Version, null, [drop]).Disposition);
        Assert.AreEqual(3, dropping.Entries, "a critical's drop takes the item out of the list: 2000 is level 3");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, 0)]
    [DataRow(RuleMode.Steamwoven, 1)]
    public void Units_that_join_a_held_stack_recalculate_in_steamwoven_only(RuleMode rules, int entries)
    {
        // 100 units weigh 200; 400 more make 1000, level 1.
        using var bench = new Bench(rules, held: "cells");
        bench.Pick("more-cells");
        Assert.AreEqual(500, bench.Owner.QueryAmmo("cells")!.Value.Units);
        Assert.AreEqual(entries, bench.Entries);
    }

    [TestMethod]
    public void A_grown_stack_that_is_destroyed_leaves_with_its_units()
    {
        // The map data's stack of 100 units grew to 500 (1000, level 1); its record goes with the deletion.
        using var bench = new Bench(held: "cells");
        bench.Pick("more-cells");
        Assert.AreEqual(1, bench.Entries);
        bench.Changed(bench.Owner.RemoveItemFromNpc(bench.Owner.Version, Guard, "cells"));
        Assert.AreEqual(0, bench.Entries);
    }

    [TestMethod]
    public void A_companion_whose_list_is_its_home_maps_is_recalculated_too()
    {
        using var bench = new Bench(map: Home);
        Assert.AreEqual(GameSessionDisposition.Changed, bench.Owner.ForceJoinParty(bench.Owner.Version, Guard).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, bench.Owner.AttachMapInventory(Exterior, new([], [Item("rock", 3250, 101)])).Disposition);
        bench.Pick("rock");
        Assert.AreEqual(5, bench.Entries);
        Assert.AreEqual(Exterior.RuntimeMap, bench.Owner.QueryEvents().Single(e => e.Kind == SessionEventKinds.NpcEncumbrance).Payload.Entities[0].Map);
    }

    [TestMethod]
    public void An_effect_that_moves_the_strength_recalculates_and_its_end_does_again()
    {
        // 3250 is level 5 of the 4000 that strength 8 carries.
        using var bench = new Bench(held: "anvil");
        bench.Changed(bench.Owner.PickUpItemByNpc(bench.Owner.Version, Guard, "brick", Accept));
        Assert.AreEqual(5, bench.Entries);
        var before = bench.Owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, bench.Owner.AddNpcEffect(bench.Owner.Version, bench.World.Target, Weak, EffectCause.Spell).Disposition);
        Assert.AreEqual((8, before + 1), (bench.Entries, bench.Owner.Version.Revision), "3250 of 3000 is level 6, eight entries");
        Assert.AreEqual(GameSessionDisposition.Changed, bench.Owner.RemoveNpcEffect(bench.Owner.Version, bench.World.Target, 50).Disposition);
        Assert.AreEqual(5, bench.Entries);
        var asked = bench.Asked;
        bench.Owner.AddNpcEffect(bench.Owner.Version, bench.World.Target, Slow with { Number = 51 }, EffectCause.Spell);
        Assert.AreEqual(asked, bench.Asked, "an effect that leaves the strength alone asks nothing");
    }

    [TestMethod]
    public void An_item_then_an_effect_on_the_strength_in_one_revision_are_compared_one_after_the_other()
    {
        // 1100 is level 1 of 4000, 1250 level 2; both are level 2 of the 3000 that strength 6 carries. A restock's clear changes a list and its wield-off scripts the effects in one revision like this.
        using var bench = new Bench(held: "case");
        bench.Changed(bench.Owner.PickUpItemByNpc(bench.Owner.Version, Guard, "feather", Accept));
        bench.Owner.AddNpcEffect(bench.Owner.Version, bench.World.Target, Slow, EffectCause.Item);
        bench.Owner.CreateMadeItem(new("made:900", new(SessionItemType.Generic, 5602, 5, 6), SessionCreatePlace.NpcList, new(150, 0, 0), Holder: Guard));
        Assert.AreEqual(1, bench.Entries, "no revision yet");
        Assert.AreEqual(GameSessionDisposition.Changed, bench.Owner.AddNpcEffect(bench.Owner.Version, bench.World.Target, Weak, EffectCause.Spell).Disposition);
        Assert.AreEqual(2, bench.Entries);
    }

    [TestMethod]
    public void A_load_recalculates_nothing_and_the_next_change_of_level_does()
    {
        using var bench = new Bench(held: "anvil");
        var text = GameSessionSnapshotCodec.Encode(bench.Owner.Capture());
        using var restored = Restore(Decode(text), RestoreOptions());
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
        Assert.AreEqual(0, restored.QueryNpcEffects(bench.World.Target)!.Count(158));
        bench.Link(restored);
        restored.AttachEncumbranceEffect(Slow);
        Assert.AreEqual(GameSessionDisposition.Changed, restored.AttachMapInventory(Exterior, new([new(Guard, SessionHolderKind.Npc, false, false, [], ["anvil"])],
            [Item("anvil", 1250), Item("brick", 2000, 102)])).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, restored.PickUpItemByNpc(restored.Version, Guard, "brick", Accept).Disposition);
        Assert.AreEqual(5, restored.QueryNpcEffects(bench.World.Target)!.Count(158));
    }

    [TestMethod]
    public void Without_the_hosts_facts_or_the_rule_the_move_stands_alone()
    {
        using var bench = new Bench();
        bench.Owner.NpcLoadFacts = null;
        bench.Pick("anvil");
        Assert.AreEqual(0, bench.Entries);
        bench.Link(bench.Owner);
        bench.Owner.AttachEncumbranceEffect(null);
        bench.Pick("brick");
        Assert.AreEqual((0, 0), (bench.Entries, bench.Timers.Length));
    }

    // ARC-COMBAT-5726: a summoned critter is a holder of the map's seed from its creation (0x45F790 exempts none).
    [TestMethod]
    public void A_summoned_critter_has_a_run_level()
    {
        using var bench = new Bench();
        var owner = bench.Owner;
        var critter = owner.CreateObject(owner.Version, SessionCreatedKind.Critter, 17087, Exterior, new CellCoord(110, 200)).Object!.Entity;
        owner.NpcLoadFacts = npc => npc == critter ? new(SessionLifeTarget.Critter(critter, bench.World.Target.Facts!, bench.World.Target.Loaded), bench.World.Stored) : null;
        Assert.AreEqual(0, owner.QueryNpcEncumbranceLevel(critter));
        bench.Changed(owner.PickUpItemByNpc(owner.Version, critter, "load", Accept));
        Assert.AreEqual(3, owner.QueryNpcEncumbranceLevel(critter));
        bench.Changed(owner.PickUpItemByNpc(owner.Version, critter, "feather", Accept));
        Assert.AreEqual(4, owner.QueryNpcEncumbranceLevel(critter));
    }
}
