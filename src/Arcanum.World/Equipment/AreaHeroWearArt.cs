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

    /// <summary>
    /// The armour part of the art the hero is shown with (0x504030 of its current art): 0 bare, 1..8 in a body armour, 0 in a Trait component's monster body, whose art id is made with that part 0. Null without a hero, for a
    /// race without a body and for a worn body armour whose facts do not read: an unread armour is no bare hero.
    /// </summary>
    /// <param name="facts">The wear facts of an item the hero holds.</param>
    public static int? ArmorPart(GameSessionOwner session, SessionWearableLookup facts)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(facts);
        if (session.QueryHero() is not { } hero || HeroBody.For(hero.Race, hero.Gender) is not { } bare) return null;
        if (session.QueryTraitArt(SessionSpellCaster.Hero) is { IsValid: true } trait) return HeroBody.Monster(trait.Species, trait.Palette).Armor;
        if (session.QueryEquipment().Worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Armor) is not { } worn) return bare.Armor;
        return facts(worn.Entity) is { } known ? bare.Wearing(known.UseArt)?.Armor : null;
    }

    private static bool Holds(HeroBody body, EquipmentSlot slot, SessionWearableItem item, IReadOnlyDictionary<EquipmentSlot, SessionWearableItem> worn, Func<uint, bool>? exists)
    {
        const uint stand = BodyArmorArtRules.CritterArt << 28;
        var dressed = worn.TryGetValue(EquipmentSlot.Armor, out var armor) ? body.Wearing(armor.UseArt) ?? body : body;
        return AreaRestockHost.ArtHolds(slot, item, worn, dressed.Selector(stand), body.Selector(stand), exists);
    }
}

/// <summary>ARC-RENDER-5417: which refusals of a wear the original shows in the message window, by what asked for it.</summary>
public enum HeroWearMessages
{
    /// <summary>The window's button and release on a slot: every code of the wear check and the no-drop flag's (IW3).</summary>
    Window,
    /// <summary>The item hotkey: the wear check's codes; an item or occupant that cannot leave is refused silently.</summary>
    Hotkey,
    /// <summary>The item-and-spell hotkey wields without a message (HK3).</summary>
    None,
}

/// <summary>ARC-RENDER-5417: one wear the player asked for, with the hero's art test and the message of its refusal.</summary>
public static class AreaHeroWear
{
    public static EquipmentMutationResult Equip(GameSessionOwner session, string item, EquipmentSlot slot, SessionWearableItem wearable, SessionWearArtCheck art, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts, ISessionItemTriggers? triggers, HeroWearMessages messages)
    {
        ArgumentNullException.ThrowIfNull(session);
        var occupied = session.QueryEquipment().Worn.Any(worn => worn.Slot == slot && worn.Entity != item);
        var result = session.Equip(session.Version, item, slot, wearable, art, insertCheck, scripts, triggers);
        if (result.Failure == GameSessionFailure.WearRefused && (messages == HeroWearMessages.Window || messages == HeroWearMessages.Hotkey && result.Refusal != EquipmentRefusal.NotDroppable))
            session.NoteWearRefused(result.Refusal);
        // The occupant the pack cannot take back is named to the player (0x574DD9); an item alone that its own pack no longer takes goes back silently (0x5788C0; ledger R6261-3).
        if (messages == HeroWearMessages.Window && occupied && (result.RolledBack || result.Failure == GameSessionFailure.InsertRefused) && result.Verdict is { } verdict)
            session.NoteHeroTransferRefusal(new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, verdict, session.Version));
        return result;
    }

    /// <summary>The hero's own coins, ammunition or other thing of a type without a slot, released on a slot of its doll (0x574BF7, ledger R6514-1): the wear test's refusal, noted for the message
    /// window, and nothing moves. Null for a weapon, an armour or a generic item, which <see cref="Equip"/> tests, and for a thing that is gone.</summary>
    public static EquipmentMutationResult? RefusedWithoutSlot(GameSessionOwner session, AreaInventoryHost host, string item, SessionItemKind kind, EquipmentSlot slot, SessionWearArtCheck art)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (kind.Type is SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic) return null;
        return AreaLootMoves.RefusedOnHeroSlot(session, host, item, kind, slot, art) is { } refusal and not EquipmentRefusal.None
            ? new(GameSessionDisposition.Rejected, GameSessionFailure.WearRefused, refusal, null, null, session.Version) : null;
    }

    /// <summary>The wear check of another holder's item released on the hero's doll, before anything moves (IW35): the refusal, noted for the message window. An
    /// occupant is the caller's, and silent (0x574CB0; ledger R6261-3).</summary>
    public static EquipmentRefusal Refusal(GameSessionOwner session, SessionWearableItem wearable, EquipmentSlot slot, SessionWearArtCheck art)
    {
        ArgumentNullException.ThrowIfNull(session);
        var refusal = session.QueryWearRefusal(wearable, slot, art);
        session.NoteWearRefused(refusal);
        return refusal;
    }
}
