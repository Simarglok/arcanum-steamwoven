using Arcanum.Data.Combat;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

// ARC-MAGIC-040 (MA-8, ledger TR1–TR6; 0x452AD0, 0x452B00 and 0x452CD0 read for this slice): the Trait component of art type of Polymorph and the body spells. The cast host keeps the monster body the spell chose in
// the session and tells the host what the original does around it (the unwield of every slot, the elemental flags, the restore's best items). Entities and values are invented.
[TestClass]
public sealed class SessionSpellCasterTraitTests
{
    private const string Npc = "oid:shape", Stranger = "oid:stranger";
    private const string Hero = SessionSpellCaster.Hero;
    private static readonly SpellLocation HeroTile = new(5, 5), NpcTile = new(6, 5);

    private sealed class Map(GameSessionOwner owner, SpellCastCritter critter, string npc = Npc) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id switch
        {
            Hero => new(id, SpellTargetObject.Pc, HeroTile, HitPoints: owner.QueryHeroLife()!.Status.HitPoints),
            _ when id == npc => new(id, SpellTargetObject.Npc, NpcTile, HitPoints: 5),
            Stranger => new(id, SpellTargetObject.Scenery, NpcTile, HitPoints: 5),
            _ => null,
        };
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => entity == npc ? critter : null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static SessionSpellRecord Spell(int field, int value, int palette = 0)
    {
        var area = new SpellArea(0x4, 0, 0, 0, -1);
        return SessionSpellRecords.Translate(Record(number: 49, beginTargets: 0x4, info: SpellInfo.Neutral,
            components: [new(SpellAction.Begin, SpellComponentType.Trait, area, 0, 0, new TraitData(field, value, palette)),
                new(SpellAction.End, SpellComponentType.Trait, area, 0, 0, new TraitData(SessionSpellCaster.ArtNumberField, SessionSpellCaster.TraitRestoreValue, 0))]));
    }

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(SessionSpellRecord? record = null, int critterFlags2 = 0)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var fields = AttackStateTests.Npc(stats: AttackStateTests.Stats(), critterFlags: 0);
        var critter = new SpellCastCritter(SessionCritterCombat.From(Npc, fields).Combat!, 0, 0, 0, 0, critterFlags2);
        record ??= Spell(SessionSpellCaster.ArtNumberField, 20);
        return (owner, new SessionSpellCaster(owner, n => n == 49 ? record : null, new Map(owner, critter), new Events()));
    }

    // The component on its target as a run's BEGIN applies it: the hero the source and parent.
    private static SpellComponentOutcome? Apply(SessionSpellCaster caster, string target, bool noObject = false, SpellRunAction action = SpellRunAction.Begin)
    {
        var hero = caster.RunObject(Hero)!;
        var to = caster.RunObject(target)!;
        var run = new SpellRun(0, 49, action, hero, hero, HeroTile, to, NpcTile, null, SpellRunFlags.Active);
        return caster.Apply(run, 0, new(noObject ? null : to, NpcTile));
    }

    private static string Trail(SessionSpellCaster caster) => string.Join(" | ", caster.Log.Select(e => $"{e.Kind}:{e.Value:X}:{e.Object}:{e.Detail}"));

    [TestMethod]
    public void The_apply_keeps_the_species_and_palette_of_the_hero_and_tells_the_host()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 20, 2));
        using var _ = owner;
        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Hero));
        Assert.AreEqual(new SessionTraitArt(20, 2), owner.QueryTraitArt(Hero));
        Assert.AreEqual(new SpellCastEvent(SpellCastEventKind.TraitApplied, 0, 20, Hero, 2 | SessionSpellCaster.TraitStateChanged), caster.Log.Single(), Trail(caster));
    }

    [TestMethod]
    public void The_apply_works_on_an_npc_the_host_knows_and_the_second_apply_changes_no_state_but_still_asks_the_host_to_unwield()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        Apply(caster, Npc);
        Apply(caster, Npc);
        Assert.AreEqual(new SessionTraitArt(20, 0), owner.QueryTraitArt(Npc));
        Assert.AreEqual(2, caster.Log.Count(e => e.Kind == SpellCastEventKind.TraitApplied), Trail(caster));
        Assert.AreEqual(SessionSpellCaster.TraitStateChanged, caster.Log[0].Detail);
        Assert.AreEqual(0, caster.Log[1].Detail, "the same body again changes no record, the unwield and the redraw still happen in the original");
    }

    [TestMethod]
    public void The_three_elemental_species_are_told_to_the_host_for_the_flags_of_MG10()
    {
        foreach (var species in new[] { 25, 26, 27, 28, 29 })
        {
            var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, species));
            using var _ = owner;
            Apply(caster, Hero);
            var elemental = species is >= 26 and <= 28;
            Assert.AreEqual(elemental, (caster.Log.Single().Detail & SessionSpellCaster.TraitElemental) != 0, $"species {species}: {Trail(caster)}");
        }
    }

    // ARC-MAGIC-047 (TR5, TR6, MG10): the critter flags 2 and the blit flags of the elemental bodies.
    [TestMethod]
    public void The_elemental_bodies_turn_the_two_bits_on_in_steamwoven_mode_and_the_restore_turns_them_off()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 27), critterFlags2: 0x80);
        using var _ = owner;
        Apply(caster, Npc);
        Assert.AreEqual(0x80 | SessionSpellCaster.ElementalCritterFlags2, owner.QueryObjectFlags(Npc).Critter2(0x80), "the other bits are kept (the no-pickpocket bit)");
        Assert.AreEqual(SessionSpellCaster.ElementalBlitFlag, owner.QueryObjectFlags(Npc).Blit(0));
        Apply(caster, Npc, action: SpellRunAction.End);
        Assert.IsTrue(owner.QueryObjectFlags(Npc).IsEmpty, "given back to the data's value: nothing is kept");
    }

    [TestMethod]
    public void The_elemental_bodies_assign_the_two_words_in_the_original_mode_and_the_restore_does_not_give_the_other_bits_back()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 26), critterFlags2: 0x80);
        using var _ = owner;
        owner.SelectRules(RuleMode.Original);
        Apply(caster, Npc);
        Assert.AreEqual(SessionSpellCaster.ElementalCritterFlags2, owner.QueryObjectFlags(Npc).Critter2(0x80), "MG10: the word is assigned, the data's bit 0x80 is lost");
        Assert.AreEqual(SessionSpellCaster.ElementalBlitFlag, owner.QueryObjectFlags(Npc).Blit(0), "the blit flags word is assigned too");
        Apply(caster, Npc, action: SpellRunAction.End);
        Assert.AreEqual(0, owner.QueryObjectFlags(Npc).Critter2(0x80), "the restore clears only the elemental bit, so the lost bit stays lost");
        Assert.AreEqual(0, owner.QueryObjectFlags(Npc).Blit(0));
    }

    [TestMethod]
    public void A_body_that_is_not_an_elemental_one_writes_no_flags_while_the_hero_carries_the_flags_of_an_elemental_one()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 20));
        using var _ = owner;
        Apply(caster, Npc);
        Assert.IsTrue(owner.QueryObjectFlags(Npc).IsEmpty, "Polymorph into a sheep sets no flag");
        var (heroOwner, heroCaster) = Session(Spell(SessionSpellCaster.ArtNumberField, 28));
        using var __ = heroOwner;
        Apply(heroCaster, Hero);
        Assert.AreEqual(SessionSpellCaster.ElementalCritterFlags2, heroOwner.QueryObjectFlags(Hero).Critter2(0));
    }

    [TestMethod]
    public void A_restore_takes_the_body_off_and_tells_the_host_the_species_it_had()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 27));
        using var _ = owner;
        Apply(caster, Hero);
        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Hero, action: SpellRunAction.End));
        Assert.IsNull(owner.QueryTraitArt(Hero));
        Assert.AreEqual(new SpellCastEvent(SpellCastEventKind.TraitRestored, 0, 27, Hero, SessionSpellCaster.TraitElemental | SessionSpellCaster.TraitStateChanged), caster.Log.Last(), Trail(caster));
    }

    [TestMethod]
    public void A_restore_of_a_critter_with_no_body_still_asks_the_host_to_choose_the_best_items_again()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        Apply(caster, Hero, action: SpellRunAction.End);
        Assert.AreEqual(new SpellCastEvent(SpellCastEventKind.TraitRestored, 0, -1, Hero, 0), caster.Log.Single(), Trail(caster));
    }

    // ARC-SCRIPT-4612 (TR6, 0x452CD0 → 0x4654F0): the restore of an NPC chooses its best items again; a map NPC with no body record of the session's too.
    [TestMethod]
    [DataRow(false, DisplayName = "the original's End order: the spell flag is cleared first")]
    [DataRow(true, DisplayName = "GrandFix's End order: the flag is still set at the restore")]
    public void A_restore_of_an_npc_wields_its_best_items_of_every_slot_and_runs_their_scripts(bool stillFlagged)
    {
        const string Guard = "oid:guard";
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var items = new SessionSeedItem[] { new("helm", InventoryStateTests.Facts(SessionItemType.Armor, 3800, 0), null), new("blade", InventoryStateTests.Facts(SessionItemType.Weapon, 3900, 0), null) };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(SessionFixtures.Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["helm", "blade"])], items)).Failure);
        var world = new NpcWieldItemScriptTests.World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Weapon("blade", 3900, 2, 9);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = NpcWieldItemScriptTests.Say;
        var critter = new SpellCastCritter(SessionCritterCombat.From(Guard, AttackStateTests.Npc()).Combat!, 0, 0, 0, 0, 0);
        var record = Spell(SessionSpellCaster.ArtNumberField, 20);
        var caster = new SessionSpellCaster(owner, n => n == 49 ? record : null, new Map(owner, critter, Guard), world);

        if (stillFlagged) owner.WriteObjectFlag(owner.Version, Guard, SessionObjectFlagField.Spell, SessionSpellCaster.PolymorphedSpellFlag, true, false);

        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Guard, action: SpellRunAction.End));

        if (stillFlagged)
        {
            // EQ1: the wear check refuses every item of a polymorphed critter.
            Assert.AreEqual(0, owner.QueryNpcWorn(Guard)?.Worn.Count ?? 0, Trail(caster));
            return;
        }
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Weapon, "blade") },
            owner.QueryNpcWorn(Guard)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
        CollectionAssert.AreEqual(new[] { SpellCastEventKind.TraitRestored, SpellCastEventKind.ItemScriptLine }, caster.Log.Select(e => e.Kind).ToArray(), Trail(caster));
        Assert.AreEqual(("npc line", Guard), (caster.Log[1].Text, caster.Log[1].Object));
    }

    // ARC-SCRIPT-4680: a restore the host cannot wield for (the NPC left in another window of the map) marks the NPC, and the wield its next AI gate makes dresses it.
    [TestMethod]
    public void A_restore_of_an_npc_the_host_cannot_read_leaves_the_wield_to_its_next_ai_gate()
    {
        const string Guard = "oid:guard";
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var items = new SessionSeedItem[] { new("blade", InventoryStateTests.Facts(SessionItemType.Weapon, 3900, 0), null) };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(SessionFixtures.Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["blade"])], items)).Failure);
        var world = new NpcWieldItemScriptTests.World { CannotReadNpc = true };
        world.Weapon("blade", 3900, 2, 9);
        var critter = new SpellCastCritter(SessionCritterCombat.From(Guard, AttackStateTests.Npc()).Combat!, 0, 0, 0, 0, 0);
        var record = Spell(SessionSpellCaster.ArtNumberField, 20);
        var caster = new SessionSpellCaster(owner, n => n == 49 ? record : null, new Map(owner, critter, Guard), world);

        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Guard, action: SpellRunAction.End));

        Assert.IsNull(owner.QueryNpcWorn(Guard), Trail(caster));
        Assert.IsTrue(owner.QueryDanger(Guard).Flags.HasFlag(Arcanum.Simulation.Ai.DangerFlags.CheckWield));
        world.CannotReadNpc = false;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        Assert.AreEqual("blade", owner.QueryNpcWorn(Guard)!.Worn.Single().Item);
    }

    // ARC-SCRIPT-4679 (TR3, 0x452B00 → 0x464C50 and 0x461A70): the apply takes an NPC's worn items off, slot by slot, their scripts at their lines; what the pack refuses drops on its tile, a no-drop item stays.
    [TestMethod]
    public void An_apply_takes_every_worn_item_off_an_npc_and_runs_their_scripts()
    {
        const string Guard = "oid:guard";
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var items = new SessionSeedItem[]
        {
            new("helm", InventoryStateTests.Facts(SessionItemType.Armor, 3800, (int)EquipmentSlot.Helmet, 0, null, [SessionScriptPoint.WieldOff]) with { Weight = 30_000 }, null),
            new("blade", InventoryStateTests.Facts(SessionItemType.Weapon, 3900, (int)EquipmentSlot.Weapon), null),
            new("ring", InventoryStateTests.Facts(SessionItemType.Armor, 3801, (int)EquipmentSlot.Ring1, 0, null, [SessionScriptPoint.Drop]) with { NoDrop = true }, null),
        };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(SessionFixtures.Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["helm", "blade", "ring"])], items)).Failure);
        var world = new NpcWieldItemScriptTests.World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOff);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = NpcWieldItemScriptTests.Say;
        var cell = new CellCoord(101, 200);
        owner.AttachHolderCells(holder => holder == Guard ? cell : null);
        owner.NpcWearerScripts = npc => npc == Guard ? world.NpcWieldScripts(SessionFixtures.Exterior, npc) : null;
        var printed = new List<string>();
        owner.ItemRunOutput = (lines, _) => printed.AddRange(lines.Select(line => line.Text));
        var dropScripts = new List<string>();
        owner.DropScript = request => { dropScripts.Add(request.Item); return SessionDropScriptAnswer.RunDefault; };
        var critter = new SpellCastCritter(SessionCritterCombat.From(Guard, AttackStateTests.Npc()).Combat!, 0, 0, 0, 0, 0);
        var record = Spell(SessionSpellCaster.ArtNumberField, 20);
        var caster = new SessionSpellCaster(owner, n => n == 49 ? record : null, new Map(owner, critter, Guard), world);

        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Guard), Trail(caster));

        CollectionAssert.AreEqual(new[] { "ring" }, dropScripts, "the drop is asked once, after both unwields");

        CollectionAssert.AreEqual(new[] { "npc line" }, printed);
        var held = owner.QueryMapInventory(SessionFixtures.Exterior)!.Holders.Single(holder => holder.Entity == Guard).Items;
        CollectionAssert.AreEqual(new[] { "ring" }, held.Where(item => item.Facts.Worn).Select(item => item.Entity).ToArray(), "the no-drop ring stays on");
        CollectionAssert.AreEquivalent(new[] { "blade", "ring" }, held.Select(item => item.Entity).ToArray());
        Assert.AreEqual(cell, owner.QueryDroppedItem("helm")?.Cell, "too heavy for the pack: dropped on the tile, before the blade is taken off");
    }

    // ARC-SCRIPT-4683 (TR3): the hero's apply takes the worn items off in the session; what the take-off refuses drops on the hero's tile, a no-drop item stays.
    [TestMethod]
    public void An_apply_takes_every_worn_item_off_the_hero_and_drops_what_the_take_off_refuses()
    {
        // The no-drop ring can only be worn out of a save (the wear refuses the flag), so it is put on alone and restored with it.
        using var first = HeroStateTests.CreateWith(HeroStateTests.HalfElf() with { Background = SessionBackgrounds.Technophobia });
        var ring = new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } };
        Assert.AreEqual(GameSessionDisposition.Changed, first.Equip(first.Version, "kit:3", EquipmentSlot.Ring1, EquipmentStateTests.Wearable(3, ring), EquipmentStateTests.Drawn,
            _ => SessionInsertVerdict.Accepted).Disposition);
        using var owner = SessionFixtures.Restore(SessionFixtures.Decode(GameSessionSnapshotCodec.Encode(first.Capture()).Replace("\"noDrop\":false", "\"noDrop\":true", StringComparison.Ordinal)));
        var log = new List<string>();
        var host = new BreakTakeOffTests.Host(log) { Prints = true };
        var printed = new List<string>();
        owner.ItemRunOutput = (lines, _) => printed.AddRange(lines.Select(line => line.Text));
        var gear = new EquipmentItem
        {
            Kind = EquipmentItemKind.Armor, MagickTechComplexity = -10, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium },
        };
        // A technophobe is refused a technological item by the wear (not by the best items of a start), and by the take-off.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EquipBest(owner.Version, entity => entity == "kit:2" ? EquipmentStateTests.Wearable(2, gear) : entity == "kit:3" ? EquipmentStateTests.Wearable(3, ring with { NoDrop = true }) : null, EquipmentStateTests.Drawn,
            _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Equip(owner.Version, "kit:1", EquipmentSlot.Weapon,
            EquipmentStateTests.Wearable(1, EquipmentStateTests.Blade, [SessionScriptPoint.WieldOff]), EquipmentStateTests.Drawn, _ => SessionInsertVerdict.Accepted, host).Disposition);
        Assert.AreEqual("kit:1,kit:2,kit:3", string.Join(",", owner.QueryEquipment().Worn.Select(item => item.Entity).Order()));
        log.Clear();
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        var critter = new SpellCastCritter(SessionCritterCombat.From(Npc, AttackStateTests.Npc()).Combat!, 0, 0, 0, 0, 0);
        var record = Spell(SessionSpellCaster.ArtNumberField, 20);
        var caster = new SessionSpellCaster(owner, n => n == 49 ? record : null, new Map(owner, critter), new Events());
        var cell = owner.QueryActor().Cell;

        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Hero), Trail(caster));

        CollectionAssert.AreEqual(new[] { "kit:3" }, owner.QueryEquipment().Worn.Select(item => item.Entity).ToArray(), "the no-drop ring stays on");
        Assert.AreEqual(("kit:2", cell), owner.QueryPlacedItems().Select(item => (item.Entity, item.Cell)).Single(), "the technophobe's refused take-off drops it on the tile");
        Assert.IsTrue(owner.QueryHeroKit().Any(item => item.Entity == "kit:1"), "in the hero's pack");
        CollectionAssert.Contains(log, $"point {SessionScriptPoint.WieldOff}");
        CollectionAssert.AreEqual(new[] { "line" }, printed, "the line the take-off's script printed");
    }

    [TestMethod]
    public void A_second_apply_goes_over_the_first_and_the_first_restore_takes_the_body_off_whatever_runs_remain()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        Apply(caster, Hero);
        var other = Spell(SessionSpellCaster.ArtNumberField, 28);
        var again = new SessionSpellCaster(owner, n => n == 49 ? other : null, new Map(owner, null!), new Events());
        Apply(again, Hero);
        Assert.AreEqual(new SessionTraitArt(28, 0), owner.QueryTraitArt(Hero), "no reference count: the later body replaces the earlier");
        Apply(caster, Hero, action: SpellRunAction.End);
        Assert.IsNull(owner.QueryTraitArt(Hero), "the first run's END restores although the second still holds the body");
    }

    [TestMethod]
    public void A_missing_target_object_and_a_target_that_is_no_critter_do_nothing_and_are_not_not_ready()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Hero, noObject: true));
        Assert.AreEqual(SpellComponentOutcome.None, Apply(caster, Stranger));
        Assert.AreEqual(0, caster.Log.Count, Trail(caster));
        Assert.IsNull(owner.QueryTraitArt(Hero));
    }

    [TestMethod]
    public void Another_field_and_a_species_or_palette_the_art_id_cannot_hold_are_not_ready()
    {
        foreach (var (field, value, palette) in new[] { (5, 20, 0), (SessionSpellCaster.ArtNumberField, 32, 0), (SessionSpellCaster.ArtNumberField, 600, 0), (SessionSpellCaster.ArtNumberField, -2, 0), (SessionSpellCaster.ArtNumberField, 20, 4) })
        {
            var (owner, caster) = Session(Spell(field, value, palette));
            using var _ = owner;
            Apply(caster, Hero);
            Assert.AreEqual(new SpellCastEvent(SpellCastEventKind.ComponentNotReady, 0, (int)SpellComponentType.Trait, Hero), caster.Log.Single(), $"{field} {value} {palette}: {Trail(caster)}");
            Assert.IsNull(owner.QueryTraitArt(Hero));
        }
    }

    [TestMethod]
    public void A_critter_the_host_does_not_know_is_not_ready()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        var hero = caster.RunObject(Hero)!;
        var stranger = new SpellRunObject("oid:nowhere", SpellObjectFacts.NpcType);
        var run = new SpellRun(0, 49, SpellRunAction.Begin, hero, hero, HeroTile, stranger, NpcTile, null, SpellRunFlags.Active);
        caster.Apply(run, 0, new(stranger, NpcTile));
        Assert.AreEqual(new SpellCastEvent(SpellCastEventKind.ComponentNotReady, 0, (int)SpellComponentType.Trait, "oid:nowhere"), caster.Log.Single(), Trail(caster));
        Assert.IsNull(owner.QueryTraitArt("oid:nowhere"));
    }

    [TestMethod]
    public void The_monster_bodies_are_saved_and_restored()
    {
        var (owner, caster) = Session(Spell(SessionSpellCaster.ArtNumberField, 3, 1));
        using var _ = owner;
        Apply(caster, Hero);
        Apply(caster, Npc);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, "\"traitArt\":[{\"entity\":\"oid:shape\",\"species\":3,\"palette\":1},{\"entity\":\"pc\",\"species\":3,\"palette\":1}]");
        var decoded = GameSessionSnapshotCodec.TryDecode(text);
        Assert.IsNotNull(decoded.Snapshot, $"{decoded.Failure} {decoded.Path}");
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(decoded.Snapshot));
        CollectionAssert.AreEqual(new[] { new SessionTraitArtRecord(Npc, new(3, 1)), new SessionTraitArtRecord(Hero, new(3, 1)) }, decoded.Snapshot.Spells.TraitArt.ToArray());
    }

    [TestMethod]
    public void A_save_with_a_body_the_art_id_cannot_hold_or_the_rows_out_of_order_is_refused()
    {
        var (owner, caster) = Session();
        using var _ = owner;
        Apply(caster, Hero);
        Apply(caster, Npc);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        var big = GameSessionSnapshotCodec.TryDecode(text.Replace("\"species\":20", "\"species\":32"));
        Assert.AreEqual(SnapshotDecodeFailure.OutOfRange, big.Failure, big.Path);
        var swapped = GameSessionSnapshotCodec.TryDecode(text.Replace("\"entity\":\"oid:shape\"", "\"entity\":\"zzz\"").Replace("\"entity\":\"pc\"", "\"entity\":\"oid:shape\"").Replace("\"entity\":\"zzz\"", "\"entity\":\"pc\""));
        Assert.AreEqual(SnapshotDecodeFailure.NotCanonical, swapped.Failure, swapped.Path);
    }

    [TestMethod]
    public void The_write_refuses_an_entity_that_is_no_critter_and_a_body_the_id_cannot_hold()
    {
        var (owner, _) = Session();
        using var _o = owner;
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.WriteTraitArt(owner.Version, "scenery:1", new(1, 0)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.WriteTraitArt(owner.Version, Hero, new(32, 0)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.WriteTraitArt(owner.Version, Hero, new(1, 4)).Disposition);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.WriteTraitArt(owner.Version, Hero, null).Disposition);
    }
}
