using Arcanum.Data.Combat;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The pictures of the items the inventory, loot and barter windows show, by item, each read once in a game: the inventory art (grid, hand, cursor) and the picture a worn item has on a doll. A picture that does not
/// read is remembered as none and said once in the log. (ARC-UI-6179)
/// </summary>
internal sealed class InventoryItemPictures
{
    private readonly Dictionary<(string Item, bool Worn, bool RingWithKeys), Texture2D?> _read = [];
    private ObjectMark? _game;

    public void Forget() => _read.Clear();

    /// <summary>The picture of <paramref name="item"/> in <paramref name="game"/>. <paramref name="facts"/> gives its kind and its map row's fields (null: its prototype's); it is asked at the first reading only. A key ring has one picture without keys and one with them (<paramref name="ringWithKeys"/>).</summary>
    public Texture2D? Of(string item, bool worn, ObjectMark game, AreaItemIcons icons, Func<(SessionItemKind Kind, CombatFields? Row)?> facts, bool ringWithKeys = false)
    {
        if (!ReferenceEquals(_game, game)) { _read.Clear(); _game = game; }
        if (_read.TryGetValue((item, worn, ringWithKeys), out var known)) return known;
        Texture2D? texture = null;
        if (facts() is var (kind, row))
        {
            var (frame, detail, failure) = worn ? icons.WornFrame(kind, row) : Plain(icons.InventoryFrame(kind, row, ringWithKeys));
            if (failure is not null) GD.Print($"ARC-UI-6179 worn item={item} drawn with its inventory art: {failure}");
            if (frame is not null) texture = ItemPictures.Texture(frame);
            else GD.Print($"ARC-UI-051 inventory item-art item={item} not read: {detail}");
        }
        _read[(item, worn, ringWithKeys)] = texture;
        return texture;
    }

    private static (AreaInterfaceFrame? Frame, string Detail, string? Failure) Plain((AreaInterfaceFrame? Frame, string Detail) read) => (read.Frame, read.Detail, null);
}
