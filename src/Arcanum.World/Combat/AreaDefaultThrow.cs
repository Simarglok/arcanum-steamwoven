using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4777 (viewer rules slice S3 remainder (f5)): the attack of a wielded weapon that "default throws" (weapon flag 0x200, ledger RH2) starts the throw goal 37 with the item at the target's tile instead of an
/// attack goal (ARC-COMBAT-2524, ARC-COMBAT-3982): the click on a critter or an object and the attack starter (the attack-back). The viewer and the quest kit call the same decisions; each puts the item on its own
/// game cursor and presses the tile.
/// </summary>
public sealed class AreaDefaultThrow
{
    /// <summary>The wielded weapon the default throw put on the cursor for the throw goal; null when none waits.</summary>
    public string? Item { get; private set; }

    /// <summary>The hero's wielded kit item's number (1-based), or null when the hero wields nothing from its kit.</summary>
    public static int? WieldedKitNumber(GameSessionOwner? owner) =>
        owner?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon) is { Entity: { } wielded }
        && wielded.StartsWith("kit:", StringComparison.Ordinal)
        && int.TryParse(wielded.AsSpan(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
        && number >= 1 ? number : null;

    /// <summary>The stored weight of the wielded kit weapon when it "default throws" (<see cref="AreaStartingHero.KitThrowWeight"/>); null for a weapon that stays in the hand.</summary>
    public static int? KitWeight(GameSessionOwner? owner, IReadOnlyList<int?>? kit) =>
        WieldedKitNumber(owner) is { } number && kit is not null && number <= kit.Count ? kit[number - 1] : null;

    /// <summary>The wielded weapon's projectile art (field 127, ledger PF2: read from the weapon itself, whatever it came from): a smoke's or test's <paramref name="lent"/> art, else the one of the wielded item's stored
    /// values (<see cref="AreaInventoryHost.HeldItemWear"/>); null for none (-1), bare hands and a weapon that does not read.</summary>
    public static int? MissileArt(GameSessionOwner? owner, int? lent, AreaInventoryHost? inventory, IReadOnlyList<SessionWearItem?>? kit) =>
        lent ?? (owner?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon) is { Entity: { } wielded }
            && inventory?.HeldItemWear(owner, wielded, kit)?.MissileArt is { } art ? unchecked((int)art) : null);

    /// <summary>ARC-COMBAT-017, ARC-COMBAT-018 (ledger TW1, RH2): the throw of a shot of a weapon that "default throws", with its stored weight (<paramref name="weight"/>) and the goal target's tile, from which a
    /// missed throw scatters; null for a weapon that stays in the hand.</summary>
    public static SessionThrow? OfGoal(int? weight, AreaHeroAttackGoal goal, Func<string, IReadOnlyList<int>?>? spareScripts = null)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return weight is { } w ? new(w) { Target = goal.Tile, SpareScripts = spareScripts } : null;
    }

    /// <summary>ARC-COMBAT-3862, ARC-COMBAT-3981 (ledger ATB5, TA2): whether an attack of the hero takes the default-throw branch (<see cref="HeroAttackBackRules.TakesDefaultThrow"/> over the wielded weapon).
    /// <paramref name="weight"/> is the default-throw weight of the wielded weapon, null without the flag. Once taken, no attack goal starts, whether or not the throw does.</summary>
    public static bool Takes(GameSessionOwner? owner, int? weight) =>
        HeroAttackBackRules.TakesDefaultThrow(weight is not null, owner?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon)?.Item);

    /// <summary>
    /// The default throw at <paramref name="tile"/> (the target's: a critter's tile or an object's location, never the object). A click while the weapon waits on the cursor for the throw goal's first node is a
    /// repeat click and is taken while the run is pending. The item is the session's choice: a click's is a spare of the weapon's prototype else the wielded one, the attack starter's (<paramref name="starter"/>) the
    /// wielded one. <paramref name="press"/> puts it on the cursor and presses the tile (false: no throw started, then <paramref name="release"/> empties the cursor). True when a throw started or was refused;
    /// false when there was nothing to start.
    /// </summary>
    public bool Try(GameSessionOwner owner, int? weight, bool starter, CellCoord tile, string? cursorItem, bool throwRunning, Func<string, CellCoord, bool> press, Action release,
        Func<string, IReadOnlyList<int>?>? spareScripts = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(press);
        ArgumentNullException.ThrowIfNull(release);
        if (cursorItem is not null) return cursorItem == Item && throwRunning;
        if (weight is not { } w || (starter ? owner.QueryAttackStartThrowItem(new(w)) : owner.QueryDefaultThrowItem(new(w) { SpareScripts = spareScripts })) is not { } item) return false;
        Item = item;
        // A throw that did not start leaves the weapon where it is: the cursor holds it only until the throw goal's first node.
        if (!press(item, tile)) { Item = null; release(); }
        return true;
    }

    /// <summary>The throw goal of <paramref name="item"/> ended: true when it was the default throw's (its cursor is to be emptied).</summary>
    public bool Ends(string item)
    {
        if (Item != item) return false;
        Item = null;
        return true;
    }

    /// <summary>The tile the default throw at a target goes to: a critter's cell, an object's live location; null for an object that is gone.</summary>
    public static CellCoord? Tile(IProjectileLive live, GameSessionOwner owner, AreaObjectRecord row, bool critter)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(row);
        return critter ? live.NpcCell(row) : live.LiveCell(owner, row);
    }
}
