using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the living NPCs of the Crash Site window are each given an installed weapon or armour that carries item spells, and the best-items wield their AI gate calls puts it on those it is
/// the best item for, through the cast host's executors.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcSpellWeaponRealDataTests
{
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    [DataRow(6134, SessionItemType.Weapon, false, false)]
    [DataRow(6134, SessionItemType.Weapon, true, false)]
    [DataRow(8168, SessionItemType.Armor, true, true)]
    [DataRow(8207, SessionItemType.Armor, true, false)]
    public void Npcs_given_an_item_with_item_spells_wear_it(int number, SessionItemType type, bool executors, bool wearSpellRuns)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        if (executors) session.StandingItemTriggers = () => world.SpellCaster.ItemTriggers;
        // The restock and script hosts the viewer gives the AI gate; the kit's own AI host has none.
        var restock = new AreaRestockHost(session, world.Inventory, world.Barter, new QuestScenarioNpcEncumbranceRealDataTests.Offscreen());
        var wields = new AreaEventWorld(() => world.Combat, () => null, restock: () => restock, itemScripts: () => world.Inventory.ItemScripts(session));
        var fields = world.Barter.Prototype(number)!;
        var kind = new SessionItemKind(type, number, fields.Object.Name, fields.Object.Description);
        var (asked, worn, named, running, taken) = (0, 0, 0, 0, 0);
        var idle = new List<string>();
        foreach (var npc in session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Ai.Tile(h.Entity) is not null).Select(h => h.Entity).ToArray())
        {
            if (session.AddItemToNpc(session.Version, npc, kind, _ => SessionInsertVerdict.Accepted).Item is not { } item) continue;
            asked++;
            var result = session.RewieldNpc(session.Version, npc, allSlots: true, wields);
            Assert.AreEqual(GameSessionFailure.None, result.Failure, npc);
            var holds = session.QueryNpcWorn(npc)?.Worn.Any(slot => slot.Item == item) == true;
            if (result.Steps.Any(step => step.Unsupported == item && step.Failure == GameSessionFailure.ItemEffectUnsupported)) named++;
            if (!holds) continue;
            worn++;
            Assert.AreEqual(npc, world.SpellCaster.Item(item)!.Holder, "the cast host knows it as the NPC's");
            Assert.AreEqual(GameSessionDisposition.NoChange, session.RewieldNpc(session.Version, npc, allSlots: true, wields).Disposition, "chosen again it stays on");
            running += session.QuerySpellRuns().Runs.Count(run => run.Source?.Id == item && run.Parent?.Id == npc);
            if (!wearSpellRuns) continue;
            bool Wearing() => session.QuerySpellRuns().Runs.Any(run => run.Source?.Id == item && run.Triggers == (int)ItemSpellTriggerRules.Wear);
            // One whose cast its wearer cannot take has no run to end.
            if (!Wearing()) { idle.Add($"{npc}:{string.Join('/', session.QuerySpellRuns().Runs.Where(run => run.Source?.Id == item).Select(run => $"{run.Spell}x{run.Triggers:X}"))}"); continue; }
            var bought = session.BarterBuy(session.Version, npc, item, 1, 0, default, new(SessionItemType.Gold, 9056, 0, 0), _ => SessionInsertVerdict.Accepted, _ => SessionInsertVerdict.Accepted,
                world.Inventory.ItemScripts(session), wornItem: true);
            if (bought.Failure == GameSessionFailure.InsertRefused) continue;
            Assert.AreEqual(GameSessionDisposition.Changed, bought.Disposition, $"{npc}: {bought.Failure}");
            taken++;
            Assert.IsFalse(Wearing(), $"{npc}: its wear spell left with the item");
        }
        Console.WriteLine($"npc-spell-item number={number} executors={executors} asked={asked} worn={worn} named={named} running={running} taken={taken} idle={string.Join(",", idle)}");
        if (executors) Assert.IsTrue(worn > 0 && named == 0, $"worn {worn}, named {named}"); else Assert.IsTrue(worn == 0 && named > 0, $"worn {worn}, named {named}");
        Assert.AreEqual(wearSpellRuns, running > 0, $"wear spells running with their wearer as the parent: {running}");
        Assert.AreEqual(wearSpellRuns, taken > 0, $"taken back off their wearers: {taken}");
    }

    [TestMethod, TestCategory("RealData")]
    public void Items_with_item_spells_are_worn_on_the_installed_maps()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        const int inventoryLocation = 43;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var spelled = catalog.PrototypeNumbers.Where(number => CombatFieldReader.ReadPrototype(catalog.Prototypes.Read, number).Fields is { Item: { } item } fields
            && fields.Object.Type is (int)SessionItemType.Weapon or (int)SessionItemType.Armor && item.Spells.Any(spell => spell != ItemSpellTriggerRules.NoSpell)).ToHashSet();
        var worn = catalog.Maps.SelectMany(map => catalog.ReadMobiles(map).Objects)
            .Where(thing => thing.PrototypeNumber is { } number && spelled.Contains(number) && thing.Fields.GetValueOrDefault(inventoryLocation)?.Number is >= (int)EquipmentSlot.Helmet and <= (int)EquipmentSlot.Boots)
            .GroupBy(thing => thing.PrototypeNumber!.Value).OrderBy(group => group.Key);
        Assert.AreEqual("6132x3 6133x2 6134x10 8168x1 8215x1", string.Join(" ", worn.Select(group => $"{group.Key}x{group.Count()}")), "critters wear them from the start, so their next choice may put one away");
    }
}
