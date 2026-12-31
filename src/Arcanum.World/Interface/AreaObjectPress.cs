using Arcanum.Data.Area;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>What is held while an object is pressed. The mouse reads it from the keyboard, another device says it itself.</summary>
/// <param name="Alt">Either Alt key: the attack on a thing, the loot of a body in combat mode, the pull of a near thing out of it.</param>
/// <param name="LeftAlt">The left Alt key: only it lets the hero attack a companion.</param>
/// <param name="Shift">The order is carried out from where the hero stands.</param>
/// <param name="Ctrl">Turns the gait of a walk over the ground. No press on an object reads it; the ground behind a refused one does.</param>
/// <param name="Aim">The part of the body an attack aims at; null for the body as a whole.</param>
public readonly record struct ObjectPressKeys(bool Alt = false, bool LeftAlt = false, bool Shift = false, bool Ctrl = false, HitLocation? Aim = null);

/// <summary>What became of a press on an object.</summary>
public enum ObjectPressOutcome
{
    /// <summary>The object takes no press: the mouse goes on to the ground behind it.</summary>
    NotTaken,
    /// <summary>The press was the object's, whether the order was accepted or refused.</summary>
    Taken,
    /// <summary>The press began a round that another participant opens. <see cref="AreaObjectPress.Press"/> leaves it to its caller to say so.</summary>
    WaitsForTurn,
    /// <summary>The world takes no press now (a window, a change of place, a hero who is down, another's turn, an open choice of a target).</summary>
    Held,
}

/// <summary>Which of a press's five answers an object gives, in the order they are asked.</summary>
public enum ObjectPressBranch { None, Attack, Talk, Use, Door, Inventory }

/// <summary>Why a press on an object would build no goal.</summary>
public enum ObjectPressRefusal
{
    None,
    HeroCannotAct,
    /// <summary>A corpse in combat mode is searched only with Alt.</summary>
    CorpseWithoutAlt,
    /// <summary>A companion is attacked only with the left Alt.</summary>
    CompanionWithoutLeftAlt,
    BodyOfAir,
    /// <summary>The hero has another shape (a polymorph spell).</summary>
    OtherShape,
    /// <summary>The target cannot be fought: no combat values, or a thing that takes no damage.</summary>
    CannotBeAttacked,
    /// <summary>The exit leads nowhere the hero can go.</summary>
    ExitClosed,
}

/// <summary>What a press on an object would do now.</summary>
/// <param name="Goal">The goal the click rules build; <see cref="HeroClickGoal.None"/> when the press does nothing.</param>
/// <param name="EntersCombatMode">The target already attacks the hero or a follower: the press takes the hero into combat mode first.</param>
/// <param name="Throws">The weapon in hand is thrown at the target's place instead of the attack goal.</param>
public readonly record struct ObjectPressAnswer(ObjectPressBranch Branch, HeroClickGoal Goal = HeroClickGoal.None, ObjectPressRefusal Refusal = ObjectPressRefusal.None,
    bool EntersCombatMode = false, bool Throws = false);

/// <summary>What a press on an object asks of the running client: first the questions, which change nothing, then the five answers and what goes with them.</summary>
public interface IObjectPressPort
{
    /// <summary>A pointer could name the object now: it lies in the shown map's world, is not taken, gone, left behind or hidden, and is none the pick always sees through.</summary>
    bool Stands(AreaObjectKey key);
    bool HeroActing { get; }
    (bool BodyOfAir, bool Polymorphed) HeroForm { get; }
    /// <summary>The map is one that is fought on.</summary>
    bool CombatMap { get; }
    bool HeroInCombatMode { get; }
    /// <summary>The creature a press in combat mode is for: the object itself, or the sleeper of an occupied bed; null for a thing.</summary>
    AreaCombatTarget? Foe(AreaObjectKey key);
    /// <summary>Out of combat mode, a press on this object would take the hero into it (<see cref="AreaHeroAttackerClick"/>).</summary>
    bool EntersCombatMode(AreaObjectKey key, ObjectPressKeys keys);
    /// <summary>The Alt click on a thing in combat mode (<see cref="AreaHeroObjectClick.Decide"/>).</summary>
    AreaHeroObjectClick ThingAttack(AreaObjectKey key);
    /// <summary>The weapon in hand is one that is thrown by default.</summary>
    bool ThrowsByDefault { get; }
    /// <summary>The goal of a press would act on this name from where the hero stands, without a step.</summary>
    bool ActsFromHere(HeroClickGoal goal, string target);
    /// <summary>The weapon in hand would strike the object from where the hero stands.</summary>
    bool StrikesFromHere(AreaObjectRecord target);
    /// <summary>The names under which the click rules know the object, by branch; null when it has no such side now.</summary>
    string? TalkTarget(AreaObjectKey key);
    string? UseTarget(AreaObjectKey key);
    bool ExitClosed(AreaObjectKey key);
    string? DoorTarget(AreaObjectKey key);
    string? InventoryTarget(AreaObjectKey key);
    /// <summary>The facts the click rules decide a press on one of these names by.</summary>
    HeroClickFacts ClickFacts(string target, bool alt, bool shift);

