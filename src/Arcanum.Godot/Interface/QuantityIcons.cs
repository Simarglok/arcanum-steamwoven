using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The icon of the kind the quantity pane asks about (0x551210): gold, or an ammunition type 0..3 (the type of the stack's line); an item art of place 2 read through the content stack, once for a question.</summary>
internal sealed class QuantityIcons
{
    private (object Move, object Icons)? _key;
    private Texture2D? _icon;

    /// <summary>The icon for the question <paramref name="move"/>. <paramref name="ammoType"/> gives the stack's type, and whether its line reads yet: one that does not is looked for again next frame.</summary>
    public Texture2D? Of(object move, SessionItemType kind, AreaItemIcons icons, Func<(bool Read, int? Type)> ammoType)
    {
        var key = (move, (object)icons);
        if (_key == key) return _icon;
        _icon = null;
        uint? aid = null;
        if (kind == SessionItemType.Gold) aid = QuantityPaneRules.IconArtId(true, 0);
        else if (kind == SessionItemType.Ammo)
        {
            var (read, found) = ammoType();
            if (!read) return null;
            // A type the pane leaves unset (4, 5) stays unset.
            if (found is { } type) aid = QuantityPaneRules.IconArtId(false, type);
        }
        _key = key;
        if (aid is { } id)
        {
            var (frame, detail) = icons.PaperFrame(id);
            GD.Print($"ARC-UI-1884 quantity icon aid=0x{id:X8} {(frame is null ? "not read" : $"{frame.Width}x{frame.Height}")} {detail}");
            if (frame is not null) _icon = ItemPictures.Texture(frame);
        }
        return _icon;
    }
}
