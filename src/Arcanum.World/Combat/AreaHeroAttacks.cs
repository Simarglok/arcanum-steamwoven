using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4552 (viewer rules slice S3 remainder (e)): what the hero's own attacks ask of the host program (the viewer or the quest kit) beyond the projectile rules' ports: the facts an attack of the hero is built
/// from (the scripts it offers, the worn items, the light and the line of fire, the drop map, the item events), and the effects a strike, a throw or a returned boomerang leaves to the host (the floaters, sounds
/// and drawn bodies of a hit, the hero's own attack goal). It decides nothing.
/// </summary>
public interface IHeroAttackLive
{
    AreaInventoryHost? Inventory { get; }
    /// <summary>The hero kit's move, wear and durability facts by kit number; null without a lent kit.</summary>
    IReadOnlyList<SessionGridMoveItem?>? KitGridMove { get; }
    IReadOnlyList<SessionWearableItem?>? KitWear { get; }
    IReadOnlyList<SessionWearItem?>? KitDurability { get; }
    /// <summary>The victim's taking-damage script (point 0x17): true when the damage goes on.</summary>
    bool TakingDamageGoesOn(string victim, string? attacker);
    Action<SessionHitScriptEvent>? HeroHitScripts(string victim);
    Action<SessionArmourCriticalEvent>? HeroArmourScripts(string victim);
    /// <summary>The light level at a world cell (full where the host draws none).</summary>
    int CellLight(long worldX, long worldY);
    /// <summary>The shown map as a drop reads it now; null without the hero.</summary>
    AreaDropMap? DropMap();
    ISessionItemTriggers? ItemTriggers();
    /// <summary>The line-of-fire map of the shown map for the hero's own attacks; null without one.</summary>
    AreaLineOfFire? HeroLineOfFire();
    /// <summary>The critter a key of the shown map names, a companion carried from another map included; null without combat values.</summary>
    AreaCombatTarget? TargetOf(AreaObjectKey key);
    // ---- effects ----
    /// <summary>What follows a hit on a critter (floaters, sounds, stun, awards, the drawn bodies).</summary>
    void CritterHit(AreaCombatTarget target, SessionAttackResult result, bool aimed, bool selfHitReachesTaunt, ValueTuple<int?>? weapon, AreaStrikeWeapon? sounding);
    /// <summary>ARC-MAGIC-5736 (PF17), Original only: a shot of the hero (<paramref name="attacker"/> null) or of an NPC met a target destroyed while it flew: the sounds of the hit, nothing else.</summary>
    void DestroyedHit(string? attacker, AreaObjectRecord struck, string entity, bool critical, AreaStrikeWeapon? weapon);
    /// <summary>A trap's shot struck a critter (the hero's own row for the hero), an object or a wall: its hit sounds at the shooter object, which stands at <paramref name="from"/>.</summary>
    void TrapShotHit(string shooter, CellCoord from, AreaObjectRecord struck);
    /// <summary>What follows a hit on a door, window, container, scenery or trap (floaters, the break steps, the witnesses).</summary>
    void ObjectHit(AreaObjectAttackTarget target, SessionObjectAttackResult result, AreaStrikeWeapon? weapon);
    void WallHit(AreaObjectRecord wall, SessionObjectAttackResult result, AreaStrikeWeapon? weapon);
    /// <summary>The round a response's combat-mode entry started stops the hero's walk and approaches.</summary>
    void InterruptForRound();
    /// <summary>The attack starter of the hero's response (0x4A9AD0 -> 0x434B00) on a critter or an object.</summary>
    void HeroAttacksBack(AreaCombatTarget? critter, AreaObjectAttackTarget? thing);
}

/// <summary>An aimed critter of the hero's shot (kept on the projectile): the critter as it stood at the shot and the aim of the attack.</summary>
public sealed record HeroShotCritter(AreaCombatTarget Target, HitLocation? Aim);

/// <summary>A throw of the hero's held item at a tile: the item (and the units and kind of a split stack) and the object the press named (ledger TT6).</summary>
public sealed record AreaHeroThrow(string Item, CellCoord Tile, int? Count = null, SessionItemKind? StackKind = null, AreaObjectKey? Pressed = null);

