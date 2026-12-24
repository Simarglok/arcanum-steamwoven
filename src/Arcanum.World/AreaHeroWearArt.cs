using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5417 (ledger BA6, WA7, WA8): the wear check's art test (0x464D20) for the hero, the one an NPC's wield asks (<see cref="AreaRestockHost.ArtHolds"/>): the hero's art is its race and
/// gender's body (<see cref="HeroBody.For"/>) in the body armour it wears at that moment. Yes without a hero, for a race without a body and for a hero in a Trait component's body, as for an NPC.
/// </summary>
public static class AreaHeroWearArt
{
    /// <summary>The answer for a best-items wield, which names what the hero wears at each step.</summary>
    /// <param name="exists">Whether a critter art id's file exists (<see cref="AreaCritterArtFiles.Exists"/>); null when the host has no art files: then only the parts are tested.</param>
    public static SessionWieldArtCheck Wield(GameSessionOwner session, Func<uint, bool>? exists)
    {
        ArgumentNullException.ThrowIfNull(session);
        var bare = session.QueryHero() is { } hero && session.QueryTraitArt(SessionSpellCaster.Hero) is null ? HeroBody.For(hero.Race, hero.Gender) : null;
        return (slot, item, worn) => bare is not { } body || Holds(body, slot, item, worn, exists);
    }

    /// <summary>The answer for one wear of the player's, over what the hero wears now; ask for it right before the wear.</summary>
    /// <param name="facts">The wear facts of an item the hero holds; a worn item without facts counts as none.</param>
    public static SessionWearArtCheck Wear(GameSessionOwner session, SessionWearableLookup facts, Func<uint, bool>? exists)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var check = Wield(session, exists);
        var worn = new Dictionary<EquipmentSlot, SessionWearableItem>();
        foreach (var item in session.QueryEquipment().Worn)
            if (facts(item.Entity) is { } known) worn[item.Slot] = known;
        return (slot, item) => check(slot, item, worn);
    }

    private static bool Holds(HeroBody body, EquipmentSlot slot, SessionWearableItem item, IReadOnlyDictionary<EquipmentSlot, SessionWearableItem> worn, Func<uint, bool>? exists)
    {
        const uint stand = BodyArmorArtRules.CritterArt << 28;
        var dressed = worn.TryGetValue(EquipmentSlot.Armor, out var armor) ? body.Wearing(armor.UseArt) ?? body : body;
        return AreaRestockHost.ArtHolds(slot, item, worn, dressed.Selector(stand), body.Selector(stand), exists);
    }
}
