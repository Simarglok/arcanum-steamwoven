using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The hero's walks through a shut door (0x4272E0, 0x4284F0): his own door goal opens it before the step, over the grid, the route and the goals the client uses. The door stands across a passage one cell wide, on the edge between
/// the first and the second cell before him, and no way leads round it.
/// </summary>
public sealed partial class PadTurnTests
{
    private const string Door = "oid:door";
    private static CellCoord AtDoor => new(Start.X + 1, Start.Y);
    private static Ground Passage => new(
        Blocked: [.. from x in new[] { 1, 2 } from y in Enumerable.Range(0, 64) where y != Start.Y select new CellCoord(Start.X + x, y)],
        Pieces: [(AtDoor, East, AreaStepEdgeRule.Block)], Passage: AreaPortalPassage.Open);

    private sealed partial class Fight
    {
        public AreaDoorHost? Doors { get; private set; }
        /// <summary>The uses of the door, with the cell the hero stood on.</summary>
        public List<(CellCoord At, bool Settled)> Uses { get; } = [];
        public bool Open => Doors!.DoorOpen(Door);

        /// <summary>The piece of the ground is a shut door. <paramref name="stops"/>: its trap or its script stops the use.</summary>
        public Fight Shut(bool stops = false, int flags = 0, bool leaves = false)
        {
            AreaPortal Leaf(int index, string entity) => new(Ground.Key(index), entity, new(AtDoor.X, AtDoor.Y), new(OpenableKind.Portal, flags, 0, 0), new(true, 3, 7), 10, false, []);
            var portals = AreaPortals.Of(new(Map), leaves ? [Leaf(0, Door), Leaf(1, "oid:leaf")] : [Leaf(0, Door)]);
            Doors = new AreaDoorHost(Session, portals, () => [], (_, _) => { })
            {
                HeroUse = _ => Round.ChargeAction(2, "use"),
                HeroScript = _ => { Uses.Add((At, Grid.State.Phase == MovementPhase.Settled)); return stops; },
            };
            _live.Openings = () => (Doors, null);
            return this;
        }

        /// <summary>The door is shut and trapped: its first use notices the trap (unless it is <paramref name="known"/>), every use after it sets the trap off.</summary>
        public Fight Trapped(bool known = false)
        {
            Shut();
            Knows = known;
            WireHold();
            Doors!.HeroScript = _ =>
            {
                if (Knows) SetOff++;
                else NoticeTrap();
                return true;
            };
            return this;
        }

        /// <summary>The door host asks as the client's does.</summary>
        public void WireHold() => (Doors!.HeroKnowsTrap, Doors.HeroHoldsBack) = (_ => Knows, _live.Adapter.HeldWalkStopsAt);

        public bool Knows { get; set; }
        /// <summary>How often the trap went off.</summary>
        public int SetOff { get; private set; }
        public void NoticeTrap() { Knows = true; _live.Adapter.HeldTraps.Notice(Door); }

        /// <summary>The button stays down over a thing or a foe behind the door: each of its presses orders the way there anew.</summary>
        public void HoldOnThing(bool foe, int presses)
        {
            for (var i = 0; i < presses; i++)
            {
                _live.Adapter.Ordered(repeat: i > 0);
                Assert.IsTrue(foe ? _live.Runs.Attack((_goal = new(Target, Target.Build.Combat!, null)).Name, run: true) : _live.Runs.Use("thing", container: true, run: true));
                for (var frame = 0; frame < 5; frame++) PlayFrame();
            }
            Finish();
        }

        /// <summary>The hero uses the door itself, as the gamepad's stick orders it.</summary>
        public void UseDoor() { Order(new OpenDoorRequest(Door)); Finish(); }

        /// <summary>The button stays down over a cell for so many of its repeats, each a quarter of a second.</summary>
        public void Hold(CellCoord over, int repeats, bool marks = true)
        {
            for (var i = 0; i < repeats; i++)
            {
                Order(new WalkRequest(over, Ctrl: false, Held: marks, Repeat: true));
                for (var frame = 0; frame < 5; frame++) PlayFrame();
            }
            Finish();
        }

