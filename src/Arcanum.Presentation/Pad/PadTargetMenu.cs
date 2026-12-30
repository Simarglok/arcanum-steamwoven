using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the player can order at a target. <see cref="Act"/> is what A does alone; <see cref="Orders"/> leads to the page of the companions; "myself" keeps a job for the hero that a better follower would do (the left Ctrl of the keyboard).</summary>
public enum PadTargetOrder { Act, Look, PickPocket, PickLock, PickLockMyself, Disarm, DisarmMyself, Attack, Pull, FromHere, Orders }

/// <summary>One entry of the menu of a target. A grey one says in <paramref name="Detail"/> why it cannot be done now.</summary>
public sealed record PadTargetEntry(PadTargetOrder Order, string Text, string Detail = "", bool Grey = false);

/// <summary>A skill on the target as the game answers for it.</summary>
/// <param name="Who">The follower who would do it; empty: the hero.</param>
/// <param name="Points">What it takes from the hero in his turn of a round; null outside of one.</param>
/// <param name="Cannot">Why it cannot be done; empty when it can.</param>
public sealed record PadTargetSkill(string Who = "", SessionActionChance? Chance = null, int? Points = null, string Cannot = "");

/// <summary>What the game answers about a target, for the entries of its menu. A skill that is null has no place at this target.</summary>
/// <param name="Answer">What A would do.</param>
public sealed record PadTargetFacts(ObjectPressAnswer Answer)
{
    /// <summary>Something holds every order at the target back: its word; null when nothing does.</summary>
    public PadTargetWord? Held { get; init; }
    public PadTargetThing Thing { get; init; }
    /// <summary>The game tells something of the target in its hover window.</summary>
    public bool Tells { get; init; }
    /// <summary>What A takes from the hero in his turn of a round, the way to the target included.</summary>
    public int? Points { get; init; }
    /// <summary>The target follows the hero and is one of those who take orders.</summary>
    public bool TakesOrders { get; init; }
    public PadTargetSkill? Pocket { get; init; }
    public PadTargetSkill? Lock { get; init; }
    public PadTargetSkill? LockMyself { get; init; }
    public PadTargetSkill? Trap { get; init; }
    public PadTargetSkill? TrapMyself { get; init; }
    /// <summary>What an attack would be, the weapon ready or not; the default where nothing can be attacked.</summary>
    public ObjectPressAnswer Attack { get; init; }
    public int? AttackPoints { get; init; }
    /// <summary>The attack strikes somebody and not a thing.</summary>
    public bool Somebody { get; init; }
    public bool CombatMode { get; init; }
    /// <summary>The distance from the hero in steps.</summary>
    public int Steps { get; init; }
    /// <summary>What A does can be done from where the hero stands (<see cref="AreaObjectPress.FromHere"/>).</summary>
    public bool FromHere { get; init; }
    public int? FromHerePoints { get; init; }
}

