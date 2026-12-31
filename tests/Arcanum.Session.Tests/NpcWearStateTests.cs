using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-WORLD-103: an NPC wields its best items at the end of its regeneration (0x463E20 → 0x4654F0, ledger RK15), and the session keeps
// what it wears (schema 57). A synthetic seed: the guard (a pile of 10 coins, a worn club, a persistent worn ring, a persistent spare
// helmet in its pack) and its chest; the set creates a sword and a coat. Entities and numbers are invented.
[TestClass]
public sealed class NpcWearStateTests
{
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Sword = new(SessionItemType.Weapon, 4021, 2003, 32003);
    private static readonly SessionItemKind Coat = new(SessionItemType.Armor, 4030, 2010, 32010);
    private static readonly SessionItemKind Bow = new(SessionItemType.Weapon, 4040, 2020, 32020);
    private const int GuardSource = 5, ChestSource = 7;

    private static EquipmentItem Weapon(int min, int max, CombatSkill skill = CombatSkill.Melee) => new()
    {
        Kind = EquipmentItemKind.Weapon,
        Weapon = new EquipmentWeapon { Skill = skill, Damage = DamageRanges.None with { Normal = new(min, max) } },
    };

    private static EquipmentItem Armour(ArmorCoverage coverage) => new()
    {
        Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = coverage, Sizes = ArmorSizes.Medium, AcAdjustment = 5 },
    };

    private class World : ISessionRestockWorld
    {
        public Dictionary<string, RestockHolder> Facts { get; } = new()
        {
            ["guard"] = new(RestockHolderKind.Npc, GuardSource, false, false, 0, false),
            ["chest"] = new(RestockHolderKind.Container, ChestSource, false, false, 0x1, false),
        };
        public HashSet<string> Kept { get; } = ["ring", "helmet"];
        public Dictionary<int, SessionRestockSet> Sets { get; } = new()
        {
            [GuardSource] = new(SessionRestockSetStatus.Read, new(25, 25, [new(100, 1), new(100, 2)])),
            [ChestSource] = new(SessionRestockSetStatus.Read, new(40, 40, [new(100, 1)])),
        };
        // The wear facts by kind (a made item) or entity (a seed item); a missing one is worn nowhere.
        public Dictionary<string, SessionWearableItem?> Wear { get; } = new()
        {
            ["club"] = new(new(SessionItemType.Weapon, 1000 + 2001, 2001, 32001), [], false, Weapon(1, 4)) { Worth = 5 },
            ["ring"] = new(new(SessionItemType.Armor, 1000 + 2805, 2805, 32805), [], false, Armour(ArmorCoverage.Ring)) { Worth = 40 },
            ["helmet"] = new(new(SessionItemType.Armor, 1000 + 2806, 2806, 32806), [], false, Armour(ArmorCoverage.Helmet)) { Worth = 30 },
            [Sword.Prototype.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new(Sword, [], false, Weapon(10, 30)) { Worth = 100 },
            [Coat.Prototype.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new(Coat, [], false, Armour(ArmorCoverage.Torso)) { Worth = 60 },
            [Bow.Prototype.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new(Bow, [], false, Weapon(50, 90, CombatSkill.Bow)) { Worth = 300 },
        };
        public bool Wields { get; set; } = true;
        public int Lookups { get; private set; }
        public Func<EquipmentSlot, SessionWearableItem, bool> ArtCheck { get; set; } = (_, _) => true;
        /// <summary>The slots worn at each art question (ARC-RENDER-5131).</summary>
        public List<(EquipmentSlot Slot, string Worn)> WornAsked { get; } = [];
        public SessionInsertCheck Insert { get; set; } = _ => SessionInsertVerdict.Accepted;

        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => Facts.TryGetValue(entity, out var facts) ? facts : null;
        public string? RestockMerchant(SessionMapId map, string container) => "guard";
        public bool Persistent(SessionMapId map, string item) => Kept.Contains(item);
        public SessionRestockSet RestockSet(int source) => Sets[source];
        public SessionRestockItem? RestockItem(int basicPrototype) => basicPrototype switch { 1 => new(Sword), 2 => new(Coat), 3 => new(Bow), _ => null };
        public SessionItemKind RestockPileKind => GoldPile;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => Insert;
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) => !Wields ? null
            : new(new EquipmentWearer(), new EquipmentChooser { MeleeLevel = 10, BowLevel = 10, IsPc = true }, item =>
            {
                Lookups++;
                var key = SessionMadeItem.Number(item.Entity) is null ? item.Entity : item.Facts.Kind.Prototype.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Wear.GetValueOrDefault(key);
            }, (slot, item, worn) => { WornAsked.Add((slot, string.Join(",", worn.Keys))); return ArtCheck(slot, item); });
    }

    // ARC-MAGIC-1684: a world that also gives the item script context of the guard's wield.
    private sealed class ScriptedWorld : World, ISessionRestockWorld
    {
        public NpcWieldItemScriptTests.Host Scripts { get; } = new();
        public SessionLifeTarget Target { get; } = SessionCritterCombat.From("guard", AttackStateTests.Npc()).Combat!.Target;
        public SessionNpcWieldScripts? NpcWieldScripts(SessionMapId map, string npc) => new(Scripts, Target, AttackStateTests.Stats());
    }

    private static SessionMapInventorySeed Seed() => new(
        [
            new("guard", SessionHolderKind.Npc, false, true, [], ["purse", "club", "ring", "helmet"]),
            new("chest", SessionHolderKind.Container, false, false, [], ["gold-a"]),
        ],
        [
            new("purse", Facts(SessionItemType.Gold, 3200, quantity: 10), null),
            new("club", Facts(SessionItemType.Weapon, 2001, location: 1004), null),
            new("ring", Facts(SessionItemType.Armor, 2805, location: 1001), null),
            new("helmet", Facts(SessionItemType.Armor, 2806, location: 3), null),
            new("gold-a", Facts(SessionItemType.Gold, 3200, quantity: 30), null),
        ]);

    private static GameSessionOwner Owner(GameSessionLimits? limits = null)
    {
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        return owner;
    }

    private static SessionRestockFiring Fire(GameSessionOwner owner, ISessionEventWorld world, string holder = "guard")
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ScheduleRestock(owner.Version, holder, hasSource: true).Disposition);
        Assert.AreEqual(ClockMutationDisposition.Changed,
            owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, RestockRules.MaxDelayMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        return owner.ProcessEvents(world).Restocks.Single();
    }

    private static (EquipmentSlot, string)[] Worn(GameSessionOwner owner, string npc = "guard") =>
        owner.QueryNpcWorn(npc)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray();

    // The inventory locations the session's list shows, in list order.
    private static (string, int)[] Locations(GameSessionOwner owner, string holder = "guard") =>
        owner.QueryMapInventory(Exterior)!.Holders.Single(h => h.Entity == holder).Items.Select(item => (item.Entity, item.Facts.InventoryLocation)).ToArray();

    // ARC-RENDER-5123 (ledger BA11, BA12): the host's art test refuses a body armour the NPC's art cannot hold.
    [TestMethod]
    public void A_body_armour_the_art_refuses_is_not_worn_by_the_regeneration()
    {
        using var owner = Owner();
        var world = new World { ArtCheck = (slot, _) => slot != EquipmentSlot.Armor };
        var done = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(GameSessionFailure.None, done.Wield!.Failure);
        Assert.IsFalse(Worn(owner).Any(worn => worn.Item1 == EquipmentSlot.Armor), "the refused coat stays in the pack");
        Assert.IsTrue(Worn(owner).Contains((EquipmentSlot.Weapon, "made:2")), "other slots are not touched");
    }

    [TestMethod]
    public void The_art_check_reads_what_the_npc_wears_at_that_moment_of_the_wield()
    {
        using var owner = Owner();
        var world = new World();
        Fire(owner, world);
        StringAssert.Contains(world.WornAsked.First(asked => asked.Slot == EquipmentSlot.Armor).Worn, nameof(EquipmentSlot.Weapon), "ARC-RENDER-5131: the weapon chosen before is held when the coat is asked");
    }

    [TestMethod]
    public void A_worn_body_armour_the_art_now_refuses_is_taken_off_into_the_pack()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var seed = new SessionMapInventorySeed(
            [new("guard", SessionHolderKind.Npc, false, true, [], ["mail"]), new("chest", SessionHolderKind.Container, false, false, [], [])],
            [new("mail", Facts(SessionItemType.Armor, 2807, location: 1006), null)]);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed).Failure);
        var world = new World { ArtCheck = (slot, _) => slot != EquipmentSlot.Armor };
        world.Kept.Add("mail");
        world.Wear["mail"] = new(new(SessionItemType.Armor, 1000 + 2807, 2807, 32807), [], false, Armour(ArmorCoverage.Torso)) { Worth = 500 };
        Fire(owner, world);
        Assert.IsFalse(Worn(owner).Any(worn => worn.Item1 == EquipmentSlot.Armor), "the failing armour is off, nothing replaces it");
        Assert.IsTrue(Locations(owner).Any(pair => pair.Item1 == "mail" && pair.Item2 != 1006));
    }

    [TestMethod]
    public void A_worn_body_armour_the_art_refuses_stays_when_the_pack_has_no_room()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var seed = new SessionMapInventorySeed(
            [new("guard", SessionHolderKind.Npc, false, true, [], ["mail"]), new("chest", SessionHolderKind.Container, false, false, [], [])],
            [new("mail", Facts(SessionItemType.Armor, 2807, location: 1006), null)]);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed).Failure);
        var world = new World { ArtCheck = (slot, _) => slot != EquipmentSlot.Armor, Insert = _ => SessionInsertVerdict.NoRoom };
        world.Kept.Add("mail");
        world.Wear["mail"] = new(new(SessionItemType.Armor, 1000 + 2807, 2807, 32807), [], false, Armour(ArmorCoverage.Torso)) { Worth = 500 };
        Fire(owner, world);
        Assert.IsTrue(Locations(owner).Any(pair => pair.Item1 == "mail" && pair.Item2 == 1006), "BA12: no room, the item stays");
    }

    [TestMethod]
    public void A_regenerated_npc_wields_its_best_items_in_the_same_revision()
    {
        using var owner = Owner();
        var world = new World();
        Assert.IsNull(owner.QueryNpcWorn("guard"), "an NPC the session never dressed wears what its map data says");
        CollectionAssert.AreEqual(new[] { ("purse", 0), ("club", 1004), ("ring", 1001), ("helmet", 3) }, Locations(owner));
        var done = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(SessionRestockOutcome.Regenerated, done.Outcome);
        CollectionAssert.AreEqual(new[] { "made:2", "made:3" }, done.Created.ToArray(), "a sword and a coat after the pile made:1");
        Assert.AreEqual(GameSessionFailure.None, done.Wield!.Failure);
        // The persistent ring keeps its slot as the worth to beat; the persistent helmet goes on; the new sword and coat go on.
        CollectionAssert.AreEqual(new[]
        {
            new SessionEquipBestStep(EquipmentSlot.Helmet, null, "helmet", EquipmentRefusal.None, null),
            new SessionEquipBestStep(EquipmentSlot.Weapon, null, "made:2", EquipmentRefusal.None, null),
            new SessionEquipBestStep(EquipmentSlot.Armor, null, "made:3", EquipmentRefusal.None, null),
        }, done.Wield.Steps.ToArray());
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helmet"), (EquipmentSlot.Ring1, "ring"), (EquipmentSlot.Weapon, "made:2"), (EquipmentSlot.Armor, "made:3") },
            Worn(owner));
        CollectionAssert.AreEqual(new[] { ("ring", 1001), ("helmet", 1000), ("made:1", -1), ("made:2", 1004), ("made:3", 1006) }, Locations(owner));
        Assert.AreEqual(5, world.Lookups, "every item of the list once, the pile included");
        // A worn item stays: the crafter's deletion refuses it as for the map data's worn items.
        Assert.AreEqual(GameSessionFailure.WornItemUnsupported, owner.RemoveItemFromNpc(owner.Version, "guard", "made:2").Failure);
        Assert.AreEqual(GameSessionFailure.WornItemUnsupported, owner.RemoveItemFromNpc(owner.Version, "guard", "helmet").Failure);
        // Off screen the chest regenerates through its merchant: the guard first, dressed again at the end of its own regeneration, then
        // the chest without a wield (RK15: an NPC only).
        var both = Fire(owner, world, "chest").Regenerations;
        CollectionAssert.AreEqual(new[] { "guard", "chest" }, both.Select(r => r.Holder).ToArray());
        Assert.AreEqual((GameSessionFailure.None, (SessionNpcWield?)null), (both[0].Wield!.Failure, both[1].Wield));
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helmet"), (EquipmentSlot.Ring1, "ring"), (EquipmentSlot.Weapon, "made:5"), (EquipmentSlot.Armor, "made:6") },
            Worn(owner));
    }

    [TestMethod]
    public void A_regenerated_npcs_wield_runs_the_move_scripts_of_its_items_in_the_same_revision()
    {
        // ARC-MAGIC-1684 (IE4): the persistent helmet has a wield on script that adds a charm to the guard; the regeneration's wield puts it on and runs it, and the guard's effect list changes with the one revision.
        using var owner = Owner();
        var world = new ScriptedWorld();
        var plain = world.Wear["helmet"]!;
        world.Wear["helmet"] = plain with { ScriptPoints = [SessionScriptPoint.WieldOn] };
        world.Scripts.Slots[("helmet", SessionScriptPoint.WieldOn)] = NpcWieldItemScriptTests.Mark;
        var done = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(GameSessionFailure.None, done.Wield!.Failure);
        CollectionAssert.Contains(Worn(owner), (EquipmentSlot.Helmet, "helmet"), "the scripted helmet goes on");
        Assert.AreEqual(new SessionItemScriptSlot("helmet", SessionScriptPoint.WieldOn, NpcWieldItemScriptTests.Mark, 0, 7), owner.QueryItemScriptSlots().Single());

        // The same regeneration without the script context leaves the scripted helmet in the pack, as before.
        using var bare = Owner();
        var plainWorld = new World();
        plainWorld.Wear["helmet"] = plain with { ScriptPoints = [SessionScriptPoint.WieldOn] };
        var without = Fire(bare, plainWorld).Regenerations.Single();
        Assert.AreEqual(GameSessionFailure.None, without.Wield!.Failure);
        Assert.IsFalse(Worn(bare).Any(worn => worn.Item2 == "helmet"));
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, without.Wield.Steps.Single(step => step.Unsupported == "helmet").Failure);
    }

    [TestMethod]
    public void A_second_regeneration_dresses_the_npc_again_and_its_cleared_items_leave_the_record()
    {
        using var owner = Owner();
        var world = new World();
        Fire(owner, world);
        world.Sets[GuardSource] = new(SessionRestockSetStatus.Read, new(0, 0, [new(100, 3)]));
        var again = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(GameSessionFailure.None, again.Wield!.Failure);
        // The coat left with the clear, so the armour slot is empty; the bow wins the weapon slot.
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helmet"), (EquipmentSlot.Ring1, "ring"), (EquipmentSlot.Weapon, "made:4") }, Worn(owner));
        Assert.AreEqual(3, owner.Capture().Inventory.LastDiscardedMade, "the sword, coat and pile were discarded");
        // ARC-RENDER-4176: the first dressing changed the body-armour slot; the slot is bare again, and the hooks' body art (not the map art) stands for it.
        Assert.IsNull(owner.QueryNpcBodyArmorChange("guard")!.Item);
        CollectionAssert.AreEqual(new[] { ("ring", 1001), ("helmet", 1000), ("made:4", 1004) }, Locations(owner));

        // An unreachable set clears and generates nothing, and the NPC still wields what stayed (the call follows the lines, RK15).
        world.Sets[GuardSource] = new(SessionRestockSetStatus.Unreachable, null);
        var cleared = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual((SessionRestockOutcome.Cleared, GameSessionFailure.None), (cleared.Outcome, cleared.Wield!.Failure));
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helmet"), (EquipmentSlot.Ring1, "ring") }, Worn(owner));
    }

    // ARC-RENDER-4176: a wield that puts nothing in the body-armour slot runs no hook for it: the NPC is dressed (a record) but not noted.
    [TestMethod]
    public void A_wield_that_leaves_the_body_armour_slot_alone_notes_no_body_art()
    {
        using var owner = Owner();
        var world = new World();
        world.Sets[GuardSource] = new(SessionRestockSetStatus.Read, new(0, 0, [new(100, 3)]));
        Assert.AreEqual(GameSessionFailure.None, Fire(owner, world).Regenerations.Single().Wield!.Failure);
        Assert.IsTrue(Worn(owner).Any(worn => worn.Item1 == EquipmentSlot.Weapon), "the bow is wielded");
        Assert.AreEqual(0, owner.Capture().Inventory.NpcBodyArt.Count);
        Assert.IsNull(owner.QueryNpcBodyArmorChange("guard"), "the map art stands");
    }

    [TestMethod]
    public void The_heros_take_and_the_crafters_components_see_the_worn_view()
    {
        using var owner = Owner();
        var world = new World();
        // The persistent club stays through the clear; a worn weapon is no bar to beat (WB1), so the better sword replaces it and it goes to the pack.
        world.Kept.Add("club");
        var done = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(GameSessionFailure.None, done.Wield!.Failure);
        Assert.AreEqual((EquipmentSlot.Weapon, "made:2"), Worn(owner).Single(worn => worn.Item1 == EquipmentSlot.Weapon));
        CollectionAssert.Contains(Locations(owner), ("club", -1));
        Assert.AreEqual(GameSessionFailure.WornItemUnsupported,
            owner.TakeItemFromNpc(owner.Version, "guard", "made:2", _ => SessionInsertVerdict.Accepted).Failure, "a wielded made item is worn");
        Assert.AreEqual(GameSessionDisposition.Changed,
            owner.TakeItemFromNpc(owner.Version, "guard", "club", _ => SessionInsertVerdict.Accepted).Disposition, "the map data's worn club is in the pack now");
        Assert.IsFalse(Locations(owner).Any(item => item.Item1 == "club"));
        // Back in the NPC's list later it is not worn (its record entry left with it).
        Assert.IsFalse(owner.QueryNpcWorn("guard")!.Worn.Any(worn => worn.Item == "club"));
    }

    [TestMethod]
    public void Without_the_hosts_wield_facts_the_npc_keeps_what_the_clear_left_it()
    {
        using var owner = Owner();
        var world = new World { Wields = false };
        var done = Fire(owner, world).Regenerations.Single();
        Assert.AreEqual(SessionRestockOutcome.Regenerated, done.Outcome);
        Assert.AreEqual(GameSessionFailure.EquipmentUnavailable, done.Wield!.Failure);
        Assert.IsNull(owner.QueryNpcWorn("guard"));
        CollectionAssert.AreEqual(new[] { ("ring", 1001), ("helmet", 3), ("made:1", -1), ("made:2", 1), ("made:3", 2) }, Locations(owner));
        // ARC-AI-1698: the restock's created items (the gold pile apart) took the first free places of the grid at their insert.
    }

    [TestMethod]
    public void Facts_the_session_cannot_trust_leave_the_npc_undressed()
    {
        void Refused(Action<World> change, GameSessionFailure failure)
        {
            using var owner = Owner();
            var world = new World();
            change(world);
            var done = Fire(owner, world).Regenerations.Single();
            Assert.AreEqual((SessionRestockOutcome.Regenerated, failure), (done.Outcome, done.Wield!.Failure));
            Assert.AreEqual(0, done.Wield.Steps.Count);
            Assert.IsNull(owner.QueryNpcWorn("guard"));
        }
        Refused(world => world.Wear["ring"] = null, GameSessionFailure.InventoryMismatch);
        Refused(world => world.Wear["ring"] = world.Wear["ring"]! with { Kind = Coat }, GameSessionFailure.InventoryMismatch);
        Refused(world => world.Wear["ring"] = world.Wear["ring"]! with { Item = Armour(ArmorCoverage.Torso) }, GameSessionFailure.InventoryMismatch);
        Refused(world => world.Wear["helmet"] = world.Wear["helmet"]! with { Weight = -1 }, GameSessionFailure.InvalidItem);
    }

    [TestMethod]
    public void A_choice_with_a_move_script_is_not_wielded_and_a_refused_take_off_keeps_the_item()
    {
        using var owner = Owner();
        var world = new World();
        world.Wear[Sword.Prototype.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new(Sword, [SessionScriptPoint.WieldOn], false, Weapon(10, 30)) { Worth = 100 };
        var done = Fire(owner, world).Regenerations.Single();
        var weapon = done.Wield!.Steps.Single(step => step.Slot == EquipmentSlot.Weapon);
        Assert.AreEqual(("made:2", GameSessionFailure.ItemScriptUnsupported, (string?)null), (weapon.Unsupported, weapon.Failure, weapon.Wielded));
        Assert.IsFalse(Worn(owner).Any(worn => worn.Item1 == EquipmentSlot.Weapon));
    }

    [TestMethod]
    public void The_record_is_saved_and_a_damaged_one_is_refused()
    {
        using var owner = Owner();
        Fire(owner, new World());
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        const string Saved = "\"npcWorn\":[{\"npc\":\"guard\",\"worn\":[{\"slot\":1000,\"item\":\"helmet\"},{\"slot\":1001,\"item\":\"ring\"}," +
            "{\"slot\":1004,\"item\":\"made:2\"},{\"slot\":1006,\"item\":\"made:3\"}]}]";
        StringAssert.Contains(text, ",\"generated\":[]," + Saved + ",\"itemFields\":[],\"holderSlots\":[],\"lastDrops\":[],\"npcBodyArt\":[\"guard\"],\"npcWornLight\":[],\"keyRings\":[]},\"objects\":{\"junkPiles\":[],\"bloodPools\":[],\"lastJunkNumber\":0,\"lastPoolNumber\":0,\"state\":[],\"links\":[],\"created\":[],\"lastCreatedNumber\":0}");
        StringAssert.Contains(text, "\"schemaVersion\":117");
        using (var restored = Restore(Decode(text)))
        {
            Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
            Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
            CollectionAssert.AreEqual(Worn(owner), Worn(restored));
            CollectionAssert.AreEqual(Locations(owner), Locations(restored));
        }
        // ARC-RENDER-4176: the dressing changed the guard's body-armour slot, so its body art is the hooks' result; the mark is saved and restored.
        CollectionAssert.AreEqual(new[] { "guard" }, owner.Capture().Inventory.NpcBodyArt.ToArray());
        using (var restored = Restore(Decode(text))) CollectionAssert.AreEqual(new[] { "guard" }, restored.Capture().Inventory.NpcBodyArt.ToArray());
        // A save of schema 109 holds no mark (the map art stood): it loads with none and writes the field.
        var older = text.BeforeKeyRings().Replace("\"schemaVersion\":116", "\"schemaVersion\":109", StringComparison.Ordinal).Replace(",\"npcBodyArt\":[\"guard\"]", "", StringComparison.Ordinal).Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal).Replace(",\"itemStolen\":false", "", StringComparison.Ordinal).Replace(NoSpellCollege + NoHeroOffset, "", StringComparison.Ordinal);
        Assert.AreEqual(0, Decode(older).Inventory.NpcBodyArt.Count);
        Assert.AreEqual(text.Replace(",\"npcBodyArt\":[\"guard\"]", ",\"npcBodyArt\":[]", StringComparison.Ordinal).Replace(NoSpellCollege, ",\"spellCollege\":0", StringComparison.Ordinal), GameSessionSnapshotCodec.Encode(Decode(older)));
        // A mark of an NPC the session holds no worn record for is no save of this session: refused.
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(Decode(text.Replace("[\"guard\"],", "[\"chest\"],", StringComparison.Ordinal)), RestoreOptions()).Failure);
        // Marks repeated or naming no holder are refused.
        Assert.AreEqual(SnapshotDecodeFailure.NotCanonical, GameSessionSnapshotCodec.TryDecode(text.Replace("[\"guard\"]", "[\"guard\",\"guard\"]", StringComparison.Ordinal)).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(Decode(text.Replace("[\"guard\"],", "[\"made:7\"],", StringComparison.Ordinal)), RestoreOptions()).Failure);
        // Slots out of order or outside 1000..1008, an item worn twice, an NPC that is no map object, NPCs out of order.
        foreach (var (damaged, decodes) in new[]
        {
            (text.Replace("{\"slot\":1000,\"item\":\"helmet\"},{\"slot\":1001,\"item\":\"ring\"}", "{\"slot\":1001,\"item\":\"ring\"},{\"slot\":1000,\"item\":\"helmet\"}"), false),
            (text.Replace("{\"slot\":1000,\"item\":\"helmet\"}", "{\"slot\":999,\"item\":\"helmet\"}"), false),
            (text.Replace("\"item\":\"helmet\"", "\"item\":\"ring\""), true),
            (text.Replace("\"npc\":\"guard\"", "\"npc\":\"made:9\""), true),
            (text.Replace("\"npcWorn\":[{", "\"npcWorn\":[{\"npc\":\"zed\",\"worn\":[]},{"), false),
        })
        {
            Assert.AreNotEqual(text, damaged);
            var decoded = GameSessionSnapshotCodec.TryDecode(damaged);
            Assert.AreEqual(decodes, decoded.Snapshot is not null, damaged);
            if (decodes) Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(decoded.Snapshot!, RestoreOptions()).Failure);
        }
    }
}
