using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The names by which the host and the rest of the session read what a holder has. Each only passes on to <see cref="HolderStocks"/>, which says what the call answers; the last lines are what it asks back.
/// </summary>
public sealed partial class GameSessionOwner : IHolderStocksPort
{
    /// <inheritdoc cref="HolderStocks.QueryHolderItems"/>
    public IReadOnlyList<SessionInventoryItem>? QueryHolderItems(string holder) => _stocks.QueryHolderItems(holder);

    private bool KnownNpc(string npc) => _stocks.KnownNpc(npc);
    private bool KnownContainer(string container) => _stocks.KnownContainer(container);
    private bool ShownContainer(string container) => _stocks.ShownContainer(container);
    /// <summary>The first item of that name in the list of a container of the actor's map; null when it has none, is broken or is no container of that map. The dialog's condition and its give action both ask it, so they agree.</summary>
    internal SessionInventoryItem? StockedNamed(string container, int name) =>
        ShownContainer(container) ? QueryHolderItems(container)!.FirstOrDefault(item => QueryItemName(item.Entity, item.Facts.Kind.Name) == name) : null;
    private int SeedItemCount(string npc, SessionHolderKind kind = SessionHolderKind.Npc) => _stocks.SeedItemCount(npc, kind);
    private SessionSeedItem? SeedListing(string npc, string item) => _stocks.SeedListing(npc, item);
    private (string Entity, int Quantity, SessionItemFacts? Facts)? NpcPile(string npc, SessionHolderKind kind = SessionHolderKind.Npc) => _stocks.NpcPile(npc, kind);
    private IEnumerable<(string Entity, int Quantity, SessionItemFacts? Facts)> HolderPiles(string holder, SessionHolderKind kind, bool ownList = false) => _stocks.HolderPiles(holder, kind, ownList);
    private IEnumerable<(SessionAmmoRecord Stack, int Prototype)> NpcStacks(string npc) => _stocks.NpcStacks(npc);
    private IEnumerable<(SessionAmmoRecord Stack, int Prototype)> ContainerStacks(string container) => _stocks.ContainerStacks(container);
    internal SessionAmmoRecord? NpcStackOfType(string npc, int ammoType) => _stocks.NpcStackOfType(npc, ammoType);
    private SessionAmmoRecord? ContainerStackOfType(string container, int ammoType) => _stocks.ContainerStackOfType(container, ammoType);
    private SessionAmmoRecord? ContainerStackOf(string container, int prototype) => _stocks.ContainerStackOf(container, prototype);

    CellCoord? IHolderStocksPort.SpillCell(SessionMapId map, InventoryDomain.Seed seed, string holder) => SpillCell(map, seed, holder);
    CellCoord? IHolderStocksPort.DroppedCell(SessionMapId map, InventoryDomain.Seed seed, string item) => DroppedCell(map, seed, item);
    bool IHolderStocksPort.Dropped(string item) => Dropped(item);
}
