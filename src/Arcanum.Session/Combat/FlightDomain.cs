using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.Session;

/// <summary>A shot in flight (a projectile, ledger PF rows), the hero's, an NPC's or a trap's, named by the session for its strike or its end.</summary>
public readonly record struct SessionShot(long Id);

/// <summary>ARC-COMBAT-017: the thrown item of a shot in flight (<see cref="Item"/>, its entity) and the thrown range at which its
/// flight ends (<see cref="Range"/>, ledger PF9).</summary>
public readonly record struct SessionThrownShot(string Item, int Range);

/// <summary>What the flights ask the rest of the session: which goal runs there are, and whether a missile's cast is saved with it.</summary>
internal interface IFlightPort
{
    /// <summary>The goal runs as they are now; a missile and a projectile fly as one each.</summary>
    GoalRunTable Goals { get; }

    /// <summary>Whether a save keeps the missile: its flight, its goal run and the spell run it begins must all be there.</summary>
    bool MissileIsSaved(SessionMissile missile);
}

/// <summary>
/// The shots, spell missiles and projectiles in the air of one session, and their part of a save. Only this class changes them; the session passes its public calls on to it (GameSessionFlights.cs).
/// What the hero throws and where a thrown item lands is decided in the session.
/// <para>
/// The shots in flight are the hero's, the NPCs' and the traps', and here is kept what becomes of each. A shot of the hero that flies (<see cref="SessionAttack.Flight"/>,
/// <see cref="SessionObjectAttack.Flight"/>) is decided at once, as the original's dispatcher decides it (the check, the dodge, the fate, the ammunition and a critical miss's turn on the hero),
/// and its projectile carries the outcome until it strikes (<see cref="GameSessionOwner.LandShot"/>, <see cref="GameSessionOwner.LandShotOnObject"/>) or its flight ends (<see cref="EndShot"/>): only then is a hit's damage
/// rolled and applied. ARC-DEV-288 (schema 80): the shots in flight are saved with their projectiles (the <c>flights</c> section), as the original saves its projectile objects with their fields
/// 77–80 (SV5, SV6): a restored session goes on with them. ARC-COMBAT-017: a thrown weapon (<see cref="SessionAttack.Throw"/>) leaves the hero at the shot and lies hidden on the hero's cell
/// while it flies (0x4B3C00: 0x4415C0, no decay); its shot ends when the item lands (<see cref="GameSessionOwner.LandThrownItem"/>, after its strike if it struck) or when the host gives the flight up
/// (<see cref="EndShot"/>: the item stays on the hero's cell). ARC-COMBAT-019: a boomerang (a throwing-skill weapon, weapon flag 0x40) stays in the hand; its projectile marks the hero (field
/// 219 bit 0x4, <see cref="QueryBoomerangInFlight"/>: no attack starts meanwhile), turns back at its first end (its strike, or <see cref="ReturnShot"/> at the end of its range or the
/// destination of a shot without a target) and flies back striking nothing, until its flight ends at the tile it flies back to (<see cref="EndShot"/>, which clears the mark). The mark is the
/// shot's, saved with it.
/// </para>
/// </summary>
internal sealed partial class FlightDomain(SessionCore core, IFlightPort session)
{
    private readonly SessionCore _core = core;
    private readonly IFlightPort _session = session;

    /// <summary>The most shots in flight at once (a shot flies as one projectile, a bow's at expert training as two, ARC-COMBAT-018).</summary>
    internal const int MaxShotsInFlight = 16;

    /// <summary>ARC-DEV-288: what of the hero's attack a shot carries to its strike (the projectile's parent weapon, field 0x50, the skill it was shot with and the weapon's reach,
    /// which the strike's item events read); the strike takes the hero's own combatant as it is then.</summary>
    internal sealed record ShotFacts(CombatWeapon Weapon, CombatSkill Skill, int SkillLevel, SkillTraining Training, int Range)
    {
        public static ShotFacts Of(SessionHeroAttack hero) => new(hero.Weapon, hero.Skill, hero.SkillLevel, hero.Training, hero.Range);
    }

