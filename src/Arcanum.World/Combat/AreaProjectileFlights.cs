using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4515 (viewer rules slice S3b): what the projectile rules ask of the host program (the viewer or the quest kit): the shown session and map, the map's rows, the combat, AI, object-target and spell
/// hosts, the hero's cell, and the effects of a flight the host shows (the status line, the drawn bodies, the ground, the log). It decides nothing: every decision is <see cref="AreaProjectileFlights"/>'s;
/// the hero's own attacks ask through <see cref="IHeroAttackLive"/> too (ARC-DEV-4552).
/// </summary>
public interface IProjectileLive : IHeroAttackLive
{
    /// <summary>The shown session; null when there is none.</summary>
    GameSessionOwner? Session { get; }
    /// <summary>The shown map's runtime number.</summary>
    int Map { get; }
    /// <summary>The projectile host of the shown session (built on first use; a replaced session's host gives its projectiles up first).</summary>
    AreaProjectileHost Host();
    /// <summary>The projectile host as it stands, even when it still belongs to a replaced session; null when none was built.</summary>
    AreaProjectileHost? ProjectileHostOrNull { get; }
    /// <summary>The projectile host as far as it belongs to the shown session; null otherwise.</summary>
    AreaProjectileHost? ShownHost { get; }
    /// <summary>The shown map's inventory map (its rows by entity); null while the inventory host is not built.</summary>
    AreaInventoryMap? MapRows { get; }
    /// <summary>ARC-WORLD-5810: an item's own row wherever its map is (<see cref="AreaInventoryHost.KnownRow"/>: an NPC of the shown map throws an item that came from another map); null for an item with none.</summary>
    AreaObjectRecord? ItemRow(string item);
    /// <summary>The shown map's objects, in row order.</summary>
    IReadOnlyList<AreaObjectRecord> Rows { get; }
    AreaCombatHost? Combat { get; }
    /// <summary>The AI host of the shown map, built when asked.</summary>
    AreaAiHost? Ai { get; }
    /// <summary>The AI host as it stands (not built by the ask); null when none.</summary>
    AreaAiHost? AiBuilt { get; }
    AreaObjectTargets? ObjectTargets { get; }
    bool Trapped(AreaObjectRecord row);
    bool IsCompanion(AreaObjectKey key);
    /// <summary>The cell the hero stands on (world cell); null without a hero actor.</summary>
    CellCoord? HeroCell { get; }
    /// <summary>The companions' live cells and rows: the rows standing on <paramref name="tile"/>.</summary>
    IEnumerable<AreaObjectRecord> CompanionsAt(CellCoord tile);
    /// <summary>The line-of-fire map of the shown map; null when no attack map is active.</summary>
    AreaLineOfFire? LineOfFire();
    /// <summary>Where an NPC row stands now (the cell the AI walked it to).</summary>
    CellCoord NpcCell(AreaObjectRecord row);
    bool CritterDead(GameSessionOwner owner, int map, AreaObjectRecord row);
    /// <summary>Where a row stands now; null when it is gone.</summary>
    CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row);
    SessionSpellCaster? Caster { get; }
    AreaUseScriptHost? UseScripts { get; }
    AreaScriptedUse EventRun(AreaUseScriptHost host, AreaScriptedUse ran);
    string ScriptCodeOfCast(string castId);
    int WeaponFlightSteps(int? weaponPrototype);
    /// <summary>The current art of an item row (field 0); null when it holds none.</summary>
    uint? ItemArt(AreaObjectRecord itemRow);
    AreaPrototypeItems? PrototypeItems();
    // ---- effects ----
    /// <summary>The status line's notice of the flight's end.</summary>
    string? Notice { set; }
    void RefreshStatus();
    /// <summary>The projectiles changed: the drawn bodies are built again.</summary>
    void BodiesChanged();
    /// <summary>A thrown item landed: the ground is drawn again.</summary>
    void GroundChanged();
    /// <summary>The item event of a shot's end ran through the cast host: its spell log is flushed and the status refreshed.</summary>
    void AfterItemEvents();
    void Log(string line);
    /// <summary>ARC-DEV-4774: the cast map of the shown map (the cast host's): the rows a trap's shot names by its cast ids; null without a cast host.</summary>
    AreaSpellCastMap? CastMap { get; }
    /// <summary>A flight launched with this many steps a tick (the smoke records it).</summary>
    void FlightPace(int stepsPerTick);
    /// <summary>The thrown item's script at its landing (the hero's throw's host).</summary>
    void RunThrownItemScript(AreaProjectile projectile, string item, CellCoord tile, int point, string? target);
    /// <summary>What follows an NPC's shot that struck an object or a wall (floaters, status line, the object's trap and BUST script, redraws).</summary>
    void NpcObjectHit(string shooter, AreaObjectRecord row, AreaObjectAttackTarget? target, SessionObjectAttackResult result, AreaStrikeWeapon? weapon);
}

/// <summary>
/// ARC-DEV-4515 (viewer rules slice S3b, from the viewer's projectile host): the rules of a projectile in flight on the shown map: the launches of an NPC's arrow, bullet or thrown item, the tile left (0x4B2870),
/// the strike of an NPC's shot, the ends of a flight with the thrown item's landing and the weapon's scripts, the boomerang's turn and its return, and the item event of a shot's end. The viewer and the quest
/// kit call the same decisions through <see cref="IProjectileLive"/>.
/// </summary>
public sealed partial class AreaProjectileFlights(IProjectileLive live) : IAreaProjectileViewer
{
    /// <summary>The attacker as the rules compare it (the hero has no map row; nothing on a tile is this object).</summary>
    public static readonly AreaObjectRecord HeroRow = new(new("hero", 0, AreaSourceKind.Mobile, null, 0, 0, "hero", 0), 0, 15, 0, "", "", "", "",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    /// <summary>ARC-TECHNOLOGY-1635: the attacker of a trap's shot whose shooter object has no row of the shown map (a wall of the data, or a shot restored from a save): a row of no tile and no critter.</summary>
    public static readonly AreaObjectRecord TrapShooterStandIn = HeroRow with { Key = new("trap-shooter", 0, AreaSourceKind.Mobile, null, 0, 0, "trap-shooter", 0), Type = 1 };

    // What the flights did so far, for the smoke and the headless tests.
    public readonly List<(SessionShot Shot, ProjectileStrikeKind Strike, string? Struck)> Ends = [];
    public readonly List<(string Item, CellCoord Tile, GameSessionDisposition Disposition)> ThrownLandings = [];
    public readonly List<(SessionShot Shot, CellCoord From, CellCoord To)> BoomerangTurns = [];
    public readonly List<(long Shot, string Thrower, string? Target, bool Attacks)> NpcBoomerangBacks = [];
    public readonly List<(SessionShot Shot, string Item, CellCoord Tile, IReadOnlyList<int> Spells, int Started)> ShotEndItemEvents = [];
    public readonly List<(SessionShot Shot, bool Destination, string Attacker, string Weapon, string? Target, bool Thrown, IReadOnlyList<int> Points)> ShotEndScripts = [];
    public readonly List<(long Shot, bool Hit, string Shooter)> NpcShotLaunches = [];
    public readonly List<(long Shot, string Struck, GameSessionDisposition Disposition, int? Damage)> NpcShotStrikes = [];
    public readonly List<(long Shot, string Item, bool Hit, string Thrower, CellCoord From, CellCoord To, bool InFlight, CellCoord? Lying)> NpcThrowLaunches = [];
    /// <summary>The shots whose flight goal ended before its first tick (a throw at the thrower's own tile, a refused line): the goal's own end fires no item event (GT53).</summary>
    public int Unlaunched;

    private long? _npcShotLaunching;
    private Action? _missScriptAfterStrike;

    /// <summary>
    /// ARC-MAGIC-5631, ARC-COMBAT-5823 (ledger PF1, PF2): the row of a flight's shooter, thrower or target by its session entity: the shown map's own, else that of a critter standing here which the shown map does not list
    /// (a companion carried from another map, a critter the session created and has not destroyed; <see cref="IAreaKnownObjects"/>); null for any other entity.
    /// </summary>
    public AreaObjectRecord? CritterRow(GameSessionOwner owner, string entity)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(entity);
        if (live.MapRows is { } map && map.TryGetRow(entity, out var row)) return row;
        return live.Combat?.Known(owner, live.Map) is { } known && known.StandsHere(entity) ? known.Critter(entity) : null;
    }

