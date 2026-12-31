using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4761 (viewer rules slice S3 remainder (f2)): one attack goal of the hero: its target (an NPC with its combat values, an object, or a wall, ledger VC62), the aim, and what the goal's steps keep between runs.
/// The host program (the viewer, the quest kit) may derive it to hold what it draws (the swing's animation).
/// </summary>
public class AreaHeroAttackGoal(AreaObjectRecord row, string entity, HitLocation? aim)
{
    public AreaHeroAttackGoal(AreaCombatTarget target, SessionCritterCombat combat, HitLocation? aim) : this(target.Row, target.Entity, aim)
    {
        Target = target; Combat = combat;
    }

    public AreaHeroAttackGoal(AreaObjectAttackTarget target, HitLocation? aim) : this(target.Row, target.Entity, aim) => Object = target;

    // ARC-COMBAT-1941 (0x54ED30, the combat-mode table): a wall (type 0) is a target of the Alt click; its hit takes nothing (OD1), so it has no baseline (no <see cref="Object"/>).
    public AreaHeroAttackGoal(AreaObjectRecord wall, HitLocation? aim) : this(wall, WallEntity(wall), aim) => Wall = true;

    // The goal's identity: the source index alone is only unique inside one sector, so the sector is part of it. The floater and the line-of-fire log keep their own short id (WallFloaterId).
    public static string WallEntity(AreaObjectRecord wall) => $"wall:{wall.Key.Sector}:{wall.Key.SourceIndex}";

    public static string WallFloaterId(AreaObjectRecord wall) => $"wall:{wall.Key.SourceIndex}";

    /// <summary>The target string the attack goal holds: the target's session entity (the hero's one attack names it).</summary>
    public string Name => "atk:" + Entity;

    /// <summary>The target is a wall.</summary>
    public bool Wall { get; }
    public AreaObjectRecord Row { get; } = row;
    public string Entity { get; } = entity;
    // ARC-COMBAT-005: an NPC target with its combat values; ARC-COMBAT-008: an object target instead.
    public AreaCombatTarget? Target { get; }
    public SessionCritterCombat? Combat { get; }
    public AreaObjectAttackTarget? Object { get; }
    public HitLocation? Aim { get; } = aim;
    /// <summary>The octant the hero faces while it swings.</summary>
    public int Octant { get; set; }
    public int Attacks { get; set; }
    /// <summary>The weapon the playing swing began with (<see cref="AreaHeroAttackSteps.FiresOn"/>).</summary>
    public string? SwingWeapon { get; set; }
    // The walks to the target this click made (Steamwoven's cap of three: a walk that arrived and still left the target out of reach is not tried again and again).
    public int Approaches { get; set; }
    // The last hit ended the goal (refused, or the resolver refused the attack): no repeat follows.
    public bool Stop { get; set; }
    // ARC-COMBAT-008: the last hit broke the object: no repeat follows.
    public bool Broke { get; set; }
    // ARC-COMBAT-015: the walk stopped at a clear shot (Steamwoven, EX9), and the cell last tested on the walk (ARC-DEV-181: the attack goal's walk asks at each cell it commits to).
    public bool ClearShotStop { get; set; }
    public CellCoord? TestedCell { get; set; }
    // ARC-DEV-270 (GS26, GS27): the click had Shift, so the hero attacks from where it stands (goal 19 with run flag 0x100) and walks no approach.
    public bool NoWalk { get; set; }
    /// <summary>The goal tile of the map data (NPCs do not move here): the throw's and the shot's destination.</summary>
    public CellCoord Tile => new(checked((int)Row.WorldX!.Value), checked((int)Row.WorldY!.Value));
}

