using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;

namespace Arcanum.World;

/// <summary>ARC-DEV-4762 (from the viewer's projectile host): the flights a restored session brought are joined to a new host.</summary>
public sealed partial class AreaProjectileFlights
{
    /// <summary>
    /// ARC-DEV-288 (saved-runs.md §3.5): the projectiles the restored session brought (its objects, runs and shots came back with the save) are rebuilt for <paramref name="host"/> from their saved
    /// flights: the rows of the launch are resolved again on the shown map by entity (the hero, an NPC or an item of the map, a companion carried there, a critter the session created there, an attackable object), the aimed critter or object
    /// again from that row. A flight of another map, or one whose rows are not on the shown map, is given up as a flight that lost its map (its run killed, its shot ended).
    /// </summary>
    public void Adopt(AreaProjectileHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var owner = host.Session;
        foreach (var saved in owner.QueryProjectiles())
        {
            if (saved.Flight is not { } flight || host.Projectiles.Any(p => p.Entity == saved.Entity)) continue;
            var launch = flight.Launch;
            // A projectile whose run is gone (dropped at the restore) would hang in the air: it is given up below like one whose rows are gone.
            var running = owner.QueryGoals().RunsOf(saved.Entity).Any(run => !run.Done);
            var target = launch.Target is { } entity ? RestoredRow(owner, entity) ?? (owner.QueryTrapShot(flight.Shot) is not null ? live.CastMap?.Row(entity) : null) : null;
            AreaObjectRecord? shooter = null, thrower = null;
            var resolved = running && target is not null && saved.Map.RuntimeMap == live.Map
                && (launch.Shooter is not { } s || (shooter = RestoredRow(owner, s)) is not null || owner.QueryTrapShot(flight.Shot) is not null)
                && (launch.Thrower is not { } t || (thrower = RestoredRow(owner, t)) is not null);
            // ARC-TECHNOLOGY-1635: a trap's shot flies under the shooter object's row when the shown map has it, else under the stand-in (the cast ids are not entities of the inventory).
            if (resolved && shooter is null && owner.QueryTrapShot(flight.Shot) is not null) shooter = launch.Shooter is { } trapShooter ? live.CastMap?.Row(trapShooter) ?? TrapShooterStandIn : TrapShooterStandIn;
            var critter = resolved && launch.Critter && live.Combat?.Target(owner, launch.Target!) is { Build.Combat: not null } npc ? new HeroShotCritter(npc, null) : null;
            var obj = resolved && launch.Object ? live.CastMap?.LyingTarget(launch.Target!) ?? live.ObjectTargets?.Target(owner, target!.Key, live.Trapped) : null;
            resolved &= (!launch.Critter || critter is not null) && (!launch.Object || obj is not null);
            if (resolved && AreaProjectile.Rebuild(saved, owner, target!, shooter, thrower, critter, obj) is { } projectile && host.Adopt(projectile))
            {
                live.Log($"ARC-DEV-288 projectile-restored shot={flight.Shot.Id} entity={saved.Entity} target={launch.Target} at={saved.Cell.X},{saved.Cell.Y}"
                    + $" to={flight.Destination.X},{flight.Destination.Y} steps={flight.Steps} hit={flight.State.Hit}");
                continue;
            }
            // The given-up flight needs a projectile of its own to end: the saved one with the hero's row standing in for the rows that did not resolve.
            if (AreaProjectile.Rebuild(saved, owner, target ?? HeroRow, shooter, thrower, null, null) is { } lost) host.GiveUpRestored(lost, running ? "its launch's rows are not on the shown map" : "its run did not survive the restore");
            live.Log($"ARC-DEV-288 projectile-not-restored shot={flight.Shot.Id} entity={saved.Entity} target={launch.Target ?? "none"}");
        }
        live.BodiesChanged();
    }

    // The row an entity the save kept names (RowEntity's inverse): of the shown map, or of a carried companion or created critter on it, or null.
    private AreaObjectRecord? RestoredRow(GameSessionOwner owner, string entity)
    {
        if (entity == AiSchedulerRules.Pc) return HeroRow;
        if (CritterRow(owner, entity) is { } row) return row;
        if (live.CastMap?.LyingTarget(entity) is { } laid) return laid.Row;
        return live.ObjectTargets is { } objects && objects.KeyOfEntity(entity) is { } key ? objects.Target(owner, key, live.Trapped)?.Row : null;
    }
}