    /// <summary>Where a companion the shown map does not list (carried here from another map or window) lies when the group no longer holds it (it died, so the group was built again without it): the cell
    /// the session recorded, since its row has its home's; null for any other row. A living one of another window is the AI host's, whose mover knows its cell.</summary>
    private static CellCoord? CarriedBodyCell(IProjectileLive live, GameSessionOwner owner, AreaObjectRecord row)
    {
        if (row.Type is not (15 or 16) || row.Key == HeroRow.Key || row.Key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source || live.IsCompanion(row.Key)) return null;
        var entity = AreaConversationState.EntityId(row);
        return row.Key.RuntimeMap != live.Map || owner.QueryNpcKilled(entity) ? live.Combat?.Known(owner, live.Map).Place(entity)?.Cell : null;
    }

    public bool AiLaunchShot(string shooter, string target, SessionShot shot, CellCoord from, CellCoord destination)
    {
        if (live.Session is not { } owner || (target == Arcanum.Simulation.Ai.AiSchedulerRules.Pc ? HeroRow : CritterRow(owner, target)) is not { } targetRow) return false;
        return AiFlyShot(shooter, target, targetRow, null, shot, from, destination);
    }

    /// <summary>
    /// ARC-COMBAT-1140 (RA4, PF2): the flight of an NPC's arrow on the door, window, container, scenery, trap or wall that stopped its line of fire (<see cref="AreaAiScene.LaunchShotAtObject"/>): as
    /// <see cref="AiLaunchShot"/>, with the blocker as the shot's target (the shot was decided a hit on it) and the aimed target's tile as the destination; it strikes the blocker where it crosses its tile.
    /// </summary>
    public bool AiLaunchShotAtObject(string shooter, AreaObjectRecord blocker, SessionShot shot, CellCoord from, CellCoord destination) =>
        AiFlyShot(shooter, blocker.Type == 0 ? $"wall:{blocker.Key.SourceIndex}" : live.ObjectTargets?.EntityOfKey(blocker.Key) ?? live.AiBuilt?.LaunchingObject?.Entity ?? $"{blocker.Key.Kind}:{blocker.Key.SourceIndex}", blocker,
            blocker.Type == 0 || live.Session is not { } owner ? null : live.ObjectTargets?.Target(owner, blocker.Key, live.Trapped) ?? live.AiBuilt?.LaunchingObject, shot, from, destination);

    /// <summary>ARC-RENDER-2035: the prototype number of the weapon an NPC wields now (its weapon-slot item), null for none; the fallback when the AI host names none (a launch outside its attack); its attack hands the weapon read before the strike (<see cref="AreaAiHost.LaunchingWeapon"/>).</summary>
    private int? NpcWieldedWeaponPrototype(GameSessionOwner owner, string npc) =>
        live.Combat?.Worn(owner, npc)?.FirstOrDefault(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && item.Entity is not null) is { Entity: not null } weapon
            ? weapon.Fields.Object.Prototype : null;

