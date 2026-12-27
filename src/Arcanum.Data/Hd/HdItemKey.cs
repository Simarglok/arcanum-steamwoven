namespace Arcanum.Data.Hd;

/// <summary>
/// The place of an item's picture (<c>art/item/*.art</c>, the inventory's and the worn one) in an HD pack: an ordinary sprite entry of the pack's <c>interface</c> slice, keyed by
/// <see cref="HdInterfaceKey"/> with the path <c>art/item/&lt;file&gt;</c>, frame 0 and the palette slot in effect, for an item's colours are the palettes of one file. Its pictures lie in a folder of
/// their own, so the parts of the pack that serve window art can leave them out. (ARC-UI-6180)
/// </summary>
public static class HdItemKey
{
    public const string Folder = "art/item/";

    /// <summary>Where the item pictures of a laid-out pack lie, and how the importer names them in a staging pack.</summary>
    public const string PackFolder = "interface/items/", StagedPrefix = "interface/item-";

    /// <summary>True for the pack file of an item's picture.</summary>
    public static bool IsPackFile(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.StartsWith(PackFolder, StringComparison.Ordinal) || file.StartsWith(StagedPrefix, StringComparison.Ordinal);
    }

    /// <summary>The path hashed as the name, from a plain file name or a path under <see cref="Folder"/>; false for anything else.</summary>
    public static bool TryPath(string? name, out string path)
    {
        path = "";
        if (string.IsNullOrWhiteSpace(name)) return false;
        var text = name.Replace('\\', '/').ToLowerInvariant();
        if (text.StartsWith(Folder, StringComparison.Ordinal)) text = text[Folder.Length..];
        if (!text.EndsWith(".art", StringComparison.Ordinal) || text.Length <= 4 || !Area.AreaObjectArt.Safe(text)) return false;
        path = Folder + text;
        return true;
    }
}
