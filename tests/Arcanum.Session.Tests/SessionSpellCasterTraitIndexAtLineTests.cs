using Arcanum.Data.Magic;
using Arcanum.Data.Scripts;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GuardHost = Arcanum.Session.Tests.NpcWieldItemScriptTests.Host;
using GuardWorld = Arcanum.Session.Tests.NpcWieldItemScriptTests.World;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.NpcWieldItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4486 (ledger IAT23, IAT36; 0x4B0980 cases 22 and 23, then 0x465530): the TraitIdx write of magick or tech points stores before the rewield's scripts run, and is not ready while a scripted worn item's row is unreadable.
public sealed partial class SessionSpellCasterTraitIndexTests
{
    [TestMethod]
    public void The_points_of_an_npc_are_stored_before_its_rewield_runs_the_wield_scripts_ARC_SCRIPT_4486()
    {
        var ring = new SessionSeedItem("ring", Facts(SessionItemType.Armor, 3803, 1003, 40, null, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff), null);
        foreach (var (spell, index, value) in new[] { (MagickPlus, 22, 7), (TechPlus, 23, 9) })
        {
            var (owner, caster) = Dressed(ring);
            using var _ = owner;
            var host = new GuardHost();
            host.Slots[("ring", SessionScriptPoint.WieldOff)] = Say;
            host.Slots[("ring", SessionScriptPoint.WieldOn)] = Say;
            var seen = new List<int?>();
            host.Printed = () => seen.Add(owner.QueryCritterIndexedWrites(Rat) is { IsEmpty: false } written ? written.Stats[index] : null);
            caster.ItemScripts = () => host;
            Assert.AreEqual(SpellComponentOutcome.None, caster.Apply(Run(spell), 0, At(Rat, SpellTargetObject.Npc)));
            var stored = RatFields().Critter!.BaseStats[index] + value;
            CollectionAssert.AreEqual(new int?[] { stored, stored }, seen, $"stat {index}: wield off and wield on ran after the store");
        }
    }

    [TestMethod]
    public void The_points_of_an_npc_away_from_its_home_map_rewield_it_over_its_home_list_ARC_SCRIPT_5708()
    {
        var ring = new SessionSeedItem("ring", Facts(SessionItemType.Armor, 3803, 1003, 40, null, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff), null);
        foreach (var (spell, index, value) in new[] { (MagickPlus, 22, 7), (TechPlus, 23, 9) })
        {
            var (owner, caster) = Dressed(ring);
            using var _ = owner;
            Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
            var host = new GuardHost();
            host.Slots[("ring", SessionScriptPoint.WieldOff)] = Say;
            host.Slots[("ring", SessionScriptPoint.WieldOn)] = Say;
            host.Carried["ring"] = [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff];
            var lines = 0;
            host.Printed = () => lines++;
            caster.ItemScripts = () => host;
            Assert.AreEqual(SpellComponentOutcome.None, caster.Apply(Run(spell), 0, At(Rat, SpellTargetObject.Npc)));
            Assert.AreEqual((RatFields().Critter!.BaseStats[index] + value, 2), (owner.QueryCritterIndexedWrites(Rat).Stats[index], lines), $"stat {index}: stored, then wield off and wield on");
        }
    }

    [TestMethod]
    public void The_points_of_the_hero_are_stored_before_the_rewield_runs_the_wield_scripts_ARC_SCRIPT_4486()
    {
        foreach (var (spell, index) in new[] { (HeroPointsPlus, 22), (HeroTechPlus, 23) })
        {
            var (owner, caster, host) = WornHero(714, 714);
            using var _ = owner;
            var before = owner.QueryHeroStoredStat(index)!.Value;
            var seen = new List<int>();
            host.Printed = () => seen.Add(owner.QueryHeroStoredStat(index)!.Value);
            Assert.AreEqual(SpellComponentOutcome.None, CastOnHero(caster, spell));
            var after = owner.QueryHeroStoredStat(index)!.Value;
            Assert.AreNotEqual(before, after);
            CollectionAssert.AreEqual(new[] { after, after }, seen, $"stat {index}: wield off and wield on ran after the store");
        }
    }

    [TestMethod]
    public void An_npc_wearing_a_scripted_item_whose_row_is_unreadable_leaves_the_points_not_ready_ARC_SCRIPT_4486()
    {
        // The helmet lies on the exterior; the rat stands in the cave. The hero picks it up, goes there, gives it, and the rat wields it while the host reads its row.
        var records = new Dictionary<int, SessionSpellRecord>(Records) { [MagickPlus] = Spell(MagickPlus, StatField, 22, 7) };
        var owner = CreateWith(HalfElf());
        using var _ = owner;
        var facts = Facts(SessionItemType.Armor, 3800, scripts: [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff]);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new SessionMapInventorySeed([], [new("helm", facts, new(5, 200))])).Failure);
        var world = new GuardWorld();
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = Say;
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = Say;
        world.Wear["helm"] = new(facts.Kind, [], false, new Arcanum.Simulation.Equipment.EquipmentItem
        {
            Kind = Arcanum.Simulation.Equipment.EquipmentItemKind.Armor,
            Armor = new Arcanum.Simulation.Equipment.EquipmentArmor { Coverage = Arcanum.Simulation.Equipment.ArmorCoverage.Helmet, Sizes = Arcanum.Simulation.Equipment.ArmorSizes.Medium },
        }) { Worth = 50, IdentifiedFlag = true };
        SessionInsertCheck accept = _ => SessionInsertVerdict.Accepted;
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "helm", accept).Failure);
        var cave = Cave;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(cave, new([new(Rat, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = cave }).Disposition);
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToNpc(owner.Version, Rat, "helm", accept, scripts: world.Scripts).Failure);
        world.Scripts.Carried["helm"] = [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff];
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Rat, allSlots: true, world).Disposition);
        Assert.IsTrue(owner.QueryNpcWorn(Rat)!.Worn.Any(worn => worn.Item == "helm"));
        var caster = new SessionSpellCaster(owner, n => records.GetValueOrDefault(n), new Map(owner, RatFields()), new Events()) { ItemScripts = () => world.Scripts };

        world.Scripts.Carried.Clear();
        var version = owner.Version;
        Assert.IsNull(caster.Apply(Run(MagickPlus), 0, At(Rat, SpellTargetObject.Npc)).JumpTo);
        Assert.IsTrue(NotReady(caster));
        Assert.AreEqual(version, owner.Version);
        Assert.IsTrue(owner.QueryCritterIndexedWrites(Rat).IsEmpty);

        // The same cast with the row read stores the points.
        world.Scripts.Carried["helm"] = [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff];
        Assert.AreEqual(SpellComponentOutcome.None, caster.Apply(Run(MagickPlus), 0, At(Rat, SpellTargetObject.Npc)));
        Assert.AreEqual(RatFields().Critter!.BaseStats[22] + 7, owner.QueryCritterIndexedWrites(Rat).Stats[22]);
    }
}
