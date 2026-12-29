using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The entries of the menu of a target from what the game answers.</summary>
[TestClass]
public sealed class PadTargetMenuTests
{
    private static readonly ObjectPressAnswer Talk = new(ObjectPressBranch.Talk, HeroClickGoal.Talk), Open = new(ObjectPressBranch.Inventory, HeroClickGoal.UseContainer),
        Take = new(ObjectPressBranch.Inventory, HeroClickGoal.Pickup), Door = new(ObjectPressBranch.Door, HeroClickGoal.UseObject), Attack = new(ObjectPressBranch.Attack, HeroClickGoal.Attack);

    private static SessionActionChance Chance(int percent) => new(new ActionChance(ActionChanceWord.Percent, percent));

    // "Talk|Look closely|-Attack: why": a minus for a grey entry.
    private static string Shown(PadTargetFacts facts) =>
        string.Join("|", PadTargetMenu.Entries(facts).Select(entry => (entry.Grey ? "-" : "") + entry.Text + (entry.Detail.Length > 0 ? ": " + entry.Detail : "")));

    [TestMethod]
    public void A_person_a_chest_a_door_a_thing_and_a_body_have_their_own_entries()
    {
        Assert.AreEqual("Talk|Look closely|Pick the pocket|Attack|Without walking up",
            Shown(new(Talk) { Tells = true, Pocket = new(), Attack = Attack, Somebody = true, FromHere = true }));
        Assert.AreEqual("Open|Look closely|Pick the lock: 74 %|Disarm the trap: too hard|Break it open|-Without walking up: out of reach",
            Shown(new(Open) { Tells = true, Lock = new(Chance: Chance(74)), Trap = new(Chance: new(new ActionChance(ActionChanceWord.TooHard))), Attack = Attack }));
        Assert.AreEqual("Close|-Look closely: nothing to tell|Break it open|Without walking up", Shown(new(Door) { Thing = PadTargetThing.OpenDoor, Attack = Attack, FromHere = true }));
        Assert.AreEqual("Take|Look closely|Draw it nearer|-Without walking up: out of reach", Shown(new(Take) { Tells = true, Steps = 1 }));
        Assert.AreEqual("Search|Look closely|-Draw it nearer: one step away at most|-Without walking up: out of reach", Shown(new(Open) { Tells = true, Thing = PadTargetThing.Body, Steps = 2 }));
        Assert.AreEqual("Take|Look closely|-Draw it nearer: it lies at your feet|Without walking up", Shown(new(Take) { Tells = true, FromHere = true }));
        Assert.AreEqual("Look closely|Attack it", Shown(new(default(ObjectPressAnswer)) { Tells = true, Attack = Attack }), "a tree");
    }

    [TestMethod]
    public void A_better_follower_is_named_and_the_hero_has_an_entry_of_his_own()
    {
        Assert.AreEqual("Open|Look closely|Pick the lock: Virgil, 74 %|Pick it myself: 30 %|Disarm the trap: Magnus, sure|Disarm it myself: sure, takes the fate point|Without walking up", Shown(new(Open)
        {
            Tells = true, FromHere = true, Lock = new("Virgil", Chance(74)), LockMyself = new(Chance: Chance(30)),
            Trap = new("Magnus", new(new ActionChance(ActionChanceWord.Sure))), TrapMyself = new(Chance: new(new ActionChance(ActionChanceWord.SureWithFate))),
        }));
        Assert.AreEqual("Open|Look closely|Pick the lock: Virgil|Pick it myself|Without walking up",
            Shown(new(Open) { Tells = true, FromHere = true, Lock = new("Virgil"), LockMyself = new() }), "the Original rules tell no chance, and the entries act all the same");
        Assert.AreEqual("Open|Look closely|-Pick the lock: cannot be done|Without walking up", Shown(new(Open) { Tells = true, FromHere = true, Lock = new(Chance: new(null, GameSessionFailure.InvalidLockpick)) }));
    }