/// <summary>Why the hero's throw was not asked of the session.</summary>
public enum AreaHeroThrowRefusal { None, Companion, NoFacts, InFlight, CannotAct }

/// <summary>What the session made of a throw: its result, the critter it struck at the cast (null: a throw at the location), and the thrown item's facts.</summary>
public sealed record AreaHeroThrowOutcome(AreaHeroThrowRefusal Refusal, SessionHeroThrowResult? Result, AreaCombatTarget? Aimed, SessionGridMoveItem? Facts, SessionWearableItem? Wearable, int Range)
{
    public bool Hit => Result?.Attack?.Resolution?.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
    /// <summary>ARC-COMBAT-6465: the object or wall that is no critter the throw was launched at and hits without a roll; null for a throw at a critter or the location.</summary>
    public AreaHeroBlocker? Thing { get; init; }
    /// <summary>What the throw was launched at, for the log: the critter, the object or the wall; null for the location.</summary>
    public string? AimedEntity => Aimed?.Entity ?? Thing?.Object?.Entity ?? (Thing is null ? null : $"wall:{Thing.Row.Key.SourceIndex}");
}

/// <summary>The attack requests of the hero's own blows: what the session is asked, built from the host's facts.</summary>
public static class AreaHeroAttackRequests
{
    /// <summary>ARC-COMBAT-008: an attack of the hero on a critter, with both sides' worn items with their durability values, so the attack wears them (ARC-COMBAT-007).</summary>
    public static SessionAttack Critter(IProjectileLive live, GameSessionOwner owner, AreaCombatTarget struck, HitLocation? aim, int distance, SessionLineOfFire? line, bool inBed = false)
    {
        var row = struck.Row;
        CellCoord? cell = row.WorldX is not null && row.WorldY is not null ? live.NpcCell(row) : null;
        return new(struck.Build.Combat!)
        {
            // ARC-DEV-261 (GT198): the struck NPC's taking-damage script, with the hero as the attacker; the hero's own (a critical self-hit) has none.
            TakingDamage = recipient => recipient != DamageRecipient.Target || live.TakingDamageGoesOn(struck.Entity, SessionSpellCaster.Hero),
            HitScripts = live.HeroHitScripts(struck.Entity),
            // ARC-SCRIPT-2828: the worn armour's critical-hit scripts of a critical damage step on the struck NPC (or on the hero on a critical self-hit).
            ArmourScripts = live.HeroArmourScripts(struck.Entity),
            Aim = aim, Distance = distance,
            // ARC-COMBAT-015: the bow and firearms skills read the line of fire's cost and blocker (SC8).
            LineOfFire = line,
            HeroWorn = live.Combat!.HeroWornNow(owner, live.KitDurability),
            TargetWorn = live.Combat!.WornItems(owner, struck.Entity),
            // ARC-COMBAT-009: a critical drops the NPC's items where it stands (ARC-WORLD-092: where the AI walked it).
            TargetCell = cell,
            // ARC-WORLD-1149 (FR-LIGHT-011): the light at the target's cell, for the check's darkness penalty (0x4C8430, 0x4DCE10).
            TargetLight = cell is { } at ? live.CellLight(at.X, at.Y) : AttackRules.MaxLightLevel,
            // ARC-COMBAT-010: the original's draws choose the cell a dropped item lands on, over the shown map.
            DropMap = live.DropMap(),
            // ARC-MAGIC-060: the damage step's item events (ledger IC1-IC6): the hero's worn items fire on its hit (a cell weapon's Target_Hit, 0x4CBE70), the struck NPC's on being hit.
            ItemTriggers = live.ItemTriggers(),
            // ARC-COMBAT-1929: the target's facing and awareness of the hero decide a backstab (0x45F9D0).
            // ARC-COMBAT-1942 (0x4B2210 gates the bit on a PC or NPC target, built for the clicked target before 0x4B3170 retargets): a blow that pulled the occupant out of a bed is no backstab.
            Backstab = inBed ? null : live.AiBuilt?.HeroBackstabFacts(struck.Entity),
        };
    }
}
