using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Tests.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests;

/// <summary>What the pad orders in the turn, over the same round and the hero's own goals: a whole fight with a simulated pad, a way that is too long, somebody the player does not see, and a hero who is held.</summary>
public sealed partial class PadTurnTests
{
    private static readonly (RuleMode Rules, bool Fast)[] Rounds = [(RuleMode.Steamwoven, false), (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Original, true)];

    // The client in small: the page of the turn over the fight. What it shows is asked before each frame.
    private sealed class Player : IPadTurnPort, IPadTurnWorld
    {
        private readonly Fight _fight;
        private readonly PadWorldPageTests.Port _world = new();
        private readonly PadTurnPage _page;
        private bool _foe;

        /// <summary>The foe is meant by a key the fight does not know him by.</summary>
        public bool Unknown { get; set; }

        public PadTurnChoice Choice { get; }
        public PadDriver Pad { get; }
        public List<string> Orders { get; } = [];

        public Player(Fight fight)
        {
            (_fight, Choice) = (fight, new(this));
            PadStack? stack = null;
            var slots = new PadSlotsPage(new PadSlotsPageTests.Port(), () => stack!, () => PadHoldMode.Hold);
            _world.Page = new PadWorldPage(_world, _world, new PadGait(), () => PadGaitChoice.Tilt, slots);
            _page = new(this, _world, _world, _world.Page, slots);
            _world.Stack = stack = new PadStack(PadOriginalPage.Pages(() => { }, null, _world.Page, _page));
            Pad = new PadDriver(stack).Wait(.1);
            stack.Follow(PadPages.Turn);
            Pad.Wait(PadTurnPage.Settles + .1);
        }

        public bool FoeLives => !_fight.Target.Dead;
        private bool Mine => _fight.HeroTurn && !_fight.Acts;

        public PadTurnLamps? Lamps => null;

        public PadTurnView? View
        {
            get
            {
                if (!Mine) return null;
                Choice.Plan(_fight.Plan);
                var here = Choice.Marker is null && !_foe;
                return new(_fight.Points, Choice.Word, new(default, _foe ? "Wolf" : "", Choice.Drawn is { } plan ? PadTurnWords.Lines(plan, _foe ? Choice.Part : null) : [], new(900, 500, 100, 50), new(900, 500, 100, 50)))
                {
                    AtHero = here, OnGround = !_foe, Foes = FoeLives, Aims = _foe, Attacks = _foe && Choice.MayAct && Choice.Word.Acts,
                };
            }
        }

        public void MoveMarker(NeighborDirection to)
        {
            var (from, step) = (Choice.Marker ?? (_fight.At.X, _fight.At.Y), PadTarget.Vector(to));
            Choice.Marker = (from.Item1 + step.X, from.Item2 + step.Y);
            _foe = false;
        }
        public bool PointAt(double x, double y) => false;
        public void StepFoe(int by) { (_foe, Choice.Marker) = (FoeLives, null); }
        public void Aim(int by) => Choice.Aim(by);
        public void SwitchGait() => Choice.SwitchGait();
        public void Press() { if (Choice.Press(_fight.Plan) && !FoeLives) _foe = false; }
        public void Drop() { _foe = false; Choice.Marker = null; }
        public void EndTurn() { Orders.Add("end"); Choice.Marker = null; _fight.Round.EndSubturn(); }

        PadTurnMeant? IPadTurnWorld.Meant => !_foe ? null : new(Unknown ? default : _fight.FoeKey, (_fight.FoeCell.X, _fight.FoeCell.Y), new(ObjectPressBranch.Attack, HeroClickGoal.Attack), null, new("Attack", true));
        CellCoord IPadTurnWorld.Chart((long X, long Y) cell) => new((int)cell.X, (int)cell.Y);
        void IPadTurnWorld.WalkTo(CellCoord cell, bool run) { Orders.Add((run ? "run " : "walk ") + (cell.X - Start.X)); _fight.PadWalk(cell, run); Choice.Marker = null; }
        void IPadTurnWorld.PressMeant() { Orders.Add("strike"); _fight.Attack(); }

        // LB, held while points are left.
        public Player End()
        {
            Pad.Hold(LB, PadLayer.LongHold + .05);
            return this;
        }
    }

