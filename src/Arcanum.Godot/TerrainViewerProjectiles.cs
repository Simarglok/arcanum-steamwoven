using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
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
    private protected AreaProjectileFlights Flights => _flights ??= new(HeroAttackPorts);
    private ProjectileLive? _projectileLive;
    private ProjectileLive HeroAttackPorts => _projectileLive ??= new ProjectileLive(this);
    private void Ended(AreaProjectile projectile, ProjectileStrikeKind kind, string? struck, string detail) => Flights.Ended(projectile, kind, struck, detail);
    private void EndOnTile(AreaProjectile projectile, int? scriptPoint = null, string? scriptTarget = null, bool afterStrike = false) => Flights.EndOnTile(projectile, scriptPoint, scriptTarget, afterStrike);
    private protected bool AiLaunchShot(string shooter, string target, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchShot(shooter, target, shot, from, destination);
    private bool AiLaunchShotAtObject(string shooter, AreaObjectRecord blocker, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchShotAtObject(shooter, blocker, shot, from, destination);
    private bool AiLaunchThrown(string thrower, SessionShot shot, CellCoord from, CellCoord destination) => Flights.AiLaunchThrown(thrower, shot, from, destination);
    private bool RunWeaponPoints(IReadOnlyList<int> points, Arcanum.Scripting.Scr.ScrObjectRef weapon, Arcanum.Scripting.Scr.ScrObjectRef attacker, Arcanum.Scripting.Scr.ScrObjectRef? target, string label) => Flights.RunWeaponPoints(points, weapon, attacker, target, label);

    // The smoke's lent projectile art (with its lent bow, ARC-COMBAT-016); null in play.
    private protected int? _lentMissileArtForSelfTest;
    // The smoke's lent throw weight (with its lent throwing dagger, ARC-COMBAT-017); null in play.
    private protected int? _lentThrowWeightForSelfTest;

    /// <summary>The projectiles in flight now (the shown session's host, in the order they left); none without one (ARC-DEV-240: a host of a replaced session shows none).</summary>
    private protected IReadOnlyList<AreaProjectile> _projectiles => ShownProjectileHost?.Projectiles ?? [];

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
            var critter = resolved && launch.Critter && _combatHost?.Target(owner, target!.Key) is { Build.Combat: not null } npc ? new HeroShotCritter(npc, null) : null;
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

    // The row of the shown map an entity the save kept names (AreaProjectileFlights.RowEntity's inverse), or null.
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
    private SessionThrow? HeroThrow(AreaHeroAttackGoal goal) =>
        // ARC-COMBAT-018: the throw's target location is the goal target's tile, from which a missed throw scatters (TW1, RH2).
        HeroDefaultThrowWeight() is { } w ? new(w) { Target = goal.Tile } : null;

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
    private protected bool _aiLentForReturnSelfTest;

    // The attacker as the rules compare it (the hero has no map row; nothing on a tile is this object) and the stand-in shooter of a trap's shot (ARC-DEV-4515: both moved to the projectile rules).
    private static AreaObjectRecord HeroRow => AreaProjectileFlights.HeroRow;
    private static AreaObjectRecord TrapShooterStandIn => AreaProjectileFlights.TrapShooterStandIn;

    /// <summary>
    /// ARC-COMBAT-1140: what follows an NPC's shot that struck an object or a wall (the AI host's <see cref="AreaAiScene.ObjectStruck"/>, or the arrow's landing): the floaters over the object, the status line, the trap and BUST script
    /// of a break (no triggerer or breaker: the shooter is an NPC, not modelled), the redraw and the inventory a spill changed. <paramref name="target"/> is null for a wall.
    /// </summary>
    private void NpcObjectHit(string shooter, AreaObjectRecord row, AreaObjectAttackTarget? target, SessionObjectAttackResult result)
    {
        if (target is not null) FinishObjectHit(target, result, ranged: true, byHero: false, attacker: shooter);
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
    private protected void ClearAreaProjectiles(string why)
    {
        _projectileHost?.LoseAll(why);
        _knockbackHost?.LoseAll(why);
        _projectileBodies = [];
        // ARC-MAGIC-018: the spell missiles go the same way (a map change, a quick load, a replaced session).
        ClearSpellMissiles(why);
    }

    // The projectiles' draw commands, keyed by shot.
    private protected Dictionary<AreaObjectKey, AreaDrawCommand> _projectileBodies = [];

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

    private protected CellCoord HeroCellNow(AreaGridSession session)
    {
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        return new(checked((int)cell.X), checked((int)cell.Y));
    }

    /// <summary>Where a row stands now: a companion at its live cell, anything else at its map cell (NPCs do not move here); null when
    /// it is gone (destroyed, switched off, a dead NPC still lies where it fell).</summary>
    private protected CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row)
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
    private sealed class ProjectileLive(TerrainViewerApp app) : IHeroStrikeLive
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
        public AreaInventoryHost? Inventory => app._inventoryHost;
        public IReadOnlyList<SessionGridMoveItem?>? KitGridMove => app._areaKitGridMove;
        public IReadOnlyList<SessionWearableItem?>? KitWear => app._areaKitWear;
        public IReadOnlyList<SessionWearItem?>? KitDurability => app._areaKitDurability;
        public bool TakingDamageGoesOn(string victim, string? attacker) => app.TakingDamageGoesOn(victim, attacker);
        public Action<SessionHitScriptEvent>? HeroHitScripts(string victim) => app.HeroHitScripts(victim);
        public Action<SessionArmourCriticalEvent>? HeroArmourScripts(string victim) => app.HeroArmourScripts(victim);
        public int CellLight(long worldX, long worldY) => app.AreaCellLightLevel(worldX, worldY);
        public AreaDropMap? DropMap() => app.AreaDropMapNow();
        public ISessionItemTriggers? ItemTriggers() => app.ItemTriggersNow();
        public AreaLineOfFire? HeroLineOfFire() => app.AreaLineOfFireNow();
        public AreaCombatTarget? TargetOf(AreaObjectKey key) => app.AreaTargetOf(key);
        public void CritterHit(AreaCombatTarget target, SessionAttackResult result, bool aimed, bool selfHitReachesTaunt, string? thrownItem) =>
            app.FinishCritterHit(new(target, target.Build.Combat!, null), result, aimed, selfHitReachesTaunt, thrownItem);
        public void ObjectHit(AreaObjectAttackTarget target, SessionObjectAttackResult result) => app.FinishObjectHit(target, result, true);
        public void WallHit(AreaObjectRecord wall, SessionObjectAttackResult result)
        {
            app._attackNotice = "the shot struck a wall: " + AreaObjectTargets.Describe(result);
            app.FloatObjectAttack(result, $"wall:{wall.Key.SourceIndex}", null);
        }
        public void LocationThrowTurned(SessionAttackResult result) => app.FinishLocationThrow(app._areaSession!, result);
        public void InterruptForRound() => app.InterruptForRound();
        public void HeroAttacksBack(AreaCombatTarget? critter, AreaObjectAttackTarget? thing) =>
            app.HeroStartsAttackBack(critter is { Build.Combat: { } combat } ? new(critter, combat, null) : new(thing!, null));
        public ProjectileCrossResult TrapShotEnd(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord? struck) => app.TrapShotEnd(projectile, kind, struck);

        // ---- IHeroStrikeLive: the hero's melee and wall blows (ARC-DEV-4761) ----
        public AreaProjectileFlights Flights => app.Flights;
        public (int Art, int Range)? ShotFlight(SessionHeroAttack? hero) => app.ShotFlight(hero);
        public SessionThrow? HeroThrow(AreaHeroAttackGoal goal) => app.HeroThrow(goal);
        public Arcanum.Simulation.Ai.Loudness WeaponNoise(GameSessionOwner owner) => app.HeroWeaponNoise(owner);
        public int? WeaponPrototype(GameSessionOwner owner, string? thrownItem) => app.HeroWeaponPrototype(owner, thrownItem);
        public void BeforeCritterStrike(GameSessionOwner owner)
        {
            // ARC-TECHNOLOGY-3869 smoke seam: a smoke whose shot must hit sets the session's random stream at the action frame, as the held throw's (the stream's draws before it are not the smoke's to count).
            if (app._heroAttackSeedForSelfTest is { } seed) { owner.RestoreRandom(new SessionRandomState(seed, 0)); app._heroAttackSeedForSelfTest = null; }
        }
        public void Swung(AreaHeroAttackGoal goal, int? weaponPrototype) => app.HeroWeaponEffect(WeaponHitEffectRules.Swing, goal.Octant, weaponPrototype);
        public void ObjectStruck(AreaHeroAttackGoal goal, AreaObjectAttackTarget target, SessionObjectAttackResult result, bool ranged) => app.FinishObjectHit(target, result, ranged);
        public void WallRewield(AreaObjectRecord wall, SessionObjectAttackResult result)
        {
            app.HeroWeaponWornOut(result.Wear, wall, false);
            app.HeroOutOfAmmunition(result.Resolution?.Refusal, wall, false);
        }
        public void WallStruck(AreaObjectRecord wall, SessionObjectAttackResult result, bool byLine) => app.FinishWallHit(wall, result, byLine);
        public void ShotPending(SessionAttackResult? critter)
        {
            if (critter is not null) app._lastCritterAttackForSelfTest = critter;
            app.SyncAreaInventory();
            app.RefreshAreaStatus();
        }
        public void CritterStruck(AreaHeroAttackGoal struck, SessionAttackResult result, bool selfHitReachesTaunt) => app.FinishCritterHit(struck, result, selfHitReachesTaunt: selfHitReachesTaunt);
        public void LineStruck(string entity) => app._lineOfFireStruck = entity;

        public void WhileAiLent(Action respond)
        {
            var lent = app._aiLentForReturnSelfTest && !app._aiForSmoke;
            if (lent) app._aiForSmoke = true;
            try { respond(); }
            finally { if (lent) { app._aiForSmoke = false; app.RetireAiHost(); app._aiHostStamp = null; } }
        }
    }
}
