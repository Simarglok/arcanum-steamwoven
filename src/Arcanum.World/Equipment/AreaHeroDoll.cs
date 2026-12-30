using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// The releases on a slot of the hero's doll (0x574BF7, ledger IW35, R6514-1) for one session: the game's own in play, or the new character's in the shop before a new game. It holds what the wear test and the wear itself read:
/// the inventory host, the kit's wear facts by kit number, the art files, and the item scripts and item spells of that session.
/// </summary>
/// <param name="ArtExists">Whether a critter art id's file exists; null: only the art's parts are tested.</param>
/// <param name="Triggers">The executors of an item's spells; without them an item with spells is not worn.</param>
public sealed record AreaHeroDoll(GameSessionOwner Session, AreaInventoryHost Host, IReadOnlyList<SessionWearableItem?>? KitWear, Func<uint, bool>? ArtExists, ISessionItemScriptHost? Scripts, ISessionItemTriggers? Triggers)
{
    private SessionWearArtCheck Art => AreaHeroWearArt.Wear(Session, entity => Host.Wearable(Session, entity, KitWear), ArtExists);

    /// <summary>The hero's own thing released on a slot: worn there, or refused with its line noted. Coins, ammunition and whatever else has no slot are asked the wear test too. Null: the item's facts do not read, and nothing is told.</summary>
    public EquipmentMutationResult? Wear(string item, SessionItemKind? kind, EquipmentSlot slot) =>
        Host.Wearable(Session, item, KitWear) is { } wearable ? AreaHeroWear.Equip(Session, item, slot, wearable, Art, Host.InsertCheck, Scripts, Triggers, HeroWearMessages.Window)
        : kind is { } known ? AreaHeroWear.RefusedWithoutSlot(Session, Host, item, known, slot, Art) : null;

    /// <summary>Whether a thing of the other side may go to a slot, asked before it is taken or bought. The refusal of the wear test has its line noted; null: the item's facts do not read.</summary>
    public EquipmentRefusal? Refusal(string item, SessionItemKind? kind, EquipmentSlot slot) =>
        kind is { } known ? AreaLootMoves.RefusedOnHeroSlot(Session, Host, item, known, slot, Art) : null;

    /// <summary>Whether the hero wears something in a slot: the other side's thing then goes back silently in the windows of trade and theft.</summary>
    public bool Taken(EquipmentSlot slot) => Session.QueryEquipment().Worn.Any(worn => worn.Slot == slot);
}
