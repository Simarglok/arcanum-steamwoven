namespace Arcanum.Data.Area;

/// <summary>The ART file and frame selection an art id of a portal (class 3, ARC-SCRIPT-1778), scenery (class 4), item (class 6), container (class 7) or eye candy
/// (class 14, ARC-MAGIC-017) names.</summary>
/// <param name="Path">The content path, under <c>art/portal/</c>, <c>art/scenery/</c>, <c>art/item/</c>, <c>art/container/</c> or <c>art/eye_candy/</c>.</param>
/// <param name="Lookup">The art id the selection is keyed by (an item's without its two palette-free bits).</param>
public sealed record AreaObjectArtPath(string Path, uint Lookup, int Nominal, int Group, int Frame, int Palette);

public enum AreaObjectArtStatus { Resolved, OtherClass, Unsupported, UnnamedNumber, UnsafeName }

/// <summary>The resolution of one art id (<see cref="AreaObjectArt.Resolve"/>): the path when <see cref="Status"/> is Resolved.</summary>
public sealed record AreaObjectArtResolution(AreaObjectArtStatus Status, AreaObjectArtPath? Path, string Detail);

/// <summary>
/// ARC-RENDER-033: the original's art names of the object classes a map draws from name tables (the rules the area owner applies
/// to every body, here for an art id a body does not draw at T0: a scenery's destroyed ART, an item lying in an inventory). The
/// name tables are the plan's mapping files (<see cref="MappingPath"/>), read by the caller in content-stack order.
/// </summary>
public static class AreaObjectArt
{
    /// <summary>The name table of a mapping role a class-4, -6 or -7 art id reads (the area plans bind the same paths).</summary>
    public static string MappingPath(AreaMappingRole role) => role switch
    {
        AreaMappingRole.Portal => "art/portal/portal.mes",
        AreaMappingRole.Scenery => "art/scenery/scenery.mes",
        AreaMappingRole.Container => "art/container/container.mes",
        AreaMappingRole.ItemGround => "art/item/item_ground.mes",
        AreaMappingRole.EyeCandy => Arcanum.Data.Magic.EyeCandyArt.NamesPath,
        AreaMappingRole.ItemInventory => "art/item/item_inven.mes",
        AreaMappingRole.ItemPaper => "art/item/item_paper.mes",
        // ARC-DEV-370: the name tables of the monster (12) and unique NPC (13) critter art ids.
        AreaMappingRole.MonsterNames => "art/monster/monster.mes",
        AreaMappingRole.UniqueNpcNames => "art/unique_npc/unique_npc.mes",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    /// <summary>The ART an art id of class 3 (door or window, ARC-SCRIPT-1778), 4 (scenery), 6 (item) or 7 (container) names, through <paramref name="name"/> (the
    /// role's table entry for a number, null when the table has none).</summary>
    public static AreaObjectArtResolution Resolve(uint aid, Func<AreaMappingRole, int, string?> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var cls = aid >> 28;
        if (cls == Arcanum.Data.Magic.EyeCandyArt.Class) return EyeCandy(aid, name);
        if (cls == 3) return Portal(aid, name);
        if (cls is not (4 or 6 or 7)) return new(AreaObjectArtStatus.OtherClass, null, $"class {cls}");
        var frame = cls == 6 ? 0 : (int)((aid >> 14) & 31); var nominal = cls == 6 ? 0 : (int)((aid >> 11) & 7);
        var palette = (int)((aid >> 4) & 3);
        AreaMappingRole role; int key; string folder; var lookup = aid;
        if (cls is 4 or 7)
        {
            role = cls == 4 ? AreaMappingRole.Scenery : AreaMappingRole.Container;
            key = (int)(1000 * ((aid >> 6) & 31) + ((aid >> 19) & 511));
            folder = cls == 4 ? "art/scenery/" : "art/container/";
        }
        else
        {
            if (((aid >> 12) & 3) != 0) return new(AreaObjectArtStatus.Unsupported, null, "item art bits 12..13");
            var type = aid & 15; var subtype = (aid >> 6) & 15; var number = (aid >> 17) & 2047; var coverage = (aid >> 14) & 7;
            key = checked((int)(number + 20 * (subtype + 50 * type) + (type == 2 && coverage != 0 ? 20 * (5 * coverage + 10) : 0)));
            role = AreaMappingRole.ItemGround; folder = "art/item/";
            lookup = aid & ~0x30U;
        }
        if (name(role, key) is not { } entry) return new(AreaObjectArtStatus.UnnamedNumber, null, $"{role} {key}");
        if (!Safe(entry)) return new(AreaObjectArtStatus.UnsafeName, null, $"{role} {key}");
        return new(AreaObjectArtStatus.Resolved, new(folder + entry, lookup, nominal, nominal, frame, palette), $"{role} {key}");
    }

    // ARC-SCRIPT-1778: a door or window's art id (the area owner's portal rule, shared with the builder's body: number bits 19..27, type bit 10 (1 door, 0 window: the table entry
    // number + 1001), busted bit 9 (the name's sixth-from-last letter becomes D), rotation bits 11..13, frame bits 14..18; one group; flag bits 1..3 and the unused bits 6..8 are not admitted).
    private static AreaObjectArtResolution Portal(uint aid, Func<AreaMappingRole, int, string?> name)
    {
        if ((aid & 0x1CE) != 0) return new(AreaObjectArtStatus.Unsupported, null, "portal art flag bits");
        var number = (int)((aid >> 19) & 511); var door = ((aid >> 10) & 1) != 0; var key = door ? number : number + 1001;
        if (name(AreaMappingRole.Portal, key) is not { } entry) return new(AreaObjectArtStatus.UnnamedNumber, null, $"{AreaMappingRole.Portal} {key}");
        var space = entry.IndexOf(' '); if (space >= 0) entry = entry[..space];
        if ((aid & 0x200) != 0)
        {
            if (entry.Length < 6) return new(AreaObjectArtStatus.Unsupported, null, "busted portal art name");
            entry = string.Concat(entry.AsSpan(0, entry.Length - 6), "D", entry.AsSpan(entry.Length - 5));
        }
        if (!Safe(entry)) return new(AreaObjectArtStatus.UnsafeName, null, $"{AreaMappingRole.Portal} {key}");
        var rotation = (int)((aid >> 11) & 7);
        return new(AreaObjectArtStatus.Resolved, new("art/portal/" + entry, aid, rotation, 0, (int)((aid >> 14) & 31), (int)((aid >> 4) & 3)), $"{AreaMappingRole.Portal} {key}");
    }

    /// <summary>
    /// ARC-UI-032: the ART an item's inventory art id names (class 6 with the art's place bits 12..13 equal to 1; the item art name 0x4EC290):
    /// the same number as a ground art id's (bits 17..27 + 20 × (subtype bits 6..9 + 50 × type bits 0..3), an armour's coverage bits 14..16
    /// adding 20 × (5 × coverage + 10)) looked up in <c>art\item\item_inven.mes</c>; place 0 names <c>item_ground.mes</c>, 2
    /// <c>item_paper.mes</c> and 3 <c>item_schematic.mes</c>, which this method leaves out (<see cref="AreaObjectArtStatus.Unsupported"/>).
    /// The frame, group and rotation are 0 and the palette is bits 4..5. The area owner's <see cref="Resolve"/> keeps refusing inventory
    /// art ids.
    /// </summary>
    [OriginalFunction(0x4EC290, OriginalFunctionScope.Partial)]
    public static AreaObjectArtResolution ResolveItemInventory(uint aid, Func<AreaMappingRole, int, string?> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (aid >> 28 != 6) return new(AreaObjectArtStatus.OtherClass, null, $"class {aid >> 28}");
        if (((aid >> 12) & 3) != 1) return new(AreaObjectArtStatus.Unsupported, null, $"item art place {(aid >> 12) & 3}");
        var type = aid & 15; var subtype = (aid >> 6) & 15; var number = (aid >> 17) & 2047; var coverage = (aid >> 14) & 7;
        var key = checked((int)(number + 20 * (subtype + 50 * type) + (type == 2 && coverage != 0 ? 20 * (5 * coverage + 10) : 0)));
        if (name(AreaMappingRole.ItemInventory, key) is not { } entry) return new(AreaObjectArtStatus.UnnamedNumber, null, $"{AreaMappingRole.ItemInventory} {key}");
        if (!Safe(entry)) return new(AreaObjectArtStatus.UnsafeName, null, $"{AreaMappingRole.ItemInventory} {key}");
        return new(AreaObjectArtStatus.Resolved, new("art/item/" + entry, aid & ~0x30U, 0, 0, 0, (int)((aid >> 4) & 3)), $"{AreaMappingRole.ItemInventory} {key}");
    }

    /// <summary>
    /// ARC-UI-1884: the ART an item art id of place 2 names (class 6, bits 12..13 equal to 2; the item art name 0x4EC290): the same number as a
    /// ground or inventory art id's looked up in <c>art\item\item_paper.mes</c>. The quantity window's kind icon is such an id (0x551210, bar
    /// mode 9: gold is number 0 of type 3, an ammunition type n is number n of type 1, subtype 0). Frame, group and rotation are 0 and the
    /// palette is bits 4..5, as for the inventory place.
    /// </summary>
    public static AreaObjectArtResolution ResolveItemPaper(uint aid, Func<AreaMappingRole, int, string?> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (aid >> 28 != 6) return new(AreaObjectArtStatus.OtherClass, null, $"class {aid >> 28}");
        if (((aid >> 12) & 3) != 2) return new(AreaObjectArtStatus.Unsupported, null, $"item art place {(aid >> 12) & 3}");
        var type = aid & 15; var subtype = (aid >> 6) & 15; var number = (aid >> 17) & 2047; var coverage = (aid >> 14) & 7;
        var key = checked((int)(number + 20 * (subtype + 50 * type) + (type == 2 && coverage != 0 ? 20 * (5 * coverage + 10) : 0)));
        if (name(AreaMappingRole.ItemPaper, key) is not { } entry) return new(AreaObjectArtStatus.UnnamedNumber, null, $"{AreaMappingRole.ItemPaper} {key}");
        if (!Safe(entry)) return new(AreaObjectArtStatus.UnsafeName, null, $"{AreaMappingRole.ItemPaper} {key}");
        return new(AreaObjectArtStatus.Resolved, new("art/item/" + entry, aid & ~0x30U, 0, 0, 0, (int)((aid >> 4) & 3)), $"{AreaMappingRole.ItemPaper} {key}");
    }

    // ARC-MAGIC-017: an eye-candy art id (class 14, ledger EC rows) names art\eye_candy\<name>_<F|B|U>.art by its number in
    // eye_candy.mes (0x41DF84); its frame, rotation and palette select the frame.
    private static AreaObjectArtResolution EyeCandy(uint aid, Func<AreaMappingRole, int, string?> name)
    {
        var number = Arcanum.Data.Magic.EyeCandyArt.Number(aid);
        if (name(AreaMappingRole.EyeCandy, number) is not { } entry) return new(AreaObjectArtStatus.UnnamedNumber, null, $"{AreaMappingRole.EyeCandy} {number}");
        if (!Safe(entry)) return new(AreaObjectArtStatus.UnsafeName, null, $"{AreaMappingRole.EyeCandy} {number}");
        var variant = Arcanum.Data.Magic.EyeCandyArt.Variant(aid);
        if ((int)variant > 2) return new(AreaObjectArtStatus.Unsupported, null, "eye-candy variant 3");
        var rotation = Arcanum.Data.Magic.EyeCandyArt.Rotation(aid);
        return new(AreaObjectArtStatus.Resolved, new(Arcanum.Data.Magic.EyeCandyArt.FilePath(entry, variant), aid, rotation, rotation,
            Arcanum.Data.Magic.EyeCandyArt.Frame(aid), Arcanum.Data.Magic.EyeCandyArt.Palette(aid)), $"{AreaMappingRole.EyeCandy} {number}");
    }

    /// <summary>A mapping file's name table in the original MES grammar, with the owner's limits; null when it does not parse to a
    /// non-empty table (a duplicate number, a limit, malformed text).</summary>
    public static IReadOnlyDictionary<int, string>? ReadNameTable(ReadOnlySpan<byte> bytes) =>
        Arcanum.Data.Messages.MesTable.Read(bytes, AreaDataOwner.MappingMesOptions, out var table) == Arcanum.Data.Messages.MesParseStatus.Parsed && table.Count > 0
            ? table : null;

    // The one inventory picture of a real item whose name in item_inven.mes is not its file's name in the installed game (number 4064, the Elixir of Hypnotic Suggestion).
    private const string MisspelledItemFile = "art/item/i_elixir_of_hypnotic_suggestion.art", MisspelledItemFileReal = "art/item/i_elixr_of_hypnotic_suggestion.art";

    /// <summary>The file to read when no content source holds <paramref name="path"/>: the real name of the one item picture the game's own list misspells, else null. The caller
    /// asks for <paramref name="path"/> first, so a source that has the listed name wins; no similar name is ever searched for. (ARC-UI-6299)</summary>
    public static string? CorrectedItemFile(string path) => string.Equals(path, MisspelledItemFile, StringComparison.OrdinalIgnoreCase) ? MisspelledItemFileReal : null;

    /// <summary>A table entry the owner admits as a file name: printable ASCII without path characters, not blank or padded.</summary>
    public static bool Safe(string token) =>
        !string.IsNullOrWhiteSpace(token) && token == token.Trim() && !token.Any(c => c < 32 || c >= 127 || c is '/' or '\\' or ':') && token is not "." and not "..";
}
