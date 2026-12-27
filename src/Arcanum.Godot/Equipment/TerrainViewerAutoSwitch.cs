using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-1720 (ledger PI5, OH3): the hero's weapon wearing out wields the best weapon left. The original's weapon wear (0x4B5580) calls the re-wield
// (0x4B83E0) when the attacker's weapon drops below 1 hit point: for a PC, with the "auto switch" setting on (0x4B8330), it asks the best-item call
// (0x465170) for the weapon slot against the struck object. The wear itself is the session's (AttackCritter / AttackObject); this host reads the setting at
// each wear, as the taunts' host does, and asks the session for the re-wield with the target's distance.
public partial class TerrainViewerApp
{
    /// <summary>
    /// After an attack of the hero on <paramref name="struck"/>: when the setting is on and the attack's wear broke (or deleted) the hero's weapon, wields the best
    /// weapon the hero holds for that target (<see cref="GameSessionOwner.WieldBestWeapon"/>). The cell distance is the Chebyshev one the attack reads; without a
    /// hero cell the choice has no target. Returns the entity wielded, or null.
    /// </summary>
    private protected string? HeroWeaponWornOut(SessionAttackWearResult? wear, AreaObjectRecord struck, bool magneticInversion)
    {
        return AreaHeroAutoSwitch.WornOut(_gameSettings.AutoSwitchWeapons, wear) ? HeroWieldBest("wear", struck, magneticInversion) : null;
    }

    /// <summary>
    /// ARC-COMBAT-1738 (OH3 case a, the attack dispatcher's no-ammunition branch): the hero's attack the ammunition check refused (<see cref="AttackRefusal.OutOfAmmunition"/>, the ammunition test answers
    /// 0) wields the best weapon for the struck object when the setting is on. Returns the entity wielded, or null.
    /// </summary>
    private protected string? HeroOutOfAmmunition(AttackRefusal? refusal, AreaObjectRecord? struck, bool magneticInversion) =>
        AreaHeroAutoSwitch.OutOfAmmunition(_gameSettings.AutoSwitchWeapons, refusal) ? HeroWieldBest("no-ammunition", struck, magneticInversion) : null;

    /// <summary>
    /// ARC-COMBAT-2698 (0x4B3170, 0x4B83E0): the hero's throw of a weapon the ammunition check refused (<see cref="SessionHeroThrowResult.AmmunitionShort"/>) runs the same auto switch as an attack the check refused,
    /// with the aimed critter (if any) as the hint; the thrown weapon already lies on the hero's tile, so the choice never counts it. Returns the entity wielded, or null.
    /// </summary>
    private protected string? HeroThrowOutOfAmmunition(SessionHeroThrowResult result, AreaObjectRecord? aimed) =>
        result.AmmunitionShort ? HeroOutOfAmmunition(AttackRefusal.OutOfAmmunition, aimed, false) : null;

    /// <summary>
    /// ARC-COMBAT-1738 (OH3 case c, the damage step's item-loss branches, messages 19, 22 and 23): an attack that struck the hero (an NPC's hit, an arrow, a throw) and took its
    /// wielded weapon (the "drop weapon" critical, the "destroy weapon" and "explode weapon" criticals, the "damage weapon" critical that broke it) wields the best weapon
    /// the hero still holds, with the attacker as the hint for the choice. Returns the entity wielded, or null.
    /// </summary>
    private protected string? HeroWeaponLostToStrike(SessionAttackResult result, AreaObjectRecord? attacker, bool magneticInversion) =>
        AreaHeroAutoSwitch.LostToStrike(_gameSettings.AutoSwitchWeapons, result) ? HeroWieldBest("struck", attacker, magneticInversion) : null;

    /// <summary>The hero's own critical miss took its weapon (0x4B6410 turns the damage step on the attacker, ledger R6326-1): the best weapon the hero still holds is wielded, with the hero itself as the hint. Returns the entity wielded, or null.</summary>
    private protected string? HeroWeaponLostToOwnMiss(AttackResolution? resolution, IReadOnlyList<SessionCriticalStep> criticals, SessionAttackWearResult? wear) =>
        _areaSession is { } owner && AreaHeroAutoSwitch.LostToOwnMiss(_gameSettings.AutoSwitchWeapons, resolution, criticals, wear) ? HeroWieldBest("own-miss", "self", AreaHeroAutoSwitch.OwnHint(owner)) : null;

    // A spell took the hero's weapon (Disarm), with its caster as the hint; a caster left over from another session asks nothing.
    private void HeroWeaponLostToSpell(SessionSpellDamageStep step)
    {
        if (CasterCurrent && AreaHeroAutoSwitch.LostToSpell(_gameSettings.AutoSwitchWeapons, step)) HeroWieldBest("spell", step.Attacker is { } caster ? EntityRow(caster) : null, false);
    }

    private string? HeroWieldBest(string why, AreaObjectRecord? hint, bool magneticInversion)
    {
        (long X, long Y)? hero = _worldActor.Session is AreaGridSession session && session.Chart.ToWorld(session.State.CommittedCell) is var at ? (at.X, at.Y) : null;
        return HeroWieldBest(why, hint?.Key.ToString() ?? "none", AreaHeroAutoSwitch.Target(hint is null ? null : LiveWorldCell(hint), hero, magneticInversion));
    }

    private string? HeroWieldBest(string why, string hint, SessionWieldTarget? target)
    {
        if (_areaSession is not { } owner || _inventoryHost is not { } host) return null;
        var result = AreaHeroAutoSwitch.Wield(owner, host, _areaKitWear, CritterArtFileExists, target);
        var wielded = result.Steps.FirstOrDefault(step => step.Wielded is not null)?.Wielded;
        ShowEquipBest(result);
        GD.Print($"ARC-COMBAT-1720 auto-switch why={why} hint={hint} disposition={result.Disposition} failure={result.Failure}"
            + $" wielded={wielded} unsupported=[{string.Join(",", result.Steps.Where(step => step.Unsupported is not null).Select(step => step.Unsupported))}]");
        return wielded;
    }
}