/// <summary>ARC-DEV-4761: what the hero's melee and wall blows ask of the host program beyond the projectile rules' ports (<see cref="IProjectileLive"/>), and what a blow leaves it to show. It decides nothing.</summary>
public interface IHeroStrikeLive : IProjectileLive
{
    /// <summary>The projectile rules over this host.</summary>
    AreaProjectileFlights Flights { get; }
    /// <summary>ARC-COMBAT-016: the projectile art and range of a shot that flies, read before the strike; null when the blow lands at once.</summary>
    (int Art, int Range)? ShotFlight(SessionHeroAttack? hero);
    /// <summary>ARC-COMBAT-017: the throw of a "default throws" weapon at the goal's tile; null for any other weapon.</summary>
    SessionThrow? HeroThrow(AreaHeroAttackGoal goal);
    /// <summary>ARC-COMBAT-1930: the loudness of the wielded weapon's attack event.</summary>
    Loudness WeaponNoise(GameSessionOwner owner);
    /// <summary>ARC-RENDER-1990: the prototype number of the hero's weapon (or thrown item); null for none.</summary>
    int? WeaponPrototype(GameSessionOwner owner, string? thrownItem);
    /// <summary>Before the critter strike's rolls (a smoke sets the random stream here).</summary>
    void BeforeCritterStrike(GameSessionOwner owner);
    // ---- effects ----
    /// <summary>ARC-RENDER-2011: the swing effect of an attack the session took.</summary>
    void Swung(AreaHeroAttackGoal goal, int? weaponPrototype);
    /// <summary>After an object's blow that struck at once.</summary>
    void ObjectStruck(AreaHeroAttackGoal goal, AreaObjectAttackTarget target, SessionObjectAttackResult result, bool ranged, AreaStrikeWeapon? weapon);
    /// <summary>ARC-COMBAT-1720/1738: a wall's blow re-wields a worn-out weapon or answers no ammunition.</summary>
    void WallRewield(AreaObjectRecord wall, SessionObjectAttackResult result);
    /// <summary>After a wall's blow (not a shot still flying).</summary>
    void WallStruck(AreaObjectRecord wall, SessionObjectAttackResult result, bool byLine, AreaStrikeWeapon? weapon);
    /// <summary>A shot still flies: nothing but the equipment changed yet.</summary>
    void ShotPending(SessionAttackResult? critter);
    /// <summary>After a critter's blow (at once, or a shot the critical miss turned on the hero).</summary>
    void CritterStruck(AreaHeroAttackGoal struck, SessionAttackResult result, bool selfHitReachesTaunt, AreaStrikeWeapon? weapon);
    /// <summary>ARC-COMBAT-012/015: the line of fire struck <paramref name="entity"/> instead of the target.</summary>
    void LineStruck(string entity);
}

/// <summary>What the hit step did.</summary>
public enum AreaHeroHitStep
{
    /// <summary>The target is out of reach: the swing ends without a hit.</summary>
    OutOfReach,
    Struck,
}

/// <summary>
/// ARC-DEV-4761: the hero's blow at the action frame (0x4B3170), for a critter, a door, window, container, scenery or trap and a wall: the reach, the bed's occupant (SC16), the line of fire's blocker (RA4), the session's
/// attack and the goal's end. The viewer and the quest kit call it; what a blow shows is the host's (<see cref="IHeroStrikeLive"/>).
/// </summary>
public static class AreaHeroBlows
{
    public static int Reach(SessionHeroAttack? hero) => hero?.Range ?? 1;

    /// <summary>ARC-COMBAT-012/015: the attack takes the original's ranged path (RA1: the throwing skill or a reach above 1).</summary>
    public static bool RangedPath(SessionHeroAttack? hero) => Reach(hero) > 1 || hero?.Skill == CombatSkill.Throwing;

    /// <summary>ARC-COMBAT-016 (ledger PF1, RH3; ARC-DEV-4747): a shot on the ranged path flies as a projectile when the weapon has a projectile art (<paramref name="missileArt"/>): that art and the weapon's range,
    /// read before the shot (a critical miss may drop or break the weapon); null when it hits at once on the action frame.</summary>
    public static (int Art, int Range)? ShotFlight(SessionHeroAttack? hero, int? missileArt) => RangedPath(hero) && missileArt is { } art ? (art, Reach(hero)) : null;

    /// <summary>The distance in cells from <paramref name="cell"/> to where the row stands now.</summary>
    public static long Distance(IProjectileLive live, AreaObjectRecord row, CellCoord cell)
    {
        var at = live.NpcCell(row);
        return Math.Max(Math.Abs((long)at.X - cell.X), Math.Abs((long)at.Y - cell.Y));
    }

    /// <summary>ARC-COMBAT-012: the line of fire from the hero's cell <paramref name="hero"/> to <paramref name="target"/>, logged; the original strikes its blocker instead of the target.</summary>
    public static LineOfFireTrace<AreaObjectRecord>? LoggedLine(IProjectileLive live, GameSessionOwner owner, CellCoord hero, AreaObjectRecord target)
    {
        if (AreaHeroStrikes.Trace(live, owner, hero, target) is not { } trace) return null;
        live.Log($"ARC-COMBAT-012 line-of-fire target={target.Key.Kind}:{target.Key.SourceIndex} cost={trace.Cost} failed={trace.LineFailed}"
            + $" tiles={trace.Tiles.Count} blocker={(trace.Blocker is { } b ? $"{b.Key.Kind}:{b.Key.SourceIndex} type={b.Type}" : "none")}");
        return trace;
    }

