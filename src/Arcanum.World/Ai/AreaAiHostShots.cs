// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// Ranged attacks: the ammunition, the line of fire, where a shot lands and what it hits on the way.
public sealed partial class AreaAiHost
{
    /// <summary>The weapon the strike of <paramref name="shot"/> asks for its own hit effect: the one registered at the shot, else the shooter's wielded weapon now.</summary>
    internal int? ShotWeapon(string shooter, SessionShot shot) => _shotWeapons.TryGetValue(shot.Id, out var atShot) ? atShot : WieldedPrototype(shooter);

    /// <summary>ARC-UI-5858 (audio study SN41): the item in the NPC's weapon slot now, for the sound of the strike it is about to make; null for bare hands or a natural attack.</summary>
    private AreaStrikeWeapon? StrikeWeaponOf(string id) =>
        _scene.Combat.Worn(_session, id)?.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon) is { Entity: { } entity } ? new(entity, WieldedPrototype(id)) : null;

    /// <summary>ARC-UI-5858: the item <paramref name="shot"/> of <paramref name="shooter"/> was made with (the launcher of an arrow, the thrown item), for the sound of its strike; ask before the shot lands. An arrow restored from a save names no weapon: the one the shooter wields now, as its hit effect's (<see cref="ShotWeapon"/>).</summary>
    internal AreaStrikeWeapon? StrikeWeaponOfShot(string shooter, SessionShot shot) =>
        _session.QueryShotEndScripts(shot) is { Weapon: { } entity } ? new(entity, ShotWeapon(shooter, shot)) : StrikeWeaponOf(shooter);

    private const int WeaponObjectType = 5;

    /// <summary>ARC-RENDER-2013 (RH8): the weapon an NPC's shots were made with, by shot id (the projectile's field 0x50 of the original, which the session's shot facts do not keep: no save schema change); null for a shot made with no weapon object. Not saved: a flight restored from a save reads the wielded weapon at the strike.</summary>
    private readonly Dictionary<long, int?> _shotWeapons = [];

    private void RegisterShotWeapon(SessionShot shot, int? weapon)
    {
        if (_shotWeapons.Count > 64)
        {
            // Entries of shots that ended without a strike (a miss that landed, a flight given up) are dropped; shots still in the air keep theirs.
            var flying = _session.QueryShotsInFlight().Select(flight => flight.Id).ToHashSet();
            foreach (var gone in _shotWeapons.Keys.Where(id => !flying.Contains(id)).ToList()) _shotWeapons.Remove(gone);
        }
        _shotWeapons[shot.Id] = weapon;
    }

    /// <summary>ARC-RENDER-2035 (PF4): while an NPC's arrows are being launched, the shooter and the prototype number of the weapon it wielded before the strike (a critical may have dropped or broken it since); the scene's launch reads it for the flight's
    /// projectile-speed entry. Null outside a launch.</summary>
    public (string Shooter, int? Weapon)? LaunchingWeapon { get; private set; }

    /// <summary>
    /// ARC-AI-1139 (0x4B3170 → 0x4ADFF0): an NPC's ranged attack the ammunition check refused (<see cref="AttackRefusal.OutOfAmmunition"/>, a companion with too few units of its
    /// weapon's type) marks the NPC as needing ammunition, a weapon and a weapon check: LOOK_FOR_AMMO, LOOK_FOR_WEAPON and CHECK_WEAPON (flags 0x0A000080) in one revision. Its next AI pass
    /// re-wields (<see cref="ReWield"/>) and runs the item search (<see cref="SearchItems"/>). Any other outcome sets nothing.
    /// </summary>
    private void NeedsAmmunition(string npc, AttackResolution? resolution)
    {
        if (resolution?.Refusal != AttackRefusal.OutOfAmmunition) return;
        // ARC-COMBAT-2710: one notice per refused ordinary attack (critter, object or wall target alike); the viewer plays the weapon's out-of-ammunition sound from it.
        _notices.Add(new(AreaAiNoticeKind.AmmunitionRefused, npc, null));
        NeedsAmmunition(npc);
    }

    // ARC-COMBAT-2415 (0x4B65D0 → 0x4ADFF0): the same marks for a thrown weapon the ammunition check refused (a throw at a location makes no attack to read the refusal from).
    private void NeedsAmmunition(string npc)
    {
        var set = _session.SetAiSupportBits(_session.Version, npc, DangerFlags.LookForAmmo | DangerFlags.LookForWeapon | DangerFlags.CheckWeapon);
        Trace(npc).Item = $"out of ammunition {set.Disposition} {set.Failure}";
    }

    /// <summary>
    /// ARC-DEV-284 (RA4, RH7; the hero's StrikeBlocker): on the ranged path the line of fire to the target (0x4ADE00) may be stopped by another critter, and the original strikes that blocker instead
    /// of the target (its attack check, distance and line are then the blocker's). Returns the entity of the critter that stops the line before <paramref name="target"/>, else <paramref name="target"/>.
    /// A blocker that is no critter of the host (a wall, a door, scenery, a container, the hero: the line map holds no hero) is not ready: the shot keeps its target, whose check the blocked line fails.
    /// </summary>
    private string LineOfFireStruck(string id, string target)
    {
        if (Distance(id, target) <= 1 || Tile(id) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is not { } map) return target;
        var trace = ShooterTrace(id, from, to, map);
        if (trace.Blocker is not { Type: 15 or 16 } blocker || blocker.Key == Key(target)) return target;
        var other = AreaConversationState.EntityId(blocker);
        // The host must know where the blocker stands (a critter it neither walks nor runs as a companion would be hit point-blank with no line of its own).
        if (other == id || other == target || RawBuild(other) is null || Status(other) is not { IsDead: false } || Tile(other) is null) return target;
        return other;
    }

    /// <summary>
    /// ARC-DEV-282 (PF2, PF3): an arrow or bullet of <paramref name="shooter"/> reached <paramref name="struck"/> (an NPC, or the hero): the damage of the attack decided at the shot
    /// (<see cref="GameSessionOwner.LandNpcShot"/>): the shot's own target takes the carried hit, another one it met on the way a forced hit. The result is noticed as a hit
    /// (<see cref="AreaAiNoticeKind.Hit"/>), and a stray strike raises the attack event on the struck one (the aimed target's was raised at the shot; the shot's own target gets none). Null when the shooter or the struck
    /// one has no combat values or the strike is refused (the shot is gone either way).
    /// </summary>
    public SessionAttackResult? LandShot(string shooter, SessionShot shot, string struck)
    {
        // The aimed target's attack event was raised at the shot; a stray target's comes with its strike.
        var shotFacts = _session.QueryNpcShot(shot);
        var aimed = shotFacts is { } facts ? facts.Target == SessionNpcShotFacts.HeroTarget ? Pc : facts.Target : null;
        // ARC-COMBAT-2693: a grenade's stray strike is the grenade's (no weapon of its own): the wielded weapon's hit effect does not play on the victim.
        // ARC-RENDER-2013 (RH8): the weapon asked is the one the shot was made with (the projectile's field 0x50, set at the shot: the launcher of an arrow, the thrown item of a throw when it is a weapon object); a shot the host
        // did not register (a flight restored from a save, which keeps no weapon) reads the shooter's wielded weapon as it stands at the strike.
        var strikeWeapon = shotFacts is { Generic: true } ? null : ShotWeapon(shooter, shot);
        var sounding = StrikeWeaponOfShot(shooter, shot);
        if (NpcAttackOf(shooter, struck, flight: false) is not { } attack) { EndStruckShot(shot); return null; }
        // The strike is a distance-1 hit with no line of its own (the carried check holds the cover); the shooter's worn items are what it wears now.
        var result = _session.LandNpcShot(_session.Version, shot, attack with { Distance = 1, LineOfFire = null });
        EndStruckShot(shot);
        if (_session.QueryNpcShot(shot) is null) _shotWeapons.Remove(shot.Id);
        Trace(shooter).Hit = $"shot {result.Disposition} {result.Failure} {result.Resolution?.Outcome} {result.Life?.HitPointDamage}";
        if (result.Disposition == GameSessionDisposition.Rejected) return result;
        _notices.Add(new(AreaAiNoticeKind.Hit, shooter, struck) { Result = result, StrikeWeapon = sounding });
        if (result.Resolution?.Refusal == AttackRefusal.None)
        {
            // ARC-AI-1516 (EX14, VBG5): a missile that met an object other than its target raises the event with the accidental bit.
            if (struck != aimed) AttackEvent(shooter, struck, AttackEventFlags.Accidental);
            // ARC-DEV-292: the strike is the damage step (or the miss path) of the shot: the struck NPC's immediate pass, after its attack event.
            // ARC-RENDER-1990: the weapon asked is the shooter's wielded one as it stands at the strike (the original reads the projectile's field 0x50 set at the shot; an NPC's thrown item is not told apart here, issue 2013).
            HitEffect(struck, result, strikeWeapon);
            PassAfterHit(shooter, struck, result);
        }
        return result;
    }

    /// <summary>
    /// ARC-COMBAT-1140 (RA4, RH5, PF8; tail T4e): on the ranged path the line of fire to the target may be stopped by a door, window, container, scenery, trap or wall, which replaces the target whatever its type (RA4); a target that is
    /// no critter is hit without the skill roll (RH5). The NPC's attack is then <see cref="GameSessionOwner.AttackObjectByNpc"/> on that blocker, from the shooter's tile at the blocker's distance; the arrow flies toward the aimed
    /// target's tile as the hero's does and strikes the blocker where it crosses its tile (<see cref="AreaAiScene.LaunchShotAtObject"/>, <see cref="LandShotOnObject"/>), or the attack lands at once
    /// (<see cref="AreaAiScene.ObjectStruck"/>). True when a blocker took the attack; false leaves the shot to <see cref="LineOfFireStruck"/> (no scene hook, a critter or hero, an item or a row the host cannot place).
    /// </summary>
    private bool HitBlockingObject(string id, string target)
    {
        if (_scene.ObjectTarget is not { } objectOf || Distance(id, target) <= 1 || Tile(id) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is not { } map) return false;
        var trace = ShooterTrace(id, from, to, map);
        if (trace.Blocker is not { } blocker || blocker.Type is 15 or 16 || blocker.Key == TargetRow(target)?.Key || blocker.WorldX is not { } bx || blocker.WorldY is not { } by) return false;
        AreaObjectAttackTarget? info = null;
        // A wall (type 0) is struck without a target; another blocker must be an object the session damages (an item or a projectile keeps the target, whose check the blocked line fails).
        if (blocker.Type != 0 && ((info = objectOf(blocker)) is not { Refusal: null, Object: not null } || info.Kind == DamageableObjectKind.Item)) return false;
        var cell = new CellCoord(checked((int)bx), checked((int)by));
        var result = StrikeObject(id, blocker, info, from, cell, to, $"shot on {(info?.Object?.Entity ?? "a wall")} instead of {target}");
        // A refused attack leaves the shot to the ordinary flow (the target keeps it).
        return result is { Disposition: not GameSessionDisposition.Rejected };
    }

    /// <summary>
    /// The NPC's attack on the object <paramref name="blocker"/> (row) with the session target <paramref name="info"/> (none: a wall) at <paramref name="cell"/>, from the NPC's tile <paramref name="from"/>; the arrows of a ranged attack
    /// fly toward <paramref name="to"/>. Shared by the line-of-fire blocker (<see cref="HitBlockingObject"/>) and the object focus (<see cref="HitObjectFocus"/>). Null when the NPC has no combat values; else the session's result, whose
    /// follow-up (the viewer's floaters, bust script, redraw; the arrows' flight or strike) has been started unless the attack was rejected.
    /// </summary>
    private SessionObjectAttackResult? StrikeObject(string id, AreaObjectRecord blocker, AreaObjectAttackTarget? info, CellCoord from, CellCoord cell, CellCoord to, string what)
    {
        var struck = info?.Object;
        var item = info?.Item;
        if (Build(id) is not { } attacker) return null;
        var weapon = WieldedPrototype(id);
        var strikeWeapon = StrikeWeaponOf(id);
        // ARC-COMBAT-2538 (RH5): the victim a script names: the object's entity, or a wall's row (a wall's scripts are offered like any struck object's).
        var victim = struck?.Entity ?? item?.Entity ?? (info is null ? AreaUseScriptHost.EntityId(blocker) : null);
        var result = _session.AttackObjectByNpc(_session.Version, new SessionNpcObjectAttack(attacker)
        {
            Target = struck, Item = item, ItemFacts = info?.ItemFacts, Wall = info is null, Distance = AiExecutorRules.Distance(from, cell), AttackerWorn = _scene.Combat.WornItems(_session, id), AttackerCell = from, DropMap = _scene.DropMap(),
            BoomerangWeight = BoomerangWeight(id),
            Flight = _scene.LaunchShotAtObject is not null, TakingDamage = TakingDamageOfObject(id, victim), HitScripts = HitScriptsOf(id, victim), ArmourScripts = ArmourScriptsOf(id, null),
        });
        Trace(id).Hit = $"{what}: {result.Disposition} {result.Failure} {result.Resolution?.Outcome} {result.Object?.Damage ?? result.Item?.Condition?.Damage}";
        if (result.Shots.Count == 0) NoteObjectBlow(id, info?.Entity, result);
        NeedsAmmunition(id, result.Resolution);
        if (result.Disposition == GameSessionDisposition.Rejected) return result;
        // ARC-RENDER-2011 (0x4B3170): the swing effect of an attack on an object or a wall too, unless the attack was refused (out of ammunition).
        if (result.Resolution?.Refusal == AttackRefusal.None) WeaponAttackEffect(id, WeaponHitEffectRules.Swing, weapon, to);
        if ((result.Shots.Count == 0 || result.Life is not null) && result.Resolution?.Refusal == AttackRefusal.None) _scene.ObjectStruck(id, blocker, info, result, strikeWeapon);
        // The arrows leave the shooter's tile for the aimed target's; one the viewer cannot fly strikes the blocker at once.
        LaunchingWeapon = (id, weapon);
        LaunchingObject = info;
        try
        {
            foreach (var shot in result.Shots)
                if (_scene.LaunchShotAtObject?.Invoke(id, blocker, shot, from, to) != true)
                {
                    if (LandShotOnObject(id, shot, info, info is null, blocker) is { } landed && landed.Disposition != GameSessionDisposition.Rejected) _scene.ObjectStruck(id, blocker, info, landed, strikeWeapon);
                    _session.EndShot(shot);
                }
        }
        finally { (LaunchingWeapon, LaunchingObject) = (null, null); }
        return result;
    }

    /// <summary>
    /// ARC-AI-1756 (VB2-2 gap d; 0x4B3170, SC16): the attack record's first step. A target of type 3 (scenery) whose occupant field 0x46 is set is replaced by that occupant, in both target slots, and the occupant leaves
    /// the object through the unseat 0x45F3A0 (the sleeper's flags, its latch and the bed's occupied frame, <see cref="Unseat"/>); the attack is then the attack on the occupant, its check carrying the invocation modifier -30
    /// (<see cref="AttackRequest.TargetWasInBed"/>) and its event naming the occupant. Only a bed holds an occupant. Returns the occupant, or null for any other target. ARC-AI-1939: a bed the hero rests in gives the hero
    /// (the occupancy's seat is taken out, the rest window stays open as in the original).
    /// </summary>
    private string? OccupantInPlaceOf(string attacker, string target)
    {
        if (target == Pc || _scene.Beds is not { } beds || _scene.ObjectFacts(target) is not { Type: 3 }
            || _scene.ObjectAttackTarget(target) is not { } info) return null;
        // The host's first bed question syncs the shared occupancy with the NPCs' saved sleeping state (a load), so the occupant is read after it.
        ReconcileBeds(beds);
        if (beds.Occupancy.Occupant(info.Row.Key) is not { } occupant) return null;
        // ARC-AI-1939 (0x45F3A0 takes a PC out too; only its NPC flag-0x200 write is NPC-only): the hero's seat is the occupancy's own (the rest window put it there); nothing else of the hero is written here (the window gives
        // him neither the sleeping flag nor the don't-draw flag, sleep-window-runtime.md). The window stays open: nothing in it or its step reads the seat or a blow (SWB13), and its close's own unseat of the empty bed only
        // logs an error in the original and refuses here (SWB12).
        if (occupant == Pc)
        {
            if (attacker == Pc || !beds.Occupancy.Unseat(info.Row.Key, Pc)) return null;
            var heroTrace = Trace(attacker);
            heroTrace.Item = (heroTrace.Item is { Length: > 0 } before ? before + "; " : "") + $"attack on bed {target}: the hero pulled out of the bed, the rest window stays open";
            return Pc;
        }
        if (!TryNpc(occupant, out _)) return null;
        var text = Unseat(occupant, beds, info.Row.Key);
        if (text == "unseat refused") return null;
        // The hero is no AI host entity: his blow leaves no NPC trace.
        if (attacker != Pc)
        {
            var trace = Trace(attacker);
            trace.Item = (trace.Item is { Length: > 0 } earlier ? earlier + "; " : "") + $"attack on bed {target}: {occupant} pulled out, {text}";
        }
        return occupant;
    }

    /// <summary>
    /// ARC-COMBAT-1942 (0x4B3170 is the hero's attack record too, SC16): the hero's blow on the scenery <paramref name="bedEntity"/> takes the NPC lying in it out (the unseat 0x45F3A0, as an NPC's blow does,
    /// <see cref="OccupantInPlaceOf"/>) and returns that occupant, whom the blow then strikes with the check's modifier -30 (<see cref="AttackRequest.TargetWasInBed"/>); null for any other target, an empty bed or a
    /// bed the hero lies in himself (his own blow does not take him out of the bed he rests in).
    /// </summary>
    public string? HeroBlowOccupant(string bedEntity) => OccupantInPlaceOf(Pc, bedEntity);

    /// <summary>
    /// ARC-AI-1636 (VB2-2 gap d; the attack goal's hit step 0x4B3170 on a target that is no critter, exe read in the ledger): an NPC's attack on the object it holds as its COMBAT_FOCUS (a trap's shooter object a trap shot put there,
    /// <see cref="AttackEvent"/>'s <c>VictimFightsObject</c>). The focus may be an item on the ground too (a follower's order, ledger R5766). The session damages the object as it does a blocker (<see cref="GameSessionOwner.AttackObjectByNpc"/>, no skill roll: an object has no dodge, RH5) and the attack event of the
    /// record then goes out for the object as the victim (it tells the NPC's followers and stops). An object the session cannot damage (no target hook, a refusal) is swung at with no effect, as the trace says.
    /// </summary>
    private void HitObjectFocus(string id, string target)
    {
        if (Tile(id) is not { } from || Tile(target) is not { } cell) return;
        if (_scene.ObjectAttackTarget(target) is not { Refusal: null } info || info is { Object: null, Item: null })
        {
            NoteObjectBlow(id, null, null);
            Trace(id).Hit = $"attack on object {target}: nothing the session damages";
            return;
        }
        var result = StrikeObject(id, info.Row, info, from, cell, cell, $"attack on object {target}");
        if (result is { Disposition: not GameSessionDisposition.Rejected } && result.Resolution?.Refusal == AttackRefusal.None) AttackEvent(id, target);
    }

    private Func<bool>? TakingDamageOfObject(string attacker, string? victim)
    {
        var asks = _scene.TakingDamage;
        return victim is not null ? () => asks(victim, attacker) : null;
    }

    /// <summary>
    /// ARC-COMBAT-1140 (PF8, RH5, OD1–OD5; tail T4e): an arrow or bullet of <paramref name="shooter"/> reached an object it met: the one the shot was decided for (<see cref="HitBlockingObject"/>) takes the carried hit, another
    /// object or wall past its destination a forced hit (<see cref="GameSessionOwner.LandNpcShotOnObject"/>); the object's taking-damage script is asked with the shooter as the attacker. A door, window, container,
    /// scenery or trap is <paramref name="target"/>, a wall is none (<paramref name="wall"/>), named by its row <paramref name="wallRow"/> for the scripts it is offered (ARC-COMBAT-2538: the weapon's hit scripts and the wall's
    /// taking-damage script, as for any struck object). What follows (the floaters, the trap and BUST script, the sounds, the redraw) is the viewer's, from the returned result.
    /// Null when the shooter has no combat values (the shot is gone either way).
    /// </summary>
    public SessionObjectAttackResult? LandShotOnObject(string shooter, SessionShot shot, AreaObjectAttackTarget? target, bool wall, AreaObjectRecord? wallRow = null)
    {
        // ARC-COMBAT-2538 (RH5): a wall's row names it for the hit scripts and its taking-damage script (a wall without a row offers none).
        var victim = target?.Entity ?? (wall && wallRow is not null ? AreaUseScriptHost.EntityId(wallRow) : null);
        if (Build(shooter) is not { } attacker) { EndStruckShot(shot); return null; }
        var result = _session.LandNpcShotOnObject(_session.Version, shot, new SessionNpcObjectAttack(attacker)
        {
            Target = target?.Object, Item = target?.Item, ItemFacts = target?.ItemFacts, Wall = wall, AttackerWorn = _scene.Combat.WornItems(_session, shooter), AttackerCell = Tile(shooter), DropMap = _scene.DropMap(),
            TakingDamage = TakingDamageOfObject(shooter, victim), HitScripts = HitScriptsOf(shooter, victim), ArmourScripts = ArmourScriptsOf(shooter, null),
        });
        EndStruckShot(shot);
        Trace(shooter).Hit = $"shot on {target?.Entity ?? "a wall"} {result.Disposition} {result.Failure} {result.Resolution?.Outcome} {result.Object?.Damage ?? result.Item?.Condition?.Damage}";
        NoteObjectBlow(shooter, target?.Entity, result);
        return result;
    }

    // The end of a shot that struck (or could not): ARC-COMBAT-1717: a thrown weapon's shot stays for the item's landing (<see cref="GameSessionOwner.LandThrownItem"/>, the viewer's, which ends the shot);
    // ARC-COMBAT-3848: a boomerang's stays too: it turns back and ends where it arrives.
    private void EndStruckShot(SessionShot shot)
    {
        if (_session.QueryThrownShot(shot) is null && !_session.QueryBoomerangShot(shot)) _session.EndShot(shot);
    }

    // ARC-COMBAT-3848 (0x461370 with the NPC as holder, TW5): the weight of the wielded weapon, which a boomerang's check range reads (RH4); 0 without one or with facts out of range.
    private int BoomerangWeight(string id)
    {
        if (_scene.Combat.Worn(_session, id)?.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon) is not { Entity: not null } wielded
            || wielded.Fields.Weapon is not { } weapon || !weapon.Flags.HasFlag(CombatWeaponFlags.Boomerangs)
            || wielded.Fields.Item is not { } stored || Build(id) is not { } build || LifeState(id) is not { } state) return 0;
        var aptitude = Math.Clamp(build.EffectiveStat(CharacterStat.MagickTechAptitude, state), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        try
        {
            return Math.Clamp(Arcanum.Simulation.Items.CarryRules.ItemWeight(new(wielded.Fields.Object.Type, stored.Weight, stored.MagicWeight, stored.MagickTechComplexity),
                Arcanum.Simulation.Items.CarryHolder.Critter, aptitude), 0, ThrowRules.MaxWeight);
        }
        catch (ArgumentException) { return 0; }
    }

    // The NPC's attack facts on the hero or another NPC (null: no combat values); ARC-DEV-282: <paramref name="flight"/> lets a shot on the ranged path fly.
    private SessionNpcAttack? NpcAttackOf(string id, string target, bool flight, bool inBed = false)
    {
        if (Build(id) is not { } attacker) return null;
        var targetBuild = target == Pc ? null : Build(target);
        if (target != Pc && targetBuild is null) return null;
        return new SessionNpcAttack(attacker)
        {
            Target = targetBuild,
            Distance = Tile(id) is { } a && Tile(target) is { } b ? AiExecutorRules.Distance(a, b) : 1,
            AttackerWorn = _scene.Combat.WornItems(_session, id),
            BoomerangWeight = BoomerangWeight(id),
            TargetWorn = target == Pc ? _scene.HeroWorn() : _scene.Combat.WornItems(_session, target),
            AttackerCell = Tile(id),
            TargetCell = target == Pc ? null : Tile(target),
            DropMap = _scene.DropMap(),
            TakingDamage = TakingDamageOf(id, target),
            HitScripts = HitScriptsOf(id, target),
            ArmourScripts = ArmourScriptsOf(id, target),
            // ARC-MAGIC-1188: the damage step's item events (the NPC's worn items fire as any attacker's, 0x4B4390) through the cast host's trigger host.
            ItemTriggers = _scene.Spells()?.ItemTriggers,
            // ARC-DEV-273 (RA4): a bow or firearms attack reads the line to the target (a melee one ignores it).
            LineOfFire = Distance(id, target) > 1 && Tile(id) is { } from && Tile(target) is { } to && _scene.LineOfFire() is { } map ? LineTo(id, from, to, Key(target), map) : null,
            Flight = flight,
            // ARC-COMBAT-1942 (0x4B2210): the backstab bit is built for the clicked target (a bed is no PC or NPC) before 0x4B3170 retargets, so an occupant pulled out of a bed is no backstab.
            Backstab = inBed ? null : BackstabFacts(id, target),
            TargetWasInBed = inBed,
        };
    }

    /// <summary>ARC-COMBAT-1929: <see cref="BackstabFacts"/> of the hero's melee strike on the NPC <paramref name="target"/>.</summary>
    public SessionBackstabFacts? HeroBackstabFacts(string target) => BackstabFacts(Pc, target);

    /// <summary>
    /// ARC-COMBAT-1929 (0x45F9D0 from the context builder 0x4B2210): what decides whether <paramref name="attacker"/>'s melee strike on
    /// <paramref name="target"/> is a backstab, as the session asks it (<see cref="SessionAttack.Backstab"/>): whether the target faces the
    /// attacker (0x45EFF0: its facing, <see cref="FacingOf(string)"/>) and whether it sees (0x4AF260) or hears (0x4AF470, silent) it,
    /// both read when the session asks. Null for a pair this host holds no tile of, and while the scene has no line-of-fire map.
    /// </summary>
    public SessionBackstabFacts? BackstabFacts(string attacker, string target)
    {
        // Without a line-of-fire map sight and hearing answer 'not perceived', which would over-grant true backstabs: no facts, no backstab.
        if (attacker == target || Tile(attacker) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is null) return null;
        return new(() => AwarenessRules.Faces(to, ObserverRotation(target, null), from),
            () => See(target, attacker).Perceived || Hear(target, attacker, Loudness.Silent).Perceived);
    }

    // The line of fire from the object's tile to the target's, and the target's row (null for the hero).
    private LineOfFireTrace<AreaObjectRecord>? Line(string id, string target, out AreaObjectRecord? targetRow)
    {
        targetRow = TryNpc(target, out var npc) ? npc.Row : null;
        if (Tile(id) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is not { } map) return null;
        return ShooterTrace(id, from, to, map);
    }

    /// <summary>ARC-COMBAT-1934 (0x4ADE00, ledger RA7, AW18, VC56): the line of fire of an attack or throw starts at the shooter's tile screen point plus the shooter's own pixel offset
    /// (<see cref="ObserverOffset"/>, as the sight and sound lines): a non-zero offset shifts the whole trace, so it can name another blocker or a different cover sum. The hero and an NPC
    /// the host does not walk stand at their cell centre (0, 0).</summary>
    private LineOfFireTrace<AreaObjectRecord> ShooterTrace(string id, CellCoord from, CellCoord to, ILineOfFireMap<AreaObjectRecord> map)
    {
        var (offsetX, offsetY) = ObserverOffset(id);
        return LineOfFireRules.Trace(from, offsetX, offsetY, to, map, _session.Rules.Combat);
    }
}
