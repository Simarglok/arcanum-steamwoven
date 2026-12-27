using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>What one burn did to one victim (<see cref="SessionSpellCaster.ApplyBurn"/>): the damage step it drew, and the hit points the life took (0 for a prevented, a dead or an unknown victim).</summary>
public readonly record struct SessionBurnHit(bool Applied, int HitPointDamage, AttackDamage? Step, bool Vetoed = false, bool Spared = false);

public sealed partial class SessionSpellCaster
{
    /// <summary>
    /// ARC-DEV-144 (MIG13 S9c, GT94–GT97): one burn of the burning object's damage (0x42A720 → 0x4B4390) to <paramref name="victim"/>: the damage step of <paramref name="damage"/> with the burning object as a combatant with no stats and no
    /// attacker party (resistance, armour and the difficulty rule as for any damage), applied to the critter's life (a stun, a fall or a death starts from the session's life step) or, for another object, through the map. A dead critter
    /// takes nothing (0x4B4784). ARC-DEV-352 (GT94, SUM4): a burn with a <paramref name="source"/> (a summoned fire's summoner) spares the source and the NPCs whose leader chain reaches a PC source, and tells
    /// the victim's AI that the source attacked it (0x4A9650); its bonus is the caller's (<see cref="BurnBonus"/>). ARC-DEV-261 (GT94, GT198): the victim's taking-damage script (point 0x17) is asked first (<see cref="TakingDamage"/>) with the burning object <paramref name="burner"/> as the attacker (null: unknown) and can cancel the burn (<see cref="SessionBurnHit.Vetoed"/>). ARC-MAGIC-5780 (XP9, XP10): the source is the step's damage source (0x42A720 writes it to the packet's +0x30), so the pool share, the kill and what follows from it (the award, the guilt, the kill log, the victim's focus and faction) are its own as a spell's; the burning object stays the attacker (+0x08). With no source (a map's fire, a restarted loop; the eye candy's is not passed yet) a burn awards nothing and rouses nobody.
    /// </summary>
    public SessionBurnHit ApplyBurn(string victim, DamageByType damage, string? burner = null, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(victim);
        if (BurnSpares(victim, source)) return new(false, 0, null, Spared: true);
        if (source is not null) AiNotice?.Invoke(source, victim);
        if (TakingDamage is { } asks && !asks(victim, burner)) return new(false, 0, null, Vetoed: true);
        var who = new SpellRunObject(victim, victim == Hero ? 0 : _map.Object(victim)?.Type ?? 0);
        var kind = Kind(who);
        var step = AttackResolver.DamageStep(new()
        {
            Attacker = new Combatant(), Target = Combatant(who), TargetKind = kind, Difficulty = Difficulty, Damage = damage,
        });
        if (step.Prevented != DamagePrevention.None) return new(false, 0, step);
        if (kind != AttackTargetKind.Critter) return new(_map.DamageObject(victim, step), step.HitPointDamage, step);
        if (LifeTarget(victim) is not { } target || LifeDamage.FromStep(step) is not { } packet) return new(false, 0, step);
        var maxHitPoints = Life(victim)?.Status.MaxHitPoints ?? 1;
        var applied = _owner.ApplyDamage(_owner.Version, target, packet, new(null, source));
        _itemEvents.AddRange(applied.ItemEvents);
        if (applied.Outcome is { } burnt)
        {
            QueueDamageStep(victim, step, burnt, burner);
            RecordDamageExperience(victim, burnt, maxHitPoints, source, -1, applied.DeathStopped);
        }
        FirePendingItems();
        Struck(victim, applied);
        return applied.Disposition == GameSessionDisposition.Changed && applied.Outcome is { } outcome ? new(true, outcome.HitPointDamage, step) : new(false, 0, step);
    }
}