    [TestMethod]
    public void A_whole_fight_is_played_with_the_pad()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules}, fast {fast}";
            using var fight = new Fight(rules, foe: Cells(14), run: true, fast: fast) { Damage = 9 };
            var player = new Player(fight);
            var pad = player.Pad;

            // Too far: A goes as near as the points pay for, and he keeps his fatigue and his turn.
            var (fatigue, turns) = (fight.Fatigue, fight.Session.QueryCombatSubturnStarts());
            pad.Press(DpadRight);
            StringAssert.Contains(pad.Prompts, "A Go nearer", name);
            pad.Press(A);
            Assert.AreEqual((Cells(8), true, 0, turns), (fight.At, fight.HeroTurn, fight.Points, fight.Session.QueryCombatSubturnStarts()), $"{name}: {string.Join(", ", player.Orders)}");
            Assert.IsTrue(fatigue - fight.Fatigue <= 1, name + ": running tires, the points do not");
            pad.Wait(.5).Press(A);
            Assert.AreEqual("run 8", string.Join(", ", player.Orders), name + ": without points A does nothing");

            for (var turn = 0; player.FoeLives && turn < 20; turn++)
            {
                player.End();
                Assert.IsFalse(fight.HeroTurn, name);
                pad.Wait(.5).Press(A, LB);
                Assert.AreEqual(player.Orders.Count(order => order == "end"), turn + 1, name + ": in another's turn nothing is ordered");
                fight.FoeEnds();
                pad.Wait(.5).Press(DpadRight, A).Wait(.5);
            }
            Assert.IsFalse(player.FoeLives, name + ": he fell");
            Assert.IsTrue(player.Orders.Contains("strike"), name);
            var orders = player.Orders.Count;
            pad.Press(A);
            Assert.AreEqual(orders, player.Orders.Count, name + ": after the fall nobody else is meant");
        }
    }

    [TestMethod]
    public void The_marker_is_walked_to_for_the_points_that_were_told()
    {
        foreach (var (rules, fast) in Rounds)
        {
            using var fight = new Fight(rules, fast: fast);
            var player = new Player(fight);
            player.MoveMarker(NeighborDirection.XPlus); player.MoveMarker(NeighborDirection.XPlus);
            player.Pad.Press(L3);
            StringAssert.Contains(player.Pad.Prompts, "A Walk here");
            var left = player.Choice.True!.Left;
            player.Pad.Press(A);
            Assert.AreEqual((Cells(2), 4, left), (fight.At, fight.Points, fight.Points), $"{rules} fast={fast}");
            player.MoveMarker(NeighborDirection.XPlus);
            player.Pad.Wait(.1).Press(L3);
            StringAssert.Contains(player.Pad.Prompts, "A Run here");
            player.Pad.Press(B, A);
            Assert.AreEqual(Cells(2), fight.At, "B lets the marker go");
        }
    }

    // Any ground: the walk that the pad orders where the way is too long costs neither the turn nor fatigue for points, and goes where it was told.
    [TestMethod]
    public void A_wide_aim_never_loses_the_turn()
    {
        var (wrong, ordered) = (new List<string>(), 0);
        foreach (var (rules, fast) in Rounds)
            for (var seed = 0; seed < 60; seed++)
            {
                var random = new Random(seed);
                CellCoord Any(int far) => new(Start.X + random.Next(-far, far + 1), Start.Y + random.Next(-far, far + 1));
                var (foe, to, blocked) = (Any(13), Any(14), new HashSet<CellCoord>());
                if (foe == Start) continue;
                for (var walls = random.Next(5); walls > 0; walls--)
                {
                    var (cell, upright) = (Any(8), random.Next(2) == 0);
                    for (var length = random.Next(3, 16); length > 0; length--, cell = upright ? new(cell.X, cell.Y + 1) : new(cell.X + 1, cell.Y)) blocked.Add(cell);
                }
                blocked.ExceptWith([Start, foe]);
                using var fight = new Fight(rules, new([.. blocked]), foe, run: true, fast: fast, spent: random.Next(6));
                var plan = random.Next(2) == 0 ? fight.Plan.Strike(fight.FoeKey)! : fight.Plan.Walk(to, true)!;
                if (plan.Order != PadTurnOrder.Nearer || fight.Plan.Nearer(plan.Way, run: true) is not { } nearer) continue;
                var (told, fatigue) = (fight.Plan.Walk(nearer, true)!, fight.Fatigue);
                fight.PadWalk(nearer, run: true);
                ordered++;
                if ((fight.At, fight.HeroTurn, fight.Points, fatigue - fight.Fatigue) != (nearer, true, told.Left, told.RunFatigue) || fight.Session.QueryCombatSubturnStarts() != fight.TurnsBegun) wrong.Add($"{rules} fast={fast} seed {seed}: {nearer}, is at {fight.At}, {told}");
            }
        Assert.AreEqual("", string.Join("\n", wrong.Take(5)));
        Assert.IsGreaterThan(60, ordered);
    }

    [TestMethod]
    public void Who_is_not_seen_does_not_show_in_the_way_the_points_or_the_reach()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var empty = new Fight(rules, fast: fast);
            using var fight = new Fight(rules, foe: Cells(2), fast: fast) { FoeUnseen = true };
            var there = fight.Plan.Walk(Cells(3), false)!;
            var seen = fight.Plan.AsSeen(there, plan => plan.Walk(Cells(3), false));
            Assert.IsFalse(there.Way.Contains(Cells(2)), name + ": the true way goes round him");
            Assert.AreEqual("21, 22, 23", string.Join(", ", seen.Way.Select(cell => cell.X)), name);
            Assert.AreEqual(empty.Plan.Walk(Cells(3), false)!.WayCost, seen.WayCost, name);
            // The reach has no hole where he stands.
            CollectionAssert.AreEquivalent(empty.Plan.Reach()!.Walking.ToArray(), fight.Plan.Reach()!.Walking.ToArray(), name);
            fight.FoeUnseen = false;
            Assert.IsFalse(fight.Plan.Reach()!.Walking.ContainsKey(Cells(2)), name + ": where he is seen nobody can stand");
            Assert.AreSame(there, fight.Plan.AsSeen(there, plan => plan.Walk(Cells(3), false)), name);
        }
    }

    // Nobody is given away by a way the shot does not have, and the plate, the menu and A tell the same.
    [TestMethod]
    public void A_shot_past_somebody_unseen_is_told_without_a_way()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var fight = new Fight(rules, foe: Cells(10), run: true, fast: fast, bow: true, range: 20) { Hidden = Cells(5) };
            var player = new Player(fight);
            player.Pad.Press(DpadRight);
            var shot = player.Choice.True!;
            Assert.AreEqual((PadTurnOrder.Act, 0), (shot.Order, shot.Way.Length), $"{name}: the bow shoots from here");
            Assert.AreEqual((new PadTargetWord("Attack", true), $"{shot.BlowCost} of 8 points"), (player.View!.Word, player.View.Target.Lines.First(line => line.Text == "Takes").Detail), name);
            var seen = fight.Plan.AsSeen(shot, plan => plan.Strike(fight.FoeKey));
            Assert.AreEqual((false, PadTurnWords.Points(shot.BlowCost)), Told(Entry(PadTargetOrder.Act, new(seen))), name);
            player.Pad.Press(A);
            Assert.AreEqual("strike", string.Join(", ", player.Orders), name);
        }
    }

    [TestMethod]
    public void A_thing_takes_the_way_to_it_and_its_own_points()
    {
        foreach (var (rules, fast) in Rounds)
        {
            using var fight = new Fight(rules, run: true, fast: fast);
            var take = fight.Plan.Use("thing", HeroClickGoal.Pickup)!;
            var open = fight.Plan.Use("thing", HeroClickGoal.UseContainer)!;
            Assert.AreEqual((PadTurnOrder.Act, 3, 1, 4), (take.Order, take.WayCost, take.BlowCost, take.Left), $"{rules} fast={fast}");
            Assert.AreEqual((PadTurnOrder.Act, 3, 2, 3), (open.Order, open.WayCost, open.BlowCost, open.Left));
            Assert.IsNull(open.Chance);
            Assert.IsNull(fight.Plan.Use("nothing", HeroClickGoal.UseObject));
            using var poor = new Fight(rules, run: true, fast: fast, spent: 6);
            Assert.AreEqual((PadTurnOrder.Nearer, Cells(2)), (poor.Plan.Use("thing", HeroClickGoal.UseObject) is { } far ? far.Order : default, poor.Plan.Nearer(poor.Plan.Use("thing", HeroClickGoal.UseObject)!.Way, true)!.Value));
        }
    }

    [TestMethod]
    public void What_has_no_plan_is_not_ordered()
    {
        using var fight = new Fight(foe: Cells(20), run: true);
        var player = new Player(fight) { Unknown = true };
        player.Pad.Press(DpadRight);
        Assert.AreEqual((null, false, PadTurnWords.NotNow), (player.Choice.True, player.View!.Word.Acts, player.View.Word.Text));
        player.Pad.Press(A);
        Assert.AreEqual((0, 8), (player.Orders.Count, fight.Points), "a way of unknown length is not begun");
        player.Unknown = false;
        player.Pad.Press(A);
        Assert.IsTrue(player.Orders is [var order] && order.StartsWith("run", StringComparison.Ordinal), string.Join(", ", player.Orders));
        player.SwitchGait();
        player.Choice.Clear();
        Assert.IsFalse(player.Choice.Walks, "another game begins with the gait of the game");
    }

    // The menu of a target whose skills all take four points of their own.
    private static PadTargetEntry Entry(PadTargetOrder order, PadTurnMenu menu, int? act = null) => PadTurnWords.Entries(new(new(ObjectPressBranch.Inventory, HeroClickGoal.UseContainer))
    {
        Points = act, Lock = new(Points: 4), LockMyself = new(Points: 4), Pocket = new(Points: 4), Trap = new("Virgil", Points: 4), TrapMyself = new(Points: 4), FromHere = true, TakesOrders = true,
    }, menu).Single(entry => entry.Order == order);

    [TestMethod]
    public void The_lock_is_told_with_the_way_to_it_and_grey_when_the_points_end_before()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var rich = new Fight(rules, run: true, fast: fast);
            var open = rich.Plan.Use("thing", HeroClickGoal.UseContainer);
            Assert.AreEqual((PadTurnOrder.Act, 3, 4, 1), (rich.Plan.UseSkill("thing") is { } plan ? (plan.Order, plan.WayCost, plan.BlowCost, plan.Left) : default), name);
            Assert.AreEqual((false, "7 points"), Told(Entry(PadTargetOrder.PickLock, new(open, Lock: rich.Plan.UseSkill("thing")))), name);
            // Five points open the chest, and the lock takes fatigue for the points that are missing: the entry says so.
            using var tired = new Fight(rules, run: true, fast: fast, spent: 3);
            open = tired.Plan.Use("thing", HeroClickGoal.UseContainer);
            Assert.AreEqual(PadTurnOrder.Act, open!.Order, name);
            Assert.AreEqual((false, "7 points, takes 2 fatigue"), Told(Entry(PadTargetOrder.PickLockMyself, new(open, Lock: tired.Plan.UseSkill("thing")))), name);
            // Without fatigue to give the try would be refused after the way, and the turn lost.
            using var spent = new Fight(rules, run: true, fast: fast, spent: 3, fatigue: 1);
            open = spent.Plan.Use("thing", HeroClickGoal.UseContainer);
            Assert.AreEqual(PadTurnOrder.Act, open!.Order, name + ": A may open it");
            Assert.AreEqual((true, "too far for this turn"), Told(Entry(PadTargetOrder.PickLock, new(open, Lock: spent.Plan.UseSkill("thing")))), name);
        }
    }

    [TestMethod]
    public void A_pocket_far_away_is_grey_where_a_bow_reaches()
    {
        foreach (var (rules, fast) in Rounds)
        {
            using var far = new Fight(rules, foe: Cells(10), run: true, fast: fast, bow: true, range: 20);
            var shot = far.Plan.Strike(far.FoeKey);
            Assert.AreEqual((PadTurnOrder.Act, 0), (shot!.Order, shot.Way.Length), $"{rules} fast={fast}: the bow shoots from here");
            Assert.AreEqual((true, "too far for this turn"), Told(Entry(PadTargetOrder.PickPocket, new(shot, Pocket: far.Plan.Steal(far.FoeKey)))), $"{rules} fast={fast}");
            using var near = new Fight(rules, foe: Cells(4), run: true, fast: fast, bow: true, range: 20);
            Assert.AreEqual((false, "7 points"), Told(Entry(PadTargetOrder.PickPocket, new(near.Plan.Strike(near.FoeKey), Pocket: near.Plan.Steal(near.FoeKey)))), $"{rules} fast={fast}");
        }
    }

    [TestMethod]
    public void A_trap_is_disarmed_from_afar_for_its_own_points()
    {
        foreach (var (rules, fast) in Rounds)
        {
            // The game takes no step for it, so also a trap that A cannot walk to is within reach.
            using var rich = new Fight(rules, run: true, fast: fast);
            Assert.AreEqual((false, "Virgil, 4 points"), Told(Entry(PadTargetOrder.Disarm, new(null, Trap: rich.Plan.Here(4)))), $"{rules} fast={fast}");
            // Two points are enough to open what stands beside him, and without fatigue to give the disarming is refused and ends the turn.
            using var spent = new Fight(rules, run: true, fast: fast, spent: 6, fatigue: 1);
            Assert.AreEqual(PadTurnOrder.Act, spent.Plan.Here(2)!.Order, $"{rules} fast={fast}");
            Assert.AreEqual((true, "too few points"), Told(Entry(PadTargetOrder.DisarmMyself, new(spent.Plan.Here(2), Trap: spent.Plan.Here(4)))), $"{rules} fast={fast}");
        }
    }

    [TestMethod]
    public void A_thing_used_on_a_target_takes_the_walk_the_round_charges_and_its_own_points()
    {
        foreach (var (rules, fast) in Rounds)
            foreach (var run in new[] { true, false })
            {
                var name = $"{rules} fast={fast} run={run}";
                using var fight = new Fight(rules, run: run, fast: fast);
                var plan = fight.Plan.UseItem(new(Cells(4), 0) { Skill = true })!;
                Assert.AreEqual((PadTurnOrder.Act, run ? 3 : 6, 0), (plan.Order, plan.WayCost, plan.BlowCost), name);
                Assert.AreEqual((3, 0), fight.Plan.UseItem(new(Cells(4), 0)) is { } used ? (used.WayCost, used.BlowCost) : default, name + ": no skill, so he runs as after a press on a thing");
                Assert.AreEqual(run && rules == RuleMode.Steamwoven ? 4 : 7, fight.Plan.UseItem(new(Cells(4), 1) { OnGround = true }) is { } ground ? ground.WayCost + ground.BlowCost : -1, name + ": the ground there");
                fight.UseOnThing(run);
                Assert.AreEqual((plan.Way[^1], plan.WayCost, plan.Left), (fight.At, fight.Charges.Sum(charge => charge.Cost), fight.Points), name + ": what was told is what the round took");
                // Beside it he takes no step, and what works from afar needs none.
                Assert.AreEqual((0, 4), fight.Plan.UseItem(new(Cells(4), 4)) is { } beside ? (beside.WayCost, beside.BlowCost) : default, name);
                Assert.AreEqual((0, 4), fight.Plan.UseItem(new(null, 4)) is { } afar ? (afar.WayCost, afar.BlowCost) : default, name);
            }
    }

    [TestMethod]
    public void What_the_points_do_not_reach_is_told_before_the_act()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            static string Told(PadTurnPlan? plan) => string.Join("; ", PadTurnWords.Warned(plan!).Select(line => $"{line.Text}: {line.Detail}"));
            using var rich = new Fight(rules, run: true, fast: fast);
            Assert.AreEqual("Takes: 7 of 8 points", Told(rich.Plan.UseSkill("thing")), name);
            using var tired = new Fight(rules, run: true, fast: fast, spent: 3);
            Assert.AreEqual("Takes: 7 points, you have 5; Too few points: takes 2 fatigue", Told(tired.Plan.UseSkill("thing")), name);
            using var spent = new Fight(rules, run: true, fast: fast, spent: 3, fatigue: 1);
            Assert.AreEqual("Takes: 7 points, you have 5; : too far for this turn", Told(spent.Plan.UseSkill("thing")), name);
            Assert.AreEqual("Takes: 6 points, you have 5; : too few points", Told(spent.Plan.Here(6)), name);
            // The last point pays a slow step with fatigue, and what takes no points itself is done all the same.
            using var laid = new Fight(rules, fast: fast, spent: 3);
            Assert.AreEqual("Takes: 6 points, you have 5; Too few points: takes 2 fatigue", Told(laid.Plan.UseItem(new(Cells(4), 0) { Skill = true })), name);
            using var shut = new Fight(rules, new Ground(Blocked: [.. from x in Enumerable.Range(-1, 3) from y in Enumerable.Range(-1, 3) select new CellCoord(Cells(4).X + x, Cells(4).Y + y)]), run: true, fast: fast);
            StringAssert.EndsWith(Told(shut.Plan.UseItem(new(Cells(4), 4))), ": no way there", name);
        }
    }

    // Everything the player reads of a plan: how it ends, what it takes and leaves, its chance and its way.
    private static string All(PadTurnPlan plan) => $"{plan with { Way = [] }} {string.Join(' ', plan.Way.Select(cell => $"{cell.X - Start.X},{cell.Y - Start.Y}"))}";

    private static readonly (string Name, Func<PadTurn, Fight, PadTurnPlan?> Ask)[] Acts =
    [
        ("strike", (plan, fight) => plan.Strike(fight.FoeKey)), ("open", (plan, _) => plan.Use("thing", HeroClickGoal.UseContainer)), ("pick up", (plan, _) => plan.Use("thing", HeroClickGoal.Pickup)),
        ("lock", (plan, _) => plan.UseSkill("thing")), ("item", (plan, _) => plan.UseItem(new(Cells(4), 4))), ("item on the ground", (plan, _) => plan.UseItem(new(Cells(4), 4) { OnGround = true })),
        ("walk", (plan, _) => plan.Walk(Cells(4), true)),
    ];

    // A lane one cell wide, which somebody in it shuts.
    private static Ground Lane => new(Blocked: [.. from x in Enumerable.Range(-2, 12) from y in new[] { -1, 1 } select new CellCoord(Start.X + x, Start.Y + y)]);

    [TestMethod]
    public void What_is_told_of_an_act_is_the_same_wherever_somebody_unseen_stands()
    {
        var (wrong, moved) = (new List<string>(), 0);
        foreach (var (rules, fast) in Rounds)
            foreach (var (act, ask) in Acts)
                foreach (var ground in new[] { null, Lane })
                    foreach (var at in from x in Enumerable.Range(1, 3) from y in Enumerable.Range(-1, 3) select new CellCoord(Start.X + x, Start.Y + y))
                    {
                        if (ground is not null && at.Y != Start.Y) continue;
                        using var fight = new Fight(rules, ground, foe: act == "strike" ? Cells(4) : null, run: true, fast: fast);
                        var alone = All(ask(fight.Plan, fight)!);
                        fight.Hidden = at;
                        var plan = ask(fight.Plan, fight)!;
                        if (All(plan) != alone) moved++;
                        var told = All(fight.Plan.AsSeen(plan, again => ask(again, fight)));
                        if (told != alone) wrong.Add($"{rules} fast={fast} {act} {(ground is null ? "open" : "lane")} {at}: {told}, alone {alone}");
                        Assert.AreEqual(All(plan), All(ask(fight.Plan, fight)!), "the hero himself still goes by the true plan");
                    }
        Assert.AreEqual("", string.Join("\n", wrong.Take(5)));
        Assert.IsGreaterThan(100, moved, "the true plans do go round him");
    }

    [TestMethod]
    public void A_shot_that_somebody_unseen_stops_is_told_as_a_shot()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var fight = new Fight(rules, foe: Cells(10), run: true, fast: fast, bow: true, range: 20, shots: true);
            var alone = fight.Plan.Strike(fight.FoeKey)!;
            Assert.AreEqual((PadTurnOrder.Act, 0), (alone.Order, alone.Way.Length), name);
            fight.Hidden = Cells(5);
            var shot = fight.Plan.Strike(fight.FoeKey)!;
            Assert.AreNotEqual(0, shot.Way.Length, name + ": he goes where the line is free");
            Assert.AreEqual(All(alone), All(fight.Plan.AsSeen(shot, plan => plan.Strike(fight.FoeKey))), name);
        }
    }

    // The word is the one the player would read without him, and A goes as near as the hero gets.
    [TestMethod]
    public void A_goes_up_to_whoever_stands_unseen_in_a_lane()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var fight = new Fight(rules, Lane, foe: Cells(4), run: true, fast: fast) { Hidden = Cells(2) };
            var player = new Player(fight);
            player.Pad.Press(DpadRight);
            Assert.AreEqual((new PadTargetWord("Attack", true), "21, 22, 23"), (player.View!.Word, string.Join(", ", player.Choice.Drawn!.Way.Select(cell => cell.X))), name);
            player.Pad.Press(A);
            Assert.AreEqual(("run 1", Cells(1), true), (string.Join(", ", player.Orders), fight.At, fight.HeroTurn), name);
        }
    }

    // The word, the lit cells and the lamps of a way that is too long, wherever he stands on it.
    [TestMethod]
    public void A_way_that_is_too_long_is_told_as_if_nobody_unseen_stood_in_it()
    {
        foreach (var (rules, fast) in Rounds)
            foreach (var ground in new[] { null, Lane })
                foreach (var foe in new[] { true, false })
                {
                    using var fight = new Fight(rules, ground, foe: foe ? Cells(9) : null, run: true, fast: fast, spent: 2);
                    var player = new Player(fight);
                    if (foe) player.Pad.Press(DpadRight); else player.Choice.Marker = (Cells(9).X, Cells(9).Y);
                    var alone = Read();
                    Assert.AreEqual((new PadTargetWord(PadTurnWords.GoNearer, true), Cells(6), 6), (alone.Word, alone.Nearer, alone.Takes));
                    for (var at = 1; at <= 7; at++)
                    {
                        fight.Hidden = Cells(at);
                        Assert.AreEqual(alone, Read(), $"{rules} fast={fast} {(ground is null ? "open" : "lane")} foe={foe} at {at}");
                    }
                    fight.Hidden = Cells(3);
                    player.Choice.Press(fight.Plan);
                    Assert.IsTrue(fight.HeroTurn && fight.At == Cells(ground is null ? 6 : 2), $"{rules} fast={fast} {(ground is null ? "open" : "lane")} foe={foe}: is at {fight.At}");

                    (PadTargetWord Word, CellCoord? Nearer, int Takes, string Plan) Read()
                    {
                        player.Choice.Plan(fight.Plan);
                        return (player.Choice.Word, player.Choice.Nearer, player.Choice.NearerTakes, All(player.Choice.Drawn!));
                    }
                }
    }

    [TestMethod]
    public void A_lit_entry_of_the_menu_goes_as_near_as_he_can_where_somebody_unseen_shuts_the_way()
    {
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var fight = new Fight(rules, Lane, run: true, fast: fast) { Hidden = Cells(2) };
            var player = new Player(fight);
            var lockpick = fight.Plan.UseSkill("thing")!;
            var told = new PadTurnMenu(null, Lock: fight.Plan.AsSeen(lockpick, plan => plan.UseSkill("thing")));
            Assert.IsNull(told.Refuses(PadTargetOrder.PickLock), name);
            Assert.IsNotNull(new PadTurnMenu(null, Lock: lockpick).Refuses(PadTargetOrder.PickLock), name);
            Assert.IsTrue(player.Choice.GoNearer(fight.Plan, told.PlanOf(PadTargetOrder.PickLock)!), name);
            Assert.AreEqual((Cells(1), true), (fight.At, fight.HeroTurn), name);
        }
    }

    [TestMethod]
    public void The_plate_of_a_thing_gives_nobody_away_whom_the_player_does_not_see()
    {
        foreach (var (rules, fast) in Rounds)
            foreach (var at in new[] { Cells(1), Cells(2), Cells(3) })
            {
                var name = $"{rules} fast={fast} {at}";
                using var empty = new Fight(rules, Lane, run: true, fast: fast);
                using var fight = new Fight(rules, Lane, run: true, fast: fast) { Hidden = at };
                var use = new AreaItemAimForecast(Cells(4), 4);
                var told = fight.Plan.AsSeen(fight.Plan.UseItem(use)!, plan => plan.UseItem(use));
                CollectionAssert.AreEqual(PadTurnWords.Warned(empty.Plan.UseItem(use)!).ToArray(), PadTurnWords.Warned(told).ToArray(), name);
            }
    }

    [TestMethod]
    public void A_skill_or_a_thing_with_a_wall_between_is_told_with_the_way_round_and_never_as_done_behind_one()
    {
        // The range test of the hero's skill and item goals (ledger R6350).
        (CellCoord, int, AreaStepEdgeRule) Wall(CellCoord cell, NeighborDirection edge) => (cell, (int)edge, AreaStepEdgeRule.Block);
        foreach (var (rules, fast) in Rounds)
        {
            var name = $"{rules} fast={fast}";
            using var beside = new Fight(rules, run: true, fast: fast);
            Assert.AreEqual((PadTurnOrder.Act, 0), beside.Plan.UseItem(new(Cells(1), 4)) is { } here ? (here.Order, here.WayCost) : default, name);
            using var walled = new Fight(rules, new(Pieces: [Wall(Cells(0), NeighborDirection.XPlus)]), run: true, fast: fast);
            var round = walled.Plan.UseItem(new(Cells(1), 1))!;
            Assert.IsTrue(round is { End: PadTurnEnd.Strikes, Way.Length: > 0, WayCost: > 0 }, $"{name}: {round}");
            Assert.AreEqual(0, walled.Plan.UseItem(new(Cells(1), 1) { OnGround = true })!.Way.Length, name + ": a tile asks for the distance alone");
            using var shut = new Fight(rules, new(Pieces: [.. new[] { NeighborDirection.XPlus, NeighborDirection.XMinus, NeighborDirection.YPlus, NeighborDirection.YMinus }.Select(edge => Wall(Cells(4), edge))]), run: true, fast: fast);
            foreach (var plan in new[] { shut.Plan.UseSkill("thing")!, shut.Plan.UseItem(new(Cells(4), 1))! })
                Assert.AreEqual((PadTurnEnd.Blocked, PadTurnOrder.Nearer), (plan.End, plan.Order), name);
        }
    }

    [TestMethod]
    public void The_other_orders_of_the_menu_lose_no_turn_either()
    {
        using var fight = new Fight(run: true);
        Assert.AreEqual((PadTurnOrder.Act, 0, 0), (fight.Plan.Use("thing", HeroClickGoal.Talk) is { } talk ? (talk.Order, talk.WayCost, talk.BlowCost) : default), "a word from four cells away takes nothing");
        Assert.IsNull(fight.Plan.UseSkill("nothing"));
        using var spent = new Fight(run: true, spent: 6, fatigue: 1);
        var refused = spent.Plan.Here(5);
        Assert.AreEqual((true, "too few points"), Told(Entry(PadTargetOrder.FromHere, new(refused))), "without walking up it is what A does");
        Assert.AreEqual("too few points", new PadTurnMenu(null, Attack: refused).Refuses(PadTargetOrder.Attack));
        Assert.IsNull(new PadTurnMenu(fight.Plan.Use("thing", HeroClickGoal.UseContainer)).Refuses(PadTargetOrder.FromHere));
        Assert.AreEqual((false, string.Empty), Told(Entry(PadTargetOrder.Orders, new(refused))), "a companion takes an order without points of the hero");
    }

    private static (bool, string) Told(PadTargetEntry entry) => (entry.Grey, entry.Detail);

    [TestMethod]
    public void The_reach_is_found_in_parts_from_the_hero_outwards()
    {
        using var fight = new Fight();
        var search = fight.Plan.BeginReach()!;
        var parts = 0;
        for (; !search.Done && parts < 1000; parts++) { var cells = 0; search.Go(() => cells++ < 10); if (parts == 0) Assert.IsTrue(search.Found.Running.Count is > 0 and <= 10 && !search.Done); }
        Assert.IsGreaterThan(10, parts);
        var whole = fight.Plan.Reach()!;
        CollectionAssert.AreEquivalent(whole.Walking.ToArray(), search.Found.Walking.ToArray());
        CollectionAssert.AreEquivalent(whole.Running.ToArray(), search.Found.Running.ToArray());
    }

    [TestMethod]
    public void A_hero_whom_a_spell_holds_is_promised_nothing()
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, foe: Cells(1));
            Hold(fight, SessionObjectFlagField.Spell, SessionSpellCaster.EntangledSpellFlag);
            Assert.AreEqual((PadTurnEnd.Held, PadTurnOrder.Act, 0), (fight.Plan.Walk(new(20, 22), true)!.End, fight.Plan.Strike(fight.FoeKey)!.Order, fight.Plan.Reach()!.Running.Count), $"{rules}: entangled he strikes who stands beside him");
        }
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, foe: Cells(1));
            Hold(fight, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag);
            Assert.AreEqual((null, null, null), (fight.Plan.Strike(fight.FoeKey), fight.Plan.Walk(new(20, 22), true), fight.Plan.Reach()), $"{rules}: paralysed he does nothing");
        }

        static void Hold(Fight fight, SessionObjectFlagField field, int flag) =>
            Assert.AreEqual(GameSessionDisposition.Changed, fight.Session.WriteObjectFlag(fight.Session.Version, SessionSpellCaster.Hero, field, flag, true).Disposition);
    }
}