    /// <summary>A shot in flight: the hero's weapon and skill at the shot (the projectile's parent weapon, field 0x50), the decided
    /// check, whether it hit, and its target: an NPC's entity, or a non-critter object's key (<see cref="GameSessionOwner.ShotObjectKey"/>).</summary>
    internal sealed record PendingShot(ShotFacts Facts, AttackResolution Check, bool Hit, string? Entity, string? Object)
    {
        /// <summary>ARC-COMBAT-017: the thrown item and its thrown range; null for a shot of a weapon that stays in the hand.</summary>
        public SessionThrownShot? Thrown { get; init; }
        /// <summary>ARC-MAGIC-023: the projectile's item (field 0x50, the strike's context weapon): the thrown item, or the weapon the
        /// hero wielded at the shot; null bare-handed.</summary>
        public string? WeaponItem { get; init; }
        /// <summary>ARC-COMBAT-017: the thrown shot struck already and waits for its item's landing.</summary>
        public bool Struck { get; init; }
        /// <summary>ARC-COMBAT-019: the shot of a boomerang that stays in the hand (attack flag 0x1000, 0x4B24F0).</summary>
        public bool Boomerang { get; init; }
        /// <summary>ARC-COMBAT-019: the boomerang turned back (flag 0x2000) and strikes nothing more.</summary>
        public bool Returning { get; init; }
    }

    private readonly Dictionary<SessionShot, PendingShot> _shots = [];
    /// <summary>The hero's shots in flight.</summary>
    internal IReadOnlyDictionary<SessionShot, PendingShot> Shots => _shots;
    private long _nextShot;

    /// <summary>ARC-DEV-258 (MIG13 S14n): an NPC's thrown generic item in flight (a grenade): the thrower's entity and the thrown item with its range. Saved with the shots (ARC-DEV-288).</summary>
    internal sealed record NpcShot(string Thrower, SessionThrownShot Thrown);

    private readonly Dictionary<SessionShot, NpcShot> _npcShots = [];
    /// <summary>The items NPCs threw, in flight.</summary>
    internal IReadOnlyDictionary<SessionShot, NpcShot> NpcShots => _npcShots;

    /// <summary>ARC-DEV-282: an NPC's arrow or bullet in flight: the shooter, the attack values and the check decided at the shot, whether it hit, and its target (an NPC's entity; a marker for the hero).</summary>
    internal sealed record NpcArrow(string Shooter, SessionNpcAttackValues Values, AttackResolution Check, bool Hit, string Target, string? WeaponItem = null)
    {
        /// <summary>ARC-COMBAT-3848: the shot of a boomerang that stays in the NPC's hand (attack flag 0x1000, 0x4B24F0).</summary>
        public bool Boomerang { get; init; }
        /// <summary>ARC-COMBAT-3848: the boomerang turned back (flag 0x2000) and strikes nothing more.</summary>
        public bool Returning { get; init; }
        /// <summary>ARC-COMBAT-1717: the thrown weapon's projectile art (not saved: the saved flight carries the art the projectile flies with).</summary>
        public uint? ThrownArt { get; init; }
    }

    private readonly Dictionary<SessionShot, NpcArrow> _npcArrows = [];
    /// <summary>The NPCs' attacks in flight; a thrown weapon stands here and in <see cref="NpcShots"/>.</summary>
    internal IReadOnlyDictionary<SessionShot, NpcArrow> NpcArrows => _npcArrows;

    /// <summary>The shots in flight against <see cref="MaxShotsInFlight"/>: the hero's and the NPCs' together.</summary>
    // ARC-COMBAT-1717: an NPC's thrown weapon is in both NPC stores (the item to land, the check to strike with), one shot.
    internal int ShotsInFlight => _shots.Count + _npcShots.Count + _npcArrows.Count(pair => !_npcShots.ContainsKey(pair.Key)) + _trapShots.Count;

    // A shot leaves: the number that names it is never given again.
    private SessionShot NextShot() => new(++_nextShot);

    /// <summary>The shots in flight, oldest first.</summary>
    internal IReadOnlyList<SessionShot> QueryShotsInFlight()
    {
        _core.ThrowIfDisposed();
        return _shots.Keys.Concat(_npcShots.Keys).Concat(_npcArrows.Keys).Concat(_trapShots.Keys).Distinct().OrderBy(shot => shot.Id).ToArray();
    }

    /// <summary>ARC-COMBAT-017: the thrown item of <paramref name="shot"/> and its thrown range; null for a shot not in flight or one
    /// whose weapon stays in the hand.</summary>
    internal SessionThrownShot? QueryThrownShot(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        return _shots.TryGetValue(shot, out var pending) ? pending.Thrown : _npcShots.TryGetValue(shot, out var npc) ? npc.Thrown : null;
    }

    /// <summary>ARC-COMBAT-017: whether <paramref name="item"/> is a thrown item still in flight (hidden: it cannot be picked up and is
    /// not drawn, as the original's item carries object flag 0x2 until it lands).</summary>
    internal bool QueryItemInFlight(string item)
    {
        _core.ThrowIfDisposed();
        return ItemInFlight(item);
    }

