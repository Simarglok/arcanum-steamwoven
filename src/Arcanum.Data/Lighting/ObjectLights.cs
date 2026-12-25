using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Arcanum.Data.Area;
using Arcanum.Data.Content;

namespace Arcanum.Data.Lighting;

/// <summary>
/// One object light of an area snapshot (ARC-DATA-039, ledger LT1): the primary light (<see cref="Slot"/> −1) or one of the
/// four overlay lights of an object, as the original builds it from the object's effective fields when its sector loads: the
/// object's world tile and screen offsets, the light flags without the original's runtime bits, the light ART id (its frame
/// is the saved animation frame) and the colour. <see cref="ObjectOff"/>, <see cref="Nocturnal"/> and
/// <see cref="OutdoorTile"/> are the facts the original's load and hour rules read (LT4, LT5): the object switched off,
/// nocturnal scenery, and whether the tile under it is an outdoor tile.
/// </summary>
public sealed record ObjectLight(AreaObjectKey Object, int Type, int Slot, long X, long Y, int OffsetX, int OffsetY, StationaryLightFlags Flags,
    uint ArtId, AmbientColor Color, bool ObjectOff, bool Nocturnal, bool OutdoorTile)
{
    /// <summary>Light ART number (bits 19..27), the key of <c>art/light/light.mes</c>.</summary>
    public int ArtNumber => (int)((ArtId >> 19) & 511);
    /// <summary>The ART frame the light shows (bits 12..18).</summary>
    public int Frame => (int)((ArtId >> 12) & 127);
    public bool Primary => Slot < 0;
    /// <summary>ARC-DEV-353: a light of a critter (an NPC or a companion). A critter's light moves with it (ledger LT10, LT12), so the
    /// viewer carries it with the critter instead of leaving it where the sector loaded it.</summary>
    public bool Critter => Type == ObjectLightReader.CritterType;
}

/// <summary>The object lights of the core sectors of one strict area snapshot, with their light ART frames.</summary>
public sealed class AreaObjectLightSource
{
    internal AreaObjectLightSource(int catalogueMap, string? namesSha256, IReadOnlyList<ObjectLight> lights, IDictionary<int, StationaryLightFrame> frames)
    {
        CatalogueMap = catalogueMap; NamesSha256 = namesSha256;
        Lights = new ReadOnlyCollection<ObjectLight>(lights.ToArray());
        Frames = new ReadOnlyDictionary<int, StationaryLightFrame>(new SortedDictionary<int, StationaryLightFrame>(frames));
    }

    public int CatalogueMap { get; }
    /// <summary>SHA-256 of <c>art/light/light.mes</c>; null when the snapshot has no object light.</summary>
    public string? NamesSha256 { get; }
    public IReadOnlyList<ObjectLight> Lights { get; }
    public IReadOnlyDictionary<int, StationaryLightFrame> Frames { get; }
}

public sealed record ObjectLightReadResult(LightingFailure Failure, AreaObjectLightSource? Source);

