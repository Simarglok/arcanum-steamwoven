using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerShopItems"/> asks of the client.</summary>
internal interface IShopItemsPort
{
    /// <summary>The new character's session in the open shop, and the host of the shop's map; null while the shop is closed.</summary>
    (GameSessionOwner Session, AreaInventoryHost Host)? Shop { get; }
    SessionItemKind? KindOf(GameSessionOwner session, string item);
    /// <summary>What the item window says of a thing in the shop.</summary>
    AreaItemDescription? DescribeInShop(string item);
}

/// <summary>The things in the shop before a new game. No scripts of theirs run there and nothing is worn or used, as with the mouse.</summary>
internal sealed class ViewerShopItems(IShopItemsPort client) : IViewerThingFacts
{
    private readonly IShopItemsPort _client = client;

    public (GameSessionVersion, GameRules)? Version => _client.Shop is { } shop ? (shop.Session.Version, shop.Session.Rules) : null;

    public SessionItemKind? KindOf(string item) => _client.Shop is { } shop ? _client.KindOf(shop.Session, item) ?? shop.Session.QueryPrototypeItemKind(item) : null;

    public AreaItemDescription? Describe(string item, bool examine) => _client.DescribeInShop(item);

    public AreaItemUseFacts? UseFacts(string item) => null;

    public AreaExchangeForecast? ExchangeForecast(string holder, string item, bool take) => _client.Shop is not { } shop || KindOf(item) is not { } kind ? null
        : take ? AreaExchangeForecast.Take(shop.Session, shop.Host, holder, item, kind) : AreaExchangeForecast.Give(shop.Session, shop.Host, holder, item, kind);

    public IReadOnlyList<EquipmentSlot> HolderWearSlots(string item) => [];
}