    internal bool ItemInFlight(string item) => _shots.Values.Any(pending => pending.Thrown?.Item == item) || _npcShots.Values.Any(npc => npc.Thrown.Item == item);

    /// <summary>ARC-COMBAT-019: whether a boomerang of the hero is away (a boomerang's shot in flight, out or back: the hero's field 219
    /// bit 0x4 that 0x4B24F0 sets and the second end of 0x4B2690 clears): no attack starts (<see cref="GameSessionFailure.WeaponInFlight"/>,
    /// 0x434B00) and the real-time attack does not repeat (RT7).</summary>
    internal bool QueryBoomerangInFlight()
    {
        _core.ThrowIfDisposed();
        return HeroBoomerangAway();
    }

    /// <summary>ARC-COMBAT-019: whether <paramref name="shot"/> is a boomerang's that will turn back at its first end (in flight, not
    /// returning yet).</summary>
    internal bool QueryShotReturns(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        return _shots.TryGetValue(shot, out var pending) ? pending.Boomerang && !pending.Returning
            : _npcArrows.TryGetValue(shot, out var arrow) && arrow.Boomerang && !arrow.Returning;
    }

    /// <summary>
    /// ARC-COMBAT-2979 (ledger TW11, combat ledger): whether <paramref name="shot"/> is a critical miss's: the attack turned on the attacker, so the host flies it to the tile it
    /// leaves from, where it ends at its first step with no strike (a boomerang gets its second end there). The hero's or an NPC's.
    /// </summary>
    internal bool QueryShotTurnedBack(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        return _shots.TryGetValue(shot, out var pending) ? !pending.Returning && TurnedBack(pending.Check)
            : _npcArrows.TryGetValue(shot, out var arrow) && !arrow.Returning && TurnedBack(arrow.Check);
    }

    // ARC-COMBAT-2979: a critical miss's shot strikes nothing, neither its target nor a critter or wall by a forced hit.
    internal static bool TurnedBack(AttackResolution check) => check.Outcome == AttackOutcome.CriticalMiss;

    // RA1, as SessionHeroAttack.RangedPath: the throwing skill or a range above 1.
    internal static bool RangedPath(CombatSkill skill, int range) => skill == CombatSkill.Throwing || range > 1;

