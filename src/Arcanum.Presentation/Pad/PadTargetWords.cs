using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the pad says A does with a target: the word, and whether A does it. Without a word A does nothing and there is nothing to say.</summary>
public readonly record struct PadTargetWord(string Text, bool Acts)
{
    /// <summary>The word; empty also in a value nobody made.</summary>
    public string Text { get => field ?? string.Empty; } = Text;
}

/// <summary>What a thing is, as far as the word of A needs it.</summary>
public enum PadTargetThing { Other, Body, OpenDoor }

/// <summary>
/// The word of A at a target, from what the press itself answers (<see cref="AreaObjectPress.WouldDo"/>), and with what the pad presses. Neither knows a rule: the click
/// rules decide, and what they refuse is said here in words.
/// </summary>
public static class PadTargetWords
{
    public const string GoThere = "Go there";

    /// <summary>Another one in the round has the turn.</summary>
    public static PadTargetWord NotYourTurn { get; } = new("not your turn", false);

    /// <summary>Something else holds every press on the world back: a cast, an open choice, a change of place.</summary>
    public static PadTargetWord NotNow { get; } = new("not now", false);

    /// <summary>Why the hero does not see somebody, though the picture shows him: the game asks for a free line and for the distance his Perception reaches.</summary>
    public static string Unseen(AwarenessReason why) => why switch
    {
        AwarenessReason.Blocked => "something stands between you", AwarenessReason.Range or AwarenessReason.Distance => "too far away to see",
        AwarenessReason.State => "you cannot see now", _ => "you do not see this one",
    };

    /// <summary>What goes with the press: Alt at the dead in combat mode, which searches the body there. Never at anything else, where Alt means attack.</summary>
    public static ObjectPressKeys Keys(bool combatMode, bool dead) => new(Alt: combatMode && dead);

    /// <summary>The word now: what holds every press back comes before what the press would do.</summary>
    public static PadTargetWord Now(bool held, bool anotherHasTheTurn, ObjectPressAnswer answer, PadTargetThing thing = PadTargetThing.Other) =>
        held ? NotNow : anotherHasTheTurn ? NotYourTurn : Of(answer, thing);

    public static PadTargetWord Of(ObjectPressAnswer answer, PadTargetThing thing = PadTargetThing.Other) => answer switch
    {
        { Refusal: not ObjectPressRefusal.None and var why } => new(Why(why), false),
        { Goal: HeroClickGoal.Attack or HeroClickGoal.AttemptAttack } => new(answer.Throws ? "Throw" : "Attack", true),
        { Goal: HeroClickGoal.Talk } => new("Talk", true),
        { Goal: HeroClickGoal.Pickup } => new("Take", true),
        { Goal: HeroClickGoal.UseContainer } => new(thing == PadTargetThing.Body ? "Search" : "Open", true),
        { Goal: HeroClickGoal.UseObject, Branch: ObjectPressBranch.Door } => new(thing == PadTargetThing.OpenDoor ? "Close" : "Open", true),
        { Goal: HeroClickGoal.UseObject } => new("Use", true),
        { Goal: HeroClickGoal.WalkToTrap } => new(GoThere, true),
        { Goal: HeroClickGoal.Immediate } => new("Pull", true),
        _ => default,
    };

    private static string Why(ObjectPressRefusal refusal) => refusal switch
    {
        ObjectPressRefusal.HeroCannotAct => "you cannot act",
        ObjectPressRefusal.CorpseWithoutAlt => "dead",
        ObjectPressRefusal.CompanionWithoutLeftAlt => "a companion, no attack",
        ObjectPressRefusal.BodyOfAir => "not as a body of air",
        ObjectPressRefusal.OtherShape => "not in this shape",
        ObjectPressRefusal.CannotBeAttacked => "cannot be attacked",
        ObjectPressRefusal.ExitClosed => "no way through",
        _ => "not now",
    };
}
