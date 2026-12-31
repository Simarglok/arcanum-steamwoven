using Arcanum.Data.Magic;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Presentation.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4726 scenarios (<c>DAT_ROOT</c>, the game folder): the game-state half of the windowed smoke stage <c>turn-based</c> (ARC-COMBAT-020, -022), headless, over
/// <see cref="AreaHeroCombatHost"/>, the decisions the viewer calls. As the stage, the NPCs' AI steps are held, so an NPC's subturn ends at once. The lamps, the turn-order list and the gauge
/// stay in the windowed stub.
/// </summary>
[TestClass]
public sealed class QuestScenarioTurnBasedRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Start = new(90226, 84176); // Shrouded Hills

    private static string? Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : null;

    private sealed record Scene(QuestWorld World, AreaHeroCombatHost Combat, string Npc, CellCoord Home, CellCoord NpcCell, CellCoord Beside) : IDisposable
    {
        public void Dispose() => World.Dispose();
        public GameSessionOwner Session => World.Session;
        public AreaGridSession Grid => (AreaGridSession)World.Hero.Session!;
        public CellCoord Cell => Grid.State.CommittedCell;
        public SessionCombatRound Round => Session.QueryCombatRound() ?? throw new AssertFailedException("no round");
        public bool HeroTurn => Session.QueryCombatRound() is { Actor.IsHero: true };
        public bool Walking => World.Actions.Runs.WalkRun is not null || World.Actions.RouteFollowing;

        public CellCoord WorldOf(CellCoord chart) => World.Chart.ToWorld(chart) is var at ? new(checked((int)at.X), checked((int)at.Y)) : default;

        public void Until(Func<bool> done, int limit, string what)
        {
            for (var i = 0; !done(); i++)
            {
                Assert.IsTrue(i < limit, $"{what} within {limit} frames (round {Session.QueryCombatRound()}, {Combat.HeroIdle}, {World.TurnBasedNotice}, {World.CombatModeNotice})");
                World.Frames(1);
            }
        }

        public void Stands()
        {
            World.Frames(2); // the press's run starts with the next frame
            Until(() => !Walking && Grid.State.Phase == MovementPhase.Settled && !World.Actions.Adapter.Turning, 600, "the hero stands");
        }

        /// <summary>The hero's subturn, its turn set observed now: with the NPCs held (<see cref="QuestWorld.NpcsAct"/>) the round's step has no AI host, whose late observation would interrupt the hero's walk.</summary>
        public void Subturn(string what)
        {
            Until(() => HeroTurn && Combat.HeroIdle, 80, what);
            World.Ai.ObserveRound();
        }

        /// <summary>Why the last walk stopped.</summary>
        public string Why => $"{World.TurnBasedNotice}; route {World.Actions.FollowedRoute?.Status} {World.Actions.FollowedRoute?.StopReason}; last step {(Grid.LastAdvance?.AreaEvidence.LastOrDefault() is { } e ? $"{e.Key.From}->{e.Key.To} {e.Assessment.ReasonCode} {e.Live?.ReasonCode}" : "none")}; charges {string.Join(',', World.Charges.TakeLast(3))}";

        /// <summary>ARC-COMBAT-5524: the end of a straight line of <paramref name="steps"/> cells from the hero that the grid admits now, living critters included (the hero is in combat mode).</summary>
        public CellCoord Row(int steps)
        {
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var (cell, open) = (Cell, 0);
                for (; open < steps && RoutePlanner.Neighbor(cell, direction) is var next && Grid.StepOpen(cell, next); open++) cell = next;
                if (open == steps) return cell;
            }
            throw new AssertFailedException($"no open row of {steps} cells from {Cell}");
        }

        /// <summary>The nearest cell the walk's planner hands to the route follower, with a way there.</summary>
        public CellCoord FarGoal()
        {
            var route = World.Actions.RouteOf(Grid)!;
            for (var distance = 6; distance <= 60; distance++)
                foreach (var direction in Enum.GetValues<NeighborDirection>())
                {
                    var cell = Cell;
                    for (var i = 0; i < distance; i++) cell = RoutePlanner.Neighbor(cell, direction);
                    if (route.PlanWalk(Cell, cell, false).Far && Reached(cell)) return cell;
                }
            throw new AssertFailedException($"no far goal from {Cell}");
        }

        /// <summary>A cell for the hero and one for its target with a way around something: the attack's planner reaches the target, the walk's (a smaller budget, to the cell before it) does not.</summary>
        public (CellCoord Hero, CellCoord Target) FarApproach()
        {
            var (route, home) = (World.Actions.RouteOf(Grid)!, Cell);
            var source = World.Actions.RouteSource(Grid);
            for (var i = 0; i < 41 * 41; i++)
            {
                var hero = new CellCoord(home.X + i % 41 - 20, home.Y + i / 41 - 20);
                if (!Grid.Snapshot.IsAdmitted(World.Chart.ToWorld(hero))) continue;
                for (var j = 0; j < 17 * 17; j++)
                {
                    var target = new CellCoord(hero.X + j % 17 - 8, hero.Y + j / 17 - 8);
                    if (target != hero && Grid.Snapshot.IsAdmitted(World.Chart.ToWorld(target)) && RoutePlanner.PlanApproach(source, hero, target) is { Outcome: RouteOutcome.Found, Target: var cell } && route.PlanWalk(hero, cell, false).Far)
                        return (hero, target);
                }
            }
            throw new AssertFailedException($"no far approach near {home}");
        }

        // A corridor to the cell exists: the follower's first advance plans it.
        private bool Reached(CellCoord cell)
        {
            var route = World.Actions.RouteOf(Grid)!;
            route.SetTarget(cell, World.Actions.Now);
            _ = route.Next(Grid.State, World.Actions.Now);
            var found = route.RemainingSegment.Count > 3;
            route.Stop(World.Actions.Now, "TEST_PROBE");
            return found;
        }

        /// <summary>The end of the longest open straight line of up to <paramref name="steps"/> cells from the hero (at least two, never the NPC's cell).</summary>
        public CellCoord Far(int steps)
        {
            var from = Cell;
            var npc = World.Chart.ToChart(new(NpcCell.X, NpcCell.Y));
            var (best, length) = (from, 0);
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var cell = from;
                var reached = 0;
                for (; reached < steps; reached++)
                {
                    if (new AreaRouteSource(Grid.Snapshot, Grid.Chart).Assess(cell, direction) != RouteStepVerdict.Open || RoutePlanner.Neighbor(cell, direction) == npc) break;
                    cell = RoutePlanner.Neighbor(cell, direction);
                }
                if (reached > length) (best, length) = (cell, reached);
            }
            Assert.IsTrue(length >= Math.Min(steps, 2), $"an open straight line from {from}: {length} of {steps} cells");
            return best;
        }
    }

    private static Scene? Open()
    {
        if (Root() is not { } root) return null;
        var world = QuestWorld.Open(root, Map, Start);
        var combat = world.StartRound();
        world.StartKnockdown();
        world.NpcsAct = false; // as the windowed stage: without the AI host an NPC's subturn ends at once
        world.StartAi();
        world.Frames(5);
        var home = world.HeroCell;
        var npcs = world.Session.QueryMapInventory(new SessionMapId(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Where(h => !world.Removed(h.Entity))
            .Select(h => (h.Entity, Build: world.Combat.Build(world.Session, world.MapNumber, h.Entity), Cell: world.CellOf(h.Entity)))
            .Where(c => c.Build.Combat is not null && world.Session.QueryLife(c.Build.Combat.Target).View?.Status is { IsDead: false, IsUnconscious: false, IsActive: true } && c.Cell is { } at && Math.Max(Math.Abs(at.X - home.X), Math.Abs(at.Y - home.Y)) <= 25)
            .OrderBy(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        // The first NPC (weakest first) the hero can walk next to from a cell at least three cells away.
        foreach (var npc in npcs)
        {
            var at = npc.Cell!.Value;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var beside = new CellCoord(at.X + dx, at.Y + dy);
                var start = new CellCoord(at.X + 3 * dx, at.Y + 3 * dy);
                if (!world.Actions.Place(start) || !world.WalkTo(beside, 400) || world.HeroCell != beside || !world.Actions.Place(start)) continue;
                world.Frames(2);
                // A hostile neighbour would keep the hero in combat mode (the exit gate): a peaceful one is wanted.
                if (combat.HeroInCombatMode || world.Ai.CombatThreats().Count > 0 || world.Removed(npc.Entity))
                {
                    if (combat.HeroInCombatMode) combat.ToggleCombatMode();
                    continue;
                }
                return new(world, combat, npc.Entity, start, at, beside);
            }
        }
        Assert.Fail($"an NPC the hero can stand near and next to ({npcs.Length} candidates)");
        return null;
    }

    [TestMethod, TestCategory("RealData")]
    public void A_right_release_keeps_combat_mode_while_walking_leaves_it_standing_never_enters_it_and_ends_prowling()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);

        combat.ToggleCombatMode();
        Assert.IsTrue(combat.HeroInCombatMode && scene.Session.QueryCombatRound() is null, $"R entered combat mode in real time: {world.CombatModeNotice}");
        var goal = scene.WorldOf(scene.Far(6));
        Assert.AreEqual(HeroRequestOutcome.Done, combat.AnotherHasTheTurn ? HeroRequestOutcome.Ignored : world.PressCell(goal));
        scene.Until(() => scene.Grid.State.Phase != MovementPhase.Settled, 30, "the hero is mid-step on its walk");
        Assert.IsTrue(scene.Walking, "the hero walks");
        var walking = scene.Cell;
        var side = world.Hero.State.Facing == 3 ? 5 : 3;
        world.RightRelease(scene.WorldOf(side == 3 ? new(walking.X, walking.Y + 5) : new(walking.X + 5, walking.Y)));
        Assert.IsTrue(combat.HeroInCombatMode, "a right release while the hero walks keeps combat mode");
        Assert.IsNull(world.Actions.Runs.WalkRun, "the release's level-3 interrupt ended the walk's run");
        scene.Stands();
        world.Frames(1);
        Assert.AreEqual(side, world.Hero.State.Facing, "the walking hero turned toward the pointer after it stood");

        var standing = scene.Cell;
        var (pointer, wanted) = world.Hero.State.Facing == 3 ? (new CellCoord(standing.X + 3, standing.Y), 5) : (new CellCoord(standing.X, standing.Y + 3), 3);
        world.RightRelease(scene.WorldOf(pointer));
        Assert.IsFalse(combat.HeroInCombatMode, $"a right release of a standing hero left combat mode: {world.CombatModeNotice}");
        scene.Stands();
        Assert.AreEqual(wanted, world.Hero.State.Facing, "the hero turned toward the pointer");
        world.RightRelease(scene.WorldOf(standing with { Y = standing.Y + 3 }));
        Assert.IsFalse(combat.HeroInCombatMode, "a right release does not enter combat mode");
        scene.Stands();

        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ToggleHeroConcealment(scene.Session.Version).Disposition);
        Assert.IsTrue(scene.Session.IsConcealed(SessionCombatant.Hero), "the hero prowls");
        world.RightRelease(scene.WorldOf(standing with { X = standing.X + 3 }));
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Hero), "a right release ended prowling");
    }

    // ARC-MAGIC-5564 (SPM6): a cast refused at its goal's start and an item's spell refused at its cursor each give one line in Steamwoven and none in Original; a script's cast by the hero gives none.
    [TestMethod, TestCategory("RealData")]
    public void A_cast_refused_for_action_points_gives_one_line_in_Steamwoven_and_none_in_Original_or_for_a_script()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        world.UseSpells();
        Assert.IsTrue(world.Actions.Place(scene.Beside), "next to the NPC (a clear line of fire)");
        world.Frames(2);
        var spell = world.SpellRecords.First(r => r is not null && r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled && r.Areas.Length > 0
            && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets)).Data.Number;
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();

        // The hero's next subturn with every point spent.
        void Spend()
        {
            scene.Until(() => scene.HeroTurn && scene.Round.ActionPoints > 0 && combat.HeroIdle, 80, "the hero's subturn");
            Assert.IsTrue(combat.ChargeAction(scene.Round.ActionPoints, "spend") && scene.HeroTurn && scene.Round.ActionPoints == 0, $"no points left on the hero's subturn: {scene.Round}");
        }
        int Refused(bool byScript)
        {
            Spend();
            var before = world.ActionPointRefusals.Count;
            var cast = world.HeroCast(spell, scene.Npc, SpellLocation.None, byScript: byScript);
            Assert.IsTrue(cast.Run is not null, $"the run was made: {cast.Why}");
            scene.Until(() => !world.HeroCasting, 40, "the refused goal ended");
            Assert.IsTrue(world.HeroCastTrace.Any(line => line.Contains($"goal-refused run={cast.Run} outcome=NoActionPoints", StringComparison.Ordinal)), "the goal was refused for its points: " + string.Join(" | ", world.HeroCastTrace.TakeLast(4)));
            return world.ActionPointRefusals.Count - before;
        }
        Assert.AreEqual(1, Refused(byScript: false), "Steamwoven, the player's cast");
        Assert.AreEqual(AreaSpellCasting.ActionPointRefusal(GameRules.Steamwoven.Interface, world.SpellRecords[spell]), world.ActionPointRefusals[^1]);
        Assert.AreEqual(0, Refused(byScript: true), "a script's cast by the hero");

        // The item cursor (0x4EE060): a wielded weapon's spell is a cast; a trap device is not.
        bool Castable(int value) => value >= 0 && value < world.SpellRecords.Length && world.SpellRecords[value] is { } r && !r.Data.IsTechnology && r.Data.Enabled
            && r.Areas.Length > 0 && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && !SpellUiRules.TargetsInventory(r.Areas[0].Targets);
        var prototype = world.WeaponSpells(Castable).Prototype;
        var weapon = world.Give(prototype, new SessionItemKind(SessionItemType.Weapon, prototype, 1, 1));
        var trap = world.Give(15100);
        int Aimed(string item)
        {
            Spend();
            var before = world.ActionPointRefusals.Count;
            world.AimLive.WindowIsOpen = true;
            world.ItemAim.Open(item, world.Inventory.UseFacts(world.Session, item, null)!);
            Assert.IsTrue(world.ItemAim.Current is null && world.ItemAim.Last!.EndsWith("not enough action points", StringComparison.Ordinal), $"the item cursor was refused: {world.ItemAim.Last}");
            combat.EndSubturn();
            return world.ActionPointRefusals.Count - before;
        }
        Assert.AreEqual(1, Aimed(weapon), "Steamwoven, an item's spell");
        Assert.AreEqual(0, Aimed(trap), "a trap device casts nothing");

        // The use itself (0x462CC0) plays the slot-0 cast at once, outside the hero's casting goal.
        int Used(string item)
        {
            Spend();
            var before = world.ActionPointRefusals.Count;
            world.ItemAim.Use(item, world.Inventory.UseFacts(world.Session, item, null)!, scene.Npc, null);
            Assert.IsFalse(scene.HeroTurn && scene.Round.ActionPoints > 0, "the refused goal ended the subturn");
            return world.ActionPointRefusals.Count - before;
        }
        Assert.IsTrue(Castable(world.AimLive.ItemSpells(weapon)!.Spells[0]), "the weapon's slot-0 spell is cast at a target");
        Assert.AreEqual(1, Used(weapon), "Steamwoven, the use of an item");

        scene.Session.SelectRules(RuleMode.Original);
        Assert.AreEqual(0, Used(weapon), "Original, the use of an item");
        Assert.AreEqual(0, Refused(byScript: false), "Original, the player's cast");
        Assert.AreEqual(0, Aimed(weapon), "Original, an item's spell");
        scene.Session.SelectRules(RuleMode.Steamwoven);
    }

    // Ledger R6263: a Shift use out of reach in the hero's own turn of a real round.
    [TestMethod, TestCategory("RealData")]
    public void A_shift_use_out_of_reach_costs_the_turn_under_Original_only()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        var cell = world.HeroCell;
        long Away(AreaInventoryTarget thing) => Math.Max(Math.Abs(thing.Row.WorldX!.Value - (long)cell.X), Math.Abs(thing.Row.WorldY!.Value - (long)cell.Y));
        var things = world.Containers().Where(thing => Away(thing) > 3).OrderBy(Away).ToArray();
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            scene.Session.SelectRules(mode);
            // The nearest container more than its use range away that the hero can reach: one with no way there keeps the turn in both.
            var refused = false;
            world.Actions.NoWalkEnds.Clear();
            foreach (var thing in things)
            {
                scene.Subturn("the hero's subturn");
                var (starts, points) = (scene.Session.QueryCombatSubturnStarts(), scene.Round.ActionPoints);
                if (world.ClickContainer(thing, shift: true).Outcome != HeroRequestOutcome.Done) continue;
                scene.Until(() => world.Actions.Runs.UseRun is null, 60, "the order ended");
                refused = world.Actions.NoWalkEnds.Contains(thing.Entity);
                if (!refused) continue;
                Assert.AreEqual(cell, world.HeroCell, "no step");
                Assert.AreEqual(mode == RuleMode.Original, scene.Session.QueryCombatSubturnStarts() > starts, $"{mode}: the turn passed on");
                if (mode == RuleMode.Steamwoven) Assert.AreEqual((true, points), (scene.HeroTurn, scene.Round.ActionPoints), "the turn and its points are kept");
                break;
            }
            Assert.IsTrue(refused, $"{mode}: a container out of reach in {things.Length}");
        }
    }

    // Ledger R6302: an item whose spell reaches less far than its target, and one that is never used from afar, in the hero's own turn of a real round.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    public void An_item_used_with_shift_out_of_reach_stays_unused_and_costs_the_turn_under_Original_only(RuleMode mode, bool magic)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        world.UseSpells();
        // A potion for somebody else, which reaches 2 tiles, or a trap device, which has to be set from beside its target.
        bool Short(int value) => value >= 0 && value < world.SpellRecords.Length && world.SpellRecords[value] is { } r && r.Data.Enabled && r.Data.Range < 10 && r.Areas.Length > 0
            && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && !SpellUiRules.TargetsInventory(r.Areas[0].Targets);
        string Potion()
        {
            foreach (var number in Enumerable.Range(10079, 100))
                if (world.Barter.Prototype(number) is { Item: { SpellManaStore: not 0 } food } fields && fields.Object.Type == SessionItemSpells.FoodType && (food.Flags & AreaItemUseFacts.NeedsTargetFlag) != 0 && Short(food.Spells[0]))
                    return world.Give(number, new SessionItemKind(SessionItemType.Food, number, fields.Object.Name, fields.Object.Description));
            throw new AssertFailedException("no installed potion with a short reach");
        }
        var item = magic ? Potion() : world.Give(15100);
        var reach = magic ? world.SpellRecords[world.AimLive.ItemSpells(item)!.Spells[0]].Data.Range : 1;
        var stands = from distance in Enumerable.Range(reach + 1, 5) from i in Enumerable.Range(0, 8)
            select new CellCoord(scene.NpcCell.X + distance * new[] { -1, 0, 1, 1, 1, 0, -1, -1 }[i], scene.NpcCell.Y + distance * new[] { -1, -1, -1, 0, 1, 1, 1, 0 }[i]);
        scene.Session.SelectRules(mode);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        // The first cell with a way to the NPC: an order with none ends without the refusal of a step.
        foreach (var stand in stands)
        {
            scene.Subturn("the hero's subturn");
            if (!world.Actions.Place(stand)) continue;
            world.Frames(2);
            scene.Subturn("the hero's subturn");
            world.AimLive.WindowIsOpen = true;
            world.ItemAim.Open(item, world.Inventory.UseFacts(world.Session, item, null)!);
            Assert.IsNotNull(world.ItemAim.Current, world.ItemAim.Last);
            var (starts, points) = (scene.Session.QueryCombatSubturnStarts(), scene.Round.ActionPoints);
            world.ItemAim.Apply(world.ItemAim.Current!, scene.Npc, SpellLocation.None, ctrl: false, shift: true);
            Assert.AreEqual(GoalType.UseItem, world.Actions.Runs.ItemUseRun?.Bottom.Goal, world.ItemAim.Last);
            scene.Until(() => world.Actions.Runs.ItemUseRun is null, 60, "the order ended");
            Assert.AreEqual((true, stand), (world.Held().Contains(item), world.HeroCell), "the item is kept and no step taken");
            Assert.IsNull(world.AimLive.LastUse, "the item was not used");
            var refused = world.ItemAim.Last!.Contains("not in reach", StringComparison.Ordinal);
            Assert.AreEqual(refused && mode == RuleMode.Original, scene.Session.QueryCombatSubturnStarts() > starts, "the turn passed on");
            if (!refused) continue;
            if (mode == RuleMode.Steamwoven) Assert.AreEqual((true, points), (scene.HeroTurn, scene.Round.ActionPoints), "the turn and its points are kept");
            return;
        }
        Assert.Fail($"no cell more than {reach} tiles from the NPC with a way to it");
    }

    // GT148, ledger R6263: a Shift click on a walk of the route follower in the hero's own turn of a real round, and outside a round, where the click's own goal takes the walk's place.
    [TestMethod, TestCategory("RealData")]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void A_shift_click_stops_a_far_walk_at_the_end_of_its_tile(bool inRound, bool attack)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        if (inRound)
        {
            combat.ToggleTurnBased();
            combat.ToggleCombatMode();
            scene.Subturn("the hero's subturn");
        }
        var npc = world.Combat.Target(scene.Session, scene.Npc)!;
        if (attack)
        {
            var (stand, target) = scene.FarApproach();
            Assert.IsTrue(world.Actions.Place(scene.WorldOf(stand)), "the hero's cell");
            StringAssert.Contains(world.Ai.PlaceTeleported(scene.Npc, scene.WorldOf(target)), "->", "the NPC moved");
            world.Frames(2);
            npc = world.Combat.Target(scene.Session, scene.Npc)!;
            Assert.IsNotNull(world.AttackCritter(npc), "the attack started");
        }
        else Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(scene.FarGoal())));
        var from = scene.Cell;
        scene.Until(() => scene.Cell != from && scene.Grid.State.Segment is not null, 200, "the far walk is on its way");
        var frames = world.Session.QueryGoals().MainRunOf(AreaHeroRunsHost.Hero)!.Frames;
        Assert.IsTrue(frames.Any(f => (f.Flags & Arcanum.Simulation.Goals.GoalFrameFlags.RouteFollow) != 0), "the route follower walks it");
        var entered = scene.Grid.State.Segment!.To;
        var points = inRound ? scene.Round.ActionPoints : 0;
        var walked = new AreaStepCell(world.HeroCell.X, world.HeroCell.Y);
        world.Actions.FarGoal = (walked, walked); // as after a window move: the next one would hand the goal on
        world.AttackCritter(npc, shift: true);
        if (inRound)
        {
            // A second click before the tile ends only adds its flags, as on a near walk.
            world.Frames(2);
            Assert.IsNotNull(scene.Grid.State.Segment, "the tile is still under way");
            Assert.IsNull(world.AttackCritter(npc), "no new order");
        }
        scene.Until(() => scene.Grid.State.Phase == MovementPhase.Settled && !scene.Walking && world.Actions.Runs.AttackRun is null, 200, "the walk ended");
        world.Frames(30);
        Assert.AreEqual(entered, scene.Cell, $"the hero stands on the tile it was entering: {scene.Why}");
        Assert.IsNull(world.Actions.FarGoal, "no window move hands the goal on");
        if (inRound) Assert.AreEqual((true, points), (scene.HeroTurn, scene.Round.ActionPoints), "the turn stays and no further tile is paid");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_round_charges_the_walk_and_the_attack_passes_the_turn_and_ends_with_the_setting_or_the_combat_mode()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);

        Assert.IsTrue(!combat.HeroInCombatMode && scene.Session.QueryCombatRound() is null, $"the hero starts out of combat mode: {world.CombatModeNotice}");
        combat.ToggleTurnBased(); // Space out of combat mode: the setting only
        Assert.IsTrue(world.TurnBasedSetting && scene.Session.QueryCombatRound() is null, $"Space turned the setting on without a round: {world.TurnBasedNotice}");
        combat.ToggleCombatMode(); // R: combat mode and round 1, the party goes last
        var participant = SessionCombatant.Critter(scene.Npc);
        Assert.IsTrue(combat.HeroInCombatMode && scene.Session.QueryCombatRound() is { Turn: 1 } first && first.Participants.Contains(participant), $"R began round 1 with the NPC {scene.Npc}: {world.CombatModeNotice}, participants {string.Join(',', (scene.Session.QueryCombatRound()?.Participants ?? []).Select(p => p.Entity is null ? "hero" : p.Entity[..10] + world.CellOf(p.Entity)))}");
        var clock = scene.Session.QueryClockSnapshot().GameTimestampMs;
        scene.Until(() => scene.HeroTurn, 40, "the hero's subturn");
        var grant = scene.Round.ActionPoints;
        Assert.IsTrue(grant >= TurnBasedRules.MinActionPoints, $"the hero's grant {grant}");
        Assert.AreEqual(0, combat.PendingCost);

        // One walk step costs 2, and the charge stores its cost as the pending one.
        var step = scene.Far(1);
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(step)));
        scene.Stands();
        Assert.AreEqual(step, scene.Cell, $"the hero walked one cell: {world.TurnBasedNotice}, charges {string.Join(',', world.Charges)}, ap {scene.Round.ActionPoints}/{grant}, turn {scene.Round.Actor}, stop {world.Actions.FollowedRoute?.Status} {world.Actions.FollowedRoute?.StopReason}");
        Assert.IsTrue(scene.HeroTurn && scene.Round.ActionPoints == grant - TurnBasedRules.WalkStepCost, $"the step cost 2: {grant} -> {scene.Round.ActionPoints}");
        Assert.AreEqual(TurnBasedRules.WalkStepCost, combat.PendingCost);

        // E: the subturn ends, round 2 one game second later with the points granted again and no pending cost.
        combat.EndSubturn();
        // Another participant holds the turn until a frame ends its subturn: the world takes no press of the hero meanwhile.
        Assert.IsTrue(combat.AnotherHasTheTurn, $"E passed the turn on: {world.TurnBasedNotice}");
        Assert.AreEqual(HeroRequestOutcome.Ignored, world.PressCell(scene.WorldOf(scene.Far(6))), "a press on an NPC's subturn is ignored");
        Assert.IsFalse(scene.Walking);
        scene.Until(() => scene.HeroTurn && scene.Round.Turn == 2, 40, "round 2 reached the hero");
        Assert.AreEqual(grant, scene.Round.ActionPoints);
        Assert.AreEqual(clock + TurnBasedRules.RoundGameTimeMs, scene.Session.QueryClockSnapshot().GameTimestampMs, "one game second per round");
        combat.NoteSubturn(scene.Round);
        Assert.AreEqual(0, combat.PendingCost, "the new subturn cleared the pending cost");

        // Next to the NPC an attack charges its cost at its start.
        Assert.IsTrue(world.Actions.Place(scene.Beside), "a cell next to the NPC");
        world.Frames(2);
        var npc = world.Combat.Target(scene.Session, scene.Npc)!;
        var cost = TurnBasedRules.AttackCost(scene.Session.QueryHeroAttack()!.WeaponSpeed);
        // ARC-UI-1114: the attack hover next to the NPC previews the attack alone; from further off the steps to it are added (the viewer's own preview).
        var ap = scene.Round.ActionPoints;
        Assert.IsTrue(world.Map.TryGetRow(scene.Npc, out var stands), "the NPC's map row");
        combat.PreviewHover(AreaHoverAction.Attack, stands, null, alwaysRun: false);
        Assert.IsTrue(combat.PendingCost == cost && scene.Round.ActionPoints == ap, $"the attack hover stored the attack's cost {cost} and charged nothing: {combat.PendingCost}, ap {ap} -> {scene.Round.ActionPoints}");
        Assert.IsTrue(world.Actions.Place(new(scene.NpcCell.X + 3 * (scene.Beside.X - scene.NpcCell.X), scene.NpcCell.Y + 3 * (scene.Beside.Y - scene.NpcCell.Y))), "three cells from the NPC");
        combat.PreviewHover(AreaHoverAction.WalkToAttack, stands, null, alwaysRun: false);
        Assert.AreEqual(cost + 2 * TurnBasedRules.WalkStepCost, combat.PendingCost, "the attack and two steps to a cell next to the NPC");
        // ARC-DEV-4809: an NPC that has left its map-data cell is measured to where it stands.
        Assert.IsTrue(world.Actions.Place(scene.Beside), "back next to the NPC");
        var away = new CellCoord(2 * scene.NpcCell.X - scene.Home.X, 2 * scene.NpcCell.Y - scene.Home.Y); // three cells beyond the NPC, seen from where the hero started
        StringAssert.Contains(world.Ai.PlaceTeleported(scene.Npc, away), "->", "the NPC moved");
        Assert.AreNotEqual(scene.NpcCell, world.CellOf(scene.Npc), "the NPC stands off its map-data cell");
        combat.PreviewHover(AreaHoverAction.WalkToAttack, stands, null, alwaysRun: false);
        Assert.AreEqual(cost + 3 * TurnBasedRules.WalkStepCost, combat.PendingCost, "the attack and three steps to a cell next to where the NPC stands now");
        StringAssert.Contains(world.Ai.PlaceTeleported(scene.Npc, scene.NpcCell), "->", "the NPC moved back");
        world.Frames(2);
        Assert.IsNotNull(world.AttackCritter(npc, shift: true), "the click started the attack goal");
        scene.Until(() => world.Charges.Any(c => c.What == "attack"), 200, "the attack started");
        var attack = world.Charges.Last(c => c.What == "attack");
        Assert.IsTrue(attack.Cost == cost && AreaTurnBased.Proceeds(attack.Charge), $"the attack charged {cost}: {attack}");
        world.CancelAttack();
        scene.Until(() => combat.HeroIdle, 200, "the attack ended");

        // A long walk spends the rest, overexerts and is refused: the turn passes on.
        if (!scene.HeroTurn) scene.Until(() => scene.HeroTurn, 40, "the hero's subturn");
        var turn = scene.Round.Turn;
        // With 3 points left the walk's first step is paid, its second overexerts and the third is refused (a pickup costs 1 point).
        while (scene.Round.ActionPoints > 3) Assert.IsTrue(combat.ChargeAction(TurnBasedRules.PickUpCost, "pickup") && scene.HeroTurn, "a pickup's point");
        var fatigue = scene.Session.QueryHeroLife()!.Record.State.FatigueDamage;
        var overexertedBefore = world.Charges.Count(c => c.Charge == AreaHeroCharge.Overexerted);
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(scene.Far(4))));
        scene.Stands();
        var refused = world.Charges.LastOrDefault(c => c.What == "step");
        Assert.AreEqual(AreaHeroCharge.Refused, refused.Charge, $"the walk was refused: {refused}");
        Assert.AreEqual("ROUTE_STOPPED_BY_TURN_BASED", world.Actions.FollowedRoute?.StopReason, "the refusal stopped the walk");
        scene.Until(() => scene.HeroTurn && scene.Round.Turn == turn + 1, 40, "the refusal passed the turn on");
        Assert.AreEqual(1, world.Charges.Count(c => c.Charge == AreaHeroCharge.Overexerted) - overexertedBefore, "one overexertion");
        Assert.IsTrue(scene.Session.QueryHeroLife()!.Record.State.FatigueDamage > fatigue, "the overexertion took fatigue");

        // Space off: the round ends, combat mode stays, and the clock flows again, so the event pump recovers the fatigue.
        combat.ToggleTurnBased();
        Assert.IsTrue(!world.TurnBasedSetting && scene.Session.QueryCombatRound() is null && combat.HeroInCombatMode, $"Space ended the round: {world.TurnBasedNotice}");
        var damage = scene.Session.QueryHeroLife()!.Record.State.FatigueDamage;
        Assert.IsTrue(damage > 0 && scene.Session.QueryEvents().Any(e => e.Kind == SessionEventKinds.HeroFatigue), $"the fatigue recovery is on the queue ({damage})");
        for (var i = 0; i < 1000 && scene.Session.QueryHeroLife()!.Record.State.FatigueDamage >= damage; i++) world.Driver.Frame.Jump(10_000);
        Assert.IsTrue(scene.Session.QueryHeroLife()!.Record.State.FatigueDamage < damage, "the event pump recovered fatigue");
        combat.ToggleCombatMode();
        Assert.IsFalse(combat.HeroInCombatMode, "R left combat mode");

        // On the hero's own subturn a right release leaves combat mode, which ends the round.
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        scene.Until(() => scene.HeroTurn && combat.HeroIdle, 40, "a new round reached the idle hero's subturn");
        world.RightRelease(scene.WorldOf(scene.Cell with { Y = scene.Cell.Y + 3 }));
        Assert.IsTrue(!combat.HeroInCombatMode && scene.Session.QueryCombatRound() is null, $"a right release left combat mode and ended the round: {world.CombatModeNotice}");
    }

    // ARC-COMBAT-5524 (0x42E9B0 with 0x4B8040, GT230): the hero's walk under Fast Turn Based over the real map: the tiles at once with their action points, the stop at the points' end, and a save on either side of it.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void Fast_turn_based_carries_the_hero_over_the_tiles_at_once(RuleMode mode)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        scene.Session.SelectRules(mode);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        scene.Subturn( "the hero's subturn");

        // Without the option the walk plays its steps.
        var (from, points) = (scene.Cell, scene.Round.ActionPoints);
        var goal = scene.Row(3);
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
        scene.Until(() => scene.Grid.State.Phase != MovementPhase.Settled, 60, "a step is played");
        scene.Stands();
        Assert.AreEqual((goal, points - 3 * TurnBasedRules.WalkStepCost), (scene.Cell, scene.Round.ActionPoints), scene.Why);
        Assert.IsTrue(world.Actions.Place(scene.WorldOf(from)));
        world.Frames(2);
        combat.EndSubturn();
        scene.Subturn( "the hero's next subturn");

        world.Actions.FastTurnBased = true;
        points = scene.Round.ActionPoints;
        var directory = Directory.CreateTempSubdirectory("arc5524");
        try
        {
            var before = world.QuickSave(directory.FullName);
            var played = false;
            Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
            for (var i = 0; i < 6; i++) { world.Frames(1); played |= scene.Grid.State.Phase != MovementPhase.Settled; }
            Assert.AreEqual((goal, points - 3 * TurnBasedRules.WalkStepCost), (scene.Cell, scene.Round.ActionPoints), "three tiles and their points: " + scene.Why);
            Assert.IsFalse(played, "no step is played");
            Assert.AreEqual(mode == RuleMode.Original ? 1 : 0, world.Actions.Runs.Jumps);
            Assert.AreEqual(RoutePlanner.Toward(from, goal), scene.Grid.State.Facing, "the facing of the last step");
            Assert.AreEqual(scene.WorldOf(goal), scene.Session.QueryActor().Cell, "the session's place");
            Assert.IsTrue(combat.HeroIdle && scene.HeroTurn, "the turn stays the hero's");

            var after = world.QuickSave(directory.FullName);
            world.Load(after);
            Assert.AreEqual((scene.WorldOf(goal), points - 3 * TurnBasedRules.WalkStepCost), (world.HeroCell, world.Session.QueryCombatRound()!.ActionPoints), "a save after the jump");
        }
        finally { directory.Delete(recursive: true); }
    }

    // ARC-COMBAT-5524: the last point ends the row, and the round's own completion passes the turn once.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_fast_walk_ends_with_the_action_points_and_the_turn_passes_once(RuleMode mode)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        scene.Session.SelectRules(mode);
        world.Actions.FastTurnBased = true;
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        scene.Subturn( "the hero's subturn");
        while (scene.Round.ActionPoints > 4) Assert.IsTrue(combat.ChargeAction(TurnBasedRules.PickUpCost, "pickup") && scene.HeroTurn);
        var (from, goal, turn) = (scene.Cell, scene.Row(4), scene.Round.Turn);
        Assert.IsTrue(RoutePlanner.Toward(from, goal) is var way && goal != from, $"{way}");
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
        scene.Until(() => scene.HeroTurn && scene.Round.Turn == turn + 1, 80, "the spent turn passed on, one round further");
        Assert.AreEqual(RoutePlanner.Neighbor(RoutePlanner.Neighbor(from, way), way), scene.Cell, "two tiles for four points");
    }

    // ARC-COMBAT-5524 (B1): a covered tile's script: each one in Steamwoven, the end tile's alone in Original.
    [TestMethod, TestCategory("RealData")]
    public void A_fast_walk_enters_every_tile_in_Steamwoven_and_the_last_in_Original()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        world.Actions.FastTurnBased = true;
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        scene.Subturn( "the hero's subturn");
        var (from, goal) = (scene.Cell, scene.Row(3));
        var stepped = world.Actions.Runs.WalkSteps;
        // The row's middle tiles with a script of the map's data (the first Shrouded Hills row has one) ran it, or did not.
        var way = RoutePlanner.Toward(from, goal);
        var middle = new[] { RoutePlanner.Neighbor(from, way), RoutePlanner.Neighbor(RoutePlanner.Neighbor(from, way), way) }.Select(scene.WorldOf).ToArray();
        int Scripts() => world.Log.Events.Count(e => middle.Any(m => e.Event.ToString().Contains($"tile-script pc {m.X},{m.Y} ", StringComparison.Ordinal)));
        var ran = Scripts();
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
        world.Frames(6);
        Assert.AreEqual((goal, 3, 0), (scene.Cell, world.Actions.Runs.WalkSteps - stepped, world.Actions.Runs.Jumps), "three entered steps: " + scene.Why);
        Assert.IsTrue(Scripts() > ran, "a middle tile's script ran in Steamwoven");

        scene.Session.SelectRules(RuleMode.Original);
        combat.EndSubturn();
        scene.Subturn("a subturn in Original");
        Assert.IsTrue(world.Actions.Place(scene.WorldOf(from)));
        world.Frames(2);
        ran = Scripts();
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
        world.Frames(6);
        Assert.AreEqual((goal, 1, ran), (scene.Cell, world.Actions.Runs.Jumps, Scripts()), "one jump past the script");

        // A trap noticed on the second tile stops the row before it, paid in Original alone (B3).
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            scene.Session.SelectRules(mode);
            combat.EndSubturn();
            scene.Subturn( "the next subturn");
            Assert.IsTrue(world.Actions.Place(scene.WorldOf(from)));
            world.Frames(2);
            var points = scene.Round.ActionPoints;
            var first = RoutePlanner.Neighbor(from, way);
            world.Actions.NoticedTraps.Add(RoutePlanner.Neighbor(first, way));
            Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
            world.Frames(6);
            Assert.AreEqual((first, points - (mode == RuleMode.Original ? 2 : 1) * TurnBasedRules.WalkStepCost), (scene.Cell, scene.Round.ActionPoints), mode.ToString());
            world.Actions.NoticedTraps.Clear();
        }
    }

    // A hero off its tile's centre that faces a living critter pays nothing for the walk that critter refuses (Original); Steamwoven walks the ordinary route and pays its tiles alone.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_forced_first_step_a_critter_refuses_costs_no_points_in_a_round(RuleMode mode)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        scene.Session.SelectRules(mode);
        Assert.IsTrue(world.WalkTo(scene.Beside, 400) && world.HeroCell == scene.Beside, "beside the NPC, facing it");
        combat.ToggleTurnBased();
        if (!combat.HeroInCombatMode) combat.ToggleCombatMode();
        scene.Subturn("the hero's subturn");
        var points = scene.Round.ActionPoints;
        world.Hero.LeaveOffCentre((6, 3));
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.Home));
        scene.Stands();
        var walked = mode == RuleMode.Original ? 0 : 2;
        Assert.AreEqual((mode == RuleMode.Original ? scene.Beside : scene.Home, points - walked * TurnBasedRules.WalkStepCost, (0, 0)), (world.HeroCell, scene.Round.ActionPoints, world.Hero.Rest), scene.Why);
    }

    // ARC-COMBAT-5524 (B5): an odd last point with no fatigue to spend refuses the payment after a covered tile: the tile counts, the turn passes once, and the next participant's turn is played with the hero on its old tile in Original.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_refused_payment_keeps_the_covered_tile_and_the_next_turn_sees_the_hero_where_the_mode_says(RuleMode mode)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat) = (scene.World, scene.Combat);
        scene.Session.SelectRules(mode);
        world.Actions.FastTurnBased = true;
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        scene.Subturn("the hero's subturn");
        while (scene.Round.ActionPoints > 3) Assert.IsTrue(combat.ChargeAction(TurnBasedRules.PickUpCost, "pickup") && scene.HeroTurn);
        while (scene.Session.QueryHeroLife()!.Status.Fatigue > 1)
            Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ChargeCombatRun(scene.Session.Version, SessionLifeTarget.Hero).Disposition);
        var (from, goal, turn, participants) = (scene.Cell, scene.Row(4), scene.Round.Turn, scene.Round.Participants.Count);
        var first = RoutePlanner.Neighbor(from, RoutePlanner.Toward(from, goal));
        var (places, charges) = (world.RoundPlaces.Count, world.Charges.Count);
        Assert.AreEqual(HeroRequestOutcome.Done, world.PressCell(scene.WorldOf(goal)));
        scene.Until(() => world.Charges.Count == charges + 2, 10, "the second tile's payment");
        CollectionAssert.AreEqual(new[] { AreaHeroCharge.Paid, AreaHeroCharge.Refused }, world.Charges.Skip(charges).Select(c => c.Charge).ToArray());
        var seen = world.RoundPlaces.Skip(places).ToArray();
        Assert.IsTrue(seen.Length > 0 && seen.All(e => e.Hero == scene.WorldOf(mode == RuleMode.Original ? from : first)), "the hero's place when the turn passed: " + string.Join(", ", seen));
        Assert.AreEqual((first, scene.WorldOf(first)), (scene.Cell, scene.Session.QueryActor().Cell), "the covered tile counts");
        scene.Until(() => scene.HeroTurn && scene.Round.Turn == turn + 1, 80, "one round further");
        Assert.AreEqual(participants, scene.Round.Participants.Count, "the next round's scan found everyone");
    }
}
