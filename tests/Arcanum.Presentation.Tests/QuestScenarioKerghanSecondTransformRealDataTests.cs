using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Ledger ARC-SCRIPT-6633 on the installed data, without a window (opt-in <c>DAT_ROOT</c>): the one placed weapon whose hit script (1175) damages what it hits, taken from its holder in the Wheel Clan, strikes Kerghan's second form at 50 hit points or
/// less. The script damages twice and then the blow does: three asks of his taking-damage script 3087, so three third forms on his tile in the Original setting and one in Steamwoven's.
/// </summary>
[TestClass]
public sealed class QuestScenarioKerghanSecondTransformRealDataTests
{
    private const int Weapon = 6051, Second = 27388, Third = 27389;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, 1), DataRow(RuleMode.Original, 3)]
    public void One_blow_of_the_scripted_weapon_makes_his_third_form(RuleMode mode, int forms)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = Armed(root, mode);
        var map = new SessionMapId(world.MapNumber);
        var tile = new CellCoord(95, 668);
        var second = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, Second, map, tile).Object!.Entity;
        world.SyncCreatedCritters();
        world.Frames(2);
        var hurt = world.ScriptWrites.Vitals(second)!.Value.HitPoints - 45;
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyDamage(world.Session.Version, world.Combat.Build(world.Session, second).Combat!.Target, new LifeDamage { HitPoints = hurt }).Disposition);
        for (var i = 0; i < 1500 && world.Session.QueryCreatedObject(second) is not null; i++)
        {
            world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (world.HeroAttack is null && world.Combat.Target(world.Session, second) is { Dead: false, Build.Combat: not null } target) world.AttackCritter(target);
            world.Frames(1);
        }
        Assert.IsNull(world.Session.QueryCreatedObject(second), "the second form is gone");
        SessionCreatedObject[] Thirds() => [.. world.Session.QueryCreatedObjects(map).Where(o => o.Kind == SessionCreatedKind.Critter && o.Prototype == Third)];
        Assert.AreEqual(forms, Thirds().Length);
        Assert.IsTrue(Thirds().All(o => (o.Cell.X, o.Cell.Y) == (tile.X, tile.Y)), "on his tile");
        Assert.AreEqual(1, Thirds().Select(o => world.ScriptWrites.Vitals(o.Entity)!.Value.HitPoints).Distinct().Count(), "with the same share of hit points");
        world.Frames(60);
        Assert.AreEqual(forms, Thirds().Length, "they stay as many");
        Assert.IsTrue(Thirds().All(o => world.Ai.Scene.Npcs.Any(n => n.Entity == o.Entity)), "the AI host holds each");
    }

    /// <summary>The hero takes the weapon from its dead holder and stands with it, strong enough to hit, before Kerghan.</summary>
    private static QuestWorld Armed(string root, RuleMode mode)
    {
        using var clan = QuestWorld.Open(root, "wheel clan", QuestWorld.MapStart(root, "wheel clan"));
        clan.UseRules(mode);
        var row = clan.Area.Snapshot.Objects.Single(o => o.PrototypeNumber == Weapon && o.EffectiveFields.Any(f => f.Slot == 31 && f.Elements.Any(e => e.Key == ScrPoint.Hit)));
        var weapon = AreaUseScriptHost.EntityId(row);
        var holder = clan.MapInventory()!.Holders.Single(h => h.Items.Any(i => i.Entity == weapon)).Entity;
        clan.StartAi();
        clan.Session.ApplyDamage(clan.Session.Version, clan.Combat.Build(clan.Session, holder).Combat!.Target, new LifeDamage { HitPoints = 5000 });
        Assert.IsTrue(clan.Session.QueryNpcDead(holder), "its holder is dead");
        var moved = clan.Inventory.Loot(clan.Session, holder, weapon);
        Assert.IsTrue(AreaInventoryHost.Moved(moved), $"the hero takes it: {moved.Disposition} {moved.Failure}");
        Assert.AreEqual(AreaUseOutcome.Accepted, clan.Transfers!.QueueScriptTeleport(new ScrTeleport(clan.Use.Pc, 5072, 94, 667)).Outcome);
        var world = clan.ApplyTransfer();
        world.UseSpells();
        world.StartAi();
        world.StartKnockdown();
        foreach (var stat in new[] { 0, 1, 2, 6 }) Assert.AreEqual(GameSessionFailure.None, world.Session.WriteHeroStat(world.Session.Version, stat, 20).Failure);
        var worn = AreaHeroWear.Equip(world.Session, weapon, EquipmentSlot.Weapon, world.Inventory.Wearable(world.Session, weapon, null)!, (_, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(world.Session), world.HeroPorts.ItemTriggers(), HeroWearMessages.None);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"he wields it: {worn.Failure} {worn.Refusal}");
        world.Frames(10);
        return world;
    }
}
