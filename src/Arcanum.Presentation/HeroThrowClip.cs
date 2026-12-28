using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The hero's throw swing: the clip its throw art plays and the two waits of the throw goal's nodes. Godot-free.</summary>
public static class HeroThrowClip
{
    /// <summary>The clip of the throw art; <paramref name="speed"/> and <paramref name="weaponSpeed"/> are the hero's attack facts, null when they do not read.</summary>
    public static AttackClip Of(ActorDiagnosticResource art, ActorDiagnosticResource attack, AttackAnimation rateTable, int? speed, int? weaponSpeed)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(attack);
        var weapon = (AttackArtWeapon)WeaponArtRules.Weapon(attack.Selector);
        var rate = RealTimeCombatRules.AttackFramesPerSecond(rateTable, weapon, Math.Clamp(speed ?? RealTimeCombatRules.MaxStat / 2, 1, RealTimeCombatRules.MaxStat), art.RawFramesPerSecond);
        return new(art.FramesPerGroup, art.ActionFrame, RealTimeCombatRules.AttackFramePauseMs(rate, weaponSpeed ?? 0), weapon);
    }

    /// <summary>The wait to the action frame and the one from it to the clip's end, each at least a millisecond.</summary>
    public static AiAttackSwing Swing(AttackClip clip)
    {
        var moments = RealTimeCombatRules.Schedule(clip);
        var hit = moments.FirstOrDefault(m => m.Kind == AttackUpdateKind.Hit);
        var end = moments[^1];
        var actionMs = (int)Math.Max(1, hit.Kind == AttackUpdateKind.Hit ? hit.AtMs : end.AtMs);
        return new(actionMs, (int)Math.Max(1, end.AtMs - actionMs));
    }
}
