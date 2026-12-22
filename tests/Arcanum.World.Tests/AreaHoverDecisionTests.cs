using Arcanum.Data.Area;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4749: what a left click would do at the pointed spot and what the press pick sees through, over scripted answers (the viewer's hover smoke
/// keeps the drawn pick, the tooltip and the cursor).</summary>
[TestClass]
public sealed class AreaHoverDecisionTests
{
    private sealed class Live : IAreaHoverLive
    {
        public bool? Spell;
        public bool HasObject { get; set; } = true;
        public bool CombatAim { get; set; }
        public AreaHoverFoe? Creature;
        public bool AltHeld { get; set; }
        public bool LeftAltHeld { get; set; }
        public int? Corpse, Reach, Speaker, Trigger;
        public AreaHoverItem? Thing;
        public AreaHoverAction Floor = AreaHoverAction.Walk;
        public bool? SpellPasses() => Spell;
        public AreaHoverFoe? Foe() => Creature;
        public int? CorpseDistance() => Corpse;
        public int? HeroReach() => Reach;
        public int? SpeakerDistance() => Speaker;
        public int? TriggerDistance() => Trigger;
        public AreaHoverItem? Item() => Thing;
        public AreaHoverAction Ground() => Floor;
    }

    private static AreaHoverAction Decide(Live live) => AreaHoverDecision.Decide(live);

    [TestMethod]
    public void The_spell_cursor_answers_every_point_and_bare_ground_answers_without_an_object()
    {
        Assert.AreEqual(AreaHoverAction.Cast, Decide(new() { Spell = true, Speaker = 1 }));
        Assert.AreEqual(AreaHoverAction.CastNoTarget, Decide(new() { Spell = false }));
        Assert.AreEqual(AreaHoverAction.NoRoute, Decide(new() { HasObject = false, Speaker = 1, Floor = AreaHoverAction.NoRoute }));
    }

    [TestMethod]
    public void In_combat_a_living_foe_is_attacked_and_a_follower_only_with_left_Alt()
    {
        var foe = new AreaHoverFoe(false, false, true, 5);
        Assert.AreEqual(AreaHoverAction.Attack, Decide(new() { CombatAim = true, Creature = foe, Reach = 5 }));
        Assert.AreEqual(AreaHoverAction.WalkToAttack, Decide(new() { CombatAim = true, Creature = foe, Reach = 4, Speaker = 1 }));
        Assert.AreEqual(AreaHoverAction.None, Decide(new() { CombatAim = true, Creature = foe }), "no attack or a hero that cannot act");
        Assert.AreEqual(AreaHoverAction.None, Decide(new() { CombatAim = true, Creature = foe with { Fights = false }, Reach = 9 }));
        var follower = foe with { Follower = true };
        Assert.AreEqual(AreaHoverAction.None, Decide(new() { CombatAim = true, Creature = follower, Reach = 9, AltHeld = true }));
        Assert.AreEqual(AreaHoverAction.Attack, Decide(new() { CombatAim = true, Creature = follower, Reach = 9, LeftAltHeld = true }));
    }

    [TestMethod]
    public void In_combat_a_corpse_is_looted_only_with_Alt()
    {
        var dead = new AreaHoverFoe(true, false, true, 1);
        Assert.AreEqual(AreaHoverAction.None, Decide(new() { CombatAim = true, Creature = dead, Corpse = 1 }));
        Assert.AreEqual(AreaHoverAction.Loot, Decide(new() { CombatAim = true, Creature = dead, Corpse = 1, AltHeld = true }));
        Assert.AreEqual(AreaHoverAction.WalkToLoot, Decide(new() { CombatAim = true, Creature = dead, Corpse = 2, AltHeld = true }));
        Assert.AreEqual(AreaHoverAction.None, Decide(new() { CombatAim = true, Creature = dead, AltHeld = true }));
    }

    [TestMethod]
    public void Talk_comes_before_use_before_the_items_and_the_ground()
    {
        Assert.AreEqual(AreaHoverAction.Talk, Decide(new() { Speaker = 4, Trigger = 1 }));
        Assert.AreEqual(AreaHoverAction.WalkToTalk, Decide(new() { Speaker = 5 }));
        Assert.AreEqual(AreaHoverAction.Use, Decide(new() { Trigger = 2, Thing = new(true, false, 0) }));
        Assert.AreEqual(AreaHoverAction.WalkToUse, Decide(new() { Trigger = 3 }));
        Assert.AreEqual(AreaHoverAction.PickUp, Decide(new() { Thing = new(true, false, 0) }));
        Assert.AreEqual(AreaHoverAction.WalkToPickUp, Decide(new() { Thing = new(true, false, 1) }));
        Assert.AreEqual(AreaHoverAction.Loot, Decide(new() { Thing = new(false, false, 1) }));
        Assert.AreEqual(AreaHoverAction.WalkToLoot, Decide(new() { Thing = new(false, false, 2) }));
        Assert.AreEqual(AreaHoverAction.Talk, Decide(new() { Thing = new(false, true, 2) }), "spoken-with-dead body");
        Assert.AreEqual(AreaHoverAction.Walk, Decide(new()));
    }

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, long x, long y) => new(Key(index), 0, 16, 1, "p", "p", "r", "s", AreaScope.Core, null, x, y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private sealed class Pick : IAreaPickLive
    {
        public bool AttackMapActive { get; set; } = true;
        public bool HeroInCombatMode { get; set; } = true;
        public bool OtherCursorArmed { get; set; }
        public readonly HashSet<string> Tree = ["followed"];
        public IReadOnlySet<string> FollowerTree() => Tree;
        public PickHideRules.Box? DeadBox() => new(0, 10, 0, 10);
        /// <summary>Where a walked NPC stands now, by its row's source index (ARC-INPUT-2579); a row not listed stands on its map cell.</summary>
        public readonly Dictionary<int, (long X, long Y)> Walked = [];
        public (long X, long Y) LiveCell(AreaObjectRecord row) => Walked.TryGetValue(row.Key.SourceIndex, out var cell) ? cell : (row.WorldX!.Value, row.WorldY!.Value);
        public bool IsCompanion(AreaObjectKey key) => key == Key(0);
        public AreaPickTarget? Target(AreaObjectKey key) => key.SourceIndex switch
        {
            1 => new("followed", false, Row(1, 99, 99)),
            2 => new("corpse", true, Row(2, 5, 5)),
            3 => new("far-corpse", true, Row(3, 50, 5)),
            4 => new("alive", false, Row(4, 5, 5)),
            _ => null,
        };
    }

    [TestMethod]
    public void The_press_sees_through_followers_and_the_boxed_dead_only_in_combat_without_Alt()
    {
        var spared = AreaPickSparing.Spared(new Pick(), altHeld: false)!;
        CollectionAssert.AreEqual(new[] { true, true, true, false, false, false }, Enumerable.Range(0, 6).Select(i => spared(Key(i))).ToArray());
        Assert.IsNull(AreaPickSparing.Spared(new Pick(), altHeld: true));
        Assert.IsNull(AreaPickSparing.Spared(new Pick { AttackMapActive = false }, false));
        Assert.IsNull(AreaPickSparing.Spared(new Pick { HeroInCombatMode = false }, false));
        Assert.IsNull(AreaPickSparing.Spared(new Pick { OtherCursorArmed = true }, false));
    }

    [TestMethod]
    public void The_box_tests_a_corpse_on_the_cell_it_stands_on_now()
    {
        // ARC-INPUT-2579: corpse 2 has a map cell inside the box but died after walking out; corpse 3 has a map cell outside but died inside.
        var pick = new Pick();
        pick.Walked[2] = (11, 5); pick.Walked[3] = (10, 0);
        var spared = AreaPickSparing.Spared(pick, altHeld: false)!;
        Assert.IsFalse(spared(Key(2)));
        Assert.IsTrue(spared(Key(3)));
    }
}
