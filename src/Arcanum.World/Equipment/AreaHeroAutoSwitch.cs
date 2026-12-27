using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-COMBAT-1720 (ledger PI5, OH3): when the hero's weapon wearing out wields the best weapon left. The original's weapon wear (0x4B5580) calls the re-wield
/// (0x4B83E0) when the attacker's weapon drops below 1 hit point: for a PC, with the "auto switch" setting on (0x4B8330), it asks the best-item call
/// (0x465170) for the weapon slot against the struck object. The wear itself is the session's; these are the host's decisions.
/// </summary>
public static class AreaHeroAutoSwitch
{
    /// <summary>The attack's wear broke (or deleted) the hero's weapon.</summary>
    public static bool WornOut(bool enabled, SessionAttackWearResult? wear) => enabled && wear is not null
        && wear.Steps.Any(step => step is { Kind: SessionWearStepKind.AttackerWeapon, Skip: SessionWearSkip.None, Item.Break: not Arcanum.Simulation.Items.ItemBreakStep.None });

    /// <summary>ARC-COMBAT-1738 (OH3 case a, the attack dispatcher's no-ammunition branch): the ammunition check refused the hero's attack.</summary>
    public static bool OutOfAmmunition(bool enabled, AttackRefusal? refusal) => enabled && refusal == AttackRefusal.OutOfAmmunition;

    /// <summary>ARC-COMBAT-1738 (OH3 case c, the damage step's item-loss branches, messages 19, 22 and 23): a strike on the hero took its wielded weapon.</summary>
    public static bool LostToStrike(bool enabled, SessionAttackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return enabled && AreaHeroWeaponLoss.TookStruckWeapon(result.Recipient, result.Criticals, result.Wear);
    }

    /// <summary>The same branches after the hero's own critical miss on a critter, an object or a wall (which turns the damage step on the attacker, ledger R6326-1): it took the hero's weapon. A projectile's critical miss has no damage step.</summary>
    public static bool LostToOwnMiss(bool enabled, AttackResolution? resolution, IReadOnlyList<SessionCriticalStep> criticals, SessionAttackWearResult? wear) =>
        enabled && AreaHeroWeaponLoss.TookOwnWeapon(resolution?.Damage?.Recipient, criticals, wear);

    /// <summary>The hint of the choice after the hero's own critical miss: the damage step names its attacker, here the hero itself, so every weapon reaches it and the hero's own magnetic inversion counts, not the aimed target's.</summary>
    public static SessionWieldTarget OwnHint(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new(0, (session.QueryObjectFlags(SessionSpellCaster.Hero).Spell(0) & SessionSpellCaster.MagneticInversionSpellFlag) != 0);
    }

    /// <summary>The same branches in a spell's damage step (<see cref="SessionSpellCaster.DamageStepEnded"/>): a spell took the hero's wielded weapon.</summary>
    public static bool LostToSpell(bool enabled, SessionSpellDamageStep step) => enabled && AreaHeroWeaponLoss.TookWeapon(step);

    /// <summary>The re-wield (0x4B83E0 → 0x465170): the best weapon the hero still holds, for the object at <paramref name="hint"/> as seen from <paramref name="hero"/> (either null: no target).</summary>
    public static EquipBestResult Wield(GameSessionOwner session, AreaInventoryHost host, IReadOnlyList<SessionWearableItem?>? kitWear, Func<uint, bool>? artExists,
        (long X, long Y)? hint, (long X, long Y)? hero, bool magneticInversion) =>
        Wield(session, host, kitWear, artExists, Target(hint, hero, magneticInversion));

    /// <summary>The re-wield for a <paramref name="target"/> already measured (<see cref="Target"/>, <see cref="OwnHint"/>).</summary>
    public static EquipBestResult Wield(GameSessionOwner session, AreaInventoryHost host, IReadOnlyList<SessionWearableItem?>? kitWear, Func<uint, bool>? artExists, SessionWieldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        return session.WieldBestWeapon(session.Version, entity => host.Wearable(session, entity, kitWear), AreaHeroWearArt.Wield(session, artExists), host.InsertCheck,
            target, host.ItemScripts(session));
    }

    /// <summary>The host's log line of a re-wield.</summary>
    public static string Describe(string why, string hint, string? wielded, EquipBestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return $"ARC-COMBAT-1720 auto-switch why={why} hint={hint} disposition={result.Disposition} failure={result.Failure}"
            + $" wielded={wielded} unsupported=[{string.Join(",", result.Steps.Where(step => step.Unsupported is not null).Select(step => step.Unsupported))}]";
    }

    /// <summary>The target of the choice: the cell distance is the Chebyshev one the attack reads; without a hero cell the choice has no target.</summary>
    public static SessionWieldTarget? Target((long X, long Y)? hint, (long X, long Y)? hero, bool magneticInversion) =>
        hint is { } at && hero is { } cell ? new(checked((int)Math.Max(Math.Abs(at.X - cell.X), Math.Abs(at.Y - cell.Y))), magneticInversion) : null;
}
