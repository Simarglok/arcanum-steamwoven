using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-UI-6588 scenarios (<c>DAT_ROOT</c>, the game folder): the use of a quick slot's item (0x54FCF0 → 0x462CC0, HK1) with the inventory window closed, over <see cref="AreaItemAimHost.UseInHand"/>,
/// the way the window's own use takes. The key, the click and the slot's count are the windowed stage <c>slot-use</c>.
/// </summary>
[TestClass]
public sealed class QuestScenarioSlotUseRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Town = new(90226, 84176); // Shrouded Hills

    private static QuestWorld? Open() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? QuestWorld.Open(root, Map, Town) : null;

    // The first installed food whose slot-0 spell passes.
    private static string Potion(QuestWorld world, Func<int, bool> spell, int type = SessionItemSpells.FoodType) => Enumerable.Range(6049, 15213 - 6029)
        .Where(n => world.Barter.Prototype(n) is { Item: { SpellManaStore: not 0 } item } fields && fields.Object.Type == type && (item.Flags & AreaItemUseFacts.CanUseBoxFlag) != 0 && spell(item.Spells[0]))
        .Select(n => Give(world, n, type)).FirstOrDefault() ?? throw new AssertFailedException("no installed item with such a spell");

    private static string Give(QuestWorld world, int number, int type)
    {
        var fields = world.Barter.Prototype(number)!;
        return world.Give(number, new SessionItemKind(type == SessionItemSpells.FoodType ? SessionItemType.Food : SessionItemType.Scroll, number, fields.Object.Name, fields.Object.Description));
    }

    private static int HitPoints(QuestWorld world) => world.Session.QueryHeroLife()!.Status.HitPoints;

    private static void Hurt(QuestWorld world)
    {
        var status = world.Session.QueryHeroLife()!.Status;
        world.Session.ApplyDamage(world.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = status.MaxHitPoints / 2 });
    }

    [TestMethod, TestCategory("RealData")]
    public void A_healing_potion_on_a_slot_heals_the_hero_with_the_window_closed()
    {
        using var world = Open();
        if (world is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        world.StartAi();
        var light = world.Caster!.AiLists[AiActionList.HealingLight];
        var potion = Potion(world, light.Contains);
        Hurt(world);
        var before = HitPoints(world);
        var used = world.ItemAim.UseInHand(potion, AreaItemUseSource.QuickSlot, shift: true);
        Assert.AreEqual((AreaItemUseGate.Use, AiItemUseStep.Magic), (used.Gate, used.Step), used.Message);
        world.Frames(200);
        Assert.IsTrue(HitPoints(world) > before && !world.Held().Contains(potion), $"the potion healed and is gone: {before} -> {HitPoints(world)}");
        Assert.IsFalse(world.AimLive.WindowIsOpen);
    }

    [TestMethod, TestCategory("RealData")]
    public void A_use_that_needs_a_target_opens_its_choice_and_the_pack_is_opened_for_a_target_in_it()
    {
        using var world = Open();
        if (world is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        world.StartAi();
        var trap = world.Give(15100);
        var used = world.ItemAim.UseInHand(trap, AreaItemUseSource.QuickSlot, shift: false);
        Assert.AreEqual(AiItemUseStep.Targeting, used.Step);
        used.After!();
        Assert.IsTrue(world.ItemAim.Current is { } aim && aim.Item == trap && world.AimLive is { CursorIsOpen: true, WindowIsOpen: false }, "the target's cursor opened over the game view: " + world.ItemAim.Last);
        world.AimLive.CloseCursor();

        // IA4: a scroll whose spell takes an item of the pack.
        var records = world.AimLive.Records!;
        var scroll = Potion(world, n => n >= 0 && n < records.Length && records[n] is { Areas: { IsDefaultOrEmpty: false } areas } && SpellUiRules.TargetsInventory(areas[0].Targets), AreaItemUseFacts.ScrollType);
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            world.Session.SelectRules(mode);
            world.AimLive.WindowIsOpen = false;
            world.ItemAim.Open(scroll, world.Inventory.UseFacts(world.Session, scroll, null)!);
            Assert.AreEqual(scroll, world.ItemAim.Current?.Item, world.ItemAim.Last);
            Assert.AreEqual(mode == RuleMode.Steamwoven, world.AimLive.WindowIsOpen, $"{mode}: the window under the cursor");
            world.AimLive.CloseCursor();
        }
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_scroll_for_a_thing_of_the_bag_identifies_it_for_the_points_that_were_told(RuleMode mode)
    {
        using var world = Open();
        if (world is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var combat = world.StartRound();
        world.NpcsAct = false;
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        session.SelectRules(mode);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        for (var i = 0; !(session.QueryCombatRound() is { Actor.IsHero: true } && combat.HeroIdle); i++) { Assert.IsTrue(i < 80, "the hero's subturn"); world.Frames(1); }
        var records = world.AimLive.Records!;
        string Scroll() => Potion(world, n => n >= 0 && n < records.Length && records[n] is { Areas: { IsDefaultOrEmpty: false } areas } && SpellUiRules.TargetsInventory(areas[0].Targets), AreaItemUseFacts.ScrollType);
        var (scroll, thing) = (Scroll(), world.Give(15100));
        var points = session.QueryCombatRound()!.ActionPoints;

        void Choose(string item)
        {
            world.AimLive.WindowIsOpen = true;
            var used = world.ItemAim.UseInHand(item, AreaItemUseSource.UseIcon, shift: false);
            Assert.AreEqual(AiItemUseStep.Targeting, used.Step, used.Message);
            used.After!();
        }
        Choose(scroll);
        world.AimLive.CloseCursor();
        Assert.AreEqual((true, points), (world.Held().Contains(scroll), session.QueryCombatRound()!.ActionPoints), "a choice that is left takes nothing");

        Choose(scroll);
        var aim = world.ItemAim.Current!;
        var pick = world.ItemAim.PickAt(aim, thing, null);
        Assert.IsTrue(pick is { Test.Passes: true }, "the thing of the bag fits");
        var told = world.ItemAim.Forecast(aim, thing, SpellLocation.None);
        Assert.AreEqual(new AreaItemAimForecast(null, TurnBasedRules.CastSpellCost), told);
        Assert.IsFalse(session.QueryItemIdentified(thing));
        world.ItemAim.Press(pick, false, false);
        Assert.IsTrue(session.QueryItemIdentified(thing), world.ItemAim.Last);
        Assert.AreEqual((false, points - told!.Value.Cost), (world.Held().Contains(scroll), session.QueryCombatRound()!.ActionPoints), "the scroll is spent and the points are what was told");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_use_in_a_round_costs_four_points_once_and_waits_for_the_hero_s_turn()
    {
        using var world = Open();
        if (world is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var combat = world.StartRound();
        world.NpcsAct = false;
        world.StartAi();
        world.Frames(5);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        var session = world.Session;
        bool HeroTurn() => session.QueryCombatRound() is { Actor.IsHero: true };
        for (var i = 0; !(HeroTurn() && combat.HeroIdle); i++) { Assert.IsTrue(i < 80, "the hero's subturn"); world.Frames(1); }
        var light = world.Caster!.AiLists[AiActionList.HealingLight];
        string[] potions = [Potion(world, light.Contains), Potion(world, light.Contains), Potion(world, light.Contains)];
        Hurt(world);
        var points = session.QueryCombatRound()!.ActionPoints;
        Assert.IsTrue(points > TurnBasedRules.UseItemCost, $"{points} points");
        var used = world.ItemAim.UseInHand(potions[0], AreaItemUseSource.QuickSlot, shift: true);
        Assert.AreEqual(AiItemUseStep.Magic, used.Step, used.Message);
        Assert.AreEqual((true, points - TurnBasedRules.UseItemCost), (HeroTurn(), session.QueryCombatRound()!.ActionPoints), "the use cost 4 once");

        combat.EndSubturn();
        Assert.IsTrue(session.QueryCombatRound() is { Actor.IsHero: false }, "another critter has the turn");
        var refused = world.ItemAim.UseInHand(potions[1], AreaItemUseSource.QuickSlot, shift: true);
        var fromBag = world.ItemAim.UseInHand(potions[1], AreaItemUseSource.RightClick, shift: false);
        Assert.AreEqual((AreaItemUseGate.NotHeroTurn, fromBag.Message), (refused.Gate, refused.Message), "refused with the window's words");
        Assert.IsTrue(world.Held().Contains(potions[1]));

        // HK16: the original's click asks for no turn, and the points are only the actor's to lose.
        session.SelectRules(RuleMode.Original);
        var other = session.QueryCombatRound()!;
        Assert.AreEqual(AreaItemUseGate.NotHeroTurn, world.ItemAim.UseInHand(potions[1], AreaItemUseSource.RightClick, shift: false).Gate, "the window asks in both");
        Assert.AreEqual(AreaItemUseGate.Use, world.ItemAim.UseInHand(potions[1], AreaItemUseSource.QuickSlot, shift: true).Gate);
        Assert.AreEqual((other.Actor, other.ActionPoints), (session.QueryCombatRound()!.Actor, session.QueryCombatRound()!.ActionPoints), "nobody paid");
        Assert.IsFalse(world.Held().Contains(potions[1]), "and the potion was drunk");
    }
}
