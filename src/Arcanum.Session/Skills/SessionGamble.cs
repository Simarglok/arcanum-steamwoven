using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// A bet's inputs (ARC-UI-1740): the merchant's NPC, its Gambling level (the opposed value of the check), the merchant's item, the units
/// staked (a stack's are the ones chosen; a win moves them, a loss none) and the unit price the hero pays on a loss (the barter quote), the kinds a new stack and a new coin pile take, and
/// the merchant's substitute container when the shown list is its. ARC-UI-2139: with <paramref name="WornItem"/> the item is one the merchant wears (the doll view's
/// lifted item): a win's move takes it off its slot (<see cref="GameSessionOwner.BarterBuy"/>'s worn move, over <paramref name="NpcWearer"/>), no container.
/// </summary>
public sealed record SessionGambleBet(string Npc, int MerchantLevel, string Item, int Count, int UnitPrice, SessionItemKind NewStackKind,
    SessionItemKind PileKind, string? Container = null, bool WornItem = false, SessionNpcWieldScripts? NpcWearer = null)
{
    /// <summary>Why <paramref name="count"/> units cannot be staked of an ammunition stack of <paramref name="ammo"/> units, of a pile of <paramref name="coins"/>, or (both null) of a single item; null when they can.</summary>
    internal static GameSessionFailure? UnitsRefusal(int? ammo, int? coins, int count) =>
        ammo is { } units ? units < count ? GameSessionFailure.AmmoShort : null
        : coins is { } pile ? pile < count ? GameSessionFailure.GoldShort : null
        : count != 1 ? GameSessionFailure.InvalidItem : null;

    /// <summary>The hero's Gambling check against the merchant's level on the roll thrown before.</summary>
    internal static SkillCheckRequest Against(SkillCheckRequest hero, int merchantLevel, int? roll) =>
        hero with { Effectiveness = hero.Effectiveness with { OpponentValue = merchantLevel }, GamblingRoll = roll };
}

/// <summary>
/// One bet's outcome: the disposition and failure, the skill check (null when refused before it ran), whether the hero won, the move
/// (the barter buy at price 0 on a win; on a loss only the payment, the item stays with the merchant, ARC-UI-2215), the coins the hero paid in all (0 on a win), whether the hero's gambling fate point was
/// used, and the version after the call.
/// </summary>
public sealed record SessionGambleResult(GameSessionDisposition Disposition, GameSessionFailure Failure, SkillCheckResult? Check, bool Won,
    InventoryMutationResult? Move, int Paid, bool FateUsed, GameSessionVersion Version)
{
    public bool Settled => Disposition == GameSessionDisposition.Changed;
}

/// <summary>
/// The throw of a bet ahead of its settlement (<see cref="GameSessionOwner.ThrowGamblingBet"/>): the check, or null with the failure that kept it from being thrown, and whether the hero's
/// gambling fate point was used.
/// </summary>
public sealed record SessionGambleThrow(GameSessionFailure Failure, SkillCheckResult? Check, bool FateUsed);
