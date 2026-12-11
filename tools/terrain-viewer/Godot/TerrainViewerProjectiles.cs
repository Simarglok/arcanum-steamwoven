using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-DEV-140 (MIG13 S8b): a projectile is a created object of the session that owns its run (goal 36), stepped by the frame step through the router; the host is per session. The projectile record
    // (AreaProjectile) lives in the Core project with the host; the strike, the item's landing and the map are this app's (IAreaProjectileViewer).
    private AreaProjectileHost? _projectileHost;
    // The steps the host took when the bodies were last drawn: a frame draws again only when a tick ran.
    private int _projectileDrawnSteps;
    private IReadOnlyList<int?>? _areaKitMissileArt;
    private IReadOnlyList<int?>? _areaKitThrowWeight;
    // ARC-DEV-4515: the projectile rules live in Arcanum.World (AreaProjectileFlights), shared with the headless tests; the viewer is their host program (ProjectileLive). What the flights did so far is the rules' own record.
    private AreaProjectileFlights? _flights;
    private AreaProjectileFlights Flights => _flights ??= new(new ProjectileLive(this));
    private List<(SessionShot Shot, ProjectileStrikeKind Strike, string? Struck)> _projectileEndsForSelfTest => Flights.Ends;
    private List<(string Item, CellCoord Tile, GameSessionDisposition Disposition)> _thrownLandingsForSelfTest => Flights.ThrownLandings;
    private List<(SessionShot Shot, CellCoord From, CellCoord To)> _boomerangTurnsForSelfTest => Flights.BoomerangTurns;
    private List<(long Shot, string Thrower, string? Target, bool Attacks)> _npcBoomerangBacksForSelfTest => Flights.NpcBoomerangBacks;
    private List<(SessionShot Shot, string Item, CellCoord Tile, IReadOnlyList<int> Spells, int Started)> _shotEndItemEventsForSelfTest => Flights.ShotEndItemEvents;
    private List<(SessionShot Shot, bool Destination, string Attacker, string Weapon, string? Target, bool Thrown, IReadOnlyList<int> Points)> _shotEndScriptsForSelfTest => Flights.ShotEndScripts;
    private List<(long Shot, bool Hit, string Shooter)> _npcShotLaunchesForSelfTest => Flights.NpcShotLaunches;
    private List<(long Shot, string Struck, GameSessionDisposition Disposition, int? Damage)> _npcShotStrikesForSelfTest => Flights.NpcShotStrikes;
    private List<(long Shot, string Item, bool Hit, string Thrower, CellCoord From, CellCoord To, bool InFlight, CellCoord? Lying)> _npcThrowLaunchesForSelfTest => Flights.NpcThrowLaunches;
    private int _projectilesUnlaunchedForSelfTest => Flights.Unlaunched;
    private void Ended(AreaProjectile projectile, ProjectileStrikeKind kind, string? struck, string detail) => Flights.Ended(projectile, kind, struck, detail);
    private void EndOnTile(AreaProjectile projectile, int? scriptPoint = null, string? scriptTarget = null, bool afterStrike = false) => Flights.EndOnTile(projectile, scriptPoint, scriptTarget, afterStrike);
    private bool AiLaunchShot(string shooter, string target, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchShot(shooter, target, shot, from, destination);
    private bool AiLaunchShotAtObject(string shooter, AreaObjectRecord blocker, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchShotAtObject(shooter, blocker, shot, from, destination);
    private bool AiLaunchThrown(string thrower, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchThrown(thrower, shot, from, destination);
    private bool RunWeaponPoints(IReadOnlyList<int> points, Arcanum.Scripting.Scr.ScrObjectRef weapon, Arcanum.Scripting.Scr.ScrObjectRef attacker, Arcanum.Scripting.Scr.ScrObjectRef? target, string label) => Flights.RunWeaponPoints(points, weapon, attacker, target, label);

    // The smoke's lent projectile art (with its lent bow, ARC-COMBAT-016); null in play.
    private int? _lentMissileArtForSelfTest;
    // The smoke's lent throw weight (with its lent throwing dagger, ARC-COMBAT-017); null in play.
    private int? _lentThrowWeightForSelfTest;

    /// <summary>The projectiles in flight now (the shown session's host, in the order they left); none without one (ARC-DEV-240: a host of a replaced session shows none).</summary>
    private IReadOnlyList<AreaProjectile> _projectiles => ShownProjectileHost?.Projectiles ?? [];

    /// <summary>The projectile host as far as it belongs to the shown session; null when there is none or when it still belongs to a replaced session (a quick load, a carried session: its session is disposed). The goal-step router goes through this; <see cref="ProjectileHost"/> replaces the stale host.</summary>
    private AreaProjectileHost? ShownProjectileHost => _projectileHost is { } host && ReferenceEquals(host.Session, _areaSession) ? host : null;

    /// <summary>The projectile host of the shown session: a new session (a reload, a carried session) gives up the old host's projectiles first.</summary>
    private AreaProjectileHost ProjectileHost()
    {
        if (_projectileHost is { } host && ReferenceEquals(host.Session, _areaSession)) return host;
        _projectileHost?.LoseAll("the session changed");
        _projectileDrawnSteps = 0;
        _projectileHost = new(_areaSession!, Flights);
        // ARC-DEV-288: a restored session's projectiles in flight join the new host before their runs step.
        AdoptRestoredProjectiles(_projectileHost);
        return _projectileHost;
    }

    /// <summary>ARC-DEV-288: the projectile host the goal-step router hands a projectile's run to: the shown one, or for a restored session that holds projectiles in flight the new host
    /// that adopts them (<see cref="ProjectileHost"/>), once the shown map is the session's (after the load's other rebinds, so the launch's rows resolve against them); null when there is no
    /// session, its map is not shown yet or nothing flies.</summary>
    private AreaProjectileHost? StepProjectileHost() =>
        ShownProjectileHost ?? (_areaSession is { } owner && owner.QueryActor().Map.RuntimeMap == CurrentAreaMap && owner.QueryProjectiles().Count > 0 ? ProjectileHost() : null);

    /// <summary>
    /// ARC-DEV-288 (saved-runs.md §3.5): the projectiles the restored session brought (its objects, runs and shots came back with the save) are rebuilt for the host from their saved
    /// flights: the rows of the launch are resolved again on the shown map by entity (the hero, an NPC or an item of the map, an attackable object), the aimed critter or object
    /// again from that row. A flight of another map, or one whose rows are not on the shown map, is given up as a flight that lost its map (its run killed, its shot ended).
    /// </summary>
    private void AdoptRestoredProjectiles(AreaProjectileHost host)
    {
        var owner = host.Session;
        foreach (var saved in owner.QueryProjectiles())
        {
            if (saved.Flight is not { } flight || host.Projectiles.Any(p => p.Entity == saved.Entity)) continue;
            var launch = flight.Launch;
            // A projectile whose run is gone (dropped at the restore) would hang in the air: it is given up below like one whose rows are gone.
            var running = owner.QueryGoals().RunsOf(saved.Entity).Any(run => !run.Done);
            var target = launch.Target is { } entity ? ProjectileRowOf(owner, entity) ?? (owner.QueryTrapShot(flight.Shot) is not null ? _spellCastMap?.Row(entity) : null) : null;
            AreaObjectRecord? shooter = null, thrower = null;
            var resolved = running && target is not null && saved.Map.RuntimeMap == CurrentAreaMap
                && (launch.Shooter is not { } s || (shooter = ProjectileRowOf(owner, s)) is not null || owner.QueryTrapShot(flight.Shot) is not null)
                && (launch.Thrower is not { } t || (thrower = ProjectileRowOf(owner, t)) is not null);
            // ARC-TECHNOLOGY-1635: a trap's shot flies under the shooter object's row when the shown map has it, else under the stand-in (the cast ids are not entities of the inventory).
            if (resolved && shooter is null && owner.QueryTrapShot(flight.Shot) is not null) shooter = _spellCastMap is { } cast && launch.Shooter is { } trapShooter ? cast.Row(trapShooter) ?? TrapShooterStandIn : TrapShooterStandIn;
            object? critter = resolved && launch.Critter && _combatHost?.Target(owner, target!.Key) is { Build.Combat: { } combat } npc ? new AttackGoal(npc, combat, null) : null;
            var obj = resolved && launch.Object ? ObjectTargets()?.Target(owner, target!.Key, AreaTrapped) : null;
            resolved &= (!launch.Critter || critter is not null) && (!launch.Object || obj is not null);
            if (resolved && AreaProjectile.Rebuild(saved, owner, target!, shooter, thrower, critter, obj) is { } projectile && host.Adopt(projectile))
            {
                GD.Print($"ARC-DEV-288 projectile-restored shot={flight.Shot.Id} entity={saved.Entity} target={launch.Target} at={saved.Cell.X},{saved.Cell.Y}"
                    + $" to={flight.Destination.X},{flight.Destination.Y} steps={flight.Steps} hit={flight.State.Hit}");
                continue;
            }
            // The given-up flight needs a projectile of its own to end: the saved one with the hero's row standing in for the rows that did not resolve.
            if (AreaProjectile.Rebuild(saved, owner, target ?? HeroRow, shooter, thrower, null, null) is { } lost) host.GiveUpRestored(lost, running ? "its launch's rows are not on the shown map" : "its run did not survive the restore");
            GD.Print($"ARC-DEV-288 projectile-not-restored shot={flight.Shot.Id} entity={saved.Entity} target={launch.Target ?? "none"}");
        }
        SyncAreaProjectileBodies();
    }

    /// <summary>ARC-DEV-288: the entity a save keeps for a projectile's row: the hero's <c>pc</c>, an NPC's or item's of the shown map, an attackable object's; null for a row the session
    /// names by no entity (a wall).</summary>
    private string? ProjectileRowEntity(AreaObjectRecord row)
    {
        if (row.Key == HeroRow.Key) return Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
        if (_inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap) is { } map && map.TryGetEntity(row.Key, out var entity)) return entity;
        return ObjectTargets()?.EntityOfKey(row.Key);
    }

    // The row of the shown map an entity the save kept names (ProjectileRowEntity's inverse), or null.
    private AreaObjectRecord? ProjectileRowOf(GameSessionOwner owner, string entity)
    {
        if (entity == Arcanum.Simulation.Ai.AiSchedulerRules.Pc) return HeroRow;
        if (_inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap) is { } map && map.TryGetRow(entity, out var row)) return row;
        return ObjectTargets() is { } objects && objects.KeyOfEntity(entity) is { } key ? objects.Target(owner, key, AreaTrapped)?.Row : null;
    }

    /// <summary>The wielded weapon's projectile art (field 127; null for none, -1): the smoke's lent art, else the wielded kit item's.</summary>
    private int? HeroMissileArt()
    {
        if (_lentMissileArtForSelfTest is { } lent) return lent;
        if (WieldedKitNumber() is not { } number || _areaKitMissileArt is not { } kit || number > kit.Count) return null;
        return kit[number - 1] is { } art && art != CombatWeaponFields.NoMissileArt ? art : null;
    }

    /// <summary>ARC-COMBAT-017: the throw of the wielded weapon when it "default throws" (weapon flag 0x200, ledger RH2), with its stored
    /// weight: the smoke's lent one, else the wielded kit item's; null for a weapon that stays in the hand.</summary>
    private SessionThrow? HeroThrow(AttackGoal goal) =>
        // ARC-COMBAT-018: the throw's target location is the goal target's tile, from which a missed throw scatters (TW1, RH2).
        HeroDefaultThrowWeight() is { } w ? new(w) { Target = GoalTile(goal) } : null;

    /// <summary>ARC-COMBAT-2524: the stored weight of the wielded weapon when it "default throws" (the smoke's lent one, else the wielded kit item's); null for a weapon that stays in the hand.</summary>
    private int? HeroDefaultThrowWeight() =>
        _lentThrowWeightForSelfTest ?? (WieldedKitNumber() is { } number && _areaKitThrowWeight is { } kit && number <= kit.Count ? kit[number - 1] : null);

    /// <summary>ARC-COMBAT-1930 (VCG9): the loudness of an attack event of the hero's wielded weapon (loud for weapon flag 0x1, silent for 0x2, else normal; bare hands and a non-weapon are normal). Asked before the attack,
    /// as a thrown weapon leaves the hand at it.</summary>
    private Arcanum.Simulation.Ai.Loudness HeroWeaponNoise(GameSessionOwner owner) =>
        owner.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon) is { Entity: { } wielded } ? KitItemNoise(wielded) : Arcanum.Simulation.Ai.Loudness.Normal;

    /// <summary>ARC-COMBAT-1930: the loudness of the hero's item <paramref name="entity"/> (a kit item, one the hero took or one the session made) as the weapon of an attack event (<see cref="HeroWeaponNoise"/>); normal when it cannot be read.</summary>
    private Arcanum.Simulation.Ai.Loudness KitItemNoise(string entity) =>
        _areaSession is { } owner && _inventoryHost?.WeaponNoise(owner, entity, _areaKitDurability) is { } noise ? noise : Arcanum.Simulation.Ai.Loudness.Normal;

    // The goal target's tile (its map data's cell; NPCs do not move here).
    private static CellCoord GoalTile(AttackGoal goal) => new(checked((int)goal.Row.WorldX!.Value), checked((int)goal.Row.WorldY!.Value));

    // The wielded kit item's number (1-based), or null when the hero wields nothing from its kit.
    private int? WieldedKitNumber() =>
        _areaSession?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon) is { } wielded
        && wielded.Entity.StartsWith("kit:", StringComparison.Ordinal)
        && int.TryParse(wielded.Entity.AsSpan(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
        && number >= 1 ? number : null;

    /// <summary>ARC-COMBAT-016 (ledger PF1, RH3): a shot on the ranged path flies as a projectile when the weapon has a projectile art:
    /// that art and the weapon's range, read before the shot (a critical miss may drop or break the weapon); null when it hits at once
    /// on the action frame.</summary>
    private (int Art, int Range)? ShotFlight(SessionHeroAttack? hero) =>
        RangedPath(hero) && HeroMissileArt() is { } art ? (art, HeroReach(hero)) : null;

    /// <summary>
    /// ARC-COMBAT-016: the session's shot leaves the hero's tile for the goal target's tile (the destination stays the target's tile
    /// after a line-of-fire redirect, ledger PF2) with the art faced in its screen direction (0x4B6A00, 0x4B6B10); a shot that cannot
    /// fly (no line between the tiles) ends at once. ARC-COMBAT-017: a thrown item flies to its thrown range (PF9) and lands where the
    /// projectile ends. ARC-COMBAT-018: a missed throw flies to its <paramref name="scatter"/> tile without a target, free from the
    /// start, and lands where it ends.
    /// </summary>
    private void LaunchProjectile(AttackGoal goal, SessionShot shot, (int Art, int Range) weapon, AttackResolution resolution, AreaObjectRecord target,
        AttackGoal? critter, AreaObjectAttackTarget? obj, CellCoord? scatter, int? weaponPrototype) =>
        FlyShot(shot, scatter ?? GoalTile(goal), unchecked((uint)weapon.Art), false, weapon.Range,
            resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit, target, critter, obj, scatter is not null, weaponPrototype: weaponPrototype);

    /// <summary>
    /// The flight of one shot from the hero's cell to <paramref name="destination"/> (<see cref="LaunchProjectile"/>'s; ARC-UI-063: the
    /// inventory throw's too). <paramref name="art"/> is faced in the flight's direction (an item art stays as it is, PF14: the rotation
    /// setter leaves it); an art without a facing rule (a kit item's art, <paramref name="unfacedArt"/>) flies unfaced. ARC-UI-063:
    /// <paramref name="sizeArc"/> draws a thrown item that is not a weapon on PF11's size arc. A <paramref name="targetless"/> shot (a
    /// scatter, or a throw at a location) flies free from the start and ends on leaving its destination. ARC-DEV-140: the projectile is
    /// a created object whose run, goal 36, builds the line itself; a shot whose destination is its own tile pops at once (no flight).
    /// </summary>
    private void FlyShot(SessionShot shot, CellCoord destination, uint? art, bool unfacedArt, int range, bool hit, AreaObjectRecord target,
        AttackGoal? critter, AreaObjectAttackTarget? obj, bool targetless, bool sizeArc = false, int? weaponPrototype = null)
    {
        var owner = _areaSession!;
        var session = (AreaGridSession)_worldActor.Session!;
        var hero = session.Chart.ToWorld(session.State.CommittedCell);
        var start = new CellCoord(checked((int)hero.X), checked((int)hero.Y));
        var thrown = owner.QueryThrownShot(shot);
        var direction = ProjectileRules.Direction(start, destination);
        var faced = art is { } raw ? ProjectileRules.FacedArt(raw, direction) ?? (unfacedArt ? raw : null) : null;
        var projectile = new AreaProjectile
        {
            Shot = shot, Owner = owner, Map = CurrentAreaMap, Target = target, Critter = critter, Object = obj, Destination = destination, Art = faced,
            Flight = new(start, start, [(0, 0)], 1, start, 0, 0, 0), State = new(hit, targetless, thrown?.Range ?? range), Thrown = thrown,
            Targetless = targetless, Returns = owner.QueryShotReturns(shot), SizeArc = sizeArc, StepsPerTick = WeaponFlightSteps(weaponPrototype),
            Launched = new(ProjectileRowEntity(target), critter is not null, critter is null && obj is not null, null, null),
        };
        if (!ProjectileHost().Launch(projectile, start, critter?.Entity ?? obj?.Entity))
        {
            GD.Print($"ARC-DEV-140 projectile-not-launched shot={shot.Id}");
            return;
        }
        _attackNotice = $"the shot flies ({(hit ? "it will hit" : !targetless ? "it missed" : "it missed and scatters")})";
        GD.Print($"ARC-COMBAT-016 projectile-launch shot={shot.Id} entity={projectile.Entity} target={target.Key.Kind}:{target.Key.SourceIndex} hit={hit} from={start.X},{start.Y}"
            + $" to={destination.X},{destination.Y} direction={direction} art={(faced is { } a ? $"0x{a:X8}" : "none")}"
            + (thrown is { } t ? $" thrown={t.Item} range={t.Range}" : "") + (targetless ? " scattered" : "")
            + (owner.QueryShotReturns(shot) ? $" boomerang range={range}" : ""));
        RecordForSelfTest(ProjectileStepsForSelfTest, projectile.StepsPerTick);
        SyncAreaProjectileBodies();
    }







    /// <summary>
    /// ARC-COMBAT-016, per frame: the projectiles' runs step in the frame step (the router hands them to the host: a tick of steps every 35 ms of the
    /// animation clock, so the flight stops with the Esc pause); the draw follows a tick.
    /// </summary>
    private void ProcessAreaProjectiles()
    {
        if (_projectileHost is not { } host || host.Steps == _projectileDrawnSteps) return;
        _projectileDrawnSteps = host.Steps;
        SyncAreaProjectileBodies();
        PublishWorldSelection();
    }

    // The end nodes of a projectile's run the session ended by itself (a map's close): the shown projectile host's (ARC-DEV-240).
    // ARC-DEV-288: a restored session's projectile whose run the session ended before its first step (a refused step at the restore, a map's close) is adopted here, so its shot ends too.
    private void ProjectileRunEnded(GoalRunEnd end) => StepProjectileHost()?.EndNodes(end);







    // ARC-COMBAT-3666 (the ranged smoke): the AI host is built for a returned boomerang's response and retired after it.
    private bool _aiLentForReturnSelfTest;

    /// <summary>ARC-COMBAT-019, ARC-COMBAT-3666 (the second end of 0x4B2690 -> 0x4A9AD0 with the hero and the goal's target object): back in the hand, the hero responds to what the shot was fired at (the goal's target
    /// slot: the clicked target, or the line of fire's blocker, not a critter a stray strike hit on the way) through the AI host (<see cref="AreaAiHost.HeroBoomerangBack"/>) and the attack starter
    /// (<see cref="HeroStartsAttackBack"/>). <paramref name="goalEnd"/>: the flight goal's own end, which passes no target. A dead or broken target and a wall are not attacked again.</summary>
    private void HeroBoomerangReturned(AreaProjectile projectile, bool goalEnd)
    {
        var owner = projectile.Owner;
        if (!ReferenceEquals(owner, _areaSession) || projectile.Map != CurrentAreaMap || owner.QueryHeroLife() is not { Status.IsActive: true }
            || _combatHost is null || AreaAiHostNow() is not { } ai || !ReferenceEquals(ai.Session, owner)) return;
        var key = projectile.Target.Key;
        var critter = goalEnd ? null : IsAreaCompanion(key) ? AreaTargetOf(key) : _combatHost.Target(owner, key);
        var thing = goalEnd || critter is not null || projectile.Object is null ? null : ObjectTargets()?.Target(owner, key, AreaTrapped) is { Refusal: null } found ? found : null;
        AttackGoal? goal = critter is { Build.Combat: { } combat } ? new(critter, combat, null) : thing is not null ? new(thing, null) : null;
        var inRound = owner.QueryCombatRound() is not null;
        var attacks = ai.HeroBoomerangBack(goal?.Entity) && goal is not null && critter?.Dead != true;
        // The round the response's combat-mode entry started stops the hero's walk and approaches, as the toggle's does.
        if (!inRound && owner.QueryCombatRound() is not null) InterruptForRound();
        GD.Print($"ARC-COMBAT-019 boomerang-back shot={projectile.Shot.Id} target={goal?.Entity ?? "none"} reattack={(attacks ? goal!.Entity : "none")}");
        if (attacks) HeroStartsAttackBack(goal!);
    }

    // The attacker as the rules compare it (the hero has no map row; nothing on a tile is this object) and the stand-in shooter of a trap's shot (ARC-DEV-4515: both moved to the projectile rules).
    private static AreaObjectRecord HeroRow => AreaProjectileFlights.HeroRow;
    private static AreaObjectRecord TrapShooterStandIn => AreaProjectileFlights.TrapShooterStandIn;

    /// <summary>The struck object takes the shot through the session: an NPC with combat values (<see cref="GameSessionOwner.LandShot"/>),
    /// a door, window, container, scenery or trap (<see cref="GameSessionOwner.LandShotOnObject"/>), a wall; a companion or an NPC
    /// without combat values is not ready (the shot ends without a strike). ARC-COMBAT-017: a thrown item then lands on the tile left
    /// (the original lands it just before the hit, PF8; nothing of the hit reads it). ARC-DEV-140 (B14): the projectile's item then
    /// attacks the struck object's tile (0x4CBDB0, PF8, PF10): a grenade's own item spell goes off there. A boomerang turns back instead
    /// of ending.</summary>
    private ProjectileCrossResult HeroStrike(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord struck)
    {
        var owner = projectile.Owner;
        var map = CurrentAreaMap;
        ProjectileCrossResult end;
        // ARC-COMBAT-2568 (RH6, 0x4B2F60): a companion the shot meets is struck like any critter (its identity, its live cell).
        if ((struck.Key == projectile.Target.Key && projectile.Critter is AttackGoal aimed ? aimed
                : (IsAreaCompanion(struck.Key) ? AreaTargetOf(struck.Key) : _combatHost!.Target(owner, map, struck.Key)) is { Dead: false, Build.Combat: { } combat } npc ? new AttackGoal(npc, combat, null) : null) is { } goal)
        {
            var result = owner.LandShot(owner.Version, projectile.Shot, CritterAttack(goal, 1, null));
            Flights.Ended(projectile, kind, goal.Entity, $"disposition={result.Disposition} failure={result.Failure} outcome={result.Resolution?.Outcome}"
                + $" damage={result.Life?.HitPointDamage}");
            // A refused strike leaves the shot in the session: it ends there too (a boomerang turns back). ARC-MAGIC-042: a thrown item's hit script runs for a hit, its miss script for anything else.
            end = Flights.StruckEnd(projectile, result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Outcome is Arcanum.Simulation.Combat.AttackOutcome.Hit or Arcanum.Simulation.Combat.AttackOutcome.CriticalHit, goal.Entity);
            // ARC-DEV-292: the attack event of the aimed NPC was raised at the shot; an NPC the arrow met on the way gets its own at the strike (as an NPC's stray shot does, AreaAiHost.LandShot), before its pass.
            // ARC-AI-1516 (EX14): the stray strike's event carries the accidental bit.
            if (result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None && !(struck.Key == projectile.Target.Key && projectile.Critter is AttackGoal)) _aiHost?.HeroStrayAttacked(goal.Entity);
            if (result.Disposition != GameSessionDisposition.Rejected) FinishCritterHit(goal, result, aimed: struck.Key == projectile.Target.Key && projectile.Critter is AttackGoal, thrownItem: projectile.Thrown?.Item);
        }
        else if (!IsAreaCompanion(struck.Key) && (struck.Key == projectile.Target.Key && projectile.Object is { } aimedObject ? aimedObject
                : ObjectTargets()?.Target(owner, struck.Key, AreaTrapped) is { Refusal: null } found && found.Kind is not DamageableObjectKind.Item ? found : null) is { } target)
        {
            if (ObjectTargets()?.Target(owner, target.Row.Key, AreaTrapped) is { Refusal: null } now) target = now;
            var result = owner.LandShotOnObject(owner.Version, projectile.Shot,
                target.Attack(1, null, AreaCombatHost.HeroWorn(owner, _areaKitDurability)) with { DropMap = AreaDropMapNow(), TakingDamage = () => TakingDamageGoesOn(target.Entity, SessionSpellCaster.Hero), HitScripts = HeroHitScripts(target.Entity), ArmourScripts = HeroArmourScripts(target.Entity) });
            Flights.Ended(projectile, kind, target.Entity, $"disposition={result.Disposition} failure={result.Failure} outcome={result.Resolution?.Outcome}"
                + $" damage={result.Object?.Damage}");
            end = Flights.StruckEnd(projectile, result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Outcome is Arcanum.Simulation.Combat.AttackOutcome.Hit or Arcanum.Simulation.Combat.AttackOutcome.CriticalHit, target.Entity);
            if (result.Disposition != GameSessionDisposition.Rejected) FinishObjectHit(null, target, result, true);
        }
        else if (struck.Type == 0)
        {
            var result = owner.LandShotOnObject(owner.Version, projectile.Shot,
                new SessionObjectAttack
                {
                    Wall = true, HeroWorn = AreaCombatHost.HeroWorn(owner, _areaKitDurability), DropMap = AreaDropMapNow(),
                    // ARC-COMBAT-1973 (RH5): the strike offers the weapon's hit scripts and the wall's taking-damage script as any object's.
                    TakingDamage = () => TakingDamageGoesOn(AreaUseScriptHost.EntityId(struck), SessionSpellCaster.Hero), HitScripts = HeroHitScripts(AreaUseScriptHost.EntityId(struck)), ArmourScripts = HeroArmourScripts(AreaUseScriptHost.EntityId(struck)),
                });
            Flights.Ended(projectile, kind, $"wall:{struck.Key.SourceIndex}", $"disposition={result.Disposition} failure={result.Failure} prevented={result.Resolution?.Damage?.Prevented}");
            // ARC-COMBAT-1973 (RH5): a wall is hit without a roll, so a thrown item's hit script (not its miss script) ends the flight, with the wall as the target.
            end = Flights.StruckEnd(projectile, result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Outcome is Arcanum.Simulation.Combat.AttackOutcome.Hit or Arcanum.Simulation.Combat.AttackOutcome.CriticalHit, AreaUseScriptHost.EntityId(struck));
            if (result.Disposition != GameSessionDisposition.Rejected)
            {
                _attackNotice = "the shot struck a wall: " + AreaObjectTargets.Describe(result);
                FloatObjectAttack(result, $"wall:{struck.Key.SourceIndex}", null);
            }
            RefreshAreaStatus();
        }
        else
        {
            Flights.Ended(projectile, kind, null, $"struck {(IsAreaCompanion(struck.Key) ? "a companion" : $"an object of type {struck.Type}")}: not ready");
            end = Flights.StruckEnd(projectile);
            if (end == ProjectileCrossResult.Turned || !projectile.Returns)
                _attackNotice = "the shot struck " + (IsAreaCompanion(struck.Key) ? "a companion" : "an object") + ": striking it is not ready";
            RefreshAreaStatus();
        }
        return end;
    }


    /// <summary>
    /// ARC-COMBAT-1140: what follows an NPC's shot that struck an object or a wall (the AI host's <see cref="AreaAiScene.ObjectStruck"/>, or the arrow's landing): the floaters over the object, the status line, the trap and BUST script
    /// of a break (no triggerer or breaker: the shooter is an NPC, not modelled), the redraw and the inventory a spill changed. <paramref name="target"/> is null for a wall.
    /// </summary>
    private void NpcObjectHit(string shooter, AreaObjectRecord row, AreaObjectAttackTarget? target, SessionObjectAttackResult result)
    {
        if (_aiForSmoke) _npcObjectStrikesForSelfTest.Add((shooter, target?.Entity, result.Object is { } hit ? hit.Damage - hit.DamageBefore : null));
        if (target is not null) FinishObjectHit(null, target, result, ranged: true, byHero: false, attacker: shooter);
        else
        {
            _attackNotice = "an NPC's shot struck a wall: " + AreaObjectTargets.Describe(result);
            FloatObjectAttack(result, $"wall:{row.Key.SourceIndex}", null, shooter);
        }
        // A critical miss hurt the shooter itself (its stun is its goal on the table; a fall is drawn from the bodies).
        if (result.Life is { } self)
        {
            _attackNotice = $"{AiName(shooter)}'s shot misfired: it takes {self.HitPointDamage} damage";
            if (self.Events.HasFlag(LifeEvents.Died)) _deathAnimations[(CurrentAreaMap, shooter)] = DeathAnimationOf(self.Death);
            SyncAreaCombatBodies();
            SyncAreaInventory();
        }
        RefreshAreaStatus();
    }











    /// <summary>Every projectile ends (a map change, a reload): the shots are given up.</summary>
    private void ClearAreaProjectiles(string why)
    {
        _projectileHost?.LoseAll(why);
        _knockbackHost?.LoseAll(why);
        _projectileBodies = [];
        // ARC-MAGIC-018: the spell missiles go the same way (a map change, a quick load, a replaced session).
        ClearSpellMissiles(why);
    }

    // The projectiles' draw commands, keyed by shot.
    private Dictionary<AreaObjectKey, AreaDrawCommand> _projectileBodies = [];

    /// <summary>
    /// ARC-COMBAT-016: each projectile drawn from its faced art (its frame advanced once per step) at its tile, moved by its pixel
    /// offset from the tile's centre along the line (no height: the original draws it on the line between the tiles' centres); an art
    /// that does not read is not drawn (said once by the extra art).
    /// </summary>
    private void SyncAreaProjectileBodies()
    {
        var bodies = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        if (_readyArea is { } area && _projectiles.Count > 0)
        {
            var frames = (AreaFrameOverlay)AreaFrames();
            foreach (var projectile in _projectiles)
            {
                if (projectile.Art is not { } faced || ExtraArt() is not { } art) continue;
                var aid = projectile.Frames > 1 ? (faced & ~(31U << 14)) | ((uint)(projectile.Flight.Steps % projectile.Frames) << 14) : faced;
                var load = art.Load(aid);
                if (load.Frame is not { } frame)
                {
                    if (_groundReported.Add($"projectile:{aid}")) GD.Print($"ARC-COMBAT-016 projectile-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
                    continue;
                }
                projectile.Frames = Math.Clamp(frame.FramesPerGroup, 1, 32);
                frames.Add(frame.Key, frame.Frame);
                _extraVisuals[frame.Visual.Key] = frame.Visual;
                var key = new AreaObjectKey("projectile", area.Snapshot.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0,
                    projectile.Shot.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), 0);
                var tile = projectile.Flight.Tile;
                var command = AreaScenePlan.Place(area.Plan.Chart, key, frame.Visual, tile.X, tile.Y, flat: false);
                var start = LineOfFireRules.Screen(projectile.Flight.Start);
                var here = LineOfFireRules.Screen(tile);
                var dx = checked((int)(start.X + projectile.Flight.X - here.X));
                var dy = checked((int)(start.Y + projectile.Flight.Y - here.Y));
                var at = command.Destination;
                var moved = command with { Destination = new Arcanum.Data.Terrain.TerrainRect(checked(at.X + dx), checked(at.Y + dy), at.Width, at.Height) };
                // ARC-UI-063 (PF11): a thrown non-weapon is drawn on its size arc, around its hotspot.
                bodies[key] = projectile.SizeArc ? AreaScenePlan.ScaledAboutHotspot(moved, frame.Visual, projectile.Scale) : moved;
            }
        }
        _projectileBodies = bodies;
        _canvas?.SetAreaMovingBodies(AreaMovingCommands());
    }

    private CellCoord HeroCellNow(AreaGridSession session)
    {
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        return new(checked((int)cell.X), checked((int)cell.Y));
    }

    /// <summary>Where a row stands now: a companion at its live cell, anything else at its map cell (NPCs do not move here); null when
    /// it is gone (destroyed, switched off, a dead NPC still lies where it fell).</summary>
    private CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row)
    {
        if (_areaCompanions is { } group && group.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion)
        {
            var (x, y) = group.WorldCell(companion.Speaker);
            return new(checked((int)x), checked((int)y));
        }
        if (row.Key == HeroRow.Key && _worldActor.Session is AreaGridSession heroSession) return HeroCellNow(heroSession);
        if (ObjectTargets()?.IsGone(owner, row.Key) == true) return null;
        if (row.Type is 15 or 16 && row.WorldX is not null && row.WorldY is not null) return NpcCell(row);
        return row.WorldX is { } wx && row.WorldY is { } wy ? new(checked((int)wx), checked((int)wy)) : null;
    }

    /// <summary>ARC-DEV-4515: the viewer as the host program of the projectile rules (<see cref="AreaProjectileFlights"/>): the shown session and map, its hosts and the effects a flight has on the screen.</summary>
    private sealed class ProjectileLive(TerrainViewerApp app) : IProjectileLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public int Map => app.CurrentAreaMap;
        public AreaProjectileHost Host() => app.ProjectileHost();
        public AreaProjectileHost? ProjectileHostOrNull => app._projectileHost;
        public AreaProjectileHost? ShownHost => app.ShownProjectileHost;
        public AreaInventoryMap? MapRows => app._inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == app.CurrentAreaMap);
        public IReadOnlyList<AreaObjectRecord> Rows => app._readyArea?.Snapshot.Objects ?? [];
        public AreaCombatHost? Combat => app._combatHost;
        public AreaAiHost? Ai => app.AreaAiHostNow();
        public AreaAiHost? AiBuilt => app._aiHost;
        public AreaObjectTargets? ObjectTargets => app.ObjectTargets();
        public bool Trapped(AreaObjectRecord row) => app.AreaTrapped(row);
        public bool IsCompanion(AreaObjectKey key) => app.IsAreaCompanion(key);
        public CellCoord? HeroCell => app._worldActor.Session is AreaGridSession session ? app.HeroCellNow(session) : null;

        public IEnumerable<AreaObjectRecord> CompanionsAt(CellCoord tile)
        {
            if (app._areaCompanions is not { } group) yield break;
            foreach (var companion in group.Companions)
            {
                var (x, y) = group.WorldCell(companion.Speaker);
                if (x == tile.X && y == tile.Y) yield return companion.Speaker.Row;
            }
        }

        public AreaLineOfFire? LineOfFire() => app.AttackMapActive ? app.AreaLineOfFireNow() : null;
        public CellCoord NpcCell(AreaObjectRecord row) => app.NpcCell(row);
        public bool CritterDead(GameSessionOwner owner, int map, AreaObjectRecord row) => app.AreaCritterDead(owner, map, row);
        public CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row) => app.LiveCell(owner, row);
        public SessionSpellCaster? Caster => app.SpellCasterNow();
        public AreaUseScriptHost? UseScripts => app._readyArea is { } area ? app.UseScriptHost(area.Snapshot) : null;
        public AreaScriptedUse EventRun(AreaUseScriptHost host, AreaScriptedUse ran) => app.EventRun(host, ran);
        public string ScriptCodeOfCast(string castId) => app.ScriptCodeOfCast(castId);
        public int WeaponFlightSteps(int? weaponPrototype) => app.WeaponFlightSteps(weaponPrototype);
        public uint? ItemArt(AreaObjectRecord itemRow) => Number(itemRow, CurrentArtSlot);
        public AreaPrototypeItems? PrototypeItems() => app.PrototypeItems();
        public string? Notice { set => app._attackNotice = value; }
        public void RefreshStatus() => app.RefreshAreaStatus();
        public void BodiesChanged() => app.SyncAreaProjectileBodies();

        public void GroundChanged()
        {
            app._groundStamp = null;
            app.SyncAreaInventory();
        }

        public void AfterItemEvents()
        {
            app.FlushSpellLog(null);
            app.RefreshAreaStatus();
        }

        public void Log(string line) => GD.Print(line);
        public void FlightPace(int stepsPerTick) => RecordForSelfTest(app.ProjectileStepsForSelfTest, stepsPerTick);
        public void RunThrownItemScript(AreaProjectile projectile, string item, CellCoord tile, int point, string? target) => app.RunThrownItemScript(projectile, item, tile, point, target);
        public void NpcObjectHit(string shooter, AreaObjectRecord row, AreaObjectAttackTarget? target, SessionObjectAttackResult result) => app.NpcObjectHit(shooter, row, target, result);
        public ProjectileCrossResult HeroStrike(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord struck) => app.HeroStrike(projectile, kind, struck);
        public void HeroReturned(AreaProjectile projectile, bool goalEnd) => app.HeroBoomerangReturned(projectile, goalEnd);
        public ProjectileCrossResult TrapShotEnd(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord? struck) => app.TrapShotEnd(projectile, kind, struck);

        public void WhileAiLent(Action respond)
        {
            var lent = app._aiLentForReturnSelfTest && !app._aiForSmoke;
            if (lent) app._aiForSmoke = true;
            try { respond(); }
            finally { if (lent) { app._aiForSmoke = false; app.RetireAiHost(); app._aiHostStamp = null; } }
        }
    }
}