        /// <summary>The part of a frame, in milliseconds, that the goals get only after the body moved, as the client's short frames do.</summary>
        public int Late { get; set; }
        /// <summary>How many twentieths of a second a frame takes.</summary>
        public int Length { get; init; } = 1;

        public void SomebodyOpens(string leaf)
        {
            Assert.IsTrue(Doors!.Open(Doors.PortalOf(leaf)!, "oid:somebody"));
            for (var i = 0; !Doors.DoorOpen(leaf); i++) { Assert.IsTrue(i < 40); PlayFrame(); }
        }

        /// <summary>A route of the town map: a walk and the waypoints behind it.</summary>
        public void Route(params CellCoord[] waypoints) => RouteVia([], waypoints);

        /// <summary><see cref="Route"/>, with the cells he stood on.</summary>
        public void RouteVia(List<CellCoord> passed, params CellCoord[] waypoints)
        {
            Begin(waypoints);
            UntilStillOr(() => { if (passed.Count == 0 || passed[^1] != At) passed.Add(At); return false; });
        }

        public void Begin(params CellCoord[] waypoints)
        {
            Order(new WalkRequest(waypoints[0], Ctrl: false));
            foreach (var next in waypoints[1..]) Assert.AreEqual(HeroWalkAppendResult.Appended, _live.Runs.AppendWalk(next));
        }

        /// <summary>As the client's new map window leaves him in the middle of a step: he stands on the cell he had entered, and the route is set to its goal again.</summary>
        public void WindowMoves(CellCoord goal)
        {
            Assert.IsTrue(_actor.Relocate(At));
            _live.StopRoute("the window moved");
            Assert.IsTrue(_live.RouteOf(Grid)!.SetTarget(goal, _live.Now));
            Assert.AreEqual(MovementPhase.Settled, Grid.State.Phase);
        }

        public Fight Peace()
        {
            Session.EndCombatRound(Session.Version);
            Session.SetCombatMode(Session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            return this;
        }
    }

    [TestMethod]
    [DataRow(4, false, false)]
    [DataRow(4, true, false)]
    [DataRow(4, false, true)]
    [DataRow(40, false, false)] // the route follower's walk
    [DataRow(40, true, false)]
    public void A_walk_opens_a_shut_door_once_by_the_heros_own_goal_and_goes_on(int away, bool run, bool held)
    {
        using var fight = new Fight(ground: Passage, run: run).Shut().Peace();
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(new WalkRequest(Cells(away), Ctrl: false, Held: held)));
        fight.Finish();
        Assert.AreEqual(Cells(away), fight.At);
        CollectionAssert.AreEqual(new[] { (AtDoor, true) }, fight.Uses, "one use, by a hero who stands before the door");
    }

