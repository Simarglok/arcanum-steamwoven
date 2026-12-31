using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-5729 scenario (<c>DAT_ROOT</c>, the game folder): a companion of the main map follows the hero through an exit to a map of another number and dies there. Its body is one object lying there: it is a loot
/// target with its own list, which no way of leaving and coming back, saving, raising or waiting loses or doubles, and a game day after the death it is gone and its items lie on its tile (ARC-WORLD-5752). Ids and counts only; no game text is read or printed. (The drawn body is the windowed stage <c>follower-home</c>.)
/// </summary>
[TestClass]
public sealed class QuestScenarioFallenCompanionRealDataTests
{
    private const int Companion = 1324;
    private static readonly CellCoord TownArea = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void The_body_of_a_companion_that_died_on_another_map_is_looted_there_and_only_there()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var home = main.MapNumber;
        var entity = main.AddCompanion(Companion);
        var there = QuestScenarioMapChangeRealDataTests.UseExit(main, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        var away = there.MapNumber;
        var body = there.Group()?.Companions.Single(c => c.Entity == entity).Key ?? throw new AssertFailedException("the follower stands on the destination");
        var before = Items(there.Session, entity);
        Assert.IsTrue(before.Length > 1, $"the companion holds {before.Length} items: the test needs one to take and one to leave");
        Assert.IsNull(there.Inventory.Target(there.Session, away, body), "a living companion is no loot target");
        Assert.AreEqual(GameSessionDisposition.Changed, there.Session.Kill(there.Session.Version, there.Combat.Build(there.Session, entity).Combat!.Target).Disposition);
        there.BindFollowers();
        Assert.IsFalse(there.Group()?.Companions.Any(c => c.Entity == entity) == true, "the group no longer holds the dead companion");
        CheckBody(there, "after the death", before);

        // Looted in part: one item of the map's data and the rest stay two disjoint lists.
        var item = there.Session.QueryNpcHolder(entity)!.Value.Holder.Items.First(i => i.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key or SessionItemType.KeyRing)).Entity;
        var took = there.Session.LootItem(there.Session.Version, entity, item, AreaInventoryHost.DiagnosticInsertCheck, there.Inventory.ItemScripts(there.Session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (took.Disposition, took.Failure));
        Assert.AreEqual(home, there.Session.QueryPcInventory().Single(held => held.Entity == item).Origin.RuntimeMap, "the item keeps its home map as its origin");
        var left = before.Where(e => e != item).ToArray();
        CheckBody(there, "after a loot in part", left);

        there.SaveAndLoad();
        there.BindFollowers();
        CheckBody(there, "after a save and a load there", left);
        Assert.AreEqual(1, there.Session.QueryPcInventory().Count(held => held.Entity == item), "the hero holds the taken item once");

        // The home map holds no second body of it: its stored row there is no target, and it is absent from the map's world.
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        Assert.IsNull(back.Inventory.Target(back.Session, home, body), "the home map has no body of it");
        Assert.IsFalse(back.Inventory.IsDeadNpc(back.Session, home, body));

        // Left and entered again.
        var again = QuestScenarioMapChangeRealDataTests.UseExit(back, site => site.DestinationRuntime == away) ?? throw new AssertFailedException("the town window has the exit again");
        CheckBody(again, "after the map was left and entered again", left);

        var lies = AreaCompanionPlacement.Decode(again.Session.QueryMapChange(new(away), AreaCompanionPlacement.Key(entity))!.Value)!.Value.World;
        var shown = again.Inventory.Target(again.Session, away, body)!.Row;
        Assert.AreEqual(((long?)lies.X, (long?)lies.Y), (shown.WorldX, shown.WorldY), "the hero walks to where it lies");
        // A cast finds the body where it lies (the raise is a spell on it).
        Assert.AreEqual(entity, again.AimLive.CastMap!.IdOf(body));
        Assert.AreEqual(AreaSpellCastMap.Location(lies), again.AimLive.CastMap!.Object(entity)?.Location);

        // Raised after the loot: the living companion is no target and holds what was left, once.
        Assert.AreEqual(GameSessionDisposition.Changed, again.Session.Heal(again.Session.Version, again.Combat.Build(again.Session, entity).Combat!.Target,
            new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        again.BindFollowers();
        Assert.IsNull(again.Inventory.Target(again.Session, away, body), "a raised companion is no body");
        CollectionAssert.AreEquivalent(left, Items(again.Session, entity));
        Assert.IsTrue(again.Group()?.Companions.Any(c => c.Entity == entity) == true, "it stands where it died");

        // ARC-WORLD-5752: raised, it has no decay; a day after its second death the body is gone and what was left lies on its tile once, through a save, a load and the way to its home map and back.
        again.StartAi();
        again.Frames(1);
        Day(again);
        Assert.IsFalse(AreaUseScriptHost.Destroyed(again.Session, home, entity), "a raised companion does not decay");
        var fell = AreaCompanionPlacement.Decode(again.Session.QueryMapChange(new(away), AreaCompanionPlacement.Key(entity))!.Value)!.Value.World;
        Assert.AreEqual(GameSessionDisposition.Changed, again.Session.Kill(again.Session.Version, again.Combat.Build(again.Session, entity).Combat!.Target).Disposition);
        again.BindFollowers();
        Assert.IsTrue(again.Ai.Exists(entity) && !again.Ai.Gone(entity), "the AI of this map knows the body");
        var held = again.Session.QueryNpcHolder(entity)!.Value.Holder.Items;
        var (things, coins) = (held.Where(i => i.Facts.Kind.Type != SessionItemType.Gold).Select(i => i.Entity).ToArray(), held.Sum(i => i.Facts.Kind.Type == SessionItemType.Gold ? i.Facts.Quantity ?? 0 : 0));
        Assert.IsTrue(things.Length > 0);
        Day(again);
        CheckGone(again, "after the day");
        Assert.IsTrue(again.Ai.Gone(entity) && !again.Ai.Exists(entity), "and drops it with the body");
        again.SaveAndLoad();
        again.BindFollowers();
        CheckGone(again, "after a save and a load");
        var homeAgain = QuestScenarioMapChangeRealDataTests.UseExit(again, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        Assert.IsNull(homeAgain.Inventory.Target(homeAgain.Session, home, body));
        var last = QuestScenarioMapChangeRealDataTests.UseExit(homeAgain, site => site.DestinationRuntime == away) ?? throw new AssertFailedException("the town window has the exit again");
        CheckGone(last, "after the map was left and entered again");

        void Day(QuestWorld world)
        {
            world.Session.AdvanceGameTime(world.Session.QueryClockSnapshot().Token, 25L * 3600 * 1000, Arcanum.Simulation.Clock.ClockAdvanceReason.OrdinaryAdvance);
            world.Frames(2);
        }

        void CheckGone(QuestWorld world, string when)
        {
            var session = world.Session;
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, home, entity), when);
            Assert.IsNull(world.Inventory.Target(session, away, body), $"no body is there {when}");
            Assert.IsTrue(world.Removed(entity), $"the round and the text bubbles see it gone {when}");
            Assert.AreEqual(0, session.QueryNpcHolder(entity)?.Holder.Items.Count ?? 0, when);
            var view = session.QueryMapInventory(new(away))!;
            var ground = view.Ground.Where(lying => lying.Cell == fell).Select(lying => lying.Item).Concat(view.JunkPiles.Where(pile => pile.Cell == fell).SelectMany(pile => pile.Items)).ToArray();
            foreach (var thing in things) Assert.AreEqual(1, ground.Count(lying => lying.Entity == thing), $"{thing} lies on the tile once {when}");
            Assert.AreEqual(coins, ground.Where(lying => lying.Facts.Kind.Type == SessionItemType.Gold).Sum(lying => lying.Facts.Quantity ?? 0), when);
            Assert.IsTrue(things.All(thing => thing.StartsWith("made:", StringComparison.Ordinal) || world.Inventory.KnownRow(thing) is not null), $"every item has the row that names it {when}");
        }

        void CheckBody(QuestWorld world, string when, string[] expected)
        {
            var session = world.Session;
            var target = world.Inventory.Target(session, away, body);
            Assert.AreEqual((AreaInventoryTargetKind.DeadNpc, entity), (target?.Kind ?? default, target?.Entity), $"a press on the body targets its list {when}");
            Assert.IsTrue(world.Inventory.IsDeadNpc(session, away, body), when);
            // ARC-WORLD-5877: the lookup by identity answers for the body as for one of the map's own.
            Assert.AreEqual((entity, true, false), (world.Known.CritterOf(body), world.Known.StandsHere(entity), world.Removed(entity)), when);
            Assert.IsNotNull(world.Inventory.AddedRow(entity), $"the viewer draws the fallen body from its row {when}");
            var open = AreaContainerLoot.Body(session, away, entity, target!.Row, null);
            Assert.AreEqual(AreaContainerOpenOutcome.Opened, open.Outcome, $"{when}: {open.Detail}");
            CollectionAssert.AreEquivalent(expected, Items(session, entity), when);
            var view = world.Inventory.View(session, null, away, entity);
            Assert.AreEqual(expected.Length, view.Loot.Count, $"the window lists the body's items {when}");
            Assert.IsTrue(expected.All(e => e.StartsWith("made:", StringComparison.Ordinal) || world.Inventory.KnownRow(e) is not null), $"every item has the row that names it {when}");
        }
    }

    /// <summary>ARC-WORLD-5752: the one joinable companion of the map data that holds keys (two) dies away from home: the one a window shows lies there after the decay, through a save, a load and a way back, and the hero picks it up once; the hidden one (item flag 0x10, no display) goes with the body, as 0x463860 destroys it.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_keys_of_a_companion_that_decayed_on_another_map_are_picked_up_there()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var home = main.MapNumber;
        var entity = main.AddCompanion(1066);
        var there = QuestScenarioMapChangeRealDataTests.UseExit(main, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        var away = there.MapNumber;
        var keys = there.Session.QueryNpcHolder(entity)!.Value.Holder.Items.Where(item => item.Facts.Kind.Type == SessionItemType.Key).ToArray();
        Assert.AreEqual((2, 1), (keys.Length, keys.Count(key => key.Facts.NoDisplay)));
        Assert.AreEqual(GameSessionDisposition.Changed, there.Session.Kill(there.Session.Version, there.Combat.Build(there.Session, entity).Combat!.Target).Disposition);
        there.BindFollowers();
        there.StartAi();
        there.Session.AdvanceGameTime(there.Session.QueryClockSnapshot().Token, 25L * 3600 * 1000, Arcanum.Simulation.Clock.ClockAdvanceReason.OrdinaryAdvance);
        there.Frames(2);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(there.Session, home, entity));
        there.SaveAndLoad();
        there.BindFollowers();
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        var again = QuestScenarioMapChangeRealDataTests.UseExit(back, site => site.DestinationRuntime == away) ?? throw new AssertFailedException("the town window has the exit again");
        again.BindFollowers();
        Assert.IsTrue(again.Session.IsItemDestroyed(keys.Single(key => key.Facts.NoDisplay).Entity));
        var shown = keys.Where(key => !key.Facts.NoDisplay).ToArray();
        foreach (var key in shown)
        {
            Assert.AreEqual(1, again.Session.QueryPlacedItems().Count(item => item.Entity == key.Entity && item.Map.RuntimeMap == away));
            var pile = again.Session.QueryJunkPiles().FirstOrDefault(pile => pile.Items.Any(entry => entry.Entity == key.Entity));
            var scripts = again.Inventory.ItemScripts(again.Session);
            var took = pile is null ? again.Session.PickUpItem(again.Session.Version, key.Entity, AreaInventoryHost.DiagnosticInsertCheck, scripts)
                : again.Session.LootItem(again.Session.Version, pile.Entity, key.Entity, AreaInventoryHost.DiagnosticInsertCheck, scripts);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (took.Disposition, took.Failure));
        }
        Assert.AreEqual(0, again.Session.QueryHeroKeys()!.Count, "no ring");
        var grid = again.Session.QueryHeroGrid();
        var held = grid.Items.Select(item => item.Entity).ToHashSet();
        Assert.IsTrue(shown.All(key => held.Contains(key.Entity)), "each key is a thing in the bag");
        Assert.IsFalse(again.Session.QueryPlacedItems().Any(item => item.Kind.Type == SessionItemType.Key));
    }

    /// <summary>Nothing binds the group here but the frames: a companion of another map leaves it when it dies on the shown one and comes back when it is raised there (ARC-AI-6675).</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_companion_from_another_map_leaves_the_group_at_its_death_and_comes_back_at_its_raise()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var home = main.MapNumber;
        var entity = main.AddCompanion(Companion);
        using var there = QuestScenarioMapChangeRealDataTests.UseExit(main, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        there.StartAi();
        there.Frames(2);
        bool InGroup() => there.Group()?.Companions.Any(c => c.Entity == entity) == true;
        Assert.IsTrue(InGroup());
        var session = there.Session;
        var life = there.Combat.Build(session, entity).Combat!.Target;
        var died = there.CellOf(entity)!.Value;
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, life).Disposition);
        there.Frames(1);
        Assert.IsFalse(InGroup(), "dead, it is no companion of the group");
        Assert.AreEqual(died, AreaCompanionPlacement.Decode(session.QueryMapChange(new(there.MapNumber), AreaCompanionPlacement.Key(entity))!.Value)!.Value.World, "it lies where it died");
        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        there.Frames(1);
        Assert.IsTrue(InGroup(), "raised, it is one again");
        Assert.IsTrue(there.Ai.RunCompanions.Contains(entity));
    }

    private static string[] Items(GameSessionOwner session, string npc) => session.QueryNpcHolder(npc)!.Value.Holder.Items.Select(item => item.Entity).ToArray();
}
