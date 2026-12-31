using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>A hold in the middle of a way of the hero (ledger R6267): over the grid, the route and the goals the client uses.</summary>
public sealed partial class PadTurnTests
{
    private sealed partial class Fight
    {
        public void Holds(int flag, bool on = true, bool paralysis = false) => Assert.AreEqual(GameSessionDisposition.Changed, Session.WriteObjectFlag(
            Session.Version, SessionSpellCaster.Hero, paralysis ? SessionObjectFlagField.Critter : SessionObjectFlagField.Spell, flag, on).Disposition);

        /// <summary>The spell's start of a paralysis or an entanglement, as the cast host tells it.</summary>
        public int HoldStarts() => _live.Runs.InterruptForHold();

        public void OrderToThing() => Assert.IsTrue(_live.Runs.Use("thing", container: true, run: false));
        public void OrderAttack() => Assert.IsTrue(_live.Runs.Attack((_goal = new(Target, Target.Build.Combat!, null)).Name, run: false));
        public void Play(int frames) { for (var i = 0; i < frames; i++) PlayFrame(); }
        public bool HasAttack => _goal is not null;
    }

    private const string Walk = "walk", Run = "run", Far = "far", Loot = "loot", Strike = "attack", Jump = "window";

    private static void Set(Fight fight, string way)
    {
        switch (way)
        {
            case Loot: fight.OrderToThing(); break;
            case Strike: fight.OrderAttack(); break;
            default: fight.Order(new WalkRequest(Aside(way == Far ? 40 : 6, 0), Ctrl: false)); break;
        }
    }

    [TestMethod]
    [DataRow(Walk, 0)]
    [DataRow(Walk, 40)]
    [DataRow(Run, 0)]
    [DataRow(Far, 0)]
    [DataRow(Far, 40)]
    [DataRow(Loot, 0)]
    [DataRow(Strike, 0)]
    public void A_stoned_hero_stops_after_his_tile_and_walks_nowhere_afterwards(string way, int late)
    {
        foreach (var rules in Modes)
        {
            if (way == Far && rules == RuleMode.Original) continue; // has no far walk
            using var fight = new Fight(rules, foe: Cells(8), run: way == Run) { Late = late }.Peace();
            Set(fight, way);
            fight.UntilStepFrom(Cells(2));
            Assert.IsNotNull(fight.Main);
            fight.Holds(SessionSpellCaster.StonedSpellFlag);
            fight.Finish();
            var stood = fight.At;
            Assert.AreEqual((Cells(2), (GoalType?)null, 0), (stood, fight.Main, fight.Swings), $"{rules} {way}");
            fight.Holds(SessionSpellCaster.StonedSpellFlag, on: false);
            fight.Finish();
            Assert.AreEqual((stood, (GoalType?)null, false), (fight.At, fight.Main, fight.HasAttack), $"{rules} {way}: after the hold");
            fight.Order(new WalkRequest(Cells(5), Ctrl: false));
            fight.Finish();
            Assert.AreEqual(Cells(5), fight.At, $"{rules} {way}: a new click walks");
        }
    }

    // The hold may come at any frame: before a step begins, in it, and when the next one is given already.
    [TestMethod]
    [DataRow(Walk, 0)]
    [DataRow(Walk, 40)]
    [DataRow(Run, 0)]
    [DataRow(Far, 0)]
    [DataRow(Loot, 0)]
    [DataRow(Strike, 0)]
    [DataRow(Jump, 0)]
    [DataRow(Jump, 40)]
    public void Whenever_the_stone_comes_he_stands_where_his_tile_ends(string way, int late)
    {
        foreach (var rules in Modes)
        {
            if (way == Far && rules == RuleMode.Original) continue; // has no far walk
            for (var frames = 1; frames <= 60; frames++)
            {
                using var fight = new Fight(rules, way == Jump ? WindowAfter(1) : null, foe: way == Jump ? null : Cells(8), run: way == Run) { Late = late }.Peace();
                if (way == Jump) fight.Order(new WalkRequest(Cells(2), Ctrl: false)); else Set(fight, way);
                fight.Play(frames);
                if (fight.Main is null) break;
                var where = $"{rules} {way}, the stone after {frames} frames";
                var (from, still) = (fight.At, fight.Grid.State.Phase == MovementPhase.Settled);
                fight.Holds(SessionSpellCaster.StonedSpellFlag);
                fight.Finish();
                var stood = fight.At;
                Assert.AreEqual((GoalType?)null, fight.Main, where);
                Assert.IsTrue(stood.X - from.X <= (still ? 0 : 1), $"{where}: from {from} to {stood}");
                fight.Holds(SessionSpellCaster.StonedSpellFlag, on: false);
                fight.Play(100);
                Assert.AreEqual((stood, (GoalType?)null, 0), (fight.At, fight.Main, fight.Swings), $"{where}: after the hold");
            }
        }
    }

