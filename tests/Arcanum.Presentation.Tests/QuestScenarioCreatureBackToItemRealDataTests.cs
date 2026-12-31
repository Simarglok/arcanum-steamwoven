using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>A creature made from a thrown item, on the installed data (opt-in <c>DAT_ROOT</c>): the hero's click talks to it, it becomes its own item where it stood, with its share of hit points, and the item makes the same creature again.</summary>
[TestClass]
public sealed class QuestScenarioCreatureBackToItemRealDataTests
{
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static int Distance(CellCoord a, CellCoord b) => (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // Throws the item the hero holds at a free tile until its script made a creature.
    private static string Throw(QuestWorld world, string item, CellCoord at)
    {
        for (var seed = 727UL; seed < 747; seed++)
        {
            if (world.Session.QueryPlacedItems().Any(p => p.Entity == item)) Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(world.Session, item)), "picked up");
            var thrown = world.HeroThrows.Count;
            Assert.IsTrue(world.ThrowItem(item, at, seed), $"the throw started: {world.Log.Events.LastOrDefault().Event}");
            for (var i = 0; i < 1500 && world.HeroThrows.Count == thrown; i++) world.Frames(1);
            for (var i = 0; i < 1500 && world.ProjectilesInFlight > 0; i++) world.Frames(1);
            if (world.ThrownItemRuns.LastOrDefault(r => r.Item == item) is not { } run) continue;
            Assert.AreEqual(AreaThrownItemOutcome.Applied, run.Outcome, run.Detail);
            world.Frames(2);
            return run.Critter!;
        }
        throw new AssertFailedException("the throw never ran the item's script");
    }

    private static (int Now, int Maximum) Life(QuestWorld world, string creature)
    {
        var life = world.Session.QueryLife(world.Combat.Build(world.Session, creature).Combat!.Target).View!.Status;
        return (life.HitPoints, life.MaxHitPoints);
    }

    private static (int Now, int Maximum) Points(QuestWorld world, AreaPrototypeItems items, string item, int prototype)
    {
        var now = world.Session.QueryItemCondition(item, items.Item(prototype)!.Condition!.Value)!.Value;
        return (ItemDurabilityRules.HitPoints(now), ItemDurabilityRules.MaximumHitPoints(now));
    }

    private static CellCoord[] Free(QuestWorld world, CellCoord home) =>
        (from dx in new[] { -2, 0, 2 } from dy in new[] { -2, 0, 2 } where (dx, dy) != (0, 0) select new CellCoord(home.X + dx, home.Y + dy))
        .Where(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == CardinalTraversalDisposition.Open).ToArray();

    private static string Give(QuestWorld world, AreaPrototypeItems items, int prototype) => world.Session.CreateGroundItem(world.Session.Version, items.Item(prototype)!.Kind, new SessionMapId(world.MapNumber),
        world.Session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide).Item!;

    // The hero clicks the creature; what lies there afterwards.
    private static SessionPlacedItem TalkBack(QuestWorld world, string creature)
    {
        var before = world.Session.QueryPlacedItems().Select(p => p.Entity).ToHashSet(StringComparer.Ordinal);
        var asked = world.Actions.Requests.Apply(new ObjectClickRequest(creature));
        Assert.AreEqual(HeroRequestOutcome.Done, asked.Outcome, "the click is taken");
        CellCoord? stood = null;
        for (var i = 0; i < 900 && world.Session.QueryCreatedObject(creature) is not null; i++) { stood = world.CellOf(creature) ?? stood; world.Frames(1); }
        Assert.IsNull(world.Session.QueryCreatedObject(creature), $"the creature is gone: {string.Join(" | ", world.Log.Events.TakeLast(6).Select(e => e.Event.ToString()))}");
        var laid = world.Session.QueryPlacedItems().Where(p => !before.Contains(p.Entity)).ToArray();
        Assert.AreEqual(1, laid.Length, "one item came for it");
        Assert.AreEqual(stood, laid[0].Cell, "it lies where the creature stood");
        return laid[0];
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(15136, 27411, false, RuleMode.Steamwoven), DataRow(15136, 27411, false, RuleMode.Original)]
    [DataRow(OwnPrototypes.ExplosiveDecoyItem, OwnPrototypes.ExplosiveDecoy, false, RuleMode.Steamwoven), DataRow(OwnPrototypes.ExplosiveDecoyItem, OwnPrototypes.ExplosiveDecoy, false, RuleMode.Original)]
    [DataRow(15232, 28487, true, RuleMode.Steamwoven), DataRow(15232, 28487, true, RuleMode.Original)]
    [DataRow(15086, 28480, true, RuleMode.Steamwoven), DataRow(15086, 28480, true, RuleMode.Original)]
    [DataRow(OwnPrototypes.IlluminatedDecoyItem, OwnPrototypes.IlluminatedDecoy, true, RuleMode.Steamwoven), DataRow(OwnPrototypes.IlluminatedDecoyItem, OwnPrototypes.IlluminatedDecoy, true, RuleMode.Original)]
    [DataRow(15112, 28481, true, RuleMode.Steamwoven), DataRow(15153, 28482, true, RuleMode.Steamwoven)]
    public void A_talk_gives_the_item_back_and_the_item_makes_the_creature_again(int itemPrototype, int creaturePrototype, bool follows, RuleMode mode)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.UseRules(mode);
        world.StartAi();
        world.Frames(2);
        var (session, items) = (world.Session, new AreaPrototypeItems(world.Stack));
        var free = Free(world, world.HeroCell);
        var creature = Throw(world, Give(world, items, itemPrototype), free[0]);
        Assert.AreEqual(creaturePrototype, session.QueryCreatedObject(creature)!.Prototype);
        Assert.AreEqual(follows, session.QueryCompanion(creature).LedByPc);
        // Hurt to a half or so; the item has the same share.
        var full = Life(world, creature);
        session.ApplyDamage(session.Version, world.Combat.Build(session, creature).Combat!.Target, new LifeDamage { HitPoints = full.Maximum / 2 });
        var hurt = Life(world, creature);
        var hero = session.QueryHeroLife()!.Status.HitPoints;
        var experience = session.QueryHeroExperience()?.Experience;
        var held = session.QueryPcInventory().Count;
        var laid = TalkBack(world, creature);
        Assert.AreEqual(itemPrototype, laid.Kind.Prototype);
        Assert.AreEqual(held, session.QueryPcInventory().Count, "it is not put into the pack");
        var percent = hurt.Now * 100 / hurt.Maximum;
        var points = Points(world, items, laid.Entity, itemPrototype);
        Assert.AreEqual((100 - percent) * points.Maximum / 100, points.Maximum - points.Now, "the item has the creature's share of hit points");
        Assert.IsFalse(session.QueryCompanion(creature).LedByPc);
        Assert.IsTrue(world.Group()?.Companions.All(c => c.Entity != creature) != false, "it left the party");
        world.Frames(120);
        Assert.AreEqual(experience, session.QueryHeroExperience()?.Experience, "a pick-up is no kill");
        Assert.AreEqual(hero, session.QueryHeroLife()!.Status.HitPoints, "and no blast");

        world.SaveAndLoad();
        world.StartAi();
        world.Frames(2);
        session = world.Session;
        Assert.AreEqual(points, Points(world, items, laid.Entity, itemPrototype), "a save keeps the item as it is");
        var again = Throw(world, laid.Entity, Free(world, world.HeroCell)[0]);
        Assert.AreEqual(creaturePrototype, session.QueryCreatedObject(again)!.Prototype, "the same creature");
        Assert.AreEqual(follows, session.QueryCompanion(again).LedByPc);
        var life = Life(world, again);
        var share = points.Now * 100 / points.Maximum;
        Assert.AreEqual((100 - share) * life.Maximum / 100, life.Maximum - life.Now, "the creature has the item's share");
        Console.WriteLine($"creature-back item={itemPrototype} creature={creaturePrototype} mode={mode} hurt={hurt} item={points} again={life}");
    }

    /// <summary>In a fight by rounds, with an enemy beside it: the talk goes as out of a fight, the item lies there, the round goes on.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(27411, 15136, RuleMode.Steamwoven), DataRow(27411, 15136, RuleMode.Original), DataRow(28480, 15086, RuleMode.Steamwoven), DataRow(28480, 15086, RuleMode.Original)]
    public void In_a_fight_by_rounds_it_goes_back_as_well(int creaturePrototype, int itemPrototype, RuleMode mode)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new(1384, 239));
        world.UseRules(mode);
        var combat = world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        world.Frames(2);
        var (session, map) = (world.Session, new SessionMapId(world.MapNumber));
        var free = Free(world, world.HeroCell);
        var creature = session.CreateObject(session.Version, SessionCreatedKind.Critter, creaturePrototype, map, free[0]).Object!.Entity;
        if (creaturePrototype == 28480) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, creature).Disposition);
        world.SyncCreatedCritters();
        string? enemy = null;
        foreach (var prototype in world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct())
        {
            if (session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, map, free[^1]).Object is not { } made) continue;
            world.SyncCreatedCritters();
            if (world.Ai.HostileToHero(made.Entity)) { enemy = made.Entity; break; }
            session.DestroyCreatedObject(session.Version, made.Entity);
        }
        Assert.IsNotNull(enemy, "a creature that attacks the hero on sight");
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        Assert.IsNotNull(session.QueryCombatRound(), "the round began");
        for (var i = 0; i < 1500 && session.QueryCombatRound() is not { Actor.IsHero: true }; i++) { session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 }); world.Frames(1); }
        Assert.IsTrue(session.QueryCombatRound() is { Actor.IsHero: true }, "the hero's turn");
        var laid = TalkBack(world, creature);
        Assert.AreEqual(itemPrototype, laid.Kind.Prototype);
        var turn = session.QueryCombatRound()!.Turn;
        for (var i = 0; i < 3000 && session.QueryCombatRound() is { } now && now.Turn < turn + 2; i++)
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (now.Actor?.IsHero == true && combat.HeroIdle) combat.EndSubturn();
            world.Frames(1);
        }
        Assert.IsTrue(session.QueryCombatRound() is { } later && later.Turn >= turn + 2, "the rounds go on without it");
    }

    /// <summary>A follower that went to another map with the hero lies there as its item.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(OwnPrototypes.IlluminatedDecoy, OwnPrototypes.IlluminatedDecoyItem), DataRow(28487, 15232)]
    public void On_another_map_it_goes_back_where_it_stands(int creaturePrototype, int itemPrototype)
    {
        if (Root() is not { } root) return;
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new CellCoord(90226, 84176));
        world.StartAi();
        world.Frames(2);
        var creature = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, creaturePrototype, new(world.MapNumber), new(world.HeroCell.X + 1, world.HeroCell.Y)).Object!.Entity;
        world.SyncCreatedCritters();
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ForceJoinParty(world.Session.Version, creature).Disposition);
        world.Frames(2);
        var home = world.MapNumber;
        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        there.StartAi();
        there.Frames(2);
        var laid = TalkBack(there, creature);
        Assert.AreEqual((itemPrototype, there.MapNumber), (laid.Kind.Prototype, laid.Map.RuntimeMap));
    }
}
