using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerShopItems"/> asks of the client.</summary>
internal interface IShopItemsPort
{
    /// <summary>The state of the new character's session in the open shop; null while the shop is closed.</summary>
    (GameSessionVersion, GameRules)? ShopVersion { get; }
    SessionItemKind? KindInShop(string item);
    /// <summary>What a move between the hero and the holder would meet in the shop.</summary>
    AreaExchangeForecast? ForecastInShop(string holder, string item, SessionItemKind kind, bool take);
    /// <summary>What the item window says of a thing in the shop.</summary>
    AreaItemDescription? DescribeInShop(string item);
    /// <summary>The slots that a ware of the shop could take on the hero.</summary>
    IReadOnlyList<EquipmentSlot> WearSlotsInShop(string item);
}

/// <summary>The things in the shop before a new game. Their examine scripts do not run there and nothing is used, as with the mouse.</summary>
internal sealed class ViewerShopItems(IShopItemsPort client) : IViewerThingFacts
{
    private readonly IShopItemsPort _client = client;

    public (GameSessionVersion, GameRules)? Version => _client.ShopVersion;

    public SessionItemKind? KindOf(string item) => _client.KindInShop(item);

    public AreaItemDescription? Describe(string item, bool examine) => _client.DescribeInShop(item);

    public AreaItemUseFacts? UseFacts(string item) => null;

    public AreaExchangeForecast? ExchangeForecast(string holder, string item, bool take) => KindOf(item) is { } kind ? _client.ForecastInShop(holder, item, kind, take) : null;

    public IReadOnlyList<EquipmentSlot> HolderWearSlots(string item) => _client.WearSlotsInShop(item);
}