/// <summary>
/// The entries of the menu of a target: all that can be done with it, and what cannot be done now in grey with its reason. It knows no rule: the press, the skills and the chances were asked of the game, and only what the game has no word for is said here.
/// </summary>
public static class PadTargetMenu
{
    public static IReadOnlyList<PadTargetEntry> Entries(PadTargetFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var entries = new List<PadTargetEntry>();
        // A hero who is down can do nothing with it; the skills have no word of their own for that.
        var held = facts.Held ?? (facts.Answer.Refusal == ObjectPressRefusal.HeroCannotAct || facts.Attack.Refusal == ObjectPressRefusal.HeroCannotAct
            ? PadTargetWords.Of(new(ObjectPressBranch.None, Refusal: ObjectPressRefusal.HeroCannotAct)) : null);
        void Add(PadTargetOrder order, string text, string cannot, params IEnumerable<string> details)
        {
            var why = held?.Text ?? cannot;
            entries.Add(new(order, text, why.Length > 0 ? why : string.Join(", ", details.Where(detail => detail.Length > 0)), why.Length > 0));
        }
        void Skill(PadTargetOrder order, string text, PadTargetSkill? skill)
        {
            if (skill is null) return;
            var cannot = skill.Cannot.Length > 0 ? skill.Cannot : skill.Chance is { Chance: null, Cannot: not GameSessionFailure.None } ? "cannot be done" : string.Empty;
            Add(order, text, cannot, skill.Who, PadChance.Text(skill.Chance), Points(skill.Points));
        }

        var goal = facts.Answer.Goal;
        var word = PadTargetWords.Of(facts.Answer, facts.Thing);
        if (word.Acts) Add(PadTargetOrder.Act, word.Text, string.Empty, Points(facts.Points));
        else if (word.Text.Length > 0) Add(PadTargetOrder.Act, "What A does", word.Text);
        // To look needs neither the turn nor a free hand.
        entries.Add(new(PadTargetOrder.Look, "Look closely", facts.Tells ? string.Empty : "nothing to tell", !facts.Tells));
        // The page tells itself what cannot be ordered now.
        if (facts.TakesOrders) entries.Add(new(PadTargetOrder.Orders, "Give an order"));
        Skill(PadTargetOrder.PickPocket, "Pick the pocket", facts.Pocket);
        Skill(PadTargetOrder.PickLock, "Pick the lock", facts.Lock);
        Skill(PadTargetOrder.PickLockMyself, "Pick it myself", facts.LockMyself);
        Skill(PadTargetOrder.Disarm, "Disarm the trap", facts.Trap);
        Skill(PadTargetOrder.DisarmMyself, "Disarm it myself", facts.TrapMyself);
        if (facts.Attack.Branch == ObjectPressBranch.Attack && !(facts.Answer.Branch == ObjectPressBranch.Attack && word.Acts))
        {
            var attack = PadTargetWords.Of(facts.Attack);
            var text = facts.Somebody ? facts.Attack.Throws ? "Throw at them" : "Attack"
                : facts.Attack.Throws ? "Throw at it" : goal == HeroClickGoal.UseContainer || facts.Answer.Branch == ObjectPressBranch.Door ? "Break it open" : "Attack it";
            Add(PadTargetOrder.Attack, text, attack.Acts ? string.Empty : attack.Text, Points(facts.AttackPoints));
        }
        // The game draws a loose thing or a body one step nearer, out of combat mode alone, where the same press is an attack.
        if (goal == HeroClickGoal.Pickup || goal == HeroClickGoal.UseContainer && facts.Thing == PadTargetThing.Body)
            Add(PadTargetOrder.Pull, "Draw it nearer", facts.CombatMode ? "not with the weapon ready" : facts.Steps > AreaHeroPull.Reach ? "one step away at most" : facts.Steps == 0 ? "it lies at your feet" : string.Empty);
        if (goal is HeroClickGoal.Talk or HeroClickGoal.Pickup or HeroClickGoal.UseContainer or HeroClickGoal.UseObject or HeroClickGoal.Attack or HeroClickGoal.AttemptAttack)
            Add(PadTargetOrder.FromHere, "Without walking up", facts.FromHere ? string.Empty : "out of reach", Points(facts.FromHerePoints));
        return entries;
    }

    /// <summary>The order still is what the player read: its entry stands, is not grey and has the text it had. Else the world changed under his finger.</summary>
    public static bool Holds(IReadOnlyList<PadTargetEntry> read, IReadOnlyList<PadTargetEntry> now, PadTargetOrder order) =>
        now.FirstOrDefault(entry => entry.Order == order) is { Grey: false } entry && read.FirstOrDefault(old => old.Order == order)?.Text == entry.Text;

    private static string Points(int? points) => points switch { null => string.Empty, 1 => "1 point", { } many => string.Create(CultureInfo.InvariantCulture, $"{many} points") };
}
