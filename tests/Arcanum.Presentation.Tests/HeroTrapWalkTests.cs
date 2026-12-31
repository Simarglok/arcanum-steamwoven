using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The hero's walks with the mouse button held toward a trap on the ground (0x427110, 0x54DE50): he notices it before he steps onto it, and the button's repeats lead him no further onto it in Steamwoven. The traps themselves and who
/// notices them are <c>AreaTrapsTests</c>'.
/// </summary>
public sealed partial class PadTurnTests
{
    private const string Plate = "oid:plate";

    private sealed partial class Fight
    {
        /// <summary>A trap lies on the cell; the hero notices it before he steps onto it unless it is <paramref name="known"/>. The step's gate asks as the client's does.</summary>
        public Fight Trap(CellCoord cell, bool known = false)
        {
            Knows = known;
            _live.KnownTrapOn = at => Knows && !Disarmed && at == cell ? Plate : null;
            var charge = Grid.StepCharge!;
            Grid.StepCharge = (key, gait) =>
            {
                if (key.To == cell && !Disarmed)
                {
                    if (_live.Adapter.HeldWalkStopsBefore(cell)) { HeldBack++; return Ends(); }
                    if (!Knows) { NoticePlate(); return Ends(); }
                }
                var refused = charge(key, gait);
                if (key.To == cell && !Disarmed && refused is null) SetOff++;
                return refused;
            };
            return this;

            string Ends() { StopRoute("ROUTE_STOPPED_BY_TRAP"); return "TRAP"; }
        }

        public bool Disarmed { get; set; }
        /// <summary>The steps onto the trap that were begun and refused because of the held button.</summary>
        public int HeldBack { get; private set; }
        public void NoticePlate() { Knows = true; _live.Adapter.HeldTraps.Notice(Plate); }
    }

    [TestMethod]
    [DataRow(6, RuleMode.Steamwoven)]
    [DataRow(30, RuleMode.Steamwoven)]
    [DataRow(6, RuleMode.Original)]
    public void A_held_button_leads_him_no_further_onto_a_trap_he_has_just_noticed(int away, RuleMode rules)
    {
        using var fight = new Fight(rules).Trap(Cells(3)).Peace();
        fight.Order(new WalkRequest(Cells(away), Ctrl: false));
        fight.Hold(Cells(away), 16);
        Assert.IsTrue(fight.Knows);
        if (rules == RuleMode.Original) { Assert.IsTrue(fight.SetOff > 0, "the next repeat sets it off"); return; }
        Assert.AreEqual((Cells(2), 0, 0), (fight.At, fight.SetOff, fight.HeldBack), "no step onto it is even begun");
        Assert.IsNull(fight.Main, "nothing of the walk is left");

        // Without a new press the button leads him another way, past the trap too, and back to it no further than before.
        var aside = new CellCoord(Cells(3).X, Start.Y + 1);
        fight.Hold(aside, 6);
        Assert.AreEqual(aside, fight.At);
        fight.Hold(Cells(4), 6);
        Assert.AreEqual(Cells(4), fight.At);
        fight.Hold(Start, 8);
        Assert.AreEqual((Cells(4), 0), (fight.At, fight.SetOff));

        // A new click is the player's own decision.
        fight.Order(new WalkRequest(Cells(3), Ctrl: false));
        fight.Finish();
        Assert.AreEqual((Cells(3), 1), (fight.At, fight.SetOff));
    }

    [TestMethod]
    public void A_button_held_on_the_trap_itself_leaves_him_before_it()
    {
        using var fight = new Fight().Trap(Cells(3)).Peace();
        fight.Order(new WalkRequest(Cells(3), Ctrl: false));
        fight.Hold(Cells(3), 12);
        Assert.AreEqual((Cells(2), 0), (fight.At, fight.SetOff));
    }

    [TestMethod]
    public void A_trap_a_companion_notices_during_the_hold_stops_him_before_it()
    {
        using var fight = new Fight().Trap(Cells(6)).Peace();
        fight.Order(new WalkRequest(Cells(10), Ctrl: false));
        fight.Hold(Cells(10), 1);
        fight.NoticePlate();
        fight.Hold(Cells(10), 20);
        Assert.AreEqual((Cells(5), 0), (fight.At, fight.SetOff));
    }

    [TestMethod]
    public void A_trap_beside_the_way_and_one_that_is_gone_stop_nothing()
    {
        using var beside = new Fight().Trap(new(Cells(3).X, Start.Y + 1)).Peace();
        beside.Order(new WalkRequest(Cells(6), Ctrl: false));
        beside.NoticePlate();
        beside.Hold(Cells(6), 12);
        Assert.AreEqual((Cells(6), 0), (beside.At, beside.SetOff));

        using var gone = new Fight().Trap(Cells(3)).Peace();
        gone.Order(new WalkRequest(Cells(6), Ctrl: false));
        gone.Hold(Cells(6), 10);
        Assert.AreEqual(Cells(2), gone.At);
        gone.Disarmed = true;
        gone.Hold(Cells(6), 10);
        Assert.AreEqual(Cells(6), gone.At);
    }

    [TestMethod]
    public void A_trap_known_at_the_press_does_not_stop_the_held_button()
    {
        using var fight = new Fight().Trap(Cells(3), known: true).Peace();
        fight.Order(new WalkRequest(Cells(6), Ctrl: false));
        fight.Hold(Cells(6), 12);
        Assert.AreEqual((Cells(6), 1), (fight.At, fight.SetOff));
    }

    [TestMethod]
    public void The_walk_of_a_gamepad_is_not_held_back()
    {
        using var fight = new Fight().Trap(Cells(3)).Peace();
        fight.Order(new WalkRequest(Cells(6), Ctrl: false));
        fight.Hold(Cells(6), 10);
        Assert.AreEqual(Cells(2), fight.At);
        fight.PadWalk(Cells(6), run: false);
        Assert.AreEqual((Cells(6), 1), (fight.At, fight.SetOff));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_button_held_on_something_behind_the_trap_does_not_lead_him_over_it(bool foe)
    {
        using var fight = new Fight(foe: Cells(4)).Trap(Cells(2)).Peace();
        fight.HoldOnThing(foe, 12);
        Assert.AreEqual((AtDoor, true, 0), (fight.At, fight.Knows, fight.SetOff));
        fight.HoldOnThing(foe, 1); // a new press
        Assert.AreEqual(1, fight.SetOff);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void In_a_round_the_held_button_pays_nothing_before_the_trap(bool fast)
    {
        using var fight = new Fight(fast: fast).Trap(Cells(2));
        fight.Order(new WalkRequest(Cells(3), Ctrl: false));
        fight.Finish();
        var points = fight.Points;
        Assert.AreEqual((AtDoor, true), (fight.At, fight.Knows));
        fight.Hold(Cells(3), 8);
        Assert.AreEqual((AtDoor, 0, points, true), (fight.At, fight.SetOff, fight.Points, fight.HeroTurn));
    }

    [TestMethod]
    public void The_route_of_a_far_walk_steps_onto_no_trap_noticed_during_the_hold()
    {
        using var fight = new Fight().Trap(Cells(4)).Peace();
        fight.Order(new WalkRequest(Cells(40), Ctrl: false));
        fight.UntilStepFrom(Cells(1));
        fight.NoticePlate();
        fight.Order(new WalkRequest(Cells(40), Ctrl: false, Held: true, Repeat: true));
        fight.Finish();
        Assert.AreEqual((Cells(3), 0, 1), (fight.At, fight.SetOff, fight.HeldBack));
        Assert.IsNull(fight.Main);
    }
}