    /// <summary>The world takes no press now; says why when it does not.</summary>
    bool WorldHoldsPress();
    /// <summary>Something waits for a target of its own (a held item, a spell, a skill, an order) or a cast holds the hero; says so when it does.</summary>
    bool ChoiceHoldsPress();
    /// <summary>A new order replaces the walk to a door.</summary>
    void EndDoorWalk();
    /// <summary>A press by a key or a gamepad: a decision of the player, no repeat of a held button.</summary>
    void NewOrder() { }
    /// <summary>A target that already attacks the hero takes him into combat mode; true when it did.</summary>
    bool EnterCombatMode(AreaObjectKey key, ObjectPressKeys keys);
    /// <summary>The hero readies his weapon, as by its key; that may begin a round.</summary>
    void ReadyWeapon();
    bool AnotherHasTheTurn { get; }
    /// <summary>Says that the press waits for the hero's turn.</summary>
    void WaitForTurn();
    bool Attack(AreaObjectKey key, ObjectPressKeys keys);
    /// <summary>The press is no attack: the one that runs ends.</summary>
    void EndAttack();
    bool Talk(AreaObjectKey key, ObjectPressKeys keys);
    bool Use(AreaObjectKey key, ObjectPressKeys keys);
    bool UseDoor(AreaObjectKey key, ObjectPressKeys keys);
    /// <summary>Picks up, opens or searches; <paramref name="atOnce"/> when the Alt pull moved the thing without a goal.</summary>
    bool TakeOrSearch(AreaObjectKey key, ObjectPressKeys keys, out bool atOnce);
    /// <summary>The gait of a walk up to an object.</summary>
    void SetApproachGait();
}

/// <summary>
/// A press on an object by its identity, the same for every device. The mouse finds the key under its pointer and calls <see cref="Press"/> once its own guards and armed cursors let the press through; a device without a
/// pointer calls <see cref="PressByKey"/>. <see cref="WouldDo"/> says beforehand what the press would do.
/// The original decides all of it in one place (0x54ED30), by the type of the object; here each branch asks the click rules (<see cref="HeroClickRules"/>) for its own.
/// </summary>
public sealed class AreaObjectPress
{
    private readonly IObjectPressPort _port;

    public AreaObjectPress(IObjectPressPort port)
    {
        ArgumentNullException.ThrowIfNull(port);
        _port = port;
    }

    /// <summary>The whole press of a device without a pointer: the world's guards, then <see cref="Press"/>. An open choice of a target is not answered here.</summary>
    public ObjectPressOutcome PressByKey(AreaObjectKey key, ObjectPressKeys keys)
    {
        if (Refused(key) is { } refused) return refused;
        var outcome = Press(key, keys);
        if (outcome == ObjectPressOutcome.WaitsForTurn) _port.WaitForTurn();
        return outcome;
    }

    /// <summary>The attack on an object by its key: the hero readies his weapon first when he has not. <paramref name="keys"/> say what a click would have to hold (<see cref="WouldAttack"/>).</summary>
    public ObjectPressOutcome AttackByKey(AreaObjectKey key, ObjectPressKeys keys)
    {
        if (Refused(key) is { } refused) return refused;
        if (!_port.HeroInCombatMode)
        {
            _port.ReadyWeapon();
            if (!_port.HeroInCombatMode) return ObjectPressOutcome.Held;
            if (_port.AnotherHasTheTurn) { _port.WaitForTurn(); return ObjectPressOutcome.WaitsForTurn; }
        }
        return _port.Attack(key, keys) ? ObjectPressOutcome.Taken : ObjectPressOutcome.NotTaken;
    }

