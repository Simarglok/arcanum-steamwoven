using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-038: the attack ART an NPC's attempt-attack wants (node 0x42B9C0, ledger WA4–WA5): the attack animation
/// (<see cref="WeaponArtRules.Animation"/>: 14, 20 or 21) and the weapon part and shield bit its body shows in combat mode
/// (those <see cref="WeaponArtRules.WieldedArt"/> leaves in its art, WA1, WA2).
/// </summary>
public sealed record AreaAiAttackArtRequest(int Animation, int Weapon, int Shield);

/// <summary>
/// ARC-RENDER-038: the attack ART an NPC's body has for a request: the animation, weapon part and shield of the file read (after the
/// missing-art repair, MA1, and the viewer's fallbacks) and its frames, action frame and own frame rate.
/// </summary>
public sealed record AreaAiAttackArt(int Animation, int Weapon, int Shield, int Frames, int ActionFrame, int RawFramesPerSecond)
{
    /// <summary>
    /// ARC-COMBAT-1932: the answer for a body whose ART file exists nowhere after the missing-art repair (as opposed to a file that cannot
    /// be read, which the scene answers with null): the original's attack-animation node (goal 19, node 5) then logs "Missing art" and fails.
    /// </summary>
    public static AreaAiAttackArt NoFile(AreaAiAttackArtRequest wanted) => new(wanted.Animation, wanted.Weapon, wanted.Shield, 0, 0, 0) { Missing = true };

    /// <summary>True for <see cref="NoFile"/>.</summary>
    public bool Missing { get; init; }

    /// <summary>Whether this is the crouch ART (animation 5) of the weapon part and shield asked for, not a barer one in its place: the missing-art repair has no row for it. Bare hands (weapon part 1) are named as none.</summary>
    public bool IsCrouchOf(AreaAiAttackArtRequest wanted) => !Missing && Weapon == (wanted.Weapon == WeaponArtRules.Unarmed ? 0 : wanted.Weapon) && Shield == wanted.Shield;
}

/// <summary>
/// ARC-RENDER-038: one NPC attack animation as the AI host started it: at <see cref="StartMs"/> on the host's animation clock, for
/// <see cref="Wanted"/>, with the ART read (<see cref="Art"/>; null: the fixed human attack timing, nothing drawn) and the clip's plan
/// (<see cref="RealTimeCombatRules.Schedule"/>).
/// </summary>
public sealed record AreaAiAttackPlay(string Npc, long StartMs, AreaAiAttackArtRequest Wanted, AreaAiAttackArt? Art, IReadOnlyList<AttackMoment> Moments)
{
    /// <summary>How the swing fires on after its hit; null when its weapon does not.</summary>
    public AttackFireOn? FireOn { get; init; }

    /// <summary>The first moment the play is drawn, for a play that went back to frame 0 (<see cref="Again"/>), whose plan starts one pause later.</summary>
    public long? ShownFromMs { get; init; }

    /// <summary>The play that went back at <paramref name="nowMs"/>: the frame of <see cref="FireOn"/> is shown for one pause, then the plan goes on from it.</summary>
    public AreaAiAttackPlay Again(long nowMs) =>
        FireOn is { } back ? this with { StartMs = nowMs - (back.Frame - 1L) * back.PauseMs, ShownFromMs = nowMs } : this;

    /// <summary>When the play ends (its last update) on the host's clock.</summary>
    public long EndMs => StartMs + (Moments.Count == 0 ? 0 : Moments[^1].AtMs);

    /// <summary>The frame shown at <paramref name="nowMs"/> (frame 0 until the first update, then each update's), or null once the
    /// play ended or before it began.</summary>
    public int? Frame(long nowMs)
    {
        if (nowMs < (ShownFromMs ?? StartMs) || nowMs >= EndMs) return null;
        var frame = 0;
        foreach (var moment in Moments)
        {
            if (StartMs + moment.AtMs > nowMs) break;
            frame = moment.Frame;
        }
        return frame;
    }
}

/// <summary>
/// ARC-RENDER-038: the weapon facts of an NPC's attack art: what the critter shows (0x465020, WA1) and the attack animation (0x42B9C0,
/// WA4). Godot-free.
/// </summary>
public static class AreaAiAttackArtRules
{
    /// <summary>The current animation the attack's low-attack test reads for a target lying down (fall-down, 7: WA4's 7..11).</summary>
    public const int LyingAnimation = 7;

    /// <summary>
    /// The request of an attack: the weapon part and shield bit the attacker's art shows after 0x465020 in combat mode
    /// (<see cref="WeaponArtRules.ShownParts"/> over <see cref="WeaponArtRules.WieldedArt"/>: the setters keep a part of 0..14 only, and
    /// an art that is no critter, monster or unique NPC art shows none), and <see cref="WeaponArtRules.Animation"/> from the wielded
    /// weapon's flags and the target's object flags, current animation and art.
    /// </summary>
    public static AreaAiAttackArtRequest Request(uint attackerArt, uint? weaponUseArt, uint weaponFlags, int? shieldItemType, uint targetObjectFlags,
        int targetAnimation, uint targetArt)
    {
        var (weapon, shield) = WeaponArtRules.ShownParts(WeaponArtRules.WieldedArt(attackerArt, true, weaponUseArt, shieldItemType));
        return new(WeaponArtRules.Animation(weaponFlags, targetObjectFlags, targetAnimation, targetArt), weapon, shield);
    }

    /// <summary>
    /// The attack's frame rate: the rates of the <paramref name="wanted"/> animation (low attack 21 or attack 20: the critter's art id keeps
    /// the wanted animation and the missing-art repair names the file only, WA9, so a low attack drawn with the attack's file keeps the
    /// low-attack rates) for the drawn ART's weapon slot (<see cref="ClipWeapon"/>, <see cref="RealTimeCombatRules.AttackFramesPerSecond"/>);
    /// the throw (14) takes the rate's default, the ART's own rate (WA9).
    /// </summary>
    public static int FramesPerSecond(AreaAiAttackArt art, int wanted, int speed)
    {
        ArgumentNullException.ThrowIfNull(art);
        var animation = wanted == WeaponArtRules.LowAttackAnimation ? AttackAnimation.AttackLow : AttackAnimation.Attack;
        return RealTimeCombatRules.AttackFramesPerSecond(animation, ClipWeapon(art), Math.Clamp(speed, 1, RealTimeCombatRules.MaxStat),
            Math.Clamp(art.RawFramesPerSecond, 1, RealTimeCombatRules.MaxStat));
    }

    /// <summary>The weapon slot of an attack ART's rate and clip: none for the throw (drawn without a weapon, MA2), else the drawn
    /// weapon part.</summary>
    public static AttackArtWeapon ClipWeapon(AreaAiAttackArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return art.Animation == WeaponArtRules.ThrowAnimation ? AttackArtWeapon.NoWeapon : (AttackArtWeapon)Math.Clamp(art.Weapon, 0, WeaponArtRules.WeaponParts - 1);
    }
}