/// <summary>
/// ARC-DATA-039 (whole-world plan V7a): the object lights of a strict area snapshot, read as the original builds them at
/// sector load (ledger LT1, LT4): for every core object with a location that is not in an inventory, the primary light of
/// fields 13–15 (the project's slots 12–14) when its ART is not −1, and each overlay slot of the arrays 16–18 (slots 15–17)
/// whose ART is not −1. Effective fields (the instance's, else the prototype's) are the snapshot's. The light ART frames
/// come from the same table and phases as the stationary lights. The saved flag words may carry the original's runtime
/// bits (changed 0x80, animating 0x4, the primary and overlay-slot markers), which are dropped; any other unknown bit, a
/// light ART id that is not a light (type 9, rotation and the low bits 0), a frame past the ART's last and every cap are
/// typed failures. Which lights are lit at which hour is the caller's (the nocturnal rule, LT4/LT5).
/// </summary>
public static class ObjectLightReader
{
    /// <summary>Project policy: the largest snapshot the census read (the interiors and two main-map windows) has 5,083
    /// object lights; 1.6 times headroom.</summary>
    public const int MaxLights = 8192;
    // Project slots: offsets, light flags, ART, colour, the overlay arrays, object flags, the first type-specific slot.
    internal const int OffsetXSlot = 2, OffsetYSlot = 3, FlagsSlot = 12, ArtSlot = 13, ColorSlot = 14, OverlayFlagsSlot = 15,
        OverlayArtSlot = 16, OverlayColorSlot = 17, ObjectFlagsSlot = 18, TypeFlagsSlot = 36;
    public const int OverlaySlots = 4;
    private static readonly int[] OverlaySlotsChecked = [OverlayFlagsSlot, OverlayArtSlot, OverlayColorSlot];
    private const uint ObjectOffFlag = 0x2, InventoryFlag = 0x1000, NocturnalFlag = 0x4;
    private const int SceneryType = 3;
    /// <summary>The object type of an NPC (critter), the one that carries a light of its worn items.</summary>
    public const int CritterType = 16;
    /// <summary>The original's runtime bits a saved flag word may carry (LT6, LT8, LT11): animating, changed, the primary and
    /// overlay-slot markers.</summary>
    public const uint RuntimeBits = 0x4 | 0x80 | 0x08000000 | 0xF0000000;

