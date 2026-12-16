using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-TECHNOLOGY-1635 (ledger TT15, docs/world/trap-state-runtime.md "Shot"): the missile of a native trap's shot (script 30002). The cast host applies the shot's dispatcher part at the trap (the amount, the two
// d100 rolls, the fate branch, the spell) and hands the missile to the projectile host here: one projectile of the default art (0x40000000, scenery art 0, faced along its line) leaves the shooter object's tile for the
// victim's location with the amount in the session's shot (the original's field 0x4F); where it meets the victim the strike goes through the cast host (the attack event, the victim's taking-damage script, the damage step);
// a victim that left the line is not struck and the missile flies on to its range (0x14), striking another critter by the stray rule of 0x4B2870 or an object that stops a step (an obstruction, ARC-TECHNOLOGY-1760). The flight is saved with the session (the `trapShots` list of the
// flights section, schema 100).
public partial class TerrainViewerApp
{
    /// <summary>The default projectile art the ranged path takes for the attack flag 0x100 (0x4B39B0): scenery art 0.</summary>
    private const uint TrapShotArt = 0x40000000;

    /// <summary>The range that ends a trap shot's flight when nothing was struck: 0x14 tiles (the original's projectile range for a context with no weapon).</summary>
    private const int TrapShotRange = 20;

    // The launches and the ends so far, for the smoke: the shot, its shooter and victim, what struck it (null: nothing) and the session's answer.
    private protected readonly List<(long Shot, string Shooter, string Victim, CellCoord From, CellCoord To)> _trapShotLaunchesForSelfTest = [];
    private protected readonly List<(long Shot, ProjectileStrikeKind Strike, string? Struck, SessionTrapHit? Hit, int HitPoints)> _trapShotEndsForSelfTest = [];

    /// <summary>
    /// The cast host's launch of a trap's shot (<see cref="SessionSpellCaster.LaunchTrapShot"/>): the missile of the default art, faced in the direction of its line, leaves the shooter object's tile for the victim's tile.
    /// False when the victim has no row on the shown map or the projectile did not launch (the cast host then strikes at once). A shooter with no row (a wall of the data) flies under a stand-in row.
    /// </summary>
    private bool LaunchTrapShotFlight(SessionTrapShotLaunch launch)
    {
        if (_areaSession is not { } owner || _spellCastMap is not { } cast || owner.QueryTrapShot(launch.Shot) is null || !AttackMapActive || AreaLineOfFireNow() is null) return false;
        var victim = launch.Victim == SessionSpellCaster.Hero ? HeroRow : cast.Row(launch.Victim);
        if (victim is null) return false;
        var shooter = cast.Row(launch.Shooter) ?? TrapShooterStandIn;
        var direction = ProjectileRules.Direction(launch.From, launch.Destination);
        var faced = ProjectileRules.FacedArt(TrapShotArt, direction);
        var projectile = new AreaProjectile
        {
            Shot = launch.Shot, Owner = owner, Map = CurrentAreaMap, Target = victim, Shooter = shooter, Destination = launch.Destination, Art = faced,
            Flight = new(launch.From, launch.From, [(0, 0)], 1, launch.From, 0, 0, 0), State = new(true, false, TrapShotRange),
            Launched = new(launch.Victim, false, false, launch.Shooter, null),
        };
        if (!ProjectileHost().Launch(projectile, launch.From, launch.Victim == SessionSpellCaster.Hero ? null : launch.Victim))
        {
            GD.Print($"ARC-TECHNOLOGY-1635 trap-shot-not-launched shot={launch.Shot.Id} shooter={launch.Shooter}");
            return false;
        }
        _trapShotLaunchesForSelfTest.Add((launch.Shot.Id, launch.Shooter, launch.Victim, launch.From, launch.Destination));
        GD.Print($"ARC-TECHNOLOGY-1635 trap-shot-launch shot={launch.Shot.Id} entity={projectile.Entity} shooter={launch.Shooter} victim={launch.Victim} from={launch.From.X},{launch.From.Y}"
            + $" to={launch.Destination.X},{launch.Destination.Y} direction={direction} art={(faced is { } a ? $"0x{a:X8}" : "none")}");
        SyncAreaProjectileBodies();
        return true;
    }

    /// <summary>
    /// A trap's shot's projectile ended on a crossing (<see cref="CrossTile"/>): met the victim where it stands on the line (<see cref="ProjectileStrikeKind.Target"/>), another living critter by the stray rule
    /// (<see cref="ProjectileStrikeKind.Stray"/>) or, flying free, the obstruction of a step (<see cref="ProjectileStrikeKind.Obstruction"/>: a door, window, container, scenery or trap, or a wall). The strike is the cast host's
    /// (<see cref="SessionSpellCaster.StrikeTrapShot"/>: for a critter the attack event of the shooter object, then the damage with the shooter as the damage source; ARC-TECHNOLOGY-1760 for an object no event, the amount through
    /// the object's damage step, and the BUST script of a break with the shooter object as the breaker, <see cref="AreaSpellCastMap.DamageSource"/>, kept for the struck object's own hit only). A wall takes nothing (the damage step leaves at once for a wall), an object the
    /// cast host does not name and the end of the range end the shot with no strike.
    /// </summary>
    private ProjectileCrossResult TrapShotEnd(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord? struck)
    {
        var owner = projectile.Owner;
        _projectileHost?.Finish(projectile);
        var id = struck is null || struck.Type == 0 ? null : struck.Key == HeroRow.Key ? SessionSpellCaster.Hero : _spellCastMap?.IdOf(struck.Key);
        var shooter = owner.QueryTrapShot(projectile.Shot)?.Shooter;
        if (kind is ProjectileStrikeKind.Target or ProjectileStrikeKind.Stray or ProjectileStrikeKind.Obstruction && id is not null && ReferenceEquals(owner, _areaSession) && SpellCasterNow() is { } caster
            && ReferenceEquals(caster.Owner, owner))
        {
            // ARC-TECHNOLOGY-1760 (OD4, OD15): the shooter object is the attacker of an object's break, the BUST breaker; cleared as the strike returns.
            if (_spellCastMap is { } cast) cast.DamageSource = kind == ProjectileStrikeKind.Obstruction && shooter is not null ? (id, shooter) : null;
            SessionTrapVictim? result;
            try { result = caster.StrikeTrapShot(projectile.Shot, id); }
            finally { if (_spellCastMap is { } done) done.DamageSource = null; }
            if (result is { } struckResult)
            {
                _trapShotEndsForSelfTest.Add((projectile.Shot.Id, kind, id, struckResult.Hit, struckResult.HitPointDamage));
                Ended(projectile, kind, id, $"a trap's shot: hit={struckResult.Hit} amount={struckResult.Amount} hit-points={struckResult.HitPointDamage} shooter={struckResult.Shooter}");
                FlushSpellLog(null);
                RefreshAreaStatus();
                return ProjectileCrossResult.Ended;
            }
        }
        owner.EndShot(projectile.Shot);
        _trapShotEndsForSelfTest.Add((projectile.Shot.Id, kind, null, null, 0));
        Ended(projectile, kind, null, kind != ProjectileStrikeKind.Obstruction ? "a trap's shot struck nothing"
            : struck?.Type == 0 ? "a trap's shot met a wall: it takes nothing (0x4B4390)" : "a trap's shot met an object the cast host does not name: no strike");
        return ProjectileCrossResult.Ended;
    }
}
