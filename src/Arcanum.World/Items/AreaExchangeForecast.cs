using Arcanum.Session;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

/// <summary>
/// What a move across the two sides of a loot window or of a companion's window would meet, asked before it: the answer of the receiver's insert check, which a right release asks before it lifts anything
/// (0x57431D; <see cref="AreaLootMoves.RefusedBeforeLift"/>), and where the thing would lie in the hero's bag. Nothing moves, no script runs and nothing is told.
/// </summary>
/// <param name="Place">The first free place in the hero's bag; null for a gift, for a thing that joins another, and with a refusal.</param>
/// <param name="Joins">The thing joins coins, ammunition or a key ring the hero has.</param>
public sealed record AreaExchangeForecast(SessionInsertVerdict Verdict, InventoryGridItem? Place = null, bool Joins = false)
{
    public bool Goes => Verdict == SessionInsertVerdict.Accepted;

    /// <summary>The holder's thing would go to the hero, a pile whole.</summary>
    public static AreaExchangeForecast Take(GameSessionOwner session, AreaInventoryHost host, string holder, string item, SessionItemKind kind)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (AreaLootMoves.TakeRefused(session, host, holder, item) is { Verdict: { } refused }) return new(refused);
        var held = session.QueryHeroKit().Select(own => own.Kind).Concat(session.QueryPcInventory().Select(own => own.Kind)).Concat(session.QueryMadeItems().Select(own => own.Kind));
        var joins = kind.Type switch
        {
            SessionItemType.Gold => session.QueryGold() > 0, SessionItemType.Ammo => held.Any(own => own.Type == SessionItemType.Ammo && own.Prototype == kind.Prototype),
            SessionItemType.Key => session.HoldsKeyRing(SessionEventKinds.PlayerEntity), _ => false,
        };
        if (joins) return new(SessionInsertVerdict.Accepted, Joins: true);
        // A switched-off thing keeps its cells, so the grid of the session is asked, not the one of a window.
        var occupied = InventoryGridRules.Occupied(session.QueryHeroGrid().Items.Select(own => new InventoryGridItem(own.Slot, own.Width, own.Height)), SessionHeroGrid.Rows);
        var (width, height) = session.QueryItemCells(item);
        return new(SessionInsertVerdict.Accepted, InventoryGridRules.FindSlot(occupied, width, height) is >= 0 and var slot ? new(slot, width, height) : null);
    }

    /// <summary>The hero's thing would go to the holder, a pile whole.</summary>
    public static AreaExchangeForecast Give(GameSessionOwner session, AreaInventoryHost host, string holder, string item, SessionItemKind kind)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        return new(AreaLootMoves.InsertVerdict(session, host, holder, item, kind));
    }
}