    /// <summary>A skill on an object by its key, with what goes before a press of an armed skill: the world's guards, the walk to a door and the attack that end.</summary>
    public ObjectPressOutcome SkillByKey(AreaObjectKey key, Action skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (Refused(key) is { } refused) return refused;
        _port.EndAttack();
        skill();
        return ObjectPressOutcome.Taken;
    }

    // What holds a press by a key back; when nothing does, the walk to a door has ended.
    private ObjectPressOutcome? Refused(AreaObjectKey key)
    {
        if (_port.WorldHoldsPress() || _port.ChoiceHoldsPress()) return ObjectPressOutcome.Held;
        if (!_port.Stands(key)) return ObjectPressOutcome.NotTaken;
        _port.EndDoorWalk();
        _port.NewOrder();
        return null;
    }

    /// <summary>The press itself: the attacker's combat mode, then attack, talk, use, door, inventory; the first that takes the press ends it.</summary>
    public ObjectPressOutcome Press(AreaObjectKey key, ObjectPressKeys keys)
    {
        // A round that begins here may open on another participant's subturn: the press then waits like any other.
        if (_port.EnterCombatMode(key, keys) && _port.AnotherHasTheTurn) return ObjectPressOutcome.WaitsForTurn;
        if (_port.Attack(key, keys)) return ObjectPressOutcome.Taken;
        _port.EndAttack();
        var atOnce = false;
        if (!_port.Talk(key, keys) && !_port.Use(key, keys) && !_port.UseDoor(key, keys) && !_port.TakeOrSearch(key, keys, out atOnce)) return ObjectPressOutcome.NotTaken;
        if (!atOnce) _port.SetApproachGait();
        return ObjectPressOutcome.Taken;
    }