    // The button, or the stick, that stays down asks again every quarter of a second: refused during the hold, granted after it (R6267-6).
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_button_held_through_the_stone_leads_him_on_only_after_it(bool marks)
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules).Peace();
            fight.Order(new WalkRequest(Cells(6), Ctrl: false, Held: marks));
            fight.UntilStepFrom(Cells(2));
            fight.Holds(SessionSpellCaster.StonedSpellFlag);
            fight.Hold(Cells(6), 8, marks);
            Assert.AreEqual((Cells(2), (GoalType?)null), (fight.At, fight.Main), $"{rules}: during the hold");
            fight.Holds(SessionSpellCaster.StonedSpellFlag, on: false);
            fight.Hold(Cells(6), 8, marks);
            Assert.AreEqual(Cells(6), fight.At, $"{rules}: after the hold");
        }
    }

    [TestMethod]
    [DataRow(Walk, true)]
    [DataRow(Run, false)]
    [DataRow(Far, true)]
    [DataRow(Loot, true)]
    [DataRow(Strike, true)]
    public void The_start_of_a_paralysis_ends_a_walk_and_an_approach_at_once(string way, bool ends)
    {
        using var fight = new Fight(foe: Cells(8), run: way == Run).Peace();
        Set(fight, way);
        fight.UntilStepFrom(Cells(2));
        fight.Holds(SessionSpellCaster.ParalysedCritterFlag, paralysis: true);
        Assert.AreEqual((ends ? 1 : 0, ends), (fight.HoldStarts(), fight.Main is null));
        fight.Finish();
        Assert.AreEqual((Cells(2), (GoalType?)null, false), (fight.At, fight.Main, fight.HasAttack));
    }

    [TestMethod]
    public void A_running_hero_who_is_entangled_runs_on_in_Original_alone()
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules, run: true).Peace();
            Set(fight, Run);
            fight.UntilStepFrom(Cells(2));
            fight.Holds(SessionSpellCaster.EntangledSpellFlag);
            Assert.AreEqual(0, fight.HoldStarts());
            fight.Finish();
            Assert.AreEqual((rules == RuleMode.Original ? Cells(6) : Cells(2), (GoalType?)null), (fight.At, fight.Main), $"{rules}");
        }
    }

    [TestMethod]
    [DataRow(Walk)]
    [DataRow(Loot)]
    public void A_stoned_hero_in_his_turn_pays_no_more_and_loses_the_turn_to_an_approach_in_Original(string way)
    {
        foreach (var rules in Modes)
        {
            using var fight = new Fight(rules);
            Set(fight, way);
            fight.UntilStepFrom(Cells(0));
            var points = fight.Points;
            fight.Holds(SessionSpellCaster.StonedSpellFlag);
            fight.Finish();
            Assert.AreEqual((GoalType?)null, fight.Main);
            var loses = way == Loot && rules == RuleMode.Original;
            Assert.AreEqual(!loses, fight.HeroTurn, $"{rules} {way}");
            if (!loses) Assert.AreEqual(points, fight.Points, $"{rules} {way}");
        }
    }
}