    /// <summary>The hit step of <paramref name="goal"/> with the hero on the world cell <paramref name="hero"/>.</summary>
    public static AreaHeroHitStep Hit(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, CellCoord hero)
    {
        var distance = Distance(live, goal.Row, hero);
        if (distance > Reach(owner.QueryHeroAttack())) return AreaHeroHitStep.OutOfReach;
        // ARC-COMBAT-012: a reach above 1 takes the original's ranged path, whose line of fire may strike something else first.
        // ARC-COMBAT-2168 (0x4B3170, SC16): the record's first step turns an occupied bed into its occupant, and only then does the ranged path trace the line (RA4), so the sleeper is out of the bed before
        // a blocker is looked for. The trace still ends at the bed's tile (0x4B2210 set the record's location from the click), where the last step skips every object but walls and portals: the bed never blocks
        // or covers. A blocker strikes in place of the occupant, who keeps the -30 of being pulled out.
        var (pulledOut, occupantGoal) = BedOccupant(live, owner, goal);
        var trace = RangedPath(owner.QueryHeroAttack()) ? LoggedLine(live, owner, hero, goal.Row) : null;
        if (AreaHeroStrikes.Interceptor(trace, goal.Row) is { } blocker) StrikeBlocker(live, owner, goal, blocker, hero, pulledOut, occupantGoal);
        else if (occupantGoal is not null) Critter(live, owner, goal, occupantGoal, (int)distance, AreaHeroStrikes.ShotLine(trace, goal.Row), inBed: true, aimed: occupantGoal);
        else if (goal.Object is { } struck) Object(live, owner, goal, struck, (int)distance);
        else if (goal.Wall) Wall(live, owner, goal, goal.Row, (int)distance, false);
        else Critter(live, owner, goal, goal, (int)distance, AreaHeroStrikes.ShotLine(trace, goal.Row));
        return AreaHeroHitStep.Struck;
    }

    /// <summary>
    /// ARC-COMBAT-1942 (0x4B3170, SC16): the hero's blow on the scenery <paramref name="goal"/> targets, when it is a bed with an occupant: the occupant leaves the bed through the unseat 0x45F3A0 and is returned as the target of the
    /// blow, whose check carries -30 (TargetWasInBed). The goal keeps the bed, so the next blow strikes the empty bed. A press on an occupied bed never holds the bed (<see cref="AreaProjectileFlights.PressedSleeper"/>): only one that was empty at the press and taken before the blow comes here. ARC-COMBAT-2171: PulledOut says an occupant left the bed, whether or not the combat host has values for it
    /// (0x4B3170 keeps the -30 of a blow that struck something else on the line whenever the occupant was pulled out); Goal is the occupant's goal, null for any other target, and for an occupant the combat host has no values for, who stays pulled out
    /// while the bed takes the blow.
    /// </summary>
    private static (bool PulledOut, AreaHeroAttackGoal? Goal) BedOccupant(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal)
    {
        if (goal.Object is not { Row.Type: 3 } bed || live.AiBuilt?.HeroBlowOccupant(bed.Entity) is not { } occupant) return (false, null);
        if (live.Combat!.Target(owner, occupant) is { Dead: false, Build.Combat: { } combat } npc)
        {
            live.Log($"ARC-COMBAT-1942 bed-blow bed={bed.Entity} occupant={occupant}");
            return (true, new AreaHeroAttackGoal(npc, combat, goal.Aim));
        }
        live.Log($"ARC-COMBAT-1942 bed-blow bed={bed.Entity} occupant={occupant} has no combat values: the bed takes the blow");
        return (true, null);
    }

    /// <summary>ARC-COMBAT-012: the shot strikes the object that stopped the line of fire: an NPC through the critter attack (its own
    /// rolls), a door, window, container, scenery or trap through the object attack, and since ARC-COMBAT-015 a wall, which takes the
    /// shot and nothing else (ledger RH5); striking an NPC without combat values is not ready, and the goal ends without
    /// a hit. <paramref name="aimed"/>: what the attack event calls the aimed target, when it is not the goal's own (the occupant pulled out of the bed). A companion on the line is struck like any critter (ARC-COMBAT-2568, RH6). The goal's reach test (RH1) admits only a clear line, so a blocker shows up here only when the line changed after it.</summary>
    public static void StrikeBlocker(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, AreaObjectRecord blocker, CellCoord hero, bool inBed = false, AreaHeroAttackGoal? aimed = null)
    {
        var distance = (int)Distance(live, blocker, hero);
        var hit = AreaHeroStrikes.Blocker(live, owner, blocker);
        if (hit.Critter is { } npc)
        {
            live.Log($"ARC-COMBAT-012 line-of-fire strikes npc={npc.Entity} instead of {goal.Entity}");
            live.LineStruck(npc.Entity);
            // ARC-COMBAT-015: the shared check traces its own line, to the struck NPC (SC8).
            Critter(live, owner, goal, new AreaHeroAttackGoal(npc, npc.Build.Combat!, goal.Aim), distance, AreaHeroStrikes.ShotLine(LoggedLine(live, owner, hero, blocker), blocker), inBed, aimed);
            return;
        }
        if (hit.Object is { } struck)
        {
            live.Log($"ARC-COMBAT-012 line-of-fire strikes object={struck.Entity} instead of {goal.Entity}");
            live.LineStruck(struck.Entity);
            Object(live, owner, goal, struck, distance, aimed ?? goal);
            return;
        }
        if (hit.Kind == AreaHeroBlockerKind.Wall) { Wall(live, owner, goal, blocker, distance, true, aimed); return; }
        goal.Stop = true;
        live.Notice = $"the line of fire stops at {(live.IsCompanion(blocker.Key) ? "a companion without combat values" : $"an object of type {blocker.Type}")}: striking it is not ready";
        live.Log($"ARC-COMBAT-012 line-of-fire stopped type={blocker.Type} (not ready)");
        live.RefreshStatus();
    }

