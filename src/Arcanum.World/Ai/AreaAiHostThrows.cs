// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

// Throwing an item or a grenade: the target tile, the blast and the weapon thrown.
public sealed partial class AreaAiHost
{
    // ---- the throw (ARC-WORLD-113) ----

    /// <summary>
    /// The throw at goal 37's action frame (0x42AB90 → 0x4B3C00, ledger TW rows, TA rows): the session's <see cref="GameSessionOwner.ThrowByNpc"/>
    /// with the NPC's live cell, the item's weight as the thrower holds it (0x461370 with the thrower, TW5: its stored weight and its
    /// magic adjustment under the thrower's aptitude) and the critter the line of fire to the tile names (TW4 as corrected by TW10 and TW11,
    /// <see cref="StruckAt"/>: never the critter on the tile itself), then the attack event on it for a resolved attack (the projectile's end alerts the struck object, PF8).
    /// The item must be one the NPC holds (an item gone or taken fails, AG10). A <see cref="AreaAiNoticeKind.Throw"/> notice tells the
    /// viewer. ARC-DEV-258: a generic item (a grenade) flies as a projectile the scene launches (<see cref="AreaAiScene.LaunchThrown"/>; without a viewer it lands
    /// on the location at once), the thrower the event's parent. ARC-COMBAT-1717: a thrown weapon flies the same way when the scene can fly it (<see cref="AreaAiScene.LaunchThrown"/>): to the struck critter's tile (a hit, the strike is <see cref="LandShot"/>'s at the viewer's crossing) or free to the scatter tile (a miss); a flight that does not launch resolves at once, a decided hit striking first. ARC-COMBAT-1761: the item's removal and throw scripts run through the scene's item script host before the throw is decided (the session's <see cref="SessionNpcThrow.Scripts"/>); a throw script that
    /// answers skip default throws nothing, puts the item back with the thrower and still answers true (the goal's action frame ran), with the printed lines and eye candy in the notice. ARC-COMBAT-6465: a door, wall, scenery or other object that stops the line is hit
    /// without a roll (<see cref="StruckThingAt"/>). NOT READY: a first blocker on the line that is a dead or unknown critter, and the hero on the line to another target (the line's map holds no hero): the item then lands on the
    /// tile, striking nothing.
    /// </summary>
    [OriginalFunction(0x42AB90, OriginalFunctionScope.Partial)]
    public bool ThrowItem(string id, string item, CellCoord tile)
    {
        if (!Walks(id) || Build(id) is not { } thrower || Tile(id) is not { } from || LifeState(id) is not { } state) return false;
        if (_scene.Combat.HeldItemFields(_session, id, item) is not { Item: { } stored } fields)
        {
            Trace(id).Throw = $"throw {item}: not held";
            return false;
        }
        var aptitude = Math.Clamp(thrower.EffectiveStat(CharacterStat.MagickTechAptitude, state), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        int weight;
        try
        {
            weight = Math.Clamp(Arcanum.Simulation.Items.CarryRules.ItemWeight(new(fields.Object.Type, stored.Weight, stored.MagicWeight,
                stored.MagickTechComplexity), Arcanum.Simulation.Items.CarryHolder.Critter, aptitude), 0, ThrowRules.MaxWeight);
        }
        catch (ArgumentException)
        {
            Trace(id).Throw = $"throw {item}: weight facts out of range";
            return false;
        }
        var struck = StruckAt(id, from, tile);
        var thing = struck is null ? StruckThingAt(id, from, tile) : null;
        var hero = struck?.Who == Pc;
        var request = new SessionNpcThrow(thrower, item, weight, from, tile)
        {
            Struck = struck is { Who: { } who } && who != Pc ? Build(who) : null,
            StruckHero = hero,
            StruckObject = thing?.Thrown,
            StruckCell = struck?.Cell,
            LineOfFire = struck is { } s && _scene.LineOfFire() is { } map ? LineTo(id, from, s.Cell, s.Key, map) : LocationLine(id, from, tile),
            // ARC-COMBAT-2523 (TW11): a throw that names no struck critter rolls as a throw at the location: the light of the tile and the line of fire's cost are its terms.
            TargetLight = Math.Clamp(CellLight(tile), 0, AttackRules.MaxLightLevel),
            ThrowerWorn = _scene.Combat.WornItems(_session, id),
            StruckWorn = struck is not { Who: { } target } ? null : hero ? _scene.HeroWorn() : _scene.Combat.WornItems(_session, target),
            DropMap = _scene.DropMap(),
            TakingDamage = TakingDamageOf(id, struck?.Who),
            HitScripts = HitScriptsOf(id, struck?.Who),
            ArmourScripts = ArmourScriptsOf(id, struck?.Who),
            ItemTriggers = _scene.Spells()?.ItemTriggers,
            // ARC-COMBAT-1717: a thrown weapon flies when the scene can fly a thrown item (the viewer); otherwise it lands at once.
            Flight = _scene.LaunchThrown is not null,
            // ARC-COMBAT-1761 (0x466E00 → 0x467860, 0x441980): the shown map's item script host and the thrower's life target and stored stats run the item's removal and throw scripts.
            Scripts = (_events as ISessionRestockWorld)?.NpcWieldScripts(_session.QueryActor().Map, id),
        };
        var result = _session.ThrowByNpc(_session.Version, request);
        var attack = result.Attack;
        var thrownWeapon = fields.Object.Type == WeaponObjectType ? (int?)fields.Object.Prototype : null;
        Trace(id).Throw = $"throw {item} at {tile.X},{tile.Y} struck={struck?.Who ?? thing?.Object?.Entity ?? (thing is null ? "-" : "a wall")} {result.Disposition} {result.Failure} {attack?.Resolution?.Outcome}"
            + $" landed={(result.Landed is { } at ? $"{at.X},{at.Y}" : "-")}";
        if (result.ScriptDeclined) Trace(id).Throw += " script-declined";
        if (result.AmmunitionShort) { Trace(id).Throw += " out-of-ammunition"; NeedsAmmunition(id); }
        _notices.Add(new(AreaAiNoticeKind.Throw, id, struck?.Who) { Item = item, ThrownPrototype = fields.Object.Prototype, Throw = result, Result = attack, Messages = result.Messages, EyeCandies = result.EyeCandies });
        // The attack event on the struck critter comes first (the projectile's end alerts it, PF8), before a flight's strike or the at-once fallback's pass.
        // ARC-COMBAT-2523: a grenade flies to the location whatever the line names, so its roll is the location's and no critter is its victim.
        var attackedVictim = struck?.Who is { } hurt && fields.Object.Type != AreaHealingItems.GenericType && attack is { Disposition: not GameSessionDisposition.Rejected, Resolution.Refusal: AttackRefusal.None } ? hurt : null;
        if (attackedVictim is { } victim)
        {
            // ARC-COMBAT-1930 (0x4B3170, PF1, PF5, VCG9): a thrown item flies and sends no event at the throw; only a throw decided a hit raises it here (the strike's alert, at the shot: deviation A), with the loudness of the thrown item
            // as a weapon (0x4B2810); a throw decided a miss alerts nobody it does not strike. A throw that does not fly (no shot) keeps its event.
            if (result.Shots.Count == 0 || attack!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit)
                AttackEvent(id, victim, loudness: AwarenessRules.WeaponLoudness(fields.Weapon is { } thrownFields ? (uint)thrownFields.Flags : null));
            // ARC-DEV-292: the thrown item's hit on the struck critter is a damage step on it (the session applied it above).
            // ARC-RENDER-1990: the context's weapon is the thrown item (0x4B2210); ARC-RENDER-2013 (RH8): the weapon list is asked only for a weapon object (type 5).
            HitEffect(victim, attack, thrownWeapon);
            PassAfterHit(id, victim, attack!);
        }
        // ARC-DEV-258: a thrown generic item (a grenade) flies as a projectile; without a viewer to fly it, it lands on the location at once.
        foreach (var shot in result.Shots)
        {
            RegisterShotWeapon(shot, thrownWeapon);
            // ARC-COMBAT-1717: a thrown weapon flies to the struck critter (a hit) or the scatter tile (a miss); a generic item or an unstruck weapon, to the location.
            var destination = result.Destination ?? tile;
            var flies = _scene.LaunchThrown?.Invoke(id, shot, from, destination, thing?.Row) == true;
            // A launch the projectile host refused has ended the shot already (the item stays on the thrower's cell); a shot still there lands on the location, and one that cannot is given up.
            var outcome = "flies";
            if (!flies)
            {
                if (_session.QueryThrownShot(shot) is null) outcome = "not flown";
                else
                {
                    // ARC-COMBAT-1717 (PF1: no art, the hit resolves at once): a thrown weapon decided a hit strikes where the flight would have met it, then the item lands there.
                    // Decided for the object on the line, it strikes that one and lands on its tile.
                    if (thing is not null && _session.QueryNpcShot(shot) is { Hit: true, Target: not SessionNpcShotFacts.LocationTarget }) destination = StrikeThingAtOnce(id, shot, thing) ?? destination;
                    else if (_session.QueryNpcShot(shot) is { Hit: true, Target: not SessionNpcShotFacts.LocationTarget } decided) LandShot(id, shot, decided.Target == SessionNpcShotFacts.HeroTarget ? Pc : decided.Target);
                    // A decided miss that resolves at once gives the victim its miss-path pass, as an unflown throw's did (ARC-DEV-292).
                    else if (attackedVictim is { } missed && attack!.Resolution!.Outcome != AttackOutcome.CriticalMiss && _session.QueryNpcShot(shot) is not null) Struck(missed);
                    if (_session.LandThrownItem(_session.Version, shot, destination).Disposition == GameSessionDisposition.Rejected) { _session.EndShot(shot); outcome = "given up"; }
                    else outcome = "lands at once";
                }
            }
            Trace(id).Throw += $" {outcome} shot={shot.Id}";
        }
        return result.Disposition != GameSessionDisposition.Rejected;
    }

    /// <summary>The throw's struck critter (ARC-COMBAT-2425, ledger TW10, TW11): the original's throw goal built by an NPC (the attack starter, the grenade) holds a
    /// location and no target object, so the only critter a throw is launched at is the first object the line of fire from <paramref name="from"/> to the tile
    /// stops at (it skips every non-wall object of the target's own tile, so the critter standing on the tile, the hero included, is never named) when it is a living
    /// critter the host knows (a walked NPC or a companion), with its cell and map key. Null when the line names no critter (an object or wall blocker is <see cref="StruckThingAt"/>'s):
    /// the throw is then one at the tile, striking nothing.</summary>
    private (string Who, CellCoord Cell, AreaObjectKey? Key)? StruckAt(string id, CellCoord from, CellCoord tile)
    {
        if (_scene.LineOfFire() is { } map && ShooterTrace(id, from, tile, map).Blocker is { } row)
            return EntityOf(row.Key) is { } blocker && blocker != id && Tile(blocker) is { } at && !DeadCritter(blocker)
                && (Walks(blocker) || CompanionCell(blocker) is not null) ? (blocker, at, row.Key) : null;
        return null;
    }

    /// <summary>
    /// The object that is no critter an NPC's throw hits without a roll (ARC-COMBAT-6465; 0x434F80, 0x4B3170; ledger R6465-7): the throw's goal holds a location only, so it is the line of fire's blocker: a wall, or a door,
    /// window, container, scenery or trap the session can damage. Null for a clear line, a critter, or a host that knows no objects.
    /// </summary>
    private AreaHeroBlocker? StruckThingAt(string id, CellCoord from, CellCoord tile)
    {
        if (_scene.ObjectTarget is not { } objectOf || from == tile || _scene.LineOfFire() is not { } map || ShooterTrace(id, from, tile, map).Blocker is not { Type: not (15 or 16) } row) return null;
        if (row.Type == 0) return new(AreaHeroBlockerKind.Wall, row);
        return objectOf(row) is { Refusal: null, Object: not null, Kind: not DamageableObjectKind.Item } found ? new(AreaHeroBlockerKind.Object, row, Object: found) : null;
    }

    // A throw decided for an object that cannot fly strikes it at once; the tile the item then lands on, the object's (null: its row has none).
    private CellCoord? StrikeThingAtOnce(string id, SessionShot shot, AreaHeroBlocker thing)
    {
        var weapon = StrikeWeaponOfShot(id, shot);
        if (LandShotOnObject(id, shot, thing.Object, thing.Object is null, thing.Row) is { Disposition: not GameSessionDisposition.Rejected } landed) _scene.ObjectStruck(id, thing.Row, thing.Object, landed, weapon);
        return thing.Row is { WorldX: { } x, WorldY: { } y } ? new(checked((int)x), checked((int)y)) : null;
    }

    // ARC-COMBAT-2523 (TW11): the line of fire to a throw's location with no struck critter (the blocker, if any, is no living critter, or it would be the struck one): its cost, never blocked, as the hero's.
    private SessionLineOfFire LocationLine(string id, CellCoord from, CellCoord to) =>
        new(from != to && _scene.LineOfFire() is { } map ? Math.Min(ShooterTrace(id, from, to, map).Cost, AttackResolver.MaxMagnitude) : 0, false);

    // The line of fire to the struck critter's cell as the check reads it (the hero's attack's SessionLineOfFire): its cost and whether
    // an object other than the struck one stops it.
    private SessionLineOfFire LineTo(string id, CellCoord from, CellCoord to, AreaObjectKey? struck, ILineOfFireMap<AreaObjectRecord> map)
    {
        var trace = ShooterTrace(id, from, to, map);
        return new(Math.Min(trace.Cost, AttackResolver.MaxMagnitude), trace.Blocker is { } b && b.Key != struck);
    }

    /// <summary>
    /// ARC-DEV-364 (T-h): combat perform's grenade step (0x4AC910, <see cref="AiGroundRules.Grenade"/>) over this host as the
    /// <see cref="IAiGrenadeWorld"/>: the NPC's first generic item with the grenade flag (<see cref="Grenade(string)"/>), its throwing
    /// points, the grenade's blast radius, the line of fire to the target's tile and the critters of the blast's square. A throw is then
    /// the executor's goal 37 (<see cref="ThrowItem"/>). NOT READY: nothing; the original has no further test.
    /// </summary>
    public AiGrenadeResult Grenade(string npc, string target)
    {
        var result = AiGroundRules.Grenade(this, npc, target, _session.Rules.Combat);
        Trace(npc).Grenade = $"grenade at {target}: {result.Stop}{(result.Grenade is { } item ? " " + item : "")}{(result.Protected is { } friend ? " friend " + friend : "")}";
        return result;
    }

    /// <summary>The generic item flag of a grenade (generic flags 0x10, ledger TI3): the AI's throw takes the first such item of the NPC's list.</summary>
    public const uint GrenadeItemFlag = 0x10;

    /// <summary>The first generic item (type 14) of the NPC's list (fields 0xED/0xEE, listed or worn, in its order) whose generic flags hold
    /// <see cref="GrenadeItemFlag"/> (0x462760, TI3); none for the hero.</summary>
    public string? Grenade(string npc) =>
        npc == Pc ? null : _scene.Combat.NpcItems(_session, npc).Where(item => GrenadeTool(item.Fields)).Select(item => item.Entity).FirstOrDefault();

    private static bool GrenadeTool(CombatFields fields) =>
        fields.Object.Type == AreaHealingItems.GenericType && fields.Generic is { } generic && (generic.Flags & GrenadeItemFlag) != 0;

    /// <summary>The thrower's stored throwing points (basic skill 3, 0x4C5FA0, bits 0..5): at least one. An NPC without a sheet has none.</summary>
    public bool HasThrowingPoints(string npc) => NpcSkill(npc, Skill.Throwing) is { Points: > 0 };

    /// <summary>The grenade's blast radius (0x466230, <see cref="AiGroundRules.BlastRadius"/>): from the item's first spell slot and that
    /// spell's Begin radius as the cast host's record gives it (0 without a cast host or a record).</summary>
    public int BlastRadius(string grenade)
    {
        var slot = ItemFields(grenade)?.Item is { } item && item.Spells.Count > 0 ? item.Spells[0] : ItemSpellTriggerRules.NoSpell;
        var caster = _scene.Spells();
        return AiGroundRules.BlastRadius(slot, spell => caster?.SpellRecord(spell)?.Areas is { Length: > 0 } areas ? areas[0].Radius : 0);
    }

    /// <summary>The first object that stops the line of fire (0x4ADE00, cost ignored) from the NPC's tile to the target's; null when it is
    /// clear or the host has no map. The trace skips the target tile's own non-wall objects (<see cref="LineOfFireRules.Trace{TObject}"/>), and any other blocker stops the throw, as in the original (TH2).</summary>
    public string? LineOfFireBlocker(string npc, string target) =>
        Line(npc, target, out _) is { Blocker: { } row } ? EntityOf(row.Key) ?? row.Key.ToString() : null;

    /// <summary>The critters in the square of half-size <paramref name="halfSize"/> around the object (0x4AE4E0): the Original query asks
    /// for NPCs only, so the hero is left out unless <paramref name="withPcs"/>.</summary>
    public IReadOnlyList<string> SquareAround(string center, int halfSize, bool withPcs) =>
        [.. Square(center, halfSize).Where(id => withPcs || id != Pc)];

    /// <summary>ARC-WORLD-113: the attack starter's throw (0x434B00, TW1, AG13): the item the NPC wears in its weapon slot (the session's
    /// view) when it is a weapon with the "default throws" flag (weapon flag 0x200) that the remove check (0x466DA0: no no-drop flag)
    /// lets go, whatever brought it to the NPC (ARC-MAGIC-5723: handed over, picked up, made). Not ready: a weapon the session's throw refuses (one with scripts, one switched off or one the ground store has no room for)
    /// is answered as not throwable, so the NPC attacks with it instead of starting a throw that always fails.</summary>
    public string? ThrowableWeapon(string npc)
    {
        if (!Walks(npc) || _scene.Combat.Worn(_session, npc) is not { } worn) return null;
        foreach (var item in worn)
            if (item.Slot == EquipmentSlot.Weapon && item.Fields.Weapon is { } weapon && weapon.Flags.HasFlag(CombatWeaponFlags.DefaultThrows) && !item.Wear.NoDrop
                && item.Fields.Object.ScriptPoints.Count == 0 && _session.QueryNpcItemCanLie(npc, item.Entity)
                // ARC-SCRIPT-2397 (IV21, IV22): a switched-off weapon (a toggle or the data's bit, object flag 0x2) is refused by the throw node 0x42AB90, so it is not a throw here (the original loses it, which is not copied).
                && !_session.QueryItemOff(_session.QueryActor().Map, item.Entity, (item.Fields.Object.Flags & AreaUseScriptHost.OffObjectFlagBit) != 0))
                return item.Entity;
        return null;
    }
}