    /// <summary>What <see cref="Press"/> would do with the object now, without doing it: the same branches in the same order, each decided by <see cref="HeroClickRules.Decide"/> over the facts the press gathers.
    /// Whether a round that the press begins opens on another's turn is not foreseen.</summary>
    public ObjectPressAnswer WouldDo(AreaObjectKey key, ObjectPressKeys keys)
    {
        if (!_port.Stands(key)) return default;
        if (!_port.HeroActing) return new(ObjectPressBranch.None, Refusal: ObjectPressRefusal.HeroCannotAct);
        var enters = _port.EntersCombatMode(key, keys);
        if (_port.CombatMap && (enters || _port.HeroInCombatMode))
        {
            if (_port.Foe(key) is { } foe)
            {
                // A corpse with Alt goes on to the search.
                if (!foe.Dead) return Fight(foe, keys, enters);
                if (!keys.Alt) return new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.CorpseWithoutAlt);
            }
            else if (keys.Alt && Break(key, keys) is { } thing) return thing;
        }
        if (_port.TalkTarget(key) is { } speaker && Decided(ObjectPressBranch.Talk, speaker, false, keys.Shift) is { Goal: HeroClickGoal.Talk } talk) return talk;
        if (_port.UseTarget(key) is { } used)
            return _port.ExitClosed(key) ? new(ObjectPressBranch.Use, Refusal: ObjectPressRefusal.ExitClosed) : Decided(ObjectPressBranch.Use, used, false, keys.Shift);
        if (_port.DoorTarget(key) is { } door) return Decided(ObjectPressBranch.Door, door, keys.Alt && _port.HeroInCombatMode, keys.Shift);
        return _port.InventoryTarget(key) is { } item ? Decided(ObjectPressBranch.Inventory, item, keys.Alt, keys.Shift) : default;
    }

    /// <summary>What an attack on the object would be, the weapon ready or not; the default for what is not attacked: a body, a thing on the ground, a trap, a map without fights.</summary>
    public ObjectPressAnswer WouldAttack(AreaObjectKey key, ObjectPressKeys keys)
    {
        if (!_port.Stands(key) || !_port.CombatMap) return default;
        if (!_port.HeroActing) return new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.HeroCannotAct);
        return _port.Foe(key) is { } foe ? foe.Dead ? default : Fight(foe, keys, false) : Break(key, keys) ?? default;
    }

    /// <summary>An attack on the object strikes a living creature: itself, or the sleeper of a bed.</summary>
    public bool StrikesSomebody(AreaObjectKey key) => _port.Foe(key) is { Dead: false };

    /// <summary>The living creature an attack on the object strikes: itself, or the sleeper of a bed; null for a thing or a body.</summary>
    public AreaObjectKey? StruckBy(AreaObjectKey key) => _port.Foe(key) is { Dead: false } foe ? foe.Row.Key : null;

    /// <summary>What <see cref="WouldDo"/> answers would be done from where the hero stands, so that the press with Shift, which takes no step, does it.</summary>
    public bool FromHere(AreaObjectKey key, ObjectPressKeys keys)
    {
        var answer = WouldDo(key, keys);
        if (answer.Branch == ObjectPressBranch.Attack)
        {
            if (answer.Goal == HeroClickGoal.None) return false;
            return answer.Throws || (_port.Foe(key)?.Row ?? (_port.ThingAttack(key) is var thing ? thing.Target?.Row ?? thing.Wall : null)) is { } row && _port.StrikesFromHere(row);
        }
        return NameOf(key, answer.Branch) is { } name && _port.ActsFromHere(answer.Goal, name);
    }

    /// <summary>The name the hero's goal knows the object by; null for an attack, which goes by the object itself.</summary>
    public string? NameOf(AreaObjectKey key, ObjectPressBranch branch) => branch switch
    {
        ObjectPressBranch.Talk => _port.TalkTarget(key), ObjectPressBranch.Use => _port.UseTarget(key), ObjectPressBranch.Door => _port.DoorTarget(key),
        ObjectPressBranch.Inventory => _port.InventoryTarget(key), _ => null,
    };

    private ObjectPressAnswer Fight(AreaCombatTarget foe, ObjectPressKeys keys, bool enters)
    {
        ObjectPressAnswer Refused(ObjectPressRefusal why) => new(ObjectPressBranch.Attack, Refusal: why, EntersCombatMode: enters);
        // The click rules know no companion, so his refusal is asked beside them, before the hero's form as the press asks it.
        if (foe.Follower && !keys.LeftAlt) return Refused(ObjectPressRefusal.CompanionWithoutLeftAlt);
        var decision = AttackDecision(HeroClickTarget.Critter, keys);
        if (decision.BodyOfAirMessage) return Refused(ObjectPressRefusal.BodyOfAir);
        if (foe.Build.Combat is null) return Refused(ObjectPressRefusal.CannotBeAttacked);
        return new(ObjectPressBranch.Attack, decision.Goal, EntersCombatMode: enters, Throws: _port.ThrowsByDefault);
    }

    private ObjectPressAnswer? Break(AreaObjectKey key, ObjectPressKeys keys)
    {
        var click = _port.ThingAttack(key);
        ObjectPressAnswer Refused(ObjectPressRefusal why) => new(ObjectPressBranch.Attack, Refusal: why);
        return click.Kind switch
        {
            AreaHeroObjectClickKind.NotAttack => null,
            AreaHeroObjectClickKind.HeroCannotAct => Refused(ObjectPressRefusal.HeroCannotAct),
            AreaHeroObjectClickKind.Silent => Refused(ObjectPressRefusal.OtherShape),
            AreaHeroObjectClickKind.BodyOfAir => Refused(ObjectPressRefusal.BodyOfAir),
            AreaHeroObjectClickKind.Refused => Refused(ObjectPressRefusal.CannotBeAttacked),
            _ => new(ObjectPressBranch.Attack, AttackDecision(click.Target is null ? HeroClickTarget.Wall : HeroClickTarget.Scenery, keys with { Alt = true }).Goal,
                Throws: click.Kind == AreaHeroObjectClickKind.DefaultThrow),
        };
    }

    // The attack the press decides on is asked of the rules in combat mode, as its request is (AreaHeroClickFacts.Attack).
    private HeroClickDecision AttackDecision(HeroClickTarget kind, ObjectPressKeys keys)
    {
        var (air, polymorphed) = _port.HeroForm;
        return HeroClickRules.Decide(new(true, false, false, false, true, kind, Alt: keys.Alt, Shift: keys.Shift, HeroBodyOfAir: air, HeroPolymorphed: polymorphed));
    }

    private ObjectPressAnswer Decided(ObjectPressBranch branch, string target, bool alt, bool shift)
    {
        var facts = _port.ClickFacts(target, alt, shift);
        var goal = HeroClickRules.Decide(facts).Goal;
        var refusal = goal != HeroClickGoal.None ? ObjectPressRefusal.None
            : !facts.HeroActive ? ObjectPressRefusal.HeroCannotAct
            : facts.HeroPolymorphed && HeroClickRules.Decide(facts with { HeroPolymorphed = false }).Goal != HeroClickGoal.None ? ObjectPressRefusal.OtherShape
            : ObjectPressRefusal.None;
        return new(branch, goal, refusal);
    }
}
