using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The name of an item that has no object row (made by the session, of the starting kit), by the original's one name function 0x441B60 (<see cref="ObjectDisplayName.Resolve(int, ObjectFieldReader, ObjectDescriptionCatalog, CritterRecognition)"/>):
/// such an item is a copy of its prototype, so it reads the prototype's fields, over what the session kept of the item itself. An item with a row is named by <see cref="AreaHoverIndex.Text"/>, the same function over the row. Pure.
/// </summary>
public static class AreaItemNames
{
    private const uint HexedFlag = 0x40;

    /// <summary>The shown name, never empty: a bracketed label when it does not resolve. Without the prototype's fields it is the item's own description.</summary>
    /// <param name="tracked">What the session keeps of the item (<see cref="GameSessionOwner.QueryItemWeight"/>).</param>
    /// <param name="markedIdentified">The session's identification mark (<see cref="GameSessionOwner.QueryItemIdentified"/>).</param>
    public static string Of(SessionItemKind kind, CombatFields? prototype, SessionItemWeight? tracked, bool markedIdentified, ObjectDescriptionCatalog? catalog)
    {
        if (catalog is null || Tracked(prototype, tracked)?.Item is not { } item) return AreaInventoryHost.KindName(kind, catalog);
        var type = (int)kind.Type;
        return AreaHoverIndex.Shown(type, ObjectDisplayName.Resolve(type, Reader(kind, item, tracked, markedIdentified), catalog, CritterRecognition.Recognized))
            ?? $"[{AreaHoverIndex.TypeName(type)}: unnamed]";
    }

    /// <summary>The fields the name function reads of an item without a row; <paramref name="item"/> is its prototype's after <see cref="Tracked"/>.</summary>
    public static ObjectFieldReader Reader(SessionItemKind kind, CombatItemFields item, SessionItemWeight? tracked, bool markedIdentified) => slot => slot switch
    {
        ObjectDisplayName.ItemFlagsSlot => unchecked((int)(markedIdentified ? item.Flags | ObjectDisplayName.IdentifiedItemFlag : item.Flags)),
        ObjectDisplayName.ItemComplexitySlot => item.MagickTechComplexity,
        ObjectDisplayName.DescriptionSlot => kind.Description,
        ObjectDisplayName.ItemUnknownDescriptionSlot => tracked is { UnknownDescription: > 0 } own ? own.UnknownDescription : item.UnknownDescription,
        ObjectDisplayName.KeyIdSlot => tracked?.KeyId ?? item.KeyId,
        _ => null,
    };

    /// <summary>ARC-WORLD-4191: an item with no map row of its own, read from its prototype's fields, over what the session kept of the map instance it came from (<see cref="SessionItemWeight"/>):
    /// its complexity (field 0x60) and hexed mark (item flag 0x40), which a map record may set apart from its prototype (the Hexed Dagger of Bessie Toone's mine is a plain dagger prototype), so that the
    /// item still shows as magickal and not identified after it left the map that held its row. The unknown description is read by <see cref="Reader"/>.</summary>
    public static CombatFields? Tracked(CombatFields? fields, SessionItemWeight? tracked)
    {
        if (fields?.Item is not { } item || tracked is not { } own) return fields;
        var complexity = own.Complexity != 0 ? own.Complexity : item.MagickTechComplexity;
        var flags = own.Hexed ? item.Flags | HexedFlag : item.Flags;
        return complexity == item.MagickTechComplexity && flags == item.Flags ? fields : fields with { Item = item with { MagickTechComplexity = complexity, Flags = flags } };
    }
}
