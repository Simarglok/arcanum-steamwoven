using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.World.Tests;

/// <summary>A press on an object by its key: the order of its branches, its guards, and what it says it would do.</summary>
[TestClass]
public sealed class AreaObjectPressTests
{
    private static readonly AreaObjectKey Thing = new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100);

    private static AreaObjectRecord Row => new(Thing, 0, 16, 1, "p", "p", "r", "s", AreaScope.Core, null, 5, 5,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    // The world of one object: the names it has, and a line for each thing the press did.
    private sealed class Port : IObjectPressPort
    {
        public readonly List<string> Done = [];
        public bool Held, Choosing, Gone, Enters, Closed, Pull;
        public string? Answers;
        public string? Speaker, Trigger, Door, Item;
        public HeroClickTarget Kind = HeroClickTarget.Other;
        public bool TargetDead;
        public AreaCombatTarget? Creature;
        public AreaHeroObjectClick Click = new(AreaHeroObjectClickKind.NotAttack);

        public bool Stands(AreaObjectKey key) => !Gone;
        public bool HeroActing { get; set; } = true;
        public (bool BodyOfAir, bool Polymorphed) HeroForm { get; set; }
        public bool CombatMap { get; set; } = true;
        public bool HeroInCombatMode { get; set; }
        public AreaCombatTarget? Foe(AreaObjectKey key) => Creature;
        public bool EntersCombatMode(AreaObjectKey key, ObjectPressKeys keys) => Enters && !HeroInCombatMode;
        public AreaHeroObjectClick ThingAttack(AreaObjectKey key) => Click;
        public bool ThrowsByDefault { get; set; }
        public string? TalkTarget(AreaObjectKey key) => Speaker;
        public string? UseTarget(AreaObjectKey key) => Trigger;
        public bool ExitClosed(AreaObjectKey key) => Closed;
        public string? DoorTarget(AreaObjectKey key) => Door;
        public string? InventoryTarget(AreaObjectKey key) => Item;
        public HeroClickFacts ClickFacts(string target, bool alt, bool shift) => new(HeroActing, false, false, false, HeroInCombatMode, Kind, TargetDead: TargetDead,
            Alt: alt, Shift: shift, HeroBodyOfAir: HeroForm.BodyOfAir, HeroPolymorphed: HeroForm.Polymorphed);

        public bool WorldHoldsPress() => Held;
        public bool ChoiceHoldsPress() => Choosing;
        public void EndDoorWalk() => Done.Add("end-door-walk");
        public bool EnterCombatMode(AreaObjectKey key, ObjectPressKeys keys)
        {
            if (!EntersCombatMode(key, keys)) return false;
            Done.Add("combat-mode"); HeroInCombatMode = true;
            return true;
        }
        public bool Near, RefusesWeapon;
        public bool ActsFromHere(HeroClickGoal goal, string target) => Near && target == (Speaker ?? Trigger ?? Door ?? Item);
        public bool StrikesFromHere(AreaObjectRecord target) => Near;
        public void ReadyWeapon() { Done.Add("ready"); HeroInCombatMode = !RefusesWeapon; }
        public bool AnotherHasTheTurn { get; set; }
        public void WaitForTurn() => Done.Add("wait");
        private bool Asked(string branch) { Done.Add(branch); return Answers == branch; }
        public bool Attack(AreaObjectKey key, ObjectPressKeys keys) => Asked("attack");
        public void EndAttack() => Done.Add("end-attack");
        public bool Talk(AreaObjectKey key, ObjectPressKeys keys) => Asked("talk");
        public bool Use(AreaObjectKey key, ObjectPressKeys keys) => Asked("use");
        public bool UseDoor(AreaObjectKey key, ObjectPressKeys keys) => Asked("door");
        public bool TakeOrSearch(AreaObjectKey key, ObjectPressKeys keys, out bool atOnce) { atOnce = Pull; return Asked("inventory"); }
        public void SetApproachGait() => Done.Add("gait");
    }

    private static AreaCombatTarget Creature(bool dead = false, bool follower = false, bool fights = true) =>
        new("npc:1", Row, dead, follower, new(default, fights ? Fighter() : null));

    private static SessionCritterCombat Fighter() => (SessionCritterCombat)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(SessionCritterCombat));

    private static ObjectPressAnswer Ask(Port port, ObjectPressKeys keys = default)
    {
        var answer = new AreaObjectPress(port).WouldDo(Thing, keys);
        Assert.AreEqual(0, port.Done.Count, "asking does nothing");
        return answer;
    }

    [TestMethod]
    public void TheAttackByKeyReadiesTheWeaponFirstAndOnlyThen()
    {
        ObjectPressKeys keys = new(Alt: true, LeftAlt: true);
        var port = new Port { Creature = Creature(), Answers = "attack" };
        Assert.AreEqual(new(ObjectPressBranch.Attack, HeroClickGoal.Attack), new AreaObjectPress(port).WouldAttack(Thing, keys));
        Assert.AreEqual(0, port.Done.Count, "asking does nothing");
        Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).AttackByKey(Thing, keys));
        CollectionAssert.AreEqual(new[] { "end-door-walk", "ready", "attack" }, port.Done);
        port.Done.Clear();
        new AreaObjectPress(port).AttackByKey(Thing, keys);
        CollectionAssert.AreEqual(new[] { "end-door-walk", "attack" }, port.Done, "it is ready already");
        var refused = new Port { Creature = Creature(), RefusesWeapon = true };
        Assert.AreEqual(ObjectPressOutcome.Held, new AreaObjectPress(refused).AttackByKey(Thing, keys));
        CollectionAssert.AreEqual(new[] { "end-door-walk", "ready" }, refused.Done);
        var waits = new Port { Creature = Creature(), AnotherHasTheTurn = true };
        Assert.AreEqual(ObjectPressOutcome.WaitsForTurn, new AreaObjectPress(waits).AttackByKey(Thing, keys));
        CollectionAssert.AreEqual(new[] { "end-door-walk", "ready", "wait" }, waits.Done, "a round that begins with another's turn");
        foreach (var held in new[] { new Port { Held = true }, new Port { Choosing = true }, new Port { Gone = true } })
        {
            var press = new AreaObjectPress(held);
            var done = false;
            Assert.AreNotEqual(ObjectPressOutcome.Taken, press.AttackByKey(Thing, keys));
            Assert.AreNotEqual(ObjectPressOutcome.Taken, press.SkillByKey(Thing, () => done = true));
            Assert.AreEqual((0, false), (held.Done.Count, done), "what holds a press back holds an attack and a skill back");
        }
    }

    [TestMethod]
    public void WhatCannotBeAttackedSaysSo()
    {
        ObjectPressKeys keys = new(Alt: true, LeftAlt: true);
        ObjectPressAnswer Attack(Port port) => new AreaObjectPress(port).WouldAttack(Thing, keys);
        Assert.AreEqual(HeroClickGoal.Attack, Attack(new() { Creature = Creature(follower: true) }).Goal, "a companion with the left Alt");
        Assert.AreEqual(default, Attack(new() { Creature = Creature(dead: true) }));
        Assert.AreEqual(default, Attack(new()), "a thing that is no target of an attack");
        Assert.AreEqual(default, Attack(new() { Creature = Creature(), CombatMap = false }));
        Assert.AreEqual(ObjectPressRefusal.CannotBeAttacked, Attack(new() { Creature = Creature(fights: false) }).Refusal);
        Assert.AreEqual(ObjectPressRefusal.BodyOfAir, Attack(new() { Click = new(AreaHeroObjectClickKind.BodyOfAir) }).Refusal);
        Assert.AreEqual(ObjectPressRefusal.HeroCannotAct, Attack(new() { Creature = Creature(), HeroActing = false }).Refusal);
        Assert.IsTrue(new AreaObjectPress(new Port { Creature = Creature() }).StrikesSomebody(Thing) && !new AreaObjectPress(new Port { Creature = Creature(dead: true) }).StrikesSomebody(Thing));
        // The sleeper of a bed goes by a key of its own.
        var sleeper = Creature();
        Assert.AreEqual((sleeper.Row.Key, null, null), (new AreaObjectPress(new Port { Creature = sleeper }).StruckBy(Thing), new AreaObjectPress(new Port { Creature = Creature(dead: true) }).StruckBy(Thing), new AreaObjectPress(new Port()).StruckBy(Thing)));
    }

    [TestMethod]
    public void WhatIsDoneFromWhereTheHeroStandsIsAskedForTheNameThePressUses()
    {
        foreach (var near in new[] { true, false })
        {
            bool From(Port port) { port.Near = near; return new AreaObjectPress(port).FromHere(Thing, default); }
            Assert.AreEqual(near, From(new() { Speaker = "npc:1", Kind = HeroClickTarget.Critter }), "talk");
            Assert.AreEqual(near, From(new() { Trigger = "obj:1", Kind = HeroClickTarget.Scenery }), "use");
            Assert.AreEqual(near, From(new() { Door = "door:1", Kind = HeroClickTarget.Portal }), "door");
            Assert.AreEqual(near, From(new() { Item = "inv:1", Kind = HeroClickTarget.Item }), "take");
            Assert.AreEqual(near, From(new() { Creature = Creature(), HeroInCombatMode = true }), "strike");
            Assert.IsTrue(From(new() { Creature = Creature(), HeroInCombatMode = true, ThrowsByDefault = true }), "a throw needs no step");
            Assert.IsFalse(From(new() { Creature = Creature(follower: true), HeroInCombatMode = true }), "what the press refuses");
        }
    }

    [TestMethod]
    public void ASkillByKeyEndsTheDoorWalkAndTheAttackAsAnArmedSkillsPressDoes()
    {
        var port = new Port();
        Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).SkillByKey(Thing, () => port.Done.Add("skill")));
        CollectionAssert.AreEqual(new[] { "end-door-walk", "end-attack", "skill" }, port.Done);
    }

    private static readonly string[] Order = ["attack", "talk", "use", "door", "inventory"];

    [TestMethod]
    public void TheBranchesAreAskedInOneOrderAndTheFirstThatTakesThePressEndsIt()
    {
        for (var taking = 0; taking < Order.Length; taking++)
        {
            var port = new Port { Answers = Order[taking] };
            Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).Press(Thing, default));
            string[] wanted = taking == 0 ? ["attack"] : ["attack", "end-attack", .. Order[1..(taking + 1)], "gait"];
            CollectionAssert.AreEqual(wanted, port.Done, string.Join(",", port.Done));
        }
        var none = new Port();
        Assert.AreEqual(ObjectPressOutcome.NotTaken, new AreaObjectPress(none).Press(Thing, default));
        CollectionAssert.AreEqual(new[] { "attack", "end-attack", "talk", "use", "door", "inventory" }, none.Done, "an object that takes no press sets no gait");
    }

    [TestMethod]
    public void ThePullOfAnAltPressBuildsNoGoalAndSetsNoGait()
    {
        var port = new Port { Answers = "inventory", Pull = true };
        Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).Press(Thing, new(Alt: true)));
        Assert.AreEqual("inventory", port.Done[^1]);
    }

    [TestMethod]
    public void AnAttackerTakesTheHeroIntoCombatModeBeforeTheBranches()
    {
        var port = new Port { Enters = true, Answers = "attack" };
        Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).Press(Thing, default));
        CollectionAssert.AreEqual(new[] { "combat-mode", "attack" }, port.Done);

        var waiting = new Port { Enters = true, Answers = "attack", AnotherHasTheTurn = true };
        Assert.AreEqual(ObjectPressOutcome.WaitsForTurn, new AreaObjectPress(waiting).Press(Thing, default));
        CollectionAssert.AreEqual(new[] { "combat-mode" }, waiting.Done, "the caller says that the press waits");
        waiting = new Port { Enters = true, AnotherHasTheTurn = true };
        Assert.AreEqual(ObjectPressOutcome.WaitsForTurn, new AreaObjectPress(waiting).PressByKey(Thing, default));
        CollectionAssert.AreEqual(new[] { "end-door-walk", "combat-mode", "wait" }, waiting.Done);
    }

    [TestMethod]
    public void APressByKeyAloneMeetsTheGuardsOfTheWorld()
    {
        foreach (var held in new[] { new Port { Held = true }, new Port { Choosing = true } })
        {
            Assert.AreEqual(ObjectPressOutcome.Held, new AreaObjectPress(held).PressByKey(Thing, default));
            Assert.AreEqual(0, held.Done.Count);
        }
        var gone = new Port { Gone = true, Answers = "door" };
        Assert.AreEqual(ObjectPressOutcome.NotTaken, new AreaObjectPress(gone).PressByKey(Thing, default));
        Assert.AreEqual(0, gone.Done.Count, "a thing that is gone is not pressed");
        Assert.AreEqual(default, Ask(new Port { Gone = true, Item = "inv:1", Kind = HeroClickTarget.Item }));
        var port = new Port { Answers = "door" };
        Assert.AreEqual(ObjectPressOutcome.Taken, new AreaObjectPress(port).PressByKey(Thing, default));
        Assert.AreEqual("end-door-walk", port.Done[0]);
    }

    [TestMethod]
    public void WhatAPressWouldDoIsTheClickRulesAnswerForTheBranchThatTakesIt()
    {
        Assert.AreEqual(new(ObjectPressBranch.Talk, HeroClickGoal.Talk), Ask(new Port { Speaker = "npc:1", Kind = HeroClickTarget.Critter }));
        Assert.AreEqual(new(ObjectPressBranch.Use, HeroClickGoal.UseObject), Ask(new Port { Trigger = "obj:1", Kind = HeroClickTarget.Scenery }));
        Assert.AreEqual(new(ObjectPressBranch.Use, Refusal: ObjectPressRefusal.ExitClosed), Ask(new Port { Trigger = "obj:1", Closed = true, Kind = HeroClickTarget.Scenery }));
        Assert.AreEqual(new(ObjectPressBranch.Door, HeroClickGoal.UseObject), Ask(new Port { Door = "door:1", Kind = HeroClickTarget.Portal }), "a door and a window open");
        Assert.AreEqual(new(ObjectPressBranch.Inventory, HeroClickGoal.UseContainer), Ask(new Port { Item = "inv:1", Kind = HeroClickTarget.Container }));
        Assert.AreEqual(new(ObjectPressBranch.Inventory, HeroClickGoal.Pickup), Ask(new Port { Item = "inv:1", Kind = HeroClickTarget.Item }));
        var body = new Port { Item = "inv:1", Kind = HeroClickTarget.Critter, TargetDead = true, Creature = Creature(dead: true) };
        Assert.AreEqual(new(ObjectPressBranch.Inventory, HeroClickGoal.UseContainer), Ask(body));
        Assert.AreEqual(new(ObjectPressBranch.Inventory, HeroClickGoal.Immediate), Ask(body, new(Alt: true)), "the Alt pull");
        body.HeroInCombatMode = true;
        Assert.AreEqual(new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.CorpseWithoutAlt), Ask(body));
        Assert.AreEqual(new(ObjectPressBranch.Inventory, HeroClickGoal.UseContainer), Ask(body, new(Alt: true)));
        Assert.AreEqual(default, Ask(new Port()), "bare scenery");
        Assert.AreEqual(ObjectPressRefusal.HeroCannotAct, Ask(new Port { HeroActing = false, Door = "door:1", Kind = HeroClickTarget.Portal }).Refusal);
    }

    [TestMethod]
    public void WhoAttacksTheHeroIsAttackedAndACompanionOnlyWithTheLeftAlt()
    {
        var attacker = new Port { Enters = true, Creature = Creature(), Speaker = "npc:1", Kind = HeroClickTarget.Critter };
        Assert.AreEqual(new(ObjectPressBranch.Attack, HeroClickGoal.Attack, EntersCombatMode: true), Ask(attacker), "not the talk the hover names");
        attacker.HeroForm = (true, false);
        Assert.AreEqual(new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.BodyOfAir, EntersCombatMode: true), Ask(attacker));

        var companion = new Port { HeroInCombatMode = true, Creature = Creature(follower: true) };
        Assert.AreEqual(ObjectPressRefusal.CompanionWithoutLeftAlt, Ask(companion).Refusal);
        Assert.AreEqual(ObjectPressRefusal.CompanionWithoutLeftAlt, Ask(companion, new(Alt: true)).Refusal, "the right Alt is none");
        Assert.AreEqual(HeroClickGoal.Attack, Ask(companion, new(Alt: true, LeftAlt: true)).Goal);

        var foe = new Port { HeroInCombatMode = true, Creature = Creature(), ThrowsByDefault = true };
        Assert.AreEqual(new(ObjectPressBranch.Attack, HeroClickGoal.AttemptAttack, Throws: true), Ask(foe, new(Shift: true)));
        Assert.AreEqual(ObjectPressRefusal.CannotBeAttacked, Ask(new Port { HeroInCombatMode = true, Creature = Creature(fights: false) }).Refusal);
        Assert.AreEqual(ObjectPressBranch.Talk, Ask(new Port { CombatMap = false, Creature = Creature(), Speaker = "npc:1", Kind = HeroClickTarget.Critter }).Branch);
    }

    [TestMethod]
    public void AHeroInAnotherShapeIsRefusedTheThingsTheClickRulesRefuse()
    {
        ObjectPressAnswer Shaped(Port port, ObjectPressKeys keys = default) { port.HeroForm = (false, true); return Ask(port, keys); }
        Assert.AreEqual(new(ObjectPressBranch.Door, Refusal: ObjectPressRefusal.OtherShape), Shaped(new Port { Door = "door:1", Kind = HeroClickTarget.Portal }));
        Assert.AreEqual(ObjectPressRefusal.OtherShape, Shaped(new Port { Item = "inv:1", Kind = HeroClickTarget.Container }).Refusal);
        Assert.AreEqual(HeroClickGoal.Talk, Shaped(new Port { Speaker = "npc:1", Kind = HeroClickTarget.Critter }).Goal, "a talk is not refused");
    }

    [TestMethod]
    public void AThingIsAttackedInCombatModeWithAltAlone()
    {
        Port Door(AreaHeroObjectClickKind kind) => new() { HeroInCombatMode = true, Door = "door:1", Kind = HeroClickTarget.Portal, Click = new(kind) };
        Assert.AreEqual(new(ObjectPressBranch.Door, HeroClickGoal.UseObject), Ask(Door(AreaHeroObjectClickKind.Attack)), "without Alt the door opens");
        Assert.AreEqual(new(ObjectPressBranch.Attack, HeroClickGoal.Attack), Ask(Door(AreaHeroObjectClickKind.Attack), new(Alt: true)));
        Assert.AreEqual(new(ObjectPressBranch.Attack, HeroClickGoal.Attack, Throws: true), Ask(Door(AreaHeroObjectClickKind.DefaultThrow), new(Alt: true)));
        Assert.AreEqual(ObjectPressRefusal.BodyOfAir, Ask(Door(AreaHeroObjectClickKind.BodyOfAir), new(Alt: true)).Refusal);
        Assert.AreEqual(ObjectPressRefusal.OtherShape, Ask(Door(AreaHeroObjectClickKind.Silent), new(Alt: true)).Refusal);
        Assert.AreEqual(ObjectPressRefusal.CannotBeAttacked, Ask(Door(AreaHeroObjectClickKind.Refused), new(Alt: true)).Refusal);
    }
}
