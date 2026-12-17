using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4515 (viewer rules slice S3b): the kit's projectiles. The rules are <see cref="AreaProjectileFlights"/> (Arcanum.World), the viewer's own; this world is their host program: the NPCs' arrows and thrown items launch
/// through them, the projectile host steps the flights in the frame step, and what a flight leaves for the screen (status line, drawn bodies, floaters) is not shown here. The hero's throws (<see cref="ThrowItem"/>) fly and strike
/// through them too (ARC-DEV-4552) and ask the shared hit, armour and taking-damage hooks and the guard witnesses (ARC-DEV-4751); the light (always full) is not hosted; the hero's attack goal is <c>QuestWorldHeroAttack.cs</c>.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaProjectileFlights? _flights;
    private AreaProjectileHost? _projectileHost;
    private IProjectileLive? _heroPorts;
    private (long Frame, AreaLineOfFire? Map)? _lineOfFire;

    /// <summary>The projectile rules over this world.</summary>
    public AreaProjectileFlights Flights => _flights ??= new(HeroPorts);

    /// <summary>ARC-DEV-4762: the projectile art a test lends the hero's ranged weapon (the windowed smoke lends the same to its lent bow); null: a shot lands at once.</summary>
    public int? LentMissileArt { get; set; }

    /// <summary>ARC-DEV-4762: what the session answered the last attack of the hero on a critter (the viewer's recorded attack).</summary>
    public SessionAttackResult? HeroAttackResult { get; private set; }

    /// <summary>ARC-DEV-4725: the kit's ports of the hero's own blows, for a test that asks the attack the viewer asks.</summary>
    public IProjectileLive HeroPorts => _heroPorts ??= new KitProjectileLive(this);

    /// <summary>The projectiles in flight now.</summary>
    public int ProjectilesInFlight => _projectileHost is { } host && ReferenceEquals(host.Session, Session) ? host.Projectiles.Count : 0;

    /// <summary>The projectile host of this world's session (built on first use).</summary>
    public AreaProjectileHost ProjectileHostNow()
    {
        if (_projectileHost is { } host && ReferenceEquals(host.Session, Session)) return host;
        _projectileHost?.LoseAll("the session changed");
        _projectileHost = new(Session, Flights);
        // As the viewer: a restored session's flights join the new host before their runs step.
        Flights.Adopt(_projectileHost);
        return _projectileHost;
    }

    public AreaObjectTargets? ObjectTargetsNow() => _portals is null ? null : _objectTargets ??= AreaObjectTargets.From(Area.Snapshot, _portals, Map);

    /// <summary>
    /// ARC-DEV-4774: a native trap's shot (script 30002) fired through the cast host as a trap would (the scenario asks <see cref="UseSpells"/> first): its missile is the viewer's own
    /// (<see cref="AreaProjectileFlights.LaunchTrapShot"/>), stepped by <see cref="Frames"/>.
    /// </summary>
    public SessionTrapVictim FireTrapShot(SessionTrapFiring firing)
    {
        var caster = SpellCaster;
        caster.LaunchTrapShot = Flights.LaunchTrapShot;
        return caster.ApplyTrapEffect(firing).Victims.Single();
    }

    /// <summary>The viewer's line-of-fire ask (<c>AiLineOfFire</c>): the map as the line reads it now, built once a frame.</summary>
    public AreaLineOfFire? LineOfFireNow()
    {
        if (_lineOfFire is { } cached && cached.Frame == FrameCount) return cached.Map;
        var map = AreaLineOfFireNow.Build(Hero.Session as AreaGridSession, Area.Snapshot.Objects, Session, PcOverlay.Pc(), _bodies?.Group, _ai, ObjectTargetsNow(), Combat, Area.Snapshot.RuntimeMap, _portals);
        _lineOfFire = (FrameCount, map);
        return map;
    }

    /// <summary>The AI scene with the viewer's projectile ports: an NPC's arrow or thrown item flies as a projectile, and a blocker of its line of fire takes the shot.</summary>
    private AreaAiScene WithProjectiles(AreaAiScene scene) => scene with
    {
        // As the viewer's settings: the auto attack of a returned boomerang's thrower (ARC-DEV-4774).
        HeroAutoAttack = () => AutoAttack,
        LineOfFire = LineOfFireNow,
        LaunchThrown = Flights.AiLaunchThrown,
        LaunchShot = Flights.AiLaunchShot,
        ObjectTarget = row => !IsCompanionRow(row.Key) ? ObjectTargetsNow()?.Target(Session, row.Key, row => Use.IsTrap(row) == true) : null,
        LaunchShotAtObject = Flights.AiLaunchShotAtObject,
        ObjectStruck = (shooter, row, target, result) =>
        {
            NpcObjectStrikes.Add((shooter, target?.Entity, result.Object is { } hit ? hit.Damage - hit.DamageBefore : null));
            Note(new("npc-object-struck", shooter, $"{target?.Entity ?? "wall"} {result.Disposition}"));
            // The viewer's NpcObjectHit → FinishObjectHit: the guards near the object see or hear the attack.
            if (target is not null) WitnessesOfObjectHit(_ai, target.Entity, row, result.Host, shooter);
        },
    };

    /// <summary>ARC-DEV-4733: every strike of an NPC on an object or a wall since the world opened: the shooter, the struck entity (null: a wall) and the damage the strike added.</summary>
    public List<(string Shooter, string? Struck, int? Damage)> NpcObjectStrikes { get; } = [];

    private bool IsCompanionRow(AreaObjectKey key) => _bodies?.Group?.Companions.Any(c => c.Speaker.Row.Key == key) == true;

    /// <summary>The kit's side of the projectile rules: the world's session, map and hosts; the effects on a screen are not shown.</summary>
    private sealed class KitProjectileLive(QuestWorld world) : IHeroStrikeLive
    {
        public GameSessionOwner? Session => world.Session;
        public int Map => world.MapNumber;
        public AreaProjectileHost Host() => world.ProjectileHostNow();
        public AreaProjectileHost? ProjectileHostOrNull => world._projectileHost;
        public AreaProjectileHost? ShownHost => world._projectileHost is { } host && ReferenceEquals(host.Session, world.Session) ? host : null;
        public AreaInventoryMap? MapRows => world.Inventory.Map(world.MapNumber);
        public IReadOnlyList<AreaObjectRecord> Rows => world.Area.Snapshot.Objects;
        public AreaCombatHost? Combat => world.Combat;
        public AreaAiHost? Ai => world._ai;
        public AreaAiHost? AiBuilt => world._ai;
        public AreaObjectTargets? ObjectTargets => world.ObjectTargetsNow();
        public bool Trapped(AreaObjectRecord row) => world.Use.IsTrap(row) == true;
        public bool IsCompanion(AreaObjectKey key) => world.IsCompanionRow(key);
        public CellCoord? HeroCell => world.HeroCell;

        public IEnumerable<AreaObjectRecord> CompanionsAt(CellCoord tile)
        {
            if (world._bodies?.Group is not { } group) yield break;
            foreach (var companion in group.Companions)
            {
                var (x, y) = group.WorldCell(companion.Speaker);
                if (x == tile.X && y == tile.Y) yield return companion.Speaker.Row;
            }
        }

        public AreaLineOfFire? LineOfFire() => world.LineOfFireNow();

        public CellCoord NpcCell(AreaObjectRecord row) => LiveCell(row) is var (x, y) ? new(checked((int)x), checked((int)y)) : default;

        // The viewer's LiveWorldCell: a companion at its live cell, an NPC the AI walked on its own cell, anything else at its map cell.
        private (long X, long Y) LiveCell(AreaObjectRecord row) =>
            world._bodies?.Group is { } group && group.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion ? group.WorldCell(companion.Speaker) :
            world._ai?.Scene.Npcs.FirstOrDefault(n => n.Row.Key == row.Key) is { } npc && world._ai.Movers.IsMoved(npc.Entity) && world._ai.Movers.Of(npc.Entity) is { } mover
                ? (mover.Cell.X, mover.Cell.Y) : (row.WorldX!.Value, row.WorldY!.Value);

        public bool CritterDead(GameSessionOwner owner, int map, AreaObjectRecord row) => AreaPcOverlay.CritterDead(world.Combat, owner, map, row.Key);

        public CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row)
        {
            if (world._bodies?.Group is { } group && group.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion)
            {
                var (x, y) = group.WorldCell(companion.Speaker);
                return new(checked((int)x), checked((int)y));
            }
            if (row.Key == AreaProjectileFlights.HeroRow.Key) return world.HeroCell;
            if (world.ObjectTargetsNow()?.IsGone(owner, row.Key) == true) return null;
            if (row.Type is 15 or 16 && row.WorldX is not null && row.WorldY is not null) return NpcCell(row);
            return row.WorldX is { } wx && row.WorldY is { } wy ? new(checked((int)wx), checked((int)wy)) : null;
        }

        // Without the spells of a scenario there is no cast host: a shot's end item event fires nothing and a trap fires no shot.
        public SessionSpellCaster? Caster => world._spellsAsked ? world.SpellCaster : null;
        public AreaSpellCastMap? CastMap => world._spellsAsked ? world.SpellCastMap : null;
        public AreaUseScriptHost? UseScripts => world.Use;
        public AreaScriptedUse EventRun(AreaUseScriptHost host, AreaScriptedUse ran) => ran; // no awards, printed lines or creations in the kit
        public string ScriptCodeOfCast(string castId) => castId;
        public int WeaponFlightSteps(int? weaponPrototype) => AreaProjectileFlights.FlightSteps(weaponPrototype, world._spellData?.WeaponEyeCandy);
        public uint? ItemArt(AreaObjectRecord itemRow) => itemRow.EffectiveFields.FirstOrDefault(f => f.Slot == 0 && f.Presence == AreaPresence.Value)?.Number is { } art ? unchecked((uint)art) : null;
        public AreaPrototypeItems? PrototypeItems() => null;
        public string? Notice { set { } }
        public void RefreshStatus() { }
        public void BodiesChanged() { }
        public void GroundChanged() { }
        public void AfterItemEvents() { }
        public void Log(string line) => world.Note(new("projectile", "-", line));
        public void FlightPace(int stepsPerTick) => world.FlightPaces.Add(stepsPerTick);
        public void RunThrownItemScript(AreaProjectile projectile, string item, CellCoord tile, int point, string? target) => world.RunThrownScript(projectile, item, tile, point, target);
        public void NpcObjectHit(string shooter, AreaObjectRecord row, AreaObjectAttackTarget? target, SessionObjectAttackResult result)
        {
            world.Note(new("npc-object-struck", shooter, $"{target?.Entity ?? "wall"} {result.Disposition}"));
            if (target is not null) world.WitnessesOfObjectHit(world._ai, target.Entity, row, result.Host, shooter);
        }
        public AreaInventoryHost? Inventory => world.Inventory;
        public IReadOnlyList<SessionGridMoveItem?>? KitGridMove => world._premade?.KitGridMove;
        public IReadOnlyList<SessionWearableItem?>? KitWear => world._premade?.KitWear;
        public IReadOnlyList<SessionWearItem?>? KitDurability => world._premade?.KitDurability;
        public bool TakingDamageGoesOn(string victim, string? attacker) => world.ScriptHooks.TakingDamageGoesOn(victim, attacker);
        public Action<SessionHitScriptEvent>? HeroHitScripts(string victim) => hit => world.ScriptHooks.HitScripts(SessionSpellCaster.Hero, hit.SelfHit ? SessionSpellCaster.Hero : victim, hit);
        public Action<SessionArmourCriticalEvent>? HeroArmourScripts(string victim) => armour => world.ScriptHooks.ArmourScripts(SessionSpellCaster.Hero, victim, armour);
        public int CellLight(long worldX, long worldY) => AttackRules.MaxLightLevel;
        public AreaDropMap? DropMap() => world.DropMap();
        public ISessionItemTriggers? ItemTriggers() => world._spellsAsked ? world.SpellCaster.ItemTriggers : null;
        public AreaLineOfFire? HeroLineOfFire() => world.LineOfFireNow();

        public AreaCombatTarget? TargetOf(AreaObjectKey key) => world.Combat?.Target(world.Session, key)
            ?? (world._bodies?.Group?.Companions.FirstOrDefault(c => c.Key == key) is { } visitor ? world.Combat?.Target(world.Session, visitor.Entity) : null);

        public void CritterHit(AreaCombatTarget target, SessionAttackResult result, bool aimed, bool selfHitReachesTaunt, string? thrownItem)
        {
            if (AreaAiHost.VictimReached(result)) world._ai?.Struck(target.Entity);
            world.Note(new("hero-hit", target.Entity, $"{result.Disposition} {result.Resolution?.Outcome} {result.Life?.HitPointDamage}"));
        }

        public void ObjectHit(AreaObjectAttackTarget target, SessionObjectAttackResult result)
        {
            world.Note(new("hero-object-hit", target.Entity, $"{result.Disposition} {result.Object?.Damage}"));
            world.WitnessesOfObjectHit(world._ai, target.Entity, target.Row, result.Host, AiSchedulerRules.Pc);
        }
        public void WallHit(AreaObjectRecord wall, SessionObjectAttackResult result) => world.Note(new("hero-object-hit", $"wall:{wall.Key.SourceIndex}", $"{result.Disposition}"));
        public void LocationThrowTurned(SessionAttackResult result) => world.Note(new("hero-hit", SessionSpellCaster.Hero, $"{result.Disposition} {result.Life?.HitPointDamage}"));
        public void InterruptForRound() { }
        public void HeroAttacksBack(AreaCombatTarget? critter, AreaObjectAttackTarget? thing) => world.AttackBack(critter, thing);

        // ---- IHeroStrikeLive (ARC-DEV-4761): the kit has missile art only where a test lends it, no weapon effect entries and no break steps of a struck object ----
        public AreaProjectileFlights Flights => world.Flights;
        public (int Art, int Range)? ShotFlight(SessionHeroAttack? hero) =>
            AreaHeroBlows.RangedPath(hero) && world.LentMissileArt is { } art ? (art, AreaHeroBlows.Reach(hero)) : null;
        public SessionThrow? HeroThrow(AreaHeroAttackGoal goal) => world.DefaultThrowWeight is { } weight ? new(weight) { Target = goal.Tile } : null;
        public Arcanum.Simulation.Ai.Loudness WeaponNoise(GameSessionOwner owner) => Arcanum.Simulation.Ai.Loudness.Normal;
        public int? WeaponPrototype(GameSessionOwner owner, string? thrownItem) => null;
        public void BeforeCritterStrike(GameSessionOwner owner) { }
        public void Swung(AreaHeroAttackGoal goal, int? weaponPrototype) { }
        public void ObjectStruck(AreaHeroAttackGoal goal, AreaObjectAttackTarget target, SessionObjectAttackResult result, bool ranged) => ObjectHit(target, result);
        public void WallRewield(AreaObjectRecord wall, SessionObjectAttackResult result) { }
        public void WallStruck(AreaObjectRecord wall, SessionObjectAttackResult result, bool byLine) => WallHit(wall, result);
        public void ShotPending(SessionAttackResult? critter) { if (critter is not null) world.HeroAttackResult = critter; }
        public void CritterStruck(AreaHeroAttackGoal struck, SessionAttackResult result, bool selfHitReachesTaunt)
        {
            world.HeroAttackResult = result;
            CritterHit(struck.Target!, result, true, selfHitReachesTaunt, null);
        }
        public void LineStruck(string entity) => world.Note(new("hero-line-struck", entity));
    }
}
