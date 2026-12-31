using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Data.Objects;

namespace Arcanum.World;

/// <summary>The names of creatures that are not there yet: a critter made from a prototype carries the prototype's description, which somebody who knows it reads as its name. Each prototype is read once for one module's reader and texts.</summary>
public sealed class AreaCreatureNames
{
    private readonly Dictionary<int, string?> _names = [];
    private (Func<int, PrototypeFile> Read, ObjectDescriptionCatalog Texts)? _from;

    /// <summary>The name of the creature of prototype file <paramref name="prototype"/>; null for a prototype of anything else, one without a text, or while the reader or the texts are not there.</summary>
    public string? Of(Func<int, PrototypeFile>? read, ObjectDescriptionCatalog? texts, int prototype)
    {
        if (read is null || texts is null) return null;
        if (_from is not { } from || from.Read != read || !ReferenceEquals(from.Texts, texts)) { _names.Clear(); _from = (read, texts); }
        if (_names.TryGetValue(prototype, out var known)) return known;
        // The place and the identity of the row are nobody's: only its description is read.
        var row = CreatedObjectRows.Critter(read, prototype, "oid:name", 1, 0, 0).Row;
        return _names[prototype] = row is null ? null : AreaDialogNames.NpcNameSource(() => texts)(row);
    }
}
