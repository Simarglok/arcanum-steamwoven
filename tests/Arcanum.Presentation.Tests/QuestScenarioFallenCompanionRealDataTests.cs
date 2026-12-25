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
/// target with its own list, which no way of leaving and coming back, saving, raising or waiting loses or doubles. Ids and counts only; no game text is read or printed. (The drawn body is the windowed stage <c>follower-home</c>.)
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

        // A game day on (the body's decay is due): nothing of the list is lost.
        again.StartAi();
        again.Frames(1);
        var clock = again.Session.QueryClockSnapshot();
        again.Session.AdvanceGameTime(clock.Token, 25L * 3600 * 1000, Arcanum.Simulation.Clock.ClockAdvanceReason.OrdinaryAdvance);
        again.Frames(2);
        CheckBody(again, "after the decay was due", left);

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

        void CheckBody(QuestWorld world, string when, string[] expected)
        {
            var session = world.Session;
            var target = world.Inventory.Target(session, away, body);
            Assert.AreEqual((AreaInventoryTargetKind.DeadNpc, entity), (target?.Kind ?? default, target?.Entity), $"a press on the body targets its list {when}");
            Assert.IsTrue(world.Inventory.IsDeadNpc(session, away, body), when);
            Assert.IsNotNull(world.Inventory.AddedRow(entity), $"the viewer draws the fallen body from its row {when}");
            var open = AreaContainerLoot.Body(session, away, entity, target!.Row, null);
            Assert.AreEqual(AreaContainerOpenOutcome.Opened, open.Outcome, $"{when}: {open.Detail}");
            CollectionAssert.AreEquivalent(expected, Items(session, entity), when);
            var view = world.Inventory.View(session, null, away, entity);
            Assert.AreEqual(expected.Length, view.Loot.Count, $"the window lists the body's items {when}");
            Assert.IsTrue(expected.All(e => e.StartsWith("made:", StringComparison.Ordinal) || world.Inventory.KnownRow(e) is not null), $"every item has the row that names it {when}");
        }
    }

    private static string[] Items(GameSessionOwner session, string npc) => session.QueryNpcHolder(npc)!.Value.Holder.Items.Select(item => item.Entity).ToArray();
}