    [TestMethod]
    public void In_a_round_the_entries_stay_with_their_points()
    {
        Assert.AreEqual("Open: 3 points|Look closely|-Pick the lock: Virgil cannot in your turn|Pick it myself: 30 %, 4 points|Disarm the trap: 50 %, 4 points|Break it open: 5 points|Without walking up: 2 points", Shown(new(Open)
        {
            Tells = true, CombatMode = true, Points = 3, FromHere = true, FromHerePoints = 2, Lock = new("Virgil", Chance(74), Cannot: "Virgil cannot in your turn"), LockMyself = new(Chance: Chance(30), Points: 4),
            Trap = new(Chance: Chance(50), Points: 4), Attack = Attack, AttackPoints = 5,
        }));
        Assert.AreEqual("Take: 1 point|Look closely|-Draw it nearer: not with the weapon ready|-Without walking up: out of reach", Shown(new(Take) { Tells = true, CombatMode = true, Points = 1, Steps = 1 }));
        Assert.AreEqual("Attack: 4 points|Look closely|Pick the pocket: 4 points|Without walking up: 4 points",
            Shown(new(Attack) { Tells = true, CombatMode = true, Points = 4, FromHere = true, FromHerePoints = 4, Pocket = new(Points: 4), Attack = Attack, AttackPoints = 4, Somebody = true }), "the attack is what A does: it has one entry");
    }

    [TestMethod]
    public void What_the_press_refuses_is_said_and_a_companion_can_still_be_attacked()
    {
        Assert.AreEqual("-What A does: a companion, no attack|Look closely|Attack", Shown(new(new ObjectPressAnswer(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.CompanionWithoutLeftAlt))
        { Tells = true, CombatMode = true, Attack = Attack, Somebody = true }));
        Assert.AreEqual("Talk|Look closely|-Attack: not as a body of air|Without walking up",
            Shown(new(Talk) { Tells = true, FromHere = true, Somebody = true, Attack = new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.BodyOfAir) }));
        Assert.AreEqual("Talk|Look closely|Throw at them|Without walking up", Shown(new(Talk) { Tells = true, FromHere = true, Somebody = true, Attack = Attack with { Throws = true } }));
    }

    [TestMethod]
    public void What_holds_every_press_back_greys_all_but_the_look()
    {
        var facts = new PadTargetFacts(Talk) { Tells = true, Held = PadTargetWords.NotYourTurn, Pocket = new(Points: 4), Attack = Attack, Somebody = true, FromHere = true };
        Assert.AreEqual("-Talk: not your turn|Look closely|-Pick the pocket: not your turn|-Attack: not your turn|-Without walking up: not your turn", Shown(facts));
    }

    [TestMethod]
    public void A_hero_who_is_down_can_order_nothing()
    {
        var down = new ObjectPressAnswer(ObjectPressBranch.None, Refusal: ObjectPressRefusal.HeroCannotAct);
        Assert.AreEqual("-What A does: you cannot act|Look closely|-Pick the pocket: you cannot act|-Pick the lock: you cannot act|-Disarm the trap: you cannot act",
            Shown(new(down) { Tells = true, Pocket = new(), Lock = new(), Trap = new() }));
    }

    [TestMethod]
    [DataRow(AwarenessReason.Blocked, "something stands between you")]
    [DataRow(AwarenessReason.Range, "too far away to see")]
    [DataRow(AwarenessReason.Distance, "too far away to see")]
    [DataRow(AwarenessReason.State, "you cannot see now")]
    [DataRow(AwarenessReason.Invisible, "you do not see this one")]
    public void A_pocket_out_of_sight_tells_why_the_game_refuses_it(AwarenessReason why, string text) => Assert.AreEqual(text, PadTargetWords.Unseen(why));

    [TestMethod]
    public void An_order_holds_only_while_its_entry_says_what_the_player_read()
    {
        PadTargetEntry talk = new(PadTargetOrder.Act, "Talk"), attack = new(PadTargetOrder.Act, "Attack"), pocket = new(PadTargetOrder.PickPocket, "Pick the pocket");
        Assert.IsTrue(PadTargetMenu.Holds([talk, pocket], [attack, pocket with { Detail = "4 points" }], PadTargetOrder.PickPocket));
        Assert.IsFalse(PadTargetMenu.Holds([talk], [attack], PadTargetOrder.Act), "another act");
        Assert.IsFalse(PadTargetMenu.Holds([pocket], [pocket with { Grey = true }], PadTargetOrder.PickPocket), "grey since");
        Assert.IsFalse(PadTargetMenu.Holds([pocket], [talk], PadTargetOrder.PickPocket), "gone");
        Assert.IsFalse(PadTargetMenu.Holds([], [pocket], PadTargetOrder.PickPocket), "never read");
    }

    [TestMethod]
    public void Every_word_of_a_chance_has_its_text()
    {
        Assert.AreEqual(string.Empty, PadChance.Text(null));
        Assert.AreEqual(string.Empty, PadChance.Text(new(null, GameSessionFailure.InvalidLockpick)));
        foreach (var word in Enum.GetValues<ActionChanceWord>()) Assert.IsTrue(PadChance.Text(new(new ActionChance(word, word == ActionChanceWord.Percent ? 5 : null))).Length > 0, word.ToString());
    }
}
