using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4552 (viewer rules slice S3 remainder (e), from the viewer's projectile and held-throw hosts): the hero's side of the projectiles: the throw of the held item, the flight of the hero's shot or thrown item,
/// its strike and the hero's response to a returned boomerang. The viewer and the quest kit call the same decisions through <see cref="IProjectileLive"/>.
/// </summary>
public sealed partial class AreaProjectileFlights
{
    /// <summary>The flights of the hero's shots that left (for the smoke and the headless tests).</summary>
    public readonly List<(SessionShot Shot, CellCoord From, CellCoord To, bool Hit)> HeroShotLaunches = [];

    /// <summary>
    /// The struck critter of a throw at the tile (ARC-COMBAT-2425, TW4 as corrected by TW10 and TW11): the line of fire's blocker when it is a living NPC with combat values (a blocker replaces the target, RA4),
    /// else the critter the press named (TT6: the object press stores the object as the goal's target), else none: a press on a tile stores a location only, and the line of fire never names the critter on
    /// the target's own tile. A companion is named so the throw can refuse it (NOT READY).
    /// </summary>
    public (AreaCombatTarget? Target, bool Companion)? HeroThrowStruck(GameSessionOwner owner, CellCoord from, CellCoord tile, AreaObjectKey? pressed)
    {
        (AreaCombatTarget? Target, bool Companion)? Critter(AreaObjectRecord row)
        {
            if (live.IsCompanion(row.Key)) return (null, true);
            return live.Combat?.Target(owner, row.Key) is { Dead: false, Build.Combat: not null } npc ? (npc, false) : null;
        }
        if (ThrowLineBlocker(owner, from, tile) is { } blocker)
            return blocker.Type is 15 or 16 ? Critter(blocker) : null;
        if (pressed is { } key && PressedRow(owner, key) is { Type: 15 or 16 } named && !live.CritterDead(owner, live.Map, named))
            return Critter(named);
        return null;
    }

    // The object that stops the hero's line of fire to the tile. The tile's own objects never do, but its walls and closed portals on the crossed edge do (R6465-3).
    private AreaObjectRecord? ThrowLineBlocker(GameSessionOwner owner, CellCoord from, CellCoord tile) =>
        from != tile && live.HeroLineOfFire() is { } map ? LineOfFireRules.Trace(from, 0, 0, tile, map, owner.Rules.Combat).Blocker : null;

    /// <summary>
    /// The object that is no critter a throw at the tile is launched at (ARC-COMBAT-6465; 0x54ED30, 0x42AB90, 0x4B3C00, 0x4B3170; ledger R6465-1 to R6465-3): the line of fire's blocker of any type, else the pressed object: a door, window, container,
    /// scenery, trap, or an item on the ground (which no line stops at). The dispatcher hits it without a roll. Null when a critter is the blocker or the press's object, for a press on a clear tile and for an object the session cannot damage (gone, a projectile).
    /// </summary>
    public AreaHeroBlocker? HeroThrowThing(GameSessionOwner owner, CellCoord from, CellCoord tile, AreaObjectKey? pressed)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var blocker = ThrowLineBlocker(owner, from, tile);
        if (blocker is null && pressed is { } on && LaidItem(on) is { } laid) return new(AreaHeroBlockerKind.Object, laid.Row, Object: laid);
        if ((blocker ?? (pressed is { } key ? PressedRow(owner, key) : null)) is not { Type: not (15 or 16) } row) return null;
        if (row.Type == 0) return new(AreaHeroBlockerKind.Wall, row);
        return live.ObjectTargets?.Target(owner, row.Key, live.Trapped) is { Refusal: null } thing ? new(AreaHeroBlockerKind.Object, row, Object: thing) : null;
    }

    /// <summary>The item on the ground a press names, on the cell it lies on now, whoever laid it there (ARC-COMBAT-6245; ledger R6245-3): the map's data, the hero, a script; null for anything else, an item in a junk pile, held or in flight.</summary>
    private AreaObjectAttackTarget? LaidItem(AreaObjectKey key) => live.CastMap is { } map
        && (map.IdOf(key) ?? (key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.MarkerSource ? key.ObjectIdSha256 : null)) is { } id ? map.LyingTarget(id) : null;

    /// <summary>The row a press on the shown map names: an item's where it lies now, else the map's own, else a critter's the session created there and has not destroyed (ARC-MAGIC-5630: it has no map row, the combat host reads it by its key; ledger TT6:
    /// the throw passes the pressed object on without asking what made it); null for any other key.</summary>
    public AreaObjectRecord? PressedRow(GameSessionOwner owner, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (LaidItem(key) is { } laid) return laid.Row;
        if (live.Rows.FirstOrDefault(row => row.Key == key) is { } drawn) return drawn;
        return key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source && live.Combat?.Target(owner, live.Map, key) is { } made
            && !AreaUseScriptHost.Destroyed(owner, live.Map, made.Entity) ? made.Row : null;
    }

    /// <summary>
    /// The refusals of a press with the held item <paramref name="item"/> that leave it unthrown, asked before the throw goal starts (and before a turn-based round charges its points): a companion on the tile
    /// (NOT READY), an item whose facts do not read, a wielded boomerang still away, a hero that cannot act.
    /// </summary>
    public AreaHeroThrowRefusal ThrowStartRefusal(string item, CellCoord tile, AreaObjectKey? pressed)
    {
        var owner = live.Session!;
        if (HeroThrowStruck(owner, live.HeroCell!.Value, tile, pressed) is { Companion: true }) return AreaHeroThrowRefusal.Companion;
        if (live.Inventory!.GridMoveItem(owner, item, live.KitGridMove) is null) return AreaHeroThrowRefusal.NoFacts;
        if (owner.QueryBoomerangInFlight() && owner.QueryEquipment().Worn.Any(w => w.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && w.Entity == item)) return AreaHeroThrowRefusal.InFlight;
        return owner.QueryHeroLife() is not { Status.IsActive: true } ? AreaHeroThrowRefusal.CannotAct : AreaHeroThrowRefusal.None;
    }

    /// <summary>The prototype number of the item the hero throws when it is a weapon object (ledger RH10: the weapon list is read only for a weapon), else null. Asked before the throw: the item leaves the hero with it.</summary>
    public static int? ThrownWeaponPrototype(GameSessionOwner owner, string item)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (item == SessionHeroGrid.GoldEntity) return null;
        var kind = owner.QueryHeroKit().FirstOrDefault(held => held.Entity == item) is { Entity: not null } kit ? kit.Kind
            : owner.QueryPcInventory().FirstOrDefault(held => held.Entity == item) is { Entity: not null } taken ? taken.Kind
            : owner.QueryMadeItems().FirstOrDefault(held => held.Entity == item) is { Entity: not null } made ? made.Kind
            : owner.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == item)?.Kind ?? owner.QueryPrototypeItemKind(item);
        return kind is { Type: SessionItemType.Weapon } weapon ? weapon.Prototype : null;
    }

    /// <summary>The steps a flight takes in one tick for the weapon of prototype <paramref name="weaponPrototype"/> (null when the flight's weapon is no weapon object): the weapon list's <c>Proj Speed:</c> (ledger RH10, PF4), 4 for none.</summary>
    public static int FlightSteps(int? weaponPrototype, Arcanum.Data.Magic.SpellEyeCandyTable? weapons) =>
        weaponPrototype is { } prototype && WeaponHitEffectRules.Index(prototype, WeaponHitEffectRules.Projectile) is { } index && weapons is { } list
            ? WeaponHitEffectRules.StepsPerTick(list.At(index).ProjectileSpeed) : ProjectileRules.DefaultStepsPerTick;

    /// <summary>
    /// The session's throw of the held item (TT2 → <see cref="GameSessionOwner.ThrowHeroItem"/>): the struck critter is <see cref="HeroThrowStruck"/>'s; a companion named is NOT READY (the item stays). Nothing flies yet
    /// (<see cref="LaunchHeroThrow"/>).
    /// </summary>
    public AreaHeroThrowOutcome ThrowHeroItem(AreaHeroThrow ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var owner = live.Session!;
        var (refusal, request, aimed, thing, wearable, locationLine) = AskThrow(owner, ask);
        if (request is null) return new(refusal, null, null, null, null, 1);
        var facts = request.Facts;
        var range = owner.QueryHeroThrowRange(ask.Item, ask.Count) ?? 1;
        var result = owner.ThrowHeroItem(owner.Version, request);
        // A struck critter that died meanwhile refuses the attack: the original's press throws at the location anyway.
        if (aimed is not null && result.Disposition == GameSessionDisposition.NoChange && owner.QueryHeroLife() is { Status.IsActive: true })
        {
            aimed = null;
            result = owner.ThrowHeroItem(owner.Version, request with { Struck = null, StruckCell = null, StruckWorn = null, LineOfFire = locationLine });
        }
        // ARC-COMBAT-1955: the scripts ran, the session threw at the location itself because the struck critter refused: no struck critter is left.
        if (aimed is not null && result.AtLocation) aimed = null;
        return new(AreaHeroThrowRefusal.None, result, aimed, facts, wearable, range) { Thing = result.AtLocation ? null : thing };
    }

    /// <summary>
    /// How likely that throw hits what it would be launched at now, or why it is not made (<see cref="ActionChances.Throw"/>); nothing is thrown, spent or drawn. Null when there is nothing to tell: a thing is always hit, and the
    /// Original rules tell no chance.
    /// </summary>
    public SessionActionChance? ThrowChance(AreaHeroThrow ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return live.Session is { } owner && live.HeroCell is not null && AskThrow(owner, ask).Request is { } request ? owner.Chances.Throw(request) : null;
    }

    // What the session is asked for a throw, and what it would strike; without a request the throw is refused here.
    private (AreaHeroThrowRefusal Refusal, SessionHeroThrow? Request, AreaCombatTarget? Aimed, AreaHeroBlocker? Thing, SessionWearableItem? Wearable, SessionLineOfFire LocationLine) AskThrow(GameSessionOwner owner, AreaHeroThrow ask)
    {
        var from = live.HeroCell!.Value;
        var struck = HeroThrowStruck(owner, from, ask.Tile, ask.Pressed);
        if (struck is { Companion: true }) return (AreaHeroThrowRefusal.Companion, null, null, null, null, default);
        var inventory = live.Inventory!;
        if (inventory.GridMoveItem(owner, ask.Item, live.KitGridMove) is not { } facts) return (AreaHeroThrowRefusal.NoFacts, null, null, null, null, default);
        var wearable = inventory.Wearable(owner, ask.Item, live.KitWear);
        var request = new SessionHeroThrow(ask.Item, facts, ask.Tile)
        {
            Count = ask.Count, SplitKind = ask.StackKind, ObjectPress = ask.Pressed is not null,
            Combat = wearable?.Item, Throwable = wearable?.Throwable == true,
            HeroWorn = live.Combat?.HeroWornNow(owner, live.KitDurability), DropMap = live.DropMap(), ItemTriggers = live.ItemTriggers(),
            // ARC-COMBAT-1955: the removal's and the throw script (point 6) of the item run through the shown map's item script host.
            Scripts = inventory.ItemScripts(owner),
            // ARC-SCRIPT-2828: the worn armour's critical-hit scripts on a critical self-hit of the throw at a location (a struck critter's hit lands through LandShot).
            ArmourScripts = live.HeroArmourScripts(SessionSpellCaster.Hero),
        };
        var aimed = struck?.Target;
        if (aimed is not null)
        {
            var cell = live.NpcCell(aimed.Row);
            request = request with
            {
                Struck = aimed.Build.Combat, StruckCell = cell, StruckLight = live.CellLight(cell.X, cell.Y), StruckWorn = live.Combat!.WornItems(owner, aimed.Entity),
                LineOfFire = HeroShotLine(owner, from, aimed.Row),
            };
        }
        // An object that is no critter, pressed or on the line, is hit without a roll.
        var thing = aimed is null ? HeroThrowThing(owner, from, ask.Tile, ask.Pressed) : null;
        if (thing is not null) request = request with { StruckObject = thing.Thrown };
        // ARC-COMBAT-2435 (TW11): a throw that names no critter rolls as a throw at the location: the light of the tile and the line of fire's cost are its terms (the blocker, if any, is no living critter, or it would be the struck one); the line
        // also serves a throw that falls back to the location after its scripts ran.
        var locationLine = new SessionLineOfFire(from != ask.Tile && live.HeroLineOfFire() is { } lineMap ? Math.Min(LineOfFireRules.Trace(from, 0, 0, ask.Tile, lineMap, owner.Rules.Combat).Cost, AttackResolver.MaxMagnitude) : 0, false);
        request = request with { TargetLight = live.CellLight(ask.Tile.X, ask.Tile.Y) };
        if (aimed is null) request = request with { LineOfFire = locationLine };
        return (AreaHeroThrowRefusal.None, request, aimed, thing, wearable, locationLine);
    }

    /// <summary>The line of fire from <paramref name="from"/> to <paramref name="target"/> as a shot reads it (its cost and whether another object blocks, ledger RA4); null without a line-of-fire map.</summary>
    private SessionLineOfFire? HeroShotLine(GameSessionOwner owner, CellCoord from, AreaObjectRecord target) =>
        AreaHeroStrikes.ShotLine(AreaHeroStrikes.Trace(live, owner, from, target), target);

    /// <summary>
    /// What follows a throw the session took and did not refuse: the aimed critter's alert for a hit that does not fly, the flight of each shot, and the reaction to a critical miss. <paramref name="art"/> is the thrown item's
    /// projectile art (<paramref name="unfaced"/> for an item's own art).
    /// </summary>
    public void LaunchHeroThrow(AreaHeroThrow ask, AreaHeroThrowOutcome thrown, uint? art, bool unfaced, int? weaponPrototype)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(thrown);
        var result = thrown.Result!;
        var aimed = thrown.Aimed;
        var hit = thrown.Hit;
        var owner = live.Session!;
        // ARC-COMBAT-1930 (0x4B3170, PF1, PF5, VCG9): a throw sends no attack event at the throw; the projectile's end alerts only the object it strikes (ThrownItemStrikes), and a throw decided a miss never strikes its aimed target. A hit
        // with no flight of its own raises it here for the aimed critter, with the thrown item's loudness as a weapon (0x4B2810).
        if (aimed is not null && hit && result.Shots.Count == 0 && result.Attack?.Resolution?.Refusal == AttackRefusal.None)
            live.AiBuilt?.HeroAttacked(aimed.Entity, live.Inventory?.WeaponNoise(owner, ask.Item, live.KitDurability) ?? Loudness.Normal);
        foreach (var shot in result.Shots)
            // ARC-COMBAT-2435: a hit with no struck critter flies to its tile and strikes nothing (the targetless hit shot, ProjectileRules.Cross); a miss flies toward its scattered tile and strikes what it passes.
            FlyHeroShot(shot, result.Destination ?? ask.Tile, art, unfaced, thrown.Range, hit, aimed?.Row ?? thrown.Thing?.Row ?? HeroRow,
                aimed is null ? null : new HeroShotCritter(aimed, null), thrown.Thing?.Object, result.Destination is not null,
                sizeArc: thrown.Facts!.Kind.Type != SessionItemType.Weapon, weaponPrototype: weaponPrototype);
    }

    /// <summary>What a throw resolves at once, after the host has said what it threw: the aimed critter's attack with no flight, or a critical miss on it.</summary>
    public void ResolveHeroThrow(AreaHeroThrow ask, AreaHeroThrowOutcome thrown, int? weaponPrototype)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(thrown);
        var result = thrown.Result!;
        // A critical miss's result is the attack's at once (ARC-COMBAT-2979: it hurts nobody); a strike waits for the flight. ARC-AI-1639: a held throw has weapon kind none for the self-hit taunt.
        if (thrown.Aimed is { } aimed && result.Attack is { } attack && (result.Shots.Count == 0 || attack.Life is not null)) live.CritterHit(aimed, attack, aimed: true, selfHitReachesTaunt: false, ValueTuple.Create(weaponPrototype), null);
    }

    /// <summary>The entity a save keeps for a projectile's row: the hero's <c>pc</c>, an NPC's or item's of the shown map, a carried companion's or created critter's, an attackable object's; null for a row the session names by no entity (a wall).</summary>
    public string? RowEntity(AreaObjectRecord row)
    {
        if (row.Key == HeroRow.Key) return AiSchedulerRules.Pc;
        if (live.MapRows is { } map && map.TryGetEntity(row.Key, out var entity)) return entity;
        // ARC-MAGIC-5631, ARC-COMBAT-5823: a companion carried here and a critter the session created have no map row; the one lookup names them (CritterRow reads them back).
        if (row.Type is 15 or 16 && live.Session is { } owner && live.Combat?.Known(owner, live.Map).CritterOf(row.Key) is { } known) return known;
        // An item on the ground that is no row of the shown map: a made one, one of another map.
        if (row.Type is >= 5 and <= 14) return AreaUseScriptHost.EntityId(row);
        return live.ObjectTargets?.EntityOfKey(row.Key);
    }

    /// <summary>
    /// The flight of one shot of the hero from its cell to <paramref name="destination"/> (ARC-UI-063: the inventory throw's too). <paramref name="art"/> is faced in the flight's direction (an item art stays as it
    /// is, PF14: the rotation setter leaves it); an art without a facing rule (a kit item's art, <paramref name="unfacedArt"/>) flies unfaced. <paramref name="sizeArc"/> draws a thrown item that is not a weapon on
    /// PF11's size arc. A <paramref name="targetless"/> shot (a scatter, or a throw at a location) flies free from the start and ends on leaving its destination. ARC-DEV-140: the projectile is a created object whose
    /// run, goal 36, builds the line itself; a shot whose destination is its own tile pops at once (no flight).
    /// </summary>
    public void FlyHeroShot(SessionShot shot, CellCoord destination, uint? art, bool unfacedArt, int range, bool hit, AreaObjectRecord target,
        HeroShotCritter? critter, AreaObjectAttackTarget? obj, bool targetless, bool sizeArc = false, int? weaponPrototype = null)
    {
        if (live.Session is not { } owner || live.HeroCell is not { } start) return;
        var thrown = owner.QueryThrownShot(shot);
        // ARC-COMBAT-2979: a critical miss's shot has the hero's own tile as its destination and passes nothing.
        if (owner.QueryShotTurnedBack(shot)) (destination, targetless) = (start, true);
        var direction = ProjectileRules.Direction(start, destination);
        var faced = art is { } raw ? ProjectileRules.FacedArt(raw, direction) ?? (unfacedArt ? raw : null) : null;
        var projectile = new AreaProjectile
        {
            Shot = shot, Owner = owner, Map = live.Map, Target = target, TargetSeen = live.LiveCell(owner, target), Critter = critter, Object = obj, Destination = destination, Art = faced,
            Flight = new(start, start, [(0, 0)], 1, start, 0, 0, 0), State = new(hit, targetless, thrown?.Range ?? range), Thrown = thrown,
            Targetless = targetless, Returns = owner.QueryShotReturns(shot), SizeArc = sizeArc, StepsPerTick = live.WeaponFlightSteps(weaponPrototype), Weapon = ValueTuple.Create(weaponPrototype),
            Launched = new(RowEntity(target), critter is not null, critter is null && obj is not null, null, null),
        };
        if (!live.Host().Launch(projectile, start, critter?.Target.Entity ?? obj?.Entity))
        {
            live.Log($"ARC-DEV-140 projectile-not-launched shot={shot.Id}");
            return;
        }
        HeroShotLaunches.Add((shot, start, destination, hit));
        live.Notice = $"the shot flies ({(hit ? "it will hit" : owner.QueryShotTurnedBack(shot) ? "a critical miss" : !targetless ? "it missed" : "it missed and scatters")})";
        live.Log($"ARC-COMBAT-016 projectile-launch shot={shot.Id} entity={projectile.Entity} target={target.Key.Kind}:{target.Key.SourceIndex} hit={hit} from={start.X},{start.Y}"
            + $" to={destination.X},{destination.Y} direction={direction} art={(faced is { } a ? $"0x{a:X8}" : "none")}"
            + (thrown is { } t ? $" thrown={t.Item} range={t.Range}" : "") + (targetless ? " scattered" : "")
            + (owner.QueryShotReturns(shot) ? $" boomerang range={range}" : ""));
        live.FlightPace(projectile.StepsPerTick);
        live.BodiesChanged();
    }

    /// <summary>The struck object takes the hero's shot through the session: an NPC with combat values (<see cref="GameSessionOwner.LandShot"/>), a door, window, container, scenery or trap
    /// (<see cref="GameSessionOwner.LandShotOnObject"/>), a wall; a companion or an NPC without combat values is not ready (the shot ends without a strike). ARC-COMBAT-017: a thrown item lands on the tile left
    /// and runs its hit script before the damage step (<see cref="LandBeforeDamage"/>; PF8, 0x4B2F60). ARC-DEV-140 (B14): the projectile's item then attacks the struck object's tile (0x4CBDB0, PF8, PF10): a grenade's own item spell goes
    /// off there. A boomerang turns back instead of ending.</summary>
    private ProjectileCrossResult HeroStrike(AreaProjectile projectile, ProjectileStrikeKind kind, AreaObjectRecord struck)
    {
        var owner = projectile.Owner;
        // ARC-UI-5858: what the shot was made with, read before it lands (its strike's sound).
        AreaStrikeWeapon? strikeWeapon = owner.QueryShotEndScripts(projectile.Shot) is { } made ? new(made.Weapon, projectile.Weapon?.Item1) : null;
        static bool Landed(GameSessionDisposition disposition, AttackOutcome? outcome) =>
            disposition != GameSessionDisposition.Rejected && outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
        // ARC-COMBAT-2568 (RH6, 0x4B2F60): a companion the shot meets is struck like any critter (its identity, its live cell).
        var aimedCritter = struck.Key == projectile.Target.Key ? projectile.Critter as HeroShotCritter : null;
        var goal = aimedCritter ?? ((live.IsCompanion(struck.Key) ? live.TargetOf(struck.Key) : live.Combat!.Target(owner, live.Map, struck.Key))
            is { Build.Combat: not null } npc && (!npc.Dead || kind == ProjectileStrikeKind.Target && owner.Rules.Combat.ShotStrikesGoneTarget) ? new HeroShotCritter(npc, null) : null);
        if (goal is not null)
        {
            var entity = goal.Target.Entity;
            if (aimedCritter is not null) ThrownItemStrikes(projectile, kind, entity);
            var request = AreaHeroAttackRequests.Critter(live, owner, goal.Target, goal.Aim, 1, null);
            // A stray strike's attack event comes with the projectile's end too (0x4B2690), so before the item's script.
            var landed = LandBeforeDamage(projectile, entity, request.HitScripts, aimedCritter is null ? () => live.AiBuilt?.HeroStrayAttacked(entity) : null);
            var result = owner.LandShot(owner.Version, projectile.Shot, request with { HitScripts = landed.Scripts });
            Ended(projectile, kind, entity, $"disposition={result.Disposition} failure={result.Failure} outcome={result.Resolution?.Outcome} damage={result.Life?.HitPointDamage}");
            // A refused strike leaves the shot in the session: it ends there too (a boomerang turns back), and a thrown item runs its miss script (ARC-MAGIC-042).
            var end = landed.End() ?? StruckEnd(projectile, Landed(result.Disposition, result.Resolution?.Outcome), entity);
            // ARC-DEV-292: the attack event of the aimed NPC was raised at the shot; an NPC the arrow met on the way gets its own at the strike (as an NPC's stray shot does, AreaAiHost.LandShot), before its pass.
            // ARC-AI-1516 (EX14): the stray strike's event carries the accidental bit.
            if (result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None && aimedCritter is null && landed.End() is null) live.AiBuilt?.HeroStrayAttacked(entity);
            if (result.Disposition != GameSessionDisposition.Rejected) live.CritterHit(goal.Target, result, aimedCritter is not null, false,
                // A flight restored from a save keeps no weapon: a thrown item is read again (the original keeps it on the projectile), a shot reads the wielded weapon.
                projectile.Weapon ?? (projectile.Thrown is { } restored ? ValueTuple.Create(ThrownWeaponPrototype(owner, restored.Item)) : null), strikeWeapon);
            return end;
        }
        if (!live.IsCompanion(struck.Key) && (struck.Key == projectile.Target.Key && projectile.Object is { } aimedObject ? aimedObject
                : live.ObjectTargets?.Target(owner, struck.Key, live.Trapped) is { Refusal: null } found && found.Kind is not DamageableObjectKind.Item ? found : null) is { } target)
        {
            // An item is asked by its entity: its row may be of another map or of none, and lies elsewhere than the data says.
            if ((target.Item is null ? live.ObjectTargets?.Target(owner, target.Row.Key, live.Trapped) : live.CastMap?.LyingTarget(target.Entity)) is { Refusal: null } now) target = now;
            var landed = LandBeforeDamage(projectile, target.Entity, live.HeroHitScripts(target.Entity));
            var result = owner.LandShotOnObject(owner.Version, projectile.Shot,
                target.Attack(1, null, live.Combat?.HeroWornNow(owner, live.KitDurability)) with
                {
                    DropMap = live.DropMap(), TakingDamage = () => live.TakingDamageGoesOn(target.Entity, SessionSpellCaster.Hero), HitScripts = landed.Scripts, ArmourScripts = live.HeroArmourScripts(target.Entity),
                });
            Ended(projectile, kind, target.Entity, $"disposition={result.Disposition} failure={result.Failure} outcome={result.Resolution?.Outcome} damage={result.Object?.Damage}");
            var end = landed.End() ?? StruckEnd(projectile, Landed(result.Disposition, result.Resolution?.Outcome), target.Entity);
            AreaHeroAttackEvents.ObjectShot(live, result, target, aimed: struck.Key == projectile.Target.Key);
            if (result.Disposition != GameSessionDisposition.Rejected) live.ObjectHit(target, result, strikeWeapon);
            return end;
        }
        if (struck.Type == 0)
        {
            var id = AreaUseScriptHost.EntityId(struck);
            var landed = LandBeforeDamage(projectile, id, live.HeroHitScripts(id));
            var result = owner.LandShotOnObject(owner.Version, projectile.Shot,
                new SessionObjectAttack
                {
                    Wall = true, HeroWorn = live.Combat?.HeroWornNow(owner, live.KitDurability), DropMap = live.DropMap(),
                    // ARC-COMBAT-1973 (RH5): the strike offers the weapon's hit scripts and the wall's taking-damage script as any object's.
                    TakingDamage = () => live.TakingDamageGoesOn(id, SessionSpellCaster.Hero), HitScripts = landed.Scripts, ArmourScripts = live.HeroArmourScripts(id),
                });
            Ended(projectile, kind, $"wall:{struck.Key.SourceIndex}", $"disposition={result.Disposition} failure={result.Failure} prevented={result.Resolution?.Damage?.Prevented}");
            // ARC-COMBAT-1973 (RH5): a wall is hit without a roll, so a thrown item's hit script (not its miss script) ends the flight, with the wall as the target.
            var end = landed.End() ?? StruckEnd(projectile, Landed(result.Disposition, result.Resolution?.Outcome), id);
            if (result.Disposition != GameSessionDisposition.Rejected) live.WallHit(struck, result, strikeWeapon);
            live.RefreshStatus();
            return end;
        }
        Ended(projectile, kind, null, $"struck {(live.IsCompanion(struck.Key) ? "a companion" : $"an object of type {struck.Type}")}: not ready");
        var unready = StruckEnd(projectile);
        if (unready == ProjectileCrossResult.Turned || !projectile.Returns)
            live.Notice = "the shot struck " + (live.IsCompanion(struck.Key) ? "a companion" : "an object") + ": striking it is not ready";
        live.RefreshStatus();
        return unready;
    }

    /// <summary>
    /// The hit scripts of a strike with the landing of a thrown item in front of them (0x4B2690, then 0x4B2F60; ledger R6517-1): once the session says the strike hits, and before its damage step, the item lies down on the tile left, its hit script
    /// (7) runs with <paramref name="target"/> as the extra object, and the other scripts (34 of a critical) follow. <paramref name="alert"/> is the attack event the landing raises. The end is the flight's, null while nothing landed: a shot
    /// that is no thrown item, a refused strike.
    /// </summary>
    private (Action<SessionHitScriptEvent> Scripts, Func<ProjectileCrossResult?> End) LandBeforeDamage(AreaProjectile projectile, string target, Action<SessionHitScriptEvent>? scripts, Action? alert = null)
    {
        ProjectileCrossResult? end = null;
        return (hit =>
        {
            if (projectile.Thrown is not null)
            {
                alert?.Invoke();
                end = StruckEnd(projectile, hit: true, target);
            }
            scripts?.Invoke(hit);
        }, () => end);
    }

    /// <summary>ARC-COMBAT-019, ARC-COMBAT-3666 (the second end of 0x4B2690 -> 0x4A9AD0 with the hero and the goal's target object): back in the hand, the hero responds to what the shot was fired at (the goal's target
    /// slot: the clicked target, or the line of fire's blocker, not a critter a stray strike hit on the way) through the AI host (<see cref="AreaAiHost.HeroBoomerangBack"/>) and the attack starter
    /// (<see cref="IHeroAttackLive.HeroAttacksBack"/>). <paramref name="goalEnd"/>: the flight goal's own end, which passes no target. A dead or broken target and a wall are not attacked again.</summary>
    private void RespondToHeroReturn(AreaProjectile projectile, bool goalEnd)
    {
        var owner = projectile.Owner;
        if (!ReferenceEquals(owner, live.Session) || projectile.Map != live.Map || owner.QueryHeroLife() is not { Status.IsActive: true }
            || live.Combat is not { } combatHost || live.Ai is not { } ai || !ReferenceEquals(ai.Session, owner)) return;
        var key = projectile.Target.Key;
        var critter = goalEnd ? null : live.IsCompanion(key) ? live.TargetOf(key) : combatHost.Target(owner, key);
        var thing = goalEnd || critter is not null || projectile.Object is null ? null : live.ObjectTargets?.Target(owner, key, live.Trapped) is { Refusal: null } found ? found : null;
        var goal = critter is { Build.Combat: not null } ? critter.Entity : thing?.Entity;
        var inRound = owner.QueryCombatRound() is not null;
        var attacks = ai.HeroBoomerangBack(goal) && goal is not null && critter?.Dead != true;
        // The round the response's combat-mode entry started stops the hero's walk and approaches, as the toggle's does.
        if (!inRound && owner.QueryCombatRound() is not null) live.InterruptForRound();
        live.Log($"ARC-COMBAT-019 boomerang-back shot={projectile.Shot.Id} target={goal ?? "none"} reattack={(attacks ? goal! : "none")}");
        if (attacks) live.HeroAttacksBack(critter is { Build.Combat: not null } ? critter : null, thing);
    }
}