    private bool AiFlyShot(string shooter, string target, AreaObjectRecord targetRow, AreaObjectAttackTarget? obj, SessionShot shot, CellCoord from, CellCoord destination)
    {
        if (live.Session is not { } owner || CritterRow(owner, shooter) is not { } shooterRow
            || owner.QueryNpcShot(shot) is not { } facts) return false;
        // ARC-COMBAT-2979: a critical miss's shot has the shooter's own tile as its destination.
        if (owner.QueryShotTurnedBack(shot)) destination = from;
        var art = live.Combat?.WornItems(owner, shooter)?.GetValueOrDefault(Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.MissileArt;
        var direction = ProjectileRules.Direction(from, destination);
        var faced = art is { } raw ? ProjectileRules.FacedArt(raw, direction) : null;
        var atObject = targetRow.Type != 15 && targetRow.Type != 16;
        var projectile = new AreaProjectile
        {
            Shot = shot, Owner = owner, Map = live.Map, Target = targetRow, TargetSeen = live.LiveCell(owner, targetRow), Object = obj, Shooter = shooterRow, Destination = destination, Art = faced,
            // ARC-COMBAT-3848: an NPC's boomerang turns back at its first end, as the hero's.
            Flight = new(from, from, [(0, 0)], 1, from, 0, 0, 0), State = new(facts.Hit, false, facts.Range), Returns = owner.QueryShotReturns(shot),
            // ARC-RENDER-2035 (PF4): the shot's pace is the launcher's projectile-speed entry of the weapon list.
            StepsPerTick = live.WeaponFlightSteps(live.AiBuilt?.LaunchingWeapon is { } launching && launching.Shooter == shooter ? launching.Weapon : NpcWieldedWeaponPrototype(owner, shooter)),
            Launched = new(atObject && obj is null ? null : target, false, obj is not null, shooter, null),
        };
        _npcShotLaunching = shot.Id;
        bool launched;
        try { launched = live.Host().Launch(projectile, from, target == Arcanum.Simulation.Ai.AiSchedulerRules.Pc || atObject && obj is null ? null : target); }
        finally { _npcShotLaunching = null; }
        if (!launched)
        {
            live.Log($"ARC-DEV-282 npc-shot-not-launched shot={shot.Id} shooter={shooter}");
            return false;
        }
        NpcShotLaunches.Add((shot.Id, facts.Hit, shooter));
        live.Log($"ARC-DEV-282 npc-shot-launch shot={shot.Id} entity={projectile.Entity} shooter={shooter} target={target} hit={facts.Hit} range={facts.Range} from={from.X},{from.Y}"
            + $" to={destination.X},{destination.Y} direction={direction} art={(faced is { } a ? $"0x{a:X8}" : "none")}" + (projectile.Returns ? " boomerang" : ""));
        live.FlightPace(projectile.StepsPerTick);
        live.BodiesChanged();
        return true;
    }

    /// <summary>
    /// ARC-DEV-258 (MIG13 S14n, GT63): the flight of a generic item (a grenade) an NPC threw: from the thrower's tile to the throw's location, free from the start (no target, a stray strike
    /// on a critter on the way ends it there), drawn on the size arc of a thrown item that is no weapon, with the item's own art; it lands where it ends and the item's event (its spell) goes off there.
    /// ARC-COMBAT-1717 (PF1, PF6, PF7, PF10, TW3): a thrown weapon whose check the session decided at the throw (<see cref="GameSessionOwner.QueryNpcShot"/>) flies as the NPC's arrow does: to the struck critter's
    /// tile when it hit (the AI host strikes where the flight meets it, <see cref="AreaAiHost.LandShot"/>), free to the scatter tile when it missed (a stray critter or object on the way takes a forced hit), drawn with the
    /// item's own art unfaced, not on the size arc (the parent item is a weapon); the item lands where it ends and its event goes off there. False when the thrower has no row (<see cref="CritterRow"/>), the item has no row and
    /// is no item the session made or laid down for the flight (ARC-DEV-315, ARC-MAGIC-5723: its art is its prototype's), the struck critter has none, or the flight did not launch (the AI host then lands the item at once, a decided hit striking first).
    /// </summary>
    /// <param name="thing">The row of the object or wall that stops the line of fire, which the throw was decided to hit; it is struck where the flight leaves its tile (<see cref="AreaAiHost.LandShotOnObject"/>).</param>
    public bool AiLaunchThrown(string thrower, SessionShot shot, CellCoord from, CellCoord destination, AreaObjectRecord? thing = null)
    {
        if (live.Session is not { } owner || live.MapRows is null || CritterRow(owner, thrower) is not { } row
            || owner.QueryThrownShot(shot) is not { } thrown) return false;
        // ARC-COMBAT-2979: a critical miss's throw comes down on the thrower's own tile.
        if (owner.QueryShotTurnedBack(shot)) destination = from;
        var direction = ProjectileRules.Direction(from, destination);
        // ARC-DEV-315, ARC-MAGIC-5723: an item with no row (made, of the kit) is a copy of its prototype, so its art is the prototype's current art.
        uint? art = live.ItemRow(thrown.Item) is { } itemRow ? live.ItemArt(itemRow)
            : AreaMadeItems.ThrownKind(owner, thrown.Item, thrower) is { } copied ? live.PrototypeItems()?.Item(copied.Prototype)?.Art : null;
        // ARC-SCRIPT-1779: the item's own art is the ground art a script's change art number wrote, if any.
        art = owner.QueryObjectArt(new SessionMapId(live.Map), thrown.Item) ?? art;
        // ARC-COMBAT-1717: a thrown weapon carries the check decided at the throw; the hit's target is the struck critter (the hero, or an NPC of the shown map).
        var decided = owner.QueryNpcShot(shot);
        // ARC-COMBAT-2693: a grenade's flight carries its check too (a stray strike), but its parent item is no weapon: it keeps the size arc and its own art.
        var generic = decided is { Generic: true };
        var weapon = decided is not null;
        // An unchecked flight of a weapon (a throw at a location) is no size arc either: its parent item is a weapon (PF11).
        var isWeapon = weapon && !generic || live.ItemRow(thrown.Item) is { Type: 5 };
        var hit = decided is { Hit: true };
        // ARC-COMBAT-2523 (TW11): a thrown weapon decided a hit at a location names no struck critter: it flies to the location and strikes nothing (the targetless hit shot, ProjectileRules.Cross).
        var aimedId = hit && decided!.Value.Target != SessionNpcShotFacts.LocationTarget
            ? decided.Value.Target == SessionNpcShotFacts.HeroTarget ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : decided.Value.Target : null;
        var targetless = !hit || aimedId is null;
        var aimed = row;
        if (aimedId is null) thing = null;
        if (thing is not null) aimed = thing;
        else if (aimedId is not null && aimedId != Arcanum.Simulation.Ai.AiSchedulerRules.Pc)
        {
            if (CritterRow(owner, aimedId) is not { } aimedRow) return false;
            aimed = aimedRow;
        }
        if (aimedId == Arcanum.Simulation.Ai.AiSchedulerRules.Pc) aimed = HeroRow;
        // PF14: the weapon's projectile art is a scenery art faced in the flight's direction (the hero's thrown dagger flies so); without one the item's own art flies as it lies.
        if (weapon && !generic && decided!.Value.ThrownArt is { } missile) art = ProjectileRules.FacedArt(missile, direction) ?? art;
        var projectile = new AreaProjectile
        {
            Shot = shot, Owner = owner, Map = live.Map, Target = aimed, TargetSeen = live.LiveCell(owner, aimed), Thrower = row, Shooter = weapon ? row : null, Destination = destination, Art = art,
            Flight = new(from, from, [(0, 0)], 1, from, 0, 0, 0), State = new(hit, targetless, thrown.Range), Thrown = thrown, Targetless = targetless, SizeArc = !isWeapon,
            Object = thing is null or { Type: 0 } ? null : live.ObjectTargets?.Target(owner, thing.Key, live.Trapped),
            // ARC-RENDER-2035 (PF4): a thrown weapon (type 5) flies at the pace of its own projectile-speed entry; any other thrown item at the default.
            StepsPerTick = live.WeaponFlightSteps(!isWeapon ? null : live.ItemRow(thrown.Item) is { } paced ? paced.Type == 5 ? paced.PrototypeNumber : null
                : AreaMadeItems.ThrownKind(owner, thrown.Item, thrower) is { Type: SessionItemType.Weapon } made ? made.Prototype : null),
            // A wall has no entity a save could name (as an arrow's).
            Launched = new(thing is { Type: 0 } ? null : aimedId ?? thrower, false, thing is { Type: not 0 }, weapon ? thrower : null, thrower),
        };
        // A weapon's refused launch leaves its shot to the AI host (the hit strikes at once, the item lands); a generic item's ends it (the item stays on the thrower's cell).
        _npcShotLaunching = weapon && !generic ? shot.Id : null;
        bool launched;
        try { launched = live.Host().Launch(projectile, from, hit && aimedId != Arcanum.Simulation.Ai.AiSchedulerRules.Pc && thing is not { Type: 0 } ? aimedId : null); }
        finally { _npcShotLaunching = null; }
        if (!launched)
        {
            live.Log($"ARC-DEV-258 npc-throw-not-launched shot={shot.Id} thrower={thrower}");
            return false;
        }
        live.Log($"ARC-DEV-258 npc-throw-launch shot={shot.Id} thrower={thrower} item={thrown.Item} range={thrown.Range} from={from.X},{from.Y} to={destination.X},{destination.Y} direction={direction}"
            + $" art={(art is { } a ? $"0x{a:X8}" : "none")}" + (weapon ? $" weapon check={(hit ? "hit " + aimedId : "miss")}" : ""));
        NpcThrowLaunches.Add((shot.Id, thrown.Item, hit, thrower, from, destination, owner.QueryItemInFlight(thrown.Item),
            owner.QueryMapInventory(new SessionMapId(live.Map))?.Ground.FirstOrDefault(ground => ground.Item.Entity == thrown.Item)?.Cell));
        live.FlightPace(projectile.StepsPerTick);
        live.BodiesChanged();
        return true;
    }

    /// <summary>
    /// The flight goal's own end (0x42CAC0 → 0x4B2650 → 0x4B2690 without a target, a context or the item event, GT53, GT63): a point off the map, a shot
    /// whose destination is its own tile, a refused line. A thrown item is placed on the projectile's tile; a boomerang gets its second end (BR3) and takes
    /// its thrower's attack again. A flight given up (<paramref name="land"/> false: the map or the session changed) only ends the shot.
    /// </summary>
    public void GoalEnded(AreaProjectile projectile, bool land, string why)
    {
        // ARC-DEV-282: a launch the host refused leaves the NPC's shot in the session, so the AI host can strike the aimed target at once.
        if (!land && _npcShotLaunching == projectile.Shot.Id) { Ended(projectile, ProjectileStrikeKind.None, null, why); return; }
        if (!land) { EndProjectile(projectile, ProjectileStrikeKind.None, null, why); return; }
        // The original's flight of a line without a step lands the item where it lies, on the hero's cell (a missed throw may scatter back onto it, ARC-COMBAT-018).
        if (projectile.Ticks == 0) Unlaunched++;
        if (projectile.Ticks == 0) live.Log($"ARC-COMBAT-016 projectile-unlaunched shot={projectile.Shot.Id} at={projectile.Flight.Tile.X},{projectile.Flight.Tile.Y} to={projectile.Destination}");
        var offMap = projectile.Ticks > 0;
        EndProjectile(projectile, projectile.Targetless && !offMap ? ProjectileStrikeKind.DestinationEnd : ProjectileStrikeKind.None, null,
            why, land: true);
        if (projectile.Returns) BoomerangReturned(projectile, goalEnd: true);
    }

    /// <summary>The tile left, as 0x4B2870 handles it: what the flight did there (it flies on, it ended, or a boomerang turned back and flies its new line).</summary>
    public ProjectileCrossResult CrossTile(AreaProjectile projectile, ProjectileCrossing crossing, GameSessionOwner owner, AreaLineOfFire lineMap)
    {
        var map = new ProjectileMap(live, owner, projectile, lineMap);
        // ARC-UI-063 (PF11): the size arc is set at the start of every crossing, from the tile left (0x4B2870).
        if (projectile.SizeArc)
            projectile.Scale = ProjectileRules.ThrownScale(ProjectileRules.Distance(projectile.Flight.Start, projectile.Destination),
                ProjectileRules.Distance(crossing.Left, projectile.Destination));
        var crossed = ProjectileRules.Cross(projectile.State, crossing, projectile.Destination, projectile.Targetless ? null : projectile.Target, projectile.Thrower ?? projectile.Shooter ?? HeroRow, map,
            (min, max) => owner.Roll("combat.StrayStrike", min, max).Roll?.Value ?? throw new InvalidOperationException("AREA_STRAY_ROLL_REFUSED"));
        projectile.State = crossed.Shot;
        if (!crossed.Ends) return ProjectileCrossResult.Flies;
        if (crossed.Strike == ProjectileStrikeKind.Target && crossed.Struck is { } gone
            && (gone.Type is 15 or 16 ? PresenceOf(owner, live.Map, live.IsCompanion(gone.Key), gone) : live.ObjectTargets?.GoneAs(owner, gone.Key)) == CritterPresence.Destroyed) return EndOnDestroyed(projectile, gone);
        // ARC-TECHNOLOGY-1635 (TT15): a native trap's shot strikes through the cast host and ends there (no boomerang, no thrown item, no NPC shooter).
        if (owner.QueryTrapShot(projectile.Shot) is not null) return TrapShotEnd(projectile, crossed.Strike, crossed.Struck);
        // ARC-COMBAT-019: a returning boomerang leaving the tile it flies back to is back in the hero's hand.
        if (crossed.Strike == ProjectileStrikeKind.DestinationEnd && projectile.State.Returning)
        {
            EndProjectile(projectile, crossed.Strike, null, "back in the hero's hand", fireEnd: true);
            BoomerangReturned(projectile);
            return ProjectileCrossResult.Ended;
        }
        // ARC-COMBAT-019: a boomerang's first end without a strike turns it back (0x4B2690 with flag 0x1000).
        if (crossed.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd && projectile.Returns)
        {
            var events = ShotEndEvents(projectile);
            var scripts = projectile.Owner.QueryShotEndScripts(projectile.Shot);
            Ended(projectile, crossed.Strike, null, "turned back");
            var turn = TurnBack(projectile, crossing.Entered);
            // ARC-COMBAT-1719: the boomerang's first end turns it back (0x4B2690), then the weapon's hit (7) or miss (8) script runs, then the item event.
            RunShotEndScripts(projectile, scripts, crossed.Strike == ProjectileStrikeKind.DestinationEnd);
            FireShotEnd(projectile, events);
            // ARC-COMBAT-1971 (PF9): a turn on the hero's own tile ends the flight at once, after the first end's scripts and event.
            FinishTurnedAtOnce(projectile, turn);
            return turn == BoomerangTurnEnd.Flies ? ProjectileCrossResult.Turned : ProjectileCrossResult.Ended;
        }
        if (crossed.Strike == ProjectileStrikeKind.RangeEnd) { EndProjectile(projectile, crossed.Strike, null, "beyond its range", land: true, fireEnd: true); return ProjectileCrossResult.Ended; }
        // ARC-COMBAT-018: a shot without a target ends on leaving its destination (a missed throw lands on its scattered tile).
        if (crossed.Strike == ProjectileStrikeKind.DestinationEnd) { EndProjectile(projectile, crossed.Strike, null, "at its destination", land: true, fireEnd: true); return ProjectileCrossResult.Ended; }
        return Strike(projectile, crossed.Strike, crossed.Struck!);
    }

    /// <summary>
    /// ARC-COMBAT-019 (0x4B2690 with attack flag 0x1000, 0x435A00): the boomerang's projectile turns back at its first end, from the
    /// tile it is on (the one being left) to the hero's tile now, and flies back striking nothing (flag 0x2000); its facing stays. The
    /// session's shot turns with it (a strike turned it already). ARC-DEV-140: the goal takes the hero's tile as its destination and builds
    /// its line anew (BR4: the tick returns <see cref="ProjectileTickResult.Turned"/>). ARC-COMBAT-1971 (PF9): the hero's own tile ends it at
    /// once (<see cref="ProjectileRules.TurnEndAt"/>); the caller ends the shot after the first end's scripts and event
    /// (<see cref="FinishTurnedAtOnce"/>). <paramref name="entered"/> is the tile the crossing enters, null when the strike's end does not know it.
    /// </summary>
    private BoomerangTurnEnd TurnBack(AreaProjectile projectile, CellCoord? entered = null)
    {
        var owner = projectile.Owner;
        owner.ReturnShot(projectile.Shot);
        if (live.HeroCell is not { } heroCell) { EndProjectile(projectile, ProjectileStrikeKind.None, null, "no actor to return to"); return BoomerangTurnEnd.Ended; }
        // ARC-COMBAT-3848 (BR4, type-neutral): an NPC's boomerang flies back to the tile its thrower stands on at the turn.
        CellCoord hero;
        if (projectile.Shooter is { } shooter)
        {
            if (live.Ai?.Tile(AreaConversationState.EntityId(shooter)) is not { } there)
            {
                EndProjectile(projectile, ProjectileStrikeKind.None, null, "no thrower to return to");
                return BoomerangTurnEnd.Ended;
            }
            hero = there;
        }
        else hero = heroCell;
        var from = projectile.Flight.Tile;
        var (flight, shot) = ProjectileRules.TurnBack(projectile.Flight, projectile.State, hero);
        projectile.State = shot;
        BoomerangTurns.Add((projectile.Shot, from, hero));
        var end = ProjectileRules.TurnEndAt(from, entered, hero);
        live.Log($"ARC-COMBAT-019 boomerang-turn shot={projectile.Shot.Id} from={from.X},{from.Y} to={hero.X},{hero.Y} line={flight is not null} end={end}");
        if (end != BoomerangTurnEnd.Flies) return end;
        if (flight is null)
        {
            // No line is built (a hero beyond the line's reach): back at once, no second end read.
            return BoomerangTurnEnd.EndsBare;
        }
        projectile.Flight = flight;
        projectile.Destination = hero;
        return BoomerangTurnEnd.Flies;
    }

    /// <summary>
    /// ARC-COMBAT-1971 (ledger PF9, read 2026-11-15; 0x435A00, 0x42F6A0, 0x424D90, 0x42CAC0, 0x4B2690, 0x4B2870): a boomerang turned back with the hero on the tile it left ends at the
    /// hero's tile as a normal return does, with the weapon's hit script and the item event (<see cref="BoomerangTurnEnd.EndsWithScripts"/>); with the hero on the tile it entered the flight goal ends
    /// without context (no script, no item event, <see cref="BoomerangTurnEnd.EndsBare"/>). The boomerang is back in the hand either way.
    /// </summary>
    private void FinishTurnedAtOnce(AreaProjectile projectile, BoomerangTurnEnd end, bool? goalEnd = null)
    {
        if (end is BoomerangTurnEnd.Flies or BoomerangTurnEnd.Ended) return;
        EndProjectile(projectile, ProjectileStrikeKind.DestinationEnd, null, end == BoomerangTurnEnd.EndsWithScripts ? "turned on the hero's tile: back at once, second end run" : "turned on the hero's tile: back at once",
            fireEnd: end == BoomerangTurnEnd.EndsWithScripts);
        BoomerangReturned(projectile, goalEnd ?? end == BoomerangTurnEnd.EndsBare);
    }

    /// <summary>
    /// ARC-COMBAT-019, ARC-COMBAT-3666 (the second end of 0x4B2690 → 0x4A9AD0 with the hero and the goal's target object): back in the hand, the hero responds to what the shot was fired at (the goal's target
    /// slot: the clicked target, or the line of fire's blocker, not a critter a stray strike hit on the way) through the AI host (<see cref="AreaAiHost.HeroBoomerangBack"/>: the dialog end, combat mode and
    /// the turn, the gates of <see cref="Arcanum.Simulation.Ai.HeroAttackBackRules"/>) and the attack starter (<see cref="IHeroAttackLive.HeroAttacksBack"/>). <paramref name="goalEnd"/>: the flight goal's own end, which
    /// passes no target. A dead or broken target and a wall are not attacked again.
    /// </summary>
    public void BoomerangReturned(AreaProjectile projectile, bool goalEnd = false)
    {
        RespondToReturn(projectile, goalEnd);
    }

    // ARC-COMBAT-3848: the second end of an NPC's boomerang: its thrower responds to what the shot was fired at (the goal's target slot; none for the flight goal's own end or a wall) through the AI host
    // (<see cref="AreaAiHost.NpcBoomerangBack"/>).
    private void RespondToNpcReturn(AreaProjectile projectile, AreaObjectRecord shooter, bool goalEnd)
    {
        var owner = projectile.Owner;
        if (!ReferenceEquals(owner, live.Session) || projectile.Map != live.Map || live.Ai is not { } ai || !ReferenceEquals(ai.Session, owner)) return;
        var thrower = AreaConversationState.EntityId(shooter);
        var target = goalEnd ? null : projectile.Launched?.Target;
        var attacks = ai.NpcBoomerangBack(thrower, target);
        NpcBoomerangBacks.Add((projectile.Shot.Id, thrower, target, attacks));
        live.Log($"ARC-COMBAT-3848 npc-boomerang-back shot={projectile.Shot.Id} thrower={thrower} target={target ?? "none"} reattack={attacks}");
    }

    /// <summary>
    /// ARC-COMBAT-1140 (ledger PF8, RH5, OD1–OD5): an NPC's arrow met a non-critter object: a door, window, container, scenery or trap takes the hit through the session (<see cref="AreaAiHost.LandShotOnObject"/>), a wall takes
    /// nothing, as the hero's strike; then the floaters, the status line and the object's trap and BUST script (the shooter is the breaker, and no triggerer of a trap: a ranged attack, OD4), the inventory a spill changed.
    /// An item on the ground takes the hit only when the shot was fired at it (ledger R5766); another item, a companion's row or an object with no target ends the shot with no strike (as before).
    /// </summary>
    private ProjectileCrossResult NpcShotOnObject(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord struck, AreaAiHost ai, string shooterId, bool turns)
    {
        var owner = projectile.Owner;
        var weapon = ai.StrikeWeaponOfShot(shooterId, projectile.Shot);
        if (struck.Type == 0)
        {
            var result = ai.LandShotOnObject(shooterId, projectile.Shot, null, wall: true, wallRow: struck);
            Ended(projectile, kind, $"wall:{struck.Key.SourceIndex}", $"an NPC's shot on a wall: disposition={result?.Disposition} failure={result?.Failure} prevented={result?.Resolution?.Damage?.Prevented}");
            NpcShotStrikes.Add((projectile.Shot.Id, $"wall:{struck.Key.SourceIndex}", result?.Disposition ?? GameSessionDisposition.Rejected, null));
            if (result is { Disposition: not GameSessionDisposition.Rejected }) live.NpcObjectHit(shooterId, struck, null, result, weapon);
            return ProjectileCrossResult.Ended;
        }
        if (live.IsCompanion(struck.Key) || (live.ObjectTargets?.Target(owner, struck.Key, live.Trapped) ?? (struck.Key == projectile.Target.Key ? projectile.Object : null)) is not { Refusal: null } target
            || (target.Object is null && (target.Item is null || struck.Key != projectile.Target.Key)))
        {
            // ARC-COMBAT-1717: a thrown weapon's shot stays for its landing (the caller's).
            if (projectile.Thrown is null && !turns) owner.EndShot(projectile.Shot);
            Ended(projectile, kind, null, $"an NPC's shot met an object of type {struck.Type} it cannot strike: no strike");
            return ProjectileCrossResult.Ended;
        }
        var landed = ai.LandShotOnObject(shooterId, projectile.Shot, target, wall: false);
        Ended(projectile, kind, target.Entity, $"an NPC's shot on an object: disposition={landed?.Disposition} failure={landed?.Failure} outcome={landed?.Resolution?.Outcome} damage={landed?.Object?.Damage ?? landed?.Item?.Condition?.Damage}");
        NpcShotStrikes.Add((projectile.Shot.Id, target.Entity, landed?.Disposition ?? GameSessionDisposition.Rejected, landed?.Object is { } hit ? hit.Damage - hit.DamageBefore : null));
        if (landed is { Disposition: not GameSessionDisposition.Rejected }) live.NpcObjectHit(shooterId, struck, target, landed, weapon);
        return ProjectileCrossResult.Ended;
    }

    /// <summary>ARC-COMBAT-019: after a strike a boomerang turns back (the original's end runs just before the hit, PF8); any other
    /// projectile ends on its tile.</summary>
    public ProjectileCrossResult StruckEnd(AreaProjectile projectile, bool hit = false, string? target = null)
    {
        if (projectile.Returns && !projectile.State.Returning)
        {
            var turn = TurnBack(projectile);
            // A strike's tile left holds the struck target, never the hero, so the second end with scripts is not reached here; kept bare so it never runs before the strike's own event and hit handling.
            FinishTurnedAtOnce(projectile, turn == BoomerangTurnEnd.EndsWithScripts ? BoomerangTurnEnd.EndsBare : turn,
                goalEnd: turn != BoomerangTurnEnd.EndsWithScripts);
            return turn == BoomerangTurnEnd.Flies ? ProjectileCrossResult.Turned : ProjectileCrossResult.Ended;
        }
        EndOnTile(projectile, hit ? Arcanum.Scripting.Scr.ScrPoint.Hit : Arcanum.Scripting.Scr.ScrPoint.Miss, target, afterMiss: !hit);
        return ProjectileCrossResult.Ended;
    }

    /// <summary>ARC-COMBAT-017: a shot ends on the tile the projectile is on: a thrown item lands there (0x4B2690, flag 0x40) and the
    /// ground is drawn again; any other shot is gone (after a strike the session holds it no more).</summary>
    /// <summary>
    /// <paramref name="scriptPoint"/> (ARC-MAGIC-042, ledger TI4): the thrown item's script point (7 hit, 8 miss) to run where it landed; null for the goal's own end, which asks no item event (GT53). It runs at once: the hit's
    /// before the damage step (0x4B2F60, ledger R6517-1). With <paramref name="afterMiss"/> a strike that hit nothing keeps the miss script back until the strike's end (<see cref="RunMissScriptAfterStrike"/>).
    /// </summary>
    public void EndOnTile(AreaProjectile projectile, int? scriptPoint = null, string? scriptTarget = null, bool afterMiss = false)
    {
        live.ProjectileHostOrNull?.Finish(projectile);
        var owner = projectile.Owner;
        if (projectile.Thrown is not { } thrown) { owner.EndShot(projectile.Shot); return; }
        var landed = owner.LandThrownItem(owner.Version, projectile.Shot, projectile.Flight.Tile);
        live.Log($"ARC-COMBAT-017 thrown-landing shot={projectile.Shot.Id} item={thrown.Item} at={projectile.Flight.Tile.X},{projectile.Flight.Tile.Y}"
            + $" disposition={landed.Disposition} failure={landed.Failure}");
        ThrownLandings.Add((thrown.Item, projectile.Flight.Tile, landed.Disposition));
        if (!ReferenceEquals(owner, live.Session)) return;
        live.GroundChanged();
        // ARC-MAGIC-042 (TI4): the item's hit or miss script runs where it landed (the hero's throw; a failed landing runs nothing).
        if (scriptPoint is not { } point || landed.Disposition == GameSessionDisposition.Rejected) return;
        var tile = projectile.Flight.Tile;
        if (afterMiss) _missScriptAfterStrike = () => live.RunThrownItemScript(projectile, thrown.Item, tile, point, scriptTarget);
        else live.RunThrownItemScript(projectile, thrown.Item, tile, point, scriptTarget);
    }

    /// <summary>Runs the thrown item's miss script a strike that hit nothing kept back (ARC-MAGIC-042): called at the end of <see cref="Strike"/>, after the shot's end event.</summary>
    public void RunMissScriptAfterStrike()
    {
        var run = _missScriptAfterStrike;
        _missScriptAfterStrike = null;
        run?.Invoke();
    }

    /// <summary>A flight ends without a strike: beyond its range or off the map a thrown item lands on its last tile
    /// (<paramref name="land"/>); a flight given up (a map change, a reload) leaves it on the hero's cell where it was thrown from.
    /// ARC-DEV-140 (B14): the crossing's ends (<paramref name="fireEnd"/>: the range end, the destination) fire the projectile's item event at the
    /// last tile (0x4CBDB0, PF9, PF10) after the item landed; the goal's own end and a flight given up fire none (GT53).</summary>
    public void EndProjectile(AreaProjectile projectile, ProjectileStrikeKind kind, string? struck, string why, bool land = false, bool fireEnd = false)
    {
        var events = fireEnd ? ShotEndEvents(projectile) : [];
        var scripts = fireEnd ? projectile.Owner.QueryShotEndScripts(projectile.Shot) : null;
        live.ProjectileHostOrNull?.Finish(projectile);
        // ARC-COMBAT-1223 (PS5, PF9; 0x4B2870): the end at the destination (a shot without a target) runs the weapon's hit script (point 7), the range end its miss script (point 8).
        if (land) EndOnTile(projectile, !fireEnd ? null : kind == ProjectileStrikeKind.DestinationEnd ? Arcanum.Scripting.Scr.ScrPoint.Hit : Arcanum.Scripting.Scr.ScrPoint.Miss);
        else projectile.Owner.EndShot(projectile.Shot);
        // ARC-COMBAT-1719: the weapon's scripts of a shot that is not the hero's thrown item (its own are the thrown-item host's) and the critical points, then the item event.
        RunShotEndScripts(projectile, scripts, kind == ProjectileStrikeKind.DestinationEnd);
        Ended(projectile, kind, struck, why);
        if (kind == ProjectileStrikeKind.RangeEnd) { live.Notice = "the shot flew past"; live.RefreshStatus(); }
        else if (kind == ProjectileStrikeKind.DestinationEnd && projectile.Returns) { if (projectile.Shooter is null) { live.Notice = "the boomerang is back"; live.RefreshStatus(); } }
        else if (kind == ProjectileStrikeKind.DestinationEnd) { live.Notice = "the throw missed and fell aside"; live.RefreshStatus(); }
        FireShotEnd(projectile, events);
    }

    /// <summary>ARC-DEV-140 (B14, ledger PF10, IC10, GT63): the item event of the end of <paramref name="projectile"/>'s flight at the tile it is on
    /// (<see cref="GameSessionOwner.QueryShotEndItemEvents"/>), asked while the shot is still in flight; none for a shot of a hand without an item.</summary>
    public static IReadOnlyList<SessionItemEvent> ShotEndEvents(AreaProjectile projectile) =>
        projectile.Owner.QueryShotEndItemEvents(projectile.Shot, projectile.Flight.Tile);

    /// <summary>
    /// ARC-COMBAT-1719 (0x4B2870, ledger PF9, PS5, CP4): the weapon's scripts at an end of a projectile's flight without a strike (<paramref name="facts"/>, asked before the end:
    /// <see cref="GameSessionOwner.QueryShotEndScripts"/>), through the shown map's use-script host (<see cref="AreaUseScriptHost.RunCombatPoint"/>) in the original's order (<see cref="AreaShotEndScripts.Points"/>): the shooter is the
    /// triggerer, the weapon the attachee and the shot's target (none for a scattered throw) the extra object; the answers cancel nothing. A flight of another session or map, or a shot with no weapon item, runs nothing; a run the host refuses
    /// is said and the end goes on.
    /// </summary>
    private void RunShotEndScripts(AreaProjectile projectile, SessionShotEndScripts? facts, bool destination)
    {
        if (facts is not { } ends || !ReferenceEquals(projectile.Owner, live.Session) || projectile.Map != live.Map) return;
        if (live.Session is not { } owner || live.UseScripts is not { } host) return;
        static bool IsHero(string id) => id == SessionSpellCaster.Hero || id == Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
        var hero = IsHero(ends.Attacker);
        // A carried item's row is read by identity from the map the hero took it on, a thrown one that lies on the ground from the map it came from; an NPC's weapon is a row of the shown map.
        var map = live.Map;
        var carried = hero ? owner.QueryPcInventory().FirstOrDefault(held => held.Entity == ends.Weapon) : default;
        var isCarried = carried.Entity is not null;
        var placed = hero && !isCarried ? owner.QueryPlacedItems().FirstOrDefault(item => item.Entity == ends.Weapon) : null;
        var weaponMap = isCarried ? carried.Origin.RuntimeMap : placed is not null ? (placed.Origin ?? placed.Map).RuntimeMap : map;
        // 0x4B2870: the critical points ask that the parent item is a weapon (object type 5); the session read it before the end (ARC-COMBAT-1766: a thrown item the landing transformed has no placed row any more).
        var isWeapon = ends.IsWeapon;
        Arcanum.Scripting.Scr.ScrObjectRef Ref(string id) => IsHero(id) ? host.Pc : new(map, live.ScriptCodeOfCast(id));
        var weaponRef = new Arcanum.Scripting.Scr.ScrObjectRef(weaponMap, ends.Weapon);
        var attackerRef = Ref(ends.Attacker);
        var targetRef = ends.Target is { } target ? Ref(target) : (Arcanum.Scripting.Scr.ScrObjectRef?)null;
        var points = AreaShotEndScripts.Points(destination, ends.Critical, isWeapon, hero && ends.Thrown);
        ShotEndScripts.Add((projectile.Shot, destination, ends.Attacker, ends.Weapon, ends.Target, ends.Thrown, [.. points]));
        if (ShotEndScripts.Count > 64) ShotEndScripts.RemoveAt(0);
        RunWeaponPoints(points, weaponRef, attackerRef, targetRef,
            $"ARC-COMBAT-1719 shot-end-script shot={projectile.Shot.Id} attacker={ends.Attacker} weapon={ends.Weapon} target={ends.Target ?? "none"}");
        if (points.Count > 0) live.RefreshStatus();
    }

    /// <summary>
    /// ARC-SCRIPT-4204: the one run of a weapon's scripts at a miss or a flight's end (<see cref="RunShotEndScripts"/> for a projectile's ends, <see cref="RunHitScripts"/> for a missed swing or instant shot): each point of
    /// <paramref name="points"/> in order through the shown map's use-script host, the weapon as the attachee, the attacker as the triggerer and the target as the extra object; the answers cancel nothing. True when a script ran.
    /// </summary>
    public bool RunWeaponPoints(IReadOnlyList<int> points, Arcanum.Scripting.Scr.ScrObjectRef weapon, Arcanum.Scripting.Scr.ScrObjectRef attacker, Arcanum.Scripting.Scr.ScrObjectRef? target, string label)
    {
        var any = false;
        if (live.Session is not { } owner || live.UseScripts is not { } host) return any;
        foreach (var point in points)
        {
            var ran = live.EventRun(host, host.RunCombatPoint(point, weapon, attacker, target, owner.Rules.Scripts));
            if (ran.Run is null) continue;
            any = true;
            live.Log($"{label} point={point} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
        }
        return any;
    }

    /// <summary>ARC-DEV-140 (B14): fires the item event of a shot's end through the map's cast host (0x4CBDB0 → 0x4CB830, after the projectile's end placed
    /// the item): the item's own spells with the attacks-a-location trigger (0x800000) start as runs aimed at the tile, so a thrown grenade explodes where it
    /// strikes, lands or ends. A flight of another session or map fires nothing.</summary>
    public void FireShotEnd(AreaProjectile projectile, IReadOnlyList<SessionItemEvent> events)
    {
        if (events.Count == 0 || !ReferenceEquals(projectile.Owner, live.Session) || projectile.Map != live.Map || live.Caster is not { } caster) return;
        var fired = caster.FireItemEvents(events);
        var started = fired.Sum(f => f.Result.Spells.Count(s => s.Outcome == SessionItemSpellOutcome.Started));
        var item = events[0].Item ?? "";
        ShotEndItemEvents.Add((projectile.Shot, item, projectile.Flight.Tile, [.. fired.SelectMany(f => f.Result.Spells).Select(spell => spell.Firing.Spell)], started));
        live.Log($"ARC-DEV-140 shot-end-item-event shot={projectile.Shot.Id} item={item} at={projectile.Flight.Tile.X},{projectile.Flight.Tile.Y} firings={fired.Count} started={started} outcomes={string.Join(",", fired.SelectMany(f => f.Result.Spells).Select(spell => $"{spell.Firing.Spell}:{spell.Outcome}:{spell.Result?.Disposition}/{spell.Result?.Failure}/{spell.Result?.Creation?.Status}/{string.Join("|", spell.Result?.Notes.Select(n => n.ToString()) ?? [])}"))}");
        live.AfterItemEvents();
    }

    public void Ended(AreaProjectile projectile, ProjectileStrikeKind kind, string? struck, string detail)
    {
        Ends.Add((projectile.Shot, kind, struck));
        live.Log($"ARC-COMBAT-016 projectile-end shot={projectile.Shot.Id} strike={kind} struck={struck ?? "none"} at={projectile.Flight.Tile.X},{projectile.Flight.Tile.Y}"
            + $" steps={projectile.Flight.Steps} {detail}");
        if ((live.ShownHost?.Projectiles.Count ?? 0) == 0) live.BodiesChanged();
    }


    // ---- the host's side (IAreaProjectileViewer) ----

    /// <summary>The shown map's cells, the tile left (0x4B2870) and the flight goal's own end.</summary>
    public Func<CellCoord, bool>? LineMap(AreaProjectile projectile)
    {
        var owner = live.Session;
        var lineMap = owner is null ? null : live.LineOfFire();
        if (owner is null || lineMap is null) _lines.Clear(); else _lines.Set(owner, lineMap);
        return owner is null || lineMap is null || projectile.Map != live.Map || !ReferenceEquals(projectile.Owner, owner) ? null : lineMap.Contains;
    }

    // The line-of-fire map of the tick in progress (the host answers the map ask once per tick and the crossings read it).
    // Kept with the session of the tick.
    private readonly KeptWith<object, AreaLineOfFire> _lines = new();

    public ProjectileCrossResult Crossed(AreaProjectile projectile, ProjectileCrossing crossing) => CrossTile(projectile, crossing, projectile.Owner, _lines.Of(projectile.Owner)!);

    /// <summary>ARC-COMBAT-019, ARC-COMBAT-3666 (the second end of 0x4B2690 → 0x4A9AD0): back in the hand, the thrower responds to what the shot was fired at: an NPC's through the AI host here, the hero's through the host program.</summary>
    private void RespondToReturn(AreaProjectile projectile, bool goalEnd)
    {
        if (projectile.Shooter is { } shooter) { RespondToNpcReturn(projectile, shooter, goalEnd); return; }
        RespondToHeroReturn(projectile, goalEnd);
    }

    /// <summary>The shot's strike (0x4B2F60): the item event of the end is asked while the shot is in flight; an NPC's thrown item or arrow strikes through the AI host, the hero's through <see cref="HeroStrike"/>.</summary>
    public ProjectileCrossResult Strike(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord struck)
    {
        var owner = projectile.Owner;
        var events = ShotEndEvents(projectile);
        // ARC-DEV-258 (MIG13 S14n): an NPC's thrown item ends where it meets something: it lands on the tile left and its own event goes off there (GT63); the item's hit on the struck object is not ready.
        if (projectile.Thrower is not null && projectile.Shooter is null)
        {
            Ended(projectile, kind, struck.Key.Kind + ":" + struck.Key.SourceIndex, "an NPC's thrown item met an object: its hit is not ready");
            EndOnTile(projectile);
            FireShotEnd(projectile, events);
            return ProjectileCrossResult.Ended;
        }
        // ARC-DEV-282 (PF2, PF3): an NPC's arrow strikes through the AI host: the shot's target takes the carried hit, another critter it met on the way a forced hit; ARC-COMBAT-1140: an object or a wall
        // (a door, a container, scenery, a trap) it meets takes a forced hit too; a companion or an object the viewer has no target for (an item, a critter without the AI host) ends it.
        if (projectile.Shooter is { } shooter)
        {
            var struckHero = struck.Key == HeroRow.Key;
            var struckCritter = struckHero || struck.Type is 15 or 16;
            var struckId = struckHero ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : AreaConversationState.EntityId(struck);
            var shooterId = AreaConversationState.EntityId(shooter);
            // ARC-COMBAT-3848 (0x4B2690): an NPC's boomerang turns back after its strike instead of ending, with its own item event.
            var turns = projectile.Returns && !projectile.State.Returning;
            var ai = live.Ai;
            if (!turns || ai is null) live.ProjectileHostOrNull?.Finish(projectile);
            // ARC-COMBAT-1717 (PF8, PF10): a thrown weapon lands on the tile left after its strike (the shot stays in the session for the landing) and its item event goes off there.
            var thrownWeapon = projectile.Thrown is not null;
            ProjectileCrossResult AfterStrike(ProjectileCrossResult ended)
            {
                if (thrownWeapon) { EndOnTile(projectile); FireShotEnd(projectile, events); }
                if (!turns) return ended;
                var turned = StruckEnd(projectile);
                FireShotEnd(projectile, events);
                return turned;
            }
            if (ai is null)
            {
                if (!thrownWeapon) owner.EndShot(projectile.Shot);
                Ended(projectile, kind, null, $"an NPC's shot met {(struckCritter ? "a critter" : $"an object of type {struck.Type}")} without the AI host: no strike");
                if (thrownWeapon) { EndOnTile(projectile); FireShotEnd(projectile, events); }
                return ProjectileCrossResult.Ended;
            }
            // ARC-COMBAT-1140 (PF8, RH5): an object or a wall the arrow meets takes it as a forced hit (the damage step of an object, its break and the trap and BUST script of it).
            if (!struckCritter) return AfterStrike(NpcShotOnObject(projectile, kind, struck, ai, shooterId, turns));
            var landed = ai.LandShot(shooterId, projectile.Shot, struckId);
            NpcShotStrikes.Add((projectile.Shot.Id, struckId, landed?.Disposition ?? GameSessionDisposition.Rejected, landed?.Life?.HitPointDamage));
            Ended(projectile, kind, struckId, $"an NPC's shot: disposition={landed?.Disposition} failure={landed?.Failure} outcome={landed?.Resolution?.Outcome} damage={landed?.Life?.HitPointDamage}");
            return AfterStrike(ProjectileCrossResult.Ended);
        }
        var end = HeroStrike(projectile, kind, struck);
        FireShotEnd(projectile, events);
        RunMissScriptAfterStrike();
        return end;
    }

    /// <summary>
    /// ARC-MAGIC-5714 (PF16; 0x4B4390 at 0x4B4491), Original only: the shot ends on a destroyed target. The weapon's hit scripts (7, and 34 for a critical) and the item event run, a thrown item lands and a boomerang turns back;
    /// the damage step asks the target's taking-damage script (23) and refuses, so nothing of the gone object is written. ARC-MAGIC-5736 (PF17): a door, container, trap or scenery ends it the same way; the attacking NPC's critter-hits script (26)
    /// follows the weapon's, and the hit sounds as any other (ARC-UI-5858). Not built: the alert of the end (0x4A9650), which repeats the attack event raised for the living target.
    /// </summary>
    private ProjectileCrossResult EndOnDestroyed(AreaProjectile projectile, AreaObjectRecord struck)
    {
        var entity = (struck.Type is 15 or 16 ? null : live.ObjectTargets?.EntityOfKey(struck.Key)) ?? AreaUseScriptHost.EntityId(struck);
        var events = ShotEndEvents(projectile);
        var scripts = projectile.Owner.QueryShotEndScripts(projectile.Shot);
        // A trap's shot is its shooter object's: no critter-hits script, and its own hit sound.
        var trap = projectile.Owner.QueryTrapShot(projectile.Shot);
        Ended(projectile, ProjectileStrikeKind.Target, entity, "the target is destroyed: no damage");
        var attacker = (projectile.Shooter ?? projectile.Thrower) is { } npc ? AreaConversationState.EntityId(npc) : null;
        var weapon = attacker is not null ? live.AiBuilt?.StrikeWeaponOfShot(attacker, projectile.Shot) : scripts is { } made ? new AreaStrikeWeapon(made.Weapon, projectile.Weapon?.Item1) : null;
        var end = StruckEnd(projectile, hit: true, entity);
        RunShotEndScripts(projectile, scripts, destination: true);
        if (ReferenceEquals(projectile.Owner, live.Session))
        {
            if (attacker is not null && trap is null)
                RunWeaponPoints([Arcanum.Scripting.Scr.ScrPoint.CritterHits], new(live.Map, live.ScriptCodeOfCast(attacker)), new(live.Map, live.ScriptCodeOfCast(entity)), null, $"ARC-MAGIC-5736 critter-hits attacker={attacker} target={entity}");
            live.TakingDamageGoesOn(entity, trap?.Shooter ?? attacker ?? SessionSpellCaster.Hero);
            if (trap is null) live.DestroyedHit(attacker, struck, entity, scripts?.Critical == true, weapon);
            else TrapShotSounds(trap.Value.Shooter, struck);
        }
        FireShotEnd(projectile, events);
        return end;
    }

    /// <summary>The shown map as a projectile crosses it: the shot's target where it stands, the living PCs and NPCs on a tile that are not gone (destroyed, switched off, on another map), and the obstruction of a free flight's step.</summary>
    private sealed class ProjectileMap(IProjectileLive live, GameSessionOwner owner, AreaProjectile projectile, AreaLineOfFire lineMap) : IProjectileMap<AreaObjectRecord>
    {
        // ARC-MAGIC-5714 (PF16, 0x4B2870): the original compares the target's location only. Off or destroyed it keeps the location, away on another map it does not; Steamwoven lets the shot fly on past any of them.
        public CellCoord? TargetTile
        {
            get
            {
                var target = projectile.Target;
                if (target.Type is not (15 or 16))
                {
                    // ARC-MAGIC-5736 (PF17): the crossing asks no type either: a door, container, trap or scenery that is gone keeps its tile.
                    // An item on the ground may be laid elsewhere while the shot flies: its row is of the launch, its place is asked anew.
                    if (projectile.Object is { Item: not null } item && live.CastMap?.LyingTarget(item.Entity)?.Row is { WorldX: { } itemX, WorldY: { } itemY }) return new(checked((int)itemX), checked((int)itemY));
                    if (live.LiveCell(owner, target) is { } standing) return standing;
                    return owner.Rules.Combat.ShotStrikesGoneTarget && live.ObjectTargets?.GoneAs(owner, target.Key) is not null && target is { WorldX: { } x, WorldY: { } y } ? new(checked((int)x), checked((int)y)) : null;
                }
                var presence = PresenceOf(owner, live.Map, live.IsCompanion(target.Key), target);
                if (presence == CritterPresence.Here) return projectile.TargetSeen = CarriedBodyCell(live, owner, target) ?? live.LiveCell(owner, target);
                if (presence == CritterPresence.Away || !owner.Rules.Combat.ShotStrikesGoneTarget) return null;
                return presence == CritterPresence.Destroyed && projectile.TargetSeen is { } seen ? seen : CarriedBodyCell(live, owner, target) ?? live.NpcCell(target);
            }
        }

        public IEnumerable<AreaObjectRecord> LivingCritters(CellCoord tile)
        {
            if (live.HeroCell == tile) yield return HeroRow;
            // ARC-MAGIC-5632 (0x4407C0, ledger DC7): the list leaves out the destroyed and the switched-off. A companion may come from another map, whose rows the shown map's test does not know: its state is kept by its home map.
            foreach (var companion in live.CompanionsAt(tile))
                if (PresenceOf(owner, live.Map, true, companion) == CritterPresence.Here) yield return Same(companion);
            var map = live.Map;
            var targets = live.ObjectTargets;
            foreach (var row in live.Rows)
            {
                // ARC-DEV-282: an NPC the AI walked stands on its own cell, not on its map data's.
                if (row.Type is not (15 or 16) || row.WorldX is null || row.WorldY is null || live.IsCompanion(row.Key) || live.NpcCell(row) != tile) continue;
                if (targets?.IsGone(owner, row.Key) != true && !live.CritterDead(owner, map, row)) yield return Same(row);
            }
            // ARC-MAGIC-5585 (PF6, 0x4407C0): the tile's list asks no test for created objects, so a critter the session created is on it like a map NPC; it has no map row, the line of fire knows where it stands.
            foreach (var made in lineMap.LivingCreatedCritters(tile))
                if (!live.IsCompanion(made.Key)) yield return Same(made);
        }

        // The rules compare objects by identity: the shot's target and its attacker are the same objects wherever their rows come from.
        private AreaObjectRecord Same(AreaObjectRecord row) => row.Key == projectile.Target.Key ? projectile.Target
            : (projectile.Thrower ?? projectile.Shooter) is { } attacker && row.Key == attacker.Key ? attacker : row;

        public AreaObjectRecord? Obstruction(CellCoord from, int rotation) =>
            LineOfFireRules.StepCost(from, rotation, false, lineMap, owner.Rules.Combat, portalsBlock: true).Blocker;
    }
}
