using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) of ledger R5765: an NPC of the Crash Site casts the installed Disarm at the hero, who holds two weapons it did not start with. The wielded one lies on the ground; the other is
/// wielded in its place when "auto switch weapons" is on, and stays in the pack when it is off.
/// The weapon wielded in its place may carry item spells.
/// </summary>
[TestClass]
public sealed class QuestScenarioDisarmedHeroRealDataTests
{
    private const int Disarm = 0, SpelledWeapon = 6134;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    [DataRow(true, false, false)]
    [DataRow(false, false, false)]
    [DataRow(true, true, false)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    public void A_mage_disarms_the_hero(bool autoSwitch, bool spelled, bool spelledSpare)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        world.AutoSwitchWeapons = autoSwitch;
        var session = world.Session;
        // The spell steps of a drop the hero did not ask for go through the cast host, as in the viewer.
        session.StandingItemTriggers = () => world.SpellCaster.ItemTriggers;
        var npc = session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Ai.Tile(h.Entity) is not null && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free
                && world.Combat.Fields(world.MapNumber, h.Entity)?.Critter?.SpellTech.Take(SpellBookRules.Colleges).Any(rank => rank > 0) == true)
            .Select(h => h.Entity).Order(StringComparer.Ordinal).First();
        var at = world.Ai.Tile(npc)!.Value;
        Assert.IsTrue(new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (4, 0), (-4, 0), (0, 4), (0, -4) }.Any(o => world.Actions.Place(new(at.X + o.Item1, at.Y + o.Item2))), "a standable cell beside the NPC");

        // Two one-handed weapons without scripts that the hero may wield, one of each kind, both made for it.
        if (session.QueryEquipment().Worn.Any(item => item.Slot == EquipmentSlot.Weapon))
            Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        var weapons = new List<string>();
        for (var number = 6029; weapons.Count < 2 && number < 6200; number++)
        {
            if (world.Barter.Prototype(number) is not { Weapon: { MinimumStrength: <= 8 }, Item: { MagickTechComplexity: 0, SpellManaStore: 0 } } fields) continue;
            var made = session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, number, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
            var worn = session.Equip(session.Version, made, EquipmentSlot.Weapon, world.Inventory.Wearable(session, made, null)!, (_, _) => true, _ => SessionInsertVerdict.Accepted);
            if (worn.Disposition == GameSessionDisposition.Changed) weapons.Add(made);
        }
        Assert.AreEqual(2, weapons.Count, "two installed weapons the hero can wield");
        if (spelled)
        {
            // An installed weapon that carries an item spell and lies or is carried 16 times on the maps (SpelledWeaponCensusRealDataTests), wielded in place of the second plain one.
            var fields = world.Barter.Prototype(SpelledWeapon)!;
            Assert.AreNotEqual(ItemSpellTriggerRules.NoSpell, fields.Item!.Spells[0]);
            var made = session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, SpelledWeapon, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
            var worn = session.Equip(session.Version, made, EquipmentSlot.Weapon, world.Inventory.Wearable(session, made, null)!, (_, _) => true, _ => SessionInsertVerdict.Accepted, triggers: world.SpellCaster.ItemTriggers);
            Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure} {worn.Refusal}");
            Assert.IsTrue(session.QueryEquipment().Worn.Single(item => item.Entity == made).ItemSpells, "it carries the mark");
        }
        string? spellPack = null;
        if (spelledSpare)
        {
            // The same weapon lies in the pack, better than the other plain one.
            var fields = world.Barter.Prototype(SpelledWeapon)!;
            spellPack = session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, SpelledWeapon, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
            Assert.IsTrue(world.Inventory.Wearable(session, spellPack, null)!.HasItemSpells);
        }
        string? Wielded() => session.QueryEquipment().Worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon)?.Entity;
        var taken = Wielded()!;
        var spare = weapons.First(weapon => weapon != taken);

        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        world.Frames(1);
        var answer = world.Ai.ScriptCast(npc, AiSchedulerRules.Pc, Disarm, free: true, unresistable: true);
        for (var frame = 0; frame < 2000 && Wielded() == taken; frame++) world.Frames(1);
        Console.WriteLine($"disarm npc={npc} taken={taken} spare={spare} wielded={Wielded()} cast={answer} trace={world.Ai.TraceOf(npc)?.Cast}");
        var lying = session.QueryPlacedItems().Single(item => item.Entity == taken);
        Assert.IsTrue(Math.Abs(lying.Cell.X - world.HeroCell.X) <= 4 && Math.Abs(lying.Cell.Y - world.HeroCell.Y) <= 4, $"within the drop's tiles: {lying.Cell}");
        Assert.IsFalse(session.QueryMadeItems().Any(item => item.Entity == taken), "and no longer with the hero");
        if (autoSwitch) Assert.IsNotNull(Wielded(), "a weapon the hero still holds is wielded"); else Assert.IsNull(Wielded(), "the setting is off");
        if (spelledSpare)
        {
            Assert.AreEqual(spellPack, Wielded(), "the best weapon left carries item spells and is wielded as any other");
            Assert.IsTrue(session.QueryEquipment().Worn.Single(item => item.Entity == spellPack).ItemSpells, "it carries the mark");
        }
        Assert.AreEqual(1, session.QueryMadeItems().Count(item => item.Entity == spare), "the spare is held once");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_main_map_has_mages_who_know_Disarm()
    {
        const int npcType = 16, spellTech = 41, conveyance = 0;
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var knowing = catalog.ReadMobiles(catalog.Find(QuestScenarioWindowWalkRealDataTests.Map)!).Objects
            .Count(o => o.Type == npcType && o.Fields.GetValueOrDefault(spellTech)?.Elements.FirstOrDefault(rank => rank.Key == conveyance) is { Words: [> 0, ..] });
        Assert.AreEqual(7, knowing, "NPCs with a rank in Conveyance, whose first spell is Disarm");
    }
}
