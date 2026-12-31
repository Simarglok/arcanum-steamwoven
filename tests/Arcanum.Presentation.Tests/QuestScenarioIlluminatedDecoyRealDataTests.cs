using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Data.Objects;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Data.Traversal;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The Illuminated Decoy on the installed data (opt-in <c>DAT_ROOT</c>): thrown it follows the hero beyond the follower limit with the light of the Electric Light, on every map and after a load, and it never fights.</summary>
[TestClass]
public sealed class QuestScenarioIlluminatedDecoyRealDataTests
{
    private const string Main = QuestScenarioWindowWalkRealDataTests.Map;
    private const int Arachnid = 28480;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314), Wild = new(1384, 239);

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static int Distance(CellCoord a, CellCoord b) => (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static string Join(QuestWorld world, int prototype, CellCoord at)
    {
        var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), at).Object!.Entity;
        world.SyncCreatedCritters();
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ForceJoinParty(world.Session.Version, made).Disposition);
        return made;
    }

    // The light the client draws for a follower no snapshot lists, stood where its body stands, and what it adds to the ground there.
    private static void AssertLit(QuestWorld world, string decoy, string when)
    {
        world.BindFollowers();
        var group = world.Group()!;
        var companion = group.Companions.Single(c => c.Entity == decoy);
        var light = AreaCritterLights.Visitors(world.Ai.Scene.Npcs, AreaCompanionGroup.WithCarried(world.Ai.Scene.Npcs, group), [], world.Ai.CreatedLit(), []).Single(one => one.Light.Object == companion.Template.Key);
        Assert.AreEqual((CarriedLightRules.Color(CarriedLightSize.ExtraLarge), false), (light.Light.Color, light.Lies), when);
        var pose = group.Poses().Single(p => p.Key == companion.Template.Key);
        var stood = AreaCritterLights.Place(light.Light, pose);
        Assert.AreEqual(world.CellOf(decoy), new CellCoord((int)stood.X, (int)stood.Y), $"{when}: the light stands on its body");
        var lighting = world.Area.Lighting!;
        var frames = new Dictionary<int, StationaryLightFrame> { [CarriedLightRules.ArtNumber] = lighting.CarriedFrame! };
        var dark = new AmbientPair(default, default);
        var (before, after) = (lighting.Local!.LightLevel(stood.X, stood.Y, dark), lighting.Local.WithCarried(frames, [stood]).LightLevel(stood.X, stood.Y, dark));
        Assert.IsTrue(after > before, $"{when}: the ground under it is lit: {before} -> {after}");
    }

    private static CellCoord WalkAway(QuestWorld world)
    {
        var start = world.HeroCell;
        var walked = (from d in new[] { 14, 11, 8 } from s in new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) } select new CellCoord(start.X + s.X * d, start.Y + s.Y * d))
            .Any(to => world.WalkTo(to, 600));
        Assert.IsTrue(walked && Distance(start, world.HeroCell) >= 8, $"the hero walked away: {start} to {world.HeroCell}");
        world.Frames(400);
        return world.HeroCell;
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Thrown_it_follows_the_hero_beyond_the_limit_with_its_light_and_a_save_keeps_both(RuleMode mode)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, default, sector: Town);
        world.UseRules(mode);
        world.StartAi();
        world.Frames(2);
        var session = world.Session;
        var home = world.HeroCell;
        var free = (from dx in new[] { -2, 0, 2 } from dy in new[] { -2, 0, 2 } where (dx, dy) != (0, 0) select new CellCoord(home.X + dx, home.Y + dy))
            .Where(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == CardinalTraversalDisposition.Open).ToArray();
        // More followers than any charisma allows (seven), so an ordinary join would be refused.
        for (var i = 0; i < 7; i++) Join(world, Arachnid, free[i % free.Length]);
        world.Frames(2);
        var items = new AreaPrototypeItems(world.Stack);
        var item = session.CreateGroundItem(session.Version, items.Item(OwnPrototypes.IlluminatedDecoyItem)!.Kind, new SessionMapId(world.MapNumber), session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide).Item!;
        AreaThrownItemRun? run = null;
        for (var seed = 727UL; seed < 740 && run is null; seed++)
        {
            Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(session, item)), "picked up");
            var thrown = world.HeroThrows.Count;
            Assert.IsTrue(world.ThrowItem(item, free[0], seed), "the throw started");
            for (var i = 0; i < 1500 && world.HeroThrows.Count == thrown; i++) world.Frames(1);
            for (var i = 0; i < 1500 && world.ProjectilesInFlight > 0; i++) world.Frames(1);
            run = world.ThrownItemRuns.LastOrDefault(r => r.Item == item);
        }
        Assert.AreEqual(AreaThrownItemOutcome.Applied, run!.Outcome, run.Detail);
        var decoy = run.Critter!;
        Assert.AreEqual(OwnPrototypes.IlluminatedDecoy, session.QueryCreatedObject(decoy)!.Prototype);
        Assert.IsTrue(run.Followed && session.QueryCompanion(decoy).LedByPc && run.Attacks.Count == 0, "it follows, and nobody is drawn to it");
        Assert.IsTrue(!session.QueryPlacedItems().Any(p => p.Entity == item) && !session.QueryPcInventory().Any(i => i.Entity == item), "the item is gone");
        world.Frames(2);
        AssertLit(world, decoy, "thrown");
        var hero = WalkAway(world);
        Assert.IsTrue(Distance(world.CellOf(decoy)!.Value, hero) <= 8, $"it followed: {world.CellOf(decoy)} hero {hero}");
        AssertLit(world, decoy, "after the walk");

        world.SaveAndLoad();
        world.StartAi();
        world.Frames(2);
        Assert.IsTrue(world.Session.QueryCompanion(decoy).LedByPc && world.Session.QueryCreatedObject(decoy)!.Prototype == OwnPrototypes.IlluminatedDecoy, "the load keeps it");
        AssertLit(world, decoy, "loaded");
        Console.WriteLine($"illuminated-decoy mode={mode} point={run.Point} hero={hero} decoy={world.CellOf(decoy)}");
    }

    /// <summary>The item's miss script (point 8: the end of the range, a strike that hit nothing) makes the same follower as its hit script, run by the thrown-item host for an item that landed.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(ScrPoint.Hit), DataRow(ScrPoint.Miss)]
    public void The_hit_and_the_miss_script_make_the_same_follower(int point)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, default, sector: Town);
        world.StartAi();
        world.Frames(2);
        var (session, at) = (world.Session, new CellCoord(world.HeroCell.X + 1, world.HeroCell.Y));
        var prototypes = ContentPrototypes.Open(world.Stack);
        var item = session.CreateGroundItem(session.Version, new AreaPrototypeItems(world.Stack).Item(OwnPrototypes.IlluminatedDecoyItem)!.Kind, new SessionMapId(world.MapNumber), at, world.DropMap(), DropOwner.PcSide).Item!;
        var thrown = new AreaThrownItemWorld(number => CreatedObjectRows.Critter(prototypes.Read, number + AreaPrototypeItems.PrototypeOffset, SessionCreatedObject.CritterPrefix + "1", world.MapNumber, 0, 0).Row is not null, null, () => world.HeroCell)
        { Made = (thing, creature) => OwnPrototypes.Made(prototypes.Read, thing, creature) };
        var run = new AreaThrownItemScripts(session, world.Inventory.ItemScripts(session)!, thrown, world.Use).Run(point, item, at);
        Assert.IsTrue(run is { Outcome: AreaThrownItemOutcome.Applied, Followed: true, Critter: not null }, $"{run.Outcome} {run.Detail}");
        Assert.AreEqual(OwnPrototypes.IlluminatedDecoy, session.QueryCreatedObject(run.Critter!)!.Prototype);
        Assert.IsTrue(session.QueryCompanion(run.Critter!).LedByPc && session.QueryPlacedItems().All(placed => placed.Entity != item));
    }

    [TestMethod, TestCategory("RealData")]
    public void It_goes_to_another_map_with_the_hero_and_shines_there()
    {
        if (Root() is not { } root) return;
        var world = QuestWorld.Open(root, Main, new CellCoord(90226, 84176));
        world.StartAi();
        world.Frames(2);
        var decoy = Join(world, OwnPrototypes.IlluminatedDecoy, new(world.HeroCell.X + 1, world.HeroCell.Y));
        world.Frames(2);
        var home = world.MapNumber;
        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        there.StartAi();
        there.Frames(2);
        AssertLit(there, decoy, "on the other map");
        Assert.IsTrue(there.Session.QueryCompanion(decoy).LedByPc);
    }

    /// <summary>A fight by rounds and one in real time, with an enemy that struck the decoy itself: it takes its turns at once and never raises a fight, runs away or strikes.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true), DataRow(RuleMode.Original, true), DataRow(RuleMode.Steamwoven, false), DataRow(RuleMode.Original, false)]
    public void In_a_fight_it_neither_strikes_nor_flees_nor_holds_the_round(RuleMode mode, bool rounds)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, default, sector: Wild);
        world.UseRules(mode);
        var combat = world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        world.Frames(2);
        var (session, hero) = (world.Session, world.HeroCell);
        var open = new[] { new CellCoord(hero.X + 2, hero.Y), new(hero.X - 2, hero.Y), new(hero.X, hero.Y + 2), new(hero.X, hero.Y - 2) }
            .Where(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == CardinalTraversalDisposition.Open).ToArray();
        var decoy = Join(world, OwnPrototypes.IlluminatedDecoy, open[0]);
        world.Frames(2);
        string? enemy = null;
        foreach (var prototype in world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct())
        {
            if (session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), open[1]).Object is not { } made) continue;
            world.SyncCreatedCritters();
            if (world.Ai.HostileToHero(made.Entity)) { enemy = made.Entity; break; }
            session.DestroyCreatedObject(session.Version, made.Entity);
        }
        Assert.IsNotNull(enemy, "a creature that attacks the hero on sight");
        if (rounds)
        {
            combat.ToggleTurnBased();
            combat.ToggleCombatMode();
            Assert.IsNotNull(session.QueryCombatRound(), $"the round began: {world.TurnBasedNotice} {world.CombatModeNotice}");
        }
        var life = world.Combat.Build(session, decoy).Combat!.Target;
        // The enemy strikes it: the attack event asks it to fight back.
        session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 1 }, new SessionDamageParties(enemy, enemy));
        world.Ai.ScriptAttack(enemy, decoy);
        // The player's order lifts a stop of the session, not the creature's own flag.
        var foe = world.Ai.Scene.Npcs.Single(npc => npc.Entity == enemy).Row.Key;
        var ordered = world.Order(new(CompanionOrderType.Attack, CompanionOrderAddressing.All, []) { Target = world.OrderTarget(foe) });
        Assert.IsTrue(ordered.Outcomes.Any(outcome => outcome.Entity == decoy && !outcome.Locked), $"the order reached it and set it on nobody: {ordered.Disposition} {ordered.Failure} group={world.Group()?.Companions.Count} {string.Join("; ", ordered.Outcomes)}");
        var states = new HashSet<DangerState>();
        int longest = 0, held = 0;
        for (var frame = 0; frame < (rounds ? 3000 : 1200) && (!rounds || session.QueryCombatRound() is { Turn: < 5 }); frame++)
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000 });
            if (session.QueryCombatRound() is { Actor.IsHero: true } && combat.HeroIdle) combat.EndSubturn();
            held = session.QueryCombatRound() is { } now && now.Actor?.Entity == decoy ? held + 1 : 0;
            longest = Math.Max(longest, held);
            world.Frames(1);
            states.Add(session.QueryDanger(decoy).State);
        }
        Console.WriteLine($"illuminated-decoy fight mode={mode} rounds={rounds} states={string.Join(",", states)} longest-turn={longest} frames round={session.QueryCombatRound()?.Turn} hit={world.Ai.TraceOf(decoy)?.Hit}");
        CollectionAssert.AreEqual(new[] { DangerState.None }, states.ToArray(), "it neither fights nor flees");
        Assert.IsNull(world.Ai.TraceOf(decoy)?.Hit);
        Assert.IsTrue(session.QueryCompanion(decoy).LedByPc, "and stays with the hero");
        if (!rounds) return;
        Assert.IsTrue(session.QueryCombatRound() is { Turn: >= 5 }, "the rounds go on");
        Assert.IsTrue(longest < 200, $"its turn is not held up: {longest} frames");
    }
}