    public static ObjectLightReadResult Read(ContentStack stack, AreaSnapshot snapshot, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stack); ArgumentNullException.ThrowIfNull(snapshot);
        return Read(new AreaLightingReader.StackFiles(stack), snapshot, token);
    }

    public static ObjectLightReadResult Read(DatArchive artResource, AreaSnapshot snapshot, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(artResource); ArgumentNullException.ThrowIfNull(snapshot);
        return Read(new AreaLightingReader.ArchiveFiles(artResource, "art/light/"), snapshot, token);
    }

    private static ObjectLightReadResult Read(AreaLightingReader.ILightingFiles files, AreaSnapshot snapshot, CancellationToken token)
    {
        if (!snapshot.StrictlyPublished) return new(LightingFailure.SnapshotNotStrict, null);
        var failure = Describe(snapshot, out var lights, token);
        if (failure != LightingFailure.None) return new(failure, null);
        failure = StationaryLightReader.LoadFrames(files, lights.Select(light => light.ArtNumber), token, out var namesSha256, out var frames);
        if (failure != LightingFailure.None) return new(failure, null);
        if (lights.Any(light => light.Frame >= frames[light.ArtNumber].Frames.Count)) return new(LightingFailure.LightArtUnsupported, null);
        return new(LightingFailure.None, new(snapshot.CatalogueMap, namesSha256, lights, frames));
    }

    /// <summary>The object lights of the snapshot's core objects, without their ART (the frames are the caller's).</summary>
    [OriginalFunction(0x4D9590, OriginalFunctionScope.Partial)]
    public static LightingFailure Describe(AreaSnapshot snapshot, out IReadOnlyList<ObjectLight> lights, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var found = new List<ObjectLight>();
        lights = [];
        var failure = Collect(snapshot, found, token);
        if (failure == LightingFailure.None) lights = found.AsReadOnly();
        return failure;
    }

    private static LightingFailure Collect(AreaSnapshot snapshot, List<ObjectLight> found, CancellationToken token)
    {
        // ARC-WORLD-4984: the tile ART is looked up only under the core objects (a main-map window holds about 100 000 terrain records), and one
        // field table serves every object; what each lookup returns is unchanged (the last terrain record of a cell, an object's last field of a slot).
        var tiles = new Dictionary<(long, long), (uint Art, bool Found)>();
        foreach (var o in snapshot.Objects)
            if (o.Scope == AreaScope.Core && o.WorldX is { } atX && o.WorldY is { } atY) tiles.TryAdd((atX, atY), default);
        foreach (var tile in snapshot.Terrain)
        {
            ref var under = ref CollectionsMarshal.GetValueRefOrNullRef(tiles, (tile.WorldX, tile.WorldY));
            if (!Unsafe.IsNullRef(ref under)) under = (tile.RawArt, true);
        }
        var listed = AreaDataOwner.ListedIds(snapshot.Objects);
        var fields = new Dictionary<int, AreaFieldValue>();
        foreach (var o in snapshot.Objects)
        {
            token.ThrowIfCancellationRequested();
            if (o.Scope != AreaScope.Core || o.WorldX is not { } x || o.WorldY is not { } y) continue;
            fields.Clear();
            foreach (var field in o.EffectiveFields) fields[field.Slot] = field;
            long? Number(int slot) => fields.TryGetValue(slot, out var v) && v.Presence == AreaPresence.Value ? v.Number : null;
            // An overlay array holds one word per slot 0..3; any other key or word count is refused below.
            long? Element(int slot, int index)
            {
                if (!fields.TryGetValue(slot, out var v) || v.Presence != AreaPresence.Array) return null;
                foreach (var e in v.Elements) if (e.Key == index) return e.Words[0];
                return null;
            }
            foreach (var slot in OverlaySlotsChecked)
                if (fields.TryGetValue(slot, out var array) && array.Presence == AreaPresence.Array
                    && array.Elements.Any(e => e.Key is < 0 or >= OverlaySlots || e.Words.Count != 1)) return LightingFailure.LightRecordMalformed;
            var objectFlags = (uint)(Number(ObjectFlagsSlot) ?? 0);
            if ((objectFlags & InventoryFlag) != 0) continue;
            // ARC-DATA-4019: an item that a holder lists is held (its location is stale), flag or not; the original's fold tests only the flag, so a parented item that nobody lists stays on the ground.
            if (o.Type is >= 5 and <= 14 && listed.Contains(o.Key.ObjectIdSha256)) continue;
            var nocturnal = o.Type == SceneryType && ((uint)(Number(TypeFlagsSlot) ?? 0) & NocturnalFlag) != 0;
            // LT4: the ART flag of the tile under the object (0x5038C0: bit 8 of a tile ART, bit 25 of a facade), an outdoor tile.
            var outdoor = tiles[(x, y)] is { Found: true } under && OutdoorArt(under.Art);
            var offsetX = (int)(Number(OffsetXSlot) ?? 0); var offsetY = (int)(Number(OffsetYSlot) ?? 0);
            if (offsetX is < -StationaryLightReader.MaxOffset or > StationaryLightReader.MaxOffset || offsetY is < -StationaryLightReader.MaxOffset or > StationaryLightReader.MaxOffset)
                return LightingFailure.LightRecordMalformed;
            LightingFailure Add(int slot, long? art, long? flags, long? color)
            {
                var failure = Word(art, flags, out var id, out var bits);
                if (failure != LightingFailure.None || id is not { } light) return failure;
                if (found.Count == MaxLights) return LightingFailure.LimitExceeded;
                found.Add(new(o.Key, o.Type, slot, x, y, offsetX, offsetY, bits, light, Rgb(color), (objectFlags & ObjectOffFlag) != 0, nocturnal, outdoor));
                return LightingFailure.None;
            }
            var failure = Add(-1, Number(ArtSlot), Number(FlagsSlot), Number(ColorSlot));
            if (failure != LightingFailure.None) return failure;
            for (var slot = 0; slot < OverlaySlots; slot++)
            {
                failure = Add(slot, Element(OverlayArtSlot, slot), Element(OverlayFlagsSlot, slot), Element(OverlayColorSlot, slot));
                if (failure != LightingFailure.None) return failure;
            }
        }
        return LightingFailure.None;
    }

    // The light ART id and the flags of one saved light (LT1, LT6): no id for ART -1.
    private static LightingFailure Word(long? art, long? flags, out uint? id, out StationaryLightFlags lightFlags)
    {
        (id, lightFlags) = (null, default);
        if (art is not { } value || (uint)value == uint.MaxValue) return LightingFailure.None;
        if ((uint)value >> 28 != 9 || ((uint)value & 0xFFF) != 0) return LightingFailure.LightArtUnsupported;
        // LT6: a light saved while animating (0x4) does not start animating again, as one with 0x20.
        var bits = (uint)(flags ?? 0) & ~RuntimeBits | (((uint)(flags ?? 0) & 0x4) != 0 ? (uint)StationaryLightFlags.NoAnimation : 0);
        if ((bits & ~(uint)(StationaryLightReader.KnownFlags | StationaryLightFlags.NoAnimation)) != 0) return LightingFailure.LightFlagsUnsupported;
        (id, lightFlags) = ((uint)value, (StationaryLightFlags)bits);
        return LightingFailure.None;
    }

    private static AmbientColor Rgb(long? color)
    {
        var packed = (uint)(color ?? 0);
        return new((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
    }

    /// <summary>
    /// ARC-RENDER-5795: the saved primary light of one critter's row, for a critter no snapshot of the shown map lists (a companion carried from another map): the light <see cref="Describe"/> gives for it on its home
    /// map, at the row's cell with the row's offsets. Null for any other object, one without a cell or a light, and a light the reader refuses.
    /// </summary>
    public static ObjectLight? CritterPrimary(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Type != CritterType || row.WorldX is not { } x || row.WorldY is not { } y) return null;
        long? Number(int slot) => row.EffectiveFields.LastOrDefault(field => field.Slot == slot) is { Presence: AreaPresence.Value } value ? value.Number : null;
        if (Word(Number(ArtSlot), Number(FlagsSlot), out var id, out var flags) != LightingFailure.None || id is not { } light) return null;
        var (offsetX, offsetY) = (Number(OffsetXSlot) ?? 0, Number(OffsetYSlot) ?? 0);
        if (offsetX is < -StationaryLightReader.MaxOffset or > StationaryLightReader.MaxOffset || offsetY is < -StationaryLightReader.MaxOffset or > StationaryLightReader.MaxOffset) return null;
        return new(row.Key, row.Type, -1, x, y, (int)offsetX, (int)offsetY, flags, light, Rgb(Number(ColorSlot)), ((uint)(Number(ObjectFlagsSlot) ?? 0) & ObjectOffFlag) != 0, false, false);
    }

    // 0x5038C0: the indoor/outdoor flag of a tile (type 0: bit 8) or facade (type 11: bit 25) ART; 0 for any other type.
    private static bool OutdoorArt(uint art) => (art >> 28) switch { 0 => (art >> 8 & 1) != 0, 11 => (art >> 25 & 1) != 0, _ => false };

    /// <summary>The light's flags as the original's load leaves them (LT4, LT13): a nocturnal light that is built (at night,
    /// or on an indoor tile at any hour) has its object switched on, which clears the light's OFF bit; every other light keeps
    /// its saved flags.</summary>
    [OriginalFunction(0x43D280, OriginalFunctionScope.Partial)]
    public static StationaryLightFlags FlagsAtLoad(ObjectLight light, int hour)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (!BuiltAtLoad(light, hour)) throw new ArgumentException("The light is not built at this hour.", nameof(light));
        return light.Nocturnal ? light.Flags & ~StationaryLightFlags.Off : light.Flags;
    }

    /// <summary>Whether the original builds the light at sector load at <paramref name="hour"/> (LT4): nocturnal scenery on an
    /// outdoor tile only at night (hours 18..5); every other light always.</summary>
    [OriginalFunction(0x4F7940, OriginalFunctionScope.Partial)]
    public static bool BuiltAtLoad(ObjectLight light, int hour)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (hour is < 0 or > 23) throw new ArgumentOutOfRangeException(nameof(hour));
        return !(light.Nocturnal && light.OutdoorTile) || !IsDayHour(hour);
    }

    /// <summary>Whether <paramref name="hour"/> is light day for the scenery and lights of a sector (the sector light fold, 0x4F7940, LT4, SS8):
    /// the hours 6 to 17; the NPC day of the AI's schedule is longer.</summary>
    public static bool IsDayHour(int hour)
    {
        if (hour is < 0 or > 23) throw new ArgumentOutOfRangeException(nameof(hour));
        return hour is >= 6 and <= 17;
    }
}
