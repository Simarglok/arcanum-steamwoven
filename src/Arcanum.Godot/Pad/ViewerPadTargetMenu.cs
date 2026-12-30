using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadTargetMenu"/> asks of the client.</summary>
internal interface IViewerPadTargetMenuPort
{
    AreaObjectPress ObjectPress { get; }
    ViewerFollowerSkills FollowerSkills { get; }
    AreaHeroCombatHost Combat { get; }
    /// <summary>The option Always Run, by which the points of a way are counted.</summary>
    bool AlwaysRun { get; }
    /// <summary>The object's row, where the points of an order are counted to.</summary>
    AreaObjectRecord? RowOf(AreaObjectKey key);
    /// <summary>What picking this pocket would begin with now; null for what has none.</summary>
    AreaPickPocketStart? PocketStart(AreaObjectKey key);
    void PickPocket(AreaObjectKey key);
    /// <summary>The name the lockpicks know a door, a window or a container by; null for anything else.</summary>
    string? LockOf(AreaObjectKey key);
    /// <summary>The hero has the points that the lockpicks ask for before they are chosen.</summary>
    bool LockpicksPaid { get; }
    void PickLock(AreaObjectKey key, string lockpicks, bool myself);
    AreaObjectRecord? KnownTrapOf(AreaObjectKey key);
    void Disarm(AreaObjectKey key, bool myself);
}

/// <summary>The menu of a target against the running game: it gathers what the game answers for each entry (<see cref="PadTargetMenu"/>), and carries out the one that was chosen by the functions the mouse and the keys call.</summary>
internal sealed class ViewerPadTargetMenu(ViewerScene scene, IViewerPadTargetMenuPort client)
{
    // What a click would have to hold to attack anything: Alt for a thing, the left Alt for a companion.
    internal static readonly ObjectPressKeys AttackKeys = new(Alt: true, LeftAlt: true);

    /// <summary>Said of a follower who would pick the lock.</summary>
    internal const string NotInYourTurn = " cannot in your turn";

    /// <param name="answer">What A would do.</param>
    /// <param name="held">What holds every press back; null when nothing does.</param>
    public PadTargetFacts Facts(PadNearThing thing, PadTargetThing kind, ObjectPressAnswer answer, ObjectPressKeys keys, PadTargetWord? held, bool tells)
    {
        var (key, press, skills) = (thing.Key, client.ObjectPress, client.FollowerSkills);
        var attack = press.WouldAttack(key, AttackKeys);
        var facts = new PadTargetFacts(answer)
        {
            Held = held, Thing = kind, Tells = tells, Points = Points(answer, key, walks: true), Attack = attack, AttackPoints = Points(attack, key, walks: true), Somebody = press.StrikesSomebody(key),
            CombatMode = client.Combat.HeroInCombatMode, Steps = thing.Steps, FromHere = press.FromHere(key, keys), FromHerePoints = Points(answer, key, walks: false), Pocket = Pocket(key),
        };
        if (client.LockOf(key) is { } name && skills.HeroLockpicks is not null)
        {
            var user = skills.LockUser(name, myself: false);
            var mine = new PadTargetSkill(string.Empty, skills.LockChance(name, null), InRound(TurnBasedRules.UseItemCost), client.LockpicksPaid ? string.Empty : "not enough points");
            // A follower picks as his own order, which the round refuses him in the hero's turn.
            facts = user is null ? facts with { Lock = mine } : facts with
            {
                Lock = new(skills.NameOf(user), skills.LockChance(name, user), null, client.Combat.InRound ? skills.NameOf(user) + NotInYourTurn : string.Empty), LockMyself = mine,
            };
        }
        if (client.KnownTrapOf(key) is { } trap)
        {
            var (user, points) = (skills.TrapUser(trap, myself: false), InRound(TurnBasedRules.UseSkillCost));
            var mine = new PadTargetSkill(string.Empty, skills.TrapChance(trap, null), points);
            facts = user is null ? facts with { Trap = mine } : facts with { Trap = new(skills.NameOf(user), skills.TrapChance(trap, user), points), TrapMyself = mine };
        }
        return facts;
    }

    /// <summary>Carries an order out at the target; <see cref="PadTargetOrder.Act"/> and <see cref="PadTargetOrder.Look"/> are the page's own.</summary>
    public ObjectPressOutcome Carry(PadTargetOrder order, AreaObjectKey key, ObjectPressKeys keys)
    {
        var press = client.ObjectPress;
        ObjectPressOutcome PickLock(bool myself) => client.FollowerSkills.HeroLockpicks is { } lockpicks ? press.SkillByKey(key, () => client.PickLock(key, lockpicks.Entity, myself)) : ObjectPressOutcome.NotTaken;
        return order switch
        {
            PadTargetOrder.PickPocket => press.SkillByKey(key, () => client.PickPocket(key)),
            PadTargetOrder.PickLock => PickLock(myself: false),
            PadTargetOrder.PickLockMyself => PickLock(myself: true),
            PadTargetOrder.Disarm => press.SkillByKey(key, () => client.Disarm(key, myself: false)),
            PadTargetOrder.DisarmMyself => press.SkillByKey(key, () => client.Disarm(key, myself: true)),
            PadTargetOrder.Attack => press.AttackByKey(key, AttackKeys),
            PadTargetOrder.Pull => press.PressByKey(key, new(Alt: true)),
            PadTargetOrder.FromHere => press.PressByKey(key, keys with { Shift = true }),
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        };
    }

    // In a round each attempt takes its points when it is made, not the look into the pocket.
    private PadTargetSkill? Pocket(AreaObjectKey key) => client.PocketStart(key) is not { Open: not PickPocketOpen.Loot } start ? null : new(Points: InRound(TurnBasedRules.UseSkillCost), Cannot: start.Open switch
    {
        PickPocketOpen.Steal => string.Empty, PickPocketOpen.NotAllowed => "not from this one", PickPocketOpen.NotSeen => PadTargetWords.Unseen(start.Sight), _ => "not now",
    });

    private int? InRound(int points) => client.Combat.InRound ? points : null;

    private int? Points(ObjectPressAnswer answer, AreaObjectKey key, bool walks)
    {
        if (answer.Throws) return client.Combat.InRound ? scene.Session?.QueryHeroThrowCost() : null;
        var action = answer.Goal switch
        {
            HeroClickGoal.Attack or HeroClickGoal.AttemptAttack => AreaHoverAction.Attack, HeroClickGoal.Pickup => AreaHoverAction.PickUp,
            HeroClickGoal.UseContainer => AreaHoverAction.Loot, HeroClickGoal.UseObject => AreaHoverAction.Use, _ => AreaHoverAction.None,
        };
        return action == AreaHoverAction.None ? null : client.Combat.OrderCost(action, client.RowOf(key), null, client.AlwaysRun, walks);
    }
}