    /// <summary>ARC-COMBAT-008: the hit on an object at the action frame, through the session. <paramref name="blocked"/>: the aimed target, when the object struck stopped the line of fire to it.</summary>
    public static void Object(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, AreaObjectAttackTarget target, int distance, AreaHeroAttackGoal? blocked = null)
    {
        // ARC-COMBAT-011: the object as it is now, its use script's trap included (a use may have changed the script).
        if (live.ObjectTargets?.Target(owner, target.Row.Key, live.Trapped) is { Refusal: null } now) target = now;
        // ARC-COMBAT-016: with a projectile art the shot flies and strikes on arrival (ledger PF1).
        var flight = live.ShotFlight(owner.QueryHeroAttack());
        var struckEntity = target.Entity;
        var weaponBefore = live.WeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        var strikeWeapon = AreaStrikeWeapon.OfHero(owner, weaponBefore);
        var noise = live.WeaponNoise(owner);
        var result = owner.AttackObject(owner.Version, target.Attack(distance, goal.Aim, live.Combat?.HeroWornNow(owner, live.KitDurability)) with
        {
            // ARC-DEV-261 (GT198): the struck object's taking-damage script, with the hero as the attacker.
            TakingDamage = () => live.TakingDamageGoesOn(struckEntity, SessionSpellCaster.Hero),
            HitScripts = live.HeroHitScripts(struckEntity), ArmourScripts = live.HeroArmourScripts(struckEntity),
            DropMap = live.DropMap(), Flight = flight is not null,
            // ARC-COMBAT-017: a weapon that "default throws" leaves the hand and flies (ledger RH2).
            Throw = flight is null ? null : live.HeroThrow(goal),
        });
        Settle(live, goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        AreaHeroAttackEvents.ObjectBlow(live, result, AreaHeroAttackEvents.ObjectId(live, target.Row.Key, target.Entity), blocked, noise);
        if (result.Shot is { } shot)
        {
            // ARC-COMBAT-018: a bow at expert shoots two projectiles on the same line.
            foreach (var projectile in result.Shots) Launch(live, goal, projectile, flight!.Value, result.Resolution!, target.Row, null, target, null, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            if (result.Life is null) { live.ShotPending(null); return; }
        }
        // A blocker the line of fire struck instead (ARC-COMBAT-012) does not end the goal on the clicked target when it breaks.
        if (target.Row.Key == goal.Row.Key)
            goal.Broke = result.Object?.Broken == true || result.Item?.Break is Arcanum.Simulation.Items.ItemBreakStep.Broken or Arcanum.Simulation.Items.ItemBreakStep.Deleted;
        // ARC-DEV-260: a ranged weapon with no missile art resolves at once but is still a ranged attack (its trap has no triggerer, OD4).
        live.ObjectStruck(goal, target, result, RangedPath(owner.QueryHeroAttack()), strikeWeapon);
    }

    /// <summary>
    /// ARC-COMBAT-015, ARC-COMBAT-1941: the hit on a wall, the one the line of fire struck instead of the target (<paramref name="byLine"/>) or the one the click's goal targets: the session's wall attack, which takes nothing from the wall (OD1)
    /// and spends the weapon's ammunition, the throw and the wear as any attack does. The weapon's hit scripts and the wall's taking-damage script run as for any struck object (ARC-COMBAT-1973, RH5).
    /// </summary>
    public static void Wall(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, AreaObjectRecord wall, int distance, bool byLine, AreaHeroAttackGoal? aimed = null)
    {
        live.Log(byLine ? $"ARC-COMBAT-015 line-of-fire strikes wall={wall.Key.Kind}:{wall.Key.SourceIndex} instead of {goal.Entity}" : $"ARC-COMBAT-1941 wall-attack target={goal.Entity}");
        if (byLine) live.LineStruck(AreaHeroAttackGoal.WallFloaterId(wall));
        var flight = live.ShotFlight(owner.QueryHeroAttack());
        var weaponBefore = live.WeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        var strikeWeapon = AreaStrikeWeapon.OfHero(owner, weaponBefore);
        var noise = live.WeaponNoise(owner);
        var result = owner.AttackObject(owner.Version, new SessionObjectAttack
        {
            Wall = true, Aim = goal.Aim, Distance = distance, HeroWorn = live.Combat?.HeroWornNow(owner, live.KitDurability), DropMap = live.DropMap(),
            // ARC-COMBAT-016: the projectile flies to the wall and strikes it on arrival.
            Flight = flight is not null, Throw = flight is null ? null : live.HeroThrow(goal),
            // ARC-COMBAT-1973 (RH5): the weapon's hit scripts (7, 34) with the wall as the extra object and the wall's taking-damage script (23), as for any struck object.
            TakingDamage = () => live.TakingDamageGoesOn(AreaUseScriptHost.EntityId(wall), SessionSpellCaster.Hero),
            HitScripts = live.HeroHitScripts(AreaUseScriptHost.EntityId(wall)), ArmourScripts = live.HeroArmourScripts(AreaUseScriptHost.EntityId(wall)),
        });
        Settle(live, goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        // The event of the wall itself ends at once (0x4A9650 leaves for a wall); only the target it stood before can be told of.
        if (byLine) AreaHeroAttackEvents.ObjectBlow(live, result, AreaUseScriptHost.EntityId(wall), aimed ?? goal, noise);
        // ARC-COMBAT-1738: a wall takes the same re-wields (a worn-out weapon, no ammunition) as any struck object.
        live.WallRewield(wall, result);
        if (result.Shot is { } shot)
        {
            foreach (var projectile in result.Shots) Launch(live, goal, projectile, flight!.Value, result.Resolution!, wall, null, null, null, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            if (result.Life is null) { live.ShotPending(null); return; }
        }
        live.WallStruck(wall, result, byLine, strikeWeapon);
    }

    /// <summary>The hit on an NPC through the session: <paramref name="struck"/> is the NPC hit (the goal's own target, or the one the
    /// line of fire struck instead), <paramref name="goal"/> the goal whose count and end it sets, <paramref name="aimed"/> what the attack event calls the aimed target (the goal's when null; the occupant pulled out of a bed, which the attack record names in both target slots, SC16).</summary>
    public static void Critter(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, AreaHeroAttackGoal struck, int distance, SessionLineOfFire? line, bool inBed = false, AreaHeroAttackGoal? aimed = null)
    {
        // ARC-COMBAT-016: with a projectile art the shot flies and strikes on arrival (ledger PF1).
        var flight = live.ShotFlight(owner.QueryHeroAttack());
        var noise = live.WeaponNoise(owner);
        // ARC-COMBAT-017: a weapon that "default throws" leaves the hand and flies (ledger RH2).
        var weaponBefore = live.WeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        var strikeWeapon = AreaStrikeWeapon.OfHero(owner, weaponBefore);
        live.BeforeCritterStrike(owner);
        var request = AreaHeroAttackRequests.Critter(live, owner, struck.Target!, struck.Aim, distance, line, inBed);
        // The attack event of a blow that does not fly comes after the ammunition test and before the check (0x4B3170), and takes a sleeper out of its bed.
        if (flight is null && !owner.HeroLacksAmmunition && struck.Entity == (aimed ?? goal).Entity && live.AiBuilt is { } ai) request = request with { Backstab = ai.WokenBeforeHeroCheck(struck.Entity, request.Backstab) };
        var result = owner.AttackCritter(owner.Version, request with
        {
            Flight = flight is not null, Throw = flight is null ? null : live.HeroThrow(goal), TargetWasInBed = inBed,
        });
        goal.Attacks++;
        // ARC-WORLD-092: the attack event of a resolved attack: the victim (and the witnesses of the noise) react.
        // ARC-COMBAT-1930 (0x4B3170, PF1, PF5, VCG9): a shot that flies sends no event at the shot; the projectile's end alerts only what it strikes. A shot decided a hit raises it here for the aimed critter (the arrival's time is the
        // accepted deviation A), one decided a miss never strikes its aimed target and raises none (a stray it meets is alerted at the strike). An attack that does not fly raises it, hit or miss. The weapon's loudness rides on it (0x4B2810).
        if (result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None
            && (result.Shot is null || result.Resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit))
        {
            // ARC-COMBAT-2164 (EX15, 0x4B3170): an attack that does not fly and struck a line-of-fire blocker notifies the aimed critter in the Original setting, the blocker (accidental) in Steamwoven.
            if (result.Shot is null && struck.Entity != (aimed ?? goal).Entity) live.AiBuilt?.HeroBlockerAttacked(AreaHeroAttackEvents.IdOf(live, aimed ?? goal), struck.Entity, noise);
            // A thrown weapon tells at the strike, as any thrown item (AreaProjectileFlights.ThrownItemStrikes).
            else if (result.Shot is not { } flown || owner.QueryThrownShot(flown) is null) live.AiBuilt?.HeroAttacked(struck.Entity, noise);
        }
        // A refused attack, or one the resolver refused, ends the goal: repeating it would refuse again.
        goal.Stop = result.Disposition == GameSessionDisposition.Rejected || result.Resolution?.Refusal is { } refusal && refusal != AttackRefusal.None;
        Swing(live, goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        if (result.Shot is { } shot)
        {
            // ARC-COMBAT-018: a bow at expert shoots two projectiles on the same line; a missed throw flies to its scattered tile.
            foreach (var projectile in result.Shots) Launch(live, goal, projectile, flight!.Value, result.Resolution!, struck.Row, struck, null, result.Scatter, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            // A critical miss turned on the hero at the shot; anything else waits for the strike.
            if (result.Life is null) { live.ShotPending(result); return; }
        }
        // ARC-AI-1639: the attack's end calls the taunt (0x4B6B90) only for an attack without a flight: a shot or a throw has record bit 0x200 and 0x4B3170 skips the call (a default-throw weapon has weapon type 3).
        live.CritterStruck(struck, result, selfHitReachesTaunt: result.Shot is null, strikeWeapon);
    }

    private static void Settle(IHeroStrikeLive live, AreaHeroAttackGoal goal, GameSessionDisposition disposition, AttackRefusal? refusal, int? weapon)
    {
        goal.Attacks++;
        goal.Stop = disposition == GameSessionDisposition.Rejected || refusal is { } value && value != AttackRefusal.None;
        Swing(live, goal, disposition, refusal, weapon);
    }

    private static void Swing(IHeroStrikeLive live, AreaHeroAttackGoal goal, GameSessionDisposition disposition, AttackRefusal? refusal, int? weapon)
    {
        if (disposition != GameSessionDisposition.Rejected && refusal is null or AttackRefusal.None) live.Swung(goal, weapon);
    }

    /// <summary>ARC-COMBAT-016: the session's shot leaves the hero's tile for the goal target's tile (the destination stays the target's tile after a line-of-fire redirect, ledger PF2); ARC-COMBAT-018: a missed throw flies to its
    /// <paramref name="scatter"/> tile without a target.</summary>
    private static void Launch(IHeroStrikeLive live, AreaHeroAttackGoal goal, SessionShot shot, (int Art, int Range) weapon, AttackResolution resolution, AreaObjectRecord target,
        AreaHeroAttackGoal? critter, AreaObjectAttackTarget? thing, CellCoord? scatter, int? weaponPrototype) =>
        live.Flights.FlyHeroShot(shot, scatter ?? goal.Tile, unchecked((uint)weapon.Art), false, weapon.Range,
            resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit, target, critter is null ? null : new HeroShotCritter(critter.Target!, critter.Aim), thing, scatter is not null, weaponPrototype: weaponPrototype);
}

/// <summary>The attack goal's steps of the goal table (18 and 19, ARC-DEV-181): the reach test, the target's state, the approach and the repeat.</summary>
public static class AreaHeroAttackSteps
{
    /// <summary>Steamwoven's cap of the approach walks one click makes.</summary>
    public const int Approaches = 3;

    /// <summary>
    /// ARC-COMBAT-015: the attack goal's reach test (0x429960, ledger EX8, RH1) from the world cell <paramref name="from"/>: the target within the weapon's reach and a clear shot (<see cref="LineOfFireRules.InReach{TObject}"/>: the line's
    /// cost below 26 and nothing but the target stopping it), for every weapon, a melee one next to its target too. A map without a line-of-fire view tests the reach alone.
    /// </summary>
    // A target next to the hero is read as the Original setting reads it (owner decision 2026-10-28, LineOfFireRules.ReachTrace): the reach test, the redirect and the check read the same line.
    public static bool InReach(IProjectileLive live, GameSessionOwner owner, AreaObjectRecord target, CellCoord from, SessionHeroAttack hero) =>
        InReach(live, owner, target, from, hero, live.HeroLineOfFire);

    /// <summary>The same test over a given map, asked only within reach.</summary>
    internal static bool InReach(IProjectileLive live, GameSessionOwner owner, AreaObjectRecord target, CellCoord from, SessionHeroAttack hero, Func<AreaLineOfFire?> map)
    {
        var reach = AreaHeroBlows.Reach(hero);
        var distance = AreaHeroBlows.Distance(live, target, from);
        if (distance > reach) return false;
        if (AreaHeroStrikes.Trace(live, owner, from, target, map()) is not { } trace) return true;
        // The original compares object handles: the blocker is the target when it is the same row.
        return LineOfFireRules.InReach((int)distance, reach, trace, trace.Blocker is { } blocker && blocker.Key == target.Key ? blocker : target);
    }

    /// <summary>The goal's target tile and whether it is dead or broken. An object stays a target while the session draws it and the last hit did not break it (ARC-COMBAT-008).</summary>
    public static AiHeroAttackTarget Target(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal)
    {
        var tile = live.NpcCell(goal.Row);
        var now = goal.Combat is null ? null : live.TargetOf(goal.Row.Key);
        var dead = !goal.Wall && (goal.Combat is null ? goal.Broke || live.ObjectTargets?.Target(owner, goal.Row.Key) is null
            : now?.Dead != false || owner.QueryLife(goal.Combat.Target).View?.Status.IsDead != false);
        return new(tile, dead);
    }

    /// <summary>Why no attack can start now; null when it can.</summary>
    public static string? Refusal(GameSessionOwner owner)
    {
        var hero = owner.QueryHeroAttack();
        if (hero is null) return "needs a hero (start with --hero)";
        if (!hero.Supported) return $"a {hero.Skill} weapon cannot attack yet";
        // ARC-COMBAT-019: no attack starts while the hero's boomerang is away (0x434B00).
        return owner.QueryBoomerangInFlight() ? "the boomerang is still in flight" : null;
    }

    /// <summary>
    /// ARC-WORLD-073: the cell the attack's approach walks to, as the original's (ledger AP1–AP4, 0x4280D0): the shared request's route to
    /// the target's own tile with flag 0x1 and the walk's first budget, one step short of it, over the PC's steps with living critters
    /// blocking in and out of combat mode (the approach never sets the request's flag 0x10); null when it has no route (the attack ends).
    /// The cell is reachable by construction; the weapon's reach is tested when the walk ends (the ranged walk goes to the same cell).
    /// </summary>
    public static CellCoord? ApproachCell(AreaGridSession session, long worldX, long worldY) => ApproachCell(session, session.State.CommittedCell, worldX, worldY);

    /// <inheritdoc cref="ApproachCell(AreaGridSession, long, long)"/>
    /// <param name="from">The chart cell the walk would begin on.</param>
    internal static CellCoord? ApproachCell(AreaGridSession session, CellCoord from, long worldX, long worldY)
    {
        var routes = new AreaRouteSource(session.Snapshot, session.Chart, session.Occupancy, () => session.Portals?.Invoke(), knownTraps: session.KnownTraps, fires: session.Fires);
        var target = session.Chart.ToChart(new(worldX, worldY));
        return RoutePlanner.PlanApproach(routes, from, target) is { Outcome: RouteOutcome.Found } plan ? plan.Target : null;
    }

    /// <summary>The approach of the attack goal: the chart cell to walk to, or why there is none. <see cref="Shift"/> says the click had Shift (no walk at all, ARC-DEV-270).</summary>
    public readonly record struct Approach(CellCoord? Cell, string? Blocked, bool Shift, long Distance);

    public static Approach Plan(IHeroStrikeLive live, AreaGridSession grid, AreaHeroAttackGoal goal, SessionHeroAttack hero)
    {
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        var distance = AreaHeroBlows.Distance(live, goal.Row, new(checked((int)cell.X), checked((int)cell.Y)));
        var close = distance <= AreaHeroBlows.Reach(hero);
        var at = live.NpcCell(goal.Row);
        // ARC-DEV-270: a Shift click walks no approach (run flag 0x100): the swing is from where the hero stands, or the attack ends.
        if (goal.NoWalk) return new(null, $"Shift: the target is not in reach from here ({distance} cells)", true, distance);
        if (goal.Approaches >= Approaches) return new(null, close ? "no clear shot at the target" : $"the target stays {distance} cells away", false, distance);
        // A new walk tests the clear shot afresh (the memo of the last walk's cell is stale after a repeat or a target that moved).
        goal.ClearShotStop = false; goal.TestedCell = null;
        if (ApproachCell(grid, at.X, at.Y) is not { } approach) return new(null, close ? "no clear shot at the target and no approach" : $"the target is {distance} cells away and no route reaches it", false, distance);
        goal.Approaches++;
        return new(approach, null, false, distance);
    }

    /// <summary>
    /// ARC-COMBAT-015 (EX9): on the ranged path, Steamwoven stops the walk to the target at the first cell the hero commits to from which the reach test passes (the started step still ends at its cell centre); the Original setting
    /// (<see cref="CombatAnomalyProfile.RangedApproachSkipsClearShot"/>) walks on to the approach's tile, as the original's callback does while the attack is possible. Asked by the attack's walk at each <paramref name="cell"/> of the chart, the far walk of the route follower included; true when it first stops here.
    /// </summary>
    public static bool WalkInReach(IProjectileLive live, GameSessionOwner owner, AreaGridSession grid, AreaHeroAttackGoal goal, CellCoord cell, out bool firstStop)
    {
        firstStop = false;
        if (owner.Rules.Combat.RangedApproachSkipsClearShot || owner.QueryHeroAttack() is not { } hero || !AreaHeroBlows.RangedPath(hero)) return false;
        if (goal.TestedCell == cell) return goal.ClearShotStop;
        goal.TestedCell = cell;
        var world = grid.Chart.ToWorld(cell);
        if (!InReach(live, owner, goal.Row, new(checked((int)world.X), checked((int)world.Y)), hero)) return false;
        goal.ClearShotStop = true;
        firstStop = true;
        return true;
    }

    /// <summary>
    /// The test of a swing that may fire on (ledger R6797-1, R6797-4): real time, the weapon the swing began with still wielded and supplied, a hero that can act, a target neither gone nor dead, and past an object in the line
    /// a way to the target. The auto-attack option is not asked: a bow, pistol or rifle fires on without it.
    /// </summary>
    public static bool FiresOn(IHeroStrikeLive live, GameSessionOwner owner, AreaGridSession grid, AreaHeroAttackGoal goal)
    {
        if (goal.Stop || WieldedWeapon(owner) != goal.SwingWeapon) return false;
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        var hero = new CellCoord(checked((int)cell.X), checked((int)cell.Y));
        var foreign = AreaHeroStrikes.Interceptor(AreaHeroStrikes.Trace(live, owner, hero, goal.Row), goal.Row) is not null;
        var at = live.NpcCell(goal.Row);
        return RealTimeCombatRules.FiresOn(owner.QueryCombatRound() is not null, !owner.HeroLacksAmmunition, backingOff: false, AiExecutorRules.AttackPossible(new(
            AttackerInactive: owner.QueryHeroLife() is not { Status.IsActive: true }, BodyOfAir: AreaSpellHolds.HeroForms(owner).BodyOfAir, TargetDead: Target(live, owner, goal).Dead, ForeignBlocker: foreign,
            NoPathToTarget: foreign && (AreaHeroBlows.Distance(live, goal.Row, hero) <= 1 || ApproachCell(grid, at.X, at.Y) is null))));
    }

    /// <summary>The entity of the weapon the hero wields; null for bare hands.</summary>
    public static string? WieldedWeapon(GameSessionOwner owner) =>
        owner.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.Entity;

    /// <summary>The repeat test (0x429760, RT7) after the swing: a hero in combat mode with the auto-attack option outside a round, whose target is still there, attacks again.</summary>
    public static bool Repeats(IHeroStrikeLive live, GameSessionOwner owner, AreaHeroAttackGoal goal, bool inCombatMode, bool autoAttack)
    {
        var known = Target(live, owner, goal);
        return !goal.Stop && RealTimeCombatRules.Repeats(new(inCombatMode, true, autoAttack,
            owner.QueryCombatRound() is not null, false, known is { Dead: true }, false, false, false, owner.QueryBoomerangInFlight()));
    }
}

/// <summary>What a combat-mode Alt click on an object or a wall does.</summary>
public enum AreaHeroObjectClickKind
{
    /// <summary>Not an attack click (no such object, or an item or trap).</summary>
    NotAttack,
    /// <summary>FA6: the hero cannot act.</summary>
    HeroCannotAct,
    /// <summary>A polymorphed hero's click on a container is refused silently.</summary>
    Silent,
    /// <summary>ARC-COMBAT-1943: the hero is in Body of Air (line 25).</summary>
    BodyOfAir,
    /// <summary>A "default throws" weapon throws at the object's location.</summary>
    DefaultThrow,
    /// <summary>The object refuses the attack (the refusal in <see cref="AreaHeroObjectClick.Target"/>).</summary>
    Refused,
    Attack,
}

public sealed record AreaHeroObjectClick(AreaHeroObjectClickKind Kind, AreaObjectAttackTarget? Target = null, AreaObjectRecord? Wall = null)
{
    /// <summary>The goal of an <see cref="AreaHeroObjectClickKind.Attack"/> click.</summary>
    public AreaHeroAttackGoal Goal(HitLocation? aim) => Target is not null ? new(Target, aim) : new(Wall!, aim);

    /// <summary>The entity the click's attack or throw names.</summary>
    public string Entity => Target?.Entity ?? AreaHeroAttackGoal.WallEntity(Wall!);

    /// <summary>
    /// ARC-COMBAT-008, ARC-COMBAT-1941 (VC62, ledger OD14): the Alt attack click on the object <paramref name="key"/> (an item on the ground is picked up and a trap walked to, as without combat mode; a wall has no damage baseline but takes the
    /// attack goal all the same). The order is the original's (0x54ED30): the hero's state, the polymorphed container, Body of Air, the default throw, the object's refusal.
    /// </summary>
    public static AreaHeroObjectClick Decide(IProjectileLive live, GameSessionOwner owner, AreaObjectKey key, bool bodyOfAir, bool polymorphed, bool takesDefaultThrow)
    {
        var target = live.ObjectTargets?.Target(owner, key, live.Trapped);
        var wall = target is null && live.Rows.FirstOrDefault(o => o.Key == key) is { Type: 0, WorldX: not null, WorldY: not null } row ? row : null;
        if (target is null && wall is null || target?.Kind is DamageableObjectKind.Item or DamageableObjectKind.Trap) return new(AreaHeroObjectClickKind.NotAttack);
        if (owner.QueryHeroLife() is not { Status.IsActive: true }) return new(AreaHeroObjectClickKind.HeroCannotAct);
        // ARC-COMBAT-1943 (0x54ED30): a polymorphed hero's click on a container is refused silently before the Alt attack; Body of Air then refuses every attack goal with line 25.
        if (target?.Kind == DamageableObjectKind.Container && polymorphed) return new(AreaHeroObjectClickKind.Silent);
        if (bodyOfAir) return new(AreaHeroObjectClickKind.BodyOfAir);
        // ARC-COMBAT-2735 (RH2, TW1): a "default throws" weapon throws at the object's location, never at the object (the attack start builds the throw goal for any attacker target).
        if (takesDefaultThrow) return new(AreaHeroObjectClickKind.DefaultThrow, target, wall);
        if (target?.Refusal is not null) return new(AreaHeroObjectClickKind.Refused, target, wall);
        return new(AreaHeroObjectClickKind.Attack, target, wall);
    }
}