    // ARC-COMBAT-2979: a shot is a projectile by its weapon's art, whether or not the host can fly it.
    internal static bool HasProjectileArt(IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? worn, CombatWeapon weapon, CombatSkill skill, int range) =>
        RangedPath(skill, range) && weapon.Kind == WeaponKind.Weapon && worn?.GetValueOrDefault(Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.MissileArt is not null;

    /// <summary>ARC-COMBAT-3848: whether <paramref name="shot"/> is a boomerang's in flight, out or back, the hero's or an NPC's.</summary>
    internal bool QueryBoomerangShot(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        return _shots.TryGetValue(shot, out var pending) ? pending.Boomerang : _npcArrows.TryGetValue(shot, out var arrow) && arrow.Boomerang;
    }

    internal bool HeroBoomerangAway() => _shots.Values.Any(pending => pending.Boomerang);

    /// <summary>
    /// ARC-COMBAT-019 (the projectile's end 0x4B2690, ledger BR rows): a boomerang's shot that ends without a strike (beyond its range,
    /// or leaving the destination of a shot without a target) turns back to the hero instead (0x435A00) and strikes nothing more; a
    /// strike turns it back itself (<see cref="GameSessionOwner.LandShot"/>, <see cref="GameSessionOwner.LandShotOnObject"/>). The host flies it back
    /// (<see cref="Arcanum.Simulation.Combat.ProjectileRules.TurnBack"/>) and ends it where it arrives (<see cref="EndShot"/>). Nothing
    /// saved changes. ARC-COMBAT-3848: an NPC's boomerang too. False when the shot is not in flight, not a boomerang's, or returning already.
    /// </summary>
    internal bool ReturnShot(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        // ARC-COMBAT-3848: an NPC's boomerang turns back the same way.
        if (_npcArrows.TryGetValue(shot, out var arrow))
        {
            if (!arrow.Boomerang || arrow.Returning) return false;
            _npcArrows[shot] = arrow with { Returning = true };
            return true;
        }
        if (!_shots.TryGetValue(shot, out var pending) || !pending.Boomerang || pending.Returning) return false;
        _shots[shot] = pending with { Returning = true };
        return true;
    }

    /// <summary>
    /// ARC-COMBAT-016: the flight of <paramref name="shot"/> ends without a strike (it flew beyond its range, left the map, or its host
    /// gave it up: the map changed); a hit it carried is lost, as the original's projectile that never meets its target. False when the
    /// shot is not in flight. Nothing of the session's saved state changes: a thrown item (ARC-COMBAT-017) stays on the hero's cell where
    /// it was thrown from, shown again (its landing is <see cref="GameSessionOwner.LandThrownItem"/>). ARC-COMBAT-019: a boomerang is back in the hand
    /// (the second end of 0x4B2690: also a flight given up before it turned, as the flight goal's own end passes no turn), which ends
    /// the hero's mark (<see cref="QueryBoomerangInFlight"/>).
    /// </summary>
    internal bool EndShot(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        // ARC-COMBAT-1717: every store that holds the shot (an NPC's thrown weapon is in two).
        var ended = _shots.Remove(shot);
        ended |= _npcShots.Remove(shot);
        ended |= _npcArrows.Remove(shot);
        ended |= _trapShots.Remove(shot);
        return ended;
    }

    /// <summary>A struck shot ends, except a thrown one: it waits for its item's landing (<see cref="GameSessionOwner.LandThrownItem"/>); ARC-COMBAT-019:
    /// and a boomerang's, which turns back (0x4B2690 runs before the hit, PF8).</summary>
    internal void EndStrike(SessionShot shot, PendingShot pending)
    {
        if (pending.Boomerang) _shots[shot] = pending with { Returning = true };
        else if (pending.Thrown is null) _shots.Remove(shot);
        else _shots[shot] = pending with { Struck = true };
    }

    /// <summary>ARC-COMBAT-018: the shot's projectiles in flight, each a shot of its own with the same decided outcome (0x4B39B0: a bow
    /// at expert training shoots two, each striking on its own).</summary>
    internal IReadOnlyList<SessionShot> Launch(PendingShot pending, int projectiles)
    {
        var shots = new SessionShot[projectiles];
        for (var i = 0; i < projectiles; i++)
        {
            shots[i] = NextShot();
            _shots.Add(shots[i], pending);
        }
        return shots;
    }

    /// <summary>An item an NPC threw flies as one shot (ARC-DEV-258); a throw with a check carries it too (<see cref="LaunchNpcArrows"/>).</summary>
    internal SessionShot LaunchNpcThrow(string thrower, SessionThrownShot thrown)
    {
        var shot = NextShot();
        _npcShots.Add(shot, new NpcShot(thrower, thrown));
        return shot;
    }

    /// <summary>An NPC's attack flies as <paramref name="projectiles"/> shots, each with the outcome decided at the shot; <paramref name="thrown"/> is the item that left the NPC's hand and lands
    /// where the flight ends, null for a weapon that stays in the hand (ARC-DEV-282, ARC-COMBAT-1717).</summary>
    internal IReadOnlyList<SessionShot> LaunchNpcArrows(NpcArrow carried, int projectiles, SessionThrownShot? thrown)
    {
        var shots = new SessionShot[projectiles];
        for (var i = 0; i < projectiles; i++)
        {
            shots[i] = thrown is { } item ? LaunchNpcThrow(carried.Shooter, item) : NextShot();
            _npcArrows.Add(shots[i], carried);
        }
        return shots;
    }

    // A struck NPC shot ends; ARC-COMBAT-3848: a boomerang's turns back.
    internal void EndNpcStrike(SessionShot shot, NpcArrow arrow)
    {
        if (arrow.Boomerang) _npcArrows[shot] = arrow with { Returning = true };
        else _npcArrows.Remove(shot);
    }

    /// <summary>ARC-COMBAT-3848: whether a boomerang of <paramref name="npc"/> is away (the NPC's field 219 bit 0x4, as <see cref="QueryBoomerangInFlight"/> for the hero): it starts no attack (ledger BR2, NB1).</summary>
    internal bool QueryNpcBoomerangInFlight(string npc)
    {
        _core.ThrowIfDisposed();
        return _npcArrows.Values.Any(arrow => arrow.Boomerang && arrow.Shooter == npc);
    }

    /// <summary>ARC-DEV-282: an NPC's shot in flight as the projectile needs it: whether the attack decided at the shot hit, and the weapon's range that ends the flight (PF9). Null for a shot not an NPC arrow's.</summary>
    internal SessionNpcShotFacts? QueryNpcShot(SessionShot shot)
    {
        _core.ThrowIfDisposed();
        return _npcArrows.TryGetValue(shot, out var arrow) ? new(arrow.Shooter, arrow.Hit, arrow.Values.Weapon.Range, arrow.Target) { ThrownArt = arrow.ThrownArt, Generic = arrow.Values.Weapon.Kind == WeaponKind.ThrownItem } : null;
    }
}