    [TestMethod]
    [DataRow(4, true, 0)]
    [DataRow(40, true, 0)]
    [DataRow(4, false, LockRules.LockedBit)]
    [DataRow(40, false, LockRules.LockedBit)]
    public void A_door_that_stays_shut_ends_the_walk_before_it(int away, bool stops, int flags)
    {
        using var fight = new Fight(ground: Passage).Shut(stops, flags).Peace();
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((AtDoor, false, stops ? 1 : 0), (fight.At, fight.Open, fight.Uses.Count));
        Assert.IsNull(fight.Main, "nothing of the walk is left");
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(40)]
    public void Two_leaves_on_one_step_are_used_once(int away)
    {
        using var fight = new Fight(ground: Passage with { Pieces = [.. Passage.Pieces!, (AtDoor, East, AreaStepEdgeRule.Block)] }).Shut(leaves: true).Peace();
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((Cells(away), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    [DataRow(4, false)]
    [DataRow(40, false)]
    [DataRow(40, true)]
    public void The_first_step_of_a_walk_asks_for_the_door_too(int away, bool stops)
    {
        using var fight = new Fight(ground: Passage).Shut(stops).Peace();
        fight.Order(new WalkRequest(AtDoor, Ctrl: false));
        fight.Finish();
        fight.Late = 40;
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((stops ? AtDoor : Cells(away), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    [DataRow(6)]
    [DataRow(7)] // the walks and the step goal fill the run
    public void A_route_of_the_town_map_goes_through_the_door(int waypoints)
    {
        using var fight = new Fight(ground: Passage).Shut().Peace();
        fight.Route([.. Enumerable.Range(3, waypoints).Select(Cells)]);
        Assert.AreEqual((Cells(waypoints + 2), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(10)]
    [DataRow(40)] // the goals see the last step begin, and look again before it ends
    public void A_full_route_with_a_far_first_walk_goes_through_the_door_to_its_last_waypoint(int late)
    {
        using var fight = new Fight(ground: Passage) { Late = late }.Shut().Peace();
        fight.Route([.. Enumerable.Range(33, 7).Select(Cells)]);
        Assert.AreEqual((Cells(39), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    public void A_leaf_that_somebody_else_opens_leaves_the_other_one_to_the_hero()
    {
        using var fight = new Fight(ground: Passage with { Pieces = [.. Passage.Pieces!, (AtDoor, East, AreaStepEdgeRule.Block)] }).Shut(leaves: true).Peace();
        fight.Order(new WalkRequest(AtDoor, Ctrl: false));
        fight.Finish();
        fight.SomebodyOpens(Door);
        fight.Order(new WalkRequest(Cells(4), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((Cells(4), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    public void Somebody_unseen_behind_the_door_does_not_change_the_points()
    {
        using var fight = new Fight(ground: Passage) { Hidden = Cells(2) }.Shut();
        var reach = fight.Plan.Reach()!.Walking;
        Assert.AreEqual((6, 8, false), (reach[Cells(2)], reach[Cells(3)], reach.ContainsKey(Cells(4))));
    }

    [TestMethod]
    public void A_door_that_opens_already_is_not_used_again()
    {
        using var fight = new Fight(ground: Passage).Shut().Peace();
        Assert.IsTrue(fight.Doors!.OpenNow(fight.Doors.PortalOf(Door)!));
        fight.Order(new WalkRequest(Cells(4), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((Cells(4), 0), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 0)]
    [DataRow(false, 5)] // the door takes his last points
    [DataRow(false, 6)] // the door takes fatigue for one that is missing
    [DataRow(false, 7)]
    public void The_plan_counts_the_points_of_a_shut_door_on_the_way(bool fast, int spent)
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, Passage, fast: fast, spent: spent).Shut();
            var (plan, before) = (fight.Plan.Walk(Cells(2), run: false)!, fight.Fatigue);
            // The row of Original's fast walk asks for a door before its first cell alone (0x4284F0 runs once, before the jump).
            Assert.AreEqual(2 * 2 + (fast && rules == RuleMode.Original ? 0 : 2), plan.WayCost, $"{rules}: two steps and the door");
            fight.WalkTo(Cells(2), run: false);
            Same(fight, plan, before, $"{rules} fast {fast} spent {spent}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_door_before_him_takes_its_points_in_every_walk(bool fast)
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, Passage, fast: fast).Shut();
            fight.WalkTo(Cells(1), run: false);
            var (plan, points) = (fight.Plan.Walk(Cells(2), run: false)!, fight.Points);
            fight.WalkTo(Cells(2), run: false);
            Assert.AreEqual((4, 4, Cells(2), 1), (plan.WayCost, points - fight.Points, fight.At, fight.Uses.Count), $"{rules} fast {fast}");
        }
    }

    [TestMethod]
    public void The_cells_in_reach_behind_a_shut_door_cost_its_points()
    {
        using var fight = new Fight(ground: Passage).Shut();
        var reach = fight.Plan.Reach()!.Walking;
        Assert.AreEqual((2, 6, 8), (reach[Cells(1)], reach[Cells(2)], reach[Cells(3)]));
        Assert.IsFalse(reach.ContainsKey(Cells(4)));
    }

    [TestMethod]
    [DataRow(4, RuleMode.Steamwoven)]
    [DataRow(30, RuleMode.Steamwoven)] // a held walk is a straight line of at most 32 tiles (GT110)
    [DataRow(4, RuleMode.Original)]
    public void A_held_button_goes_no_further_through_a_door_whose_trap_he_has_just_noticed(int away, RuleMode rules)
    {
        using var fight = new Fight(rules, Passage).Trapped().Peace();
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Hold(Cells(away), 12);
        Assert.AreEqual((AtDoor, false, true), (fight.At, fight.Open, fight.Knows));
        if (rules == RuleMode.Original) { Assert.IsTrue(fight.SetOff > 0, "the next repeat sets it off"); return; }
        Assert.AreEqual(0, fight.SetOff);
        Assert.IsNull(fight.Main, "nothing of the walk is left");

        // The held button still leads him elsewhere, and back to the door it means no more than before.
        fight.Hold(Start, 6);
        Assert.AreEqual(Start, fight.At);
        fight.Hold(Cells(away), 12);
        Assert.AreEqual((AtDoor, 0), (fight.At, fight.SetOff));

        // A new click is the player's own decision, however long he keeps the button down.
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Hold(Cells(away), 1);
        Assert.IsTrue(fight.SetOff > 0);
    }

    [TestMethod]
    public void A_hold_that_began_on_the_door_does_not_go_through_it_from_the_ground_behind()
    {
        using var fight = new Fight(ground: Passage).Trapped().Peace();
        fight.NoticeTrap();
        fight.Hold(Cells(4), 8, marks: false);
        Assert.AreEqual((AtDoor, 0), (fight.At, fight.SetOff));
    }

    [TestMethod]
    [DataRow(false, RuleMode.Steamwoven)]
    [DataRow(true, RuleMode.Steamwoven)]
    [DataRow(false, RuleMode.Original)]
    public void A_button_held_on_something_behind_the_door_does_not_go_through_it_either(bool foe, RuleMode rules)
    {
        using var fight = new Fight(rules, Passage, foe: Cells(4)).Trapped().Peace();
        fight.HoldOnThing(foe, 12);
        Assert.AreEqual((AtDoor, true, rules == RuleMode.Original), (fight.At, fight.Knows, fight.SetOff > 0));
        var before = fight.SetOff;
        fight.HoldOnThing(foe, 1); // a new press
        Assert.IsTrue(fight.SetOff > before);
    }

    [TestMethod]
    public void The_use_of_the_door_itself_is_not_held_back()
    {
        using var fight = new Fight(ground: Passage).Trapped().Peace();
        fight.Order(new WalkRequest(AtDoor, Ctrl: false));
        fight.Finish();
        fight.NoticeTrap();
        fight.Hold(Cells(4), 2);
        Assert.AreEqual((AtDoor, 0), (fight.At, fight.SetOff));
        fight.UseDoor();
        Assert.AreEqual(1, fight.SetOff);
    }

    [TestMethod]
    public void A_trap_he_knew_at_the_press_does_not_stop_the_held_button()
    {
        using var fight = new Fight(ground: Passage).Trapped(known: true).Peace();
        fight.Order(new WalkRequest(Cells(4), Ctrl: false));
        fight.Hold(Cells(4), 8);
        Assert.IsTrue(fight.SetOff > 0);
    }

    [TestMethod]
    public void A_trap_a_companion_notices_during_the_hold_stops_it_and_one_that_is_gone_does_not()
    {
        using var fight = new Fight(ground: Passage).Trapped().Peace();
        fight.Order(new WalkRequest(Start, Ctrl: false));
        fight.NoticeTrap();
        fight.Hold(Cells(4), 8);
        Assert.AreEqual((AtDoor, 0), (fight.At, fight.SetOff));
        fight.Knows = false; // disarmed
        fight.Doors!.HeroScript = _ => false;
        fight.Hold(Cells(4), 8);
        Assert.AreEqual(Cells(4), fight.At);
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(30)]
    public void A_held_button_does_not_stutter_at_a_door_without_a_trap(int away)
    {
        using var fight = new Fight(ground: Passage).Shut().Peace();
        fight.WireHold();
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Hold(Cells(away), 12);
        Assert.AreEqual((Cells(away), 1), (fight.At, fight.Uses.Count));
    }

    [TestMethod]
    public void In_a_round_the_held_button_pays_for_the_door_once()
    {
        using var fight = new Fight(ground: Passage).Trapped();
        fight.Order(new WalkRequest(Cells(4), Ctrl: false));
        fight.Finish();
        var points = fight.Points;
        Assert.AreEqual((AtDoor, true), (fight.At, fight.Knows));
        fight.Hold(Cells(4), 8);
        Assert.AreEqual((AtDoor, 0, points), (fight.At, fight.SetOff, fight.Points));
    }
}
